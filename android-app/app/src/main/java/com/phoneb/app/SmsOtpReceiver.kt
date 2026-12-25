package com.phoneb.app

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.provider.Telephony

/**
 * Direct SMS BroadcastReceiver — Primary OTP source on Android 15/16 (Galaxy S26 Ultra).
 * Completely bypasses Android 15 NotificationListener sensitive OTP redaction.
 */
class SmsOtpReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context?, intent: Intent?) {
        if (context == null || intent == null) return
        if (intent.action != Telephony.Sms.Intents.SMS_RECEIVED_ACTION) return

        val messages = Telephony.Sms.Intents.getMessagesFromIntent(intent) ?: return
        if (messages.isEmpty()) return

        val sender = messages[0].displayOriginatingAddress ?: ""
        val fullBody = buildString {
            for (msg in messages) {
                append(msg.displayMessageBody ?: "")
            }
        }.trim()
        if (fullBody.isEmpty()) return

        val otp = KoreanOtpParser.parse(fullBody, "SMS", sender)
        if (otp != null) {
            BridgeBus.sendOtp(otp, "sms.direct", "")
        }
    }
}
