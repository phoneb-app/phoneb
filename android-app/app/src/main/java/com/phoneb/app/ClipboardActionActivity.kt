package com.phoneb.app

import android.content.ClipboardManager
import android.content.Context
import android.os.Bundle
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity

/**
 * Transparent 1-frame helper Activity to cleanly read Android 10~16 clipboard
 * when triggered from the persistent notification action or Quick Settings Tile.
 */
class ClipboardActionActivity : AppCompatActivity() {

    private var dispatched = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus && !dispatched) {
            dispatched = true
            pushClipboardToPc()
            finish()
        }
    }

    private fun pushClipboardToPc() {
        try {
            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
            val clip = cm.primaryClip
            val txt = clip?.getItemAt(0)?.coerceToText(this)?.toString()?.trim() ?: ""
            if (txt.isEmpty()) {
                Toast.makeText(this, "복사된 텍스트가 없습니다.", Toast.LENGTH_SHORT).show()
                return
            }
            val ok = BridgeBus.sendRawJson(ProtocolModels.buildClipboardTextJson(txt))
            Toast.makeText(
                this,
                if (ok) "📋 PC 클립보드로 전송됨" else "PC 미연결 — 전송 대기 중",
                Toast.LENGTH_SHORT
            ).show()
        } catch (_: Exception) {
            Toast.makeText(this, "클립보드 읽기 실패", Toast.LENGTH_SHORT).show()
        }
    }
}
