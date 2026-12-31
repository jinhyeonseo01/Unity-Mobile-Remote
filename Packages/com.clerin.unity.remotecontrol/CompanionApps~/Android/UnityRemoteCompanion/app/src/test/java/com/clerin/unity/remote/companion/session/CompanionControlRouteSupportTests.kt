package com.clerin.unity.remote.companion.session

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionControlRouteSupportTests {
    @Test
    fun startWindow_extendsExistingReconnectWindow() {
        val policy = ControlRouteReconnectPolicy(fastReconnectWindowMs = 4_000L)

        val firstUntil = policy.startWindow(1_000L)
        val secondUntil = policy.startWindow(2_500L)

        assertTrue(secondUntil > firstUntil)
        assertTrue(policy.isInWindow(5_000L))
        assertFalse(policy.isInWindow(6_600L))
    }

    @Test
    fun isIntentionalCloseReason_recognizesExpectedPrefixes() {
        assertTrue(ControlRouteReconnectPolicy.isIntentionalCloseReason("manual_close:user"))
        assertTrue(ControlRouteReconnectPolicy.isIntentionalCloseReason("shutdown"))
        assertTrue(ControlRouteReconnectPolicy.isIntentionalCloseReason("control_reconnect"))
        assertFalse(ControlRouteReconnectPolicy.isIntentionalCloseReason("socket_error"))
    }
}
