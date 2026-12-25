package com.phoneb.app

import android.Manifest
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import android.view.View
import android.widget.Button
import android.widget.EditText
import android.widget.TextView
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONObject
import java.text.Collator
import java.util.Locale
import java.util.concurrent.TimeUnit

class MainActivity : AppCompatActivity() {

    companion object {
        private const val GITHUB_LATEST_API = "https://api.github.com/repos/phoneb-app/phoneb/releases/latest"
        private const val WEBSITE_DOWNLOAD_FALLBACK = "https://github.com/phoneb-app/phoneb/releases/latest/download/PhoneB.apk"
    }

    private lateinit var prefs: SecurePrefs
    private lateinit var tvStatus: TextView
    private lateinit var tvDetail: TextView
    private lateinit var btnUpdateBanner: Button
    private lateinit var btnCheckUpdate: Button
    private lateinit var btnPermNotifListener: Button
    private lateinit var btnPermSms: Button
    private lateinit var btnPermCall: Button
    private lateinit var btnPermPostNotif: Button
    private lateinit var btnPermBattery: Button
    private lateinit var etManualPair: EditText

    private var latestApkDownloadUrl: String = WEBSITE_DOWNLOAD_FALLBACK
    private val statusListener: () -> Unit = { refreshUi() }

    private val qrLauncher = registerForActivityResult(ScanContract()) { result ->
        val raw = result.contents
        if (!raw.isNullOrBlank()) {
            executePairing(raw)
        }
    }

