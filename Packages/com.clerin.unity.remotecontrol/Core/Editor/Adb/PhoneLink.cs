using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    enum PhoneStatus { AdbMissing, NoPhone, Unauthorized, AppMissing, InOtherEditor, Ready }

    /// <summary>
    /// Finds the phones, decides which one is used and how it is reached, and keeps the tunnel from its app to this
    /// editor open. One thread waits for changes of adb's list; another one does everything that follows from them.
    /// </summary>
    sealed class PhoneLink : IDisposable
    {
        const int k_CheckMs = 3000;
        const int k_DoubtfulCheckMs = 300;
        /// <summary>A phone on a cable answers within 50 ms, over Wi-Fi within 200 ms.</summary>
        const int k_AnswerMs = 1500;
        /// <summary>An editor that was there and is silent now reloads its scripts and comes back.</summary>
        const int k_ReloadMs = 60000;
        /// <summary>After adb was restarted, the editor that had the phone opens its tunnel again well within this time.</summary>
        const int k_ReopenMs = 6000;

        readonly AdbClient m_Adb;
        readonly int m_HostPort;
        readonly string m_Executable;
        readonly Func<bool> m_InUse;
        readonly Action m_Moved;
        readonly Thread m_Tracking, m_Working;
        readonly ManualResetEventSlim m_Stop = new ManualResetEventSlim();
        readonly AutoResetEvent m_Wake = new AutoResetEvent(false);
        volatile TcpClient m_Tracker;
        volatile List<AdbDevice> m_Listed = new List<AdbDevice>();
        volatile string m_Chosen;
        volatile bool m_ChosenNow, m_TakeNow;

        /// <summary>Only for the working thread.</summary>
        readonly PhoneList m_List = new PhoneList();

        /// <summary>The other editor that has the current phone, or 0, and when it last had it. Only for the working thread.</summary>
        int m_OtherPort;
        int m_OtherSeen;

        /// <summary>Guards the facts about the current phone, which must all be about the same one.</summary>
        readonly object m_Lock = new object();
        volatile PhoneRoute m_Route;
        string m_AppPath = "";

        /// <param name="chosen">The phone that the user once chose, or null.</param>
        /// <param name="current">The phone used before a script reload, or null.</param>
        /// <param name="inUse">Whether the app is connected. Called on another thread.</param>
        /// <param name="moved">Ends the app's connection: it has to come back through the new tunnel. Called on another thread.</param>
        public PhoneLink(AdbClient adb, string executable, int hostPort, string chosen, string current, Func<bool> inUse, Action moved)
        {
            m_Adb = adb;
            m_Executable = executable;
            m_HostPort = hostPort;
            m_Chosen = chosen;
            Id = current;
            m_InUse = inUse;
            m_Moved = moved;
            if (m_Executable == null)
            {
                Status = PhoneStatus.AdbMissing;
                return;
            }
            m_Tracking = new Thread(Track) { IsBackground = true, Name = "Mobile Remote adb list" };
            m_Working = new Thread(Work) { IsBackground = true, Name = "Mobile Remote adb" };
            m_Tracking.Start();
            m_Working.Start();
        }

        public volatile PhoneStatus Status = PhoneStatus.NoPhone;
        /// <summary>The current phone, or the last one while there is none.</summary>
        public volatile string Id;
        public volatile string Model = "";
        /// <summary>Whether the current phone is reached over Wi-Fi.</summary>
        public volatile bool IsWireless;
        /// <summary>Version of the app on the phone, or null when it is not installed.</summary>
        public volatile string AppVersion;
        /// <summary>The project open in another editor that has the current phone, or null.</summary>
        public volatile string OtherProject;
        /// <summary>SHA-256 of the app on the phone, or empty.</summary>
        public volatile string AppHash;
        /// <summary>Why the last command to the phone failed, or null.</summary>
        public volatile string Error;
        /// <summary>Every phone that answers now; a new list for every change.</summary>
        public volatile IReadOnlyList<Phone> Phones = Array.Empty<Phone>();
        /// <summary>Every connection that adb lists, answering or not; a new list for every change.</summary>
        public volatile IReadOnlyList<PhoneRoute> Routes = Array.Empty<PhoneRoute>();
        /// <summary>A phone waits for its owner to allow this computer.</summary>
        public volatile bool HasUnauthorized;

        /// <summary>Changes to another phone, also while the game plays on the current one.</summary>
        public void Choose(string id)
        {
            m_Chosen = id;
            m_ChosenNow = true;
            m_Wake.Set();
        }

        /// <summary>Takes the current phone from the other editor that has it.</summary>
        public void Take()
        {
            m_TakeNow = true;
            m_Wake.Set();
        }

        /// <summary>Looks at the phones now rather than in a few seconds.</summary>
        public void Check() => m_Wake.Set();

        /// <summary>
        /// Looks for phones again as if the editor had just started, also for those that adb gave up on, and for the
        /// app. Blocks; call off the main thread.
        /// </summary>
        public void RefreshDevices()
        {
            try
            {
                m_Adb.Ask("host:reconnect-offline", k_AnswerMs);
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // The thread that tracks the list starts adb again.
            }
            RefreshApp();
            Check();
        }

        /// <summary>Starts to measure the way to the current phone. Null without one.</summary>
        /// <param name="bitrate">What the video needs, in bits per second.</param>
        public LinkTest StartTest(int bitrate, int fps) => m_Route is { } route ? new LinkTest(m_Adb, route, bitrate, fps) : null;

        void Track()
        {
            while (!m_Stop.IsSet)
            {
                try
                {
                    AdbClient.EnsureServer(m_Adb, m_Executable);
                    using var tracker = m_Adb.OpenDeviceTracker();
                    m_Tracker = tracker;
                    while (!m_Stop.IsSet)
                        Listed(AdbClient.ReadDevices(tracker.GetStream()));
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or FormatException)
                {
                    if (m_Stop.IsSet)
                        return;
                    // No adb, no phones, whatever it said last.
                    Listed(new List<AdbDevice>());
                    m_Stop.Wait(1000);
                }
            }
        }

        void Listed(List<AdbDevice> devices)
        {
            m_Listed = devices;
            m_Wake.Set();
        }

        void Work()
        {
            while (true)
            {
                m_Wake.WaitOne(m_List.Routes.Any(r => r.IsDoubtful) ? k_DoubtfulCheckMs : k_CheckMs);
                if (m_Stop.IsSet)
                    return;
                var listed = m_Listed;
                m_List.Update(listed);
                Routes = m_List.Routes;
                HasUnauthorized = m_List.HasUnauthorized;
                Select();
                foreach (var route in m_List.Routes)
                {
                    // The app says itself that it is alive, and its picture should not wait for our questions.
                    if (route == m_Route && m_InUse())
                        continue;
                    var answered = route.Answers;
                    Ask(route);
                    // A phone on a cable should not wait for another one that does not answer.
                    if (route.Answers != answered)
                        Select();
                    if (m_Stop.IsSet || listed != m_Listed)
                        break;
                }
                if (m_Stop.IsSet)
                    return;
                // Also of phones that were out of reach when this editor changed to another one.
                foreach (var phone in Phones)
                    if (phone.Id != Id)
                        CloseTunnel(phone.Route);
                // Unity's Android tools may have removed the tunnel, and the user may have removed the app.
                // Not while the phone is silent: that would only delay noticing that it is gone.
                if (m_Route is { IsDoubtful: false } && !m_InUse())
                    Talk(route =>
                    {
                        OpenTunnel(route);
                        if (FindAppPath(route.Serial) != m_AppPath)
                            RefreshApp();
                    });
            }
        }

        void Ask(PhoneRoute route)
        {
            try
            {
                var serial = m_Adb.Shell(route.Serial, "getprop ro.serialno", k_AnswerMs).Trim();
                // Over a cable, adb's own name is the serial number, and emulators all have the same one.
                route.Answered(route.IsWireless && serial != "" ? serial : route.Serial);
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                route.Missed();
            }
        }

        /// <summary>Brings the current phone in line with the phones there are.</summary>
        void Select()
        {
            var phones = m_List.Phones(m_Route);
            Phones = phones;
            var chosenNow = m_ChosenNow;
            m_ChosenNow = false;
            var next = PhoneList.Select(phones, m_Chosen, Id, m_InUse() && !chosenNow);
            if (next == null)
            {
                m_TakeNow = false;
                lock (m_Lock)
                {
                    m_Route = null;
                    Model = "";
                    Status = HasUnauthorized ? PhoneStatus.Unauthorized : PhoneStatus.NoPhone;
                }
                return;
            }
            if (next.Route == m_Route)
                return;
            var old = m_Route;
            var samePhone = next.Id == Id;
            try
            {
                var app = FindApp(next.Route.Serial);
                // The phone that is left first, so that its app cannot come back.
                if (!samePhone)
                {
                    CloseTunnel(old);
                    m_OtherPort = 0;
                }
                OpenTunnel(next.Route);
                lock (m_Lock)
                {
                    m_Route = next.Route;
                    Id = next.Id;
                    Model = next.Model;
                    IsWireless = next.Route.IsWireless;
                    SetApp(app);
                    Error = null;
                }
                // A phone that was only away for a moment may be connected again already, and rightly so.
                if (!samePhone || old != null)
                    m_Moved();
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                Error = e.Message;
                next.Route.Missed();
                m_ChosenNow |= chosenNow;
            }
        }

        void CloseTunnel(PhoneRoute route)
        {
            if (route is not { MayHaveTunnel: true })
                return;
            try
            {
                m_Adb.RemoveReverse(route.Serial, Wire.DeviceSocket, m_HostPort);
                route.MayHaveTunnel = false;
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                // Tried again when it answers.
            }
        }

        /// <summary>Lets the app on the phone reach this editor, unless another one has the phone.</summary>
        void OpenTunnel(PhoneRoute route)
        {
            var take = m_TakeNow;
            m_TakeNow = false;
            var port = m_Adb.FindReverse(route.Serial, Wire.DeviceSocket);
            if (port != m_HostPort)
            {
                if (!take && IsTaken(port))
                {
                    SetStatus();
                    return;
                }
                m_Adb.Reverse(route.Serial, Wire.DeviceSocket, m_HostPort);
                route.MayHaveTunnel = true;
                // Only now, so that the app comes here when it loses the other editor.
                if (take && port != 0)
                    OtherEditor.TakePhone(port);
            }
            m_OtherPort = 0;
            OtherProject = null;
            SetStatus();
        }

        /// <summary>Whether another editor has the phone, or had it a moment ago and will come back.</summary>
        /// <param name="port">Where the tunnel leads to, or 0.</param>
        bool IsTaken(int port)
        {
            var now = Environment.TickCount;
            if (port != 0 && OtherEditor.Find(port) is { } project)
            {
                m_OtherPort = port;
                m_OtherSeen = now;
                OtherProject = project;
                return true;
            }
            // Left behind by an editor that crashed.
            if (m_OtherPort == 0)
                return false;
            return port != 0 ? now - m_OtherSeen < k_ReloadMs : now - m_OtherSeen < k_ReopenMs && OtherEditor.Find(m_OtherPort) != null;
        }

        /// <summary>Finds out which app is on the phone. Blocks; call off the main thread.</summary>
        public void RefreshApp() => Talk(route =>
        {
            var app = FindApp(route.Serial);
            lock (m_Lock)
                if (route == m_Route)
                    SetApp(app);
        });

        void SetApp((string Path, string Version, string Hash) app)
        {
            m_AppPath = app.Path;
            AppVersion = app.Version;
            AppHash = app.Hash;
            SetStatus();
        }

        /// <summary>Only while there is a phone, or about to be.</summary>
        void SetStatus()
        {
            lock (m_Lock)
                Status = AppVersion == null ? PhoneStatus.AppMissing : OtherProject != null ? PhoneStatus.InOtherEditor : PhoneStatus.Ready;
        }

        (string Path, string Version, string Hash) FindApp(string serial)
        {
            const string field = "versionName=";
            var path = FindAppPath(serial);
            if (path == "")
                return ("", null, "");
            var text = m_Adb.Shell(serial, $"dumpsys package {Wire.AppId} | grep {field}");
            var at = text.IndexOf(field, StringComparison.Ordinal);
            return (path, at < 0 ? "" : text.Substring(at + field.Length).Split('\n')[0].Trim(),
                m_Adb.Shell(serial, $"sha256sum {path}").Split(' ')[0].Trim());
        }

        /// <summary>The app's file, or empty when it is not installed. Every installation gets a new name.</summary>
        string FindAppPath(string serial)
        {
            const string field = "package:";
            var line = m_Adb.Shell(serial, $"pm path --user 0 {Wire.AppId}").Split('\n')[0].Trim();
            return line.StartsWith(field) ? line.Substring(field.Length) : "";
        }

        /// <summary>
        /// Does something with the current phone, if any. A phone that is unplugged meanwhile is no error: it stops
        /// being listed or stops answering, and the tunnel is opened again when it is back.
        /// </summary>
        void Talk(Action<PhoneRoute> action)
        {
            if (m_Route is not { } route)
                return;
            try
            {
                action(route);
                Error = null;
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                Error = e.Message;
            }
        }

        /// <summary>Installs or updates the app for the phone's main user only and opens it. Blocks; call off the main thread.</summary>
        public bool InstallApp(string apk, out string error)
        {
            error = null;
            // The same one until the end, whichever phone is current by then.
            if (m_Route is not { } route)
            {
                error = "No phone connected";
                return false;
            }
            if (!AdbClient.Run(m_Executable, $"-s \"{route.Serial}\" install -r --user 0 \"{apk}\"", 120000, out var output))
            {
                error = output;
                return false;
            }
            RefreshApp();
            if (route == m_Route)
                LaunchApp();
            return true;
        }

        /// <summary>Blocks; call off the main thread.</summary>
        public void LaunchApp() => Talk(route => m_Adb.Shell(route.Serial, $"am start --user 0 -n {Wire.AppId}/.MainActivity"));

        /// <summary>Shows the phone's developer options on its display. Blocks; call off the main thread.</summary>
        public void ShowDeveloperOptions() =>
            Talk(route => m_Adb.Shell(route.Serial, "am start --user 0 -a android.settings.APPLICATION_DEVELOPMENT_SETTINGS"));

        void IDisposable.Dispose() => Dispose(false);

        /// <param name="closeTunnel">False when this editor will use the tunnel again, after a script reload.</param>
        public void Dispose(bool closeTunnel)
        {
            m_Stop.Set();
            m_Wake.Set();
            m_Tracker?.Dispose();
            m_Tracking?.Join(500);
            m_Working?.Join(500);
            if (closeTunnel)
                Talk(route => m_Adb.RemoveReverse(route.Serial, Wire.DeviceSocket, m_HostPort));
        }
    }
}
