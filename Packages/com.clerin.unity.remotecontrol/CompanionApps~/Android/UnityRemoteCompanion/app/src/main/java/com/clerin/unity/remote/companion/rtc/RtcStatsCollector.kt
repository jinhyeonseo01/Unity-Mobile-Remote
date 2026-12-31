package com.clerin.unity.remote.companion.rtc

import kotlin.math.max

internal data class DecodeNetworkStatsSnapshot(
    val capturedRealtimeMs: Long,
    val bytesReceived: Long,
    val bytesReceivedDelta: Long,
    val receiveBytesPerSecond: Long,
    val packetsReceived: Long,
    val packetsReceivedDelta: Long,
    val packetsLost: Long,
    val packetsLostDelta: Long,
    val framesDecoded: Long,
    val framesDecodedDelta: Long,
    val freezeCount: Long,
    val freezeCountDelta: Long,
    val jitterMs: Long,
    val jitterBufferAvgMs: Long,
    val jitterBufferDelayTotalSec: Double,
    val jitterBufferEmittedCount: Long,
    val jitterBufferEmittedDelta: Long,
    val jitterBufferAvgDeltaMs: Long,
    val roundTripTimeMs: Long
)

internal data class DecodeJitterSampleResult(
    val jitterSpikeDetected: Boolean,
    val telemetryPayload: String?
)

/**
 * Responsibility: track decode pacing and emit jitter-spike telemetry payloads.
 * Inputs: decoded frame cadence + optional network stats snapshot.
 * Outputs: v2 jitter payload string for host telemetry channel.
 * Threading: caller-owned thread (decode callback).
 * Failure handling: non-spike/invalid samples return null without side effects.
 */
internal class RtcStatsCollector {
    private companion object {
        private const val DecodeIntervalEstimateAlpha = 0.15
        private const val DecodeIntervalEstimateMinMs = 6.0
        private const val DecodeIntervalEstimateMaxMs = 100.0
        private const val DecodeJitterSpikeRatio = 1.8
        private const val DecodeJitterSpikeMinDeltaMs = 20L
        private const val DecodeJitterReportMinGapMs = 250L
        private const val DecodeJitterEscalationMinDeltaMs = 12L
        private const val DecodeJitterEscalationRatio = 1.25
        private const val DecodeJitterRecoveryRatio = 0.75
    }

    private var estimatedDecodeIntervalMs = 16.0
    private var lastDecodedRealtimeMs = 0L
    private var decodedFrameCount = 0L
    private var lastSpikeDecodedFrameCount = 0L
    private var lastDecodeJitterLogRealtimeMs = 0L
    private var lastReportedDecodeJitterDeltaMs = 0L
    private var decodeJitterBurstActive = false
    private var pendingDecodeJitterSpikeCount = 0

    fun reset() {
        estimatedDecodeIntervalMs = 16.0
        lastDecodedRealtimeMs = 0L
        decodedFrameCount = 0L
        lastSpikeDecodedFrameCount = 0L
        lastDecodeJitterLogRealtimeMs = 0L
        lastReportedDecodeJitterDeltaMs = 0L
        decodeJitterBurstActive = false
        pendingDecodeJitterSpikeCount = 0
    }

