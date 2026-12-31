package com.clerin.unity.remote.companion.session

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ControlRouteTimingPolicyTests {
    @Test
    fun resolveHandshakeTimeoutMs_usesStandbyBudgetWithoutActiveRtcSession() {
        val timeoutMs = ControlRouteTimingPolicy.resolveHandshakeTimeoutMs(
            hasActiveRtcSession = false,
            standbyHandshakeTimeoutMs = 900L,
            streamingReconnectHandshakeTimeoutMs = 2500L
        )

        assertEquals(900L, timeoutMs)
    }

    @Test
    fun resolveHandshakeTimeoutMs_usesStreamingReconnectBudgetDuringActiveSessionRecovery() {
        val timeoutMs = ControlRouteTimingPolicy.resolveHandshakeTimeoutMs(
            hasActiveRtcSession = true,
            standbyHandshakeTimeoutMs = 900L,
            streamingReconnectHandshakeTimeoutMs = 2500L
        )

        assertEquals(2500L, timeoutMs)
    }

    @Test
    fun resolveStaleTimeoutMs_switchesBetweenStandbyAndStreamingBudgets() {
        assertEquals(
            7000L,
            ControlRouteTimingPolicy.resolveStaleTimeoutMs(
                hasActiveRtcSession = false,
                standbyStaleTimeoutMs = 7000L,
                streamingStaleTimeoutMs = 12000L
            )
        )
        assertEquals(
            12000L,
            ControlRouteTimingPolicy.resolveStaleTimeoutMs(
                hasActiveRtcSession = true,
                standbyStaleTimeoutMs = 7000L,
                streamingStaleTimeoutMs = 12000L
            )
        )
    }

    @Test
    fun reconnectPolicy_startsAndClearsFastReconnectWindow() {
        val policy = ControlRouteReconnectPolicy(fastReconnectWindowMs = 4000L)

        val until = policy.startWindow(nowRealtimeMs = 1000L)

        assertEquals(5000L, until)
        assertTrue(policy.isInWindow(4999L))
        assertFalse(policy.isInWindow(5000L))

        policy.clear()
        assertFalse(policy.isInWindow(1001L))
    }
}
