package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.net.SessionClient
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

internal class ControlRouteReconnectPolicy(
    private val fastReconnectWindowMs: Long
) {
    private var fastReconnectUntilRealtimeMs = 0L

    fun startWindow(nowRealtimeMs: Long): Long {
        val nextUntil = nowRealtimeMs + fastReconnectWindowMs
        if (nextUntil > fastReconnectUntilRealtimeMs) {
            fastReconnectUntilRealtimeMs = nextUntil
        }
        return fastReconnectUntilRealtimeMs
    }

    fun clear() {
        fastReconnectUntilRealtimeMs = 0L
    }

    fun isInWindow(nowRealtimeMs: Long): Boolean {
        return nowRealtimeMs < fastReconnectUntilRealtimeMs
    }

    companion object {
        fun isIntentionalCloseReason(reason: String): Boolean {
            return reason.startsWith("manual_close", ignoreCase = true) ||
                reason.startsWith("shutdown", ignoreCase = true) ||
                reason.startsWith("connect_reset", ignoreCase = true) ||
                reason.startsWith("control_reconnect", ignoreCase = true)
        }
    }
}

internal object ControlRouteTimingPolicy {
    const val HandshakeFailureConnect = "connect_failure"
    const val HandshakeFailurePendingHelloTimeout = "pending_hello_timeout"
    const val HandshakeFailureHostStateMissing = "host_state_missing"

    fun resolveHandshakeTimeoutMs(
        hasActiveRtcSession: Boolean,
        standbyHandshakeTimeoutMs: Long,
        streamingReconnectHandshakeTimeoutMs: Long
    ): Long {
        return if (hasActiveRtcSession) {
            streamingReconnectHandshakeTimeoutMs
        } else {
            standbyHandshakeTimeoutMs
        }
    }

    fun resolveStaleTimeoutMs(
        hasActiveRtcSession: Boolean,
        standbyStaleTimeoutMs: Long,
        streamingStaleTimeoutMs: Long
    ): Long {
        return if (hasActiveRtcSession) {
            streamingStaleTimeoutMs
        } else {
            standbyStaleTimeoutMs
        }
    }

    fun resolveLoopbackBackoffMs(
        reason: String,
        connectFailureBackoffMs: Long,
        handshakeBackoffMs: Long
    ): Long {
        return if (reason == HandshakeFailureConnect) {
            connectFailureBackoffMs
        } else {
            handshakeBackoffMs
        }
    }
}

internal class ControlRouteDelayedAction(
    private val scope: CoroutineScope
) {
    private var job: Job? = null

    fun schedule(
        delayMs: Long,
        block: suspend () -> Unit
    ) {
        cancel()
        job = scope.launch {
            delay(delayMs)
            block()
        }
    }

    fun cancel() {
        job?.cancel()
        job = null
    }
}

internal class ControlRouteHeartbeatLoop(
    private val scope: CoroutineScope
) {
    private var job: Job? = null

    fun start(
        clientRef: SessionClient,
        currentClient: () -> SessionClient?,
        isClientActive: () -> Boolean,
        nextDelayMs: () -> Long,
        onTick: (SessionClient) -> Unit
    ) {
        stop()
        job = scope.launch {
            while (isActive && currentClient() === clientRef && isClientActive()) {
                onTick(clientRef)
                delay(nextDelayMs())
            }
        }
    }

    fun stop() {
        job?.cancel()
        job = null
    }
}
