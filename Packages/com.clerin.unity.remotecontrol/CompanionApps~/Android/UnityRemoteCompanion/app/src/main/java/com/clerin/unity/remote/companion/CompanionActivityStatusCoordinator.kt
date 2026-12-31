package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.session.CompanionNormalizedRtcStatusNormalizer
import com.clerin.unity.remote.companion.session.CompanionStandbyLoop
import com.clerin.unity.remote.companion.ui.CompanionFullscreenConnectionPopupContent
import com.clerin.unity.remote.companion.ui.CompanionFullscreenConnectionPopupStateResolver

internal class CompanionActivityStatusCoordinator(
    private val statusText: CompanionStatusText,
    private val performanceOverlayPresenter: CompanionPerformanceOverlayPresenter,
    private val isFullscreenActive: () -> Boolean,
    private val hasActiveRtcSession: () -> Boolean,
    private val standbyPhase: () -> CompanionStandbyLoop.Phase,
    private val isControlConnectInFlight: () -> Boolean,
    private val isSessionClientConnected: () -> Boolean,
    private val isAwaitingHostHandshake: () -> Boolean,
    private val isFastReconnectWindow: () -> Boolean,
    private val postToUi: (() -> Unit) -> Unit,
    private val applyStatusText: (String) -> Unit,
    private val applyFullscreenConnectionPopup: (CompanionFullscreenConnectionPopupContent?) -> Unit,
    private val refreshPerformanceOverlay: () -> Unit,
    private val logRtcStatus: (String) -> Unit
) {
    private var lastRtcStatusForOverlay: String = statusText.rtcStatus(
        CompanionNormalizedRtcStatusNormalizer.normalize("idle")
    )
    private var lastStatusMessage: String? = null

    fun updateStatus(message: String) {
        val sameMessage = message == lastStatusMessage
        lastStatusMessage = message
        postToUi {
            if (!sameMessage) {
                applyStatusText(message)
            }
            refreshFullscreenConnectionPopupInternal()
        }
    }

    fun onRtcStatus(rawStatus: String, displayStatusText: String) {
        lastRtcStatusForOverlay = displayStatusText
        logRtcStatus(rawStatus)
    }

    fun onPerformanceOverlayChanged() {
        refreshPerformanceOverlay()
    }

    fun refreshFullscreenConnectionPopup() {
        postToUi {
            refreshFullscreenConnectionPopupInternal()
        }
    }

    fun buildPerformanceOverlayText(): String {
        return performanceOverlayPresenter.buildText(lastRtcStatusForOverlay)
    }

    private fun refreshFullscreenConnectionPopupInternal() {
        val popupState = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = isFullscreenActive(),
            hasActiveRtcSession = hasActiveRtcSession(),
            standbyPhase = standbyPhase(),
            isControlConnectInFlight = isControlConnectInFlight(),
            isSessionClientConnected = isSessionClientConnected(),
            isAwaitingHostHandshake = isAwaitingHostHandshake(),
            isFastReconnectWindow = isFastReconnectWindow()
        )
        applyFullscreenConnectionPopup(statusText.fullscreenConnectionPopup(popupState))
    }
}
