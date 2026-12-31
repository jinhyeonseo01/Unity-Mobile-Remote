package com.clerin.unity.remote.companion.rtc

import android.os.Handler
import android.os.Looper
import android.view.View
import androidx.appcompat.app.AppCompatActivity
import java.nio.ByteBuffer
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.webrtc.SurfaceViewRenderer
import org.webrtc.VideoFrame
import java.util.concurrent.TimeUnit

@RunWith(RobolectricTestRunner::class)
class RtcRemoteVideoPlayoutControllerAdaptiveRobolectricTests {
    @Test
    fun setVideoBufferFrames_updatesRequestedCeilingWithoutImmediateEffectivePromotion() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)

        controller.setVideoBufferFrames(2)

        assertTrue(callbacks.effectiveBufferFrames.isEmpty())
        assertTrue(callbacks.statuses.none { it.startsWith("video_buffer_frames:") })
    }

    @Test
    fun setVideoBufferFrames_clampsEffectiveImmediatelyWhenRequestedCeilingDrops() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)

        controller.setVideoBufferFrames(2)
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_750L))
        controller.setVideoBufferFrames(1)

        assertEquals(listOf(2, 1), callbacks.effectiveBufferFrames)
        assertTrue(callbacks.statuses.contains("video_buffer_frames:2"))
        assertTrue(callbacks.statuses.contains("video_buffer_frames:1"))
    }

    @Test
    fun setDecodeOnlyVideoMode_forcesZeroAndRestoresPreviousEffectiveBuffer() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)

        controller.setVideoBufferFrames(2)
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_750L))
        controller.setDecodeOnlyVideoMode(true)
        controller.setDecodeOnlyVideoMode(false)

        assertEquals(listOf(2, 0, 2), callbacks.effectiveBufferFrames)
        assertTrue(callbacks.statuses.contains("video_decode_only_mode:1"))
        assertTrue(callbacks.statuses.contains("video_decode_only_mode:0"))
    }

    @Test
    fun decodedTelemetry_directProbe_emitsDecodedAndRenderedOnce() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)

        controller.armRenderTimestampProbe()

        invokeHandleDecodedTelemetryFrame(
            controller = controller,
            frame = createFrame(timestampNs = 1L),
            decodeRealtimeMs = 111L,
            decodedAtMs = 222L
        )
        invokeHandleDecodedTelemetryFrame(
            controller = controller,
            frame = createFrame(timestampNs = 2L),
            decodeRealtimeMs = 333L,
            decodedAtMs = 444L
        )

        assertEquals(listOf(DecodedSample(111L, "direct", 0), DecodedSample(333L, "direct", 0)), callbacks.decodedSamples)
        assertEquals(listOf(222L), callbacks.decodedTimestamps)
        assertEquals(listOf(222L), callbacks.renderedTimestamps)
    }

    @Test
    fun decodedTelemetry_bufferedProbe_waitsUntilBufferedRenderForRenderTimestamp() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)
        controller.setVideoBufferFrames(2)
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_750L))
        controller.armRenderTimestampProbe()

        invokeHandleDecodedTelemetryFrame(
            controller = controller,
            frame = createFrame(timestampNs = 3L),
            decodeRealtimeMs = 555L,
            decodedAtMs = 666L
        )

        assertEquals(listOf(DecodedSample(555L, "buffered(2)", 0)), callbacks.decodedSamples)
        assertEquals(listOf(666L), callbacks.decodedTimestamps)
        assertTrue(callbacks.renderedTimestamps.isEmpty())

        invokeNotifyBufferedFrameRendered(controller, renderedAtMs = 777L)

        assertEquals(listOf(777L), callbacks.renderedTimestamps)
    }

    @Test
    fun close_resetsArmedProbeState() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)
        controller.armRenderTimestampProbe()

        controller.close()
        invokeHandleDecodedTelemetryFrame(
            controller = controller,
            frame = createFrame(timestampNs = 4L),
            decodeRealtimeMs = 888L,
            decodedAtMs = 999L
        )

        assertTrue(callbacks.decodedTimestamps.isEmpty())
        assertTrue(callbacks.renderedTimestamps.isEmpty())
    }

    @Test
    fun decodedTelemetry_forwardsFrameDimensionsIntoLayoutStatusThroughControllerCallbacks() {
        val callbacks = TestCallbacks()
        val controller = createController(callbacks)
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val renderer = SurfaceViewRenderer(activity)
        layoutView(renderer, width = 1920, height = 1080)
        bindLayoutRenderer(controller, renderer)
        callbacks.statuses.clear()

        controller.setFullscreenRenderProfile(true)
        invokeHandleDecodedTelemetryFrame(
            controller = controller,
            frame = createFrame(timestampNs = 5L, width = 1910, height = 1080),
            decodeRealtimeMs = 123L,
            decodedAtMs = 456L
        )
        shadowOf(Looper.getMainLooper()).idle()

        assertEquals(listOf(DecodedSample(123L, "direct", 0)), callbacks.decodedSamples)
        assertTrue(callbacks.statuses.contains("video_layout_mode:settling_fit"))

        shadowOf(Looper.getMainLooper()).idleFor(250, TimeUnit.MILLISECONDS)

        assertTrue(callbacks.statuses.contains("video_layout_mode:fill"))
        assertTrue(callbacks.statuses.contains("render_scale:SCALE_ASPECT_FILL"))
    }

    private fun createController(callbacks: TestCallbacks): RtcRemoteVideoPlayoutController {
        return RtcRemoteVideoPlayoutController(
            mainHandler = Handler(Looper.getMainLooper()),
            callbacks = callbacks
        )
    }

    private fun degradedEvidence(nowRealtimeMs: Long): RtcAdaptiveBufferEvidence {
        return RtcAdaptiveBufferEvidence(
            nowRealtimeMs = nowRealtimeMs,
            queueDepth = 0,
            jitterSpike = true,
            freezeCountDelta = 0L,
            jitterBufferAvgDeltaMs = -1L
        )
    }

    private fun createFrame(
        timestampNs: Long,
        width: Int = 1280,
        height: Int = 720
    ): VideoFrame {
        return VideoFrame(FakeI420Buffer(width, height), 0, timestampNs)
    }

    private fun invokeHandleDecodedTelemetryFrame(
        controller: RtcRemoteVideoPlayoutController,
        frame: VideoFrame,
        decodeRealtimeMs: Long,
        decodedAtMs: Long
    ) {
        val method = controller.javaClass.getDeclaredMethod(
            "handleDecodedTelemetryFrame",
            VideoFrame::class.java,
            Long::class.javaPrimitiveType,
            Long::class.javaPrimitiveType
        )
        method.isAccessible = true
        method.invoke(controller, frame, decodeRealtimeMs, decodedAtMs)
    }

    private fun invokeNotifyBufferedFrameRendered(
        controller: RtcRemoteVideoPlayoutController,
        renderedAtMs: Long
    ) {
        val method = controller.javaClass.getDeclaredMethod(
            "notifyBufferedFrameRendered",
            Long::class.javaPrimitiveType
        )
        method.isAccessible = true
        method.invoke(controller, renderedAtMs)
    }

    private fun bindLayoutRenderer(
        controller: RtcRemoteVideoPlayoutController,
        renderer: SurfaceViewRenderer
    ) {
        val field = controller.javaClass.getDeclaredField("rendererLayoutController")
        field.isAccessible = true
        val layoutController = field.get(controller) as RtcRendererLayoutController
        layoutController.bindRenderer(renderer)
    }

    private fun layoutView(view: View, width: Int, height: Int) {
        val widthSpec = View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY)
        val heightSpec = View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY)
        view.measure(widthSpec, heightSpec)
        view.layout(0, 0, width, height)
    }

    private data class DecodedSample(
        val decodedRealtimeMs: Long,
        val mode: String,
        val queueDepth: Int
    )

    private class TestCallbacks : RtcRemoteVideoPlayoutController.Callbacks {
        val statuses = mutableListOf<String>()
        val effectiveBufferFrames = mutableListOf<Int>()
        val decodedSamples = mutableListOf<DecodedSample>()
        val decodedTimestamps = mutableListOf<Long>()
        val renderedTimestamps = mutableListOf<Long>()

        override fun onStatus(status: String) {
            statuses += status
        }

        override fun onFrameDecodedSample(decodedRealtimeMs: Long, mode: String, queueDepth: Int) {
            decodedSamples += DecodedSample(decodedRealtimeMs, mode, queueDepth)
        }

        override fun onRemoteFrameDecoded(decodedAtMs: Long) {
            decodedTimestamps += decodedAtMs
        }

        override fun onRemoteFrameRendered(renderedAtMs: Long) {
            renderedTimestamps += renderedAtMs
        }

        override fun onEffectiveVideoBufferFramesChanged(bufferFrames: Int) {
            effectiveBufferFrames += bufferFrames
        }
    }

    private class FakeI420Buffer(
        private val width: Int,
        private val height: Int
    ) : VideoFrame.I420Buffer {
        private val byteBuffer = ByteBuffer.allocateDirect(1)

        override fun getWidth(): Int = width

        override fun getHeight(): Int = height

        override fun toI420(): VideoFrame.I420Buffer = this

        override fun retain() = Unit

        override fun release() = Unit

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
