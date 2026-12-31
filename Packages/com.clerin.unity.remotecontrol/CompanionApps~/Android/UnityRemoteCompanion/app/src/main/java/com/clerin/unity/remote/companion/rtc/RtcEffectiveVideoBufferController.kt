package com.clerin.unity.remote.companion.rtc

internal enum class RtcVideoPlayoutSinkMode {
    DIRECT,
    BUFFERED,
    DECODE_ONLY,
    FALLBACK_DIRECT
}

internal data class RtcEffectiveVideoBufferSnapshot(
    val requestedBufferFrames: Int,
    val effectiveBufferFrames: Int,
    val decodeOnlyEnabled: Boolean,
    val sinkMode: RtcVideoPlayoutSinkMode
)

internal sealed class RtcEffectiveVideoBufferTransition {
    object NoChange : RtcEffectiveVideoBufferTransition()

    data class EffectiveChanged(
        val previous: RtcEffectiveVideoBufferSnapshot,
        val current: RtcEffectiveVideoBufferSnapshot
    ) : RtcEffectiveVideoBufferTransition() {
        val crossedZero: Boolean =
            (previous.effectiveBufferFrames <= 0 && current.effectiveBufferFrames > 0) ||
                (previous.effectiveBufferFrames > 0 && current.effectiveBufferFrames <= 0)

        val needsRebind: Boolean = crossedZero
    }
}

