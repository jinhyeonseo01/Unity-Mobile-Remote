package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.CompanionAppConfig
import com.clerin.unity.remote.companion.CompanionStatusText
import com.clerin.unity.remote.companion.HostEndpoint
import com.clerin.unity.remote.companion.net.DiscoveryClient
import com.clerin.unity.remote.companion.protocol.HostDiscoveryResponse
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

internal class CompanionStandbyLoop(
    private val scope: CoroutineScope,
    private val hostFinder: DiscoveryClient,
    private val statusText: CompanionStatusText,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal enum class Phase {
        IDLE,
        SEARCHING
    }

    internal data class Config(
        val defaultHostPort: Int = CompanionAppConfig.defaultHostPort,
        val probeTimeoutMs: Int = CompanionAppConfig.Timing.probeTimeoutMs,
        val standbyConnectedPollDelayMs: Long = CompanionAppConfig.Timing.standbyConnectedPollDelayMs,
        val standbyReconnectDelayMs: Long = CompanionAppConfig.Timing.standbyReconnectDelayMs,
        val standbyIdleDelayMs: Long = CompanionAppConfig.Timing.standbyIdleDelayMs,
        val standbyErrorBackoffDelayMs: Long = CompanionAppConfig.Timing.standbyErrorBackoffDelayMs,
        val fastReconnectLoopDelayMs: Long = CompanionAppConfig.Timing.fastReconnectLoopDelayMs,
        val fastReconnectErrorBackoffDelayMs: Long =
            CompanionAppConfig.Timing.fastReconnectErrorBackoffDelayMs,
        val fastDiscoveryTimeoutMs: Int = CompanionAppConfig.Timing.fastDiscoveryTimeoutMs,
        val fastDiscoveryAttempts: Int = CompanionAppConfig.Timing.fastDiscoveryAttempts,
        val discoveryTimeoutMs: Int = CompanionAppConfig.Timing.discoveryTimeoutMs,
        val discoveryAttempts: Int = CompanionAppConfig.Timing.discoveryAttempts,
        val loopbackPortCandidateCount: Int = CompanionAppConfig.Timing.loopbackPortCandidateCount,
        val discoveryPortOffset: Int = CompanionAppConfig.Timing.discoveryPortOffset,
        val discoveryPortCandidateCount: Int = CompanionAppConfig.Timing.discoveryPortCandidateCount,
        val loopbackHandshakeBackoffMs: Long = CompanionAppConfig.Timing.loopbackHandshakeBackoffMs,
        val loopbackConnectFailureBackoffMs: Long =
            CompanionAppConfig.Timing.loopbackConnectFailureBackoffMs,
        val standbyStartupBurstWindowMs: Long = CompanionAppConfig.Timing.standbyStartupBurstWindowMs,
        val usbLoopbackHost: String = CompanionAppConfig.Network.usbLoopbackHost,
        val emulatorLoopbackHost: String = CompanionAppConfig.Network.emulatorLoopbackHost,
        val minAllowedManualPort: Int = CompanionAppConfig.minAllowedManualPort,
        val maxAllowedManualPort: Int = CompanionAppConfig.maxAllowedManualPort
    )

    internal interface Callbacks {
        fun isControlConnectInFlight(): Boolean
        fun hasActiveRtcSession(): Boolean
        fun hasActiveControlClient(): Boolean
        fun isSessionClientConnected(): Boolean
        fun isAwaitingHostHandshake(): Boolean
        fun isControlRouteOperational(): Boolean
        fun activeControlEndpoint(): HostEndpoint?
        fun connectToHost(host: String, port: Int)
        fun updateStatus(message: String)
        fun onVerbose(message: String)
        fun onRuntimeThrowable(scope: String, throwable: Throwable)
        fun applyManualFallbackAvailability(enabled: Boolean)
        fun updateManualHostField(value: String)
        fun isManualHostBlank(): Boolean
        fun lastKnownStandbyPort(): Int
        fun setLastKnownStandbyPort(port: Int)
        fun isFastReconnectWindow(): Boolean
    }

    private val loopbackHosts = arrayOf(config.usbLoopbackHost, config.emulatorLoopbackHost)
    private val loopbackEndpointBackoffUntilEpochMs = mutableMapOf<String, Long>()
    private var autoConnectJob: Job? = null
    private var lastSuccessfulLoopbackEndpoint: HostEndpoint? = null
    private var standbyStartupBurstUntilEpochMs = 0L
    @Volatile private var phase = Phase.IDLE

    fun phase(): Phase = phase

    fun start() {
        if (autoConnectJob != null) {
            return
        }

        standbyStartupBurstUntilEpochMs = System.currentTimeMillis() + config.standbyStartupBurstWindowMs
        autoConnectJob = scope.launch {
            while (isActive) {
                try {
                    refreshLastSuccessfulLoopbackEndpoint()
                    val fastReconnect = callbacks.isFastReconnectWindow()
                    val startupBurst = isStandbyStartupBurstWindow()
                    val reconnectDelayMs =
                        if (fastReconnect || startupBurst) {
                            config.fastReconnectLoopDelayMs
                        } else {
                            config.standbyReconnectDelayMs
                        }
                    val idleDelayMs =
                        if (fastReconnect || startupBurst) {
                            config.fastReconnectLoopDelayMs
                        } else {
                            config.standbyIdleDelayMs
                        }

                    if (callbacks.isControlConnectInFlight()) {
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    if (callbacks.hasActiveRtcSession()) {
                        if (callbacks.hasActiveControlClient() && callbacks.isControlRouteOperational()) {
                            setPhase(Phase.IDLE)
                            delay(config.standbyConnectedPollDelayMs)
                            continue
                        }

                        val reconnectEndpoint = callbacks.activeControlEndpoint()
                        if (reconnectEndpoint != null && !callbacks.hasActiveControlClient()) {
                            callbacks.connectToHost(reconnectEndpoint.host, reconnectEndpoint.port)
                        }
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    if (callbacks.isControlRouteOperational()) {
                        setPhase(Phase.IDLE)
                        delay(config.standbyConnectedPollDelayMs)
                        continue
                    }

                    if (callbacks.hasActiveControlClient() && !callbacks.isSessionClientConnected()) {
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    if (callbacks.isSessionClientConnected() && callbacks.isAwaitingHostHandshake()) {
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    setPhase(Phase.SEARCHING)
                    val loopbackAttempted = tryConnectLoopbackFallback()
                    if (callbacks.isControlRouteOperational()) {
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    if (loopbackAttempted && callbacks.hasActiveControlClient()) {
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    val first = discoverFirstHost()
                    if (first != null) {
                        connectToDiscoveredHost(first, alwaysUpdateManualHostField = false)
                        setPhase(Phase.IDLE)
                        delay(reconnectDelayMs)
                        continue
                    }

                    updateStandbyWaitingStatus()
                    delay(idleDelayMs)
                } catch (t: CancellationException) {
                    throw t
                } catch (t: Throwable) {
                    callbacks.onRuntimeThrowable("autoStandbyLoop", t)
                    val errorBackoffMs =
                        if (callbacks.isFastReconnectWindow()) {
                            config.fastReconnectErrorBackoffDelayMs
                        } else {
                            config.standbyErrorBackoffDelayMs
                        }
                    delay(errorBackoffMs)
                }
            }
        }
    }

    fun stop() {
        autoConnectJob?.cancel()
        autoConnectJob = null
        setPhase(Phase.IDLE)
    }

    fun findAndConnect() {
        scope.launch {
            try {
                standbyStartupBurstUntilEpochMs = System.currentTimeMillis() + config.standbyStartupBurstWindowMs
                refreshLastSuccessfulLoopbackEndpoint()
                if (callbacks.isControlConnectInFlight()) {
                    setPhase(Phase.IDLE)
                    callbacks.updateStatus(statusText.autoDetectConnectionInProgress())
                    return@launch
                }

                setPhase(Phase.SEARCHING)
                callbacks.updateStatus(statusText.autoDetectProbingUsbWifi())
                val loopbackAttempted = tryConnectLoopbackFallback()
                if (callbacks.isControlRouteOperational()) {
                    setPhase(Phase.IDLE)
                    return@launch
                }

                if (loopbackAttempted && callbacks.hasActiveControlClient()) {
                    setPhase(Phase.IDLE)
                    callbacks.updateStatus(statusText.autoDetectWaitingLoopbackHandshake())
                    return@launch
                }

                if (callbacks.isSessionClientConnected() && callbacks.isAwaitingHostHandshake()) {
                    delay(220L)
                    if (callbacks.isControlRouteOperational()) {
                        setPhase(Phase.IDLE)
                        return@launch
                    }

                    if (callbacks.isSessionClientConnected() && callbacks.isAwaitingHostHandshake()) {
                        setPhase(Phase.IDLE)
                        callbacks.updateStatus(statusText.autoDetectWaitingHostHandshake())
                        return@launch
                    }
                }

                if (callbacks.isControlRouteOperational()) {
                    setPhase(Phase.IDLE)
                    return@launch
                }

                val first = discoverFirstHost()
                if (first == null) {
                    setPhase(Phase.IDLE)
                    callbacks.updateStatus(statusText.autoDetectNoHostFound())
                    return@launch
                }

                connectToDiscoveredHost(first, alwaysUpdateManualHostField = true)
                setPhase(Phase.IDLE)
            } catch (t: Throwable) {
                setPhase(Phase.IDLE)
                callbacks.onRuntimeThrowable("findAndConnect", t)
            }
        }
    }

    fun markHandshakeTimeout(endpoint: HostEndpoint, reason: String) {
        if (!isLoopbackHost(endpoint.host)) {
            return
        }

        callbacks.onVerbose("loopback_candidate_handshake_timeout:endpoint=${endpoint.label},reason=$reason")
        loopbackEndpointBackoffUntilEpochMs[endpoint.label] =
            System.currentTimeMillis() + ControlRouteTimingPolicy.resolveLoopbackBackoffMs(
                reason = reason,
                connectFailureBackoffMs = config.loopbackConnectFailureBackoffMs,
                handshakeBackoffMs = config.loopbackHandshakeBackoffMs
            )
    }

    private suspend fun discoverFirstHost(): HostDiscoveryResponse? {
        val fastReconnect = callbacks.isFastReconnectWindow()
        val timeoutMs = if (fastReconnect) config.fastDiscoveryTimeoutMs else config.discoveryTimeoutMs
        val attempts = if (fastReconnect) config.fastDiscoveryAttempts else config.discoveryAttempts
        return hostFinder.discover(
            discoveryPorts = buildDiscoveryPortCandidates(),
            timeoutMs = timeoutMs,
            attempts = attempts
        ).firstOrNull()
    }

    private fun buildDiscoveryPortCandidates(): List<Int> {
        val prioritized = mutableListOf<Int>()
        val knownDiscoveryPort = callbacks.lastKnownStandbyPort() + config.discoveryPortOffset
        if (knownDiscoveryPort in config.minAllowedManualPort..config.maxAllowedManualPort) {
            prioritized += knownDiscoveryPort
        }

        for (index in 0 until config.discoveryPortCandidateCount) {
            val candidate = config.defaultHostPort + config.discoveryPortOffset + index
            if (!prioritized.contains(candidate) &&
                candidate in config.minAllowedManualPort..config.maxAllowedManualPort
            ) {
                prioritized += candidate
            }
        }

        return prioritized
    }

    private fun connectToDiscoveredHost(
        discoveredHost: HostDiscoveryResponse,
        alwaysUpdateManualHostField: Boolean
    ) {
        callbacks.applyManualFallbackAvailability(discoveredHost.enableManualIpFallback)
        if (alwaysUpdateManualHostField || callbacks.isManualHostBlank()) {
            callbacks.updateManualHostField(discoveredHost.hostAddress)
        }

        callbacks.setLastKnownStandbyPort(discoveredHost.standbyPort)
        callbacks.connectToHost(discoveredHost.hostAddress, discoveredHost.standbyPort)
    }

    private fun updateStandbyWaitingStatus() {
        setPhase(Phase.IDLE)
        callbacks.updateStatus(statusText.standbyWaiting())
    }

    private suspend fun tryConnectLoopbackFallback(): Boolean {
        val firstCandidate = selectNextLoopbackEndpoint() ?: return false
        callbacks.onVerbose("loopback_candidate_connecting:endpoint=${firstCandidate.label}")
        callbacks.applyManualFallbackAvailability(true)
        callbacks.updateManualHostField(firstCandidate.label)
        callbacks.updateStatus(statusText.autoDetectFallbackConnecting(firstCandidate.label))
        callbacks.setLastKnownStandbyPort(firstCandidate.port)
        callbacks.connectToHost(firstCandidate.host, firstCandidate.port)
        return true
    }

    internal fun selectNextLoopbackEndpoint(
        nowEpochMs: Long = System.currentTimeMillis(),
        fastReconnect: Boolean = callbacks.isFastReconnectWindow()
    ): HostEndpoint? {
        pruneLoopbackEndpointBackoff(nowEpochMs)
        val endpoints = buildLoopbackCandidateEndpoints()
        if (endpoints.isEmpty()) {
            return null
        }

        return endpoints.firstOrNull { endpoint ->
            fastReconnect || nowEpochMs >= (loopbackEndpointBackoffUntilEpochMs[endpoint.label] ?: 0L)
        }
    }

    internal fun noteOperationalLoopbackEndpoint(endpoint: HostEndpoint?) {
        if (endpoint != null && isLoopbackHost(endpoint.host)) {
            lastSuccessfulLoopbackEndpoint = endpoint
        }
    }

    private fun refreshLastSuccessfulLoopbackEndpoint() {
        if (!callbacks.isControlRouteOperational()) {
            return
        }

        noteOperationalLoopbackEndpoint(callbacks.activeControlEndpoint())
    }

    private fun pruneLoopbackEndpointBackoff(nowEpochMs: Long) {
        val iterator = loopbackEndpointBackoffUntilEpochMs.entries.iterator()
        while (iterator.hasNext()) {
            val entry = iterator.next()
            if (nowEpochMs >= entry.value) {
                iterator.remove()
            }
        }
    }

    private fun buildLoopbackPortCandidates(): List<Int> {
        val prioritized = mutableListOf<Int>()
        val lastKnownStandbyPort = callbacks.lastKnownStandbyPort()
        if (lastKnownStandbyPort in config.minAllowedManualPort..config.maxAllowedManualPort) {
            prioritized += lastKnownStandbyPort
        }

        for (index in 0 until config.loopbackPortCandidateCount) {
            val candidate = config.defaultHostPort + index
            if (!prioritized.contains(candidate)) {
                prioritized += candidate
            }
        }

        return prioritized
    }

    private fun buildLoopbackCandidateEndpoints(): List<HostEndpoint> {
        val ordered = LinkedHashMap<String, HostEndpoint>()
        lastSuccessfulLoopbackEndpoint
            ?.takeIf { endpoint ->
                endpoint.port in config.minAllowedManualPort..config.maxAllowedManualPort &&
                    isLoopbackHost(endpoint.host)
            }
            ?.let { endpoint ->
                ordered[endpoint.label] = endpoint
            }

        val candidatePorts = buildLoopbackPortCandidates()
        loopbackHosts.forEach { host ->
            candidatePorts.forEach { port ->
                val endpoint = HostEndpoint(host, port)
                ordered.putIfAbsent(endpoint.label, endpoint)
            }
        }

        return ordered.values.toList()
    }

    private fun isLoopbackHost(host: String): Boolean {
        return host == config.usbLoopbackHost || host == config.emulatorLoopbackHost
    }

    private fun isStandbyStartupBurstWindow(nowEpochMs: Long = System.currentTimeMillis()): Boolean {
        return nowEpochMs < standbyStartupBurstUntilEpochMs
    }

    private fun setPhase(next: Phase) {
        phase = next
    }
}
