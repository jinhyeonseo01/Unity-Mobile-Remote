using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Clerin.UnityRemote
{
    /// <summary>One narrow panel: what is the phone doing, and the one thing to do next.</summary>
    sealed class RemoteWindow : EditorWindow
    {
        Label m_Title, m_Detail, m_Stats, m_VideoSummary, m_Facts;
        Foldout m_Environment;
        VisualElement m_Problems, m_Custom;
        Button m_Action;
        string m_ShownProblems;
        double m_NextCheck;
        Task m_Install;
        string m_InstallError;

        [MenuItem("Window/Unity Remote")]
        public static void Open()
        {
            // Beside the Inspector: in front of the game, the window would keep Unity from rendering it.
            var inspector = typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");
            GetWindow<RemoteWindow>("Unity Remote", true, inspector).minSize = new Vector2(260, 320);
        }

        static string ApkPath
        {
            get
            {
                var package = PackageInfo.FindForAssembly(typeof(RemoteWindow).Assembly);
                return package == null ? null : Path.Combine(package.resolvedPath, "Companion~", "UnityRemote.apk");
            }
        }

        void CreateGUI()
        {
            // A window that is too low scrolls; otherwise the layout squeezes its content together.
            var root = new ScrollView();
            root.contentContainer.style.paddingLeft = root.contentContainer.style.paddingRight = 12;
            root.contentContainer.style.paddingTop = root.contentContainer.style.paddingBottom = 12;
            rootVisualElement.Add(root);
            m_Title = new Label { style = { fontSize = 15, unityFontStyleAndWeight = FontStyle.Bold, whiteSpace = WhiteSpace.Normal } };
            m_Detail = new Label { style = { marginTop = 4, whiteSpace = WhiteSpace.Normal } };
            m_Action = new Button(OnAction) { style = { height = 32, marginTop = 10, marginLeft = 0, marginRight = 0 } };
            m_Stats = new Label { style = { marginTop = 10, whiteSpace = WhiteSpace.Normal } };
            var view = new EnumField("Show phone in", RemoteSettings.View)
            {
                tooltip = "The Device Simulator also gives the game the phone's safe area, orientation, model and language. " +
                    "The Game view only takes its resolution.",
            };
            view.RegisterValueChangedCallback(e =>
            {
                RemoteSettings.View = (RemoteView)e.newValue;
                RemoteHost.RefreshView();
            });
            root.Add(m_Title);
            root.Add(m_Detail);
            root.Add(m_Action);
            root.Add(m_Stats);
            AddEnvironment(root);
            AddVideoSettings(root);
            root.Add(view);
            root.Add(Setting("Phone sensors", "Accelerometer, gyroscope, gravity, linear acceleration, attitude, magnetic field, light and proximity.",
                RemoteSettings.Sensors, v => RemoteSettings.Sensors = v));
            root.Add(Setting("Pause with app", "Leaving the app on the phone pauses the game and calls OnApplicationPause, like on Android.",
                RemoteSettings.PauseWithApp, v => RemoteSettings.PauseWithApp = v));
            root.Add(Setting("Android quality level", "Play with the quality level Android builds start with. Applies from the next Play.",
                RemoteSettings.MatchQuality, v => RemoteSettings.MatchQuality = v));
            root.schedule.Execute(Refresh).Every(250);
            Refresh();
        }

        void AddEnvironment(VisualElement root)
        {
            m_Environment = new Foldout { value = false, style = { marginTop = 10 } };
            m_Facts = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            m_Environment.Add(m_Facts);
            m_Problems = new VisualElement();
            root.Add(m_Environment);
            root.Add(m_Problems);
        }

        void AddVideoSettings(VisualElement root)
        {
            var preset = new EnumField("Video", RemoteSettings.Preset)
            {
                tooltip = "Smooth: 1080, 120 fps.\nBalanced: 1080, 60 fps.\nSharp: the phone's own resolution, 60 fps.\nChanges apply at once, also while playing.",
                style = { marginTop = 12 },
            };
            m_VideoSummary = new Label { style = { marginLeft = 3, marginBottom = 4, opacity = 0.7f, whiteSpace = WhiteSpace.Normal } };
            m_Custom = new VisualElement { style = { marginLeft = 15 } };
            var custom = RemoteSettings.CustomVideo;
            m_Custom.Add(Choice("Resolution", "Length of the short side. Original is the phone's own.", new List<int> { 720, 1080, VideoSettings.Original }, custom.ShortSide,
                v => v == VideoSettings.Original ? "Original" : v.ToString(),
                v => RemoteSettings.CustomVideo = new VideoSettings(v, RemoteSettings.CustomVideo.Fps, RemoteSettings.CustomVideo.Megabits)));
            m_Custom.Add(Choice("Frame rate", "Never more than the phone's display shows.", new List<int> { 30, 60, 120 }, custom.Fps, v => v + " fps",
                v => RemoteSettings.CustomVideo = new VideoSettings(RemoteSettings.CustomVideo.ShortSide, v, RemoteSettings.CustomVideo.Megabits)));
            var bitrate = new IntegerField("Bitrate (Mbps)")
            {
                value = custom.Megabits,
                isDelayed = true,
                tooltip = $"0 chooses from resolution and frame rate. Otherwise {VideoSettings.MinMegabits} to {VideoSettings.MaxMegabits}. It still drops by itself when the cable is slow.",
            };
            bitrate.RegisterValueChangedCallback(e =>
            {
                var value = e.newValue <= 0 ? 0 : Mathf.Clamp(e.newValue, VideoSettings.MinMegabits, VideoSettings.MaxMegabits);
                bitrate.SetValueWithoutNotify(value);
                RemoteSettings.CustomVideo = new VideoSettings(RemoteSettings.CustomVideo.ShortSide, RemoteSettings.CustomVideo.Fps, value);
                Refresh();
            });
            m_Custom.Add(bitrate);
            preset.RegisterValueChangedCallback(e =>
            {
                RemoteSettings.Preset = (VideoPreset)e.newValue;
                Refresh();
            });
            root.Add(preset);
            root.Add(m_Custom);
            root.Add(m_VideoSummary);
        }

        PopupField<int> Choice(string label, string tooltip, List<int> choices, int value, Func<int, string> format, Action<int> changed)
        {
            var field = new PopupField<int>(label, choices, choices.Contains(value) ? value : choices[1], format, format) { tooltip = tooltip };
            field.RegisterValueChangedCallback(e =>
            {
                changed(e.newValue);
                Refresh();
            });
            return field;
        }

        static Toggle Setting(string label, string tooltip, bool value, Action<bool> changed)
        {
            var toggle = new Toggle(label) { value = value, tooltip = tooltip };
            toggle.RegisterValueChangedCallback(e => changed(e.newValue));
            return toggle;
        }

        void RefreshVideoSettings()
        {
            var device = RemoteHost.Device;
            var video = RemoteSettings.Video;
            if (device != null)
                video = video.LimitTo(device.RefreshRate);
            m_Custom.style.display = RemoteSettings.Preset == VideoPreset.Custom ? DisplayStyle.Flex : DisplayStyle.None;
            if (device == null)
            {
                m_VideoSummary.text = $"{(video.ShortSide == VideoSettings.Original ? "Phone resolution" : video.ShortSide.ToString())}  ·  {video.Fps} fps";
                return;
            }
            var size = video.EncodeSize(device.Width, device.Height);
            m_VideoSummary.text = $"{size.x}×{size.y}  ·  {video.Fps} fps  ·  up to {video.MaxBitrate(size) / 1e6f:0} Mbps";
        }

        void RefreshEnvironment()
        {
            var problems = EnvironmentChecks.Find();
            m_Environment.text = problems.Count == 0 ? "Environment: OK" : problems.Count == 1 ? "Environment: 1 note" : $"Environment: {problems.Count} notes";
            var device = RemoteHost.Device;
            m_Facts.text = $"Graphics: {SystemInfo.graphicsDeviceType}\nEncoder: {EnvironmentChecks.EncoderName ?? "none"}\nBuild target: {EditorUserBuildSettings.activeBuildTarget}" +
                (device == null ? "" : $"\nPhone: {device.Os}\nDisplay: {device.Width}×{device.Height}, {RemoteHost.Environment?.RefreshRate ?? device.RefreshRate:0} Hz" +
                    $"\nDecoder: {device.Decoder}");

            // Rebuilding the boxes while nothing changed would swallow clicks on their buttons.
            var shown = string.Join("\n", problems.Select(p => p.Text + p.FixLabel));
            if (shown == m_ShownProblems)
                return;
            m_ShownProblems = shown;
            m_Problems.Clear();
            foreach (var problem in problems)
            {
                m_Problems.Add(new HelpBox(problem.Text, problem.Blocking ? HelpBoxMessageType.Error : HelpBoxMessageType.Info) { style = { marginLeft = 0, marginRight = 0 } });
                if (problem.FixLabel != null)
                    m_Problems.Add(new Button(problem.Fix) { text = problem.FixLabel, style = { marginLeft = 0, marginRight = 0, marginBottom = 6 } });
            }
        }

        void Refresh()
        {
            var phone = RemoteHost.Phone;
            var (title, detail, action) = RemoteHost.Status switch
            {
                RemoteStatus.AdbMissing => ("Android tools not found", "Install Android Build Support in the Unity Hub.", null),
                RemoteStatus.NoPhone => ("Connect a phone by USB", "Turn on USB debugging in the phone's developer options.", null),
                RemoteStatus.Unauthorized => ("Allow USB debugging", "Confirm the message on the phone.", null),
                RemoteStatus.AppMissing => (phone.Model, "The Unity Remote app is not installed.", "Install app"),
                RemoteStatus.Incompatible => (phone.Model, RemoteHost.IncompatibleReason, "Update app"),
                RemoteStatus.OpenApp => (phone.Model, "Ready to connect.", "Open app on phone"),
                RemoteStatus.Connected => (RemoteHost.Device?.Model ?? "Connected", EditorApplication.isPlaying ? "Waiting for video." : "Press Play to start.", EditorApplication.isPlaying ? null : "Play"),
                _ => (RemoteHost.Device?.Model ?? "Connected", "Streaming.", null),
            };
            if (m_Install is { IsCompleted: false })
                (detail, action) = ("Installing the app…", null);
            else if (m_InstallError != null)
                detail = m_InstallError;
            m_Title.text = title;
            m_Detail.text = RemoteHost.Video?.Error ?? detail;
            m_Action.text = action ?? "";
            m_Action.style.display = action == null ? DisplayStyle.None : DisplayStyle.Flex;

            RefreshVideoSettings();
            if (EditorApplication.timeSinceStartup >= m_NextCheck)
            {
                m_NextCheck = EditorApplication.timeSinceStartup + 1;
                RefreshEnvironment();
            }

            var video = RemoteHost.Video;
            var report = video?.Latency.Report() ?? default;
            m_Stats.text = report.Frames == 0 ? ""
                : $"{report.Total:0} ms  ·  {report.Fps:0} fps  ·  {video.Bitrate / 1e6f:0.0} Mbps  ·  {video.Size.x}×{video.Size.y}\n" +
                  $"encode {report.Encode:0.0}  usb {report.Transport:0.0}  decode {report.Decode:0.0}  display {report.Display:0.0}";
        }

        void OnAction()
        {
            var phone = RemoteHost.Phone;
            switch (RemoteHost.Status)
            {
                case RemoteStatus.AppMissing:
                case RemoteStatus.Incompatible:
                    var apk = ApkPath;
                    m_InstallError = null;
                    if (!File.Exists(apk))
                    {
                        m_InstallError = "This package does not contain the app.";
                        break;
                    }
                    m_Install = Task.Run(() =>
                    {
                        if (phone.InstallApp(apk, out var error))
                            phone.LaunchApp();
                        else
                            m_InstallError = error;
                    });
                    break;
                case RemoteStatus.OpenApp:
                    Task.Run(phone.LaunchApp);
                    break;
                case RemoteStatus.Connected:
                    EditorApplication.isPlaying = true;
                    break;
            }
            Refresh();
        }
    }
}
