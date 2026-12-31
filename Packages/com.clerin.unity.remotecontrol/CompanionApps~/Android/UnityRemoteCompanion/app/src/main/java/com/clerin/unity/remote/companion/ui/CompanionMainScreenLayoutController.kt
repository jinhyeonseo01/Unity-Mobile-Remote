package com.clerin.unity.remote.companion.ui

import android.content.res.Configuration
import android.view.View
import android.widget.FrameLayout
import android.widget.LinearLayout

internal class CompanionMainScreenLayoutController(
    private val rootLayout: LinearLayout,
    private val topPanelScrollContainer: View,
    private val topPanel: LinearLayout,
    private val videoContainer: FrameLayout,
    private val config: Config = Config()
) {
    internal data class Config(
        val landscapeRailWidthRatio: Float = 0.36f,
        val landscapeRailMinWidthDp: Int = 320,
        val landscapeRailMaxWidthDp: Int = 420
    )

    private val rootPaddingLeft = rootLayout.paddingLeft
    private val rootPaddingTop = rootLayout.paddingTop
    private val rootPaddingRight = rootLayout.paddingRight
    private val rootPaddingBottom = rootLayout.paddingBottom

    private val interPanelSpacingPx: Int =
        (videoContainer.layoutParams as? LinearLayout.LayoutParams)?.topMargin ?: 0

    fun applyCurrentNonFullscreenBaseline() {
        topPanelScrollContainer.visibility = View.VISIBLE
        topPanel.visibility = View.VISIBLE
        rootLayout.setPadding(rootPaddingLeft, rootPaddingTop, rootPaddingRight, rootPaddingBottom)

        if (rootLayout.resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE) {
            applyLandscapeBaseline()
        } else {
            applyPortraitBaseline()
        }
    }

    private fun applyPortraitBaseline() {
        rootLayout.orientation = LinearLayout.VERTICAL

        val topPanelParams = topPanelScrollContainer.layoutParams.asLinearLayoutParams()
        topPanelParams.width = LinearLayout.LayoutParams.MATCH_PARENT
        topPanelParams.height = LinearLayout.LayoutParams.WRAP_CONTENT
        topPanelParams.weight = 0f
        topPanelParams.setMargins(0, 0, 0, 0)
        topPanelScrollContainer.layoutParams = topPanelParams

        val videoParams = videoContainer.layoutParams.asLinearLayoutParams()
        videoParams.width = LinearLayout.LayoutParams.MATCH_PARENT
        videoParams.height = 0
        videoParams.weight = 1f
        videoParams.setMargins(0, interPanelSpacingPx, 0, 0)
        videoContainer.layoutParams = videoParams
    }

    private fun applyLandscapeBaseline() {
        rootLayout.orientation = LinearLayout.HORIZONTAL

        val topPanelParams = topPanelScrollContainer.layoutParams.asLinearLayoutParams()
        topPanelParams.width = resolveLandscapeRailWidthPx()
        topPanelParams.height = LinearLayout.LayoutParams.MATCH_PARENT
        topPanelParams.weight = 0f
        topPanelParams.setMargins(0, 0, 0, 0)
        topPanelScrollContainer.layoutParams = topPanelParams

        val videoParams = videoContainer.layoutParams.asLinearLayoutParams()
        videoParams.width = 0
        videoParams.height = LinearLayout.LayoutParams.MATCH_PARENT
        videoParams.weight = 1f
        videoParams.setMargins(interPanelSpacingPx, 0, 0, 0)
        videoContainer.layoutParams = videoParams
    }

    private fun resolveLandscapeRailWidthPx(): Int {
        val metrics = rootLayout.resources.displayMetrics
        val screenWidthPx = metrics.widthPixels.coerceAtLeast(1)
        val minWidthPx = config.landscapeRailMinWidthDp.dpToPx(metrics.density)
        val maxWidthPx = config.landscapeRailMaxWidthDp.dpToPx(metrics.density)
        val preferredWidthPx = (screenWidthPx * config.landscapeRailWidthRatio).toInt()
        return preferredWidthPx.coerceIn(minWidthPx, maxWidthPx)
    }

    private fun Int.dpToPx(density: Float): Int {
        return (this * density).toInt()
    }

    private fun Any?.asLinearLayoutParams(): LinearLayout.LayoutParams {
        return this as? LinearLayout.LayoutParams
            ?: LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            )
    }
}
