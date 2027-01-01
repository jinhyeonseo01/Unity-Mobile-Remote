using System;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// One connection of the app, and everything the phone said about itself on it. It is thrown away with the
    /// connection, so nothing about a phone that left can still reach the editor.
    /// </summary>
    sealed class PhoneSession : IDisposable
    {
        readonly Connection m_Control;
        readonly PlayInput m_Input;
        readonly WireWriter m_Message = new WireWriter();
        volatile DeviceInfo m_Device;
        volatile PhoneEnvironment m_Environment;
        volatile PhoneLocation m_Location;
        volatile Connection m_Video;
        volatile Connection m_Sound;
        long m_LastHeardUs = EditorClock.NowUs();

        bool m_Reported;
        GameState m_ReportedState;
        byte[] m_ReportedSensors = Array.Empty<byte>();

        public PhoneSession(Connection control, ulong clientId, PlayInput input)
        {
            m_Control = control;
            m_Input = input;
            ClientId = clientId;
        }

        /// <summary>The run of the app that the other sockets have to belong to as well.</summary>
        public ulong ClientId { get; }

        public ClockSync Clock { get; } = new ClockSync();

        /// <summary>The phone and its screen as it is held now; a new object for every change. Null until the phone sent it.</summary>
        public DeviceInfo Device => m_Device;

        /// <summary>What the phone last said about its settings, or null.</summary>
        public PhoneEnvironment Environment => m_Environment;

        /// <summary>What the phone last said about its location, or null.</summary>
        public PhoneLocation Location => m_Location;

        /// <summary>The newest video socket, or null.</summary>
        public Connection Video => m_Video;

        /// <summary>The newest sound socket, or null.</summary>
        public Connection Sound => m_Sound;

        public long LastHeardUs => Interlocked.Read(ref m_LastHeardUs);

        /// <summary>Also for times at which nobody could have listened.</summary>
        public void HeardAt(long nowUs) => Interlocked.Exchange(ref m_LastHeardUs, nowUs);

        /// <summary>Call from any thread.</summary>
        public bool Send(ArraySegment<byte> message) => m_Control.Send(message);

        /// <summary>Reads until the connection ends, which it does with an exception. Runs on the connection's thread.</summary>
        public void Run()
        {
            while (true)
            {
                var payload = new WireReader(m_Control.Read(out var type));
                var now = EditorClock.NowUs();
                HeardAt(now);
                switch (type)
                {
                    case MessageType.Pong:
                        Clock.Add(payload.I64(), payload.I64(), now);
                        break;
                    case MessageType.DeviceInfo:
                        m_Device = DeviceInfo.Read(payload);
                        break;
                    case MessageType.Environment:
                        m_Environment = PhoneEnvironment.Read(payload);
                        break;
                    case MessageType.Location:
                        m_Location = PhoneLocation.Read(payload);
                        break;
                    case MessageType.AppState:
                        AppSwitch.PhoneLeft = payload.U8() != 0;
                        break;
                    default:
                        m_Input.Receive(this, type, payload);
                        break;
                }
            }
        }

        /// <summary>Takes the place of an earlier video socket.</summary>
        public void AttachVideo(Connection video)
        {
            var old = m_Video;
            m_Video = video;
            Replaced(old, video);
        }

        /// <summary>Takes the place of an earlier sound socket.</summary>
        public void AttachSound(Connection sound)
        {
            var old = m_Sound;
            m_Sound = sound;
            Replaced(old, sound);
        }

        void Replaced(Connection old, Connection socket)
        {
            old?.Dispose();
            if (!m_Control.IsOpen)
                socket.Dispose();
        }

        /// <summary>Tells the phone what changed since the last call. Main thread only.</summary>
        public void Report(in GameState state, SensorRequest sensors)
        {
            if (!m_Reported || !state.Equals(m_ReportedState))
                Send(m_Message.State(state));
            var request = m_Message.SensorRequest(sensors);
            if (!request.AsSpan().SequenceEqual(m_ReportedSensors))
            {
                m_ReportedSensors = request.ToArray();
                Send(request);
            }
            m_Reported = true;
            m_ReportedState = state;
        }

        public void Dispose()
        {
            m_Control.Dispose();
            m_Video?.Dispose();
            m_Sound?.Dispose();
        }
    }
}
