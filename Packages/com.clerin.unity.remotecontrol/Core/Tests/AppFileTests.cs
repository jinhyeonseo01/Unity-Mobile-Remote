using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Clerin.UnityRemote.Tests
{
    sealed class AppFileTests
    {
        string m_Root, m_Package, m_Cache;

        [SetUp]
        public void SetUp()
        {
            m_Root = Path.Combine(Path.GetTempPath(), "UnityRemoteTests-" + Guid.NewGuid().ToString("N"));
            m_Package = Path.Combine(m_Root, "package");
            m_Cache = Path.Combine(m_Root, "cache");
            Directory.CreateDirectory(m_Package);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(m_Root, true);

        static string Hash(string content)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(content))).Replace("-", "").ToLowerInvariant();
        }

        void Publish(string version, string url = "", string content = "") => File.WriteAllText(Path.Combine(m_Package, "published.json"),
            $"{{ \"version\": \"{version}\", \"url\": \"{url}\", \"sha256\": \"{Hash(content)}\" }}");

        void Build(string content) => File.WriteAllText(Path.Combine(m_Package, "UnityRemote.apk"), content);

        AppFile App() => new AppFile(m_Package, m_Cache);

        /// <summary>Answers one request.</summary>
        static string Serve(string content)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Task.Run(() =>
            {
                using var client = listener.AcceptTcpClient();
                listener.Stop();
                var stream = client.GetStream();
                stream.Read(new byte[4096], 0, 4096);
                var answer = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {content.Length}\r\nConnection: close\r\n\r\n{content}");
                stream.Write(answer, 0, answer.Length);
            });
            return $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/UnityRemote.apk";
        }

        [Test]
        public void PublishedAppIsDownloadedOnce()
        {
            Publish("0.3.0", Serve("app"), "app");
            var path = App().Get();
            Assert.AreEqual("app", File.ReadAllText(path));
            // The server is gone, so this one must come from the cache.
            Assert.AreEqual(path, App().Get());
        }

        [Test]
        public void DamagedDownloadIsNotKept()
        {
            Publish("0.3.0", Serve("other"), "app");
            Assert.Throws<IOException>(() => App().Get());
            Assert.IsFalse(Directory.Exists(m_Cache));
        }

        [Test]
        public void AppBuiltHereComesFirst()
        {
            Publish("0.3.0");
            Build("mine");
            Assert.AreEqual(Path.Combine(m_Package, "UnityRemote.apk"), App().Get());
        }

        [Test]
        public void MissingAppIsExplained() => Assert.Throws<IOException>(() => App().Get());

        [TestCase("0.2.0", ExpectedResult = true)]
        [TestCase("0.3.0", ExpectedResult = false)]
        [TestCase("0.10.0", ExpectedResult = false)]
        [TestCase(null, ExpectedResult = false)]
        public bool OnlyAnOlderAppIsUpdated(string installed)
        {
            Publish("0.3.0");
            return App().UpdateReason(installed, "") != null;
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
