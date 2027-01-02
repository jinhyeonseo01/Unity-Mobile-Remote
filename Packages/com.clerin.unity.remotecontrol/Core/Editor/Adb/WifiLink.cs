using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    enum WifiStatus { Off, Searching, Connected, AndroidTooOld, SwitchedOff, NotFound, Refused }

    /// <summary>
    /// Keeps adb connected over Wi-Fi to the phones that the user chose for it, and to no others. Phones with wireless
    /// debugging announce themselves on the network under a name that contains their serial number, so neither a new
    /// address nor a new port matters. What happens with the connection is up to <see cref="PhoneLink"/>.
    /// </summary>
    sealed class WifiLink : IDisposable
    {
        const int k_CheckMs = 3000;
        const int k_SearchingCheckMs = 500;
        const int k_AnswerMs = 1500;
        /// <summary>adb itself goes on trying for longer, and the phone is listed when that succeeds.</summary>
        const int k_ConnectMs = 5000;
        /// <summary>Wireless debugging came with Android 11.</summary>
        const int k_FirstApiLevel = 30;

        readonly AdbClient m_Adb;
        readonly Func<IReadOnlyList<PhoneRoute>> m_Routes;
        readonly Thread m_Thread;
        readonly AutoResetEvent m_Wake = new AutoResetEvent(true);
        readonly ConcurrentQueue<string> m_Left = new ConcurrentQueue<string>();
        readonly ConcurrentDictionary<string, WifiStatus> m_Status = new ConcurrentDictionary<string, WifiStatus>();
        volatile string[] m_Phones;
        volatile TcpClient m_Connecting;
        volatile bool m_Stopped;

        /// <param name="routes">What adb lists now. Called on another thread.</param>
        /// <param name="phones">Serial numbers of the phones to use over Wi-Fi.</param>
        public WifiLink(AdbClient adb, Func<IReadOnlyList<PhoneRoute>> routes, IEnumerable<string> phones)
        {
            m_Adb = adb;
            m_Routes = routes;
            m_Phones = phones.ToArray();
            m_Thread = new Thread(Run) { IsBackground = true, Name = "Mobile Remote Wi-Fi" };
            m_Thread.Start();
        }

        public WifiStatus Status(string phone) =>
            phone == null || !m_Phones.Contains(phone) ? WifiStatus.Off : m_Status.TryGetValue(phone, out var status) ? status : WifiStatus.Searching;

        /// <summary>Starts or stops using a phone over Wi-Fi. Call from one thread only.</summary>
        public void Use(string phone, bool use)
        {
            m_Status.TryRemove(phone, out _);
            m_Phones = m_Phones.Where(p => p != phone).Concat(use ? new[] { phone } : Array.Empty<string>()).ToArray();
            if (!use)
                m_Left.Enqueue(phone);
            m_Wake.Set();
        }

        /// <summary>Looks for the phones now, whatever came out of it the last time.</summary>
        public void RefreshDevices()
        {
            foreach (var phone in m_Phones)
                if (Status(phone) != WifiStatus.Connected)
                    m_Status.TryRemove(phone, out _);
            m_Wake.Set();
        }

        void Run()
        {
            while (true)
            {
                var phones = m_Phones;
                // Nobody uses this until it is switched on for a phone.
                m_Wake.WaitOne(phones.Length == 0 ? Timeout.Infinite : phones.Any(p => Status(p) == WifiStatus.Searching) ? k_SearchingCheckMs : k_CheckMs);
                try
                {
                    while (!m_Stopped && m_Left.TryDequeue(out var phone))
                        if (!m_Phones.Contains(phone))
                            foreach (var route in WirelessRoutes(phone))
                                m_Adb.Ask("host:disconnect:" + route.Serial, k_AnswerMs);
                    foreach (var phone in m_Phones)
                    {
                        if (m_Stopped)
                            return;
                        m_Status[phone] = Check(phone);
                    }
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
                {
                    // adb is not there or was just busy. PhoneLink starts it again.
                }
                if (m_Stopped)
                    return;
            }
        }

        static string NameStart(string phone) => $"adb-{phone}-";

        List<PhoneRoute> WirelessRoutes(string phone) =>
            m_Routes().Where(r => r.IsWireless && (r.PhoneId == phone || r.Serial.StartsWith(NameStart(phone)))).ToList();

        WifiStatus Check(string phone)
        {
            var wireless = WirelessRoutes(phone);
            if (wireless.Exists(r => r.Answers))
                return WifiStatus.Connected;
            if (wireless.Exists(r => !r.HasFailed))
                return WifiStatus.Searching;

            // Over the cable the phone can tell what is missing.
            var cable = m_Routes().FirstOrDefault(r => !r.IsWireless && r.Answers && r.PhoneId == phone);
            if (cable != null)
            {
                var facts = m_Adb.Shell(cable.Serial, "getprop ro.build.version.sdk; settings get global adb_wifi_enabled", k_AnswerMs).Split('\n');
                if (int.TryParse(facts[0], out var api) && api < k_FirstApiLevel)
                    return WifiStatus.AndroidTooOld;
                if (facts.Length > 1 && facts[1].Trim() != "1")
                    return WifiStatus.SwitchedOff;
            }

            var name = m_Adb.WirelessPhones().Find(n => n.StartsWith(NameStart(phone)));
            if (name == null)
                return WifiStatus.NotFound;
            string answer;
            try
            {
                answer = m_Adb.Ask("host:connect:" + name, k_ConnectMs, client => m_Connecting = client);
            }
            catch (IOException)
            {
                // The network still knows the name of a phone that has left.
                return WifiStatus.NotFound;
            }
            if (answer.StartsWith("connected"))
                return WifiStatus.Searching;
            // adb holds on to a connection that died, and would not open another one beside it.
            if (answer.StartsWith("already"))
            {
                m_Adb.Ask("host:disconnect:" + name, k_AnswerMs);
                return WifiStatus.Searching;
            }
            return cable != null ? WifiStatus.Refused : WifiStatus.NotFound;
        }

        /// <summary>Leaves the connections open, also for the next time the editor starts.</summary>
        public void Dispose()
        {
            m_Stopped = true;
            m_Wake.Set();
            // A script reload should not wait for a phone that is not there.
            m_Connecting?.Dispose();
            m_Thread.Join(500);
        }
    }
}
