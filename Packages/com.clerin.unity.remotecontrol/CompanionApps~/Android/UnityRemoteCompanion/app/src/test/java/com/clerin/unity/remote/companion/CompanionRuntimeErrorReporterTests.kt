package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.protocol.ControlMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class CompanionRuntimeErrorReporterTests {
    @Test
    fun report_skipsTelemetryWhenNoActiveSessionExists() {
        var sent: ControlMessage? = null
        val reporter = CompanionRuntimeErrorReporter(
            activeSessionIdProvider = { null },
            pairingTokenProvider = { "pairing-token" },
            sendControlBestEffortNoThrow = { sent = it }
        )

        reporter.report(scope = "runtime", throwable = IllegalStateException("boom"), fatal = false)

        assertNull(sent)
    }

    @Test
    fun report_sendsTelemetryPayloadWhenSessionExists() {
        var sent: ControlMessage? = null
        val reporter = CompanionRuntimeErrorReporter(
            activeSessionIdProvider = { "session-123" },
            pairingTokenProvider = { "pairing-token" },
            sendControlBestEffortNoThrow = { sent = it },
            maxPayloadChars = 256
        )

        reporter.report(scope = "runtime", throwable = IllegalStateException("boom"), fatal = false)

        requireNotNull(sent)
        assertEquals(CompanionAppConfig.Protocol.msgTelemetryEvent, sent?.type)
        assertEquals("session-123", sent?.sessionId)
        assertEquals("app_runtime_error", sent?.telemetryType)
        assertEquals("pairing-token", sent?.pairingToken)
    }
}
