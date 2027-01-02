package com.clerin.unity.remote

/**
 * Playback teardown must finish before the decoder or audio track can be released.
 * [RemoteClient] uses interrupts to wake sleeping workers. Consume those wakeups even during cleanup.
 */
internal fun Thread.joinFully() {
    while (isAlive) {
        try {
            join()
        } catch (_: InterruptedException) {
        }
    }
}
