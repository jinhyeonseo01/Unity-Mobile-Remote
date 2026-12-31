using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class ProtocolContractSnapshotTests
    {
        [Test]
        public void ControlMessage_JsonContract_ContainsCoreFields()
        {
            var message = new ControlMessage
            {
                type = "telemetry_event",
                sessionId = "session-1",
                selectedDeviceId = "device-1",
                deviceId = "device-1",
                displayName = "Pixel",
                platform = "android",
                appVersion = "1.0.0",
                supportsTouch = true,
                supportsSensors = true,
                screenWidth = 1080,
                screenHeight = 2280,
                hostState = "streaming",
                enableManualIpFallback = true,
                enableSensors = 1,
                decodeOnlyVideo = 0,
                videoBufferFrames = 1,
                videoBufferMs = 16,
                targetFrameRate = 60,
                pairingToken = "token",
                pingId = "42",
                hostTimestampMs = 11,
                hostVideoFrameTimestampMs = 16,
                hostVideoFrameSequence = 17,
                clientReceiveTimestampMs = 12,
                clientSendTimestampMs = 13,
                clientDecodeTimestampMs = 14,
                clientRenderTimestampMs = 15,
                telemetryType = "video_decode_jitter_spike",
                telemetryPayload = "schema=v2,delta=40,avg=20,threshold=35,gc_count=1,gc_time=20",
                sdpType = "answer",
                sdp = "v=0",
                candidate = "candidate",
                sdpMid = "0",
                sdpMLineIndex = 0,
                error = "none",
            };

            var json = message.ToJson();

            Assert.That(json, Does.Contain("\"type\""));
            Assert.That(json, Does.Contain("\"sessionId\""));
            Assert.That(json, Does.Contain("\"selectedDeviceId\""));
            Assert.That(json, Does.Contain("\"deviceId\""));
            Assert.That(json, Does.Contain("\"pairingToken\""));
            Assert.That(json, Does.Contain("\"videoBufferFrames\""));
            Assert.That(json, Does.Contain("\"targetFrameRate\""));
            Assert.That(json, Does.Contain("\"pingId\""));
            Assert.That(json, Does.Contain("\"hostVideoFrameTimestampMs\""));
            Assert.That(json, Does.Contain("\"hostVideoFrameSequence\""));
            Assert.That(json, Does.Contain("\"clientReceiveTimestampMs\""));
            Assert.That(json, Does.Contain("\"telemetryType\""));
            Assert.That(json, Does.Contain("\"telemetryPayload\""));
            Assert.That(json, Does.Contain("schema=v2"));
            Assert.That(json, Does.Contain("\"candidate\""));
        }

        [Test]
        public void InputBinaryProtocol_HeaderContract_IsStableAcrossMessageTypes()
        {
            var touchBytes = InputBinaryProtocol.EncodeTouchBatch(new RemoteTouchBatch
            {
                Sequence = 1,
                TimestampMs = 100,
                Touches = new[]
                {
                    new RemoteTouchPoint
                    {
                        TouchId = 1,
                        Phase = TouchPhase.Moved,
                        Flags = RemoteTouchFlags.Indirect,
                        XNorm = 0.2f,
                        YNorm = 0.3f,
                        Pressure = 0.4f,
                        RadiusXNorm = 0.05f,
                        RadiusYNorm = 0.06f,
                    },
                },
            });

            var sensorBytes = InputBinaryProtocol.EncodeSensorFrame(new RemoteSensorFrame
            {
                Sequence = 2,
                TimestampMs = 101,
                HasAccel = true,
                Accel = Vector3.one,
            });

            var keyBytes = InputBinaryProtocol.EncodeKeyFrame(new RemoteKeyFrame
            {
                Sequence = 3,
                TimestampMs = 102,
                AndroidKeyCode = 29,
                Action = RemoteKeyAction.Down,
            });

            var pointerBytes = InputBinaryProtocol.EncodePointerFrame(new RemotePointerFrame
            {
                Sequence = 4,
                TimestampMs = 103,
                Action = RemotePointerAction.Move,
                Source = RemotePointerSource.Mouse,
            });

            var gamepadBytes = InputBinaryProtocol.EncodeGamepadFrame(new RemoteGamepadFrame
            {
                Sequence = 5,
                TimestampMs = 104,
            });

            AssertHeader(touchBytes, expectedType: 1, expectedSequence: 1, expectedTimestampMs: 100);
            AssertHeader(sensorBytes, expectedType: 2, expectedSequence: 2, expectedTimestampMs: 101);
            AssertHeader(keyBytes, expectedType: 3, expectedSequence: 3, expectedTimestampMs: 102);
            AssertHeader(pointerBytes, expectedType: 4, expectedSequence: 4, expectedTimestampMs: 103);
            AssertHeader(gamepadBytes, expectedType: 5, expectedSequence: 5, expectedTimestampMs: 104);
            Assert.That(touchBytes.Length, Is.EqualTo(InputBinaryProtocol.HeaderSize + 2 + 28));
        }

        private static void AssertHeader(byte[] payload, byte expectedType, uint expectedSequence, ulong expectedTimestampMs)
        {
            Assert.That(payload, Is.Not.Null);
            Assert.That(payload.Length, Is.GreaterThanOrEqualTo(InputBinaryProtocol.HeaderSize));
            Assert.That(payload[0], Is.EqualTo(InputBinaryProtocol.CurrentVersion));
            Assert.That(payload[1], Is.EqualTo(expectedType));

            var sequenceBytes = new byte[4];
            var timestampBytes = new byte[8];
            System.Buffer.BlockCopy(payload, 2, sequenceBytes, 0, 4);
            System.Buffer.BlockCopy(payload, 6, timestampBytes, 0, 8);

            if (!System.BitConverter.IsLittleEndian)
            {
                System.Array.Reverse(sequenceBytes);
                System.Array.Reverse(timestampBytes);
            }

            var sequence = System.BitConverter.ToUInt32(sequenceBytes, 0);
            var timestampMs = System.BitConverter.ToUInt64(timestampBytes, 0);
            Assert.That(sequence, Is.EqualTo(expectedSequence));
            Assert.That(timestampMs, Is.EqualTo(expectedTimestampMs));
        }
    }
}
