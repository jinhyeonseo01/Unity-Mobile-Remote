package com.clerin.unity.remote.companion.session

internal enum class CompanionNormalizedRtcStatusKind {
    Raw,
    VideoBufferFrames,
    VideoLayoutMode,
    OrientationRecoveryPath,
    OrientationFallbackStableStreamStarted,
    OrientationFallbackStableStreamReady,
    OrientationFallbackRestart,
    VideoSinkMode,
    VideoTrackAttached,
    VideoDecodeOnlyMode,
    JitterSpike,
    FirstFrameDecoded,
    FirstFrameRendered
}

internal enum class CompanionVideoLayoutMode {
    SettlingFit,
    Fit,
    Fill
}

internal enum class CompanionOrientationRecoveryPath {
    DynamicReconfigure,
    StableStream,
    Restart
}

internal data class CompanionNormalizedRtcStatus(
    val rawStatus: String,
    val kind: CompanionNormalizedRtcStatusKind,
    val telemetryEvent: CompanionRtcTelemetryEvent? = null,
    val effectiveVideoBufferFrames: Int? = null,
    val videoLayoutMode: CompanionVideoLayoutMode? = null,
    val orientationRecoveryPath: CompanionOrientationRecoveryPath? = null
)

internal object CompanionNormalizedRtcStatusNormalizer {
    fun normalize(status: String): CompanionNormalizedRtcStatus {
        val rawStatus = status.trim()
        if (rawStatus.isBlank()) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.Raw
            )
        }

        if (rawStatus.startsWith("video_decode_jitter_spike:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.JitterSpike,
                telemetryEvent = CompanionRtcTelemetryEvent(
                    telemetryType = "video_decode_jitter_spike",
                    telemetryPayload = rawStatus.substringAfter("video_decode_jitter_spike:", rawStatus)
                )
            )
        }

        if (rawStatus.equals("first_frame_decoded", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.FirstFrameDecoded
            )
        }

        if (rawStatus.equals("first_frame_rendered", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.FirstFrameRendered
            )
        }

        if (rawStatus.startsWith("video_buffer_frames:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoBufferFrames,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                effectiveVideoBufferFrames = rawStatus.substringAfter("video_buffer_frames:", "0").trim().toIntOrNull() ?: 0
            )
        }

        if (rawStatus.equals("video_layout_mode:settling_fit", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoLayoutMode,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                videoLayoutMode = CompanionVideoLayoutMode.SettlingFit
            )
        }

        if (rawStatus.equals("video_layout_mode:fit", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoLayoutMode,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                videoLayoutMode = CompanionVideoLayoutMode.Fit
            )
        }

        if (rawStatus.equals("video_layout_mode:fill", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoLayoutMode,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                videoLayoutMode = CompanionVideoLayoutMode.Fill
            )
        }

        if (rawStatus.equals("orientation_recovery_path:dynamic_reconfigure", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.OrientationRecoveryPath,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                orientationRecoveryPath = CompanionOrientationRecoveryPath.DynamicReconfigure
            )
        }

        if (rawStatus.equals("orientation_recovery_path:stable_stream", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.OrientationRecoveryPath,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                orientationRecoveryPath = CompanionOrientationRecoveryPath.StableStream
            )
        }

        if (rawStatus.equals("orientation_recovery_path:restart", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.OrientationRecoveryPath,
                telemetryEvent = videoStatusTelemetry(rawStatus),
                orientationRecoveryPath = CompanionOrientationRecoveryPath.Restart
            )
        }

        if (rawStatus.startsWith("orientation_dynamic_reconfigure_fallback_stable_stream_started:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.OrientationFallbackStableStreamStarted,
                telemetryEvent = videoStatusTelemetry(rawStatus)
            )
        }

        if (rawStatus.startsWith("orientation_dynamic_reconfigure_fallback_stable_stream_ready:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.OrientationFallbackStableStreamReady,
                telemetryEvent = videoStatusTelemetry(rawStatus)
            )
        }

        if (rawStatus.startsWith("orientation_dynamic_reconfigure_fallback_restart:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.OrientationFallbackRestart,
                telemetryEvent = videoStatusTelemetry(rawStatus)
            )
        }

        if (rawStatus.startsWith("video_sink_mode:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoSinkMode,
                telemetryEvent = videoStatusTelemetry(rawStatus)
            )
        }

        if (rawStatus.equals("video_track_attached", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoTrackAttached,
                telemetryEvent = videoStatusTelemetry(rawStatus)
            )
        }

        if (rawStatus.startsWith("video_decode_only_mode:", ignoreCase = true)) {
            return CompanionNormalizedRtcStatus(
                rawStatus = rawStatus,
                kind = CompanionNormalizedRtcStatusKind.VideoDecodeOnlyMode,
                telemetryEvent = videoStatusTelemetry(rawStatus)
            )
        }

        return CompanionNormalizedRtcStatus(
            rawStatus = rawStatus,
            kind = CompanionNormalizedRtcStatusKind.Raw
        )
    }

    private fun videoStatusTelemetry(rawStatus: String): CompanionRtcTelemetryEvent {
        return CompanionRtcTelemetryEvent(
            telemetryType = "video_status",
            telemetryPayload = rawStatus
        )
    }
}
