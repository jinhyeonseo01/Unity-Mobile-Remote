package com.clerin.unity.remote.companion

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CompanionManualConnectControllerTests {
    private val statusText = CompanionStatusText(TestStringResolver())

    @Test
    fun buildConnectDecision_parsesHostAndPort() {
        val controller = CompanionManualConnectController(statusText)

        val decision = controller.buildConnectDecision("10.0.0.8:22000")

        assertTrue(decision is CompanionManualConnectDecision.Connect)
        val connect = decision as CompanionManualConnectDecision.Connect
        assertEquals("10.0.0.8", connect.host)
        assertEquals(22000, connect.port)
    }

    @Test
    fun buildConnectDecision_usesDefaultPortWhenPortIsInvalid() {
        val controller = CompanionManualConnectController(statusText)

        val decision = controller.buildConnectDecision("10.0.0.8:999999")

        assertTrue(decision is CompanionManualConnectDecision.Connect)
        val connect = decision as CompanionManualConnectDecision.Connect
        assertEquals("10.0.0.8", connect.host)
        assertEquals(CompanionAppConfig.defaultHostPort, connect.port)
    }

    @Test
    fun toggleAdvanced_whenManualFallbackDisabled_returnsStatusError() {
        val controller = CompanionManualConnectController(statusText)
        controller.applyManualFallbackAvailability(false)

        val result = controller.toggleAdvanced()

        assertEquals(statusText.manualIpFallbackDisabled(), result.statusMessage)
        assertFalse(result.viewState.showAdvancedToggle)
        assertFalse(result.viewState.showManualSection)
        assertFalse(result.viewState.advancedSectionExpanded)
    }

    @Test
    fun applyManualFallbackAvailability_disablingClearsManualHostAndCollapsesSection() {
        val controller = CompanionManualConnectController(statusText)
        controller.toggleAdvanced()

        val state = controller.applyManualFallbackAvailability(false)

        assertTrue(state.clearManualHost)
        assertFalse(state.showAdvancedToggle)
        assertFalse(state.showManualSection)
        assertFalse(state.advancedSectionExpanded)
    }
}
