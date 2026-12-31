package com.clerin.unity.remote.companion.rtc

import java.nio.ByteBuffer
import java.util.ArrayDeque
import org.webrtc.DataChannel

/**
 * Responsibility: own input data-channel selection and critical packet retry queue.
 * Inputs: encoded input payloads and attached WebRTC data channels.
 * Outputs: best-effort/critical packet sends over selected channels.
 * Threading: synchronized critical queue; channel attach/send on caller thread.
 * Failure handling: send failures keep critical payload queued for next open state.
 */
internal class RtcInputChannelMux(
    private val criticalLabel: String,
    private val fastLabel: String,
    private val legacyLabel: String
) {
    private var criticalChannel: DataChannel? = null
    private var fastChannel: DataChannel? = null
    private var legacyChannel: DataChannel? = null
    private val criticalQueueGate = Any()
    private val pendingCriticalPackets = ArrayDeque<ByteArray>()

    fun attachChannel(channel: DataChannel) {
        when (channel.label()) {
            criticalLabel -> criticalChannel = channel
            fastLabel -> fastChannel = channel
            legacyLabel -> legacyChannel = channel
            else -> legacyChannel = channel
        }
    }

    fun hasAnyOpenChannel(): Boolean {
        return isOpen(criticalChannel) || isOpen(fastChannel) || isOpen(legacyChannel)
    }

    fun sendInputBinary(payload: ByteArray, lowLatency: Boolean, mustDeliver: Boolean): Boolean {
        if (payload.isEmpty()) {
            return false
        }

        if (mustDeliver) {
            if (hasPendingCriticalPayloads()) {
                enqueuePendingCriticalPayload(payload)
                flushPendingCriticalInputs()
                return true
            }

            if (trySendCriticalPayload(payload)) {
                return true
            }

            enqueuePendingCriticalPayload(payload)
            return true
        }

        val channel = resolveSendChannel(lowLatency) ?: return false
        return trySendOnChannel(channel, payload)
    }

    fun flushPendingCriticalInputs() {
        while (true) {
            val payload = synchronized(criticalQueueGate) {
                if (pendingCriticalPackets.isEmpty()) {
                    null
                } else {
                    pendingCriticalPackets.first()
                }
            } ?: return

            val channel = resolveReliableSendChannel() ?: return
            if (!trySendOnChannel(channel, payload)) {
                return
            }

            synchronized(criticalQueueGate) {
                if (pendingCriticalPackets.isNotEmpty()) {
                    pendingCriticalPackets.removeFirst()
                }
            }
        }
    }

    fun closeAndDisposeChannels() {
        val channels = linkedSetOf<DataChannel>()
        criticalChannel?.let { channels += it }
        fastChannel?.let { channels += it }
        legacyChannel?.let { channels += it }
        channels.forEach { channel ->
            try {
                channel.close()
            } catch (_: Throwable) {
                // Ignore channel close races on teardown.
            }
            try {
                channel.dispose()
            } catch (_: Throwable) {
                // Ignore channel dispose races on teardown.
            }
        }

        clear()
    }

    fun clear() {
        synchronized(criticalQueueGate) {
            pendingCriticalPackets.clear()
        }
        criticalChannel = null
        fastChannel = null
        legacyChannel = null
    }

    private fun trySendCriticalPayload(payload: ByteArray): Boolean {
        val channel = resolveReliableSendChannel() ?: return false
        return trySendOnChannel(channel, payload)
    }

    private fun hasPendingCriticalPayloads(): Boolean {
        return synchronized(criticalQueueGate) {
            pendingCriticalPackets.isNotEmpty()
        }
    }

    private fun enqueuePendingCriticalPayload(payload: ByteArray) {
        synchronized(criticalQueueGate) {
            pendingCriticalPackets.addLast(payload.copyOf())
        }
    }

    private fun trySendOnChannel(channel: DataChannel, payload: ByteArray): Boolean {
        if (!isOpen(channel)) {
            return false
        }

        return try {
            val buffer = DataChannel.Buffer(ByteBuffer.wrap(payload), true)
            channel.send(buffer)
        } catch (_: Throwable) {
            false
        }
    }

    private fun resolveSendChannel(lowLatency: Boolean): DataChannel? {
        if (lowLatency && isOpen(fastChannel)) {
            return fastChannel
        }

        if (isOpen(criticalChannel)) {
            return criticalChannel
        }

        if (isOpen(legacyChannel)) {
            return legacyChannel
        }

        if (isOpen(fastChannel)) {
            return fastChannel
        }

        return null
    }

    private fun resolveReliableSendChannel(): DataChannel? {
        if (isOpen(criticalChannel)) {
            return criticalChannel
        }

        if (isOpen(legacyChannel)) {
            return legacyChannel
        }

        return null
    }

    private fun isOpen(channel: DataChannel?): Boolean {
        return channel?.state() == DataChannel.State.OPEN
    }
}
