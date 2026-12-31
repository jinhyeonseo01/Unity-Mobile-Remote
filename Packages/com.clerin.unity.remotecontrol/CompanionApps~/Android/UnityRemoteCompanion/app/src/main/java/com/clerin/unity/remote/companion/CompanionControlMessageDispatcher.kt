package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.protocol.ControlMessage

internal class CompanionControlMessageDispatcher(
    private val isMainThread: () -> Boolean,
    private val runOnMainThread: (() -> Unit) -> Unit,
    private val noteControlMessageReceived: () -> Unit,
    private val completeHostHandshakeIfPending: () -> Unit,
    private val handlePingControlMessage: (ControlMessage) -> Unit,
    private val routeControlMessage: (ControlMessage) -> Unit,
    private val onRuntimeThrowable: (String, Throwable) -> Unit,
    private val pingMessageType: String = CompanionAppConfig.Protocol.msgPing
) {
    fun dispatch(message: ControlMessage) {
        noteControlMessageReceived()
        if (message.type == pingMessageType) {
            dispatchPing(message)
            return
        }

        if (!isMainThread()) {
            runOnMainThread { dispatchOnMainThread(message) }
            return
        }

        dispatchOnMainThread(message)
    }

    private fun dispatchPing(message: ControlMessage) {
        if (isMainThread()) {
            completeHostHandshakeIfPending()
        } else {
            runOnMainThread { completeHostHandshakeIfPending() }
        }
        handlePingControlMessage(message)
    }

    private fun dispatchOnMainThread(message: ControlMessage) {
        try {
            completeHostHandshakeIfPending()
            routeControlMessage(message)
        } catch (t: Throwable) {
            onRuntimeThrowable("handleControlMessage:${message.type}", t)
        }
    }
}
