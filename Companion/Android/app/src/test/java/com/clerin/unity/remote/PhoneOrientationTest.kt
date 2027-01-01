package com.clerin.unity.remote

import org.junit.Assert.assertEquals
import org.junit.Test
import kotlin.math.cos
import kotlin.math.sin

class PhoneOrientationTest {
    private val g = 9.81f
    private fun radians(degrees: Int) = Math.toRadians(degrees.toDouble()).toFloat()

    /** Turned clockwise by [degrees]: at 90 the left side is at the top. */
    private fun turned(degrees: Int, current: Int) =
        PhoneOrientation.from(-g * sin(radians(degrees)), g * cos(radians(degrees)), 0f, current)

    /** Lifted at its top edge by [degrees] from lying on its back. */
    private fun lifted(degrees: Int, current: Int) =
        PhoneOrientation.from(0f, g * sin(radians(degrees)), g * cos(radians(degrees)), current)

    @Test
    fun everyDirection() {
        for (current in PhoneOrientation.UNKNOWN..PhoneOrientation.FACE_DOWN) {
            assertEquals(PhoneOrientation.PORTRAIT, turned(0, current))
            assertEquals(PhoneOrientation.LANDSCAPE_RIGHT, turned(90, current))
            assertEquals(PhoneOrientation.UPSIDE_DOWN, turned(180, current))
            assertEquals(PhoneOrientation.LANDSCAPE_LEFT, turned(270, current))
            assertEquals(PhoneOrientation.FACE_UP, lifted(0, current))
            assertEquals(PhoneOrientation.FACE_DOWN, lifted(180, current))
        }
    }

    @Test
    fun flatEndsWhereAndroidSaysSo() {
        assertEquals(PhoneOrientation.FACE_UP, lifted(26, PhoneOrientation.PORTRAIT))
        assertEquals(PhoneOrientation.PORTRAIT, lifted(27, PhoneOrientation.FACE_UP))
        assertEquals(PhoneOrientation.PORTRAIT, lifted(153, PhoneOrientation.FACE_DOWN))
        assertEquals(PhoneOrientation.FACE_DOWN, lifted(154, PhoneOrientation.PORTRAIT))
    }

    @Test
    fun doesNotFlickerOnTheDiagonal() {
        assertEquals(PhoneOrientation.PORTRAIT, turned(49, PhoneOrientation.PORTRAIT))
        assertEquals(PhoneOrientation.LANDSCAPE_RIGHT, turned(51, PhoneOrientation.PORTRAIT))
        assertEquals(PhoneOrientation.LANDSCAPE_RIGHT, turned(41, PhoneOrientation.LANDSCAPE_RIGHT))
        assertEquals(PhoneOrientation.PORTRAIT, turned(311, PhoneOrientation.PORTRAIT))
        assertEquals(PhoneOrientation.LANDSCAPE_LEFT, turned(309, PhoneOrientation.PORTRAIT))
    }
}
