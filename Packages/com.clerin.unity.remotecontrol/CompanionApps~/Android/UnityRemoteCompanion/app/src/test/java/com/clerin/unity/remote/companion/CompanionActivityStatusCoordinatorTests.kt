package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.session.CompanionStandbyLoop
import com.clerin.unity.remote.companion.ui.CompanionFullscreenConnectionPopupContent
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionActivityStatusCoordinatorTests {
    private val strings = TestStringResolver()
    private val statusText = CompanionStatusText(strings)

    @Test
    fun updateStatus_dedupesStatusTextButStillRefreshesPopup() {
        val harness = createHarness()

        harness.coordinator.updateStatus("Connected")
        harness.coordinator.updateStatus("Connected")

        assertEquals(listOf("Connected"), harness.appliedStatusMessages)
        assertEquals(2, harness.popupContents.size)
    }

    @Test
    fun buildPerformanceOverlayText_usesResolvedRtcDisplayText() {
        val harness = createHarness()

        harness.coordinator.onRtcStatus(
            rawStatus = "video_layout_mode:fit",
            displayStatusText = "RTC: resolved-layout"
        )

        val overlay = harness.coordinator.buildPerformanceOverlayText()

        assertTrue(overlay.contains("rtc=RTC: resolved-layout"))
    }

    @Test
    fun refreshFullscreenConnectionPopup_hidesWhenFullscreenIsOffOrRtcSessionIsActive() {
        val harness = createHarness()

        harness.fullscreenActive = false
        harness.coordinator.refreshFullscreenConnectionPopup()
        assertEquals(null, harness.popupContents.last())

        harness.fullscreenActive = true
        harness.activeRtcSession = true
        harness.coordinator.refreshFullscreenConnectionPopup()
        assertEquals(null, harness.popupContents.last())
    }

    @Test
    fun refreshFullscreenConnectionPopup_resolvesWaitingAndRetryingStates() {
        val harness = createHarness().apply {
            fullscreenActive = true
        }

        harness.standbyPhase = CompanionStandbyLoop.Phase.SEARCHING
        harness.coordinator.refreshFullscreenConnectionPopup()
        assertEquals(
            strings.resolve(R.string.popup_fullscreen_connection_waiting_title),
            harness.popupContents.last()?.title
        )

        harness.standbyPhase = CompanionStandbyLoop.Phase.IDLE
        harness.fastReconnectWindow = true
        harness.coordinator.refreshFullscreenConnectionPopup()
        assertEquals(
            strings.resolve(R.string.popup_fullscreen_connection_retrying_title),
            harness.popupContents.last()?.title
        )
    }

    @Test
    fun onPerformanceOverlayChanged_onlyRefreshesOverlayCallback() {
        val harness = createHarness()

        harness.coordinator.onPerformanceOverlayChanged()

        assertEquals(1, harness.overlayRefreshCount)
        assertTrue(harness.appliedStatusMessages.isEmpty())
        assertTrue(harness.popupContents.isEmpty())
    }

    private fun createHarness(): Harness {
        val appliedStatusMessages = mutableListOf<String>()
        val popupContents = mutableListOf<CompanionFullscreenConnectionPopupContent?>()
        var overlayRefreshCount = 0
        val harness = Harness(
            appliedStatusMessages = appliedStatusMessages,
            popupContents = popupContents,
            overlayRefreshCountRef = { overlayRefreshCount }
        )
        harness.coordinator = CompanionActivityStatusCoordinator(
            statusText = statusText,
            performanceOverlayPresenter = CompanionPerformanceOverlayPresenter(
                strings = strings,
                statusText = statusText,
                hasActiveRtcSession = { true },
                isControlClientConnected = { true },
                isControlClientActive = { true },
                resolveRouteLabel = { "127.0.0.1:19090" },
                targetPlayoutFps = { 60 },
                targetVideoBufferFrames = { 2 },
                lastNetworkLatencyMs = { 42L },
                lastDownloadBytesPerSec = { 2048L },
                decodeOnlyVideoModeEnabled = { false },
                isInputChannelReady = { true },
                lastVideoDecodeTimestampMs = { 1_900L },
                lastVideoRenderTimestampMs = { 1_950L },
                nowMsProvider = { 2_000L }
            ),
            isFullscreenActive = { harness.fullscreenActive },
            hasActiveRtcSession = { harness.activeRtcSession },
            standbyPhase = { harness.standbyPhase },
            isControlConnectInFlight = { harness.controlConnectInFlight },
            isSessionClientConnected = { harness.sessionClientConnected },
            isAwaitingHostHandshake = { harness.awaitingHostHandshake },
            isFastReconnectWindow = { harness.fastReconnectWindow },
            postToUi = { action -> action() },
            applyStatusText = { message -> appliedStatusMessages += message },
            applyFullscreenConnectionPopup = { content -> popupContents += content },
            refreshPerformanceOverlay = { overlayRefreshCount += 1 },
            logRtcStatus = { harness.loggedRtcStatuses += it }
        )
        return harness
    }

    private class Harness(
        val appliedStatusMessages: MutableList<String>,
        val popupContents: MutableList<CompanionFullscreenConnectionPopupContent?>,
        val overlayRefreshCountRef: () -> Int
    ) {
        lateinit var coordinator: CompanionActivityStatusCoordinator
        var fullscreenActive: Boolean = false
        var activeRtcSession: Boolean = false
        var standbyPhase: CompanionStandbyLoop.Phase = CompanionStandbyLoop.Phase.IDLE
        var controlConnectInFlight: Boolean = false
        var sessionClientConnected: Boolean = false
        var awaitingHostHandshake: Boolean = false
        var fastReconnectWindow: Boolean = false
        val loggedRtcStatuses = mutableListOf<String>()
        val overlayRefreshCount: Int
            get() = overlayRefreshCountRef()
    }
}
