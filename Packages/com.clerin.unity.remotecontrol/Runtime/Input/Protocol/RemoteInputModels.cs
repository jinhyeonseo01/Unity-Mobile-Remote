using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public enum RemoteInputMessageType : byte
    {
        TouchBatch = 1,
        SensorFrame = 2,
        KeyEvent = 3,
        PointerEvent = 4,
        GamepadState = 5,
    }

    public enum RemoteKeyAction : byte
    {
        Down = 0,
        Up = 1,
    }

    public enum RemotePointerAction : byte
    {
        Move = 0,
        ButtonDown = 1,
        ButtonUp = 2,
        Scroll = 3,
    }

    public enum RemotePointerSource : byte
    {
        Unknown = 0,
        Mouse = 1,
        Stylus = 2,
        Touchpad = 3,
    }

    [Flags]
    public enum RemoteTouchFlags : byte
    {
        None = 0,
        Indirect = 1 << 0,
        Stylus = 1 << 1,
        Eraser = 1 << 2,
    }

    [Flags]
    public enum RemotePointerButtons
    {
        None = 0,
        Primary = 1 << 0,
        Secondary = 1 << 1,
        Tertiary = 1 << 2,
        Back = 1 << 3,
        Forward = 1 << 4,
    }

    [Flags]
    public enum RemoteGamepadButtons
    {
        None = 0,
        South = 1 << 0,
        East = 1 << 1,
        West = 1 << 2,
        North = 1 << 3,
        LeftShoulder = 1 << 4,
        RightShoulder = 1 << 5,
        LeftStick = 1 << 6,
        RightStick = 1 << 7,
        Start = 1 << 8,
        Select = 1 << 9,
        DpadUp = 1 << 10,
        DpadDown = 1 << 11,
        DpadLeft = 1 << 12,
        DpadRight = 1 << 13,
    }

    public struct RemoteTouchPoint
    {
        public int TouchId;
        public UnityEngine.TouchPhase Phase;
        public RemoteTouchFlags Flags;
        public float XNorm;
        public float YNorm;
        public float Pressure;
        public float RadiusXNorm;
        public float RadiusYNorm;
    }

    public struct RemoteTouchBatch
    {
        public uint Sequence;
        // Monotonic companion touch-source event time in milliseconds.
        public ulong TimestampMs;
        public RemoteTouchPoint[] Touches;
    }

    public struct RemoteSensorFrame
    {
        public uint Sequence;
        public ulong TimestampMs;
        public bool HasAccel;
        public bool HasGyro;
        public bool HasAttitude;
        public bool HasGravity;
        public bool HasLinearAccel;
        public bool HasMagneticField;
        public bool HasLight;
        public bool HasPressure;
        public bool HasProximity;
        public bool HasHumidity;
        public bool HasAmbientTemperature;
        public bool HasStepCount;
        public bool HasHingeAngle;
        public Vector3 Accel;
        public Vector3 Gyro;
        public Quaternion Attitude;
        public Vector3 Gravity;
        public Vector3 LinearAccel;
        public Vector3 MagneticField;
        public float Light;
        public float Pressure;
        public float Proximity;
        public float Humidity;
        public float AmbientTemperature;
        public int StepCount;
        public float HingeAngle;
    }

    public struct RemoteKeyFrame
    {
        public uint Sequence;
        public ulong TimestampMs;
        public int AndroidKeyCode;
        public RemoteKeyAction Action;
        public int MetaState;
        public int RepeatCount;
        public int UnicodeChar;
        public bool IsGamepad;
    }

    public struct RemotePointerFrame
    {
        public uint Sequence;
        public ulong TimestampMs;
        public RemotePointerAction Action;
        public RemotePointerSource Source;
        public RemotePointerButtons Buttons;
        public float XNorm;
        public float YNorm;
        public float ScrollX;
        public float ScrollY;
    }

    public struct RemoteGamepadFrame
    {
        public uint Sequence;
        public ulong TimestampMs;
        public RemoteGamepadButtons Buttons;
        public float LeftStickX;
        public float LeftStickY;
        public float RightStickX;
        public float RightStickY;
        public float LeftTrigger;
        public float RightTrigger;
    }

    public struct ParsedInputMessage
    {
        public RemoteInputMessageType Type;
        public RemoteTouchBatch TouchBatch;
        public RemoteSensorFrame SensorFrame;
        public RemoteKeyFrame KeyFrame;
        public RemotePointerFrame PointerFrame;
        public RemoteGamepadFrame GamepadFrame;
    }
}
