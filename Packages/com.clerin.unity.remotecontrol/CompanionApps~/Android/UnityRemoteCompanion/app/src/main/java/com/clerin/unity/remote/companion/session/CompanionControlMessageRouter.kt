package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.protocol.ControlMessage

/**
 * Responsibility: route host control messages to explicit companion use-cases.
 * Inputs: parsed ControlMessage.
 * Outputs: typed callbacks per control message category.
 * Threading: caller-owned (MainActivity dispatch thread).
 * Failure handling: unknown messages are forwarded to onUnhandled callback.
 */
class CompanionControlMessageRouter(
    private val onHostState: (ControlMessage) -> Unit,
    private val onStartSession: (ControlMessage) -> Unit,
    private val onLeaseGranted: (ControlMessage) -> Unit,
    private val onStopOrLeaseRevoked: () -> Unit,
    private val onOffer: (ControlMessage) -> Unit,
    private val onIceCandidate: (ControlMessage) -> Unit,
    private val onError: (ControlMessage) -> Unit,
    private val onUnhandled: (ControlMessage) -> Unit
) {
    companion object {
        private const val MsgHostState = "host_state"
        private const val MsgStartSession = "start_session"
        private const val MsgLeaseGranted = "lease_granted"
        private const val MsgStopSession = "stop_session"
        private const val MsgLeaseRevoked = "lease_revoked"
        private const val MsgOffer = "offer"
        private const val MsgIceCandidate = "ice_candidate"
        private const val MsgError = "error"
    }

    fun route(message: ControlMessage) {
        when (message.type) {
            MsgHostState -> onHostState(message)
            MsgStartSession -> onStartSession(message)
            MsgLeaseGranted -> onLeaseGranted(message)
            MsgStopSession, MsgLeaseRevoked -> onStopOrLeaseRevoked()
            MsgOffer -> onOffer(message)
            MsgIceCandidate -> onIceCandidate(message)
            MsgError -> onError(message)
            else -> onUnhandled(message)
        }
    }
}
