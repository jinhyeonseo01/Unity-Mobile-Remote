package com.clerin.unity.remote.companion.rtc

import android.os.SystemClock
import java.util.ArrayDeque
import org.webrtc.VideoFrame

internal data class RtcBufferedPlayoutSnapshot(
    val queueDepth: Int,
    val bufferedEnqueuedFrameCount: Long,
    val bufferedRenderedFrameCount: Long
)

internal data class RtcBufferedPlayoutEnqueueResult(
    val startedBufferedEnqueue: Boolean,
    val shouldScheduleDrain: Boolean
)

internal sealed class RtcBufferedPlayoutDrainResult {
    object Idle : RtcBufferedPlayoutDrainResult()

    data class Wait(
        val waitMs: Long
    ) : RtcBufferedPlayoutDrainResult()

    data class Rendered(
        val firstBufferedRender: Boolean,
        val shouldContinueDraining: Boolean
    ) : RtcBufferedPlayoutDrainResult()
}

internal class RtcBufferedPlayoutScheduler(
    private val config: Config = Config(),
    private val nowRealtimeMsProvider: () -> Long = SystemClock::elapsedRealtime
) {
    internal data class Config(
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
        val defaultEstimatedFrameIntervalMs: Double = 16.0
    )

    private sealed class PreDrainDecision {
        object Idle : PreDrainDecision()

        data class Wait(
            val waitMs: Long
        ) : PreDrainDecision()

        data class Render(
            val frame: VideoFrame,
            val firstBufferedRender: Boolean
        ) : PreDrainDecision()
    }

    private val renderQueueGate = Any()
    private val bufferedVideoFrames = ArrayDeque<VideoFrame>()

    private var isVideoDrainScheduled = false
    private var estimatedFrameIntervalMs = config.defaultEstimatedFrameIntervalMs
    private var bufferedPlayoutClockRealtimeMs = 0L
    private var bufferedPlayoutRebuffering = true
    private var bufferedEnqueuedFrameCount = 0L
    private var bufferedRenderedFrameCount = 0L
    private var lastEnqueueRealtimeMs = 0L
    private var targetPlayoutFps = config.defaultTargetPlayoutFps

    fun queueDepth(): Int = synchronized(renderQueueGate) { bufferedVideoFrames.size }

    fun snapshot(): RtcBufferedPlayoutSnapshot {
        return synchronized(renderQueueGate) {
            RtcBufferedPlayoutSnapshot(
                queueDepth = bufferedVideoFrames.size,
                bufferedEnqueuedFrameCount = bufferedEnqueuedFrameCount,
                bufferedRenderedFrameCount = bufferedRenderedFrameCount
            )
        }
    }

    fun enqueue(
        frame: VideoFrame,
        effectiveBufferFrames: Int
    ): RtcBufferedPlayoutEnqueueResult {
        frame.retain()
        val enqueueRealtimeMs = nowRealtimeMsProvider()
        return synchronized(renderQueueGate) {
            if (lastEnqueueRealtimeMs > 0L) {
                val deltaMs = (enqueueRealtimeMs - lastEnqueueRealtimeMs).coerceAtLeast(1L).toDouble()
                val clampedDeltaMs = deltaMs.coerceIn(
                    config.frameIntervalEstimateMinMs,
                    config.frameIntervalEstimateMaxMs
                )
                estimatedFrameIntervalMs =
                    (estimatedFrameIntervalMs * (1.0 - config.frameIntervalEstimateAlpha)) +
                        (clampedDeltaMs * config.frameIntervalEstimateAlpha)
            }
            lastEnqueueRealtimeMs = enqueueRealtimeMs

            if (bufferedVideoFrames.size >= config.maxBufferedVideoFrames) {
                bufferedVideoFrames.removeFirst().release()
            }
            trimBufferedFramesForResponsivenessLocked(effectiveBufferFrames)

            bufferedVideoFrames.addLast(frame)
            bufferedEnqueuedFrameCount += 1L
            val shouldScheduleDrain = !isVideoDrainScheduled
            if (shouldScheduleDrain) {
                isVideoDrainScheduled = true
            }

            RtcBufferedPlayoutEnqueueResult(
                startedBufferedEnqueue = bufferedEnqueuedFrameCount == 1L,
                shouldScheduleDrain = shouldScheduleDrain
            )
        }
    }

    fun drain(
        effectiveBufferFrames: Int,
        onRenderFrame: (frame: VideoFrame, firstBufferedRender: Boolean) -> Unit
    ): RtcBufferedPlayoutDrainResult {
        val preDrainDecision = synchronized(renderQueueGate) {
            if (bufferedVideoFrames.isEmpty()) {
                isVideoDrainScheduled = false
                resetBufferedPlayoutClockLocked()
                return@synchronized PreDrainDecision.Idle
            }

            val waitMs = resolveBufferedPlayoutWaitMsLocked(nowRealtimeMsProvider(), effectiveBufferFrames)
            if (waitMs > 0L) {
                return@synchronized PreDrainDecision.Wait(waitMs)
            }

            PreDrainDecision.Render(
                frame = bufferedVideoFrames.removeFirst(),
                firstBufferedRender = bufferedRenderedFrameCount == 0L
            )
        }

        when (preDrainDecision) {
            PreDrainDecision.Idle -> return RtcBufferedPlayoutDrainResult.Idle
            is PreDrainDecision.Wait -> return RtcBufferedPlayoutDrainResult.Wait(preDrainDecision.waitMs)
            is PreDrainDecision.Render -> {
                try {
                    onRenderFrame(preDrainDecision.frame, preDrainDecision.firstBufferedRender)
                } finally {
                    preDrainDecision.frame.release()
                }

                return synchronized(renderQueueGate) {
                    bufferedRenderedFrameCount += 1L
                    updateBufferedPlayoutClockAfterRenderLocked(
                        nowRealtimeMs = nowRealtimeMsProvider(),
                        effectiveBufferFrames = effectiveBufferFrames
                    )
                    if (bufferedVideoFrames.isEmpty()) {
                        isVideoDrainScheduled = false
                        resetBufferedPlayoutClockLocked()
                        return@synchronized RtcBufferedPlayoutDrainResult.Rendered(
                            firstBufferedRender = preDrainDecision.firstBufferedRender,
                            shouldContinueDraining = false
                        )
                    }

                    RtcBufferedPlayoutDrainResult.Rendered(
                        firstBufferedRender = preDrainDecision.firstBufferedRender,
                        shouldContinueDraining = true
                    )
                }
            }
        }
    }

    fun onEffectiveBufferFramesAdjusted(effectiveBufferFrames: Int) {
        synchronized(renderQueueGate) {
            trimBufferedFramesForResponsivenessLocked(effectiveBufferFrames)
            resetBufferedPlayoutClockLocked()
        }
    }

    fun clear() {
        synchronized(renderQueueGate) {
            isVideoDrainScheduled = false
            lastEnqueueRealtimeMs = 0L
            estimatedFrameIntervalMs = config.defaultEstimatedFrameIntervalMs
            resetBufferedPlayoutClockLocked()
            bufferedEnqueuedFrameCount = 0L
            bufferedRenderedFrameCount = 0L
            while (bufferedVideoFrames.isNotEmpty()) {
                bufferedVideoFrames.removeFirst().release()
            }
        }
    }

    fun setTargetPlayoutFps(targetFps: Int): Boolean {
        val normalized = targetFps.coerceIn(config.minTargetPlayoutFps, config.maxTargetPlayoutFps)
        return synchronized(renderQueueGate) {
            if (targetPlayoutFps == normalized) {
                return@synchronized false
            }

            targetPlayoutFps = normalized
            resetBufferedPlayoutClockLocked()
            true
        }
    }

    private fun resolveBufferedPlayoutWaitMsLocked(
        nowRealtimeMs: Long,
        effectiveBufferFrames: Int
    ): Long {
        if (effectiveBufferFrames <= 0) {
            return 0L
        }

        val intervalMs = resolveBufferedPlayoutIntervalMsLocked()
        if (bufferedPlayoutRebuffering) {
            val targetDepth = resolveBufferedRebufferTargetDepthLocked(effectiveBufferFrames)
            if (bufferedVideoFrames.size < targetDepth) {
                return resolveBufferedRebufferPollWaitMsLocked(intervalMs)
            }

            val startupDelayMs = (intervalMs * config.bufferedPlayoutStartupDelayRatio)
                .toLong()
                .coerceIn(0L, config.bufferedPlayoutWaitMaxMs)
            bufferedPlayoutClockRealtimeMs = nowRealtimeMs + startupDelayMs
            bufferedPlayoutRebuffering = false
            return 0L
        }

        if (bufferedPlayoutClockRealtimeMs <= 0L) {
            bufferedPlayoutClockRealtimeMs = nowRealtimeMs
            return 0L
        }

        val rawWaitMs = bufferedPlayoutClockRealtimeMs - nowRealtimeMs
        if (rawWaitMs <= 0L) {
            return 0L
        }

        val maxAllowedWaitMs = (intervalMs * config.bufferedPlayoutMaxWaitRatio)
            .toLong()
            .coerceIn(config.bufferedPlayoutWaitMinMs, config.bufferedPlayoutWaitMaxMs)
        return rawWaitMs.coerceAtMost(maxAllowedWaitMs)
    }

    private fun resolveBufferedPlayoutIntervalMsLocked(): Double {
        val clampedFps = targetPlayoutFps
            .coerceIn(config.minTargetPlayoutFps, config.maxTargetPlayoutFps)
            .toDouble()
        val configuredIntervalMs = (1000.0 / clampedFps)
            .coerceIn(config.frameIntervalEstimateMinMs, config.frameIntervalEstimateMaxMs)
        val measuredIntervalMs = estimatedFrameIntervalMs
            .coerceIn(config.frameIntervalEstimateMinMs, config.frameIntervalEstimateMaxMs)

        val adaptiveMin = configuredIntervalMs * config.bufferedPlayoutAdaptiveFloorRatio
        val adaptiveMax = configuredIntervalMs * config.bufferedPlayoutAdaptiveCeilRatio
        return measuredIntervalMs.coerceIn(adaptiveMin, adaptiveMax)
    }

    private fun resolveBufferedRebufferTargetDepthLocked(effectiveBufferFrames: Int): Int {
        val targetDepth = effectiveBufferFrames + config.bufferedPlayoutRebufferExtraFrames
        return targetDepth
            .coerceAtLeast(1)
            .coerceAtMost(config.maxBufferedVideoFrames)
    }

    private fun resolveBufferedRebufferPollWaitMsLocked(intervalMs: Double): Long {
        return (intervalMs * config.bufferedPlayoutRebufferPollRatio)
            .toLong()
            .coerceIn(config.bufferedPlayoutWaitMinMs, config.bufferedPlayoutWaitMaxMs)
    }

    private fun updateBufferedPlayoutClockAfterRenderLocked(
        nowRealtimeMs: Long,
        effectiveBufferFrames: Int
    ) {
        if (effectiveBufferFrames <= 0) {
            resetBufferedPlayoutClockLocked()
            return
        }

        val intervalMs = resolveBufferedPlayoutIntervalMsLocked()
        val stepMs = intervalMs.toLong().coerceAtLeast(1L)
        var nextClock = if (bufferedPlayoutClockRealtimeMs > 0L) {
            bufferedPlayoutClockRealtimeMs + stepMs
        } else {
            nowRealtimeMs + stepMs
        }

        val latenessMs = nowRealtimeMs - nextClock
        if (latenessMs > 0L) {
            val hardResyncMs =
                (intervalMs * config.bufferedPlayoutHardResyncFrames).toLong().coerceAtLeast(stepMs)
            if (latenessMs >= hardResyncMs) {
                nextClock = nowRealtimeMs
            } else {
                val maxCatchUpMs =
                    (intervalMs * config.bufferedPlayoutCatchUpMaxRatio).toLong().coerceAtLeast(1L)
                nextClock += latenessMs.coerceAtMost(maxCatchUpMs)
            }
        }

        bufferedPlayoutClockRealtimeMs = nextClock
    }

    private fun resetBufferedPlayoutClockLocked() {
        bufferedPlayoutClockRealtimeMs = 0L
        bufferedPlayoutRebuffering = true
    }

    private fun trimBufferedFramesForResponsivenessLocked(effectiveBufferFrames: Int) {
        val targetDepth = (effectiveBufferFrames + 3)
            .coerceAtLeast(config.minBufferedVideoFrames)
            .coerceAtMost(config.maxBufferedVideoFrames)
        while (bufferedVideoFrames.size >= targetDepth) {
            bufferedVideoFrames.removeFirst().release()
        }
    }
}
