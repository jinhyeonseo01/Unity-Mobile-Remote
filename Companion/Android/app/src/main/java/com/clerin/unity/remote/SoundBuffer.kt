package com.clerin.unity.remote

import java.nio.ByteBuffer

/**
 * Keeps just enough sound in reserve that it does not run out, and plays it so slightly faster or slower that the
 * reserve stays the same although the clocks of the computer and the phone differ. Thread safe.
 */
class SoundBuffer(private val outputRate: Int) {
    private var rate = 0
    private var ring = ShortArray(0)
    private val capacity get() = ring.size / 2

    // Counted in frames since the start; the ring holds the newest ones.
    private var written = 0L
    private var position = 0.0
    private var blockStart = 0L
    private var blockFrames = 0
    private var blockMixedUs = 0L

    private var playing = false
    private var silentFrames = 0L
    private var ranOut = false
    private var lowest = Double.MAX_VALUE
    private var sinceCheck = 0
    private var speed = 1.0

    // Where the sound jumps, the step is added to what follows and fades out, so that it does not click.
    private var jumped = false
    private var fade = 0f
    private var lastLeft = 0f
    private var lastRight = 0f
    private var stepLeft = 0f
    private var stepRight = 0f

    /** What should be left at the emptiest moment, just before new sound arrives. Grows when that was too little. */
    @Volatile var reserveMs = FIRST_RESERVE_MS
        private set

    /** How often sound was missing for a moment. A game that stands still does not count. */
    @Volatile var gaps = 0
        private set

    /** Adds the 16 bit stereo samples that are left in [data]. [mixedUs] is the time of the first one. */
    @Synchronized
    fun write(mixedUs: Long, sampleRate: Int, data: ByteBuffer) {
        if (sampleRate !in 8000..192000) return
        if (sampleRate != rate) {
            rate = sampleRate
            ring = ShortArray(sampleRate * 2) // one second
            written = 0
            position = 0.0
            playing = false
            ranOut = false
        }
        val frames = minOf(data.remaining() / 4, capacity / 2)
        if (frames == 0) return
        blockStart = written
        blockFrames = frames
        blockMixedUs = mixedUs
        for (i in 0 until frames) {
            val at = ((written + i) % capacity).toInt() * 2
            ring[at] = data.getShort()
            ring[at + 1] = data.getShort()
        }
        written += frames
        val waiting = written - position
        if (!playing) {
            if (waiting >= enough()) resume()
        } else if (waiting > enough() + rate * MOST_EXTRA_MS / 1000) {
            skipToNewest()
        }
    }

    /** The reserve, and the block that is used up until the next one arrives. */
    private fun enough() = rate * reserveMs / 1000 + blockFrames

    private fun resume() {
        if (ranOut && silentFrames <= outputRate * LONGEST_GAP_MS / 1000) {
            gaps++
            reserveMs = minOf(reserveMs + RESERVE_STEP_MS, MAX_RESERVE_MS)
        }
        playing = true
        skipToNewest()
    }

    private fun skipToNewest() {
        position = maxOf(position, (written - enough()).toDouble())
        lowest = Double.MAX_VALUE
        sinceCheck = 0
        speed = 1.0
        jumped = true
    }

    /**
     * Fills [out] with [frames] stereo frames; where there is no sound, with silence. Returns when the frame after
     * them was mixed, on the editor's clock, or 0 for silence.
     */
    @Synchronized
    fun read(out: ShortArray, frames: Int): Long {
        val step = rate.toDouble() / outputRate
        for (i in 0 until frames) {
            // The curve needs two frames after the position.
            if (playing && position.toLong() + 2 >= written) {
                playing = false
                ranOut = true
                silentFrames = 0
                jumped = true
            }
            var left = 0f
            var right = 0f
            if (playing) {
                val frame = position.toLong()
                val t = (position - frame).toFloat()
                left = curve(frame, 0, t)
                right = curve(frame, 1, t)
                position += step * speed
            } else {
                silentFrames++
            }
            if (jumped) {
                jumped = false
                fade = 1f
                stepLeft = lastLeft - left
                stepRight = lastRight - right
            }
            if (fade > 0) {
                left += stepLeft * fade
                right += stepRight * fade
                fade -= FADE
            }
            lastLeft = left
            lastRight = right
            out[i * 2] = left.toInt().coerceIn(-32768, 32767).toShort()
            out[i * 2 + 1] = right.toInt().coerceIn(-32768, 32767).toShort()
        }
        if (!playing) return 0
        lowest = minOf(lowest, written - position)
        sinceCheck += frames
        if (sinceCheck >= outputRate) adjustSpeed()
        return blockMixedUs + ((position - blockStart) * 1_000_000 / rate).toLong()
    }

    private fun adjustSpeed() {
        val extra = lowest - rate * reserveMs / 1000
        if (extra > rate * SKIP_MS / 1000) {
            // After a hitch everything comes at once. Catching up by playing faster would take very long.
            position += extra
            jumped = true
        }
        speed = 1 + (extra / (rate * CORRECTION_S)).coerceIn(-MAX_SPEED_CHANGE, MAX_SPEED_CHANGE)
        lowest = Double.MAX_VALUE
        sinceCheck = 0
    }

    /** A smooth curve through the samples (Catmull-Rom), at [t] between [frame] and the next one. */
    private fun curve(frame: Long, channel: Int, t: Float): Float {
        val a = sample(maxOf(frame - 1, 0), channel)
        val b = sample(frame, channel)
        val c = sample(frame + 1, channel)
        val d = sample(frame + 2, channel)
        return b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)))
    }

    private fun sample(frame: Long, channel: Int) = ring[(frame % capacity).toInt() * 2 + channel].toFloat()

    companion object {
        const val FIRST_RESERVE_MS = 10
        const val RESERVE_STEP_MS = 5
        const val MAX_RESERVE_MS = 60

        /** Skipped when there was this much more than the reserve for a second. */
        private const val SKIP_MS = 8

        /** Skipped at once. */
        private const val MOST_EXTRA_MS = 100

        /** A longer silence means that the game stood still, not that the reserve was too small. */
        private const val LONGEST_GAP_MS = 250

        /** Time in which a wrong reserve is corrected, and the most that may cost: a twentieth of a semitone. */
        private const val CORRECTION_S = 3.0
        private const val MAX_SPEED_CHANGE = 0.003

        /** Per frame; 5 ms for the whole way. */
        private const val FADE = 1f / 240
    }
}
