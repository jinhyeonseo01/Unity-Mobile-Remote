using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    internal static class InputBinaryGamepadCodec
    {
        internal static byte[] Encode(RemoteGamepadFrame frame)
        {
            var bytes = new byte[InputBinaryProtocol.HeaderSize + 28];
            InputBinaryCodecPrimitives.WriteHeader(bytes, RemoteInputMessageType.GamepadState, frame.Sequence, frame.TimestampMs);

            var offset = InputBinaryProtocol.HeaderSize;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, (int)frame.Buttons);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.LeftStickX);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.LeftStickY);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.RightStickX);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.RightStickY);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.LeftTrigger);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.RightTrigger);
            return bytes;
        }

        internal static bool TryParse(byte[] data, int offset, InputBinaryMessageHeader header, out ParsedInputMessage message)
        {
            message = default;
            if (data.Length < offset + 28)
            {
                return false;
            }

            var buttons = (RemoteGamepadButtons)InputBinaryCodecPrimitives.ReadInt32(data, offset);
            offset += 4;
            var leftX = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var leftY = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var rightX = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var rightY = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var leftTrigger = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var rightTrigger = InputBinaryCodecPrimitives.ReadSingle(data, offset);

            message = new ParsedInputMessage
            {
                Type = RemoteInputMessageType.GamepadState,
                GamepadFrame = new RemoteGamepadFrame
                {
                    Sequence = header.Sequence,
                    TimestampMs = header.TimestampMs,
                    Buttons = buttons,
                    LeftStickX = Mathf.Clamp(leftX, -1f, 1f),
                    LeftStickY = Mathf.Clamp(leftY, -1f, 1f),
                    RightStickX = Mathf.Clamp(rightX, -1f, 1f),
                    RightStickY = Mathf.Clamp(rightY, -1f, 1f),
                    LeftTrigger = Mathf.Clamp01(leftTrigger),
                    RightTrigger = Mathf.Clamp01(rightTrigger),
                },
            };
            return true;
        }
    }
}
