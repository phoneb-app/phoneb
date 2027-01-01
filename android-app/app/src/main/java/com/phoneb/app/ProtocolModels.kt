package com.phoneb.app

import org.json.JSONObject
import java.net.URI
import java.security.MessageDigest
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

data class QrPairPayload(
    val url: String,
    val directUrl: String,
    val allUrls: List<String>,
    val pairCode: String,
    val pcName: String,
    val exp: Long
)

object ProtocolModels {

    fun hmacSha256Hex(secret: String, payload: String): String {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(secret.toByteArray(Charsets.UTF_8), "HmacSHA256"))
        return toHex(mac.doFinal(payload.toByteArray(Charsets.UTF_8)))
    }

    fun sha256Hex(bytes: ByteArray): String {
        val md = MessageDigest.getInstance("SHA-256")
        return toHex(md.digest(bytes))
    }

    fun signPhoneWsUpgrade(hmacSecret: String, tsSec: Long, authToken: String): String {
        return hmacSha256Hex(hmacSecret, "WS|/ws/phone|$tsSec|$authToken")
    }

    fun signPhoneHttp(hmacSecret: String, method: String, subPath: String, tsSec: Long, authToken: String): String {
        return hmacSha256Hex(hmacSecret, "${method.uppercase()}|$subPath|$tsSec|$authToken")
    }

    fun toWsPhoneUrl(baseUrl: String): String {
        val trimmed = baseUrl.trim().trimEnd('/')
        val wsBase = when {
            trimmed.startsWith("https://", ignoreCase = true) -> "wss://" + trimmed.substring(8)
            trimmed.startsWith("http://", ignoreCase = true) -> "ws://" + trimmed.substring(7)
            trimmed.startsWith("wss://", ignoreCase = true) || trimmed.startsWith("ws://", ignoreCase = true) -> trimmed
            else -> "wss://$trimmed"
        }
        return "$wsBase/ws/phone"
    }

    /**
     * Enforces transport safety:
     * - https:// / wss:// allowed (Tailscale Funnel TLS)
     * - http:// / ws:// ONLY allowed for RFC1918 private Wi-Fi LAN, Tailscale CGNAT (100.64.0.0/10), or 127.0.0.1!
     * - Public IP cleartext is ALWAYS rejected.
     */
    fun isSafeBridgeUrl(url: String): Boolean {
        val u = try { URI(url.trim()) } catch (_: Exception) { return false }
        val scheme = (u.scheme ?: "").lowercase()
        val host = (u.host ?: "").lowercase()
        if (host.isEmpty()) return false
        if (scheme == "https" || scheme == "wss") return true
        if (scheme == "http" || scheme == "ws") {
            if (host == "127.0.0.1" || host == "localhost") return true
            return isTailscaleCgnatIp(host) || isPrivateRfc1918Ip(host)
        }
        return false
    }

    fun isTailscaleCgnatIp(host: String): Boolean {
        val parts = host.split(".")
        if (parts.size != 4) return false
        val nums = parts.map { it.toIntOrNull() ?: return false }
        if (nums.any { it < 0 || it > 255 }) return false
        return nums[0] == 100 && nums[1] in 64..127
    }

    fun isPrivateRfc1918Ip(host: String): Boolean {
        val parts = host.split(".")
        if (parts.size != 4) return false
        val nums = parts.map { it.toIntOrNull() ?: return false }
        if (nums.any { it < 0 || it > 255 }) return false
        return (nums[0] == 192 && nums[1] == 168) ||
            (nums[0] == 10) ||
            (nums[0] == 172 && nums[1] in 16..31)
    }

    fun compareSemver(a: String, b: String): Int {
        fun parse(v: String): List<Int> {
            val clean = v.trim().removePrefix("v").removePrefix("V").substringBefore("-")
            val parts = clean.split(".")
            return (0..2).map { idx -> parts.getOrNull(idx)?.toIntOrNull() ?: 0 }
        }
        val pa = parse(a)
        val pb = parse(b)
        for (i in 0..2) {
            if (pa[i] != pb[i]) return pa[i].compareTo(pb[i])
        }
        return 0
    }

    fun parseQrPayload(raw: String): QrPairPayload? {
        val trimmed = raw.trim()
        if (!trimmed.startsWith("{") && trimmed.contains("|")) {
            val parts = trimmed.split("|", limit = 2)
            val url = parts[0].trim()
            val code = parts[1].trim()
            if (isSafeBridgeUrl(url) && code.length >= 16) {
                return QrPairPayload(url = url, directUrl = "", allUrls = listOf(url), pairCode = code, pcName = "PC", exp = 0L)
            }
            return null
        }

        return try {
            val obj = JSONObject(trimmed)
            val url = obj.optString("url", "").trim()
            val direct = obj.optString("direct_url", "").trim()
            val urlsList = mutableListOf<String>()
            if (url.isNotEmpty() && isSafeBridgeUrl(url)) urlsList.add(url)
            val arr = obj.optJSONArray("urls")
            if (arr != null) {
                for (i in 0 until arr.length()) {
                    val u = arr.optString(i, "").trim()
                    if (u.isNotEmpty() && isSafeBridgeUrl(u) && !urlsList.contains(u)) {
                        urlsList.add(u)
                    }
                }
            }
            if (direct.isNotEmpty() && isSafeBridgeUrl(direct) && !urlsList.contains(direct)) {
                urlsList.add(direct)
            }
            val pairCode = obj.optString("pair_code", "").trim()
            val pcName = obj.optString("pc_name", "PC")
            val exp = obj.optLong("exp", 0L)
            if (urlsList.isEmpty() || pairCode.isEmpty()) null
            else QrPairPayload(urlsList[0], direct, urlsList, pairCode, pcName, exp)
        } catch (_: Exception) {
            null
        }
    }

    fun buildHelloJson(deviceName: String, appVersion: String, batteryPct: Int, charging: Boolean): String {
        return JSONObject().apply {
            put("type", "hello")
            put("device_name", deviceName)
            put("app_version", appVersion)
            put("battery_pct", batteryPct)
            put("charging", charging)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildOtpJson(id: String, otp: OtpMatch, packageName: String, notifKey: String): String {
        return JSONObject().apply {
            put("type", "otp")
            put("id", id)
            put("code", otp.code)
            put("source_app", otp.sourceApp)
            put("package_name", packageName)
            put("sender", otp.sender)
            put("preview_text", otp.previewText)
            put("expires_in_sec", otp.expiresInSec)
            put("confidence", otp.confidence)
            put("notif_key", notifKey)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildCallJson(state: String, number: String, contactName: String): String {
        return JSONObject().apply {
            put("type", "call")
            put("state", state)
            put("number", number)
            put("contact_name", contactName)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildSmsOrNotifJson(
        isSms: Boolean,
        notifKey: String,
        packageName: String,
        appName: String,
        sender: String,
        title: String,
        text: String,
        canReply: Boolean
    ): String {
        return JSONObject().apply {
            put("type", if (isSms) "sms" else "notification")
            put("notif_key", notifKey)
            put("package_name", packageName)
            put("app_name", appName)
            put("sender", sender)
            put("title", title)
            put("text", text)
            put("can_reply", canReply)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildDismissSyncJson(notifKey: String): String {
        return JSONObject().apply {
            put("type", "dismiss_sync")
            put("notif_key", notifKey)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildClipboardTextJson(text: String): String {
        return JSONObject().apply {
            put("type", "clipboard_sync")
            put("kind", "text")
            put("text", text)
            put("sha256", sha256Hex(text.toByteArray(Charsets.UTF_8)))
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildHandoffUrlJson(url: String, title: String = ""): String {
        return JSONObject().apply {
            put("type", "handoff_url")
            put("url", url)
            put("title", title)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildShareFileJson(filename: String, mime: String, dataB64: String, sha256: String): String {
        return JSONObject().apply {
            put("type", "share_file")
            put("filename", filename)
            put("mime", mime)
            put("data_b64", dataB64)
            put("sha256", sha256)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildBatteryJson(batteryPct: Int, charging: Boolean): String {
        return JSONObject().apply {
            put("type", "battery_status")
            put("battery_pct", batteryPct)
            put("charging", charging)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun buildActionResultJson(actionId: String, ok: Boolean, message: String): String {
        return JSONObject().apply {
            put("type", "action_result")
            put("action_id", actionId)
            put("ok", ok)
            put("message", message)
            put("ts", System.currentTimeMillis())
        }.toString()
    }

    fun isImageFile(filename: String, mime: String): Boolean {
        val m = mime.trim().lowercase()
        if (m.startsWith("image/")) return true
        val ext = filename.substringAfterLast('.', "").lowercase()
        return ext in setOf("png", "jpg", "jpeg", "webp", "gif", "bmp", "heic", "heif")
    }

    fun guessMimeType(filename: String, fallbackMime: String = "application/octet-stream"): String {
        val ext = filename.substringAfterLast('.', "").lowercase()
        return when (ext) {
            "png" -> "image/png"
            "jpg", "jpeg" -> "image/jpeg"
            "webp" -> "image/webp"
            "gif" -> "image/gif"
            "bmp" -> "image/bmp"
            "heic", "heif" -> "image/heic"
            "svg" -> "image/svg+xml"
            "pdf" -> "application/pdf"
            "txt", "log", "md", "csv", "json", "xml" -> "text/plain"
            "html", "htm" -> "text/html"
            "doc" -> "application/msword"
            "docx" -> "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
            "xls" -> "application/vnd.ms-excel"
            "xlsx" -> "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            "ppt" -> "application/vnd.ms-powerpoint"
            "pptx" -> "application/vnd.openxmlformats-officedocument.presentationml.presentation"
            "hwp", "hwpx" -> "application/x-hwp"
            "zip" -> "application/zip"
            "7z" -> "application/x-7z-compressed"
            "rar" -> "application/vnd.rar"
            "mp4" -> "video/mp4"
            "webm" -> "video/webm"
            "mov" -> "video/quicktime"
            "mkv" -> "video/x-matroska"
            "mp3" -> "audio/mpeg"
            "m4a" -> "audio/mp4"
            "wav" -> "audio/wav"
            "ogg" -> "audio/ogg"
            "flac" -> "audio/flac"
            "apk" -> "application/vnd.android.package-archive"
            else -> fallbackMime.ifBlank { "application/octet-stream" }
        }
    }

    private fun toHex(bytes: ByteArray): String {
        val sb = StringBuilder(bytes.size * 2)
        for (b in bytes) {
            sb.append(String.format("%02x", b.toInt() and 0xFF))
        }
        return sb.toString()
    }
}
