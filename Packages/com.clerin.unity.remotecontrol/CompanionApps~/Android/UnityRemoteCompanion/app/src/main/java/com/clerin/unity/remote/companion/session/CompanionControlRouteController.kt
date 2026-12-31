package com.clerin.unity.remote.companion.session

import android.os.SystemClock
import android.util.Log
import com.clerin.unity.remote.companion.CompanionAppConfig
import com.clerin.unity.remote.companion.CompanionDisconnectFaultPolicy
import com.clerin.unity.remote.companion.CompanionStatusText
import com.clerin.unity.remote.companion.HostEndpoint
import com.clerin.unity.remote.companion.net.SessionClient
import com.clerin.unity.remote.companion.protocol.ControlMessage
import kotlinx.coroutines.CoroutineScope

internal class CompanionControlRouteController(
    private val scope: CoroutineScope,
    private val statusText: CompanionStatusText,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal data class Config(
        val defaultHostPort: Int = CompanionAppConfig.defaultHostPort,
        val defaultHelloRefreshDelayMs: Long = CompanionAppConfig.Timing.defaultHelloRefreshDelayMs,
        val standbyHandshakeTimeoutMs: Long = CompanionAppConfig.Timing.standbyHandshakeTimeoutMs,
        val streamingReconnectHandshakeTimeoutMs: Long =
            CompanionAppConfig.Timing.streamingReconnectHandshakeTimeoutMs,
        val standbyHeartbeatIntervalMs: Long = CompanionAppConfig.Timing.standbyHeartbeatIntervalMs,
        val streamingHeartbeatIntervalMs: Long = CompanionAppConfig.Timing.streamingHeartbeatIntervalMs,
        val controlRouteStaleTimeoutMs: Long = CompanionAppConfig.Timing.controlRouteStaleTimeoutMs,
        val streamingControlRouteStaleTimeoutMs: Long =
            CompanionAppConfig.Timing.streamingControlRouteStaleTimeoutMs,
        val fastReconnectWindowMs: Long = CompanionAppConfig.Timing.fastReconnectWindowMs,
        val msgPing: String = CompanionAppConfig.Protocol.msgPing,
        val msgPong: String = CompanionAppConfig.Protocol.msgPong,
        val msgHeartbeat: String = CompanionAppConfig.Protocol.msgHeartbeat,
        val msgClientDisconnect: String = CompanionAppConfig.Protocol.msgClientDisconnect,
        val logTag: String = CompanionAppConfig.logTag
    )

    internal interface Callbacks {
        fun onControlMessage(message: ControlMessage)
        fun onStatus(message: String)
        fun onVerbose(message: String)
        fun onRuntimeThrowable(scope: String, throwable: Throwable)
        fun buildHelloMessage(deviceId: String): ControlMessage
        fun resolveStableDeviceId(): String
        fun hasActiveRtcSession(): Boolean
        fun resetSessionRuntime(closeRtc: Boolean)
        fun activeSessionId(): String?
        fun pairingToken(): String?
        fun onHandshakeTimeout(endpoint: HostEndpoint, reason: String)
    }

    private val controlRouteHealth = ControlRouteHealthTracker()
    private val reconnectPolicy = ControlRouteReconnectPolicy(config.fastReconnectWindowMs)
    private val handshakeWatchdog = ControlRouteDelayedAction(scope)
    private val helloRefresh = ControlRouteDelayedAction(scope)
    private val heartbeatLoop = ControlRouteHeartbeatLoop(scope)

    @Volatile private var sessionClient: SessionClient? = null
    @Volatile private var activeControlEndpoint: HostEndpoint? = null
    @Volatile private var awaitingHostHandshake = false
    @Volatile private var controlConnectInFlight = false
    @Volatile private var pendingEndpointLabel: String? = null
    @Volatile private var handshakeFailureReported = false

    private var lastKnownStandbyPort = config.defaultHostPort
    private var lastHelloDisplaySignature: String? = null

    fun sessionClient(): SessionClient? = sessionClient

    fun activeControlEndpoint(): HostEndpoint? = activeControlEndpoint

    fun activeControlEndpointLabel(): String? = activeControlEndpoint?.label

    fun lastKnownStandbyPort(): Int = lastKnownStandbyPort

    fun setLastKnownStandbyPort(port: Int) {
        lastKnownStandbyPort = port
    }

    fun isControlConnectInFlight(): Boolean = controlConnectInFlight

    fun isAwaitingHostHandshake(): Boolean = awaitingHostHandshake

    fun hasActiveControlClient(): Boolean = sessionClient?.isActive() == true

    fun isSessionClientConnected(): Boolean = sessionClient?.isConnected() == true

    fun refreshHelloForDisplayTransition(
        delayMs: Long = config.defaultHelloRefreshDelayMs,
        sendImmediately: Boolean = true
    ) {
        val client = sessionClient ?: return
        if (!client.isActive() || !client.isConnected()) {
            return
        }

        if (sendImmediately) {
            sendHello(force = false)
        }
        scheduleHelloRefresh(delayMs)
    }

    fun connectToHost(host: String, port: Int) {
        try {
            val endpoint = HostEndpoint(host, port)
            if (isSameActiveControlEndpoint(endpoint)) {
                return
            }

            if (callbacks.hasActiveRtcSession()) {
                val existingClient = sessionClient
                if (existingClient != null && existingClient.isActive()) {
                    callbacks.onVerbose(
                        "Skip connectToHost(${endpoint.label}): active control socket already present during streaming."
                    )
                    return
                }
            }

            if (controlConnectInFlight) {
                callbacks.onVerbose("Skip connectToHost(${endpoint.label}): control connect already in flight.")
                return
            }

            if (callbacks.hasActiveRtcSession()) {
                val currentEndpoint = activeControlEndpoint
                val currentClient = sessionClient
                if (currentEndpoint != null &&
                    currentClient != null &&
                    currentClient.isConnected() &&
                    !(currentEndpoint.host.equals(endpoint.host, ignoreCase = true) &&
                        currentEndpoint.port == endpoint.port)
                ) {
                    callbacks.onVerbose(
                        "Skip connectToHost(${endpoint.label}): active stream pinned to ${currentEndpoint.label}."
                    )
                    return
                }
            }

            val preserveActiveRtcSession = canPreserveActiveRtcSession(endpoint)
            prepareForControlReconnect(endpoint, preserveActiveRtcSession)
            controlConnectInFlight = true
            val client = createSessionClient(endpoint, preserveActiveRtcSession)
            sessionClient = client
            client.connect(endpoint.host, endpoint.port)
        } catch (t: Throwable) {
            controlConnectInFlight = false
            callbacks.onRuntimeThrowable("connectToHost", t)
        }
    }

    fun shutdownSessionClient(reason: String = "client_shutdown") {
        controlConnectInFlight = false
        notifyHostClientDisconnect(reason)
        stopControlHeartbeatLoop()
        resetHostHandshakeState()
        sessionClient?.shutdown()
        sessionClient = null
        controlRouteHealth.markSocketWritable(false)
        if (!callbacks.hasActiveRtcSession()) {
            activeControlEndpoint = null
        }
    }

    fun sendControl(message: ControlMessage): Boolean {
        return try {
            val sent = sessionClient?.send(message) ?: false
            controlRouteHealth.markSocketWritable(sent)
            if (!sent &&
                message.type != config.msgPing &&
                message.type != config.msgPong &&
                message.type != config.msgHeartbeat &&
                message.type != config.msgClientDisconnect
            ) {
                Log.w(config.logTag, "Control message send dropped. type=${message.type}")
            }
            sent
        } catch (t: Throwable) {
            controlRouteHealth.markSocketWritable(false)
            callbacks.onRuntimeThrowable("sendControl:${message.type}", t)
            false
        }
    }

    fun sendControlBestEffortNoThrow(message: ControlMessage): Boolean {
        return try {
            val sent = sessionClient?.send(message) ?: false
            controlRouteHealth.markSocketWritable(sent)
            sent
        } catch (_: Throwable) {
            controlRouteHealth.markSocketWritable(false)
            false
        }
    }

    fun markInboundHostControlFrame(nowRealtimeMs: Long = SystemClock.elapsedRealtime()) {
        controlRouteHealth.markInbound(nowRealtimeMs)
    }

    fun completeHostHandshakeIfPending() {
        if (!awaitingHostHandshake) {
            return
        }

        awaitingHostHandshake = false
        handshakeWatchdog.cancel()
        controlRouteHealth.markSocketWritable(sessionClient?.isConnected() == true)

        pendingEndpointLabel?.let {
            callbacks.onStatus(statusText.controlConnected(it))
            callbacks.onVerbose("Host handshake completed for $it")
        }
        activeControlEndpoint?.let { endpoint ->
            if (endpoint.host == CompanionAppConfig.Network.usbLoopbackHost ||
                endpoint.host == CompanionAppConfig.Network.emulatorLoopbackHost
            ) {
                callbacks.onVerbose("loopback_candidate_authenticated:endpoint=${endpoint.label}")
            }
        }
        pendingEndpointLabel = null
    }

    fun isControlRouteOperational(nowRealtimeMs: Long = SystemClock.elapsedRealtime()): Boolean {
        val client = sessionClient ?: return false
        if (!client.isConnected() || !client.isActive()) {
            controlRouteHealth.markSocketWritable(false)
            return false
        }

        return controlRouteHealth.isOperational(
            nowRealtimeMs = nowRealtimeMs,
            awaitingHandshake = awaitingHostHandshake,
            staleTimeoutMs = ControlRouteTimingPolicy.resolveStaleTimeoutMs(
                callbacks.hasActiveRtcSession(),
                config.controlRouteStaleTimeoutMs,
                config.streamingControlRouteStaleTimeoutMs
            )
        )
    }

    fun startFastReconnectWindow(reason: String) {
        val until = reconnectPolicy.startWindow(SystemClock.elapsedRealtime())
        callbacks.onVerbose("Fast reconnect window enabled ($reason) until=$until")
    }

    fun isFastReconnectWindow(nowRealtimeMs: Long = SystemClock.elapsedRealtime()): Boolean {
        return reconnectPolicy.isInWindow(nowRealtimeMs)
    }

    private fun isSameActiveControlEndpoint(endpoint: HostEndpoint): Boolean {
        val existingClient = sessionClient
        val currentEndpoint = activeControlEndpoint
        return existingClient != null &&
            existingClient.isActive() &&
            currentEndpoint != null &&
            currentEndpoint.host.equals(endpoint.host, ignoreCase = true) &&
            currentEndpoint.port == endpoint.port
    }

    private fun canPreserveActiveRtcSession(endpoint: HostEndpoint): Boolean {
        if (!callbacks.hasActiveRtcSession()) {
            return false
        }

        val currentEndpoint = activeControlEndpoint ?: return false
        return currentEndpoint.host.equals(endpoint.host, ignoreCase = true) &&
            currentEndpoint.port == endpoint.port
    }

    private fun prepareForControlReconnect(endpoint: HostEndpoint, preserveActiveRtcSession: Boolean) {
        lastKnownStandbyPort = endpoint.port
        shutdownSessionClient(reason = "control_reconnect")
        if (!preserveActiveRtcSession) {
            callbacks.resetSessionRuntime(closeRtc = true)
        } else {
            callbacks.onStatus(statusText.controlReconnectingKeepingStream())
        }
        resetHostHandshakeState()
    }

    private fun createSessionClient(
        endpoint: HostEndpoint,
        preserveActiveRtcSession: Boolean
    ): SessionClient {
        lateinit var clientRef: SessionClient
        clientRef = SessionClient(
            onMessage = callbacks::onControlMessage,
            onConnected = onConnected@{
                if (sessionClient !== clientRef) {
                    callbacks.onVerbose("Ignoring stale onConnected callback for ${endpoint.label}")
                    return@onConnected
                }
                onControlClientConnected(endpoint, clientRef, preserveActiveRtcSession)
            },
            onClosed = onClosed@{ closeReason ->
                if (sessionClient !== clientRef) {
                    callbacks.onVerbose("Ignoring stale onClosed callback for ${endpoint.label}")
                    return@onClosed
                }
                onControlClientClosed(endpoint, closeReason)
            },
            onError = onError@{ error ->
                if (sessionClient !== clientRef) {
                    callbacks.onVerbose("Ignoring stale onError callback for ${endpoint.label}: $error")
                    return@onError
                }
                onControlClientError(endpoint, error)
            }
        )
        return clientRef
    }

    private fun onControlClientConnected(
        endpoint: HostEndpoint,
        clientRef: SessionClient,
        preserveActiveRtcSession: Boolean
    ) {
        controlConnectInFlight = false
        controlRouteHealth.clear()
        controlRouteHealth.markSocketWritable(true)
        reconnectPolicy.clear()
        activeControlEndpoint = endpoint
        pendingEndpointLabel = endpoint.label
        beginHostHandshakeWatchdog(endpoint, clientRef)
        if (preserveActiveRtcSession) {
            callbacks.onStatus(statusText.controlReconnectingKeepingStream())
        } else {
            callbacks.onStatus(statusText.controlConnectedWaitingHandshake(endpoint.label))
        }
        sendHello(force = true)
        startControlHeartbeatLoop(clientRef)
    }

    private fun onControlClientClosed(endpoint: HostEndpoint, closeReason: String) {
        val reason = closeReason.ifBlank { "unknown" }
        Log.w(config.logTag, "Control channel closed for ${endpoint.label}, reason=$reason")
        controlConnectInFlight = false
        controlRouteHealth.markSocketWritable(false)
        if (awaitingHostHandshake && !handshakeFailureReported) {
            handshakeFailureReported = true
            callbacks.onHandshakeTimeout(endpoint, ControlRouteTimingPolicy.HandshakeFailureHostStateMissing)
        }
        if (!ControlRouteReconnectPolicy.isIntentionalCloseReason(reason)) {
            startFastReconnectWindow("control_closed:$reason")
        }
        stopControlHeartbeatLoop()
        resetHostHandshakeState()
        sessionClient = null
        if (!callbacks.hasActiveRtcSession()) {
            activeControlEndpoint = null
            callbacks.resetSessionRuntime(closeRtc = true)
            callbacks.onStatus(
                if (CompanionDisconnectFaultPolicy.shouldUseNeutralControlCloseStatus(reason)) {
                    statusText.controlClosedExpected()
                } else {
                    statusText.controlClosed(reason)
                }
            )
        } else {
            callbacks.onStatus(statusText.controlReconnectingKeepingStream())
        }
    }

    private fun onControlClientError(endpoint: HostEndpoint, error: String) {
        Log.w(config.logTag, "Control channel error on ${endpoint.label}: $error")
        controlConnectInFlight = false
        controlRouteHealth.markSocketWritable(false)
        if (awaitingHostHandshake && !handshakeFailureReported) {
            handshakeFailureReported = true
            callbacks.onHandshakeTimeout(endpoint, ControlRouteTimingPolicy.HandshakeFailureConnect)
            callbacks.onVerbose("loopback_candidate_connect_failed:endpoint=${endpoint.label},reason=${ControlRouteTimingPolicy.HandshakeFailureConnect}")
        }
        startFastReconnectWindow("control_error")
        callbacks.onStatus(statusText.controlError(error))
    }

    private fun sendHello(force: Boolean = false) {
        val client = sessionClient ?: return
        if (!client.isConnected()) {
            return
        }

        val message = callbacks.buildHelloMessage(callbacks.resolveStableDeviceId())
        val displaySignature = "${message.screenWidth}x${message.screenHeight}"
        if (!force && displaySignature == lastHelloDisplaySignature) {
            return
        }

        lastHelloDisplaySignature = displaySignature
        callbacks.onVerbose("Sending hello: display=$displaySignature")
        sendControl(message)
    }

    private fun scheduleHelloRefresh(delayMs: Long = config.defaultHelloRefreshDelayMs) {
        val client = sessionClient ?: return
        if (!client.isActive() || !client.isConnected()) {
            return
        }

        helloRefresh.schedule(delayMs) {
            if (sessionClient?.isConnected() == true) {
                sendHello(force = false)
            }
        }
    }

    private fun startControlHeartbeatLoop(clientRef: SessionClient) {
        heartbeatLoop.start(
            clientRef = clientRef,
            currentClient = { sessionClient },
            isClientActive = { clientRef.isActive() },
            nextDelayMs = {
                if (callbacks.hasActiveRtcSession()) {
                    config.streamingHeartbeatIntervalMs
                } else {
                    config.standbyHeartbeatIntervalMs
                }
            }
        ) { activeClient ->
            if (activeClient.isConnected()) {
                val sent = sendControlBestEffortNoThrow(
                    ControlMessage(
                        type = config.msgHeartbeat,
                        sessionId = callbacks.activeSessionId(),
                        deviceId = callbacks.resolveStableDeviceId(),
                        pairingToken = callbacks.pairingToken()
                    )
                )
                if (!sent) {
                    controlRouteHealth.markSocketWritable(false)
                }
            } else {
                controlRouteHealth.markSocketWritable(false)
            }
        }
    }

    private fun stopControlHeartbeatLoop() {
        heartbeatLoop.stop()
    }

    private fun notifyHostClientDisconnect(reason: String) {
        val client = sessionClient ?: return
        if (!client.isConnected()) {
            return
        }

        try {
            val sent = client.sendImmediate(
                ControlMessage(
                    type = config.msgClientDisconnect,
                    sessionId = callbacks.activeSessionId(),
                    deviceId = callbacks.resolveStableDeviceId(),
                    pairingToken = callbacks.pairingToken(),
                    error = reason
                )
            )
            controlRouteHealth.markSocketWritable(sent)
        } catch (_: Throwable) {
            controlRouteHealth.markSocketWritable(false)
        }
    }

    private fun beginHostHandshakeWatchdog(
        endpoint: HostEndpoint,
        clientRef: SessionClient?
    ) {
        awaitingHostHandshake = true
        handshakeFailureReported = false
        handshakeWatchdog.schedule(
            ControlRouteTimingPolicy.resolveHandshakeTimeoutMs(
                callbacks.hasActiveRtcSession(),
                config.standbyHandshakeTimeoutMs,
                config.streamingReconnectHandshakeTimeoutMs
            )
        ) {
            val current = sessionClient
            if (!awaitingHostHandshake || current == null || current !== clientRef || !current.isActive()) {
                return@schedule
            }

            handshakeFailureReported = true
            callbacks.onHandshakeTimeout(endpoint, ControlRouteTimingPolicy.HandshakeFailurePendingHelloTimeout)
            callbacks.onVerbose("loopback_candidate_handshake_timeout:endpoint=${endpoint.label},reason=${ControlRouteTimingPolicy.HandshakeFailurePendingHelloTimeout}")
            Log.w(config.logTag, "Handshake timeout for ${endpoint.label}; recycling control socket.")
            startFastReconnectWindow("handshake_timeout")
            callbacks.onStatus(statusText.controlHandshakeRetry(endpoint.label))
            shutdownSessionClient(reason = "handshake_timeout")
        }
    }

    private fun resetHostHandshakeState() {
        awaitingHostHandshake = false
        handshakeFailureReported = false
        controlRouteHealth.clear()
        handshakeWatchdog.cancel()
        helloRefresh.cancel()
        pendingEndpointLabel = null
        lastHelloDisplaySignature = null
    }
}
