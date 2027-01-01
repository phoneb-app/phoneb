package com.phoneb.app

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.media.AudioAttributes
import android.media.Ringtone
import android.media.RingtoneManager
import android.net.ConnectivityManager
import android.net.Network
import android.net.Uri
import android.os.BatteryManager
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.provider.MediaStore
import android.util.Base64
import androidx.core.app.NotificationCompat
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import org.json.JSONObject
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

object BridgeBus {
    @Volatile
    var isConnected: Boolean = false
        private set

    @Volatile
    var statusText: String = "미연결"
        private set

    private var serviceRef: BridgeConnectionService? = null
    private val listeners = mutableSetOf<() -> Unit>()
    private val otpDedup = ConcurrentHashMap<String, Long>()
    private val pendingQueue = ArrayDeque<String>()

    fun attach(service: BridgeConnectionService) {
        serviceRef = service
    }

    fun detach(service: BridgeConnectionService) {
        if (serviceRef === service) serviceRef = null
    }

    fun updateState(connected: Boolean, text: String) {
        isConnected = connected
        statusText = text
        val snap = synchronized(listeners) { listeners.toList() }
        Handler(Looper.getMainLooper()).post {
            snap.forEach { it.invoke() }
        }
        if (connected) {
            flushPending()
        }
    }

    fun addStatusListener(cb: () -> Unit) {
        synchronized(listeners) { listeners.add(cb) }
    }

    fun removeStatusListener(cb: () -> Unit) {
        synchronized(listeners) { listeners.remove(cb) }
    }

    fun shouldSkipDuplicateOtp(code: String): Boolean {
        val now = System.currentTimeMillis()
        val prev = otpDedup[code]
        if (prev != null && (now - prev) < 5000L) return true
        otpDedup[code] = now
        if (otpDedup.size > 32) {
            otpDedup.entries.removeIf { (now - it.value) > 30_000L }
        }
        return false
    }

    fun sendOtp(otp: OtpMatch, packageName: String, notifKey: String = ""): Boolean {
        if (shouldSkipDuplicateOtp(otp.code)) return false
        val json = ProtocolModels.buildOtpJson(UUID.randomUUID().toString(), otp, packageName, notifKey)
        return sendRawJson(json)
    }

    fun sendRawJson(json: String): Boolean {
        val svc = serviceRef
        if (svc != null && svc.sendWebSocketText(json)) {
            return true
        }
        synchronized(pendingQueue) {
            if (pendingQueue.size >= 16) pendingQueue.removeFirst()
            pendingQueue.addLast(json)
        }
        return false
    }

    private fun flushPending() {
        val svc = serviceRef ?: return
        val items = synchronized(pendingQueue) {
            val copy = pendingQueue.toList()
            pendingQueue.clear()
            copy
        }
        for (item in items) {
            svc.sendWebSocketText(item)
        }
    }
}

class BridgeConnectionService : Service() {

    companion object {
        const val CHANNEL_BRIDGE = "pb_bridge_service"
        const val CHANNEL_ALERTS = "pb_bridge_alerts"
        const val NOTIF_ID_SERVICE = 3910
        const val NOTIF_ID_RING = 3911
        const val NOTIF_ID_HANDOFF = 3912
        const val NOTIF_ID_IMAGE = 3913
        const val NOTIF_ID_FILE = 3940

        const val ACTION_START = "com.phoneb.app.START"
        const val ACTION_RECONNECT = "com.phoneb.app.RECONNECT"
        const val ACTION_STOP_RING = "com.phoneb.app.STOP_RING"

        fun startOrReconnect(context: Context, forceReconnect: Boolean = false) {
            val intent = Intent(context, BridgeConnectionService::class.java).apply {
                action = if (forceReconnect) ACTION_RECONNECT else ACTION_START
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                context.startForegroundService(intent)
            } else {
                context.startService(intent)
            }
        }
    }

    private lateinit var prefs: SecurePrefs
    private val mainHandler = Handler(Looper.getMainLooper())
    private val okHttp = OkHttpClient.Builder()
        .connectTimeout(12, TimeUnit.SECONDS)
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .pingInterval(55, TimeUnit.SECONDS)
        .build()

