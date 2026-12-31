package com.clerin.unity.remote.companion.rtc

import android.os.Debug
import android.os.Handler
import android.os.SystemClock
import org.webrtc.PeerConnection
import org.webrtc.RTCStats
import org.webrtc.RTCStatsReport

internal class RtcNetworkStatsProbe(
    private val mainHandler: Handler,
    private val onStatus: (String) -> Unit,
    private val onNetworkMetricsUpdated: (latencyMs: Long, downloadBytesPerSec: Long) -> Unit,
    private val onAdaptiveBufferEvidence: (RtcAdaptiveBufferEvidence) -> Unit = {},
    private val config: Config = Config()
) {
    internal data class Config(
        val runtimeGcStatsPollIntervalMs: Long = 250L,
        val networkStatsPollIntervalMs: Long = 500L,
        val enableDecodeNetworkStatsProbe: Boolean = true
    )

    @Volatile private var lastHostPingRealtimeMs = 0L
    @Volatile private var networkStatsPollInFlight = false
    @Volatile private var networkStatsPollScheduled = false
    @Volatile private var lastNetworkStatsPollRealtimeMs = 0L
    @Volatile private var latestNetworkStatsSnapshot: DecodeNetworkStatsSnapshot? = null
    @Volatile private var cachedRuntimeGcCount = -1L
    @Volatile private var cachedRuntimeGcTimeMs = -1L
    @Volatile private var lastRuntimeGcSampleRealtimeMs = 0L

    private val statsCollector = RtcStatsCollector()
    private var pendingPeerForStats: PeerConnection? = null
    private val requestNetworkStatsPollRunnable = Runnable { requestNetworkStatsPoll() }

    fun noteHostPingReceived(receivedRealtimeMs: Long = SystemClock.elapsedRealtime()) {
        lastHostPingRealtimeMs = receivedRealtimeMs
    }

    fun onFrameDecoded(
        decodedRealtimeMs: Long,
        mode: String,
        queueDepth: Int,
        peerConnectionProvider: () -> PeerConnection?
    ) {
        maybePollNetworkStats(decodedRealtimeMs, peerConnectionProvider)
        emitDecodeJitterTelemetryIfNeeded(decodedRealtimeMs, mode, queueDepth)
    }

    fun reset() {
        statsCollector.reset()
        networkStatsPollInFlight = false
        networkStatsPollScheduled = false
        lastNetworkStatsPollRealtimeMs = 0L
        latestNetworkStatsSnapshot = null
        cachedRuntimeGcCount = -1L
        cachedRuntimeGcTimeMs = -1L
        lastRuntimeGcSampleRealtimeMs = 0L
        lastHostPingRealtimeMs = 0L
        pendingPeerForStats = null
        mainHandler.removeCallbacks(requestNetworkStatsPollRunnable)
    }

    private fun maybePollNetworkStats(nowRealtimeMs: Long, peerConnectionProvider: () -> PeerConnection?) {
        if (!config.enableDecodeNetworkStatsProbe) {
            return
        }

        val peer = peerConnectionProvider() ?: return
        if (networkStatsPollInFlight || networkStatsPollScheduled) {
            return
        }

        if (lastNetworkStatsPollRealtimeMs > 0L &&
            nowRealtimeMs - lastNetworkStatsPollRealtimeMs < config.networkStatsPollIntervalMs
        ) {
            return
        }

        networkStatsPollScheduled = true
        pendingPeerForStats = peer
        mainHandler.post(requestNetworkStatsPollRunnable)
    }

    private fun requestNetworkStatsPoll() {
        networkStatsPollScheduled = false
        if (!config.enableDecodeNetworkStatsProbe || networkStatsPollInFlight) {
            return
        }

        val peer = pendingPeerForStats ?: return
        pendingPeerForStats = null
        networkStatsPollInFlight = true
        try {
            peer.getStats { report ->
                val capturedRealtimeMs = SystemClock.elapsedRealtime()
                try {
                    updateNetworkStatsSnapshot(report, capturedRealtimeMs)
                } catch (_: Throwable) {
                    // Ignore best-effort diagnostics parse failures.
                } finally {
                    lastNetworkStatsPollRealtimeMs = capturedRealtimeMs
                    networkStatsPollInFlight = false
                }
            }
        } catch (_: Throwable) {
            lastNetworkStatsPollRealtimeMs = SystemClock.elapsedRealtime()
            networkStatsPollInFlight = false
        }
    }

    private fun emitDecodeJitterTelemetryIfNeeded(decodedRealtimeMs: Long, mode: String, queueDepth: Int) {
        refreshRuntimeGcStatsIfNeeded(decodedRealtimeMs)
        val sample = statsCollector.onDecodedFrame(
            decodedRealtimeMs = decodedRealtimeMs,
            mode = mode,
            queueDepth = queueDepth,
            hostPingRealtimeMs = lastHostPingRealtimeMs,
            gcCount = cachedRuntimeGcCount,
            gcTimeMs = cachedRuntimeGcTimeMs,
            networkStats = latestNetworkStatsSnapshot
        )
        onAdaptiveBufferEvidence(
            RtcAdaptiveBufferEvidence(
                nowRealtimeMs = decodedRealtimeMs,
                queueDepth = queueDepth,
                jitterSpike = sample.jitterSpikeDetected,
                freezeCountDelta = latestNetworkStatsSnapshot?.freezeCountDelta ?: -1L,
                jitterBufferAvgDeltaMs = latestNetworkStatsSnapshot?.jitterBufferAvgDeltaMs ?: -1L
            )
        )
        val payload = sample.telemetryPayload ?: return
        onStatus("video_decode_jitter_spike:$payload")
    }

    private fun refreshRuntimeGcStatsIfNeeded(nowRealtimeMs: Long) {
        if (lastRuntimeGcSampleRealtimeMs > 0L &&
            nowRealtimeMs - lastRuntimeGcSampleRealtimeMs < config.runtimeGcStatsPollIntervalMs
        ) {
            return
        }

        lastRuntimeGcSampleRealtimeMs = nowRealtimeMs
        cachedRuntimeGcCount = readRuntimeStatAsLong("art.gc.gc-count")
        cachedRuntimeGcTimeMs = readRuntimeStatAsLong("art.gc.gc-time")
    }

    private fun readRuntimeStatAsLong(key: String): Long {
        return try {
            val raw = Debug.getRuntimeStat(key) ?: return -1L
            raw.toLongOrNull() ?: -1L
        } catch (_: Throwable) {
            -1L
        }
    }

    private fun updateNetworkStatsSnapshot(report: RTCStatsReport, capturedRealtimeMs: Long) {
        var bestInboundVideo: RTCStats? = null
        var bestInboundBytes = -1L
        var bestInboundAny: RTCStats? = null
        var bestInboundAnyBytes = -1L
        var selectedCandidatePair: RTCStats? = null
        var remoteInboundVideo: RTCStats? = null

        report.statsMap.values.forEach { stat ->
            val members = stat.members
            when {
                stat.type.equals("inbound-rtp", ignoreCase = true) -> {
                    val bytesReceived = readMemberAsLong(members, "bytesReceived")
                    if (bestInboundAny == null || bytesReceived > bestInboundAnyBytes) {
                        bestInboundAny = stat
                        bestInboundAnyBytes = bytesReceived
                    }

                    if (isVideoStatsEntry(members)) {
                        if (bestInboundVideo == null || bytesReceived > bestInboundBytes) {
                            bestInboundVideo = stat
                            bestInboundBytes = bytesReceived
                        }
                    }
                }

                stat.type.equals("candidate-pair", ignoreCase = true) -> {
                    val selected = readMemberAsBoolean(members, "selected") == true
                    val nominated = readMemberAsBoolean(members, "nominated") == true
                    val state = readMemberAsString(members, "state")
                    val isSucceeded = state.equals("succeeded", ignoreCase = true)
                    if (selected || (nominated && isSucceeded)) {
                        selectedCandidatePair = stat
                    }
                }

                stat.type.equals("remote-inbound-rtp", ignoreCase = true) -> {
                    if (isVideoStatsEntry(members)) {
                        remoteInboundVideo = stat
                    }
                }
            }
        }

        val inbound = bestInboundVideo ?: bestInboundAny ?: return
        val inboundMembers = inbound.members
        val previous = latestNetworkStatsSnapshot

        val bytesReceived = readMemberAsLong(inboundMembers, "bytesReceived")
        val packetsReceived = readMemberAsLong(inboundMembers, "packetsReceived")
        val packetsLost = readMemberAsLong(inboundMembers, "packetsLost")
        val framesDecoded = readMemberAsLong(inboundMembers, "framesDecoded")
        val freezeCount = readMemberAsLong(inboundMembers, "freezeCount")
        val jitterMs = secondsToMsLong(readMemberAsDouble(inboundMembers, "jitter"))

        val jitterBufferDelaySec = readMemberAsDouble(inboundMembers, "jitterBufferDelay")
        val jitterBufferEmittedCount = readMemberAsLong(inboundMembers, "jitterBufferEmittedCount")
        val jitterBufferAvgMs = averageSecondsPerCountToMsLong(jitterBufferDelaySec, jitterBufferEmittedCount)

        val rttSecFromPair =
            selectedCandidatePair?.let { readMemberAsDouble(it.members, "currentRoundTripTime") }
                ?: Double.NaN
        val rttSecFromRemoteInbound =
            remoteInboundVideo?.let { readMemberAsDouble(it.members, "roundTripTime") } ?: Double.NaN
        val rttMs = secondsToMsLong(
            if (rttSecFromPair.isFinite() && rttSecFromPair >= 0.0) {
                rttSecFromPair
            } else {
                rttSecFromRemoteInbound
            }
        )

        val bytesReceivedDelta = computeCounterDelta(bytesReceived, previous?.bytesReceived)
        val statsElapsedMs = computeCounterDelta(capturedRealtimeMs, previous?.capturedRealtimeMs)
        val receiveBytesPerSecond =
            if (bytesReceivedDelta >= 0L && statsElapsedMs > 0L) {
                ((bytesReceivedDelta.toDouble() * 1000.0) / statsElapsedMs.toDouble()).toLong()
                    .coerceAtLeast(0L)
            } else {
                -1L
            }
        val packetsReceivedDelta = computeCounterDelta(packetsReceived, previous?.packetsReceived)
        val packetsLostDelta = computeCounterDelta(packetsLost, previous?.packetsLost)
        val framesDecodedDelta = computeCounterDelta(framesDecoded, previous?.framesDecoded)
        val freezeCountDelta = computeCounterDelta(freezeCount, previous?.freezeCount)
        val jitterBufferEmittedDelta =
            computeCounterDelta(jitterBufferEmittedCount, previous?.jitterBufferEmittedCount)
        val jitterBufferDelaySecDelta =
            computeNonNegativeDelta(jitterBufferDelaySec, previous?.jitterBufferDelayTotalSec)
        val jitterBufferAvgDeltaMs =
            if (jitterBufferDelaySecDelta.isFinite() && jitterBufferEmittedDelta > 0L) {
                ((jitterBufferDelaySecDelta * 1000.0) / jitterBufferEmittedDelta.toDouble()).toLong()
                    .coerceAtLeast(0L)
            } else {
                -1L
            }

        latestNetworkStatsSnapshot = DecodeNetworkStatsSnapshot(
            capturedRealtimeMs = capturedRealtimeMs,
            bytesReceived = bytesReceived,
            bytesReceivedDelta = bytesReceivedDelta,
            receiveBytesPerSecond = receiveBytesPerSecond,
            packetsReceived = packetsReceived,
            packetsReceivedDelta = packetsReceivedDelta,
            packetsLost = packetsLost,
            packetsLostDelta = packetsLostDelta,
            framesDecoded = framesDecoded,
            framesDecodedDelta = framesDecodedDelta,
            freezeCount = freezeCount,
            freezeCountDelta = freezeCountDelta,
            jitterMs = jitterMs,
            jitterBufferAvgMs = jitterBufferAvgMs,
            jitterBufferDelayTotalSec = jitterBufferDelaySec,
            jitterBufferEmittedCount = jitterBufferEmittedCount,
            jitterBufferEmittedDelta = jitterBufferEmittedDelta,
            jitterBufferAvgDeltaMs = jitterBufferAvgDeltaMs,
            roundTripTimeMs = rttMs
        )
        onNetworkMetricsUpdated(rttMs, receiveBytesPerSecond)
    }

    private fun isVideoStatsEntry(members: Map<String, Any>): Boolean {
        val kind = readMemberAsString(members, "kind")
        if (kind.equals("video", ignoreCase = true)) {
            return true
        }

        val mediaType = readMemberAsString(members, "mediaType")
        if (mediaType.equals("video", ignoreCase = true)) {
            return true
        }

        return false
    }

    private fun readMemberAsString(members: Map<String, Any>, key: String): String {
        val raw = members[key] ?: return ""
        return raw.toString()
    }

    private fun readMemberAsBoolean(members: Map<String, Any>, key: String): Boolean? {
        val raw = members[key] ?: return null
        return when (raw) {
            is Boolean -> raw
            is Number -> raw.toInt() != 0
            is String -> raw.equals("true", ignoreCase = true) || raw == "1"
            else -> null
        }
    }

    private fun readMemberAsDouble(members: Map<String, Any>, key: String): Double {
        val raw = members[key] ?: return Double.NaN
        return when (raw) {
            is Number -> raw.toDouble()
            is String -> raw.toDoubleOrNull() ?: Double.NaN
            else -> Double.NaN
        }
    }

    private fun readMemberAsLong(members: Map<String, Any>, key: String): Long {
        val value = readMemberAsDouble(members, key)
        return if (value.isFinite() && value >= 0.0) value.toLong() else -1L
    }

    private fun secondsToMsLong(seconds: Double): Long {
        return if (seconds.isFinite() && seconds >= 0.0) {
            (seconds * 1000.0).toLong().coerceAtLeast(0L)
        } else {
            -1L
        }
    }

    private fun averageSecondsPerCountToMsLong(totalSeconds: Double, count: Long): Long {
        if (!totalSeconds.isFinite() || totalSeconds < 0.0 || count <= 0L) {
            return -1L
        }
        return ((totalSeconds * 1000.0) / count.toDouble()).toLong().coerceAtLeast(0L)
    }

    private fun computeCounterDelta(current: Long, previous: Long?): Long {
        if (current < 0L || previous == null || previous < 0L || current < previous) {
            return -1L
        }
        return current - previous
    }

    private fun computeNonNegativeDelta(current: Double, previous: Double?): Double {
        if (!current.isFinite() ||
            current < 0.0 ||
            previous == null ||
            !previous.isFinite() ||
            previous < 0.0 ||
            current < previous
        ) {
            return Double.NaN
        }
        return current - previous
    }
}
