package com.clerin.unity.remote

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.SystemClock

/** Sends only the sensors the game has enabled, in the units and directions Unity uses. */
class SensorSender(context: Context, private val send: (Message) -> Unit) : SensorEventListener {
    private val manager = context.getSystemService(SensorManager::class.java)
    private val quaternion = FloatArray(4)
    private var active = 0

    fun request(mask: Int) {
        if (mask == active) return
        manager.unregisterListener(this)
        active = mask
        TYPES.forEachIndexed { index, type ->
            if (mask and (1 shl index) == 0) return@forEachIndexed
            manager.getDefaultSensor(type)?.let { manager.registerListener(this, it, PERIOD_US) }
        }
    }

    override fun onSensorChanged(event: SensorEvent) {
        val index = TYPES.indexOf(event.sensor.type)
        // Sensor times also count the time the phone slept, unlike the clock everything else uses.
        val slept = SystemClock.elapsedRealtimeNanos() - System.nanoTime()
        val message = Message(Protocol.SENSOR).u8(index).i64((event.timestamp - slept) / 1000)
        val v = event.values
        when (event.sensor.type) {
            Sensor.TYPE_ROTATION_VECTOR -> {
                SensorManager.getQuaternionFromVector(quaternion, v)
                message.f32(quaternion[1]).f32(quaternion[2]).f32(quaternion[3]).f32(quaternion[0])
            }
            Sensor.TYPE_GYROSCOPE -> message.f32(v[0]).f32(v[1]).f32(v[2]).f32(0f)
            Sensor.TYPE_MAGNETIC_FIELD -> message.f32(v[0]).f32(v[1]).f32(v[2]).f32(0f)
            Sensor.TYPE_LIGHT, Sensor.TYPE_PROXIMITY -> message.f32(v[0]).f32(0f).f32(0f).f32(0f)
            // Unity measures acceleration in g, pointing the other way.
            else -> message.f32(-v[0] / G).f32(-v[1] / G).f32(-v[2] / G).f32(0f)
        }
        send(message)
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) = Unit

    companion object {
        private const val PERIOD_US = 10_000
        private const val G = SensorManager.STANDARD_GRAVITY

        /** In the order of RemoteSensor in the package. */
        private val TYPES = intArrayOf(
            Sensor.TYPE_ACCELEROMETER,
            Sensor.TYPE_GYROSCOPE,
            Sensor.TYPE_GRAVITY,
            Sensor.TYPE_LINEAR_ACCELERATION,
            Sensor.TYPE_ROTATION_VECTOR,
            Sensor.TYPE_MAGNETIC_FIELD,
            Sensor.TYPE_LIGHT,
            Sensor.TYPE_PROXIMITY,
        )
    }
}
