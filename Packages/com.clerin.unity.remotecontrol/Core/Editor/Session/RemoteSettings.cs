using System;
using UnityEditor;

namespace Clerin.UnityRemote
{
    /// <summary>Where the game is heard while it plays on the phone.</summary>
    enum RemoteSound { Phone, PhoneAndComputer, Computer }

    enum RemoteView { DeviceSimulator, GameView, DoNotChange }

    /// <summary>Per-user preferences; nothing is written into the project.</summary>
    static class RemoteSettings
    {
        const string k_Prefix = "Clerin.UnityRemote.";

        public static VideoPreset Preset
        {
            get => (VideoPreset)EditorPrefs.GetInt(k_Prefix + "Preset", (int)VideoPreset.Balanced);
            set => EditorPrefs.SetInt(k_Prefix + "Preset", (int)value);
        }

        public static VideoSettings CustomVideo
        {
            get => new VideoSettings(EditorPrefs.GetInt(k_Prefix + "ShortSide", 1080), EditorPrefs.GetInt(k_Prefix + "Fps", 60),
                EditorPrefs.GetInt(k_Prefix + "Megabits", 0));
            set
            {
                EditorPrefs.SetInt(k_Prefix + "ShortSide", value.ShortSide);
                EditorPrefs.SetInt(k_Prefix + "Fps", value.Fps);
                EditorPrefs.SetInt(k_Prefix + "Megabits", value.Megabits);
            }
        }

        /// <summary>The chosen video as this phone can show it; without a phone, as it was chosen.</summary>
        public static VideoSettings VideoFor(DeviceInfo device)
        {
            var video = VideoSettings.For(Preset, CustomVideo);
            return device == null ? video : video.LimitTo(device.RefreshRate);
        }

        /// <summary>The phone that the user chose among several, or empty.</summary>
        public static string Phone
        {
            get => EditorPrefs.GetString(k_Prefix + "Phone");
            set => EditorPrefs.SetString(k_Prefix + "Phone", value);
        }

        /// <summary>Serial numbers of the phones that the editor also connects to over Wi-Fi.</summary>
        public static string[] WifiPhones
        {
            get => EditorPrefs.GetString(k_Prefix + "WifiPhones").Split(',', StringSplitOptions.RemoveEmptyEntries);
            set => EditorPrefs.SetString(k_Prefix + "WifiPhones", string.Join(",", value));
        }

        /// <summary>The phones of <see cref="PhoneProfiles"/>, as they described themselves.</summary>
        public static string Profiles
        {
            get => EditorPrefs.GetString(k_Prefix + "Profiles");
            set => EditorPrefs.SetString(k_Prefix + "Profiles", value);
        }

        /// <summary>Which editor view takes the phone's shape during Play Mode.</summary>
        public static RemoteView View
        {
            get => (RemoteView)EditorPrefs.GetInt(k_Prefix + "View", (int)RemoteView.DeviceSimulator);
            set => EditorPrefs.SetInt(k_Prefix + "View", (int)value);
        }

        /// <summary>Whether the Device Simulator shows the phone's camera and round corners.</summary>
        public static bool CameraAndCorners { get => Get("CameraAndCorners"); set => Set("CameraAndCorners", value); }

        public static RemoteSound Sound
        {
            get => (RemoteSound)EditorPrefs.GetInt(k_Prefix + "Sound", (int)RemoteSound.Phone);
            set => EditorPrefs.SetInt(k_Prefix + "Sound", (int)value);
        }

        public static bool Sensors { get => Get("Sensors"); set => Set("Sensors", value); }

        /// <summary>Whether leaving the app on the phone pauses the game.</summary>
        public static bool PauseWithApp { get => Get("PauseWithApp"); set => Set("PauseWithApp", value); }

        /// <summary>Whether Play Mode uses the quality level Android builds start with.</summary>
        public static bool MatchQuality { get => Get("MatchQuality"); set => Set("MatchQuality", value); }

        static bool Get(string name) => EditorPrefs.GetBool(k_Prefix + name, true);
        static void Set(string name, bool value) => EditorPrefs.SetBool(k_Prefix + name, value);
    }
}
