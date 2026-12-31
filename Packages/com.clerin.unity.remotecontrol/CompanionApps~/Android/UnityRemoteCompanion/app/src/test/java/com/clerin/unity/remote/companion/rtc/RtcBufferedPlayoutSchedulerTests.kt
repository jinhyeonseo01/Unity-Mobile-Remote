package com.clerin.unity.remote.companion.rtc

import java.nio.ByteBuffer
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.webrtc.VideoFrame

class RtcBufferedPlayoutSchedulerTests {
    @Test
    fun enqueue_trimsQueueToResponsiveDepth() {
        val scheduler = RtcBufferedPlayoutScheduler(nowRealtimeMsProvider = steppedClock())

        repeat(8) { index ->
            scheduler.enqueue(createFrame(timestampNs = index.toLong()), effectiveBufferFrames = 1)
        }

        assertEquals(4, scheduler.queueDepth())
    }

    @Test
    fun drain_rebuffersUntilTargetDepthThenStartsRendering() {
        val scheduler = RtcBufferedPlayoutScheduler(nowRealtimeMsProvider = steppedClock())

        scheduler.enqueue(createFrame(timestampNs = 1L), effectiveBufferFrames = 2)
        val initial = scheduler.drain(effectiveBufferFrames = 2) { _, _ -> }

        scheduler.enqueue(createFrame(timestampNs = 2L), effectiveBufferFrames = 2)
        scheduler.enqueue(createFrame(timestampNs = 3L), effectiveBufferFrames = 2)
        var rendered = 0
        val started = scheduler.drain(effectiveBufferFrames = 2) { _, firstBufferedRender ->
            if (firstBufferedRender) {
                rendered += 1
            }
        }

        assertTrue(initial is RtcBufferedPlayoutDrainResult.Wait)
        assertTrue(started is RtcBufferedPlayoutDrainResult.Rendered)
        assertEquals(1, rendered)
    }

    @Test
    fun clear_resetsQueueCountersAndDrainClock() {
        val scheduler = RtcBufferedPlayoutScheduler(nowRealtimeMsProvider = steppedClock())

        scheduler.enqueue(createFrame(timestampNs = 1L), effectiveBufferFrames = 1)
        scheduler.enqueue(createFrame(timestampNs = 2L), effectiveBufferFrames = 1)
        scheduler.drain(effectiveBufferFrames = 0) { _, _ -> }

        scheduler.clear()

        val snapshot = scheduler.snapshot()
        assertEquals(0, snapshot.queueDepth)
        assertEquals(0L, snapshot.bufferedEnqueuedFrameCount)
        assertEquals(0L, snapshot.bufferedRenderedFrameCount)
        assertTrue(scheduler.drain(effectiveBufferFrames = 0) { _, _ -> } is RtcBufferedPlayoutDrainResult.Idle)
    }

    @Test
    fun zeroEffectiveBuffer_rendersImmediatelyWithoutBufferedWait() {
        val scheduler = RtcBufferedPlayoutScheduler(nowRealtimeMsProvider = steppedClock())
        scheduler.enqueue(createFrame(timestampNs = 1L), effectiveBufferFrames = 0)

        var rendered = 0
        val result = scheduler.drain(effectiveBufferFrames = 0) { _, _ ->
            rendered += 1
        }

        assertTrue(result is RtcBufferedPlayoutDrainResult.Rendered)
        assertEquals(1, rendered)
        assertEquals(0, scheduler.queueDepth())
    }

    private fun steppedClock(
        startMs: Long = 1_000L,
        stepMs: Long = 16L
    ): () -> Long {
        var nowMs = startMs - stepMs
        return {
            nowMs += stepMs
            nowMs
        }
    }

    private fun createFrame(timestampNs: Long): VideoFrame {
        return VideoFrame(FakeI420Buffer(1280, 720), 0, timestampNs)
    }

    private class FakeI420Buffer(
        private val width: Int,
        private val height: Int
    ) : VideoFrame.I420Buffer {
        private val byteBuffer = ByteBuffer.allocateDirect(1)
        private var refCount = 1

        override fun getWidth(): Int = width

        override fun getHeight(): Int = height

        override fun toI420(): VideoFrame.I420Buffer = this

        override fun retain() {
            refCount += 1
        }

        override fun release() {
            refCount -= 1
        }

        override fun cropAndScale(
            cropX: Int,
            cropY: Int,
            cropWidth: Int,
            cropHeight: Int,
            scaleWidth: Int,
            scaleHeight: Int
        ): VideoFrame.Buffer {
            return this
        }

        override fun getDataY(): ByteBuffer = byteBuffer

        override fun getDataU(): ByteBuffer = byteBuffer

        override fun getDataV(): ByteBuffer = byteBuffer

        override fun getStrideY(): Int = width

        override fun getStrideU(): Int = width.coerceAtLeast(1)

        override fun getStrideV(): Int = width.coerceAtLeast(1)
    }
}
