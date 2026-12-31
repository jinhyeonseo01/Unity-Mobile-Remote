package com.clerin.unity.remote.companion

import java.util.Locale

internal class TestStringResolver : CompanionStringResolver {
    override fun resolve(id: Int, vararg formatArgs: Any): String {
        val template = when (id) {
            R.string.status_standby_waiting -> "Standby: waiting to find host"
            R.string.status_disconnected_tap_auto_detect -> "Disconnected from host. Tap Auto Detect to reconnect."
            R.string.status_manual_fallback_disabled -> "Manual IP fallback is disabled by host policy."
            R.string.status_enter_manual_host -> "Enter manual host IP first."
            R.string.status_host_error -> "Host error: %s"
            R.string.debug_unhandled_control_message -> "Unhandled control message type=%s"
            R.string.status_auto_detect_in_progress -> "Auto detect: connection already in progress..."
            R.string.status_auto_detect_probing -> "Auto detect: probing USB and Wi-Fi broadcast..."
            R.string.status_auto_detect_waiting_loopback_handshake -> "Auto detect: waiting loopback handshake..."
            R.string.status_auto_detect_waiting_host_handshake -> "Auto detect: waiting for host handshake..."
            R.string.status_auto_detect_no_host -> "No host found. Open Advanced for manual IP fallback."
            R.string.status_auto_detect_fallback_connecting -> "Find fallback: connecting via %s"
            R.string.status_session_lease_granted -> "Session lease granted."
            R.string.status_session_start_requested -> "Session start requested."
            R.string.status_session_stopped_by_host -> "Session stopped by host."
            R.string.status_rtc -> "RTC: %s"
            R.string.status_rtc_video_buffer_frames -> "RTC: adaptive playout buffer is now %d frame(s)."
            R.string.status_rtc_video_layout_fit ->
                "RTC: fit mode keeps the full frame visible. Black bars can remain."
            R.string.status_rtc_video_layout_fill ->
                "RTC: fill mode removes bars by cropping the outer edges."
            R.string.status_rtc_orientation_recovery_dynamic_reconfigure ->
                "RTC: orientation recovery updated the host stream to the new device aspect."
            R.string.status_rtc_orientation_recovery_stable_stream_started ->
                "RTC: orientation recovery is restoring the previous stream while continuity is re-validated."
            R.string.status_rtc_orientation_recovery_stable_stream ->
                "RTC: orientation recovery restored the previous stream and adapted layout locally."
            R.string.status_rtc_orientation_recovery_restart ->
                "RTC: orientation recovery is restarting the stream as a last resort."
            R.string.status_input_channel_ready -> "Input channel ready."
            R.string.status_input_channel_unavailable -> "Input channel unavailable."
            R.string.status_decode_only_enabled -> "Companion decode-only mode enabled by host."
            R.string.status_decode_only_disabled -> "Companion decode-only mode disabled by host."
            R.string.status_sensor_streaming_enabled -> "Sensor streaming enabled by host."
            R.string.status_sensor_streaming_disabled -> "Sensor streaming disabled by host."
            R.string.status_host_state_standby ->
                "Ready: device is connected. Press Play in Unity Editor to start video."
            R.string.status_host_state_streaming -> "Host is streaming. Waiting for session media..."
            R.string.status_host_state_stopped -> "Host is stopped. Start Standby in Unity Editor."
            R.string.status_host_state_unknown -> "Host state: %s"
            R.string.status_control_connected -> "Connected: %s"
            R.string.status_control_connected_waiting_handshake ->
                "Socket connected: %s (waiting host handshake...)"
            R.string.status_control_reconnecting_keep_stream ->
                "Control reconnecting. Active stream is kept alive."
            R.string.status_control_closed -> "Control channel closed (%s)."
            R.string.status_control_error -> "Control channel error: %s"
            R.string.status_control_handshake_retry ->
                "Connected socket did not receive host handshake (%s). Retrying..."
            R.string.status_runtime_warning -> "Runtime warning (%s): %s"
            R.string.status_overlay_hidden_until_exit -> "Overlay hidden until fullscreen is exited."
            R.string.popup_fullscreen_connection_disconnected_title -> "Connection Lost"
            R.string.popup_fullscreen_connection_disconnected_message ->
                "Waiting for the host connection to resume."
            R.string.popup_fullscreen_connection_waiting_title -> "Waiting for Host"
            R.string.popup_fullscreen_connection_waiting_message ->
                "Trying to restore the fullscreen session."
            R.string.popup_fullscreen_connection_retrying_title -> "Retrying Connection"
            R.string.popup_fullscreen_connection_retrying_message ->
                "Fast reconnect is active. Restoring the session."
            R.string.action_advanced_expand -> "Advanced ▼"
            R.string.action_advanced_collapse -> "Advanced ▲"
            R.string.perf_title -> "Performance"
            R.string.perf_line_state_control -> "state=%s  control=%s"
            R.string.perf_line_target_buffer -> "target_fps=%d  buffer=%d"
            R.string.perf_line_latency_download -> "latency=%s  download=%s"
            R.string.perf_line_decode_render_age -> "decode_age=%s  render_age=%s"
            R.string.perf_line_decode_only_input_ready -> "decode_only=%d  input_ready=%d"
            R.string.perf_line_route -> "route=%s"
            R.string.perf_line_rtc -> "rtc=%s"
            R.string.perf_value_ms -> "%dms"
            R.string.perf_value_mb_per_sec -> "%s MB/s"
            R.string.perf_value_kb_per_sec -> "%s KB/s"
            R.string.perf_value_b_per_sec -> "%d B/s"
            R.string.perf_control_connected -> "connected"
            R.string.perf_control_connecting -> "connecting"
            R.string.perf_control_idle -> "idle"
            R.string.perf_streaming_streaming -> "streaming"
            R.string.perf_streaming_standby -> "standby"
            R.string.label_not_available -> "-"
            R.string.label_unknown -> "unknown"
            R.string.label_unexpected_error -> "unexpected_error"
            else -> error("Unsupported string resource id: $id")
        }
        return if (formatArgs.isEmpty()) {
            template
        } else {
            String.format(Locale.US, template, *formatArgs)
        }
    }
}
