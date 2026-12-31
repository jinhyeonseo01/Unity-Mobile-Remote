package com.clerin.unity.remote.companion.session

import kotlin.math.max
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

/**
 * Responsibility: coordinate ping->pong render-aware timing for latency probes.
 * Inputs: host ping metadata and frame-render timestamps.
 * Outputs: drained pending pong batch through callback.
 * Threading: synchronized gate for shared queue, fallback timer on coroutine scope.
 * Failure handling: fallback flush guarantees eventual pong even without render callback.
 */
class CompanionSessionCoordinator(
    private val scope: CoroutineScope,
    private val pongRenderWaitTimeoutMs: Long
) {
    data class PendingPong(
        val pingId: String?,
        val hostTimestampMs: Long?,
        val hostVideoFrameTimestampMs: Long?,
        val hostVideoFrameSequence: Long?,
        val clientReceiveTimestampMs: Long
    )

    private val pendingPongGate = Any()
    private val pendingPongs = mutableListOf<PendingPong>()
    @Volatile private var hasPendingPongs = false
    private var pendingPongFallbackJob: Job? = null

    fun hasPendingPongs(): Boolean = hasPendingPongs

    fun enqueuePendingPong(
        pingId: String?,
        hostTimestampMs: Long?,
        hostVideoFrameTimestampMs: Long?,
        hostVideoFrameSequence: Long?,
        clientReceiveTimestampMs: Long,
        onFallbackFlush: (Long) -> Unit
    ) {
        synchronized(pendingPongGate) {
            pendingPongs += PendingPong(
                pingId = pingId,
                hostTimestampMs = hostTimestampMs,
                hostVideoFrameTimestampMs = hostVideoFrameTimestampMs,
                hostVideoFrameSequence = hostVideoFrameSequence,
                clientReceiveTimestampMs = clientReceiveTimestampMs
            )
            hasPendingPongs = true
        }

        ensureFallbackTimer(onFallbackFlush)
    }

    fun flushPendingPongsOnFrame(
        renderedAtMs: Long,
        clientDecodeTimestampMs: Long?,
        sendPong: (PendingPong, Long, Long?) -> Unit
    ) {
        val pendingBatch: List<PendingPong>
        synchronized(pendingPongGate) {
            if (pendingPongs.isEmpty()) {
                hasPendingPongs = false
                return
            }

            pendingBatch = pendingPongs.toList()
            pendingPongs.clear()
            hasPendingPongs = false
        }

        pendingPongFallbackJob?.cancel()
        pendingPongFallbackJob = null
        pendingBatch.forEach { pending ->
            val effectiveRenderTimestampMs = max(renderedAtMs, pending.clientReceiveTimestampMs)
            sendPong(pending, effectiveRenderTimestampMs, clientDecodeTimestampMs)
        }
    }

    fun clearPendingPongs() {
        synchronized(pendingPongGate) {
            pendingPongs.clear()
            hasPendingPongs = false
        }

        pendingPongFallbackJob?.cancel()
        pendingPongFallbackJob = null
    }

    private fun ensureFallbackTimer(onFallbackFlush: (Long) -> Unit) {
        if (pendingPongFallbackJob?.isActive == true) {
            return
        }

        val hasPending = synchronized(pendingPongGate) { pendingPongs.isNotEmpty() }
        if (!hasPending) {
            return
        }

        pendingPongFallbackJob = scope.launch {
            delay(pongRenderWaitTimeoutMs)
            val stillPending = synchronized(pendingPongGate) { pendingPongs.isNotEmpty() }
            if (!stillPending) {
                return@launch
            }

            onFallbackFlush(System.currentTimeMillis())
        }
    }
}
