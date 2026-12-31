package com.clerin.unity.remote.companion.session

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class CompanionSessionRuntimeSupportTests {
    @Test
    fun normalize_returnsJitterTelemetryEvent() {
        val event = CompanionNormalizedRtcStatusNormalizer.normalize("video_decode_jitter_spike:schema=v2,delta=44").telemetryEvent

        requireNotNull(event)
        assertEquals("video_decode_jitter_spike", event.telemetryType)
        assertEquals("schema=v2,delta=44", event.telemetryPayload)
    }

    @Test
    fun normalize_returnsVideoStatusTelemetryEvent() {
        val event = CompanionNormalizedRtcStatusNormalizer.normalize("video_sink_mode:buffered(2)").telemetryEvent

        requireNotNull(event)
        assertEquals("video_status", event.telemetryType)
        assertEquals("video_sink_mode:buffered(2)", event.telemetryPayload)
    }

    @Test
    fun normalize_returnsVideoStatusTelemetryEvent_forAdaptiveBufferFrames() {
        val normalized = CompanionNormalizedRtcStatusNormalizer.normalize("video_buffer_frames:1")
        val event = normalized.telemetryEvent

        requireNotNull(event)
        assertEquals(CompanionNormalizedRtcStatusKind.VideoBufferFrames, normalized.kind)
        assertEquals(1, normalized.effectiveVideoBufferFrames)
        assertEquals("video_status", event.telemetryType)
        assertEquals("video_buffer_frames:1", event.telemetryPayload)
    }

    @Test
    fun normalize_returnsVideoStatusTelemetryEvent_forOrientationRecoveryPath() {
        val normalized = CompanionNormalizedRtcStatusNormalizer.normalize("orientation_recovery_path:stable_stream")
        val event = normalized.telemetryEvent

        requireNotNull(event)
        assertEquals(CompanionNormalizedRtcStatusKind.OrientationRecoveryPath, normalized.kind)
        assertEquals(CompanionOrientationRecoveryPath.StableStream, normalized.orientationRecoveryPath)
        assertEquals("video_status", event.telemetryType)
        assertEquals("orientation_recovery_path:stable_stream", event.telemetryPayload)
    }

    @Test
    fun normalize_returnsVideoStatusTelemetryEvent_forStableStreamRollbackStarted() {
        val normalized = CompanionNormalizedRtcStatusNormalizer.normalize(
            "orientation_dynamic_reconfigure_fallback_stable_stream_started:reason=client_ready_timeout"
        )
        val event = normalized.telemetryEvent

        requireNotNull(event)
        assertEquals(CompanionNormalizedRtcStatusKind.OrientationFallbackStableStreamStarted, normalized.kind)
        assertEquals("video_status", event.telemetryType)
        assertEquals(
            "orientation_dynamic_reconfigure_fallback_stable_stream_started:reason=client_ready_timeout",
            event.telemetryPayload
        )
    }

    @Test
    fun normalize_setsTypedKindForLayoutAndTrackStatuses() {
        val layout = CompanionNormalizedRtcStatusNormalizer.normalize("video_layout_mode:fit")
        val trackAttached = CompanionNormalizedRtcStatusNormalizer.normalize("video_track_attached")

        assertEquals(CompanionNormalizedRtcStatusKind.VideoLayoutMode, layout.kind)
        assertEquals(CompanionVideoLayoutMode.Fit, layout.videoLayoutMode)
        assertEquals("video_status", requireNotNull(layout.telemetryEvent).telemetryType)

        assertEquals(CompanionNormalizedRtcStatusKind.VideoTrackAttached, trackAttached.kind)
        assertEquals("video_status", requireNotNull(trackAttached.telemetryEvent).telemetryType)
    }

    @Test
    fun normalize_returnsNullForNonTelemetryStatus() {
        val normalized = CompanionNormalizedRtcStatusNormalizer.normalize("rtc_started")
        assertEquals(CompanionNormalizedRtcStatusKind.Raw, normalized.kind)
        assertNull(normalized.telemetryEvent)
    }

    @Test
    fun normalizeVideoBufferFrames_clampsRange() {
        assertEquals(0, CompanionRuntimeHintNormalizer.normalizeVideoBufferFrames(-1, 0, 8))
        assertEquals(8, CompanionRuntimeHintNormalizer.normalizeVideoBufferFrames(12, 0, 8))
        assertEquals(3, CompanionRuntimeHintNormalizer.normalizeVideoBufferFrames(3, 0, 8))
    }

    @Test
    fun sessionIdentityPolicy_restartsRtcWhenIncomingSessionChanges() {
        val shouldRestart = CompanionSessionIdentityPolicy.shouldRestartRtcForIncomingSession(
            currentSessionId = "session-a",
            incomingSessionId = "session-b",
            hasRtcClient = true,
            sessionLeaseActive = true
        )

        assertEquals(true, shouldRestart)
    }

    @Test
    fun sessionIdentityPolicy_ignoresSameOrBlankSessionIds() {
        assertEquals(
            false,
            CompanionSessionIdentityPolicy.shouldRestartRtcForIncomingSession(
                currentSessionId = "session-a",
                incomingSessionId = "session-a",
                hasRtcClient = true,
                sessionLeaseActive = true
            )
        )
        assertEquals(
            false,
            CompanionSessionIdentityPolicy.shouldRestartRtcForIncomingSession(
                currentSessionId = "session-a",
                incomingSessionId = null,
                hasRtcClient = true,
                sessionLeaseActive = true
            )
        )
    }
}
