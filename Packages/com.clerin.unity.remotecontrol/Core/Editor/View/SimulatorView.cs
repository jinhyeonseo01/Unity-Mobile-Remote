using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Gives the Device Simulator the phones of <see cref="PhoneProfiles"/>. Adding, choosing and turning a device is internal to Unity,
    /// so everything that depends on those internals is in this file. Each method throws if a later version changed
    /// them; <see cref="PhoneView"/> then uses the Game view.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class SimulatorView
    {
        const BindingFlags k_Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Same shape as the serialized UnityEditor.DeviceSimulation.DeviceInfoAsset.
        [Serializable]
        class AssetData
        {
            public DeviceData deviceInfo;
            public string[] m_AvailableSystemInfoFields;
        }

        [Serializable]
        class DeviceData
        {
            public string friendlyName;
            public int version = 1;
            public ScreenData[] screens;
            public SystemData systemInfo;
        }

        [Serializable]
        class ScreenData
        {
            public int width, height, navigationBarHeight;
            public float dpi;
            public OrientationData[] orientations;
            public PresentationData presentation = new PresentationData();
        }

        [Serializable]
        class OrientationData
        {
            public int orientation;
            public Rect safeArea;
            public Rect[] cutouts;
        }

        [Serializable]
        class PresentationData
        {
            public string overlayPath = "";
            public Vector4 borderSize = new Vector4(k_Border, k_Border, k_Border, k_Border);
        }

        [Serializable]
        class SystemData
        {
            public string deviceModel, operatingSystem;
            public string processorType, processorModel, processorManufacturer;
            public int deviceType, operatingSystemFamily, systemMemorySize, processorCount, processorFrequency;
            public bool supportsAccelerometer, supportsGyroscope, supportsLocationService, supportsVibration = true, supportsAudio = true;
        }

        /// <summary>Width of the phone's edge around the screen, in the phone's pixels.</summary>
        const int k_Border = 24;

        // Everything else, such as what the GPU supports, stays that of the PC because the PC renders.
        static readonly string[] s_Fields =
        {
            "deviceModel", "deviceType", "operatingSystem", "operatingSystemFamily", "systemMemorySize",
            "supportsAccelerometer", "supportsGyroscope", "supportsLocationService", "supportsVibration", "supportsAudio",
        };
        static readonly string[] s_ProcessorFields =
        {
            "processorCount", "processorFrequency", "processorType", "processorModel", "processorManufacturer",
        };

        /// <summary>A phone as one of the Simulator's devices. Kept in memory only, so nothing is added to the project.</summary>
        sealed class Phone
        {
            readonly DeviceInfo m_Info;
            Texture2D m_Frame;

            public readonly string Name;
            public readonly ScriptableObject Asset;

            public Phone(string name, DeviceInfo info)
            {
                (Name, m_Info) = (name, info);
                Asset = CreateAsset(name, info);
            }

            /// <summary>Drawn when it is first needed.</summary>
            public Texture2D Frame => m_Frame != null ? m_Frame : m_Frame = PhoneFrame.Create(ScreenGeometry.PortraitSize(m_Info), k_Border,
                Mathf.Max(0, m_Info.CornerRadius), ScreenGeometry.All(m_Info)[0].Cutouts, ScreenGeometry.PortraitShapes(m_Info));

            public bool Is(string name, DeviceInfo info) => Name == name && m_Info.Message.AsSpan().SequenceEqual(info.Message);

            public void Destroy()
            {
                UnityEngine.Object.DestroyImmediate(Asset);
                UnityEngine.Object.DestroyImmediate(m_Frame);
            }
        }

        static IReadOnlyList<DeviceInfo> s_Shown;
        static Phone[] s_Phones = Array.Empty<Phone>();
        /// <summary>The phone that each Simulator showed when last looked at, or null for one of Unity's devices.</summary>
        static readonly Dictionary<EditorWindow, string> s_Selected = new Dictionary<EditorWindow, string>();
        static FieldInfo s_Windows;

        static Type Find(string name) =>
            Type.GetType("UnityEditor.DeviceSimulation." + name + ", UnityEditor.DeviceSimulatorModule", true);

        /// <summary>The open Simulators.</summary>
        static IEnumerable<EditorWindow> Windows
        {
            get
            {
                const string name = "s_SimulatorInstances";
                s_Windows ??= Find("SimulatorWindow").GetField(name, BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException("SimulatorWindow", name);
                return (IEnumerable<EditorWindow>)s_Windows.GetValue(null);
            }
        }

        static EditorWindow Window => Windows.FirstOrDefault();

        public static bool IsOpen => Window != null;

        static object Main => Window is { } window ? Get(window, "main") : null;

        static PropertyInfo Property(object target, string name) =>
            target.GetType().GetProperty(name, k_Flags) ?? throw new MissingMemberException(target.GetType().Name, name);

        static FieldInfo Field(object target, string name) =>
            target.GetType().GetField(name, k_Flags) ?? throw new MissingFieldException(target.GetType().Name, name);

        static object Get(object target, string name) => Property(target, name).GetValue(target);
        static void Set(object target, string name, object value) => Property(target, name).SetValue(target, value);

        /// <summary>
        /// Lists these phones after Unity's own devices and leaves the selected device selected. Call regularly: Unity
        /// makes its list anew when assets change, scripts reload or a Simulator opens, and knows nothing of phones then.
        /// </summary>
        /// <param name="phones">A new list whenever something changed.</param>
        public static void SetPhones(IReadOnlyList<DeviceInfo> phones)
        {
            var old = Array.Empty<Phone>();
            if (phones != s_Shown)
            {
                var all = phones.Select(info =>
                {
                    var name = PhoneProfiles.NameOf(info);
                    return s_Phones.FirstOrDefault(p => p.Is(name, info)) ?? new Phone(name, info);
                }).ToArray();
                old = s_Phones.Except(all).ToArray();
                s_Phones = all;
                s_Shown = phones;
            }
            if (s_Phones.Length == 0 && old.Length == 0)
                return;
            foreach (var window in Windows)
                Keep(window, old);
            foreach (var phone in old)
                phone.Destroy();
        }

        static void Keep(EditorWindow window, Phone[] old)
        {
            if (Get(window, "main") is not { } main)
                return;
            var devices = (object[])Get(main, "devices");
            if (s_Phones.Any(p => !Has(devices, p)) || old.Any(p => Has(devices, p)))
                List(window, main, old);
            var selected = PhoneOf(Get(main, "currentDevice"));
            s_Selected[window] = selected?.Name;
            if (selected != null)
                ShowFrame(main, selected);
        }

        static bool Has(object[] devices, Phone phone) => devices.Any(d => ReferenceEquals(d, phone.Asset));

        static Phone PhoneOf(object device) => s_Phones.FirstOrDefault(p => ReferenceEquals(p.Asset, device));

        static void List(EditorWindow window, object main, Phone[] old)
        {
            var field = Field(main, "m_Devices");
            var selected = (ScriptableObject)Get(main, "currentDevice");
            // Without its phone in the list, a Simulator falls back to the first device. A new one still has the name it was saved with.
            if (!s_Selected.TryGetValue(window, out var name))
                name = Field(window, "m_SimulatorState").GetValue(window) is { } state ? (string)Field(state, "friendlyName").GetValue(state) : null;
            var target = s_Phones.FirstOrDefault(p => p.Name == name)?.Asset;
            if (target == null)
                target = selected;
            var ours = s_Phones.Concat(old).ToArray();
            var all = ((object[])field.GetValue(main)).Cast<ScriptableObject>().Where(d => d != null && !ours.Any(p => ReferenceEquals(p.Asset, d)))
                .Concat(s_Phones.Select(p => p.Asset)).ToArray();
            var devices = Array.CreateInstance(Find("DeviceInfoAsset"), all.Length);
            Array.Copy(all, devices, all.Length);
            var index = Mathf.Max(0, Array.IndexOf(all, target));
            field.SetValue(main, devices);
            if (ReferenceEquals(all[index], selected))
                Field(main, "m_DeviceIndex").SetValue(main, index);
            else
                Select(window, main, index);
        }

        static void Select(EditorWindow window, object main, int index)
        {
            Set(main, "deviceIndex", index);
            // That switches the simulation on, also behind a Game view that is in use.
            if (Field(window, "m_State").GetValue(window).ToString() == "Disabled")
                main.GetType().GetMethod("Disable", k_Flags).Invoke(main, null);
        }

        /// <summary>The name of the selected device. Unity also tells devices apart by it.</summary>
        public static string Selected => ((ScriptableObject)Get(Main, "currentDevice")).name;

        /// <summary>Selects a device by name, or the first one if it is gone.</summary>
        public static void Select(string name)
        {
            if (Selected == name)
                return;
            var main = Main;
            var devices = ((object[])Get(main, "devices")).Cast<ScriptableObject>().ToArray();
            Select(Window, main, Mathf.Max(0, Array.FindLastIndex(devices, d => d != null && d.name == name)));
            Keep(Window, Array.Empty<Phone>());
        }

        /// <summary>
        /// Unity only loads such a picture from the project's assets, so it is handed over directly. It is not worth
        /// losing the Simulator: if a later version changed this, its plain edge stays.
        /// </summary>
        static void ShowFrame(object main, Phone phone)
        {
            var view = Get(main, "userInterface") is { } ui ? ui.GetType().GetProperty("DeviceView", k_Flags)?.GetValue(ui) : null;
            var overlay = view?.GetType().GetProperty("OverlayTexture", k_Flags);
            var frame = RemoteSettings.CameraAndCorners ? phone.Frame : null;
            if (overlay != null && overlay.GetValue(view) as Texture != frame)
                overlay.SetValue(view, frame);
        }

        /// <summary>Call before the scripts go away; what is only in memory would stay there.</summary>
        public static void Dispose()
        {
            foreach (var phone in s_Phones)
                phone.Destroy();
            s_Phones = Array.Empty<Phone>();
            s_Shown = null;
        }

        /// <summary>How far the simulated device is turned.</summary>
        public static int Degrees
        {
            get => (int)Get(Get(Main, "userInterface"), "Rotation");
            set
            {
                if (Degrees != value)
                    Set(Get(Main, "userInterface"), "Rotation", value);
            }
        }

        /// <summary>Whether the game lets the screen turn, or has chosen one orientation.</summary>
        public static bool AutoRotation => Main is { } main && (bool)Get(Get(main, "ScreenSimulation"), "AutoRotation");

        /// <summary>
        /// Sets the language and network the game sees and returns the previous values. The Simulator's own controls
        /// do it, so they show what is in effect.
        /// </summary>
        public static (SystemLanguage language, NetworkReachability network) SetApplication(SystemLanguage language, NetworkReachability network)
        {
            var application = Field(Main, "m_ApplicationSimulation").GetValue(Main);
            var before = ((SystemLanguage)Get(application, "simulatedSystemLanguage"), (NetworkReachability)Get(application, "simulatedInternetReachability"));
            Set(application, "simulatedSystemLanguage", language);
            Set(application, "simulatedInternetReachability", network);
            Window.rootVisualElement.Query<EnumField>().ForEach(field =>
            {
                if (field.value is SystemLanguage)
                    field.value = language;
                else if (field.value is NetworkReachability)
                    field.value = network;
            });
            return before;
        }

        static string Known(string value) => value == "" ? SystemInfo.unsupportedIdentifier : value;

        internal static ScriptableObject CreateAsset(string name, DeviceInfo info)
        {
            var size = ScreenGeometry.PortraitSize(info);
            var data = new AssetData
            {
                deviceInfo = new DeviceData
                {
                    friendlyName = name,
                    screens = new[]
                    {
                        new ScreenData
                        {
                            width = size.x,
                            height = size.y,
                            dpi = info.Dpi,
                            orientations = ScreenGeometry.All(info).Select(g => new OrientationData
                            {
                                orientation = (int)g.Orientation,
                                safeArea = g.SafeArea,
                                cutouts = g.Cutouts,
                            }).ToArray(),
                        },
                    },
                    systemInfo = new SystemData
                    {
                        deviceModel = info.Manufacturer + " " + info.Model,
                        operatingSystem = info.Os,
                        deviceType = (int)DeviceType.Handheld,
                        operatingSystemFamily = (int)OperatingSystemFamily.Other,
                        systemMemorySize = info.MemoryMb,
                        supportsAccelerometer = info.Has(RemoteSensor.Accelerometer),
                        supportsGyroscope = info.Has(RemoteSensor.Gyroscope),
                        supportsLocationService = info.Has(RemoteSensor.Location),
                        processorCount = info.ProcessorCount,
                        processorFrequency = info.ProcessorMhz,
                        processorType = info.ProcessorType,
                        processorModel = Known(info.ProcessorModel),
                        processorManufacturer = Known(info.ProcessorManufacturer),
                    },
                },
                m_AvailableSystemInfoFields = info.ProcessorCount > 0 ? s_Fields.Concat(s_ProcessorFields).ToArray() : s_Fields,
            };
            var asset = ScriptableObject.CreateInstance(Find("DeviceInfoAsset"));
            asset.hideFlags = HideFlags.HideAndDontSave;
            EditorJsonUtility.FromJsonOverwrite("{\"MonoBehaviour\":" + JsonUtility.ToJson(data) + "}", asset);
            asset.name = name;
            return asset;
        }
    }
}
