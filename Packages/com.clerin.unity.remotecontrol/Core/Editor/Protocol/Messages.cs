using UnityEngine;

namespace Clerin.UnityRemote
{
    enum SocketRole : byte { Control = 0, Video = 1 }

    enum HelloResult : byte { Ok = 0, AppOutdated = 1, EditorOutdated = 2, NoControlSession = 3 }

    enum RemotePlayState : byte { Editing = 0, Playing = 1, Paused = 2 }

    enum RemoteOrientation : byte { Any = 0, Portrait = 1, Landscape = 2 }

    enum RemoteTouchPhase : byte { Began = 1, Moved = 2, Ended = 3, Canceled = 4 }

    enum RemoteSensor : byte
    {
        Accelerometer = 0,
        Gyroscope = 1,
        Gravity = 2,
        LinearAcceleration = 3,
        Attitude = 4,
    }

    struct HelloMessage
    {
        public ushort Protocol;
        public ushort MinProtocol;
        public SocketRole Role;
        public ulong ClientId;
        public string AppVersion;

        public static HelloMessage Read(WireReader r)
        {
            if (r.U32() != Wire.Magic)
                throw new ProtocolException("Not a Unity Remote app");
            return new HelloMessage
            {
                Protocol = r.U16(),
                MinProtocol = r.U16(),
                Role = (SocketRole)r.U8(),
                ClientId = r.U64(),
                AppVersion = r.Str(),
            };
        }

        public readonly HelloResult Check(ushort protocol = Wire.Protocol, ushort minProtocol = Wire.MinProtocol)
        {
            if (Protocol >= minProtocol && protocol >= MinProtocol)
                return HelloResult.Ok;
            return Protocol < protocol ? HelloResult.AppOutdated : HelloResult.EditorOutdated;
        }
    }

    sealed class DeviceInfo
    {
        public int Width;
        public int Height;
        public float Dpi;
        public float RefreshRate;
        /// <summary>Clockwise quarter turns from the device's natural orientation.</summary>
        public int Rotation;
        /// <summary>Distances from each edge that camera cutouts cover, in pixels.</summary>
        public int InsetLeft, InsetTop, InsetRight, InsetBottom;
        public RectInt[] Cutouts;
        public string Manufacturer, Model, Os;
        public int MemoryMb;
        public string Gpu;

        public static DeviceInfo Read(WireReader r)
        {
            var info = new DeviceInfo
            {
                Width = r.I32(),
                Height = r.I32(),
                Dpi = r.F32(),
                RefreshRate = r.F32(),
                Rotation = r.U8(),
                InsetLeft = r.I32(),
                InsetTop = r.I32(),
                InsetRight = r.I32(),
                InsetBottom = r.I32(),
                Cutouts = new RectInt[r.U8()],
            };
            for (var i = 0; i < info.Cutouts.Length; i++)
            {
                int left = r.I32(), top = r.I32(), right = r.I32(), bottom = r.I32();
                info.Cutouts[i] = new RectInt(left, top, right - left, bottom - top);
            }
            info.Manufacturer = r.Str();
            info.Model = r.Str();
            info.Os = r.Str();
            info.MemoryMb = r.I32();
            info.Gpu = r.Str();
            if (info.Width is < 16 or > 16384 || info.Height is < 16 or > 16384)
                throw new ProtocolException("Invalid screen size");
            return info;
        }
    }

    struct RemoteTouch
    {
        public long PhoneTimeUs;
        public byte PointerId;
        public RemoteTouchPhase Phase;
        /// <summary>0..1 from the top left of the video.</summary>
        public Vector2 Position;
        public float Pressure;
        /// <summary>Touch radius as a fraction of the video width.</summary>
        public float Radius;
    }

    struct SensorSample
    {
        public RemoteSensor Sensor;
        public long PhoneTimeUs;
        public Vector4 Value;

        public static SensorSample Read(WireReader r) => new SensorSample
        {
            Sensor = (RemoteSensor)r.U8(),
            PhoneTimeUs = r.I64(),
            Value = new Vector4(r.F32(), r.F32(), r.F32(), r.F32()),
        };
    }
}
