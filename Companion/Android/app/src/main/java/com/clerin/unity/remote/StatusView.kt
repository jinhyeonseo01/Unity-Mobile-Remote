package com.clerin.unity.remote

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.os.Build
import android.view.Gravity
import android.view.View
import android.widget.LinearLayout
import android.widget.TextView

private fun View.dp(value: Int) = (value * resources.displayMetrics.density).toInt()

/** Covers the screen while there is no game to see: what is going on, and what this phone could do better. */
@SuppressLint("ViewConstructor")
class StatusView(context: Context, private val screen: PhoneScreen, private val settings: PhoneSettings) : LinearLayout(context) {
    private val title = text(22f, Color.WHITE, 0)
    private val detail = text(15f, 0xffb0b0b0.toInt(), 8)
    private val facts = text(13f, 0xff808080.toInt(), 32)
    private val problems = text(13f, 0xffffc04d.toInt(), 8)

    init {
        orientation = VERTICAL
        gravity = Gravity.CENTER
        setPadding(dp(32), dp(32), dp(32), dp(32))
        setBackgroundColor(Color.BLACK)
        isClickable = true // no touches reach the game behind it
    }

    private fun text(size: Float, color: Int, space: Int) = TextView(context).apply {
        textSize = size
        gravity = Gravity.CENTER
        setTextColor(color)
        setPadding(0, dp(space), 0, 0)
        this@StatusView.addView(this)
    }

    fun show(titleText: String, detailText: String) {
        title.text = titleText
        detail.text = detailText
        updateChecks()
        visibility = VISIBLE
    }

    /** Whether this phone can show the game without extra delay. */
    fun updateChecks() {
        val hz = Math.round(settings.refreshRate)
        val fastest = Math.round(1e9 / screen.refreshPeriodNs).toInt()
        facts.text = resources.getString(R.string.phone_facts, Build.VERSION.RELEASE, hz)
        problems.text = listOfNotNull(
            if (PhoneDecoder.hasLowLatency) null else resources.getString(R.string.no_low_latency),
            if (settings.powerSave) resources.getString(R.string.power_save) else null,
            if (hz < fastest - 1) resources.getString(R.string.slow_display, hz, fastest) else null,
        ).joinToString("\n")
        problems.visibility = if (problems.text.isEmpty()) GONE else VISIBLE
    }
}

/** A line over the game that says why its picture stands still, so it does not look like a broken connection. */
@SuppressLint("ViewConstructor", "AppCompatCustomView")
class NoticeView(context: Context) : TextView(context) {
    init {
        textSize = 14f
        setTextColor(Color.WHITE)
        setPadding(dp(16), dp(8), dp(16), dp(8))
        background = GradientDrawable().apply {
            setColor(0xcc000000.toInt())
            cornerRadius = dp(20).toFloat()
        }
        visibility = GONE
    }

    /** Null hides it. */
    fun show(text: Int?) {
        if (text != null) setText(text)
        visibility = if (text != null) VISIBLE else GONE
    }
}
