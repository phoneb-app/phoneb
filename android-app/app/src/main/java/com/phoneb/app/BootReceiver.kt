package com.phoneb.app

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context?, intent: Intent?) {
        if (context == null || intent?.action != Intent.ACTION_BOOT_COMPLETED) return
        val prefs = SecurePrefs(context)
        if (prefs.isPaired() && prefs.serviceEnabled) {
            BridgeConnectionService.startOrReconnect(context, false)
        }
    }
}
