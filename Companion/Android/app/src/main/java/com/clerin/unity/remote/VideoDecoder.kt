package com.clerin.unity.remote

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import android.util.Log
import android.view.Surface
import java.nio.ByteBuffer

/**
 * Decodes straight onto the screen's surface and always shows the newest picture.
 * Thread safe; [clearSurface] returns only once the surface is no longer used.
 */
class VideoDecoder(private val events: Events, private val refreshPeriodNs: () -> Long) {
    interface Events {
        fun needKeyFrame()

        /** Called when a picture was handed to the display. Times are microseconds of System.nanoTime. */
        fun shown(frameId: Long, decodedUs: Long, shownUs: Long)
    }

    private val lock = Any()
    private val callbacks = HandlerThread("display clock", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
    private var surface: Surface? = null
    private var width = 0
    private var height = 0
    private var session: Session? = null
    private var useLowLatency = true

    fun setSurface(value: Surface) = synchronized(lock) {
        release()
        surface = value
        events.needKeyFrame()
    }

    fun clearSurface() = synchronized(lock) {
        release()
        surface = null
    }

    fun configure(newWidth: Int, newHeight: Int) = synchronized(lock) {
        release()
        width = newWidth
        height = newHeight
    }

    fun close() {
        clearSurface()
        callbacks.quitSafely()
    }

    fun decode(frameId: Long, captureUs: Long, keyFrame: Boolean, data: ByteArray, offset: Int, size: Int) = synchronized(lock) {
        val target = surface ?: return@synchronized
        try {
            if (session?.failed == true) release()
            if (session == null) {
                if (!keyFrame) return@synchronized events.needKeyFrame()
                session = start(target, data, offset, size) ?: return@synchronized
            }
            if (session?.queue(frameId, captureUs, data, offset, size) == false) {
                // Later frames refer to this one, so start again from a complete picture.
                release()
                events.needKeyFrame()
            }
        } catch (e: IllegalStateException) { // includes MediaCodec.CodecException
            Log.w(TAG, "Decoder failed", e)
            release()
            events.needKeyFrame()
        }
    }

    private fun release() {
        session?.close()
        session = null
    }

    private fun start(target: Surface, data: ByteArray, offset: Int, size: Int): Session? {
        val headers = parameterSets(data, offset, size)
        if (headers.size < 2) {
            events.needKeyFrame()
            return null
        }
        if (useLowLatency) {
            val name = hardware?.name
            if (name != null) {
                try {
                    return Session(MediaCodec.createByCodecName(name), format(headers, true), target)
                } catch (e: Exception) {
                    Log.w(TAG, "$name rejected the low latency setup", e)
                }
            }
            useLowLatency = false
        }
        return Session(MediaCodec.createDecoderByType(MIME), format(headers, false), target)
    }

    private fun format(headers: List<ByteBuffer>, lowLatency: Boolean) =
        MediaFormat.createVideoFormat(MIME, width, height).apply {
            setByteBuffer("csd-0", headers[0])
            setByteBuffer("csd-1", headers[1])
            setInteger(MediaFormat.KEY_PRIORITY, 0)
            if (lowLatency) {
                if (Build.VERSION.SDK_INT >= 30) setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
                // Keeps the decoder's clock up instead of saving power between frames.
                setInteger(MediaFormat.KEY_OPERATING_RATE, Short.MAX_VALUE.toInt())
            }
        }

    private inner class Session(private val codec: MediaCodec, format: MediaFormat, target: Surface) {
        private val captured = LongArray(RING)
        private val pacer = FramePacer()
        private val clock = pacer.Clock(Handler(callbacks.looper), refreshPeriodNs())
        @Volatile private var closing = false
        @Volatile var failed = false
            private set
        private val output = Thread(::show, "video output")

        init {
            try {
                codec.configure(format, target, null, 0)
                codec.start()
            } catch (e: Exception) {
                codec.release()
                throw e
            }
            Log.i(TAG, "Decoding ${width}x$height with ${codec.name}")
            clock.start()
            output.start()
        }

        fun queue(frameId: Long, captureUs: Long, data: ByteArray, offset: Int, size: Int): Boolean {
            val index = codec.dequeueInputBuffer(INPUT_TIMEOUT_US)
            if (index < 0) return false
            val buffer = codec.getInputBuffer(index) ?: return false
            if (buffer.capacity() < size) return false
            captured[(frameId % RING).toInt()] = captureUs
            buffer.clear()
            buffer.put(data, offset, size)
            codec.queueInputBuffer(index, 0, size, frameId * PTS_STEP, 0)
            return true
        }

        private fun show() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY)
            val info = MediaCodec.BufferInfo()
            try {
                while (!closing) {
                    var index = codec.dequeueOutputBuffer(info, 50_000)
                    if (index < 0) continue
                    // Showing an older picture first would only add delay.
                    var frameId = info.presentationTimeUs / PTS_STEP
                    while (true) {
                        val newer = codec.dequeueOutputBuffer(info, 0)
                        if (newer < 0) break
                        codec.releaseOutputBuffer(index, false)
                        index = newer
                        frameId = info.presentationTimeUs / PTS_STEP
                    }
                    val now = System.nanoTime()
                    val target = pacer.schedule(captured[(frameId % RING).toInt()], now)
                    // Half a refresh early, so rounding cannot push it to the next one.
                    codec.releaseOutputBuffer(index, target - pacer.periodNs() / 2)
                    // Not the codec's own "rendered" event: some phones report the requested time there.
                    events.shown(frameId, now / 1000, target / 1000)
                }
            } catch (e: IllegalStateException) {
                if (!closing) Log.w(TAG, "Decoder stopped", e)
                failed = true
            }
        }

