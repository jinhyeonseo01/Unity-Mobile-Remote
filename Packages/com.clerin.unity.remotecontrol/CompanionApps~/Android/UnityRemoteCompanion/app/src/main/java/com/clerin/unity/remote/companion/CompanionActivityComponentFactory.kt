package com.clerin.unity.remote.companion

import android.content.Context
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.LinearLayout
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.input.CompanionInputEventBridge
import com.clerin.unity.remote.companion.input.CompanionInputDispatcher
import com.clerin.unity.remote.companion.input.CompanionInputPolicy
import com.clerin.unity.remote.companion.input.InputCaptureView
import com.clerin.unity.remote.companion.protocol.ControlMessage
import com.clerin.unity.remote.companion.session.CompanionControlMessageRouter
import com.clerin.unity.remote.companion.session.CompanionControlRouteController
import com.clerin.unity.remote.companion.session.CompanionSessionRuntime
import com.clerin.unity.remote.companion.session.CompanionStandbyLoop
import com.clerin.unity.remote.companion.ui.CompanionFloatingAnchorController
import com.clerin.unity.remote.companion.ui.CompanionFullscreenController
import com.clerin.unity.remote.companion.ui.QuickActionOverlayController
import kotlinx.coroutines.CoroutineScope
import org.webrtc.SurfaceViewRenderer

internal data class CompanionVideoLayers(
    val renderView: SurfaceViewRenderer,
    val touchOverlay: InputCaptureView,
    val overlayLayer: FrameLayout
)

internal data class CompanionOverlayUiComponents(
    val quickActionOverlayController: QuickActionOverlayController,
    val floatingAnchorController: CompanionFloatingAnchorController,
    val fullscreenController: CompanionFullscreenController,
    val inputEventBridge: CompanionInputEventBridge
)

