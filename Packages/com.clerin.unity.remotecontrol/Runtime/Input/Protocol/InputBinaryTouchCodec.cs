using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    internal static class InputBinaryTouchCodec
    {
        private const int TouchPointPayloadSize = 28;

        internal static byte[] Encode(RemoteTouchBatch batch)
        {
            var touchCount = (ushort)(batch.Touches?.Length ?? 0);
            var payloadSize = 2 + touchCount * TouchPointPayloadSize;
            var bytes = new byte[InputBinaryProtocol.HeaderSize + payloadSize];
            InputBinaryCodecPrimitives.WriteHeader(bytes, RemoteInputMessageType.TouchBatch, batch.Sequence, batch.TimestampMs);

            var offset = InputBinaryProtocol.HeaderSize;
            InputBinaryCodecPrimitives.WriteUInt16(bytes, offset, touchCount);
            offset += 2;

            if (batch.Touches != null)
            {
                foreach (var touch in batch.Touches)
                {
                    InputBinaryCodecPrimitives.WriteInt32(bytes, offset, touch.TouchId);
                    offset += 4;
                    bytes[offset] = (byte)touch.Phase;
                    offset += 1;
                    bytes[offset] = (byte)(touch.Flags & (RemoteTouchFlags.Indirect | RemoteTouchFlags.Stylus | RemoteTouchFlags.Eraser));
                    offset += 1;
                    InputBinaryCodecPrimitives.WriteUInt16(bytes, offset, 0);
                    offset += 2;
                    InputBinaryCodecPrimitives.WriteSingle(bytes, offset, touch.XNorm);
                    offset += 4;
                    InputBinaryCodecPrimitives.WriteSingle(bytes, offset, touch.YNorm);
                    offset += 4;
                    InputBinaryCodecPrimitives.WriteSingle(bytes, offset, touch.Pressure);
                    offset += 4;
                    InputBinaryCodecPrimitives.WriteSingle(bytes, offset, touch.RadiusXNorm);
                    offset += 4;
                    InputBinaryCodecPrimitives.WriteSingle(bytes, offset, touch.RadiusYNorm);
                    offset += 4;
                }
            }

            return bytes;
        }

        internal static bool TryParse(byte[] data, int offset, InputBinaryMessageHeader header, out ParsedInputMessage message)
        {
            message = default;
            if (data.Length < offset + 2)
            {
                return false;
            }

            var touchCount = InputBinaryCodecPrimitives.ReadUInt16(data, offset);
            offset += 2;

            var touches = new RemoteTouchPoint[touchCount];
            for (var i = 0; i < touchCount; i++)
            {
                if (data.Length < offset + TouchPointPayloadSize)
                {
                    return false;
                }

                var touchId = InputBinaryCodecPrimitives.ReadInt32(data, offset);
                offset += 4;
                var phase = (TouchPhase)data[offset];
                offset += 1;
                var flags = (RemoteTouchFlags)data[offset];
                offset += 1;
                offset += 2;
                var xNorm = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                var yNorm = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                var pressure = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                var radiusXNorm = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;
                var radiusYNorm = InputBinaryCodecPrimitives.ReadSingle(data, offset);
                offset += 4;

                touches[i] = new RemoteTouchPoint
                {
                    TouchId = touchId,
                    Phase = phase,
                    Flags = flags & (RemoteTouchFlags.Indirect | RemoteTouchFlags.Stylus | RemoteTouchFlags.Eraser),
                    XNorm = Mathf.Clamp01(xNorm),
                    YNorm = Mathf.Clamp01(yNorm),
                    Pressure = Mathf.Max(pressure, 0f),
                    RadiusXNorm = Mathf.Max(radiusXNorm, 0f),
                    RadiusYNorm = Mathf.Max(radiusYNorm, 0f),
                };
            }

            message = new ParsedInputMessage
            {
                Type = RemoteInputMessageType.TouchBatch,
                TouchBatch = new RemoteTouchBatch
                {
                    Sequence = header.Sequence,
                    TimestampMs = header.TimestampMs,
                    Touches = touches,
                },
            };
            return true;
        }
    }
}
