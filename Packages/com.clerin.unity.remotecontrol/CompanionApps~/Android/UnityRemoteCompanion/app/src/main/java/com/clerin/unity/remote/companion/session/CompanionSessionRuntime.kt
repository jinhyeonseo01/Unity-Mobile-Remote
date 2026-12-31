package com.clerin.unity.remote.companion.session

import android.content.Context
import android.os.SystemClock
import android.util.Log
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.CompanionAppConfig
import com.clerin.unity.remote.companion.CompanionStatusText
import com.clerin.unity.remote.companion.input.CompanionInputDispatcher
import com.clerin.unity.remote.companion.protocol.ControlMessage
import com.clerin.unity.remote.companion.protocol.SensorFramePayload
import com.clerin.unity.remote.companion.rtc.RtcClient
import com.clerin.unity.remote.companion.telemetry.CompanionTelemetryBridge
import kotlinx.coroutines.CoroutineScope
import org.webrtc.SurfaceViewRenderer

internal class CompanionSessionRuntime(
    private val activity: AppCompatActivity,
    private val appContext: Context,
    private val scope: CoroutineScope,
    private val renderView: SurfaceViewRenderer,
    private val inputDispatcher: CompanionInputDispatcher,
    private val statusText: CompanionStatusText,
    private val callbacks: Callbacks,
    private val config: Config = Config()
) {
    internal data class Config(
        val defaultTargetPlayoutFps: Int = CompanionAppConfig.Runtime.defaultTargetPlayoutFps,
        val minVideoBufferFrames: Int = CompanionAppConfig.Runtime.minVideoBufferFrames,
        val maxVideoBufferFrames: Int = CompanionAppConfig.Runtime.maxVideoBufferFrames,
        val maxPendingRtcTelemetryEvents: Int = CompanionAppConfig.Runtime.maxPendingRtcTelemetryEvents,
        val pongRenderWaitTimeoutMs: Long = CompanionAppConfig.Timing.pongRenderWaitTimeoutMs,
        val msgPong: String = CompanionAppConfig.Protocol.msgPong,
        val msgTelemetryEvent: String = CompanionAppConfig.Protocol.msgTelemetryEvent,
        val logTag: String = CompanionAppConfig.logTag
    )

    internal interface Callbacks {
        fun sendControl(message: ControlMessage): Boolean
        fun updateStatus(message: String)
        fun onRtcStatus(rawStatus: String, displayStatusText: String)
        fun onPerformanceOverlayChanged()
        fun onRuntimeThrowable(scope: String, throwable: Throwable)
    }

    private val sessionCoordinator = CompanionSessionCoordinator(scope, config.pongRenderWaitTimeoutMs)
    private val telemetryBridge = CompanionTelemetryBridge(scope, config.maxPendingRtcTelemetryEvents) { message ->
        callbacks.sendControl(message)
        Unit
    }

    private var rtcClient: RtcClient? = null
    private val sensorStreamingController = CompanionSensorStreamingController(activity, ::sendSensorFrameIfReady)
    private var sensorStreamingEnabled = true
    private var isActivityStarted = false
    private var activeSessionId: String? = null
    @Volatile private var sessionLeaseActive = false
    private var inputChannelReady = false
    private var pairingToken: String? = null
    private var hostRequestedVideoBufferFrames = 0
    private var effectiveVideoBufferFrames = 0
    private var targetPlayoutFps = config.defaultTargetPlayoutFps
    private var decodeOnlyVideoModeEnabled = false
    @Volatile private var lastVideoDecodeTimestampMs: Long = 0L
    @Volatile private var lastVideoRenderTimestampMs: Long = 0L
    @Volatile private var lastNetworkLatencyMsForOverlay: Long = -1L
    @Volatile private var lastDownloadBytesPerSecForOverlay: Long = -1L
    @Volatile private var firstFrameDecodedLogged = false
    @Volatile private var firstFrameRenderedLogged = false

    fun activeSessionId(): String? = activeSessionId

    fun pairingToken(): String? = pairingToken

    fun hasActiveRtcSession(): Boolean = rtcClient != null || sessionLeaseActive

    fun isInputChannelReady(): Boolean = inputChannelReady

    fun hostRequestedVideoBufferFrames(): Int = hostRequestedVideoBufferFrames

    fun effectiveVideoBufferFrames(): Int = effectiveVideoBufferFrames

    fun targetPlayoutFps(): Int = targetPlayoutFps

    fun decodeOnlyVideoModeEnabled(): Boolean = decodeOnlyVideoModeEnabled

    fun lastVideoDecodeTimestampMs(): Long = lastVideoDecodeTimestampMs

    fun lastVideoRenderTimestampMs(): Long = lastVideoRenderTimestampMs

    fun lastNetworkLatencyMsForOverlay(): Long = lastNetworkLatencyMsForOverlay

    fun lastDownloadBytesPerSecForOverlay(): Long = lastDownloadBytesPerSecForOverlay

    fun onActivityStarted() {
        isActivityStarted = true
        updateSensorCaptureLifecycle()
    }

    fun onActivityStopped() {
        isActivityStarted = false
        stopSensorCapture()
    }

    fun setFullscreenRenderProfile(enabled: Boolean) {
        rtcClient?.setFullscreenRenderProfile(enabled)
    }

    fun sendInputBinary(payload: ByteArray, lowLatency: Boolean, mustDeliver: Boolean, scopeLabel: String) {
        try {
            rtcClient?.sendInputBinary(
                payload,
                lowLatency = lowLatency,
                mustDeliver = mustDeliver
            )
        } catch (t: Throwable) {
            callbacks.onRuntimeThrowable(scopeLabel, t)
        }
    }

    fun handlePingControlMessage(message: ControlMessage) {
        if (!message.sessionId.isNullOrBlank() &&
            !activeSessionId.isNullOrBlank() &&
            message.sessionId != activeSessionId
        ) {
            return
        }

        rtcClient?.noteHostPingReceived(SystemClock.elapsedRealtime())
        val clientReceiveTimestampMs = System.currentTimeMillis()
        val currentRenderTimestampMs = lastVideoRenderTimestampMs
        val shouldWaitForRenderTimestamp =
            effectiveVideoBufferFrames > 0 && !decodeOnlyVideoModeEnabled
        if (!shouldWaitForRenderTimestamp) {
            sendLatencyAwarePong(
                pingId = message.pingId,
                hostTimestampMs = message.hostTimestampMs,
                hostVideoFrameTimestampMs = message.hostVideoFrameTimestampMs,
                hostVideoFrameSequence = message.hostVideoFrameSequence,
                clientReceiveTimestampMs = clientReceiveTimestampMs,
                clientRenderTimestampMs = clientReceiveTimestampMs,
                clientDecodeTimestampMs = lastVideoDecodeTimestampMs.takeIf { it > 0L }
            )
            return
        }

        if (currentRenderTimestampMs >= clientReceiveTimestampMs) {
            sendLatencyAwarePong(
                pingId = message.pingId,
                hostTimestampMs = message.hostTimestampMs,
                hostVideoFrameTimestampMs = message.hostVideoFrameTimestampMs,
                hostVideoFrameSequence = message.hostVideoFrameSequence,
                clientReceiveTimestampMs = clientReceiveTimestampMs,
                clientRenderTimestampMs = currentRenderTimestampMs,
                clientDecodeTimestampMs = lastVideoDecodeTimestampMs.takeIf { it > 0L }
            )
            return
        }

        sessionCoordinator.enqueuePendingPong(
            pingId = message.pingId,
            hostTimestampMs = message.hostTimestampMs,
            hostVideoFrameTimestampMs = message.hostVideoFrameTimestampMs,
            hostVideoFrameSequence = message.hostVideoFrameSequence,
            clientReceiveTimestampMs = clientReceiveTimestampMs,
            onFallbackFlush = { fallbackTimestampMs ->
                val fallbackRenderTimestampMs =
                    lastVideoRenderTimestampMs.takeIf { it > 0L } ?: fallbackTimestampMs
                flushPendingPongsOnFrame(fallbackRenderTimestampMs)
            }
        )
        rtcClient?.armRenderTimestampProbe()
    }

    fun handleSessionLeaseGranted(message: ControlMessage) {
        adoptIncomingSessionIdentity(message.sessionId, "lease_granted")
        callbacks.updateStatus(statusText.sessionLeaseGranted())
    }

    fun handleHostStateMessage(message: ControlMessage) {
        applyHostRuntimeHints(message)
        callbacks.updateStatus(statusText.hostState(message.hostState))
    }

    fun handleStartSessionMessage(message: ControlMessage) {
        adoptIncomingSessionIdentity(message.sessionId, "start_session")
        applyHostRuntimeHints(message)
        callbacks.updateStatus(statusText.sessionStartRequested())
        ensureRtcClient()
    }

    fun handleOfferMessage(message: ControlMessage) {
        val sdp = message.sdp ?: return
        adoptIncomingSessionIdentity(message.sessionId, "offer")
        applyHostRuntimeHints(message)
        ensureRtcClient()
        rtcClient?.applyRemoteOfferAndCreateAnswer(sdp)
    }

    fun handleIceCandidateMessage(message: ControlMessage) {
        val candidate = message.candidate ?: return
        rtcClient?.addRemoteIceCandidate(candidate, message.sdpMid, message.sdpMLineIndex ?: 0)
    }

    fun handleSessionStoppedByHost() {
        callbacks.updateStatus(statusText.sessionStoppedByHost())
        sessionLeaseActive = false
    }

    fun reset(closeRtc: Boolean) {
        inputChannelReady = false
        activeSessionId = null
        sessionLeaseActive = false
        lastVideoDecodeTimestampMs = 0L
        lastVideoRenderTimestampMs = 0L
        lastNetworkLatencyMsForOverlay = -1L
        lastDownloadBytesPerSecForOverlay = -1L
        hostRequestedVideoBufferFrames = 0
        effectiveVideoBufferFrames = 0
        firstFrameDecodedLogged = false
        firstFrameRenderedLogged = false
        sessionCoordinator.clearPendingPongs()
        telemetryBridge.clear()

        if (closeRtc) {
            rtcClient?.close()
        }
        callbacks.onPerformanceOverlayChanged()
    }

    fun destroy() {
        rtcClient?.destroy()
        rtcClient = null
    }

    private fun ensureRtcClient() {
        if (rtcClient == null) {
            rtcClient = RtcClient(
                appContext = appContext,
                onStatus = { status ->
                    handleRtcStatus(status)
                },
                onAnswerCreated = { sdp ->
                    callbacks.sendControl(
                        ControlMessage(
                            type = "answer",
                            sessionId = activeSessionId,
                            sdpType = "answer",
                            sdp = sdp,
                            pairingToken = pairingToken
                        )
                    )
                },
                onIceCandidate = { candidate, sdpMid, sdpMLineIndex ->
                    callbacks.sendControl(
                        ControlMessage(
                            type = "ice_candidate",
                            sessionId = activeSessionId,
                            candidate = candidate,
                            sdpMid = sdpMid,
                            sdpMLineIndex = sdpMLineIndex,
                            pairingToken = pairingToken
                        )
                    )
                },
                onInputChannelReady = { ready ->
                    inputChannelReady = ready
                    callbacks.updateStatus(statusText.inputChannelReady(ready))
                    callbacks.onPerformanceOverlayChanged()
                },
                onNetworkMetricsUpdated = { latencyMs, downloadBytesPerSec ->
                    lastNetworkLatencyMsForOverlay = latencyMs
                    lastDownloadBytesPerSecForOverlay = downloadBytesPerSec
                    callbacks.onPerformanceOverlayChanged()
                },
                onEffectiveVideoBufferFramesChanged = { bufferFrames ->
                    handleEffectiveVideoBufferFramesChanged(bufferFrames)
                },
                onRemoteFrameDecoded = { decodedAtMs ->
                    lastVideoDecodeTimestampMs = decodedAtMs
                    if (!firstFrameDecodedLogged) {
                        firstFrameDecodedLogged = true
                        handleRtcStatus("first_frame_decoded")
                    }
                },
                onRemoteFrameRendered = { renderedAtMs ->
                    lastVideoRenderTimestampMs = renderedAtMs
                    if (!firstFrameRenderedLogged) {
                        firstFrameRenderedLogged = true
                        handleRtcStatus("first_frame_rendered")
                    }
                    if (sessionCoordinator.hasPendingPongs()) {
                        flushPendingPongsOnFrame(renderedAtMs)
                    }
                }
            )
        }

        rtcClient?.start(renderView)
        rtcClient?.setVideoBufferFrames(hostRequestedVideoBufferFrames)
        rtcClient?.setTargetPlayoutFps(targetPlayoutFps)
        rtcClient?.setDecodeOnlyVideoMode(decodeOnlyVideoModeEnabled)
    }

    private fun sendLatencyAwarePong(
        pingId: String?,
        hostTimestampMs: Long?,
        hostVideoFrameTimestampMs: Long?,
        hostVideoFrameSequence: Long?,
        clientReceiveTimestampMs: Long,
        clientRenderTimestampMs: Long?,
        clientDecodeTimestampMs: Long?
    ) {
        callbacks.sendControl(
            CompanionLatencyPongFactory.build(
                type = config.msgPong,
                sessionId = activeSessionId,
                pingId = pingId,
                hostTimestampMs = hostTimestampMs,
                hostVideoFrameTimestampMs = hostVideoFrameTimestampMs,
                hostVideoFrameSequence = hostVideoFrameSequence,
                clientReceiveTimestampMs = clientReceiveTimestampMs,
                clientSendTimestampMs = System.currentTimeMillis(),
                clientDecodeTimestampMs = clientDecodeTimestampMs,
                clientRenderTimestampMs = clientRenderTimestampMs
            )
        )
    }

    private fun adoptIncomingSessionIdentity(incomingSessionId: String?, source: String) {
        if (
            CompanionSessionIdentityPolicy.shouldRestartRtcForIncomingSession(
                currentSessionId = activeSessionId,
                incomingSessionId = incomingSessionId,
                hasRtcClient = rtcClient?.hasActivePeerConnection() == true,
                sessionLeaseActive = sessionLeaseActive
            )
        ) {
            Log.d(
                config.logTag,
                "Companion RTC session identity changed ($source): ${activeSessionId ?: "-"} -> $incomingSessionId. Recreating RTC client."
            )
            reset(closeRtc = true)
        }

        activeSessionId = incomingSessionId
        sessionLeaseActive = !incomingSessionId.isNullOrBlank()
    }

    private fun flushPendingPongsOnFrame(renderedAtMs: Long) {
        val decodeTimestampMs = lastVideoDecodeTimestampMs.takeIf { it > 0L }
        sessionCoordinator.flushPendingPongsOnFrame(
            renderedAtMs = renderedAtMs,
            clientDecodeTimestampMs = decodeTimestampMs
        ) { pending, effectiveRenderTimestampMs, decodeTimestamp ->
            sendLatencyAwarePong(
                pingId = pending.pingId,
                hostTimestampMs = pending.hostTimestampMs,
                hostVideoFrameTimestampMs = pending.hostVideoFrameTimestampMs,
                hostVideoFrameSequence = pending.hostVideoFrameSequence,
                clientReceiveTimestampMs = pending.clientReceiveTimestampMs,
                clientRenderTimestampMs = effectiveRenderTimestampMs,
                clientDecodeTimestampMs = decodeTimestamp
            )
        }
    }

    private fun handleRtcStatus(rawStatus: String) {
        val normalizedStatus = CompanionNormalizedRtcStatusNormalizer.normalize(rawStatus)
        val displayStatusText = statusText.rtcStatus(normalizedStatus)

        callbacks.updateStatus(displayStatusText)
        maybeSendRtcTelemetryEvent(normalizedStatus)
        callbacks.onRtcStatus(normalizedStatus.rawStatus, displayStatusText)
        callbacks.onPerformanceOverlayChanged()
    }

    private fun maybeSendRtcTelemetryEvent(status: CompanionNormalizedRtcStatus) {
        val telemetryEvent = status.telemetryEvent ?: return
        val currentSessionId = activeSessionId
        if (currentSessionId.isNullOrBlank()) {
            return
        }

        telemetryBridge.enqueue(
            ControlMessage(
                type = config.msgTelemetryEvent,
                sessionId = currentSessionId,
                telemetryType = telemetryEvent.telemetryType,
                telemetryPayload = telemetryEvent.telemetryPayload,
                pairingToken = pairingToken
            )
        )
    }

    private fun applyHostRuntimeHints(message: ControlMessage) {
        applyPairingTokenIfPresent(message)
        applyVideoBufferIfPresent(message)
        applyTargetFrameRateIfPresent(message)
        applySensorStreamingIfPresent(message)
        applyDecodeOnlyVideoModeIfPresent(message)
    }

    private fun applyPairingTokenIfPresent(message: ControlMessage) {
        if (!message.pairingToken.isNullOrBlank()) {
            pairingToken = message.pairingToken
        }
    }

    private fun applyVideoBufferIfPresent(message: ControlMessage) {
        message.videoBufferFrames?.takeIf { it >= 0 }?.let(::applyCompanionVideoBufferFrames)
    }

    private fun applyTargetFrameRateIfPresent(message: ControlMessage) {
        message.targetFrameRate?.takeIf { it > 0 }?.let { target ->
            targetPlayoutFps = target
            rtcClient?.setTargetPlayoutFps(target)
            callbacks.onPerformanceOverlayChanged()
        }
    }

    private fun applySensorStreamingIfPresent(message: ControlMessage) {
        message.enableSensors?.let { applySensorStreamingEnabled(it > 0) }
    }

    private fun applyDecodeOnlyVideoModeIfPresent(message: ControlMessage) {
        message.decodeOnlyVideo?.let { applyDecodeOnlyVideoModeEnabled(it > 0) }
    }

    private fun applyCompanionVideoBufferFrames(bufferFrames: Int) {
        val normalized = CompanionRuntimeHintNormalizer.normalizeVideoBufferFrames(
            bufferFrames = bufferFrames,
            minVideoBufferFrames = config.minVideoBufferFrames,
            maxVideoBufferFrames = config.maxVideoBufferFrames
        )
        if (hostRequestedVideoBufferFrames == normalized) {
            return
        }

        hostRequestedVideoBufferFrames = normalized
        rtcClient?.setVideoBufferFrames(normalized)
        Log.d(config.logTag, "Companion video buffer ceiling applied: $normalized frame(s)")
        callbacks.onPerformanceOverlayChanged()
    }

    internal fun handleEffectiveVideoBufferFramesChanged(bufferFrames: Int) {
        if (effectiveVideoBufferFrames == bufferFrames) {
            return
        }

        effectiveVideoBufferFrames = bufferFrames
        callbacks.onPerformanceOverlayChanged()
    }

    private fun applyDecodeOnlyVideoModeEnabled(enabled: Boolean) {
        if (decodeOnlyVideoModeEnabled == enabled) {
            return
        }

        decodeOnlyVideoModeEnabled = enabled
        rtcClient?.setDecodeOnlyVideoMode(enabled)
        Log.d(config.logTag, "Companion decode-only mode applied: ${if (enabled) 1 else 0}")
        callbacks.updateStatus(statusText.decodeOnlyMode(enabled))
        callbacks.onPerformanceOverlayChanged()
    }

    private fun applySensorStreamingEnabled(enabled: Boolean) {
        if (sensorStreamingEnabled == enabled) {
            return
        }

        sensorStreamingEnabled = enabled
        updateSensorCaptureLifecycle()
        callbacks.updateStatus(statusText.sensorStreaming(enabled))
    }

    private fun updateSensorCaptureLifecycle() {
        sensorStreamingController.sync(
            isActivityStarted = isActivityStarted,
            sensorStreamingEnabled = sensorStreamingEnabled
        )
    }

    private fun stopSensorCapture() {
        sensorStreamingController.stop()
    }

    private fun sendSensorFrameIfReady(frame: SensorFramePayload) {
        if (!sensorStreamingEnabled || !inputChannelReady) {
            return
        }

        val payload = inputDispatcher.encodeSensorFrame(
            timestampMs = System.currentTimeMillis().toULong(),
            frame = frame
        )
        sendInputBinary(
            payload = payload,
            lowLatency = true,
            mustDeliver = false,
            scopeLabel = "sendSensorFrame"
        )
    }

}
