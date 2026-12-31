package com.clerin.unity.remote.companion.protocol

import org.json.JSONObject

data class ControlMessage(
    val type: String,
    val sessionId: String? = null,
    val selectedDeviceId: String? = null,
    val clientId: String? = null,
    val deviceId: String? = null,
    val displayName: String? = null,
    val platform: String? = null,
    val appVersion: String? = null,
    val supportsTouch: Boolean? = null,
    val supportsSensors: Boolean? = null,
    val screenWidth: Int? = null,
    val screenHeight: Int? = null,
    val hostState: String? = null,
    val enableManualIpFallback: Boolean? = null,
    val enableSensors: Int? = null,
    val decodeOnlyVideo: Int? = null,
    val videoBufferFrames: Int? = null,
    val videoBufferMs: Int? = null,
    val targetFrameRate: Int? = null,
    val pairingToken: String? = null,
    val pingId: String? = null,
    val hostTimestampMs: Long? = null,
    val hostVideoFrameTimestampMs: Long? = null,
    val hostVideoFrameSequence: Long? = null,
    val clientReceiveTimestampMs: Long? = null,
    val clientSendTimestampMs: Long? = null,
    val clientDecodeTimestampMs: Long? = null,
    val clientRenderTimestampMs: Long? = null,
    val telemetryType: String? = null,
    val telemetryPayload: String? = null,
    val sdpType: String? = null,
    val sdp: String? = null,
    val candidate: String? = null,
    val sdpMid: String? = null,
    val sdpMLineIndex: Int? = null,
    val error: String? = null
) {
    fun toJson(): String {
        val json = JSONObject()
        json.put("type", type)
        sessionId?.let { json.put("sessionId", it) }
        selectedDeviceId?.let { json.put("selectedDeviceId", it) }
        clientId?.let { json.put("clientId", it) }
        deviceId?.let { json.put("deviceId", it) }
        displayName?.let { json.put("displayName", it) }
        platform?.let { json.put("platform", it) }
        appVersion?.let { json.put("appVersion", it) }
        supportsTouch?.let { json.put("supportsTouch", it) }
        supportsSensors?.let { json.put("supportsSensors", it) }
        screenWidth?.let { json.put("screenWidth", it) }
        screenHeight?.let { json.put("screenHeight", it) }
        hostState?.let { json.put("hostState", it) }
        enableManualIpFallback?.let { json.put("enableManualIpFallback", it) }
        enableSensors?.let { json.put("enableSensors", it) }
        decodeOnlyVideo?.let { json.put("decodeOnlyVideo", it) }
        videoBufferFrames?.let { json.put("videoBufferFrames", it) }
        videoBufferMs?.let { json.put("videoBufferMs", it) }
        targetFrameRate?.let { json.put("targetFrameRate", it) }
        pairingToken?.let { json.put("pairingToken", it) }
        pingId?.let { json.put("pingId", it) }
        hostTimestampMs?.let { json.put("hostTimestampMs", it) }
        hostVideoFrameTimestampMs?.let { json.put("hostVideoFrameTimestampMs", it) }
        hostVideoFrameSequence?.let { json.put("hostVideoFrameSequence", it) }
        clientReceiveTimestampMs?.let { json.put("clientReceiveTimestampMs", it) }
        clientSendTimestampMs?.let { json.put("clientSendTimestampMs", it) }
        clientDecodeTimestampMs?.let { json.put("clientDecodeTimestampMs", it) }
        clientRenderTimestampMs?.let { json.put("clientRenderTimestampMs", it) }
        telemetryType?.let { json.put("telemetryType", it) }
        telemetryPayload?.let { json.put("telemetryPayload", it) }
        sdpType?.let { json.put("sdpType", it) }
        sdp?.let { json.put("sdp", it) }
        candidate?.let { json.put("candidate", it) }
        sdpMid?.let { json.put("sdpMid", it) }
        sdpMLineIndex?.let { json.put("sdpMLineIndex", it) }
        error?.let { json.put("error", it) }
        return json.toString()
    }

    companion object {
        fun fromJson(raw: String): ControlMessage? {
            return try {
                val json = JSONObject(raw)
                val type = json.optString("type")
                if (type.isBlank()) {
                    null
                } else {
                    ControlMessage(
                        type = type,
                        sessionId = json.optString("sessionId").ifBlank { null },
                        selectedDeviceId = json.optString("selectedDeviceId").ifBlank { null },
                        clientId = json.optString("clientId").ifBlank { null },
                        deviceId = json.optString("deviceId").ifBlank { null },
                        displayName = json.optString("displayName").ifBlank { null },
                        platform = json.optString("platform").ifBlank { null },
                        appVersion = json.optString("appVersion").ifBlank { null },
                        supportsTouch = json.optBoolean("supportsTouch", false),
                        supportsSensors = json.optBoolean("supportsSensors", false),
                        screenWidth = if (json.has("screenWidth")) json.optInt("screenWidth") else null,
                        screenHeight = if (json.has("screenHeight")) json.optInt("screenHeight") else null,
                        hostState = json.optString("hostState").ifBlank { null },
                        enableManualIpFallback = if (json.has("enableManualIpFallback")) json.optBoolean("enableManualIpFallback") else null,
                        enableSensors = if (json.has("enableSensors")) json.optInt("enableSensors").takeIf { it >= 0 } else null,
                        decodeOnlyVideo = if (json.has("decodeOnlyVideo")) json.optInt("decodeOnlyVideo").takeIf { it >= 0 } else null,
                        videoBufferFrames = resolveVideoBufferFrames(json),
                        videoBufferMs = if (json.has("videoBufferMs")) json.optInt("videoBufferMs").takeIf { it >= 0 } else null,
                        targetFrameRate = if (json.has("targetFrameRate")) json.optInt("targetFrameRate").takeIf { it > 0 } else null,
                        pairingToken = json.optString("pairingToken").ifBlank { null },
                        pingId = json.optString("pingId").ifBlank { null },
                        hostTimestampMs = if (json.has("hostTimestampMs")) json.optLong("hostTimestampMs") else null,
                        hostVideoFrameTimestampMs = if (json.has("hostVideoFrameTimestampMs")) json.optLong("hostVideoFrameTimestampMs") else null,
                        hostVideoFrameSequence = if (json.has("hostVideoFrameSequence")) json.optLong("hostVideoFrameSequence") else null,
                        clientReceiveTimestampMs = if (json.has("clientReceiveTimestampMs")) json.optLong("clientReceiveTimestampMs") else null,
                        clientSendTimestampMs = if (json.has("clientSendTimestampMs")) json.optLong("clientSendTimestampMs") else null,
                        clientDecodeTimestampMs = if (json.has("clientDecodeTimestampMs")) json.optLong("clientDecodeTimestampMs") else null,
                        clientRenderTimestampMs = if (json.has("clientRenderTimestampMs")) json.optLong("clientRenderTimestampMs") else null,
                        telemetryType = json.optString("telemetryType").ifBlank { null },
                        telemetryPayload = json.optString("telemetryPayload").ifBlank { null },
                        sdpType = json.optString("sdpType").ifBlank { null },
                        sdp = json.optString("sdp").ifBlank { null },
                        candidate = json.optString("candidate").ifBlank { null },
                        sdpMid = json.optString("sdpMid").ifBlank { null },
                        sdpMLineIndex = if (json.has("sdpMLineIndex")) json.optInt("sdpMLineIndex") else null,
                        error = json.optString("error").ifBlank { null }
                    )
                }
            } catch (_: Throwable) {
                null
            }
        }

        private fun resolveVideoBufferFrames(json: JSONObject): Int? {
            if (json.has("videoBufferFrames")) {
                return json.optInt("videoBufferFrames").takeIf { it >= 0 }
            }

            // Legacy host compatibility: old payload only had ms-based buffering.
            val legacyMs = if (json.has("videoBufferMs")) json.optInt("videoBufferMs") else -1
            return if (legacyMs < 0) {
                null
            } else if (legacyMs <= 0) {
                0
            } else {
                2
            }
        }
    }
}

data class HostDiscoveryResponse(
    val serviceType: String,
    val hostName: String,
    val hostAddress: String,
    val standbyPort: Int,
    val discoveryPort: Int,
    val enableMdnsDiscovery: Boolean,
    val enableManualIpFallback: Boolean,
    val app: String,
    val appVersion: String,
    val hostState: String
) {
    companion object {
        fun fromJson(raw: String): HostDiscoveryResponse? {
            return try {
                val json = JSONObject(raw)
                HostDiscoveryResponse(
                    serviceType = json.optString("serviceType"),
                    hostName = json.optString("hostName"),
                    hostAddress = json.optString("hostAddress"),
                    standbyPort = json.optInt("standbyPort", 19090),
                    discoveryPort = json.optInt("discoveryPort", 19091),
                    enableMdnsDiscovery = json.optBoolean("enableMdnsDiscovery", true),
                    enableManualIpFallback = json.optBoolean("enableManualIpFallback", true),
                    app = json.optString("app"),
                    appVersion = json.optString("appVersion"),
                    hostState = json.optString("hostState")
                )
            } catch (_: Throwable) {
                null
            }
        }
    }
}
