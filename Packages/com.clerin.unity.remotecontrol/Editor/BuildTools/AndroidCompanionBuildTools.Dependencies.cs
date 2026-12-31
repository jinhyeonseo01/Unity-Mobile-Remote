using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private const string WebRtcAarFileName = "webrtc-android-137.7151.05.aar";
        private const string WebRtcShaFileName = "webrtc-android-137.7151.05.aar.sha256";
        private const int DependencyDownloadRetryCount = 3;
        private static readonly string[] RequiredRuntimeLibraryPrefixes =
        {
            "core-ktx",
            "appcompat",
            "material",
            "kotlinx-coroutines-android",
            "okhttp",
        };

        private static readonly object ChecksumCacheGate = new object();
        private static bool _dependencyDownloadInProgress;
        private static float _dependencyDownloadProgress01;
        private static string _dependencyDownloadStatus = "Idle";
        private static bool _checksumCacheInitialized;
        private static string _cachedChecksumAarPath;
        private static string _cachedChecksumShaPath;
        private static long _cachedChecksumAarLength;
        private static long _cachedChecksumAarWriteTicksUtc;
        private static long _cachedChecksumShaWriteTicksUtc;
        private static bool _cachedChecksumResult;
        private static string _cachedChecksumStatus;

        public static string GetWebRtcAarStatusSummary()
        {
            var projectPath = GetAndroidProjectPath();
            return VerifyWebRtcAarPresent(projectPath, out var status)
                ? $"Ready ({status})"
                : $"Missing ({status})";
        }

        public static bool IsWebRtcAarReady(out string reason)
        {
            return VerifyWebRtcAarPresent(GetAndroidProjectPath(), out reason);
        }

        public static string GetWebRtcAarChecksumStatusSummary()
        {
            var projectPath = GetAndroidProjectPath();
            return VerifyWebRtcAarChecksum(projectPath, out var status)
                ? $"Valid ({status})"
                : $"Invalid ({status})";
        }

        internal static bool IsWebRtcAarChecksumValid(out string reason)
        {
            return VerifyWebRtcAarChecksum(GetAndroidProjectPath(), out reason);
        }

        public static string GetLocalRuntimeDependenciesStatusSummary()
        {
            var projectPath = GetAndroidProjectPath();
            return VerifyLocalRuntimeLibraries(projectPath, out var status)
                ? $"Ready ({status})"
                : $"Missing ({status})";
        }

        internal static bool AreLocalRuntimeDependenciesReady(out string reason)
        {
            return VerifyLocalRuntimeLibraries(GetAndroidProjectPath(), out reason);
        }

        public static bool IsDependencyDownloadInProgress()
        {
            return _dependencyDownloadInProgress;
        }

        public static float GetDependencyDownloadProgress01()
        {
            return Mathf.Clamp01(_dependencyDownloadProgress01);
        }

        public static string GetDependencyDownloadStatusSummary()
        {
            return string.IsNullOrWhiteSpace(_dependencyDownloadStatus) ? "Idle" : _dependencyDownloadStatus;
        }

        private static string GetWebRtcAarPath(string projectPath)
        {
            var preferred = Path.Combine(GetAndroidDependencyRootPath(), WebRtcAarFileName);
            if (File.Exists(preferred))
            {
                return preferred;
            }

            return Path.Combine(GetLegacyAndroidDependencyRootPath(projectPath), WebRtcAarFileName);
        }

        private static string GetWebRtcShaPath(string projectPath)
        {
            var preferred = Path.Combine(GetAndroidDependencyRootPath(), WebRtcShaFileName);
            if (File.Exists(preferred))
            {
                return preferred;
            }

            return Path.Combine(GetLegacyAndroidDependencyRootPath(projectPath), WebRtcShaFileName);
        }

        private static string GetRuntimeLibsPath(string projectPath)
        {
            var preferred = Path.Combine(GetAndroidDependencyRootPath(), "runtime");
            if (HasRuntimeArtifacts(preferred))
            {
                return preferred;
            }

            return Path.Combine(GetLegacyAndroidDependencyRootPath(projectPath), "runtime");
        }

        private static bool VerifyWebRtcAarPresent(string projectPath, out string status)
        {
            if (string.IsNullOrWhiteSpace(projectPath))
            {
                status = "Project path is empty.";
                return false;
            }

            var aarPath = GetWebRtcAarPath(projectPath);
            if (!File.Exists(aarPath))
            {
                status = aarPath;
                return false;
            }

            var info = new FileInfo(aarPath);
            status = $"{info.Length} bytes @ {aarPath}";
            return true;
        }

        private static bool VerifyWebRtcAarChecksum(string projectPath, out string status)
        {
            if (!VerifyWebRtcAarPresent(projectPath, out _))
            {
                status = "AAR file missing.";
                return false;
            }

            var aarPath = GetWebRtcAarPath(projectPath);
            var shaPath = GetWebRtcShaPath(projectPath);
            if (!File.Exists(shaPath))
            {
                status = $"Checksum file missing: {shaPath}";
                return false;
            }

            try
            {
                var aarInfo = new FileInfo(aarPath);
                var shaInfo = new FileInfo(shaPath);
                if (TryGetCachedChecksumResult(
                        aarPath,
                        shaPath,
                        aarInfo.Length,
                        aarInfo.LastWriteTimeUtc.Ticks,
                        shaInfo.LastWriteTimeUtc.Ticks,
                        out var cachedResult,
                        out var cachedStatus))
                {
                    status = cachedStatus;
                    return cachedResult;
                }

                var expectedHash = ReadExpectedHash(shaPath);
                if (string.IsNullOrWhiteSpace(expectedHash))
                {
                    status = $"Checksum file is invalid: {shaPath}";
                    UpdateChecksumCache(
                        aarPath,
                        shaPath,
                        aarInfo.Length,
                        aarInfo.LastWriteTimeUtc.Ticks,
                        shaInfo.LastWriteTimeUtc.Ticks,
                        result: false,
                        status: status);
                    return false;
                }

                var actualHash = ComputeSha256(aarPath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    status = $"expected={expectedHash}, actual={actualHash}";
                    UpdateChecksumCache(
                        aarPath,
                        shaPath,
                        aarInfo.Length,
                        aarInfo.LastWriteTimeUtc.Ticks,
                        shaInfo.LastWriteTimeUtc.Ticks,
                        result: false,
                        status: status);
                    return false;
                }

                status = actualHash;
                UpdateChecksumCache(
                    aarPath,
                    shaPath,
                    aarInfo.Length,
                    aarInfo.LastWriteTimeUtc.Ticks,
                    shaInfo.LastWriteTimeUtc.Ticks,
                    result: true,
                    status: status);
                return true;
            }
            catch (Exception ex)
            {
                status = ex.Message;
                return false;
            }
        }

        private static bool TryGetCachedChecksumResult(
            string aarPath,
            string shaPath,
            long aarLength,
            long aarWriteTicksUtc,
            long shaWriteTicksUtc,
            out bool result,
            out string status)
        {
            lock (ChecksumCacheGate)
            {
                var cacheValid =
                    _checksumCacheInitialized &&
                    string.Equals(_cachedChecksumAarPath, aarPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_cachedChecksumShaPath, shaPath, StringComparison.OrdinalIgnoreCase) &&
                    _cachedChecksumAarLength == aarLength &&
                    _cachedChecksumAarWriteTicksUtc == aarWriteTicksUtc &&
                    _cachedChecksumShaWriteTicksUtc == shaWriteTicksUtc;

                if (!cacheValid)
                {
                    result = false;
                    status = null;
                    return false;
                }

                result = _cachedChecksumResult;
                status = _cachedChecksumStatus;
                return true;
            }
        }

        private static void UpdateChecksumCache(
            string aarPath,
            string shaPath,
            long aarLength,
            long aarWriteTicksUtc,
            long shaWriteTicksUtc,
            bool result,
            string status)
        {
            lock (ChecksumCacheGate)
            {
                _checksumCacheInitialized = true;
                _cachedChecksumAarPath = aarPath;
                _cachedChecksumShaPath = shaPath;
                _cachedChecksumAarLength = aarLength;
                _cachedChecksumAarWriteTicksUtc = aarWriteTicksUtc;
                _cachedChecksumShaWriteTicksUtc = shaWriteTicksUtc;
                _cachedChecksumResult = result;
                _cachedChecksumStatus = status;
            }
        }

        private static bool VerifyLocalRuntimeLibraries(string projectPath, out string status)
        {
            if (string.IsNullOrWhiteSpace(projectPath))
            {
                status = "Project path is empty.";
                return false;
            }

            var runtimeLibsPath = GetRuntimeLibsPath(projectPath);
            if (!Directory.Exists(runtimeLibsPath))
            {
                status = $"Missing folder: {runtimeLibsPath}";
                return false;
            }

            try
            {
                var artifactFiles = Directory
                    .GetFiles(runtimeLibsPath)
                    .Where(filePath =>
                    {
                        var extension = Path.GetExtension(filePath);
                        return string.Equals(extension, ".aar", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(extension, ".jar", StringComparison.OrdinalIgnoreCase);
                    })
                    .Select(Path.GetFileName)
                    .Where(fileName => !string.IsNullOrWhiteSpace(fileName))
                    .ToArray();

                if (artifactFiles.Length == 0)
                {
                    status = $"No .aar/.jar files found in {runtimeLibsPath}";
                    return false;
                }

                var missing = RequiredRuntimeLibraryPrefixes
                    .Where(prefix => artifactFiles.All(fileName => !fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    .ToArray();

                if (missing.Length > 0)
                {
                    status = $"Missing required artifacts: {string.Join(", ", missing)}";
                    return false;
                }

                status = $"{artifactFiles.Length} files @ {runtimeLibsPath}";
                return true;
            }
            catch (Exception ex)
            {
                status = ex.Message;
                return false;
            }
        }

        private static string ReadExpectedHash(string shaFilePath)
        {
            var text = File.ReadAllText(shaFilePath).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var firstToken = text
                .Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();

            return string.IsNullOrWhiteSpace(firstToken) ? null : firstToken.Trim().ToLowerInvariant();
        }

        private static string ComputeSha256(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(stream);
            return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
        }

    }
}
