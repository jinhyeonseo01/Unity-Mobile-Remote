package com.clerin.unity.remote

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class BackPressesTest {
    private val presses = BackPresses()

    @Test
    fun threeQuickPressesClose() {
        assertFalse(presses.press(1000))
        assertFalse(presses.isLastWarning(1000))
        assertFalse(presses.press(1300))
        assertTrue(presses.isLastWarning(1300))
        assertTrue(presses.press(1600))
    }

    @Test
    fun slowPressesAllBelongToTheGame() {
        for (i in 1..10) assertFalse(presses.press(i * 600L))
    }

    @Test
    fun lastPressCountsWhileTheWarningShows() {
        presses.press(1000)
        presses.press(1400)
        assertTrue(presses.press(2900))
    }

    @Test
    fun countingStartsOverAfterTheWarning() {
        presses.press(1000)
        presses.press(1400)
        assertFalse(presses.isLastWarning(2901))
        assertFalse(presses.press(2901))
        assertFalse(presses.press(3100))
        assertTrue(presses.press(3300))
    }
}
