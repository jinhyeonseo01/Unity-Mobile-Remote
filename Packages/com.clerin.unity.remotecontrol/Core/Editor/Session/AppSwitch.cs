using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Leaving the app on the phone pauses the game the way Android does: scripts get OnApplicationFocus,
    /// OnApplicationPause and Application.focusChanged, and the game stands still until you return or resume it in the
    /// editor. The editor's own pause sends neither.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class AppSwitch
    {
        static bool s_Away;
        static bool s_Paused;

        /// <summary>
        /// Whether the app is in the background. It says so and disconnects, so this outlives the connection until
        /// the app connects again. Set from any thread.
        /// </summary>
        public static volatile bool PhoneLeft;

        /// <summary>Call regularly while the game plays.</summary>
        public static void Update(bool connected)
        {
            // Resumed in the editor: the user goes on without the phone, whose app may be gone for good. Without its
            // focus back, the game's UI would ignore every click.
            if (s_Away && !EditorApplication.isPaused)
                PhoneLeft = false;
            if (PhoneLeft)
                Leave();
            else if (connected || !EditorApplication.isPaused)
                Return();
        }

        /// <summary>Call when a game starts or ends.</summary>
        public static void Reset() => s_Away = PhoneLeft = false;

        static void Leave()
        {
            if (s_Away || !RemoteSettings.PauseWithApp)
                return;
            s_Away = true;
            EditorInternals.RaiseFocusChanged(false);
            Broadcast("OnApplicationFocus", false);
            Broadcast("OnApplicationPause", true);
            s_Paused = !EditorApplication.isPaused;
            EditorApplication.isPaused = true;
        }

        static void Return()
        {
            if (!s_Away)
                return;
            s_Away = false;
            if (s_Paused)
                EditorApplication.isPaused = false;
            Broadcast("OnApplicationPause", false);
            EditorInternals.RaiseFocusChanged(true);
            Broadcast("OnApplicationFocus", true);
        }

        static void Broadcast(string message, bool value)
        {
            foreach (var transform in Object.FindObjectsByType<Transform>())
                if (transform != null && transform.parent == null)
                    transform.gameObject.BroadcastMessage(message, value, SendMessageOptions.DontRequireReceiver);
        }
    }
}
