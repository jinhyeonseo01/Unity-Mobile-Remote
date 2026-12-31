package com.clerin.unity.remote

import android.annotation.SuppressLint
import android.app.Activity
import android.app.ActivityManager
import android.content.pm.ActivityInfo
import android.content.res.Configuration
import android.graphics.Color
import android.graphics.Rect
import android.graphics.drawable.GradientDrawable
import android.os.Build
import android.os.Bundle
import android.util.DisplayMetrics
import android.view.Gravity
import android.view.MotionEvent
import android.view.Surface
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import android.window.OnBackInvokedDispatcher

class MainActivity : Activity(), RemoteClient.Listener, VideoDecoder.Events, SurfaceHolder.Callback {
    private lateinit var root: FrameLayout
    private lateinit var video: SurfaceView
    private lateinit var status: View
    private lateinit var title: TextView
    private lateinit var detail: TextView
    private lateinit var facts: TextView
    private lateinit var problems: TextView
    private lateinit var notice: TextView

    private val client = RemoteClient(this)
    private val decoder = VideoDecoder(this) { refreshPeriodNs }
    @Volatile private var refreshPeriodNs = 16_666_667L
    private lateinit var sensors: SensorSender
    private lateinit var keyboard: KeyboardBar
    private lateinit var settings: PhoneSettings

    private var videoWidth = 0
    private var videoHeight = 0
    @Volatile private var showingVideo = false
    @Volatile private var game = GameState(PlayState.EDITING, 0, 0, "", "")
    /** Beside the camera cutout, when the game does not draw there. */
    private val unused = Rect()
    @Volatile private var info = Message(Protocol.DEVICE_INFO)
    private var sentScreen = ""

