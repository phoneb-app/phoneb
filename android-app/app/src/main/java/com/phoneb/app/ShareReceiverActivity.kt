package com.phoneb.app

import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import android.util.Base64
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Android Share Sheet receiver ("PhoneB로 보내기").
 * - URL -> PC default browser (Whale) handoff
 * - Text -> PC clipboard sync
 * - Single or Multiple Images -> PC Downloads folder (up to 20MB per image) + instant popup viewer & clipboard copy
 */
class ShareReceiverActivity : AppCompatActivity() {

    companion object {
        private const val MAX_IMAGE_BYTES = 20 * 1024 * 1024
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        handleShareIntent(intent)
    }

    private fun handleShareIntent(intent: Intent?) {
        val action = intent?.action ?: run { finish(); return }
        val type = intent.type ?: ""

        if (action == Intent.ACTION_SEND && type.startsWith("text/")) {
            val shared = (intent.getStringExtra(Intent.EXTRA_TEXT) ?: "").trim()
            val subject = (intent.getStringExtra(Intent.EXTRA_SUBJECT) ?: "").trim()
            if (shared.isEmpty()) {
                finish()
                return
            }
            val urlMatch = Regex("""https?://\S+""").find(shared)
            val sent = if (urlMatch != null && (shared == urlMatch.value || shared.length <= urlMatch.value.length + 40)) {
                BridgeBus.sendRawJson(ProtocolModels.buildHandoffUrlJson(urlMatch.value, subject))
            } else {
                BridgeBus.sendRawJson(ProtocolModels.buildClipboardTextJson(shared))
            }
            Toast.makeText(
                this,
                if (sent) "PC로 전송 완료!" else "PC 미연결 (연결 시 자동 전송 대기)",
                Toast.LENGTH_SHORT
            ).show()
            finish()
            return
        }

        if (action == Intent.ACTION_SEND && type.startsWith("image/")) {
            val uri: Uri? = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                intent.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java)
            } else {
                @Suppress("DEPRECATION")
                intent.getParcelableExtra(Intent.EXTRA_STREAM)
            }
            if (uri == null) {
                finish()
                return
            }
            sendImagesAsync(listOf(uri), type)
            return
        }

        if (action == Intent.ACTION_SEND_MULTIPLE && type.startsWith("image/")) {
            val uris: List<Uri> = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                intent.getParcelableArrayListExtra(Intent.EXTRA_STREAM, Uri::class.java) ?: emptyList()
            } else {
                @Suppress("DEPRECATION")
                intent.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM) ?: emptyList()
            }
            if (uris.isEmpty()) {
                finish()
                return
            }
            sendImagesAsync(uris, type)
            return
        }

        finish()
    }

    private fun sendImagesAsync(uris: List<Uri>, fallbackMime: String) {
        CoroutineScope(Dispatchers.IO).launch {
            var okCount = 0
            for (uri in uris) {
                val mime = contentResolver.getType(uri) ?: fallbackMime
                if (sendImageUri(uri, mime)) {
                    okCount++
                }
            }
            withContext(Dispatchers.Main) {
                val msg = when {
                    okCount == 0 -> "이미지 전송 실패 (최대 20MB / PC 연결 확인)"
                    uris.size == 1 -> "🖼️ 사진을 PC(PC 다운로드 폴더)로 전송했습니다!"
                    else -> "🖼️ 사진 ${okCount}/${uris.size}장을 PC(PC 다운로드 폴더)로 전송했습니다!"
                }
                Toast.makeText(this@ShareReceiverActivity, msg, Toast.LENGTH_SHORT).show()
                finish()
            }
        }
    }

    private fun sendImageUri(uri: Uri, mime: String): Boolean {
        return try {
            val bytes = contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return false
            if (bytes.isEmpty() || bytes.size > MAX_IMAGE_BYTES) return false
            val ext = when {
                mime.contains("png", ignoreCase = true) -> ".png"
                mime.contains("webp", ignoreCase = true) -> ".webp"
                mime.contains("gif", ignoreCase = true) -> ".gif"
                mime.contains("heic", ignoreCase = true) -> ".heic"
                else -> ".jpg"
            }
            val filename = resolveFileName(uri) ?: "photo_${System.currentTimeMillis()}$ext"
            val sha = ProtocolModels.sha256Hex(bytes)
            val b64 = Base64.encodeToString(bytes, Base64.NO_WRAP)
            BridgeBus.sendRawJson(ProtocolModels.buildShareFileJson(filename, mime, b64, sha))
        } catch (_: Exception) {
            false
        }
    }

    private fun resolveFileName(uri: Uri): String? {
        return try {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
                if (c.moveToFirst()) c.getString(0) else null
            }
        } catch (_: Exception) {
            null
        }
    }
}
