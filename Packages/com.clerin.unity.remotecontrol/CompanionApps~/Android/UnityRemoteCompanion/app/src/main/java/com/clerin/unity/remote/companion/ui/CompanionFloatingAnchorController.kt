package com.clerin.unity.remote.companion.ui

import android.content.Context
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.widget.FrameLayout
import android.widget.ImageButton
import android.widget.ImageView
import com.clerin.unity.remote.companion.CompanionAppConfig
import com.clerin.unity.remote.companion.R
import kotlin.math.abs

internal class CompanionFloatingAnchorController(
    private val context: Context,
    private val overlayLayer: FrameLayout,
    private val quickActionOverlayController: QuickActionOverlayController,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal data class Config(
        val uiPrefsName: String = CompanionAppConfig.Preferences.uiPrefsName,
        val floatingAnchorXRatioKey: String = CompanionAppConfig.Preferences.floatingAnchorXRatioKey,
        val floatingAnchorYRatioKey: String = CompanionAppConfig.Preferences.floatingAnchorYRatioKey,
        val legacyDefaultAnchorXRatio: Float = CompanionAppConfig.Preferences.legacyDefaultAnchorXRatio,
        val legacyDefaultAnchorYRatio: Float = CompanionAppConfig.Preferences.legacyDefaultAnchorYRatio,
        val defaultAnchorXRatio: Float = CompanionAppConfig.Preferences.defaultAnchorXRatio,
        val defaultAnchorYRatio: Float = CompanionAppConfig.Preferences.defaultAnchorYRatio
    )

    internal interface Callbacks {
        fun isFullscreenActive(): Boolean
    }

    private var isDraggingAnchor = false
    private var dragStartRawX = 0f
    private var dragStartRawY = 0f
    private var anchorStartX = 0f
    private var anchorStartY = 0f

    private val floatingAnchorButton: ImageButton = ImageButton(context).apply {
        setImageResource(R.drawable.ic_overlay_quick_actions_24)
        setBackgroundResource(R.drawable.bg_quick_action_anchor)
        setColorFilter(android.graphics.Color.WHITE)
        contentDescription = context.getString(R.string.action_quick_actions_content_desc)
        visibility = View.GONE
        scaleType = ImageView.ScaleType.CENTER
        setOnLongClickListener {
            isDraggingAnchor = true
            anchorStartX = x
            anchorStartY = y
            closeMenu()
            true
        }
        setOnTouchListener { _, event -> handleFloatingAnchorTouch(event) }
        setOnClickListener {
            if (!isDraggingAnchor) {
                toggleMenu()
            }
        }
    }

    init {
        ensurePreferenceDefaults()
        overlayLayer.addView(
            floatingAnchorButton,
            FrameLayout.LayoutParams(56.dp(), 56.dp(), Gravity.TOP or Gravity.START)
        )
    }

    fun show() {
        floatingAnchorButton.visibility = View.VISIBLE
        overlayLayer.post { restorePosition() }
    }

    fun hide() {
        closeMenu()
        floatingAnchorButton.visibility = View.GONE
    }

    fun closeMenu() {
        quickActionOverlayController.closeMenu()
    }

    fun toggleMenu() {
        if (!callbacks.isFullscreenActive()) {
            return
        }

        if (quickActionOverlayController.isMenuVisible()) {
            closeMenu()
            return
        }

        quickActionOverlayController.showMenu {
            overlayLayer.post { positionMenu() }
        }
    }

    fun positionMenu() {
        quickActionOverlayController.positionMenu(floatingAnchorButton)
    }

    fun resetAnchorPosition() {
        restorePosition()
        positionMenu()
    }

    fun onOverlayLayoutChanged() {
        if (floatingAnchorButton.visibility == View.VISIBLE) {
            restorePosition()
        }
        if (quickActionOverlayController.isMenuVisible()) {
            positionMenu()
        }
    }

    fun restorePosition() {
        val widthSpan = (overlayLayer.width - floatingAnchorButton.width).coerceAtLeast(1)
        val heightSpan = (overlayLayer.height - floatingAnchorButton.height).coerceAtLeast(1)
        val prefs = uiPrefs()
        val xRatio = prefs
            .getFloat(config.floatingAnchorXRatioKey, config.defaultAnchorXRatio)
            .coerceIn(0f, 1f)
        val yRatio = prefs
            .getFloat(config.floatingAnchorYRatioKey, config.defaultAnchorYRatio)
            .coerceIn(0f, 1f)
        setAnchorPositionWithinBounds(widthSpan * xRatio, heightSpan * yRatio)
    }

    private fun handleFloatingAnchorTouch(event: MotionEvent): Boolean {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                dragStartRawX = event.rawX
                dragStartRawY = event.rawY
                anchorStartX = floatingAnchorButton.x
                anchorStartY = floatingAnchorButton.y
                return false
            }

            MotionEvent.ACTION_MOVE -> {
                if (!isDraggingAnchor) {
                    return false
                }

                val dx = event.rawX - dragStartRawX
                val dy = event.rawY - dragStartRawY
                setAnchorPositionWithinBounds(anchorStartX + dx, anchorStartY + dy)
                if (quickActionOverlayController.isMenuVisible()) {
                    positionMenu()
                }
                return true
            }

            MotionEvent.ACTION_UP,
            MotionEvent.ACTION_CANCEL -> {
                if (!isDraggingAnchor) {
                    return false
                }

                isDraggingAnchor = false
                persistPosition()
                return true
            }
        }

        return false
    }

    private fun setAnchorPositionWithinBounds(targetX: Float, targetY: Float) {
        val maxX = (overlayLayer.width - floatingAnchorButton.width).coerceAtLeast(0).toFloat()
        val maxY = (overlayLayer.height - floatingAnchorButton.height).coerceAtLeast(0).toFloat()
        floatingAnchorButton.x = targetX.coerceIn(0f, maxX)
        floatingAnchorButton.y = targetY.coerceIn(0f, maxY)
    }

    private fun persistPosition() {
        val widthSpan = (overlayLayer.width - floatingAnchorButton.width).coerceAtLeast(1)
        val heightSpan = (overlayLayer.height - floatingAnchorButton.height).coerceAtLeast(1)
        val xRatio = (floatingAnchorButton.x / widthSpan.toFloat()).coerceIn(0f, 1f)
        val yRatio = (floatingAnchorButton.y / heightSpan.toFloat()).coerceIn(0f, 1f)

        uiPrefs()
            .edit()
            .putFloat(config.floatingAnchorXRatioKey, xRatio)
            .putFloat(config.floatingAnchorYRatioKey, yRatio)
            .apply()
    }

    private fun ensurePreferenceDefaults() {
        val prefs = uiPrefs()
        if (!prefs.contains(config.floatingAnchorXRatioKey)) {
            prefs.edit().putFloat(config.floatingAnchorXRatioKey, config.defaultAnchorXRatio).apply()
        }
        if (!prefs.contains(config.floatingAnchorYRatioKey)) {
            prefs.edit().putFloat(config.floatingAnchorYRatioKey, config.defaultAnchorYRatio).apply()
        }

        val existingX = prefs.getFloat(config.floatingAnchorXRatioKey, config.defaultAnchorXRatio)
        val existingY = prefs.getFloat(config.floatingAnchorYRatioKey, config.defaultAnchorYRatio)
        if (isLegacyDefaultAnchorPosition(existingX, existingY)) {
            prefs.edit()
                .putFloat(config.floatingAnchorXRatioKey, config.defaultAnchorXRatio)
                .putFloat(config.floatingAnchorYRatioKey, config.defaultAnchorYRatio)
                .apply()
        }
    }

    private fun isLegacyDefaultAnchorPosition(xRatio: Float, yRatio: Float): Boolean {
        return abs(xRatio - config.legacyDefaultAnchorXRatio) < 0.0001f &&
            abs(yRatio - config.legacyDefaultAnchorYRatio) < 0.0001f
    }

    private fun uiPrefs() = context.getSharedPreferences(config.uiPrefsName, Context.MODE_PRIVATE)

    private fun Int.dp(): Int {
        return (this * context.resources.displayMetrics.density).toInt()
    }
}