    @Volatile
    private var webSocket: WebSocket? = null
    private var reconnectDelayMs = 2000L
    private var reconnectAttempt = 0
    private var lastBatteryPct = -1
    private var lastCharging = false
    private var activeRingtone: Ringtone? = null
    private var networkCallback: ConnectivityManager.NetworkCallback? = null

    private val reconnectRunnable = Runnable { connectWebSocket() }
    private val appPingRunnable = object : Runnable {
        override fun run() {
            if (webSocket != null && BridgeBus.isConnected) {
                sendWebSocketText(JSONObject().apply {
                    put("type", "ping")
                    put("ts", System.currentTimeMillis())
                }.toString())
                mainHandler.postDelayed(this, 60_000L)
            }
        }
    }

    private val batteryReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            if (intent == null) return
            val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
            val scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1)
            val pct = if (level >= 0) (level * 100) / scale else -1
            val status = intent.getIntExtra(BatteryManager.EXTRA_STATUS, -1)
            val charging = status == BatteryManager.BATTERY_STATUS_CHARGING ||
                status == BatteryManager.BATTERY_STATUS_FULL
            if (pct >= 0 && (pct != lastBatteryPct || charging != lastCharging)) {
                lastBatteryPct = pct
                lastCharging = charging
                if (BridgeBus.isConnected) {
                    sendWebSocketText(ProtocolModels.buildBatteryJson(pct, charging))
                }
            }
        }
    }

    override fun onCreate() {
        super.onCreate()
        prefs = SecurePrefs(this)
        BridgeBus.attach(this)
        createNotificationChannels()
        startForegroundCompat(buildStatusNotification("연결 준비 중..."))
        registerBatteryMonitor()
        registerNetworkMonitor()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_STOP_RING -> {
                stopRingPhone()
                return START_STICKY
            }
            ACTION_RECONNECT -> {
                reconnectDelayMs = 2000L
                closeSocket()
                connectWebSocket()
                return START_STICKY
            }
        }
        if (webSocket == null) {
            connectWebSocket()
        }
        return START_STICKY
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onDestroy() {
        mainHandler.removeCallbacksAndMessages(null)
        stopRingPhone()
        unregisterNetworkMonitor()
        try { unregisterReceiver(batteryReceiver) } catch (_: Exception) {}
        closeSocket()
        BridgeBus.updateState(false, "서비스 중지됨")
        BridgeBus.detach(this)
        super.onDestroy()
    }

    fun sendWebSocketText(text: String): Boolean {
        val ws = webSocket ?: return false
        return try {
            ws.send(text)
        } catch (_: Exception) {
            false
        }
    }

    private fun connectWebSocket() {
        mainHandler.removeCallbacks(reconnectRunnable)
        if (!prefs.isPaired() || !prefs.serviceEnabled) {
            BridgeBus.updateState(false, "미연결 (QR 페어링 필요)")
            updateNotification("미연결 — 앱에서 QR로 연결하세요")
            return
        }

        val primaryUrl = prefs.baseUrl
        val fallbackUrl = prefs.directUrl
        val baseUrl = if (
            reconnectAttempt % 2 == 1 &&
            fallbackUrl.isNotBlank() &&
            fallbackUrl != primaryUrl &&
            ProtocolModels.isSafeBridgeUrl(fallbackUrl)
        ) {
            fallbackUrl
        } else {
            primaryUrl
        }
        reconnectAttempt++
        if (!ProtocolModels.isSafeBridgeUrl(baseUrl)) {
            BridgeBus.updateState(false, "안전하지 않은 서버 주소")
            return
        }

        closeSocket()
        val wsUrl = ProtocolModels.toWsPhoneUrl(baseUrl)
        val tsSec = System.currentTimeMillis() / 1000L
        val sig = ProtocolModels.signPhoneWsUpgrade(prefs.hmacSecret, tsSec, prefs.authToken)

        BridgeBus.updateState(false, "PC 연결 중...")
        updateNotification("${prefs.pcName} 연결 중...")

        val req = Request.Builder()
            .url(wsUrl)
            .header("Authorization", "Bearer ${prefs.authToken}")
            .header("X-PB-Timestamp", tsSec.toString())
            .header("X-PB-Signature", sig)
            .build()

        webSocket = okHttp.newWebSocket(req, object : WebSocketListener() {
            override fun onOpen(ws: WebSocket, response: Response) {
                if (webSocket !== ws) return
                reconnectDelayMs = 2000L
                reconnectAttempt = 0
                BridgeBus.updateState(true, "🟢 ${prefs.pcName} 연결됨")
                updateNotification("🟢 ${prefs.pcName} 연결됨")

                val deviceName = "${Build.MANUFACTURER} ${Build.MODEL}".trim()
                val appVer = try {
                    packageManager.getPackageInfo(packageName, 0).versionName ?: "1.0.0"
                } catch (_: Exception) {
                    "1.0.0"
                }
                ws.send(ProtocolModels.buildHelloJson(deviceName, appVer, lastBatteryPct, lastCharging))
                mainHandler.removeCallbacks(appPingRunnable)
                mainHandler.postDelayed(appPingRunnable, 60_000L)
            }

            override fun onMessage(ws: WebSocket, text: String) {
                if (webSocket !== ws) return
                handleServerCommand(text)
            }

            override fun onClosed(ws: WebSocket, code: Int, reason: String) {
                if (webSocket !== ws) return
                webSocket = null
                mainHandler.removeCallbacks(appPingRunnable)
                BridgeBus.updateState(false, "연결 종료 ($reason) — 재연결 대기")
                updateNotification("⚪ PC 재연결 대기 중...")
                scheduleReconnect()
            }

            override fun onFailure(ws: WebSocket, t: Throwable, response: Response?) {
                if (webSocket !== ws) return
                webSocket = null
                mainHandler.removeCallbacks(appPingRunnable)
                val code = response?.code ?: 0
                val label = if (code == 401 || code == 403) {
                    "인증 거부($code) — PC에서 QR 재연결 필요"
                } else {
                    "⚪ 오프라인 (${reconnectDelayMs / 1000}초 후 재시도)"
                }
                BridgeBus.updateState(false, label)
                updateNotification(label)
                if (code != 401 && code != 403) {
                    scheduleReconnect()
                }
            }
        })
    }

    private fun scheduleReconnect() {
        if (!prefs.isPaired() || !prefs.serviceEnabled) return
        mainHandler.removeCallbacks(reconnectRunnable)
        val delay = reconnectDelayMs
        reconnectDelayMs = (reconnectDelayMs * 2).coerceAtMost(30_000L)
        mainHandler.postDelayed(reconnectRunnable, delay)
    }

    private fun closeSocket() {
        val old = webSocket
        webSocket = null
        mainHandler.removeCallbacks(appPingRunnable)
        try { old?.close(1000, "reconnect") } catch (_: Exception) {}
    }

    private fun handleServerCommand(raw: String) {
        val obj = try { JSONObject(raw) } catch (_: Exception) { return }
        when (obj.optString("type")) {
            "pong" -> Unit
            "reply_action" -> {
                val actionId = obj.optString("action_id")
                val key = obj.optString("notif_key")
                val text = obj.optString("text")
                val ok = BridgeNotificationListener.sendRemoteReply(applicationContext, key, text)
                sendWebSocketText(ProtocolModels.buildActionResultJson(actionId, ok, if (ok) "sent" else "reply_unavailable"))
            }
            "dismiss_sync" -> {
                val key = obj.optString("notif_key")
                BridgeNotificationListener.cancelByKey(key)
            }
            "call_action" -> {
                val actionId = obj.optString("action_id")
                val cmd = obj.optString("command")
                val number = obj.optString("number")
                val smsText = obj.optString("sms_text", "잠시 후 연락드릴게요")
                val result = CallHelper.executeAction(applicationContext, cmd, number, smsText)
                sendWebSocketText(ProtocolModels.buildActionResultJson(actionId, result.first, result.second))
            }
            "clipboard_sync" -> {
                val kind = obj.optString("kind")
                if (kind == "text") {
                    val txt = obj.optString("text")
                    if (txt.isNotEmpty()) {
                        mainHandler.post {
                            try {
                                val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                                cm.setPrimaryClip(ClipData.newPlainText("PhoneB", txt))
                            } catch (_: Exception) {}
                        }
                    }
                } else if (kind == "image") {
                    val b64 = obj.optString("image_b64")
                    val mime = obj.optString("mime", "image/png")
                    if (b64.isNotEmpty()) {
                        Thread {
                            saveIncomingImageToGallery("pc_clip_${System.currentTimeMillis()}.png", mime, b64)
                        }.start()
                    }
                }
            }
            "share_file" -> {
                val filename = obj.optString("filename", "pc_file_${System.currentTimeMillis()}")
                val mime = obj.optString("mime", "application/octet-stream")
                val dataB64 = obj.optString("data_b64")
                if (dataB64.isNotEmpty()) {
                    Thread {
                        if (ProtocolModels.isImageFile(filename, mime)) {
                            saveIncomingImageToGallery(filename, mime, dataB64)
                        } else {
                            saveIncomingFileToDownloads(filename, mime, dataB64)
                        }
                    }.start()
                }
            }
            "handoff_url" -> {
                val url = obj.optString("url")
                val title = obj.optString("title", "PC에서 보낸 링크")
                if (url.startsWith("http://") || url.startsWith("https://")) {
                    openOrNotifyHandoffUrl(url, title)
                }
            }
            "ring_phone" -> {
                val sec = obj.optInt("duration_sec", 5).coerceIn(2, 30)
                startRingPhone(sec)
            }
            "stop_ring" -> {
                stopRingPhone()
            }
        }
    }

    private fun saveIncomingImageToGallery(filename: String, mime: String, dataB64: String) {
        try {
            val bytes = Base64.decode(dataB64, Base64.DEFAULT)
            if (bytes.isEmpty() || bytes.size > 20 * 1024 * 1024) return

            val safeName = filename.substringAfterLast('/').substringAfterLast('\\')
                .ifBlank { "pc_image_${System.currentTimeMillis()}.png" }
            val resolvedMime = if (mime.startsWith("image/")) mime else "image/png"

            val values = ContentValues().apply {
                put(MediaStore.Images.Media.DISPLAY_NAME, safeName)
                put(MediaStore.Images.Media.MIME_TYPE, resolvedMime)
                put(MediaStore.Images.Media.RELATIVE_PATH, "${Environment.DIRECTORY_PICTURES}/PhoneB")
                put(MediaStore.Images.Media.IS_PENDING, 1)
            }

            val resolver = contentResolver
            val uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values) ?: return
            try {
                resolver.openOutputStream(uri)?.use { out ->
                    out.write(bytes)
                    out.flush()
                }
                val doneValues = ContentValues().apply {
                    put(MediaStore.Images.Media.IS_PENDING, 0)
                }
                resolver.update(uri, doneValues, null, null)
            } catch (e: Exception) {
                try { resolver.delete(uri, null, null) } catch (_: Exception) {}
                return
            }

            // Decode lightweight preview thumbnail for BigPicture notification
            val thumb = decodeSafePreviewBitmap(bytes, 720)
            val viewIntent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, resolvedMime)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            val pi = PendingIntent.getActivity(
                this,
                (System.currentTimeMillis() and 0x7FFF).toInt(),
                viewIntent,
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )

            val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            val builder = NotificationCompat.Builder(this, CHANNEL_ALERTS)
                .setSmallIcon(R.drawable.ic_notif_pb)
                .setContentTitle("🖼️ PC에서 이미지 도착")
                .setContentText("$safeName · 갤러리(PhoneB)에 저장됨")
                .setAutoCancel(true)
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setContentIntent(pi)
            if (thumb != null) {
                builder.setLargeIcon(thumb)
                builder.setStyle(
                    NotificationCompat.BigPictureStyle()
                        .bigPicture(thumb)
                        .bigLargeIcon(null as Bitmap?)
                )
            }
            nm.notify(NOTIF_ID_IMAGE + ((System.currentTimeMillis() / 100L) % 20L).toInt(), builder.build())
        } catch (_: Exception) {}
    }

    private fun saveIncomingFileToDownloads(filename: String, mime: String, dataB64: String) {
        try {
            val bytes = Base64.decode(dataB64, Base64.DEFAULT)
            if (bytes.isEmpty() || bytes.size > 20 * 1024 * 1024) return

            val safeName = filename.substringAfterLast('/').substringAfterLast('\\')
                .ifBlank { "pc_file_${System.currentTimeMillis()}" }
            val resolvedMime = if (mime.isNotBlank() && mime != "application/octet-stream") {
                mime
            } else {
                ProtocolModels.guessMimeType(safeName)
            }

            val values = ContentValues().apply {
                put(MediaStore.Downloads.DISPLAY_NAME, safeName)
                put(MediaStore.Downloads.MIME_TYPE, resolvedMime)
                put(MediaStore.Downloads.RELATIVE_PATH, "${Environment.DIRECTORY_DOWNLOADS}/PhoneB")
                put(MediaStore.Downloads.IS_PENDING, 1)
            }

            val resolver = contentResolver
            val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values) ?: return
            try {
                resolver.openOutputStream(uri)?.use { out ->
                    out.write(bytes)
                    out.flush()
                }
                val doneValues = ContentValues().apply {
                    put(MediaStore.Downloads.IS_PENDING, 0)
                }
                resolver.update(uri, doneValues, null, null)
            } catch (e: Exception) {
                try { resolver.delete(uri, null, null) } catch (_: Exception) {}
                return
            }

            val viewIntent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, resolvedMime)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            val pi = PendingIntent.getActivity(
                this,
                (System.currentTimeMillis() and 0x7FFF).toInt(),
                viewIntent,
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )

            val sizeStr = if (bytes.size >= 1024 * 1024) {
                String.format("%.1f MB", bytes.size / (1024.0 * 1024.0))
            } else {
                "${(bytes.size / 1024).coerceAtLeast(1)} KB"
            }
            val titlePrefix = when {
                resolvedMime.startsWith("video/") -> "🎬 PC에서 영상 도착"
                resolvedMime.startsWith("audio/") -> "🎵 PC에서 오디오 도착"
                resolvedMime == "application/pdf" || resolvedMime.startsWith("text/") -> "📄 PC에서 문서 도착"
                resolvedMime.contains("zip") || resolvedMime.contains("7z") || resolvedMime.contains("rar") -> "📦 PC에서 압축파일 도착"
                else -> "📁 PC에서 파일 도착"
            }

            val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            val notif = NotificationCompat.Builder(this, CHANNEL_ALERTS)
                .setSmallIcon(R.drawable.ic_notif_pb)
                .setContentTitle(titlePrefix)
                .setContentText("$safeName ($sizeStr) · 다운로드(PhoneB)에 저장됨")
                .setAutoCancel(true)
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setContentIntent(pi)
                .build()
            nm.notify(NOTIF_ID_FILE + ((System.currentTimeMillis() / 100L) % 20L).toInt(), notif)
        } catch (_: Exception) {}
    }

    private fun decodeSafePreviewBitmap(bytes: ByteArray, maxDim: Int): Bitmap? {
        return try {
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
            var sample = 1
            while ((bounds.outWidth / sample) > maxDim || (bounds.outHeight / sample) > maxDim) {
                sample *= 2
            }
            val opts = BitmapFactory.Options().apply { inSampleSize = sample }
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, opts)
        } catch (_: Exception) {
            null
        }
    }

    private fun openOrNotifyHandoffUrl(url: String, title: String) {
        val viewIntent = Intent(Intent.ACTION_VIEW, Uri.parse(url)).apply {
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        val pi = PendingIntent.getActivity(
            this, 3912, viewIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        val notif = NotificationCompat.Builder(this, CHANNEL_ALERTS)
            .setSmallIcon(R.drawable.ic_notif_pb)
            .setContentTitle("🔗 $title")
            .setContentText(url)
            .setAutoCancel(true)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setContentIntent(pi)
            .build()
        nm.notify(NOTIF_ID_HANDOFF, notif)
        try {
            startActivity(viewIntent)
        } catch (_: Exception) {
            // Android 14/15 background activity launch restriction: notification click opens it immediately
        }
    }

    private fun startRingPhone(durationSec: Int) {
        stopRingPhone()
        mainHandler.post {
            try {
                val alarmUri = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
                    ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
                val rt = RingtoneManager.getRingtone(applicationContext, alarmUri)
                rt.audioAttributes = AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_ALARM)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build()
                rt.play()
                activeRingtone = rt

                // Vibrate alongside alarm ringtone
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    val vm = getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as VibratorManager
                    vm.defaultVibrator.vibrate(VibrationEffect.createOneShot(1200, VibrationEffect.DEFAULT_AMPLITUDE))
                } else {
                    @Suppress("DEPRECATION")
                    val vib = getSystemService(Context.VIBRATOR_SERVICE) as Vibrator
                    vib.vibrate(VibrationEffect.createOneShot(1200, VibrationEffect.DEFAULT_AMPLITUDE))
                }

                val stopIntent = Intent(this, BridgeConnectionService::class.java).apply { action = ACTION_STOP_RING }
                val stopPi = PendingIntent.getService(
                    this, 3911, stopIntent,
                    PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
                )
                val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                val notif = NotificationCompat.Builder(this, CHANNEL_ALERTS)
                    .setSmallIcon(R.drawable.ic_notif_pb)
                    .setContentTitle("🔊 내 폰 찾기 울리는 중")
                    .setContentText("PC에서 내 폰 찾기 신호를 보냈습니다.")
                    .setPriority(NotificationCompat.PRIORITY_HIGH)
                    .setAutoCancel(true)
                    .addAction(0, "벨소리 중지", stopPi)
                    .setContentIntent(stopPi)
                    .build()
                nm.notify(NOTIF_ID_RING, notif)

                mainHandler.postDelayed({ stopRingPhone() }, durationSec * 1000L)
            } catch (_: Exception) {}
        }
    }

    private fun stopRingPhone() {
        mainHandler.post {
            try { activeRingtone?.stop() } catch (_: Exception) {}
            activeRingtone = null
            try {
                val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                nm.cancel(NOTIF_ID_RING)
            } catch (_: Exception) {}
        }
    }

    private fun registerBatteryMonitor() {
        val filter = IntentFilter(Intent.ACTION_BATTERY_CHANGED)
        val sticky = registerReceiver(batteryReceiver, filter)
        if (sticky != null) {
            batteryReceiver.onReceive(this, sticky)
        }
    }

    private fun registerNetworkMonitor() {
        try {
            val cm = getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
            val cb = object : ConnectivityManager.NetworkCallback() {
                override fun onAvailable(network: Network) {
                    if (!BridgeBus.isConnected && prefs.isPaired() && prefs.serviceEnabled) {
                        reconnectDelayMs = 2000L
                        mainHandler.postDelayed({ connectWebSocket() }, 1000L)
                    }
                }
            }
            networkCallback = cb
            cm.registerDefaultNetworkCallback(cb)
        } catch (_: Exception) {}
    }

    private fun unregisterNetworkMonitor() {
        val cb = networkCallback ?: return
        networkCallback = null
        try {
            val cm = getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
            cm.unregisterNetworkCallback(cb)
        } catch (_: Exception) {}
    }

    private fun createNotificationChannels() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            val chBridge = NotificationChannel(
                CHANNEL_BRIDGE, "PhoneB 연결 상태", NotificationManager.IMPORTANCE_LOW
            ).apply {
                setShowBadge(false)
            }
            val chAlerts = NotificationChannel(
                CHANNEL_ALERTS, "PhoneB 링크·내 폰 찾기", NotificationManager.IMPORTANCE_HIGH
            )
            nm.createNotificationChannel(chBridge)
            nm.createNotificationChannel(chAlerts)
        }
    }

    private fun buildStatusNotification(status: String): Notification {
        val openMainPi = PendingIntent.getActivity(
            this, 1, Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val clipIntent = Intent(this, ClipboardActionActivity::class.java).apply {
            addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        }
        val clipPi = PendingIntent.getActivity(
            this, 2, clipIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        return NotificationCompat.Builder(this, CHANNEL_BRIDGE)
            .setSmallIcon(R.drawable.ic_notif_pb)
            .setContentTitle("PhoneB")
            .setContentText(status)
            .setOngoing(true)
            .setSilent(true)
            .setContentIntent(openMainPi)
            .addAction(0, "📋 PC로 복사", clipPi)
            .build()
    }

    private fun updateNotification(status: String) {
        try {
            val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            nm.notify(NOTIF_ID_SERVICE, buildStatusNotification(status))
        } catch (_: Exception) {}
    }

    private fun startForegroundCompat(notification: Notification) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            startForeground(NOTIF_ID_SERVICE, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(NOTIF_ID_SERVICE, notification)
        }
    }
}
