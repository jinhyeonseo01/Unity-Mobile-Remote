using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private static List<string> GetInstalledSdkDirectoryNames(string sdkRoot, params string[] relativeSegments)
        {
            var root = CombineIfNotNull(sdkRoot, relativeSegments);
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                return new List<string>();
            }

            try
            {
                return Directory
                    .GetDirectories(root)
                    .Select(Path.GetFileName)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .OrderByDescending(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static HashSet<int> GetInstalledAndroidPlatformApiLevels(string sdkRoot)
        {
            var levels = new HashSet<int>();
            foreach (var platform in GetInstalledSdkDirectoryNames(sdkRoot, "platforms"))
            {
                if (!platform.StartsWith("android-", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var apiSuffix = platform.Substring("android-".Length);
                if (int.TryParse(apiSuffix, NumberStyles.Integer, CultureInfo.InvariantCulture, out var apiLevel))
                {
                    levels.Add(apiLevel);
                }
            }

            return levels;
        }

        private static bool TryResolveCompanionCompileSdkVersion(
            string sdkRoot,
            string projectPath,
            out int compileSdkVersion,
            out string status)
        {
            var minimumCompileSdk = ReadCompanionMinimumCompileSdkVersion(projectPath, out _);
            return TryResolveCompanionCompileSdkVersion(
                sdkRoot,
                projectPath,
                minimumCompileSdk,
                targetSdkOverride: null,
                out compileSdkVersion,
                out status);
        }

        private static bool TryResolveCompanionCompileSdkVersion(
            string sdkRoot,
            string projectPath,
            int? minimumCompileSdkOverride,
            int? targetSdkOverride,
            out int compileSdkVersion,
            out string status)
        {
            compileSdkVersion = 0;
            if (string.IsNullOrWhiteSpace(sdkRoot) || !Directory.Exists(sdkRoot))
            {
                status = "Android SDK path is missing.";
                return false;
            }

            var installedPlatforms = GetInstalledAndroidPlatformApiLevels(sdkRoot)
                .OrderByDescending(apiLevel => apiLevel)
                .ToArray();
            if (installedPlatforms.Length == 0)
            {
                status = "No Android platforms installed in SDK.";
                return false;
            }

            var minimumCompileSdk = minimumCompileSdkOverride ?? ReadCompanionMinimumCompileSdkVersion(projectPath, out _);
            var targetSdk = ResolveCompanionTargetSdkVersion(projectPath, targetSdkOverride, out _);
            // compileSdk must satisfy both the Gradle project's minimum floor and any
            // targetSdk override the user selected in the editor.
            var minimumAllowedCompileSdk = new[] { minimumCompileSdk, targetSdk }
                .Where(value => value.HasValue)
                .Select(value => value.Value)
                .DefaultIfEmpty(0)
                .Max();

            var selectedCompileSdk = installedPlatforms
                .FirstOrDefault(apiLevel => apiLevel >= minimumAllowedCompileSdk);
            if (selectedCompileSdk <= 0)
            {
                var installedSummary = string.Join(", ", installedPlatforms.Select(apiLevel => $"android-{apiLevel}"));
                status = minimumAllowedCompileSdk > 0
                    ? $"No installed Android platform meets minimum compileSdk {minimumAllowedCompileSdk}. Installed: {installedSummary}."
                    : $"No usable Android platform found in SDK. Installed: {installedSummary}.";
                return false;
            }

            compileSdkVersion = selectedCompileSdk;
            status = minimumAllowedCompileSdk > 0
                ? $"compileSdk {selectedCompileSdk} (auto, minimum {minimumAllowedCompileSdk})"
                : $"compileSdk {selectedCompileSdk} (auto)";
            return true;
        }

        private static int? GetConfiguredAndroidTargetSdkOverrideOrNull()
        {
            var settings = RemoteHostEditorBootstrap.BuildSettings;
            if (settings == null)
            {
                return null;
            }

            return settings.androidTargetSdkOverride > 0 ? settings.androidTargetSdkOverride : null;
        }

        private static int? ReadCompanionMinimumCompileSdkVersion(string projectPath, out string status)
        {
            var buildGradlePath = CombineIfNotNull(projectPath, "app", "build.gradle.kts");
            if (string.IsNullOrWhiteSpace(buildGradlePath) || !File.Exists(buildGradlePath))
            {
                status = $"{AndroidCompanionGradleRelativePath} missing";
                return null;
            }

            return ReadGradleIntValue(
                buildGradlePath,
                @"(?m)^\s*val\s+minimumCompileSdk\s*=\s*(\d+)\s*$",
                $"minimumCompileSdk not found in {AndroidCompanionGradleRelativePath}",
                "minimumCompileSdk unreadable",
                out status);
        }

        private static int? ResolveCompanionTargetSdkVersion(string projectPath, int? targetSdkOverride, out string status)
        {
            var configuredOverride = targetSdkOverride ?? GetConfiguredAndroidTargetSdkOverrideOrNull();
            if (configuredOverride.HasValue)
            {
                status = $"targetSdk override {configuredOverride.Value}";
                return configuredOverride.Value;
            }

            return ReadCompanionDefaultTargetSdkVersion(projectPath, out status);
        }

        private static int? ReadCompanionDefaultTargetSdkVersion(string projectPath, out string status)
        {
            var buildGradlePath = CombineIfNotNull(projectPath, "app", "build.gradle.kts");
            if (string.IsNullOrWhiteSpace(buildGradlePath) || !File.Exists(buildGradlePath))
            {
                status = $"{AndroidCompanionGradleRelativePath} missing";
                return null;
            }

            return ReadGradleIntValue(
                buildGradlePath,
                @"(?m)^\s*val\s+companionTargetSdk\s*=\s*(\d+)\s*$|(?m)^\s*targetSdk\s*=\s*(\d+)\s*$",
                $"targetSdk not found in {AndroidCompanionGradleRelativePath}",
                "targetSdk unreadable",
                out status);
        }

        private static int? ReadGradleIntValue(
            string buildGradlePath,
            string pattern,
            string notFoundStatus,
            string readErrorPrefix,
            out string status)
        {
            try
            {
                var match = Regex.Match(
                    File.ReadAllText(buildGradlePath),
                    pattern,
                    RegexOptions.CultureInvariant);
                if (match.Success)
                {
                    for (var groupIndex = 1; groupIndex < match.Groups.Count; groupIndex++)
                    {
                        var group = match.Groups[groupIndex];
                        if (!group.Success)
                        {
                            continue;
                        }

                        if (int.TryParse(group.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                        {
                            status = $"{Path.GetFileNameWithoutExtension(buildGradlePath)} => {value}";
                            return value;
                        }
                    }
                }

                status = notFoundStatus;
                return null;
            }
            catch (Exception ex)
            {
                status = $"{readErrorPrefix}: {ex.Message}";
                return null;
            }
        }

        private static string DescribeSdkManagerPackage(string sdkManagerPath)
        {
            if (string.IsNullOrWhiteSpace(sdkManagerPath))
            {
                return "cmdline-tools missing";
            }

            try
            {
                var binDirectory = Path.GetDirectoryName(sdkManagerPath);
                var toolsDirectory = string.IsNullOrWhiteSpace(binDirectory) ? null : Path.GetDirectoryName(binDirectory);
                var folderName = Path.GetFileName(toolsDirectory);
                if (!string.IsNullOrWhiteSpace(folderName))
                {
                    return $"cmdline-tools {folderName}";
                }
            }
            catch
            {
                // Fall through to short path formatting.
            }

            return $"sdkmanager {ShortPath(sdkManagerPath)}";
        }

        private static bool VerifyAndroidSdkLicenseState(string sdkRoot, out string status)
        {
            if (string.IsNullOrWhiteSpace(sdkRoot) || !Directory.Exists(sdkRoot))
            {
                status = "Android SDK path is missing.";
                return false;
            }

            var licensePath = Path.Combine(sdkRoot, "licenses", "android-sdk-license");
            if (!File.Exists(licensePath))
            {
                status = $"License file missing: {licensePath}";
                return false;
            }

            try
            {
                var accepted = File.ReadAllLines(licensePath)
                    .Select(line => line.Trim().ToLowerInvariant())
                    .Where(line => !string.IsNullOrWhiteSpace(line))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                if (AcceptedAndroidSdkLicenseHashes.Any(hash => accepted.Contains(hash)))
                {
                    status = "android-sdk-license";
                    return true;
                }

                status = "android-sdk-license is present but required hashes are missing.";
                return false;
            }
            catch (Exception ex)
            {
                status = ex.Message;
                return false;
            }
        }

        private static bool VerifyAndroidSdkPackagesForCompanion(string sdkRoot, string projectPath, out string status)
        {
            return VerifyAndroidSdkPackagesForCompanion(sdkRoot, projectPath, null, null, out _, out status);
        }

        internal static bool VerifyAndroidSdkPackagesForCompanion(string sdkRoot, int? requiredApiLevel, out string status)
        {
            return VerifyAndroidSdkPackagesForCompanion(sdkRoot, null, requiredApiLevel, null, out _, out status);
        }

        internal static bool VerifyAndroidSdkLicenseStateForTests(string sdkRoot, out string status)
        {
            return VerifyAndroidSdkLicenseState(sdkRoot, out status);
        }

        internal static string ResolveSdkManagerExecutableForTests(string sdkRoot)
        {
            return ResolveSdkManagerExecutable(sdkRoot);
        }

        internal static string ResolvePreferredToolchainSourceLabelForTests(
            string embeddedSdkRoot,
            string embeddedJdkRoot,
            string embeddedNdkRoot,
            string externalSdkRoot,
            string externalJdkRoot,
            string externalNdkRoot,
            string gradleExecutable)
        {
            var selected = SelectPreferredToolchain(new[]
            {
                CreateToolchainCandidate(EditorEmbeddedToolchainSourceLabel, embeddedSdkRoot, embeddedJdkRoot, embeddedNdkRoot, gradleExecutable),
                CreateToolchainCandidate(ExternalToolsToolchainSourceLabel, externalSdkRoot, externalJdkRoot, externalNdkRoot, gradleExecutable),
            });

            return selected?.sourceLabel;
        }

        internal static bool TryResolveCompanionCompileSdkVersionForTests(
            string sdkRoot,
            int minimumCompileSdk,
            int? targetSdkOverride,
            out int compileSdkVersion,
            out string status)
        {
            return TryResolveCompanionCompileSdkVersion(
                sdkRoot,
                projectPath: null,
                minimumCompileSdkOverride: minimumCompileSdk,
                targetSdkOverride: targetSdkOverride,
                compileSdkVersion: out compileSdkVersion,
                status: out status);
        }

        private static bool VerifyAndroidSdkPackagesForCompanion(
            string sdkRoot,
            string projectPath,
            int? minimumCompileSdk,
            int? targetSdkOverride,
            out int resolvedCompileSdk,
            out string status)
        {
            resolvedCompileSdk = 0;
            if (string.IsNullOrWhiteSpace(sdkRoot) || !Directory.Exists(sdkRoot))
            {
                status = "Android SDK path is missing.";
                return false;
            }

            var buildToolsVersions = GetInstalledSdkDirectoryNames(sdkRoot, "build-tools");
            if (buildToolsVersions.Count == 0)
            {
                status = "No build-tools installed in SDK.";
                return false;
            }

            if (!TryResolveCompanionCompileSdkVersion(
                    sdkRoot,
                    projectPath,
                    minimumCompileSdk,
                    targetSdkOverride,
                    out resolvedCompileSdk,
                    out var compileSdkStatus))
            {
                status = compileSdkStatus;
                return false;
            }

            var sdkManager = ResolveSdkManagerExecutable(sdkRoot);
            if (string.IsNullOrWhiteSpace(sdkManager))
            {
                status = "sdkmanager executable not found under Android SDK.";
                return false;
            }

            status = $"{compileSdkStatus}, build-tools {buildToolsVersions[0]}, {DescribeSdkManagerPackage(sdkManager)}";
            return true;
        }

        public static string GetCompatibilityAdvisorySummary()
        {
            return ResolveAndroidGradlePluginCompatibilityAdvisory(GetAndroidProjectPath());
        }

        private static string ResolveAndroidGradlePluginCompatibilityAdvisory(string projectPath)
        {
            if (string.IsNullOrWhiteSpace(projectPath) || !Directory.Exists(projectPath))
            {
                return string.Empty;
            }

            if (!TryResolveCompanionCompileSdkVersion(
                    ResolveAndroidToolchain(projectPath)?.sdkRoot,
                    projectPath,
                    out var compileSdkVersion,
                    out _))
            {
                return string.Empty;
            }

            var rootBuildGradlePath = CombineIfNotNull(projectPath, "build.gradle.kts");
            if (!TryReadAndroidGradlePluginVersion(rootBuildGradlePath, out var agpVersion, out _))
            {
                return string.Empty;
            }

            if (!TryResolveMaxTestedCompileSdkForAgp(agpVersion, out var maxTestedCompileSdk))
            {
                return string.Empty;
            }

            if (compileSdkVersion <= maxTestedCompileSdk)
            {
                return string.Empty;
            }

            return
                $"AGP {agpVersion} was tested up to compileSdk {maxTestedCompileSdk}; " +
                $"current selection is compileSdk {compileSdkVersion}. Build can continue, but compatibility should be reviewed.";
        }

        private static bool TryReadAndroidGradlePluginVersion(
            string rootBuildGradlePath,
            out string agpVersion,
            out string status)
        {
            agpVersion = null;
            status = null;
            if (string.IsNullOrWhiteSpace(rootBuildGradlePath) || !File.Exists(rootBuildGradlePath))
            {
                status = "Android root build.gradle.kts missing.";
                return false;
            }

            try
            {
                var text = File.ReadAllText(rootBuildGradlePath);
                var match = Regex.Match(
                    text,
                    @"id\(""com\.android\.application""\)\s+version\s+""([^""]+)""",
                    RegexOptions.CultureInvariant);
                if (!match.Success)
                {
                    status = "Android Gradle plugin version not found.";
                    return false;
                }

                agpVersion = match.Groups[1].Value.Trim();
                status = $"AGP {agpVersion}";
                return !string.IsNullOrWhiteSpace(agpVersion);
            }
            catch (Exception ex)
            {
                status = ex.Message;
                return false;
            }
        }

        private static bool TryResolveMaxTestedCompileSdkForAgp(string agpVersion, out int maxTestedCompileSdk)
        {
            maxTestedCompileSdk = 0;
            if (string.IsNullOrWhiteSpace(agpVersion))
            {
                return false;
            }

            // Keep this table intentionally small and conservative.
            // Unknown versions emit no advisory rather than guessing.
            var normalizedVersion = agpVersion.Trim();
            if (normalizedVersion.StartsWith("8.7.", StringComparison.Ordinal))
            {
                maxTestedCompileSdk = 35;
                return true;
            }

            return false;
        }

        internal static string ResolveAndroidGradlePluginCompatibilityAdvisoryForTests(string rootBuildGradlePath, int compileSdkVersion)
        {
            if (!TryReadAndroidGradlePluginVersion(rootBuildGradlePath, out var agpVersion, out _))
            {
                return string.Empty;
            }

            if (!TryResolveMaxTestedCompileSdkForAgp(agpVersion, out var maxTestedCompileSdk))
            {
                return string.Empty;
            }

            return compileSdkVersion > maxTestedCompileSdk
                ? $"AGP {agpVersion} was tested up to compileSdk {maxTestedCompileSdk}; current selection is compileSdk {compileSdkVersion}. Build can continue, but compatibility should be reviewed."
                : string.Empty;
        }
    }
}
