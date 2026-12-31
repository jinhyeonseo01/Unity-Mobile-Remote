package com.clerin.unity.remote.companion.rtc

import org.junit.Assert.assertEquals
import org.junit.Test

class RtcAdaptiveBufferPolicyTests {
    private val defaultEvidence = RtcAdaptiveBufferEvidence(
        nowRealtimeMs = 0L,
        queueDepth = 0,
        jitterSpike = false,
        freezeCountDelta = 0L,
        jitterBufferAvgDeltaMs = -1L
    )

    @Test
    fun evaluate_keepsZeroWhenRequestedCeilingIsZero() {
        val policy = RtcAdaptiveBufferPolicy()

        val result = policy.evaluate(
            requestedBufferCeilingFrames = 0,
            effectiveBufferFrames = 0,
            sinkMode = RtcAdaptiveBufferSinkMode.DIRECT,
            evidence = degradedEvidence(nowRealtimeMs = 1_000L)
        )

        assertEquals(0, result)
    }

    @Test
    fun evaluate_promotesByOneStepWithinCooldownAndCeiling() {
        val policy = RtcAdaptiveBufferPolicy()

        val first = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = 0,
            sinkMode = RtcAdaptiveBufferSinkMode.DIRECT,
            evidence = degradedEvidence(nowRealtimeMs = 1_000L)
        )
        val withinCooldown = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = first,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = degradedEvidence(nowRealtimeMs = 1_500L)
        )
        val second = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = withinCooldown,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = degradedEvidence(nowRealtimeMs = 1_750L)
        )
        val clamped = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = second,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = degradedEvidence(nowRealtimeMs = 2_750L)
        )

        assertEquals(1, first)
        assertEquals(1, withinCooldown)
        assertEquals(2, second)
        assertEquals(2, clamped)
    }

    @Test
    fun evaluate_demotesOneStepAtATimeAfterStableWindow() {
        val policy = RtcAdaptiveBufferPolicy()

        assertEquals(
            2,
            policy.evaluate(
                requestedBufferCeilingFrames = 2,
                effectiveBufferFrames = 1,
                sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
                evidence = degradedEvidence(nowRealtimeMs = 1_000L)
            )
        )

        val firstStable = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = 2,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = stableEvidence(nowRealtimeMs = 2_000L)
        )
        val firstDemotion = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = firstStable,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = stableEvidence(nowRealtimeMs = 3_500L)
        )
        val heldByCooldown = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = firstDemotion,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = stableEvidence(nowRealtimeMs = 3_999L)
        )
        val secondDemotion = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = heldByCooldown,
            sinkMode = RtcAdaptiveBufferSinkMode.BUFFERED,
            evidence = stableEvidence(nowRealtimeMs = 4_250L)
        )

        assertEquals(2, firstStable)
        assertEquals(1, firstDemotion)
        assertEquals(1, heldByCooldown)
        assertEquals(0, secondDemotion)
    }

    @Test
    fun noteFallbackDirect_holdsPromotionUntilCooldownExpires() {
        val policy = RtcAdaptiveBufferPolicy()
        policy.noteFallbackDirect(1_000L)

        val blocked = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = 0,
            sinkMode = RtcAdaptiveBufferSinkMode.FALLBACK_DIRECT,
            evidence = degradedEvidence(nowRealtimeMs = 2_999L)
        )
        val allowed = policy.evaluate(
            requestedBufferCeilingFrames = 2,
            effectiveBufferFrames = blocked,
            sinkMode = RtcAdaptiveBufferSinkMode.FALLBACK_DIRECT,
            evidence = degradedEvidence(nowRealtimeMs = 3_000L)
        )

        assertEquals(0, blocked)
        assertEquals(1, allowed)
    }

    private fun degradedEvidence(nowRealtimeMs: Long): RtcAdaptiveBufferEvidence {
        return defaultEvidence.copy(
            nowRealtimeMs = nowRealtimeMs,
            jitterSpike = true
        )
    }

    private fun stableEvidence(nowRealtimeMs: Long): RtcAdaptiveBufferEvidence {
        return defaultEvidence.copy(nowRealtimeMs = nowRealtimeMs)
    }
}
