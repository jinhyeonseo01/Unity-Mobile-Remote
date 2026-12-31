package com.clerin.unity.remote.companion.sensor

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import com.clerin.unity.remote.companion.protocol.SensorFramePayload
import kotlin.math.roundToInt

class SensorCapture(
    context: Context,
    private val onSensorFrame: (SensorFramePayload) -> Unit
) : SensorEventListener {
    private companion object {
        private const val FastSensorDelay = SensorManager.SENSOR_DELAY_GAME
        private const val DefaultSensorDelay = SensorManager.SENSOR_DELAY_NORMAL
    }

    private val manager = context.getSystemService(Context.SENSOR_SERVICE) as SensorManager
    private var accel = FloatArray(3)
    private var gyro = FloatArray(3)
    private var attitude = FloatArray(4)
    private val quaternionBuffer = FloatArray(4)
    private var gravity = FloatArray(3)
    private var linearAccel = FloatArray(3)
    private var magneticField = FloatArray(3)
    private var light = 0f
    private var pressure = 0f
    private var proximity = 0f
    private var humidity = 0f
    private var ambientTemperature = 0f
    private var stepCount = 0
    private var hingeAngle = 0f
    private var hasAccel = false
    private var hasGyro = false
    private var hasAttitude = false
    private var hasGravity = false
    private var hasLinearAccel = false
    private var hasMagneticField = false
    private var hasLight = false
    private var hasPressure = false
    private var hasProximity = false
    private var hasHumidity = false
    private var hasAmbientTemperature = false
    private var hasStepCount = false
    private var hasHingeAngle = false
    private var lastEmitNs: Long = 0

    fun start() {
        registerSensor(Sensor.TYPE_ACCELEROMETER, FastSensorDelay)
        registerSensor(Sensor.TYPE_GYROSCOPE, FastSensorDelay)
        registerSensor(Sensor.TYPE_ROTATION_VECTOR, FastSensorDelay)
        registerSensor(Sensor.TYPE_GRAVITY, FastSensorDelay)
        registerSensor(Sensor.TYPE_LINEAR_ACCELERATION, FastSensorDelay)
        registerSensor(Sensor.TYPE_MAGNETIC_FIELD, FastSensorDelay)

        registerSensor(Sensor.TYPE_LIGHT, DefaultSensorDelay)
        registerSensor(Sensor.TYPE_PRESSURE, DefaultSensorDelay)
        registerSensor(Sensor.TYPE_PROXIMITY, DefaultSensorDelay)
        registerSensor(Sensor.TYPE_RELATIVE_HUMIDITY, DefaultSensorDelay)
        registerSensor(Sensor.TYPE_AMBIENT_TEMPERATURE, DefaultSensorDelay)
        registerSensor(Sensor.TYPE_STEP_COUNTER, DefaultSensorDelay)
        registerSensor(Sensor.TYPE_HINGE_ANGLE, DefaultSensorDelay)
    }

    fun stop() {
        manager.unregisterListener(this)
        hasAccel = false
        hasGyro = false
        hasAttitude = false
        hasGravity = false
        hasLinearAccel = false
        hasMagneticField = false
        hasLight = false
        hasPressure = false
        hasProximity = false
        hasHumidity = false
        hasAmbientTemperature = false
        hasStepCount = false
        hasHingeAngle = false
    }

    override fun onSensorChanged(event: SensorEvent) {
        when (event.sensor.type) {
            Sensor.TYPE_ACCELEROMETER -> {
                copyVector3(event.values, accel)
                hasAccel = true
            }
            Sensor.TYPE_GYROSCOPE -> {
                copyVector3(event.values, gyro)
                hasGyro = true
            }
            Sensor.TYPE_ROTATION_VECTOR -> {
                SensorManager.getQuaternionFromVector(quaternionBuffer, event.values)
                attitude[0] = quaternionBuffer[1]
                attitude[1] = quaternionBuffer[2]
                attitude[2] = quaternionBuffer[3]
                attitude[3] = quaternionBuffer[0]
                hasAttitude = true
            }
            Sensor.TYPE_GRAVITY -> {
                copyVector3(event.values, gravity)
                hasGravity = true
            }
            Sensor.TYPE_LINEAR_ACCELERATION -> {
                copyVector3(event.values, linearAccel)
                hasLinearAccel = true
            }
            Sensor.TYPE_MAGNETIC_FIELD -> {
                copyVector3(event.values, magneticField)
                hasMagneticField = true
            }
            Sensor.TYPE_LIGHT -> {
                light = event.values.firstOrNull() ?: 0f
                hasLight = true
            }
            Sensor.TYPE_PRESSURE -> {
                pressure = event.values.firstOrNull() ?: 0f
                hasPressure = true
            }
            Sensor.TYPE_PROXIMITY -> {
                proximity = event.values.firstOrNull() ?: 0f
                hasProximity = true
            }
            Sensor.TYPE_RELATIVE_HUMIDITY -> {
                humidity = event.values.firstOrNull() ?: 0f
                hasHumidity = true
            }
            Sensor.TYPE_AMBIENT_TEMPERATURE -> {
                ambientTemperature = event.values.firstOrNull() ?: 0f
                hasAmbientTemperature = true
            }
            Sensor.TYPE_STEP_COUNTER -> {
                stepCount = (event.values.firstOrNull() ?: 0f).coerceAtLeast(0f).roundToInt()
                hasStepCount = true
            }
            Sensor.TYPE_HINGE_ANGLE -> {
                hingeAngle = event.values.firstOrNull() ?: 0f
                hasHingeAngle = true
            }
        }

        val now = event.timestamp
        // Keep sensor latency low while avoiding unbounded flood on slower devices.
        val minDeltaNs = 16_000_000L // ~60Hz
        if (lastEmitNs != 0L && now - lastEmitNs < minDeltaNs) {
            return
        }
        lastEmitNs = now

        onSensorFrame(
            SensorFramePayload(
                hasAccel = hasAccel,
                hasGyro = hasGyro,
                hasAttitude = hasAttitude,
                hasGravity = hasGravity,
                hasLinearAccel = hasLinearAccel,
                hasMagneticField = hasMagneticField,
                hasLight = hasLight,
                hasPressure = hasPressure,
                hasProximity = hasProximity,
                hasHumidity = hasHumidity,
                hasAmbientTemperature = hasAmbientTemperature,
                hasStepCount = hasStepCount,
                hasHingeAngle = hasHingeAngle,
                accelX = accel[0],
                accelY = accel[1],
                accelZ = accel[2],
                gyroX = gyro[0],
                gyroY = gyro[1],
                gyroZ = gyro[2],
                attX = attitude[0],
                attY = attitude[1],
                attZ = attitude[2],
                attW = attitude[3],
                gravityX = gravity[0],
                gravityY = gravity[1],
                gravityZ = gravity[2],
                linearAccelX = linearAccel[0],
                linearAccelY = linearAccel[1],
                linearAccelZ = linearAccel[2],
                magneticFieldX = magneticField[0],
                magneticFieldY = magneticField[1],
                magneticFieldZ = magneticField[2],
                light = light,
                pressure = pressure,
                proximity = proximity,
                humidity = humidity,
                ambientTemperature = ambientTemperature,
                stepCount = stepCount,
                hingeAngle = hingeAngle
            )
        )
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) = Unit

    private fun registerSensor(sensorType: Int, delay: Int) {
        manager.getDefaultSensor(sensorType)?.let { sensor ->
            manager.registerListener(this, sensor, delay)
        }
    }

    private fun copyVector3(source: FloatArray, target: FloatArray) {
        target[0] = source.getOrElse(0) { 0f }
        target[1] = source.getOrElse(1) { 0f }
        target[2] = source.getOrElse(2) { 0f }
    }
}
