using System;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// What Unity knows about its Game view, and about the quality levels of a platform, but does not offer publicly.
    /// Every member answers "unknown" if a later version changes it.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class EditorInternals
    {
        const BindingFlags k_Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type s_GameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        static readonly PropertyInfo s_SelectedSize = s_GameView?.GetProperty("selectedSizeIndex", k_Flags);

        static readonly Type s_View = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
        static readonly MethodInfo s_MainView = s_View?.GetMethod("GetMainPlayModeView", k_Flags, null, Type.EmptyTypes, null);
        static readonly FieldInfo s_Texture = s_View?.GetField("m_TargetTexture", k_Flags);

        static readonly MethodInfo s_DefaultQuality =
            typeof(QualitySettings).GetMethod("GetDefaultQualityForPlatform", k_Flags, null, new[] { typeof(string) }, null);
        static readonly MethodInfo s_ActiveQualities =
            typeof(QualitySettings).GetMethod("GetActiveQualityLevelsForPlatform", k_Flags, null, new[] { typeof(string) }, null);

        static readonly MethodInfo s_FocusChanged =
            typeof(Application).GetMethod("InvokeFocusChanged", k_Flags, null, new[] { typeof(bool) }, null);

        /// <summary>Raises Application.focusChanged.</summary>
        public static void RaiseFocusChanged(bool focused)
        {
            try
            {
                s_FocusChanged?.Invoke(null, new object[] { focused });
            }
            catch (TargetInvocationException e)
            {
                // The game's own handler failed.
                Debug.LogException(e.InnerException);
            }
        }

        /// <summary>
        /// Whether the Game or Simulator view is the window in use. Application.isFocused does not tell, because the
        /// Simulator sets it and never takes it back (6000.7.1f1).
        /// </summary>
        public static bool GameHasFocus => s_View == null ? Application.isFocused : s_View.IsInstanceOfType(EditorWindow.focusedWindow);

        /// <summary>The selected entry of the Game view's resolution menu, or -1 when unknown.</summary>
        public static int SelectedSize
        {
            get => View is { } view && s_SelectedSize?.GetValue(view) is int index ? index : -1;
            set
            {
                if (value >= 0 && View is { } view)
                    s_SelectedSize?.SetValue(view, value);
            }
        }

        static UnityEngine.Object View
        {
            get
            {
                var views = s_GameView == null ? Array.Empty<UnityEngine.Object>() : Resources.FindObjectsOfTypeAll(s_GameView);
                return views.Length == 0 ? null : views[0];
            }
        }

        /// <summary>The picture that the Game or Simulator view shows, or null when unknown.</summary>
        public static RenderTexture Picture
        {
            get
            {
                var view = s_MainView?.Invoke(null, null) as EditorWindow;
                var picture = view == null ? null : s_Texture?.GetValue(view) as RenderTexture;
                return picture != null && picture.IsCreated() ? picture : null;
            }
        }

        /// <summary>
        /// Position of the quality level Android builds start with among the levels the current build target may use.
        /// Negative when unknown, or when the project excludes that level from the target.
        /// </summary>
        public static int AndroidQuality
        {
            get
            {
                var target = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget).ToString();
                return s_DefaultQuality?.Invoke(null, new object[] { "Android" }) is int level &&
                    s_ActiveQualities?.Invoke(null, new object[] { target }) is int[] active ? Array.IndexOf(active, level) : -1;
            }
        }
    }
}
