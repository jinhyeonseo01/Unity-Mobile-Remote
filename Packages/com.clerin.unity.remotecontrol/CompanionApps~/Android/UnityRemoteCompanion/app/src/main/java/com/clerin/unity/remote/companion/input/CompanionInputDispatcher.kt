package com.clerin.unity.remote.companion.input

import com.clerin.unity.remote.companion.protocol.GamepadFramePayload
import com.clerin.unity.remote.companion.protocol.InputBinaryEncoder
import com.clerin.unity.remote.companion.protocol.KeyFramePayload
import com.clerin.unity.remote.companion.protocol.PointerFramePayload
import com.clerin.unity.remote.companion.protocol.SensorFramePayload
import com.clerin.unity.remote.companion.protocol.TouchPointPayload

/**
 * Responsibility: own input sequence counters and binary payload encoding.
 * Inputs: normalized per-device input payload DTOs.
 * Outputs: encoded binary frames for WebRTC data channel transport.
 * Threading: main thread usage from activity input callbacks.
 * Failure handling: stateless encoding helpers, reset is idempotent.
 */
class CompanionInputDispatcher {
    private var touchSeq: UInt = 0u
    private var sensorSeq: UInt = 0u
    private var keySeq: UInt = 0u
    private var pointerSeq: UInt = 0u
    private var gamepadSeq: UInt = 0u

    fun reset() {
        touchSeq = 0u
        sensorSeq = 0u
        keySeq = 0u
        pointerSeq = 0u
        gamepadSeq = 0u
    }

    fun encodeTouchBatch(touches: List<TouchPointPayload>, timestampMs: ULong): ByteArray {
        touchSeq += 1u
        return InputBinaryEncoder.encodeTouchBatch(
            sequence = touchSeq,
            timestampMs = timestampMs,
            touches = touches
        )
    }

    fun encodeTouchBatchFromSamples(touches: List<TouchSample>, timestampMs: ULong): ByteArray {
        touchSeq += 1u
        return InputBinaryEncoder.encodeTouchBatchFromSamples(
            sequence = touchSeq,
            timestampMs = timestampMs,
            touches = touches
        )
    }

    fun encodeSensorFrame(frame: SensorFramePayload, timestampMs: ULong): ByteArray {
        sensorSeq += 1u
        return InputBinaryEncoder.encodeSensorFrame(
            sequence = sensorSeq,
            timestampMs = timestampMs,
            frame = frame
        )
    }

    fun encodeKeyFrame(frame: KeyFramePayload, timestampMs: ULong): ByteArray {
        keySeq += 1u
        return InputBinaryEncoder.encodeKeyFrame(
            sequence = keySeq,
            timestampMs = timestampMs,
            frame = frame
        )
    }

    fun encodePointerFrame(frame: PointerFramePayload, timestampMs: ULong): ByteArray {
        pointerSeq += 1u
        return InputBinaryEncoder.encodePointerFrame(
            sequence = pointerSeq,
            timestampMs = timestampMs,
            frame = frame
        )
    }

    fun encodeGamepadFrame(frame: GamepadFramePayload, timestampMs: ULong): ByteArray {
        gamepadSeq += 1u
        return InputBinaryEncoder.encodeGamepadFrame(
            sequence = gamepadSeq,
            timestampMs = timestampMs,
            frame = frame
        )
    }
}
