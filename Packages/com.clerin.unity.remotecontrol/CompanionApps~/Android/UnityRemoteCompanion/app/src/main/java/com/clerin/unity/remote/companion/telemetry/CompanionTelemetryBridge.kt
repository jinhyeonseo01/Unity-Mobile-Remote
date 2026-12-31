package com.clerin.unity.remote.companion.telemetry

import com.clerin.unity.remote.companion.protocol.ControlMessage
import java.util.ArrayDeque
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch

/**
 * Responsibility: queue and drain companion telemetry control messages.
 * Inputs: telemetry ControlMessage payloads.
 * Outputs: serialized send calls to control transport.
 * Threading: enqueue from any thread, drain on IO coroutine.
 * Failure handling: send callback owns retry/fault behavior.
 */
class CompanionTelemetryBridge(
    private val scope: CoroutineScope,
    private val maxPendingEvents: Int,
    private val sendControl: (ControlMessage) -> Unit
) {
    private val gate = Any()
    private val pendingEvents = ArrayDeque<ControlMessage>()
    private var drainJob: Job? = null

    fun enqueue(message: ControlMessage) {
        synchronized(gate) {
            while (pendingEvents.size >= maxPendingEvents && pendingEvents.isNotEmpty()) {
                pendingEvents.removeFirst()
            }
            pendingEvents.addLast(message)
            if (drainJob?.isActive == true) {
                return
            }

            drainJob = scope.launch(Dispatchers.IO) {
                drain()
            }
        }
    }

    fun clear() {
        synchronized(gate) {
            pendingEvents.clear()
            drainJob?.cancel()
            drainJob = null
        }
    }

    private fun drain() {
        while (true) {
            val nextMessage = synchronized(gate) {
                if (pendingEvents.isEmpty()) {
                    null
                } else {
                    pendingEvents.removeFirst()
                }
            } ?: break

            sendControl(nextMessage)
        }

        synchronized(gate) {
            drainJob = null
            if (pendingEvents.isNotEmpty()) {
                drainJob = scope.launch(Dispatchers.IO) {
                    drain()
                }
            }
        }
    }
}
