package com.clerin.unity.remote

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.hardware.display.DisplayManager
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.view.Display

/** Tells the editor what games can ask for, and what can make the picture slower than the phone could show it. */
class PhoneSettings(private val context: Context, private val changed: () -> Unit) : ConnectivityManager.NetworkCallback() {
    private val networks = context.getSystemService(ConnectivityManager::class.java)
    private val displays = context.getSystemService(DisplayManager::class.java)
    private val power = context.getSystemService(PowerManager::class.java)
    @Volatile private var network = NONE
    @Volatile var powerSave = power.isPowerSaveMode
        private set
    @Volatile var refreshRate = currentRefreshRate()
        private set

    private val powerListener = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = readPhone()
    }

    private val displayListener = object : DisplayManager.DisplayListener {
        override fun onDisplayAdded(id: Int) = Unit
        override fun onDisplayRemoved(id: Int) = Unit
        override fun onDisplayChanged(id: Int) = readPhone()
    }

    fun start() {
        readPhone()
        networks.registerDefaultNetworkCallback(this)
        context.registerReceiver(powerListener, IntentFilter(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED))
        displays.registerDisplayListener(displayListener, Handler(Looper.getMainLooper()))
    }

    fun stop() {
        networks.unregisterNetworkCallback(this)
        context.unregisterReceiver(powerListener)
        displays.unregisterDisplayListener(displayListener)
    }

    fun message() = message(context.resources.configuration.locales[0].toLanguageTag(), network, powerSave, refreshRate)

    private fun currentRefreshRate() = displays.getDisplay(Display.DEFAULT_DISPLAY)?.refreshRate ?: 60f

    private fun readPhone() {
        val save = power.isPowerSaveMode
        val rate = currentRefreshRate()
        if (save == powerSave && rate == refreshRate) return
        powerSave = save
        refreshRate = rate
        changed()
    }

    override fun onCapabilitiesChanged(network: Network, capabilities: NetworkCapabilities) =
        set(if (capabilities.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR)) MOBILE else LOCAL)

    override fun onLost(network: Network) = set(NONE)

    private fun set(value: Int) {
        if (value == network) return
        network = value
        changed()
    }

    companion object {
        /** The order of UnityEngine.NetworkReachability. */
        private const val NONE = 0
        private const val MOBILE = 1
        private const val LOCAL = 2

        fun message(locale: String, network: Int, powerSave: Boolean, refreshRate: Float) =
            Message(Protocol.ENVIRONMENT).str(locale).u8(network).u8(if (powerSave) 1 else 0).f32(refreshRate)
    }
}
