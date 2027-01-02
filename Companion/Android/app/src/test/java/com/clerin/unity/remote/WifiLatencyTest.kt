package com.clerin.unity.remote

import org.junit.Assert.assertEquals
import org.junit.Test

class WifiLatencyTest {
    private val wireless = GameState(PlayState.PLAYING, 0, 16, "", "")
    private val usb = GameState(PlayState.PLAYING, 0, 0, "", "")
    private val events = mutableListOf<String>()
    private val latency = WifiLatency {
        events.add("acquire")
        AutoCloseable { events.add("release") }
    }

    @Test
    fun onlyActiveWirelessVideoRequestsALock() {
        latency.update(usb, true, true)
        latency.update(wireless, true, false)
        latency.update(wireless, false, true)
        latency.update(GameState(PlayState.EDITING, 0, 16, "", ""), true, true)
        latency.update(GameState(PlayState.PAUSED, 0, 16, "", ""), true, true)
        latency.update(GameState(PlayState.PLAYING, 0, 18, "", ""), true, true)
        latency.update(GameState(PlayState.PLAYING, 0, 16, "", "Encoder failed"), true, true)
        assertEquals(emptyList<String>(), events)
    }

    @Test
    fun reconfiguringDoesNotNestLocksAndEveryExitReleases() {
        repeat(2) { latency.update(wireless, true, true) }
        repeat(2) { latency.update(usb, true, true) }
        latency.update(wireless, true, true)
        latency.update(wireless, false, true)
        latency.update(wireless, true, true)
        latency.update(wireless, true, false)
        assertEquals(List(3) { listOf("acquire", "release") }.flatten(), events)
    }

    @Test
    fun newStreamWaitsForItsOwnRouteAfterDisconnect() {
        latency.update(resumed = true)
        latency.update(game = wireless)
        latency.update(streaming = true)
        latency.update(game = null, streaming = false)
        latency.update(streaming = true)
        latency.update(game = usb)
        assertEquals(listOf("acquire", "release"), events)
        latency.update(game = wireless)
        latency.update(resumed = false)
        latency.update(resumed = true)
        latency.update(streaming = false)
        assertEquals(List(3) { listOf("acquire", "release") }.flatten(), events)
    }

    @Test
    fun failedReleaseDoesNotSuppressTheNextRequest() {
        var requests = 0
        val restricted = WifiLatency {
            requests++
            AutoCloseable { throw SecurityException() }
        }
        restricted.update(wireless, true, true)
        restricted.update(game = usb)
        restricted.update(game = wireless)
        assertEquals(2, requests)
    }

    @Test
    fun permissionFailureDoesNotStopPlaybackOrPreventRetry() {
        var attempts = 0
        val restricted = WifiLatency {
            if (++attempts == 1) throw SecurityException()
            AutoCloseable { events.add("release") }
        }
        repeat(2) { restricted.update(wireless, true, true) }
        restricted.update(wireless, false, false)
        assertEquals(listOf("release"), events)
    }
}
