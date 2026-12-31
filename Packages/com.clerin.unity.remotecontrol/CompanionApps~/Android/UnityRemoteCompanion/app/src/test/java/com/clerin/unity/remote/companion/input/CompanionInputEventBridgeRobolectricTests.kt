package com.clerin.unity.remote.companion.input

import android.view.InputDevice
import android.view.MotionEvent
import android.view.View
import androidx.appcompat.app.AppCompatActivity
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import java.nio.ByteBuffer
import java.nio.ByteOrder

@RunWith(RobolectricTestRunner::class)
class CompanionInputEventBridgeRobolectricTests {
    @Test
    fun inputCaptureView_normalizesRadiusFromTouchMajorAndMinor() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val touchOverlay = InputCaptureView(activity).apply { layout(0, 0, 200, 100) }
        var capturedSample: TouchSample? = null
        touchOverlay.onTouchBatch = { _, touches -> capturedSample = touches.single() }

        val event = obtainTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            x = 50f,
            y = 25f,
            touchMajor = 40f,
            touchMinor = 20f
        )

        try {
            touchOverlay.onTouchEvent(event)
        } finally {
            event.recycle()
        }

        val sample = capturedSample!!
        assertEquals(0.1f, sample.radiusXNorm, 0.0001f)
        assertEquals(0.1f, sample.radiusYNorm, 0.0001f)
    }

    @Test
    fun inputCaptureView_setsIndirectFlagForTouchpadSource() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val touchOverlay = InputCaptureView(activity).apply { layout(0, 0, 200, 100) }
        var capturedSample: TouchSample? = null
        touchOverlay.onTouchBatch = { _, touches -> capturedSample = touches.single() }

        val event = obtainTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            x = 50f,
            y = 25f,
            source = InputDevice.SOURCE_TOUCHPAD
        )

        try {
            touchOverlay.onTouchEvent(event)
        } finally {
            event.recycle()
        }

        val sample = capturedSample!!
        assertTrue((sample.flags and InputCaptureView.TOUCH_FLAG_INDIRECT) != 0)
        assertFalse((sample.flags and InputCaptureView.TOUCH_FLAG_STYLUS) != 0)
    }

    @Test
    fun inputCaptureView_setsStylusAndEraserFlagsFromToolType() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val touchOverlay = InputCaptureView(activity).apply { layout(0, 0, 200, 100) }
        val capturedFlags = ArrayList<Int>()
        touchOverlay.onTouchBatch = { _, touches -> capturedFlags += touches.single().flags }

        val stylusEvent = obtainTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            x = 60f,
            y = 20f,
            toolType = MotionEvent.TOOL_TYPE_STYLUS
        )
        val eraserEvent = obtainTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            x = 80f,
            y = 30f,
            toolType = MotionEvent.TOOL_TYPE_ERASER
        )

        try {
            touchOverlay.onTouchEvent(stylusEvent)
            touchOverlay.onTouchEvent(eraserEvent)
        } finally {
            stylusEvent.recycle()
            eraserEvent.recycle()
        }

        assertEquals(2, capturedFlags.size)
        assertTrue((capturedFlags[0] and InputCaptureView.TOUCH_FLAG_STYLUS) != 0)
        assertTrue((capturedFlags[1] and InputCaptureView.TOUCH_FLAG_ERASER) != 0)
    }

    @Test
    fun bind_usesMotionEventEventTimeForTouchBatchTimestamp() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val touchOverlay = InputCaptureView(activity).apply { layout(0, 0, 200, 100) }
        val videoContainer = View(activity).apply { layout(0, 0, 200, 100) }
        var sentPayload: ByteArray? = null
        val bridge = CompanionInputEventBridge(
            inputDispatcher = CompanionInputDispatcher(),
            inputPolicy = CompanionInputPolicy(
                pointerMoveAction = 0,
                pointerScrollAction = 3
            ),
            touchOverlay = touchOverlay,
            videoContainer = videoContainer,
            callbacks = object : CompanionInputEventBridge.Callbacks {
                override fun isInputReady(): Boolean = true

                override fun sendInputPayload(payload: ByteArray, lowLatency: Boolean, scope: String) {
                    sentPayload = payload
                }

                override fun onRuntimeThrowable(scope: String, throwable: Throwable) {
                    throw throwable
                }
            }
        )
        bridge.bind()

        val eventTimeMs = 12_345L
        val event = MotionEvent.obtain(
            12_000L,
            eventTimeMs,
            MotionEvent.ACTION_DOWN,
            50f,
            25f,
            0
        )

        try {
            touchOverlay.onTouchEvent(event)
        } finally {
            event.recycle()
        }

        assertNotNull(sentPayload)
        assertEquals(eventTimeMs, readTimestampMs(sentPayload!!))
    }

    @Test
    fun inputCaptureView_reusesTouchSampleObjectsAfterWarmup() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val touchOverlay = InputCaptureView(activity).apply { layout(0, 0, 200, 100) }
        val capturedSamples = ArrayList<TouchSample>()
        touchOverlay.onTouchBatch = { _, touches -> capturedSamples += touches.single() }

        val firstEvent = obtainTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            x = 10f,
            y = 20f
        )
        val secondEvent = obtainTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            x = 30f,
            y = 40f
        )

        try {
            touchOverlay.onTouchEvent(firstEvent)
            touchOverlay.onTouchEvent(secondEvent)
        } finally {
            firstEvent.recycle()
            secondEvent.recycle()
        }

        assertEquals(2, capturedSamples.size)
        assertTrue(capturedSamples[0] === capturedSamples[1])
    }

    @Test
    fun inputCaptureView_shrinksActiveTouchListWithoutLeakingStaleSamples() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val touchOverlay = InputCaptureView(activity).apply { layout(0, 0, 200, 100) }
        val capturedSizes = ArrayList<Int>()
        val capturedIds = ArrayList<List<Int>>()
        touchOverlay.onTouchBatch = { _, touches ->
            capturedSizes += touches.size
            capturedIds += touches.map { it.touchId }
        }

        val twoPointerMove = obtainMultiTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            pointers = listOf(
                TouchPointerSpec(id = 0, x = 20f, y = 10f),
                TouchPointerSpec(id = 1, x = 100f, y = 30f)
            )
        )
        val onePointerMove = obtainMultiTouchEvent(
            action = MotionEvent.ACTION_MOVE,
            pointers = listOf(
                TouchPointerSpec(id = 0, x = 25f, y = 15f)
            )
        )

        try {
            touchOverlay.onTouchEvent(twoPointerMove)
            touchOverlay.onTouchEvent(onePointerMove)
        } finally {
            twoPointerMove.recycle()
            onePointerMove.recycle()
        }

        assertEquals(listOf(2, 1), capturedSizes)
        assertEquals(listOf(0, 1), capturedIds[0])
        assertEquals(listOf(0), capturedIds[1])
    }

    private fun readTimestampMs(payload: ByteArray): Long {
        return ByteBuffer.wrap(payload)
            .order(ByteOrder.LITTLE_ENDIAN)
            .getLong(6)
    }

    private fun obtainTouchEvent(
        action: Int,
        x: Float,
        y: Float,
        touchMajor: Float = 0f,
        touchMinor: Float = 0f,
        source: Int = InputDevice.SOURCE_TOUCHSCREEN,
        toolType: Int = MotionEvent.TOOL_TYPE_FINGER
    ): MotionEvent {
        val properties = arrayOf(
            MotionEvent.PointerProperties().apply {
                id = 0
                this.toolType = toolType
            }
        )
        val coords = arrayOf(
            MotionEvent.PointerCoords().apply {
                this.x = x
                this.y = y
                pressure = 0.5f
                this.touchMajor = touchMajor
                this.touchMinor = touchMinor
            }
        )

        return MotionEvent.obtain(
            12_000L,
            12_345L,
            action,
            1,
            properties,
            coords,
            0,
            0,
            1f,
            1f,
            0,
            0,
            source,
            0
        )
    }

    private fun obtainMultiTouchEvent(
        action: Int,
        pointers: List<TouchPointerSpec>,
        source: Int = InputDevice.SOURCE_TOUCHSCREEN
    ): MotionEvent {
        val properties = Array(pointers.size) { index ->
            MotionEvent.PointerProperties().apply {
                id = pointers[index].id
                toolType = pointers[index].toolType
            }
        }
        val coords = Array(pointers.size) { index ->
            MotionEvent.PointerCoords().apply {
                x = pointers[index].x
                y = pointers[index].y
                pressure = pointers[index].pressure
                touchMajor = pointers[index].touchMajor
                touchMinor = pointers[index].touchMinor
            }
        }

        return MotionEvent.obtain(
            12_000L,
            12_345L,
            action,
            pointers.size,
            properties,
            coords,
            0,
            0,
            1f,
            1f,
            0,
            0,
            source,
            0
        )
    }

    private data class TouchPointerSpec(
        val id: Int,
        val x: Float,
        val y: Float,
        val pressure: Float = 0.5f,
        val touchMajor: Float = 0f,
        val touchMinor: Float = 0f,
        val toolType: Int = MotionEvent.TOOL_TYPE_FINGER
    )
}
