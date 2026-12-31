package com.clerin.unity.remote.companion.ui

import android.content.pm.ActivityInfo
import android.content.res.Configuration
import android.os.Build
import android.os.SystemClock
import android.util.DisplayMetrics
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.ViewGroup
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.LinearLayout
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.CompanionAppConfig
import com.clerin.unity.remote.companion.R

internal enum class CompanionFullscreenMode {
    PORTRAIT,
    LANDSCAPE
}

internal class CompanionFullscreenController(
    private val activity: AppCompatActivity,
    private val rootLayout: LinearLayout,
    private val topPanel: LinearLayout,
    private val videoContainer: FrameLayout,
    private val overlayLayer: FrameLayout,
    private val quickActionOverlayController: QuickActionOverlayController,
    private val floatingAnchorController: CompanionFloatingAnchorController,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal data class Config(
        val uiPrefsName: String = CompanionAppConfig.Preferences.uiPrefsName,
        val lastFullscreenModeKey: String = CompanionAppConfig.Preferences.lastFullscreenModeKey,
        val configChangeHelloRefreshDelayMs: Long = CompanionAppConfig.Timing.configChangeHelloRefreshDelayMs,
        val fullscreenOrientationApplyTimeoutMs: Long =
            CompanionAppConfig.Timing.fullscreenOrientationApplyTimeoutMs,
        val hiddenOverlayBackExitDoubleTapWindowMs: Long =
            CompanionAppConfig.Timing.hiddenOverlayBackExitDoubleTapWindowMs
    )

    internal interface Callbacks {
        fun updateStatus(message: String)
        fun isInputReady(): Boolean
        fun sendBackKeyToHost()
        fun sendKeyboardFrameToHost(event: KeyEvent)
        fun onFullscreenRenderProfileChanged(enabled: Boolean)
        fun onFullscreenStateChanged(enabled: Boolean)
        fun applyCurrentNonFullscreenBaseline()
        fun onVerbose(message: String)
        fun onHelloRefreshRequested(delayMs: Long, sendImmediately: Boolean)
    }

    private var isFullscreen = false
    private var pendingFullscreenMode: CompanionFullscreenMode? = null
    private var preferredStreamingMode = resolveFullscreenModeForCurrentOrientation()
    private var lastHiddenOverlayBackUpRealtimeMs = 0L
    private var pendingHiddenOverlayBackExit = false
    private var displayTransitionToken = 0L
    private var pendingDisplayTransition = false
    private var pendingDisplayTransitionReason: String? = null
    private var pendingDisplayTransitionSignature: String? = null
    private var pendingDisplayTransitionStartedRealtimeMs = 0L
    private var lastRequestedHelloDisplaySignature = captureDisplaySignature()
    private var lastSettledDisplaySignature = lastRequestedHelloDisplaySignature

    private val topPanelContainer: View = (topPanel.parent as? View) ?: topPanel

    private val enterFullscreenButton: ImageButton = ImageButton(activity).apply {
        setImageResource(R.drawable.ic_overlay_fullscreen_24)
        setBackgroundResource(R.drawable.bg_quick_action_anchor)
        setColorFilter(android.graphics.Color.WHITE)
        contentDescription = activity.getString(R.string.action_fullscreen_enter_content_desc)
        scaleType = ImageView.ScaleType.CENTER
        setOnClickListener { showModePicker() }
    }

    init {
        overlayLayer.addView(
            enterFullscreenButton,
            FrameLayout.LayoutParams(56.dp(), 56.dp(), Gravity.CENTER)
        )
        ensurePreferenceDefaults()
    }

    fun isFullscreen(): Boolean = isFullscreen

    fun preferredStreamingMode(): CompanionFullscreenMode = preferredStreamingMode

    fun showModePicker() {
        if (isFullscreen) {
            return
        }

        val lastMode = readLastFullscreenMode()
        val lastModeLabel = activity.getString(
            if (lastMode == CompanionFullscreenMode.PORTRAIT) {
                R.string.label_orientation_portrait_title
            } else {
                R.string.label_orientation_landscape_title
            }
        )
        val labels = arrayOf(
            activity.getString(R.string.dialog_fullscreen_option_portrait),
            activity.getString(R.string.dialog_fullscreen_option_landscape)
        )
        AlertDialog.Builder(activity)
            .setTitle(activity.getString(R.string.dialog_fullscreen_title, lastModeLabel))
            .setItems(labels) { _, which ->
                val mode =
                    if (which == 0) CompanionFullscreenMode.PORTRAIT else CompanionFullscreenMode.LANDSCAPE
                persistLastFullscreenMode(mode)
                enterFullscreen(mode)
            }
            .setNegativeButton(R.string.action_cancel, null)
            .show()
    }

    fun exitFullscreen() {
        exitFullscreenInternal(trackDisplayTransition = true)
    }

    internal fun exitFullscreenForTeardown() {
        exitFullscreenInternal(trackDisplayTransition = false)
    }

    private fun exitFullscreenInternal(trackDisplayTransition: Boolean) {
        if (!isFullscreen) {
            if (!trackDisplayTransition) {
                cancelPendingDisplayTransition()
            }
            return
        }

        if (trackDisplayTransition) {
            beginDisplayTransition(reason = "fullscreen_exit", targetSignature = null)
        } else {
            cancelPendingDisplayTransition()
        }
        resetHiddenOverlayBackExitState()
        pendingFullscreenMode = null
        isFullscreen = false
        floatingAnchorController.closeMenu()
        quickActionOverlayController.onFullscreenExited()
        floatingAnchorController.hide()

        enterFullscreenButton.visibility = View.VISIBLE
        callbacks.applyCurrentNonFullscreenBaseline()

        applySystemUi(enabled = false)
        activity.window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        setSustainedPerformanceMode(enabled = false)
        activity.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
        preferredStreamingMode = resolveFullscreenModeForCurrentOrientation()
        callbacks.onFullscreenRenderProfileChanged(false)
        callbacks.onFullscreenStateChanged(false)
        if (trackDisplayTransition) {
            scheduleDisplayTransitionSettle(
                delayMs = maxOf(
                    config.configChangeHelloRefreshDelayMs,
                    config.fullscreenOrientationApplyTimeoutMs
                ),
                settleReason = "fullscreen_exit"
            )
        }
    }

    fun onConfigurationChanged() {
        val wasPendingFullscreenEntry = pendingFullscreenMode != null && !isFullscreen
        completePendingFullscreenEntry(force = false)
        if (!isFullscreen && pendingFullscreenMode == null) {
            preferredStreamingMode = resolveFullscreenModeForCurrentOrientation()
        }

        val settledSignature = captureDisplaySignature()
        if (pendingDisplayTransition) {
            val settleImmediately =
                !pendingDisplayTransitionSignature.isNullOrBlank() &&
                    pendingDisplayTransitionSignature == settledSignature
            pendingDisplayTransitionSignature = settledSignature
            scheduleDisplayTransitionSettle(
                delayMs = if (settleImmediately) 0L else config.configChangeHelloRefreshDelayMs,
                settleReason = "config_changed"
            )
        } else if (!wasPendingFullscreenEntry || isFullscreen) {
            beginDisplayTransition(reason = "config_changed", targetSignature = settledSignature)
            scheduleDisplayTransitionSettle(
                delayMs = config.configChangeHelloRefreshDelayMs,
                settleReason = "config_changed"
            )
        }

        overlayLayer.post { floatingAnchorController.onOverlayLayoutChanged() }
        if (isFullscreen) {
            applySystemUi(enabled = true)
        }
        callbacks.onFullscreenRenderProfileChanged(isFullscreen)
    }

    fun onWindowFocusChanged(hasFocus: Boolean) {
        if (hasFocus && isFullscreen) {
            applySystemUi(enabled = true)
        }
    }

    fun handleSystemBack(): Boolean {
        if (!isFullscreen) {
            return false
        }

        val overlayHidden = quickActionOverlayController.isOverlayHiddenUntilFullscreenExitActive()
        val nowRealtimeMs = SystemClock.elapsedRealtime()

        if (overlayHidden && isHiddenOverlayBackDoubleTapWindow(nowRealtimeMs)) {
            resetHiddenOverlayBackExitState()
            exitFullscreen()
            return true
        }

        if (overlayHidden) {
            lastHiddenOverlayBackUpRealtimeMs = nowRealtimeMs
            pendingHiddenOverlayBackExit = false
            callbacks.updateStatus(activity.getString(R.string.status_fullscreen_back_again))
        } else {
            resetHiddenOverlayBackExitState()
        }

        if (callbacks.isInputReady()) {
            callbacks.sendBackKeyToHost()
        }
        return true
    }

    fun handleBackKeyEvent(event: KeyEvent): Boolean {
        val overlayHidden = quickActionOverlayController.isOverlayHiddenUntilFullscreenExitActive()
        when (event.action) {
            KeyEvent.ACTION_DOWN -> {
                if (overlayHidden && isHiddenOverlayBackDoubleTapWindow(SystemClock.elapsedRealtime())) {
                    pendingHiddenOverlayBackExit = true
                    return true
                }
            }

            KeyEvent.ACTION_UP -> {
                if (overlayHidden) {
                    val nowRealtimeMs = SystemClock.elapsedRealtime()
                    if (pendingHiddenOverlayBackExit || isHiddenOverlayBackDoubleTapWindow(nowRealtimeMs)) {
                        resetHiddenOverlayBackExitState()
                        exitFullscreen()
                        return true
                    }

                    lastHiddenOverlayBackUpRealtimeMs = nowRealtimeMs
                    callbacks.updateStatus(activity.getString(R.string.status_fullscreen_back_again))
                } else {
                    resetHiddenOverlayBackExitState()
                }
            }

            else -> {
                pendingHiddenOverlayBackExit = false
            }
        }

        if (callbacks.isInputReady()) {
            callbacks.sendKeyboardFrameToHost(event)
            return true
        }

        return true
    }

    private fun enterFullscreen(mode: CompanionFullscreenMode) {
        if (isFullscreen || pendingFullscreenMode != null) {
            return
        }

        floatingAnchorController.closeMenu()
        pendingFullscreenMode = mode
        preferredStreamingMode = mode
        beginDisplayTransition(
            reason = "fullscreen_enter_${mode.name.lowercase()}",
            targetSignature = captureDisplaySignature()
        )
        activity.requestedOrientation = resolveRequestedOrientation(mode)

        if (isCurrentOrientationCompatible(mode)) {
            completePendingFullscreenEntry(force = true)
            scheduleDisplayTransitionSettle(
                delayMs = 0L,
                settleReason = "fullscreen_enter_immediate"
            )
            return
        }

        val label = activity.getString(
            if (mode == CompanionFullscreenMode.PORTRAIT) {
                R.string.label_orientation_portrait
            } else {
                R.string.label_orientation_landscape
            }
        )
        callbacks.updateStatus(activity.getString(R.string.status_applying_orientation, label))
        overlayLayer.postDelayed(
            {
                completePendingFullscreenEntry(force = true)
                val settledSignature = captureDisplaySignature()
                scheduleDisplayTransitionSettle(
                    delayMs = if (pendingDisplayTransitionSignature == settledSignature) 0L else config.configChangeHelloRefreshDelayMs,
                    settleReason = "fullscreen_enter_timeout"
                )
            },
            config.fullscreenOrientationApplyTimeoutMs
        )
    }

    private fun completePendingFullscreenEntry(force: Boolean) {
        val mode = pendingFullscreenMode ?: return
        if (!force && !isCurrentOrientationCompatible(mode)) {
            return
        }

        pendingFullscreenMode = null
        applyFullscreenUi()
    }

    private fun applyFullscreenUi() {
        if (isFullscreen) {
            return
        }

        resetHiddenOverlayBackExitState()
        isFullscreen = true
        topPanelContainer.visibility = View.GONE
        topPanel.visibility = View.GONE
        rootLayout.setPadding(0, 0, 0, 0)
        updateVideoContainerMargins(0, 0, 0, 0)
        applySystemUi(enabled = true)
        activity.window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        setSustainedPerformanceMode(enabled = true)
        callbacks.onFullscreenRenderProfileChanged(true)
        callbacks.onFullscreenStateChanged(true)
        enterFullscreenButton.visibility = View.GONE
        val showAnchor = quickActionOverlayController.onFullscreenEntered()
        if (showAnchor) {
            floatingAnchorController.show()
        } else {
            floatingAnchorController.hide()
        }
    }

    private fun beginDisplayTransition(reason: String, targetSignature: String?) {
        displayTransitionToken += 1L
        pendingDisplayTransition = true
        pendingDisplayTransitionReason = reason
        pendingDisplayTransitionSignature = targetSignature
        pendingDisplayTransitionStartedRealtimeMs = SystemClock.elapsedRealtime()
        callbacks.onVerbose(
            "display_transition_started:reason=$reason,target=${targetSignature ?: "-"},elapsedMs=0"
        )
    }

    private fun cancelPendingDisplayTransition() {
        // Delayed settle callbacks keep a token snapshot, so bumping the token makes them no-op.
        displayTransitionToken += 1L
        pendingDisplayTransition = false
        pendingDisplayTransitionReason = null
        pendingDisplayTransitionSignature = null
        pendingDisplayTransitionStartedRealtimeMs = 0L
    }

    private fun scheduleDisplayTransitionSettle(delayMs: Long, settleReason: String) {
        val token = displayTransitionToken
        overlayLayer.postDelayed(
            {
                if (!pendingDisplayTransition || token != displayTransitionToken) {
                    return@postDelayed
                }

                settleDisplayTransition(settleReason)
            },
            delayMs.coerceAtLeast(0L)
        )
    }

    private fun settleDisplayTransition(settleReason: String) {
        val signature = pendingDisplayTransitionSignature ?: captureDisplaySignature()
        val reason = pendingDisplayTransitionReason ?: settleReason
        val elapsedMs =
            if (pendingDisplayTransitionStartedRealtimeMs > 0L) {
                (SystemClock.elapsedRealtime() - pendingDisplayTransitionStartedRealtimeMs).coerceAtLeast(0L)
            } else {
                0L
            }
        pendingDisplayTransition = false
        pendingDisplayTransitionReason = null
        pendingDisplayTransitionSignature = null
        pendingDisplayTransitionStartedRealtimeMs = 0L
        callbacks.onVerbose("display_transition_settled:reason=$reason,signature=$signature,elapsedMs=$elapsedMs")
        if (signature == lastSettledDisplaySignature) {
            callbacks.onVerbose("display_transition_stable:reason=$reason,signature=$signature")
            requestHelloRefreshIfNeeded(signature, reason)
            return
        }

        lastSettledDisplaySignature = signature
        requestHelloRefreshIfNeeded(signature, reason)
    }

    private fun requestHelloRefreshIfNeeded(signature: String, reason: String) {
        if (signature == lastRequestedHelloDisplaySignature) {
            callbacks.onVerbose("hello_refresh_suppressed:reason=$reason,signature=$signature")
            return
        }

        lastRequestedHelloDisplaySignature = signature
        callbacks.onVerbose("hello_refresh_sent:reason=$reason,signature=$signature")
        callbacks.onHelloRefreshRequested(delayMs = 0L, sendImmediately = true)
    }

    private fun captureDisplaySignature(): String {
        val (width, height) = resolveCurrentDisplaySize()
        return "${width.coerceAtLeast(1)}x${height.coerceAtLeast(1)}"
    }

    private fun resolveCurrentDisplaySize(): Pair<Int, Int> {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            val bounds = activity.windowManager.currentWindowMetrics.bounds
            return Pair(bounds.width().coerceAtLeast(1), bounds.height().coerceAtLeast(1))
        }

        @Suppress("DEPRECATION")
        val display = activity.windowManager.defaultDisplay
        val realMetrics = DisplayMetrics()
        @Suppress("DEPRECATION")
        display.getRealMetrics(realMetrics)
        val width =
            realMetrics.widthPixels.takeIf { it > 0 } ?: activity.resources.displayMetrics.widthPixels
        val height =
            realMetrics.heightPixels.takeIf { it > 0 } ?: activity.resources.displayMetrics.heightPixels
        return Pair(width.coerceAtLeast(1), height.coerceAtLeast(1))
    }

    private fun resolveRequestedOrientation(mode: CompanionFullscreenMode): Int {
        return when (mode) {
            CompanionFullscreenMode.PORTRAIT -> ActivityInfo.SCREEN_ORIENTATION_PORTRAIT
            CompanionFullscreenMode.LANDSCAPE -> ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
        }
    }

    private fun isCurrentOrientationCompatible(mode: CompanionFullscreenMode): Boolean {
        return when (mode) {
            CompanionFullscreenMode.PORTRAIT -> {
                activity.resources.configuration.orientation == Configuration.ORIENTATION_PORTRAIT
            }
            CompanionFullscreenMode.LANDSCAPE -> {
                activity.resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE
            }
        }
    }

    private fun resolveFullscreenModeForCurrentOrientation(): CompanionFullscreenMode {
        return if (activity.resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE) {
            CompanionFullscreenMode.LANDSCAPE
        } else {
            CompanionFullscreenMode.PORTRAIT
        }
    }

    private fun updateVideoContainerMargins(left: Int, top: Int, right: Int, bottom: Int) {
        val params = videoContainer.layoutParams as? ViewGroup.MarginLayoutParams ?: return
        params.setMargins(left, top, right, bottom)
        videoContainer.layoutParams = params
    }

    private fun applySystemUi(enabled: Boolean) {
        FullscreenUiController.applySystemUi(activity.window, enabled)
    }

    private fun setSustainedPerformanceMode(enabled: Boolean) {
        FullscreenUiController.setSustainedPerformanceMode(activity.window, enabled)
    }

    private fun isHiddenOverlayBackDoubleTapWindow(nowRealtimeMs: Long): Boolean {
        return lastHiddenOverlayBackUpRealtimeMs > 0L &&
            nowRealtimeMs - lastHiddenOverlayBackUpRealtimeMs <= config.hiddenOverlayBackExitDoubleTapWindowMs
    }

    private fun resetHiddenOverlayBackExitState() {
        lastHiddenOverlayBackUpRealtimeMs = 0L
        pendingHiddenOverlayBackExit = false
    }

    private fun ensurePreferenceDefaults() {
        val prefs = uiPrefs()
        if (!prefs.contains(config.lastFullscreenModeKey)) {
            prefs.edit()
                .putString(config.lastFullscreenModeKey, CompanionFullscreenMode.PORTRAIT.name)
                .apply()
        }
    }

    private fun persistLastFullscreenMode(mode: CompanionFullscreenMode) {
        uiPrefs().edit().putString(config.lastFullscreenModeKey, mode.name).apply()
    }

    private fun readLastFullscreenMode(): CompanionFullscreenMode {
        val modeName = uiPrefs().getString(
            config.lastFullscreenModeKey,
            CompanionFullscreenMode.PORTRAIT.name
        )
        return CompanionFullscreenMode.entries.firstOrNull { it.name == modeName }
            ?: CompanionFullscreenMode.PORTRAIT
    }

    private fun uiPrefs() = activity.getSharedPreferences(config.uiPrefsName, android.content.Context.MODE_PRIVATE)

    private fun Int.dp(): Int {
        return (this * activity.resources.displayMetrics.density).toInt()
    }
}
