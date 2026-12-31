package com.clerin.unity.remote.companion.rtc

import android.os.Handler
import android.os.Looper
import android.view.View
import androidx.appcompat.app.AppCompatActivity
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.webrtc.RendererCommon
import org.webrtc.SurfaceViewRenderer
import java.util.concurrent.TimeUnit

@RunWith(RobolectricTestRunner::class)
class RtcRendererLayoutControllerRobolectricTests {
    @Test
    fun bindRenderer_appliesInitialFitBaselineOnce() {
        val harness = createHarness()

        harness.controller.bindRenderer(harness.renderer)

        assertEquals(listOf(RendererCommon.ScalingType.SCALE_ASPECT_FIT), harness.callbacks.scalingTypes)
        assertEquals(listOf("fit"), harness.callbacks.layoutStatusTokens)
    }

    @Test
    fun nearMatchFullscreenFrame_entersSettlingFitThenPromotesToFill() {
        val harness = createHarness()
        harness.controller.bindRenderer(harness.renderer)
        harness.callbacks.clear()

        harness.controller.setFullscreenRenderProfile(true)
        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1910, rotatedHeight = 1080)
        shadowOf(Looper.getMainLooper()).idle()

        assertEquals(listOf("settling_fit"), harness.callbacks.layoutStatusTokens)
        assertTrue(harness.callbacks.scalingTypes.isEmpty())

        shadowOf(Looper.getMainLooper()).idleFor(250, TimeUnit.MILLISECONDS)

        assertEquals(listOf("settling_fit", "fill"), harness.callbacks.layoutStatusTokens)
        assertEquals(listOf(RendererCommon.ScalingType.SCALE_ASPECT_FILL), harness.callbacks.scalingTypes)
    }

    @Test
    fun mismatchFrame_cancelsPendingFillAndDoesNotReapplyFillLater() {
        val harness = createHarness()
        harness.controller.bindRenderer(harness.renderer)
        harness.controller.setFullscreenRenderProfile(true)
        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1910, rotatedHeight = 1080)
        shadowOf(Looper.getMainLooper()).idle()
        harness.callbacks.clear()

        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1080, rotatedHeight = 1920)
        shadowOf(Looper.getMainLooper()).idle()

        assertEquals(listOf("fit"), harness.callbacks.layoutStatusTokens)
        assertTrue(harness.callbacks.scalingTypes.isEmpty())

        shadowOf(Looper.getMainLooper()).idleFor(300, TimeUnit.MILLISECONDS)

        assertEquals(listOf("fit"), harness.callbacks.layoutStatusTokens)
        assertTrue(harness.callbacks.scalingTypes.isEmpty())
    }

    @Test
    fun repeatedFrameDimensions_doNotReemitLayoutChanges() {
        val harness = createHarness()
        harness.controller.bindRenderer(harness.renderer)
        harness.controller.setFullscreenRenderProfile(true)
        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1910, rotatedHeight = 1080)
        shadowOf(Looper.getMainLooper()).idle()
        harness.callbacks.clear()

        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1910, rotatedHeight = 1080)
        shadowOf(Looper.getMainLooper()).idle()

        assertTrue(harness.callbacks.scalingTypes.isEmpty())
        assertTrue(harness.callbacks.layoutStatusTokens.isEmpty())
    }

    @Test
    fun disablingFullscreenAfterFill_restoresFit() {
        val harness = createHarness()
        harness.controller.bindRenderer(harness.renderer)
        harness.controller.setFullscreenRenderProfile(true)
        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1910, rotatedHeight = 1080)
        shadowOf(Looper.getMainLooper()).idle()
        shadowOf(Looper.getMainLooper()).idleFor(250, TimeUnit.MILLISECONDS)
        harness.callbacks.clear()

        harness.controller.setFullscreenRenderProfile(false)

        assertEquals(listOf(RendererCommon.ScalingType.SCALE_ASPECT_FIT), harness.callbacks.scalingTypes)
        assertEquals(listOf("fit"), harness.callbacks.layoutStatusTokens)
    }

    @Test
    fun clearRenderer_cancelsPendingSettledReapply() {
        val harness = createHarness()
        harness.controller.bindRenderer(harness.renderer)
        harness.controller.setFullscreenRenderProfile(true)
        harness.controller.onFrameDimensionsChanged(rotatedWidth = 1910, rotatedHeight = 1080)
        shadowOf(Looper.getMainLooper()).idle()
        harness.callbacks.clear()

        harness.controller.clearRenderer()
        shadowOf(Looper.getMainLooper()).idleFor(300, TimeUnit.MILLISECONDS)

        assertTrue(harness.callbacks.scalingTypes.isEmpty())
        assertTrue(harness.callbacks.layoutStatusTokens.isEmpty())
    }

    private fun createHarness(): LayoutHarness {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val renderer = SurfaceViewRenderer(activity)
        layoutView(renderer, width = 1920, height = 1080)
        val callbacks = TestCallbacks()
        return LayoutHarness(
            controller = RtcRendererLayoutController(
                mainHandler = Handler(Looper.getMainLooper()),
                callbacks = callbacks
            ),
            renderer = renderer,
            callbacks = callbacks
        )
    }

    private fun layoutView(view: View, width: Int, height: Int) {
        val widthSpec = View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY)
        val heightSpec = View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY)
        view.measure(widthSpec, heightSpec)
        view.layout(0, 0, width, height)
    }

    private data class LayoutHarness(
        val controller: RtcRendererLayoutController,
        val renderer: SurfaceViewRenderer,
        val callbacks: TestCallbacks
    )

    private class TestCallbacks : RtcRendererLayoutController.Callbacks {
        val scalingTypes = mutableListOf<RendererCommon.ScalingType>()
        val layoutStatusTokens = mutableListOf<String>()

        override fun onScalingTypeChanged(scalingType: RendererCommon.ScalingType) {
            scalingTypes += scalingType
        }

        override fun onLayoutStatusTokenChanged(statusToken: String) {
            layoutStatusTokens += statusToken
        }

        fun clear() {
            scalingTypes.clear()
            layoutStatusTokens.clear()
        }
    }
}
