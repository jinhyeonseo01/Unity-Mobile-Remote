using System;

namespace Clerin.UnityRemoteControl
{
    [Serializable]
    public readonly struct SteadyStateDecodeJitterSummary
    {
        public static SteadyStateDecodeJitterSummary Empty =>
            new SteadyStateDecodeJitterSummary(
                spikeCount: 0,
                lastDeltaMs: double.NaN,
                lastAvgMs: double.NaN,
                lastThresholdMs: double.NaN,
                lastBurstCount: 0,
                lastFramesSinceSpike: 0,
                lastMobileGcCount: 0,
                lastMobileGcTimeMs: double.NaN,
                mobileGcStepOnJitterCount: 0,
                lastMode: string.Empty);

        public SteadyStateDecodeJitterSummary(
            int spikeCount,
            double lastDeltaMs,
            double lastAvgMs,
            double lastThresholdMs,
            int lastBurstCount,
            int lastFramesSinceSpike,
            int lastMobileGcCount,
            double lastMobileGcTimeMs,
            int mobileGcStepOnJitterCount,
            string lastMode)
        {
            SpikeCount = spikeCount;
            LastDeltaMs = lastDeltaMs;
            LastAvgMs = lastAvgMs;
            LastThresholdMs = lastThresholdMs;
            LastBurstCount = lastBurstCount;
            LastFramesSinceSpike = lastFramesSinceSpike;
            LastMobileGcCount = lastMobileGcCount;
            LastMobileGcTimeMs = lastMobileGcTimeMs;
            MobileGcStepOnJitterCount = mobileGcStepOnJitterCount;
            LastMode = lastMode ?? string.Empty;
        }

        public int SpikeCount { get; }
        public double LastDeltaMs { get; }
        public double LastAvgMs { get; }
        public double LastThresholdMs { get; }
        public int LastBurstCount { get; }
        public int LastFramesSinceSpike { get; }
        public int LastMobileGcCount { get; }
        public double LastMobileGcTimeMs { get; }
        public int MobileGcStepOnJitterCount { get; }
        public string LastMode { get; }
    }

    [Serializable]
    public readonly struct SteadyStateTelemetrySnapshot
    {
        public static SteadyStateTelemetrySnapshot Empty =>
            new SteadyStateTelemetrySnapshot(
                controlLatencyMs: double.NaN,
                displayFrameAgeMs: double.NaN,
                senderBitrateKbps: double.NaN,
                senderFps: double.NaN,
                configuredVideoFps: 0,
                configuredMinBitrateKbps: double.NaN,
                configuredMaxBitrateKbps: double.NaN,
                graphicsSyncTimeoutMs: 0,
                decodeJitter: SteadyStateDecodeJitterSummary.Empty);

        public SteadyStateTelemetrySnapshot(
            double controlLatencyMs,
            double displayFrameAgeMs,
            double senderBitrateKbps,
            double senderFps,
            int configuredVideoFps,
            double configuredMinBitrateKbps,
            double configuredMaxBitrateKbps,
            int graphicsSyncTimeoutMs,
            SteadyStateDecodeJitterSummary decodeJitter)
        {
            ControlLatencyMs = controlLatencyMs;
            DisplayFrameAgeMs = displayFrameAgeMs;
            SenderBitrateKbps = senderBitrateKbps;
            SenderFps = senderFps;
            ConfiguredVideoFps = configuredVideoFps;
            ConfiguredMinBitrateKbps = configuredMinBitrateKbps;
            ConfiguredMaxBitrateKbps = configuredMaxBitrateKbps;
            GraphicsSyncTimeoutMs = graphicsSyncTimeoutMs;
            DecodeJitter = decodeJitter;
        }

        public double ControlLatencyMs { get; }
        public double DisplayFrameAgeMs { get; }
        public double SenderBitrateKbps { get; }
        public double SenderFps { get; }
        public int ConfiguredVideoFps { get; }
        public double ConfiguredMinBitrateKbps { get; }
        public double ConfiguredMaxBitrateKbps { get; }
        public int GraphicsSyncTimeoutMs { get; }
        public SteadyStateDecodeJitterSummary DecodeJitter { get; }
    }
}
