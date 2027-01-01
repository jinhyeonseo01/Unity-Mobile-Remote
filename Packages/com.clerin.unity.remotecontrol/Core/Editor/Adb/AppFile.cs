using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The app to put on the phone. An app built here lies in the package and always comes first. Otherwise it is
    /// the one of the newest GitHub release, downloaded once and then kept in the project's Library. When that one
    /// is too new for this package, it is the one released together with the package.
    /// </summary>
    sealed class AppFile
    {
        /// <summary>The app.json that the release workflow puts beside every app.</summary>
        [Serializable]
        sealed class Published
        {
            public string version;
            public string sha256;
            public ushort protocol;
            public ushort minProtocol;
        }

        const string k_Releases = "https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases";
        const int k_DownloadSeconds = 60;
        static readonly TimeSpan k_CheckInterval = TimeSpan.FromHours(1);

        readonly string m_Built;
        readonly string m_Cache;
        readonly string m_Known;
        readonly string m_PackageVersion;
        readonly string m_Releases;
        readonly object m_Finding = new object();

        volatile Published m_Published;
        DateTime m_NextCheck;

        DateTime m_BuiltTime;
        string m_BuiltHash;

        /// <param name="folder">The package's folder for the app.</param>
        /// <param name="cache">Where a downloaded app is kept.</param>
        /// <param name="packageVersion">Names the release to fall back to.</param>
        /// <param name="releases">Address of the releases.</param>
        public AppFile(string folder, string cache, string packageVersion, string releases = k_Releases)
        {
            m_Built = Path.Combine(folder, "UnityRemote.apk");
            m_Cache = cache;
            m_Known = Path.Combine(cache, "app.json");
            m_PackageVersion = packageVersion;
            m_Releases = releases;
            if (!File.Exists(m_Known))
                return;
            try
            {
                m_Published = Parse(File.ReadAllText(m_Known));
                var checkedAt = File.GetLastWriteTimeUtc(m_Known);
                if (checkedAt <= DateTime.UtcNow)
                    m_NextCheck = checkedAt + k_CheckInterval;
            }
            catch (IOException)
            {
                // Damaged: the next check writes it again.
            }
        }

        /// <summary>
        /// Why the app on the phone should be updated although it still works, or null. Now and then this looks for a
        /// newer release in the background. Call it on the main thread.
        /// </summary>
        public string UpdateReason(string installedVersion, string installedHash)
        {
            if (string.IsNullOrEmpty(installedVersion))
                return null;
            if (File.Exists(m_Built))
                return string.IsNullOrEmpty(installedHash) || BuiltHash() is not { } built || Same(built, installedHash)
                    ? null
                    : "The app on the phone is not the one built in this project.";
            LookForNewer();
            return Version.TryParse(installedVersion, out var installed) && Version.TryParse(m_Published?.version, out var latest) && installed < latest
                ? $"The app on the phone is version {installed}. Version {latest} is available."
                : null;
        }

        /// <summary>Path of the app, after downloading it if necessary. Blocks; call off the main thread.</summary>
        /// <exception cref="IOException">There is no app, with a message for the user.</exception>
        public string Get()
        {
            if (File.Exists(m_Built))
                return m_Built;
            Published app;
            try
            {
                app = Find();
            }
            catch (IOException) when (m_Published is { } known && File.Exists(PathOf(known)))
            {
                app = m_Published; // without internet, the one from the last time
            }
            var path = PathOf(app);
            if (File.Exists(path) && Same(Hash(File.ReadAllBytes(path)), app.sha256))
                return path;
            var bytes = Download($"{m_Releases}/download/v{app.version}/UnityRemote.apk");
            if (!Same(Hash(bytes), app.sha256))
                throw new IOException("The downloaded app is damaged. Try again.");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        string PathOf(Published app) => Path.Combine(m_Cache, $"UnityRemote-{app.version}.apk");

        void LookForNewer()
        {
            if (DateTime.UtcNow < m_NextCheck)
                return;
            m_NextCheck = DateTime.UtcNow + k_CheckInterval;
            Task.Run(() =>
            {
                try
                {
                    Find();
                }
                catch (IOException)
                {
                    // No internet: nobody asked for it, so nobody has to know.
                }
            });
        }

        /// <summary>Asks GitHub which app to use, and remembers the answer.</summary>
        Published Find()
        {
            lock (m_Finding)
            {
                var text = Describe("latest/download");
                var app = Parse(text);
                var hello = new HelloMessage { Protocol = app.protocol, MinProtocol = app.minProtocol };
                if (hello.Check() == HelloResult.EditorOutdated)
                    app = Parse(text = Describe("download/v" + m_PackageVersion));
                Directory.CreateDirectory(m_Cache);
                File.WriteAllText(m_Known, text);
                return m_Published = app;
            }
        }

        string Describe(string release) => Encoding.UTF8.GetString(Download($"{m_Releases}/{release}/app.json"));

        static Published Parse(string text)
        {
            try
            {
                // The version becomes part of a path and an address.
                if (JsonUtility.FromJson<Published>(text) is { } app && Version.TryParse(app.version, out _))
                    return app;
            }
            catch (ArgumentException)
            {
            }
            throw new IOException("The release does not describe its app correctly.");
        }

        static byte[] Download(string url)
        {
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(k_DownloadSeconds) };
                using var answer = client.GetAsync(url).GetAwaiter().GetResult();
                if (answer.StatusCode == HttpStatusCode.NotFound)
                    throw new IOException("The newest release has no app yet. Try again in a few minutes.");
                return answer.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                throw new IOException("The app could not be downloaded. Check the internet connection. " + e.Message, e);
            }
        }

        /// <summary>Null while the file is being written.</summary>
        string BuiltHash()
        {
            try
            {
                var time = File.GetLastWriteTimeUtc(m_Built);
                if (time != m_BuiltTime)
                {
                    m_BuiltHash = Hash(File.ReadAllBytes(m_Built));
                    m_BuiltTime = time;
                }
                return m_BuiltHash;
            }
            catch (IOException)
            {
                return null;
            }
        }

        static bool Same(string hash, string other) => string.Equals(hash, other, StringComparison.OrdinalIgnoreCase);

        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
    }
}
