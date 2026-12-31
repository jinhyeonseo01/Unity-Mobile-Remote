package com.clerin.unity.remote.companion.rtc

internal data class RtcRemoteFrameTimestampEvents(
    val decodedAtMs: Long? = null,
    val renderedAtMs: Long? = null
)

internal class RtcRemoteFrameTimestampObserver {
    @Volatile private var probeArmed = false

    fun armProbe() {
        probeArmed = true
    }

    fun reset() {
        probeArmed = false
    }

    fun onDecodedFrame(
        wallClockMs: Long,
        immediateRender: Boolean
    ): RtcRemoteFrameTimestampEvents {
        if (!probeArmed) {
            return RtcRemoteFrameTimestampEvents()
        }

        probeArmed = false
        return if (immediateRender) {
            RtcRemoteFrameTimestampEvents(
                decodedAtMs = wallClockMs,
                renderedAtMs = wallClockMs
            )
        } else {
            RtcRemoteFrameTimestampEvents(decodedAtMs = wallClockMs)
        }
    }

    fun onBufferedFrameRendered(wallClockMs: Long): Long = wallClockMs
}
