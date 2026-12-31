package com.clerin.unity.remote.companion.ui

import android.os.Build
import android.view.Window
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat

/**
 * Responsibility: centralize fullscreen/system-ui and sustained-performance toggles.
 * Inputs: activity window + fullscreen enabled flag.
 * Outputs: system bars visibility and sustained performance mode.
 * Threading: UI thread only.
 * Failure handling: vendor runtime failures are swallowed safely.
 */
object FullscreenUiController {
    fun applySystemUi(window: Window, enabled: Boolean) {
        WindowCompat.setDecorFitsSystemWindows(window, !enabled)
        val insetsController = WindowInsetsControllerCompat(window, window.decorView)
        if (enabled) {
            insetsController.systemBarsBehavior =
                WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            insetsController.hide(WindowInsetsCompat.Type.systemBars())
        } else {
            insetsController.show(WindowInsetsCompat.Type.systemBars())
        }
    }

    fun setSustainedPerformanceMode(window: Window, enabled: Boolean) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.N) {
            return
        }

        try {
            window.setSustainedPerformanceMode(enabled)
        } catch (_: Throwable) {
            // Some vendors report API support but throw at runtime.
        }
    }
}
