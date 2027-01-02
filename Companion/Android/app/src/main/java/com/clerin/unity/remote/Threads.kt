package com.clerin.unity.remote

/**
 * Waits until the thread has ended, also when the waiting one is interrupted. [RemoteClient] interrupts its threads to end
 * a sleep, and that can arrive while they wait for another one here. Nobody would catch the exception, and the app would end.
 */
fun Thread.joinFully() {
    while (isAlive) {
        try {
            join()
        } catch (_: InterruptedException) {
        }
    }
}
