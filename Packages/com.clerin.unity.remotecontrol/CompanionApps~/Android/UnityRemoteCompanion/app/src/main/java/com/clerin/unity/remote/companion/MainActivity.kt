package com.clerin.unity.remote.companion

import android.content.res.Configuration
import android.os.Bundle
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.input.CompanionInputEventBridge
import com.clerin.unity.remote.companion.input.CompanionInputDispatcher
import com.clerin.unity.remote.companion.input.CompanionInputPolicy
import com.clerin.unity.remote.companion.input.InputCaptureView
import com.clerin.unity.remote.companion.net.DiscoveryClient
import com.clerin.unity.remote.companion.protocol.ControlMessage
import com.clerin.unity.remote.companion.session.CompanionControlMessageRouter
import com.clerin.unity.remote.companion.session.CompanionControlRouteController
import com.clerin.unity.remote.companion.session.CompanionSessionRuntime
import com.clerin.unity.remote.companion.session.CompanionStandbyLoop
import com.clerin.unity.remote.companion.ui.CompanionFloatingAnchorController
import com.clerin.unity.remote.companion.ui.CompanionFullscreenController
import com.clerin.unity.remote.companion.ui.CompanionMainScreenLayoutController
import com.clerin.unity.remote.companion.ui.CompanionFullscreenMode
import com.clerin.unity.remote.companion.ui.QuickActionOverlayController
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.webrtc.SurfaceViewRenderer

