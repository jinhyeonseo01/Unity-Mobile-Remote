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

        Label m_Title, m_Detail, m_Stats;
        Button m_Action;
        PhoneSection m_Phones;
        ConnectionSection m_Connection;
        WifiSection m_Wifi;
        EnvironmentSection m_Environment;
        VideoSection m_Video;
        ProfileSection m_Profiles;
        double m_NextStats;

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
            m_Title = Ui.Text();
            m_Title.style.fontSize = 15;
            m_Title.style.unityFontStyleAndWeight = FontStyle.Bold;
            m_Action = Ui.WideButton("", OnAction);
            m_Action.style.height = 32;
            m_Action.style.marginTop = 10;
            root.Add(m_Title);
            root.Add(m_Detail = Ui.Text(marginTop: 4));
            root.Add(m_Phones = new PhoneSection());
            root.Add(m_Action);
            root.Add(m_Connection = new ConnectionSection());
            root.Add(m_Wifi = new WifiSection());
            root.Add(m_Stats = Ui.Text(marginTop: 10));
            root.Add(m_Environment = new EnvironmentSection());
            root.Add(m_Video = new VideoSection());
            var frame = Ui.Setting("Camera and corners", "Show where the phone's camera and round corners cover the game. Only in the Device Simulator, not in the game itself.",
                RemoteSettings.CameraAndCorners, v => RemoteSettings.CameraAndCorners = v);
            frame.Show(RemoteSettings.View == RemoteView.DeviceSimulator);
            root.Add(Ui.Setting("Show phone in", "The Device Simulator also gives the game the phone's safe area, orientation, model and language. " +
                "The Game view only takes its resolution.", RemoteSettings.View, v =>
                {
                    RemoteSettings.View = v;
                    frame.Show(v == RemoteView.DeviceSimulator);
                }));
            root.Add(frame);
            root.Add(m_Profiles = new ProfileSection());
            root.Add(Ui.Setting("Play sound on", "Where the game is heard while it plays on the phone. Without a phone, always on the computer.",
                RemoteSettings.Sound, v => RemoteSettings.Sound = v));
            root.Add(Ui.Setting("Phone sensors", "Motion, magnetic field, light, proximity, air pressure, hinge angle, orientation, compass and location, as far as the phone has them.",
                RemoteSettings.Sensors, v => RemoteSettings.Sensors = v));
            root.Add(Ui.Setting("Pause with app", "Leaving the app on the phone pauses the game and calls OnApplicationPause, like on Android.",
                RemoteSettings.PauseWithApp, v => RemoteSettings.PauseWithApp = v));
            root.Add(Ui.Setting("Android quality level", "Play with the quality level Android builds start with. Applies from the next Play.",
                RemoteSettings.MatchQuality, v => RemoteSettings.MatchQuality = v));
            root.schedule.Execute(Refresh).Every(250);
            Refresh();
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
            var app = RemoteHost.App;
            if (app is { IsInstalling: true })
                (detail, action) = ("Installing the app…", null);
            else if (RemoteHost.Status is RemoteStatus.AppMissing or RemoteStatus.AppOutdated)
                detail = app?.Error ?? detail;
            m_Title.text = title;
            m_Detail.text = RemoteHost.Video?.Error ?? detail;
            m_Action.text = action ?? "";
            m_Action.Show(action != null);

            m_Phones.Refresh(phone);
            m_Connection.Refresh(phone);
            m_Wifi.Refresh(phone);
            m_Environment.Refresh();
            m_Video.Refresh();
            m_Profiles.Refresh();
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
                    RemoteHost.App?.Install();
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
