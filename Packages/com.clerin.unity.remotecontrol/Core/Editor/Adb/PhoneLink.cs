using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    enum PhoneStatus { AdbMissing, NoPhone, Unauthorized, AppMissing, AppOutdated, Ready }

    /// <summary>
    /// Watches USB phones on a background thread and keeps the tunnel from the app to this editor open.
    /// </summary>
    sealed class PhoneLink : IDisposable
    {
        readonly int m_HostPort;
        readonly string m_Executable;
        readonly Thread m_Thread;
        readonly ManualResetEventSlim m_Stop = new ManualResetEventSlim();
        TcpClient m_Tracker;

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

        public void OpenTunnel()
        {
            var serial = Serial;
            if (serial == null)
                return;
            try
            {
                AdbClient.Reverse(serial, Wire.DeviceSocket, m_HostPort);
                Error = null;
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                Error = e.Message;
            }
        }

        public void RefreshApp()
        {
            var serial = Serial;
            if (serial == null)
                return;
            try
            {
                var text = AdbClient.Shell(serial, $"dumpsys package {Wire.AppId} | grep versionName=");
                var at = text.IndexOf("versionName=", StringComparison.Ordinal);
                AppVersion = at < 0 ? null : text.Substring(at + 12).Split('\n')[0].Trim();
                Status = AppVersion == null ? PhoneStatus.AppMissing : PhoneStatus.Ready;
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
            var serial = Serial;
            if (serial == null)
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

        public void LaunchApp()
        {
            var serial = Serial;
            if (serial != null)
                AdbClient.Shell(serial, $"am start --user 0 -n {Wire.AppId}/.MainActivity");
        }

        public void Dispose() => Dispose(false);

        public void Dispose(bool closeTunnel)
        {
            m_Stop.Set();
            m_Tracker?.Dispose();
            m_Thread?.Join(500);
            var serial = Serial;
            if (!closeTunnel || serial == null)
                return;
            try
            {
                AdbClient.RemoveReverse(serial, Wire.DeviceSocket);
            }
            catch (Exception e) when (e is IOException or SocketException) { }
        }
    }
}
