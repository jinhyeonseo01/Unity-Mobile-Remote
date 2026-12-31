package com.clerin.unity.remote.companion.input

import com.clerin.unity.remote.companion.protocol.InputBinaryEncoder
import com.clerin.unity.remote.companion.protocol.TouchPointPayload
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertFalse
import org.junit.Test

class CompanionTouchInputEncodingTests {
    @Test
    fun encodeTouchBatchFromSamples_matchesLegacySingleFingerDownPayload() {
        assertLegacyAndDirectPayloadMatch(
            samples = listOf(
                TouchSample(
                    touchId = 2,
                    phase = 0,
                    xNorm = 0.25f,
                    yNorm = 0.75f,
                    pressure = 0.5f,
                    radiusXNorm = 0.02f,
                    radiusYNorm = 0.03f,
                    flags = InputCaptureView.TOUCH_FLAG_STYLUS
                )
            )
        )
    }

    @Test
    fun encodeTouchBatchFromSamples_matchesLegacyMultiTouchMovePayload() {
        assertLegacyAndDirectPayloadMatch(
            samples = listOf(
                TouchSample(touchId = 0, phase = 1, xNorm = 0.1f, yNorm = 0.2f, pressure = 0.3f, radiusXNorm = 0.01f, radiusYNorm = 0.02f),
                TouchSample(touchId = 1, phase = 1, xNorm = 0.4f, yNorm = 0.5f, pressure = 0.6f, radiusXNorm = 0.03f, radiusYNorm = 0.04f, flags = InputCaptureView.TOUCH_FLAG_INDIRECT),
                TouchSample(touchId = 2, phase = 1, xNorm = 0.7f, yNorm = 0.8f, pressure = 0.9f, radiusXNorm = 0.05f, radiusYNorm = 0.06f, flags = InputCaptureView.TOUCH_FLAG_ERASER)
            )
        )
    }

    @Test
    fun encodeTouchBatchFromSamples_matchesLegacyPointerUpAndCancelPayload() {
        assertLegacyAndDirectPayloadMatch(
            samples = listOf(
                TouchSample(touchId = 3, phase = 3, xNorm = 0.6f, yNorm = 0.4f, pressure = 0.2f, radiusXNorm = 0.07f, radiusYNorm = 0.08f),
                TouchSample(touchId = 4, phase = 4, xNorm = 0.2f, yNorm = 0.9f, pressure = 0.1f, radiusXNorm = 0.09f, radiusYNorm = 0.1f)
            )
        )
    }

    @Test
    fun encodeTouchBatchFromSamples_matchesLegacyNormalizationParity() {
        assertLegacyAndDirectPayloadMatch(
            samples = listOf(
                TouchSample(
                    touchId = 5,
                    phase = 1,
                    xNorm = -0.25f,
                    yNorm = 1.5f,
                    pressure = -3f,
                    radiusXNorm = -0.5f,
                    radiusYNorm = -0.75f,
                    flags = InputCaptureView.TOUCH_FLAG_INDIRECT or InputCaptureView.TOUCH_FLAG_STYLUS
                )
            )
        )
    }

    @Test
    fun encodeTouchBatchFromSamples_keepsTouchSequenceIncrementing() {
        val dispatcher = CompanionInputDispatcher()
        val firstTouches = listOf(
            TouchSample(touchId = 0, phase = 0, xNorm = 0.1f, yNorm = 0.2f, pressure = 0.3f, radiusXNorm = 0.01f, radiusYNorm = 0.02f)
        )
        val secondTouches = listOf(
            TouchSample(touchId = 1, phase = 1, xNorm = 0.4f, yNorm = 0.5f, pressure = 0.6f, radiusXNorm = 0.03f, radiusYNorm = 0.04f)
        )

        val firstPayload = dispatcher.encodeTouchBatchFromSamples(
            touches = firstTouches,
            timestampMs = 1_000uL
        )
        val secondPayload = dispatcher.encodeTouchBatchFromSamples(
            touches = secondTouches,
            timestampMs = 1_500uL
        )

        assertArrayEquals(
            InputBinaryEncoder.encodeTouchBatchFromSamples(
                sequence = 1u,
                timestampMs = 1_000uL,
                touches = firstTouches
            ),
            firstPayload
        )
        assertArrayEquals(
            InputBinaryEncoder.encodeTouchBatchFromSamples(
                sequence = 2u,
                timestampMs = 1_500uL,
                touches = secondTouches
            ),
            secondPayload
        )
    }

    @Test
    fun encodeTouchBatchFromSamples_readsCurrentValuesFromReusedTouchSample() {
        val sample = TouchSample(
            touchId = 0,
            phase = 0,
            xNorm = 0.1f,
            yNorm = 0.2f,
            pressure = 0.3f,
            radiusXNorm = 0.01f,
            radiusYNorm = 0.02f
        )

        val firstPayload = InputBinaryEncoder.encodeTouchBatchFromSamples(
            sequence = 1u,
            timestampMs = 100uL,
            touches = listOf(sample)
        )

        sample.touchId = 4
        sample.phase = 1
        sample.xNorm = 0.7f
        sample.yNorm = 0.8f
        sample.pressure = 0.9f
        sample.radiusXNorm = 0.05f
        sample.radiusYNorm = 0.06f
        sample.flags = InputCaptureView.TOUCH_FLAG_INDIRECT

        val secondPayload = InputBinaryEncoder.encodeTouchBatchFromSamples(
            sequence = 1u,
            timestampMs = 100uL,
            touches = listOf(sample)
        )

        assertFalse(firstPayload.contentEquals(secondPayload))
        assertArrayEquals(
            InputBinaryEncoder.encodeTouchBatch(
                sequence = 1u,
                timestampMs = 100uL,
                touches = listOf(
                    TouchPointPayload(
                        touchId = 5,
                        phase = 1,
                        xNorm = 0.7f,
                        yNorm = 0.8f,
                        pressure = 0.9f,
                        radiusXNorm = 0.05f,
                        radiusYNorm = 0.06f,
                        flags = InputCaptureView.TOUCH_FLAG_INDIRECT
                    )
                )
            ),
            secondPayload
        )
    }

    private fun assertLegacyAndDirectPayloadMatch(samples: List<TouchSample>) {
        val timestampMs = 12_345uL
        val legacyPayload = InputBinaryEncoder.encodeTouchBatch(
            sequence = 7u,
            timestampMs = timestampMs,
            touches = samples.map { sample ->
                TouchPointPayload(
                    touchId = sample.touchId + 1,
                    phase = sample.phase,
                    xNorm = sample.xNorm,
                    yNorm = sample.yNorm,
                    pressure = sample.pressure,
                    radiusXNorm = sample.radiusXNorm,
                    radiusYNorm = sample.radiusYNorm,
                    flags = sample.flags
                )
            }
        )
        val directPayload = InputBinaryEncoder.encodeTouchBatchFromSamples(
            sequence = 7u,
            timestampMs = timestampMs,
            touches = samples
        )

        assertArrayEquals(legacyPayload, directPayload)
    }
}
