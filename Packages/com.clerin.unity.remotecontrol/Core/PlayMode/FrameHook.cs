using System;
using System.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Clerin.UnityRemote.PlayMode
{
    /// <summary>
    /// Tells the editor when a frame, including overlay UI, has been rendered.
    /// Lives in its own assembly because editor-only assemblies cannot contain MonoBehaviours.
    /// </summary>
    [NoAutoStaticsCleanup]
    [AddComponentMenu("")]
    public sealed class FrameHook : MonoBehaviour
    {
        public static event Action FrameRendered;

        static FrameHook s_Instance;

        public static void Install()
        {
            if (s_Instance != null || !Application.isPlaying)
                return;
            var host = new GameObject("Mobile Remote") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<FrameHook>();
        }

        public static void Uninstall()
        {
            if (s_Instance != null)
                DestroyImmediate(s_Instance.gameObject);
            s_Instance = null;
        }

        IEnumerator Start()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                FrameRendered?.Invoke();
            }
        }
    }
}
