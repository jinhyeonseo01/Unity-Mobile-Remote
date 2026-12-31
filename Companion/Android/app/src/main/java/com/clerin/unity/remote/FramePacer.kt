package com.clerin.unity.remote

import android.os.Build
import android.os.Handler
import android.view.Choreographer

/**
 * Picks the display refresh for every picture. Showing each one as soon as possible looks uneven: small
 * differences in arrival time turn into steps of a whole refresh. Instead, pictures keep the distance they
 * had in the game, as early as they reliably can.
 */
class FramePacer {
    private var presentNs = 0L
    private var deadlineNs = 0L
    private var periodNs = 0L

    private var lastTargetNs = 0L
    private var lastCaptureUs = 0L
    private var earlyFrames = 0

    /** A refresh at [present] shows everything queued before [deadline]. */
    @Synchronized
    fun onVsync(present: Long, deadline: Long, period: Long) {
        presentNs = present
        deadlineNs = deadline
        periodNs = period
    }

    /** Time at which the refresh that should show this picture happens. */
    @Synchronized
    fun schedule(captureUs: Long, nowNs: Long): Long {
        if (periodNs <= 0) return nowNs
        val missed = Math.floorDiv(nowNs + MARGIN_NS - deadlineNs + periodNs - 1, periodNs)
        val earliest = presentNs + missed * periodNs

        // In refreshes after the earliest possible one; the display's own clock drifts, so round.
        val steps = Math.round((captureUs - lastCaptureUs) * 1000.0 / periodNs)
        val wanted = Math.round((lastTargetNs + steps * periodNs - earliest) / periodNs.toDouble())
        var slack = wanted
        if (wanted !in 0..MAX_SLACK) {
            // Late, or after a pause: this picture sets the new rhythm.
            slack = wanted.coerceIn(0, MAX_SLACK)
            earlyFrames = 0
        } else if (wanted == 0L) {
            earlyFrames = 0
        } else if (++earlyFrames >= FRAMES_TO_SPEED_UP) {
            // Every recent picture was ready a refresh early, so the extra wait is not needed.
            slack--
            earlyFrames = 0
        }
        lastCaptureUs = captureUs
        lastTargetNs = earliest + slack * periodNs
        return lastTargetNs
    }

    @Synchronized
    fun periodNs() = periodNs

    /** Follows the display's refreshes on the handler's thread until [stop]. */
    inner class Clock(private val handler: Handler, private val fallbackPeriodNs: Long) {
        @Volatile private var stopped = false

        fun start() = handler.post { next() }

        fun stop() {
            stopped = true
        }

        private fun next() {
            if (stopped) return
            val choreographer = Choreographer.getInstance()
            if (Build.VERSION.SDK_INT >= 33) {
                choreographer.postVsyncCallback { data ->
                    val lines = data.frameTimelines
                    val first = lines[0]
                    val period = if (lines.size > 1) lines[1].expectedPresentationTimeNanos - first.expectedPresentationTimeNanos else fallbackPeriodNs
                    onVsync(first.expectedPresentationTimeNanos, first.deadlineNanos, period)
                    next()
                }
            } else {
                choreographer.postFrameCallback { time ->
                    onVsync(time + 2 * fallbackPeriodNs, time + fallbackPeriodNs, fallbackPeriodNs)
                    next()
                }
            }
        }
    }

    companion object {
        private const val MARGIN_NS = 500_000L
        private const val MAX_SLACK = 1L
        private const val FRAMES_TO_SPEED_UP = 120
    }
}
