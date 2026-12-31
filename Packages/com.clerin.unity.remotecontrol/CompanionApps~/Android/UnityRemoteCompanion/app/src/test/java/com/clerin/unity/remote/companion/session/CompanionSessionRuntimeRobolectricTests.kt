package com.clerin.unity.remote.companion.session

import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.CompanionStatusText
import com.clerin.unity.remote.companion.TestStringResolver
import com.clerin.unity.remote.companion.input.CompanionInputDispatcher
import com.clerin.unity.remote.companion.protocol.ControlMessage
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.webrtc.SurfaceViewRenderer

@RunWith(RobolectricTestRunner::class)
class CompanionSessionRuntimeRobolectricTests {
    @Test
    fun hostStateHint_tracksRequestedBufferSeparatelyFromEffectiveBuffer() {
        val harness = createHarness()

        try {
            harness.runtime.handleHostStateMessage(
                ControlMessage(
                    type = "host_state",
                    hostState = "streaming",
                    videoBufferFrames = 2
                )
            )

            assertEquals(2, harness.runtime.hostRequestedVideoBufferFrames())
            assertEquals(0, harness.runtime.effectiveVideoBufferFrames())
            assertTrue(harness.callbacks.statusMessages.isNotEmpty())
            assertTrue(harness.callbacks.overlayRefreshCount > 0)
        } finally {
            harness.scope.cancel()
        }
    }

    @Test
    fun effectiveBufferUpdate_isVisibleAndResetClearsState() {
        val harness = createHarness()

        try {
            harness.runtime.handleEffectiveVideoBufferFramesChanged(2)

            assertEquals(2, harness.runtime.effectiveVideoBufferFrames())

            harness.runtime.reset(closeRtc = false)

            assertEquals(0, harness.runtime.hostRequestedVideoBufferFrames())
            assertEquals(0, harness.runtime.effectiveVideoBufferFrames())
            assertTrue(harness.callbacks.overlayRefreshCount >= 2)
        } finally {
            harness.scope.cancel()
        }
    }

    private fun createHarness(): RuntimeHarness {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val callbacks = TestCallbacks()
        val runtime = CompanionSessionRuntime(
            activity = activity,
            appContext = activity.applicationContext,
            scope = scope,
            renderView = SurfaceViewRenderer(activity),
            inputDispatcher = CompanionInputDispatcher(),
            statusText = CompanionStatusText(TestStringResolver()),
            callbacks = callbacks
        )
        return RuntimeHarness(
            scope = scope,
            runtime = runtime,
            callbacks = callbacks
        )
    }

    private data class RuntimeHarness(
        val scope: CoroutineScope,
        val runtime: CompanionSessionRuntime,
        val callbacks: TestCallbacks
    )

    private class TestCallbacks : CompanionSessionRuntime.Callbacks {
        val statusMessages = mutableListOf<String>()
        var overlayRefreshCount = 0

        override fun sendControl(message: ControlMessage): Boolean = true

        override fun updateStatus(message: String) {
            statusMessages += message
        }

        override fun onRtcStatus(rawStatus: String, displayStatusText: String) {
            statusMessages += rawStatus
            statusMessages += displayStatusText
        }

        override fun onPerformanceOverlayChanged() {
            overlayRefreshCount += 1
        }

        override fun onRuntimeThrowable(scope: String, throwable: Throwable) {
            throw AssertionError("Unexpected runtime throwable in $scope", throwable)
        }
    }
}
