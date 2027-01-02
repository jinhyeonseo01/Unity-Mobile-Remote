package com.clerin.unity.remote

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTimestamp
import android.media.AudioTrack
import android.os.Process
import android.util.Log
import java.nio.ByteBuffer

/** Plays the game's sound as soon as possible after it arrives. Thread safe. */
class SoundPlayer(private val audio: AudioManager, private val report: (Message) -> Unit) {
    private var run: Run? = null

    fun play(mixedUs: Long, sampleRate: Int, data: ByteBuffer) = synchronized(this) {
        val current = run ?: Run().also {
            run = it
            it.start()
        }
        current.buffer.write(mixedUs, sampleRate, data)
    }

    fun stop() {
        val old = synchronized(this) { run.also { run = null } }
        old?.finish()
    }

    private inner class Run : Thread("sound") {
        /** Anything else would take Android's slow path. */
        private val rate = AudioTrack.getNativeOutputSampleRate(AudioManager.STREAM_MUSIC)
        private val burst = audio.getProperty(AudioManager.PROPERTY_OUTPUT_FRAMES_PER_BUFFER)?.toIntOrNull()?.coerceIn(48, 2048) ?: 256
        val buffer = SoundBuffer(rate)
        @Volatile private var finished = false

        /** How often this thread did not fill the track in time. */
        private var late = 0

        fun finish() {
            finished = true
            joinFully()
        }

        override fun run() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
            while (!finished) {
                // Ends early when the output goes away, for example with a headset.
                try {
                    playOnce()
                } catch (e: RuntimeException) {
                    Log.w(TAG, "Sound output failed", e)
                }
                if (!finished) sleep(RETRY_MS)
            }
        }

        private fun playOnce() {
            val track = open()
            try {
                val samples = ShortArray(burst * 2)
                val timestamp = AudioTimestamp()
                var written = 0L
                // Filling the track takes no time, so the sound for it would be missing afterwards.
                while (true) {
                    val filled = track.write(samples, 0, samples.size, AudioTrack.WRITE_NON_BLOCKING)
                    if (filled <= 0) break
                    written += filled / 2
                }
                track.play()
                var underruns = track.underrunCount
                var nextReport = rate.toLong()
                while (!finished) {
                    val mixedUs = buffer.read(samples, burst)
                    if (track.write(samples, 0, samples.size) < 0) return
                    written += burst
                    if (track.underrunCount != underruns) {
                        late += track.underrunCount - underruns
                        underruns = track.underrunCount
                        val size = track.setBufferSizeInFrames(track.bufferSizeInFrames + burst)
                        Log.i(TAG, "Sound was late $late times, buffer $size")
                    }
                    if (written < nextReport || mixedUs == 0L || !track.getTimestamp(timestamp)) continue
                    nextReport = written + rate
                    val heardUs = timestamp.nanoTime / 1000 + (written - timestamp.framePosition) * 1_000_000 / rate
                    report(AppMessages.soundPlayed(mixedUs, heardUs, buffer.gaps + late))
                }
            } finally {
                track.release()
            }
        }

        private fun open(): AudioTrack {
            val size = AudioTrack.getMinBufferSize(rate, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT)
            val track = AudioTrack.Builder()
                .setAudioAttributes(
                    AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_GAME).build()
                )
                .setAudioFormat(
                    AudioFormat.Builder().setSampleRate(rate).setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                        .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).build()
                )
                .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
                .setBufferSizeInBytes(size)
                .build()
            // Grows when the phone cannot keep up.
            track.setBufferSizeInFrames(burst * 2)
            Log.i(TAG, "Sound: $rate Hz, $burst frames at once, buffer ${track.bufferSizeInFrames}, mode ${track.performanceMode}")
            return track
        }
    }

    private companion object {
        const val TAG = "UnityRemote"
        const val RETRY_MS = 200L
    }
}
