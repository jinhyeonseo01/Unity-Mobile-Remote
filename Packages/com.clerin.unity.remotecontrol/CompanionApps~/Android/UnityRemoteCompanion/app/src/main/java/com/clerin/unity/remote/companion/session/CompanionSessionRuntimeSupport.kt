package com.clerin.unity.remote.companion.session

import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.protocol.SensorFramePayload
import com.clerin.unity.remote.companion.sensor.SensorCapture

internal data class CompanionRtcTelemetryEvent(
    val telemetryType: String,
    val telemetryPayload: String
)

internal object CompanionRuntimeHintNormalizer {
    fun normalizeVideoBufferFrames(
        bufferFrames: Int,
        minVideoBufferFrames: Int,
        maxVideoBufferFrames: Int
    ): Int {
        return bufferFrames.coerceIn(minVideoBufferFrames, maxVideoBufferFrames)
    }
}

internal class CompanionSensorStreamingController(
    private val activity: AppCompatActivity,
    private val onSensorFrame: (SensorFramePayload) -> Unit
) {
    private var sensorCapture: SensorCapture? = null

    fun sync(
        isActivityStarted: Boolean,
        sensorStreamingEnabled: Boolean
    ) {
        if (!isActivityStarted || !sensorStreamingEnabled) {
            stop()
            return
        }

        if (sensorCapture != null) {
            return
        }

        sensorCapture = SensorCapture(activity, onSensorFrame).also { it.start() }
    }

    fun stop() {
        sensorCapture?.stop()
        sensorCapture = null
    }
}
