using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Makes the Device Simulator show the connected phone. Choosing a device and turning it is internal to Unity,
    /// so everything that depends on those internals is in this file. Each method throws if a later version changed
    /// them; <see cref="PhoneView"/> then uses the Game view.
    /// </summary>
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
            public Vector4 borderSize = new Vector4(24, 24, 24, 24);
            public float cornerRadius = 80;
        }

        [Serializable]
        class SystemData
        {
            public string deviceModel, operatingSystem;
            public int deviceType, operatingSystemFamily, systemMemorySize;
            public bool supportsAccelerometer = true, supportsGyroscope = true, supportsVibration = true, supportsAudio = true;
        }

        // Kept in memory only, so nothing is added to the project.
        static ScriptableObject s_Phone;

        static Type Find(string name) =>
            Type.GetType("UnityEditor.DeviceSimulation." + name + ", UnityEditor.DeviceSimulatorModule", true);

        static EditorWindow s_Window;

        static EditorWindow Window
        {
            get
            {
                if (s_Window == null)
                    s_Window = Resources.FindObjectsOfTypeAll(Find("SimulatorWindow")).FirstOrDefault() as EditorWindow;
                return s_Window;
            }
        }

        static object Main => Window is { } window ? Get(window, "main") : null;

        static PropertyInfo Property(object target, string name) =>
            target.GetType().GetProperty(name, k_Flags) ?? throw new MissingMemberException(target.GetType().Name, name);

        static object Get(object target, string name) => Property(target, name).GetValue(target);
        static void Set(object target, string name, object value) => Property(target, name).SetValue(target, value);

        static string NameOf(object device) => ((ScriptableObject)device).name;

        /// <summary>Selects the phone in the open Simulator. Returns the name of the device that was selected before.</summary>
        public static string SelectPhone(DeviceInfo info)
        {
            var previous = NameOf(Get(Main, "currentDevice"));
            var old = s_Phone;
            s_Phone = CreateAsset(info);
            Insert();
            if (old != null)
                UnityEngine.Object.DestroyImmediate(old);
            return previous;
        }

        /// <summary>Unity rebuilds its device list when assets change, which drops the phone.</summary>
        public static void KeepPhone()
        {
            var main = Main;
            if (s_Phone != null && main != null && Array.IndexOf((Array)Get(main, "devices"), s_Phone) < 0)
                Insert();
        }

        static void Insert()
        {
            var main = Main;
            var field = main.GetType().GetField("m_Devices", k_Flags) ?? throw new MissingFieldException("DeviceSimulatorMain", "m_Devices");
            var others = ((Array)field.GetValue(main)).Cast<ScriptableObject>().Where(d => d != null && d.name != s_Phone.name).ToArray();
            var devices = Array.CreateInstance(s_Phone.GetType(), others.Length + 1);
            Array.Copy(others, devices, others.Length);
            devices.SetValue(s_Phone, others.Length);
            field.SetValue(main, devices);
            Set(main, "deviceIndex", others.Length);
        }

        public static void Rotate(int quarterTurns)
        {
            var ui = Get(Main, "userInterface");
            var degrees = ScreenGeometry.SimulatorDegrees(quarterTurns);
            if ((int)Get(ui, "Rotation") != degrees)
                Set(ui, "Rotation", degrees);
        }

        /// <summary>Whether the game lets the screen turn, or has chosen one orientation.</summary>
        public static bool AutoRotation => Main is { } main && (bool)Get(Get(main, "ScreenSimulation"), "AutoRotation");

        /// <summary>Selects a device by name again, and forgets the phone.</summary>
        public static void SelectOther(string name)
        {
            if (Main is { } main)
            {
                var devices = (Array)Get(main, "devices");
                var index = 0;
                for (var i = 0; i < devices.Length; i++)
                    if (NameOf(devices.GetValue(i)) == name)
                        index = i;
                Set(main, "deviceIndex", index);
                Rotate(0);
            }
            if (s_Phone != null)
                UnityEngine.Object.DestroyImmediate(s_Phone);
            s_Phone = null;
        }

        /// <summary>
        /// Sets the language and network the game sees and returns the previous values. The Simulator's own controls
        /// do it, so they show what is in effect.
        /// </summary>
        public static (SystemLanguage language, NetworkReachability network) SetApplication(SystemLanguage language, NetworkReachability network)
        {
            var application = Main.GetType().GetField("m_ApplicationSimulation", k_Flags)?.GetValue(Main)
                ?? throw new MissingFieldException("DeviceSimulatorMain", "m_ApplicationSimulation");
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

        static ScriptableObject CreateAsset(DeviceInfo info)
        {
            var size = ScreenGeometry.PortraitSize(info);
            var data = new AssetData
            {
                deviceInfo = new DeviceData
                {
                    friendlyName = info.Model + " (Unity Remote)",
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
                    },
                },
                // Everything else, such as what the GPU supports, stays that of the PC because the PC renders.
                m_AvailableSystemInfoFields = new[]
                {
                    "deviceModel", "deviceType", "operatingSystem", "operatingSystemFamily", "systemMemorySize",
                    "supportsAccelerometer", "supportsGyroscope", "supportsVibration", "supportsAudio",
                },
            };
            var asset = ScriptableObject.CreateInstance(Find("DeviceInfoAsset"));
            asset.hideFlags = HideFlags.HideAndDontSave;
            EditorJsonUtility.FromJsonOverwrite("{\"MonoBehaviour\":" + JsonUtility.ToJson(data) + "}", asset);
            asset.name = data.deviceInfo.friendlyName;
            return asset;
        }
    }
}
