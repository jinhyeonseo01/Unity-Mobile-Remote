using UnityEngine.InputSystem;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed class SensorInputInjector
    {
        private UnityEngine.InputSystem.Accelerometer _accelerometer;
        private UnityEngine.InputSystem.Gyroscope _gyroscope;
        private AttitudeSensor _attitudeSensor;
        private GravitySensor _gravitySensor;
        private LinearAccelerationSensor _linearAccelerationSensor;
        private MagneticFieldSensor _magneticFieldSensor;
        private LightSensor _lightSensor;
        private PressureSensor _pressureSensor;
        private ProximitySensor _proximitySensor;
        private HumiditySensor _humiditySensor;
        private AmbientTemperatureSensor _ambientTemperatureSensor;
        private UnityEngine.InputSystem.StepCounter _stepCounterSensor;
        private HingeAngle _hingeAngleSensor;
        private bool _hingeAngleUnavailable;

        /// <summary>
        /// Injects one remote sensor frame into Unity Input System virtual devices.
        /// </summary>
        public void Inject(in RemoteSensorFrame frame)
        {
            EnsureDevices();

            if (frame.HasAccel && _accelerometer != null)
            {
                InputSystem.QueueDeltaStateEvent(_accelerometer.acceleration, frame.Accel);
            }

            if (frame.HasGyro && _gyroscope != null)
            {
                InputSystem.QueueDeltaStateEvent(_gyroscope.angularVelocity, frame.Gyro);
            }

            if (frame.HasAttitude && _attitudeSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_attitudeSensor.attitude, frame.Attitude);
            }

            if (frame.HasGravity && _gravitySensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_gravitySensor.gravity, frame.Gravity);
            }

            if (frame.HasLinearAccel && _linearAccelerationSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_linearAccelerationSensor.acceleration, frame.LinearAccel);
            }

            if (frame.HasMagneticField && _magneticFieldSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_magneticFieldSensor.magneticField, frame.MagneticField);
            }

            if (frame.HasLight && _lightSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_lightSensor.lightLevel, frame.Light);
            }

            if (frame.HasPressure && _pressureSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_pressureSensor.atmosphericPressure, frame.Pressure);
            }

            if (frame.HasProximity && _proximitySensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_proximitySensor.distance, frame.Proximity);
            }

            if (frame.HasHumidity && _humiditySensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_humiditySensor.relativeHumidity, frame.Humidity);
            }

            if (frame.HasAmbientTemperature && _ambientTemperatureSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_ambientTemperatureSensor.ambientTemperature, frame.AmbientTemperature);
            }

            if (frame.HasStepCount && _stepCounterSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_stepCounterSensor.stepCounter, frame.StepCount);
            }

            if (frame.HasHingeAngle && _hingeAngleSensor != null)
            {
                InputSystem.QueueDeltaStateEvent(_hingeAngleSensor.angle, frame.HingeAngle);
            }
        }

        private void EnsureDevices()
        {
            _accelerometer ??= InputSystem.GetDevice<UnityEngine.InputSystem.Accelerometer>() ?? InputSystem.AddDevice<UnityEngine.InputSystem.Accelerometer>("RemoteAccelerometer");
            _gyroscope ??= InputSystem.GetDevice<UnityEngine.InputSystem.Gyroscope>() ?? InputSystem.AddDevice<UnityEngine.InputSystem.Gyroscope>("RemoteGyroscope");
            _attitudeSensor ??= InputSystem.GetDevice<AttitudeSensor>() ?? InputSystem.AddDevice<AttitudeSensor>("RemoteAttitude");
            _gravitySensor ??= InputSystem.GetDevice<GravitySensor>() ?? InputSystem.AddDevice<GravitySensor>("RemoteGravity");
            _linearAccelerationSensor ??= InputSystem.GetDevice<LinearAccelerationSensor>() ?? InputSystem.AddDevice<LinearAccelerationSensor>("RemoteLinearAcceleration");
            _magneticFieldSensor ??= InputSystem.GetDevice<MagneticFieldSensor>() ?? InputSystem.AddDevice<MagneticFieldSensor>("RemoteMagneticField");
            _lightSensor ??= InputSystem.GetDevice<LightSensor>() ?? InputSystem.AddDevice<LightSensor>("RemoteLight");
            _pressureSensor ??= InputSystem.GetDevice<PressureSensor>() ?? InputSystem.AddDevice<PressureSensor>("RemotePressure");
            _proximitySensor ??= InputSystem.GetDevice<ProximitySensor>() ?? InputSystem.AddDevice<ProximitySensor>("RemoteProximity");
            _humiditySensor ??= InputSystem.GetDevice<HumiditySensor>() ?? InputSystem.AddDevice<HumiditySensor>("RemoteHumidity");
            _ambientTemperatureSensor ??= InputSystem.GetDevice<AmbientTemperatureSensor>() ?? InputSystem.AddDevice<AmbientTemperatureSensor>("RemoteAmbientTemperature");
            _stepCounterSensor ??= InputSystem.GetDevice<UnityEngine.InputSystem.StepCounter>() ?? InputSystem.AddDevice<UnityEngine.InputSystem.StepCounter>("RemoteStepCounter");
            EnsureHingeAngleDevice();

            // Explicitly enable devices so editor play mode treats them as active sources.
            if (_accelerometer != null && !_accelerometer.enabled)
            {
                InputSystem.EnableDevice(_accelerometer);
            }

            if (_gyroscope != null && !_gyroscope.enabled)
            {
                InputSystem.EnableDevice(_gyroscope);
            }

            if (_attitudeSensor != null && !_attitudeSensor.enabled)
            {
                InputSystem.EnableDevice(_attitudeSensor);
            }

            if (_gravitySensor != null && !_gravitySensor.enabled)
            {
                InputSystem.EnableDevice(_gravitySensor);
            }

            if (_linearAccelerationSensor != null && !_linearAccelerationSensor.enabled)
            {
                InputSystem.EnableDevice(_linearAccelerationSensor);
            }

            if (_magneticFieldSensor != null && !_magneticFieldSensor.enabled)
            {
                InputSystem.EnableDevice(_magneticFieldSensor);
            }

            if (_lightSensor != null && !_lightSensor.enabled)
            {
                InputSystem.EnableDevice(_lightSensor);
            }

            if (_pressureSensor != null && !_pressureSensor.enabled)
            {
                InputSystem.EnableDevice(_pressureSensor);
            }

            if (_proximitySensor != null && !_proximitySensor.enabled)
            {
                InputSystem.EnableDevice(_proximitySensor);
            }

            if (_humiditySensor != null && !_humiditySensor.enabled)
            {
                InputSystem.EnableDevice(_humiditySensor);
            }

            if (_ambientTemperatureSensor != null && !_ambientTemperatureSensor.enabled)
            {
                InputSystem.EnableDevice(_ambientTemperatureSensor);
            }

            if (_stepCounterSensor != null && !_stepCounterSensor.enabled)
            {
                InputSystem.EnableDevice(_stepCounterSensor);
            }

            if (_hingeAngleSensor != null && !_hingeAngleSensor.enabled)
            {
                InputSystem.EnableDevice(_hingeAngleSensor);
            }
        }

        /// <summary>
        /// Some InputSystem versions/platforms can fail to instantiate HingeAngle virtual device.
        /// Keep remote input alive by disabling only this optional sensor path when that happens.
        /// </summary>
        private void EnsureHingeAngleDevice()
        {
            if (_hingeAngleUnavailable || _hingeAngleSensor != null)
            {
                return;
            }

            try
            {
                _hingeAngleSensor = InputSystem.GetDevice<HingeAngle>() ?? InputSystem.AddDevice<HingeAngle>("RemoteHingeAngle");
            }
            catch (System.Exception ex)
            {
                _hingeAngleUnavailable = true;
                _hingeAngleSensor = null;
                Debug.LogWarning($"[RemoteControl] HingeAngle sensor injection disabled: {ex.Message}");
            }
        }
    }
}
