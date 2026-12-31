package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.ui.CompanionFullscreenMode
import org.junit.Assert.assertEquals
import org.junit.Test

class CompanionHelloMessageFactoryTests {
    @Test
    fun buildHelloMessage_keepsActualDisplayDimensionsWhenLandscapePreferred() {
        val factory = CompanionHelloMessageFactory(
            resolveStableDeviceIdImpl = { "device-123" },
            resolveAppVersionNameImpl = { "1.2.3" },
            resolveScreenSizePixelsImpl = { Pair(1080, 2400) },
            preferredStreamingModeProvider = { CompanionFullscreenMode.LANDSCAPE },
            pairingTokenProvider = { "pairing-token" },
            displayNameProvider = { "Test Device" }
        )

        val message = factory.buildHelloMessage()

        assertEquals("device-123", message.deviceId)
        assertEquals("1.2.3", message.appVersion)
        assertEquals(1080, message.screenWidth)
        assertEquals(2400, message.screenHeight)
        assertEquals("pairing-token", message.pairingToken)
    }

    @Test
    fun buildHelloMessage_keepsActualDisplayDimensionsWhenPortraitPreferred() {
        val factory = CompanionHelloMessageFactory(
            resolveStableDeviceIdImpl = { "device-123" },
            resolveAppVersionNameImpl = { "1.2.3" },
            resolveScreenSizePixelsImpl = { Pair(2400, 1080) },
            preferredStreamingModeProvider = { CompanionFullscreenMode.PORTRAIT },
            pairingTokenProvider = { null },
            displayNameProvider = { "Test Device" }
        )

        val message = factory.buildHelloMessage()

        assertEquals(2400, message.screenWidth)
        assertEquals(1080, message.screenHeight)
    }
}
