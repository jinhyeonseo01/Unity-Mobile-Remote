using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Clerin.UnityRemote.Tests
{
    sealed class AppFileTests
    {
        readonly ConcurrentDictionary<string, string> m_Files = new ConcurrentDictionary<string, string>();
        string m_Root, m_Package, m_Cache, m_Releases;
        TcpListener m_Listener;
        int m_Requests;

        [SetUp]
        public void SetUp()
        {
            m_Root = Path.Combine(Path.GetTempPath(), "UnityRemoteTests-" + Guid.NewGuid().ToString("N"));
            m_Package = Path.Combine(m_Root, "package");
            m_Cache = Path.Combine(m_Root, "cache");
            Directory.CreateDirectory(m_Package);
            m_Files.Clear();
            m_Requests = 0;
            m_Listener = new TcpListener(IPAddress.Loopback, 0);
            m_Listener.Start();
            m_Releases = $"http://127.0.0.1:{((IPEndPoint)m_Listener.LocalEndpoint).Port}";
            Task.Run(Serve);
        }

        [TearDown]
        public void TearDown()
        {
            m_Listener.Stop();
            Directory.Delete(m_Root, true);
        }

        static string Hash(string content)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(content))).Replace("-", "").ToLowerInvariant();
        }

        void Publish(string release, string version, string content = "app", string described = null, int protocol = Wire.Protocol, int minProtocol = Wire.MinProtocol)
        {
            m_Files[$"/{release}/app.json"] =
                $"{{ \"version\": \"{version}\", \"sha256\": \"{Hash(described ?? content)}\", \"protocol\": {protocol}, \"minProtocol\": {minProtocol} }}";
            m_Files[$"/download/v{version}/UnityRemote.apk"] = content;
        }

        void PublishLatest(string version, string content = "app") => Publish("latest/download", version, content);

        void Build(string content) => File.WriteAllText(Path.Combine(m_Package, "UnityRemote.apk"), content);

        AppFile App(string packageVersion = "0.3.0") => new AppFile(m_Package, m_Cache, packageVersion, m_Releases);

        /// <summary>Stands in for GitHub until the listener stops.</summary>
        void Serve()
        {
            while (true)
            {
                try
                {
                    using var client = m_Listener.AcceptTcpClient();
                    var stream = client.GetStream();
                    var buffer = new byte[4096];
                    var request = Encoding.ASCII.GetString(buffer, 0, stream.Read(buffer, 0, buffer.Length));
                    Interlocked.Increment(ref m_Requests);
                    var found = m_Files.TryGetValue(request.Split(' ')[1], out var content);
                    var answer = Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 {(found ? "200 OK" : "404 Not Found")}\r\nContent-Length: {content?.Length ?? 0}\r\nConnection: close\r\n\r\n{content}");
                    stream.Write(answer, 0, answer.Length);
                }
                catch (SocketException)
                {
                    return;
                }
            }
        }

        [Test]
        public void NewestAppIsDownloadedOnce()
        {
            PublishLatest("0.4.0");
            var path = App().Get();
            Assert.AreEqual("app", File.ReadAllText(path));
            m_Files.TryRemove("/download/v0.4.0/UnityRemote.apk", out _);
            Assert.AreEqual(path, App().Get(), "from the cache");
            PublishLatest("0.5.0", "newer");
            Assert.AreEqual("newer", File.ReadAllText(App().Get()));
        }

        [Test]
        public void WithoutInternetTheLastAppIsUsed()
        {
            PublishLatest("0.4.0");
            var path = App().Get();
            m_Listener.Stop();
            Assert.AreEqual(path, App().Get());
        }

        [Test]
        public void AppThatIsTooNewForThePackageIsNotUsed()
        {
            Publish("latest/download", "0.9.0", "too new", protocol: Wire.Protocol + 2, minProtocol: Wire.Protocol + 1);
            Publish("download/v0.3.0", "0.3.0", "matching");
            Assert.AreEqual("matching", File.ReadAllText(App("0.3.0").Get()));
        }

        [Test]
        public void DamagedDownloadIsNotKept()
        {
            Publish("latest/download", "0.3.0", "other", "app");
            Assert.Throws<IOException>(() => App().Get());
            Assert.IsEmpty(Directory.GetFiles(m_Cache, "*.apk"));
        }

        [Test]
        public void AppBuiltHereComesFirst()
        {
            PublishLatest("0.4.0");
            Build("mine");
            Assert.AreEqual(Path.Combine(m_Package, "UnityRemote.apk"), App().Get());
            App().UpdateReason("0.3.0", "");
            Assert.AreEqual(0, m_Requests, "GitHub was asked");
        }

        [Test]
        public void MissingAppIsExplained() => Assert.Throws<IOException>(() => App().Get());

        [TestCase("0.2.0", ExpectedResult = true)]
        [TestCase("0.3.0", ExpectedResult = false)]
        [TestCase("0.10.0", ExpectedResult = false)]
        [TestCase(null, ExpectedResult = false)]
        public bool OnlyAnOlderAppIsUpdated(string installed)
        {
            PublishLatest("0.3.0");
            App().Get();
            return App().UpdateReason(installed, "") != null;
        }

        [Test]
        public void NewReleaseIsNoticedWithOneQuestion()
        {
            PublishLatest("0.4.0");
            var app = App();
            Assert.That(() => app.UpdateReason("0.3.0", ""), Is.Not.Null.After(5000, 20));
            for (var i = 0; i < 20; i++)
                Assert.IsNotNull(App().UpdateReason("0.3.0", ""), "remembered");
            Assert.AreEqual(1, m_Requests);
        }

        [Test]
        public void EveryNewBuildIsOffered()
        {
            Build("first");
            var app = App();
            Assert.IsNull(app.UpdateReason("0.3.0", Hash("first")));
            Assert.IsNull(app.UpdateReason("0.3.0", ""), "The phone did not tell");
            Build("second");
            File.SetLastWriteTimeUtc(Path.Combine(m_Package, "UnityRemote.apk"), DateTime.UtcNow.AddMinutes(1));
            Assert.IsNotNull(app.UpdateReason("0.3.0", Hash("first")));
        }
    }
}