    // ---- lifecycle ----

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        sensors = SensorSender(this, client::send)
        settings = PhoneSettings(this) {
            client.send(settings.message())
            runOnUiThread(::updateChecks)
        }
        @Suppress("DEPRECATION")
        window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        buildViews()
        goFullScreen()
        requestFastestDisplay()
        showWaiting()
        if (Build.VERSION.SDK_INT >= 33) onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, ::goBack)
    }

    @Deprecated("Replaced by the dispatcher on Android 13")
    override fun onBackPressed() = goBack()

    /** Belongs to the game while it plays, as in a build. */
    private fun goBack() {
        if (showingVideo) client.send(Message(Protocol.KEY).u8(Protocol.KEY_BACK)) else moveTaskToBack(true)
    }

    override fun onConfigurationChanged(config: Configuration) {
        super.onConfigurationChanged(config)
        client.send(settings.message()) // perhaps the language
    }

    override fun onStart() {
        super.onStart()
        settings.start()
        // The first layout reports the screen; the client needs it before it connects.
        root.post {
            updateScreen()
            if (!isFinishing) client.start()
        }
        root.post(updateNotice)
    }

    override fun onStop() {
        super.onStop()
        settings.stop()
        root.removeCallbacks(updateNotice)
        // The editor pauses the game until the app connects again.
        client.send(Message(Protocol.APP_STATE).u8(1))
        client.stop()
        sensors.request(0)
        showWaiting()
    }

    override fun onDestroy() {
        client.close()
        decoder.close()
        super.onDestroy()
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) goFullScreen()
    }

    // ---- views ----

    @SuppressLint("ClickableViewAccessibility")
    private fun buildViews() {
        video = SurfaceView(this).apply {
            holder.addCallback(this@MainActivity)
            setOnTouchListener { view, event ->
                sendTouch(view, event)
                true
            }
        }
        title = TextView(this).apply {
            textSize = 22f
            gravity = Gravity.CENTER
            setTextColor(Color.WHITE)
        }
        detail = TextView(this).apply {
            textSize = 15f
            gravity = Gravity.CENTER
            setTextColor(0xffb0b0b0.toInt())
            setPadding(0, dp(8), 0, 0)
        }
        facts = TextView(this).apply {
            textSize = 13f
            gravity = Gravity.CENTER
            setTextColor(0xff808080.toInt())
            setPadding(0, dp(32), 0, 0)
        }
        problems = TextView(this).apply {
            textSize = 13f
            gravity = Gravity.CENTER
            setTextColor(0xffffc04d.toInt())
            setPadding(0, dp(8), 0, 0)
        }
        status = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            gravity = Gravity.CENTER
            setPadding(dp(32), dp(32), dp(32), dp(32))
            setBackgroundColor(Color.BLACK)
            isClickable = true // no touches reach the game behind it
            addView(title)
            addView(detail)
            addView(facts)
            addView(problems)
        }
        notice = TextView(this).apply {
            textSize = 14f
            setTextColor(Color.WHITE)
            setPadding(dp(16), dp(8), dp(16), dp(8))
            background = GradientDrawable().apply {
                setColor(0xcc000000.toInt())
                cornerRadius = dp(20).toFloat()
            }
            visibility = View.GONE
        }
        keyboard = KeyboardBar(this, client::send)
        root = FrameLayout(this).apply {
            setBackgroundColor(Color.BLACK)
            addView(video, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT, Gravity.CENTER))
            addView(status, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT))
            addView(notice, FrameLayout.LayoutParams(FrameLayout.LayoutParams.WRAP_CONTENT, FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.TOP or Gravity.CENTER_HORIZONTAL).apply { topMargin = dp(56) })
            addView(keyboard, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM))
            setOnApplyWindowInsetsListener { _, insets ->
                keyboard.onInsets(insets)
                insets
            }
            addOnLayoutChangeListener { _, _, _, _, _, _, _, _, _ ->
                post {
                    fitVideo()
                    updateScreen()
                }
            }
        }
        setContentView(root)
    }

    private fun dp(value: Int) = (value * resources.displayMetrics.density).toInt()

    @Suppress("DEPRECATION")
    private fun goFullScreen() {
        if (Build.VERSION.SDK_INT >= 30) {
            window.setDecorFitsSystemWindows(false)
            window.insetsController?.apply {
                hide(WindowInsets.Type.systemBars())
                systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            }
        } else {
            window.decorView.systemUiVisibility = View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY or View.SYSTEM_UI_FLAG_FULLSCREEN or
                View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or View.SYSTEM_UI_FLAG_LAYOUT_STABLE or
                View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        }
    }

    /** Applies to this window only: a decoded frame waits for at most one short refresh. */
    @Suppress("DEPRECATION")
    private fun requestFastestDisplay() {
        val display = windowManager.defaultDisplay
        val current = display.mode
        val fastest = display.supportedModes
            .filter { it.physicalWidth == current.physicalWidth && it.physicalHeight == current.physicalHeight }
            .maxByOrNull { it.refreshRate } ?: return
        window.attributes = window.attributes.apply { preferredDisplayModeId = fastest.modeId }
        refreshPeriodNs = (1e9 / fastest.refreshRate).toLong()
    }

    /** Largest centered rectangle with the video's shape. */
    private fun fitVideo() {
        if (videoWidth == 0 || root.width == 0) return
        val areaWidth = root.width - unused.left - unused.right
        val areaHeight = root.height - unused.top - unused.bottom
        val scale = minOf(areaWidth / videoWidth.toFloat(), areaHeight / videoHeight.toFloat())
        var width = Math.round(videoWidth * scale)
        var height = Math.round(videoHeight * scale)
        // Encoded sizes are rounded to even numbers; do not leave a hairline because of that.
        if (areaWidth - width <= 4) width = areaWidth
        if (areaHeight - height <= 4) height = areaHeight
        val params = video.layoutParams
        if (params.width == width && params.height == height) return
        params.width = width
        params.height = height
        video.layoutParams = params
    }

    /** Whether this phone can show the game without extra delay. Only visible while no game is. */
    private fun updateChecks() {
        val hz = Math.round(settings.refreshRate)
        val fastest = Math.round(1e9 / refreshPeriodNs).toInt()
        facts.text = getString(R.string.phone_facts, Build.VERSION.RELEASE, hz)
        problems.text = listOfNotNull(
            if (VideoDecoder.hasLowLatency) null else getString(R.string.no_low_latency),
            if (settings.powerSave) getString(R.string.power_save) else null,
            if (hz < fastest - 1) getString(R.string.slow_display, hz, fastest) else null,
        ).joinToString("\n")
        problems.visibility = if (problems.text.isEmpty()) View.GONE else View.VISIBLE
    }

    private fun showStatus(titleText: String, detailText: String) {
        title.text = titleText
        detail.text = detailText
        updateChecks()
        status.visibility = View.VISIBLE
        showingVideo = false
    }

    /** Says why the picture stands still, so it does not look like a broken connection. */
    private val updateNotice = object : Runnable {
        override fun run() {
            val text = when {
                !showingVideo -> null
                game.play == PlayState.PAUSED -> R.string.paused
                client.editorStalledMs() > STALL_NOTICE_MS -> R.string.editor_busy
                game.viewHidden -> R.string.view_hidden
                else -> null
            }
            if (text != null) notice.setText(text)
            notice.visibility = if (text != null) View.VISIBLE else View.GONE
            root.postDelayed(this, 200)
        }
    }

    private fun showWaiting() {
        keyboard.hide()
        showStatus(getString(R.string.waiting), getString(R.string.waiting_detail))
    }

    // ---- screen description ----

    override fun deviceInfo() = info

    override fun environment() = settings.message()

    @Suppress("DEPRECATION")
    private fun updateScreen() {
        val display = windowManager.defaultDisplay
        val metrics = DisplayMetrics().also(display::getRealMetrics)
        var width = if (root.width > 0) root.width else metrics.widthPixels
        var height = if (root.height > 0) root.height else metrics.heightPixels
        val rotation = when (display.rotation) {
            Surface.ROTATION_90 -> 1
            Surface.ROTATION_180 -> 2
            Surface.ROTATION_270 -> 3
            else -> 0
        }
        var cutout = if (Build.VERSION.SDK_INT >= 28) root.rootWindowInsets?.displayCutout else null
        unused.setEmpty()
        if (Build.VERSION.SDK_INT >= 28 && cutout != null && game.insideSafeArea) {
            unused.set(cutout.safeInsetLeft, cutout.safeInsetTop, cutout.safeInsetRight, cutout.safeInsetBottom)
            width -= unused.left + unused.right
            height -= unused.top + unused.bottom
            cutout = null
        }
        root.setPadding(unused.left, unused.top, unused.right, unused.bottom)
        val screen = "$width $height $rotation $cutout"
        if (screen == sentScreen) return
        sentScreen = screen

        val message = Message(Protocol.DEVICE_INFO).i32(width).i32(height)
            .f32((metrics.xdpi + metrics.ydpi) / 2).f32(display.supportedModes.maxOf { it.refreshRate }).u8(rotation)
        if (Build.VERSION.SDK_INT >= 28 && cutout != null) {
            message.i32(cutout.safeInsetLeft).i32(cutout.safeInsetTop).i32(cutout.safeInsetRight).i32(cutout.safeInsetBottom)
            val rects = cutout.boundingRects
            message.u8(rects.size)
            for (r in rects) message.i32(r.left).i32(r.top).i32(r.right).i32(r.bottom)
        } else {
            message.i32(0).i32(0).i32(0).i32(0).u8(0)
        }
        val memory = ActivityManager.MemoryInfo().also(getSystemService(ActivityManager::class.java)::getMemoryInfo)
        message.str(Build.MANUFACTURER).str(Build.MODEL)
            .str("Android OS ${Build.VERSION.RELEASE} / API-${Build.VERSION.SDK_INT}")
            .i32((memory.totalMem / (1024 * 1024)).toInt()).str("")
            .str(VideoDecoder.hardware?.name ?: "").u8(if (VideoDecoder.hasLowLatency) 1 else 0).f32(VideoDecoder.maxFps(width, height))
        info = message
        client.sendDeviceInfo()
    }

    // ---- input ----

    private fun sendTouch(view: View, event: MotionEvent) {
        val phase = when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                // Deliver every sample at once instead of once per display refresh.
                view.requestUnbufferedDispatch(event)
                BEGAN
            }
            MotionEvent.ACTION_POINTER_DOWN -> BEGAN
            MotionEvent.ACTION_MOVE -> MOVED
            MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> ENDED
            MotionEvent.ACTION_CANCEL -> CANCELED
            else -> return
        }
        val all = phase == MOVED || phase == CANCELED
        val indices = if (all) 0 until event.pointerCount else event.actionIndex..event.actionIndex
        // eventTime and System.nanoTime count from the same moment.
        val message = Message(Protocol.TOUCH).i64(event.eventTime * 1000).u8(indices.count())
        for (i in indices) {
            message.u8(event.getPointerId(i)).u8(phase)
                .f32(event.getX(i) / view.width).f32(event.getY(i) / view.height)
                .f32(event.getPressure(i)).f32(event.getTouchMajor(i) / 2 / view.width)
        }
        client.send(message)
    }

    // ---- editor messages (background threads) ----

    override fun disconnected() = runOnUiThread { showWaiting() }

    override fun incompatible(appOutdated: Boolean) = runOnUiThread {
        if (appOutdated) showStatus(getString(R.string.app_outdated), getString(R.string.app_outdated_detail))
        else showStatus(getString(R.string.editor_outdated), getString(R.string.editor_outdated_detail))
    }

    override fun state(state: GameState) = runOnUiThread {
        requestedOrientation = screenOrientation(state.orientations)
        game = state
        updateScreen()
        val name = getString(R.string.connected, state.project)
        when {
            state.play == PlayState.EDITING -> {
                keyboard.hide()
                showStatus(name, getString(R.string.press_play))
            }
            showingVideo -> Unit
            state.error.isNotEmpty() -> showStatus(name, state.error)
            state.play == PlayState.PAUSED -> showStatus(name, getString(R.string.paused))
            state.viewHidden -> showStatus(name, getString(R.string.view_hidden))
            else -> showStatus(name, getString(R.string.starting))
        }
    }

    /** Bits: portrait, upside down, landscape left, landscape right. */
    private fun screenOrientation(allowed: Int) = when (allowed) {
        1 -> ActivityInfo.SCREEN_ORIENTATION_PORTRAIT
        2 -> ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT
        4 -> ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
        8 -> ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE
        1 or 2 -> ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT
        4 or 8 -> ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        1 or 4 or 8 -> ActivityInfo.SCREEN_ORIENTATION_USER
        else -> ActivityInfo.SCREEN_ORIENTATION_FULL_USER
    }

    override fun keyboard(field: GameField?) = runOnUiThread { if (field == null) keyboard.hide() else keyboard.show(field) }

    override fun sensors(mask: Int) = runOnUiThread { sensors.request(mask) }

    override fun videoSize(width: Int, height: Int) {
        decoder.configure(width, height)
        runOnUiThread {
            videoWidth = width
            videoHeight = height
            fitVideo()
        }
    }

    override fun videoFrame(frameId: Long, captureUs: Long, keyFrame: Boolean, data: ByteArray, offset: Int, size: Int) =
        decoder.decode(frameId, captureUs, keyFrame, data, offset, size)

    // ---- decoder ----

    override fun needKeyFrame() = client.sendVideo(Message(Protocol.VIDEO_NEED_KEY_FRAME))

    override fun shown(frameId: Long, decodedUs: Long, shownUs: Long) {
        client.sendVideo(Message(Protocol.VIDEO_SHOWN).i64(frameId).i64(decodedUs).i64(shownUs))
        // The last picture may appear just after the game stopped.
        if (showingVideo || game.play == PlayState.EDITING) return
        showingVideo = true
        runOnUiThread { if (showingVideo) status.visibility = View.GONE }
    }

    override fun surfaceCreated(holder: SurfaceHolder) = decoder.setSurface(holder.surface)

    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) = Unit

    override fun surfaceDestroyed(holder: SurfaceHolder) = decoder.clearSurface()

    companion object {
        private const val BEGAN = 1
        private const val MOVED = 2
        private const val ENDED = 3
        private const val CANCELED = 4
        private const val STALL_NOTICE_MS = 1000
    }
}
