using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Clerin.UnityRemote
{
    /// <summary>One thing that keeps the game from running, looking or reacting as on the phone.</summary>
    readonly struct EnvironmentProblem
    {
        public readonly string Text;
        /// <summary>Whether nothing works until it is solved.</summary>
        public readonly bool Blocking;
        public readonly string FixLabel;
        public readonly Action Fix;

        public EnvironmentProblem(string text, bool blocking = false, string fixLabel = null, Action fix = null)
        {
            Text = text;
            Blocking = blocking;
            FixLabel = fixLabel;
            Fix = fix;
        }
    }

    /// <summary>Compares this computer, the project and the phone with what the remote needs.</summary>
    [NoAutoStaticsCleanup]
    static class EnvironmentChecks
    {
        const int k_MeasuredFrames = 200;

        static string s_Encoder;
        static string s_EncoderError;

        public static string EncoderName => s_Encoder;

        /// <summary>Most important first.</summary>
        public static List<EnvironmentProblem> Find()
        {
            var problems = new List<EnvironmentProblem>();
            CheckComputer(problems);
            CheckApp(problems);
            if (RemoteHost.Status >= RemoteStatus.Connected)
            {
                CheckView(problems);
                CheckPhone(problems);
                CheckSpeed(problems);
            }
            CheckProject(problems);
            return problems;
        }

        static void CheckComputer(List<EnvironmentProblem> problems)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
            {
                problems.Add(new EnvironmentProblem("Mobile Remote needs the Windows editor.", true));
                return;
            }
            if (SystemInfo.graphicsDeviceType is not (GraphicsDeviceType.Direct3D11 or GraphicsDeviceType.Direct3D12))
            {
                problems.Add(new EnvironmentProblem($"The editor runs on {SystemInfo.graphicsDeviceType}. Streaming needs Direct3D 11 or 12 for Windows.",
                    true, "Open Player settings", () => SettingsService.OpenProjectSettings("Project/Player")));
                return;
            }
            FindEncoder();
            if (s_EncoderError != null)
                problems.Add(new EnvironmentProblem("The graphics card cannot encode video: " + s_EncoderError, true));
        }

        /// <summary>An app that is too old to work is not a note but the window's next step.</summary>
        static void CheckApp(List<EnvironmentProblem> problems)
        {
            if (RemoteHost.Status < RemoteStatus.OpenApp || RemoteHost.Installing || RemoteHost.AppUpdateReason is not { } reason)
                return;
            problems.Add(new EnvironmentProblem(RemoteHost.InstallError ?? reason, false, "Update app", RemoteHost.InstallApp));
        }

        /// <summary>Opens the encoder once; that is the only reliable way to know whether it works.</summary>
        static void FindEncoder()
        {
            if (s_Encoder != null || s_EncoderError != null)
                return;
            using var encoder = NativeEncoder.Create(640, 360, 60, 4_000_000, out s_EncoderError);
            s_Encoder = encoder?.Name;
        }

        static void CheckView(List<EnvironmentProblem> problems)
        {
            if (RemoteHost.ViewHidden)
                problems.Add(new EnvironmentProblem("Another tab covers the game, so Unity does not render it. Bring the Simulator or Game tab to the front."));
            if (RemoteSettings.View == RemoteView.DeviceSimulator && PhoneView.SimulatorError != null)
                problems.Add(new EnvironmentProblem("This Unity version's Device Simulator cannot be controlled; using the Game view. " + PhoneView.SimulatorError));
        }

        static void CheckPhone(List<EnvironmentProblem> problems)
        {
            var device = RemoteHost.Device;
            var environment = RemoteHost.Environment;
            if (device == null)
                return;
            var video = RemoteSettings.VideoFor(device);
            if (!device.LowLatencyDecoder)
                problems.Add(new EnvironmentProblem("The phone has no low-latency video decoder, so the picture may lag a little."));
            if (video.ShortSide == VideoSettings.Original && device.DecoderFps < video.Fps)
                problems.Add(new EnvironmentProblem($"The phone's decoder does not promise {video.Fps} fps at its full resolution. Choose 1080 if the picture stutters."));
            if (environment == null)
                return;
            if (environment.PowerSave)
                problems.Add(new EnvironmentProblem("Power saving is on; it can slow down the picture. Turn it off on the phone."));
            if (environment.RefreshRate > 0 && environment.RefreshRate < video.Fps - 1)
                problems.Add(new EnvironmentProblem($"The phone's display runs at {environment.RefreshRate:0} Hz, so it cannot show {video.Fps} fps."));
        }

        static void CheckSpeed(List<EnvironmentProblem> problems)
        {
            var video = RemoteHost.Video;
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || video == null)
                return;
            var report = video.Latency.Report();
            if (report.Frames < k_MeasuredFrames)
                return;
            var gameFps = RemoteHost.GameFps;
            if (gameFps > 0 && gameFps < video.Settings.Fps * 0.85f)
                problems.Add(new EnvironmentProblem($"The game renders {gameFps:0} fps, so the video cannot reach {video.Settings.Fps}. " +
                    "Look at Application.targetFrameRate, VSync or the game's own speed."));
            var limit = RemoteHost.Device is { RefreshRate: < 90 } ? 45 : 35;
            if (report.Total > limit)
                problems.Add(new EnvironmentProblem($"The picture arrives {report.Total:0} ms late. Choose a lower resolution or frame rate."));
        }

        static void CheckProject(List<EnvironmentProblem> problems)
        {
#if !ENABLE_INPUT_SYSTEM
            problems.Add(new EnvironmentProblem("This project uses only the old Input Manager; touches from the phone reach the Input System.",
                true, "Open Player settings", () => SettingsService.OpenProjectSettings("Project/Player")));
#endif
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                problems.Add(new EnvironmentProblem("Android Build Support is not installed. Add it to this editor in the Unity Hub."));
            else if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                problems.Add(new EnvironmentProblem("The build target is not Android, so UNITY_ANDROID code and Android texture formats are not in use" +
                    (RemoteSettings.MatchQuality && EditorInternals.AndroidQuality < 0 ? ", and this project leaves its Android quality level out of the current target." : "."),
                    false, EditorApplication.isPlaying ? null : "Switch to Android", SwitchToAndroid));
        }

        static void SwitchToAndroid()
        {
            if (EditorUtility.DisplayDialog("Switch to Android?", "Unity imports the project's assets for Android. This can take a while in a large project.", "Switch", "Cancel"))
                EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.Android, BuildTarget.Android);
        }
    }
}
