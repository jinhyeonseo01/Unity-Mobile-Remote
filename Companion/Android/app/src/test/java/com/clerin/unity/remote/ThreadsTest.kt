package com.clerin.unity.remote

import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.concurrent.CountDownLatch

class ThreadsTest {
    @Test
    fun interruptedWaitGoesOnUntilTheThreadHasEnded() {
        val mayEnd = CountDownLatch(1)
        val worker = Thread { mayEnd.await() }.apply { start() }
        var ended = false
        var error: Throwable? = null
        val waiting = Thread {
            try {
                worker.joinFully()
                ended = !worker.isAlive
            } catch (e: Throwable) {
                error = e
            }
        }
        // Like the end of a connection: the interrupt is there before the thread starts to wait, and comes again later.
        waiting.start()
        waiting.interrupt()
        while (waiting.state != Thread.State.WAITING) Thread.sleep(1)
        waiting.interrupt()
        Thread.sleep(50)
        assertTrue(waiting.isAlive)
        assertFalse(ended)
        mayEnd.countDown()
        waiting.join(5000)
        assertNull(error)
        assertTrue(ended)
    }
}