internal object CompanionActivityComponentFactory {
    fun attachVideoLayers(
        activity: AppCompatActivity,
        videoContainer: FrameLayout,
        onRenderViewLayoutChanged: () -> Unit
    ): CompanionVideoLayers {
        val renderView = SurfaceViewRenderer(activity).apply {
            addOnLayoutChangeListener { _, _, _, _, _, _, _, _, _ ->
                onRenderViewLayoutChanged()
            }
        }
        val touchOverlay = InputCaptureView(activity).apply {
            layoutParams = FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT
            )
        }
        val overlayLayer = FrameLayout(activity).apply {
            layoutParams = FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT
            )
            clipChildren = false
            clipToPadding = false
        }

        videoContainer.addView(
            renderView,
            FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT
            )
        )
        videoContainer.addView(touchOverlay)
        videoContainer.addView(overlayLayer)

        return CompanionVideoLayers(
            renderView = renderView,
            touchOverlay = touchOverlay,
            overlayLayer = overlayLayer
        )
    }

    fun createSessionRuntime(
        activity: AppCompatActivity,
        appContext: Context,
        scope: CoroutineScope,
        renderView: SurfaceViewRenderer,
        inputDispatcher: CompanionInputDispatcher,
        statusText: CompanionStatusText,
        sendControl: (ControlMessage) -> Boolean,
        updateStatus: (String) -> Unit,
        onRtcStatus: (String, String) -> Unit,
        onPerformanceOverlayChanged: () -> Unit,
        onRuntimeThrowable: (String, Throwable) -> Unit
    ): CompanionSessionRuntime {
        val sendControlCallback = sendControl
        val updateStatusCallback = updateStatus
        val rtcStatusCallback = onRtcStatus
        val performanceOverlayChangedCallback = onPerformanceOverlayChanged
        val runtimeThrowableCallback = onRuntimeThrowable
        return CompanionSessionRuntime(
            activity = activity,
            appContext = appContext,
            scope = scope,
            renderView = renderView,
            inputDispatcher = inputDispatcher,
            statusText = statusText,
            callbacks = object : CompanionSessionRuntime.Callbacks {
                override fun sendControl(message: ControlMessage): Boolean = sendControlCallback(message)

                override fun updateStatus(message: String) = updateStatusCallback(message)

                override fun onRtcStatus(rawStatus: String, displayStatusText: String) {
                    rtcStatusCallback(rawStatus, displayStatusText)
                }

                override fun onPerformanceOverlayChanged() = performanceOverlayChangedCallback()

                override fun onRuntimeThrowable(scope: String, throwable: Throwable) {
                    runtimeThrowableCallback(scope, throwable)
                }
            }
        )
    }

    fun createControlRouteController(
        scope: CoroutineScope,
        statusText: CompanionStatusText,
        onControlMessage: (ControlMessage) -> Unit,
        updateStatus: (String) -> Unit,
        logVerbose: (String) -> Unit,
        onRuntimeThrowable: (String, Throwable) -> Unit,
        buildHelloMessage: (String) -> ControlMessage,
        resolveStableDeviceId: () -> String,
        hasActiveRtcSession: () -> Boolean,
        resetSessionRuntime: (Boolean) -> Unit,
        activeSessionId: () -> String?,
        pairingToken: () -> String?,
        onHandshakeTimeout: (HostEndpoint, String) -> Unit
    ): CompanionControlRouteController {
        val controlMessageCallback = onControlMessage
        val updateStatusCallback = updateStatus
        val runtimeThrowableCallback = onRuntimeThrowable
        val buildHelloMessageCallback = buildHelloMessage
        val resolveStableDeviceIdCallback = resolveStableDeviceId
        val hasActiveRtcSessionCallback = hasActiveRtcSession
        val resetSessionRuntimeCallback = resetSessionRuntime
        val activeSessionIdCallback = activeSessionId
        val pairingTokenCallback = pairingToken
        val handshakeTimeoutCallback = onHandshakeTimeout
        return CompanionControlRouteController(
            scope = scope,
            statusText = statusText,
            callbacks = object : CompanionControlRouteController.Callbacks {
                override fun onControlMessage(message: ControlMessage) = controlMessageCallback(message)

                override fun onStatus(message: String) = updateStatusCallback(message)

                override fun onVerbose(message: String) = logVerbose(message)

                override fun onRuntimeThrowable(scope: String, throwable: Throwable) {
                    runtimeThrowableCallback(scope, throwable)
                }

                override fun buildHelloMessage(deviceId: String): ControlMessage {
                    return buildHelloMessageCallback(deviceId)
                }

                override fun resolveStableDeviceId(): String = resolveStableDeviceIdCallback()

                override fun hasActiveRtcSession(): Boolean = hasActiveRtcSessionCallback()

                override fun resetSessionRuntime(closeRtc: Boolean) = resetSessionRuntimeCallback(closeRtc)

                override fun activeSessionId(): String? = activeSessionIdCallback()

                override fun pairingToken(): String? = pairingTokenCallback()

                override fun onHandshakeTimeout(endpoint: HostEndpoint, reason: String) {
                    handshakeTimeoutCallback(endpoint, reason)
                }
            }
        )
    }

    fun createStandbyLoop(
        scope: CoroutineScope,
        hostFinder: com.clerin.unity.remote.companion.net.DiscoveryClient,
        statusText: CompanionStatusText,
        isControlConnectInFlight: () -> Boolean,
        hasActiveRtcSession: () -> Boolean,
        hasActiveControlClient: () -> Boolean,
        isSessionClientConnected: () -> Boolean,
        isAwaitingHostHandshake: () -> Boolean,
        isControlRouteOperational: () -> Boolean,
        activeControlEndpoint: () -> HostEndpoint?,
        connectToHost: (String, Int) -> Unit,
        updateStatus: (String) -> Unit,
        logVerbose: (String) -> Unit,
        onRuntimeThrowable: (String, Throwable) -> Unit,
        applyManualFallbackAvailability: (Boolean) -> Unit,
        updateManualHostField: (String) -> Unit,
        isManualHostBlank: () -> Boolean,
        lastKnownStandbyPort: () -> Int,
        setLastKnownStandbyPort: (Int) -> Unit,
        isFastReconnectWindow: () -> Boolean
    ): CompanionStandbyLoop {
        val isControlConnectInFlightCallback = isControlConnectInFlight
        val hasActiveRtcSessionCallback = hasActiveRtcSession
        val hasActiveControlClientCallback = hasActiveControlClient
        val isSessionClientConnectedCallback = isSessionClientConnected
        val isAwaitingHostHandshakeCallback = isAwaitingHostHandshake
        val isControlRouteOperationalCallback = isControlRouteOperational
        val activeControlEndpointCallback = activeControlEndpoint
        val connectToHostCallback = connectToHost
        val updateStatusCallback = updateStatus
        val logVerboseCallback = logVerbose
        val runtimeThrowableCallback = onRuntimeThrowable
        val applyManualFallbackAvailabilityCallback = applyManualFallbackAvailability
        val updateManualHostFieldCallback = updateManualHostField
        val isManualHostBlankCallback = isManualHostBlank
        val lastKnownStandbyPortCallback = lastKnownStandbyPort
        val setLastKnownStandbyPortCallback = setLastKnownStandbyPort
        val isFastReconnectWindowCallback = isFastReconnectWindow
        return CompanionStandbyLoop(
            scope = scope,
            hostFinder = hostFinder,
            statusText = statusText,
            callbacks = object : CompanionStandbyLoop.Callbacks {
                override fun isControlConnectInFlight(): Boolean = isControlConnectInFlightCallback()

                override fun hasActiveRtcSession(): Boolean = hasActiveRtcSessionCallback()

                override fun hasActiveControlClient(): Boolean = hasActiveControlClientCallback()

                override fun isSessionClientConnected(): Boolean = isSessionClientConnectedCallback()

                override fun isAwaitingHostHandshake(): Boolean = isAwaitingHostHandshakeCallback()

                override fun isControlRouteOperational(): Boolean = isControlRouteOperationalCallback()

                override fun activeControlEndpoint(): HostEndpoint? = activeControlEndpointCallback()

                override fun connectToHost(host: String, port: Int) = connectToHostCallback(host, port)

                override fun updateStatus(message: String) = updateStatusCallback(message)

                override fun onVerbose(message: String) = logVerboseCallback(message)

                override fun onRuntimeThrowable(scope: String, throwable: Throwable) {
                    runtimeThrowableCallback(scope, throwable)
                }

                override fun applyManualFallbackAvailability(enabled: Boolean) {
                    applyManualFallbackAvailabilityCallback(enabled)
                }

                override fun updateManualHostField(value: String) = updateManualHostFieldCallback(value)

                override fun isManualHostBlank(): Boolean = isManualHostBlankCallback()

                override fun lastKnownStandbyPort(): Int = lastKnownStandbyPortCallback()

                override fun setLastKnownStandbyPort(port: Int) = setLastKnownStandbyPortCallback(port)

                override fun isFastReconnectWindow(): Boolean = isFastReconnectWindowCallback()
            }
        )
    }

    fun createControlMessageRouter(
        onHostState: (ControlMessage) -> Unit,
        onStartSession: (ControlMessage) -> Unit,
        onLeaseGranted: (ControlMessage) -> Unit,
        onStopOrLeaseRevoked: () -> Unit,
        onOffer: (ControlMessage) -> Unit,
        onIceCandidate: (ControlMessage) -> Unit,
        onError: (ControlMessage) -> Unit,
        onUnhandled: (ControlMessage) -> Unit
    ): CompanionControlMessageRouter {
        return CompanionControlMessageRouter(
            onHostState = onHostState,
            onStartSession = onStartSession,
            onLeaseGranted = onLeaseGranted,
            onStopOrLeaseRevoked = onStopOrLeaseRevoked,
            onOffer = onOffer,
            onIceCandidate = onIceCandidate,
            onError = onError,
            onUnhandled = onUnhandled
        )
    }

    fun createOverlayUiComponents(
        activity: AppCompatActivity,
        scope: CoroutineScope,
        overlayLayer: FrameLayout,
        rootLayout: LinearLayout,
        topPanel: LinearLayout,
        videoContainer: FrameLayout,
        touchOverlay: InputCaptureView,
        inputDispatcher: CompanionInputDispatcher,
        inputPolicy: CompanionInputPolicy,
        sessionRuntime: CompanionSessionRuntime,
        statusText: CompanionStatusText,
        buildPerformanceOverlayText: () -> String,
        updateStatus: (String) -> Unit,
        applyCurrentNonFullscreenBaseline: () -> Unit,
        onFullscreenStateChanged: (Boolean) -> Unit,
        logVerbose: (String) -> Unit,
        disconnectFromQuickActions: () -> Unit,
        refreshHelloForDisplayTransition: (Long, Boolean) -> Unit,
        sendInputPayload: (ByteArray, Boolean, String) -> Unit,
        onRuntimeThrowable: (String, Throwable) -> Unit
    ): CompanionOverlayUiComponents {
        val buildPerformanceOverlayTextCallback = buildPerformanceOverlayText
        val updateStatusCallback = updateStatus
        val applyCurrentNonFullscreenBaselineCallback = applyCurrentNonFullscreenBaseline
        val fullscreenStateChangedCallback = onFullscreenStateChanged
        val logVerboseCallback = logVerbose
        val sendInputPayloadCallback = sendInputPayload
        val runtimeThrowableCallback = onRuntimeThrowable
        lateinit var floatingAnchorController: CompanionFloatingAnchorController
        lateinit var fullscreenController: CompanionFullscreenController
        lateinit var inputEventBridge: CompanionInputEventBridge

        val quickActionOverlayController = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = object : QuickActionOverlayController.Callbacks {
                override fun onResetAnchorRequested() {
                    floatingAnchorController.resetAnchorPosition()
                }

                override fun onExitFullscreenRequested() {
                    fullscreenController.exitFullscreen()
                }

                override fun onDisconnectRequested() {
                    disconnectFromQuickActions()
                }

                override fun onOverlayHiddenUntilFullscreenExit() {
                    floatingAnchorController.hide()
                    updateStatusCallback(statusText.overlayHiddenUntilExit())
                }

                override fun buildPerformanceOverlayText(): String = buildPerformanceOverlayTextCallback()
            }
        )

        floatingAnchorController = CompanionFloatingAnchorController(
            context = activity,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            callbacks = object : CompanionFloatingAnchorController.Callbacks {
                override fun isFullscreenActive(): Boolean = fullscreenController.isFullscreen()
            }
        )
        fullscreenController = CompanionFullscreenController(
            activity = activity,
            rootLayout = rootLayout,
            topPanel = topPanel,
            videoContainer = videoContainer,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            floatingAnchorController = floatingAnchorController,
            callbacks = object : CompanionFullscreenController.Callbacks {
                override fun updateStatus(message: String) = updateStatusCallback(message)

                override fun isInputReady(): Boolean = sessionRuntime.isInputChannelReady()

                override fun sendBackKeyToHost() {
                    inputEventBridge.sendBackKeyToHost()
                }

                override fun sendKeyboardFrameToHost(event: android.view.KeyEvent) {
                    inputEventBridge.sendKeyboardFrameIfReady(event)
                }

                override fun onFullscreenRenderProfileChanged(enabled: Boolean) {
                    sessionRuntime.setFullscreenRenderProfile(enabled)
                }

                override fun onFullscreenStateChanged(enabled: Boolean) {
                    fullscreenStateChangedCallback(enabled)
                }

                override fun applyCurrentNonFullscreenBaseline() {
                    applyCurrentNonFullscreenBaselineCallback()
                }

                override fun onVerbose(message: String) = logVerboseCallback(message)

                override fun onHelloRefreshRequested(delayMs: Long, sendImmediately: Boolean) {
                    refreshHelloForDisplayTransition(delayMs, sendImmediately)
                }
            }
        )
        inputEventBridge = CompanionInputEventBridge(
            inputDispatcher = inputDispatcher,
            inputPolicy = inputPolicy,
            touchOverlay = touchOverlay,
            videoContainer = videoContainer,
            callbacks = object : CompanionInputEventBridge.Callbacks {
                override fun isInputReady(): Boolean = sessionRuntime.isInputChannelReady()

                override fun sendInputPayload(payload: ByteArray, lowLatency: Boolean, scope: String) {
                    sendInputPayloadCallback(payload, lowLatency, scope)
                }

                override fun onRuntimeThrowable(scope: String, throwable: Throwable) {
                    runtimeThrowableCallback(scope, throwable)
                }
            }
        )
        inputEventBridge.bind()
        overlayLayer.post { floatingAnchorController.onOverlayLayoutChanged() }

        return CompanionOverlayUiComponents(
            quickActionOverlayController = quickActionOverlayController,
            floatingAnchorController = floatingAnchorController,
            fullscreenController = fullscreenController,
            inputEventBridge = inputEventBridge
        )
    }
}
