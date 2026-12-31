package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.protocol.ControlMessage

internal class CompanionRuntimeErrorReporter(
    private val activeSessionIdProvider: () -> String?,
    private val pairingTokenProvider: () -> String?,
    private val sendControlBestEffortNoThrow: (ControlMessage) -> Unit,
    private val maxPayloadChars: Int = CompanionAppConfig.maxErrorTelemetryPayloadChars
) {
    fun report(
        scope: String,
        throwable: Throwable,
        fatal: Boolean,
        threadName: String = Thread.currentThread().name
    ) {
        val currentSessionId = activeSessionIdProvider()
        if (currentSessionId.isNullOrBlank()) {
            return
        }

        val payload = CompanionErrorTelemetryFormatter.buildPayload(
            scope = scope,
            throwable = throwable,
            fatal = fatal,
            threadName = threadName,
            maxChars = maxPayloadChars
        )

        sendControlBestEffortNoThrow(
            ControlMessage(
                type = CompanionAppConfig.Protocol.msgTelemetryEvent,
                sessionId = currentSessionId,
                telemetryType = if (fatal) "app_crash" else "app_runtime_error",
                telemetryPayload = payload,
                pairingToken = pairingTokenProvider()
            )
        )
    }
}
