package com.clerin.unity.remote.companion

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionDisconnectFaultPolicyTests {
    @Test
    fun expectedDisconnectSuppression_matchesIntentionalTeardownReasons() {
        assertTrue(CompanionDisconnectFaultPolicy.shouldStartExpectedDisconnectSuppression("shutdown"))
        assertTrue(CompanionDisconnectFaultPolicy.shouldStartExpectedDisconnectSuppression("overlay_disconnect"))
        assertTrue(CompanionDisconnectFaultPolicy.shouldStartExpectedDisconnectSuppression("host_session_stopped"))
        assertFalse(CompanionDisconnectFaultPolicy.shouldStartExpectedDisconnectSuppression("remote_eof"))
        assertFalse(CompanionDisconnectFaultPolicy.shouldStartExpectedDisconnectSuppression("send_failure:SocketException"))
    }

    @Test
    fun neutralControlCloseStatus_onlyMatchesExpectedCloseReasons() {
        assertTrue(CompanionDisconnectFaultPolicy.shouldUseNeutralControlCloseStatus("manual_close"))
        assertTrue(CompanionDisconnectFaultPolicy.shouldUseNeutralControlCloseStatus("control_reconnect"))
        assertFalse(CompanionDisconnectFaultPolicy.shouldUseNeutralControlCloseStatus("remote_eof"))
        assertFalse(CompanionDisconnectFaultPolicy.shouldUseNeutralControlCloseStatus("send_failure:SocketException"))
    }
}
