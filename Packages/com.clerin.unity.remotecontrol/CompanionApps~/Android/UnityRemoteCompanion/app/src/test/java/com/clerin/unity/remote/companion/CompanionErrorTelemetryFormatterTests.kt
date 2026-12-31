package com.clerin.unity.remote.companion

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionErrorTelemetryFormatterTests {
    @Test
    fun buildPayload_sanitizesNewlinesAndTruncates() {
        val throwable = IllegalStateException("line1\nline2\rline3")
        val payload = CompanionErrorTelemetryFormatter.buildPayload(
            scope = "runtime",
            throwable = throwable,
            fatal = true,
            threadName = "main",
            maxChars = 80
        )

        assertTrue(payload.contains("scope=runtime"))
        assertTrue(payload.contains("fatal=1"))
        assertTrue(payload.contains("thread=main"))
        assertFalse(payload.contains("\n"))
        assertFalse(payload.contains("\r"))
        assertTrue(payload.length <= 80)
    }
}
