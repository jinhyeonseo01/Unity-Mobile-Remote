package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.session.CompanionNormalizedRtcStatusNormalizer
import org.junit.Assert.assertEquals
import org.junit.Test

class CompanionStatusTextTests {
    private val statusText = CompanionStatusText(TestStringResolver())

    @Test
    fun hostState_mapsKnownAndUnknownStates() {
        assertEquals(
            "Ready: device is connected. Press Play in Unity Editor to start video.",
            statusText.hostState("standby")
        )
        assertEquals(
            "Host state: custom_state",
            statusText.hostState("custom_state")
        )
    }

    @Test
    fun runtimeWarning_usesUnexpectedErrorFallbackWhenMessageMissing() {
        assertEquals(
            "Runtime warning (sensor): unexpected_error",
            statusText.runtimeWarning("sensor", null)
        )
    }

    @Test
    fun controlClosedExpected_usesNeutralDisconnectedStatus() {
        assertEquals(
            "Disconnected from host. Tap Auto Detect to reconnect.",
            statusText.controlClosedExpected()
        )
    }

    @Test
    fun rtcAndControlStates_useResourceFormatting() {
        assertEquals("RTC: rtc_started", statusText.rtcStatus(normalize("rtc_started")))
        assertEquals(
            "RTC: adaptive playout buffer is now 1 frame(s).",
            statusText.rtcStatus(normalize("video_buffer_frames:1"))
        )
        assertEquals(
            "RTC: layout is settling. Keeping the full frame visible before committing to fill.",
            statusText.rtcStatus(normalize("video_layout_mode:settling_fit"))
        )
        assertEquals(
            "RTC: fit mode keeps the full frame visible. Black bars can remain.",
            statusText.rtcStatus(normalize("video_layout_mode:fit"))
        )
        assertEquals(
            "RTC: fill mode removes bars by cropping the outer edges.",
            statusText.rtcStatus(normalize("video_layout_mode:fill"))
        )
        assertEquals(
            "RTC: orientation recovery updated the host stream to the new device aspect.",
            statusText.rtcStatus(normalize("orientation_recovery_path:dynamic_reconfigure"))
        )
        assertEquals(
            "RTC: orientation recovery is restoring the previous stream while continuity is re-validated.",
            statusText.rtcStatus(normalize("orientation_dynamic_reconfigure_fallback_stable_stream_started:reason=client_ready_timeout"))
        )
        assertEquals(
            "RTC: orientation recovery restored the previous stream and adapted layout locally.",
            statusText.rtcStatus(normalize("orientation_dynamic_reconfigure_fallback_stable_stream_ready:reason=client_ready_timeout"))
        )
        assertEquals(
            "RTC: orientation recovery restored the previous stream and adapted layout locally.",
            statusText.rtcStatus(normalize("orientation_recovery_path:stable_stream"))
        )
        assertEquals(
            "RTC: orientation recovery is restarting the stream as a last resort.",
            statusText.rtcStatus(normalize("orientation_recovery_path:restart"))
        )
        assertEquals("connected", statusText.controlStateConnected())
        assertEquals("standby", statusText.streamingStateStandby())
    }

    private fun normalize(rawStatus: String) = CompanionNormalizedRtcStatusNormalizer.normalize(rawStatus)
}
