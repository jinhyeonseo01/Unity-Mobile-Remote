package com.clerin.unity.remote.companion.input

import android.content.Context
import android.util.AttributeSet
import android.view.InputDevice
import android.view.MotionEvent
import android.view.View

data class TouchSample(
    var touchId: Int,
    var phase: Int,
    var xNorm: Float,
    var yNorm: Float,
    var pressure: Float,
    var radiusXNorm: Float = 0f,
    var radiusYNorm: Float = 0f,
    var flags: Int = 0
)

class InputCaptureView @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null
) : View(context, attrs) {
    companion object {
        const val TOUCH_FLAG_INDIRECT: Int = 1 shl 0
        const val TOUCH_FLAG_STYLUS: Int = 1 shl 1
        const val TOUCH_FLAG_ERASER: Int = 1 shl 2
    }

    // The callback is consumed synchronously from onTouchEvent. The provided list and samples
    // are reused on subsequent events and must not be retained by callers.
    var onTouchBatch: ((Long, List<TouchSample>) -> Unit)? = null
    private val touchPool = ArrayList<TouchSample>(8)
    private val activeTouches = ArrayList<TouchSample>(8)

    override fun onTouchEvent(event: MotionEvent): Boolean {
        val widthSafe = width.coerceAtLeast(1).toFloat()
        val heightSafe = height.coerceAtLeast(1).toFloat()
        val touches = activeTouches
        touches.clear()
        val action = event.actionMasked

        when (action) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> {
                val idx = event.actionIndex
                touches += obtainReusableSample(
                    sampleIndex = touches.size,
                    touchId = event.getPointerId(idx),
                    phase = 0, // UnityEngine.TouchPhase.Began
                    xNorm = (event.getX(idx) / widthSafe).coerceIn(0f, 1f),
                    yNorm = (event.getY(idx) / heightSafe).coerceIn(0f, 1f),
                    pressure = event.getPressure(idx).coerceAtLeast(0f),
                    radiusXNorm = resolveRadiusXNorm(event, idx, widthSafe),
                    radiusYNorm = resolveRadiusYNorm(event, idx, heightSafe),
                    flags = resolveTouchFlags(event, idx)
                )
            }
            MotionEvent.ACTION_MOVE -> {
                for (i in 0 until event.pointerCount) {
                    touches += obtainReusableSample(
                        sampleIndex = touches.size,
                        touchId = event.getPointerId(i),
                        phase = 1, // Moved
                        xNorm = (event.getX(i) / widthSafe).coerceIn(0f, 1f),
                        yNorm = (event.getY(i) / heightSafe).coerceIn(0f, 1f),
                        pressure = event.getPressure(i).coerceAtLeast(0f),
                        radiusXNorm = resolveRadiusXNorm(event, i, widthSafe),
                        radiusYNorm = resolveRadiusYNorm(event, i, heightSafe),
                        flags = resolveTouchFlags(event, i)
                    )
                }
            }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> {
                val idx = event.actionIndex
                touches += obtainReusableSample(
                    sampleIndex = touches.size,
                    touchId = event.getPointerId(idx),
                    phase = 3, // Ended
                    xNorm = (event.getX(idx) / widthSafe).coerceIn(0f, 1f),
                    yNorm = (event.getY(idx) / heightSafe).coerceIn(0f, 1f),
                    pressure = event.getPressure(idx).coerceAtLeast(0f),
                    radiusXNorm = resolveRadiusXNorm(event, idx, widthSafe),
                    radiusYNorm = resolveRadiusYNorm(event, idx, heightSafe),
                    flags = resolveTouchFlags(event, idx)
                )
            }
            MotionEvent.ACTION_CANCEL -> {
                for (i in 0 until event.pointerCount) {
                    touches += obtainReusableSample(
                        sampleIndex = touches.size,
                        touchId = event.getPointerId(i),
                        phase = 4, // Canceled
                        xNorm = (event.getX(i) / widthSafe).coerceIn(0f, 1f),
                        yNorm = (event.getY(i) / heightSafe).coerceIn(0f, 1f),
                        pressure = event.getPressure(i).coerceAtLeast(0f),
                        radiusXNorm = resolveRadiusXNorm(event, i, widthSafe),
                        radiusYNorm = resolveRadiusYNorm(event, i, heightSafe),
                        flags = resolveTouchFlags(event, i)
                    )
                }
            }
        }

        if (touches.isNotEmpty()) {
            onTouchBatch?.invoke(event.eventTime, touches)
        }
        return true
    }

    private fun obtainReusableSample(
        sampleIndex: Int,
        touchId: Int,
        phase: Int,
        xNorm: Float,
        yNorm: Float,
        pressure: Float,
        radiusXNorm: Float,
        radiusYNorm: Float,
        flags: Int
    ): TouchSample {
        while (touchPool.size <= sampleIndex) {
            touchPool += TouchSample(
                touchId = 0,
                phase = 0,
                xNorm = 0f,
                yNorm = 0f,
                pressure = 0f
            )
        }

        return touchPool[sampleIndex].apply {
            this.touchId = touchId
            this.phase = phase
            this.xNorm = xNorm
            this.yNorm = yNorm
            this.pressure = pressure
            this.radiusXNorm = radiusXNorm
            this.radiusYNorm = radiusYNorm
            this.flags = flags
        }
    }

    private fun resolveRadiusXNorm(event: MotionEvent, pointerIndex: Int, widthSafe: Float): Float {
        val major = event.getTouchMajor(pointerIndex)
        return ((major * 0.5f) / widthSafe).coerceAtLeast(0f)
    }

    private fun resolveRadiusYNorm(event: MotionEvent, pointerIndex: Int, heightSafe: Float): Float {
        val major = event.getTouchMajor(pointerIndex)
        val minor = event.getTouchMinor(pointerIndex)
        val resolvedMinor = if (minor > 0f) minor else major
        return ((resolvedMinor * 0.5f) / heightSafe).coerceAtLeast(0f)
    }

    private fun resolveTouchFlags(event: MotionEvent, pointerIndex: Int): Int {
        var flags = 0
        if ((event.source and InputDevice.SOURCE_TOUCHPAD) == InputDevice.SOURCE_TOUCHPAD) {
            flags = flags or TOUCH_FLAG_INDIRECT
        }

        when (event.getToolType(pointerIndex)) {
            MotionEvent.TOOL_TYPE_STYLUS -> flags = flags or TOUCH_FLAG_STYLUS
            MotionEvent.TOOL_TYPE_ERASER -> flags = flags or TOUCH_FLAG_ERASER
        }
        return flags
    }
}
