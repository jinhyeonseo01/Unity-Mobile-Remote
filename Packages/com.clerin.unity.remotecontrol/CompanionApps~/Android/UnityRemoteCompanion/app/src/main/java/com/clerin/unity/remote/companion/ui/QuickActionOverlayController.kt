package com.clerin.unity.remote.companion.ui

import android.content.Context
import android.graphics.Color
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.Button
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.core.content.ContextCompat
import com.clerin.unity.remote.companion.R
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

/**
 * Fullscreen quick-action/popup overlay controller.
 * Keeps UI state local so MainActivity can focus on session/transport logic.
 */
class QuickActionOverlayController(
    private val context: Context,
    private val overlayLayer: FrameLayout,
    private val scope: CoroutineScope,
    private val callbacks: Callbacks
) {
    // Action icons are vendored from Google Material Icons (outlined set, Apache 2.0).
    interface Callbacks {
        fun onResetAnchorRequested()
        fun onExitFullscreenRequested()
        fun onDisconnectRequested()
        fun onOverlayHiddenUntilFullscreenExit()
        fun buildPerformanceOverlayText(): String
    }

    private companion object {
        private const val QuickActionPopupWidthDp = 228
        private const val QuickActionPopupMinHeightDp = 206
        private const val QuickActionPopupOffsetDp = 10
        private const val PerformanceOverlayRefreshIntervalMs = 450L
        private const val QuickActionPopupElevationDp = 14
        private const val ConnectionPopupWidthDp = 280
        private const val ConnectionPopupElevationDp = 10
    }

    private val radialScrim: View = View(context).apply {
        layoutParams = FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT,
            ViewGroup.LayoutParams.MATCH_PARENT
        )
        setBackgroundColor(0x12000000)
        visibility = View.GONE
        isClickable = true
        setOnClickListener { closeMenu() }
    }

    private val performanceOverlayView: TextView = TextView(context).apply {
        visibility = View.GONE
        setTextColor(Color.WHITE)
        textSize = 11f
        setLineSpacing(0f, 1.04f)
        setPadding(12.dp(), 10.dp(), 12.dp(), 10.dp())
        setBackgroundResource(R.drawable.bg_perf_overlay_panel)
        elevation = 6.dp().toFloat()
    }

    private val connectionPopupTitleView: TextView = TextView(context).apply {
        setTextColor(Color.WHITE)
        textSize = 16f
        setTypeface(typeface, android.graphics.Typeface.BOLD)
    }

    private val connectionPopupMessageView: TextView = TextView(context).apply {
        setTextColor(Color.parseColor("#DCEAF6"))
        textSize = 13f
        setLineSpacing(0f, 1.08f)
    }

    private val connectionPopupView: LinearLayout = LinearLayout(context).apply {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER
        visibility = View.GONE
        setPadding(18.dp(), 16.dp(), 18.dp(), 16.dp())
        setBackgroundResource(R.drawable.bg_quick_action_popup)
        elevation = ConnectionPopupElevationDp.dp().toFloat()
        isClickable = false
        addView(
            connectionPopupTitleView,
            LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            )
        )
        addView(
            connectionPopupMessageView,
            LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            ).apply {
                topMargin = 8.dp()
            }
        )
    }

    private val quickActionPopup: LinearLayout = LinearLayout(context).apply {
        orientation = LinearLayout.VERTICAL
        minimumHeight = QuickActionPopupMinHeightDp.dp()
        visibility = View.GONE
        setPadding(10.dp(), 10.dp(), 10.dp(), 10.dp())
        setBackgroundResource(R.drawable.bg_quick_action_popup)
        elevation = QuickActionPopupElevationDp.dp().toFloat()
    }

    private val actionPerformanceButton: Button = createQuickActionButton(
        label = context.getString(R.string.quick_action_performance_overlay),
        iconRes = R.drawable.ic_overlay_performance_20
    ) {
        togglePerformanceOverlay()
        closeMenu()
    }

    private var fullscreenActive = false
    private var menuVisible = false
    private var performanceOverlayEnabled = false
    private var overlayHiddenUntilFullscreenExit = false
    private var performanceOverlayJob: Job? = null
    private var connectionPopupContent: CompanionFullscreenConnectionPopupContent? = null

    init {
        bindUi()
    }

    fun onStart(isFullscreen: Boolean) {
        fullscreenActive = isFullscreen
        if (shouldShowPerformanceOverlay()) {
            startPerformanceOverlayLoop()
        }
        applyConnectionPopupVisibility()
    }

    fun onStop() {
        closeMenu()
        stopPerformanceOverlayLoop()
    }

    fun onDestroy() {
        stopPerformanceOverlayLoop()
    }

    fun onFullscreenEntered(): Boolean {
        fullscreenActive = true
        closeMenu()
        applyPerformanceOverlayVisibility()
        applyConnectionPopupVisibility()
        return !overlayHiddenUntilFullscreenExit
    }

    fun onFullscreenExited() {
        fullscreenActive = false
        overlayHiddenUntilFullscreenExit = false
        closeMenu()
        applyPerformanceOverlayVisibility()
        applyConnectionPopupVisibility()
    }

    fun isMenuVisible(): Boolean = menuVisible

    fun isOverlayHiddenUntilFullscreenExitActive(): Boolean {
        return fullscreenActive && overlayHiddenUntilFullscreenExit
    }

    fun closeMenu() {
        menuVisible = false
        radialScrim.animate().cancel()
        quickActionPopup.animate().cancel()
        radialScrim.animate()
            .alpha(0f)
            .setDuration(90L)
            .withEndAction {
                radialScrim.visibility = View.GONE
            }
            .start()
        quickActionPopup.animate()
            .alpha(0f)
            .scaleX(0.96f)
            .scaleY(0.96f)
            .setDuration(90L)
            .withEndAction {
                quickActionPopup.visibility = View.GONE
            }
            .start()
    }

    fun showMenu(positionPopup: () -> Unit) {
        if (!canShowQuickActions()) {
            return
        }

        menuVisible = true
        radialScrim.alpha = 0f
        radialScrim.visibility = View.VISIBLE
        radialScrim.animate().alpha(1f).setDuration(120L).start()
        quickActionPopup.alpha = 0f
        quickActionPopup.scaleX = 0.96f
        quickActionPopup.scaleY = 0.96f
        quickActionPopup.visibility = View.VISIBLE
        // Keep popup over the anchor button even if the anchor is re-added/repositioned.
        overlayLayer.bringChildToFront(radialScrim)
        overlayLayer.bringChildToFront(quickActionPopup)
        positionPopup()
        quickActionPopup.animate()
            .alpha(1f)
            .scaleX(1f)
            .scaleY(1f)
            .setDuration(120L)
            .start()
    }

    fun positionMenu(anchorButton: View) {
        if (!menuVisible || quickActionPopup.visibility != View.VISIBLE) {
            return
        }

        val popupWidth = if (quickActionPopup.width > 0) quickActionPopup.width else QuickActionPopupWidthDp.dp()
        val popupHeight = if (quickActionPopup.height > 0) quickActionPopup.height else QuickActionPopupMinHeightDp.dp()
        val offset = QuickActionPopupOffsetDp.dp().toFloat()

        val overlayWidth = overlayLayer.width.toFloat().coerceAtLeast(0f)
        val rightCandidateX = anchorButton.x + anchorButton.width + offset
        val leftCandidateX = anchorButton.x - popupWidth - offset
        val openToRight = rightCandidateX + popupWidth <= overlayWidth
        val targetX = if (openToRight) rightCandidateX else leftCandidateX

        val anchorCenterY = anchorButton.y + (anchorButton.height * 0.5f)
        val targetY = anchorCenterY - (popupHeight * 0.5f)

        val maxX = (overlayLayer.width - popupWidth).coerceAtLeast(0).toFloat()
        val maxY = (overlayLayer.height - popupHeight).coerceAtLeast(0).toFloat()
        quickActionPopup.x = targetX.coerceIn(0f, maxX)
        quickActionPopup.y = targetY.coerceIn(0f, maxY)
    }

    fun refreshPerformanceOverlayIfEnabled() {
        if (!shouldShowPerformanceOverlay()) {
            return
        }
        performanceOverlayView.text = callbacks.buildPerformanceOverlayText()
    }

    internal fun setFullscreenConnectionPopup(content: CompanionFullscreenConnectionPopupContent?) {
        connectionPopupContent = content
        applyConnectionPopupVisibility()
    }

    private fun bindUi() {
        overlayLayer.addView(radialScrim)
        overlayLayer.addView(
            performanceOverlayView,
            FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT,
                ViewGroup.LayoutParams.WRAP_CONTENT,
                Gravity.TOP or Gravity.END
            ).apply {
                topMargin = 12.dp()
                marginEnd = 12.dp()
            }
        )
        overlayLayer.addView(
            connectionPopupView,
            FrameLayout.LayoutParams(
                ConnectionPopupWidthDp.dp(),
                ViewGroup.LayoutParams.WRAP_CONTENT,
                Gravity.CENTER
            )
        )

        quickActionPopup.addView(
            TextView(context).apply {
                text = context.getString(R.string.quick_actions_title)
                setTextColor(Color.parseColor("#EAF4FB"))
                textSize = 12f
                setPadding(4.dp(), 0, 4.dp(), 6.dp())
                alpha = 0.92f
            },
            LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            )
        )
        quickActionPopup.addView(actionPerformanceButton, quickActionPopupButtonParams())
        quickActionPopup.addView(
            createQuickActionButton(
                label = context.getString(R.string.quick_action_reset_anchor),
                iconRes = R.drawable.ic_overlay_reset_anchor_20
            ) {
                callbacks.onResetAnchorRequested()
                closeMenu()
            },
            quickActionPopupButtonParams()
        )
        quickActionPopup.addView(
            createQuickActionButton(
                label = context.getString(R.string.quick_action_hide_overlay_until_exit),
                iconRes = R.drawable.ic_overlay_visibility_off_20
            ) {
                hideOverlayUntilFullscreenExit()
            },
            quickActionPopupButtonParams()
        )
        quickActionPopup.addView(
            createQuickActionButton(
                label = context.getString(R.string.quick_action_disconnect),
                iconRes = R.drawable.ic_overlay_disconnect_20,
                danger = true
            ) {
                callbacks.onDisconnectRequested()
            },
            quickActionPopupButtonParams(topMarginDp = 8, bottomMarginDp = 0)
        )
        quickActionPopup.addView(
            createQuickActionButton(
                label = context.getString(R.string.quick_action_exit_fullscreen),
                iconRes = R.drawable.ic_overlay_exit_fullscreen_20
            ) {
                callbacks.onExitFullscreenRequested()
                closeMenu()
            },
            quickActionPopupButtonParams(topMarginDp = 8, bottomMarginDp = 0)
        )

        overlayLayer.addView(
            quickActionPopup,
            FrameLayout.LayoutParams(
                QuickActionPopupWidthDp.dp(),
                ViewGroup.LayoutParams.WRAP_CONTENT,
                Gravity.TOP or Gravity.START
            )
        )

        updateQuickActionButtonStyles()
    }

    private fun quickActionPopupButtonParams(
        topMarginDp: Int = 0,
        bottomMarginDp: Int = 6
    ): LinearLayout.LayoutParams {
        return LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT,
            ViewGroup.LayoutParams.WRAP_CONTENT
        ).apply {
            topMargin = topMarginDp.dp()
            bottomMargin = bottomMarginDp.dp()
        }
    }

    private fun createQuickActionButton(
        label: String,
        iconRes: Int,
        danger: Boolean = false,
        onClick: () -> Unit
    ): Button {
        return Button(context).apply {
            text = label
            isAllCaps = false
            textSize = 13f
            gravity = Gravity.CENTER_VERTICAL or Gravity.START
            minimumHeight = 42.dp()
            maxLines = 1
            ellipsize = TextUtils.TruncateAt.END
            setPadding(12.dp(), 9.dp(), 12.dp(), 9.dp())
            compoundDrawablePadding = 10.dp()
            setCompoundDrawablesRelativeWithIntrinsicBounds(iconRes, 0, 0, 0)
            styleQuickActionButton(this, iconRes = iconRes, active = false, danger = danger)
            setOnClickListener { onClick() }
        }
    }

    private fun styleQuickActionButton(button: Button, iconRes: Int, active: Boolean, danger: Boolean) {
        val tint = when {
            danger -> Color.WHITE
            active -> Color.WHITE
            else -> Color.parseColor("#EAF4FB")
        }
        when {
            danger -> {
                button.setBackgroundResource(R.drawable.bg_quick_action_button_danger)
            }
            active -> {
                button.setBackgroundResource(R.drawable.bg_quick_action_button_active)
            }
            else -> {
                button.setBackgroundResource(R.drawable.bg_quick_action_button)
            }
        }
        button.setTextColor(tint)
        val icon = ContextCompat.getDrawable(context, iconRes)?.mutate()
        icon?.setTint(tint)
        button.setCompoundDrawablesRelativeWithIntrinsicBounds(icon, null, null, null)
    }

    private fun updateQuickActionButtonStyles() {
        styleQuickActionButton(
            actionPerformanceButton,
            iconRes = R.drawable.ic_overlay_performance_20,
            active = performanceOverlayEnabled,
            danger = false
        )
    }

    private fun togglePerformanceOverlay() {
        if (overlayHiddenUntilFullscreenExit && fullscreenActive) {
            return
        }
        performanceOverlayEnabled = !performanceOverlayEnabled
        applyPerformanceOverlayVisibility()
    }

    private fun hideOverlayUntilFullscreenExit() {
        if (!fullscreenActive) {
            return
        }

        overlayHiddenUntilFullscreenExit = true
        closeMenu()
        applyPerformanceOverlayVisibility()
        callbacks.onOverlayHiddenUntilFullscreenExit()
    }

    private fun applyPerformanceOverlayVisibility() {
        if (shouldShowPerformanceOverlay()) {
            performanceOverlayView.visibility = View.VISIBLE
            refreshPerformanceOverlayIfEnabled()
            startPerformanceOverlayLoop()
        } else {
            performanceOverlayView.visibility = View.GONE
            stopPerformanceOverlayLoop()
        }
        updateQuickActionButtonStyles()
    }

    private fun applyConnectionPopupVisibility() {
        val content = connectionPopupContent
        if (!fullscreenActive || content == null) {
            connectionPopupView.visibility = View.GONE
            return
        }

        connectionPopupTitleView.text = content.title
        connectionPopupMessageView.text = content.message
        connectionPopupView.visibility = View.VISIBLE
        overlayLayer.bringChildToFront(connectionPopupView)
        bringMenuToFrontIfVisible()
    }

    private fun bringMenuToFrontIfVisible() {
        if (!menuVisible) {
            return
        }

        overlayLayer.bringChildToFront(radialScrim)
        overlayLayer.bringChildToFront(quickActionPopup)
    }

    private fun canShowQuickActions(): Boolean {
        return fullscreenActive && !overlayHiddenUntilFullscreenExit
    }

    private fun shouldShowPerformanceOverlay(): Boolean {
        return performanceOverlayEnabled && fullscreenActive && !overlayHiddenUntilFullscreenExit
    }

    private fun startPerformanceOverlayLoop() {
        stopPerformanceOverlayLoop()
        performanceOverlayJob = scope.launch {
            while (isActive && shouldShowPerformanceOverlay()) {
                refreshPerformanceOverlayIfEnabled()
                delay(PerformanceOverlayRefreshIntervalMs)
            }
        }
    }

    private fun stopPerformanceOverlayLoop() {
        performanceOverlayJob?.cancel()
        performanceOverlayJob = null
    }

    private fun Int.dp(): Int {
        return (this * context.resources.displayMetrics.density).toInt()
    }
}
