package com.phoneb.app

import android.app.Notification
import android.app.PendingIntent
import android.app.RemoteInput
import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import java.util.concurrent.ConcurrentHashMap

class BridgeNotificationListener : NotificationListenerService() {

    private data class ReplyTarget(
        val actionIntent: PendingIntent,
        val remoteInput: RemoteInput
    )

    companion object {
        @Volatile
        private var instance: BridgeNotificationListener? = null
        private val replyCache = ConcurrentHashMap<String, ReplyTarget>()
        val recentNotifPackages = ConcurrentHashMap<String, String>()

        private val MESSAGING_PACKAGES = setOf(
            "com.kakao.talk",
            "com.samsung.android.messaging",
            "com.google.android.apps.messaging",
            "org.telegram.messenger",
            "com.discord",
            "jp.naver.line.android",
            "com.whatsapp",
            "com.nhn.android.band"
        )

        private val SYSTEM_IGNORED_PACKAGES = setOf(
            "com.phoneb.app",
            "android",
            "com.android.systemui",
            "com.android.providers.downloads",
            "com.sec.android.app.clockpackage"
        )

        fun sendRemoteReply(context: Context, notifKey: String, replyText: String): Boolean {
            if (notifKey.isBlank() || replyText.isBlank()) return false
            val target = replyCache[notifKey] ?: return false
            return try {
                val fillIntent = Intent()
                val bundle = Bundle()
                bundle.putCharSequence(target.remoteInput.resultKey, replyText)
                RemoteInput.addResultsToIntent(arrayOf(target.remoteInput), fillIntent, bundle)
                target.actionIntent.send(context, 0, fillIntent)
                true
            } catch (_: Exception) {
                false
            }
        }

        fun cancelByKey(notifKey: String) {
            if (notifKey.isBlank()) return
            replyCache.remove(notifKey)
            try {
                instance?.cancelNotification(notifKey)
            } catch (_: Exception) {}
        }
    }

    override fun onListenerConnected() {
        super.onListenerConnected()
        instance = this
    }

    override fun onListenerDisconnected() {
        if (instance === this) instance = null
        super.onListenerDisconnected()
    }

    override fun onNotificationPosted(sbn: StatusBarNotification?) {
        if (sbn == null) return
        val pkg = sbn.packageName ?: return
        if (SYSTEM_IGNORED_PACKAGES.contains(pkg)) return

        val notif = sbn.notification ?: return
        // Skip ongoing / group summary / silent system progress notifications
        if ((notif.flags and Notification.FLAG_ONGOING_EVENT) != 0) return
        if ((notif.flags and Notification.FLAG_GROUP_SUMMARY) != 0) return

        val extras = notif.extras ?: return
        val rawTitle = sanitizeNotifText(extras.getCharSequence(Notification.EXTRA_TITLE)?.toString() ?: "")
        val convTitle = sanitizeNotifText(extras.getCharSequence(Notification.EXTRA_CONVERSATION_TITLE)?.toString() ?: "")
        val subText = sanitizeNotifText(extras.getCharSequence(Notification.EXTRA_SUB_TEXT)?.toString() ?: "")
        val roomLabel = convTitle.ifEmpty { if (MESSAGING_PACKAGES.contains(pkg)) subText else "" }
        val title = when {
            roomLabel.isNotEmpty() && rawTitle.isNotEmpty() && !rawTitle.contains(roomLabel, ignoreCase = true) -> "$roomLabel · $rawTitle"
            rawTitle.isNotEmpty() -> rawTitle
            else -> roomLabel
        }
        val bigText = sanitizeNotifText(extras.getCharSequence(Notification.EXTRA_BIG_TEXT)?.toString() ?: "")
        val shortText = sanitizeNotifText(extras.getCharSequence(Notification.EXTRA_TEXT)?.toString() ?: "")
        val body = bigText.ifEmpty { shortText }
        if (title.isEmpty() && body.isEmpty()) return

        val appName = resolveAppName(pkg)
        if (recentNotifPackages.size < 128) {
            recentNotifPackages[pkg] = appName
        }
        val combined = if (title.isNotEmpty() && !body.contains(title)) "$title $body" else body

        // Cache RemoteInput if notification supports direct inline reply
        val replyTarget = findRemoteInput(notif)
        val canReply = replyTarget != null
        if (replyTarget != null) {
            replyCache[sbn.key] = replyTarget
            if (replyCache.size > 64) {
                val firstKey = replyCache.keys.firstOrNull()
                if (firstKey != null) replyCache.remove(firstKey)
            }
        }

        // Priority 1: Korean OTP extraction ALWAYS runs BEFORE blocked-package filter
        // so blocking KakaoTalk/Toss/Bank noisy notifications never suppresses AlimTalk/app OTPs!
        val otp = KoreanOtpParser.parse(combined, appName, title)
        if (otp != null) {
            BridgeBus.sendOtp(otp, pkg, sbn.key)
            return
        }

        val prefs = SecurePrefs(applicationContext)
        if (prefs.blockedPackages.contains(pkg)) return

        // Priority 2: SMS / Messenger vs General App notification
        val isMessenger = MESSAGING_PACKAGES.contains(pkg) || canReply
        val json = ProtocolModels.buildSmsOrNotifJson(
            isSms = isMessenger,
            notifKey = sbn.key,
            packageName = pkg,
            appName = appName,
            sender = title,
            title = title,
            text = body.take(300),
            canReply = canReply
        )
        BridgeBus.sendRawJson(json)
    }

    override fun onNotificationRemoved(sbn: StatusBarNotification?) {
        if (sbn == null) return
        replyCache.remove(sbn.key)
        if (BridgeBus.isConnected) {
            BridgeBus.sendRawJson(ProtocolModels.buildDismissSyncJson(sbn.key))
        }
    }

    private fun findRemoteInput(notification: Notification): ReplyTarget? {
        val candidates = mutableListOf<Notification.Action>()
        notification.actions?.let { candidates.addAll(it) }
        try {
            Notification.WearableExtender(notification).actions?.let { candidates.addAll(it) }
        } catch (_: Exception) {}

        for (action in candidates) {
            val inputs = action.remoteInputs ?: continue
            val pi = action.actionIntent ?: continue
            for (ri in inputs) {
                if (ri.allowFreeFormInput) {
                    return ReplyTarget(pi, ri)
                }
            }
        }
        return null
    }

    private fun sanitizeNotifText(raw: String): String {
        if (raw.isEmpty()) return ""
        val sb = StringBuilder(raw.length)
        for (ch in raw) {
            if (ch == '\uFFFC' || ch == '\uFFFD') continue
            if (Character.getType(ch) == Character.FORMAT.toInt()) continue
            sb.append(ch)
        }
        return sb.toString().trim()
    }

    private fun resolveAppName(pkg: String): String {
        return try {
            val pm = applicationContext.packageManager
            val ai = pm.getApplicationInfo(pkg, 0)
            pm.getApplicationLabel(ai).toString()
        } catch (_: Exception) {
            pkg
        }
    }
}
