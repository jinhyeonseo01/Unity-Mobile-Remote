package com.clerin.unity.remote.companion.rtc

import android.os.Handler
import android.os.SystemClock
import kotlin.math.abs
import kotlin.math.max
import org.webrtc.RendererCommon
import org.webrtc.SurfaceViewRenderer

internal enum class RtcVideoLayoutMode(
    val statusToken: String,
    val scalingType: RendererCommon.ScalingType
) {
    FIT("fit", RendererCommon.ScalingType.SCALE_ASPECT_FIT),
    FILL("fill", RendererCommon.ScalingType.SCALE_ASPECT_FILL)
}

internal object RtcVideoLayoutPolicy {
    fun resolve(
        fullscreenRenderProfileEnabled: Boolean,
        rendererWidth: Int,
        rendererHeight: Int,
        frameWidth: Int,
        frameHeight: Int,
        fullscreenFillAspectTolerance: Float
    ): RtcVideoLayoutMode {
        if (!fullscreenRenderProfileEnabled) {
            return RtcVideoLayoutMode.FIT
        }

        if (rendererWidth <= 0 || rendererHeight <= 0 || frameWidth <= 0 || frameHeight <= 0) {
            return RtcVideoLayoutMode.FIT
        }

        val rendererAspect = rendererWidth.toFloat() / rendererHeight.toFloat()
        val frameAspect = frameWidth.toFloat() / frameHeight.toFloat()
        val delta = abs(rendererAspect - frameAspect) / max(rendererAspect, frameAspect)
        return if (delta <= fullscreenFillAspectTolerance) {
            RtcVideoLayoutMode.FILL
        } else {
            RtcVideoLayoutMode.FIT
        }
    }
}

internal data class RtcVideoLayoutDecision(
    val mode: RtcVideoLayoutMode,
    val statusToken: String,
    val settled: Boolean,
    val retryDelayMs: Long = 0L
)

internal class RtcVideoLayoutSettler(
    private val fullscreenFillSettleMs: Long
) {
    private var pendingFillSignature: String? = null
    private var pendingFillSinceRealtimeMs = 0L

    fun reset() {
        pendingFillSignature = null
        pendingFillSinceRealtimeMs = 0L
    }

    fun resolve(
        nowRealtimeMs: Long,
        fullscreenRenderProfileEnabled: Boolean,
        rendererWidth: Int,
        rendererHeight: Int,
        frameWidth: Int,
        frameHeight: Int,
        rawLayoutMode: RtcVideoLayoutMode
    ): RtcVideoLayoutDecision {
        if (rawLayoutMode != RtcVideoLayoutMode.FILL ||
            !fullscreenRenderProfileEnabled ||
            rendererWidth <= 0 ||
            rendererHeight <= 0 ||
            frameWidth <= 0 ||
            frameHeight <= 0
        ) {
            reset()
            return RtcVideoLayoutDecision(
                mode = RtcVideoLayoutMode.FIT,
                statusToken = RtcVideoLayoutMode.FIT.statusToken,
                settled = true
            )
        }

        val signature = "$rendererWidth:$rendererHeight:$frameWidth:$frameHeight"
        if (pendingFillSignature != signature) {
            pendingFillSignature = signature
            pendingFillSinceRealtimeMs = nowRealtimeMs
        }

        val elapsedMs = (nowRealtimeMs - pendingFillSinceRealtimeMs).coerceAtLeast(0L)
        if (elapsedMs >= fullscreenFillSettleMs) {
            return RtcVideoLayoutDecision(
                mode = RtcVideoLayoutMode.FILL,
                statusToken = RtcVideoLayoutMode.FILL.statusToken,
                settled = true
            )
        }

        return RtcVideoLayoutDecision(
            mode = RtcVideoLayoutMode.FIT,
            statusToken = "settling_fit",
            settled = false,
            retryDelayMs = (fullscreenFillSettleMs - elapsedMs).coerceAtLeast(1L)
        )
    }
}

