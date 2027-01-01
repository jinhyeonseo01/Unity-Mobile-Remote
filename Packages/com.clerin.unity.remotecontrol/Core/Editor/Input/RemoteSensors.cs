using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Android;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using DeviceOrientation = UnityEngine.InputSystem.DeviceOrientation;
using Gyroscope = UnityEngine.InputSystem.Gyroscope;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The sensors of the phone as Input System devices, which behave like those of an Android build. A sensor the
    /// phone does not have gets no device.
    /// </summary>
    sealed class RemoteSensors : IDisposable
    {
        const int k_MaxWaitingSamples = 256;
        const float k_Frequency = 100;
        /// <summary>As often as Android looks at the orientation.</summary>
        const float k_OrientationFrequency = 5;

        // The Input System's own types for these commands are internal. Each has its value right after the header.
        static readonly FourCC s_GetFrequency = new FourCC('S', 'M', 'P', 'L');
        static readonly FourCC s_LocationStatus = new FourCC('L', 'S', 'T', 'A');
        static readonly FourCC s_LocationSwitchedOn = new FourCC('L', 'U', 'S', 'R');
        static readonly FourCC s_ConfigureLocation = new FourCC('L', 'C', 'F', 'G');

        sealed class Source
        {
            public RemoteSensor Sensor;
            public Sensor Device;
            public float Frequency;
            public bool IsOn => Device is { added: true, enabled: true };
        }

        readonly ConcurrentQueue<SensorSample> m_Samples = new ConcurrentQueue<SensorSample>();
        readonly List<Source> m_Sources = new List<Source>();
        readonly SensorRequest m_Request = new SensorRequest();
        readonly SensorChoices m_Choices;
        PhoneLocation m_Location;
        PhoneLocation m_QueuedLocation;

        /// <param name="sensors">Bit per <see cref="RemoteSensor"/> the phone has.</param>
        public RemoteSensors(uint sensors, SensorChoices choices)
        {
            Sensors = sensors;
            m_Choices = choices;
            var settings = InputSystem.settings;
            (m_Request.LocationAccuracy, m_Request.LocationDistance) = choices.Location ?? (settings.locationAccuracy, settings.locationDistanceThreshold);
            Add<Accelerometer>(RemoteSensor.Accelerometer);
            // What Android calls the gyroscope is already corrected, so both devices read it.
            Add<BiasCorrectedGyroscope>(RemoteSensor.Gyroscope);
            Add<Gyroscope>(RemoteSensor.Gyroscope);
            Add<GravitySensor>(RemoteSensor.Gravity);
            Add<LinearAccelerationSensor>(RemoteSensor.LinearAcceleration);
            Add<AttitudeSensor>(RemoteSensor.Attitude);
            Add<MagneticFieldSensor>(RemoteSensor.MagneticField);
            Add<LightSensor>(RemoteSensor.Light);
            Add<ProximitySensor>(RemoteSensor.Proximity);
            Add<PressureSensor>(RemoteSensor.Pressure);
            // The general HingeAngle has no memory for its value, so it cannot be added.
            Add<AndroidHingeAngle>(RemoteSensor.HingeAngle);
            Add<DeviceOrientationSensor>(RemoteSensor.DeviceOrientation, k_OrientationFrequency);
            Add<CompassSensor>(RemoteSensor.Compass);
            // Android asks the user for permission, so this one waits for the game.
            Add<LocationSensor>(RemoteSensor.Location, 0, false);
            unsafe { InputSystem.onDeviceCommand += OnCommand; }
        }

        void Add<T>(RemoteSensor sensor, float frequency = k_Frequency, bool enabled = true) where T : Sensor
        {
            if ((Sensors & 1u << (int)sensor) == 0)
                return;
            var device = RemoteInput.Add<T>();
            if (m_Choices.Devices.TryGetValue(typeof(T), out var choice))
                (enabled, frequency) = choice;
            if (!enabled)
                InputSystem.DisableDevice(device);
            m_Sources.Add(new Source { Sensor = sensor, Device = device, Frequency = frequency });
        }

        public uint Sensors { get; }

        /// <summary>
        /// Quarter turns of the phone's screen that Unity does not know about: outside the Device Simulator,
        /// Screen.orientation is always portrait. The Input System turns the values by that orientation.
        /// </summary>
        public int UnknownTurns { get; set; }

        /// <summary>What the phone last said about its location, or null.</summary>
        public PhoneLocation Location { set => m_Location = value; }

        /// <summary>The same object every time, with its content up to date.</summary>
        public SensorRequest Request
        {
            get
            {
                m_Request.Clear();
                foreach (var source in m_Sources)
                    if (source.IsOn)
                        m_Request.Add(source.Sensor, source.Frequency);
                return m_Request;
            }
        }

        /// <summary>Call from any thread.</summary>
        public void Enqueue(in SensorSample sample)
        {
            if (m_Samples.Count < k_MaxWaitingSamples)
                m_Samples.Enqueue(sample);
        }

        /// <summary>Hands everything that arrived to the Input System. <paramref name="eventTime"/> converts times of the phone.</summary>
        public void Update(Func<long, double> eventTime)
        {
            while (m_Samples.TryDequeue(out var sample))
                foreach (var source in m_Sources)
                    if (source.Sensor == sample.Sensor && source.IsOn)
                        Queue(source.Device, sample, eventTime(sample.PhoneTimeUs));
            var location = m_Location;
            if (location == m_QueuedLocation)
                return;
            m_QueuedLocation = location;
            foreach (var source in m_Sources)
                if (source.Device is LocationSensor device && source.IsOn && location is { Status: PhoneLocation.Running })
                    Queue(device, location);
        }

        void Queue(Sensor device, in SensorSample sample, double time)
        {
            var v = sample.Value;
            using (StateEvent.From(device, out var eventPtr))
            {
                switch (device)
                {
                    case Accelerometer d: d.acceleration.WriteValueIntoEvent(Turned(v), eventPtr); break;
                    case Gyroscope d: d.angularVelocity.WriteValueIntoEvent(Turned(v), eventPtr); break;
                    case BiasCorrectedGyroscope d: d.angularVelocity.WriteValueIntoEvent(Turned(v), eventPtr); break;
                    case GravitySensor d: d.gravity.WriteValueIntoEvent(Turned(v), eventPtr); break;
                    case LinearAccelerationSensor d: d.acceleration.WriteValueIntoEvent(Turned(v), eventPtr); break;
                    case AttitudeSensor d: d.attitude.WriteValueIntoEvent(Turned(new Quaternion(v.x, v.y, v.z, v.w)), eventPtr); break;
                    case MagneticFieldSensor d: d.magneticField.WriteValueIntoEvent((Vector3)v, eventPtr); break;
                    case LightSensor d: d.lightLevel.WriteValueIntoEvent(v.x, eventPtr); break;
                    case ProximitySensor d: d.distance.WriteValueIntoEvent(v.x, eventPtr); break;
                    case PressureSensor d: d.atmosphericPressure.WriteValueIntoEvent(v.x, eventPtr); break;
                    case HingeAngle d: d.angle.WriteValueIntoEvent(v.x, eventPtr); break;
                    case DeviceOrientationSensor d: d.orientation.WriteValueIntoEvent((DeviceOrientation)(int)v.x, eventPtr); break;
                    case CompassSensor d:
                        d.magneticHeading.WriteValueIntoEvent(v.x, eventPtr);
                        d.trueHeading.WriteValueIntoEvent(v.y, eventPtr);
                        d.headingAccuracy.WriteValueIntoEvent(v.z, eventPtr);
                        d.rawVector.WriteValueIntoEvent(sample.Field, eventPtr);
                        d.timestamp.WriteValueIntoEvent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, eventPtr);
                        break;
                }
                eventPtr.time = time;
                InputSystem.QueueEvent(eventPtr);
            }
        }

        static void Queue(LocationSensor device, PhoneLocation location)
        {
            using (StateEvent.From(device, out var eventPtr))
            {
                device.latitude.WriteValueIntoEvent(location.Latitude, eventPtr);
                device.longitude.WriteValueIntoEvent(location.Longitude, eventPtr);
                device.altitude.WriteValueIntoEvent(location.Altitude, eventPtr);
                device.horizontalAccuracy.WriteValueIntoEvent(location.HorizontalAccuracy, eventPtr);
                device.verticalAccuracy.WriteValueIntoEvent(location.VerticalAccuracy, eventPtr);
                device.timestamp.WriteValueIntoEvent(location.TimeMs / 1000.0, eventPtr);
                InputSystem.QueueEvent(eventPtr);
            }
        }

        // ---- the turned screen ----

        int Turns => InputSystem.settings.compensateForScreenOrientation ? UnknownTurns : 0;

        Vector3 Turned(Vector3 value) => Quaternion.Euler(0, 0, 90 * Turns) * value;

        Quaternion Turned(Quaternion attitude) => Turns == 0 ? attitude : attitude * Quaternion.Euler(0, 0, -90 * Turns);

        // ---- what the game asks a device ----

        unsafe long? OnCommand(InputDevice device, InputDeviceCommand* command)
        {
            Source source = null;
            foreach (var candidate in m_Sources)
                if (candidate.Device == device)
                    source = candidate;
            if (source == null)
                return null;
            var value = (float*)command->payloadPtr;
            var isLocation = source.Sensor == RemoteSensor.Location;
            if (command->type == s_GetFrequency && !isLocation)
                *value = source.Frequency;
            else if (command->type == SetSamplingFrequencyCommand.Type && !isLocation && *value > 0)
                source.Frequency = Mathf.Clamp(*value, 1, 1000);
            else if (command->type == s_LocationStatus && isLocation)
                *(int*)value = LocationStatus(source);
            else if (command->type == s_LocationSwitchedOn && isLocation)
                *(bool*)value = m_Location is { SwitchedOn: true };
            else if (command->type == s_ConfigureLocation && isLocation)
                (m_Request.LocationAccuracy, m_Request.LocationDistance) = (Mathf.Max(0, value[0]), Mathf.Max(0, value[1]));
            else
                return null;
            return InputDeviceCommand.GenericSuccess;
        }

        int LocationStatus(Source source) => !source.IsOn ? PhoneLocation.Stopped
            // The phone has not heard of it yet.
            : m_Location == null || m_Location.Status == PhoneLocation.Stopped ? PhoneLocation.Initializing
            : m_Location.Status;

        public void Dispose()
        {
            unsafe { InputSystem.onDeviceCommand -= OnCommand; }
            m_Choices.Location = (m_Request.LocationAccuracy, m_Request.LocationDistance);
            foreach (var source in m_Sources)
            {
                if (!source.Device.added)
                    continue;
                m_Choices.Devices[source.Device.GetType()] = (source.Device.enabled, source.Frequency);
                InputSystem.RemoveDevice(source.Device);
            }
        }
    }
}
