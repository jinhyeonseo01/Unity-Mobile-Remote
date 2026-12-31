package com.clerin.unity.remote.companion.protocol

import com.clerin.unity.remote.companion.input.TouchSample
import java.nio.ByteBuffer
import java.nio.ByteOrder

data class TouchPointPayload(
    val touchId: Int,
    val phase: Int,
    val xNorm: Float,
    val yNorm: Float,
    val pressure: Float,
    val radiusXNorm: Float = 0f,
    val radiusYNorm: Float = 0f,
    val flags: Int = 0
)

data class SensorFramePayload(
    val hasAccel: Boolean,
    val hasGyro: Boolean,
    val hasAttitude: Boolean,
    val hasGravity: Boolean = false,
    val hasLinearAccel: Boolean = false,
    val hasMagneticField: Boolean = false,
    val hasLight: Boolean = false,
    val hasPressure: Boolean = false,
    val hasProximity: Boolean = false,
    val hasHumidity: Boolean = false,
    val hasAmbientTemperature: Boolean = false,
    val hasStepCount: Boolean = false,
    val hasHingeAngle: Boolean = false,
    val accelX: Float,
    val accelY: Float,
    val accelZ: Float,
    val gyroX: Float,
    val gyroY: Float,
    val gyroZ: Float,
    val attX: Float,
    val attY: Float,
    val attZ: Float,
    val attW: Float,
    val gravityX: Float = 0f,
    val gravityY: Float = 0f,
    val gravityZ: Float = 0f,
    val linearAccelX: Float = 0f,
    val linearAccelY: Float = 0f,
    val linearAccelZ: Float = 0f,
    val magneticFieldX: Float = 0f,
    val magneticFieldY: Float = 0f,
    val magneticFieldZ: Float = 0f,
    val light: Float = 0f,
    val pressure: Float = 0f,
    val proximity: Float = 0f,
    val humidity: Float = 0f,
    val ambientTemperature: Float = 0f,
    val stepCount: Int = 0,
    val hingeAngle: Float = 0f
)

data class KeyFramePayload(
    val keyCode: Int,
    val action: Int,
    val metaState: Int,
    val repeatCount: Int,
    val unicodeChar: Int,
    val isGamepad: Boolean
)

data class PointerFramePayload(
    val action: Int,
    val source: Int,
    val buttons: Int,
    val xNorm: Float,
    val yNorm: Float,
    val scrollX: Float,
    val scrollY: Float
)

data class GamepadFramePayload(
    val buttons: Int,
    val leftStickX: Float,
    val leftStickY: Float,
    val rightStickX: Float,
    val rightStickY: Float,
    val leftTrigger: Float,
    val rightTrigger: Float
)

object InputBinaryEncoder {
    const val CURRENT_VERSION: Byte = 2
    private const val MSG_TOUCH: Byte = 1
    private const val MSG_SENSOR: Byte = 2
    private const val MSG_KEY: Byte = 3
    private const val MSG_POINTER: Byte = 4
    private const val MSG_GAMEPAD: Byte = 5
    private const val HEADER_SIZE = 14

    private const val SENSOR_ACCEL = 1
    private const val SENSOR_GYRO = 1 shl 1
    private const val SENSOR_ATTITUDE = 1 shl 2
    private const val SENSOR_GRAVITY = 1 shl 3
    private const val SENSOR_LINEAR_ACCEL = 1 shl 4
    private const val SENSOR_MAGNETIC_FIELD = 1 shl 5
    private const val SENSOR_LIGHT = 1 shl 6
    private const val SENSOR_PRESSURE = 1 shl 7
    private const val SENSOR_PROXIMITY = 1 shl 8
    private const val SENSOR_HUMIDITY = 1 shl 9
    private const val SENSOR_AMBIENT_TEMPERATURE = 1 shl 10
    private const val SENSOR_STEP_COUNT = 1 shl 11
    private const val SENSOR_HINGE_ANGLE = 1 shl 12
    private const val KEY_FLAG_GAMEPAD_SOURCE = 1 shl 0
    private const val TOUCH_FLAG_MASK = 0x07
    private const val TOUCH_POINT_PAYLOAD_SIZE = 28

