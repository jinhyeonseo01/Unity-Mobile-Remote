package com.clerin.unity.remote

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.random.Random

class FramePacerTest {
    private val period = 8_333_333L

    /** Runs a 60 fps stream on a 120 Hz display. Returns each picture's (display time, delay after decoding). */
    private fun run(frames: Int, jitterNs: (Int) -> Long, phaseNs: Long = 3_000_000, frameNs: Long = 16_666_667): List<Pair<Long, Long>> {
        val pacer = FramePacer()
        return (0 until frames).map { i ->
            val capture = 1_000_000_000L + i * frameNs
            val now = capture + phaseNs + jitterNs(i)
            val vsync = now / period * period
            pacer.onVsync(vsync + 2 * period, vsync + period, period)
            val shown = pacer.schedule(capture / 1000, now)
            shown to shown - now
        }
    }

    private fun gaps(shown: List<Pair<Long, Long>>) = shown.zipWithNext { a, b -> (b.first - a.first + period / 2) / period }

    @Test
    fun jitterDoesNotReachTheDisplay() {
        val random = Random(1)
        for (phase in 0L until period step 700_000) {
            val shown = run(600, { random.nextLong(0, 5_000_000) }, phase)
            val uneven = gaps(shown).drop(60).count { it != 2L }
            assertTrue("phase $phase: $uneven uneven", uneven <= 8)
            assertTrue(shown.all { it.second <= 4 * period })
        }
    }

    @Test
    fun oneLateFrameDoesNotAddDelayForever() {
        val shown = run(400, { if (it == 50) 12_000_000 else 0 })
        assertEquals(shown[40].second.toDouble(), shown[390].second.toDouble(), 1e6)
    }

    @Test
    fun aPauseStartsANewRhythm() {
        val shown = run(20, { if (it >= 10) 500_000_000 else 0 })
        assertTrue(shown.all { it.second <= 3 * period })
    }

    @Test
    fun targetIsNeverBeforeTheDeadlineAllows() {
        val random = Random(2)
        assertTrue(run(500, { random.nextLong(0, 30_000_000) }).all { it.second > period })
    }
}