internal class RtcRendererLayoutController(
    private val mainHandler: Handler,
    private val callbacks: Callbacks,
    private val config: Config = Config(),
    private val nowRealtimeMsProvider: () -> Long = SystemClock::elapsedRealtime
) {
    internal data class Config(
        val fullscreenFillAspectTolerance: Float = 0.03f,
        val fullscreenFillSettleMs: Long = 220L
    )

    internal interface Callbacks {
        fun onScalingTypeChanged(scalingType: RendererCommon.ScalingType)
        fun onLayoutStatusTokenChanged(statusToken: String)
    }

    private var renderer: SurfaceViewRenderer? = null
    private var fullscreenRenderProfileEnabled = false
    private var lastFrameWidth = 0
    private var lastFrameHeight = 0
    private var appliedLayoutStatusToken: String? = null
    private var appliedScalingType: RendererCommon.ScalingType? = null
    private val layoutSettler = RtcVideoLayoutSettler(config.fullscreenFillSettleMs)
    private val reapplySettledLayoutRunnable = Runnable {
        renderer?.let(::applyRendererProfile)
    }

    fun bindRenderer(renderer: SurfaceViewRenderer) {
        this.renderer = renderer
        applyRendererProfile(renderer)
    }

    fun clearRenderer() {
        renderer = null
        lastFrameWidth = 0
        lastFrameHeight = 0
        appliedLayoutStatusToken = null
        appliedScalingType = null
        resetPendingFillLayout()
    }

    fun setFullscreenRenderProfile(enabled: Boolean) {
        if (fullscreenRenderProfileEnabled == enabled) {
            return
        }

        fullscreenRenderProfileEnabled = enabled
        resetPendingFillLayout()
        renderer?.let(::applyRendererProfile)
    }

    fun onFrameDimensionsChanged(rotatedWidth: Int, rotatedHeight: Int) {
        if (rotatedWidth <= 0 || rotatedHeight <= 0) {
            return
        }

        if (lastFrameWidth == rotatedWidth && lastFrameHeight == rotatedHeight) {
            return
        }

        lastFrameWidth = rotatedWidth
        lastFrameHeight = rotatedHeight
        resetPendingFillLayout()
        mainHandler.post {
            renderer?.let(::applyRendererProfile)
        }
    }

    private fun applyRendererProfile(renderer: SurfaceViewRenderer) {
        renderer.setEnableHardwareScaler(true)
        val layoutDecision = resolveLayoutDecision(renderer)
        val scalingType = layoutDecision.mode.scalingType
        val layoutStatusChanged = appliedLayoutStatusToken != layoutDecision.statusToken
        val scalingTypeChanged = appliedScalingType != scalingType
        if (!layoutStatusChanged && !scalingTypeChanged) {
            scheduleSettledLayoutReapplyIfNeeded(layoutDecision)
            return
        }

        if (scalingTypeChanged) {
            renderer.setScalingType(scalingType)
            appliedScalingType = scalingType
            callbacks.onScalingTypeChanged(scalingType)
        }
        if (layoutStatusChanged) {
            appliedLayoutStatusToken = layoutDecision.statusToken
            callbacks.onLayoutStatusTokenChanged(layoutDecision.statusToken)
        }
        scheduleSettledLayoutReapplyIfNeeded(layoutDecision)
    }

    private fun resolveLayoutDecision(renderer: SurfaceViewRenderer): RtcVideoLayoutDecision {
        val rawLayoutMode = RtcVideoLayoutPolicy.resolve(
            fullscreenRenderProfileEnabled = fullscreenRenderProfileEnabled,
            rendererWidth = renderer.width,
            rendererHeight = renderer.height,
            frameWidth = lastFrameWidth,
            frameHeight = lastFrameHeight,
            fullscreenFillAspectTolerance = config.fullscreenFillAspectTolerance
        )
        return layoutSettler.resolve(
            nowRealtimeMs = nowRealtimeMsProvider(),
            fullscreenRenderProfileEnabled = fullscreenRenderProfileEnabled,
            rendererWidth = renderer.width,
            rendererHeight = renderer.height,
            frameWidth = lastFrameWidth,
            frameHeight = lastFrameHeight,
            rawLayoutMode = rawLayoutMode
        )
    }

    private fun scheduleSettledLayoutReapplyIfNeeded(layoutDecision: RtcVideoLayoutDecision) {
        mainHandler.removeCallbacks(reapplySettledLayoutRunnable)
        if (!layoutDecision.settled && layoutDecision.retryDelayMs > 0L) {
            mainHandler.postDelayed(reapplySettledLayoutRunnable, layoutDecision.retryDelayMs)
        }
    }

    private fun resetPendingFillLayout() {
        layoutSettler.reset()
        mainHandler.removeCallbacks(reapplySettledLayoutRunnable)
    }
}
