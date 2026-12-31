using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PackageManagerPackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private const string PackageFolderCurrent = "com.clerin.unity.remotecontrol";
        private const string AndroidCompanionProjectRelativePath = "CompanionApps~/Android/UnityRemoteCompanion";
        private const string AndroidCompanionLegacyApkRelativePath = "app/build/outputs/apk/debug/app-debug.apk";
        private const string AndroidCompanionRelocatedApkRelativePath = "Library/RemoteControlAndroidBuild/app/outputs/apk/debug/app-debug.apk";
        private const string AndroidDependencyRootRelativePath = "Library/RemoteControlAndroidDeps";
        private const string DefaultCompanionPackageId = RemoteControlEditorBuildSettings.DefaultAndroidCompanionPackageId;
        private const string DefaultAndroidOutputDirectory = RemoteControlEditorBuildSettings.DefaultAndroidOutputDirectory;
        private const string LegacyAndroidOutputDirectory = "Builds/AndroidCompanion";
        private const double ApkSourceFreshnessToleranceSeconds = 2.0d;

        public static string GetAndroidProjectPath()
        {
            return Path.GetFullPath(Path.Combine(GetPackageRootPath(), AndroidCompanionProjectRelativePath));
        }

        public static string GetAndroidDependencyRootPath()
        {
            return Path.GetFullPath(Path.Combine(GetUnityProjectRootPath(), AndroidDependencyRootRelativePath));
        }

        public static string GetDebugApkPath()
        {
            if (TryResolveNewestExistingFile(GetBuildOutputApkCandidatePaths(), out var apkPath))
            {
                return apkPath;
            }

            return Path.GetFullPath(AndroidCompanionRelocatedApkRelativePath);
        }

        public static string GetConfiguredOutputDirectoryPath()
        {
            var settings = RemoteHostEditorBootstrap.BuildSettings;
            var rawOutputDirectory = settings == null ? null : settings.androidOutputDirectory;
            var outputDirectory = NormalizeOutputDirectory(rawOutputDirectory);
            return Path.GetFullPath(outputDirectory);
        }

        public static string GetConfiguredOutputApkPath()
        {
            var settings = RemoteHostEditorBootstrap.BuildSettings;
            var outputDirectory = GetConfiguredOutputDirectoryPath();

            var outputFileName = settings == null || string.IsNullOrWhiteSpace(settings.androidOutputApkName)
                ? RemoteControlEditorBuildSettings.DefaultAndroidOutputApkName
                : settings.androidOutputApkName.Trim();

            if (!outputFileName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
            {
                outputFileName += ".apk";
            }

            return Path.GetFullPath(Path.Combine(outputDirectory, outputFileName));
        }

        /// <summary>
        /// Ensures configured output folder exists and opens it in OS file explorer.
        /// </summary>
        public static bool OpenConfiguredOutputFolder()
        {
            try
            {
                var outputDirectory = GetConfiguredOutputDirectoryPath();
                if (string.IsNullOrWhiteSpace(outputDirectory))
                {
                    Debug.LogError("[RemoteControl] APK output directory is invalid.");
                    return false;
                }

                Directory.CreateDirectory(outputDirectory);
                EditorUtility.RevealInFinder(outputDirectory);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[RemoteControl] Failed to open APK output folder: {ex.Message}");
                return false;
            }
        }

        internal static string GetCompanionPackageId()
        {
            var settings = RemoteHostEditorBootstrap.BuildSettings;
            var configured = settings == null ? null : settings.androidCompanionPackageId;
            return string.IsNullOrWhiteSpace(configured) ? DefaultCompanionPackageId : configured.Trim();
        }

        private static string GetPackageRootPath()
        {
            var embeddedPath = Path.GetFullPath(Path.Combine(GetUnityProjectRootPath(), "Packages", PackageFolderCurrent));
            if (Directory.Exists(embeddedPath))
            {
                return embeddedPath;
            }

            try
            {
                var packageInfo = PackageManagerPackageInfo
                    .GetAllRegisteredPackages()
                    .FirstOrDefault(info => string.Equals(info.name, PackageFolderCurrent, StringComparison.OrdinalIgnoreCase));
                if (packageInfo != null && !string.IsNullOrWhiteSpace(packageInfo.resolvedPath) && Directory.Exists(packageInfo.resolvedPath))
                {
                    return Path.GetFullPath(packageInfo.resolvedPath);
                }
            }
            catch
            {
                // Ignore package manager query failures and use embedded fallback.
            }

            return embeddedPath;
        }

        private static string GetUnityProjectRootPath()
        {
            try
            {
                var assetsPath = Application.dataPath;
                if (!string.IsNullOrWhiteSpace(assetsPath))
                {
                    var root = Path.GetFullPath(Path.Combine(assetsPath, ".."));
                    if (Directory.Exists(root))
                    {
                        return root;
                    }
                }
            }
            catch
            {
                // Ignore path resolution failures and fall back to current working directory.
            }

            return Path.GetFullPath(".");
        }

        private static string NormalizeOutputDirectory(string configuredDirectory)
        {
            if (string.IsNullOrWhiteSpace(configuredDirectory))
            {
                return DefaultAndroidOutputDirectory;
            }

            var trimmed = configuredDirectory.Trim();
            var normalized = trimmed.Replace('\\', '/');
            if (string.Equals(normalized, LegacyAndroidOutputDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return DefaultAndroidOutputDirectory;
            }

            return trimmed;
        }

        private static string GetLegacyAndroidDependencyRootPath(string projectPath)
        {
            return Path.Combine(projectPath, "app", "libs");
        }

        private static bool HasRuntimeArtifacts(string runtimeDirPath)
        {
            return !string.IsNullOrWhiteSpace(runtimeDirPath)
                   && Directory.Exists(runtimeDirPath)
                   && Directory
                       .EnumerateFiles(runtimeDirPath, "*.*", SearchOption.TopDirectoryOnly)
                       .Any(filePath => filePath.EndsWith(".aar", StringComparison.OrdinalIgnoreCase)
                                        || filePath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasDependencyPayload(string dependencyRootPath)
        {
            if (string.IsNullOrWhiteSpace(dependencyRootPath) || !Directory.Exists(dependencyRootPath))
            {
                return false;
            }

            var hasWebRtcAar = File.Exists(Path.Combine(dependencyRootPath, WebRtcAarFileName));
            var hasWebRtcSha = File.Exists(Path.Combine(dependencyRootPath, WebRtcShaFileName));
            var hasRuntime = HasRuntimeArtifacts(Path.Combine(dependencyRootPath, "runtime"));
            return hasWebRtcAar && hasWebRtcSha && hasRuntime;
        }

        private static string ResolveDependencyRootForBuild(string projectPath)
        {
            var preferred = GetAndroidDependencyRootPath();
            if (HasDependencyPayload(preferred))
            {
                return preferred;
            }

            var legacy = GetLegacyAndroidDependencyRootPath(projectPath);
            if (HasDependencyPayload(legacy))
            {
                return legacy;
            }

            return preferred;
        }

        private static string BuildGradleDependencyPropertyArgument(string dependencyRootPath)
        {
            return $"-P{AndroidDependencyPropertyName}=\"{dependencyRootPath}\"";
        }

        private static string ResolveBestExistingApkPath()
        {
            if (TryResolveNewestExistingFile(GetInstallApkCandidatePaths(), out var apkPath))
            {
                return apkPath;
            }

            return GetConfiguredOutputApkPath();
        }

        // Resolves an install target APK path from preferred output, then debug output fallback.
        private static bool TryResolveInstallApkPath(out string apkPath, out string reason)
        {
            apkPath = ResolveBestExistingApkPath();
            if (string.IsNullOrWhiteSpace(apkPath) || !File.Exists(apkPath))
            {
                reason = $"APK not found. Build first ({GetConfiguredOutputApkPath()}).";
                return false;
            }

            if (!TryValidateApkFreshnessAgainstSources(apkPath, out reason))
            {
                return false;
            }

            var apkInfo = new FileInfo(apkPath);
            reason = $"Ready (target: {apkInfo.FullName}, updated {apkInfo.LastWriteTime:yyyy-MM-dd HH:mm:ss})";
            return true;
        }

        private static IEnumerable<string> GetBuildOutputApkCandidatePaths()
        {
            // Gradle build dir is relocated into Library/, but keep legacy fallback for older layouts.
            yield return Path.GetFullPath(AndroidCompanionRelocatedApkRelativePath);
            yield return Path.GetFullPath(Path.Combine(GetAndroidProjectPath(), AndroidCompanionLegacyApkRelativePath));
        }

        private static IEnumerable<string> GetInstallApkCandidatePaths()
        {
            yield return GetConfiguredOutputApkPath();
            foreach (var candidate in GetBuildOutputApkCandidatePaths())
            {
                yield return candidate;
            }
        }

        private static bool TryResolveNewestExistingFile(IEnumerable<string> candidatePaths, out string resolvedPath)
        {
            resolvedPath = null;
            if (candidatePaths == null)
            {
                return false;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bestWriteTimeUtc = DateTime.MinValue;
            foreach (var candidatePath in candidatePaths)
            {
                if (string.IsNullOrWhiteSpace(candidatePath))
                {
                    continue;
                }

                var fullPath = Path.GetFullPath(candidatePath);
                if (!seen.Add(fullPath) || !File.Exists(fullPath))
                {
                    continue;
                }

                var writeTimeUtc = File.GetLastWriteTimeUtc(fullPath);
                if (writeTimeUtc > bestWriteTimeUtc)
                {
                    bestWriteTimeUtc = writeTimeUtc;
                    resolvedPath = fullPath;
                }
            }

            return !string.IsNullOrWhiteSpace(resolvedPath);
        }

        private static bool TryValidateApkFreshnessAgainstSources(string apkPath, out string reason)
        {
            reason = "Ready";
            if (string.IsNullOrWhiteSpace(apkPath) || !File.Exists(apkPath))
            {
                reason = "APK path is missing.";
                return false;
            }

            if (!TryGetLatestCompanionSourceWriteUtc(out var latestSourceWriteUtc, out var latestSourcePath))
            {
                // Fail-open for source timestamp scan issues; install can still proceed.
                return true;
            }

            var apkWriteTimeUtc = File.GetLastWriteTimeUtc(apkPath);
            if (apkWriteTimeUtc.AddSeconds(ApkSourceFreshnessToleranceSeconds) < latestSourceWriteUtc)
            {
                reason =
                    $"APK is stale (apk: {File.GetLastWriteTime(apkPath):yyyy-MM-dd HH:mm:ss}, " +
                    $"latest source: {latestSourceWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} @ {latestSourcePath}). " +
                    "Run 'Build Client APK' first.";
                return false;
            }

            return true;
        }

        private static bool TryGetLatestCompanionSourceWriteUtc(out DateTime latestWriteUtc, out string latestSourcePath)
        {
            latestWriteUtc = DateTime.MinValue;
            latestSourcePath = string.Empty;

            var projectPath = GetAndroidProjectPath();
            if (!Directory.Exists(projectPath))
            {
                return false;
            }

            var candidates = new List<string>();
            var rootBuildGradle = Path.Combine(projectPath, "build.gradle.kts");
            var appBuildGradle = Path.Combine(projectPath, "app", "build.gradle.kts");
            var settingsGradle = Path.Combine(projectPath, "settings.gradle.kts");
            var gradleProperties = Path.Combine(projectPath, "gradle.properties");
            if (File.Exists(rootBuildGradle))
            {
                candidates.Add(rootBuildGradle);
            }

            if (File.Exists(appBuildGradle))
            {
                candidates.Add(appBuildGradle);
            }

            if (File.Exists(settingsGradle))
            {
                candidates.Add(settingsGradle);
            }

            if (File.Exists(gradleProperties))
            {
                candidates.Add(gradleProperties);
            }

            var sourceRoot = Path.Combine(projectPath, "app", "src");
            if (Directory.Exists(sourceRoot))
            {
                var patterns = new[] { "*.kt", "*.java", "*.xml", "*.kts", "*.gradle", "*.properties", "*.pro" };
                foreach (var pattern in patterns)
                {
                    foreach (var filePath in Directory.EnumerateFiles(sourceRoot, pattern, SearchOption.AllDirectories))
                    {
                        candidates.Add(filePath);
                    }
                }
            }

            if (candidates.Count <= 0)
            {
                return false;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sourcePath in candidates)
            {
                if (string.IsNullOrWhiteSpace(sourcePath))
                {
                    continue;
                }

                var normalizedPath = Path.GetFullPath(sourcePath);
                if (!seen.Add(normalizedPath) || !File.Exists(normalizedPath))
                {
                    continue;
                }

                var writeUtc = File.GetLastWriteTimeUtc(normalizedPath);
                if (writeUtc > latestWriteUtc)
                {
                    latestWriteUtc = writeUtc;
                    latestSourcePath = normalizedPath;
                }
            }

            return latestWriteUtc > DateTime.MinValue;
        }

        private static bool TryResolveBuildOutputApkPath(out string apkPath, out string reason)
        {
            if (!TryResolveNewestExistingFile(GetBuildOutputApkCandidatePaths(), out apkPath) ||
                string.IsNullOrWhiteSpace(apkPath) ||
                !File.Exists(apkPath))
            {
                reason = $"Build output APK not found. Candidates: {string.Join(", ", GetBuildOutputApkCandidatePaths())}";
                return false;
            }

            reason = "Ready";
            return true;
        }

        private static bool ExportBuiltApkToConfiguredPath(string sourceApkPath)
        {
            if (!File.Exists(sourceApkPath))
            {
                Debug.LogError($"[RemoteControl] Build succeeded but source APK not found: {sourceApkPath}");
                return false;
            }

            var destinationApkPath = GetConfiguredOutputApkPath();
            if (string.Equals(
                    Path.GetFullPath(sourceApkPath),
                    Path.GetFullPath(destinationApkPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                var sourceInfo = new FileInfo(sourceApkPath);
                Debug.Log($"[RemoteControl] APK ready: {sourceInfo.FullName} (updated {sourceInfo.LastWriteTime:yyyy-MM-dd HH:mm:ss})");
                return true;
            }

            var destinationDirectory = Path.GetDirectoryName(destinationApkPath);
            if (string.IsNullOrWhiteSpace(destinationDirectory))
            {
                Debug.LogError($"[RemoteControl] Invalid APK output path: {destinationApkPath}");
                return false;
            }

            Directory.CreateDirectory(destinationDirectory);
            File.Copy(sourceApkPath, destinationApkPath, true);
            var destinationInfo = new FileInfo(destinationApkPath);
            Debug.Log($"[RemoteControl] APK exported: {destinationInfo.FullName} (updated {destinationInfo.LastWriteTime:yyyy-MM-dd HH:mm:ss})");
            return true;
        }
    }
}