        fun close() {
            closing = true
            clock.stop()
            output.join()
            try {
                codec.stop()
            } catch (_: IllegalStateException) {
            }
            codec.release()
        }
    }

    companion object {
        private const val TAG = "UnityRemote"
        private const val MIME = MediaFormat.MIMETYPE_VIDEO_AVC

        /** The decoder to try first; one that returns every picture at once if the phone has it. */
        val hardware: MediaCodecInfo? by lazy {
            val decoders = MediaCodecList(MediaCodecList.ALL_CODECS).codecInfos.filter {
                !it.isEncoder && MIME in it.supportedTypes && !it.name.startsWith("OMX.google") && !it.name.startsWith("c2.android")
            }
            val capable = decoders.filter(::isLowLatency)
            capable.find { it.name.endsWith("low_latency") } ?: capable.firstOrNull() ?: decoders.firstOrNull()
        }

        val hasLowLatency get() = hardware?.let(::isLowLatency) == true

        private fun isLowLatency(codec: MediaCodecInfo) = Build.VERSION.SDK_INT >= 30 &&
            codec.getCapabilitiesForType(MIME).isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency)

        /** Highest frame rate the decoder promises for this size, or 0 when it does not take it. */
        fun maxFps(width: Int, height: Int): Float = try {
            hardware?.getCapabilitiesForType(MIME)?.videoCapabilities?.getSupportedFrameRatesFor(width, height)?.upper?.toFloat() ?: 0f
        } catch (_: IllegalArgumentException) {
            0f
        }

        private const val INPUT_TIMEOUT_US = 50_000L
        private const val RING = 64

        /** Presentation times only identify frames; 1 ms steps survive any rounding in the decoder. */
        private const val PTS_STEP = 1000L

        /** The SPS and PPS at the start of a key frame, each with its start code. */
        fun parameterSets(data: ByteArray, offset: Int, size: Int): List<ByteBuffer> {
            val end = offset + size
            val starts = ArrayList<Int>()
            var i = offset
            while (i + 3 < end) {
                if (data[i].toInt() == 0 && data[i + 1].toInt() == 0 && data[i + 2].toInt() == 1) {
                    starts += i
                    val type = data[i + 3].toInt() and 0x1f
                    if (type == 5 || type == 1) break
                    i += 3
                } else i++
            }
            val sets = ArrayList<ByteBuffer>()
            for (wanted in intArrayOf(7, 8)) {
                val n = starts.indexOfFirst { data[it + 3].toInt() and 0x1f == wanted }
                if (n < 0) return emptyList()
                var stop = starts.getOrElse(n + 1) { end }
                while (stop > starts[n] && data[stop - 1].toInt() == 0) stop--
                val bytes = byteArrayOf(0) + data.copyOfRange(starts[n], stop)
                sets += ByteBuffer.wrap(bytes)
            }
            return sets
        }
    }
}
