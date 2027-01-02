using System;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// One game that plays, and everything that is done for it on every frame: matching the phone, input, picture and
    /// sound. It is thrown away when the game ends, so nothing of it can reach the next one. Main thread only, except
    /// <see cref="Receive"/>.
    /// </summary>
    sealed class PlaySession
    {
        readonly PlayInput m_Input;
        readonly FrameEnd m_FrameEnd;
        // Only with a phone. Changed by the main thread, read by the connections' threads.
        volatile VideoStream m_Video;
        volatile SoundStream m_Sound;

        public PlaySession(PlayInput input)
        {
            m_Input = input;
            AppSwitch.Reset();
            m_FrameEnd = new FrameEnd(OnFrameRendered);
        }

        public GameFrames Frames { get; } = new GameFrames();

        /// <summary>Null unless the game plays on a phone.</summary>
        public VideoStream Video => m_Video;

        /// <summary>Null unless the phone plays the game's sound.</summary>
        public SoundStream Sound => m_Sound;

        /// <summary>Call on every editor update.</summary>
        /// <param name="session">The connected phone, or null.</param>
        /// <param name="wireless">Whether it is reached over Wi-Fi.</param>
        public void Update(PhoneSession session, bool wireless)
        {
            // First, because leaving the app pauses the game.
            var step = Frames.TakeStep();
            AppSwitch.Update(session != null);
            m_Input.Update(session);
            UpdateVideo(session, wireless);
            UpdateSound(session);
            PhoneView.Update(session?.Device, session?.Environment);
            if (step)
                m_Video?.CaptureStep();
        }

        void UpdateVideo(PhoneSession session, bool wireless)
        {
            if (m_Video is { IsOpen: false })
                CloseVideo();
            // The phone's display limits the frame rate, so wait for its description.
            if (session?.Device is not { } device)
                return;
            var settings = RemoteSettings.VideoFor(device);
            if (session.Video is { IsOpen: true } connection && !(m_Video?.Owns(connection) ?? false))
            {
                CloseVideo();
                m_Video = new VideoStream(connection, session.Clock, settings, wireless);
            }
            if (m_Video is { } video)
                video.Settings = settings;
        }

        void UpdateSound(PhoneSession session)
        {
            var wanted = RemoteSettings.Sound;
            if (m_Sound is { } old && (!old.IsOpen || wanted == RemoteSound.Computer))
                CloseSound();
            if (wanted == RemoteSound.Computer || session == null)
                return;
            // The phone opens this socket when it reads that there is sound.
            if (session.Sound is { IsOpen: true } connection && !(m_Sound?.Owns(connection) ?? false))
            {
                CloseSound();
                m_Sound = new SoundStream(connection, session.Clock);
            }
            m_Sound?.Update(wanted == RemoteSound.Phone);
        }

        void OnFrameRendered()
        {
            Frames.Rendered();
            m_Input.FrameRendered();
            PhoneView.FrameRendered();
            m_Video?.Capture();
        }

        /// <summary>
        /// Handles a message from the phone's video or sound socket. Messages are dropped until the main thread has
        /// made a stream for the socket. Call on the connection's thread.
        /// </summary>
        public void Receive(Connection connection, MessageType type, WireReader payload)
        {
            if (m_Video is { } video && video.Owns(connection))
                video.Receive(type, payload);
            else if (m_Sound is { } sound && sound.Owns(connection))
                sound.Receive(type, payload);
        }

        /// <param name="session">The connected phone, or null.</param>
        public void End(PhoneSession session)
        {
            m_FrameEnd.Dispose();
            try
            {
                AppSwitch.Reset();
                m_Input.End(session);
            }
            finally
            {
                CloseVideo();
                CloseSound();
            }
        }

        void CloseVideo()
        {
            // Forget the object before disposing it: an exception must not repeat on every editor update.
            var video = m_Video;
            m_Video = null;
            video?.Dispose();
        }

        void CloseSound()
        {
            var sound = m_Sound;
            m_Sound = null;
            sound?.Dispose();
        }
    }
}
