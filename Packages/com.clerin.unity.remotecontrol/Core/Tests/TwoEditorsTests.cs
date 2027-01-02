using System;
using System.Threading;
using NUnit.Framework;
using static Clerin.UnityRemote.Tests.Waiting;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>Unity editors with this package on the same computer, and one phone for them.</summary>
    sealed class TwoEditorsTests
    {
        FakeAdb m_Adb;

        [SetUp]
        public void SetUp() => m_Adb = new FakeAdb();

        [TearDown]
        public void TearDown() => m_Adb.Dispose();

        /// <summary>One of the editors.</summary>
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
    }
}
