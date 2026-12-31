using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    enum PhoneStatus { AdbMissing, NoPhone, Unauthorized, AppMissing, Ready }

    /// <summary>
    /// Watches USB phones on a background thread and keeps the tunnel from the app to this editor open.
    /// </summary>
    sealed class PhoneLink : IDisposable
    {
        readonly int m_HostPort;
        readonly string m_Executable;
        readonly Thread m_Thread;
        readonly ManualResetEventSlim m_Stop = new ManualResetEventSlim();
        volatile TcpClient m_Tracker;

        public PhoneLink(int hostPort)
        {
            m_HostPort = hostPort;
            m_Executable = AdbClient.FindExecutable();
            if (m_Executable == null)
            {
                Status = PhoneStatus.AdbMissing;
                return;
            }
            m_Thread = new Thread(Run) { IsBackground = true, Name = "Unity Remote adb" };
            m_Thread.Start();
        }

        public volatile PhoneStatus Status = PhoneStatus.NoPhone;
        public volatile string Model = "";
        public volatile string Serial;
        /// <summary>Version of the app on the phone, or null when it is not installed.</summary>
        public volatile string AppVersion;
        /// <summary>SHA-256 of the app on the phone, or empty.</summary>
        public volatile string AppHash;
        /// <summary>Why the last command to the phone failed, or null.</summary>
        public volatile string Error;

        void Run()
        {
            while (!m_Stop.IsSet)
            {
                try
                {
                    AdbClient.EnsureServer(m_Executable);
                    using var tracker = AdbClient.OpenDeviceTracker();
                    m_Tracker = tracker;
                    while (!m_Stop.IsSet)
                        Update(AdbClient.ReadDevices(tracker.GetStream()));
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or FormatException)
                {
                    if (m_Stop.IsSet)
                        return;
                    Status = PhoneStatus.NoPhone;
                    Serial = null;
                    m_Stop.Wait(1000);
                }
            }
        }

        void Update(List<AdbDevice> devices)
        {
            var ready = devices.Find(d => d.State == AdbDeviceState.Ready);
            if (ready.Serial == null)
            {
                Serial = null;
                Model = "";
                Status = devices.Exists(d => d.State == AdbDeviceState.Unauthorized) ? PhoneStatus.Unauthorized : PhoneStatus.NoPhone;
                return;
            }
            Model = ready.Model;
            Serial = ready.Serial;
            OpenTunnel();
            RefreshApp();
        }

        /// <summary>Lets the app on the phone reach this editor. Blocks; call off the main thread.</summary>
        public void OpenTunnel() => Talk(serial => AdbClient.Reverse(serial, Wire.DeviceSocket, m_HostPort));

        /// <summary>Finds out which app is on the phone. Blocks; call off the main thread.</summary>
        public void RefreshApp() => Talk(serial =>
        {
            const string field = "versionName=";
            var text = AdbClient.Shell(serial, $"dumpsys package {Wire.AppId} | grep {field}");
            var at = text.IndexOf(field, StringComparison.Ordinal);
            // Only for an installed app: without a file, sha256sum would wait for input.
            AppHash = at < 0 ? "" : AdbClient.Shell(serial, $"sha256sum $(pm path --user 0 {Wire.AppId} | cut -d: -f2)").Split(' ')[0].Trim();
            AppVersion = at < 0 ? null : text.Substring(at + field.Length).Split('\n')[0].Trim();
            Status = AppVersion == null ? PhoneStatus.AppMissing : PhoneStatus.Ready;
        });

        /// <summary>
        /// Does something with the current phone, if any. A phone that is unplugged meanwhile is no error: the
        /// tracker reports it, and the heartbeat asks for the tunnel again.
        /// </summary>
        void Talk(Action<string> action)
        {
            if (Serial is not { } serial)
                return;
            try
            {
                action(serial);
                Error = null;
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                Error = e.Message;
            }
        }

        /// <summary>Installs or updates the app for the phone's main user only. Blocks; call off the main thread.</summary>
        public bool InstallApp(string apk, out string error)
        {
            error = null;
            if (Serial is not { } serial)
            {
                error = "No phone connected";
                return false;
            }
            if (!AdbClient.Run(m_Executable, $"-s \"{serial}\" install -r --user 0 \"{apk}\"", 120000, out var output))
            {
                error = output;
                return false;
            }
            RefreshApp();
            return true;
        }

        /// <summary>Blocks; call off the main thread.</summary>
        public void LaunchApp() => Talk(serial => AdbClient.Shell(serial, $"am start --user 0 -n {Wire.AppId}/.MainActivity"));

        void IDisposable.Dispose() => Dispose(false);

        /// <param name="closeTunnel">False when this editor will use the tunnel again, after a script reload.</param>
        public void Dispose(bool closeTunnel)
        {
            m_Stop.Set();
            m_Tracker?.Dispose();
            m_Thread?.Join(500);
            if (closeTunnel)
                Talk(serial => AdbClient.RemoveReverse(serial, Wire.DeviceSocket));
        }
    }
}
