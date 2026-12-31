using NUnit.Framework;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class ControlMessageTests
    {
        [Test]
        public void ControlMessage_RoundTrip_Works()
        {
            var message = new ControlMessage
            {
                type = "hello",
                deviceId = "device-123",
                platform = "android",
                appVersion = "1.0.0",
                supportsTouch = true,
                supportsSensors = true,
                enableManualIpFallback = true,
            };

            var json = message.ToJson();
            Assert.That(ControlMessage.TryFromJson(json, out var parsed), Is.True);
            Assert.That(parsed.type, Is.EqualTo("hello"));
            Assert.That(parsed.deviceId, Is.EqualTo("device-123"));
            Assert.That(parsed.supportsTouch, Is.True);
            Assert.That(parsed.enableManualIpFallback, Is.True);
        }

        [Test]
        public void EmptyJson_FailsGracefully()
        {
            Assert.That(ControlMessage.TryFromJson(string.Empty, out _), Is.False);
        }
    }
}
