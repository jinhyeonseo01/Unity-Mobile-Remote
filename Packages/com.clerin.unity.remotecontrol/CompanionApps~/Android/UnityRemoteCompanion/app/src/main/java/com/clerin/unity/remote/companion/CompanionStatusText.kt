package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.ui.CompanionFullscreenConnectionPopupContent
import com.clerin.unity.remote.companion.ui.CompanionFullscreenConnectionPopupState
import android.content.Context
import com.clerin.unity.remote.companion.session.CompanionNormalizedRtcStatus
import com.clerin.unity.remote.companion.session.CompanionNormalizedRtcStatusKind
import com.clerin.unity.remote.companion.session.CompanionOrientationRecoveryPath
import com.clerin.unity.remote.companion.session.CompanionVideoLayoutMode
import java.util.Locale

internal fun interface CompanionStringResolver {
    fun resolve(id: Int, vararg formatArgs: Any): String
}

internal class AndroidCompanionStringResolver(
    private val context: Context
) : CompanionStringResolver {
    override fun resolve(id: Int, vararg formatArgs: Any): String {
        return if (formatArgs.isEmpty()) {
            context.getString(id)
        } else {
            context.getString(id, *formatArgs)
        }
    }
}

internal class CompanionStatusText(
    private val strings: CompanionStringResolver
) {
    fun standbyWaiting(): String = strings.resolve(R.string.status_standby_waiting)

    fun disconnectedTapAutoDetect(): String = strings.resolve(R.string.status_disconnected_tap_auto_detect)

    fun fullscreenConnectionPopup(
        state: CompanionFullscreenConnectionPopupState
    ): CompanionFullscreenConnectionPopupContent? {
        return when (state) {
            CompanionFullscreenConnectionPopupState.HIDDEN -> null
            CompanionFullscreenConnectionPopupState.DISCONNECTED -> CompanionFullscreenConnectionPopupContent(
                title = strings.resolve(R.string.popup_fullscreen_connection_disconnected_title),
                message = strings.resolve(R.string.popup_fullscreen_connection_disconnected_message)
            )
            CompanionFullscreenConnectionPopupState.WAITING -> CompanionFullscreenConnectionPopupContent(
                title = strings.resolve(R.string.popup_fullscreen_connection_waiting_title),
                message = strings.resolve(R.string.popup_fullscreen_connection_waiting_message)
            )
            CompanionFullscreenConnectionPopupState.RETRYING -> CompanionFullscreenConnectionPopupContent(
                title = strings.resolve(R.string.popup_fullscreen_connection_retrying_title),
                message = strings.resolve(R.string.popup_fullscreen_connection_retrying_message)
            )
        }
    }

    fun manualIpFallbackDisabled(): String = strings.resolve(R.string.status_manual_fallback_disabled)

    fun enterManualHostFirst(): String = strings.resolve(R.string.status_enter_manual_host)

    fun overlayHiddenUntilExit(): String = strings.resolve(R.string.status_overlay_hidden_until_exit)

    fun hostError(error: String?): String = strings.resolve(
        R.string.status_host_error,
        error?.takeIf { it.isNotBlank() } ?: strings.resolve(R.string.label_unknown)
    )

    fun unhandledControlMessage(type: String?): String = strings.resolve(
        R.string.debug_unhandled_control_message,
        type?.takeIf { it.isNotBlank() } ?: strings.resolve(R.string.label_unknown)
    )

    fun autoDetectConnectionInProgress(): String = strings.resolve(R.string.status_auto_detect_in_progress)

    fun autoDetectProbingUsbWifi(): String = strings.resolve(R.string.status_auto_detect_probing)

    fun autoDetectWaitingLoopbackHandshake(): String = strings.resolve(R.string.status_auto_detect_waiting_loopback_handshake)

    fun autoDetectWaitingHostHandshake(): String = strings.resolve(R.string.status_auto_detect_waiting_host_handshake)

    fun autoDetectNoHostFound(): String = strings.resolve(R.string.status_auto_detect_no_host)

    fun autoDetectFallbackConnecting(endpointLabel: String): String = strings.resolve(
        R.string.status_auto_detect_fallback_connecting,
        endpointLabel
    )

    fun sessionLeaseGranted(): String = strings.resolve(R.string.status_session_lease_granted)

    fun sessionStartRequested(): String = strings.resolve(R.string.status_session_start_requested)

    fun sessionStoppedByHost(): String = strings.resolve(R.string.status_session_stopped_by_host)

    fun rtcStatus(status: CompanionNormalizedRtcStatus): String {
        return when (status.kind) {
            CompanionNormalizedRtcStatusKind.VideoBufferFrames -> strings.resolve(
                R.string.status_rtc_video_buffer_frames,
                status.effectiveVideoBufferFrames ?: 0
            )
            CompanionNormalizedRtcStatusKind.VideoLayoutMode -> when (status.videoLayoutMode) {
                CompanionVideoLayoutMode.SettlingFit -> strings.resolve(R.string.status_rtc_video_layout_settling_fit)
                CompanionVideoLayoutMode.Fit -> strings.resolve(R.string.status_rtc_video_layout_fit)
                CompanionVideoLayoutMode.Fill -> strings.resolve(R.string.status_rtc_video_layout_fill)
                null -> strings.resolve(R.string.status_rtc, status.rawStatus)
            }
            CompanionNormalizedRtcStatusKind.OrientationRecoveryPath -> when (status.orientationRecoveryPath) {
                CompanionOrientationRecoveryPath.DynamicReconfigure ->
                    strings.resolve(R.string.status_rtc_orientation_recovery_dynamic_reconfigure)
                CompanionOrientationRecoveryPath.StableStream ->
                    strings.resolve(R.string.status_rtc_orientation_recovery_stable_stream)
                CompanionOrientationRecoveryPath.Restart ->
                    strings.resolve(R.string.status_rtc_orientation_recovery_restart)
                null -> strings.resolve(R.string.status_rtc, status.rawStatus)
            }
            CompanionNormalizedRtcStatusKind.OrientationFallbackStableStreamStarted ->
                strings.resolve(R.string.status_rtc_orientation_recovery_stable_stream_started)
            CompanionNormalizedRtcStatusKind.OrientationFallbackStableStreamReady ->
                strings.resolve(R.string.status_rtc_orientation_recovery_stable_stream)
            CompanionNormalizedRtcStatusKind.OrientationFallbackRestart ->
                strings.resolve(R.string.status_rtc_orientation_recovery_restart)
            else -> strings.resolve(R.string.status_rtc, status.rawStatus)
        }
    }

    fun inputChannelReady(ready: Boolean): String = strings.resolve(
        if (ready) R.string.status_input_channel_ready else R.string.status_input_channel_unavailable
    )

    fun decodeOnlyMode(enabled: Boolean): String = strings.resolve(
        if (enabled) {
            R.string.status_decode_only_enabled
        } else {
            R.string.status_decode_only_disabled
        }
    )

    fun sensorStreaming(enabled: Boolean): String = strings.resolve(
        if (enabled) {
            R.string.status_sensor_streaming_enabled
        } else {
            R.string.status_sensor_streaming_disabled
        }
    )

    fun hostState(hostState: String?): String {
        return when (hostState?.trim()?.lowercase(Locale.US)) {
            "standby" -> strings.resolve(R.string.status_host_state_standby)
            "streaming" -> strings.resolve(R.string.status_host_state_streaming)
            "stopped" -> strings.resolve(R.string.status_host_state_stopped)
            else -> strings.resolve(
                R.string.status_host_state_unknown,
                hostState?.takeIf { it.isNotBlank() } ?: strings.resolve(R.string.label_unknown)
            )
        }
    }

    fun controlConnected(endpointLabel: String): String = strings.resolve(
        R.string.status_control_connected,
        endpointLabel
    )

    fun controlConnectedWaitingHandshake(endpointLabel: String): String = strings.resolve(
        R.string.status_control_connected_waiting_handshake,
        endpointLabel
    )

    fun controlReconnectingKeepingStream(): String = strings.resolve(R.string.status_control_reconnecting_keep_stream)

    fun controlClosedExpected(): String = disconnectedTapAutoDetect()

    fun controlClosed(reason: String): String = strings.resolve(R.string.status_control_closed, reason)

    fun controlError(error: String): String = strings.resolve(R.string.status_control_error, error)

    fun controlHandshakeRetry(endpointLabel: String): String = strings.resolve(
        R.string.status_control_handshake_retry,
        endpointLabel
    )

    fun runtimeWarning(scope: String, message: String?): String = strings.resolve(
        R.string.status_runtime_warning,
        scope,
        message?.takeIf { it.isNotBlank() } ?: strings.resolve(R.string.label_unexpected_error)
    )

    fun advancedToggle(expanded: Boolean): String = strings.resolve(
        if (expanded) R.string.action_advanced_collapse else R.string.action_advanced_expand
    )

    fun controlStateConnected(): String = strings.resolve(R.string.perf_control_connected)

    fun controlStateConnecting(): String = strings.resolve(R.string.perf_control_connecting)

    fun controlStateIdle(): String = strings.resolve(R.string.perf_control_idle)

    fun streamingStateStreaming(): String = strings.resolve(R.string.perf_streaming_streaming)

    fun streamingStateStandby(): String = strings.resolve(R.string.perf_streaming_standby)
}

