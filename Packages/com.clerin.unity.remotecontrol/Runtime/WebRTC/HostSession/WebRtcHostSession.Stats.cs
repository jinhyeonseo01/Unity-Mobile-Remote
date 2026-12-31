using System;
using UnityEngine;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private const double SenderStatsPollIntervalSeconds = 0.5d;
        private const double KeyframeStatsSnapshotIntervalSeconds = 2d;

        private RTCStatsReportAsyncOperation _videoSenderStatsOp;
        private bool _hasVideoSenderBytesBaseline;
        private bool _hasVideoQualityCounterBaseline;
        private bool _hasLoggedMissingVideoQualityCounters;
        private double _nextVideoSenderStatsPollAt;
        private double _nextVideoQualityCounterStatusAt;
        private ulong _lastVideoSenderBytes;
        private ulong _lastVideoKeyFramesEncoded;
        private ulong _lastVideoPliCount;
        private ulong _lastVideoFirCount;
        private long _lastVideoSenderSampleAtMs;

        private void UpdateVideoSenderStats()
        {
            if (_videoSender == null)
            {
                return;
            }

            var now = Time.realtimeSinceStartupAsDouble;
            if (_videoSenderStatsOp == null)
            {
                if (now < _nextVideoSenderStatsPollAt)
                {
                    return;
                }

                try
                {
                    _videoSenderStatsOp = _videoSender.GetStats();
                    _nextVideoSenderStatsPollAt = now + SenderStatsPollIntervalSeconds;
                }
                catch (Exception ex)
                {
                    _nextVideoSenderStatsPollAt = now + 1d;
                    UpdateStatus($"video_stats_error:{ex.Message}");
                }

                return;
            }

            if (!_videoSenderStatsOp.IsDone)
            {
                return;
            }

            if (_videoSenderStatsOp.IsError)
            {
                _videoSenderStatsOp = null;
                return;
            }

            var report = _videoSenderStatsOp.Value;
            _videoSenderStatsOp = null;
            if (report == null)
            {
                return;
            }

            try
            {
                TryUpdateVideoSenderStatsFromReport(report);
            }
            finally
            {
                report.Dispose();
            }
        }

        private void TryUpdateVideoSenderStatsFromReport(RTCStatsReport report)
        {
            RTCOutboundRTPStreamStats bestVideoStats = null;
            foreach (var entry in report.Stats)
            {
                var outbound = entry.Value as RTCOutboundRTPStreamStats;
                if (outbound == null)
                {
                    continue;
                }

                if (!string.Equals(outbound.kind, "video", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (bestVideoStats == null || outbound.bytesSent >= bestVideoStats.bytesSent)
                {
                    bestVideoStats = outbound;
                }
            }

            if (bestVideoStats == null)
            {
                return;
            }

            var sampleTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var bytesSentTotal = bestVideoStats.bytesSent;
            OutboundVideoBytesSentTotal = bytesSentTotal;
            OutboundVideoFramesPerSecond = bestVideoStats.framesPerSecond > 0d
                ? bestVideoStats.framesPerSecond
                : double.NaN;

            var hasKeyFramesEncoded = WebRtcStatsValueReader.TryReadUnsignedCounter(bestVideoStats, "keyFramesEncoded", out var keyFramesEncoded);
            var hasPliCount = WebRtcStatsValueReader.TryReadUnsignedCounter(bestVideoStats, "pliCount", out var pliCount);
            var hasFirCount = WebRtcStatsValueReader.TryReadUnsignedCounter(bestVideoStats, "firCount", out var firCount);
            var hasAnyVideoQualityCounter = hasKeyFramesEncoded || hasPliCount || hasFirCount;
            var qualityStatusNow = Time.realtimeSinceStartupAsDouble;
            if (!hasAnyVideoQualityCounter)
            {
                if (!_hasLoggedMissingVideoQualityCounters || qualityStatusNow >= _nextVideoQualityCounterStatusAt)
                {
                    UpdateStatus("video_keyframe_stats:key+0,pli+0,fir+0,counters=unavailable");
                    _hasLoggedMissingVideoQualityCounters = true;
                    _nextVideoQualityCounterStatusAt = qualityStatusNow + KeyframeStatsSnapshotIntervalSeconds;
                }
            }
            else
            {
                _hasLoggedMissingVideoQualityCounters = false;

                if (!_hasVideoQualityCounterBaseline)
                {
                    _hasVideoQualityCounterBaseline = true;
                    _nextVideoQualityCounterStatusAt = qualityStatusNow + KeyframeStatsSnapshotIntervalSeconds;

                    var keyTotalText = hasKeyFramesEncoded ? keyFramesEncoded.ToString() : "na";
                    var pliTotalText = hasPliCount ? pliCount.ToString() : "na";
                    var firTotalText = hasFirCount ? firCount.ToString() : "na";
                    UpdateStatus($"video_keyframe_stats:key+0,pli+0,fir+0,baseline=1,key_total={keyTotalText},pli_total={pliTotalText},fir_total={firTotalText}");
                }
                else
                {
                    var keyDelta = hasKeyFramesEncoded && keyFramesEncoded >= _lastVideoKeyFramesEncoded
                        ? keyFramesEncoded - _lastVideoKeyFramesEncoded
                        : 0ul;
                    var pliDelta = hasPliCount && pliCount >= _lastVideoPliCount
                        ? pliCount - _lastVideoPliCount
                        : 0ul;
                    var firDelta = hasFirCount && firCount >= _lastVideoFirCount
                        ? firCount - _lastVideoFirCount
                        : 0ul;

                    var shouldLogDelta = keyDelta > 0ul || pliDelta > 0ul || firDelta > 0ul;
                    var shouldLogSnapshot = qualityStatusNow >= _nextVideoQualityCounterStatusAt;
                    if (shouldLogDelta || shouldLogSnapshot)
                    {
                        var bitrateMbps = double.IsNaN(OutboundVideoBitrateKbps)
                            ? double.NaN
                            : OutboundVideoBitrateKbps / 1000d;
                        var bitrateText = double.IsNaN(bitrateMbps) ? "-" : $"{bitrateMbps:F2}";
                        var fpsText = double.IsNaN(OutboundVideoFramesPerSecond) ? "-" : $"{OutboundVideoFramesPerSecond:F1}";
                        UpdateStatus($"video_keyframe_stats:key+{keyDelta},pli+{pliDelta},fir+{firDelta},fps={fpsText},tx={bitrateText}Mbps");
                        _nextVideoQualityCounterStatusAt = qualityStatusNow + KeyframeStatsSnapshotIntervalSeconds;
                    }
                }

                if (hasKeyFramesEncoded)
                {
                    _lastVideoKeyFramesEncoded = keyFramesEncoded;
                }

                if (hasPliCount)
                {
                    _lastVideoPliCount = pliCount;
                }

                if (hasFirCount)
                {
                    _lastVideoFirCount = firCount;
                }
            }

            if (_hasVideoSenderBytesBaseline &&
                sampleTimestampMs > _lastVideoSenderSampleAtMs &&
                bytesSentTotal >= _lastVideoSenderBytes)
            {
                var deltaBytes = bytesSentTotal - _lastVideoSenderBytes;
                var deltaMs = sampleTimestampMs - _lastVideoSenderSampleAtMs;
                if (deltaMs > 0)
                {
                    // bits/ms numerically equals kbps.
                    OutboundVideoBitrateKbps = (deltaBytes * 8d) / deltaMs;
                }
            }

            _lastVideoSenderBytes = bytesSentTotal;
            _lastVideoSenderSampleAtMs = sampleTimestampMs;
            _hasVideoSenderBytesBaseline = true;
        }

        private void ResetVideoSenderStats()
        {
            _videoSenderStatsOp = null;
            _hasVideoSenderBytesBaseline = false;
            _hasVideoQualityCounterBaseline = false;
            _hasLoggedMissingVideoQualityCounters = false;
            _nextVideoSenderStatsPollAt = 0d;
            _nextVideoQualityCounterStatusAt = 0d;
            _lastVideoSenderBytes = 0ul;
            _lastVideoKeyFramesEncoded = 0ul;
            _lastVideoPliCount = 0ul;
            _lastVideoFirCount = 0ul;
            _lastVideoSenderSampleAtMs = 0L;
            OutboundVideoBitrateKbps = double.NaN;
            OutboundVideoFramesPerSecond = double.NaN;
            OutboundVideoBytesSentTotal = 0ul;
        }
    }
}
