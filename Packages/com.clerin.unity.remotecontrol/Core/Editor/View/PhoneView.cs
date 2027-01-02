using System;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// While the game plays on a phone, makes the editor's view and quality level match it, and puts everything
    /// back afterwards. Main thread only.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class PhoneView
    {
        const string k_Key = "Clerin.UnityRemote.Before";
        const double k_CheckSeconds = 0.5;

        /// <summary>
        /// The user's own choices that were replaced; what was not touched keeps its default here. Kept in
        /// SessionState, which survives a script reload during play.
        /// </summary>
        [Serializable]
        sealed class Before
        {
            public int View = -1, GameViewSize = -1, Quality = -1, Language = -1, Network, Degrees;
            public string Device = "";

            public static Before Load() => JsonUtility.FromJson<Before>(SessionState.GetString(k_Key, ""));
            public void Save() => SessionState.SetString(k_Key, JsonUtility.ToJson(this));
        }

        /// <summary>Null while nothing is changed.</summary>
        static Before s_Before = Before.Load();
        /// <summary>True while the Simulator plays the part of the phone.</summary>
        static bool s_Simulator;
        static string s_SimulatorError;
        static DeviceInfo s_Device;
        static RemoteView s_View;
        static PhoneEnvironment s_Environment;
        static RemoteOrientations? s_GameOrientations;
        static double s_NextCheck;

        /// <summary>Why the Device Simulator cannot be used, or null.</summary>
        public static string SimulatorError => s_SimulatorError;

        /// <summary>Call regularly while the game plays. Without a phone, pass nulls: the view stays as it is.</summary>
        public static void Update(DeviceInfo device, PhoneEnvironment environment)
        {
            if (device != null && (device != s_Device || RemoteSettings.View != s_View))
                Apply(device);
            if (!s_Simulator || EditorApplication.timeSinceStartup < s_NextCheck)
                return;
            s_NextCheck = EditorApplication.timeSinceStartup + k_CheckSeconds;
            // Someone may have switched to the Game view by hand; that is their choice.
            if (PlayModeWindow.GetViewType() != PlayModeWindow.PlayModeViewTypes.SimulatorView)
            {
                s_Simulator = false;
                return;
            }
            try
            {
                if (environment != null && environment != s_Environment)
                    ApplyEnvironment(environment);
            }
            catch (Exception e)
            {
                GiveUpSimulator(e);
            }
        }

        static void Apply(DeviceInfo device)
        {
            if (s_Before == null)
            {
                s_Before = new Before();
                ApplyQuality();
            }
            s_View = RemoteSettings.View;
            if (s_View == RemoteView.DeviceSimulator && s_SimulatorError == null)
                ShowSimulator(device);
            else
                s_Simulator = false;
            if (!s_Simulator && s_View != RemoteView.DoNotChange)
                ShowGameView(device);
            s_Device = device;
            s_Before.Save();
        }

        static void ShowSimulator(DeviceInfo device)
        {
            try
            {
                Show(PlayModeWindow.PlayModeViewTypes.SimulatorView);
                PhoneProfiles.Add(device);
                SimulatorView.SetPhones(PhoneProfiles.Phones);
                if (!s_Simulator || !PhoneProfiles.SameModel(s_Device, device))
                {
                    if (s_Before.Device == "")
                        (s_Before.Device, s_Before.Degrees) = (SimulatorView.Selected, SimulatorView.Degrees);
                    SimulatorView.Select(PhoneProfiles.NameOf(device));
                }
                SimulatorView.Degrees = ScreenGeometry.SimulatorDegrees(device.Rotation);
                s_Simulator = true;
            }
            catch (Exception e)
            {
                GiveUpSimulator(e);
            }
        }

        /// <summary>
        /// This Unity version's Simulator works differently. No reason to lose the picture: the Game view needs no
        /// internals, and the next update changes to it.
        /// </summary>
        public static void GiveUpSimulator(Exception e)
        {
            s_SimulatorError = (e.InnerException ?? e).Message;
            s_Simulator = false;
            s_Device = null;
            Debug.LogWarning("Mobile Remote cannot control this version's Device Simulator and uses the Game view. " + s_SimulatorError);
        }

        static void Show(PlayModeWindow.PlayModeViewTypes type)
        {
            var current = PlayModeWindow.GetViewType();
            if (current == type)
                return;
            if (s_Before.View < 0)
                s_Before.View = (int)current;
            PlayModeWindow.SetViewType(type);
        }

        static void ShowGameView(DeviceInfo device)
        {
            Show(PlayModeWindow.PlayModeViewTypes.GameView);
            if (s_Before.GameViewSize < 0)
                s_Before.GameViewSize = EditorInternals.SelectedSize;
            PlayModeWindow.SetCustomRenderingResolution((uint)device.Width, (uint)device.Height, "Mobile Remote");
        }

        static void ApplyQuality()
        {
            var level = RemoteSettings.MatchQuality ? EditorInternals.AndroidQuality : -1;
            if (level < 0 || level == QualitySettings.GetQualityLevel())
                return;
            s_Before.Quality = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(level, true);
        }

        static void ApplyEnvironment(PhoneEnvironment environment)
        {
            s_Environment = environment;
            var (language, network) = SimulatorView.SetApplication(environment.Language, environment.Network);
            if (s_Before.Language >= 0)
                return;
            s_Before.Language = (int)language;
            s_Before.Network = (int)network;
            s_Before.Save();
        }

        // ---- orientation ----

        /// <summary>Call when a frame was rendered; Screen is only reliable inside the player loop.</summary>
        public static void FrameRendered()
        {
            if (!s_Simulator)
                return;
            try
            {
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
            catch (Exception e)
            {
                GiveUpSimulator(e);
            }
        }

        /// <summary>The orientations the running game allows, or the player settings when nobody simulates them.</summary>
        public static RemoteOrientations Orientations => s_Simulator && s_GameOrientations is { } orientations ? orientations : FromPlayerSettings();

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
            s_Device = null;
            s_Environment = null;
            s_GameOrientations = null;
            var before = s_Before;
            if (before == null)
                return;
            // Forgotten first: an exception must not repeat after every Play.
            s_Before = null;
            SessionState.EraseString(k_Key);
            if (before.Quality >= 0)
                QualitySettings.SetQualityLevel(before.Quality, true);
            try
            {
                if (before.Language >= 0 && SimulatorView.IsOpen)
                    SimulatorView.SetApplication((SystemLanguage)before.Language, (NetworkReachability)before.Network);
                if (before.Device != "" && SimulatorView.IsOpen)
                {
                    SimulatorView.SetPhones(PhoneProfiles.Phones);
                    SimulatorView.Select(before.Device);
                    SimulatorView.Degrees = before.Degrees;
                }
            }
            catch (Exception e)
            {
                GiveUpSimulator(e);
            }
            // Changing the kind of view replaces the Game view, so set the size on the one before and the one after.
            EditorInternals.SelectedSize = before.GameViewSize;
            if (before.View >= 0 && before.View != (int)PlayModeWindow.GetViewType())
            {
                PlayModeWindow.SetViewType((PlayModeWindow.PlayModeViewTypes)before.View);
                EditorInternals.SelectedSize = before.GameViewSize;
            }
        }
    }
}