class MainActivity : AppCompatActivity() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private val inputDispatcher = CompanionInputDispatcher()
    private val inputPolicy = CompanionInputPolicy(
        CompanionAppConfig.Input.pointerActionMove,
        CompanionAppConfig.Input.pointerActionScroll
    )

    private lateinit var rootLayout: LinearLayout
    private lateinit var topPanelScrollContainer: View
    private lateinit var topPanel: LinearLayout
    private lateinit var statusTextView: TextView
    private lateinit var manualSection: LinearLayout
    private lateinit var manualHostEdit: EditText
    private lateinit var findButton: Button
    private lateinit var advancedToggleButton: Button
    private lateinit var connectButton: Button
    private lateinit var videoContainer: FrameLayout

    private lateinit var renderView: SurfaceViewRenderer
    private lateinit var touchOverlay: InputCaptureView
    private lateinit var overlayLayer: FrameLayout
    private lateinit var inputEventBridge: CompanionInputEventBridge
    private lateinit var quickActionOverlayController: QuickActionOverlayController
    private lateinit var floatingAnchorController: CompanionFloatingAnchorController
    private lateinit var fullscreenController: CompanionFullscreenController
    private lateinit var mainScreenLayoutController: CompanionMainScreenLayoutController
    private lateinit var sessionRuntime: CompanionSessionRuntime
    private lateinit var controlRouteController: CompanionControlRouteController
    private lateinit var standbyLoop: CompanionStandbyLoop
    private lateinit var stringResolver: AndroidCompanionStringResolver
    private lateinit var statusTextCatalog: CompanionStatusText
    private lateinit var manualConnectController: CompanionManualConnectController
    private lateinit var crashSafetyNet: CompanionCrashSafetyNet
    private lateinit var helloMessageFactory: CompanionHelloMessageFactory
    private lateinit var controlMessageDispatcher: CompanionControlMessageDispatcher
    private lateinit var performanceOverlayPresenter: CompanionPerformanceOverlayPresenter
    private lateinit var activityStatusCoordinator: CompanionActivityStatusCoordinator
    private lateinit var runtimeErrorReporter: CompanionRuntimeErrorReporter

    private val hostFinder = DiscoveryClient()
    private lateinit var controlMessageRouter: CompanionControlMessageRouter
    @Volatile private var expectedDisconnectSuppressionUntilRealtimeMs = 0L

    /**
     * Initializes standby UI and binds touch/video surfaces.
     */
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        stringResolver = AndroidCompanionStringResolver(this)
        statusTextCatalog = CompanionStatusText(stringResolver)
        manualConnectController = CompanionManualConnectController(statusTextCatalog)
        helloMessageFactory = CompanionHelloMessageFactory.createForActivity(
            activity = this,
            preferredStreamingModeProvider = {
                if (::fullscreenController.isInitialized) {
                    fullscreenController.preferredStreamingMode()
                } else {
                    CompanionFullscreenMode.PORTRAIT
                }
            },
            pairingTokenProvider = {
                if (::sessionRuntime.isInitialized) {
                    sessionRuntime.pairingToken()
                } else {
                    null
                }
            }
        )
        runtimeErrorReporter = CompanionRuntimeErrorReporter(
            activeSessionIdProvider = {
                if (::sessionRuntime.isInitialized) {
                    sessionRuntime.activeSessionId()
                } else {
                    null
                }
            },
            pairingTokenProvider = {
                if (::sessionRuntime.isInitialized) {
                    sessionRuntime.pairingToken()
                } else {
                    null
                }
            },
            sendControlBestEffortNoThrow = { message ->
                if (::controlRouteController.isInitialized) {
                    controlRouteController.sendControlBestEffortNoThrow(message)
                }
            }
        )
        crashSafetyNet = CompanionCrashSafetyNet { thread, throwable ->
            try {
                Log.e(CompanionAppConfig.logTag, "Uncaught exception in thread=${thread.name}", throwable)
                runtimeErrorReporter.report(
                    scope = "uncaught",
                    throwable = throwable,
                    fatal = true,
                    threadName = thread.name
                )
                stopAutoStandbyLoop()
                shutdownSessionClient(reason = "uncaught_exception")
                resetSessionRuntime(closeRtc = true)
            } catch (_: Throwable) {
                // Ignore secondary cleanup failures during fatal shutdown.
            }
        }
        installCrashSafetyNet()
        setContentView(R.layout.activity_main)

        bindMainViews()
        mainScreenLayoutController = CompanionMainScreenLayoutController(
            rootLayout = rootLayout,
            topPanelScrollContainer = topPanelScrollContainer,
            topPanel = topPanel,
            videoContainer = videoContainer
        )
        mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        val videoLayers = CompanionActivityComponentFactory.attachVideoLayers(
            activity = this,
            videoContainer = videoContainer,
            onRenderViewLayoutChanged = {
                if (::sessionRuntime.isInitialized && ::fullscreenController.isInitialized) {
                    sessionRuntime.setFullscreenRenderProfile(fullscreenController.isFullscreen())
                }
            }
        )
        renderView = videoLayers.renderView
        touchOverlay = videoLayers.touchOverlay
        overlayLayer = videoLayers.overlayLayer
        performanceOverlayPresenter = CompanionPerformanceOverlayPresenter(
            strings = stringResolver,
            statusText = statusTextCatalog,
            hasActiveRtcSession = {
                ::sessionRuntime.isInitialized && sessionRuntime.hasActiveRtcSession()
            },
            isControlClientConnected = {
                ::controlRouteController.isInitialized &&
                    controlRouteController.sessionClient()?.isConnected() == true
            },
            isControlClientActive = {
                ::controlRouteController.isInitialized &&
                    controlRouteController.sessionClient()?.isActive() == true
            },
            resolveRouteLabel = {
                if (::controlRouteController.isInitialized) {
                    controlRouteController.activeControlEndpointLabel()
                } else {
                    null
                }
                    ?: stringResolver.resolve(R.string.label_not_available)
            },
            targetPlayoutFps = {
                if (::sessionRuntime.isInitialized) sessionRuntime.targetPlayoutFps() else 0
            },
            targetVideoBufferFrames = {
                if (::sessionRuntime.isInitialized) sessionRuntime.effectiveVideoBufferFrames() else 0
            },
            lastNetworkLatencyMs = {
                if (::sessionRuntime.isInitialized) sessionRuntime.lastNetworkLatencyMsForOverlay() else -1L
            },
            lastDownloadBytesPerSec = {
                if (::sessionRuntime.isInitialized) sessionRuntime.lastDownloadBytesPerSecForOverlay() else -1L
            },
            decodeOnlyVideoModeEnabled = {
                ::sessionRuntime.isInitialized && sessionRuntime.decodeOnlyVideoModeEnabled()
            },
            isInputChannelReady = {
                ::sessionRuntime.isInitialized && sessionRuntime.isInputChannelReady()
            },
            lastVideoDecodeTimestampMs = {
                if (::sessionRuntime.isInitialized) sessionRuntime.lastVideoDecodeTimestampMs() else 0L
            },
            lastVideoRenderTimestampMs = {
                if (::sessionRuntime.isInitialized) sessionRuntime.lastVideoRenderTimestampMs() else 0L
            }
        )
        activityStatusCoordinator = CompanionActivityStatusCoordinator(
            statusText = statusTextCatalog,
            performanceOverlayPresenter = performanceOverlayPresenter,
            isFullscreenActive = {
                ::fullscreenController.isInitialized && fullscreenController.isFullscreen()
            },
            hasActiveRtcSession = {
                ::sessionRuntime.isInitialized && sessionRuntime.hasActiveRtcSession()
            },
            standbyPhase = {
                if (::standbyLoop.isInitialized) standbyLoop.phase() else CompanionStandbyLoop.Phase.IDLE
            },
            isControlConnectInFlight = {
                ::controlRouteController.isInitialized && controlRouteController.isControlConnectInFlight()
            },
            isSessionClientConnected = {
                ::controlRouteController.isInitialized && controlRouteController.isSessionClientConnected()
            },
            isAwaitingHostHandshake = {
                ::controlRouteController.isInitialized && controlRouteController.isAwaitingHostHandshake()
            },
            isFastReconnectWindow = {
                ::controlRouteController.isInitialized && controlRouteController.isFastReconnectWindow()
            },
            postToUi = { action -> runOnUiThread(action) },
            applyStatusText = { message -> statusTextView.text = message },
            applyFullscreenConnectionPopup = { content ->
                if (::quickActionOverlayController.isInitialized) {
                    quickActionOverlayController.setFullscreenConnectionPopup(content)
                }
            },
            refreshPerformanceOverlay = {
                if (::quickActionOverlayController.isInitialized) {
                    quickActionOverlayController.refreshPerformanceOverlayIfEnabled()
                }
            },
            logRtcStatus = { rawStatus ->
                Log.d(CompanionAppConfig.logTag, "RTC status: $rawStatus")
            }
        )
        sessionRuntime = CompanionActivityComponentFactory.createSessionRuntime(
            activity = this,
            appContext = applicationContext,
            scope = scope,
            renderView = renderView,
            inputDispatcher = inputDispatcher,
            statusText = statusTextCatalog,
            sendControl = ::sendControl,
            updateStatus = ::updateStatus,
            onRtcStatus = activityStatusCoordinator::onRtcStatus,
            onPerformanceOverlayChanged = activityStatusCoordinator::onPerformanceOverlayChanged,
            onRuntimeThrowable = ::handleRuntimeThrowable
        )
        controlRouteController = CompanionActivityComponentFactory.createControlRouteController(
            scope = scope,
            statusText = statusTextCatalog,
            onControlMessage = { message -> controlMessageDispatcher.dispatch(message) },
            updateStatus = ::updateStatus,
            logVerbose = ::logVerbose,
            onRuntimeThrowable = ::handleRuntimeThrowable,
            buildHelloMessage = helloMessageFactory::buildHelloMessage,
            resolveStableDeviceId = helloMessageFactory::resolveStableDeviceId,
            hasActiveRtcSession = { sessionRuntime.hasActiveRtcSession() },
            resetSessionRuntime = ::resetSessionRuntime,
            activeSessionId = { sessionRuntime.activeSessionId() },
            pairingToken = { sessionRuntime.pairingToken() },
            onHandshakeTimeout = { endpoint, reason ->
                if (::standbyLoop.isInitialized) {
                    standbyLoop.markHandshakeTimeout(endpoint, reason)
                }
            }
        )
        standbyLoop = CompanionActivityComponentFactory.createStandbyLoop(
            scope = scope,
            hostFinder = hostFinder,
            statusText = statusTextCatalog,
            isControlConnectInFlight = { controlRouteController.isControlConnectInFlight() },
            hasActiveRtcSession = { sessionRuntime.hasActiveRtcSession() },
            hasActiveControlClient = { controlRouteController.hasActiveControlClient() },
            isSessionClientConnected = { controlRouteController.isSessionClientConnected() },
            isAwaitingHostHandshake = { controlRouteController.isAwaitingHostHandshake() },
            isControlRouteOperational = { controlRouteController.isControlRouteOperational() },
            activeControlEndpoint = { controlRouteController.activeControlEndpoint() },
            connectToHost = ::connectToHost,
            updateStatus = ::updateStatus,
            logVerbose = ::logVerbose,
            onRuntimeThrowable = ::handleRuntimeThrowable,
            applyManualFallbackAvailability = ::applyManualFallbackAvailability,
            updateManualHostField = { value -> manualHostEdit.setText(value) },
            isManualHostBlank = { manualHostEdit.text.isNullOrBlank() },
            lastKnownStandbyPort = { controlRouteController.lastKnownStandbyPort() },
            setLastKnownStandbyPort = { port -> controlRouteController.setLastKnownStandbyPort(port) },
            isFastReconnectWindow = { controlRouteController.isFastReconnectWindow() }
        )
        controlMessageRouter = CompanionActivityComponentFactory.createControlMessageRouter(
            onHostState = ::handleHostStateMessage,
            onStartSession = ::handleStartSessionMessage,
            onLeaseGranted = ::handleLeaseGrantedMessage,
            onStopOrLeaseRevoked = ::handleSessionStoppedByHost,
            onOffer = ::handleOfferMessage,
            onIceCandidate = ::handleIceCandidateMessage,
            onError = { message ->
                updateStatus(statusTextCatalog.hostError(message.error))
            },
            onUnhandled = { message ->
                logVerbose(statusTextCatalog.unhandledControlMessage(message.type))
            }
        )
        controlMessageDispatcher = CompanionControlMessageDispatcher(
            isMainThread = { Looper.myLooper() == Looper.getMainLooper() },
            runOnMainThread = { action -> runOnUiThread(action) },
            noteControlMessageReceived = ::noteControlMessageReceived,
            completeHostHandshakeIfPending = ::completeHostHandshakeIfPending,
            handlePingControlMessage = sessionRuntime::handlePingControlMessage,
            routeControlMessage = controlMessageRouter::route,
            onRuntimeThrowable = ::handleRuntimeThrowable
        )
        val overlayComponents = CompanionActivityComponentFactory.createOverlayUiComponents(
            activity = this,
            scope = scope,
            overlayLayer = overlayLayer,
            rootLayout = rootLayout,
            topPanel = topPanel,
            videoContainer = videoContainer,
            touchOverlay = touchOverlay,
            inputDispatcher = inputDispatcher,
            inputPolicy = inputPolicy,
            sessionRuntime = sessionRuntime,
            statusText = statusTextCatalog,
            buildPerformanceOverlayText = activityStatusCoordinator::buildPerformanceOverlayText,
            updateStatus = ::updateStatus,
            applyCurrentNonFullscreenBaseline = {
                mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
            },
            onFullscreenStateChanged = {
                activityStatusCoordinator.refreshFullscreenConnectionPopup()
            },
            logVerbose = ::logVerbose,
            disconnectFromQuickActions = ::disconnectFromQuickActions,
            refreshHelloForDisplayTransition = ::refreshHelloForDisplayTransition,
            sendInputPayload = ::sendInputPayload,
            onRuntimeThrowable = ::handleRuntimeThrowable
        )
        quickActionOverlayController = overlayComponents.quickActionOverlayController
        floatingAnchorController = overlayComponents.floatingAnchorController
        fullscreenController = overlayComponents.fullscreenController
        inputEventBridge = overlayComponents.inputEventBridge

        findButton.setOnClickListener { findAndConnect() }
        advancedToggleButton.setOnClickListener { toggleAdvancedManualSection() }
        connectButton.setOnClickListener { connectWithManualHost() }
        refreshManualSectionUi()

        updateStatus(statusTextCatalog.standbyWaiting())
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    override fun onStart() {
        super.onStart()
        sessionRuntime.onActivityStarted()
        startAutoStandbyLoop()
        if (::quickActionOverlayController.isInitialized) {
            quickActionOverlayController.onStart(fullscreenController.isFullscreen())
        }
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    override fun onStop() {
        super.onStop()
        if (::floatingAnchorController.isInitialized) {
            floatingAnchorController.closeMenu()
        }
        if (::quickActionOverlayController.isInitialized) {
            quickActionOverlayController.onStop()
        }
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
        sessionRuntime.onActivityStopped()
        // Fullscreen/immersive and some OEM transitions can trigger onStop() transiently.
        // Keep session alive unless the activity is actually finishing.
        if (isFinishing) {
            stopAutoStandbyLoop()
            shutdownSessionClient(reason = "activity_finishing")
            resetSessionRuntime(closeRtc = true)
        }
    }

    override fun onDestroy() {
        if (::fullscreenController.isInitialized && fullscreenController.isFullscreen()) {
            fullscreenController.exitFullscreenForTeardown()
        }
        super.onDestroy()
        if (::quickActionOverlayController.isInitialized) {
            quickActionOverlayController.onDestroy()
        }
        stopAutoStandbyLoop()
        shutdownSessionClient(reason = "activity_destroy")
        if (::sessionRuntime.isInitialized) {
            sessionRuntime.destroy()
        }
        if (::renderView.isInitialized) {
            // The renderer view outlives session resets and is only released with the activity.
            renderView.release()
        }
        uninstallCrashSafetyNet()
        scope.cancel()
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        if (::mainScreenLayoutController.isInitialized &&
            (!::fullscreenController.isInitialized || !fullscreenController.isFullscreen())
        ) {
            mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        }
        if (::fullscreenController.isInitialized) {
            fullscreenController.onConfigurationChanged()
        }
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (::fullscreenController.isInitialized) {
            fullscreenController.onWindowFocusChanged(hasFocus)
        }
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() {
        if (::fullscreenController.isInitialized && fullscreenController.handleSystemBack()) {
            return
        }
        super.onBackPressed()
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (::fullscreenController.isInitialized &&
            event.keyCode == KeyEvent.KEYCODE_BACK &&
            fullscreenController.isFullscreen()
        ) {
            return fullscreenController.handleBackKeyEvent(event)
        }

        if (::inputEventBridge.isInitialized) {
            inputEventBridge.dispatchKeyEvent(event)
        }
        return super.dispatchKeyEvent(event)
    }

    override fun dispatchGenericMotionEvent(event: MotionEvent): Boolean {
        if (::inputEventBridge.isInitialized) {
            inputEventBridge.dispatchGenericMotionEvent(event)
        }

        return super.dispatchGenericMotionEvent(event)
    }

    private fun bindMainViews() {
        rootLayout = findViewById(R.id.rootLayout)
        topPanelScrollContainer = findViewById(R.id.topPanelScrollContainer)
        topPanel = findViewById(R.id.topPanel)
        statusTextView = findViewById(R.id.statusText)
        manualSection = findViewById(R.id.manualSection)
        manualHostEdit = findViewById(R.id.manualHostEdit)
        findButton = findViewById(R.id.findButton)
        advancedToggleButton = findViewById(R.id.advancedToggleButton)
        connectButton = findViewById(R.id.connectButton)
        videoContainer = findViewById(R.id.videoContainer)
    }

    private fun disconnectFromQuickActions() {
        if (::floatingAnchorController.isInitialized) {
            floatingAnchorController.closeMenu()
        }
        if (::fullscreenController.isInitialized && fullscreenController.isFullscreen()) {
            fullscreenController.exitFullscreenForTeardown()
        }
        shutdownSessionClient(reason = "overlay_disconnect")
        resetSessionRuntime(closeRtc = true)
        updateStatus(statusTextCatalog.disconnectedTapAutoDetect())
    }

    /**
     * Prefer USB loopback first (adb reverse), then fall back to UDP host-find.
     * This avoids attaching to a different LAN host when multiple hosts respond.
     */
    private fun findAndConnect() {
        startFastReconnectWindow("manual_find")
        standbyLoop.findAndConnect()
    }

    private fun connectWithManualHost() {
        when (val decision = manualConnectController.buildConnectDecision(manualHostEdit.text?.toString().orEmpty())) {
            is CompanionManualConnectDecision.Connect -> connectToHost(decision.host, decision.port)
            is CompanionManualConnectDecision.Error -> updateStatus(decision.message)
        }
    }

    /**
     * Reconnect-safe control channel bootstrap.
     */
    private fun connectToHost(host: String, port: Int) {
        controlRouteController.connectToHost(host, port)
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    private fun handleHostStateMessage(message: ControlMessage) {
        clearExpectedDisconnectSuppression()
        message.enableManualIpFallback?.let(::applyManualFallbackAvailability)
        sessionRuntime.handleHostStateMessage(message)
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    private fun handleStartSessionMessage(message: ControlMessage) {
        clearExpectedDisconnectSuppression()
        sessionRuntime.handleStartSessionMessage(message)
        sessionRuntime.setFullscreenRenderProfile(
            ::fullscreenController.isInitialized && fullscreenController.isFullscreen()
        )
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    private fun handleOfferMessage(message: ControlMessage) {
        clearExpectedDisconnectSuppression()
        sessionRuntime.handleOfferMessage(message)
        sessionRuntime.setFullscreenRenderProfile(
            ::fullscreenController.isInitialized && fullscreenController.isFullscreen()
        )
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    private fun handleIceCandidateMessage(message: ControlMessage) {
        sessionRuntime.handleIceCandidateMessage(message)
    }

    private fun handleLeaseGrantedMessage(message: ControlMessage) {
        clearExpectedDisconnectSuppression()
        sessionRuntime.handleSessionLeaseGranted(message)
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    private fun handleSessionStoppedByHost() {
        beginExpectedDisconnectSuppression("host_session_stopped")
        sessionRuntime.handleSessionStoppedByHost()
        resetSessionRuntime(closeRtc = true)
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    private fun resetSessionRuntime(closeRtc: Boolean) {
        if (::inputEventBridge.isInitialized) {
            inputEventBridge.reset()
        }
        if (::sessionRuntime.isInitialized) {
            sessionRuntime.reset(closeRtc)
        }
        activityStatusCoordinator.refreshFullscreenConnectionPopup()
    }

    /**
     * Closes the active control channel and clears the client reference.
     */
    private fun shutdownSessionClient(reason: String = "client_shutdown") {
        beginExpectedDisconnectSuppression(reason)
        if (::controlRouteController.isInitialized) {
            controlRouteController.shutdownSessionClient(reason)
        }
    }

    /**
     * Shared input transport wrapper so touch/sensor send failures report consistently.
     */
    private fun sendInputPayload(payload: ByteArray, lowLatency: Boolean, scope: String) {
        sessionRuntime.sendInputBinary(
            payload = payload,
            lowLatency = lowLatency,
            mustDeliver = inputPolicy.mustDeliver(lowLatency),
            scopeLabel = scope
        )
    }

    /**
     * Keeps companion in standby mode by repeatedly finding and reconnecting host control channel.
     */
    private fun startAutoStandbyLoop() {
        if (::standbyLoop.isInitialized) {
            standbyLoop.start()
        }
    }

    private fun refreshHelloForDisplayTransition(
        delayMs: Long = CompanionAppConfig.Timing.defaultHelloRefreshDelayMs,
        sendImmediately: Boolean = true
    ) {
        controlRouteController.refreshHelloForDisplayTransition(delayMs, sendImmediately)
    }

    private fun completeHostHandshakeIfPending() {
        if (::controlRouteController.isInitialized) {
            controlRouteController.completeHostHandshakeIfPending()
        }
    }

    private fun stopAutoStandbyLoop() {
        if (::standbyLoop.isInitialized) {
            standbyLoop.stop()
        }
    }

    private fun toggleAdvancedManualSection() {
        val toggleResult = manualConnectController.toggleAdvanced()
        applyManualConnectViewState(toggleResult.viewState)
        toggleResult.statusMessage?.let(::updateStatus)
    }

    private fun refreshManualSectionUi() {
        applyManualConnectViewState(manualConnectController.currentViewState())
    }

    private fun applyManualConnectViewState(viewState: CompanionManualConnectViewState) {
        runOnUiThread {
            if (viewState.clearManualHost) {
                manualHostEdit.setText("")
            }
            advancedToggleButton.visibility = if (viewState.showAdvancedToggle) View.VISIBLE else View.GONE
            advancedToggleButton.text = viewState.advancedToggleText
            manualSection.visibility = if (viewState.showManualSection) View.VISIBLE else View.GONE
        }
    }

    private fun applyManualFallbackAvailability(enabled: Boolean) {
        applyManualConnectViewState(manualConnectController.applyManualFallbackAvailability(enabled))
    }

    private fun sendControl(message: ControlMessage): Boolean {
        return if (::controlRouteController.isInitialized) {
            controlRouteController.sendControl(message)
        } else {
            false
        }
    }

    private fun noteControlMessageReceived(nowRealtimeMs: Long = SystemClock.elapsedRealtime()) {
        if (::controlRouteController.isInitialized) {
            controlRouteController.markInboundHostControlFrame(nowRealtimeMs)
        }
    }

    private fun startFastReconnectWindow(reason: String) {
        if (::controlRouteController.isInitialized) {
            controlRouteController.startFastReconnectWindow(reason)
        }
    }

    private fun logVerbose(message: String) {
        if (CompanionAppConfig.verboseControlLogs) {
            Log.d(CompanionAppConfig.logTag, message)
        }
    }

    private fun beginExpectedDisconnectSuppression(reason: String) {
        if (!CompanionDisconnectFaultPolicy.shouldStartExpectedDisconnectSuppression(reason)) {
            return
        }

        val until = SystemClock.elapsedRealtime() +
            CompanionAppConfig.Timing.expectedDisconnectSuppressionWindowMs
        if (until > expectedDisconnectSuppressionUntilRealtimeMs) {
            expectedDisconnectSuppressionUntilRealtimeMs = until
        }
    }

    private fun clearExpectedDisconnectSuppression() {
        expectedDisconnectSuppressionUntilRealtimeMs = 0L
    }

    private fun isExpectedDisconnectSuppressionActive(
        nowRealtimeMs: Long = SystemClock.elapsedRealtime()
    ): Boolean {
        return nowRealtimeMs < expectedDisconnectSuppressionUntilRealtimeMs
    }

    private fun updateStatus(message: String) {
        activityStatusCoordinator.updateStatus(message)
    }

    /**
     * Captures fatal app crashes to run best-effort cleanup before process termination.
     */
    private fun installCrashSafetyNet() {
        crashSafetyNet.install()
    }

    private fun uninstallCrashSafetyNet() {
        crashSafetyNet.uninstall()
    }

    /**
     * Centralized runtime exception handler to keep standby loop resilient and extensible.
     */
    private fun handleRuntimeThrowable(scope: String, throwable: Throwable) {
        if (CompanionDisconnectFaultPolicy.shouldSuppressNonFatalRuntimeFault(
                isExpectedDisconnectSuppressionActive()
            )
        ) {
            Log.w(
                CompanionAppConfig.logTag,
                "Suppressing expected disconnect runtime event at $scope",
                throwable
            )
            return
        }

        Log.e(CompanionAppConfig.logTag, "Runtime failure at $scope", throwable)
        runtimeErrorReporter.report(scope = scope, throwable = throwable, fatal = false)
        updateStatus(statusTextCatalog.runtimeWarning(scope, throwable.message))
    }
}
