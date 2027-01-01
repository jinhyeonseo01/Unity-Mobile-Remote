package com.clerin.unity.remote

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.SystemClock

/** Sends only the sensors the game has enabled, in the units and directions Unity uses. Location is LocationSender's. */
class SensorSender(context: Context, private val send: (Message) -> Unit) : SensorEventListener {
    private val manager = context.getSystemService(SensorManager::class.java)
    private val orientation = OrientationSender(manager, send)
    private val quaternion = FloatArray(4)
    private var active = SensorRequest.NONE

    val compass = CompassSender(manager, send)

    /** A bit for each sensor this phone has. */
    val available: Int by lazy {
        var mask = 0
        TYPES.forEachIndexed { number, type -> if (manager.getDefaultSensor(type) != null) mask = mask or (1 shl number) }
        if (orientation.isAvailable) mask = mask or (1 shl Protocol.SENSOR_ORIENTATION)
        if (compass.isAvailable) mask = mask or (1 shl Protocol.SENSOR_COMPASS)
        mask
    }

    fun request(request: SensorRequest) {
        if (request == active) return
        active = request
        manager.unregisterListener(this)
        TYPES.forEachIndexed { number, type ->
            if (request.has(number)) manager.getDefaultSensor(type)?.let { manager.registerListener(this, it, request.periodUs(number)) }
        }
        orientation.run(if (request.has(Protocol.SENSOR_ORIENTATION)) request.periodUs(Protocol.SENSOR_ORIENTATION) else 0)
        compass.run(if (request.has(Protocol.SENSOR_COMPASS)) request.periodUs(Protocol.SENSOR_COMPASS) else 0)
    }

    override fun onSensorChanged(event: SensorEvent) {
        val number = TYPES.indexOf(event.sensor.type)
        val timeUs = event.timeUs
        val v = event.values
        send(when (event.sensor.type) {
            Sensor.TYPE_ROTATION_VECTOR -> {
                SensorManager.getQuaternionFromVector(quaternion, v)
                AppMessages.sensor(number, timeUs, quaternion[1], quaternion[2], quaternion[3], quaternion[0])
            }
            Sensor.TYPE_GYROSCOPE, Sensor.TYPE_MAGNETIC_FIELD -> AppMessages.sensor(number, timeUs, v[0], v[1], v[2])
            Sensor.TYPE_LIGHT, Sensor.TYPE_PROXIMITY, Sensor.TYPE_PRESSURE, Sensor.TYPE_HINGE_ANGLE -> AppMessages.sensor(number, timeUs, v[0])
            // Unity measures acceleration in g, pointing the other way.
            else -> AppMessages.sensor(number, timeUs, -v[0] / G, -v[1] / G, -v[2] / G)
        })
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) = Unit

    private companion object {
        const val G = SensorManager.STANDARD_GRAVITY

        /** In the order of RemoteSensor in the package. */
        val TYPES = intArrayOf(
            Sensor.TYPE_ACCELEROMETER,
            Sensor.TYPE_GYROSCOPE,
            Sensor.TYPE_GRAVITY,
            Sensor.TYPE_LINEAR_ACCELERATION,
            Sensor.TYPE_ROTATION_VECTOR,
            Sensor.TYPE_MAGNETIC_FIELD,
            Sensor.TYPE_LIGHT,
            Sensor.TYPE_PROXIMITY,
            Sensor.TYPE_PRESSURE,
            Sensor.TYPE_HINGE_ANGLE,
        )
    }
}

/** Sensor times also count the time the phone slept, unlike the clock everything else uses. */
val SensorEvent.timeUs get() = (timestamp - (SystemClock.elapsedRealtimeNanos() - System.nanoTime())) / 1000
