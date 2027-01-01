using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Gyroscope = UnityEngine.InputSystem.Gyroscope;

namespace Clerin.UnityRemote.Tests
{
    sealed class RemoteSensorsTests
    {
        const uint k_All = (1u << SensorRequest.SensorCount) - 1;

        readonly SensorChoices m_Choices = new SensorChoices();
        RemoteSensors m_Sensors;

        [TearDown]
        public void TearDown()
        {
            m_Sensors?.Dispose();
            m_Sensors = null;
            m_Choices.Clear();
        }

        void Connect(uint sensors = k_All) => m_Sensors = new RemoteSensors(sensors, m_Choices);

        static uint Bit(RemoteSensor sensor) => 1u << (int)sensor;

        [Test]
        public void OnlySensorsOfThePhoneExist()
        {
            Connect(k_All & ~Bit(RemoteSensor.Gyroscope));
            Assert.IsNull(Gyroscope.current);
            Assert.IsNull(BiasCorrectedGyroscope.current);
            Assert.IsNotNull(Accelerometer.current);
            Assert.IsNotNull(CompassSensor.current);
        }

        [Test]
        public void OnlyTheLocationWaitsForTheGame()
        {
            Connect();
            Assert.AreEqual(k_All & ~Bit(RemoteSensor.Location), m_Sensors.Request.Sensors);
            Assert.AreEqual(UnityEngine.InputSystem.LocationServiceStatus.Stopped, LocationSensor.current.status);
            InputSystem.EnableDevice(LocationSensor.current);
            Assert.AreEqual(k_All, m_Sensors.Request.Sensors);
            Assert.AreEqual(UnityEngine.InputSystem.LocationServiceStatus.Initializing, LocationSensor.current.status);
            m_Sensors.Location = new PhoneLocation { Status = PhoneLocation.Running, SwitchedOn = true };
            Assert.AreEqual(UnityEngine.InputSystem.LocationServiceStatus.Running, LocationSensor.current.status);
            Assert.IsTrue(LocationSensor.current.isEnabledByUser);
            LocationSensor.current.Configure(50, 3);
            Assert.AreEqual((50f, 3f), (m_Sensors.Request.LocationAccuracy, m_Sensors.Request.LocationDistance));
        }

        [Test]
        public void SamplingFrequencyReachesThePhone()
        {
            Connect();
            Assert.AreEqual(100, Accelerometer.current.samplingFrequency);
            Accelerometer.current.samplingFrequency = 60;
            Assert.AreEqual(60, Accelerometer.current.samplingFrequency);
            Assert.AreEqual(60, m_Sensors.Request.Frequencies[(int)RemoteSensor.Accelerometer]);
            // Both read the same sensor of the phone: the faster one counts while it is on.
            Gyroscope.current.samplingFrequency = 200;
            Assert.AreEqual(200, m_Sensors.Request.Frequencies[(int)RemoteSensor.Gyroscope]);
            InputSystem.DisableDevice(Gyroscope.current);
            Assert.AreEqual(100, m_Sensors.Request.Frequencies[(int)RemoteSensor.Gyroscope]);
        }

        [Test]
        public void TheGamesChoicesOutliveAReconnect()
        {
            Connect();
            InputSystem.EnableDevice(LocationSensor.current);
            LocationSensor.current.Configure(50, 3);
            InputSystem.DisableDevice(LightSensor.current);
            Accelerometer.current.samplingFrequency = 60;
            m_Sensors.Dispose();
            Connect();
            Assert.AreEqual(k_All & ~Bit(RemoteSensor.Light), m_Sensors.Request.Sensors);
            Assert.AreEqual(60, Accelerometer.current.samplingFrequency);
            Assert.AreEqual(50, m_Sensors.Request.LocationAccuracy);
        }

        // The phone is upright for its user in each case, so gravity has to point down the screen.
        [TestCase(0, 0, -1)]
        [TestCase(1, -1, 0)]
        [TestCase(2, 0, 1)]
        [TestCase(3, 1, 0)]
        public void TiltFollowsTheScreenOutsideTheSimulator(int turns, float x, float y)
        {
            var screen = Screen.orientation;
            if (screen != ScreenOrientation.Portrait)
                Assert.Ignore("Needs the Game view");
            Connect();
            m_Sensors.UnknownTurns = turns;
            var value = Vector3.zero;
            Action<InputEventPtr, InputDevice> read = (e, device) =>
            {
                if (device is Accelerometer accelerometer && accelerometer.acceleration.ReadValueFromEvent(e, out var v))
                    value = v;
            };
            InputSystem.onEvent += read;
            try
            {
                m_Sensors.Enqueue(new SensorSample { Sensor = RemoteSensor.Accelerometer, Value = new Vector4(x, y, 0, 0) });
                m_Sensors.Update(_ => InputState.currentTime);
                InputSystem.Update();
            }
            finally
            {
                InputSystem.onEvent -= read;
            }
            Assert.That(Vector3.Distance(Vector3.down, value), Is.LessThan(0.001f), value.ToString());
        }
    }
}
