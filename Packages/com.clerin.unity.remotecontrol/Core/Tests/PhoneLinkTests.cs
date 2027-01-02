using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;
using static Clerin.UnityRemote.Tests.Waiting;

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

        string Shown => string.Join(" ", m_Link.Phones.Select(p => p.Id + (p.Route.IsWireless ? "~" : "")).OrderBy(s => s));

        void Shows(string phones) => Eventually(() => Shown == phones, $"Expected {phones}");
        void Uses(string id, bool wireless = false) =>
            Eventually(() => m_Link.Status == PhoneStatus.Ready && m_Link.Id == id && m_Link.IsWireless == wireless && m_Adb.Tunnel(id) == k_Port, $"Expected to use {id}");

        [TestCase("UsbFfs", false)]
        [TestCase("host-46", true)]
        [TestCase("other", null)]
        public void ReverseListIdentifiesTheConnectionForOurSocket(string transport, bool? wireless)
        {
            var list = $"host-1 localabstract:other tcp:1234\nUsbFfs {Wire.DeviceSocket} tcp:99999\n" +
                $"{transport}  {Wire.DeviceSocket}\ttcp:{k_Port}\r\n";
            var tunnel = AdbClient.ParseReverse(list, Wire.DeviceSocket);
            Assert.AreEqual(k_Port, tunnel.Port);
            Assert.AreEqual(wireless, tunnel.IsWireless);
        }

        [Test]
        public void ReloadKeepsTheSessionOnTheRightConnection()
        {
            m_Adb.Plug("A", "A");
            m_Adb.SetTunnel("A", k_Port);
            m_InUse = true;
            Start(current: "A");
            Uses("A");
            m_Link.Dispose(false);
            m_Link = null;
            Assert.AreEqual(0, m_Moves);
        }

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
            Assert.AreEqual(FakeAdb.NetworkName("A"), m_Adb.TunnelSerial("A"));
            m_InUse = true;
            m_Adb.Plug("A", "A");
            Uses("A");
            Assert.AreEqual("A", m_Adb.TunnelSerial("A"), "The video must follow the cable even when the port stayed the same");
        }

        [Test]
        public void ReloadMovesAnExistingWifiTunnelAndItsSessionToTheCable()
        {
            m_Adb.Plug("A", "A");
            m_Adb.Plug(k_Wifi, "A");
            m_Adb.SetTunnel("A", k_Port, k_Wifi);
            m_InUse = true;
            Start(current: "A");
            Uses("A");
            Assert.AreEqual("A", m_Adb.TunnelSerial("A"));
            Eventually(() => m_Moves == 1, "The existing session must reconnect through the cable");
        }

        [Test]
        public void IdlePhoneRepairsATunnelMovedToWifiOnTheSamePort()
        {
            m_Adb.Plug("A", "A");
            m_Adb.Plug(k_Wifi, "A");
            Start();
            Uses("A");
            m_Adb.SetTunnel("A", k_Port, k_Wifi);
            m_Link.Check();
            Eventually(() => m_Adb.TunnelSerial("A") == "A", "Expected to restore the cable tunnel");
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
        public void TheConnectionInUseIsTested()
        {
            Start();
            Assert.IsNull(m_Link.StartTest(1_000_000, 60));
            m_Adb.Plug("A", "A");
            Uses("A");
            using var test = m_Link.StartTest(1_000_000, 60);
            Assert.IsNotNull(test);
        }
    }
}
