package com.clerin.unity.remote

import android.app.Activity
import android.app.ActivityManager
import android.content.pm.ActivityInfo
import android.graphics.Path
import android.graphics.PathMeasure
import android.graphics.Rect
import android.os.Build
import android.util.DisplayMetrics
import android.view.RoundedCorner
import android.view.Surface
import android.view.View

/** The part of the screen that belongs to the game, and how the editor has to imitate it. */
@Suppress("DEPRECATION") // the replacements need Android 11
class PhoneScreen(private val activity: Activity) {
    private val display get() = activity.windowManager.defaultDisplay
    private val memoryMb by lazy {
        val memory = ActivityManager.MemoryInfo().also(activity.getSystemService(ActivityManager::class.java)::getMemoryInfo)
        (memory.totalMem / (1024 * 1024)).toInt()
    }

    /** One of Surface.ROTATION_... */
    val rotation get() = display.rotation

    /** How long the display shows one picture, in nanoseconds. Read by the decoder's thread. */
    @Volatile var refreshPeriodNs = 16_666_667L
        private set

    /** Beside the camera cutout, when the game does not draw there. */
    var unused = Edges.NONE
        private set

    /** Applies to this window only: a decoded picture waits for at most one short refresh. */
    fun requestFastestDisplay() {
        val current = display.mode
        val fastest = display.supportedModes
            .filter { it.physicalWidth == current.physicalWidth && it.physicalHeight == current.physicalHeight }
            .maxByOrNull { it.refreshRate } ?: return
        activity.window.attributes = activity.window.attributes.apply { preferredDisplayModeId = fastest.modeId }
        refreshPeriodNs = (1e9 / fastest.refreshRate).toLong()
    }

    /** Describes the screen as it is now. [root] covers all of it. */
    fun read(root: View, insideSafeArea: Boolean, sensors: Int): DeviceInfo {
        val metrics = DisplayMetrics().also(display::getRealMetrics)
        val width = if (root.width > 0) root.width else metrics.widthPixels
        val height = if (root.height > 0) root.height else metrics.heightPixels
        val cutout = if (Build.VERSION.SDK_INT >= 28) root.rootWindowInsets?.displayCutout else null
        val insets = if (Build.VERSION.SDK_INT >= 28 && cutout != null)
            Edges(cutout.safeInsetLeft, cutout.safeInsetTop, cutout.safeInsetRight, cutout.safeInsetBottom) else Edges.NONE
        val cutouts = if (Build.VERSION.SDK_INT >= 28 && cutout != null) cutout.boundingRects.map(::edges) else emptyList()
        // A game that stays inside sees a smaller screen without a cutout.
        unused = if (insideSafeArea) insets else Edges.NONE
        val gameWidth = width - unused.left - unused.right
        val gameHeight = height - unused.top - unused.bottom
        return DeviceInfo(
            width = gameWidth,
            height = gameHeight,
            dpi = (metrics.xdpi + metrics.ydpi) / 2,
            refreshRate = display.supportedModes.maxOf { it.refreshRate },
            rotation = when (display.rotation) {
                Surface.ROTATION_90 -> 1
                Surface.ROTATION_180 -> 2
                Surface.ROTATION_270 -> 3
                else -> 0
            },
            insets = if (insideSafeArea) Edges.NONE else insets,
            cutouts = if (insideSafeArea) emptyList() else cutouts,
            manufacturer = Build.MANUFACTURER,
            model = Build.MODEL,
            os = "Android OS ${Build.VERSION.RELEASE} / API-${Build.VERSION.SDK_INT}",
            memoryMb = memoryMb,
            decoder = PhoneDecoder.best?.name ?: "",
            lowLatency = PhoneDecoder.hasLowLatency,
            decoderFps = PhoneDecoder.maxFps(gameWidth, gameHeight),
            sensors = sensors,
            processor = PhoneProcessor.info,
            cornerRadius = cornerRadius(root),
            cutoutShapes = if (Build.VERSION.SDK_INT >= 31 && !insideSafeArea) outlines(cutout?.cutoutPath) else emptyList(),
        )
    }

    private fun outlines(path: Path?): List<List<Float>> {
        val result = mutableListOf<List<Float>>()
        val measure = PathMeasure(path ?: return result, true)
        val point = FloatArray(2)
        do {
            if (measure.length < 1) continue
            val count = (measure.length / OUTLINE_STEP).toInt().coerceIn(8, 128)
            result += (0 until count).flatMap {
                measure.getPosTan(measure.length * it / count, point, null)
                point.asList().toList()
            }
        } while (measure.nextContour() && result.size < 8)
        return result
    }

    private fun cornerRadius(root: View): Int {
        val insets = root.rootWindowInsets
        if (Build.VERSION.SDK_INT < 31 || insets == null)
            return -1
        // Null for a corner that is not round.
        return (RoundedCorner.POSITION_TOP_LEFT..RoundedCorner.POSITION_BOTTOM_LEFT).maxOf { insets.getRoundedCorner(it)?.radius ?: 0 }
    }

    private fun edges(r: Rect) = Edges(r.left, r.top, r.right, r.bottom)

    /**
     * Lets the phone turn the way the game does. Bits: portrait, upside down, landscape left, landscape right.
     * Like a build, it respects that the user locked the rotation, unless the project says otherwise.
     */
    fun allowOrientations(allowed: Int, ignoreLock: Boolean) {
        activity.requestedOrientation = when (allowed) {
            1 -> ActivityInfo.SCREEN_ORIENTATION_PORTRAIT
            2 -> ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT
            4 -> ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
            8 -> ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE
            1 or 2 -> if (ignoreLock) ActivityInfo.SCREEN_ORIENTATION_SENSOR_PORTRAIT else ActivityInfo.SCREEN_ORIENTATION_USER_PORTRAIT
            4 or 8 -> if (ignoreLock) ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE else ActivityInfo.SCREEN_ORIENTATION_USER_LANDSCAPE
            1 or 4 or 8 -> if (ignoreLock) ActivityInfo.SCREEN_ORIENTATION_SENSOR else ActivityInfo.SCREEN_ORIENTATION_USER
            else -> if (ignoreLock) ActivityInfo.SCREEN_ORIENTATION_FULL_SENSOR else ActivityInfo.SCREEN_ORIENTATION_FULL_USER
        }
    }

    private companion object {
        /** Distance of the points on a cutout's outline, in pixels. */
        const val OUTLINE_STEP = 3
    }
}
