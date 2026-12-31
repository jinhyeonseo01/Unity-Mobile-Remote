package com.clerin.unity.remote.companion.input

import android.view.InputDevice
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import com.clerin.unity.remote.companion.protocol.GamepadFramePayload
import com.clerin.unity.remote.companion.protocol.KeyFramePayload
import com.clerin.unity.remote.companion.protocol.PointerFramePayload

internal class CompanionInputEventBridge(
    private val inputDispatcher: CompanionInputDispatcher,
    private val inputPolicy: CompanionInputPolicy,
    private val touchOverlay: InputCaptureView,
    private val videoContainer: View,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal data class Config(
        val keyActionDown: Int = 0,
        val keyActionUp: Int = 1,
        val pointerActionMove: Int = 0,
        val pointerActionButtonDown: Int = 1,
        val pointerActionButtonUp: Int = 2,
        val pointerActionScroll: Int = 3,
        val pointerSourceUnknown: Int = 0,
        val pointerSourceMouse: Int = 1,
        val pointerSourceStylus: Int = 2,
        val pointerSourceTouchpad: Int = 3,
        val pointerButtonPrimary: Int = 1 shl 0,
        val pointerButtonSecondary: Int = 1 shl 1,
        val pointerButtonTertiary: Int = 1 shl 2,
        val pointerButtonBack: Int = 1 shl 3,
        val pointerButtonForward: Int = 1 shl 4,
        val gamepadButtonSouth: Int = 1 shl 0,
        val gamepadButtonEast: Int = 1 shl 1,
        val gamepadButtonWest: Int = 1 shl 2,
        val gamepadButtonNorth: Int = 1 shl 3,
        val gamepadButtonLeftShoulder: Int = 1 shl 4,
        val gamepadButtonRightShoulder: Int = 1 shl 5,
        val gamepadButtonLeftStick: Int = 1 shl 6,
        val gamepadButtonRightStick: Int = 1 shl 7,
        val gamepadButtonStart: Int = 1 shl 8,
        val gamepadButtonSelect: Int = 1 shl 9,
        val gamepadButtonDpadUp: Int = 1 shl 10,
        val gamepadButtonDpadDown: Int = 1 shl 11,
        val gamepadButtonDpadLeft: Int = 1 shl 12,
        val gamepadButtonDpadRight: Int = 1 shl 13
    )

    internal interface Callbacks {
        fun isInputReady(): Boolean
        fun sendInputPayload(payload: ByteArray, lowLatency: Boolean, scope: String)
        fun onRuntimeThrowable(scope: String, throwable: Throwable)
    }

    private data class MutableGamepadState(
        var buttons: Int = 0,
        var leftStickX: Float = 0f,
        var leftStickY: Float = 0f,
        var rightStickX: Float = 0f,
        var rightStickY: Float = 0f,
        var leftTrigger: Float = 0f,
        var rightTrigger: Float = 0f
    )

    private val gamepadState = MutableGamepadState()

    fun bind() {
        touchOverlay.onTouchBatch = touchBatch@{ eventTimeMs, touches ->
            if (!callbacks.isInputReady()) {
                return@touchBatch
            }

            val payload = inputDispatcher.encodeTouchBatchFromSamples(
                timestampMs = eventTimeMs.toULong(),
                touches = touches
            )
            sendPayload(
                payload = payload,
                lowLatency = inputPolicy.shouldUseLowLatencyTouchChannel(touches),
                scope = "sendTouchBatch"
            )
        }
    }

    fun dispatchKeyEvent(event: KeyEvent) {
        try {
            if (!callbacks.isInputReady()) {
                return
            }

            if (isGamepadSource(event.source)) {
                handleGamepadKeyEvent(event)
            } else {
                sendKeyboardFrameIfReady(event)
            }
        } catch (t: Throwable) {
            callbacks.onRuntimeThrowable("dispatchKeyEvent", t)
        }
    }

    fun dispatchGenericMotionEvent(event: MotionEvent) {
        try {
            if (!callbacks.isInputReady()) {
                return
            }

            if (isGamepadSource(event.source) && event.actionMasked == MotionEvent.ACTION_MOVE) {
                handleGamepadMotionEvent(event)
            } else if (isPointerSource(event.source)) {
                handlePointerMotionEvent(event)
            }
        } catch (t: Throwable) {
            callbacks.onRuntimeThrowable("dispatchGenericMotionEvent", t)
        }
    }

    fun sendKeyboardFrameIfReady(event: KeyEvent) {
        if (!callbacks.isInputReady()) {
            return
        }

        val action = when (event.action) {
            KeyEvent.ACTION_DOWN -> config.keyActionDown
            KeyEvent.ACTION_UP -> config.keyActionUp
            else -> return
        }

        val payload = inputDispatcher.encodeKeyFrame(
            timestampMs = System.currentTimeMillis().toULong(),
            frame = KeyFramePayload(
                keyCode = event.keyCode,
                action = action,
                metaState = event.metaState,
                repeatCount = event.repeatCount,
                unicodeChar = event.unicodeChar,
                isGamepad = false
            )
        )
        sendPayload(payload, lowLatency = false, scope = "sendKeyboardFrame")
    }

    fun sendBackKeyToHost() {
        if (!callbacks.isInputReady()) {
            return
        }

        sendKeyboardFrameIfReady(KeyEvent(KeyEvent.ACTION_DOWN, KeyEvent.KEYCODE_BACK))
        sendKeyboardFrameIfReady(KeyEvent(KeyEvent.ACTION_UP, KeyEvent.KEYCODE_BACK))
    }

    fun reset() {
        inputDispatcher.reset()
        gamepadState.buttons = 0
        gamepadState.leftStickX = 0f
        gamepadState.leftStickY = 0f
        gamepadState.rightStickX = 0f
        gamepadState.rightStickY = 0f
        gamepadState.leftTrigger = 0f
        gamepadState.rightTrigger = 0f
    }

    private fun sendPayload(payload: ByteArray, lowLatency: Boolean, scope: String) {
        callbacks.sendInputPayload(payload, lowLatency, scope)
    }

    private fun handlePointerMotionEvent(event: MotionEvent) {
        val pointerAction = when (event.actionMasked) {
            MotionEvent.ACTION_HOVER_MOVE, MotionEvent.ACTION_MOVE -> config.pointerActionMove
            MotionEvent.ACTION_BUTTON_PRESS -> config.pointerActionButtonDown
            MotionEvent.ACTION_BUTTON_RELEASE -> config.pointerActionButtonUp
            MotionEvent.ACTION_SCROLL -> config.pointerActionScroll
            else -> return
        }

        val (xNorm, yNorm) = resolvePointerPositionNorm(event)
        val payload = inputDispatcher.encodePointerFrame(
            timestampMs = System.currentTimeMillis().toULong(),
            frame = PointerFramePayload(
                action = pointerAction,
                source = resolvePointerSource(event.source),
                buttons = resolvePointerButtons(event.buttonState),
                xNorm = xNorm,
                yNorm = yNorm,
                scrollX = if (pointerAction == config.pointerActionScroll) {
                    event.getAxisValue(MotionEvent.AXIS_HSCROLL)
                } else {
                    0f
                },
                scrollY = if (pointerAction == config.pointerActionScroll) {
                    event.getAxisValue(MotionEvent.AXIS_VSCROLL)
                } else {
                    0f
                }
            )
        )

        val lowLatency = inputPolicy.shouldUseLowLatencyPointerAction(pointerAction)
        sendPayload(payload, lowLatency = lowLatency, scope = "sendPointerFrame")
    }

    private fun handleGamepadKeyEvent(event: KeyEvent) {
        val mappedButton = resolveGamepadButtonMask(event.keyCode)
        if (mappedButton == 0) {
            return
        }

        val changed = when (event.action) {
            KeyEvent.ACTION_DOWN -> setGamepadButton(mappedButton, pressed = true)
            KeyEvent.ACTION_UP -> setGamepadButton(mappedButton, pressed = false)
            else -> false
        }

        if (changed) {
            sendGamepadStateFrame(lowLatency = false, scope = "sendGamepadKeyFrame")
        }
    }

    private fun handleGamepadMotionEvent(event: MotionEvent) {
        updateGamepadStickAxes(event)
        updateGamepadTriggerAxes(event)
        updateGamepadDpadAxes(event)
        sendGamepadStateFrame(lowLatency = true, scope = "sendGamepadMotionFrame")
    }

    private fun updateGamepadStickAxes(event: MotionEvent) {
        gamepadState.leftStickX = event.getAxisValue(MotionEvent.AXIS_X).coerceIn(-1f, 1f)
        gamepadState.leftStickY = (-event.getAxisValue(MotionEvent.AXIS_Y)).coerceIn(-1f, 1f)

        val rightX = resolvePrimaryAxisValue(
            primary = event.getAxisValue(MotionEvent.AXIS_Z),
            fallback = event.getAxisValue(MotionEvent.AXIS_RX)
        )
        val rightY = resolvePrimaryAxisValue(
            primary = event.getAxisValue(MotionEvent.AXIS_RZ),
            fallback = event.getAxisValue(MotionEvent.AXIS_RY)
        )
        gamepadState.rightStickX = rightX.coerceIn(-1f, 1f)
        gamepadState.rightStickY = (-rightY).coerceIn(-1f, 1f)
    }

    private fun updateGamepadTriggerAxes(event: MotionEvent) {
        val leftTrigger = resolvePrimaryAxisValue(
            primary = event.getAxisValue(MotionEvent.AXIS_LTRIGGER),
            fallback = event.getAxisValue(MotionEvent.AXIS_BRAKE)
        )
        val rightTrigger = resolvePrimaryAxisValue(
            primary = event.getAxisValue(MotionEvent.AXIS_RTRIGGER),
            fallback = event.getAxisValue(MotionEvent.AXIS_GAS)
        )

        gamepadState.leftTrigger = leftTrigger.coerceIn(0f, 1f)
        gamepadState.rightTrigger = rightTrigger.coerceIn(0f, 1f)
    }

    private fun updateGamepadDpadAxes(event: MotionEvent) {
        val hatX = event.getAxisValue(MotionEvent.AXIS_HAT_X)
        val hatY = event.getAxisValue(MotionEvent.AXIS_HAT_Y)
        setGamepadButton(config.gamepadButtonDpadLeft, hatX < -0.5f)
        setGamepadButton(config.gamepadButtonDpadRight, hatX > 0.5f)
        setGamepadButton(config.gamepadButtonDpadUp, hatY < -0.5f)
        setGamepadButton(config.gamepadButtonDpadDown, hatY > 0.5f)
    }

    private fun sendGamepadStateFrame(lowLatency: Boolean, scope: String) {
        val payload = inputDispatcher.encodeGamepadFrame(
            timestampMs = System.currentTimeMillis().toULong(),
            frame = GamepadFramePayload(
                buttons = gamepadState.buttons,
                leftStickX = gamepadState.leftStickX,
                leftStickY = gamepadState.leftStickY,
                rightStickX = gamepadState.rightStickX,
                rightStickY = gamepadState.rightStickY,
                leftTrigger = gamepadState.leftTrigger,
                rightTrigger = gamepadState.rightTrigger
            )
        )
        sendPayload(payload, lowLatency = lowLatency, scope = scope)
    }

    private fun isGamepadSource(source: Int): Boolean {
        return (source and InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD ||
            (source and InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK ||
            (source and InputDevice.SOURCE_DPAD) == InputDevice.SOURCE_DPAD
    }

    private fun isPointerSource(source: Int): Boolean {
        return (source and InputDevice.SOURCE_MOUSE) == InputDevice.SOURCE_MOUSE ||
            (source and InputDevice.SOURCE_STYLUS) == InputDevice.SOURCE_STYLUS ||
            (source and InputDevice.SOURCE_TOUCHPAD) == InputDevice.SOURCE_TOUCHPAD
    }

    private fun resolvePointerSource(source: Int): Int {
        return when {
            (source and InputDevice.SOURCE_MOUSE) == InputDevice.SOURCE_MOUSE -> config.pointerSourceMouse
            (source and InputDevice.SOURCE_STYLUS) == InputDevice.SOURCE_STYLUS -> config.pointerSourceStylus
            (source and InputDevice.SOURCE_TOUCHPAD) == InputDevice.SOURCE_TOUCHPAD -> config.pointerSourceTouchpad
            else -> config.pointerSourceUnknown
        }
    }

    private fun resolvePointerButtons(buttonState: Int): Int {
        var mapped = 0
        if ((buttonState and MotionEvent.BUTTON_PRIMARY) != 0) {
            mapped = mapped or config.pointerButtonPrimary
        }
        if ((buttonState and MotionEvent.BUTTON_SECONDARY) != 0) {
            mapped = mapped or config.pointerButtonSecondary
        }
        if ((buttonState and MotionEvent.BUTTON_TERTIARY) != 0) {
            mapped = mapped or config.pointerButtonTertiary
        }
        if ((buttonState and MotionEvent.BUTTON_BACK) != 0) {
            mapped = mapped or config.pointerButtonBack
        }
        if ((buttonState and MotionEvent.BUTTON_FORWARD) != 0) {
            mapped = mapped or config.pointerButtonForward
        }
        return mapped
    }

    private fun resolvePointerPositionNorm(event: MotionEvent): Pair<Float, Float> {
        val targetView = if (touchOverlay.width > 0 && touchOverlay.height > 0) touchOverlay else videoContainer
        val widthSafe = targetView.width.coerceAtLeast(1).toFloat()
        val heightSafe = targetView.height.coerceAtLeast(1).toFloat()
        val location = IntArray(2)
        targetView.getLocationOnScreen(location)
        val localX = (event.rawX - location[0]) / widthSafe
        val localY = (event.rawY - location[1]) / heightSafe
        return Pair(localX.coerceIn(0f, 1f), localY.coerceIn(0f, 1f))
    }

    private fun resolveGamepadButtonMask(keyCode: Int): Int {
        return when (keyCode) {
            KeyEvent.KEYCODE_BUTTON_A -> config.gamepadButtonSouth
            KeyEvent.KEYCODE_BUTTON_B -> config.gamepadButtonEast
            KeyEvent.KEYCODE_BUTTON_X -> config.gamepadButtonWest
            KeyEvent.KEYCODE_BUTTON_Y -> config.gamepadButtonNorth
            KeyEvent.KEYCODE_BUTTON_L1 -> config.gamepadButtonLeftShoulder
            KeyEvent.KEYCODE_BUTTON_R1 -> config.gamepadButtonRightShoulder
            KeyEvent.KEYCODE_BUTTON_THUMBL -> config.gamepadButtonLeftStick
            KeyEvent.KEYCODE_BUTTON_THUMBR -> config.gamepadButtonRightStick
            KeyEvent.KEYCODE_BUTTON_START -> config.gamepadButtonStart
            KeyEvent.KEYCODE_BUTTON_SELECT -> config.gamepadButtonSelect
            KeyEvent.KEYCODE_DPAD_UP -> config.gamepadButtonDpadUp
            KeyEvent.KEYCODE_DPAD_DOWN -> config.gamepadButtonDpadDown
            KeyEvent.KEYCODE_DPAD_LEFT -> config.gamepadButtonDpadLeft
            KeyEvent.KEYCODE_DPAD_RIGHT -> config.gamepadButtonDpadRight
            else -> 0
        }
    }

    private fun setGamepadButton(mask: Int, pressed: Boolean): Boolean {
        val previous = gamepadState.buttons
        gamepadState.buttons = if (pressed) {
            previous or mask
        } else {
            previous and mask.inv()
        }
        return previous != gamepadState.buttons
    }

    private fun resolvePrimaryAxisValue(primary: Float, fallback: Float): Float {
        return if (primary != 0f) primary else fallback
    }
}
