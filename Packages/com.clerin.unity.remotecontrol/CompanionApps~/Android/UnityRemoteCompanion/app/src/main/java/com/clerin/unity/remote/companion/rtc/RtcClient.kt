package com.clerin.unity.remote.companion.rtc

import android.content.Context
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import org.webrtc.DataChannel
import org.webrtc.SdpObserver
import org.webrtc.SessionDescription
import org.webrtc.SurfaceViewRenderer

/**
 * Minimal mobile-side WebRTC client:
 * - receives host video track
 * - sends local answer/ICE through callbacks
 * - exposes binary DataChannel for input packets
 */
class RtcClient(
    private val appContext: Context,
    private val onStatus: (String) -> Unit,
    private val onAnswerCreated: (String) -> Unit,
    private val onIceCandidate: (candidate: String, sdpMid: String?, sdpMLineIndex: Int) -> Unit,
    private val onInputChannelReady: (Boolean) -> Unit,
    private val onNetworkMetricsUpdated: (latencyMs: Long, downloadBytesPerSec: Long) -> Unit = { _, _ -> },
    private val onEffectiveVideoBufferFramesChanged: (Int) -> Unit = {},
    private val onRemoteFrameDecoded: (Long) -> Unit = {},
    private val onRemoteFrameRendered: (Long) -> Unit = {}
) {
    private companion object {
        private const val InputCriticalChannelLabel = "input_critical"
        private const val InputFastChannelLabel = "input_fast"
        private const val InputLegacyChannelLabel = "input"
    }

    private val mainHandler = Handler(Looper.getMainLooper())
    private val inputChannelMux = RtcInputChannelMux(
        criticalLabel = InputCriticalChannelLabel,
        fastLabel = InputFastChannelLabel,
        legacyLabel = InputLegacyChannelLabel
    )
    private val networkStatsProbe = RtcNetworkStatsProbe(
        mainHandler = mainHandler,
        onStatus = onStatus,
        onNetworkMetricsUpdated = onNetworkMetricsUpdated,
        onAdaptiveBufferEvidence = ::handleAdaptiveBufferEvidence
    )
    private val videoPlayoutController: RtcRemoteVideoPlayoutController = RtcRemoteVideoPlayoutController(
        mainHandler = mainHandler,
        callbacks = object : RtcRemoteVideoPlayoutController.Callbacks {
            override fun onStatus(status: String) {
                this@RtcClient.onStatus(status)
            }

            override fun onFrameDecodedSample(decodedRealtimeMs: Long, mode: String, queueDepth: Int) {
                networkStatsProbe.onFrameDecoded(decodedRealtimeMs, mode, queueDepth) {
                    peerConnectionFacade.peerConnection()
                }
            }

            override fun onRemoteFrameDecoded(decodedAtMs: Long) {
                this@RtcClient.onRemoteFrameDecoded(decodedAtMs)
            }

            override fun onRemoteFrameRendered(renderedAtMs: Long) {
                this@RtcClient.onRemoteFrameRendered(renderedAtMs)
            }

            override fun onEffectiveVideoBufferFramesChanged(bufferFrames: Int) {
                this@RtcClient.onEffectiveVideoBufferFramesChanged(bufferFrames)
            }
        }
    )
    private val peerConnectionFacade: RtcPeerConnectionFacade = RtcPeerConnectionFacade(
        appContext = appContext,
        onStatus = onStatus,
        onAnswerCreated = onAnswerCreated,
        onIceCandidate = onIceCandidate,
        onRemoteVideoTrack = videoPlayoutController::attachRemoteVideoTrack,
        onDataChannel = ::attachInputChannel
    )

    fun hasActivePeerConnection(): Boolean = peerConnectionFacade.peerConnection() != null

    /**
     * Initializes PeerConnection and video renderer.
     */
    fun start(renderView: SurfaceViewRenderer) {
        if (peerConnectionFacade.peerConnection() != null) {
            return
        }

        peerConnectionFacade.start { eglContext ->
            videoPlayoutController.bindRenderer(renderView, eglContext)
            onStatus("rtc_started")
        }
    }

    /**
     * Applies host offer and emits local answer SDP via callback.
     */
    fun applyRemoteOfferAndCreateAnswer(offerSdp: String) {
        peerConnectionFacade.applyRemoteOfferAndCreateAnswer(offerSdp)
    }

    fun addRemoteIceCandidate(candidate: String, sdpMid: String?, sdpMLineIndex: Int) {
        peerConnectionFacade.addRemoteIceCandidate(candidate, sdpMid, sdpMLineIndex)
    }

    /**
     * Sends encoded input frame using channel profile:
     * - lowLatency=true: prefer unordered/partial reliable fast channel.
     * - lowLatency=false: prefer reliable ordered critical channel.
     * - mustDeliver=true: if reliable channel is not currently writable, queue and retry on channel-open.
     */
    fun sendInputBinary(payload: ByteArray, lowLatency: Boolean = false, mustDeliver: Boolean = !lowLatency) {
        inputChannelMux.sendInputBinary(payload, lowLatency = lowLatency, mustDeliver = mustDeliver)
    }

    fun setFullscreenRenderProfile(enabled: Boolean) {
        videoPlayoutController.setFullscreenRenderProfile(enabled)
    }

    fun setVideoBufferFrames(bufferFrames: Int) {
        videoPlayoutController.setVideoBufferFrames(bufferFrames)
    }

    fun setTargetPlayoutFps(targetFps: Int) {
        videoPlayoutController.setTargetPlayoutFps(targetFps)
    }

    fun setDecodeOnlyVideoMode(enabled: Boolean) {
        videoPlayoutController.setDecodeOnlyVideoMode(enabled)
    }

    fun armRenderTimestampProbe() {
        videoPlayoutController.armRenderTimestampProbe()
    }

    fun noteHostPingReceived(receivedRealtimeMs: Long = SystemClock.elapsedRealtime()) {
        networkStatsProbe.noteHostPingReceived(receivedRealtimeMs)
    }

    fun close() {
        disposeInputChannels()
        videoPlayoutController.close()
        networkStatsProbe.reset()
        peerConnectionFacade.close()
        onStatus("rtc_closed")
    }

    fun destroy() {
        disposeInputChannels()
        videoPlayoutController.close()
        networkStatsProbe.reset()
        peerConnectionFacade.destroy()
        onStatus("rtc_closed")
    }

    private fun attachInputChannel(channel: DataChannel) {
        inputChannelMux.attachChannel(channel)
        channel.registerObserver(object : DataChannel.Observer {
            override fun onBufferedAmountChange(previousAmount: Long) = Unit

            override fun onStateChange() {
                notifyInputChannelReady()
                inputChannelMux.flushPendingCriticalInputs()
            }

            override fun onMessage(buffer: DataChannel.Buffer) = Unit
        })

        notifyInputChannelReady()
        inputChannelMux.flushPendingCriticalInputs()
    }

    private fun notifyInputChannelReady() {
        onInputChannelReady(inputChannelMux.hasAnyOpenChannel())
    }

    private fun disposeInputChannels() {
        inputChannelMux.closeAndDisposeChannels()
        notifyInputChannelReady()
    }

    private fun handleAdaptiveBufferEvidence(evidence: RtcAdaptiveBufferEvidence) {
        videoPlayoutController.onAdaptiveBufferEvidence(evidence)
    }
}

/**
 * Base observer to keep SDP error logging consistent.
 */
open class BaseSdpObserver(private val onStatus: (String) -> Unit) : SdpObserver {
    override fun onCreateSuccess(sessionDescription: SessionDescription?) = Unit
    override fun onSetSuccess() = Unit

    override fun onCreateFailure(message: String?) {
        onStatus("sdp_create_failure:${message ?: "unknown"}")
    }

    override fun onSetFailure(message: String?) {
        onStatus("sdp_set_failure:${message ?: "unknown"}")
    }
}
