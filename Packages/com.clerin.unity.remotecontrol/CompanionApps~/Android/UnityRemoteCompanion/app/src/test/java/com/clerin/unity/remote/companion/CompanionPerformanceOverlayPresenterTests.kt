package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.session.CompanionNormalizedRtcStatusNormalizer
import org.junit.Assert.assertNotSame
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionPerformanceOverlayPresenterTests {
    private val strings = TestStringResolver()
    private val statusText = CompanionStatusText(strings)

    @Test
    fun buildText_reusesRenderedStringWhenSnapshotIsUnchanged() {
        val presenter = createPresenter()

        val first = presenter.buildText(displayRtc("video_layout_mode:fit"))
        val second = presenter.buildText(displayRtc("video_layout_mode:fit"))

        assertSame(first, second)
    }

    @Test
    fun buildText_rerendersWhenSnapshotChanges() {
        var latencyMs = 42L
        val presenter = createPresenter(
            lastNetworkLatencyMs = { latencyMs }
        )

        val first = presenter.buildText(displayRtc("video_layout_mode:fit"))
        latencyMs = 84L
        val second = presenter.buildText(displayRtc("video_layout_mode:fit"))

        assertNotSame(first, second)
        assertTrue(second.contains("84ms"))
    }

    @Test
    fun buildText_rerendersWhenRouteLabelChanges() {
        var routeLabel = "127.0.0.1:19090"
        val presenter = createPresenter(
            resolveRouteLabel = { routeLabel }
        )

        val first = presenter.buildText(displayRtc("video_layout_mode:fit"))
        routeLabel = "10.0.2.2:19090"
        val second = presenter.buildText(displayRtc("video_layout_mode:fit"))

        assertNotSame(first, second)
        assertTrue(second.contains("route=10.0.2.2:19090"))
    }

    @Test
    fun buildText_rerendersWhenRtcStatusChanges() {
        val presenter = createPresenter()

        val first = presenter.buildText(displayRtc("video_layout_mode:fit"))
        val second = presenter.buildText(displayRtc("stream_ready"))

        assertNotSame(first, second)
        assertTrue(second.contains("rtc=RTC: stream_ready"))
    }

    @Test
    fun buildText_rerendersWhenDisplayedAgeChanges() {
        var nowMs = 2_000L
        val presenter = createPresenter(
            nowMsProvider = { nowMs }
        )

        val first = presenter.buildText(displayRtc("video_layout_mode:fit"))
        nowMs = 2_001L
        val second = presenter.buildText(displayRtc("video_layout_mode:fit"))

        assertNotSame(first, second)
        assertTrue(second.contains("decode_age=101ms  render_age=51ms"))
    }

    @Test
    fun buildText_reusesRenderedStringWhenClockAdvancesButDisplayedAgesStaySame() {
        var nowMs = 2_000L
        var lastDecodeTimestampMs = 1_900L
        var lastRenderTimestampMs = 1_950L
        val presenter = createPresenter(
            nowMsProvider = { nowMs },
            lastVideoDecodeTimestampMs = { lastDecodeTimestampMs },
            lastVideoRenderTimestampMs = { lastRenderTimestampMs }
        )

        val first = presenter.buildText(displayRtc("video_layout_mode:fit"))
        nowMs = 2_100L
        lastDecodeTimestampMs = 2_000L
        lastRenderTimestampMs = 2_050L
        val second = presenter.buildText(displayRtc("video_layout_mode:fit"))

        assertSame(first, second)
    }

    private fun createPresenter(
        resolveRouteLabel: () -> String = { "127.0.0.1:19090" },
        lastNetworkLatencyMs: () -> Long = { 42L },
        lastVideoDecodeTimestampMs: () -> Long = { 1_900L },
        lastVideoRenderTimestampMs: () -> Long = { 1_950L },
        nowMsProvider: () -> Long = { 2_000L }
    ): CompanionPerformanceOverlayPresenter {
        return CompanionPerformanceOverlayPresenter(
            strings = strings,
            statusText = this.statusText,
            hasActiveRtcSession = { true },
            isControlClientConnected = { true },
            isControlClientActive = { true },
            resolveRouteLabel = resolveRouteLabel,
            targetPlayoutFps = { 60 },
            targetVideoBufferFrames = { 2 },
            lastNetworkLatencyMs = lastNetworkLatencyMs,
            lastDownloadBytesPerSec = { 2048L },
            decodeOnlyVideoModeEnabled = { false },
            isInputChannelReady = { true },
            lastVideoDecodeTimestampMs = lastVideoDecodeTimestampMs,
            lastVideoRenderTimestampMs = lastVideoRenderTimestampMs,
            nowMsProvider = nowMsProvider
        )
    }

    private fun displayRtc(rawStatus: String): String {
        return statusText.rtcStatus(CompanionNormalizedRtcStatusNormalizer.normalize(rawStatus))
    }
}
