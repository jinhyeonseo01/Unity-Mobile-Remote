using System;

namespace Clerin.UnityRemoteControl
{
    internal sealed class HostSteadyStateTelemetryTracker
    {
        private double _controlLatencyMs = double.NaN;
        private double _displayFrameAgeMs = double.NaN;
        private double _senderBitrateKbps = double.NaN;
        private double _senderFps = double.NaN;
        private int _configuredVideoFps;
        private double _configuredMinBitrateKbps = double.NaN;
        private double _configuredMaxBitrateKbps = double.NaN;
        private int _graphicsSyncTimeoutMs;
        private int _decodeJitterSpikeCount;
        private double _lastDecodeJitterDeltaMs = double.NaN;
        private double _lastDecodeJitterAvgMs = double.NaN;
        private double _lastDecodeJitterThresholdMs = double.NaN;
        private int _lastDecodeJitterBurstCount;
        private int _lastDecodeFramesSinceSpike;
        private int _lastDecodeJitterMobileGcCount = -1;
        private double _lastDecodeJitterMobileGcTimeMs = double.NaN;
        private int _mobileGcStepOnJitterCount;
        private string _lastDecodeJitterMode = string.Empty;

        public SteadyStateTelemetrySnapshot Current =>
            new SteadyStateTelemetrySnapshot(
                controlLatencyMs: _controlLatencyMs,
                displayFrameAgeMs: _displayFrameAgeMs,
                senderBitrateKbps: _senderBitrateKbps,
                senderFps: _senderFps,
                configuredVideoFps: _configuredVideoFps,
                configuredMinBitrateKbps: _configuredMinBitrateKbps,
                configuredMaxBitrateKbps: _configuredMaxBitrateKbps,
                graphicsSyncTimeoutMs: _graphicsSyncTimeoutMs,
                decodeJitter: new SteadyStateDecodeJitterSummary(
                    spikeCount: _decodeJitterSpikeCount,
                    lastDeltaMs: _lastDecodeJitterDeltaMs,
                    lastAvgMs: _lastDecodeJitterAvgMs,
                    lastThresholdMs: _lastDecodeJitterThresholdMs,
                    lastBurstCount: _lastDecodeJitterBurstCount,
                    lastFramesSinceSpike: _lastDecodeFramesSinceSpike,
                    lastMobileGcCount: Math.Max(0, _lastDecodeJitterMobileGcCount),
                    lastMobileGcTimeMs: _lastDecodeJitterMobileGcTimeMs,
                    mobileGcStepOnJitterCount: _mobileGcStepOnJitterCount,
                    lastMode: _lastDecodeJitterMode));

        public void Reset()
        {
            _controlLatencyMs = double.NaN;
            _displayFrameAgeMs = double.NaN;
            _senderBitrateKbps = double.NaN;
            _senderFps = double.NaN;
            _configuredVideoFps = 0;
            _configuredMinBitrateKbps = double.NaN;
            _configuredMaxBitrateKbps = double.NaN;
            _graphicsSyncTimeoutMs = 0;
            _decodeJitterSpikeCount = 0;
            _lastDecodeJitterDeltaMs = double.NaN;
            _lastDecodeJitterAvgMs = double.NaN;
            _lastDecodeJitterThresholdMs = double.NaN;
            _lastDecodeJitterBurstCount = 0;
            _lastDecodeFramesSinceSpike = 0;
            _lastDecodeJitterMobileGcCount = -1;
            _lastDecodeJitterMobileGcTimeMs = double.NaN;
            _mobileGcStepOnJitterCount = 0;
            _lastDecodeJitterMode = string.Empty;
        }

        public void UpdateControlLatency(double latencyMs)
        {
            _controlLatencyMs = latencyMs;
        }

        public void UpdateDisplayFrameAge(double frameAgeMs)
        {
            _displayFrameAgeMs = frameAgeMs;
        }

        public void UpdateSenderThroughput(double bitrateKbps, double fps)
        {
            _senderBitrateKbps = bitrateKbps;
            _senderFps = fps;
        }

        public bool ApplyStreamingStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return false;
            }

            if (status.StartsWith("video_params:", StringComparison.OrdinalIgnoreCase))
            {
                var changed = false;
                if (RemoteControlStatusParsing.TryParseNamedInt(status, "fps", out var fps) && _configuredVideoFps != fps)
                {
                    _configuredVideoFps = fps;
                    changed = true;
                }

                if (RemoteControlStatusParsing.TryParseNamedDouble(status, "min", out var minBps))
                {
                    var minKbps = minBps / 1000d;
                    if (!NumericEquals(_configuredMinBitrateKbps, minKbps))
                    {
                        _configuredMinBitrateKbps = minKbps;
                        changed = true;
                    }
                }

                if (RemoteControlStatusParsing.TryParseNamedDouble(status, "max", out var maxBps))
                {
                    var maxKbps = maxBps / 1000d;
                    if (!NumericEquals(_configuredMaxBitrateKbps, maxKbps))
                    {
                        _configuredMaxBitrateKbps = maxKbps;
                        changed = true;
                    }
                }

                return changed;
            }

