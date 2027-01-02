using System;
using System.IO;
using System.Text;

namespace Clerin.UnityRemote
{
    sealed class ProtocolException : IOException
    {
        public ProtocolException(string message) : base(message) { }
    }

    /// <summary>
    /// Every message is [u16 type][u32 payload length][payload], little endian.
    /// Unknown types are skipped and payloads may grow at the end, so old and new peers can talk.
    /// </summary>
    static class Wire
    {
        public const uint Magic = 0x54524D43; // "CMRT"
        public const ushort Protocol = 1;
        public const ushort MinProtocol = 1;
        public const int HeaderSize = 6;
        public const int MaxControlPayload = 64 * 1024;
        /// <summary>Longest text of an input field that can be edited on the phone, in bytes.</summary>
        public const int MaxText = 32 * 1024;

        /// <summary>
        /// Unix socket the app connects to on the phone; adb forwards it to the editor. A TCP port would work too,
        /// but delayed acknowledgements inside the phone then hold back some frames for 40 ms.
        /// </summary>
        public const string DeviceSocket = "localabstract:com.clerin.unity.remote";

        public const string AppId = "com.clerin.unity.remote";
    }

    enum MessageType : ushort
    {
        // The two handshake messages never change shape, whatever the protocol version.
        Hello = 1,
        HelloAck = 2,

        // Phone to editor, control socket.
        DeviceInfo = 10,
        Touch = 11,
        Sensor = 12,
        Key = 13,
        Pong = 14,
        Text = 15,
        AppState = 16,
        Environment = 17,
        Location = 18,

        // Phone to editor, video socket.
        VideoReceived = 20,
        VideoShown = 21,
        VideoNeedKeyFrame = 22,

        // Phone to editor, sound socket.
        SoundPlayed = 30,

        // Editor to phone, control socket.
        Ping = 40,
        State = 41,
        SensorRequest = 42,
        Keyboard = 43,

        // Editor to phone, video socket.
        VideoConfig = 50,
        VideoFrame = 51,

        // Editor to phone, sound socket.
        Sound = 60,
    }

    /// <summary>Growable little-endian writer that keeps room for the message header.</summary>
    sealed class WireWriter
    {
        byte[] m_Buffer;
        int m_Length;

        public WireWriter(int capacity = 256) => m_Buffer = new byte[capacity];

        public WireWriter Begin(MessageType type)
        {
            m_Length = 0;
            return U16((ushort)type).U32(0);
        }

        /// <summary>Writes the payload length. <paramref name="trailing"/> counts bytes the caller sends separately.</summary>
        public ArraySegment<byte> End(int trailing = 0)
        {
            var payload = (uint)(m_Length - Wire.HeaderSize + trailing);
            for (var i = 0; i < 4; i++)
                m_Buffer[2 + i] = (byte)(payload >> (8 * i));
            return new ArraySegment<byte>(m_Buffer, 0, m_Length);
        }

        void Reserve(int count)
        {
            if (m_Length + count > m_Buffer.Length)
                Array.Resize(ref m_Buffer, Math.Max(m_Buffer.Length * 2, m_Length + count));
        }

        public WireWriter U8(byte value)
        {
            Reserve(1);
            m_Buffer[m_Length++] = value;
            return this;
        }

        public WireWriter U16(ushort value) => U8((byte)value).U8((byte)(value >> 8));
        public WireWriter U32(uint value) => U16((ushort)value).U16((ushort)(value >> 16));
        public WireWriter I32(int value) => U32((uint)value);
        public WireWriter U64(ulong value) => U32((uint)value).U32((uint)(value >> 32));
        public WireWriter I64(long value) => U64((ulong)value);
        public WireWriter F32(float value) => I32(BitConverter.SingleToInt32Bits(value));

        public WireWriter Str(string value, int maxBytes = 1024)
        {
            var bytes = Encoding.UTF8.GetBytes(value ?? "");
            var count = Math.Min(bytes.Length, maxBytes);
            // Never cut a character in half.
            while (count < bytes.Length && (bytes[count] & 0xC0) == 0x80)
                count--;
            U16((ushort)count);
            Reserve(count);
            Array.Copy(bytes, 0, m_Buffer, m_Length, count);
            m_Length += count;
            return this;
        }
    }

    ref struct WireReader
    {
        ReadOnlySpan<byte> m_Data;

        public WireReader(ReadOnlySpan<byte> data) => m_Data = data;

        /// <summary>Check this before reading a field that an older peer does not send.</summary>
        public int Remaining => m_Data.Length;

        /// <summary>A copy of what is not read yet.</summary>
        public readonly byte[] Rest() => m_Data.ToArray();

        ReadOnlySpan<byte> Take(int count)
        {
            if (m_Data.Length < count)
                throw new ProtocolException("Message is shorter than expected");
            var taken = m_Data.Slice(0, count);
            m_Data = m_Data.Slice(count);
            return taken;
        }

        public byte U8() => Take(1)[0];

        public ushort U16()
        {
            var d = Take(2);
            return (ushort)(d[0] | d[1] << 8);
        }

        public uint U32()
        {
            var d = Take(4);
            return (uint)(d[0] | d[1] << 8 | d[2] << 16 | d[3] << 24);
        }

        public int I32() => (int)U32();

        public ulong U64()
        {
            ulong low = U32();
            return low | (ulong)U32() << 32;
        }

        public long I64() => (long)U64();
        public float F32() => BitConverter.Int32BitsToSingle(I32());
        public string Str() => Encoding.UTF8.GetString(Take(U16()));
    }
}
