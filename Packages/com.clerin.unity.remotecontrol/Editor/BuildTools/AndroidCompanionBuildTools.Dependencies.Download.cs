using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private static bool DownloadCompanionDependenciesInternal()
        {
            if (_dependencyDownloadInProgress)
            {
                Debug.LogWarning("[RemoteControl] Dependency download already in progress.");
                return false;
            }

            var projectPath = GetAndroidProjectPath();
            if (!Directory.Exists(projectPath))
            {
                Debug.LogError($"[RemoteControl] Android project path not found: {projectPath}");
                return false;
            }

            var toolchain = ResolveAndroidToolchain(projectPath);
            if (!ValidateBuildToolchain(toolchain))
            {
                return false;
            }

            if (!VerifyAndroidSdkPackagesForCompanion(toolchain.sdkRoot, projectPath, out var packageStatus))
            {
                Debug.LogError($"[RemoteControl] Android SDK package preflight failed: {packageStatus}");
                return false;
            }

            var success = false;
            var finalMessage = "Dependency download canceled.";
            try
            {
                SetDependencyDownloadProgress(0.02f, "Starting dependency pipeline...");

                SetDependencyDownloadProgress(0.10f, "Preparing local Gradle cache...");
                if (!PrepareLocalGradleCacheInternal(toolchain, projectPath))
                {
                    finalMessage = "Failed to prepare local Gradle cache.";
                    return false;
                }

                if (!WriteLocalProperties(projectPath, toolchain))
                {
                    finalMessage = "Failed to write local.properties.";
                    return false;
                }

                var environment = BuildProcessEnvironment(toolchain);
                var dependencyRootForDownload = GetAndroidDependencyRootPath();
                var gradleDependencyArgument = BuildGradleDependencyPropertyArgument(dependencyRootForDownload);
                if (!TryBuildGradleCompileSdkPropertyArgument(toolchain, projectPath, out var compileSdkArgument, out var compileSdkStatus))
                {
                    Debug.LogError($"[RemoteControl] Android compileSdk selection failed: {compileSdkStatus}");
                    finalMessage = "Failed to resolve Android compileSdk.";
                    return false;
                }

                var targetSdkArgument = BuildGradleTargetSdkPropertyArgument();

                if (!RunGradleTaskWithRetry(
                        projectPath,
                        toolchain.gradleExecutable,
                        JoinGradleArguments(
                            ":app:vendorWebRtcAar",
                            "--no-daemon",
                            "--refresh-dependencies",
                            gradleDependencyArgument,
                            compileSdkArgument,
                            targetSdkArgument),
                        environment,
                        "Downloading WebRTC AAR",
                        stageIndex: 1,
                        totalStages: 3,
                        0.22f,
                        0.54f))
                {
                    finalMessage = "Failed to download WebRTC AAR.";
                    return false;
                }

                if (!RunGradleTaskWithRetry(
                        projectPath,
                        toolchain.gradleExecutable,
                        JoinGradleArguments(
                            ":app:vendorRuntimeDeps",
                            "--no-daemon",
                            "--refresh-dependencies",
                            gradleDependencyArgument,
                            compileSdkArgument,
                            targetSdkArgument),
                        environment,
                        "Downloading runtime libraries",
                        stageIndex: 2,
                        totalStages: 3,
                        0.56f,
                        0.88f))
                {
                    finalMessage = "Failed to download runtime libraries.";
                    return false;
                }

                if (!RunGradleTaskWithRetry(
                        projectPath,
                        toolchain.gradleExecutable,
                        JoinGradleArguments(
                            ":app:verifyWebRtcAar",
                            ":app:verifyLocalRuntimeDeps",
                            "--no-daemon",
                            gradleDependencyArgument,
                            compileSdkArgument,
                            targetSdkArgument),
                        environment,
                        "Verifying downloaded dependencies",
                        stageIndex: 3,
                        totalStages: 3,
                        0.90f,
                        1.0f,
                        1))
                {
                    finalMessage = "Dependency verification failed.";
                    return false;
                }

                success = true;
                finalMessage = "Dependency download complete.";
                Debug.Log("[RemoteControl] Companion dependency download pipeline completed successfully.");
                return true;
            }
            finally
            {
                CompleteDependencyDownloadProgress(success, finalMessage);
            }
        }

        private static bool RunGradleTaskWithRetry(
            string projectPath,
            string gradleExecutable,
            string taskArguments,
            IDictionary<string, string> environmentVariables,
            string stageLabel,
            int stageIndex,
            int totalStages,
            float stageStartProgress,
            float stageEndProgress,
            int maxAttempts = DependencyDownloadRetryCount)
        {
            var safeStageIndex = Mathf.Max(1, stageIndex);
            var safeTotalStages = Mathf.Max(safeStageIndex, totalStages);
            var attempts = Mathf.Max(1, maxAttempts);
            for (var attempt = 1; attempt <= attempts; attempt++)
            {
                var nonRetryableFailureDetected = false;
                var speedTracker = new DownloadSpeedTracker();
                var attemptProgress = Mathf.Lerp(stageStartProgress, stageEndProgress, (attempt - 1f) / attempts);
                SetDependencyDownloadProgress(
                    attemptProgress,
                    BuildStageAttemptMessage(safeStageIndex, safeTotalStages, stageLabel, attempt, attempts));

                var executed = RunGradleCommandWithFallback(
                    projectPath,
                    gradleExecutable,
                    taskArguments,
                    environmentVariables,
                    line =>
                    {
                        TryUpdateDownloadProgressFromLine(
                            line,
                            stageLabel,
                            safeStageIndex,
                            safeTotalStages,
                            attempt,
                            attempts,
                            speedTracker,
                            stageStartProgress,
                            stageEndProgress);
                        if (IsNonRetryableGradleFailureLine(line))
                        {
                            nonRetryableFailureDetected = true;
                        }
                    },
                    timeoutMs: GradleDependencyTaskTimeoutMs,
                    timeoutLabel: stageLabel);

                if (executed)
                {
                    SetDependencyDownloadProgress(
                        stageEndProgress,
                        $"Step {safeStageIndex}/{safeTotalStages} - {stageLabel} complete");
                    return true;
                }

                if (nonRetryableFailureDetected)
                {
                    Debug.LogWarning($"[RemoteControl] {stageLabel} failed with a non-retriable Gradle error. Aborting retries.");
                    return false;
                }

                CleanupPartialDownloadArtifacts(
                    GetLocalGradleUserHomePath(),
                    GetAndroidDependencyRootPath(),
                    GetLegacyAndroidDependencyRootPath(projectPath));
                if (attempt < attempts)
                {
                    Debug.LogWarning($"[RemoteControl] {stageLabel} failed. Retrying ({attempt + 1}/{attempts})...");
                }
            }

            return false;
        }

        private static void TryUpdateDownloadProgressFromLine(
            string line,
            string stageLabel,
            int stageIndex,
            int totalStages,
            int attempt,
            int attempts,
            DownloadSpeedTracker speedTracker,
            float stageStartProgress,
            float stageEndProgress)
        {
            if (!TryParseDownloadProgressLine(
                    line,
                    out _,
                    out var downloadedBytes,
                    out var totalBytes,
                    out var remainingBytes))
            {
                return;
            }

            var normalized = totalBytes <= 0
                ? 0f
                : Mathf.Clamp01((float)downloadedBytes / totalBytes);
            var progress = Mathf.Lerp(stageStartProgress, stageEndProgress, normalized);
            var speedText = TryEstimateDownloadSpeed(downloadedBytes, speedTracker, out var bytesPerSecond)
                ? FormatTransferSpeed(bytesPerSecond)
                : null;
            var speedSegment = string.IsNullOrWhiteSpace(speedText) ? string.Empty : $"speed {speedText}, ";

            SetDependencyDownloadProgress(
                progress,
                $"Step {stageIndex}/{totalStages} - {stageLabel}{FormatRetrySuffix(attempt, attempts)} " +
                $"{speedSegment}downloaded {FormatByteSize(downloadedBytes)} of {FormatByteSize(totalBytes)}, " +
                $"remaining {FormatByteSize(remainingBytes)}");
        }

        private static bool TryParseDownloadProgressLine(
            string line,
            out string stage,
            out long downloadedBytes,
            out long totalBytes,
            out long remainingBytes)
        {
            stage = null;
            downloadedBytes = 0L;
            totalBytes = 0L;
            remainingBytes = 0L;

            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            const string marker = "[RC-DL]";
            var markerIndex = line.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex < 0)
            {
                return false;
            }

            var payload = line.Substring(markerIndex + marker.Length).Trim();
            if (string.IsNullOrWhiteSpace(payload))
            {
                return false;
            }

            var parts = payload.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                var separator = part.IndexOf('=');
                if (separator <= 0 || separator >= part.Length - 1)
                {
                    continue;
                }

                var key = part.Substring(0, separator).Trim();
                var value = part.Substring(separator + 1).Trim();
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                switch (key)
                {
                    case "stage":
                        stage = value;
                        break;
                    case "downloaded":
                        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out downloadedBytes);
                        break;
                    case "total":
                        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out totalBytes);
                        break;
                    case "remaining":
                        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out remainingBytes);
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(stage) || totalBytes <= 0)
            {
                return false;
            }

            downloadedBytes = Math.Max(0L, downloadedBytes);
            totalBytes = Math.Max(0L, totalBytes);
            remainingBytes = remainingBytes <= 0
                ? Math.Max(0L, totalBytes - downloadedBytes)
                : Math.Max(0L, remainingBytes);

            if (downloadedBytes > totalBytes)
            {
                downloadedBytes = totalBytes;
                remainingBytes = 0L;
            }

            return true;
        }

        private static string FormatByteSize(long bytes)
        {
            var safeBytes = Math.Max(0L, bytes);
            var size = (double)safeBytes;
            var units = new[] { "B", "KB", "MB", "GB", "TB" };
            var unitIndex = 0;
            while (size >= 1024d && unitIndex < units.Length - 1)
            {
                size /= 1024d;
                unitIndex++;
            }

            return unitIndex == 0
                ? $"{size:0} {units[unitIndex]}"
                : $"{size:0.##} {units[unitIndex]}";
        }

        private static bool TryEstimateDownloadSpeed(
            long downloadedBytes,
            DownloadSpeedTracker tracker,
            out double bytesPerSecond)
        {
            bytesPerSecond = 0d;
            if (tracker == null)
            {
                return false;
            }

            var safeDownloadedBytes = Math.Max(0L, downloadedBytes);
            var nowUtc = DateTime.UtcNow;
            if (tracker.lastSampleUtc == DateTime.MinValue)
            {
                tracker.lastSampleUtc = nowUtc;
                tracker.lastDownloadedBytes = safeDownloadedBytes;
                return false;
            }

            var deltaBytes = safeDownloadedBytes - tracker.lastDownloadedBytes;
            var deltaSeconds = (nowUtc - tracker.lastSampleUtc).TotalSeconds;
            tracker.lastSampleUtc = nowUtc;
            tracker.lastDownloadedBytes = safeDownloadedBytes;

            if (deltaBytes < 0L || deltaSeconds <= 0.05d)
            {
                return tracker.hasSmoothedValue && TryGetSpeedFromTracker(tracker, out bytesPerSecond);
            }

            if (deltaBytes == 0L)
            {
                return tracker.hasSmoothedValue && TryGetSpeedFromTracker(tracker, out bytesPerSecond);
            }

            var instantaneousBytesPerSecond = deltaBytes / deltaSeconds;
            if (!tracker.hasSmoothedValue)
            {
                tracker.smoothedBytesPerSecond = instantaneousBytesPerSecond;
                tracker.hasSmoothedValue = true;
            }
            else
            {
                const double alpha = 0.35d;
                tracker.smoothedBytesPerSecond =
                    (tracker.smoothedBytesPerSecond * (1d - alpha)) + (instantaneousBytesPerSecond * alpha);
            }

            return TryGetSpeedFromTracker(tracker, out bytesPerSecond);
        }

        private static bool TryGetSpeedFromTracker(DownloadSpeedTracker tracker, out double bytesPerSecond)
        {
            bytesPerSecond = tracker?.smoothedBytesPerSecond ?? 0d;
            return tracker != null
                   && tracker.hasSmoothedValue
                   && !double.IsNaN(bytesPerSecond)
                   && !double.IsInfinity(bytesPerSecond)
                   && bytesPerSecond > 0d;
        }

        private static string FormatTransferSpeed(double bytesPerSecond)
        {
            if (double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond) || bytesPerSecond <= 0d)
            {
                return null;
            }

            var megaBytesPerSecond = bytesPerSecond / (1024d * 1024d);
            return $"{megaBytesPerSecond:0.##} MB/s";
        }

        private static string BuildStageAttemptMessage(
            int stageIndex,
            int totalStages,
            string stageLabel,
            int attempt,
            int attempts)
        {
            return $"Step {stageIndex}/{totalStages} - {stageLabel}{FormatRetrySuffix(attempt, attempts)}";
        }

        private static string FormatRetrySuffix(int attempt, int attempts)
        {
            if (attempt <= 1 || attempts <= 1)
            {
                return string.Empty;
            }

            var retryCount = attempt - 1;
            var maxRetries = Math.Max(1, attempts - 1);
            return $" (retry {retryCount}/{maxRetries})";
        }

        private sealed class DownloadSpeedTracker
        {
            public long lastDownloadedBytes;
            public DateTime lastSampleUtc = DateTime.MinValue;
            public double smoothedBytesPerSecond;
            public bool hasSmoothedValue;
        }

        private static bool IsNonRetryableGradleFailureLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            return line.IndexOf("Script compilation error", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("Build file", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("A problem occurred evaluating project", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("Could not compile build file", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("Could not compile script", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("No such property", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("No signature of method", StringComparison.OrdinalIgnoreCase) >= 0
                   || line.IndexOf("Could not find method", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void CleanupPartialDownloadArtifacts(params string[] roots)
        {
            if (roots == null || roots.Length == 0)
            {
                return;
            }

            var patterns = new[] { "*.part", "*.lck", "*.tmp" };
            foreach (var root in roots)
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                {
                    continue;
                }

                foreach (var pattern in patterns)
                {
                    try
                    {
                        foreach (var filePath in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
                        {
                            try
                            {
                                File.Delete(filePath);
                            }
                            catch
                            {
                                // Ignore locked partial download files; retry path handles remaining cases.
                            }
                        }
                    }
                    catch
                    {
                        // Ignore scan failures in cleanup phase.
                    }
                }
            }
        }

        private static void SetDependencyDownloadProgress(float progress01, string message)
        {
            _dependencyDownloadInProgress = true;
            _dependencyDownloadProgress01 = Mathf.Clamp01(progress01);
            _dependencyDownloadStatus = string.IsNullOrWhiteSpace(message) ? "Working..." : message;

            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayProgressBar(
                    "Remote Control - Android Dependency Download",
                    _dependencyDownloadStatus,
                    _dependencyDownloadProgress01);
            }
        }

        private static void ShowEditorProgress(string title, string message, float progress01, ref bool showedProgress)
        {
            if (Application.isBatchMode)
            {
                return;
            }

            EditorUtility.DisplayProgressBar(
                string.IsNullOrWhiteSpace(title) ? "Remote Control" : title,
                string.IsNullOrWhiteSpace(message) ? "Working..." : message,
                Mathf.Clamp01(progress01));
            showedProgress = true;
        }

        private static void ClearEditorProgress(bool showedProgress)
        {
            if (!showedProgress || Application.isBatchMode)
            {
                return;
            }

            EditorUtility.ClearProgressBar();
        }

        private static void CompleteDependencyDownloadProgress(bool success, string finalMessage)
        {
            _dependencyDownloadInProgress = false;
            _dependencyDownloadProgress01 = success ? 1f : 0f;
            _dependencyDownloadStatus = string.IsNullOrWhiteSpace(finalMessage)
                ? (success ? "Complete" : "Failed")
                : finalMessage;

            if (!Application.isBatchMode)
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