internal class RtcEffectiveVideoBufferController(
    private val adaptiveBufferPolicy: RtcAdaptiveBufferPolicy = RtcAdaptiveBufferPolicy(),
    private val config: Config = Config()
) {
    internal data class Config(
        val minVideoBufferFrames: Int = 0,
        val maxVideoBufferFrames: Int = 8
    )

    private var requestedVideoBufferFrames = 0
    private var effectiveVideoBufferFrames = 0
    private var decodeOnlyVideoModeEnabled = false
    private var effectiveBufferFramesBeforeDecodeOnly = 0
    private var fallbackDirectActive = false

    fun requestedVideoBufferFrames(): Int = requestedVideoBufferFrames

    fun effectiveVideoBufferFrames(): Int = effectiveVideoBufferFrames

    fun decodeOnlyVideoModeEnabled(): Boolean = decodeOnlyVideoModeEnabled

    fun sinkMode(): RtcVideoPlayoutSinkMode = resolveSinkMode()

    fun setRequestedVideoBufferFrames(bufferFrames: Int): RtcEffectiveVideoBufferTransition {
        val normalized = normalizeBufferFrames(bufferFrames)
        if (requestedVideoBufferFrames == normalized) {
            return RtcEffectiveVideoBufferTransition.NoChange
        }

        val previous = snapshot()
        requestedVideoBufferFrames = normalized
        if (effectiveVideoBufferFrames > normalized) {
            effectiveVideoBufferFrames = normalized
            fallbackDirectActive = false
            return changed(previous)
        }

        return RtcEffectiveVideoBufferTransition.NoChange
    }

    fun setDecodeOnlyVideoMode(enabled: Boolean): RtcEffectiveVideoBufferTransition {
        if (decodeOnlyVideoModeEnabled == enabled) {
            return RtcEffectiveVideoBufferTransition.NoChange
        }

        val previous = snapshot()
        decodeOnlyVideoModeEnabled = enabled
        fallbackDirectActive = false
        if (enabled) {
            effectiveBufferFramesBeforeDecodeOnly = effectiveVideoBufferFrames
            if (effectiveVideoBufferFrames <= 0) {
                return RtcEffectiveVideoBufferTransition.NoChange
            }

            effectiveVideoBufferFrames = 0
            return changed(previous)
        }

        val resumeBufferFrames = effectiveBufferFramesBeforeDecodeOnly
            .coerceIn(0, requestedVideoBufferFrames)
        if (effectiveVideoBufferFrames == resumeBufferFrames) {
            return RtcEffectiveVideoBufferTransition.NoChange
        }

        effectiveVideoBufferFrames = resumeBufferFrames
        return changed(previous)
    }

    fun onAdaptiveBufferEvidence(evidence: RtcAdaptiveBufferEvidence): RtcEffectiveVideoBufferTransition {
        if (decodeOnlyVideoModeEnabled || requestedVideoBufferFrames <= 0) {
            return RtcEffectiveVideoBufferTransition.NoChange
        }

        val nextEffectiveBufferFrames = adaptiveBufferPolicy.evaluate(
            requestedBufferCeilingFrames = requestedVideoBufferFrames,
            effectiveBufferFrames = effectiveVideoBufferFrames,
            sinkMode = resolveAdaptiveBufferSinkMode(),
            evidence = evidence
        )
        if (nextEffectiveBufferFrames == effectiveVideoBufferFrames) {
            return RtcEffectiveVideoBufferTransition.NoChange
        }

        val previous = snapshot()
        effectiveVideoBufferFrames = nextEffectiveBufferFrames
        fallbackDirectActive = false
        return changed(previous)
    }

    fun noteFallbackDirect(nowRealtimeMs: Long): RtcEffectiveVideoBufferTransition {
        val previous = snapshot()
        adaptiveBufferPolicy.noteFallbackDirect(nowRealtimeMs)
        effectiveBufferFramesBeforeDecodeOnly = 0
        fallbackDirectActive = true
        if (effectiveVideoBufferFrames <= 0) {
            return RtcEffectiveVideoBufferTransition.NoChange
        }

        effectiveVideoBufferFrames = 0
        return changed(previous)
    }

    fun closeSessionState() {
        requestedVideoBufferFrames = 0
        effectiveVideoBufferFrames = 0
        effectiveBufferFramesBeforeDecodeOnly = 0
        fallbackDirectActive = false
        adaptiveBufferPolicy.reset()
    }

    private fun normalizeBufferFrames(bufferFrames: Int): Int {
        return bufferFrames.coerceIn(config.minVideoBufferFrames, config.maxVideoBufferFrames)
    }

    private fun resolveAdaptiveBufferSinkMode(): RtcAdaptiveBufferSinkMode {
        return when (resolveSinkMode()) {
            RtcVideoPlayoutSinkMode.DIRECT -> RtcAdaptiveBufferSinkMode.DIRECT
            RtcVideoPlayoutSinkMode.BUFFERED -> RtcAdaptiveBufferSinkMode.BUFFERED
            RtcVideoPlayoutSinkMode.DECODE_ONLY -> RtcAdaptiveBufferSinkMode.DECODE_ONLY
            RtcVideoPlayoutSinkMode.FALLBACK_DIRECT -> RtcAdaptiveBufferSinkMode.FALLBACK_DIRECT
        }
    }

    private fun resolveSinkMode(): RtcVideoPlayoutSinkMode {
        return when {
            decodeOnlyVideoModeEnabled -> RtcVideoPlayoutSinkMode.DECODE_ONLY
            fallbackDirectActive && effectiveVideoBufferFrames <= 0 -> RtcVideoPlayoutSinkMode.FALLBACK_DIRECT
            effectiveVideoBufferFrames <= 0 -> RtcVideoPlayoutSinkMode.DIRECT
            else -> RtcVideoPlayoutSinkMode.BUFFERED
        }
    }

    private fun snapshot(): RtcEffectiveVideoBufferSnapshot {
        return RtcEffectiveVideoBufferSnapshot(
            requestedBufferFrames = requestedVideoBufferFrames,
            effectiveBufferFrames = effectiveVideoBufferFrames,
            decodeOnlyEnabled = decodeOnlyVideoModeEnabled,
            sinkMode = resolveSinkMode()
        )
    }

    private fun changed(
        previous: RtcEffectiveVideoBufferSnapshot
    ): RtcEffectiveVideoBufferTransition.EffectiveChanged {
        return RtcEffectiveVideoBufferTransition.EffectiveChanged(
            previous = previous,
            current = snapshot()
        )
    }
}
