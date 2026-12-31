using System;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class InputBinaryProtocolTests
    {
        [Test]
        public void TouchBatch_RoundTrip_ParsesSuccessfully()
        {
            var batch = new RemoteTouchBatch
            {
                Sequence = 7,
                TimestampMs = 12345,
                Touches = new[]
                {
                    new RemoteTouchPoint
                    {
                        TouchId = 1,
                        Phase = UnityEngine.TouchPhase.Began,
                        Flags = RemoteTouchFlags.Indirect | RemoteTouchFlags.Stylus,
                        XNorm = 0.5f,
                        YNorm = 0.25f,
                        Pressure = 0.9f,
                        RadiusXNorm = 0.05f,
                        RadiusYNorm = 0.07f,
                    },
                },
            };

            var bytes = InputBinaryProtocol.EncodeTouchBatch(batch);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.TouchBatch));
            Assert.That(parsed.TouchBatch.Sequence, Is.EqualTo(7));
            Assert.That(parsed.TouchBatch.TimestampMs, Is.EqualTo(12345ul));
            Assert.That(parsed.TouchBatch.Touches.Length, Is.EqualTo(1));
            Assert.That(parsed.TouchBatch.Touches[0].TouchId, Is.EqualTo(1));
            Assert.That(parsed.TouchBatch.Touches[0].Flags, Is.EqualTo(RemoteTouchFlags.Indirect | RemoteTouchFlags.Stylus));
            Assert.That(parsed.TouchBatch.Touches[0].RadiusXNorm, Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(parsed.TouchBatch.Touches[0].RadiusYNorm, Is.EqualTo(0.07f).Within(0.0001f));
        }

        [Test]
        public void TouchBatch_Version1Payload_FailsParseAfterHardCutover()
        {
            var batch = new RemoteTouchBatch
            {
                Sequence = 8,
                TimestampMs = 222,
                Touches = new[]
                {
                    new RemoteTouchPoint
                    {
                        TouchId = 2,
                        Phase = UnityEngine.TouchPhase.Moved,
                        XNorm = 0.2f,
                        YNorm = 0.3f,
                        Pressure = 0.4f,
                    },
                },
            };

            var bytes = InputBinaryProtocol.EncodeTouchBatch(batch);
            bytes[0] = 1;

            Assert.That(InputBinaryProtocol.TryParse(bytes, out _), Is.False);
        }

        [Test]
        public void SensorFrame_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemoteSensorFrame
            {
                Sequence = 3,
                TimestampMs = 999,
                HasAccel = true,
                HasGyro = true,
                HasAttitude = true,
                Accel = new Vector3(1, 2, 3),
                Gyro = new Vector3(4, 5, 6),
                Attitude = new Quaternion(0, 0, 0, 1),
            };

            var bytes = InputBinaryProtocol.EncodeSensorFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.SensorFrame));
            Assert.That(parsed.SensorFrame.HasAccel, Is.True);
            Assert.That(parsed.SensorFrame.Accel.x, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void SensorFrame_ExtendedFields_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemoteSensorFrame
            {
                Sequence = 4,
                TimestampMs = 1001,
                HasGravity = true,
                HasLinearAccel = true,
                HasMagneticField = true,
                HasLight = true,
                HasPressure = true,
                HasProximity = true,
                HasHumidity = true,
                HasAmbientTemperature = true,
                HasStepCount = true,
                HasHingeAngle = true,
                Gravity = new Vector3(0.1f, 0.2f, 0.3f),
                LinearAccel = new Vector3(1.1f, 1.2f, 1.3f),
                MagneticField = new Vector3(2.1f, 2.2f, 2.3f),
                Light = 350.5f,
                Pressure = 1012.8f,
                Proximity = 3.5f,
                Humidity = 42.5f,
                AmbientTemperature = 24.25f,
                StepCount = 1234,
                HingeAngle = 137.5f,
            };

            var bytes = InputBinaryProtocol.EncodeSensorFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.SensorFrame));
            Assert.That(parsed.SensorFrame.HasGravity, Is.True);
            Assert.That(parsed.SensorFrame.HasLinearAccel, Is.True);
            Assert.That(parsed.SensorFrame.HasMagneticField, Is.True);
            Assert.That(parsed.SensorFrame.HasLight, Is.True);
            Assert.That(parsed.SensorFrame.HasPressure, Is.True);
            Assert.That(parsed.SensorFrame.HasProximity, Is.True);
            Assert.That(parsed.SensorFrame.HasHumidity, Is.True);
            Assert.That(parsed.SensorFrame.HasAmbientTemperature, Is.True);
            Assert.That(parsed.SensorFrame.HasStepCount, Is.True);
            Assert.That(parsed.SensorFrame.HasHingeAngle, Is.True);
            Assert.That(parsed.SensorFrame.Gravity.x, Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.LinearAccel.y, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.MagneticField.z, Is.EqualTo(2.3f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.Light, Is.EqualTo(350.5f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.Pressure, Is.EqualTo(1012.8f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.Proximity, Is.EqualTo(3.5f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.Humidity, Is.EqualTo(42.5f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.AmbientTemperature, Is.EqualTo(24.25f).Within(0.0001f));
            Assert.That(parsed.SensorFrame.StepCount, Is.EqualTo(1234));
            Assert.That(parsed.SensorFrame.HingeAngle, Is.EqualTo(137.5f).Within(0.0001f));
        }

        [Test]
        public void SensorFrame_LegacyPayload_ParsesSuccessfully()
        {
            var frame = new RemoteSensorFrame
            {
                Sequence = 5,
                TimestampMs = 1002,
                HasAccel = true,
                HasGyro = true,
                HasAttitude = true,
                Accel = new Vector3(1f, 2f, 3f),
                Gyro = new Vector3(4f, 5f, 6f),
                Attitude = Quaternion.identity,
            };

            var encoded = InputBinaryProtocol.EncodeSensorFrame(frame);
            var legacyPayloadBytes = new byte[InputBinaryProtocol.HeaderSize + 44];
            Buffer.BlockCopy(encoded, 0, legacyPayloadBytes, 0, legacyPayloadBytes.Length);

            Assert.That(InputBinaryProtocol.TryParse(legacyPayloadBytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.SensorFrame));
            Assert.That(parsed.SensorFrame.HasAccel, Is.True);
            Assert.That(parsed.SensorFrame.HasGyro, Is.True);
            Assert.That(parsed.SensorFrame.HasAttitude, Is.True);
            Assert.That(parsed.SensorFrame.HasGravity, Is.False);
            Assert.That(parsed.SensorFrame.HasLinearAccel, Is.False);
            Assert.That(parsed.SensorFrame.HasStepCount, Is.False);
            Assert.That(parsed.SensorFrame.HasHingeAngle, Is.False);
        }

        [Test]
        public void SensorFrame_OldExtendedPayload_ParsesSuccessfully()
        {
            var frame = new RemoteSensorFrame
            {
                Sequence = 6,
                TimestampMs = 1003,
                HasGravity = true,
                HasLinearAccel = true,
                HasMagneticField = true,
                HasLight = true,
                HasPressure = true,
                HasProximity = true,
                HasHumidity = true,
                HasAmbientTemperature = true,
                HasStepCount = true,
                HasHingeAngle = true,
                Gravity = new Vector3(0.4f, 0.5f, 0.6f),
                LinearAccel = new Vector3(1.4f, 1.5f, 1.6f),
                MagneticField = new Vector3(2.4f, 2.5f, 2.6f),
                Light = 600f,
                Pressure = 1000f,
                Proximity = 1f,
                Humidity = 50f,
                AmbientTemperature = 22f,
                StepCount = 55,
                HingeAngle = 90f,
            };

            var encoded = InputBinaryProtocol.EncodeSensorFrame(frame);
            var oldExtendedBytes = new byte[InputBinaryProtocol.HeaderSize + 104];
            Buffer.BlockCopy(encoded, 0, oldExtendedBytes, 0, oldExtendedBytes.Length);

            Assert.That(InputBinaryProtocol.TryParse(oldExtendedBytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.SensorFrame));
            Assert.That(parsed.SensorFrame.HasGravity, Is.True);
            Assert.That(parsed.SensorFrame.HasStepCount, Is.True);
            Assert.That(parsed.SensorFrame.HasHingeAngle, Is.False);
            Assert.That(parsed.SensorFrame.HingeAngle, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void InvalidVersion_FailsParse()
        {
            var bytes = new byte[InputBinaryProtocol.HeaderSize];
            bytes[0] = 99;
            Assert.That(InputBinaryProtocol.TryParse(bytes, out _), Is.False);
        }

        [Test]
        public void KeyFrame_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemoteKeyFrame
            {
                Sequence = 11,
                TimestampMs = 4567,
                AndroidKeyCode = 29,
                Action = RemoteKeyAction.Down,
                MetaState = 0,
                RepeatCount = 0,
                UnicodeChar = 'a',
                IsGamepad = false,
            };

            var bytes = InputBinaryProtocol.EncodeKeyFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.KeyEvent));
            Assert.That(parsed.KeyFrame.AndroidKeyCode, Is.EqualTo(29));
            Assert.That(parsed.KeyFrame.Action, Is.EqualTo(RemoteKeyAction.Down));
            Assert.That(parsed.KeyFrame.UnicodeChar, Is.EqualTo('a'));
            Assert.That(parsed.KeyFrame.IsGamepad, Is.False);
        }

        [Test]
        public void KeyFrame_BackKey_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemoteKeyFrame
            {
                Sequence = 12,
                TimestampMs = 4568,
                AndroidKeyCode = 4,
                Action = RemoteKeyAction.Up,
                MetaState = 0,
                RepeatCount = 0,
                UnicodeChar = 0,
                IsGamepad = false,
            };

            var bytes = InputBinaryProtocol.EncodeKeyFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.KeyEvent));
            Assert.That(parsed.KeyFrame.AndroidKeyCode, Is.EqualTo(4));
            Assert.That(parsed.KeyFrame.Action, Is.EqualTo(RemoteKeyAction.Up));
            Assert.That(parsed.KeyFrame.UnicodeChar, Is.EqualTo(0));
        }

        [Test]
        public void PointerFrame_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemotePointerFrame
            {
                Sequence = 13,
                TimestampMs = 9012,
                Action = RemotePointerAction.ButtonDown,
                Source = RemotePointerSource.Mouse,
                Buttons = RemotePointerButtons.Primary | RemotePointerButtons.Secondary,
                XNorm = 0.75f,
                YNorm = 0.4f,
                ScrollX = 0f,
                ScrollY = 0f,
            };

            var bytes = InputBinaryProtocol.EncodePointerFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.PointerEvent));
            Assert.That(parsed.PointerFrame.Action, Is.EqualTo(RemotePointerAction.ButtonDown));
            Assert.That(parsed.PointerFrame.Source, Is.EqualTo(RemotePointerSource.Mouse));
            Assert.That(parsed.PointerFrame.Buttons.HasFlag(RemotePointerButtons.Primary), Is.True);
            Assert.That(parsed.PointerFrame.XNorm, Is.EqualTo(0.75f).Within(0.0001f));
        }

        [Test]
        public void PointerFrame_StylusSource_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemotePointerFrame
            {
                Sequence = 14,
                TimestampMs = 9013,
                Action = RemotePointerAction.Move,
                Source = RemotePointerSource.Stylus,
                Buttons = RemotePointerButtons.Primary,
                XNorm = 0.25f,
                YNorm = 0.6f,
                ScrollX = 0f,
                ScrollY = 0f,
            };

            var bytes = InputBinaryProtocol.EncodePointerFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.PointerFrame.Source, Is.EqualTo(RemotePointerSource.Stylus));
            Assert.That(parsed.PointerFrame.Buttons.HasFlag(RemotePointerButtons.Primary), Is.True);
        }

        [Test]
        public void PointerFrame_TouchpadSource_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemotePointerFrame
            {
                Sequence = 15,
                TimestampMs = 9014,
                Action = RemotePointerAction.Scroll,
                Source = RemotePointerSource.Touchpad,
                Buttons = RemotePointerButtons.None,
                XNorm = 0.5f,
                YNorm = 0.5f,
                ScrollX = 1.25f,
                ScrollY = -2.5f,
            };

            var bytes = InputBinaryProtocol.EncodePointerFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.PointerFrame.Source, Is.EqualTo(RemotePointerSource.Touchpad));
            Assert.That(parsed.PointerFrame.ScrollX, Is.EqualTo(1.25f).Within(0.0001f));
            Assert.That(parsed.PointerFrame.ScrollY, Is.EqualTo(-2.5f).Within(0.0001f));
        }

        [Test]
        public void GamepadFrame_RoundTrip_ParsesSuccessfully()
        {
            var frame = new RemoteGamepadFrame
            {
                Sequence = 17,
                TimestampMs = 777,
                Buttons = RemoteGamepadButtons.South | RemoteGamepadButtons.Start,
                LeftStickX = 0.2f,
                LeftStickY = -0.3f,
                RightStickX = 0.4f,
                RightStickY = 0.5f,
                LeftTrigger = 0.6f,
                RightTrigger = 0.7f,
            };

            var bytes = InputBinaryProtocol.EncodeGamepadFrame(frame);
            Assert.That(InputBinaryProtocol.TryParse(bytes, out var parsed), Is.True);
            Assert.That(parsed.Type, Is.EqualTo(RemoteInputMessageType.GamepadState));
            Assert.That(parsed.GamepadFrame.Buttons.HasFlag(RemoteGamepadButtons.South), Is.True);
            Assert.That(parsed.GamepadFrame.Buttons.HasFlag(RemoteGamepadButtons.Start), Is.True);
            Assert.That(parsed.GamepadFrame.LeftTrigger, Is.EqualTo(0.6f).Within(0.0001f));
        }
    }
}
