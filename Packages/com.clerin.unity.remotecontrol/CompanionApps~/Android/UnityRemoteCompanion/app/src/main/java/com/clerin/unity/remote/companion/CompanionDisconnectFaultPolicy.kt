package com.clerin.unity.remote.companion

import java.util.Locale

internal object CompanionDisconnectFaultPolicy {
    private val expectedDisconnectSuppressionPrefixes = arrayOf(
        "manual_close",
        "shutdown",
        "connect_reset",
        "control_reconnect",
        "overlay_disconnect",
        "activity_destroy",
        "activity_finishing",
        "client_shutdown",
        "host_session_stopped"
    )

    private val neutralCloseStatusPrefixes = arrayOf(
        "manual_close",
        "shutdown",
        "connect_reset",
        "control_reconnect"
    )

    fun shouldStartExpectedDisconnectSuppression(reason: String): Boolean {
        val normalized = reason.trim().lowercase(Locale.US)
        return expectedDisconnectSuppressionPrefixes.any(normalized::startsWith)
    }

    fun shouldUseNeutralControlCloseStatus(reason: String): Boolean {
        val normalized = reason.trim().lowercase(Locale.US)
        return neutralCloseStatusPrefixes.any(normalized::startsWith)
    }

    fun shouldSuppressNonFatalRuntimeFault(expectedDisconnectActive: Boolean): Boolean {
        return expectedDisconnectActive
    }
}
