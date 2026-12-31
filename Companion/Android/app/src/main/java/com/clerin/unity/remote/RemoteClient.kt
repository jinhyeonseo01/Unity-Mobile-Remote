package com.clerin.unity.remote

import android.net.LocalSocket
import android.net.LocalSocketAddress
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import java.io.IOException
import java.nio.ByteBuffer
import kotlin.random.Random

/** What the editor says about the game. */
class GameState(val play: PlayState, val orientations: Int, private val flags: Int, val project: String, val error: String) {
    val insideSafeArea get() = flags and 1 != 0
    val viewHidden get() = flags and 2 != 0
}

enum class PlayState { EDITING, PLAYING, PAUSED }

/**
 * Keeps trying to reach the editor through the USB tunnel while started. One socket carries input and
 * state, the other only video, so a large picture never delays a touch.
 */
class RemoteClient(private val listener: Listener) {
    /** Called on background threads. */
    interface Listener {
        /** Sent on every connection and again through [sendDeviceInfo]. */
        fun deviceInfo(): Message
        fun environment(): Message
        fun disconnected()
        fun incompatible(appOutdated: Boolean)
        fun state(state: GameState)
        /** Null when no text field has focus. */
        fun keyboard(field: GameField?)
        fun sensors(mask: Int)
        fun videoSize(width: Int, height: Int)
        fun videoFrame(frameId: Long, captureUs: Long, keyFrame: Boolean, data: ByteArray, offset: Int, size: Int)
    }

    /** The unix socket that adb forwards over USB. */
    private class Link : AutoCloseable {
        private val socket = LocalSocket()
        val input get() = socket.inputStream!!
        private val output by lazy { socket.outputStream!! }

        @Volatile var isClosed = false
            private set

        fun connect() = socket.connect(LocalSocketAddress(Protocol.SOCKET))

        fun setTimeout(ms: Int) {
            socket.soTimeout = ms
        }

        /** The connection's reader notices the failure, so senders do not need to. */
        fun send(message: Message) = synchronized(output) {
            try {
                output.send(message)
            } catch (_: IOException) {
                close()
            }
        }

        /** Also wakes up a thread that is reading. */
        override fun close() {
            isClosed = true
            try {
                socket.shutdownInput()
                socket.shutdownOutput()
            } catch (_: IOException) {
            }
            try {
                socket.close()
            } catch (_: IOException) {
            }
        }
    }

    private class Incompatible(val appOutdated: Boolean) : IOException()

