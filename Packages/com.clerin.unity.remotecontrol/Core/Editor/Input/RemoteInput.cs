using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using DeviceOrientation = UnityEngine.InputSystem.DeviceOrientation;
using Gyroscope = UnityEngine.InputSystem.Gyroscope;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The phone's touchscreen, sensors and back button as Input System devices. They exist only while the game
    /// plays with a phone connected.
    /// </summary>
    sealed class RemoteInput : IDisposable
    {
        const string k_Usage = "Remote";
        const int k_SensorCount = (int)RemoteSensor.Proximity + 1;
        const int k_MaxWaitingSamples = 256;

        volatile ClockSync m_Clock;
        readonly TouchQueue m_Touches = new TouchQueue();
        readonly ConcurrentQueue<SensorSample> m_Sensors = new ConcurrentQueue<SensorSample>();
        readonly List<RemoteTouch> m_Frame = new List<RemoteTouch>();
        readonly Dictionary<byte, (int id, Vector2 start)> m_Active = new Dictionary<byte, (int, Vector2)>();
        readonly ConcurrentQueue<RemoteKey> m_Keys = new ConcurrentQueue<RemoteKey>();
        readonly InputDevice[] m_SensorDevices = new InputDevice[k_SensorCount];

        readonly InputSettings m_UserSettings;
        readonly InputSettings m_SessionSettings;
        readonly bool m_UserRunInBackground;
        readonly Touchscreen m_Touchscreen;
        readonly DeviceOrientationSensor m_Orientation;
        Keyboard m_Keyboard;
        bool m_KeyDown;
        int m_NextTouchId = 1;
        int m_LastFrame = -1;
        int m_LastTouchFrame = -1;
        Vector2 m_ScreenSize;
        double m_LastEventTime;

        public RemoteInput(ClockSync clock, bool sensors)
        {
            m_Clock = clock;
            HasSensors = sensors;
            m_ScreenSize = new Vector2(Screen.width, Screen.height);

            // While you hold the phone the Game view has no focus, and the Input System would send touches to
            // the editor UI instead. Change that on a temporary copy; the project's settings stay untouched.
            m_UserSettings = InputSystem.settings;
            m_SessionSettings = Copy(m_UserSettings);
            // Without a settings asset the Input System uses a temporary object and destroys it when replaced.
            if (m_UserSettings.hideFlags == HideFlags.HideAndDontSave)
                m_UserSettings = Copy(m_UserSettings);
            m_SessionSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            m_SessionSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = m_SessionSettings;
            m_UserRunInBackground = Application.runInBackground;
            Application.runInBackground = true;

            m_Touchscreen = Add<Touchscreen>();
            if (sensors)
            {
                m_SensorDevices[(int)RemoteSensor.Accelerometer] = Add<Accelerometer>();
                m_SensorDevices[(int)RemoteSensor.Gyroscope] = Add<Gyroscope>();
                m_SensorDevices[(int)RemoteSensor.Gravity] = Add<GravitySensor>();
                m_SensorDevices[(int)RemoteSensor.LinearAcceleration] = Add<LinearAccelerationSensor>();
                m_SensorDevices[(int)RemoteSensor.Attitude] = Add<AttitudeSensor>();
                m_SensorDevices[(int)RemoteSensor.MagneticField] = Add<MagneticFieldSensor>();
                m_SensorDevices[(int)RemoteSensor.Light] = Add<LightSensor>();
                m_SensorDevices[(int)RemoteSensor.Proximity] = Add<ProximitySensor>();
                m_Orientation = Add<DeviceOrientationSensor>();
            }

            InputSystem.onEvent += OnEvent;
            InputSystem.onBeforeUpdate += OnBeforeUpdate;
            Application.focusChanged += OnFocusChanged;
        }

        static InputSettings Copy(InputSettings source)
        {
            var copy = UnityEngine.Object.Instantiate(source);
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.name = source.name;
            return copy;
        }

        static T Add<T>() where T : InputDevice
        {
            var device = InputSystem.AddDevice<T>("Remote" + typeof(T).Name);
            InputSystem.AddDeviceUsage(device, k_Usage);
            return device;
        }

        public bool HasSensors { get; }

        /// <summary>Bit per <see cref="RemoteSensor"/> the game needs.</summary>
        public uint EnabledSensors
        {
            get
            {
                uint mask = 0;
                for (var i = 0; i < m_SensorDevices.Length; i++)
                    if (m_SensorDevices[i] is { added: true, enabled: true })
                        mask |= 1u << i;
                // The phone has no such sensor; the orientation is worked out from the acceleration.
                if (m_Orientation is { added: true, enabled: true })
                    mask |= 1u << (int)RemoteSensor.Accelerometer;
                return mask;
            }
        }

        /// <summary>Call from any thread when the connection ended (null) or a new one took its place.</summary>
        public void ConnectionChanged(ClockSync clock)
        {
            m_Clock = clock ?? m_Clock;
            m_Touches.CancelAll();
        }

        /// <summary>
        /// False while the game still has to be told that touches ended. Removing the touchscreen earlier would
        /// leave UI buttons pressed: UI reads the end of a touch during the frame, and never from a removed device.
        /// </summary>
        public bool CanClose => m_Touches.IsIdle && Time.frameCount > m_LastTouchFrame + 1;

        public void Enqueue(in RemoteTouch touch) => m_Touches.Enqueue(touch);

        public void Enqueue(RemoteKey key) => m_Keys.Enqueue(key);

        public void Enqueue(in SensorSample sample)
        {
            if ((int)sample.Sensor < m_SensorDevices.Length && m_Sensors.Count < k_MaxWaitingSamples)
                m_Sensors.Enqueue(sample);
        }

        /// <summary>Call when a frame was rendered; Screen is only reliable inside the player loop.</summary>
        public void FrameRendered() => m_ScreenSize = new Vector2(Screen.width, Screen.height);

        // Keeps the usual rule for the PC's own mouse and keyboard: they reach the game only with Game view focus.
        void OnEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (!Application.isFocused && device is Pointer or Keyboard && device != m_Touchscreen && device != m_Keyboard && !device.remote)
                eventPtr.handled = true;
        }

        // The release of a key held while focus moves away is ignored above, so let go of everything here.
        static void OnFocusChanged(bool focused)
        {
            if (focused)
                return;
            foreach (var device in InputSystem.devices)
                if (device is Mouse or Keyboard or Pen && !device.remote)
                    InputSystem.ResetDevice(device);
        }

        void OnBeforeUpdate()
        {
            if (!Application.isPlaying || InputState.currentUpdateType == InputUpdateType.Editor)
                return;
            // Fixed and dynamic updates of one frame count as one: a tap needs two different frames.
            if (m_LastFrame != Time.frameCount)
            {
                m_LastFrame = Time.frameCount;
                m_Touches.TakeFrame(m_Frame, EditorClock.NowUs());
                if (m_Frame.Count > 0)
                    m_LastTouchFrame = m_LastFrame;
                foreach (var touch in m_Frame)
                    Queue(touch);
                UpdateKeys();
            }
            while (m_Sensors.TryDequeue(out var sample))
                Queue(sample);
        }

        // Android's back button is the Escape key in Unity. Held for one frame, released in the next.
        void UpdateKeys()
        {
            if (m_KeyDown)
            {
                m_KeyDown = false;
                InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
            }
            else if (m_Keys.TryDequeue(out var key) && key == RemoteKey.Back)
            {
                // Added on first use: a new keyboard becomes Keyboard.current in place of the PC's.
                m_Keyboard ??= Add<Keyboard>();
                m_KeyDown = true;
                InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(Key.Escape));
            }
        }

        double EventTime(long phoneTimeUs)
        {
            // Keep the spacing the finger had, but never in the future or out of order.
            var now = InputState.currentTime;
            var clock = m_Clock;
            if (!clock.IsReady)
                return now;
            var age = (EditorClock.NowUs() - clock.PhoneToLocal(phoneTimeUs)) / 1e6;
            var time = now - Math.Clamp(age, 0, 0.25);
            return m_LastEventTime = Math.Min(now, Math.Max(time, m_LastEventTime));
        }

        void Queue(in RemoteTouch touch)
        {
            var position = new Vector2(Mathf.Clamp01(touch.Position.x) * m_ScreenSize.x, (1 - Mathf.Clamp01(touch.Position.y)) * m_ScreenSize.y);
            if (touch.Phase == RemoteTouchPhase.Began)
                m_Active[touch.PointerId] = (m_NextTouchId++, position);
            else if (!m_Active.ContainsKey(touch.PointerId))
                return;
            var (id, start) = m_Active[touch.PointerId];
            if (touch.Ends)
                m_Active.Remove(touch.PointerId);
            InputSystem.QueueStateEvent(m_Touchscreen, new TouchState
            {
                touchId = id,
                phase = touch.Phase switch
                {
                    RemoteTouchPhase.Began => TouchPhase.Began,
                    RemoteTouchPhase.Moved => TouchPhase.Moved,
                    RemoteTouchPhase.Ended => TouchPhase.Ended,
                    _ => TouchPhase.Canceled,
                },
                position = position,
                startPosition = start,
                pressure = touch.Ends ? 0 : touch.Pressure,
                radius = Vector2.one * (touch.Radius * m_ScreenSize.x),
            }, EventTime(touch.PhoneTimeUs));
        }

        void Queue(in SensorSample sample)
        {
            if (sample.Sensor == RemoteSensor.Accelerometer && m_Orientation is { added: true, enabled: true })
                QueueOrientation(sample);
            var device = m_SensorDevices[(int)sample.Sensor];
            if (device is not { added: true, enabled: true })
                return;
            var v = sample.Value;
            var time = EventTime(sample.PhoneTimeUs);
            switch (device)
            {
                case Accelerometer d: Queue(d, d.acceleration, (Vector3)v, time); break;
                case Gyroscope d: Queue(d, d.angularVelocity, (Vector3)v, time); break;
                case GravitySensor d: Queue(d, d.gravity, (Vector3)v, time); break;
                case LinearAccelerationSensor d: Queue(d, d.acceleration, (Vector3)v, time); break;
                case AttitudeSensor d: Queue(d, d.attitude, new Quaternion(v.x, v.y, v.z, v.w), time); break;
                case MagneticFieldSensor d: Queue(d, d.magneticField, (Vector3)v, time); break;
                case LightSensor d: Queue(d, d.lightLevel, v.x, time); break;
                case ProximitySensor d: Queue(d, d.distance, v.x, time); break;
            }
        }

        void QueueOrientation(in SensorSample sample)
        {
            var current = m_Orientation.orientation.ReadValue();
            var orientation = PhoneOrientation.From(sample.Value, current);
            if (orientation != current)
                Queue(m_Orientation, m_Orientation.orientation, orientation, EventTime(sample.PhoneTimeUs));
        }

        static void Queue<T>(InputDevice device, InputControl<T> control, T value, double time) where T : struct
        {
            using (StateEvent.From(device, out var eventPtr))
            {
                control.WriteValueIntoEvent(value, eventPtr);
                eventPtr.time = time;
                InputSystem.QueueEvent(eventPtr);
            }
        }

        public void Dispose()
        {
            Application.focusChanged -= OnFocusChanged;
            InputSystem.onBeforeUpdate -= OnBeforeUpdate;
            InputSystem.onEvent -= OnEvent;
            if (m_Touchscreen.added)
                InputSystem.RemoveDevice(m_Touchscreen);
            foreach (var device in m_SensorDevices)
                if (device is { added: true })
                    InputSystem.RemoveDevice(device);
            if (m_Orientation is { added: true })
                InputSystem.RemoveDevice(m_Orientation);
            if (m_Keyboard is { added: true })
                InputSystem.RemoveDevice(m_Keyboard);
            // This also destroys the session's copy. If the game replaced the settings meanwhile, leave them alone.
            if (InputSystem.settings == m_SessionSettings)
                InputSystem.settings = m_UserSettings;
            Application.runInBackground = m_UserRunInBackground;
        }
    }
}
