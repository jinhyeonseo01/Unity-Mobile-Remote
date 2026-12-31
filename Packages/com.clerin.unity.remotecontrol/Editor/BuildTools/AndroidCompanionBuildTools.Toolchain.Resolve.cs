using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private static AndroidToolchainPaths ResolveAndroidToolchain(string projectPath)
        {
            var androidPlayerRoot = ResolveUnityAndroidPlayerRoot();
            var gradleExecutable = ResolveGradleExecutable(androidPlayerRoot, projectPath);
            var embeddedSdkRoot = CombineIfNotNull(androidPlayerRoot, "SDK");
            var embeddedJdkRoot = CombineIfNotNull(androidPlayerRoot, "OpenJDK");
            var externalSdkRoot = ResolveExternalSdkRoot();
            var externalJdkRoot = ResolveExternalJdkRoot();
            var selected = SelectPreferredToolchain(new[]
            {
                CreateToolchainCandidate(
                    EditorEmbeddedToolchainSourceLabel,
                    embeddedSdkRoot,
                    embeddedJdkRoot,
                    ResolveNdkRoot(CombineIfNotNull(androidPlayerRoot, "NDK"), embeddedSdkRoot),
                    gradleExecutable),
                CreateToolchainCandidate(
                    ExternalToolsToolchainSourceLabel,
                    externalSdkRoot,
                    externalJdkRoot,
                    ResolveNdkRoot(ResolveDirectExternalNdkRoot(), externalSdkRoot),
                    gradleExecutable),
            });

            if (selected != null)
            {
                return selected;
            }

            return new AndroidToolchainPaths
            {
                gradleExecutable = gradleExecutable,
            };
        }

        private static AndroidToolchainPaths CreateToolchainCandidate(
            string sourceLabel,
            string sdkRoot,
            string jdkRoot,
            string ndkRoot,
            string gradleExecutable)
        {
            return new AndroidToolchainPaths
            {
                sourceLabel = sourceLabel,
                sdkRoot = Directory.Exists(sdkRoot) ? sdkRoot : null,
                jdkRoot = Directory.Exists(jdkRoot) ? jdkRoot : null,
                ndkRoot = Directory.Exists(ndkRoot) ? ndkRoot : null,
                gradleExecutable = gradleExecutable,
                adbExecutable = ResolveAdbExecutableFromSdk(sdkRoot),
                sdkManagerExecutable = ResolveSdkManagerExecutable(sdkRoot),
            };
        }

        private static AndroidToolchainPaths SelectPreferredToolchain(IEnumerable<AndroidToolchainPaths> candidates)
        {
            if (candidates == null)
            {
                return null;
            }

            AndroidToolchainPaths firstIncompleteCandidate = null;
            foreach (var candidate in candidates)
            {
                if (candidate == null)
                {
                    continue;
                }

                if (TryValidateBuildToolchain(candidate, out _))
                {
                    return candidate;
                }

                if (firstIncompleteCandidate == null && HasAnyToolchainPaths(candidate))
                {
                    firstIncompleteCandidate = candidate;
                }
            }

            return firstIncompleteCandidate;
        }

        private static bool HasAnyToolchainPaths(AndroidToolchainPaths toolchain)
        {
            return toolchain != null &&
                   (!string.IsNullOrWhiteSpace(toolchain.sdkRoot) ||
                    !string.IsNullOrWhiteSpace(toolchain.jdkRoot) ||
                    !string.IsNullOrWhiteSpace(toolchain.ndkRoot) ||
                    !string.IsNullOrWhiteSpace(toolchain.gradleExecutable));
        }

        private static bool ValidateBuildToolchain(AndroidToolchainPaths toolchain)
        {
            if (!TryValidateBuildToolchain(toolchain, out var reason))
            {
                Debug.LogError($"[RemoteControl] {reason}");
                return false;
            }

            Debug.Log($"[RemoteControl] Android toolchain resolved. {FormatToolchainSummary(toolchain)}");
            return true;
        }

        private static bool TryValidateBuildToolchain(AndroidToolchainPaths toolchain, out string reason)
        {
            if (toolchain == null)
            {
                reason = "Android toolchain resolution failed.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(toolchain.sdkRoot) || !Directory.Exists(toolchain.sdkRoot))
            {
                reason = $"Android SDK not found for {toolchain.sourceLabel ?? "selected toolchain"}. Install Android Build Support or update External Tools paths.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(toolchain.jdkRoot) || !Directory.Exists(toolchain.jdkRoot))
            {
                reason = $"Android OpenJDK not found for {toolchain.sourceLabel ?? "selected toolchain"}.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(toolchain.gradleExecutable))
            {
                reason = "Gradle executable not found. Install Android module in Unity Hub or add Gradle to PATH.";
                return false;
            }

            reason = "OK";
            return true;
        }

        // Writes sdk/ndk locations so Gradle always uses Unity Hub-managed Android components.
        private static bool WriteLocalProperties(string projectPath, AndroidToolchainPaths toolchain)
        {
            if (string.IsNullOrWhiteSpace(projectPath))
            {
                return false;
            }

            try
            {
                var localPropertiesPath = Path.Combine(projectPath, LocalPropertiesFileName);
                var lines = new List<string>();

                if (!string.IsNullOrWhiteSpace(toolchain?.sdkRoot) && Directory.Exists(toolchain.sdkRoot))
                {
                    lines.Add($"sdk.dir={EscapeLocalPropertiesPath(toolchain.sdkRoot)}");
                }

                if (!string.IsNullOrWhiteSpace(toolchain?.ndkRoot) && Directory.Exists(toolchain.ndkRoot))
                {
                    lines.Add($"ndk.dir={EscapeLocalPropertiesPath(toolchain.ndkRoot)}");
                }

                if (lines.Count == 0)
                {
                    Debug.LogError("[RemoteControl] Cannot write local.properties because SDK path is missing.");
                    return false;
                }

                File.WriteAllLines(localPropertiesPath, lines);
                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                if (!string.IsNullOrWhiteSpace(toolchain?.sdkRoot) && Directory.Exists(toolchain.sdkRoot))
                {
                    Debug.LogWarning(
                        $"[RemoteControl] local.properties write skipped (read-only project path). " +
                        $"Continuing with SDK/NDK environment variables. Detail: {ex.Message}");
                    return true;
                }

                Debug.LogError($"[RemoteControl] Failed to write local.properties: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[RemoteControl] Failed to write local.properties: {ex.Message}");
                return false;
            }
        }

        private static IDictionary<string, string> BuildProcessEnvironment(AndroidToolchainPaths toolchain)
        {
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (toolchain == null)
            {
                return environment;
            }

            var localGradleHome = GetLocalGradleUserHomePath();
            if (!string.IsNullOrWhiteSpace(localGradleHome))
            {
                try
                {
                    Directory.CreateDirectory(localGradleHome);
                    // Keep Gradle downloads/caches inside the project for deterministic one-click builds.
                    environment["GRADLE_USER_HOME"] = localGradleHome;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] Failed to create local GRADLE_USER_HOME folder: {ex.Message}");
                }
            }

            if (!string.IsNullOrWhiteSpace(toolchain.jdkRoot) && Directory.Exists(toolchain.jdkRoot))
            {
                environment["JAVA_HOME"] = toolchain.jdkRoot;
            }

            if (!string.IsNullOrWhiteSpace(toolchain.sdkRoot) && Directory.Exists(toolchain.sdkRoot))
            {
                environment["ANDROID_HOME"] = toolchain.sdkRoot;
                environment["ANDROID_SDK_ROOT"] = toolchain.sdkRoot;
            }

            if (!string.IsNullOrWhiteSpace(toolchain.ndkRoot) && Directory.Exists(toolchain.ndkRoot))
            {
                environment["ANDROID_NDK_HOME"] = toolchain.ndkRoot;
            }

            var pathSegments = new List<string>();
            if (!string.IsNullOrWhiteSpace(toolchain.jdkRoot))
            {
                pathSegments.Add(Path.Combine(toolchain.jdkRoot, "bin"));
            }

            if (!string.IsNullOrWhiteSpace(toolchain.sdkRoot))
            {
                pathSegments.Add(Path.Combine(toolchain.sdkRoot, "platform-tools"));
            }

            var sdkManagerBinDirectory = GetExecutableDirectory(toolchain.sdkManagerExecutable);
            if (!string.IsNullOrWhiteSpace(sdkManagerBinDirectory))
            {
                pathSegments.Add(sdkManagerBinDirectory);
            }

            var existingPath = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrWhiteSpace(existingPath))
            {
                pathSegments.Add(existingPath);
            }

            environment["PATH"] = string.Join(
                Path.PathSeparator.ToString(),
                pathSegments
                    .Where(segment => !string.IsNullOrWhiteSpace(segment))
                    .Distinct(StringComparer.OrdinalIgnoreCase));
            return environment;
        }

        private static string ResolveUnityAndroidPlayerRoot()
        {
            try
            {
                var contentsPath = EditorApplication.applicationContentsPath;
                if (string.IsNullOrWhiteSpace(contentsPath))
                {
                    return null;
                }

                var androidPlayerRoot = Path.Combine(contentsPath, "PlaybackEngines", AndroidPlayerFolder);
                if (Directory.Exists(androidPlayerRoot))
                {
                    return androidPlayerRoot;
                }
            }
            catch
            {
                // Ignore path resolution failures.
            }

            return null;
        }

        private static string ResolveExternalSdkRoot()
        {
            var candidates = new List<string>
            {
                TryGetExternalToolsPath("sdkRootPath"),
                TryGetExternalToolsPath("sdkRoot"),
            };

            return FirstExistingDirectory(candidates);
        }

        private static string ResolveExternalJdkRoot()
        {
            var candidates = new List<string>
            {
                TryGetExternalToolsPath("jdkRootPath"),
                TryGetExternalToolsPath("jdkRoot"),
            };

            return FirstExistingDirectory(candidates);
        }

        private static string ResolveDirectExternalNdkRoot()
        {
            return FirstExistingDirectory(new[]
            {
                TryGetExternalToolsPath("ndkRootPath"),
                TryGetExternalToolsPath("ndkRoot"),
            });
        }

        private static string ResolveNdkRoot(string directNdkRoot, string sdkRoot)
        {
            var candidates = new List<string>
            {
                directNdkRoot,
                CombineIfNotNull(sdkRoot, "ndk-bundle"),
            };

            var direct = FirstExistingDirectory(candidates);
            if (!string.IsNullOrWhiteSpace(direct))
            {
                return direct;
            }

            if (string.IsNullOrWhiteSpace(sdkRoot))
            {
                return null;
            }

            try
            {
                var ndkVersionsRoot = Path.Combine(sdkRoot, "ndk");
                if (!Directory.Exists(ndkVersionsRoot))
                {
                    return null;
                }

                var newest = Directory
                    .GetDirectories(ndkVersionsRoot)
                    .OrderByDescending(Path.GetFileName)
                    .FirstOrDefault();

                return Directory.Exists(newest) ? newest : null;
            }
            catch
            {
                return null;
            }
        }

        private static string ResolveGradleExecutable(string androidPlayerRoot, string projectPath)
        {
            var candidates = new List<string>();
            var projectGradleWrapper = ResolveProjectGradleWrapperExecutable(projectPath);
            if (!string.IsNullOrWhiteSpace(projectGradleWrapper))
            {
                // Prefer wrapper for reproducible Gradle version pinned in the companion project.
                candidates.Add(projectGradleWrapper);
            }

            var unityGradle = CombineIfNotNull(androidPlayerRoot, "Tools", "gradle", "bin", IsWindows() ? "gradle.bat" : "gradle");
            if (!string.IsNullOrWhiteSpace(unityGradle))
            {
                candidates.Add(unityGradle);
            }

            var resolved = FirstExistingFile(candidates);
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                return resolved;
            }

            return FindExecutableOnPath(IsWindows() ? "gradle.bat" : "gradle");
        }

        private static bool HasGradleWrapper(string projectPath)
        {
            if (string.IsNullOrWhiteSpace(projectPath))
            {
                return false;
            }

            var wrapperProperties = Path.Combine(projectPath, "gradle", "wrapper", "gradle-wrapper.properties");
            var wrapperJar = Path.Combine(projectPath, "gradle", "wrapper", "gradle-wrapper.jar");
            return File.Exists(wrapperProperties) && File.Exists(wrapperJar);
        }

        private static string ResolveProjectGradleWrapperExecutable(string projectPath)
        {
            if (!HasGradleWrapper(projectPath))
            {
                return null;
            }

            var projectGradleBat = Path.Combine(projectPath, "gradlew.bat");
            if (File.Exists(projectGradleBat))
            {
                return projectGradleBat;
            }

            var projectGradleSh = Path.Combine(projectPath, "gradlew");
            if (File.Exists(projectGradleSh))
            {
                return projectGradleSh;
            }

            return null;
        }

        private static string ResolveSdkManagerExecutable(string sdkRoot)
        {
            if (string.IsNullOrWhiteSpace(sdkRoot))
            {
                return null;
            }

            var executableName = IsWindows() ? "sdkmanager.bat" : "sdkmanager";
            var candidates = new List<string>
            {
                CombineIfNotNull(sdkRoot, "cmdline-tools", "latest", "bin", executableName),
            };

            try
            {
                var cmdlineToolsRoot = CombineIfNotNull(sdkRoot, "cmdline-tools");
                if (!string.IsNullOrWhiteSpace(cmdlineToolsRoot) && Directory.Exists(cmdlineToolsRoot))
                {
                    var versionedFolders = Directory
                        .GetDirectories(cmdlineToolsRoot)
                        .OrderByDescending(Path.GetFileName)
                        .ToArray();

                    foreach (var folder in versionedFolders)
                    {
                        candidates.Add(Path.Combine(folder, "bin", executableName));
                    }
                }
            }
            catch
            {
                // Ignore cmdline-tools enumeration failures.
            }

            // Legacy tools/bin sdkmanager is kept as a last-resort fallback because newer
            // Unity embedded JDKs can run versioned cmdline-tools successfully while the
            // legacy launcher may fail with missing JAXB classes.
            candidates.Add(CombineIfNotNull(sdkRoot, "tools", "bin", executableName));

            var resolved = FirstExistingFile(candidates);
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                return resolved;
            }

            return FindExecutableOnPath(executableName);
        }

        private static string TryGetExternalToolsPath(string propertyName)
        {
            if (string.IsNullOrWhiteSpace(propertyName))
            {
                return null;
            }

            try
            {
                var type = FindAndroidExternalToolsSettingsType();
                if (type == null)
                {
                    return null;
                }

                var property = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Static);
                if (property == null)
                {
                    return null;
                }

                var value = property.GetValue(null) as string;
                if (string.IsNullOrWhiteSpace(value))
                {
                    return null;
                }

                return Directory.Exists(value) ? value : null;
            }
            catch
            {
                return null;
            }
        }

        private static Type FindAndroidExternalToolsSettingsType()
        {
            const string typeName = "UnityEditor.Android.AndroidExternalToolsSettings";
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(typeName, throwOnError: false);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        private static string FindExecutableOnPath(string executableName)
        {
            if (string.IsNullOrWhiteSpace(executableName))
            {
                return null;
            }

            var path = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            var pathSegments = path.Split(Path.PathSeparator);
            foreach (var segment in pathSegments)
            {
                if (string.IsNullOrWhiteSpace(segment))
                {
                    continue;
                }

                try
                {
                    var normalizedSegment = segment.Trim().Trim('"');
                    if (string.IsNullOrWhiteSpace(normalizedSegment))
                    {
                        continue;
                    }

                    var candidate = Path.Combine(normalizedSegment, executableName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch
                {
                    // Ignore malformed PATH segments.
                }
            }

            return null;
        }

        private static string FirstExistingDirectory(IEnumerable<string> candidates)
        {
            if (candidates == null)
            {
                return null;
            }

            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static string FirstExistingFile(IEnumerable<string> candidates)
        {
            if (candidates == null)
            {
                return null;
            }

            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static string GetExecutableDirectory(string executablePath)
        {
            try
            {
                var directory = Path.GetDirectoryName(executablePath);
                return Directory.Exists(directory) ? directory : null;
            }
            catch
            {
                return null;
            }
        }

        private static string EscapeLocalPropertiesPath(string path)
        {
            return path.Replace("\\", "\\\\").Replace(":", "\\:");
        }
    }
}
