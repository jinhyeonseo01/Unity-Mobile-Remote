using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    internal static class InputBinaryKeyCodec
    {
        private const byte KeyFlagGamepadSource = 1 << 0;

        internal static byte[] Encode(RemoteKeyFrame frame)
        {
            var bytes = new byte[InputBinaryProtocol.HeaderSize + 16];
            InputBinaryCodecPrimitives.WriteHeader(bytes, RemoteInputMessageType.KeyEvent, frame.Sequence, frame.TimestampMs);

            var offset = InputBinaryProtocol.HeaderSize;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, frame.AndroidKeyCode);
            offset += 4;
            bytes[offset] = (byte)frame.Action;
            offset += 1;
            bytes[offset] = frame.IsGamepad ? KeyFlagGamepadSource : (byte)0;
            offset += 1;
            InputBinaryCodecPrimitives.WriteInt16(bytes, offset, (short)Mathf.Clamp(frame.RepeatCount, short.MinValue, short.MaxValue));
            offset += 2;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, frame.MetaState);
            offset += 4;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, frame.UnicodeChar);
            return bytes;
        }

        internal static bool TryParse(byte[] data, int offset, InputBinaryMessageHeader header, out ParsedInputMessage message)
        {
            message = default;
            if (data.Length < offset + 16)
            {
                return false;
            }

            var androidKeyCode = InputBinaryCodecPrimitives.ReadInt32(data, offset);
            offset += 4;
            var action = (RemoteKeyAction)data[offset];
            offset += 1;
            var flags = data[offset];
            offset += 1;
            var repeatCount = InputBinaryCodecPrimitives.ReadInt16(data, offset);
            offset += 2;
            var metaState = InputBinaryCodecPrimitives.ReadInt32(data, offset);
            offset += 4;
            var unicodeChar = InputBinaryCodecPrimitives.ReadInt32(data, offset);

            message = new ParsedInputMessage
            {
                Type = RemoteInputMessageType.KeyEvent,
                KeyFrame = new RemoteKeyFrame
                {
                    Sequence = header.Sequence,
                    TimestampMs = header.TimestampMs,
                    AndroidKeyCode = androidKeyCode,
                    Action = action,
                    MetaState = metaState,
                    RepeatCount = repeatCount,
                    UnicodeChar = unicodeChar,
                    IsGamepad = (flags & KeyFlagGamepadSource) != 0,
                },
            };
            return true;
        }
    }
}