    fun encodeTouchBatch(sequence: UInt, timestampMs: ULong, touches: List<TouchPointPayload>): ByteArray {
        val payloadSize = 2 + touches.size * TOUCH_POINT_PAYLOAD_SIZE
        val buffer = ByteBuffer.allocate(HEADER_SIZE + payloadSize).order(ByteOrder.LITTLE_ENDIAN)

        writeHeader(buffer, MSG_TOUCH, sequence, timestampMs)
        buffer.putShort(touches.size.toShort())
        touches.forEach { touch ->
            writeTouchSamplePayload(
                buffer = buffer,
                touchId = touch.touchId,
                phase = touch.phase,
                xNorm = touch.xNorm,
                yNorm = touch.yNorm,
                pressure = touch.pressure,
                radiusXNorm = touch.radiusXNorm,
                radiusYNorm = touch.radiusYNorm,
                flags = touch.flags
            )
        }
        return buffer.array()
    }

    fun encodeTouchBatchFromSamples(sequence: UInt, timestampMs: ULong, touches: List<TouchSample>): ByteArray {
        val payloadSize = 2 + touches.size * TOUCH_POINT_PAYLOAD_SIZE
        val buffer = ByteBuffer.allocate(HEADER_SIZE + payloadSize).order(ByteOrder.LITTLE_ENDIAN)

        writeHeader(buffer, MSG_TOUCH, sequence, timestampMs)
        buffer.putShort(touches.size.toShort())
        touches.forEach { touch ->
            writeTouchSamplePayload(
                buffer = buffer,
                touchId = touch.touchId + 1,
                phase = touch.phase,
                xNorm = touch.xNorm,
                yNorm = touch.yNorm,
                pressure = touch.pressure,
                radiusXNorm = touch.radiusXNorm,
                radiusYNorm = touch.radiusYNorm,
                flags = touch.flags
            )
        }
        return buffer.array()
    }

    fun encodeSensorFrame(sequence: UInt, timestampMs: ULong, frame: SensorFramePayload): ByteArray {
        val buffer = ByteBuffer.allocate(HEADER_SIZE + 108).order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, MSG_SENSOR, sequence, timestampMs)

        var flags = 0
        if (frame.hasAccel) flags = flags or SENSOR_ACCEL
        if (frame.hasGyro) flags = flags or SENSOR_GYRO
        if (frame.hasAttitude) flags = flags or SENSOR_ATTITUDE
        if (frame.hasGravity) flags = flags or SENSOR_GRAVITY
        if (frame.hasLinearAccel) flags = flags or SENSOR_LINEAR_ACCEL
        if (frame.hasMagneticField) flags = flags or SENSOR_MAGNETIC_FIELD
        if (frame.hasLight) flags = flags or SENSOR_LIGHT
        if (frame.hasPressure) flags = flags or SENSOR_PRESSURE
        if (frame.hasProximity) flags = flags or SENSOR_PROXIMITY
        if (frame.hasHumidity) flags = flags or SENSOR_HUMIDITY
        if (frame.hasAmbientTemperature) flags = flags or SENSOR_AMBIENT_TEMPERATURE
        if (frame.hasStepCount) flags = flags or SENSOR_STEP_COUNT
        if (frame.hasHingeAngle) flags = flags or SENSOR_HINGE_ANGLE

