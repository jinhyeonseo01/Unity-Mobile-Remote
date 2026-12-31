package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.CompanionStatusText
import com.clerin.unity.remote.companion.HostEndpoint
import com.clerin.unity.remote.companion.TestStringResolver
import com.clerin.unity.remote.companion.net.DiscoveryClient
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class CompanionStandbyLoopTests {
    @Test
    fun start_keepsSingleOutstandingLoopbackConnectAttempt() = runTest {
        var controlConnectInFlight = false
        val connectAttempts = mutableListOf<HostEndpoint>()
        val standbyLoop = createStandbyLoop(
            scope = this,
            callbacks = object : CompanionStandbyLoop.Callbacks {
                override fun isControlConnectInFlight(): Boolean = controlConnectInFlight
                override fun hasActiveRtcSession(): Boolean = false
                override fun hasActiveControlClient(): Boolean = false
                override fun isSessionClientConnected(): Boolean = false
                override fun isAwaitingHostHandshake(): Boolean = false
                override fun isControlRouteOperational(): Boolean = false
                override fun activeControlEndpoint(): HostEndpoint? = null
                override fun connectToHost(host: String, port: Int) {
                    connectAttempts += HostEndpoint(host, port)
                    controlConnectInFlight = true
                }

                override fun updateStatus(message: String) = Unit
                override fun onVerbose(message: String) = Unit
                override fun onRuntimeThrowable(scope: String, throwable: Throwable) = Unit
                override fun applyManualFallbackAvailability(enabled: Boolean) = Unit
                override fun updateManualHostField(value: String) = Unit
                override fun isManualHostBlank(): Boolean = true
                override fun lastKnownStandbyPort(): Int = 19090
                override fun setLastKnownStandbyPort(port: Int) = Unit
                override fun isFastReconnectWindow(): Boolean = false
            }
        )

        standbyLoop.start()
        runCurrent()

        assertEquals(listOf(HostEndpoint("127.0.0.1", 19090)), connectAttempts)

        advanceTimeBy(1500L)
        runCurrent()

        assertEquals(1, connectAttempts.size)
        standbyLoop.stop()
    }

    @Test
    fun selectNextLoopbackEndpoint_prioritizesLastSuccessfulEndpoint_andBackoffCanSkipIt() = runTest {
        val standbyLoop = createStandbyLoop(
            scope = this,
            callbacks = object : CompanionStandbyLoop.Callbacks {
                override fun isControlConnectInFlight(): Boolean = false
                override fun hasActiveRtcSession(): Boolean = false
                override fun hasActiveControlClient(): Boolean = false
                override fun isSessionClientConnected(): Boolean = false
                override fun isAwaitingHostHandshake(): Boolean = false
                override fun isControlRouteOperational(): Boolean = false
                override fun activeControlEndpoint(): HostEndpoint? = null
                override fun connectToHost(host: String, port: Int) = Unit
                override fun updateStatus(message: String) = Unit
                override fun onVerbose(message: String) = Unit
                override fun onRuntimeThrowable(scope: String, throwable: Throwable) = Unit
                override fun applyManualFallbackAvailability(enabled: Boolean) = Unit
                override fun updateManualHostField(value: String) = Unit
                override fun isManualHostBlank(): Boolean = true
                override fun lastKnownStandbyPort(): Int = 19092
                override fun setLastKnownStandbyPort(port: Int) = Unit
                override fun isFastReconnectWindow(): Boolean = false
            }
        )

        val lastSuccessful = HostEndpoint("10.0.2.2", 19092)
        standbyLoop.noteOperationalLoopbackEndpoint(lastSuccessful)

        val nowEpochMs = System.currentTimeMillis()
        assertEquals(lastSuccessful, standbyLoop.selectNextLoopbackEndpoint(nowEpochMs = nowEpochMs))

        standbyLoop.markHandshakeTimeout(lastSuccessful, ControlRouteTimingPolicy.HandshakeFailurePendingHelloTimeout)
        val normalNext = standbyLoop.selectNextLoopbackEndpoint(nowEpochMs = nowEpochMs, fastReconnect = false)
        assertNotEquals(lastSuccessful, normalNext)

        val fastReconnectNext = standbyLoop.selectNextLoopbackEndpoint(nowEpochMs = nowEpochMs, fastReconnect = true)
        assertEquals(lastSuccessful, fastReconnectNext)
    }

    @Test
    fun connectFailureBackoff_recoversQuicklyDuringStandbyStartupBurst() = runTest {
        val standbyLoop = CompanionStandbyLoop(
            scope = this,
            hostFinder = DiscoveryClient(),
            statusText = CompanionStatusText(TestStringResolver()),
            callbacks = object : CompanionStandbyLoop.Callbacks {
                override fun isControlConnectInFlight(): Boolean = false
                override fun hasActiveRtcSession(): Boolean = false
                override fun hasActiveControlClient(): Boolean = false
                override fun isSessionClientConnected(): Boolean = false
                override fun isAwaitingHostHandshake(): Boolean = false
                override fun isControlRouteOperational(): Boolean = false
                override fun activeControlEndpoint(): HostEndpoint? = null
                override fun connectToHost(host: String, port: Int) = Unit
                override fun updateStatus(message: String) = Unit
                override fun onVerbose(message: String) = Unit
                override fun onRuntimeThrowable(scope: String, throwable: Throwable) = Unit
                override fun applyManualFallbackAvailability(enabled: Boolean) = Unit
                override fun updateManualHostField(value: String) = Unit
                override fun isManualHostBlank(): Boolean = true
                override fun lastKnownStandbyPort(): Int = 19090
                override fun setLastKnownStandbyPort(port: Int) = Unit
                override fun isFastReconnectWindow(): Boolean = false
            },
            config = CompanionStandbyLoop.Config(
                loopbackHandshakeBackoffMs = 1200L,
                loopbackConnectFailureBackoffMs = 200L,
                standbyStartupBurstWindowMs = 1400L
            )
        )

        standbyLoop.start()
        runCurrent()

        val endpoint = HostEndpoint("127.0.0.1", 19090)
        standbyLoop.markHandshakeTimeout(endpoint, ControlRouteTimingPolicy.HandshakeFailureConnect)

        val nowEpochMs = System.currentTimeMillis()
        assertNotEquals(endpoint, standbyLoop.selectNextLoopbackEndpoint(nowEpochMs = nowEpochMs))
        assertNull(standbyLoop.selectNextLoopbackEndpoint(nowEpochMs = nowEpochMs + 50L)?.takeIf { it == endpoint })
        assertEquals(endpoint, standbyLoop.selectNextLoopbackEndpoint(nowEpochMs = nowEpochMs + 250L))

        standbyLoop.stop()
    }

    @Test
    fun findAndConnect_reportsSearchingPhaseDuringAutoDetectProbeStatus() = runTest {
        lateinit var standbyLoop: CompanionStandbyLoop
        var hasActiveControlClient = false
        var phaseAtProbeStatus: CompanionStandbyLoop.Phase? = null
        var phaseAtWaitingStatus: CompanionStandbyLoop.Phase? = null
        val statusText = CompanionStatusText(TestStringResolver())
        standbyLoop = CompanionStandbyLoop(
            scope = this,
            hostFinder = DiscoveryClient(),
            statusText = statusText,
            callbacks = object : CompanionStandbyLoop.Callbacks {
                override fun isControlConnectInFlight(): Boolean = false
                override fun hasActiveRtcSession(): Boolean = false
                override fun hasActiveControlClient(): Boolean = hasActiveControlClient
                override fun isSessionClientConnected(): Boolean = false
                override fun isAwaitingHostHandshake(): Boolean = false
                override fun isControlRouteOperational(): Boolean = false
                override fun activeControlEndpoint(): HostEndpoint? = null
                override fun connectToHost(host: String, port: Int) {
                    hasActiveControlClient = true
                }

                override fun updateStatus(message: String) {
                    when (message) {
                        statusText.autoDetectProbingUsbWifi() ->
                            phaseAtProbeStatus = standbyLoop.phase()
                        statusText.autoDetectWaitingLoopbackHandshake() ->
                            phaseAtWaitingStatus = standbyLoop.phase()
                    }
                }

                override fun onVerbose(message: String) = Unit
                override fun onRuntimeThrowable(scope: String, throwable: Throwable) = Unit
                override fun applyManualFallbackAvailability(enabled: Boolean) = Unit
                override fun updateManualHostField(value: String) = Unit
                override fun isManualHostBlank(): Boolean = true
                override fun lastKnownStandbyPort(): Int = 19090
                override fun setLastKnownStandbyPort(port: Int) = Unit
                override fun isFastReconnectWindow(): Boolean = false
            }
        )

        standbyLoop.findAndConnect()
        runCurrent()

        assertEquals(CompanionStandbyLoop.Phase.SEARCHING, phaseAtProbeStatus)
        assertEquals(CompanionStandbyLoop.Phase.IDLE, phaseAtWaitingStatus)
    }

    @Test
    fun updateStandbyWaitingStatus_resetsPhaseToIdle() = runTest {
        val standbyLoop = createStandbyLoop(
            scope = this,
            callbacks = object : CompanionStandbyLoop.Callbacks {
                override fun isControlConnectInFlight(): Boolean = false
                override fun hasActiveRtcSession(): Boolean = false
                override fun hasActiveControlClient(): Boolean = false
                override fun isSessionClientConnected(): Boolean = false
                override fun isAwaitingHostHandshake(): Boolean = false
                override fun isControlRouteOperational(): Boolean = false
                override fun activeControlEndpoint(): HostEndpoint? = null
                override fun connectToHost(host: String, port: Int) = Unit
                override fun updateStatus(message: String) = Unit
                override fun onVerbose(message: String) = Unit
                override fun onRuntimeThrowable(scope: String, throwable: Throwable) = Unit
                override fun applyManualFallbackAvailability(enabled: Boolean) = Unit
                override fun updateManualHostField(value: String) = Unit
                override fun isManualHostBlank(): Boolean = true
                override fun lastKnownStandbyPort(): Int = 19090
                override fun setLastKnownStandbyPort(port: Int) = Unit
                override fun isFastReconnectWindow(): Boolean = false
            }
        )

        setPhaseForTest(standbyLoop, CompanionStandbyLoop.Phase.SEARCHING)
        invokeUpdateStandbyWaitingStatus(standbyLoop)

        assertEquals(CompanionStandbyLoop.Phase.IDLE, standbyLoop.phase())
    }

    private fun createStandbyLoop(
        scope: CoroutineScope,
        callbacks: CompanionStandbyLoop.Callbacks
    ): CompanionStandbyLoop {
        return CompanionStandbyLoop(
            scope = scope,
            hostFinder = DiscoveryClient(),
            statusText = CompanionStatusText(TestStringResolver()),
            callbacks = callbacks
        )
    }

    private fun setPhaseForTest(
        standbyLoop: CompanionStandbyLoop,
        phase: CompanionStandbyLoop.Phase
    ) {
        val field = CompanionStandbyLoop::class.java.getDeclaredField("phase")
        field.isAccessible = true
        field.set(standbyLoop, phase)
    }

    private fun invokeUpdateStandbyWaitingStatus(standbyLoop: CompanionStandbyLoop) {
        val method = CompanionStandbyLoop::class.java.getDeclaredMethod("updateStandbyWaitingStatus")
        method.isAccessible = true
        method.invoke(standbyLoop)
    }
}
