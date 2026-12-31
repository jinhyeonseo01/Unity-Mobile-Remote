using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Clerin.UnityRemote
{
    enum SocketRole : byte { Control = 0, Video = 1 }

    enum HelloResult : byte { Ok = 0, AppOutdated = 1, EditorOutdated = 2, NoControlSession = 3 }

    enum RemotePlayState : byte { Editing = 0, Playing = 1, Paused = 2 }

    [Flags]
    enum RemoteOrientations : byte { Portrait = 1, PortraitUpsideDown = 2, LandscapeLeft = 4, LandscapeRight = 8 }

    [Flags]
    enum RemoteStateFlags : byte
    {
        /// <summary>The game does not draw beside the camera cutout.</summary>
        InsideSafeArea = 1,
        /// <summary>Another tab covers the game in the editor, so Unity does not render it.</summary>
        ViewHidden = 2,
    }

    enum RemoteKey : byte { Back = 1 }

    /// <summary>Settings of the phone that a game can ask for and that may change while it runs.</summary>
    sealed class PhoneEnvironment
    {
        public string Locale;
        public NetworkReachability Network;
        public bool PowerSave;
        /// <summary>What the display runs at now; settings and power saving can hold it below its maximum.</summary>
        public float RefreshRate;

        public static PhoneEnvironment Read(WireReader r) => new PhoneEnvironment
        {
            Locale = r.Str(),
            Network = (NetworkReachability)Mathf.Clamp(r.U8(), 0, 2),
            PowerSave = r.U8() != 0,
            RefreshRate = r.F32(),
        };

        /// <summary>What Application.systemLanguage would return on the phone.</summary>
        public SystemLanguage Language
        {
            get
            {
                var parts = (Locale ?? "").Split('-');
                switch (parts[0])
                {
                    case "zh":
                        var traditional = parts.Contains("Hant") || !parts.Contains("Hans") && parts.Any(p => p is "TW" or "HK" or "MO");
                        return traditional ? SystemLanguage.ChineseTraditional : SystemLanguage.ChineseSimplified;
                    case "nb" or "nn" or "no":
                        return SystemLanguage.Norwegian;
                    case "in":
                        return SystemLanguage.Indonesian;
                    case "iw":
                        return SystemLanguage.Hebrew;
                    case "":
                        return SystemLanguage.Unknown;
                }
                try
                {
                    var name = CultureInfo.GetCultureInfo(parts[0]).EnglishName;
                    return Enum.TryParse<SystemLanguage>(name, out var language) ? language : SystemLanguage.Unknown;
                }
                catch (CultureNotFoundException)
                {
                    return SystemLanguage.Unknown;
                }
            }
        }
    }

    enum RemoteTouchPhase : byte { Began = 1, Moved = 2, Ended = 3, Canceled = 4 }

    enum RemoteSensor : byte
    {
        Accelerometer = 0,
        Gyroscope = 1,
        Gravity = 2,
        LinearAcceleration = 3,
        Attitude = 4,
        MagneticField = 5,
        Light = 6,
        Proximity = 7,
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
        /// <summary>How the phone is held: 0 portrait, 1 landscape left, 2 upside down, 3 landscape right.</summary>
        public int Rotation;
        /// <summary>Distances from each edge that camera cutouts cover, in pixels.</summary>
        public int InsetLeft, InsetTop, InsetRight, InsetBottom;
        public RectInt[] Cutouts;
        public string Manufacturer, Model, Os;
        public int MemoryMb;
        public string Gpu;
        public string Decoder;
        /// <summary>Whether the decoder has a mode that returns every picture at once.</summary>
        public bool LowLatencyDecoder;
        /// <summary>Highest frame rate the decoder promises for the phone's own resolution, or 0 when it does not take that size.</summary>
        public float DecoderFps;

        public static DeviceInfo Read(WireReader r)
        {
            var info = new DeviceInfo
            {
                Width = r.I32(),
                Height = r.I32(),
                Dpi = r.F32(),
                RefreshRate = r.F32(),
                Rotation = r.U8() & 3,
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
            info.Decoder = r.Str();
            info.LowLatencyDecoder = r.U8() != 0;
            info.DecoderFps = r.F32();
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
