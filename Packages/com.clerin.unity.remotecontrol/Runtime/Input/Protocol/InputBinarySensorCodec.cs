using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    internal static class InputBinarySensorCodec
    {
        private const int SensorFlagAccel = 1;
        private const int SensorFlagGyro = 1 << 1;
        private const int SensorFlagAttitude = 1 << 2;
        private const int SensorFlagGravity = 1 << 3;
        private const int SensorFlagLinearAccel = 1 << 4;
        private const int SensorFlagMagneticField = 1 << 5;
        private const int SensorFlagLight = 1 << 6;
        private const int SensorFlagPressure = 1 << 7;
        private const int SensorFlagProximity = 1 << 8;
        private const int SensorFlagHumidity = 1 << 9;
        private const int SensorFlagAmbientTemperature = 1 << 10;
        private const int SensorFlagStepCount = 1 << 11;
        private const int SensorFlagHingeAngle = 1 << 12;
        private const int LegacySensorPayloadSize = 44;
        private const int ExtendedSensorPayloadSize = 108;
        private const int ExtendedSensorExtrasSizeWithoutHinge = 60;
        private const int ExtendedSensorExtrasSizeWithHinge = 64;

        internal static byte[] Encode(RemoteSensorFrame frame)
        {
            var bytes = new byte[InputBinaryProtocol.HeaderSize + ExtendedSensorPayloadSize];
            InputBinaryCodecPrimitives.WriteHeader(bytes, RemoteInputMessageType.SensorFrame, frame.Sequence, frame.TimestampMs);

            var offset = InputBinaryProtocol.HeaderSize;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, BuildFlags(frame));
            offset += 4;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Accel.x);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 4, frame.Accel.y);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 8, frame.Accel.z);
            offset += 12;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Gyro.x);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 4, frame.Gyro.y);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 8, frame.Gyro.z);
            offset += 12;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Attitude.x);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 4, frame.Attitude.y);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 8, frame.Attitude.z);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 12, frame.Attitude.w);
            offset += 16;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Gravity.x);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 4, frame.Gravity.y);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 8, frame.Gravity.z);
            offset += 12;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.LinearAccel.x);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 4, frame.LinearAccel.y);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 8, frame.LinearAccel.z);
            offset += 12;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.MagneticField.x);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 4, frame.MagneticField.y);
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset + 8, frame.MagneticField.z);
            offset += 12;

            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Light);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Pressure);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Proximity);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.Humidity);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.AmbientTemperature);
            offset += 4;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, frame.StepCount);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.HingeAngle);

            return bytes;
        }

        internal static bool TryParse(byte[] data, int offset, InputBinaryMessageHeader header, out ParsedInputMessage message)
        {
            message = default;
            if (data.Length < offset + LegacySensorPayloadSize)
            {
                return false;
            }

            var flags = InputBinaryCodecPrimitives.ReadInt32(data, offset);
            offset += 4;

            var accel = new Vector3(
                InputBinaryCodecPrimitives.ReadSingle(data, offset),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 4),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 8));
            offset += 12;

            var gyro = new Vector3(
                InputBinaryCodecPrimitives.ReadSingle(data, offset),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 4),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 8));
            offset += 12;

            var attitude = new Quaternion(
                InputBinaryCodecPrimitives.ReadSingle(data, offset),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 4),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 8),
                InputBinaryCodecPrimitives.ReadSingle(data, offset + 12));
            offset += 16;

            var gravity = Vector3.zero;
            var linearAccel = Vector3.zero;
            var magneticField = Vector3.zero;
            var light = 0f;
            var pressure = 0f;
            var proximity = 0f;
            var humidity = 0f;
            var ambientTemperature = 0f;
            var stepCount = 0;
            var hingeAngle = 0f;

            var extrasOffset = offset;
            var canParseExtended = data.Length >= extrasOffset + ExtendedSensorExtrasSizeWithoutHinge;
            if (canParseExtended)
            {
                offset = extrasOffset;
                gravity = new Vector3(
                    InputBinaryCodecPrimitives.ReadSingle(data, offset),
                    InputBinaryCodecPrimitives.ReadSingle(data, offset + 4),
                    InputBinaryCodecPrimitives.ReadSingle(data, offset + 8));
                offset += 12;

                linearAccel = new Vector3(
                    InputBinaryCodecPrimitives.ReadSingle(data, offset),
                    InputBinaryCodecPrimitives.ReadSingle(data, offset + 4),
                    InputBinaryCodecPrimitives.ReadSingle(data, offset + 8));
                offset += 12;

                magneticField = new Vector3(
                    InputBinaryCodecPrimitives.ReadSingle(data, offset),
                    InputBinaryCodecPrimitives.ReadSingle(data, offset + 4),
                    InputBinaryCodecPrimitives.ReadSingle(data, offset + 8));
                offset += 12;

                light = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                pressure = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                proximity = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                humidity = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                ambientTemperature = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                stepCount = InputBinaryCodecPrimitives.ReadInt32(data, offset);
            }

            var canParseHingeAngle = data.Length >= extrasOffset + ExtendedSensorExtrasSizeWithHinge;
            if (canParseHingeAngle)
            {
                hingeAngle = InputBinaryCodecPrimitives.ReadSingle(data, extrasOffset + ExtendedSensorExtrasSizeWithoutHinge);
            }

            message = new ParsedInputMessage
            {
                Type = RemoteInputMessageType.SensorFrame,
                SensorFrame = new RemoteSensorFrame
                {
                    Sequence = header.Sequence,
                    TimestampMs = header.TimestampMs,
                    HasAccel = (flags & SensorFlagAccel) != 0,
                    HasGyro = (flags & SensorFlagGyro) != 0,
                    HasAttitude = (flags & SensorFlagAttitude) != 0,
                    HasGravity = canParseExtended && (flags & SensorFlagGravity) != 0,
                    HasLinearAccel = canParseExtended && (flags & SensorFlagLinearAccel) != 0,
                    HasMagneticField = canParseExtended && (flags & SensorFlagMagneticField) != 0,
                    HasLight = canParseExtended && (flags & SensorFlagLight) != 0,
                    HasPressure = canParseExtended && (flags & SensorFlagPressure) != 0,
                    HasProximity = canParseExtended && (flags & SensorFlagProximity) != 0,
                    HasHumidity = canParseExtended && (flags & SensorFlagHumidity) != 0,
                    HasAmbientTemperature = canParseExtended && (flags & SensorFlagAmbientTemperature) != 0,
                    HasStepCount = canParseExtended && (flags & SensorFlagStepCount) != 0,
                    HasHingeAngle = canParseHingeAngle && (flags & SensorFlagHingeAngle) != 0,
                    Accel = accel,
                    Gyro = gyro,
                    Attitude = attitude,
                    Gravity = gravity,
                    LinearAccel = linearAccel,
                    MagneticField = magneticField,
                    Light = light,
                    Pressure = pressure,
                    Proximity = proximity,
                    Humidity = humidity,
                    AmbientTemperature = ambientTemperature,
                    StepCount = stepCount,
                    HingeAngle = hingeAngle,
                },
            };
            return true;
        }

        private static int BuildFlags(RemoteSensorFrame frame)
        {
            var flags = 0;
            if (frame.HasAccel) flags |= SensorFlagAccel;
            if (frame.HasGyro) flags |= SensorFlagGyro;
            if (frame.HasAttitude) flags |= SensorFlagAttitude;
            if (frame.HasGravity) flags |= SensorFlagGravity;
            if (frame.HasLinearAccel) flags |= SensorFlagLinearAccel;
            if (frame.HasMagneticField) flags |= SensorFlagMagneticField;
            if (frame.HasLight) flags |= SensorFlagLight;
            if (frame.HasPressure) flags |= SensorFlagPressure;
            if (frame.HasProximity) flags |= SensorFlagProximity;
            if (frame.HasHumidity) flags |= SensorFlagHumidity;
            if (frame.HasAmbientTemperature) flags |= SensorFlagAmbientTemperature;
            if (frame.HasStepCount) flags |= SensorFlagStepCount;
            if (frame.HasHingeAngle) flags |= SensorFlagHingeAngle;
            return flags;
        }
    }
}
