using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private const string AndroidDependencyPropertyName = "remoteControlDepsDir";
        private const string AndroidCompileSdkPropertyName = "remoteControlCompileSdk";
        private const string AndroidTargetSdkPropertyName = "remoteControlTargetSdk";
        private const string AndroidPlayerFolder = "AndroidPlayer";
        private const string AndroidCompanionGradleRelativePath = "app/build.gradle.kts";
        private const string LocalPropertiesFileName = "local.properties";
        private const string LocalGradleCacheRootFolder = "Library/RemoteControlGradleCache";
        private const string LocalGradleCacheSubFolder = "unity-remotecontrol-android";
        private const string LocalGradleWrapperDistsRelativePath = "wrapper/dists";
        private const string EditorEmbeddedToolchainSourceLabel = "Editor Embedded";
        private const string ExternalToolsToolchainSourceLabel = "External Tools";
        private static readonly string[] AcceptedAndroidSdkLicenseHashes =
        {
            // Known hashes used by Android SDK manager license acceptance files.
            "24333f8a63b6825ea9c5514f83c2829b004d1fee",
            "d56f5187479451eabf01fb78af6dfcb131a6481e",
            "8933bad161af4178b1185d1a37fbf41ea5269c55",
        };

        private sealed class AndroidToolchainPaths
        {
            public string sourceLabel;
            public string sdkRoot;
            public string ndkRoot;
            public string jdkRoot;
            public string gradleExecutable;
            public string adbExecutable;
            public string sdkManagerExecutable;
        }

        private static bool TryBuildGradleCompileSdkPropertyArgument(
            AndroidToolchainPaths toolchain,
            string projectPath,
            out string argument,
            out string status)
        {
            argument = null;
            if (!TryResolveCompanionCompileSdkVersion(toolchain?.sdkRoot, projectPath, out var compileSdkVersion, out status))
            {
                return false;
            }

            argument = $"-P{AndroidCompileSdkPropertyName}={compileSdkVersion.ToString(CultureInfo.InvariantCulture)}";
            status = $"compileSdk {compileSdkVersion}";
            return true;
        }

        private static string BuildGradleTargetSdkPropertyArgument()
        {
            var configuredOverride = GetConfiguredAndroidTargetSdkOverrideOrNull();
            if (!configuredOverride.HasValue)
            {
                return null;
            }

            // targetSdk remains opt-in. compileSdk can auto-follow, but targetSdk only moves
            // when the user explicitly asks for it through the editor settings asset.
            return $"-P{AndroidTargetSdkPropertyName}={configuredOverride.Value.ToString(CultureInfo.InvariantCulture)}";
        }

        private static string JoinGradleArguments(params string[] parts)
        {
            return string.Join(" ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        }

        public static string GetAndroidToolchainSummary()
        {
            var toolchain = ResolveAndroidToolchain(GetAndroidProjectPath());
            return FormatToolchainSummary(toolchain);
        }

        public static string GetAndroidTargetSdkStatusSummary()
        {
            var projectPath = GetAndroidProjectPath();
            var defaultTargetSdk = ReadCompanionDefaultTargetSdkVersion(projectPath, out var defaultStatus);
            var configuredOverride = GetConfiguredAndroidTargetSdkOverrideOrNull();
            if (configuredOverride.HasValue)
            {
                return defaultTargetSdk.HasValue
                    ? $"Override ({configuredOverride.Value}, default {defaultTargetSdk.Value})"
                    : $"Override ({configuredOverride.Value})";
            }

            return defaultTargetSdk.HasValue
                ? $"Default ({defaultTargetSdk.Value})"
                : $"Unknown ({defaultStatus})";
        }

        public static string GetLocalGradleUserHomePath()
        {
            return Path.GetFullPath(Path.Combine(GetUnityProjectRootPath(), LocalGradleCacheRootFolder, LocalGradleCacheSubFolder));
        }

        public static string GetLocalGradleCacheStatusSummary()
        {
            return VerifyLocalGradleCacheReady(out var status)
                ? $"Ready ({status})"
                : $"Missing ({status})";
        }

        public static string GetAndroidSdkPackagesStatusSummary()
        {
            var projectPath = GetAndroidProjectPath();
            var toolchain = ResolveAndroidToolchain(projectPath);
            return VerifyAndroidSdkPackagesForCompanion(toolchain?.sdkRoot, projectPath, out var status)
                ? $"Ready ({status})"
                : $"Missing ({status})";
        }

        public static bool IsAndroidSdkPackagesReady(out string reason)
        {
            var projectPath = GetAndroidProjectPath();
            var toolchain = ResolveAndroidToolchain(projectPath);
            return VerifyAndroidSdkPackagesForCompanion(toolchain?.sdkRoot, projectPath, out reason);
        }

        public static string GetAndroidSdkLicenseStatusSummary()
        {
            var toolchain = ResolveAndroidToolchain(GetAndroidProjectPath());
            return VerifyAndroidSdkLicenseState(toolchain?.sdkRoot, out var status)
                ? $"Accepted ({status})"
                : $"Needs Acceptance ({status})";
        }

        public static bool IsAndroidSdkLicenseReady(out string reason)
        {
            var toolchain = ResolveAndroidToolchain(GetAndroidProjectPath());
            return VerifyAndroidSdkLicenseState(toolchain?.sdkRoot, out reason);
        }

        internal static bool IsBuildToolchainReady(out string reason)
        {
            var toolchain = ResolveAndroidToolchain(GetAndroidProjectPath());
            return TryValidateBuildToolchain(toolchain, out reason);
        }

        private static bool PathHasDirectoryPart(string executable)
        {
            return !string.IsNullOrWhiteSpace(Path.GetDirectoryName(executable));
        }

        private static string EscapeArgumentsForBash(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
            {
                return string.Empty;
            }

            return arguments
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");
        }

        private static string CombineIfNotNull(string basePath, params string[] paths)
        {
            if (string.IsNullOrWhiteSpace(basePath))
            {
                return null;
            }

            var current = basePath;
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                current = Path.Combine(current, path);
            }

            return current;
        }

        private static string BuildAffirmativeInputLines(int count)
        {
            if (count <= 0)
            {
                count = 1;
            }

            var builder = new StringBuilder(count * 2);
            for (var i = 0; i < count; i++)
            {
                builder.Append("y");
                builder.AppendLine();
            }

            return builder.ToString();
        }

        private static string ShortPath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? "-" : path.Replace("\\", "/");
        }

        private static string FormatToolchainSummary(AndroidToolchainPaths toolchain)
        {
            if (toolchain == null)
            {
                return "Toolchain unavailable";
            }

            return
                $"Source={toolchain.sourceLabel ?? "-"}, " +
                $"SDK={ShortPath(toolchain.sdkRoot)}, " +
                $"JDK={ShortPath(toolchain.jdkRoot)}, " +
                $"NDK={ShortPath(toolchain.ndkRoot)}, " +
                $"Gradle={ShortPath(toolchain.gradleExecutable)}, " +
                $"ADB={ShortPath(ResolveAdbExecutable(toolchain))}";
        }

        private static string SummarizeProcessOutput(string text, int maxLines = 3, int maxChars = 280)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "-";
            }

            var lines = text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToArray();
            if (lines.Length == 0)
            {
                return "-";
            }

            var selected = lines.Skip(Math.Max(0, lines.Length - Math.Max(1, maxLines)));
            var summary = string.Join(" | ", selected);
            if (summary.Length > maxChars)
            {
                summary = summary.Substring(summary.Length - maxChars);
            }

            return summary;
        }

        private static bool IsWindows()
        {
            return Application.platform == RuntimePlatform.WindowsEditor;
        }
    }
}
