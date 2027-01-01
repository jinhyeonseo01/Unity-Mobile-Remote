using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Clerin.UnityRemote.PlayMode
{
    /// <summary>
    /// Listens to everything the game's AudioListener hears, and can keep it from the computer's speakers.
    /// Unity runs the filters of a listener in the order of its components, so this one has to be the last.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("")]
    public sealed class SoundTap : MonoBehaviour
    {
        /// <summary>Interleaved samples and their number of channels. Raised on Unity's audio thread.</summary>
        public static event Action<float[], int> Played;

        /// <summary>Whether the computer stays silent.</summary>
        public static volatile bool Mute;

        static SoundTap s_Instance;

        /// <summary>Call regularly: the game may load a scene or switch to another listener.</summary>
        public static void Follow()
        {
            if (s_Instance != null && s_Instance.GetComponent<AudioListener>() is { isActiveAndEnabled: true })
                return;
            Remove();
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude))
            {
                if (!listener.isActiveAndEnabled)
                    continue;
                s_Instance = listener.gameObject.AddComponent<SoundTap>();
                s_Instance.hideFlags = HideFlags.HideAndDontSave;
                return;
            }
        }

        public static void Remove()
        {
            if (s_Instance != null)
                DestroyImmediate(s_Instance);
            s_Instance = null;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            Played?.Invoke(data, channels);
            if (Mute)
                Array.Clear(data, 0, data.Length);
        }
    }
}