internal data class CompanionPerformanceOverlaySnapshot(
    val decodeAgeMs: Long,
    val renderAgeMs: Long,
    val controlState: String,
    val streamingState: String,
    val targetPlayoutFps: Int,
    val targetVideoBufferFrames: Int,
    val lastNetworkLatencyMs: Long,
    val lastDownloadBytesPerSec: Long,
    val decodeOnlyVideoModeEnabled: Boolean,
    val inputChannelReady: Boolean,
    val routeLabel: String,
    val rtcStatus: String
)

internal object CompanionPerformanceOverlayFormatter {
    fun format(
        snapshot: CompanionPerformanceOverlaySnapshot,
        strings: CompanionStringResolver
    ): String {
        val lines = listOf(
            strings.resolve(R.string.perf_title),
            strings.resolve(R.string.perf_line_state_control, snapshot.streamingState, snapshot.controlState),
            strings.resolve(R.string.perf_line_target_buffer, snapshot.targetPlayoutFps, snapshot.targetVideoBufferFrames),
            strings.resolve(
                R.string.perf_line_latency_download,
                formatLatency(snapshot.lastNetworkLatencyMs, strings),
                formatDownloadRate(snapshot.lastDownloadBytesPerSec, strings)
            ),
            strings.resolve(
                R.string.perf_line_decode_render_age,
                formatAge(snapshot.decodeAgeMs, strings),
                formatAge(snapshot.renderAgeMs, strings)
            ),
            strings.resolve(
                R.string.perf_line_decode_only_input_ready,
                if (snapshot.decodeOnlyVideoModeEnabled) 1 else 0,
                if (snapshot.inputChannelReady) 1 else 0
            ),
            strings.resolve(R.string.perf_line_route, snapshot.routeLabel),
            strings.resolve(R.string.perf_line_rtc, snapshot.rtcStatus.take(64))
        )
        return lines.joinToString(separator = "\n")
    }

    internal fun formatLatency(latencyMs: Long, strings: CompanionStringResolver): String {
        return if (latencyMs >= 0L) {
            strings.resolve(R.string.perf_value_ms, latencyMs)
        } else {
            strings.resolve(R.string.label_not_available)
        }
    }

    internal fun formatAge(ageMs: Long, strings: CompanionStringResolver): String {
        return if (ageMs >= 0L) {
            strings.resolve(R.string.perf_value_ms, ageMs)
        } else {
            strings.resolve(R.string.label_not_available)
        }
    }

    internal fun formatDownloadRate(bytesPerSec: Long, strings: CompanionStringResolver): String {
        if (bytesPerSec < 0L) {
            return strings.resolve(R.string.label_not_available)
        }

        val kb = 1024.0
        val mb = kb * 1024.0
        val bytes = bytesPerSec.toDouble()
        return when {
            bytes >= mb -> strings.resolve(R.string.perf_value_mb_per_sec, String.format(Locale.US, "%.2f", bytes / mb))
            bytes >= kb -> strings.resolve(R.string.perf_value_kb_per_sec, String.format(Locale.US, "%.1f", bytes / kb))
            else -> strings.resolve(R.string.perf_value_b_per_sec, bytesPerSec)
        }
    }
}
