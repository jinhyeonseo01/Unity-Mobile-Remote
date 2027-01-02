using System;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Sends the game's final image to one video connection. Capture runs on the main thread, sending on a thread
    /// of its own, and confirmations arrive on the connection's thread.
    /// </summary>
    sealed class VideoStream : IDisposable
    {
        /// <summary>Most compressed frames are smaller; the buffer grows for a larger one.</summary>
        const int k_PacketBuffer = 512 * 1024;

        readonly Connection m_Connection;
        readonly ClockSync m_Clock;
        readonly bool m_Wireless;
        readonly CommandBuffer m_Commands = new CommandBuffer { name = "Mobile Remote" };

        volatile VideoPipeline m_Pipeline;
        volatile string m_Error;
        Thread m_Sender;
        ulong m_FrameId;
        long m_NextCaptureUs;
        VideoSettings m_Settings;

        public VideoStream(Connection connection, ClockSync clock, VideoSettings settings, bool wireless)
        {
            m_Connection = connection;
            m_Clock = clock;
            m_Settings = settings;
            m_Wireless = wireless;
        }

        public LatencyStats Latency { get; } = new LatencyStats();
        /// <summary>Why there is no video, or null.</summary>
        public string Error => m_Error;
        public Vector2Int Size => m_Pipeline?.Size ?? default;
        public int Bitrate => m_Pipeline?.Flow.Bitrate ?? 0;
        /// <summary>Frames that were not captured because earlier ones were still on their way.</summary>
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
                if (m_Error == null)
                    return;
                // Other settings may work.
                Release();
                m_Error = null;
            }
        }

        /// <summary>Call right after the game rendered a frame.</summary>
        public void Capture() => Capture(null);

        /// <summary>Sends the picture of a single step while the game is paused: Unity runs no end-of-frame code for it.</summary>
        public void CaptureStep()
        {
            if (EditorInternals.Picture is { } picture)
                Capture(picture);
        }

        void Capture(RenderTexture picture)
        {
            if (!m_Connection.IsOpen || m_Error != null)
                return;
            var now = EditorClock.NowUs();
            var interval = 1_000_000 / m_Settings.Fps;
            // Accept a frame slightly early so a game running at exactly this rate is not halved.
            if (now < m_NextCaptureUs - interval / 4)
                return;
            var pipeline = picture != null ? Prepare(picture.width, picture.height) : Prepare(Screen.width, Screen.height);
            if (pipeline == null)
                return;
            if (!pipeline.Flow.CanCapture(now))
            {
                Skipped++;
                return;
            }
            m_NextCaptureUs = Math.Max(m_NextCaptureUs + interval, now);

            if (picture == null)
            {
                ScreenCapture.CaptureScreenshotIntoRenderTexture(pipeline.Screen);
                picture = pipeline.Screen;
            }
            m_FrameId++;
            Latency.Captured(m_FrameId, now);
            pipeline.Flow.Captured(m_FrameId, now);

            m_Commands.Clear();
            m_Commands.Blit(picture, pipeline.Frame);
            m_Commands.IssuePluginEventAndData(NativeEncoder.RenderEvent, NativeEncoder.EventId,
                pipeline.Encoder.PrepareFrame(pipeline.FramePointer, m_FrameId));
            Graphics.ExecuteCommandBuffer(m_Commands);
        }

        VideoPipeline Prepare(int width, int height)
        {
            if (m_Pipeline is { } current && current.Fits(width, height, m_Settings))
                return current;
            Release();
            var pipeline = VideoPipeline.Create(width, height, m_Settings, m_Wireless, out var error);
            if (pipeline == null)
            {
                m_Error = error;
                return null;
            }
            Latency.Clear();
            m_Connection.Send(new WireWriter().VideoConfig(pipeline.Size));
            m_Pipeline = pipeline;
            m_Sender = new Thread(() => Send(pipeline.Encoder))
            {
                IsBackground = true, Name = "Mobile Remote video", Priority = System.Threading.ThreadPriority.AboveNormal,
            };
            m_Sender.Start();
            return pipeline;
        }

        void Send(NativeEncoder encoder)
        {
            var head = new WireWriter();
            var data = new byte[k_PacketBuffer];
            while (true)
            {
                var result = encoder.WaitPacket(200, data, out var packet);
                if (result == PacketResult.Stopped)
                {
                    if (!encoder.IsDisposed)
                        m_Error = encoder.Error;
                    return;
                }
                if (result == PacketResult.TooLarge)
                    data = new byte[Math.Max(packet.Size, data.Length * 2)];
                if (result != PacketResult.Ready)
                    continue;
                var captured = Latency.Encoded(packet.FrameId, packet.EncodedUs);
                if (!m_Connection.Send(head.VideoFrame(packet.FrameId, captured, packet.KeyFrame != 0, packet.Size),
                        new ArraySegment<byte>(data, 0, packet.Size)))
                    return;
            }
        }

        /// <summary>Handles one message of the phone. Call on the connection's thread.</summary>
        public void Receive(MessageType type, WireReader payload)
        {
            switch (type)
            {
                case MessageType.VideoReceived:
                    OnReceived(payload.U64(), m_Clock.PhoneToLocal(payload.I64()));
                    break;
                case MessageType.VideoShown:
                    OnShown(payload.U64(), m_Clock.PhoneToLocal(payload.I64()), m_Clock.PhoneToLocal(payload.I64()));
                    break;
                case MessageType.VideoNeedKeyFrame:
                    m_Pipeline?.Encoder.RequestKeyFrame();
                    break;
            }
        }

        void OnReceived(ulong frameId, long receivedUs)
        {
            // Unknown frames belong to an earlier pipeline.
            if (Latency.Received(frameId, receivedUs) is not { } deliveryUs || m_Pipeline is not { } pipeline)
                return;
            if (pipeline.Flow.Confirmed(frameId, m_Clock.IsReady ? deliveryUs : 0))
                pipeline.Encoder.SetBitrate(pipeline.Flow.Bitrate);
        }

        void OnShown(ulong frameId, long decodedUs, long shownUs)
        {
            if (m_Clock.IsReady)
                Latency.Shown(frameId, decodedUs, shownUs);
        }

        void Release()
        {
            var pipeline = m_Pipeline;
            m_Pipeline = null;
            pipeline?.Dispose();
            m_Sender?.Join(1000);
            m_Sender = null;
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
