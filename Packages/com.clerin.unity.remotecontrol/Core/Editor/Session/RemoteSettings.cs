using UnityEditor;

namespace Clerin.UnityRemote
{
    enum VideoQuality { Low, Medium, High }

    enum RemoteView { DeviceSimulator, GameView, DoNotChange }

    /// <summary>Per-user preferences; nothing is written into the project.</summary>
    static class RemoteSettings
    {
        const string k_Prefix = "Clerin.UnityRemote.";

        public static VideoQuality Quality
        {
            get => (VideoQuality)EditorPrefs.GetInt(k_Prefix + "Quality", (int)VideoQuality.High);
            set => EditorPrefs.SetInt(k_Prefix + "Quality", (int)value);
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

        public static int MaxBitrate => Quality switch
        {
            VideoQuality.Low => 8_000_000,
            VideoQuality.Medium => 14_000_000,
            _ => 24_000_000,
        };
    }
}
