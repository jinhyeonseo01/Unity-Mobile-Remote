package com.clerin.unity.remote

import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.atan2

/** Sends how the phone is held whenever that changes: what a game on the phone would get. */
class OrientationSender(private val manager: SensorManager, private val send: (Message) -> Unit) : SensorEventListener {
    private val accelerometer = manager.getDefaultSensor(Sensor.TYPE_ACCELEROMETER)
    private var periodUs = 0
    private var lastUs = 0L
    private var current = PhoneOrientation.UNKNOWN

    val isAvailable get() = accelerometer != null

    /** Stops for 0. */
    fun run(periodUs: Int) {
        if (periodUs == this.periodUs) return
        this.periodUs = periodUs
        manager.unregisterListener(this)
        lastUs = 0
        current = PhoneOrientation.UNKNOWN
        if (periodUs > 0) accelerometer?.let { manager.registerListener(this, it, periodUs) }
    }

    override fun onSensorChanged(event: SensorEvent) {
        // Samples come faster than asked for while something else reads the accelerometer, and every shake would count.
        val now = event.timestamp / 1000
        if (now - lastUs < periodUs * 9L / 10) return
        lastUs = now
        val next = PhoneOrientation.from(event.values[0], event.values[1], event.values[2], current)
        if (next == current) return
        current = next
        send(AppMessages.sensor(Protocol.SENSOR_ORIENTATION, event.timeUs, next.toFloat()))
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) = Unit
}

/** The numbers of Unity's DeviceOrientation. */
object PhoneOrientation {
    const val UNKNOWN = 0
    const val PORTRAIT = 1
    const val UPSIDE_DOWN = 2
    const val LANDSCAPE_LEFT = 3
    const val LANDSCAPE_RIGHT = 4
    const val FACE_UP = 5
    const val FACE_DOWN = 6

    /** Every quarter turn clockwise, as Android counts them. */
    private val TURNS = intArrayOf(PORTRAIT, LANDSCAPE_RIGHT, UPSIDE_DOWN, LANDSCAPE_LEFT)

    /** How far past the diagonal a new direction begins, so that the value does not flicker there. */
    private const val MARGIN = 5

    /**
     * What counts as flat, and the angle otherwise, are the same as in Android's OrientationEventListener, which
     * Unity uses on the phone. That class does not say which side is up, so it cannot be used here.
     * The parameters are the accelerometer's values, [current] the result so far.
     */
    fun from(x: Float, y: Float, z: Float, current: Int): Int {
        if ((x * x + y * y) * 4 < z * z) return if (z > 0) FACE_UP else FACE_DOWN
        val degrees = atan2(-x, y) * 180 / PI.toFloat() // 0 upright, 90 with the left side at the top
        val turn = TURNS.indexOf(current)
        if (turn >= 0 && distance(degrees, turn * 90f) <= 45 + MARGIN) return current
        return TURNS.indices.minBy { distance(degrees, it * 90f) }.let(TURNS::get)
    }

    private fun distance(a: Float, b: Float): Float {
        val difference = abs(a - b) % 360
        return minOf(difference, 360 - difference)
    }
}
