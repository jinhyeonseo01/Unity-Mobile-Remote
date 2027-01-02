using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NUnit.Framework;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>Phones that come, go, and leave something behind, on a stand-in for the adb server.</summary>
    sealed class PhoneLinkTests
    {
        const int k_Port = 50123;
        const string k_Wifi = "192.168.0.7:5555";

        FakeAdb m_Adb;
        PhoneLink m_Link;
        WifiLink m_WifiLink;
        volatile bool m_InUse;
        int m_Moves;

        [SetUp]
        public void SetUp()
        {
            m_Adb = new FakeAdb();
            m_InUse = false;
            m_Moves = 0;
        }

        [TearDown]
        public void TearDown()
        {
            m_WifiLink?.Dispose();
            m_WifiLink = null;
            m_Link?.Dispose(false);
            m_Link = null;
            m_Adb.Dispose();
        }

        void Start(string chosen = null, string current = null) =>
            m_Link = new PhoneLink(new AdbClient(m_Adb.Port), "adb", k_Port, chosen, current, () => m_InUse, () => Interlocked.Increment(ref m_Moves));

        void StartWifi(params string[] phones)
        {
            Start();
            m_WifiLink = new WifiLink(new AdbClient(m_Adb.Port), () => m_Link.Routes, phones);
        }

        void WifiIs(WifiStatus status, string phone = "A") =>
            Eventually(() => m_WifiLink.Status(phone) == status, $"Expected {status}, was {m_WifiLink.Status(phone)}", 12);

        static void Eventually(Func<bool> condition, string what, int seconds = 8)
        {
            for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; Thread.Sleep(10))
                if (condition())
                    return;
            Assert.Fail(what);
        }

        string Shown => string.Join(" ", m_Link.Phones.Select(p => p.Id + (p.Route.IsWireless ? "~" : "")).OrderBy(s => s));

        void Shows(string phones) => Eventually(() => Shown == phones, $"Expected {phones}");
        void Uses(string id, bool wireless = false) =>
            Eventually(() => m_Link.Status == PhoneStatus.Ready && m_Link.Id == id && m_Link.IsWireless == wireless && m_Adb.Tunnel(id) == k_Port, $"Expected to use {id}");

        [Test]
        public void TheSamePhoneIsListedOnceAndUsesTheCable()
        {
            m_Adb.Plug(k_Wifi, "A");
            m_Adb.Plug("adb-A-x1._adb-tls-connect._tcp", "A");
            Start();
            Uses("A", true);
            Shows("A~");
            m_Adb.Plug("A", "A");
            Uses("A");
            Shows("A");
            m_Adb.Unplug("A");
            Uses("A", true);
            Shows("A~");
        }

        [Test]
        public void PhoneThatLeftTheWifiDisappearsAlthoughAdbListsIt()
        {
            m_Adb.Plug(k_Wifi, "A");
            Start();
            Uses("A", true);
            m_Adb.Silence(k_Wifi, true);
            Shows("");
            Assert.AreEqual(PhoneStatus.NoPhone, m_Link.Status);
            m_Adb.Silence(k_Wifi, false);
            Uses("A", true);
        }

        [Test]
        public void DeadWifiDoesNotHoldUpTheCable()
        {
            m_Adb.Plug(k_Wifi, "A");
            m_Adb.Silence(k_Wifi, true);
            Start();
            m_Adb.Plug("B", "B");
            Uses("B");
            Shows("B");
        }

        [Test]
        public void PluggingInAgainLeavesNothingBehind()
        {
            Start();
            for (var i = 0; i < 20; i++)
            {
                m_Adb.Plug("A", "A");
                if (i % 2 == 0)
                    Uses("A");
                m_Adb.Unplug("A");
            }
            Shows("");
            m_Adb.Plug("A", "A");
            Uses("A");
            Shows("A");
        }

        [Test]
        public void ReturningPhoneKeepsItsNewConnection()
        {
            m_Adb.Plug("A", "A");
            Start();
            Uses("A");
            Assert.AreEqual(1, m_Moves);
            m_Adb.Unplug("A");
            Shows("");
            m_Adb.Plug("A", "A");
            Uses("A");
            Assert.AreEqual(1, m_Moves, "The app may be back before this editor has looked at the phone");
        }

        [Test]
        public void OfflinePhonesAreNotListed()
        {
            m_Adb.Plug("A", "A", "offline");
            m_Adb.Plug("B", "B", "unauthorized");
            Start();
            Eventually(() => m_Link.Status == PhoneStatus.Unauthorized, "Expected the unauthorized phone");
            Shows("");
            m_Adb.Plug("C", "C");
            Uses("C");
            Shows("C");
            Assert.IsTrue(m_Link.HasUnauthorized);
        }

        [Test]
        public void WithoutAdbThereAreNoPhones()
        {
            m_Adb.Plug("A", "A");
            Start();
            Uses("A");
            m_Adb.Dispose();
            Shows("");
            Eventually(() => m_Link.Status == PhoneStatus.NoPhone, "Expected no phone");
        }

        [Test]
        public void PhoneInUseStaysUntilAnotherOneIsChosen()
        {
            m_Adb.Plug("A", "A");
            Start(chosen: "B");
            Uses("A");
            m_InUse = true;
            m_Adb.Plug("B", "B");
            Shows("A B");
            Assert.AreEqual("A", m_Link.Id);
            m_Link.Choose("B");
            Uses("B");
            Assert.AreEqual(0, m_Adb.Tunnel("A"), "The app on the old phone must not come back");
            Assert.AreEqual(2, m_Moves);
        }

        [Test]
        public void PhoneThatWasAwayDuringTheChangeLosesItsTunnel()
        {
            m_Adb.Plug(k_Wifi, "A");
            m_Adb.Plug("B", "B");
            Start(chosen: "A");
            Uses("A", true);
            m_Adb.Silence(k_Wifi, true);
            m_Link.Choose("B");
            Uses("B");
            Assert.AreEqual(k_Port, m_Adb.Tunnel("A"));
            m_Adb.Silence(k_Wifi, false);
            Eventually(() => m_Adb.Tunnel("A") == 0, "Expected the old tunnel to be closed");
            Assert.AreEqual("B", m_Link.Id);
        }

        [Test]
        public void TunnelOfAnotherEditorIsLeftAlone()
        {
            m_Adb.Plug("A", "A");
            m_Adb.Plug("B", "B");
            m_Adb.SetTunnel("B", 40000);
            Start(chosen: "A");
            Uses("A");
            Shows("A B");
            Thread.Sleep(300);
            Assert.AreEqual(40000, m_Adb.Tunnel("B"));
        }

        [Test]
        public void ChosenPhoneIsPreferredAndMissingOnesAreReplaced()
        {
            List<Phone> Phones(params string[] ids) =>
                ids.Select(id => new Phone(id, new PhoneRoute(new AdbDevice(id, "", AdbDeviceState.Ready, "1")))).ToList();
            Assert.AreEqual("B", PhoneList.Select(Phones("A", "B"), "B", "A", false).Id);
            Assert.AreEqual("A", PhoneList.Select(Phones("A", "B"), "B", "A", true).Id);
            Assert.AreEqual("B", PhoneList.Select(Phones("A", "B"), "C", "B", false).Id);
            Assert.AreEqual("A", PhoneList.Select(Phones("A", "B"), "C", "D", true).Id);
            Assert.IsNull(PhoneList.Select(Phones(), "A", "A", true));
        }

        [Test]
        public void WifiTakesOverWhenTheCableIsUnplugged()
        {
            m_Adb.Plug("A", "A");
            m_Adb.Announce("A");
            StartWifi();
            Uses("A");
            m_WifiLink.Use("A", true);
            WifiIs(WifiStatus.Connected);
            Shows("A");
            m_Adb.Unplug("A");
            Uses("A", true);
            m_Adb.Plug("A", "A");
            Uses("A");
        }

        [Test]
        public void OnlyChosenPhonesAreConnectedOverWifi()
        {
            m_Adb.Announce("A");
            m_Adb.Announce("B");
            StartWifi();
            Thread.Sleep(700);
            Assert.AreEqual(0, m_Adb.NetworkRequests, "Nobody asked for Wi-Fi");
            m_WifiLink.Use("A", true);
            Uses("A", true);
            Shows("A~");
            Assert.AreEqual(WifiStatus.Off, m_WifiLink.Status("B"));
            m_WifiLink.Use("A", false);
            Shows("");
            Assert.AreEqual(WifiStatus.Off, m_WifiLink.Status("A"));
        }

        [Test]
        public void PhoneIsConnectedOnceWirelessDebuggingIsOn()
        {
            m_Adb.Plug("A", "A");
            m_Adb.WirelessDebugging = false;
            StartWifi("A");
            WifiIs(WifiStatus.SwitchedOff);
            m_Adb.WirelessDebugging = true;
            WifiIs(WifiStatus.NotFound);
            m_Adb.Announce("A");
            WifiIs(WifiStatus.Connected);
        }

        [Test]
        public void ReasonsAgainstWifiAreTold()
        {
            m_Adb.Plug("A", "A");
            m_Adb.Announce("A");
            m_Adb.Refuses = true;
            StartWifi("A", "B");
            WifiIs(WifiStatus.Refused);
            WifiIs(WifiStatus.NotFound, "B");
            m_Adb.ApiLevel = 29;
            WifiIs(WifiStatus.AndroidTooOld);
        }

        [Test]
        public void DeadWifiConnectionIsReplaced()
        {
            m_Adb.Announce("A");
            StartWifi("A");
            Uses("A", true);
            m_Adb.Silence(FakeAdb.NetworkName("A"), true);
            // Takes two unanswered checks, which is up to 6.5 seconds.
            Eventually(() => Shown == "", "Expected no phone", 15);
            // Silent is the old connection, not the phone.
            Eventually(() => Shown == "A~" && m_Link.Status == PhoneStatus.Ready, "Expected a new connection", 15);
        }

        [Test]
        public void StoppingDoesNotWaitForAPhoneThatIsGone()
        {
            m_Adb.Announce("A");
            m_Adb.Hangs = true;
            StartWifi("A");
            Eventually(() => m_Adb.NetworkRequests > 1, "Expected an attempt to connect");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            m_WifiLink.Dispose();
            Assert.Less(watch.ElapsedMilliseconds, 250);
        }

        /// <summary>A second Unity editor with this package on the same computer.</summary>
        sealed class Editor : IDisposable
        {
            readonly string m_Project;
            readonly FakeAdb m_Adb;
            RemoteServer m_Server;

            public volatile bool InUse;
            public PhoneLink Link { get; private set; }
            public int Port { get; private set; }

            public Editor(FakeAdb adb, string project)
            {
                m_Adb = adb;
                m_Project = project;
                Load();
            }

            void Load()
            {
                m_Server = new RemoteServer(Port, "1.0", m_Project, (_, hello) => InUse &= hello.Role != SocketRole.TakePhone);
                Port = m_Server.Port;
                Link = new PhoneLink(new AdbClient(m_Adb.Port), "adb", Port, null, null, () => InUse, () => { });
            }

            public void Unload(bool quit)
            {
                m_Server.Dispose();
                Link.Dispose(quit);
            }

            public void Reload(Action meanwhile)
            {
                Unload(false);
                meanwhile();
                Load();
            }

            public void Dispose() => Unload(false);

            public void Is(PhoneStatus status, string other = null) => Eventually(() =>
            {
                Link.Check();
                return Link.Status == status && (status != PhoneStatus.InOtherEditor || Link.OtherProject == other);
            }, $"{m_Project}: expected {status} {other}, was {Link.Status} {Link.OtherProject}");
        }

        /// <summary>Gives them many occasions to take the phone from each other.</summary>
        void StaysWith(Editor owner, params Editor[] editors)
        {
            for (var i = 0; i < 20; i++)
            {
                foreach (var editor in editors)
                    editor.Link.Check();
                Thread.Sleep(20);
                Assert.AreEqual(owner.Port, m_Adb.Tunnel("A"));
            }
        }

        [Test]
        public void SecondEditorWaitsUntilTheFirstIsClosed()
        {
            m_Adb.Plug("A", "A");
            using var one = new Editor(m_Adb, "One");
            one.Is(PhoneStatus.Ready);
            using var two = new Editor(m_Adb, "Two");
            two.Is(PhoneStatus.InOtherEditor, "One");
            StaysWith(one, one, two);
            one.Unload(true);
            two.Is(PhoneStatus.Ready);
            Assert.AreEqual(two.Port, m_Adb.Tunnel("A"));
        }

        [Test]
        public void TakenPhoneStaysWithTheNewEditor()
        {
            m_Adb.Plug("A", "A");
            using var one = new Editor(m_Adb, "One");
            one.Is(PhoneStatus.Ready);
            one.InUse = true;
            using var two = new Editor(m_Adb, "Two");
            two.Is(PhoneStatus.InOtherEditor, "One");
            two.Link.Take();
            two.Is(PhoneStatus.Ready);
            Eventually(() => !one.InUse, "Expected the first editor to let the phone go");
            one.Is(PhoneStatus.InOtherEditor, "Two");
            StaysWith(two, one, two);
        }

        [Test]
        public void ReloadingScriptsDoesNotLoseThePhone()
        {
            m_Adb.Plug("A", "A");
            using var one = new Editor(m_Adb, "One");
            one.Is(PhoneStatus.Ready);
            using var two = new Editor(m_Adb, "Two");
            two.Is(PhoneStatus.InOtherEditor, "One");
            one.Reload(() => StaysWith(one, two));
            one.Is(PhoneStatus.Ready);
            two.Is(PhoneStatus.InOtherEditor, "One");
        }

        [Test]
        public void ReconnectedPhoneReturnsToItsEditor()
        {
            m_Adb.Plug("A", "A");
            using var one = new Editor(m_Adb, "One");
            one.Is(PhoneStatus.Ready);
            using var two = new Editor(m_Adb, "Two");
            two.Is(PhoneStatus.InOtherEditor, "One");
            for (var i = 0; i < 5; i++)
            {
                m_Adb.Unplug("A");
                m_Adb.Plug("A", "A");
                Eventually(() => m_Adb.Tunnel("A") != 0, "Expected a tunnel");
                StaysWith(one, one, two);
            }
        }

        [Test]
        public void TunnelOfACrashedEditorIsTakenOver()
        {
            m_Adb.Plug("A", "A");
            var closed = new TcpListener(IPAddress.Loopback, 0);
            closed.Start();
            m_Adb.SetTunnel("A", ((IPEndPoint)closed.LocalEndpoint).Port);
            closed.Stop();
            Start();
            Uses("A");
        }

        [Test]
        public void RemovedAppIsNoticed()
        {
            m_Adb.Plug("A", "A");
            Start();
            Uses("A");
            m_Adb.App = null;
            Eventually(() => m_Link.Status == PhoneStatus.AppMissing, "Expected the app to be missing");
            Assert.IsNull(m_Link.AppVersion);
            m_Adb.App = "2.0";
            Eventually(() => m_Link.Status == PhoneStatus.Ready && m_Link.AppVersion == "2.0", "Expected the new app");
        }

        [Test]
        public void RefreshingBringsBackAnOfflinePhone()
        {
            m_Adb.Plug("A", "A", "offline");
            Start();
            Thread.Sleep(200);
            Assert.IsEmpty(m_Link.Phones);
            m_Link.RefreshDevices();
            Uses("A");
        }

        [Test]
        public void TestMeasuresTheConnection()
        {
            m_Adb.Plug("A", "A");
            Start();
            Uses("A");
            var started = m_Link.StartTest(1_000_000, 60);
            Assert.IsNotNull(started);
            started.Dispose();
            var route = m_Link.Routes[0];
            using var test = new LinkTest(new AdbClient(m_Adb.Port), route, 10_000_000, 60, 0.5f);
            Eventually(() => !test.IsRunning, "Expected the test to end", 20);
            Assert.IsNull(test.Error);
            Assert.Greater(test.Report.Megabits, 10);
            Assert.Greater(test.Report.LongestMs, 0);
            Assert.GreaterOrEqual(test.Report.LongestMs, test.Report.TypicalMs);
        }

        [Test]
        public void TestEndsWhenThePhoneLeavesOrItIsStopped()
        {
            m_Adb.Plug("A", "A");
            Start();
            Uses("A");
            var route = m_Link.Routes[0];
            using var broken = new LinkTest(new AdbClient(m_Adb.Port), route, 10_000_000, 60, 60);
            using var stopped = new LinkTest(new AdbClient(m_Adb.Port), route, 10_000_000, 60, 60);
            Eventually(() => broken.Progress.StartsWith("Watching") && stopped.Progress.StartsWith("Watching"), "Expected both to get to the second part", 20);
            stopped.Dispose();
            Eventually(() => !stopped.IsRunning, "Expected it to stop at once", 2);
            Assert.IsNull(stopped.Error);
            m_Adb.Dispose();
            Eventually(() => !broken.IsRunning, "Expected it to notice", 7);
            Assert.IsNotNull(broken.Error);
            Assert.IsNull(broken.Report);
        }

        [Test]
        public void TestSaysWhatToDo()
        {
            var report = new LinkReport { Megabits = 230, VideoMegabits = 40 };
            Assert.IsTrue(report.IsGood);
            report.Stalls = 2;
            Assert.IsFalse(report.IsGood);
            StringAssert.Contains("stood still", report.Verdict);
            report.Megabits = 50;
            StringAssert.Contains("Too slow", report.Verdict);
        }

        /// <summary>Knows just the requests that the editor makes.</summary>
        sealed class FakeAdb : IDisposable
        {
            sealed class Line
            {
                public string Serial, Phone, State;
                public int Connection;
                public volatile bool Silent;
            }

            readonly TcpListener m_Listener = new TcpListener(IPAddress.Loopback, 0);
            readonly List<Line> m_Lines = new List<Line>();
            readonly Dictionary<string, int> m_Tunnels = new Dictionary<string, int>();
            readonly List<TcpClient> m_Clients = new List<TcpClient>();
            readonly List<Stream> m_Trackers = new List<Stream>();
            readonly List<string> m_Announced = new List<string>();
            int m_Connections;
            volatile bool m_Stopped;

            public volatile bool WirelessDebugging = true, Refuses, Hangs;
            public volatile int ApiLevel = 34, NetworkRequests;
            /// <summary>Version of the installed app, or null.</summary>
            public volatile string App = "1.0";

            public FakeAdb()
            {
                m_Listener.Start();
                Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
                new Thread(Accept) { IsBackground = true }.Start();
            }

            public int Port { get; }

            public static string NetworkName(string phone) => $"adb-{phone}-x1._adb-tls-connect._tcp";

            public void Announce(string phone)
            {
                lock (m_Lines)
                    m_Announced.Add(phone);
            }

            string Connect(string name)
            {
                lock (m_Lines)
                    if (m_Lines.Exists(l => l.Serial == name))
                        return "already connected to " + name;
                if (Refuses)
                    return "failed to connect to " + name;
                Plug(name, name.Split('-')[1]);
                return "connected to " + name;
            }

            public void Plug(string serial, string phone, string state = "device") => Change(() =>
                m_Lines.Add(new Line { Serial = serial, Phone = phone, State = state, Connection = ++m_Connections }));

            public void Unplug(string serial) => Change(() =>
            {
                // Like adbd, which closes the tunnels of a connection that ends.
                m_Tunnels.Remove(m_Lines.Find(l => l.Serial == serial).Phone);
                m_Lines.RemoveAll(l => l.Serial == serial);
            });

            public void Silence(string serial, bool silent)
            {
                lock (m_Lines)
                    m_Lines.Find(l => l.Serial == serial).Silent = silent;
            }

            public int Tunnel(string phone)
            {
                lock (m_Lines)
                    return m_Tunnels.TryGetValue(phone, out var port) ? port : 0;
            }

            public void SetTunnel(string phone, int port)
            {
                lock (m_Lines)
                    m_Tunnels[phone] = port;
            }

            void Change(Action change)
            {
                lock (m_Lines)
                {
                    change();
                    foreach (var tracker in m_Trackers)
                        WriteList(tracker);
                }
            }

            void WriteList(Stream stream) => Text(stream, string.Concat(m_Lines.Select(l =>
                $"{l.Serial,-22} {l.State} product:p model:Phone_{l.Phone} device:d transport_id:{l.Connection}\n")));

            static void Text(Stream stream, string text) => stream.Write(Encoding.ASCII.GetBytes(text.Length.ToString("x4") + text));
            static void Okay(Stream stream) => stream.Write(Encoding.ASCII.GetBytes("OKAY"));

            static string Request(Stream stream)
            {
                string Read(int count)
                {
                    var data = new byte[count];
                    for (var read = 0; read < count;)
                    {
                        var n = stream.Read(data, read, count - read);
                        if (n <= 0)
                            throw new EndOfStreamException();
                        read += n;
                    }
                    return Encoding.ASCII.GetString(data);
                }
                return Read(Convert.ToInt32(Read(4), 16));
            }

            void Accept()
            {
                try
                {
                    while (true)
                    {
                        var client = m_Listener.AcceptTcpClient();
                        lock (m_Clients)
                            m_Clients.Add(client);
                        new Thread(() => Serve(client)) { IsBackground = true }.Start();
                    }
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
                {
                }
            }

            void Serve(TcpClient client)
            {
                try
                {
                    using var _ = client;
                    var stream = client.GetStream();
                    var request = Request(stream);
                    if (request.StartsWith("host:track-devices"))
                    {
                        lock (m_Lines)
                        {
                            Okay(stream);
                            WriteList(stream);
                            m_Trackers.Add(stream);
                        }
                        stream.ReadByte();
                        lock (m_Lines)
                            m_Trackers.Remove(stream);
                        return;
                    }
                    if (request == "host:reconnect-offline")
                    {
                        Change(() => m_Lines.ForEach(l => l.State = l.State == "offline" ? "device" : l.State));
                        Okay(stream);
                        Text(stream, "reconnecting");
                        return;
                    }
                    if (request.StartsWith("host:mdns") || request.StartsWith("host:connect:") || request.StartsWith("host:disconnect:"))
                    {
                        Interlocked.Increment(ref NetworkRequests);
                        Okay(stream);
                        var name = request.Substring(request.IndexOf(':', 5) + 1);
                        if (request.StartsWith("host:connect:"))
                        {
                            while (Hangs && !m_Stopped)
                                Thread.Sleep(20);
                            Text(stream, Connect(name));
                        }
                        else if (request.StartsWith("host:disconnect:"))
                        {
                            Unplug(name);
                            Text(stream, "disconnected " + name);
                        }
                        else
                            lock (m_Lines)
                                Text(stream, string.Concat(m_Announced.Select(p => $"adb-{p}-x1\t_adb-tls-connect._tcp\t192.168.0.7:40001\nadb-{p}\t_adb._tcp\t192.168.0.7:5555\n")));
                        return;
                    }
                    Line line;
                    lock (m_Lines)
                        line = m_Lines.Find(l => "host:transport:" + l.Serial == request);
                    if (line == null)
                    {
                        stream.Write(Encoding.ASCII.GetBytes("FAIL"));
                        Text(stream, "device not found");
                        return;
                    }
                    Okay(stream);
                    request = Request(stream);
                    while (line.Silent && !m_Stopped)
                        Thread.Sleep(20);
                    if (request.StartsWith("exec:cat") || request.StartsWith("exec:head"))
                    {
                        Okay(stream);
                        Swallow(stream, request);
                        return;
                    }
                    lock (m_Lines)
                    {
                        Okay(stream);
                        if (request.StartsWith("reverse:forward:"))
                        {
                            m_Tunnels[line.Phone] = int.Parse(request.Substring(request.LastIndexOf(':') + 1));
                            Okay(stream);
                        }
                        else if (request.StartsWith("reverse:killforward:"))
                        {
                            m_Tunnels.Remove(line.Phone);
                            Okay(stream);
                        }
                        else if (request == "reverse:list-forward")
                            Text(stream, m_Tunnels.TryGetValue(line.Phone, out var port) ? $"UsbFfs {Wire.DeviceSocket} tcp:{port}\n" : "");
                        else if (request.Contains("ro.serialno"))
                            stream.Write(Encoding.ASCII.GetBytes(line.Phone + "\n"));
                        else if (request.Contains("ro.build.version.sdk"))
                            stream.Write(Encoding.ASCII.GetBytes($"{ApiLevel}\n{(WirelessDebugging ? 1 : 0)}\n"));
                        else if (request.Contains("dumpsys"))
                            stream.Write(Encoding.ASCII.GetBytes($"    versionName={App}\n"));
                        else if (request.Contains("pm path"))
                            stream.Write(Encoding.ASCII.GetBytes(App == null ? "" : $"package:/data/app/{App}/base.apk\n"));
                        else if (request.Contains("sha256sum"))
                            stream.Write(Encoding.ASCII.GetBytes("abc  /base.apk\n"));
                    }
                }
                catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
                {
                }
            }

            /// <summary>The phone's head and cat, as the test of the connection uses them.</summary>
            static void Swallow(Stream stream, string request)
            {
                var left = request.StartsWith("exec:head") ? long.Parse(request.Split(' ')[2]) : long.MaxValue;
                var data = new byte[64 * 1024];
                while (left > 0)
                {
                    var n = stream.Read(data, 0, (int)Math.Min(left, data.Length));
                    if (n <= 0)
                        return;
                    left -= n;
                    if (request == "exec:cat")
                        stream.Write(data, 0, n);
                }
                stream.Write(Encoding.ASCII.GetBytes("done\n"));
            }

            public void Dispose()
            {
                m_Stopped = true;
                m_Listener.Stop();
                lock (m_Clients)
                    foreach (var client in m_Clients)
                        client.Dispose();
            }
        }
    }
}
