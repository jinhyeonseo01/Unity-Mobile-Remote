using System.Collections.Generic;
using UnityEditor;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Everything the phone does to the game. It outlives single connections: when one ends, its fingers are let go
    /// before anything of the next one arrives, and the devices disappear only after the game has seen that.
    /// </summary>
    sealed class PlayInput
    {
        readonly object m_Lock = new object();
        readonly PhoneKeyboard m_Keyboard = new PhoneKeyboard();
        readonly List<RemoteTouch> m_Touches = new List<RemoteTouch>();
        readonly SensorChoices m_Choices = new SensorChoices();
        /// <summary>The connection whose input counts.</summary>
        PhoneSession m_Session;
        /// <summary>Exists only in Play Mode; input that arrives without it is dropped.</summary>
        RemoteInput m_Devices;

        /// <summary>The sensors the game has enabled. Main thread only, like all below.</summary>
        public SensorRequest SensorRequest => m_Devices?.Sensors.Request ?? SensorRequest.None;

        /// <summary>Takes input from this connection only, or from none. Call from any thread.</summary>
        public void Follow(PhoneSession session)
        {
            lock (m_Lock)
            {
                m_Session = session;
                m_Devices?.ConnectionChanged(session?.Clock);
            }
        }

        /// <summary>Call on the connection's thread.</summary>
        public void Receive(PhoneSession session, MessageType type, WireReader payload)
        {
            lock (m_Lock)
            {
                // Nothing may follow the cancel that ended this connection's touches.
                if (session != m_Session)
                    return;
                switch (type)
                {
                    case MessageType.Touch:
                        RemoteTouch.Read(payload, m_Touches);
                        foreach (var touch in m_Touches)
                            m_Devices?.Enqueue(touch);
                        break;
                    case MessageType.Sensor:
                        m_Devices?.Sensors.Enqueue(SensorSample.Read(payload));
                        break;
                    case MessageType.Key:
                        m_Devices?.Enqueue((RemoteKey)payload.U8());
                        break;
                    case MessageType.Text:
                        m_Keyboard.Receive(TextInput.Read(payload));
                        break;
                }
            }
        }

        /// <summary>Call regularly while the game plays; null without a phone.</summary>
        public void Update(PhoneSession session)
        {
            if (session != null && !EditorApplication.isPaused)
                m_Keyboard.Update(session);
            // The phone says what sensors it has; that arrives right after it connected.
            var device = session?.Device;
            if (session != null && device == null)
                return;
            var sensors = device != null && RemoteSettings.Sensors ? device.Sensors : 0;
            // Other sensors need other devices.
            var useless = session == null || m_Devices != null && m_Devices.Sensors.Sensors != sensors;
            if (useless && m_Devices is { CanClose: true })
                CloseDevices();
            if (session == null)
                return;
            if (m_Devices == null)
                lock (m_Lock)
                    if (session == m_Session)
                        m_Devices = new RemoteInput(session.Clock, sensors, m_Choices);
            if (m_Devices == null)
                return;
            m_Devices.Sensors.Location = session.Location;
            m_Devices.Sensors.UnknownTurns = PlayModeWindow.GetViewType() == PlayModeWindow.PlayModeViewTypes.SimulatorView ? 0 : device.Rotation;
        }

        /// <summary>Call when a frame was rendered.</summary>
        public void FrameRendered() => m_Devices?.FrameRendered();

        /// <summary>The game ends. The session may be null.</summary>
        public void End(PhoneSession session)
        {
            m_Keyboard.Hide(session);
            CloseDevices();
            m_Choices.Clear();
        }

        void CloseDevices()
        {
            RemoteInput devices;
            // Forget the object before disposing it: an exception must not repeat on every editor update.
            lock (m_Lock)
            {
                devices = m_Devices;
                m_Devices = null;
            }
            devices?.Dispose();
        }
    }
}
