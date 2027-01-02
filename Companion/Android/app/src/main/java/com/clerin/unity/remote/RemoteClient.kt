package com.clerin.unity.remote

import android.net.LocalSocket
import android.net.LocalSocketAddress
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import java.io.IOException
import java.nio.ByteBuffer
import kotlin.random.Random

/**
 * Keeps trying to reach the editor through the USB tunnel while started. One socket carries input and state.
 * Video and sound have their own, so a large picture delays neither a touch nor the sound.
 */
class RemoteClient(private val listener: Listener) {
    /** Called on background threads. */
    interface Listener {
        /** What a new connection starts with. */
        fun introduction(): List<Message>
        fun disconnected()
        fun incompatible(appOutdated: Boolean)
        fun state(state: GameState)
        /** Null when no text field has focus. */
        fun keyboard(field: GameField?)
        fun sensors(request: SensorRequest)
        fun videoSize(width: Int, height: Int)
        fun videoFrame(frameId: Long, captureUs: Long, keyFrame: Boolean, data: ByteArray, offset: Int, size: Int)
        /** The game or the connection ended. The next video starts with [videoSize] and a complete picture. */
        fun videoEnded()
        /** [data] holds 16 bit stereo samples. */
        fun sound(mixedUs: Long, sampleRate: Int, data: ByteBuffer)
        fun soundEnded()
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

    /** A socket beside the control socket, which it does not outlive. Connects again when it breaks. */
    private inner class Stream(private val owner: Link, name: String, private val role: Int, private val priority: Int, private val read: (Link) -> Unit) : Thread(name) {
        @Volatile private var link: Link? = null
        @Volatile private var closed = false

        override fun run() {
            Process.setThreadPriority(priority)
            while (!closed && !owner.isClosed) {
                try {
                    connect(role).use {
                        link = it
                        // Either may have closed before it could see this socket.
                        if (!closed && !owner.isClosed) read(it)
                    }
                } catch (_: IOException) {
                } catch (_: RuntimeException) { // a malformed message
                }
                link = null
                if (!closed && !owner.isClosed) sleepQuietly(STREAM_RETRY_MS)
            }
        }

        fun send(message: Message) {
            link?.send(message)
        }

        /** Returns at once; the thread ends by itself. */
        fun close() {
            closed = true
            link?.close()
            interrupt()
        }
    }

    private inner class Run : Thread("control") {
        @Volatile var stopped = false
        @Volatile var control: Link? = null
        @Volatile var video: Stream? = null
        @Volatile var sound: Stream? = null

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
            listener.introduction().forEach(link::send)
            val video = Stream(link, "video", Protocol.ROLE_VIDEO, Process.THREAD_PRIORITY_URGENT_DISPLAY, ::readVideo)
            this.video = video
            video.start()
            try {
                val reader = MessageReader(link.input)
                while (true) {
                    val body = reader.next()
                    when (reader.type) {
                        Protocol.PING -> {
                            link.send(AppMessages.pong(body.getLong(), nowUs()))
                            lastPingUs = nowUs()
                            stalledMs = if (body.remaining() >= 4) body.getInt() else 0
                        }
                        Protocol.STATE -> {
                            val state = EditorMessages.state(body)
                            if (state.hasSound) startSound(link) else endSound()
                            listener.state(state)
                        }
                        Protocol.KEYBOARD -> listener.keyboard(EditorMessages.keyboard(body))
                        Protocol.SENSOR_REQUEST -> listener.sensors(EditorMessages.sensors(body))
                    }
                }
            } finally {
                link.close()
                video.close()
                joinFully(video)
                this.video = null
                endSound()
                listener.sensors(SensorRequest.NONE)
            }
        }

        private fun startSound(owner: Link) {
            if (sound != null) return
            sound = Stream(owner, "sound socket", Protocol.ROLE_SOUND, Process.THREAD_PRIORITY_AUDIO, ::readSound).apply { start() }
        }

        private fun endSound() {
            val old = sound ?: return
            old.close()
            joinFully(old)
            sound = null
            listener.soundEnded()
        }

        private fun readVideo(link: Link) {
            val reader = MessageReader(link.input)
            try {
                while (true) {
                    val body = reader.next()
                    when (reader.type) {
                        Protocol.VIDEO_CONFIG -> listener.videoSize(body.getInt(), body.getInt())
                        Protocol.VIDEO_FRAME -> {
                            val frameId = body.getLong()
                            link.send(AppMessages.videoReceived(frameId, nowUs()))
                            val captureUs = body.getLong()
                            val keyFrame = body.u8() != 0
                            listener.videoFrame(frameId, captureUs, keyFrame, reader.data, Protocol.VIDEO_FRAME_HEADER, reader.length - Protocol.VIDEO_FRAME_HEADER)
                        }
                    }
                }
            } finally {
                listener.videoEnded()
            }
        }

        private fun readSound(link: Link) {
            val reader = MessageReader(link.input)
            while (true) {
                val body = reader.next()
                if (reader.type == Protocol.SOUND) listener.sound(body.getLong(), body.getInt(), body)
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
            current.sound?.close()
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

    fun sendVideo(message: Message) {
        val current = run ?: return
        sender.post { current.video?.send(message) }
    }

    fun sendSound(message: Message) {
        val current = run ?: return
        sender.post { current.sound?.send(message) }
    }

    private fun connect(role: Int): Link {
        val link = Link()
        try {
            link.connect()
            link.setTimeout(HANDSHAKE_MS)
            link.send(AppMessages.hello(role, clientId, BuildConfig.VERSION_NAME))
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
        private const val HANDSHAKE_MS = 3000
        private const val SILENCE_MS = 15000
        private const val RETRY_MS = 400L
        private const val STREAM_RETRY_MS = 200L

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
