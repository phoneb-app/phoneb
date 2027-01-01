package com.phoneb.app

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProtocolModelsTest {

    @Test
    fun parseQrPayload_jsonAndManualFormats() {
        val qrJson = """{"v":1,"url":"https://demo-pc.tail00000.ts.net:10000/pb/abcdef0123456789","direct_url":"http://100.64.10.20:3910/pb/abcdef0123456789","pair_code":"0123456789abcdef0123456789abcdef","pc_name":"MY-PC","exp":1798181200}"""
        val parsed = ProtocolModels.parseQrPayload(qrJson)
        assertNotNull(parsed)
        assertEquals("https://demo-pc.tail00000.ts.net:10000/pb/abcdef0123456789", parsed!!.url)
        assertEquals("MY-PC", parsed.pcName)
        assertEquals("wss://demo-pc.tail00000.ts.net:10000/pb/abcdef0123456789/ws/phone", ProtocolModels.toWsPhoneUrl(parsed.url))

        val manual = "https://demo-pc.tail00000.ts.net:10000/pb/abcdef0123456789|0123456789abcdef0123456789abcdef"
        val parsedManual = ProtocolModels.parseQrPayload(manual)
        assertNotNull(parsedManual)
        assertEquals("0123456789abcdef0123456789abcdef", parsedManual!!.pairCode)
    }

    @Test
    fun urlSafety_blocksPublicCleartextAllowsFunnelAndTailscale() {
        assertTrue(ProtocolModels.isSafeBridgeUrl("https://demo-pc.tail00000.ts.net:10000/pb/slug"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("wss://demo-pc.tail00000.ts.net:10000/pb/slug/ws/phone"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("http://100.64.10.20:3910/pb/slug"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("ws://100.127.255.254:3910/pb/slug/ws/phone"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("http://192.168.0.15:3910/pb/slug"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("http://10.0.0.8:3910/pb/slug"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("http://172.16.5.2:3910/pb/slug"))
        assertTrue(ProtocolModels.isSafeBridgeUrl("http://127.0.0.1:3910"))

        // Public cleartext MUST be rejected
        assertFalse(ProtocolModels.isSafeBridgeUrl("http://203.0.113.10:3910/pb/slug"))
        assertFalse(ProtocolModels.isSafeBridgeUrl("http://8.8.8.8:3910"))
        assertFalse(ProtocolModels.isSafeBridgeUrl("http://example.com:3910"))
        assertNull(ProtocolModels.parseQrPayload("""{"url":"http://203.0.113.10:3910","pair_code":"0123456789abcdef0123456789abcdef"}"""))

        // Semver comparison for GitHub Releases update banner
        assertTrue(ProtocolModels.compareSemver("v1.1.0", "1.0.0") > 0)
        assertTrue(ProtocolModels.compareSemver("1.0.1", "1.0.0") > 0)
        assertEquals(0, ProtocolModels.compareSemver("v1.0.0", "1.0.0"))
        assertTrue(ProtocolModels.compareSemver("1.0.0", "1.2.0") < 0)
    }

    @Test
    fun hmacSignature_isDeterministic64Hex() {
        val sig1 = ProtocolModels.signPhoneWsUpgrade("secret_key_123", 1700000000L, "token_abc")
        val sig2 = ProtocolModels.signPhoneWsUpgrade("secret_key_123", 1700000000L, "token_abc")
        assertEquals(64, sig1.length)
        assertEquals(sig1, sig2)

        val httpSig = ProtocolModels.signPhoneHttp("secret_key_123", "GET", "/api/apk-info", 1700000000L, "token_abc")
        assertEquals(64, httpSig.length)
        assertEquals(httpSig, ProtocolModels.hmacSha256Hex("secret_key_123", "GET|/api/apk-info|1700000000|token_abc"))
    }

    @Test
    fun messageSerialization_validJsonFields() {
        val otp = OtpMatch("482910", "SMS", "네이버", "인증번호 482910", 180, 0.98)
        val json = JSONObject(ProtocolModels.buildOtpJson("id-1", otp, "sms.direct", "key-1"))
        assertEquals("otp", json.getString("type"))
        assertEquals("482910", json.getString("code"))
        assertEquals(180, json.getInt("expires_in_sec"))

        val call = JSONObject(ProtocolModels.buildCallJson("ringing", "010-1234-5678", "홍길동"))
        assertEquals("call", call.getString("type"))
        assertEquals("ringing", call.getString("state"))
        assertEquals("홍길동", call.getString("contact_name"))
    }

    @Test
    fun fileRouting_imagesVsGeneralFiles() {
        assertTrue(ProtocolModels.isImageFile("photo.png", "image/png"))
        assertTrue(ProtocolModels.isImageFile("제목 없는 디자인 (1).PNG", "application/octet-stream"))
        assertTrue(ProtocolModels.isImageFile("photo.heic", ""))
        assertFalse(ProtocolModels.isImageFile("report.pdf", "application/pdf"))
        assertFalse(ProtocolModels.isImageFile("archive.zip", "application/zip"))
        assertFalse(ProtocolModels.isImageFile("video.mp4", "video/mp4"))

        assertEquals("application/pdf", ProtocolModels.guessMimeType("문서.pdf"))
        assertEquals("application/zip", ProtocolModels.guessMimeType("backup.ZIP"))
        assertEquals("video/mp4", ProtocolModels.guessMimeType("clip.mp4"))
        assertEquals("image/png", ProtocolModels.guessMimeType("design.png"))
        assertEquals("application/octet-stream", ProtocolModels.guessMimeType("unknown.xyz"))
    }
}
