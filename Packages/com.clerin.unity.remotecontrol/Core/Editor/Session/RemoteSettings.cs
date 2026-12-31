using UnityEditor;

namespace Clerin.UnityRemote
{
    enum VideoQuality { Low, Medium, High }

    /// <summary>Per-user preferences; nothing is written into the project.</summary>
    static class RemoteSettings
    {
        const string k_Prefix = "Clerin.UnityRemote.";

        public static VideoQuality Quality
        {
            get => (VideoQuality)EditorPrefs.GetInt(k_Prefix + "Quality", (int)VideoQuality.High);
            set => EditorPrefs.SetInt(k_Prefix + "Quality", (int)value);
        }

        /// <summary>Whether Play Mode renders at the phone's resolution.</summary>
        public static bool MatchResolution
        {
            get => EditorPrefs.GetBool(k_Prefix + "MatchResolution", true);
            set => EditorPrefs.SetBool(k_Prefix + "MatchResolution", value);
        }

        public static int MaxBitrate => Quality switch
        {
            VideoQuality.Low => 8_000_000,
            VideoQuality.Medium => 14_000_000,
            _ => 24_000_000,
        };
    }
}
