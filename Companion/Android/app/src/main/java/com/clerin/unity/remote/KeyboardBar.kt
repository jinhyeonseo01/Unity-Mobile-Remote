package com.clerin.unity.remote

import android.annotation.SuppressLint
import android.app.Activity
import android.content.Context
import android.graphics.Color
import android.os.Build
import android.text.Editable
import android.text.InputFilter
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.WindowInsets
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.LinearLayout

/** A text field of the game that has focus in the editor. */
class GameField(
    val id: Int,
    val revision: Int,
    val type: Int,
    val multiline: Boolean,
    val secure: Boolean,
    val limit: Int,
    val text: String,
    val placeholder: String,
)

/** The phone's keyboard with a line above it that shows the text, as Unity games have on Android. */
@SuppressLint("ViewConstructor")
class KeyboardBar(private val activity: Activity, private val send: (Message) -> Unit) : LinearLayout(activity) {
    private inner class Input(context: Context) : EditText(context) {
        override fun onSelectionChanged(start: Int, end: Int) {
            super.onSelectionChanged(start, end)
            sendText(EDITING)
        }

        // Only older versions report the key that hides the keyboard this way; newer ones just hide it.
        override fun onKeyPreIme(keyCode: Int, event: KeyEvent): Boolean {
            if (keyCode == KeyEvent.KEYCODE_BACK && event.action == KeyEvent.ACTION_UP) finish(CANCELED)
            return super.onKeyPreIme(keyCode, event)
        }
    }

    private val keyboard = activity.getSystemService(InputMethodManager::class.java)
    private val input = Input(activity)
    private var field: GameField? = null
    private var revision = 0
    private var sentText = ""
    private var sentCaret = -1
    private var changing = false
    private var keyboardSeen = false

    init {
        val padding = (12 * resources.displayMetrics.density).toInt()
        orientation = HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
        setBackgroundColor(0xff202020.toInt())
        setPadding(padding, 0, padding, 0)
        isClickable = true // touches on the bar are not for the game
        input.setTextColor(Color.WHITE)
        input.setHintTextColor(0xff909090.toInt())
        input.background = null
        input.maxLines = 4
        input.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) = Unit
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) = Unit
            override fun afterTextChanged(s: Editable?) = sendText(EDITING)
        })
        input.setOnEditorActionListener { _, _, event ->
            // A hardware Enter key reports both its press and its release.
            if (event == null || event.action == KeyEvent.ACTION_DOWN) finish(DONE)
            true
        }
        addView(input, LayoutParams(0, LayoutParams.WRAP_CONTENT, 1f))
        visibility = GONE
    }

    /** Whether the keyboard belongs to a field of the game right now. */
    val isOpen get() = field != null

    fun show(next: GameField) {
        val old = field
        if (old?.id == next.id) {
            // The game corrected the text. Skip that if it has not seen the newest typing yet.
            if (next.revision == revision) setText(next.text)
            return
        }
        field = next
        revision = next.revision
        keyboardSeen = false
        removeCallbacks(closeIfHidden)
        changing = true
        input.inputType = inputType(next)
        input.isSingleLine = !next.multiline
        if (next.secure) input.transformationMethod = android.text.method.PasswordTransformationMethod.getInstance()
        input.imeOptions = EditorInfo.IME_ACTION_DONE or EditorInfo.IME_FLAG_NO_FULLSCREEN or EditorInfo.IME_FLAG_NO_EXTRACT_UI
        input.filters = arrayOf(InputFilter.LengthFilter(if (next.limit > 0) next.limit else MAX_LENGTH))
        input.hint = next.placeholder
        changing = false
        setText(next.text)
        visibility = VISIBLE
        input.requestFocus()
        keyboard.restartInput(input)
        input.post { keyboard.showSoftInput(input, 0) }
    }

    fun hide() {
        if (field == null) return
        field = null
        removeCallbacks(closeIfHidden)
        keyboard.hideSoftInputFromWindow(windowToken, 0)
        input.clearFocus()
        visibility = GONE
    }

    /** Keeps the bar on top of the keyboard. */
    fun onInsets(insets: WindowInsets) {
        if (Build.VERSION.SDK_INT < 30) return
        translationY = -insets.getInsets(WindowInsets.Type.ime()).bottom.toFloat()
        if (insets.isVisible(WindowInsets.Type.ime())) {
            keyboardSeen = true
            removeCallbacks(closeIfHidden)
        } else if (keyboardSeen && isOpen) {
            // Rotating the phone hides the keyboard for a moment too.
            removeCallbacks(closeIfHidden)
            postDelayed(closeIfHidden, 400)
        }
    }

    private val closeIfHidden = Runnable { finish(CANCELED) }

    private fun setText(text: String) {
        sentText = text
        if (input.text.toString() == text) return
        changing = true
        input.setText(text)
        input.setSelection(input.text.length)
        changing = false
        sentCaret = input.selectionStart
    }

    private fun sendText(status: Int) {
        // Also called while the field is still being constructed.
        @Suppress("SENSELESS_COMPARISON")
        if (input == null || changing) return
        val current = field ?: return
        val text = input.text.toString()
        val caret = maxOf(0, input.selectionEnd)
        if (status == EDITING && text == sentText && caret == sentCaret) return
        sentText = text
        sentCaret = caret
        send(Message(Protocol.TEXT).i32(current.id).i32(++revision).u8(status).i32(caret).str(text))
    }

    private fun finish(status: Int) {
        if (field == null) return
        sendText(status)
        hide()
    }

    private fun inputType(field: GameField): Int {
        val number = InputType.TYPE_CLASS_NUMBER
        val text = InputType.TYPE_CLASS_TEXT
        // The order of UnityEngine.TouchScreenKeyboardType.
        var type = when (field.type) {
            1 -> text or InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            2 -> number or InputType.TYPE_NUMBER_FLAG_DECIMAL or InputType.TYPE_NUMBER_FLAG_SIGNED
            3 -> text or InputType.TYPE_TEXT_VARIATION_URI
            4, 12 -> number
            5 -> InputType.TYPE_CLASS_PHONE
            7 -> text or InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS
            11 -> number or InputType.TYPE_NUMBER_FLAG_DECIMAL
            else -> text
        }
        if (field.secure) {
            type = if (type and InputType.TYPE_MASK_CLASS == number) number or InputType.TYPE_NUMBER_VARIATION_PASSWORD
            else text or InputType.TYPE_TEXT_VARIATION_PASSWORD
        }
        if (field.multiline && type and InputType.TYPE_MASK_CLASS == text) type = type or InputType.TYPE_TEXT_FLAG_MULTI_LINE
        return type
    }

    companion object {
        private const val EDITING = 0
        private const val DONE = 1
        private const val CANCELED = 2
        /** Three bytes per character stay below the package's limit of 32 KB. */
        private const val MAX_LENGTH = 10000
    }
}
