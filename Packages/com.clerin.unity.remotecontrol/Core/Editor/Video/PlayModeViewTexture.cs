using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The picture that the Game or Simulator view shows. Only needed while paused: Unity does not run end-of-frame
    /// code for single steps. Uses Unity internals, so it returns null if a later version changes them.
    /// </summary>
    static class PlayModeViewTexture
    {
        const BindingFlags k_Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly System.Type s_View = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
        static readonly MethodInfo s_Main = s_View?.GetMethod("GetMainPlayModeView", k_Flags, null, System.Type.EmptyTypes, null);
        static readonly FieldInfo s_Texture = s_View?.GetField("m_TargetTexture", k_Flags);

        public static RenderTexture Current
        {
            get
            {
                var view = s_Main?.Invoke(null, null) as EditorWindow;
                return view == null ? null : s_Texture?.GetValue(view) as RenderTexture;
            }
        }
    }
}
