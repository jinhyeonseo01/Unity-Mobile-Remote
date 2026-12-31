package com.clerin.unity.remote.companion.session

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Test
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest

class CompanionSessionLatencyPongTests {
    @Test
    fun latencyPongFactory_preservesHostFrameCorrelationFields() {
        val message = CompanionLatencyPongFactory.build(
            type = "pong",
            sessionId = "session-a",
            pingId = "p1",
            hostTimestampMs = 100L,
            hostVideoFrameTimestampMs = 200L,
            hostVideoFrameSequence = 3L,
            clientReceiveTimestampMs = 300L,
            clientSendTimestampMs = 310L,
            clientDecodeTimestampMs = 320L,
            clientRenderTimestampMs = 330L
        )

        assertEquals("pong", message.type)
        assertEquals(100L, message.hostTimestampMs)
        assertEquals(200L, message.hostVideoFrameTimestampMs)
        assertEquals(3L, message.hostVideoFrameSequence)
        assertEquals(330L, message.clientRenderTimestampMs)
    }

    @Test
    fun sessionCoordinator_flushPreservesPendingHostFrameCorrelation() = runTest {
        val coordinator = CompanionSessionCoordinator(this, pongRenderWaitTimeoutMs = 50L)
        var flushedPending: CompanionSessionCoordinator.PendingPong? = null
        var flushedRenderTimestampMs: Long? = null
        var flushedDecodeTimestampMs: Long? = null

        coordinator.enqueuePendingPong(
            pingId = "p1",
            hostTimestampMs = 100L,
            hostVideoFrameTimestampMs = 200L,
            hostVideoFrameSequence = 4L,
            clientReceiveTimestampMs = 300L,
            onFallbackFlush = {}
        )

        coordinator.flushPendingPongsOnFrame(
            renderedAtMs = 350L,
            clientDecodeTimestampMs = 340L
        ) { pending, effectiveRenderTimestampMs, decodeTimestamp ->
            flushedPending = pending
            flushedRenderTimestampMs = effectiveRenderTimestampMs
            flushedDecodeTimestampMs = decodeTimestamp
        }

        assertNotNull(flushedPending)
        assertEquals(100L, flushedPending?.hostTimestampMs)
        assertEquals(200L, flushedPending?.hostVideoFrameTimestampMs)
        assertEquals(4L, flushedPending?.hostVideoFrameSequence)
        assertEquals(350L, flushedRenderTimestampMs)
        assertEquals(340L, flushedDecodeTimestampMs)
    }

    @Test
    fun sessionCoordinator_fallbackFlushRetainsPendingHostFrameCorrelation() = runTest {
        val coordinator = CompanionSessionCoordinator(this, pongRenderWaitTimeoutMs = 50L)
        var fallbackTimestampMs: Long? = null
        var flushedPending: CompanionSessionCoordinator.PendingPong? = null

        coordinator.enqueuePendingPong(
            pingId = "p2",
            hostTimestampMs = 101L,
            hostVideoFrameTimestampMs = 201L,
            hostVideoFrameSequence = 5L,
            clientReceiveTimestampMs = 301L,
            onFallbackFlush = { fallbackTimestampMs = it }
        )

        advanceTimeBy(60L)
        runCurrent()

        assertNotNull(fallbackTimestampMs)

        coordinator.flushPendingPongsOnFrame(
            renderedAtMs = fallbackTimestampMs!!,
            clientDecodeTimestampMs = 341L
        ) { pending, _, _ ->
            flushedPending = pending
        }

        assertNotNull(flushedPending)
        assertEquals(101L, flushedPending?.hostTimestampMs)
        assertEquals(201L, flushedPending?.hostVideoFrameTimestampMs)
        assertEquals(5L, flushedPending?.hostVideoFrameSequence)
    }
}
