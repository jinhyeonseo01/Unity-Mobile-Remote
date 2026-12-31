using UnityEditor;

namespace Clerin.UnityRemote
{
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

        /// <summary>Which editor view takes the phone's shape during Play Mode.</summary>
        public static RemoteView View
        {
            get => (RemoteView)EditorPrefs.GetInt(k_Prefix + "View", (int)RemoteView.DeviceSimulator);
            set => EditorPrefs.SetInt(k_Prefix + "View", (int)value);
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
