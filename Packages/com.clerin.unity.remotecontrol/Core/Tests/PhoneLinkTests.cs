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
            m_Link?.Dispose(false);
            m_Link = null;
            m_Adb.Dispose();
        }

        void Start(string chosen = null, string current = null) =>
            m_Link = new PhoneLink(new AdbClient(m_Adb.Port), "adb", k_Port, chosen, current, () => m_InUse, () => Interlocked.Increment(ref m_Moves));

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
            int m_Connections;
            volatile bool m_Stopped;

            public FakeAdb()
            {
                m_Listener.Start();
                Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
                new Thread(Accept) { IsBackground = true }.Start();
            }

            public int Port { get; }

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
                        else if (request.Contains("dumpsys"))
                            stream.Write(Encoding.ASCII.GetBytes("    versionName=1.0\n"));
                        else if (request.Contains("sha256sum"))
                            stream.Write(Encoding.ASCII.GetBytes("abc  /base.apk\n"));
                    }
                }
                catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
                {
                }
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
