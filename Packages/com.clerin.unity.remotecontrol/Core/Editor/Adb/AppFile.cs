using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The app to put on the phone. An app built here lies in the package and always comes first. Otherwise it is
    /// the published one that the package names, downloaded once and then kept in the project's Library.
    /// </summary>
    sealed class AppFile
    {
        /// <summary>Written by the release workflow.</summary>
        [Serializable]
        sealed class Published
        {
            public string version;
            public string url;
            public string sha256;
        }

        const int k_DownloadSeconds = 60;

        readonly string m_Built;
        readonly string m_Cache;
        readonly Published m_Published;

        DateTime m_BuiltTime;
        string m_BuiltHash;

        /// <param name="folder">The package's folder for the app.</param>
        /// <param name="cache">Where a downloaded app is kept.</param>
        public AppFile(string folder, string cache)
        {
            m_Built = Path.Combine(folder, "UnityRemote.apk");
            m_Cache = cache;
            var published = Path.Combine(folder, "published.json");
            if (File.Exists(published))
                m_Published = JsonUtility.FromJson<Published>(File.ReadAllText(published));
        }

        /// <summary>Why the app on the phone should be updated although it still works, or null.</summary>
        public string UpdateReason(string installedVersion, string installedHash)
        {
            if (string.IsNullOrEmpty(installedVersion))
                return null;
            if (File.Exists(m_Built))
                return string.IsNullOrEmpty(installedHash) || BuiltHash() is not { } built || Same(built, installedHash)
                    ? null
                    : "The app on the phone is not the one built in this project.";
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
            if (m_Published == null)
                throw new IOException("This version of the package has no published app yet.");
            var path = Path.Combine(m_Cache, $"UnityRemote-{m_Published.version}.apk");
            if (File.Exists(path) && Same(Hash(File.ReadAllBytes(path)), m_Published.sha256))
                return path;
            var bytes = Download(m_Published.url);
            if (!Same(Hash(bytes), m_Published.sha256))
                throw new IOException("The downloaded app is damaged. Try again.");
            Directory.CreateDirectory(m_Cache);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        static byte[] Download(string url)
        {
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(k_DownloadSeconds) };
                return client.GetByteArrayAsync(url).GetAwaiter().GetResult();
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