    private val permLauncher = registerForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()
    ) {
        refreshUi()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        prefs = SecurePrefs(this)

        tvStatus = findViewById(R.id.tvConnectionStatus)
        tvDetail = findViewById(R.id.tvConnectionDetail)
        btnUpdateBanner = findViewById(R.id.btnUpdateBanner)
        btnCheckUpdate = findViewById(R.id.btnCheckUpdate)
        btnPermNotifListener = findViewById(R.id.btnPermNotifListener)
        btnPermSms = findViewById(R.id.btnPermSms)
        btnPermCall = findViewById(R.id.btnPermCall)
        btnPermPostNotif = findViewById(R.id.btnPermPostNotif)
        btnPermBattery = findViewById(R.id.btnPermBattery)
        etManualPair = findViewById(R.id.etManualPair)

        btnCheckUpdate.text = "🔄 업데이트 확인 (현재 v${getCurrentVersionName()})"

        btnUpdateBanner.setOnClickListener {
            openExternalUrl(latestApkDownloadUrl)
        }

        btnCheckUpdate.setOnClickListener {
            checkGitHubRelease(silentIfLatest = false)
        }

        findViewById<Button>(R.id.btnScanQr).setOnClickListener {
            val opts = ScanOptions().apply {
                setPrompt("PC PhoneB QR 코드를 스캔하세요")
                setBeepEnabled(false)
                setOrientationLocked(true)
            }
            qrLauncher.launch(opts)
        }

        findViewById<Button>(R.id.btnSendClipboard).setOnClickListener {
            startActivity(Intent(this, ClipboardActionActivity::class.java))
        }

        findViewById<Button>(R.id.btnToggleService).setOnClickListener {
            if (!prefs.isPaired()) {
                Toast.makeText(this, "먼저 QR 스캔으로 PC와 페어링하세요.", Toast.LENGTH_SHORT).show()
                return@setOnClickListener
            }
            prefs.serviceEnabled = true
            BridgeConnectionService.startOrReconnect(this, true)
            Toast.makeText(this, "PC 재연결 시도 중...", Toast.LENGTH_SHORT).show()
        }

        findViewById<Button>(R.id.btnFilterApps).setOnClickListener {
            showBlockedAppsDialog()
        }

        findViewById<Button>(R.id.btnAppDetails).setOnClickListener {
            val i = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS).apply {
                data = Uri.fromParts("package", packageName, null)
            }
            startActivity(i)
        }

        btnPermNotifListener.setOnClickListener {
            startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
        }

        btnPermSms.setOnClickListener {
            permLauncher.launch(arrayOf(Manifest.permission.RECEIVE_SMS, Manifest.permission.READ_SMS))
        }

        btnPermCall.setOnClickListener {
            permLauncher.launch(
                arrayOf(
                    Manifest.permission.READ_PHONE_STATE,
                    Manifest.permission.READ_CALL_LOG,
                    Manifest.permission.READ_CONTACTS,
                    Manifest.permission.ANSWER_PHONE_CALLS
                )
            )
        }

        btnPermPostNotif.setOnClickListener {
            val list = mutableListOf(Manifest.permission.SEND_SMS)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                list.add(Manifest.permission.POST_NOTIFICATIONS)
            }
            permLauncher.launch(list.toTypedArray())
        }

        btnPermBattery.setOnClickListener {
            try {
                val i = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS).apply {
                    data = Uri.parse("package:$packageName")
                }
                startActivity(i)
            } catch (_: Exception) {
                startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
            }
        }

        findViewById<Button>(R.id.btnManualPair).setOnClickListener {
            val txt = etManualPair.text.toString().trim()
            if (txt.isEmpty()) {
                Toast.makeText(this, "PC QR 창의 수동 연결 정보를 붙여넣으세요.", Toast.LENGTH_SHORT).show()
            } else {
                executePairing(txt)
            }
        }

        if (prefs.isPaired() && prefs.serviceEnabled) {
            BridgeConnectionService.startOrReconnect(this, false)
        }
        checkGitHubRelease(silentIfLatest = true)
    }

    override fun onStart() {
        super.onStart()
        BridgeBus.addStatusListener(statusListener)
        refreshUi()
    }

    override fun onStop() {
        BridgeBus.removeStatusListener(statusListener)
        super.onStop()
    }

    private fun getCurrentVersionName(): String {
        return try {
            packageManager.getPackageInfo(packageName, 0).versionName ?: "1.0.0"
        } catch (_: Exception) {
            "1.0.0"
        }
    }

    private fun openExternalUrl(url: String) {
        try {
            startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)))
        } catch (_: Exception) {
            Toast.makeText(this, "브라우저를 열 수 없습니다.", Toast.LENGTH_SHORT).show()
        }
    }

    private fun checkGitHubRelease(silentIfLatest: Boolean) {
        val currentVer = getCurrentVersionName()
        CoroutineScope(Dispatchers.IO).launch {
            var remoteVer = ""
            var dlUrl = WEBSITE_DOWNLOAD_FALLBACK
            var errMsg = ""
            try {
                val client = OkHttpClient.Builder()
                    .connectTimeout(6, TimeUnit.SECONDS)
                    .readTimeout(6, TimeUnit.SECONDS)
                    .build()
                val req = Request.Builder()
                    .url(GITHUB_LATEST_API)
                    .header("User-Agent", "PhoneB-Android/$currentVer")
                    .header("Accept", "application/vnd.github+json")
                    .get()
                    .build()
                client.newCall(req).execute().use { resp ->
                    if (!resp.isSuccessful) {
                        errMsg = "HTTP ${resp.code}"
                    } else {
                        val obj = JSONObject(resp.body?.string() ?: "{}")
                        val tag = obj.optString("tag_name", "").trim()
                        remoteVer = tag.removePrefix("v").removePrefix("V")
                        val assets = obj.optJSONArray("assets")
                        if (assets != null) {
                            for (i in 0 until assets.length()) {
                                val a = assets.optJSONObject(i) ?: continue
                                val name = a.optString("name", "")
                                if (name.endsWith(".apk", ignoreCase = true)) {
                                    dlUrl = a.optString("browser_download_url", dlUrl)
                                    break
                                }
                            }
                        }
                    }
                }
            } catch (e: Exception) {
                errMsg = e.message ?: "network_error"
            }

            withContext(Dispatchers.Main) {
                if (remoteVer.isNotEmpty() && ProtocolModels.compareSemver(remoteVer, currentVer) > 0) {
                    latestApkDownloadUrl = dlUrl
                    btnUpdateBanner.text = "🆕 새 버전 v$remoteVer 출시됨 · 탭해서 APK 다운로드"
                    btnUpdateBanner.visibility = View.VISIBLE
                } else if (!silentIfLatest) {
                    val msg = if (errMsg.isEmpty()) "이미 최신 버전(v$currentVer)입니다." else "업데이트 확인 실패: $errMsg"
                    Toast.makeText(this@MainActivity, msg, Toast.LENGTH_SHORT).show()
                }
            }
        }
    }

    private fun refreshUi() {
        if (prefs.isPaired()) {
            tvStatus.text = if (BridgeBus.isConnected) "🟢 ${prefs.pcName} 연결됨 (v${getCurrentVersionName()})" else BridgeBus.statusText
            tvDetail.text = "서버: ${prefs.baseUrl.take(44)}..."
        } else {
            tvStatus.text = "⚪ 미연결 — QR 스캔으로 PC와 페어링하세요"
            tvDetail.text = "집 Wi-Fi 직결 및 Tailscale Funnel TLS 자동 지원"
        }

        val notifOk = isNotificationListenerEnabled()
        val smsOk = hasPerms(Manifest.permission.RECEIVE_SMS, Manifest.permission.READ_SMS)
        val callOk = hasPerms(
            Manifest.permission.READ_PHONE_STATE,
            Manifest.permission.READ_CALL_LOG,
            Manifest.permission.READ_CONTACTS,
            Manifest.permission.ANSWER_PHONE_CALLS
        )
        val postNotifOk = Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU ||
            hasPerms(Manifest.permission.POST_NOTIFICATIONS)
        val sendSmsOk = hasPerms(Manifest.permission.SEND_SMS)
        val batOk = isBatteryOptimizationIgnored()

        btnPermNotifListener.text = "${if (notifOk) "✅" else "⬜"} 1. 알림 접근 권한 (알림톡 OTP·앱 알림)"
        btnPermSms.text = "${if (smsOk) "✅" else "⬜"} 2. 문자(SMS) OTP 권한 (Android 15 마스킹 우회)"
        btnPermCall.text = "${if (callOk) "✅" else "⬜"} 3. 전화·연락처 권한 (발신자 표시·무음·거절)"
        btnPermPostNotif.text = "${if (postNotifOk && sendSmsOk) "✅" else "⬜"} 4. 알림 표시(${if (postNotifOk) "허용" else "필요"}) · 문자 거절 회신(${if (sendSmsOk) "허용" else "선택"})"
        btnPermBattery.text = "${if (batOk) "✅" else "⬜"} 5. 배터리 최적화 제외 (백그라운드 유지)"
    }

    private fun executePairing(rawPayload: String) {
        val parsed = ProtocolModels.parseQrPayload(rawPayload)
        if (parsed == null) {
            Toast.makeText(this, "올바른 PhoneB QR / 연결 형식이 아닙니다.", Toast.LENGTH_LONG).show()
            return
        }
        tvStatus.text = "🔄 PC와 보안 페어링 진행 중..."
        CoroutineScope(Dispatchers.IO).launch {
            val result = performPairHttp(parsed)
            withContext(Dispatchers.Main) {
                if (result.first) {
                    etManualPair.setText("")
                    Toast.makeText(this@MainActivity, "✅ PC 연결 성공!", Toast.LENGTH_SHORT).show()
                    BridgeConnectionService.startOrReconnect(this@MainActivity, true)
                    refreshUi()
                } else {
                    Toast.makeText(this@MainActivity, "페어링 실패: ${result.second}", Toast.LENGTH_LONG).show()
                    refreshUi()
                }
            }
        }
    }

    private fun performPairHttp(qr: QrPairPayload): Pair<Boolean, String> {
        val client = OkHttpClient.Builder()
            .connectTimeout(8, TimeUnit.SECONDS)
            .readTimeout(8, TimeUnit.SECONDS)
            .build()

        val bodyJson = JSONObject().apply {
            put("pair_code", qr.pairCode)
            put("device_name", "${Build.MANUFACTURER} ${Build.MODEL}".trim())
            put("app_version", getCurrentVersionName())
        }.toString()

        val urlsToTry = qr.allUrls.filter { it.isNotBlank() && ProtocolModels.isSafeBridgeUrl(it) }
        var lastErr = "연결 실패 (같은 Wi-Fi 또는 방화벽 허용 확인)"

        for (base in urlsToTry) {
            try {
                val req = Request.Builder()
                    .url("${base.trimEnd('/')}/api/pair")
                    .post(bodyJson.toRequestBody("application/json; charset=utf-8".toMediaType()))
                    .build()
                client.newCall(req).execute().use { resp ->
                    val txt = resp.body?.string() ?: ""
                    if (resp.isSuccessful) {
                        val obj = JSONObject(txt)
                        if (obj.optBoolean("ok", false)) {
                            val token = obj.optString("auth_token")
                            val secret = obj.optString("hmac_secret")
                            val pcName = obj.optString("pc_name", qr.pcName)
                            if (token.isNotEmpty() && secret.isNotEmpty()) {
                                prefs.savePairing(base, qr.directUrl, token, secret, pcName)
                                return true to "OK"
                            }
                        }
                    }
                    lastErr = "HTTP ${resp.code}"
                }
            } catch (e: Exception) {
                lastErr = e.message ?: "network_error"
            }
        }
        return false to lastErr
    }

    private fun showBlockedAppsDialog() {
        val pm = packageManager
        val launchIntent = Intent(Intent.ACTION_MAIN, null).apply { addCategory(Intent.CATEGORY_LAUNCHER) }
        val appMap = LinkedHashMap<String, String>()
        pm.queryIntentActivities(launchIntent, 0).forEach { ri ->
            val pkg = ri.activityInfo.packageName
            if (pkg != packageName && !appMap.containsKey(pkg)) {
                appMap[pkg] = ri.loadLabel(pm).toString().ifBlank { pkg }
            }
        }
        // Also merge any recently seen notification packages (e.g., apps without launcher icon)
        BridgeNotificationListener.recentNotifPackages.forEach { (pkg, label) ->
            if (pkg != packageName && !appMap.containsKey(pkg)) {
                appMap[pkg] = label.ifBlank { pkg }
            }
        }

        val blocked = prefs.blockedPackages.toMutableSet()
        val collator = Collator.getInstance(Locale.KOREAN)
        // Put already-blocked apps first, then Korean alphabetical order
        val apps = appMap.entries
            .map { it.key to it.value }
            .sortedWith(
                compareByDescending<Pair<String, String>> { blocked.contains(it.first) }
                    .thenComparator { a, b -> collator.compare(a.second, b.second) }
            )

        if (apps.isEmpty()) {
            Toast.makeText(this, "표시할 앱 목록이 없습니다.", Toast.LENGTH_SHORT).show()
            return
        }

        val labels = apps.map { "${it.second}\n(${it.first})" }.toTypedArray()
        val checked = BooleanArray(apps.size) { blocked.contains(apps[it].first) }

        AlertDialog.Builder(this)
            .setTitle("알림 숨길 앱 선택 (OTP는 유지)")
            .setMultiChoiceItems(labels, checked) { _, which, isChecked ->
                val pkg = apps[which].first
                if (isChecked) blocked.add(pkg) else blocked.remove(pkg)
            }
            .setPositiveButton("저장") { _, _ ->
                prefs.blockedPackages = blocked
                Toast.makeText(this, "차단 앱 ${blocked.size}개 저장됨 (인증번호는 유지)", Toast.LENGTH_SHORT).show()
            }
            .setNegativeButton("취소", null)
            .show()
    }

    private fun isNotificationListenerEnabled(): Boolean {
        val flat = Settings.Secure.getString(contentResolver, "enabled_notification_listeners") ?: return false
        val me = ComponentName(this, BridgeNotificationListener::class.java).flattenToString()
        return flat.contains(me) || flat.contains(packageName)
    }

    private fun hasPerms(vararg perms: String): Boolean {
        return perms.all { ContextCompat.checkSelfPermission(this, it) == PackageManager.PERMISSION_GRANTED }
    }

    private fun isBatteryOptimizationIgnored(): Boolean {
        val pm = getSystemService(Context.POWER_SERVICE) as PowerManager
        return pm.isIgnoringBatteryOptimizations(packageName)
    }
}
