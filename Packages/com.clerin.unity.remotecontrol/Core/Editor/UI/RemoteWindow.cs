using System.IO;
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
        Label m_Title, m_Detail, m_Stats;
        Button m_Action;
        Task m_Install;
        string m_InstallError;

        [MenuItem("Window/Unity Remote")]
        static void Open() => GetWindow<RemoteWindow>("Unity Remote").minSize = new Vector2(260, 180);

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
            var root = rootVisualElement;
            root.style.paddingLeft = root.style.paddingRight = root.style.paddingTop = 12;
            m_Title = new Label { style = { fontSize = 15, unityFontStyleAndWeight = FontStyle.Bold, whiteSpace = WhiteSpace.Normal } };
            m_Detail = new Label { style = { marginTop = 4, whiteSpace = WhiteSpace.Normal } };
            m_Action = new Button(OnAction) { style = { height = 32, marginTop = 10, marginLeft = 0, marginRight = 0 } };
            m_Stats = new Label { style = { marginTop = 10, whiteSpace = WhiteSpace.Normal } };
            var quality = new EnumField("Video quality", RemoteSettings.Quality) { style = { marginTop = 12 } };
            quality.RegisterValueChangedCallback(e => RemoteSettings.Quality = (VideoQuality)e.newValue);
            var match = new Toggle("Match phone resolution") { value = RemoteSettings.MatchResolution };
            match.RegisterValueChangedCallback(e => RemoteSettings.MatchResolution = e.newValue);
            root.Add(m_Title);
            root.Add(m_Detail);
            root.Add(m_Action);
            root.Add(m_Stats);
            root.Add(quality);
            root.Add(match);
            root.schedule.Execute(Refresh).Every(250);
            Refresh();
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
