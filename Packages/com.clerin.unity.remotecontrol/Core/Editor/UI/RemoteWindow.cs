using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>One narrow panel: what is the phone doing, and the one thing to do next.</summary>
    sealed class RemoteWindow : EditorWindow
    {
        /// <summary>
        /// Drawing any editor window can hold up the graphics card for up to 25 ms, and with it the picture for the
        /// phone. The phone then keeps a frame in reserve until 120 in a row were on time, two seconds at 60 fps.
        /// So the numbers, which always change, must be drawn much less often than that.
        /// </summary>
        const double k_StatsSeconds = 5;
        /// <summary>Fewer say little: the first frames of a stream are slow.</summary>
        const int k_EnoughFrames = 30;
        /// <summary>Most answers come sooner; this is long enough to see that the button did something.</summary>
        const double k_RefreshSeconds = 1.5;

        Label m_Title, m_Detail, m_Waiting, m_Stats, m_VideoSummary, m_Facts, m_WifiNote, m_TestResult;
        Toggle m_Wifi;
        PopupField<string> m_Phones;
        IReadOnlyList<Phone> m_ShownPhones;
        Foldout m_Environment;
        VisualElement m_Problems, m_Custom;
        Button m_Action, m_WifiHelp, m_RefreshDevices, m_Test;
        string m_ShownProblems;
        double m_NextCheck, m_NextStats, m_RefreshedUntil;

        [MenuItem("Window/Mobile Remote")]
        public static void Open()
        {
            // Beside the Inspector: in front of the game, the window would keep Unity from rendering it.
            var inspector = typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow");
            GetWindow<RemoteWindow>("Mobile Remote", true, inspector).minSize = new Vector2(260, 320);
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
            view.RegisterValueChangedCallback(e => RemoteSettings.View = (RemoteView)e.newValue);
            root.Add(m_Title);
            root.Add(m_Detail);
            m_Waiting = new Label("Another phone waits for you to allow USB debugging on it.") { style = { marginTop = 4, opacity = 0.7f, whiteSpace = WhiteSpace.Normal } };
            root.Add(m_Waiting);
            m_Phones = new PopupField<string>("Phone")
            {
                formatSelectedValueCallback = PhoneName,
                formatListItemCallback = PhoneName,
                tooltip = "Which phone to play on. The editor remembers it. A phone on a cable and on Wi-Fi is listed once and uses the cable.",
                style = { marginTop = 10, marginLeft = 0, marginRight = 0 },
            };
            m_Phones.RegisterValueChangedCallback(e => RemoteHost.ChoosePhone(e.newValue));
            root.Add(m_Phones);
            root.Add(m_Action);
            AddConnection(root);
            AddWifi(root);
            root.Add(m_Stats);
            AddEnvironment(root);
            AddVideoSettings(root);
            root.Add(view);
            var sound = new EnumField("Play sound on", RemoteSettings.Sound)
            {
                tooltip = "Where the game is heard while it plays on the phone. Without a phone, always on the computer.",
            };
            sound.RegisterValueChangedCallback(e => RemoteSettings.Sound = (RemoteSound)e.newValue);
            root.Add(sound);
            root.Add(Setting("Phone sensors", "Accelerometer, gyroscope, gravity, linear acceleration, attitude, magnetic field, light and proximity.",
                RemoteSettings.Sensors, v => RemoteSettings.Sensors = v));
            root.Add(Setting("Pause with app", "Leaving the app on the phone pauses the game and calls OnApplicationPause, like on Android.",
                RemoteSettings.PauseWithApp, v => RemoteSettings.PauseWithApp = v));
            root.Add(Setting("Android quality level", "Play with the quality level Android builds start with. Applies from the next Play.",
                RemoteSettings.MatchQuality, v => RemoteSettings.MatchQuality = v));
            root.schedule.Execute(Refresh).Every(250);
            Refresh();
        }

        void AddConnection(VisualElement root)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 6 } };
            m_RefreshDevices = new Button(() =>
            {
                m_RefreshedUntil = EditorApplication.timeSinceStartup + k_RefreshSeconds;
                RemoteHost.RefreshDevices();
                Refresh();
            })
            {
                tooltip = "Looks for all phones again now, over USB and Wi-Fi. A phone that is in use stays connected. Otherwise this happens by itself every few seconds.",
                style = { flexGrow = 1, flexBasis = 0, marginLeft = 0, marginRight = 3 },
            };
            m_Test = new Button(() =>
            {
                if (RemoteHost.Test is { IsRunning: true })
                    RemoteHost.StopTest();
                else
                    RemoteHost.StartTest();
                Refresh();
            })
            {
                tooltip = "Measures for about 15 seconds how fast the connection is and whether it stands still at times, while it carries " +
                    "as much as the chosen video. Not while the game plays. Stores nothing on the phone.",
                style = { flexGrow = 1, flexBasis = 0, marginLeft = 3, marginRight = 0 },
            };
            row.Add(m_RefreshDevices);
            row.Add(m_Test);
            root.Add(row);
            m_TestResult = new Label { style = { marginTop = 4, whiteSpace = WhiteSpace.Normal } };
            root.Add(m_TestResult);
        }

        void RefreshConnection(PhoneLink link)
        {
            var refreshing = EditorApplication.timeSinceStartup < m_RefreshedUntil;
            m_RefreshDevices.text = refreshing ? "Refreshing…" : "Refresh devices";
            // Also with a phone: there can be another one.
            m_RefreshDevices.SetEnabled(!refreshing && link?.Status != PhoneStatus.AdbMissing);
            var test = RemoteHost.Test;
            m_Test.text = test is { IsRunning: true } ? "Stop test" : "Performance test";
            var reachable = link?.Status is PhoneStatus.Ready or PhoneStatus.AppMissing;
            m_Test.SetEnabled(test is { IsRunning: true } || reachable && !EditorApplication.isPlayingOrWillChangePlaymode && !RemoteHost.Installing);
            m_TestResult.text = test == null ? "" : test.IsRunning ? test.Progress : test.Report is { } report ? $"{report.Numbers}\n{report.Verdict}" : test.Error;
            m_TestResult.style.display = string.IsNullOrEmpty(m_TestResult.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void AddWifi(VisualElement root)
        {
            m_Wifi = new Toggle("Also use over Wi-Fi")
            {
                tooltip = "Connects to this phone by itself when it is not on a cable. The phone needs Android 11 and wireless debugging. " +
                    "The picture is less smooth than over a cable.",
                style = { marginTop = 10 },
            };
            m_Wifi.RegisterValueChangedCallback(e =>
            {
                if (RemoteHost.Phone is { Id: { Length: > 0 } id })
                    RemoteHost.UseWifi(id, e.newValue);
                Refresh();
            });
            m_WifiNote = new Label { style = { marginLeft = 3, opacity = 0.7f, whiteSpace = WhiteSpace.Normal } };
            m_WifiHelp = new Button(() => Task.Run(RemoteHost.Phone.ShowDeveloperOptions))
            {
                text = "Show developer options on the phone",
                style = { marginLeft = 0, marginRight = 0, marginTop = 4 },
            };
            root.Add(m_Wifi);
            root.Add(m_WifiNote);
            root.Add(m_WifiHelp);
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
                tooltip = "Smooth: 1080, 120 fps.\nBalanced: 1080, 60 fps.\nSharp: the phone's own resolution, 60 fps.\nUltra: the phone's own resolution, 120 fps.\nChanges apply at once, also while playing.",
                style = { marginTop = 12 },
            };
            m_VideoSummary = new Label { style = { marginLeft = 3, marginBottom = 4, opacity = 0.7f, whiteSpace = WhiteSpace.Normal } };
            m_Custom = new VisualElement { style = { marginLeft = 15 } };
            var custom = RemoteSettings.CustomVideo;
            m_Custom.Add(Choice("Resolution", "Length of the short side. Original is the phone's own.", new List<int> { 720, 1080, VideoSettings.Original }, custom.ShortSide,
                v => v == VideoSettings.Original ? "Original" : v.ToString(),
                v => RemoteSettings.CustomVideo = RemoteSettings.CustomVideo.With(shortSide: v)));
            m_Custom.Add(Choice("Frame rate", "Never more than the phone's display shows.", new List<int> { 30, 60, 120 }, custom.Fps, v => v + " fps",
                v => RemoteSettings.CustomVideo = RemoteSettings.CustomVideo.With(fps: v)));
            var bitrate = new IntegerField("Bitrate (Mbps)")
            {
                value = custom.Megabits,
                isDelayed = true,
                tooltip = $"0 chooses from resolution and frame rate. Otherwise {VideoSettings.MinMegabits} to {VideoSettings.MaxMegabits}. It still drops by itself when the cable is slow.",
            };
            bitrate.RegisterValueChangedCallback(e =>
            {
                RemoteSettings.CustomVideo = RemoteSettings.CustomVideo.With(megabits: e.newValue);
                bitrate.SetValueWithoutNotify(RemoteSettings.CustomVideo.Megabits);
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
            // Not through the constructor: among numbers, it takes the value for an index.
            var field = new PopupField<int>(label)
            {
                choices = choices,
                formatSelectedValueCallback = format,
                formatListItemCallback = format,
                tooltip = tooltip,
            };
            field.SetValueWithoutNotify(value);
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

        /// <summary>Only with a choice to make.</summary>
        void RefreshPhones(PhoneLink link)
        {
            var phones = link?.Phones ?? Array.Empty<Phone>();
            m_Waiting.style.display = phones.Count > 0 && link.HasUnauthorized ? DisplayStyle.Flex : DisplayStyle.None;
            m_Phones.style.display = phones.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            m_Phones.SetEnabled(!RemoteHost.Installing);
            if (phones.Count < 2)
                return;
            if (phones != m_ShownPhones)
            {
                m_ShownPhones = phones;
                m_Phones.choices = phones.Select(p => p.Id).ToList();
            }
            m_Phones.SetValueWithoutNotify(link.Id);
        }

        /// <summary>For the current phone, and for the last one while there is none.</summary>
        void RefreshWifi(PhoneLink link)
        {
            var known = !string.IsNullOrEmpty(link?.Id) && RemoteHost.Wifi != null;
            m_Wifi.style.display = known ? DisplayStyle.Flex : DisplayStyle.None;
            var status = known ? RemoteHost.Wifi.Status(link.Id) : WifiStatus.Off;
            m_Wifi.SetValueWithoutNotify(status != WifiStatus.Off);
            var gone = link?.Status == PhoneStatus.NoPhone;
            m_WifiNote.text = status switch
            {
                WifiStatus.Searching => "Looking for the phone…",
                WifiStatus.Connected when !link.IsWireless && !gone => "Wi-Fi is ready. You can unplug the cable.",
                WifiStatus.AndroidTooOld => "This phone is too old for it: wireless debugging needs Android 11.",
                WifiStatus.SwitchedOff => "Turn on Wireless debugging in the phone's developer options. The rest happens by itself.",
                WifiStatus.NotFound when gone => "The phone is not on this network, or its wireless debugging is off. Android may turn that off " +
                    "when the phone restarts or changes the network.",
                WifiStatus.NotFound => "The phone is not visible on this network. Connect it to the same one as this computer. " +
                    "Some company and guest networks keep devices apart; use the cable there.",
                WifiStatus.Refused => "The phone did not let this computer in. Unplug the cable, plug it in again and choose " +
                    "\"Always allow from this computer\".",
                _ => "",
            };
            m_WifiNote.style.display = m_WifiNote.text == "" ? DisplayStyle.None : DisplayStyle.Flex;
            m_WifiHelp.style.display = status == WifiStatus.SwitchedOff ? DisplayStyle.Flex : DisplayStyle.None;
        }

        string PhoneName(string id)
        {
            if (m_ShownPhones?.FirstOrDefault(p => p.Id == id) is not { } phone)
                return "";
            var name = phone.Model;
            // Two phones of the same model.
            if (m_ShownPhones.Count(p => p.Model == phone.Model) > 1)
                name += $" (…{id.Substring(Math.Max(0, id.Length - 4))})";
            return $"{name}, {(phone.Route.IsWireless ? "Wi-Fi" : "USB")}";
        }

        void RefreshVideoSettings()
        {
            var device = RemoteHost.Device;
            var video = RemoteSettings.VideoFor(device);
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
            var over = phone == null ? "" : phone.IsWireless ? " over Wi-Fi" : " over USB";
            var (title, detail, action) = RemoteHost.Status switch
            {
                RemoteStatus.AdbMissing => ("Android tools not found", "Install Android Build Support in the Unity Hub.", null),
                RemoteStatus.NoPhone when RemoteSettings.WifiPhones.Length > 0 => ("Looking for your phone", "Turn on its wireless debugging, or connect it by USB.", null),
                RemoteStatus.NoPhone => ("Connect a phone by USB", "Turn on USB debugging in the phone's developer options.", null),
                RemoteStatus.Unauthorized => ("Allow USB debugging", "Confirm the message on the phone.", null),
                RemoteStatus.AppMissing => (phone.Model, "The app Mobile Remote for Unity is not installed.", "Install app"),
                RemoteStatus.AppOutdated => (phone.Model, "The app on the phone is too old for this package.", "Update app"),
                RemoteStatus.PackageOutdated => (phone.Model, "The app on the phone is too new for this package. Update the package in the Package Manager.", null),
                RemoteStatus.InOtherEditor => (phone.Model, $"Another Unity editor uses this phone, with the project \"{phone.OtherProject}\". Close it, or take the phone.", "Use the phone here"),
                RemoteStatus.OpenApp => (phone.Model, $"Ready to connect{over}.", "Open app on phone"),
                RemoteStatus.Connected => (RemoteHost.Device?.Model ?? "Connected", EditorApplication.isPlaying ? "Waiting for video." : $"Connected{over}. Press Play to start.", EditorApplication.isPlaying ? null : "Play"),
                _ => (RemoteHost.Device?.Model ?? "Connected", $"Streaming{over}.", null),
            };
            if (RemoteHost.Installing)
                (detail, action) = ("Installing the app…", null);
            else if (RemoteHost.Status is RemoteStatus.AppMissing or RemoteStatus.AppOutdated)
                detail = RemoteHost.InstallError ?? detail;
            m_Title.text = title;
            m_Detail.text = RemoteHost.Video?.Error ?? detail;
            m_Action.text = action ?? "";
            m_Action.style.display = action == null ? DisplayStyle.None : DisplayStyle.Flex;

            RefreshPhones(phone);
            RefreshConnection(phone);
            RefreshWifi(phone);
            RefreshVideoSettings();
            if (EditorApplication.timeSinceStartup >= m_NextCheck)
            {
                m_NextCheck = EditorApplication.timeSinceStartup + 1;
                RefreshEnvironment();
            }

            RefreshStats();
        }

        void RefreshStats()
        {
            var video = RemoteHost.Video;
            var report = video?.Latency.Report() ?? default;
            if (report.Frames < k_EnoughFrames)
            {
                m_Stats.text = "";
                m_NextStats = 0;
                return;
            }
            if (EditorApplication.timeSinceStartup < m_NextStats)
                return;
            m_NextStats = EditorApplication.timeSinceStartup + k_StatsSeconds;
            m_Stats.text = $"{report.Total:0} ms  ·  {report.Fps:0} fps  ·  {video.Bitrate / 1e6f:0.0} Mbps  ·  {video.Size.x}×{video.Size.y}\n" +
                $"encode {report.Encode:0.0}  {(RemoteHost.Phone is { IsWireless: true } ? "wi-fi" : "usb")} {report.Transport:0.0}  decode {report.Decode:0.0}  display {report.Display:0.0}" +
                (RemoteHost.Sound is { Latency: > 0 } sound ? $"\nsound {sound.Latency:0} ms" : "");
        }

        void OnAction()
        {
            var phone = RemoteHost.Phone;
            switch (RemoteHost.Status)
            {
                case RemoteStatus.AppMissing:
                case RemoteStatus.AppOutdated:
                    RemoteHost.InstallApp();
                    break;
                case RemoteStatus.InOtherEditor:
                    phone.Take();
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