            if (status.StartsWith("graphics_sync_timeout:", StringComparison.OrdinalIgnoreCase) &&
                RemoteControlStatusParsing.TryParseSuffixInt(status, "graphics_sync_timeout:", "ms", out var timeoutMs))
            {
                if (_graphicsSyncTimeoutMs == timeoutMs)
                {
                    return false;
                }

                _graphicsSyncTimeoutMs = timeoutMs;
                return true;
            }

            return false;
        }

        public bool ApplyCompanionTelemetry(string telemetryType, string telemetryPayload)
        {
            if (!string.Equals(telemetryType, "video_decode_jitter_spike", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _decodeJitterSpikeCount++;

            if (CompanionTelemetryPayloadParser.TryParseDecodeJitterV2(telemetryPayload, out var telemetry))
            {
                ApplyDecodeJitterTelemetry(telemetry);
                return true;
            }

            ApplyDecodeJitterLegacyFallback(telemetryPayload);
            return true;
        }

        private void ApplyDecodeJitterTelemetry(in CompanionDecodeJitterTelemetryV2 telemetry)
        {
            _lastDecodeJitterDeltaMs = telemetry.DeltaMs;
            _lastDecodeJitterAvgMs = telemetry.AvgMs;
            _lastDecodeJitterThresholdMs = telemetry.ThresholdMs;
            _lastDecodeJitterBurstCount = telemetry.BurstCount > 0 ? telemetry.BurstCount : 0;
            _lastDecodeFramesSinceSpike = telemetry.FramesSinceLastSpike > 0 ? telemetry.FramesSinceLastSpike : 0;

            if (telemetry.GcCount >= 0)
            {
                if (_lastDecodeJitterMobileGcCount >= 0 && telemetry.GcCount > _lastDecodeJitterMobileGcCount)
                {
                    _mobileGcStepOnJitterCount++;
                }

                _lastDecodeJitterMobileGcCount = telemetry.GcCount;
            }

            if (!double.IsNaN(telemetry.GcTimeMs) && telemetry.GcTimeMs >= 0d)
            {
                _lastDecodeJitterMobileGcTimeMs = telemetry.GcTimeMs;
            }

            if (!string.IsNullOrWhiteSpace(telemetry.Mode))
            {
                _lastDecodeJitterMode = telemetry.Mode.Trim();
            }
        }

        private void ApplyDecodeJitterLegacyFallback(string payload)
        {
            if (RemoteControlStatusParsing.TryParseNamedDouble(payload, "delta", out var deltaMs))
            {
                _lastDecodeJitterDeltaMs = deltaMs;
            }

            if (RemoteControlStatusParsing.TryParseNamedDouble(payload, "avg", out var avgMs))
            {
                _lastDecodeJitterAvgMs = avgMs;
            }

            if (RemoteControlStatusParsing.TryParseNamedDouble(payload, "threshold", out var thresholdMs))
            {
                _lastDecodeJitterThresholdMs = thresholdMs;
            }

            if (RemoteControlStatusParsing.TryParseNamedInt(payload, "burst", out var burstCount))
            {
                _lastDecodeJitterBurstCount = burstCount;
            }

            if (RemoteControlStatusParsing.TryParseNamedInt(payload, "frames_since_last_spike", out var framesSinceLastSpike))
            {
                _lastDecodeFramesSinceSpike = framesSinceLastSpike;
            }

            if (RemoteControlStatusParsing.TryParseNamedInt(payload, "gc_count", out var mobileGcCount) && mobileGcCount >= 0)
            {
                if (_lastDecodeJitterMobileGcCount >= 0 && mobileGcCount > _lastDecodeJitterMobileGcCount)
                {
                    _mobileGcStepOnJitterCount++;
                }

                _lastDecodeJitterMobileGcCount = mobileGcCount;
            }

            if (RemoteControlStatusParsing.TryParseNamedDouble(payload, "gc_time", out var mobileGcTimeMs) && mobileGcTimeMs >= 0d)
            {
                _lastDecodeJitterMobileGcTimeMs = mobileGcTimeMs;
            }

            if (RemoteControlStatusParsing.TryParseNamedString(payload, "mode", out var mode))
            {
                _lastDecodeJitterMode = mode;
            }
        }

        private static bool NumericEquals(double left, double right)
        {
            if (double.IsNaN(left) && double.IsNaN(right))
            {
                return true;
            }

            return Math.Abs(left - right) <= 0.0001d;
        }
    }
}
