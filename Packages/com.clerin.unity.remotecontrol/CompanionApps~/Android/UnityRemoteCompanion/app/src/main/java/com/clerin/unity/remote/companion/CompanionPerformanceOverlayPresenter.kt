package com.clerin.unity.remote.companion

internal class CompanionPerformanceOverlayPresenter(
    private val strings: CompanionStringResolver,
    private val statusText: CompanionStatusText,
    private val hasActiveRtcSession: () -> Boolean,
    private val isControlClientConnected: () -> Boolean,
    private val isControlClientActive: () -> Boolean,
    private val resolveRouteLabel: () -> String,
    private val targetPlayoutFps: () -> Int,
    private val targetVideoBufferFrames: () -> Int,
    private val lastNetworkLatencyMs: () -> Long,
    private val lastDownloadBytesPerSec: () -> Long,
    private val decodeOnlyVideoModeEnabled: () -> Boolean,
    private val isInputChannelReady: () -> Boolean,
    private val lastVideoDecodeTimestampMs: () -> Long,
    private val lastVideoRenderTimestampMs: () -> Long,
    private val nowMsProvider: () -> Long = System::currentTimeMillis
) {
    private var lastSnapshot: CompanionPerformanceOverlaySnapshot? = null
    private var lastRenderedText: String? = null

    fun buildText(lastRtcStatusText: String): String {
        val controlState =
            when {
                isControlClientConnected() -> statusText.controlStateConnected()
                isControlClientActive() -> statusText.controlStateConnecting()
                else -> statusText.controlStateIdle()
            }
        val streamingState =
            if (hasActiveRtcSession()) {
                statusText.streamingStateStreaming()
            } else {
                statusText.streamingStateStandby()
            }

        val nowMs = nowMsProvider()
        val snapshot = CompanionPerformanceOverlaySnapshot(
            decodeAgeMs = resolveAgeMs(nowMs, lastVideoDecodeTimestampMs()),
            renderAgeMs = resolveAgeMs(nowMs, lastVideoRenderTimestampMs()),
            controlState = controlState,
            streamingState = streamingState,
            targetPlayoutFps = targetPlayoutFps(),
            targetVideoBufferFrames = targetVideoBufferFrames(),
            lastNetworkLatencyMs = lastNetworkLatencyMs(),
            lastDownloadBytesPerSec = lastDownloadBytesPerSec(),
            decodeOnlyVideoModeEnabled = decodeOnlyVideoModeEnabled(),
            inputChannelReady = isInputChannelReady(),
            routeLabel = resolveRouteLabel(),
            rtcStatus = lastRtcStatusText
        )

        if (snapshot == lastSnapshot) {
            val cached = lastRenderedText
            if (cached != null) {
                return cached
            }
        }

        val rendered = CompanionPerformanceOverlayFormatter.format(snapshot = snapshot, strings = strings)
        lastSnapshot = snapshot
        lastRenderedText = rendered
        return rendered
    }

    private fun resolveAgeMs(nowMs: Long, lastTimestampMs: Long): Long {
        return if (lastTimestampMs > 0L) {
            nowMs - lastTimestampMs
        } else {
            -1L
        }
    }
}
