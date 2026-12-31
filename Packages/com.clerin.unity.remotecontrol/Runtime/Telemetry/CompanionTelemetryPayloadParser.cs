using System;
using System.Collections.Generic;
using System.Globalization;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: parse companion telemetry payload strings into typed values.
    /// Inputs: telemetry payload strings from control messages or status lines.
    /// Outputs: typed telemetry structs for diagnostics and profiler UI.
    /// Threading: stateless parser; thread-safe.
    /// Failure handling: invalid payload returns false and default struct.
    /// </summary>
    public static class CompanionTelemetryPayloadParser
    {
        private const string DecodeJitterPrefix = "video_decode_jitter_spike:";

        public static bool TryParseDecodeJitterV2(string input, out CompanionDecodeJitterTelemetryV2 telemetry)
        {
            telemetry = default;
            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            var payload = input.Trim();
            if (payload.StartsWith(DecodeJitterPrefix, StringComparison.OrdinalIgnoreCase))
            {
                payload = payload.Substring(DecodeJitterPrefix.Length).Trim();
            }

            if (!TryParseKeyValues(payload, out var values))
            {
                return false;
            }

            if (values.TryGetValue("schema", out var schema) &&
                !string.IsNullOrWhiteSpace(schema) &&
                !string.Equals(schema, "v2", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!TryParseDouble(values, "delta", out var deltaMs))
            {
                return false;
            }

            TryParseDouble(values, "avg", out var avgMs);
            TryParseDouble(values, "threshold", out var thresholdMs);
            TryParseInt(values, "burst", out var burstCount);
            TryParseInt(values, "frames_since_last_spike", out var framesSinceLastSpike);
            TryParseInt(values, "gc_count", out var gcCount);
            TryParseDouble(values, "gc_time", out var gcTimeMs);
            TryParseDouble(values, "ping_age", out var pingAgeMs);
            TryParseDouble(values, "net_jitter", out var netJitterMs);
            TryParseDouble(values, "net_rtt", out var netRttMs);
            TryParseDouble(values, "queue_depth", out var queueDepth);
            TryParseDouble(values, "net_pkt_lost_d", out var packetLossDelta);
            values.TryGetValue("mode", out var mode);

            telemetry = new CompanionDecodeJitterTelemetryV2(
                schema: values.TryGetValue("schema", out var parsedSchema) ? parsedSchema : "v2",
                deltaMs: deltaMs,
                avgMs: avgMs,
                thresholdMs: thresholdMs,
                burstCount: burstCount,
                framesSinceLastSpike: framesSinceLastSpike,
                gcCount: gcCount,
                gcTimeMs: gcTimeMs,
                pingAgeMs: pingAgeMs,
                netJitterMs: netJitterMs,
                netRttMs: netRttMs,
                queueDepth: queueDepth,
                packetLossDelta: packetLossDelta,
                mode: string.IsNullOrWhiteSpace(mode) ? string.Empty : mode.Trim());
            return true;
        }

        private static bool TryParseKeyValues(string payload, out Dictionary<string, string> values)
        {
            values = null;
            if (string.IsNullOrWhiteSpace(payload))
            {
                return false;
            }

            var result = new Dictionary<string, string>(32, StringComparer.OrdinalIgnoreCase);
            var tokens = payload.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < tokens.Length; i++)
            {
                var token = tokens[i];
                if (string.IsNullOrWhiteSpace(token))
                {
                    continue;
                }

                var separator = token.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var key = token.Substring(0, separator).Trim();
                var value = token.Substring(separator + 1).Trim();
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                result[key] = value;
            }

            if (result.Count == 0)
            {
                return false;
            }

            values = result;
            return true;
        }

        private static bool TryParseDouble(IReadOnlyDictionary<string, string> values, string key, out double value)
        {
            value = double.NaN;
            if (values == null || !values.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            raw = NormalizeNumberToken(raw);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                value = parsed;
                return true;
            }

            return false;
        }

        private static bool TryParseInt(IReadOnlyDictionary<string, string> values, string key, out int value)
        {
            value = -1;
            if (!TryParseDouble(values, key, out var parsed) || double.IsNaN(parsed))
            {
                return false;
            }

            value = Convert.ToInt32(Math.Round(parsed, MidpointRounding.AwayFromZero));
            return true;
        }

        private static string NormalizeNumberToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return string.Empty;
            }

            var trimmed = token.Trim();
            if (trimmed.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 2).Trim();
            }

            return trimmed;
        }
    }

    /// <summary>
    /// Typed decode-jitter telemetry payload (schema=v2).
    /// </summary>
    public readonly struct CompanionDecodeJitterTelemetryV2
    {
        public CompanionDecodeJitterTelemetryV2(
            string schema,
            double deltaMs,
            double avgMs,
            double thresholdMs,
            int burstCount,
            int framesSinceLastSpike,
            int gcCount,
            double gcTimeMs,
            double pingAgeMs,
            double netJitterMs,
            double netRttMs,
            double queueDepth,
            double packetLossDelta,
            string mode)
        {
            Schema = schema;
            DeltaMs = deltaMs;
            AvgMs = avgMs;
            ThresholdMs = thresholdMs;
            BurstCount = burstCount;
            FramesSinceLastSpike = framesSinceLastSpike;
            GcCount = gcCount;
            GcTimeMs = gcTimeMs;
            PingAgeMs = pingAgeMs;
            NetJitterMs = netJitterMs;
            NetRttMs = netRttMs;
            QueueDepth = queueDepth;
            PacketLossDelta = packetLossDelta;
            Mode = mode;
        }

        public string Schema { get; }
        public double DeltaMs { get; }
        public double AvgMs { get; }
        public double ThresholdMs { get; }
        public int BurstCount { get; }
        public int FramesSinceLastSpike { get; }
        public int GcCount { get; }
        public double GcTimeMs { get; }
        public double PingAgeMs { get; }
        public double NetJitterMs { get; }
        public double NetRttMs { get; }
        public double QueueDepth { get; }
        public double PacketLossDelta { get; }
        public string Mode { get; }
    }
}
