package com.clerin.unity.remote.companion.rtc

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class RtcEffectiveVideoBufferControllerTests {
    @Test
    fun setRequestedVideoBufferFrames_updatesRequestedCeilingWithoutImmediateEffectivePromotion() {
        val controller = RtcEffectiveVideoBufferController()

        val result = controller.setRequestedVideoBufferFrames(2)

        assertTrue(result === RtcEffectiveVideoBufferTransition.NoChange)
        assertEquals(2, controller.requestedVideoBufferFrames())
        assertEquals(0, controller.effectiveVideoBufferFrames())
    }

    @Test
    fun setRequestedVideoBufferFrames_clampsEffectiveImmediatelyWhenRequestedCeilingDrops() {
        val controller = RtcEffectiveVideoBufferController()

        controller.setRequestedVideoBufferFrames(2)
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_750L))

        val result = controller.setRequestedVideoBufferFrames(1)

        val changed = result as RtcEffectiveVideoBufferTransition.EffectiveChanged
        assertEquals(2, changed.previous.effectiveBufferFrames)
        assertEquals(1, changed.current.effectiveBufferFrames)
        assertTrue(!changed.crossedZero)
    }

    @Test
    fun setDecodeOnlyVideoMode_forcesZeroAndRestoresPreviousEffectiveBuffer() {
        val controller = RtcEffectiveVideoBufferController()

        controller.setRequestedVideoBufferFrames(2)
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_750L))

        val forcedZero = controller.setDecodeOnlyVideoMode(true)
        val restored = controller.setDecodeOnlyVideoMode(false)

        assertEquals(0, (forcedZero as RtcEffectiveVideoBufferTransition.EffectiveChanged).current.effectiveBufferFrames)
        assertEquals(2, (restored as RtcEffectiveVideoBufferTransition.EffectiveChanged).current.effectiveBufferFrames)
        assertEquals(RtcVideoPlayoutSinkMode.BUFFERED, controller.sinkMode())
    }

    @Test
    fun onAdaptiveBufferEvidence_promotesWithinCooldownAndCeiling() {
        val controller = RtcEffectiveVideoBufferController()
        controller.setRequestedVideoBufferFrames(2)

        val first = controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))
        val blocked = controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_500L))
        val second = controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_750L))

        assertEquals(1, (first as RtcEffectiveVideoBufferTransition.EffectiveChanged).current.effectiveBufferFrames)
        assertTrue(blocked === RtcEffectiveVideoBufferTransition.NoChange)
        assertEquals(2, (second as RtcEffectiveVideoBufferTransition.EffectiveChanged).current.effectiveBufferFrames)
    }

    @Test
    fun noteFallbackDirect_holdsPromotionUntilCooldownExpires() {
        val controller = RtcEffectiveVideoBufferController()
        controller.setRequestedVideoBufferFrames(2)
        controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 1_000L))

        val fallback = controller.noteFallbackDirect(2_000L)
        val blocked = controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 3_999L))
        val allowed = controller.onAdaptiveBufferEvidence(degradedEvidence(nowRealtimeMs = 4_000L))

        assertEquals(0, (fallback as RtcEffectiveVideoBufferTransition.EffectiveChanged).current.effectiveBufferFrames)
        assertTrue(blocked === RtcEffectiveVideoBufferTransition.NoChange)
        assertEquals(1, (allowed as RtcEffectiveVideoBufferTransition.EffectiveChanged).current.effectiveBufferFrames)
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
}
