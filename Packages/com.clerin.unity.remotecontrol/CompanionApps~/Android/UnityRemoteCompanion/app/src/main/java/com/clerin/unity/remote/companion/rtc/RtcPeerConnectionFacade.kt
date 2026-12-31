package com.clerin.unity.remote.companion.rtc

import android.content.Context
import android.os.Handler
import android.os.HandlerThread
import android.os.Looper
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import org.webrtc.DataChannel
import org.webrtc.DefaultVideoDecoderFactory
import org.webrtc.EglBase
import org.webrtc.IceCandidate
import org.webrtc.MediaConstraints
import org.webrtc.MediaStream
import org.webrtc.PeerConnection
import org.webrtc.PeerConnectionFactory
import org.webrtc.RtpReceiver
import org.webrtc.SessionDescription
import org.webrtc.VideoTrack

internal class RtcPeerConnectionFacade(
    private val appContext: Context,
    private val onStatus: (String) -> Unit,
    private val onAnswerCreated: (String) -> Unit,
    private val onIceCandidate: (candidate: String, sdpMid: String?, sdpMLineIndex: Int) -> Unit,
    private val onRemoteVideoTrack: (VideoTrack) -> Unit,
    private val onDataChannel: (DataChannel) -> Unit
) {
    private companion object {
        private const val CloseDrainTimeoutMs = 300L
    }

    private val mainHandler = Handler(Looper.getMainLooper())
    @Volatile private var factory: PeerConnectionFactory? = null
    @Volatile private var peerConnection: PeerConnection? = null
    @Volatile private var eglBase: EglBase? = null
    @Volatile private var hasRemoteDescription = false
    @Volatile private var startInProgress = false
    private var rtcThread: HandlerThread? = null
    private var rtcHandler: Handler? = null
    private val pendingStartCallbacks = mutableListOf<(EglBase.Context) -> Unit>()
    private var pendingRemoteOfferSdp: String? = null
    private val pendingRemoteIce = mutableListOf<IceCandidate>()

    fun peerConnection(): PeerConnection? = peerConnection

    fun start(onEglContextReady: (EglBase.Context) -> Unit) {
        if (peerConnection != null) {
            eglBase?.eglBaseContext?.let { context ->
                dispatchToMain {
                    onEglContextReady(context)
                }
            }
            return
        }

        pendingStartCallbacks += onEglContextReady
        if (startInProgress) {
            return
        }

        startInProgress = true
        val handler = ensureRtcHandler()
        handler.post {
            var localFactory: PeerConnectionFactory? = null
            var localPeer: PeerConnection? = null
            var localEglBase: EglBase? = null
            var createdNewEglBase = false
            try {
                localEglBase = eglBase ?: EglBase.create().also { createdNewEglBase = true }
                val eglContext = localEglBase.eglBaseContext

                PeerConnectionFactory.initialize(
                    PeerConnectionFactory.InitializationOptions.builder(appContext).createInitializationOptions()
                )

                localFactory = PeerConnectionFactory.builder()
                    .setVideoDecoderFactory(DefaultVideoDecoderFactory(eglContext))
                    .createPeerConnectionFactory()

                val rtcConfig = PeerConnection.RTCConfiguration(emptyList())
                localPeer = localFactory.createPeerConnection(rtcConfig, createPeerObserver())
                if (localPeer == null) {
                    throw IllegalStateException("createPeerConnection returned null")
                }

                dispatchToMain {
                    eglBase = localEglBase
                    factory = localFactory
                    peerConnection = localPeer
                    hasRemoteDescription = false
                    startInProgress = false
                    val callbacks = pendingStartCallbacks.toList()
                    pendingStartCallbacks.clear()
                    callbacks.forEach { it(eglContext) }
                    flushPendingRemoteControlOperations()
                }
            } catch (t: Throwable) {
                try {
                    localPeer?.close()
                    localPeer?.dispose()
                } catch (_: Throwable) {
                    // Ignore peer cleanup failures on bootstrap failure.
                }
                try {
                    localFactory?.dispose()
                } catch (_: Throwable) {
                    // Ignore factory cleanup failures on bootstrap failure.
                }
                if (createdNewEglBase) {
                    try {
                        localEglBase?.release()
                    } catch (_: Throwable) {
                        // Ignore EGL cleanup failures on bootstrap failure.
                    }
                }

                dispatchToMain {
                    pendingStartCallbacks.clear()
                    startInProgress = false
                    onStatus("rtc_start_failure:${t.javaClass.simpleName}")
                }
            }
        }
    }

    fun applyRemoteOfferAndCreateAnswer(offerSdp: String) {
        pendingRemoteOfferSdp = offerSdp
        postToRtcIfReady {
            val peer = peerConnection ?: return@postToRtcIfReady
            val currentOffer = pendingRemoteOfferSdp ?: return@postToRtcIfReady
            pendingRemoteOfferSdp = null
            val offer = SessionDescription(SessionDescription.Type.OFFER, currentOffer)
            peer.setRemoteDescription(object : BaseSdpObserver(::emitStatus) {
                override fun onSetSuccess() {
                    hasRemoteDescription = true
                    flushPendingRemoteIce(peer)
                    peer.createAnswer(object : BaseSdpObserver(::emitStatus) {
                        override fun onCreateSuccess(desc: SessionDescription?) {
                            if (desc == null) {
                                return
                            }

                            peer.setLocalDescription(object : BaseSdpObserver(::emitStatus) {}, desc)
                            dispatchToMain {
                                onAnswerCreated(desc.description)
                            }
                        }
                    }, MediaConstraints())
                }
            }, offer)
        }
    }

    fun addRemoteIceCandidate(candidate: String, sdpMid: String?, sdpMLineIndex: Int) {
        val ice = IceCandidate(sdpMid, sdpMLineIndex, candidate)
        if (peerConnection == null || !hasRemoteDescription) {
            synchronized(pendingRemoteIce) {
                pendingRemoteIce += ice
            }
            return
        }

        postToRtcIfReady {
            peerConnection?.addIceCandidate(ice)
        }
    }

    fun close() {
        hasRemoteDescription = false
        startInProgress = false
        pendingStartCallbacks.clear()
        pendingRemoteOfferSdp = null
        synchronized(pendingRemoteIce) {
            pendingRemoteIce.clear()
        }

        val peer = peerConnection
        val currentFactory = factory
        val handler = rtcHandler
        val thread = rtcThread
        peerConnection = null
        factory = null
        rtcHandler = null
        rtcThread = null

        val disposeCompletion = CountDownLatch(1)
        val disposeBlock: () -> Unit = {
            try {
                try {
                    peer?.close()
                } catch (_: Throwable) {
                    // Ignore peer shutdown errors during close.
                }
                try {
                    peer?.dispose()
                } catch (_: Throwable) {
                    // Ignore peer dispose errors during close.
                }
                try {
                    currentFactory?.dispose()
                } catch (_: Throwable) {
                    // Ignore factory dispose errors during close.
                }
                thread?.quitSafely()
            } finally {
                disposeCompletion.countDown()
            }
        }

        if (handler != null && thread != null) {
            if (Looper.myLooper() == thread.looper) {
                disposeBlock()
            } else if (!handler.post(disposeBlock)) {
                disposeBlock()
            } else {
                disposeCompletion.await(CloseDrainTimeoutMs, TimeUnit.MILLISECONDS)
            }
        } else {
            disposeBlock()
        }
    }

    fun destroy() {
        close()

        val currentEglBase = eglBase
        eglBase = null
        try {
            currentEglBase?.release()
        } catch (_: Throwable) {
            // Ignore EGL dispose errors during final destroy.
        }
    }

    private fun createPeerObserver(): PeerConnection.Observer {
        val iceCandidateCallback = onIceCandidate
        val dataChannelCallback = onDataChannel
        return object : PeerConnection.Observer {
            override fun onSignalingChange(newState: PeerConnection.SignalingState) {
                emitStatus("signaling:$newState")
            }

            override fun onIceConnectionChange(newState: PeerConnection.IceConnectionState) {
                emitStatus("ice:$newState")
            }

            override fun onIceConnectionReceivingChange(receiving: Boolean) = Unit

            override fun onIceGatheringChange(newState: PeerConnection.IceGatheringState) {
                emitStatus("gathering:$newState")
            }

            override fun onIceCandidate(candidate: IceCandidate) {
                dispatchToMain {
                    iceCandidateCallback(candidate.sdp, candidate.sdpMid, candidate.sdpMLineIndex)
                }
            }

            override fun onIceCandidatesRemoved(candidates: Array<out IceCandidate>) = Unit

            override fun onAddStream(stream: MediaStream) {
                stream.videoTracks.firstOrNull()?.let { track ->
                    dispatchToMain {
                        onRemoteVideoTrack(track)
                    }
                }
            }

            override fun onRemoveStream(stream: MediaStream) = Unit

            override fun onDataChannel(channel: DataChannel) {
                dispatchToMain {
                    dataChannelCallback(channel)
                }
            }

            override fun onRenegotiationNeeded() = Unit

            override fun onAddTrack(receiver: RtpReceiver, mediaStreams: Array<out MediaStream>) {
                val track = receiver.track()
                if (track is VideoTrack) {
                    dispatchToMain {
                        onRemoteVideoTrack(track)
                    }
                    return
                }

                mediaStreams
                    .firstOrNull()
                    ?.videoTracks
                    ?.firstOrNull()
                    ?.let { candidateTrack ->
                        dispatchToMain {
                            onRemoteVideoTrack(candidateTrack)
                        }
                    }
            }

            override fun onTrack(transceiver: org.webrtc.RtpTransceiver) {
                val track = transceiver.receiver.track()
                if (track is VideoTrack) {
                    dispatchToMain {
                        onRemoteVideoTrack(track)
                    }
                }
            }
        }
    }

    private fun flushPendingRemoteIce(peer: PeerConnection) {
        val queued = synchronized(pendingRemoteIce) {
            if (pendingRemoteIce.isEmpty()) {
                return
            }

            pendingRemoteIce.toList().also {
                pendingRemoteIce.clear()
            }
        }

        queued.forEach { peer.addIceCandidate(it) }
    }

    private fun flushPendingRemoteControlOperations() {
        if (!pendingRemoteOfferSdp.isNullOrBlank()) {
            applyRemoteOfferAndCreateAnswer(pendingRemoteOfferSdp!!)
        } else if (hasRemoteDescription) {
            postToRtcIfReady {
                peerConnection?.let(::flushPendingRemoteIce)
            }
        }
    }

    private fun ensureRtcHandler(): Handler {
        val existing = rtcHandler
        if (existing != null) {
            return existing
        }

        val thread = HandlerThread("UnityRemoteCompanionRtc")
        thread.start()
        val handler = Handler(thread.looper)
        rtcThread = thread
        rtcHandler = handler
        return handler
    }

    private fun postToRtcIfReady(action: () -> Unit) {
        val handler = rtcHandler ?: return
        handler.post(action)
    }

    private fun dispatchToMain(action: () -> Unit) {
        if (Looper.myLooper() == Looper.getMainLooper()) {
            action()
            return
        }

        mainHandler.post(action)
    }

    private fun emitStatus(status: String) {
        dispatchToMain {
            onStatus(status)
        }
    }
}
