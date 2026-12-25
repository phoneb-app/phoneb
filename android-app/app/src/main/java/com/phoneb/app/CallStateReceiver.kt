package com.phoneb.app

import android.Manifest
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.ContactsContract
import android.telecom.TelecomManager
import android.telephony.SmsManager
import android.telephony.TelephonyManager
import androidx.core.content.ContextCompat

/**
 * Tracks incoming call state + caller number via ACTION_PHONE_STATE_CHANGED
 * (Android 12+ TelephonyCallback omits incoming number, so PHONE_STATE + READ_CALL_LOG is used cleanly).
 */
class CallStateReceiver : BroadcastReceiver() {

    companion object {
        @Volatile
        private var lastState: String = TelephonyManager.EXTRA_STATE_IDLE

        @Volatile
        private var lastNumber: String = ""

        @Volatile
        private var wasRinging: Boolean = false

        @Volatile
        private var wasAnswered: Boolean = false
    }

    override fun onReceive(context: Context?, intent: Intent?) {
        if (context == null || intent == null) return
        if (intent.action != TelephonyManager.ACTION_PHONE_STATE_CHANGED) return

        val stateStr = intent.getStringExtra(TelephonyManager.EXTRA_STATE) ?: return
        @Suppress("DEPRECATION")
        val incomingNumber = intent.getStringExtra(TelephonyManager.EXTRA_INCOMING_NUMBER)

        if (!incomingNumber.isNullOrBlank()) {
            lastNumber = incomingNumber.trim()
        }

        val mappedState = when (stateStr) {
            TelephonyManager.EXTRA_STATE_RINGING -> {
                wasRinging = true
                wasAnswered = false
                "ringing"
            }
            TelephonyManager.EXTRA_STATE_OFFHOOK -> {
                wasAnswered = true
                "offhook"
            }
            TelephonyManager.EXTRA_STATE_IDLE -> {
                val res = if (wasRinging && !wasAnswered) "missed" else "idle"
                wasRinging = false
                wasAnswered = false
                res
            }
            else -> return
        }

        // Android often fires PHONE_STATE twice for RINGING (first with null number, second with number).
        if (stateStr == lastState && incomingNumber.isNullOrBlank()) return
        lastState = stateStr

        val number = lastNumber
        val contactName = if (number.isNotEmpty()) CallHelper.lookupContactName(context, number) else ""
        BridgeBus.sendRawJson(ProtocolModels.buildCallJson(mappedState, number, contactName))

        if (mappedState == "idle" || mappedState == "missed") {
            lastNumber = ""
        }
    }
}

object CallHelper {

    fun lookupContactName(context: Context, phoneNumber: String): String {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.READ_CONTACTS)
            != PackageManager.PERMISSION_GRANTED
        ) {
            return ""
        }
        return try {
            val uri = Uri.withAppendedPath(
                ContactsContract.PhoneLookup.CONTENT_FILTER_URI,
                Uri.encode(phoneNumber)
            )
            context.contentResolver.query(
                uri,
                arrayOf(ContactsContract.PhoneLookup.DISPLAY_NAME),
                null,
                null,
                null
            )?.use { cursor ->
                if (cursor.moveToFirst()) cursor.getString(0) ?: "" else ""
            } ?: ""
        } catch (_: Exception) {
            ""
        }
    }

    fun executeAction(
        context: Context,
        command: String,
        number: String,
        smsText: String
    ): Pair<Boolean, String> {
        val tm = context.getSystemService(Context.TELECOM_SERVICE) as? TelecomManager
            ?: return false to "telecom_unavailable"

        return when (command) {
            "silence" -> {
                try {
                    tm.silenceRinger()
                    true to "silenced"
                } catch (e: SecurityException) {
                    false to "missing_permission"
                } catch (e: Exception) {
                    false to (e.message ?: "silence_failed")
                }
            }
            "reject" -> {
                endCallSafely(context, tm)
            }
            "reject_with_sms" -> {
                val endRes = endCallSafely(context, tm)
                if (number.isNotBlank() && smsText.isNotBlank()) {
                    val smsOk = sendSmsSafely(context, number, smsText)
                    (endRes.first || smsOk) to (if (smsOk) "rejected_and_sms_sent" else "rejected_sms_failed")
                } else {
                    endRes
                }
            }
            else -> false to "unknown_command"
        }
    }

    private fun endCallSafely(context: Context, tm: TelecomManager): Pair<Boolean, String> {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.ANSWER_PHONE_CALLS)
            != PackageManager.PERMISSION_GRANTED
        ) {
            return false to "missing_answer_phone_calls"
        }
        return try {
            @Suppress("DEPRECATION")
            val ok = tm.endCall()
            ok to (if (ok) "ended" else "end_returned_false")
        } catch (e: Exception) {
            false to (e.message ?: "end_failed")
        }
    }

    private fun sendSmsSafely(context: Context, number: String, text: String): Boolean {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.SEND_SMS)
            != PackageManager.PERMISSION_GRANTED
        ) {
            return false
        }
        return try {
            val smsManager = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                context.getSystemService(SmsManager::class.java)
            } else {
                @Suppress("DEPRECATION")
                SmsManager.getDefault()
            }
            val parts = smsManager.divideMessage(text)
            if (parts.size > 1) {
                smsManager.sendMultipartTextMessage(number, null, parts, null, null)
            } else {
                smsManager.sendTextMessage(number, null, text, null, null)
            }
            true
        } catch (_: Exception) {
            false
        }
    }
}
