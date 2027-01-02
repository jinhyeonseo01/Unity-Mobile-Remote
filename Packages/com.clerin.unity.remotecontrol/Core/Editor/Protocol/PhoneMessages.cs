using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Clerin.UnityRemote
{
    enum SocketRole : byte
    {
        Control = 0,
        Video = 1,
        Sound = 2,
        /// <summary>Another editor that wants to know whether this one is there.</summary>
        Editor = 3,
        /// <summary>Another editor whose user wants the phone there.</summary>
        TakePhone = 4,
    }

    enum HelloResult : byte
    {
        Ok = 0,
        AppOutdated = 1,
        EditorOutdated = 2,
        /// <summary>Reserved: a socket that needs a control connection came without one. Today it is just closed.</summary>
        NoControlSession = 3,
    }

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
        /// <summary>The phone should open a sound socket.</summary>
        Sound = 4,
        /// <summary>The project turns the screen even if the user locked the rotation.</summary>
        IgnoreRotationLock = 8,
        /// <summary>The current adb tunnel uses Wi-Fi.</summary>
        Wireless = 16,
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
        Pressure = 8,
        HingeAngle = 9,
        // The app works these out itself.
        DeviceOrientation = 10,
        Compass = 11,
        /// <summary>Arrives as <see cref="PhoneLocation"/>.</summary>
        Location = 12,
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
                throw new ProtocolException("Not the Mobile Remote app");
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
        /// <summary>Reserved: the app sends an empty text today.</summary>
        public string Gpu;
        public string Decoder;
        /// <summary>Whether the decoder has a mode that returns every picture at once.</summary>
        public bool LowLatencyDecoder;
        /// <summary>Highest frame rate the decoder promises for the phone's own resolution, or 0 when it does not take that size.</summary>
        public float DecoderFps;
        /// <summary>Bit per <see cref="RemoteSensor"/> the phone has.</summary>
        public uint Sensors;
        /// <summary>0 for apps before 0.9.6, which say nothing about the processor.</summary>
        public int ProcessorCount;
        /// <summary>The highest frequency of any core.</summary>
        public int ProcessorMhz;
        /// <summary>The model and the manufacturer are empty before Android 12.</summary>
        public string ProcessorType = "", ProcessorModel = "", ProcessorManufacturer = "";
        /// <summary>Of the display, in pixels. -1 when unknown: before Android 12, and for apps before 0.9.6.</summary>
        public int CornerRadius = -1;
        /// <summary>
        /// Outlines of the cutouts, in the same pixels as <see cref="Cutouts"/>. Empty when unknown, like the corners. Many phones
        /// only have a rectangle here too.
        /// </summary>
        public Vector2[][] CutoutShapes = Array.Empty<Vector2[]>();
        /// <summary>All of this as the phone sent it. <see cref="PhoneProfiles"/> keeps it.</summary>
        public byte[] Message = Array.Empty<byte>();

        /// <summary>Apps before 0.9.3 do not say what the phone has.</summary>
        const uint k_OldSensors = 0xFF;

        public bool Has(RemoteSensor sensor) => (Sensors & 1u << (int)sensor) != 0;

        public static DeviceInfo Read(WireReader r)
        {
            var info = new DeviceInfo
            {
                Message = r.Rest(),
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
            info.Sensors = r.Remaining >= 4 ? r.U32() : k_OldSensors;
            if (r.Remaining > 0)
            {
                info.ProcessorCount = r.I32();
                info.ProcessorMhz = r.I32();
                info.ProcessorType = r.Str();
                info.ProcessorModel = r.Str();
                info.ProcessorManufacturer = r.Str();
                info.CornerRadius = r.I32();
                info.CutoutShapes = new Vector2[r.U8()][];
                for (var i = 0; i < info.CutoutShapes.Length; i++)
                {
                    var shape = info.CutoutShapes[i] = new Vector2[r.U8()];
                    for (var j = 0; j < shape.Length; j++)
                        shape[j] = new Vector2(r.F32(), r.F32());
                }
            }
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

        public readonly bool Ends => Phase is RemoteTouchPhase.Ended or RemoteTouchPhase.Canceled;

        /// <summary>Replaces the content of <paramref name="touches"/> with one message: all fingers that changed at one moment.</summary>
        public static void Read(WireReader r, List<RemoteTouch> touches)
        {
            touches.Clear();
            var time = r.I64();
            var count = r.U8();
            for (var i = 0; i < count; i++)
            {
                var touch = new RemoteTouch
                {
                    PhoneTimeUs = time,
                    PointerId = r.U8(),
                    Phase = (RemoteTouchPhase)r.U8(),
                    Position = new Vector2(r.F32(), r.F32()),
                    Pressure = r.F32(),
                    Radius = r.F32(),
                };
                if (touch.Phase is < RemoteTouchPhase.Began or > RemoteTouchPhase.Canceled)
                    throw new ProtocolException("Unknown touch phase");
                touches.Add(touch);
            }
        }
    }

    enum TextInputStatus : byte { Editing = 0, Done = 1, Canceled = 2 }

    /// <summary>What was typed on the phone's keyboard: the whole text, not a single key.</summary>
    struct TextInput
    {
        public uint Field;
        /// <summary>Counts edits on the phone; sent back so the phone can tell a correction from old news.</summary>
        public uint Revision;
        public TextInputStatus Status;
        public int Caret;
        public string Text;

        public static TextInput Read(WireReader r) => new TextInput
        {
            Field = r.U32(),
            Revision = r.U32(),
            Status = (TextInputStatus)r.U8(),
            Caret = r.I32(),
            Text = r.Str(),
        };
    }

    /// <summary>Sent about once a second while the phone plays sound.</summary>
    struct SoundPlayed
    {
        /// <summary>When a sample left Unity's mixer, on the editor's clock.</summary>
        public long MixedUs;
        /// <summary>When the same sample leaves the speaker, on the phone's clock.</summary>
        public long HeardUs;
        /// <summary>How often the phone ran out of sound on this connection.</summary>
        public uint Gaps;

        public static SoundPlayed Read(WireReader r) => new SoundPlayed { MixedUs = r.I64(), HeardUs = r.I64(), Gaps = r.U32() };
    }

    struct SensorSample
    {
        public RemoteSensor Sensor;
        public long PhoneTimeUs;
        public Vector4 Value;
        /// <summary>The magnetic field, for the compass only.</summary>
        public Vector3 Field;

        public static SensorSample Read(WireReader r)
        {
            var sample = new SensorSample
            {
                Sensor = (RemoteSensor)r.U8(),
                PhoneTimeUs = r.I64(),
                Value = new Vector4(r.F32(), r.F32(), r.F32(), r.F32()),
            };
            if (r.Remaining >= 12)
                sample.Field = new Vector3(r.F32(), r.F32(), r.F32());
            return sample;
        }
    }

    /// <summary>Where the phone is, and whether it can tell.</summary>
    sealed class PhoneLocation
    {
        // The numbers of LocationServiceStatus.
        public const int Stopped = 0, Initializing = 1, Running = 2;

        public int Status;
        /// <summary>Whether the phone's location services are on.</summary>
        public bool SwitchedOn;
        /// <summary>Since 1970.</summary>
        public long TimeMs;
        public float Latitude, Longitude, Altitude, HorizontalAccuracy, VerticalAccuracy;

        public static PhoneLocation Read(WireReader r) => new PhoneLocation
        {
            Status = r.U8(),
            SwitchedOn = r.U8() != 0,
            TimeMs = r.I64(),
            Latitude = r.F32(),
            Longitude = r.F32(),
            Altitude = r.F32(),
            HorizontalAccuracy = r.F32(),
            VerticalAccuracy = r.F32(),
        };
    }
}
