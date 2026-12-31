package com.clerin.unity.remote.companion.rtc

import org.junit.Assert.assertEquals
import org.junit.Test

class RtcRemoteFrameTimestampObserverTests {
    @Test
    fun onDecodedFrame_withoutProbe_returnsNoEvents() {
        val observer = RtcRemoteFrameTimestampObserver()

        val result = observer.onDecodedFrame(wallClockMs = 1_234L, immediateRender = true)

        assertEquals(RtcRemoteFrameTimestampEvents(), result)
    }

    @Test
    fun onDecodedFrame_withProbeAndImmediateRender_returnsMatchedDecodeAndRenderTimestamps() {
        val observer = RtcRemoteFrameTimestampObserver()
        observer.armProbe()

        val result = observer.onDecodedFrame(wallClockMs = 2_345L, immediateRender = true)

        assertEquals(
            RtcRemoteFrameTimestampEvents(
                decodedAtMs = 2_345L,
                renderedAtMs = 2_345L
            ),
            result
        )
    }

    @Test
    fun onDecodedFrame_withProbeAndBufferedPath_returnsDecodeTimestampOnly() {
        val observer = RtcRemoteFrameTimestampObserver()
        observer.armProbe()

        val result = observer.onDecodedFrame(wallClockMs = 3_456L, immediateRender = false)

        assertEquals(
            RtcRemoteFrameTimestampEvents(decodedAtMs = 3_456L),
            result
        )
    }

    @Test
    fun onBufferedFrameRendered_returnsRenderTimestampRegardlessOfProbeState() {
        val observer = RtcRemoteFrameTimestampObserver()

        assertEquals(4_567L, observer.onBufferedFrameRendered(wallClockMs = 4_567L))

        observer.armProbe()
        observer.onDecodedFrame(wallClockMs = 4_890L, immediateRender = false)
        assertEquals(4_999L, observer.onBufferedFrameRendered(wallClockMs = 4_999L))
    }

    @Test
    fun reset_clearsArmedProbeState() {
        val observer = RtcRemoteFrameTimestampObserver()
        observer.armProbe()

        observer.reset()
        val result = observer.onDecodedFrame(wallClockMs = 5_678L, immediateRender = true)

        assertEquals(RtcRemoteFrameTimestampEvents(), result)
    }
}
