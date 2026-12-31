package com.clerin.unity.remote

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities

/** Tells the editor the language and the kind of network, which games can ask for. */
class PhoneSettings(private val context: Context, private val changed: () -> Unit) : ConnectivityManager.NetworkCallback() {
    private val manager = context.getSystemService(ConnectivityManager::class.java)
    @Volatile private var network = NONE

    fun start() = manager.registerDefaultNetworkCallback(this)

    fun stop() = manager.unregisterNetworkCallback(this)

    fun message() = Message(Protocol.ENVIRONMENT).str(context.resources.configuration.locales[0].toLanguageTag()).u8(network)

    override fun onCapabilitiesChanged(network: Network, capabilities: NetworkCapabilities) =
        set(if (capabilities.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR)) MOBILE else LOCAL)

    override fun onLost(network: Network) = set(NONE)

    private fun set(value: Int) {
        if (value == network) return
        network = value
        changed()
    }

    /** The order of UnityEngine.NetworkReachability. */
    private companion object {
        const val NONE = 0
        const val MOBILE = 1
        const val LOCAL = 2
    }
}
