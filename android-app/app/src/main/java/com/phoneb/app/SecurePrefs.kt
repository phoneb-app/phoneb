package com.phoneb.app

import android.content.Context
import android.content.SharedPreferences
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey

class SecurePrefs(context: Context) {
    private val prefs: SharedPreferences = createEncryptedPrefs(context.applicationContext)

    private fun createEncryptedPrefs(ctx: Context): SharedPreferences {
        return try {
            val masterKey = MasterKey.Builder(ctx)
                .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
                .build()
            EncryptedSharedPreferences.create(
                ctx,
                "phoneb_secure_prefs",
                masterKey,
                EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM
            )
        } catch (_: Exception) {
            // Fallback only if Keystore corrupted on device reset
            ctx.getSharedPreferences("phoneb_fallback_prefs", Context.MODE_PRIVATE)
        }
    }

    var baseUrl: String
        get() = prefs.getString("base_url", "") ?: ""
        set(value) = prefs.edit().putString("base_url", value.trim()).apply()

    var directUrl: String
        get() = prefs.getString("direct_url", "") ?: ""
        set(value) = prefs.edit().putString("direct_url", value.trim()).apply()

    var authToken: String
        get() = prefs.getString("auth_token", "") ?: ""
        set(value) = prefs.edit().putString("auth_token", value.trim()).apply()

    var hmacSecret: String
        get() = prefs.getString("hmac_secret", "") ?: ""
        set(value) = prefs.edit().putString("hmac_secret", value.trim()).apply()

    var pcName: String
        get() = prefs.getString("pc_name", "Windows PC") ?: "Windows PC"
        set(value) = prefs.edit().putString("pc_name", value).apply()

    var serviceEnabled: Boolean
        get() = prefs.getBoolean("service_enabled", true)
        set(value) = prefs.edit().putBoolean("service_enabled", value).apply()

    var blockedPackages: Set<String>
        get() = prefs.getStringSet("blocked_packages", emptySet())?.toSet() ?: emptySet()
        set(value) = prefs.edit().putStringSet("blocked_packages", value).apply()

    fun isPaired(): Boolean {
        return baseUrl.isNotEmpty() && authToken.isNotEmpty() && hmacSecret.isNotEmpty()
    }

    fun savePairing(url: String, direct: String, token: String, secret: String, pc: String) {
        prefs.edit()
            .putString("base_url", url.trim())
            .putString("direct_url", direct.trim())
            .putString("auth_token", token.trim())
            .putString("hmac_secret", secret.trim())
            .putString("pc_name", pc)
            .putBoolean("service_enabled", true)
            .apply()
    }

    fun clearPairing() {
        prefs.edit()
            .remove("auth_token")
            .remove("hmac_secret")
            .apply()
    }
}
