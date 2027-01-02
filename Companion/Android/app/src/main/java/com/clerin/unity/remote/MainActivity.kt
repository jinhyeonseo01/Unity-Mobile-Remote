package com.clerin.unity.remote

import android.annotation.SuppressLint
import android.app.Activity
import android.content.res.Configuration
import android.graphics.Color
import android.media.AudioManager
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.view.Gravity
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.widget.FrameLayout
import android.window.OnBackInvokedDispatcher
import java.nio.ByteBuffer

/** Connects the parts of the app: what the editor sends goes to the screen, what the phone notices to the editor. */
class MainActivity : Activity(), RemoteClient.Listener, VideoDecoder.Events, SurfaceHolder.Callback {
    private val client = RemoteClient(this)
    private val screen = PhoneScreen(this)
    private val decoder = VideoDecoder(this) { screen.refreshPeriodNs }
    private val backPresses = BackPresses()
    private val wifiLatency = WifiLatency.forPhone(this)
    private lateinit var settings: PhoneSettings
    private lateinit var sensors: SensorSender
    private lateinit var location: LocationSender
    private lateinit var sound: SoundPlayer

    private lateinit var root: FrameLayout
    private lateinit var video: SurfaceView
    private lateinit var status: StatusView
    private lateinit var notice: NoticeView
    private lateinit var keyboard: KeyboardBar

    private var videoWidth = 0
    private var videoHeight = 0
    @Volatile private var showingVideo = false
    @Volatile private var game = GameState(PlayState.EDITING, 0, 0, "", "")
    /** Null until the first layout. */
    @Volatile private var device: DeviceInfo? = null