    fun onDecodedFrame(
        decodedRealtimeMs: Long,
        mode: String,
        queueDepth: Int,
        hostPingRealtimeMs: Long,
        gcCount: Long,
        gcTimeMs: Long,
        networkStats: DecodeNetworkStatsSnapshot?
    ): DecodeJitterSampleResult {
        decodedFrameCount += 1L
        if (lastDecodedRealtimeMs <= 0L) {
            lastDecodedRealtimeMs = decodedRealtimeMs
            return DecodeJitterSampleResult(
                jitterSpikeDetected = false,
                telemetryPayload = null
            )
        }

        val deltaMs = (decodedRealtimeMs - lastDecodedRealtimeMs).coerceAtLeast(1L)
        val clampedDeltaMs = deltaMs.toDouble().coerceIn(DecodeIntervalEstimateMinMs, DecodeIntervalEstimateMaxMs)
        estimatedDecodeIntervalMs =
            (estimatedDecodeIntervalMs * (1.0 - DecodeIntervalEstimateAlpha)) +
                (clampedDeltaMs * DecodeIntervalEstimateAlpha)

        val spikeThresholdMs = maxOf(
            DecodeJitterSpikeMinDeltaMs.toDouble(),
            estimatedDecodeIntervalMs * DecodeJitterSpikeRatio
        )
        val isSpike = deltaMs.toDouble() >= spikeThresholdMs
        if (!isSpike) {
            val recoveryThresholdMs = spikeThresholdMs * DecodeJitterRecoveryRatio
            if (decodeJitterBurstActive && deltaMs.toDouble() <= recoveryThresholdMs) {
                decodeJitterBurstActive = false
                pendingDecodeJitterSpikeCount = 0
            }
            lastDecodedRealtimeMs = decodedRealtimeMs
            return DecodeJitterSampleResult(
                jitterSpikeDetected = false,
                telemetryPayload = null
            )
        }

        pendingDecodeJitterSpikeCount += 1
        val elapsedSinceLastReportMs = decodedRealtimeMs - lastDecodeJitterLogRealtimeMs
        val escalationThresholdMs = maxOf(
            lastReportedDecodeJitterDeltaMs + DecodeJitterEscalationMinDeltaMs,
            (lastReportedDecodeJitterDeltaMs.toDouble() * DecodeJitterEscalationRatio).toLong()
        )
        val isEscalatedSpike = !decodeJitterBurstActive || deltaMs >= escalationThresholdMs
        if (!isEscalatedSpike || elapsedSinceLastReportMs < DecodeJitterReportMinGapMs) {
            lastDecodedRealtimeMs = decodedRealtimeMs
            return DecodeJitterSampleResult(
                jitterSpikeDetected = true,
                telemetryPayload = null
            )
        }

        lastDecodeJitterLogRealtimeMs = decodedRealtimeMs
        lastReportedDecodeJitterDeltaMs = deltaMs
        decodeJitterBurstActive = true
        val burstCount = pendingDecodeJitterSpikeCount
        pendingDecodeJitterSpikeCount = 0
        val framesSinceLastSpike = if (lastSpikeDecodedFrameCount > 0L) {
            (decodedFrameCount - lastSpikeDecodedFrameCount).coerceAtLeast(0L)
        } else {
            0L
        }
        lastSpikeDecodedFrameCount = decodedFrameCount
        val pingAgeMs = if (hostPingRealtimeMs > 0L) {
            (decodedRealtimeMs - hostPingRealtimeMs).coerceAtLeast(0L)
        } else {
            -1L
        }
        val netAgeMs = if (networkStats != null) {
            (decodedRealtimeMs - networkStats.capturedRealtimeMs).coerceAtLeast(0L)
        } else {
            -1L
        }

        lastDecodedRealtimeMs = decodedRealtimeMs
        val telemetryPayload = buildString(384) {
            append("schema=v2,")
            append("delta=").append(deltaMs).append("ms,")
            append("avg=").append(estimatedDecodeIntervalMs.toInt()).append("ms,")
            append("threshold=").append(spikeThresholdMs.toInt()).append("ms,")
            append("burst=").append(burstCount).append(",")
            append("frames_since_last_spike=").append(framesSinceLastSpike).append(",")
            append("ping_age=").append(pingAgeMs).append("ms,")
            append("net_age=").append(netAgeMs).append("ms,")
            append("net_jitter=").append(networkStats?.jitterMs ?: -1L).append("ms,")
            append("net_rtt=").append(networkStats?.roundTripTimeMs ?: -1L).append("ms,")
            append("net_jb_avg=").append(networkStats?.jitterBufferAvgMs ?: -1L).append("ms,")
            append("net_jb_emit=").append(networkStats?.jitterBufferEmittedCount ?: -1L).append(",")
            append("net_jb_emit_d=").append(networkStats?.jitterBufferEmittedDelta ?: -1L).append(",")
            append("net_jb_avg_d=").append(networkStats?.jitterBufferAvgDeltaMs ?: -1L).append("ms,")
            append("net_pkt_recv=").append(networkStats?.packetsReceived ?: -1L).append(",")
            append("net_pkt_recv_d=").append(networkStats?.packetsReceivedDelta ?: -1L).append(",")
            append("net_pkt_lost=").append(networkStats?.packetsLost ?: -1L).append(",")
            append("net_pkt_lost_d=").append(networkStats?.packetsLostDelta ?: -1L).append(",")
            append("net_frames_dec=").append(networkStats?.framesDecoded ?: -1L).append(",")
            append("net_frames_dec_d=").append(networkStats?.framesDecodedDelta ?: -1L).append(",")
            append("net_freeze=").append(networkStats?.freezeCount ?: -1L).append(",")
            append("net_freeze_d=").append(networkStats?.freezeCountDelta ?: -1L).append(",")
            append("queue_depth=").append(queueDepth).append(",")
            append("gc_count=").append(gcCount).append(",")
            append("gc_time=").append(gcTimeMs).append("ms,")
            append("mode=").append(mode)
        }
        return DecodeJitterSampleResult(
            jitterSpikeDetected = true,
            telemetryPayload = telemetryPayload
        )
    }
}
