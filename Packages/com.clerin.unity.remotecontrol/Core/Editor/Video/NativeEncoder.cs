using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Clerin.UnityRemote
{
    enum PacketResult { TooLarge = -2, Stopped = -1, None = 0, Ready = 1 }

    /// <summary>Hardware H.264 encoder in UnityRemoteEncoder.dll (source: Native/Encoder).</summary>
    sealed class NativeEncoder : IDisposable
    {
        const string k_Library = "UnityRemoteEncoder";

        [StructLayout(LayoutKind.Sequential)]
        public struct PacketInfo
        {
            public ulong FrameId;
            public long SubmitUs;
            public long EncodedUs;
            public int Size;
            public int KeyFrame;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct EncoderStats
        {
            public ulong Submitted, Encoded, Dropped;
        }

        [DllImport(k_Library)] static extern int RemoteEncoder_Create(int width, int height, int fps, int bitrate);
        [DllImport(k_Library)] static extern void RemoteEncoder_Destroy(int id);
        [DllImport(k_Library)] static extern IntPtr RemoteEncoder_GetRenderEvent();
        [DllImport(k_Library)] static extern int RemoteEncoder_GetEventId();
        [DllImport(k_Library)] static extern IntPtr RemoteEncoder_PrepareFrame(int id, IntPtr texture, ulong frameId);
        [DllImport(k_Library)] static extern int RemoteEncoder_WaitPacket(int id, int timeoutMs, byte[] buffer, int capacity, out PacketInfo info);
        [DllImport(k_Library)] static extern void RemoteEncoder_RequestKeyFrame(int id);
        [DllImport(k_Library)] static extern void RemoteEncoder_SetBitrate(int id, int bitrate);
        [DllImport(k_Library)] static extern void RemoteEncoder_GetStats(int id, out EncoderStats stats);
        [DllImport(k_Library)] static extern int RemoteEncoder_GetError(int id, byte[] buffer, int capacity);
        [DllImport(k_Library)] static extern int RemoteEncoder_GetName(int id, byte[] buffer, int capacity);

        readonly int m_Id;
        volatile bool m_Disposed;

        NativeEncoder(int id) => m_Id = id;

        public static IntPtr RenderEvent => RemoteEncoder_GetRenderEvent();
        public static int EventId => RemoteEncoder_GetEventId();

        /// <summary>Returns null and the reason when this machine cannot encode.</summary>
        public static NativeEncoder Create(int width, int height, int fps, int bitrate, out string error)
        {
            error = null;
            try
            {
                var id = RemoteEncoder_Create(width, height, fps, bitrate);
                if (id != 0)
                    return new NativeEncoder(id);
                error = Text(RemoteEncoder_GetError, 0);
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                error = "Video streaming needs a Windows editor";
            }
            return null;
        }

        public string Name => Text(RemoteEncoder_GetName, m_Id);
        public string Error => Text(RemoteEncoder_GetError, m_Id);

        public EncoderStats Stats
        {
            get
            {
                RemoteEncoder_GetStats(m_Id, out var stats);
                return stats;
            }
        }

        /// <summary>Whether it stopped because it is no longer needed, and not because something failed.</summary>
        public bool IsDisposed => m_Disposed;

        /// <summary>Data for exactly one render event.</summary>
        public IntPtr PrepareFrame(IntPtr texture, ulong frameId) => RemoteEncoder_PrepareFrame(m_Id, texture, frameId);

        /// <summary>Waits for the next compressed frame. For one that is too large, call again with a buffer of the size in <paramref name="info"/>.</summary>
        public PacketResult WaitPacket(int timeoutMs, byte[] buffer, out PacketInfo info) =>
            (PacketResult)RemoteEncoder_WaitPacket(m_Id, timeoutMs, buffer, buffer.Length, out info);

        public void RequestKeyFrame() => RemoteEncoder_RequestKeyFrame(m_Id);
        public void SetBitrate(int bitrate) => RemoteEncoder_SetBitrate(m_Id, bitrate);

        /// <summary>Also ends a WaitPacket on another thread.</summary>
        public void Dispose()
        {
            m_Disposed = true;
            RemoteEncoder_Destroy(m_Id);
        }

        static string Text(Func<int, byte[], int, int> read, int id)
        {
            var buffer = new byte[256];
            var length = Math.Min(read(id, buffer, buffer.Length), buffer.Length - 1);
            return Encoding.UTF8.GetString(buffer, 0, Math.Max(0, length));
        }
    }
}
