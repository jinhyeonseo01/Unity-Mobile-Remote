using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        // Centralized timeout policy for editor-triggered external processes.
        // Keep these here so top-level operation safety can be reviewed in one place.
        private const int GradleCacheWarmupTimeoutMs = 10 * 60 * 1000;
        private const int GradleDependencyTaskTimeoutMs = 20 * 60 * 1000;
        private const int GradleAssembleTimeoutMs = 20 * 60 * 1000;
        private const int SdkLicenseAcceptanceTimeoutMs = 3 * 60 * 1000;
        private const int AdbInstallTimeoutMs = 2 * 60 * 1000;
        private const int AdbLaunchTimeoutMs = 45 * 1000;
        private const int AdbForceStopTimeoutMs = 20 * 1000;
        private const int ProcessWaitSliceMs = 120;

        // Only one Android build operation may run at a time. This prevents overlapping
        // Gradle/ADB/sdkmanager invocations from racing each other or stalling the UI.
        private static readonly object OperationGate = new object();
        private static string _activeOperationName;
        private static DateTime _activeOperationStartedAtUtc = DateTime.MinValue;

        private sealed class OperationLease : IDisposable
        {
            private bool _released;

            public OperationLease(string operationName)
            {
                OperationName = string.IsNullOrWhiteSpace(operationName) ? "Android Tooling" : operationName.Trim();
            }

            private string OperationName { get; }

            public void Dispose()
            {
                if (_released)
                {
                    return;
                }

                _released = true;
                ReleaseExclusiveOperation(OperationName);
            }
        }

        [MenuItem("Tools/Remote Control/Android/Build Debug APK")]
        public static void BuildDebugApk()
        {
            WorkflowService.BuildDebugApk();
        }

        [MenuItem("Tools/Remote Control/Android/Prepare Local Gradle Cache")]
        public static void PrepareLocalGradleCache()
        {
            WorkflowService.PrepareLocalGradleCache();
        }

        [MenuItem("Tools/Remote Control/Android/Download Companion Dependencies")]
        public static void DownloadCompanionDependencies()
        {
            WorkflowService.DownloadCompanionDependencies();
        }

        [MenuItem("Tools/Remote Control/Android/Accept SDK Licenses")]
        public static void AcceptAndroidSdkLicenses()
        {
            WorkflowService.AcceptAndroidSdkLicenses();
        }

        [MenuItem("Tools/Remote Control/Android/Restart ADB Server")]
        public static void RestartAdbServer()
        {
            WorkflowService.RestartAdbServer();
        }

        [MenuItem("Tools/Remote Control/Android/Install Debug APK (ADB)")]
        public static void InstallDebugApk()
        {
            WorkflowService.InstallDebugApk();
        }

        [MenuItem("Tools/Remote Control/Android/Run Companion App (ADB)")]
        public static void RunApp()
        {
            WorkflowService.RunApp();
        }

        /// <summary>
        /// CLI entry point: build debug APK.
        /// Usage: Unity.exe -batchmode -quit -projectPath <path> -executeMethod Clerin.UnityRemoteControl.Editor.AndroidCompanionBuildTools.CliBuildDebugApk
        /// </summary>
        public static void CliBuildDebugApk()
        {
            EnsureCliStep(WorkflowService.BuildDebugApk(), "build debug apk");
        }

        /// <summary>
        /// CLI entry point: adb install debug APK.
        /// </summary>
        public static void CliInstallDebugApk()
        {
            EnsureCliStep(WorkflowService.InstallDebugApk(), "install debug apk");
        }

        /// <summary>
        /// CLI entry point: run installed companion app via adb.
        /// </summary>
        public static void CliRunApp()
        {
            EnsureCliStep(WorkflowService.RunApp(), "run companion app");
        }

        /// <summary>
        /// CLI entry point: build + install + run in one call.
        /// </summary>
        public static void CliBuildInstallRunDebugApk()
        {
            EnsureCliStep(WorkflowService.BuildDebugApk(), "build debug apk");
            EnsureCliStep(WorkflowService.InstallDebugApk(), "install debug apk");
            EnsureCliStep(WorkflowService.RunApp(), "run companion app");
        }

        /// <summary>
        /// CLI entry point: prepare local Gradle cache/wrapper distributions.
        /// </summary>
        public static void CliPrepareLocalGradleCache()
        {
            EnsureCliStep(WorkflowService.PrepareLocalGradleCache(), "prepare local gradle cache");
        }

        /// <summary>
        /// CLI entry point: download/refresh companion dependencies into local dependency root.
        /// </summary>
        public static void CliDownloadCompanionDependencies()
        {
            EnsureCliStep(WorkflowService.DownloadCompanionDependencies(), "download companion dependencies");
        }

        public static bool IsOperationInProgress()
        {
            lock (OperationGate)
            {
                return !string.IsNullOrWhiteSpace(_activeOperationName);
            }
        }

        public static string GetActiveOperationStatusSummary()
        {
            lock (OperationGate)
            {
                if (string.IsNullOrWhiteSpace(_activeOperationName))
                {
                    return "Idle";
                }

                var elapsed = _activeOperationStartedAtUtc == DateTime.MinValue
                    ? TimeSpan.Zero
                    : DateTime.UtcNow - _activeOperationStartedAtUtc;
                elapsed = elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
                return $"{_activeOperationName} ({elapsed:mm\\:ss})";
            }
        }

        private static bool RunExclusiveTopLevelOperation(string operationName, Func<bool> action)
        {
            if (action == null)
            {
                return false;
            }

            // Gate all menu/CLI entry points through a single lease so nested or concurrent
            // operations fail fast instead of overlapping in undefined ways.
            if (!TryBeginExclusiveOperation(operationName, out var lease, out var reason))
            {
                Debug.LogWarning($"[RemoteControl] {operationName} blocked: {reason}");
                return false;
            }

            using (lease)
            {
                try
                {
                    return action();
                }
                catch (Exception ex)
                {
                    RefreshDiagnosticsAfterOperation(
                        stage: "top_level_operation",
                        target: operationName,
                        reason: ex.GetType().Name,
                        success: false,
                        clearAdbProbe: false,
                        fallback: false);
                    throw;
                }
                finally
                {
                    DiagnosticsService.Invalidate();
                }
            }
        }

        private static void RefreshDiagnosticsAfterOperation(
            string stage,
            string target,
            string reason,
            bool success,
            bool clearAdbProbe,
            bool fallback)
        {
            if (clearAdbProbe)
            {
                ClearCachedAdbProbeResult();
            }

            DiagnosticsService.Invalidate();
            Debug.Log(
                $"[RemoteControl] interruption_safety:stage={stage},target={target},reason={reason}," +
                $"success={(success ? 1 : 0)},fallback={(fallback ? 1 : 0)},cleanup_applied=1");
        }

        internal static void HandleEditorInterruptionCleanup(string stage, string target, string reason)
        {
            if (!Application.isBatchMode)
            {
                EditorUtility.ClearProgressBar();
            }

            _dependencyDownloadInProgress = false;
            _dependencyDownloadProgress01 = 0f;
            _dependencyDownloadStatus = string.IsNullOrWhiteSpace(reason)
                ? "Interrupted"
                : $"Interrupted ({reason})";

            lock (OperationGate)
            {
                _activeOperationName = null;
                _activeOperationStartedAtUtc = DateTime.MinValue;
            }

            DiagnosticsService.Invalidate();
            Debug.Log(
                $"[RemoteControl] interruption_safety:stage={stage},target={target},reason={reason}," +
                "success=0,fallback=0,cleanup_applied=1");
        }


        private static bool TryBeginExclusiveOperation(string operationName, out OperationLease lease, out string reason)
        {
            lock (OperationGate)
            {
                if (!string.IsNullOrWhiteSpace(_activeOperationName))
                {
                    reason = $"{_activeOperationName} already in progress";
                    lease = null;
                    return false;
                }

                _activeOperationName = string.IsNullOrWhiteSpace(operationName) ? "Android Tooling" : operationName.Trim();
                _activeOperationStartedAtUtc = DateTime.UtcNow;
                lease = new OperationLease(_activeOperationName);
                reason = "Ready";
                return true;
            }
        }

        private static void ReleaseExclusiveOperation(string operationName)
        {
            lock (OperationGate)
            {
                if (!string.Equals(_activeOperationName, operationName, StringComparison.Ordinal))
                {
                    return;
                }

                _activeOperationName = null;
                _activeOperationStartedAtUtc = DateTime.MinValue;
            }
        }

        private static bool RunGradleCommandWithFallback(
            string projectPath,
            string gradleExecutable,
            string arguments,
            IDictionary<string, string> environmentVariables,
            Action<string> onOutputLine = null,
            int timeoutMs = 0,
            string timeoutLabel = null)
        {
            // Prefer the resolved Gradle executable, but fall back to the project wrapper so
            // editor installs and package installs behave consistently across environments.
            var executed = RunProcess(
                projectPath,
                gradleExecutable,
                arguments,
                environmentVariables,
                onOutputLine,
                null,
                timeoutMs,
                timeoutLabel);
            if (executed || PathHasDirectoryPart(gradleExecutable))
            {
                return executed;
            }

            var gradleBat = Path.Combine(projectPath, "gradlew.bat");
            var gradleSh = Path.Combine(projectPath, "gradlew");
            if (File.Exists(gradleBat))
            {
                return RunProcess(
                    projectPath,
                    gradleBat,
                    arguments,
                    environmentVariables,
                    onOutputLine,
                    null,
                    timeoutMs,
                    timeoutLabel);
            }

            if (!File.Exists(gradleSh))
            {
                return false;
            }

            return RunProcess(
                projectPath,
                "bash",
                $"-lc \"./gradlew {EscapeArgumentsForBash(arguments)}\"",
                environmentVariables,
                onOutputLine,
                null,
                timeoutMs,
                timeoutLabel);
        }
    }
}
