package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.protocol.ControlMessage

internal object CompanionLatencyPongFactory {
    fun build(
        type: String,
        sessionId: String?,
        pingId: String?,
        hostTimestampMs: Long?,
        hostVideoFrameTimestampMs: Long?,
        hostVideoFrameSequence: Long?,
        clientReceiveTimestampMs: Long,
        clientSendTimestampMs: Long,
        clientDecodeTimestampMs: Long?,
        clientRenderTimestampMs: Long?
    ): ControlMessage {
        return ControlMessage(
            type = type,
            sessionId = sessionId,
            pingId = pingId,
            hostTimestampMs = hostTimestampMs,
            hostVideoFrameTimestampMs = hostVideoFrameTimestampMs,
            hostVideoFrameSequence = hostVideoFrameSequence,
            clientReceiveTimestampMs = clientReceiveTimestampMs,
            clientSendTimestampMs = clientSendTimestampMs,
            clientDecodeTimestampMs = clientDecodeTimestampMs,
            clientRenderTimestampMs = clientRenderTimestampMs
        )
    }
}
