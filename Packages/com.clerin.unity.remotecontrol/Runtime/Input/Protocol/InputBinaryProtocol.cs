namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Shared binary protocol facade for DataChannel input frames.
    /// Layout (little-endian):
    /// [version:1][type:1][seq:4][timestampMs:8] + payload
    /// </summary>
    public static class InputBinaryProtocol
    {
        public const byte CurrentVersion = 2;
        public const int HeaderSize = 14;

        /// <summary>
        /// Parses one binary frame into strongly typed touch/sensor/key/pointer/gamepad payload.
        /// </summary>
        public static bool TryParse(byte[] data, out ParsedInputMessage message)
        {
            message = default;
            if (!InputBinaryCodecPrimitives.TryReadHeader(data, out var header, out var offset))
            {
                return false;
            }

            switch (header.Type)
            {
                case RemoteInputMessageType.TouchBatch:
                    return InputBinaryTouchCodec.TryParse(data, offset, header, out message);
                case RemoteInputMessageType.SensorFrame:
                    return InputBinarySensorCodec.TryParse(data, offset, header, out message);
                case RemoteInputMessageType.KeyEvent:
                    return InputBinaryKeyCodec.TryParse(data, offset, header, out message);
                case RemoteInputMessageType.PointerEvent:
                    return InputBinaryPointerCodec.TryParse(data, offset, header, out message);
                case RemoteInputMessageType.GamepadState:
                    return InputBinaryGamepadCodec.TryParse(data, offset, header, out message);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Encodes one touch batch frame.
        /// </summary>
        public static byte[] EncodeTouchBatch(RemoteTouchBatch batch)
        {
            return InputBinaryTouchCodec.Encode(batch);
        }

        /// <summary>
        /// Encodes one sensor frame (base + extended optional mobile sensor fields).
        /// </summary>
        public static byte[] EncodeSensorFrame(RemoteSensorFrame frame)
        {
            return InputBinarySensorCodec.Encode(frame);
        }

        /// <summary>
        /// Encodes one keyboard key frame.
        /// </summary>
        public static byte[] EncodeKeyFrame(RemoteKeyFrame frame)
        {
            return InputBinaryKeyCodec.Encode(frame);
        }

        /// <summary>
        /// Encodes one pointer frame (mouse/stylus/trackpad move/button/scroll).
        /// </summary>
        public static byte[] EncodePointerFrame(RemotePointerFrame frame)
        {
            return InputBinaryPointerCodec.Encode(frame);
        }

        /// <summary>
        /// Encodes one gamepad state frame.
        /// </summary>
        public static byte[] EncodeGamepadFrame(RemoteGamepadFrame frame)
        {
            return InputBinaryGamepadCodec.Encode(frame);
        }
    }
}
