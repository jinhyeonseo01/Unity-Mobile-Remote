package com.clerin.unity.remote

import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.view.Surface

/** Sends where the top of the screen points. */
class CompassSender(private val manager: SensorManager, private val send: (Message) -> Unit) : SensorEventListener {
    private val rotationVector = manager.getDefaultSensor(Sensor.TYPE_ROTATION_VECTOR)
    private val magneticField = manager.getDefaultSensor(Sensor.TYPE_MAGNETIC_FIELD)
    private val field = FloatArray(3)
    private val matrix = FloatArray(9)
    private val turned = FloatArray(9)
    private val angles = FloatArray(3)
    private var fieldAccuracy = SensorManager.SENSOR_STATUS_UNRELIABLE
    private var periodUs = 0

    /** One of Surface.ROTATION_... */
    var screenRotation = Surface.ROTATION_0

    /** How far true north is from magnetic north here, in degrees. 0 until the location is known, as in a game on the phone. */
    var declination = 0f

    val isAvailable get() = rotationVector != null && magneticField != null

    /** Stops for 0. */
    fun run(periodUs: Int) {
        if (periodUs == this.periodUs) return
        this.periodUs = periodUs
        manager.unregisterListener(this)
        if (periodUs == 0) return
        magneticField?.let { manager.registerListener(this, it, periodUs) }
        rotationVector?.let { manager.registerListener(this, it, periodUs) }
    }

    override fun onSensorChanged(event: SensorEvent) {
        if (event.sensor.type == Sensor.TYPE_MAGNETIC_FIELD) {
            event.values.copyInto(field, endIndex = 3)
            fieldAccuracy = event.accuracy
            return
        }
        SensorManager.getRotationMatrixFromVector(matrix, event.values)
        val (x, y) = when (screenRotation) {
            Surface.ROTATION_90 -> SensorManager.AXIS_Y to SensorManager.AXIS_MINUS_X
            Surface.ROTATION_180 -> SensorManager.AXIS_MINUS_X to SensorManager.AXIS_MINUS_Y
            Surface.ROTATION_270 -> SensorManager.AXIS_MINUS_Y to SensorManager.AXIS_X
            else -> SensorManager.AXIS_X to SensorManager.AXIS_Y
        }
        SensorManager.remapCoordinateSystem(matrix, x, y, turned)
        SensorManager.getOrientation(turned, angles)
        val heading = turn(Math.toDegrees(angles[0].toDouble()).toFloat())
        send(AppMessages.compass(event.timeUs, heading, turn(heading + declination), accuracy(event.values), field))
    }

    /** In degrees; negative when the heading is not to be trusted. */
    private fun accuracy(rotation: FloatArray) = when {
        fieldAccuracy == SensorManager.SENSOR_STATUS_UNRELIABLE -> -1f
        rotation.size > 4 && rotation[4] >= 0 -> Math.toDegrees(rotation[4].toDouble()).toFloat()
        else -> UNKNOWN_ACCURACY
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) = Unit

    companion object {
        /** For a phone that only says that its compass works. */
        private const val UNKNOWN_ACCURACY = 15f

        fun turn(degrees: Float) = (degrees % 360 + 360) % 360
    }
}