    // ---- lifecycle ----

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        sensors = SensorSender(this, client::send)
        location = LocationSender(this, client::send) { sensors.compass.declination = it }
        sound = SoundPlayer(getSystemService(AudioManager::class.java), client::sendSound)
        volumeControlStream = AudioManager.STREAM_MUSIC
        settings = PhoneSettings(this) {
            client.send(settings.message())
            runOnUiThread(status::updateChecks)
        }
        @Suppress("DEPRECATION")
        window.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        buildViews()
        goFullScreen()
        screen.requestFastestDisplay()
        if (Build.VERSION.SDK_INT >= 33) onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, ::goBack)
    }

    @Deprecated("Replaced by the dispatcher on Android 13")
    override fun onBackPressed() = goBack()

    /** Belongs to the game while it plays, as in a build, except for the last of three quick presses. */
    private fun goBack() {
        if (!showingVideo) {
            moveTaskToBack(true)
            return
        }
        if (backPresses.press(SystemClock.uptimeMillis())) {
            quit()
            return
        }
        client.send(AppMessages.back())
        showNotice()
    }

    /** Disconnects without saying that the app was left, so the game goes on in the editor instead of pausing. */
    private fun quit() {
        client.stop()
        finishAndRemoveTask()
    }

    override fun onConfigurationChanged(config: Configuration) {
        super.onConfigurationChanged(config)
        client.send(settings.message()) // perhaps the language
    }

    override fun onStart() {
        super.onStart()
        settings.start()
        showWaiting() // again after a stop: the language may be another one now
        // The first layout reports the screen; the client needs it before it connects.
        root.post {
            updateScreen()
            if (!isFinishing) client.start()
        }
        root.post(updateNotice)
    }

    override fun onResume() {
        super.onResume()
        wifiLatency.update(resumed = true)
    }

    override fun onPause() {
        wifiLatency.update(resumed = false)
        super.onPause()
    }

    override fun onStop() {
        super.onStop()
        settings.stop()
        root.removeCallbacks(updateNotice)
        // The editor pauses the game until the app connects again.
        client.send(AppMessages.appState(left = true))
        client.stop()
        sensors.request(SensorRequest.NONE)
        location.request(SensorRequest.NONE)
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

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        location.permissionAnswered()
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
        status = StatusView(this, screen, settings)
        notice = NoticeView(this)
        keyboard = KeyboardBar(this, client::send)
        val fill = FrameLayout.LayoutParams.MATCH_PARENT
        val wrap = FrameLayout.LayoutParams.WRAP_CONTENT
        root = FrameLayout(this).apply {
            setBackgroundColor(Color.BLACK)
            addView(video, FrameLayout.LayoutParams(fill, fill, Gravity.CENTER))
            addView(status, FrameLayout.LayoutParams(fill, fill))
            addView(notice, FrameLayout.LayoutParams(wrap, wrap, Gravity.TOP or Gravity.CENTER_HORIZONTAL).apply {
                topMargin = (56 * resources.displayMetrics.density).toInt()
            })
            addView(keyboard, FrameLayout.LayoutParams(fill, wrap, Gravity.BOTTOM))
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

    /** Largest centered rectangle with the video's shape. */
    private fun fitVideo() {
        if (videoWidth == 0 || root.width == 0) return
        val unused = screen.unused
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

    private fun showStatus(title: String, detail: String) {
        status.show(title, detail)
        showingVideo = false
    }

    private val updateNotice = object : Runnable {
        override fun run() {
            showNotice()
            root.postDelayed(this, 200)
        }
    }

    private fun showNotice() = notice.show(
        when {
            !showingVideo -> null
            backPresses.isLastWarning(SystemClock.uptimeMillis()) -> R.string.back_to_close
            game.play == PlayState.PAUSED -> R.string.paused
            client.editorStalledMs() > STALL_NOTICE_MS -> R.string.editor_busy
            game.viewHidden -> R.string.view_hidden
            else -> null
        }
    )

    private fun showWaiting() {
        wifiLatency.update(game = null, streaming = false)
        keyboard.hide()
        showStatus(getString(R.string.waiting), getString(R.string.waiting_detail))
    }

    // ---- what the phone notices ----

    override fun introduction() = listOfNotNull(device?.let(AppMessages::deviceInfo), settings.message(), location.message())

    private val availableSensors by lazy { sensors.available or if (location.isAvailable) 1 shl Protocol.SENSOR_LOCATION else 0 }

    private fun updateScreen() {
        sensors.compass.screenRotation = screen.rotation
        val now = screen.read(root, game.insideSafeArea, availableSensors)
        val unused = screen.unused
        root.setPadding(unused.left, unused.top, unused.right, unused.bottom)
        if (now == device) return
        device = now
        client.send(AppMessages.deviceInfo(now))
    }

    private fun sendTouch(view: View, event: MotionEvent) {
        val phase = when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                // Deliver every sample at once instead of once per display refresh.
                view.requestUnbufferedDispatch(event)
                Touch.BEGAN
            }
            MotionEvent.ACTION_POINTER_DOWN -> Touch.BEGAN
            MotionEvent.ACTION_MOVE -> Touch.MOVED
            MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> Touch.ENDED
            MotionEvent.ACTION_CANCEL -> Touch.CANCELED
            else -> return
        }
        val all = phase == Touch.MOVED || phase == Touch.CANCELED
        val changed = if (all) 0 until event.pointerCount else event.actionIndex..event.actionIndex
        // eventTime and System.nanoTime count from the same moment.
        client.send(AppMessages.touches(event.eventTime * 1000, changed.map {
            Touch(event.getPointerId(it), phase, event.getX(it) / view.width, event.getY(it) / view.height,
                event.getPressure(it), event.getTouchMajor(it) / 2 / view.width)
        }))
    }

    // ---- what the editor sends (background threads) ----

    override fun disconnected() = runOnUiThread { showWaiting() }

    override fun incompatible(appOutdated: Boolean) = runOnUiThread {
        if (appOutdated) showStatus(getString(R.string.app_outdated), getString(R.string.app_outdated_detail))
        else showStatus(getString(R.string.editor_outdated), getString(R.string.editor_outdated_detail))
    }

    override fun state(state: GameState) = runOnUiThread {
        screen.allowOrientations(state.orientations, state.ignoresRotationLock)
        game = state
        wifiLatency.update(game = state)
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

    override fun keyboard(field: GameField?) = runOnUiThread { if (field == null) keyboard.hide() else keyboard.show(field) }

    override fun sensors(request: SensorRequest) = runOnUiThread {
        sensors.request(request)
        location.request(request)
    }

    override fun videoSize(width: Int, height: Int) {
        decoder.configure(width, height)
        runOnUiThread {
            wifiLatency.update(streaming = true)
            videoWidth = width
            videoHeight = height
            fitVideo()
        }
    }

    override fun videoFrame(frameId: Long, captureUs: Long, keyFrame: Boolean, data: ByteArray, offset: Int, size: Int) =
        decoder.decode(frameId, captureUs, keyFrame, data, offset, size)

    override fun videoEnded() {
        runOnUiThread { wifiLatency.update(streaming = false) }
        decoder.stop()
    }

    override fun sound(mixedUs: Long, sampleRate: Int, data: ByteBuffer) = sound.play(mixedUs, sampleRate, data)

    override fun soundEnded() = sound.stop()

    // ---- decoder ----

    override fun needKeyFrame() = client.sendVideo(AppMessages.needKeyFrame())

    override fun shown(frameId: Long, decodedUs: Long, shownUs: Long) {
        client.sendVideo(AppMessages.videoShown(frameId, decodedUs, shownUs))
        // The last picture may appear just after the game stopped.
        if (showingVideo || game.play == PlayState.EDITING) return
        showingVideo = true
        runOnUiThread { if (showingVideo) status.visibility = View.GONE }
    }

    override fun surfaceCreated(holder: SurfaceHolder) = decoder.setSurface(holder.surface)

    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) = Unit

    override fun surfaceDestroyed(holder: SurfaceHolder) = decoder.clearSurface()

    private companion object {
        const val STALL_NOTICE_MS = 1000
    }
}