        buffer.putInt(flags)
        buffer.putFloat(frame.accelX)
        buffer.putFloat(frame.accelY)
        buffer.putFloat(frame.accelZ)
        buffer.putFloat(frame.gyroX)
        buffer.putFloat(frame.gyroY)
        buffer.putFloat(frame.gyroZ)
        buffer.putFloat(frame.attX)
        buffer.putFloat(frame.attY)
        buffer.putFloat(frame.attZ)
        buffer.putFloat(frame.attW)
        buffer.putFloat(frame.gravityX)
        buffer.putFloat(frame.gravityY)
        buffer.putFloat(frame.gravityZ)
        buffer.putFloat(frame.linearAccelX)
        buffer.putFloat(frame.linearAccelY)
        buffer.putFloat(frame.linearAccelZ)
        buffer.putFloat(frame.magneticFieldX)
        buffer.putFloat(frame.magneticFieldY)
        buffer.putFloat(frame.magneticFieldZ)
        buffer.putFloat(frame.light)
        buffer.putFloat(frame.pressure)
        buffer.putFloat(frame.proximity)
        buffer.putFloat(frame.humidity)
        buffer.putFloat(frame.ambientTemperature)
        buffer.putInt(frame.stepCount)
        buffer.putFloat(frame.hingeAngle)
        return buffer.array()
    }

    fun encodeKeyFrame(sequence: UInt, timestampMs: ULong, frame: KeyFramePayload): ByteArray {
        val buffer = ByteBuffer.allocate(HEADER_SIZE + 16).order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, MSG_KEY, sequence, timestampMs)
        buffer.putInt(frame.keyCode)
        buffer.put(frame.action.toByte())
        var flags = 0
        if (frame.isGamepad) {
            flags = flags or KEY_FLAG_GAMEPAD_SOURCE
        }
        buffer.put((flags and TOUCH_FLAG_MASK).toByte())
        buffer.putShort(frame.repeatCount.coerceIn(Short.MIN_VALUE.toInt(), Short.MAX_VALUE.toInt()).toShort())
        buffer.putInt(frame.metaState)
        buffer.putInt(frame.unicodeChar)
        return buffer.array()
    }

    fun encodePointerFrame(sequence: UInt, timestampMs: ULong, frame: PointerFramePayload): ByteArray {
        val buffer = ByteBuffer.allocate(HEADER_SIZE + 24).order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, MSG_POINTER, sequence, timestampMs)
        buffer.put(frame.action.toByte())
        buffer.put(frame.source.toByte())
        buffer.putShort(0)
        buffer.putInt(frame.buttons)
        buffer.putFloat(frame.xNorm.coerceIn(0f, 1f))
        buffer.putFloat(frame.yNorm.coerceIn(0f, 1f))
        buffer.putFloat(frame.scrollX)
        buffer.putFloat(frame.scrollY)
        return buffer.array()
    }

    fun encodeGamepadFrame(sequence: UInt, timestampMs: ULong, frame: GamepadFramePayload): ByteArray {
        val buffer = ByteBuffer.allocate(HEADER_SIZE + 28).order(ByteOrder.LITTLE_ENDIAN)
        writeHeader(buffer, MSG_GAMEPAD, sequence, timestampMs)
        buffer.putInt(frame.buttons)
        buffer.putFloat(frame.leftStickX.coerceIn(-1f, 1f))
        buffer.putFloat(frame.leftStickY.coerceIn(-1f, 1f))
        buffer.putFloat(frame.rightStickX.coerceIn(-1f, 1f))
        buffer.putFloat(frame.rightStickY.coerceIn(-1f, 1f))
        buffer.putFloat(frame.leftTrigger.coerceIn(0f, 1f))
        buffer.putFloat(frame.rightTrigger.coerceIn(0f, 1f))
        return buffer.array()
    }

    private fun writeHeader(buffer: ByteBuffer, msgType: Byte, sequence: UInt, timestampMs: ULong) {
        buffer.put(CURRENT_VERSION)
        buffer.put(msgType)
        buffer.putInt(sequence.toInt())
        buffer.putLong(timestampMs.toLong())
    }

    private fun writeTouchSamplePayload(
        buffer: ByteBuffer,
        touchId: Int,
        phase: Int,
        xNorm: Float,
        yNorm: Float,
        pressure: Float,
        radiusXNorm: Float,
        radiusYNorm: Float,
        flags: Int
    ) {
        buffer.putInt(touchId)
        buffer.put(phase.toByte())
        buffer.put(flags.toByte())
        buffer.putShort(0)
        buffer.putFloat(xNorm.coerceIn(0f, 1f))
        buffer.putFloat(yNorm.coerceIn(0f, 1f))
        buffer.putFloat(pressure.coerceAtLeast(0f))
        buffer.putFloat(radiusXNorm.coerceAtLeast(0f))
        buffer.putFloat(radiusYNorm.coerceAtLeast(0f))
    }
}
