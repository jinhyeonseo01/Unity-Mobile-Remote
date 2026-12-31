package com.clerin.unity.remote.companion.session

/**
 * Responsibility: track control-route health as two distinct signals:
 * - local socket writability
 * - recent inbound host-originated control evidence
 * Outputs: "route operational" verdict used by standby/reconnect loop.
 * Threading: values are updated/read from multiple threads, so fields are volatile.
 */
class ControlRouteHealthTracker {
    @Volatile private var lastInboundRealtimeMs: Long = 0L
    @Volatile private var socketWritable = false

    fun markInbound(nowRealtimeMs: Long) {
        if (nowRealtimeMs > 0L) {
            lastInboundRealtimeMs = nowRealtimeMs
        }
    }

    fun markSocketWritable(isWritable: Boolean) {
        socketWritable = isWritable
    }

    fun isSocketWritable(): Boolean = socketWritable

    // Compatibility shim for legacy callers that previously treated local heartbeat send as activity.
    fun markHeartbeatSent(nowRealtimeMs: Long) {
        if (nowRealtimeMs > 0L) {
            socketWritable = true
        }
    }

    // Compatibility shim for legacy callers still seeding "activity" on reconnect.
    fun seedActivity(nowRealtimeMs: Long) {
        markSocketWritable(true)
        markInbound(nowRealtimeMs)
    }

    fun clear() {
        lastInboundRealtimeMs = 0L
        socketWritable = false
    }

    fun isOperational(
        nowRealtimeMs: Long,
        awaitingHandshake: Boolean,
        staleTimeoutMs: Long
    ): Boolean {
        if (!socketWritable || awaitingHandshake) {
            return false
        }

        if (lastInboundRealtimeMs <= 0L) {
            return false
        }

        return nowRealtimeMs - lastInboundRealtimeMs <= staleTimeoutMs
    }

    fun isOperational(
        nowRealtimeMs: Long,
        isConnected: Boolean,
        isActive: Boolean,
        awaitingHandshake: Boolean,
        staleTimeoutMs: Long
    ): Boolean {
        if (!isConnected || !isActive) {
            return false
        }

        return isOperational(
            nowRealtimeMs = nowRealtimeMs,
            awaitingHandshake = awaitingHandshake,
            staleTimeoutMs = staleTimeoutMs
        )
    }
}
