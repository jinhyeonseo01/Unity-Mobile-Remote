package com.clerin.unity.remote.companion

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionPerformanceOverlayFormatterTests {
    private val strings = TestStringResolver()

    @Test
    fun formatLatencyAndAge_returnDashWhenUnavailable() {
        assertEquals("-", CompanionPerformanceOverlayFormatter.formatLatency(-1, strings))
        assertEquals("-", CompanionPerformanceOverlayFormatter.formatAge(-1, strings))
    }

    @Test
    fun formatDownloadRate_formatsBytesKilobytesAndMegabytes() {
        assertEquals("512 B/s", CompanionPerformanceOverlayFormatter.formatDownloadRate(512, strings))
        assertEquals("2.0 KB/s", CompanionPerformanceOverlayFormatter.formatDownloadRate(2048, strings))
        assertEquals("3.00 MB/s", CompanionPerformanceOverlayFormatter.formatDownloadRate(3L * 1024L * 1024L, strings))
    }

    @Test
    fun format_buildsExpectedOverlayLines() {
        val text = CompanionPerformanceOverlayFormatter.format(
            snapshot = CompanionPerformanceOverlaySnapshot(
                decodeAgeMs = 100L,
                renderAgeMs = 50L,
                controlState = "connected",
                streamingState = "streaming",
                targetPlayoutFps = 60,
                targetVideoBufferFrames = 2,
                lastNetworkLatencyMs = 42L,
                lastDownloadBytesPerSec = 2048L,
                decodeOnlyVideoModeEnabled = false,
                inputChannelReady = true,
                routeLabel = "127.0.0.1:19090",
                rtcStatus = "rtc_started"
            ),
            strings = strings
        )

        assertTrue(text.contains("Performance"))
        assertTrue(text.contains("state=streaming  control=connected"))
        assertTrue(text.contains("latency=42ms  download=2.0 KB/s"))
        assertTrue(text.contains("route=127.0.0.1:19090"))
        assertTrue(text.contains("rtc=rtc_started"))
    }
}
