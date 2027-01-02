package com.clerin.unity.remote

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
                Thread.currentThread().interrupt()
                worker.joinFully()
                ended = !worker.isAlive
            } catch (e: Throwable) {
                error = e
            }
        }
        // Like the end of a connection: the interrupt is there before the thread starts to wait, and comes again later.
        waiting.start()
        try {
            awaitJoin(waiting)
            waiting.interrupt()
            awaitJoin(waiting)
        } finally {
            mayEnd.countDown()
            waiting.join(5000)
        }
        assertNull(error)
        assertTrue(ended)
    }

    private fun awaitJoin(thread: Thread) {
        val deadline = System.nanoTime() + 5_000_000_000L
        while (thread.isAlive && System.nanoTime() < deadline) {
            if (thread.state == Thread.State.WAITING && !thread.isInterrupted) return
            Thread.sleep(1)
        }
        throw AssertionError("Expected the interrupted thread to resume waiting")
    }
}
