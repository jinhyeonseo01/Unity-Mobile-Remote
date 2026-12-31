using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// While the game plays on a phone, makes the editor's view and quality level match it, and puts everything
    /// back afterwards. What was changed is kept in SessionState, which survives a script reload during play.
    /// </summary>
    static class PhoneView
    {
        const string k_Prefix = "Clerin.UnityRemote.View.";
        const string k_Changed = k_Prefix + "Changed";
        const string k_ViewType = k_Prefix + "ViewType";
        const string k_Language = k_Prefix + "Language";
        const string k_Network = k_Prefix + "Network";
        const string k_Device = k_Prefix + "Device";
        const string k_GameViewSize = k_Prefix + "GameViewSize";
        const string k_Quality = k_Prefix + "Quality";
        const double k_CheckSeconds = 0.5;

        static bool s_Simulator;
        static string s_SimulatorError;
        static DeviceInfo s_Applied;
        static PhoneEnvironment s_AppliedEnvironment;
        static RemoteOrientations s_GameOrientations;
        static bool s_HasGameOrientations;
        static double s_NextCheck;

        /// <summary>True while the Simulator plays the part of the phone.</summary>
        public static bool UsesSimulator => s_Simulator;
        public static string SimulatorError => s_SimulatorError;

        public static void Apply(DeviceInfo info)
        {
            if (!SessionState.GetBool(k_Changed, false))
            {
                SessionState.SetBool(k_Changed, true);
                ApplyQuality();
            }
            switch (RemoteSettings.View)
            {
                case RemoteView.DeviceSimulator when s_SimulatorError == null && ShowSimulator(info):
                    break;
                case RemoteView.DoNotChange:
                    s_Simulator = false;
                    break;
                default:
                    s_Simulator = false;
                    ShowGameView(info);
                    break;
            }
            s_Applied = info;
        }

        static bool ShowSimulator(DeviceInfo info)
        {
            try
            {
                Show(PlayModeWindow.PlayModeViewTypes.SimulatorView);
                if (!s_Simulator || !SameScreen(s_Applied, info))
                {
                    var previous = SimulatorView.SelectPhone(info);
                    if (SessionState.GetString(k_Device, null) == null)
                        SessionState.SetString(k_Device, previous);
                }
                SimulatorView.Rotate(info.Rotation);
                s_Simulator = true;
                return true;
            }
            catch (Exception e)
            {
                // Not a reason to lose the picture; the Game view needs no internals.
                s_SimulatorError = (e.InnerException ?? e).Message;
                Debug.LogWarning("Unity Remote cannot control this version's Device Simulator and uses the Game view. " + s_SimulatorError);
                return false;
            }
        }

        static void Show(PlayModeWindow.PlayModeViewTypes type)
        {
            var current = PlayModeWindow.GetViewType();
            if (current == type)
                return;
            if (SessionState.GetInt(k_ViewType, -1) < 0)
                SessionState.SetInt(k_ViewType, (int)current);
            PlayModeWindow.SetViewType(type);
        }

        static bool SameScreen(DeviceInfo a, DeviceInfo b) =>
            a != null && a.Model == b.Model && ScreenGeometry.PortraitSize(a) == ScreenGeometry.PortraitSize(b) &&
            a.Cutouts.Length == b.Cutouts.Length;

        static void ShowGameView(DeviceInfo info)
        {
            Show(PlayModeWindow.PlayModeViewTypes.GameView);
            if (SessionState.GetInt(k_GameViewSize, -1) < 0)
                SessionState.SetInt(k_GameViewSize, GameViewSize ?? -1);
            PlayModeWindow.SetCustomRenderingResolution((uint)info.Width, (uint)info.Height, "Unity Remote");
        }

        /// <summary>The selected entry of the Game view's resolution menu, or null if Unity no longer has it.</summary>
        static int? GameViewSize
        {
            get => SizeProperty(out var view) is { } p ? (int)p.GetValue(view) : null;
            set
            {
                if (value is { } index && SizeProperty(out var view) is { } p)
                    p.SetValue(view, index);
            }
        }

        static PropertyInfo SizeProperty(out EditorWindow view)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var windows = type == null ? Array.Empty<UnityEngine.Object>() : Resources.FindObjectsOfTypeAll(type);
            view = windows.Length == 0 ? null : (EditorWindow)windows[0];
            return view == null ? null : type.GetProperty("selectedSizeIndex", flags);
        }

        // ---- quality ----

        /// <summary>
        /// Position of the quality level Android builds start with among the levels the current build target may use.
        /// Negative when the project excludes that level from the target.
        /// </summary>
        public static int AndroidQuality
        {
            get
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var target = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget).ToString();
                var android = typeof(QualitySettings).GetMethod("GetDefaultQualityForPlatform", flags)?.Invoke(null, new object[] { "Android" });
                var levels = typeof(QualitySettings).GetMethod("GetActiveQualityLevelsForPlatform", flags, null, new[] { typeof(string) }, null)
                    ?.Invoke(null, new object[] { target });
                return android is int level && levels is int[] active ? Array.IndexOf(active, level) : -1;
            }
        }

        static void ApplyQuality()
        {
            var level = RemoteSettings.MatchQuality ? AndroidQuality : -1;
            if (level < 0 || level == QualitySettings.GetQualityLevel())
                return;
            SessionState.SetInt(k_Quality, QualitySettings.GetQualityLevel());
            QualitySettings.SetQualityLevel(level, true);
        }

        // ---- while playing ----

        public static void Update(PhoneEnvironment environment)
        {
            if (!s_Simulator || EditorApplication.timeSinceStartup < s_NextCheck)
                return;
            s_NextCheck = EditorApplication.timeSinceStartup + k_CheckSeconds;
            // Someone may have switched to the Game view by hand; that is their choice.
            if (PlayModeWindow.GetViewType() != PlayModeWindow.PlayModeViewTypes.SimulatorView)
                s_Simulator = false;
            else
            {
                SimulatorView.KeepPhone();
                if (environment != null && environment != s_AppliedEnvironment)
                    ApplyEnvironment(environment);
            }
        }

        static void ApplyEnvironment(PhoneEnvironment environment)
        {
            s_AppliedEnvironment = environment;
            var before = SimulatorView.SetApplication(environment.Language, environment.Network);
            if (SessionState.GetInt(k_Language, -1) >= 0)
                return;
            SessionState.SetInt(k_Language, (int)before.language);
            SessionState.SetInt(k_Network, (int)before.network);
        }

        /// <summary>Call when a frame was rendered; Screen is only reliable inside the player loop.</summary>
        public static void FrameRendered()
        {
            if (!s_Simulator)
                return;
            s_HasGameOrientations = true;
            s_GameOrientations = SimulatorView.AutoRotation
                ? Combine(Screen.autorotateToPortrait, Screen.autorotateToPortraitUpsideDown, Screen.autorotateToLandscapeLeft, Screen.autorotateToLandscapeRight)
                : Screen.orientation switch
                {
                    ScreenOrientation.PortraitUpsideDown => RemoteOrientations.PortraitUpsideDown,
                    ScreenOrientation.LandscapeLeft => RemoteOrientations.LandscapeLeft,
                    ScreenOrientation.LandscapeRight => RemoteOrientations.LandscapeRight,
                    _ => RemoteOrientations.Portrait,
                };
        }

        /// <summary>The orientations the running game allows, or the player settings when nobody simulates them.</summary>
        public static RemoteOrientations Orientations => s_Simulator && s_HasGameOrientations ? s_GameOrientations : FromPlayerSettings();

        static RemoteOrientations FromPlayerSettings() => PlayerSettings.defaultInterfaceOrientation switch
        {
            UIOrientation.Portrait => RemoteOrientations.Portrait,
            UIOrientation.PortraitUpsideDown => RemoteOrientations.PortraitUpsideDown,
            UIOrientation.LandscapeLeft => RemoteOrientations.LandscapeLeft,
            UIOrientation.LandscapeRight => RemoteOrientations.LandscapeRight,
            _ => Combine(PlayerSettings.allowedAutorotateToPortrait, PlayerSettings.allowedAutorotateToPortraitUpsideDown,
                PlayerSettings.allowedAutorotateToLandscapeLeft, PlayerSettings.allowedAutorotateToLandscapeRight),
        };

        static RemoteOrientations Combine(bool portrait, bool upsideDown, bool left, bool right) =>
            (portrait ? RemoteOrientations.Portrait : 0) | (upsideDown ? RemoteOrientations.PortraitUpsideDown : 0) |
            (left ? RemoteOrientations.LandscapeLeft : 0) | (right ? RemoteOrientations.LandscapeRight : 0);

        // ---- afterwards ----

        /// <summary>Call in Edit Mode.</summary>
        public static void Restore()
        {
            s_Simulator = false;
            s_Applied = null;
            s_AppliedEnvironment = null;
            s_HasGameOrientations = false;
            if (!SessionState.GetBool(k_Changed, false))
                return;
            var device = SessionState.GetString(k_Device, null);
            if (device != null)
            {
                try
                {
                    var language = SessionState.GetInt(k_Language, -1);
                    if (language >= 0)
                        SimulatorView.SetApplication((SystemLanguage)language, (NetworkReachability)SessionState.GetInt(k_Network, 0));
                    SimulatorView.SelectOther(device);
                }
                catch (Exception e)
                {
                    s_SimulatorError = (e.InnerException ?? e).Message;
                }
            }
            var size = SessionState.GetInt(k_GameViewSize, -1);
            if (size >= 0)
                GameViewSize = size;
            var type = SessionState.GetInt(k_ViewType, -1);
            if (type >= 0 && type != (int)PlayModeWindow.GetViewType())
                PlayModeWindow.SetViewType((PlayModeWindow.PlayModeViewTypes)type);
            // Only one of the two kinds of view exists at a time.
            if (size >= 0)
                GameViewSize = size;
            var quality = SessionState.GetInt(k_Quality, -1);
            if (quality >= 0)
                QualitySettings.SetQualityLevel(quality, true);
            SessionState.EraseBool(k_Changed);
            SessionState.EraseInt(k_ViewType);
            SessionState.EraseInt(k_Language);
            SessionState.EraseInt(k_Network);
            SessionState.EraseString(k_Device);
            SessionState.EraseInt(k_GameViewSize);
            SessionState.EraseInt(k_Quality);
        }
    }
}
