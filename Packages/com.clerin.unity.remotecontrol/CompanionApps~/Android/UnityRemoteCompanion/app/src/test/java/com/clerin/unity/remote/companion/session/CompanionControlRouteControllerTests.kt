package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.CompanionStatusText
import com.clerin.unity.remote.companion.HostEndpoint
import com.clerin.unity.remote.companion.TestStringResolver
import com.clerin.unity.remote.companion.net.SessionClient
import com.clerin.unity.remote.companion.protocol.ControlMessage
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.test.runCurrent
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class CompanionControlRouteControllerTests {
    @Test
    fun streamingReconnectHandshakeTimeout_recyclesControlSocketAndKeepsFastReconnectWindow() = runTest {
        val statuses = mutableListOf<String>()
        var handshakeTimeoutCount = 0
        var lastHandshakeTimeoutReason: String? = null
        var resetSessionRuntimeCalls = 0

        val controller = CompanionControlRouteController(
            scope = this,
            statusText = CompanionStatusText(TestStringResolver()),
            callbacks = object : CompanionControlRouteController.Callbacks {
                override fun onControlMessage(message: ControlMessage) = Unit

                override fun onStatus(message: String) {
                    statuses += message
                }

                override fun onVerbose(message: String) = Unit

                override fun onRuntimeThrowable(scope: String, throwable: Throwable) = Unit

                override fun buildHelloMessage(deviceId: String): ControlMessage {
                    return ControlMessage(
                        type = "hello",
                        deviceId = deviceId,
                        screenWidth = 1440,
                        screenHeight = 3120
                    )
                }

                override fun resolveStableDeviceId(): String = "device-1"

                override fun hasActiveRtcSession(): Boolean = true

                override fun resetSessionRuntime(closeRtc: Boolean) {
                    resetSessionRuntimeCalls += 1
                }

                override fun activeSessionId(): String? = "session-1"

                override fun pairingToken(): String? = null

                override fun onHandshakeTimeout(endpoint: HostEndpoint, reason: String) {
                    handshakeTimeoutCount += 1
                    lastHandshakeTimeoutReason = reason
                }
            },
            config = CompanionControlRouteController.Config(
                standbyHandshakeTimeoutMs = 900L,
                streamingReconnectHandshakeTimeoutMs = 2500L,
                fastReconnectWindowMs = 4000L
            )
        )

        val endpoint = HostEndpoint("127.0.0.1", 19090)
        val client = SessionClient(
            onMessage = {},
            onConnected = {},
            onClosed = {},
            onError = {}
        )
        setSessionClientState(client, connected = true, active = true)
        setControllerField(controller, "sessionClient", client)
        setControllerField(controller, "activeControlEndpoint", endpoint)

        invokeHandshakeWatchdog(controller, endpoint, client)
        advanceTimeBy(2499L)
        runCurrent()

        assertEquals(0, handshakeTimeoutCount)
        assertTrue(controller.isAwaitingHostHandshake())
        assertTrue(controller.hasActiveControlClient())

        advanceTimeBy(1L)
        runCurrent()

        assertEquals(1, handshakeTimeoutCount)
        assertEquals(ControlRouteTimingPolicy.HandshakeFailurePendingHelloTimeout, lastHandshakeTimeoutReason)
        assertFalse(controller.isAwaitingHostHandshake())
        assertFalse(controller.hasActiveControlClient())
        assertTrue(controller.isFastReconnectWindow())
        assertEquals(0, resetSessionRuntimeCalls)
        assertTrue(
            statuses.any { it.contains("Retrying", ignoreCase = true) }
        )
    }

    private fun invokeHandshakeWatchdog(
        controller: CompanionControlRouteController,
        endpoint: HostEndpoint,
        client: SessionClient
    ) {
        val method = CompanionControlRouteController::class.java.getDeclaredMethod(
            "beginHostHandshakeWatchdog",
            HostEndpoint::class.java,
            SessionClient::class.java
        )
        method.isAccessible = true
        method.invoke(controller, endpoint, client)
    }

    private fun setSessionClientState(client: SessionClient, connected: Boolean, active: Boolean) {
        setPrivateField(client, "connected", connected)
        setPrivateField(client, "active", active)
        setPrivateField(client, "manualCloseRequested", false)
        setPrivateField(client, "closeNotified", false)
    }

    private fun setControllerField(controller: CompanionControlRouteController, fieldName: String, value: Any?) {
        setPrivateField(controller, fieldName, value)
    }

    private fun setPrivateField(target: Any, fieldName: String, value: Any?) {
        val field = target.javaClass.getDeclaredField(fieldName)
        field.isAccessible = true
        field.set(target, value)
    }
}
