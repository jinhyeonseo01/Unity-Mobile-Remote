using NUnit.Framework;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class TelemetryPayloadParserTests
    {
        [Test]
        public void ParseDecodeJitterV2_ParsesCoreFields()
        {
            const string payload =
                "video_decode_jitter_spike:schema=v2,delta=96ms,avg=28ms,threshold=51ms,burst=1,frames_since_last_spike=44,ping_age=472ms,net_jitter=2ms,net_rtt=4ms,queue_depth=0,net_pkt_lost_d=0,gc_count=1,gc_time=51ms,mode=direct";

            var parsed = CompanionTelemetryPayloadParser.TryParseDecodeJitterV2(payload, out var telemetry);

            Assert.That(parsed, Is.True);
            Assert.That(telemetry.Schema, Is.EqualTo("v2"));
            Assert.That(telemetry.DeltaMs, Is.EqualTo(96d));
            Assert.That(telemetry.AvgMs, Is.EqualTo(28d));
            Assert.That(telemetry.ThresholdMs, Is.EqualTo(51d));
            Assert.That(telemetry.BurstCount, Is.EqualTo(1));
            Assert.That(telemetry.FramesSinceLastSpike, Is.EqualTo(44));
            Assert.That(telemetry.PingAgeMs, Is.EqualTo(472d));
            Assert.That(telemetry.NetJitterMs, Is.EqualTo(2d));
            Assert.That(telemetry.NetRttMs, Is.EqualTo(4d));
            Assert.That(telemetry.PacketLossDelta, Is.EqualTo(0d));
            Assert.That(telemetry.GcCount, Is.EqualTo(1));
            Assert.That(telemetry.GcTimeMs, Is.EqualTo(51d));
            Assert.That(telemetry.Mode, Is.EqualTo("direct"));
        }

        [Test]
        public void ParseDecodeJitterV2_RejectsUnknownSchema()
        {
            const string payload = "schema=v3,delta=100ms,avg=30ms";

            var parsed = CompanionTelemetryPayloadParser.TryParseDecodeJitterV2(payload, out _);

            Assert.That(parsed, Is.False);
        }
    }
}
