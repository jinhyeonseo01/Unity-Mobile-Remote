package com.clerin.unity.remote.companion.net

import com.clerin.unity.remote.companion.protocol.ControlMessage
import java.io.BufferedReader
import java.io.BufferedWriter
import java.io.IOException
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.util.concurrent.Executors
import java.util.concurrent.Future
import java.util.concurrent.TimeUnit
import java.util.concurrent.TimeoutException

class SessionClient(
    private val onMessage: (ControlMessage) -> Unit,
    private val onConnected: () -> Unit,
    private val onClosed: (String) -> Unit,
    private val onError: (String) -> Unit
) {
    private val ioExecutor = Executors.newSingleThreadExecutor { runnable ->
        Thread(runnable, "SessionClient-Read").apply { isDaemon = true }
    }
    // Keep control-channel writes serialized on a dedicated worker to avoid UI-thread socket races.
    private val writeExecutor = Executors.newSingleThreadExecutor { runnable ->
        Thread(runnable, "SessionClient-Write").apply { isDaemon = true }
    }
    private val ioGate = Any()

    private var socket: Socket? = null
    private var writer: BufferedWriter? = null
    private var readLoopTask: Future<*>? = null

    // Connection flags are read from multiple threads (socket worker + UI thread).
    @Volatile private var closeNotified = false
    @Volatile private var connected = false
    @Volatile private var active = false
    @Volatile private var manualCloseRequested = false
    @Volatile private var connectionGeneration = 0L
    @Volatile private var closeReason = "unknown"

    /**
     * Establishes a fresh control TCP connection.
     * Protocol: newline-delimited UTF-8 JSON control messages.
     */
    fun connect(host: String, port: Int) {
        closeInternal(notifyClosed = false, reason = "connect_reset")
        bumpConnectionGeneration()

        closeNotified = false
        connected = false
        active = true
        manualCloseRequested = false
        closeReason = "connecting"

        readLoopTask = ioExecutor.submit {
            try {
                val socketRef = Socket()
                socketRef.tcpNoDelay = true
                socketRef.keepAlive = true
                socketRef.connect(InetSocketAddress(host, port), 2000)

                val reader = BufferedReader(
                    InputStreamReader(socketRef.getInputStream(), StandardCharsets.UTF_8)
                )
                val writerRef = BufferedWriter(
                    OutputStreamWriter(socketRef.getOutputStream(), StandardCharsets.UTF_8)
                )

                synchronized(ioGate) {
                    socket = socketRef
                    writer = writerRef
                }

                connected = true
                try {
                    onConnected()
                } catch (t: Throwable) {
                    onError(t.message ?: "on_connected_handler_failed")
                }

                while (true) {
                    val line = reader.readLine() ?: break
                    if (line.isBlank()) {
                        continue
                    }

                    val message = ControlMessage.fromJson(line) ?: continue
                    try {
                        onMessage(message)
                    } catch (t: Throwable) {
                        onError(t.message ?: "control_message_handler_failed")
                    }
                }
            } catch (t: Throwable) {
                if (!manualCloseRequested) {
                    closeReason = "read_error:${t.javaClass.simpleName}"
                    onError(t.message ?: "socket_failure")
                }
            } finally {
                if (!manualCloseRequested && closeReason == "connecting") {
                    closeReason = "remote_eof"
                }
                markDisconnected(notifyClosed = false)
                closeSocketResources()
                notifyClosedOnce()
            }
        }
    }

    fun send(message: ControlMessage): Boolean {
        if (!connected || !active) {
            return false
        }

        return try {
            val payload = message.toJson()
            val generation = connectionGeneration
            val writeFuture = writeExecutor.submit<Boolean> {
                synchronized(ioGate) {
                    if (generation != connectionGeneration || !connected || !active) {
                        return@submit false
                    }

                    val writerRef = writer ?: return@submit false
                    writerRef.write(payload)
                    writerRef.newLine()
                    writerRef.flush()
                    true
                }
            }
            writeFuture.get(1200L, TimeUnit.MILLISECONDS)
        } catch (t: TimeoutException) {
            handleSendFailure(IOException("write_timeout"))
            false
        } catch (t: Throwable) {
            handleSendFailure(t)
            false
        }
    }

    fun sendImmediate(message: ControlMessage): Boolean {
        if (!connected || !active) {
            return false
        }

        return try {
            val payload = message.toJson()
            synchronized(ioGate) {
                if (!connected || !active) {
                    false
                } else {
                    val writerRef = writer
                    if (writerRef == null) {
                        false
                    } else {
                        writerRef.write(payload)
                        writerRef.newLine()
                        writerRef.flush()
                        true
                    }
                }
            }
        } catch (t: Throwable) {
            handleSendFailure(t)
            false
        }
    }

    fun close() {
        closeInternal(notifyClosed = true, reason = "manual_close")
    }

    /**
     * Releases socket resources on Activity destroy.
     */
    fun shutdown() {
        closeInternal(notifyClosed = true, reason = "shutdown")
        ioExecutor.shutdownNow()
        writeExecutor.shutdownNow()
    }

    fun isConnected(): Boolean = connected
    fun isActive(): Boolean = active

    /**
     * Centralized disconnect state transition to keep callback behavior consistent.
     */
    private fun markDisconnected(notifyClosed: Boolean) {
        connected = false
        active = false
        if (notifyClosed) {
            notifyClosedOnce()
        }
    }

    private fun closeInternal(notifyClosed: Boolean, reason: String) {
        manualCloseRequested = true
        closeReason = reason
        bumpConnectionGeneration()
        markDisconnected(notifyClosed = false)
        closeSocketResources()

        readLoopTask?.cancel(true)
        readLoopTask = null

        if (notifyClosed) {
            notifyClosedOnce()
        }
    }

    private fun closeSocketResources() {
        synchronized(ioGate) {
            try {
                writer?.flush()
            } catch (_: Throwable) {
                // Ignore flush failures during teardown.
            }

            try {
                writer?.close()
            } catch (_: Throwable) {
                // Ignore writer close failures.
            }
            writer = null

            try {
                socket?.close()
            } catch (_: Throwable) {
                // Ignore socket close failures.
            }
            socket = null
        }
    }

    private fun notifyClosedOnce() {
        if (!closeNotified) {
            closeNotified = true
            try {
                onClosed(closeReason)
            } catch (t: Throwable) {
                onError(t.message ?: "on_closed_handler_failed")
            }
        }
    }

    private fun handleSendFailure(t: Throwable) {
        val alreadyDisconnected = !connected || !active
        closeReason = "send_failure:${t.javaClass.simpleName}"
        markDisconnected(notifyClosed = false)
        closeSocketResources()
        if (!manualCloseRequested && !alreadyDisconnected) {
            val detail = t.message?.takeIf { it.isNotBlank() }
                ?: "${t::class.java.simpleName}:no_message"
            onError(detail)
        }
        notifyClosedOnce()
    }

    private fun bumpConnectionGeneration(): Long {
        connectionGeneration += 1L
        return connectionGeneration
    }
}
