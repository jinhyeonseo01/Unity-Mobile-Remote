package com.clerin.unity.remote

import android.content.Context
import android.net.wifi.WifiManager
import android.os.Build

/** Activity, control and video events arrive independently. Reconcile them on the main thread. */
internal class WifiLatency(private val acquire: () -> AutoCloseable?) {
    private var game: GameState? = null
    private var resumed = false
    private var streaming = false
    private var lock: AutoCloseable? = null

    fun update(game: GameState? = this.game, resumed: Boolean = this.resumed, streaming: Boolean = this.streaming) {
        this.game = game
        this.resumed = resumed
        this.streaming = streaming
        val wanted = resumed && streaming && game != null && game.isWireless && game.play == PlayState.PLAYING &&
            !game.viewHidden && game.error.isEmpty()
        if (wanted == (lock != null)) return
        try {
            if (wanted) {
                lock = acquire()
            } else {
                val previous = lock
                lock = null
                previous?.close()
            }
        } catch (_: RuntimeException) {
            // A missing or restricted Wi-Fi service must not interrupt playback.
        }
    }

    companion object {
        fun forPhone(context: Context) = WifiLatency {
            if (Build.VERSION.SDK_INT < 29) return@WifiLatency null
            val wifi = context.applicationContext.getSystemService(WifiManager::class.java) ?: return@WifiLatency null
            val request = wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "UnityRemote:Video")
            request.acquire()
            AutoCloseable { request.release() }
        }
    }
}
