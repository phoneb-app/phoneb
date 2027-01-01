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
 * - URL -> PC default browser handoff
 * - Text -> PC clipboard sync
 * - Single or Multiple Images / General Files -> PC Downloads folder (up to 20MB per file)
 */
class ShareReceiverActivity : AppCompatActivity() {

    companion object {
        private const val MAX_FILE_BYTES = 20 * 1024 * 1024
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        handleShareIntent(intent)
    }

    private fun handleShareIntent(intent: Intent?) {
        val action = intent?.action ?: run { finish(); return }
        val type = intent.type ?: ""

        if (action == Intent.ACTION_SEND) {
            val streamUri: Uri? = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                intent.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java)
            } else {
                @Suppress("DEPRECATION")
                intent.getParcelableExtra(Intent.EXTRA_STREAM)
            }
            if (streamUri != null) {
                sendFilesAsync(listOf(streamUri), type)
                return
            }

            if (type.startsWith("text/") || intent.hasExtra(Intent.EXTRA_TEXT)) {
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
        }

        if (action == Intent.ACTION_SEND_MULTIPLE) {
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
            sendFilesAsync(uris, type)
            return
        }

        finish()
    }

    private fun sendFilesAsync(uris: List<Uri>, fallbackMime: String) {
        CoroutineScope(Dispatchers.IO).launch {
            var okImg = 0
            var okFile = 0
            for (uri in uris) {
                val rawMime = contentResolver.getType(uri) ?: fallbackMime
                val res = sendFileUri(uri, rawMime)
                if (res == 1) okImg++
                else if (res == 2) okFile++
            }
            val totalOk = okImg + okFile
            withContext(Dispatchers.Main) {
                val msg = when {
                    totalOk == 0 -> "파일 전송 실패 (최대 20MB / PC 연결 확인)"
                    okFile == 0 && uris.size == 1 -> "🖼️ 사진을 PC 다운로드 폴더로 전송했습니다!"
                    okFile == 0 -> "🖼️ 사진 ${totalOk}/${uris.size}장을 PC 다운로드 폴더로 전송했습니다!"
                    uris.size == 1 -> "📁 파일을 PC 다운로드 폴더로 전송했습니다!"
                    else -> "📁 파일 ${totalOk}/${uris.size}개를 PC 다운로드 폴더로 전송했습니다!"
                }
                Toast.makeText(this@ShareReceiverActivity, msg, Toast.LENGTH_SHORT).show()
                finish()
            }
        }
    }

    // Returns 0=fail, 1=image sent, 2=general file sent
    private fun sendFileUri(uri: Uri, rawMime: String): Int {
        return try {
            val bytes = contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return 0
            if (bytes.isEmpty() || bytes.size > MAX_FILE_BYTES) return 0
            val resolvedName = resolveFileName(uri)
            val isImg = ProtocolModels.isImageFile(resolvedName ?: "", rawMime)
            val filename = if (!resolvedName.isNullOrBlank()) {
                resolvedName
            } else if (isImg) {
                val ext = when {
                    rawMime.contains("png", ignoreCase = true) -> ".png"
                    rawMime.contains("webp", ignoreCase = true) -> ".webp"
                    rawMime.contains("gif", ignoreCase = true) -> ".gif"
                    rawMime.contains("heic", ignoreCase = true) -> ".heic"
                    else -> ".jpg"
                }
                "photo_${System.currentTimeMillis()}$ext"
            } else {
                "file_${System.currentTimeMillis()}.bin"
            }
            val mime = if (rawMime.isNotBlank() && rawMime != "*/*" && rawMime != "application/octet-stream") {
                rawMime
            } else {
                ProtocolModels.guessMimeType(filename)
            }
            val sha = ProtocolModels.sha256Hex(bytes)
            val b64 = Base64.encodeToString(bytes, Base64.NO_WRAP)
            val ok = BridgeBus.sendRawJson(ProtocolModels.buildShareFileJson(filename, mime, b64, sha))
            if (!ok) 0 else if (ProtocolModels.isImageFile(filename, mime)) 1 else 2
        } catch (_: Exception) {
            0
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
