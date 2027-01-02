using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Clerin.UnityRemote.PlayMode
{
    /// <summary>
    /// Listens to everything the game's AudioListener hears, and can keep it from the computer's speakers.
    /// Unity runs the filters of a listener in the order of its components, so this one has to be the last.
    /// Only a component gets every sample at once and leaves the computer's sound on; AudioRenderer turns that off.
    /// Exists in the editor only, and only while a game plays there.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("")]
    public sealed class EditorSoundTap : MonoBehaviour
    {
        /// <summary>Interleaved samples and their number of channels. Raised on Unity's audio thread.</summary>
        public static event Action<float[], int> Played;

        /// <summary>Whether the computer stays silent.</summary>
        public static volatile bool Mute;

        static EditorSoundTap s_Instance;

        /// <summary>Call regularly: the game may load a scene or switch to another listener.</summary>
        public static void Follow()
        {
            if (s_Instance != null && s_Instance.GetComponent<AudioListener>() is { isActiveAndEnabled: true } current)
            {
                Attach(current);
                return;
            }
            Remove();
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude))
            {
                if (!listener.isActiveAndEnabled)
                    continue;
                Attach(listener);
                return;
            }
        }

        /// <summary>Moves behind a component that was added since, which may be an effect.</summary>
        public static void Attach(AudioListener listener)
        {
            var target = listener.gameObject;
            if (s_Instance != null && s_Instance.gameObject == target && s_Instance.GetComponentIndex() == target.GetComponentCount() - 1)
                return;
            Remove();
            s_Instance = target.AddComponent<EditorSoundTap>();
            s_Instance.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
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
