using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private static bool VerifyLocalGradleCacheReady(out string status)
        {
            var localGradleHome = GetLocalGradleUserHomePath();
            if (!Directory.Exists(localGradleHome))
            {
                status = $"Local cache folder missing: {localGradleHome}";
                return false;
            }

            var wrapperDistsPath = Path.Combine(localGradleHome, LocalGradleWrapperDistsRelativePath);
            if (!Directory.Exists(wrapperDistsPath))
            {
                status = $"Wrapper distributions missing: {wrapperDistsPath}";
                return false;
            }

            try
            {
                var hasZip = Directory
                    .EnumerateFiles(wrapperDistsPath, "gradle-*.zip", SearchOption.AllDirectories)
                    .Any();
                var hasExtracted = Directory
                    .EnumerateDirectories(wrapperDistsPath, "gradle-*", SearchOption.AllDirectories)
                    .Any();

                if (!hasZip && !hasExtracted)
                {
                    status = $"No downloaded Gradle distributions under: {wrapperDistsPath}";
                    return false;
                }

                status = localGradleHome;
                return true;
            }
            catch (Exception ex)
            {
                status = ex.Message;
                return false;
            }
        }

        private static bool TryPromotePartialGradleZip(string localGradleHome, out string status)
        {
            if (string.IsNullOrWhiteSpace(localGradleHome) || !Directory.Exists(localGradleHome))
            {
                status = "Local Gradle cache folder is missing.";
                return false;
            }

            var wrapperDistsPath = Path.Combine(localGradleHome, LocalGradleWrapperDistsRelativePath);
            if (!Directory.Exists(wrapperDistsPath))
            {
                status = "No wrapper distribution folder yet.";
                return false;
            }

            try
            {
                var partFiles = Directory
                    .EnumerateFiles(wrapperDistsPath, "*.zip.part", SearchOption.AllDirectories)
                    .ToArray();
                if (partFiles.Length == 0)
                {
                    status = "No *.zip.part files found.";
                    return false;
                }

                var promotedCount = 0;
                foreach (var partFilePath in partFiles)
                {
                    var zipFilePath = partFilePath.Substring(0, partFilePath.Length - ".part".Length);
                    File.Copy(partFilePath, zipFilePath, true);
                    promotedCount++;
                }

                status = $"Promoted {promotedCount} partial Gradle zip file(s).";
                return promotedCount > 0;
            }
            catch (Exception ex)
            {
                status = ex.Message;
                return false;
            }
        }

        private static bool PrepareLocalGradleCacheInternal(AndroidToolchainPaths toolchain = null, string projectPath = null)
        {
            var resolvedProjectPath = string.IsNullOrWhiteSpace(projectPath) ? GetAndroidProjectPath() : projectPath;
            if (!Directory.Exists(resolvedProjectPath))
            {
                Debug.LogError($"[RemoteControl] Android project path not found: {resolvedProjectPath}");
                return false;
            }

            var wrapperExecutable = ResolveProjectGradleWrapperExecutable(resolvedProjectPath);
            if (string.IsNullOrWhiteSpace(wrapperExecutable))
            {
                // Wrapper is optional if Unity's bundled Gradle is available.
                Debug.LogWarning("[RemoteControl] Gradle wrapper not found. Local wrapper cache warm-up skipped.");
                return true;
            }

            var resolvedToolchain = toolchain ?? ResolveAndroidToolchain(resolvedProjectPath);
            if (!ValidateBuildToolchain(resolvedToolchain))
            {
                return false;
            }

            try
            {
                Directory.CreateDirectory(GetLocalGradleUserHomePath());
            }
            catch (Exception ex)
            {
                Debug.LogError($"[RemoteControl] Failed to create local Gradle cache folder: {ex.Message}");
                return false;
            }

            var args = $"--no-daemon -g \"{GetLocalGradleUserHomePath()}\" --version";
            var warmed = RunGradleCommandWithFallback(
                resolvedProjectPath,
                wrapperExecutable,
                args,
                BuildProcessEnvironment(resolvedToolchain),
                timeoutMs: GradleCacheWarmupTimeoutMs,
                timeoutLabel: "Gradle cache warm-up");

            if (!warmed && TryPromotePartialGradleZip(GetLocalGradleUserHomePath(), out var repairStatus))
            {
                Debug.LogWarning($"[RemoteControl] Gradle cache warm-up retry after partial zip repair: {repairStatus}");
                warmed = RunGradleCommandWithFallback(
                    resolvedProjectPath,
                    wrapperExecutable,
                    args,
                    BuildProcessEnvironment(resolvedToolchain),
                    timeoutMs: GradleCacheWarmupTimeoutMs,
                    timeoutLabel: "Gradle cache warm-up");
            }

            if (!warmed)
            {
                Debug.LogError("[RemoteControl] Failed to initialize local Gradle cache. Use \"Prepare Local Gradle Cache\" and check process logs.");
                return false;
            }

            if (!VerifyLocalGradleCacheReady(out var status))
            {
                Debug.LogError($"[RemoteControl] Local Gradle cache warm-up failed: {status}");
                return false;
            }

            Debug.Log($"[RemoteControl] Local Gradle cache ready: {status}");
            return true;
        }
    }
}
