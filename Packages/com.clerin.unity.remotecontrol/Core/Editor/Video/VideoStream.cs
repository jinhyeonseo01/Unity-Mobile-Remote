using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Sends the game's final image to one video connection. Capture runs on the main thread;
    /// sending and confirmations run on their own threads.
    /// </summary>
    sealed class VideoStream : IDisposable
    {
        const int k_MaxPacket = 8 * 1024 * 1024;

        struct FrameTimes
        {
            public long CapturedUs, EncodedUs, ReceivedUs;
        }

        readonly Connection m_Connection;
        readonly ClockSync m_Clock;
        readonly CommandBuffer m_Commands = new CommandBuffer { name = "Unity Remote" };
        readonly Dictionary<ulong, FrameTimes> m_Times = new Dictionary<ulong, FrameTimes>();
        readonly byte[] m_Packet = new byte[k_MaxPacket];

        NativeEncoder m_Encoder;
        Thread m_Sender;
        FlowControl m_Flow;
        RenderTexture m_Screen;
        RenderTexture m_Frame;
        IntPtr m_FramePointer;
        ulong m_FrameId;
        long m_NextCaptureUs;
        VideoSettings m_Settings;
        bool m_SettingsChanged;

        public VideoStream(Connection connection, ClockSync clock, VideoSettings settings)
        {
            m_Connection = connection;
            m_Clock = clock;
            m_Settings = settings;
        }

        public LatencyStats Latency { get; } = new LatencyStats();
        public string Error { get; private set; }
        public string EncoderName { get; private set; } = "";
        public Vector2Int Size { get; private set; }
        public int Bitrate => m_Flow?.Bitrate ?? 0;
        public int Skipped { get; private set; }
        public bool IsOpen => m_Connection.IsOpen;
        public bool Owns(Connection connection) => m_Connection == connection;

        /// <summary>May change while streaming; the next frame starts a new encoder.</summary>
        public VideoSettings Settings
        {
            get => m_Settings;
            set
            {
                if (value.Equals(m_Settings))
                    return;
                m_Settings = value;
                m_SettingsChanged = true;
                Error = null;
            }
        }

        /// <summary>Call right after the game rendered a frame.</summary>
        public void Capture() => Capture(null);

        /// <summary>Sends the picture of a single step while the game is paused.</summary>
        public void CaptureStep()
        {
            var view = PlayModeViewTexture.Current;
            if (view != null && view.IsCreated())
                Capture(view);
        }

        void Capture(RenderTexture view)
        {
            if (!m_Connection.IsOpen || Error != null)
                return;
            var now = ClockSync.NowUs();
            var interval = 1_000_000 / m_Settings.Fps;
            // Accept a frame slightly early so a game running at exactly this rate is not halved.
            if (now < m_NextCaptureUs - interval / 4)
                return;
            if (!(view != null ? Prepare(view.width, view.height) : Prepare(Screen.width, Screen.height)))
                return;
            if (!m_Flow.CanCapture(now))
            {
                Skipped++;
                return;
            }
            m_NextCaptureUs = Math.Max(m_NextCaptureUs + interval, now);

            if (view == null)
                ScreenCapture.CaptureScreenshotIntoRenderTexture(m_Screen);
            m_FrameId++;
            lock (m_Times)
                m_Times[m_FrameId] = new FrameTimes { CapturedUs = now };
            m_Flow.Captured(m_FrameId, now);

            m_Commands.Clear();
            m_Commands.Blit(view != null ? view : m_Screen, m_Frame);
            m_Commands.IssuePluginEventAndData(NativeEncoder.RenderEvent, NativeEncoder.EventId, m_Encoder.PrepareFrame(m_FramePointer, m_FrameId));
            Graphics.ExecuteCommandBuffer(m_Commands);
        }

        bool Prepare(int width, int height)
        {
            if (!m_SettingsChanged && m_Screen != null && m_Screen.width == width && m_Screen.height == height)
                return true;
            Release();
            m_SettingsChanged = false;
            var size = m_Settings.EncodeSize(width, height);
            var bitrate = m_Settings.MaxBitrate(size);
            m_Encoder = NativeEncoder.Create(size.x, size.y, m_Settings.Fps, bitrate, out var error);
            if (m_Encoder == null)
            {
                Error = error;
                return false;
            }
            EncoderName = m_Encoder.Name;
            Size = size;
            m_Screen = CreateTexture(width, height);
            m_Frame = CreateTexture(size.x, size.y);
            m_FramePointer = m_Frame.GetNativeTexturePtr();
            m_Flow = new FlowControl(bitrate, m_Settings.Fps);
            Latency.Clear();
            lock (m_Times)
                m_Times.Clear();

            m_Connection.Send(new WireWriter().Begin(MessageType.VideoConfig).I32(size.x).I32(size.y).U8(0).End());
            var encoder = m_Encoder;
            var flow = m_Flow;
            m_Sender = new Thread(() => Send(encoder, flow)) { IsBackground = true, Name = "Unity Remote video", Priority = System.Threading.ThreadPriority.AboveNormal };
            m_Sender.Start();
            return true;
        }

        static RenderTexture CreateTexture(int width, int height)
        {
            // The bytes must end up display-encoded. In a linear project Unity captures linear values,
            // and an sRGB target encodes them on write.
            var format = QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.B8G8R8A8_SRGB : GraphicsFormat.B8G8R8A8_UNorm;
            var texture = new RenderTexture(width, height, 0, format) { hideFlags = HideFlags.HideAndDontSave, name = "Unity Remote" };
            texture.Create();
            return texture;
        }

        void Send(NativeEncoder encoder, FlowControl flow)
        {
            var head = new WireWriter();
            while (true)
            {
                var result = encoder.WaitPacket(200, m_Packet, out var info);
                if (result == 0)
                    continue;
                if (result == -1)
                {
                    var error = encoder.Error;
                    if (error != "Session closed" && error != "")
                        Error = error;
                    return;
                }
                if (result == -2)
                    continue;
                long captured;
                lock (m_Times)
                {
                    m_Times.TryGetValue(info.FrameId, out var times);
                    captured = times.CapturedUs;
                    times.EncodedUs = info.EncodedUs;
                    m_Times[info.FrameId] = times;
                }
                head.Begin(MessageType.VideoFrame).U64(info.FrameId).I64(captured).U8((byte)info.KeyFrame);
                if (!m_Connection.Send(head.End(info.Size), new ArraySegment<byte>(m_Packet, 0, info.Size)))
                    return;
            }
        }

        /// <summary>Reads confirmations until the phone disconnects. Runs on the connection's thread.</summary>
        public void ReadLoop()
        {
            while (true)
            {
                var payload = new WireReader(m_Connection.Read(out var type));
                switch (type)
                {
                    case MessageType.VideoReceived:
                        OnReceived(payload.U64(), m_Clock.PhoneToLocal(payload.I64()));
                        break;
                    case MessageType.VideoShown:
                        OnShown(payload.U64(), m_Clock.PhoneToLocal(payload.I64()), m_Clock.PhoneToLocal(payload.I64()));
                        break;
                    case MessageType.VideoNeedKeyFrame:
                        m_Encoder?.RequestKeyFrame();
                        break;
                }
            }
        }

        void OnReceived(ulong frameId, long receivedUs)
        {
            FrameTimes times;
            lock (m_Times)
            {
                if (!m_Times.TryGetValue(frameId, out times))
                    return;
                times.ReceivedUs = receivedUs;
                m_Times[frameId] = times;
                // Frames the phone skipped are never reported as shown.
                if (frameId > 120)
                    m_Times.Remove(frameId - 120);
            }
            var flow = m_Flow;
            if (flow != null && flow.Confirmed(frameId, m_Clock.IsReady ? receivedUs - times.EncodedUs : 0))
                m_Encoder?.SetBitrate(flow.Bitrate);
        }

        void OnShown(ulong frameId, long decodedUs, long shownUs)
        {
            FrameTimes times;
            lock (m_Times)
                if (!m_Times.Remove(frameId, out times))
                    return;
            if (m_Clock.IsReady && times.ReceivedUs != 0)
                Latency.Add(times.CapturedUs, times.EncodedUs, times.ReceivedUs, decodedUs, shownUs);
        }

        void Release()
        {
            m_Encoder?.Dispose();
            m_Encoder = null;
            m_Sender?.Join(1000);
            m_Sender = null;
            foreach (var texture in new[] { m_Screen, m_Frame })
            {
                if (texture == null)
                    continue;
                texture.Release();
                UnityEngine.Object.DestroyImmediate(texture);
            }
            m_Screen = m_Frame = null;
        }

        /// <summary>Main thread only.</summary>
        public void Dispose()
        {
            m_Connection.Dispose();
            Release();
            m_Commands.Release();
        }
    }
}