    private inner class Run : Thread("control") {
        @Volatile var stopped = false
        @Volatile var control: Link? = null
        @Volatile var video: Link? = null

        override fun run() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY)
            while (!stopped) {
                try {
                    connect(Protocol.ROLE_CONTROL).use { runControl(it) }
                } catch (e: Incompatible) {
                    if (!stopped) listener.incompatible(e.appOutdated)
                } catch (_: IOException) {
                    if (!stopped) listener.disconnected()
                } catch (_: RuntimeException) { // a malformed message
                    if (!stopped) listener.disconnected()
                }
                control = null
                if (!stopped) sleepQuietly(RETRY_MS)
            }
        }

        private fun runControl(link: Link) {
            control = link
            if (stopped) return
            // Unplugging closes the socket at once. The time only has to outlast a stop at a breakpoint.
            lastPingUs = nowUs()
            link.setTimeout(SILENCE_MS)
            link.send(listener.deviceInfo())
            link.send(listener.environment())
            val videoThread = Thread({ runVideo(link) }, "video")
            videoThread.start()
            try {
                val reader = MessageReader(link.input)
                while (true) {
                    val body = reader.next()
                    when (reader.type) {
                        Protocol.PING -> {
                            link.send(Message(Protocol.PONG).i64(body.getLong()).i64(nowUs()))
                            lastPingUs = nowUs()
                            stalledMs = if (body.remaining() >= 4) body.getInt() else 0
                        }
                        Protocol.STATE -> listener.state(readState(body))
                        Protocol.KEYBOARD -> listener.keyboard(readField(body))
                        Protocol.SENSOR_REQUEST -> listener.sensors(body.getInt())
                    }
                }
            } finally {
                link.close()
                video?.close()
                joinFully(videoThread)
                listener.sensors(0)
            }
        }

        private fun runVideo(owner: Link) {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY)
            while (!stopped && !owner.isClosed) {
                try {
                    connect(Protocol.ROLE_VIDEO).use { link ->
                        video = link
                        // The owner may have closed before it could see this socket.
                        if (owner.isClosed) return
                        readVideo(link)
                    }
                } catch (_: IOException) {
                } catch (_: RuntimeException) {
                }
                video = null
                if (!stopped && !owner.isClosed) sleepQuietly(VIDEO_RETRY_MS)
            }
        }

        private fun readVideo(link: Link) {
            val reader = MessageReader(link.input)
            while (true) {
                val body = reader.next()
                when (reader.type) {
                    Protocol.VIDEO_CONFIG -> listener.videoSize(body.getInt(), body.getInt())
                    Protocol.VIDEO_FRAME -> {
                        val frameId = body.getLong()
                        link.send(Message(Protocol.VIDEO_RECEIVED).i64(frameId).i64(nowUs()))
                        val captureUs = body.getLong()
                        val keyFrame = body.u8() != 0
                        listener.videoFrame(frameId, captureUs, keyFrame, reader.data, Protocol.VIDEO_FRAME_HEADER, reader.length - Protocol.VIDEO_FRAME_HEADER)
                    }
                }
            }
        }
    }

    private val clientId = Random.nextLong()
    private val senderThread = HandlerThread("input", Process.THREAD_PRIORITY_URGENT_DISPLAY).apply { start() }
    private val sender = Handler(senderThread.looper)
    private var run: Run? = null
    @Volatile private var lastPingUs = 0L
    @Volatile private var stalledMs = 0

    /** How long the editor has been busy, in milliseconds; a working one stays below 500. */
    fun editorStalledMs() = maxOf((nowUs() - lastPingUs) / 1000, stalledMs.toLong())

    fun start() {
        if (run != null) return
        run = Run().apply { start() }
    }

    fun stop() {
        val current = run ?: return
        run = null
        current.stopped = true
        current.interrupt()
        sender.post {
            current.control?.close()
            current.video?.close()
        }
    }

    fun close() {
        stop()
        senderThread.quitSafely()
    }

    /** Never blocks; may be called on the main thread. */
    fun send(message: Message) {
        val current = run ?: return
        sender.post { current.control?.send(message) }
    }

    fun sendDeviceInfo() = send(listener.deviceInfo())

    fun sendVideo(message: Message) {
        val current = run ?: return
        sender.post { current.video?.send(message) }
    }

    private fun connect(role: Int): Link {
        val link = Link()
        try {
            link.connect()
            link.setTimeout(HANDSHAKE_MS)
            link.send(Protocol.hello(role, clientId, BuildConfig.VERSION_NAME))
            val reader = MessageReader(link.input)
            val body = reader.next()
            if (reader.type != Protocol.HELLO_ACK || body.getInt() != Protocol.MAGIC) throw IOException("Not a Unity editor")
            body.getInt() // protocol range; the editor already decided
            when (body.u8()) {
                1 -> throw Incompatible(appOutdated = true)
                2 -> throw Incompatible(appOutdated = false)
            }
            link.setTimeout(0)
            return link
        } catch (e: Exception) {
            link.close()
            throw e
        }
    }

    companion object {
        fun readState(body: ByteBuffer) =
            GameState(PlayState.entries.getOrElse(body.u8()) { PlayState.EDITING }, body.u8(), body.u8(), body.str(), body.str())

        fun readField(body: ByteBuffer): GameField? {
            val visible = body.u8() != 0
            val id = body.getInt()
            if (!visible) return null
            val revision = body.getInt()
            val type = body.u8()
            val flags = body.u8()
            return GameField(id, revision, type, flags and 1 != 0, flags and 2 != 0, body.getInt(), body.str(), body.str())
        }

        private const val HANDSHAKE_MS = 3000
        private const val SILENCE_MS = 15000
        private const val RETRY_MS = 400L
        private const val VIDEO_RETRY_MS = 200L

        fun nowUs() = System.nanoTime() / 1000

        /** [stop] interrupts to end a sleep; it can arrive here too, but the thread is about to finish anyway. */
        private fun joinFully(thread: Thread) {
            while (thread.isAlive) {
                try {
                    thread.join()
                } catch (_: InterruptedException) {
                }
            }
        }

        private fun sleepQuietly(ms: Long) = try {
            Thread.sleep(ms)
        } catch (_: InterruptedException) {
        }
    }
}
