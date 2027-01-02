using System;

namespace Clerin.UnityRemote
{
    /// <summary>The app as a phone has it.</summary>
    sealed class InstalledApp
    {
        public static readonly InstalledApp None = new InstalledApp("", null, "");

        /// <summary>The app's file on the phone, or empty.</summary>
        public readonly string Path;
        /// <summary>Null when it is not installed.</summary>
        public readonly string Version;
        /// <summary>SHA-256 of the file, or empty.</summary>
        public readonly string Hash;

        InstalledApp(string path, string version, string hash)
        {
            Path = path;
            Version = version;
            Hash = hash;
        }

        /// <summary>Asks the phone. Blocks; call off the main thread.</summary>
        public static InstalledApp Find(AdbClient adb, string serial)
        {
            const string field = "versionName=";
            var path = FindPath(adb, serial);
            if (path == "")
                return None;
            var text = adb.Shell(serial, $"dumpsys package {Wire.AppId} | grep {field}");
            var at = text.IndexOf(field, StringComparison.Ordinal);
            return new InstalledApp(path, at < 0 ? "" : text.Substring(at + field.Length).Split('\n')[0].Trim(),
                adb.Shell(serial, $"sha256sum {path}").Split(' ')[0].Trim());
        }

        /// <summary>Only the file, which is quicker. Every installation gets a new name.</summary>
        public static string FindPath(AdbClient adb, string serial)
        {
            const string field = "package:";
            var line = adb.Shell(serial, $"pm path --user 0 {Wire.AppId}").Split('\n')[0].Trim();
            return line.StartsWith(field) ? line.Substring(field.Length) : "";
        }
    }
}
