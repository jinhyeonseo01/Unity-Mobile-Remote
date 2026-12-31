using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    internal static class InputBinaryPointerCodec
    {
        internal static byte[] Encode(RemotePointerFrame frame)
        {
            var bytes = new byte[InputBinaryProtocol.HeaderSize + 24];
            InputBinaryCodecPrimitives.WriteHeader(bytes, RemoteInputMessageType.PointerEvent, frame.Sequence, frame.TimestampMs);

            var offset = InputBinaryProtocol.HeaderSize;
            bytes[offset] = (byte)frame.Action;
            offset += 1;
            bytes[offset] = (byte)frame.Source;
            offset += 1;
            InputBinaryCodecPrimitives.WriteUInt16(bytes, offset, 0);
            offset += 2;
            InputBinaryCodecPrimitives.WriteInt32(bytes, offset, (int)frame.Buttons);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.XNorm);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.YNorm);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.ScrollX);
            offset += 4;
            InputBinaryCodecPrimitives.WriteSingle(bytes, offset, frame.ScrollY);
            return bytes;
        }

        internal static bool TryParse(byte[] data, int offset, InputBinaryMessageHeader header, out ParsedInputMessage message)
        {
            message = default;
            if (data.Length < offset + 24)
            {
                return false;
            }

            var action = (RemotePointerAction)data[offset];
            offset += 1;
            var source = (RemotePointerSource)data[offset];
            offset += 1;
            offset += 2;
            var buttons = (RemotePointerButtons)InputBinaryCodecPrimitives.ReadInt32(data, offset);
            offset += 4;
            var xNorm = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var yNorm = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var scrollX = InputBinaryCodecPrimitives.ReadSingle(data, offset);
            offset += 4;
            var scrollY = InputBinaryCodecPrimitives.ReadSingle(data, offset);

            message = new ParsedInputMessage
            {
                Type = RemoteInputMessageType.PointerEvent,
                PointerFrame = new RemotePointerFrame
                {
                    Sequence = header.Sequence,
                    TimestampMs = header.TimestampMs,
                    Action = action,
                    Source = source,
                    Buttons = buttons,
                    XNorm = Mathf.Clamp01(xNorm),
                    YNorm = Mathf.Clamp01(yNorm),
                    ScrollX = scrollX,
                    ScrollY = scrollY,
                },
            };
            return true;
        }
    }
}
