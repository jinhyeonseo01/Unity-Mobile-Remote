package com.clerin.unity.remote.companion.rtc

import android.os.Handler
import android.os.SystemClock
import org.webrtc.EglBase
import org.webrtc.SurfaceViewRenderer
import org.webrtc.VideoFrame
import org.webrtc.VideoSink
import org.webrtc.VideoTrack

internal class RtcRemoteVideoPlayoutController(
    private val mainHandler: Handler,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal data class Config(
        val minVideoBufferFrames: Int = 0,
        val maxVideoBufferFrames: Int = 8,
        val maxBufferedVideoFrames: Int = 10,
        val minBufferedVideoFrames: Int = 4,
        val defaultTargetPlayoutFps: Int = 60,
        val minTargetPlayoutFps: Int = 15,
        val maxTargetPlayoutFps: Int = 240,
        val bufferedPlayoutRebufferExtraFrames: Int = 1,
        val bufferedPlayoutRebufferPollRatio: Double = 0.4,
        val bufferedPlayoutAdaptiveFloorRatio: Double = 0.75,
        val bufferedPlayoutAdaptiveCeilRatio: Double = 1.35,
        val bufferedPlayoutStartupDelayRatio: Double = 0.35,
        val bufferedPlayoutMaxWaitRatio: Double = 0.9,
        val bufferedPlayoutCatchUpMaxRatio: Double = 0.45,
        val bufferedPlayoutHardResyncFrames: Double = 2.5,
        val bufferedPlayoutWaitMinMs: Long = 1L,
        val bufferedPlayoutWaitMaxMs: Long = 16L,
        val frameIntervalEstimateAlpha: Double = 0.2,
        val frameIntervalEstimateMinMs: Double = 6.0,
        val frameIntervalEstimateMaxMs: Double = 50.0,
        val enableDecodeTelemetrySink: Boolean = true,
        val enableBufferedDirectFallback: Boolean = true,
        val bufferedDirectFallbackTimeoutMs: Long = 1200L,
        val statsSinkErrorLogIntervalMs: Long = 1000L,
        val fullscreenFillAspectTolerance: Float = 0.03f,
        val fullscreenFillSettleMs: Long = 220L
    )

    internal interface Callbacks {
        fun onStatus(status: String)
        fun onFrameDecodedSample(decodedRealtimeMs: Long, mode: String, queueDepth: Int)
        fun onRemoteFrameDecoded(decodedAtMs: Long)
        fun onRemoteFrameRendered(renderedAtMs: Long)
        fun onEffectiveVideoBufferFramesChanged(bufferFrames: Int)
    }

    private var videoRenderer: SurfaceViewRenderer? = null
    private var initializedRenderer: SurfaceViewRenderer? = null
    private var remoteVideoTrack: VideoTrack? = null
    private var telemetryVideoSink: VideoSink? = null
    private var remoteVideoSink: VideoSink? = null
    @Volatile private var lastStatsSinkErrorLogRealtimeMs = 0L

    private val effectiveVideoBufferController = RtcEffectiveVideoBufferController(
        config = RtcEffectiveVideoBufferController.Config(
            minVideoBufferFrames = config.minVideoBufferFrames,
            maxVideoBufferFrames = config.maxVideoBufferFrames
        )
    )
    private val bufferedPlayoutScheduler = RtcBufferedPlayoutScheduler(
        config = RtcBufferedPlayoutScheduler.Config(
            maxBufferedVideoFrames = config.maxBufferedVideoFrames,
            minBufferedVideoFrames = config.minBufferedVideoFrames,
            defaultTargetPlayoutFps = config.defaultTargetPlayoutFps,
            minTargetPlayoutFps = config.minTargetPlayoutFps,
            maxTargetPlayoutFps = config.maxTargetPlayoutFps,
            bufferedPlayoutRebufferExtraFrames = config.bufferedPlayoutRebufferExtraFrames,
            bufferedPlayoutRebufferPollRatio = config.bufferedPlayoutRebufferPollRatio,
            bufferedPlayoutAdaptiveFloorRatio = config.bufferedPlayoutAdaptiveFloorRatio,
            bufferedPlayoutAdaptiveCeilRatio = config.bufferedPlayoutAdaptiveCeilRatio,
            bufferedPlayoutStartupDelayRatio = config.bufferedPlayoutStartupDelayRatio,
            bufferedPlayoutMaxWaitRatio = config.bufferedPlayoutMaxWaitRatio,
            bufferedPlayoutCatchUpMaxRatio = config.bufferedPlayoutCatchUpMaxRatio,
            bufferedPlayoutHardResyncFrames = config.bufferedPlayoutHardResyncFrames,
            bufferedPlayoutWaitMinMs = config.bufferedPlayoutWaitMinMs,
            bufferedPlayoutWaitMaxMs = config.bufferedPlayoutWaitMaxMs,
            frameIntervalEstimateAlpha = config.frameIntervalEstimateAlpha,
            frameIntervalEstimateMinMs = config.frameIntervalEstimateMinMs,
            frameIntervalEstimateMaxMs = config.frameIntervalEstimateMaxMs
        )
    )
    private val bufferedDirectFallbackRunnable = Runnable { maybeFallbackBufferedToDirect() }
    private val drainBufferedVideoFramesRunnable = Runnable { drainBufferedVideoFrames() }
    private val remoteFrameTimestampObserver = RtcRemoteFrameTimestampObserver()
    private val rendererLayoutController = RtcRendererLayoutController(
        mainHandler = mainHandler,
        callbacks = object : RtcRendererLayoutController.Callbacks {
            override fun onScalingTypeChanged(scalingType: org.webrtc.RendererCommon.ScalingType) {
                callbacks.onStatus("render_scale:$scalingType")
            }

            override fun onLayoutStatusTokenChanged(statusToken: String) {
                callbacks.onStatus("video_layout_mode:$statusToken")
            }
        },
        config = RtcRendererLayoutController.Config(
            fullscreenFillAspectTolerance = config.fullscreenFillAspectTolerance,
            fullscreenFillSettleMs = config.fullscreenFillSettleMs
        )
    )

    fun bindRenderer(renderView: SurfaceViewRenderer, eglBaseContext: EglBase.Context) {
        if (initializedRenderer !== renderView) {
            renderView.init(eglBaseContext, null)
            initializedRenderer = renderView
        }
        renderView.setMirror(false)
        videoRenderer = renderView
        rendererLayoutController.bindRenderer(renderView)
    }

    fun attachRemoteVideoTrack(track: VideoTrack) {
        val renderer = videoRenderer ?: return
        track.setEnabled(true)
        clearBufferedVideoFrames()
        removeRemoteTrackSinks()

        val statsSink = object : VideoSink {
            override fun onFrame(frame: VideoFrame) {
                try {
                    handleDecodedTelemetryFrame(
                        frame = frame,
                        decodeRealtimeMs = SystemClock.elapsedRealtime(),
                        decodedAtMs = System.currentTimeMillis()
                    )
                } catch (t: Throwable) {
                    val now = SystemClock.elapsedRealtime()
                    if (now - lastStatsSinkErrorLogRealtimeMs >= config.statsSinkErrorLogIntervalMs) {
                        lastStatsSinkErrorLogRealtimeMs = now
                        callbacks.onStatus("video_stats_sink_error:${t.javaClass.simpleName}")
                    }
                }
            }
        }

        if (config.enableDecodeTelemetrySink) {
            telemetryVideoSink = statsSink
            track.addSink(statsSink)
        } else {
            telemetryVideoSink = null
        }

        when {
            effectiveVideoBufferController.decodeOnlyVideoModeEnabled() -> {
                mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
                remoteVideoSink = null
                callbacks.onStatus("video_sink_mode:decode_only")
            }

            effectiveVideoBufferController.effectiveVideoBufferFrames() <= 0 -> {
                mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
                remoteVideoSink = null
                track.addSink(renderer)
                callbacks.onStatus("video_sink_mode:direct")
            }

            else -> {
                val bufferedSink = object : VideoSink {
                    override fun onFrame(frame: VideoFrame) {
                        enqueueBufferedVideoFrame(frame)
                    }
                }
                remoteVideoSink = bufferedSink
                track.addSink(bufferedSink)
                callbacks.onStatus(
                    "video_sink_mode:buffered(${effectiveVideoBufferController.effectiveVideoBufferFrames()})"
                )
                scheduleBufferedDirectFallbackIfNeeded()
            }
        }

        remoteVideoTrack = track
        callbacks.onStatus("video_track_attached")
    }

    fun setFullscreenRenderProfile(enabled: Boolean) {
        rendererLayoutController.setFullscreenRenderProfile(enabled)
    }

    fun setVideoBufferFrames(bufferFrames: Int) {
        val transition = effectiveVideoBufferController.setRequestedVideoBufferFrames(bufferFrames)
        applyEffectiveVideoBufferTransition(transition)
    }

    fun setTargetPlayoutFps(targetFps: Int) {
        if (bufferedPlayoutScheduler.setTargetPlayoutFps(targetFps)) {
            callbacks.onStatus(
                "video_target_fps:${targetFps.coerceIn(config.minTargetPlayoutFps, config.maxTargetPlayoutFps)}"
            )
        }
    }

    fun setDecodeOnlyVideoMode(enabled: Boolean) {
        val transition = effectiveVideoBufferController.setDecodeOnlyVideoMode(enabled)
        applyEffectiveVideoBufferTransition(transition)
        callbacks.onStatus("video_decode_only_mode:${if (enabled) 1 else 0}")
    }

    fun onAdaptiveBufferEvidence(evidence: RtcAdaptiveBufferEvidence) {
        val transition = effectiveVideoBufferController.onAdaptiveBufferEvidence(evidence)
        applyEffectiveVideoBufferTransition(transition)
    }

    fun armRenderTimestampProbe() {
        remoteFrameTimestampObserver.armProbe()
    }

    fun close() {
        clearBufferedVideoFrames()
        removeRemoteTrackSinks()
        remoteVideoTrack = null
        telemetryVideoSink = null
        remoteVideoSink = null
        remoteFrameTimestampObserver.reset()
        rendererLayoutController.clearRenderer()
        effectiveVideoBufferController.closeSessionState()
        lastStatsSinkErrorLogRealtimeMs = 0L

        // Session teardown preserves the initialized activity-owned renderer for later reuse.
        videoRenderer = null
    }

    private fun removeRemoteTrackSinks() {
        remoteVideoTrack?.let { track ->
            telemetryVideoSink?.let(track::removeSink)
            remoteVideoSink?.let(track::removeSink)
            videoRenderer?.let(track::removeSink)
        }
    }

    private fun enqueueBufferedVideoFrame(frame: VideoFrame) {
        val enqueueResult = bufferedPlayoutScheduler.enqueue(
            frame = frame,
            effectiveBufferFrames = effectiveVideoBufferController.effectiveVideoBufferFrames()
        )
        if (enqueueResult.startedBufferedEnqueue) {
            callbacks.onStatus("video_buffered_enqueue_started")
        }
        if (enqueueResult.shouldScheduleDrain) {
            mainHandler.post(drainBufferedVideoFramesRunnable)
        }
    }

    private fun handleDecodedTelemetryFrame(
        frame: VideoFrame,
        decodeRealtimeMs: Long,
        decodedAtMs: Long
    ) {
        callbacks.onFrameDecodedSample(
            decodedRealtimeMs = decodeRealtimeMs,
            mode = currentDecodeModeLabel(),
            queueDepth = bufferedPlayoutScheduler.queueDepth()
        )
        rendererLayoutController.onFrameDimensionsChanged(frame.rotatedWidth, frame.rotatedHeight)
        notifyDecodedFrameProbe(
            immediateRender = effectiveVideoBufferController.effectiveVideoBufferFrames() <= 0,
            decodedAtMs = decodedAtMs
        )
    }

    private fun notifyDecodedFrameProbe(
        immediateRender: Boolean,
        decodedAtMs: Long
    ) {
        dispatchRemoteFrameTimestampEvents(
            remoteFrameTimestampObserver.onDecodedFrame(
                wallClockMs = decodedAtMs,
                immediateRender = immediateRender
            )
        )
    }

    private fun dispatchRemoteFrameTimestampEvents(events: RtcRemoteFrameTimestampEvents) {
        events.decodedAtMs?.let(callbacks::onRemoteFrameDecoded)
        events.renderedAtMs?.let(callbacks::onRemoteFrameRendered)
    }

    private fun notifyBufferedFrameRendered(renderedAtMs: Long) {
        callbacks.onRemoteFrameRendered(
            remoteFrameTimestampObserver.onBufferedFrameRendered(renderedAtMs)
        )
    }

    private fun drainBufferedVideoFrames() {
        when (
            val result = bufferedPlayoutScheduler.drain(
                effectiveBufferFrames = effectiveVideoBufferController.effectiveVideoBufferFrames()
            ) { frame, firstBufferedRender ->
                videoRenderer?.onFrame(frame)
                if (firstBufferedRender) {
                    mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
                    callbacks.onStatus("video_buffered_render_started")
                }
                notifyBufferedFrameRendered(System.currentTimeMillis())
            }
        ) {
            RtcBufferedPlayoutDrainResult.Idle -> Unit
            is RtcBufferedPlayoutDrainResult.Wait -> {
                mainHandler.postDelayed(drainBufferedVideoFramesRunnable, result.waitMs)
            }
            is RtcBufferedPlayoutDrainResult.Rendered -> {
                if (result.shouldContinueDraining) {
                    mainHandler.post(drainBufferedVideoFramesRunnable)
                }
            }
        }
    }

    private fun currentDecodeModeLabel(): String {
        return when (effectiveVideoBufferController.sinkMode()) {
            RtcVideoPlayoutSinkMode.DIRECT -> "direct"
            RtcVideoPlayoutSinkMode.BUFFERED ->
                "buffered(${effectiveVideoBufferController.effectiveVideoBufferFrames()})"
            RtcVideoPlayoutSinkMode.DECODE_ONLY -> "decode_only"
            RtcVideoPlayoutSinkMode.FALLBACK_DIRECT -> "fallback_direct"
        }
    }

    private fun applyEffectiveVideoBufferTransition(
        transition: RtcEffectiveVideoBufferTransition
    ) {
        if (transition !is RtcEffectiveVideoBufferTransition.EffectiveChanged) {
            return
        }

        callbacks.onEffectiveVideoBufferFramesChanged(transition.current.effectiveBufferFrames)
        callbacks.onStatus("video_buffer_frames:${transition.current.effectiveBufferFrames}")

        if (transition.needsRebind) {
            clearBufferedVideoFrames()
            if (transition.current.effectiveBufferFrames > 0) {
                scheduleBufferedDirectFallbackIfNeeded()
            } else {
                mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
            }

            if (remoteVideoTrack != null) {
                rebindRemoteVideoTrackSinks()
            }
            return
        }

        bufferedPlayoutScheduler.onEffectiveBufferFramesAdjusted(transition.current.effectiveBufferFrames)
        scheduleBufferedDirectFallbackIfNeeded()
    }

    private fun scheduleBufferedDirectFallbackIfNeeded() {
        if (!config.enableBufferedDirectFallback) {
            return
        }

        if (effectiveVideoBufferController.effectiveVideoBufferFrames() <= 0 ||
            effectiveVideoBufferController.decodeOnlyVideoModeEnabled()
        ) {
            mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
            return
        }

        if (bufferedPlayoutScheduler.snapshot().bufferedRenderedFrameCount > 0L) {
            return
        }

        mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
        mainHandler.postDelayed(bufferedDirectFallbackRunnable, config.bufferedDirectFallbackTimeoutMs)
    }

    private fun clearBufferedVideoFrames() {
        mainHandler.removeCallbacks(drainBufferedVideoFramesRunnable)
        mainHandler.removeCallbacks(bufferedDirectFallbackRunnable)
        bufferedPlayoutScheduler.clear()
    }

    private fun maybeFallbackBufferedToDirect() {
        if (!config.enableBufferedDirectFallback) {
            return
        }

        val track = remoteVideoTrack ?: return
        val renderer = videoRenderer ?: return
        if (effectiveVideoBufferController.decodeOnlyVideoModeEnabled() ||
            effectiveVideoBufferController.effectiveVideoBufferFrames() <= 0
        ) {
            return
        }

        if (bufferedPlayoutScheduler.snapshot().bufferedRenderedFrameCount > 0L) {
            return
        }

        val currentSink = remoteVideoSink ?: return
        val snapshot = bufferedPlayoutScheduler.snapshot()
        track.removeSink(currentSink)
        remoteVideoSink = null
        clearBufferedVideoFrames()
        track.addSink(renderer)
        val transition = effectiveVideoBufferController.noteFallbackDirect(SystemClock.elapsedRealtime())
        if (transition is RtcEffectiveVideoBufferTransition.EffectiveChanged) {
            callbacks.onEffectiveVideoBufferFramesChanged(transition.current.effectiveBufferFrames)
            callbacks.onStatus("video_buffer_frames:${transition.current.effectiveBufferFrames}")
        }
        callbacks.onStatus(
            "video_sink_mode:fallback_direct,buffered_enqueued=${snapshot.bufferedEnqueuedFrameCount}," +
                "buffered_rendered=${snapshot.bufferedRenderedFrameCount},queue_depth=${snapshot.queueDepth}"
        )
    }

    private fun rebindRemoteVideoTrackSinks() {
        remoteVideoTrack?.let(::attachRemoteVideoTrack)
    }
}
