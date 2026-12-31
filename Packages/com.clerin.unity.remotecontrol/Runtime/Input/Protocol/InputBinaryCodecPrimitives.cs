using System;

namespace Clerin.UnityRemoteControl
{
    internal readonly struct InputBinaryMessageHeader
    {
        internal InputBinaryMessageHeader(RemoteInputMessageType type, uint sequence, ulong timestampMs)
        {
            Type = type;
            Sequence = sequence;
            TimestampMs = timestampMs;
        }

        internal RemoteInputMessageType Type { get; }
        internal uint Sequence { get; }
        internal ulong TimestampMs { get; }
    }

    internal static class InputBinaryCodecPrimitives
    {
        internal static bool TryReadHeader(byte[] data, out InputBinaryMessageHeader header, out int offset)
        {
            header = default;
            offset = 0;
            if (data == null || data.Length < InputBinaryProtocol.HeaderSize)
            {
                return false;
            }

            if (data[0] != InputBinaryProtocol.CurrentVersion)
            {
                return false;
            }

            header = new InputBinaryMessageHeader(
                (RemoteInputMessageType)data[1],
                ReadUInt32(data, 2),
                ReadUInt64(data, 6));
            offset = InputBinaryProtocol.HeaderSize;
            return true;
        }

        internal static void WriteHeader(byte[] data, RemoteInputMessageType type, uint sequence, ulong timestampMs)
        {
            data[0] = InputBinaryProtocol.CurrentVersion;
            data[1] = (byte)type;
            WriteUInt32(data, 2, sequence);
            WriteUInt64(data, 6, timestampMs);
        }

        internal static int ReadInt32(byte[] data, int offset)
        {
            return BitConverter.ToInt32(data, offset);
        }

        internal static uint ReadUInt32(byte[] data, int offset)
        {
            return BitConverter.ToUInt32(data, offset);
        }

        internal static ushort ReadUInt16(byte[] data, int offset)
        {
            return BitConverter.ToUInt16(data, offset);
        }

        internal static short ReadInt16(byte[] data, int offset)
        {
            return BitConverter.ToInt16(data, offset);
        }

        internal static ulong ReadUInt64(byte[] data, int offset)
        {
            return BitConverter.ToUInt64(data, offset);
        }

        internal static float ReadSingle(byte[] data, int offset)
        {
            return BitConverter.ToSingle(data, offset);
        }

        internal static void WriteInt32(byte[] data, int offset, int value)
        {
            var src = BitConverter.GetBytes(value);
            Buffer.BlockCopy(src, 0, data, offset, 4);
        }

        internal static void WriteInt16(byte[] data, int offset, short value)
        {
            var src = BitConverter.GetBytes(value);
            Buffer.BlockCopy(src, 0, data, offset, 2);
        }

        internal static void WriteUInt16(byte[] data, int offset, ushort value)
        {
            var src = BitConverter.GetBytes(value);
            Buffer.BlockCopy(src, 0, data, offset, 2);
        }

        internal static void WriteUInt32(byte[] data, int offset, uint value)
        {
            var src = BitConverter.GetBytes(value);
            Buffer.BlockCopy(src, 0, data, offset, 4);
        }

        internal static void WriteUInt64(byte[] data, int offset, ulong value)
        {
            var src = BitConverter.GetBytes(value);
            Buffer.BlockCopy(src, 0, data, offset, 8);
        }

        internal static void WriteSingle(byte[] data, int offset, float value)
        {
            var src = BitConverter.GetBytes(value);
            Buffer.BlockCopy(src, 0, data, offset, 4);
        }
    }
}
