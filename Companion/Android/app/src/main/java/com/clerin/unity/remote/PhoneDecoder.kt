package com.clerin.unity.remote

import android.media.MediaCodecInfo
import android.media.MediaCodecInfo.CodecCapabilities
import android.media.MediaCodecList
import android.os.Build

/** Which of the phone's H.264 decoders suits a game, and what it promises. */
object PhoneDecoder {
    const val MIME = "video/avc"

    /** The one to try first: it returns every picture at once, if the phone has such a decoder. */
    val best: MediaCodecInfo? by lazy {
        val decoders = MediaCodecList(MediaCodecList.ALL_CODECS).codecInfos.filter { !it.isEncoder && MIME in it.supportedTypes && !isSoftware(it) }
        val capable = decoders.filter(::isLowLatency)
        // Some chips offer the same decoder twice, once tuned for this.
        capable.find { it.name.endsWith("low_latency") } ?: capable.firstOrNull() ?: decoders.firstOrNull()
    }

    val hasLowLatency get() = best?.let(::isLowLatency) == true

    /** Highest frame rate promised for this size, or 0 when the decoder does not take it. */
    fun maxFps(width: Int, height: Int): Float = try {
        best?.getCapabilitiesForType(MIME)?.videoCapabilities?.getSupportedFrameRatesFor(width, height)?.upper?.toFloat() ?: 0f
    } catch (_: IllegalArgumentException) {
        0f
    }

    private fun isLowLatency(codec: MediaCodecInfo) = Build.VERSION.SDK_INT >= 30 &&
        codec.getCapabilitiesForType(MIME).isFeatureSupported(CodecCapabilities.FEATURE_LowLatency)

    private fun isSoftware(codec: MediaCodecInfo) = if (Build.VERSION.SDK_INT >= 29) codec.isSoftwareOnly
    else codec.name.startsWith("OMX.google") || codec.name.startsWith("c2.android")
}
