using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Leaving the app on the phone pauses the game the way Android does: scripts get OnApplicationFocus and
    /// OnApplicationPause, and the game stands still until you return. The editor's own pause sends neither.
    /// </summary>
    static class AppSwitch
    {
        static bool s_Away;
        static bool s_Paused;

        public static void Leave()
        {
            if (s_Away || !EditorApplication.isPlaying || !RemoteSettings.PauseWithApp)
                return;
            s_Away = true;
            Broadcast("OnApplicationFocus", false);
            Broadcast("OnApplicationPause", true);
            s_Paused = !EditorApplication.isPaused;
            EditorApplication.isPaused = true;
        }

        public static void Return()
        {
            if (!s_Away)
                return;
            s_Away = false;
            if (s_Paused)
                EditorApplication.isPaused = false;
            Broadcast("OnApplicationPause", false);
            Broadcast("OnApplicationFocus", true);
        }

        /// <summary>The game ended meanwhile.</summary>
        public static void Forget() => s_Away = false;

        static void Broadcast(string message, bool value)
        {
            foreach (var transform in Object.FindObjectsByType<Transform>())
                if (transform != null && transform.parent == null)
                    transform.gameObject.BroadcastMessage(message, value, SendMessageOptions.DontRequireReceiver);
        }
    }
}
