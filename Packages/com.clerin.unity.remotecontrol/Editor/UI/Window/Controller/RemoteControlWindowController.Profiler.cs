using System;
using UnityEditor;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindowController
    {
        public void CollectProfilerSample(RemoteHostService host)
        {
            if (host == null)
            {
                return;
            }

            var now = EditorApplication.timeSinceStartup;
            ObserveSteadyStateTelemetry(host, now);
            if (now - _lastProfilerSampleAt < ProfilerSampleIntervalSec)
            {
                return;
            }

            _lastProfilerSampleAt = now;
            var telemetry = host.CurrentSteadyStateTelemetry;
            _profilerSamples.Add(new RemoteControlWindow.ProfilerSample
            {
                timeSec = now,
                latencyMs = telemetry.ControlLatencyMs,
                frameAgeMs = telemetry.DisplayFrameAgeMs,
                bitrateKbps = telemetry.SenderBitrateKbps,
                fps = telemetry.SenderFps,
            });

            TrackHostGcEvents();
            TrimProfilerBuffers(now);
        }

        public void BuildProfilerWindowSamples(double windowStartSec)
        {
            _profilerWindowCache.Clear();
            for (var i = 0; i < _profilerSamples.Count; i++)
            {
                var sample = _profilerSamples[i];
                if (sample.timeSec < windowStartSec)
                {
                    continue;
                }

                _profilerWindowCache.Add(sample);
            }
        }

        public void ClearProfilerData()
        {
            _profilerSamples.Clear();
            _profilerEvents.Clear();
            _decodeJitterSamples.Clear();
            _profilerWindowCache.Clear();
            _profilerHintBuffer.Clear();
            _latestSteadyStateTelemetry = _host != null ? _host.CurrentSteadyStateTelemetry : SteadyStateTelemetrySnapshot.Empty;
            _lastProfilerSampleAt = 0d;
            _lastObservedDecodeJitterSpikeCount = _latestSteadyStateTelemetry.DecodeJitter.SpikeCount;
            _hostGcEventCount = 0;
            _lastHostGcGen0Count = -1;
            _lastHostGcGen1Count = -1;
            _lastHostGcGen2Count = -1;
            _videoKeyframeStatsEventCount = 0;
            _videoPliDeltaTotal = 0;
            _videoFirDeltaTotal = 0;
            _videoParamErrorCount = 0;
            _captureFallbackCount = 0;
            _webrtcTimeoutCount = 0;
            _peerDisconnectCount = 0;
        }

        internal void ParseProfilerStatusForTests(string status)
        {
            ParseWebRtcStatusForProfiler(status);
        }

        private void ObserveSteadyStateTelemetry(RemoteHostService host, double now)
        {
            var telemetry = host.CurrentSteadyStateTelemetry;
            _latestSteadyStateTelemetry = telemetry;

            var spikeCount = telemetry.DecodeJitter.SpikeCount;
            if (spikeCount <= _lastObservedDecodeJitterSpikeCount)
            {
                return;
            }

            _lastObservedDecodeJitterSpikeCount = spikeCount;
            _decodeJitterSamples.Add(new RemoteControlWindow.DecodeJitterSample
            {
                timeSec = now,
                deltaMs = telemetry.DecodeJitter.LastDeltaMs,
                avgMs = telemetry.DecodeJitter.LastAvgMs,
                mode = string.IsNullOrWhiteSpace(telemetry.DecodeJitter.LastMode) ? "-" : telemetry.DecodeJitter.LastMode,
            });

            AddProfilerEvent(BuildDecodeJitterSpikeEventLabel(telemetry.DecodeJitter), RemoteControlWindow.UiStatusTone.Failure);
        }

        private static string BuildDecodeJitterSpikeEventLabel(SteadyStateDecodeJitterSummary summary)
        {
            var thresholdText = double.IsNaN(summary.LastThresholdMs) ? "-" : $"{summary.LastThresholdMs:F0}";
            var burstText = summary.LastBurstCount > 0 ? summary.LastBurstCount.ToString() : "-";
            var framesText = summary.LastFramesSinceSpike > 0 ? summary.LastFramesSinceSpike.ToString() : "-";
            var gcCountText = summary.LastMobileGcCount > 0 ? summary.LastMobileGcCount.ToString() : "-";
            var gcTimeText = double.IsNaN(summary.LastMobileGcTimeMs) ? "-" : $"{summary.LastMobileGcTimeMs:F0}";
            var modeText = string.IsNullOrWhiteSpace(summary.LastMode) ? "-" : summary.LastMode;
            return
                $"Decode jitter spike delta={summary.LastDeltaMs:F0}ms avg={summary.LastAvgMs:F0}ms " +
                $"th={thresholdText}ms burst={burstText} frames={framesText} gc={gcCountText}/{gcTimeText}ms mode={modeText}";
        }

        private void TrackHostGcEvents()
        {
            var gen0 = GC.CollectionCount(0);
            var gen1 = GC.CollectionCount(1);
            var gen2 = GC.CollectionCount(2);

            if (_lastHostGcGen0Count < 0 || _lastHostGcGen1Count < 0 || _lastHostGcGen2Count < 0)
            {
                _lastHostGcGen0Count = gen0;
                _lastHostGcGen1Count = gen1;
                _lastHostGcGen2Count = gen2;
                return;
            }

            var delta0 = Math.Max(0, gen0 - _lastHostGcGen0Count);
            var delta1 = Math.Max(0, gen1 - _lastHostGcGen1Count);
            var delta2 = Math.Max(0, gen2 - _lastHostGcGen2Count);
            if (delta0 <= 0 && delta1 <= 0 && delta2 <= 0)
            {
                return;
            }

            _lastHostGcGen0Count = gen0;
            _lastHostGcGen1Count = gen1;
            _lastHostGcGen2Count = gen2;
            _hostGcEventCount++;

            var managedMb = GC.GetTotalMemory(forceFullCollection: false) / (1024d * 1024d);
            AddProfilerEvent($"Host GC gen0+{delta0} gen1+{delta1} gen2+{delta2} heap={managedMb:F1}MB", RemoteControlWindow.UiStatusTone.Failure);
        }

        private void TrimProfilerBuffers(double nowSec)
        {
            var keepAfterSec = nowSec - ProfilerHistorySeconds;
            var sampleTrimCount = 0;
            while (sampleTrimCount < _profilerSamples.Count &&
                   (_profilerSamples.Count - sampleTrimCount > MaxProfilerSamples || _profilerSamples[sampleTrimCount].timeSec < keepAfterSec))
            {
                sampleTrimCount++;
            }
            if (sampleTrimCount > 0)
            {
                _profilerSamples.RemoveRange(0, sampleTrimCount);
            }

            var eventTrimCount = 0;
            while (eventTrimCount < _profilerEvents.Count &&
                   (_profilerEvents.Count - eventTrimCount > MaxProfilerEvents || _profilerEvents[eventTrimCount].timeSec < keepAfterSec))
            {
                eventTrimCount++;
            }
            if (eventTrimCount > 0)
            {
                _profilerEvents.RemoveRange(0, eventTrimCount);
            }

            var jitterTrimCount = 0;
            while (jitterTrimCount < _decodeJitterSamples.Count &&
                   (_decodeJitterSamples.Count - jitterTrimCount > MaxProfilerEvents || _decodeJitterSamples[jitterTrimCount].timeSec < keepAfterSec))
            {
                jitterTrimCount++;
            }
            if (jitterTrimCount > 0)
            {
                _decodeJitterSamples.RemoveRange(0, jitterTrimCount);
            }
        }
    }
}
