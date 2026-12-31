package com.clerin.unity.remote.companion.rtc

internal enum class RtcAdaptiveBufferSinkMode {
    DIRECT,
    BUFFERED,
    FALLBACK_DIRECT,
    DECODE_ONLY
}

internal data class RtcAdaptiveBufferEvidence(
    val nowRealtimeMs: Long,
    val queueDepth: Int,
    val jitterSpike: Boolean,
    val freezeCountDelta: Long,
    val jitterBufferAvgDeltaMs: Long
)

internal class RtcAdaptiveBufferPolicy(
    private val config: Config = Config()
) {
    internal data class Config(
        val promotionStepCooldownMs: Long = 750L,
        val demotionStableWindowMs: Long = 1500L,
        val crossZeroDwellMs: Long = 2000L,
        val fallbackDirectCooldownMs: Long = 2000L,
        val degradedJitterBufferAvgDeltaThresholdMs: Long = 8L,
        val stableJitterBufferAvgDeltaThresholdMs: Long = 4L
    )

    private var lastStepRealtimeMs = Long.MIN_VALUE
    private var stableSinceRealtimeMs = Long.MIN_VALUE
    private var lastCrossZeroTransitionRealtimeMs = Long.MIN_VALUE
    private var fallbackDirectCooldownUntilRealtimeMs = Long.MIN_VALUE

    fun reset() {
        lastStepRealtimeMs = Long.MIN_VALUE
        stableSinceRealtimeMs = Long.MIN_VALUE
        lastCrossZeroTransitionRealtimeMs = Long.MIN_VALUE
        fallbackDirectCooldownUntilRealtimeMs = Long.MIN_VALUE
    }

    fun noteFallbackDirect(nowRealtimeMs: Long) {
        fallbackDirectCooldownUntilRealtimeMs = nowRealtimeMs + config.fallbackDirectCooldownMs
        stableSinceRealtimeMs = Long.MIN_VALUE
    }

    fun evaluate(
        requestedBufferCeilingFrames: Int,
        effectiveBufferFrames: Int,
        sinkMode: RtcAdaptiveBufferSinkMode,
        evidence: RtcAdaptiveBufferEvidence
    ): Int {
        if (sinkMode == RtcAdaptiveBufferSinkMode.DECODE_ONLY || requestedBufferCeilingFrames <= 0) {
            stableSinceRealtimeMs = Long.MIN_VALUE
            return 0
        }

        val currentEffective = effectiveBufferFrames.coerceIn(0, requestedBufferCeilingFrames)
        val degraded = isDegraded(
            sinkMode = sinkMode,
            effectiveBufferFrames = currentEffective,
            evidence = evidence
        )
        val stable = !degraded && isStable(evidence)

        if (degraded) {
            stableSinceRealtimeMs = Long.MIN_VALUE
            if (currentEffective >= requestedBufferCeilingFrames ||
                evidence.nowRealtimeMs - lastStepRealtimeMs < config.promotionStepCooldownMs
            ) {
                return currentEffective
            }

            val proposed = currentEffective + 1
            if (!canApplyCrossZeroTransition(currentEffective, proposed, evidence.nowRealtimeMs)) {
                return currentEffective
            }

            lastStepRealtimeMs = evidence.nowRealtimeMs
            return applyCrossZeroTracking(currentEffective, proposed, evidence.nowRealtimeMs)
        }

        if (!stable) {
            stableSinceRealtimeMs = Long.MIN_VALUE
            return currentEffective
        }

        if (stableSinceRealtimeMs == Long.MIN_VALUE) {
            stableSinceRealtimeMs = evidence.nowRealtimeMs
            return currentEffective
        }

        if (evidence.nowRealtimeMs - stableSinceRealtimeMs < config.demotionStableWindowMs ||
            evidence.nowRealtimeMs - lastStepRealtimeMs < config.promotionStepCooldownMs ||
            currentEffective <= 0
        ) {
            return currentEffective
        }

        val proposed = currentEffective - 1
        if (!canApplyCrossZeroTransition(currentEffective, proposed, evidence.nowRealtimeMs)) {
            return currentEffective
        }

        lastStepRealtimeMs = evidence.nowRealtimeMs
        return applyCrossZeroTracking(currentEffective, proposed, evidence.nowRealtimeMs)
    }

    private fun isDegraded(
        sinkMode: RtcAdaptiveBufferSinkMode,
        effectiveBufferFrames: Int,
        evidence: RtcAdaptiveBufferEvidence
    ): Boolean {
        if (evidence.jitterSpike) {
            return true
        }

        if (evidence.freezeCountDelta > 0L) {
            return true
        }

        if (evidence.jitterBufferAvgDeltaMs >= config.degradedJitterBufferAvgDeltaThresholdMs) {
            return true
        }

        if (sinkMode == RtcAdaptiveBufferSinkMode.BUFFERED &&
            evidence.queueDepth > effectiveBufferFrames + 1
        ) {
            return true
        }

        return false
    }

    private fun isStable(evidence: RtcAdaptiveBufferEvidence): Boolean {
        val jitterBufferStable =
            evidence.jitterBufferAvgDeltaMs < 0L ||
                evidence.jitterBufferAvgDeltaMs <= config.stableJitterBufferAvgDeltaThresholdMs
        return evidence.queueDepth == 0 && jitterBufferStable
    }

    private fun canApplyCrossZeroTransition(
        currentEffective: Int,
        proposedEffective: Int,
        nowRealtimeMs: Long
    ): Boolean {
        val crossesZero =
            (currentEffective == 0 && proposedEffective > 0) ||
                (currentEffective > 0 && proposedEffective == 0)
        if (!crossesZero) {
            return true
        }

        if (currentEffective == 0 && proposedEffective > 0 &&
            nowRealtimeMs < fallbackDirectCooldownUntilRealtimeMs
        ) {
            return false
        }

        return lastCrossZeroTransitionRealtimeMs == Long.MIN_VALUE ||
            nowRealtimeMs - lastCrossZeroTransitionRealtimeMs >= config.crossZeroDwellMs
    }

    private fun applyCrossZeroTracking(
        currentEffective: Int,
        proposedEffective: Int,
        nowRealtimeMs: Long
    ): Int {
        val crossesZero =
            (currentEffective == 0 && proposedEffective > 0) ||
                (currentEffective > 0 && proposedEffective == 0)
        if (crossesZero) {
            lastCrossZeroTransitionRealtimeMs = nowRealtimeMs
        }
        return proposedEffective
    }
}
