package com.clerin.unity.remote

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.random.Random

class SoundBufferTest {
    /** A computer that sends a tone in blocks and a phone that plays it, on one simulated clock in seconds. */
    private class Simulation(val inRate: Int = 48000, val outRate: Int = 48000, val block: Int = 1024, val drift: Double = 0.0) {
        val buffer = SoundBuffer(outRate)
        val random = Random(1)
        var jitter = 0.0
        /** While set, blocks are held back and arrive together afterwards. */
        var blocked = false
        /** While set, the game does not make any sound. */
        var standing = false
        /** Only what was played during the last [run]. */
        val played = ArrayList<Short>()
        var delayMs = 0.0
        private val held = ArrayList<Pair<Double, ByteBuffer>>()
        private var sent = 0L
        private var nextBlock = 0.0
        private var now = 0.0
        private val out = ShortArray(OUT * 2)

        private fun makeBlock(): ByteBuffer {
            val data = ByteBuffer.allocate(block * 4).order(ByteOrder.LITTLE_ENDIAN)
            repeat(block) {
                val value = (10000 * sin(2 * PI * TONE * sent++ / inRate)).roundToInt().toShort()
                data.putShort(value).putShort(value)
            }
            data.flip()
            return data
        }

        fun run(seconds: Double) {
            played.clear()
            val end = now + seconds
            while (now < end) {
                while (nextBlock <= now) {
                    if (!standing) held += maxOf(nextBlock + random.nextDouble() * jitter, held.lastOrNull()?.first ?: 0.0) to makeBlock()
                    nextBlock += block / (inRate * (1 + drift))
                }
                if (!blocked) {
                    held.filter { it.first <= now }.forEach { buffer.write((it.first * 1e6).toLong(), inRate, it.second) }
                    held.removeAll { it.first <= now }
                }
                val mixedUs = buffer.read(out, OUT)
                for (i in 0 until OUT) played += out[i * 2]
                now += OUT / outRate.toDouble()
                if (mixedUs != 0L) delayMs = (now - mixedUs / 1e6) * 1000
            }
        }
    }

    @Test
    fun steadySoundHasNoGapAndLittleDelay() {
        val s = Simulation()
        s.run(20.0)
        assertEquals(0, s.buffer.gaps)
        assertTrue("${s.delayMs} ms", s.delayMs in 10.0..20.0)
    }

    @Test
    fun differentClocksNeitherDelayNorInterrupt() {
        for (drift in listOf(-0.0005, 0.0005)) {
            val s = Simulation(drift = drift)
            s.run(5.0)
            val before = s.delayMs
            repeat(10) { s.run(60.0) }
            assertEquals("drift $drift", 0, s.buffer.gaps)
            assertEquals("drift $drift", before, s.delayMs, 8.0)
        }
    }

    @Test
    fun toneStaysCleanAtAnotherSampleRate() {
        val s = Simulation(inRate = 44100)
        s.run(3.0)
        s.run(2.0)
        assertEquals(0, s.buffer.gaps)
        // A click would be a step that the tone itself never makes.
        val steepest = 10000 * 2 * PI * TONE / 48000
        for (i in 1 until s.played.size) assertTrue(abs(s.played[i] - s.played[i - 1]) < steepest * 1.05 + 2)
        assertEquals(10000.0, s.played.maxOf { it.toInt() }.toDouble(), 30.0)
    }

    @Test
    fun unsteadyArrivalRaisesTheReserveOnlyAsNeeded() {
        val s = Simulation()
        s.run(5.0)
        s.jitter = 0.03
        s.run(60.0)
        val settled = s.buffer.gaps
        assertTrue("$settled gaps", settled in 1..8)
        s.run(60.0)
        assertTrue("${s.buffer.gaps} gaps", s.buffer.gaps <= settled + 1)
        assertTrue("${s.buffer.reserveMs} ms", s.buffer.reserveMs <= 40)
    }

    @Test
    fun hitchDoesNotLeaveADelayBehind() {
        val s = Simulation()
        s.run(5.0)
        val before = s.delayMs
        s.blocked = true
        s.run(0.4)
        s.blocked = false
        s.run(3.0)
        assertEquals(before, s.delayMs, 12.0)
    }

    @Test
    fun interruptionDoesNotClick() {
        val s = Simulation()
        s.run(3.0)
        s.blocked = true
        val all = ArrayList<Short>()
        s.run(0.1)
        all += s.played
        s.blocked = false
        s.run(3.0)
        all += s.played
        assertEquals(1, s.buffer.gaps)
        // A click would be a step; the tone itself changes by less than 600 from one sample to the next.
        for (i in 1 until all.size) assertTrue(abs(all[i] - all[i - 1]) < 800)
    }

    @Test
    fun gameThatStandsStillIsSilentAndCountsNoGap() {
        val s = Simulation()
        s.run(3.0)
        s.standing = true
        s.run(1.0)
        s.run(1.0)
        assertTrue(s.played.all { it.toInt() == 0 })
        s.standing = false
        s.run(1.0)
        assertEquals(0, s.buffer.gaps)
        assertEquals(SoundBuffer.FIRST_RESERVE_MS, s.buffer.reserveMs)
        assertTrue(s.played.any { it > 9000 })
    }

    private companion object {
        const val OUT = 192
        const val TONE = 440
    }
}
