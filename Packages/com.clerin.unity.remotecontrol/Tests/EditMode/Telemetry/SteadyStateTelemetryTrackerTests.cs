using NUnit.Framework;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class SteadyStateTelemetryTrackerTests
    {
        [Test]
        public void ApplyStreamingStatus_UpdatesConfiguredVideoAndGraphicsSyncFields()
        {
            var tracker = new HostSteadyStateTelemetryTracker();

            Assert.That(tracker.ApplyStreamingStatus("video_params:fps=60,min=1000000,max=4000000"), Is.True);
            Assert.That(tracker.ApplyStreamingStatus("graphics_sync_timeout:250ms"), Is.True);

            var snapshot = tracker.Current;
            Assert.That(snapshot.ConfiguredVideoFps, Is.EqualTo(60));
            Assert.That(snapshot.ConfiguredMinBitrateKbps, Is.EqualTo(1_000d));
            Assert.That(snapshot.ConfiguredMaxBitrateKbps, Is.EqualTo(4_000d));
            Assert.That(snapshot.GraphicsSyncTimeoutMs, Is.EqualTo(250));
        }

        [Test]
        public void ApplyCompanionTelemetry_UpdatesDecodeJitterSummary_AndCountsGcSteps()
        {
            var tracker = new HostSteadyStateTelemetryTracker();

            Assert.That(
                tracker.ApplyCompanionTelemetry(
                    "video_decode_jitter_spike",
                    "schema=v2,delta=30ms,avg=10ms,threshold=20ms,burst=2,frames_since_last_spike=5,gc_count=1,gc_time=2ms,mode=balanced"),
                Is.True);
            Assert.That(
                tracker.ApplyCompanionTelemetry(
                    "video_decode_jitter_spike",
                    "schema=v2,delta=31ms,avg=11ms,threshold=21ms,burst=3,frames_since_last_spike=6,gc_count=2,gc_time=3ms,mode=balanced"),
                Is.True);

            var summary = tracker.Current.DecodeJitter;
            Assert.That(summary.SpikeCount, Is.EqualTo(2));
            Assert.That(summary.LastDeltaMs, Is.EqualTo(31d));
            Assert.That(summary.LastAvgMs, Is.EqualTo(11d));
            Assert.That(summary.LastThresholdMs, Is.EqualTo(21d));
            Assert.That(summary.LastBurstCount, Is.EqualTo(3));
            Assert.That(summary.LastFramesSinceSpike, Is.EqualTo(6));
            Assert.That(summary.LastMobileGcCount, Is.EqualTo(2));
            Assert.That(summary.LastMobileGcTimeMs, Is.EqualTo(3d));
            Assert.That(summary.MobileGcStepOnJitterCount, Is.EqualTo(1));
            Assert.That(summary.LastMode, Is.EqualTo("balanced"));
        }

        [Test]
        public void Reset_ClearsSnapshotToEmptyDefaults()
        {
            var tracker = new HostSteadyStateTelemetryTracker();
            tracker.UpdateControlLatency(42d);
            tracker.UpdateDisplayFrameAge(84d);
            tracker.UpdateSenderThroughput(2_048d, 60d);
            tracker.ApplyStreamingStatus("video_params:fps=60,min=1000000,max=4000000");
            tracker.ApplyStreamingStatus("graphics_sync_timeout:250ms");
            tracker.ApplyCompanionTelemetry(
                "video_decode_jitter_spike",
                "schema=v2,delta=30ms,avg=10ms,threshold=20ms,burst=2,frames_since_last_spike=5,gc_count=1,gc_time=2ms,mode=balanced");

            tracker.Reset();

            var snapshot = tracker.Current;
            Assert.That(snapshot.ControlLatencyMs, Is.NaN);
            Assert.That(snapshot.DisplayFrameAgeMs, Is.NaN);
            Assert.That(snapshot.SenderBitrateKbps, Is.NaN);
            Assert.That(snapshot.SenderFps, Is.NaN);
            Assert.That(snapshot.ConfiguredVideoFps, Is.Zero);
            Assert.That(snapshot.ConfiguredMinBitrateKbps, Is.NaN);
            Assert.That(snapshot.ConfiguredMaxBitrateKbps, Is.NaN);
            Assert.That(snapshot.GraphicsSyncTimeoutMs, Is.Zero);
            Assert.That(snapshot.DecodeJitter.SpikeCount, Is.Zero);
            Assert.That(snapshot.DecodeJitter.LastDeltaMs, Is.NaN);
            Assert.That(snapshot.DecodeJitter.MobileGcStepOnJitterCount, Is.Zero);
            Assert.That(snapshot.DecodeJitter.LastMode, Is.EqualTo(string.Empty));
        }
    }
}
