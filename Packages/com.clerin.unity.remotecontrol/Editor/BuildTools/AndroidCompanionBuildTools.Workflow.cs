using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private readonly struct RunAppReadiness
        {
            public readonly bool canRunCurrentBuild;
            public readonly bool canRunInstalledApp;
            public readonly string currentBuildReason;
            public readonly string installedAppReason;
            public readonly string runModeSummary;

            public RunAppReadiness(
                bool canRunCurrentBuild,
                bool canRunInstalledApp,
                string currentBuildReason,
                string installedAppReason,
                string runModeSummary)
            {
                this.canRunCurrentBuild = canRunCurrentBuild;
                this.canRunInstalledApp = canRunInstalledApp;
                this.currentBuildReason = string.IsNullOrWhiteSpace(currentBuildReason) ? "Ready" : currentBuildReason.Trim();
                this.installedAppReason = string.IsNullOrWhiteSpace(installedAppReason) ? "Ready" : installedAppReason.Trim();
                this.runModeSummary = string.IsNullOrWhiteSpace(runModeSummary) ? "-" : runModeSummary.Trim();
            }
        }

        private static bool BuildDebugApkInternal()
        {
            if (_dependencyDownloadInProgress)
            {
                Debug.LogWarning("[RemoteControl] Build blocked because dependency download is in progress.");
                return false;
            }

            var showedProgress = false;
            var success = false;
            try
            {
                ShowEditorProgress("Remote Control - Build Companion APK", "Validating Android companion project...", 0.05f, ref showedProgress);

                var projectPath = GetAndroidProjectPath();
                if (!Directory.Exists(projectPath))
                {
                    Debug.LogError($"[RemoteControl] Android project path not found: {projectPath}");
                    return false;
                }

                // Preflight must pass before any Gradle invocation to keep failures actionable in UI.
                ShowEditorProgress("Remote Control - Build Companion APK", "Checking local dependencies...", 0.12f, ref showedProgress);
                if (!VerifyWebRtcAarPresent(projectPath, out var aarStatus))
                {
                    Debug.LogError($"[RemoteControl] WebRTC AAR preflight failed: {aarStatus}");
                    return false;
                }

                if (!VerifyWebRtcAarChecksum(projectPath, out var checksumStatus))
                {
                    Debug.LogError($"[RemoteControl] WebRTC checksum preflight failed: {checksumStatus}");
                    return false;
                }

                if (!VerifyLocalRuntimeLibraries(projectPath, out var runtimeLibrariesStatus))
                {
                    Debug.LogError($"[RemoteControl] Local runtime dependency preflight failed: {runtimeLibrariesStatus}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Build Companion APK", "Resolving Android toolchain...", 0.24f, ref showedProgress);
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

                if (!VerifyAndroidSdkLicenseState(toolchain.sdkRoot, out var licenseStatus))
                {
                    Debug.LogError($"[RemoteControl] Android SDK license preflight failed: {licenseStatus}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Build Companion APK", "Preparing local Gradle cache...", 0.34f, ref showedProgress);
                if (!PrepareLocalGradleCacheInternal(toolchain, projectPath))
                {
                    return false;
                }

                ShowEditorProgress("Remote Control - Build Companion APK", "Preparing local.properties...", 0.44f, ref showedProgress);
                if (!WriteLocalProperties(projectPath, toolchain))
                {
                    return false;
                }

                // At this point local toolchain + vendored artifacts are ready. Run assembleDebug.
                Debug.Log(
                    $"[RemoteControl] Build preflight OK. " +
                    $"LocalGradle={GetLocalGradleCacheStatusSummary()}, " +
                    $"RuntimeLibs={GetLocalRuntimeDependenciesStatusSummary()}, " +
                    $"WebRTC={GetWebRtcAarStatusSummary()}, SHA256={GetWebRtcAarChecksumStatusSummary()}, " +
                    $"SDKPackages={GetAndroidSdkPackagesStatusSummary()}, " +
                    $"SDKLicense={GetAndroidSdkLicenseStatusSummary()}");

                if (!TryBuildGradleCompileSdkPropertyArgument(toolchain, projectPath, out var compileSdkArgument, out var compileSdkStatus))
                {
                    Debug.LogError($"[RemoteControl] Android compileSdk selection failed: {compileSdkStatus}");
                    return false;
                }

                var targetSdkArgument = BuildGradleTargetSdkPropertyArgument();

                var buildEnvironment = BuildProcessEnvironment(toolchain);
                var dependencyRootForBuild = ResolveDependencyRootForBuild(projectPath);
                var assembleArguments = JoinGradleArguments(
                    "assembleDebug",
                    BuildGradleDependencyPropertyArgument(dependencyRootForBuild),
                    compileSdkArgument,
                    targetSdkArgument);
                ShowEditorProgress("Remote Control - Build Companion APK", "Running Gradle assembleDebug...", 0.70f, ref showedProgress);
                var built = RunGradleCommandWithFallback(
                    projectPath,
                    toolchain.gradleExecutable,
                    assembleArguments,
                    buildEnvironment,
                    timeoutMs: GradleAssembleTimeoutMs,
                    timeoutLabel: "Gradle assembleDebug");
                if (!built)
                {
                    return false;
                }

                ShowEditorProgress("Remote Control - Build Companion APK", "Exporting APK...", 0.92f, ref showedProgress);
                if (!TryResolveBuildOutputApkPath(out var buildOutputApkPath, out var buildOutputReason))
                {
                    Debug.LogError($"[RemoteControl] Build output resolution failed: {buildOutputReason}");
                    return false;
                }

                if (!TryValidateApkFreshnessAgainstSources(buildOutputApkPath, out var freshnessReason))
                {
                    Debug.LogError($"[RemoteControl] Build produced stale APK: {freshnessReason}");
                    return false;
                }

                var buildOutputInfo = new FileInfo(buildOutputApkPath);
                Debug.Log($"[RemoteControl] Build output APK: {buildOutputInfo.FullName} (updated {buildOutputInfo.LastWriteTime:yyyy-MM-dd HH:mm:ss})");
                success = ExportBuiltApkToConfiguredPath(buildOutputApkPath);
                return success;
            }
            finally
            {
                ClearEditorProgress(showedProgress);
                RefreshDiagnosticsAfterOperation(
                    stage: "build_debug_apk",
                    target: "companion_apk",
                    reason: success ? "completed" : "build_failed_or_interrupted",
                    success: success,
                    clearAdbProbe: false,
                    fallback: false);
            }
        }

        private static bool InstallDebugApkInternal()
        {
            if (_dependencyDownloadInProgress)
            {
                Debug.LogWarning("[RemoteControl] Install blocked because dependency download is in progress.");
                return false;
            }

            var showedProgress = false;
            var success = false;
            try
            {
                ShowEditorProgress("Remote Control - Install Companion APK", "Running install preflight...", 0.12f, ref showedProgress);
                if (!CanInstallDebugApk(out var installReason, includeAdbProbe: false, allowAdbRestartRecovery: false))
                {
                    Debug.LogError($"[RemoteControl] Install preflight failed: {installReason}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Install Companion APK", "Resolving APK path...", 0.34f, ref showedProgress);
                if (!TryResolveInstallApkPath(out var apkPath, out installReason))
                {
                    Debug.LogError($"[RemoteControl] Install preflight failed: {installReason}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Install Companion APK", "Resolving ADB executable...", 0.56f, ref showedProgress);
                if (!TryResolveAdbForCompanion(out var adbExecutable, out installReason))
                {
                    Debug.LogError($"[RemoteControl] Install preflight failed: {installReason}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Install Companion APK", "Probing ADB install target...", 0.64f, ref showedProgress);
                var adbStatus = ProbeAdbInstallTargetStatus(
                    adbExecutable,
                    allowRestartRecovery: true,
                    allowCachedTimeoutFallback: true);
                if (!adbStatus.isReady)
                {
                    Debug.LogError($"[RemoteControl] Install preflight failed: ADB device not ready ({adbStatus.summary})");
                    return false;
                }

                ShowEditorProgress("Remote Control - Install Companion APK", "Configuring adb reverse (USB fallback)...", 0.70f, ref showedProgress);
                EnsureAdbReverseForStandbyPort(adbExecutable);

                ShowEditorProgress("Remote Control - Install Companion APK", "Installing APK on device...", 0.82f, ref showedProgress);
                var apkInfo = new FileInfo(apkPath);
                Debug.Log($"[RemoteControl] Installing APK: {apkInfo.FullName} (updated {apkInfo.LastWriteTime:yyyy-MM-dd HH:mm:ss})");
                success = RunProcess(
                    Directory.GetCurrentDirectory(),
                    adbExecutable,
                    $"install -r \"{apkPath}\"",
                    timeoutMs: AdbInstallTimeoutMs,
                    timeoutLabel: "ADB install");
                return success;
            }
            finally
            {
                ClearEditorProgress(showedProgress);
                RefreshDiagnosticsAfterOperation(
                    stage: "install_apk",
                    target: "companion_apk",
                    reason: success ? "completed" : "install_failed_or_interrupted",
                    success: success,
                    clearAdbProbe: true,
                    fallback: false);
            }
        }

        private static bool RunAppInternal()
        {
            if (_dependencyDownloadInProgress)
            {
                Debug.LogWarning("[RemoteControl] Run blocked because dependency download is in progress.");
                return false;
            }

            var showedProgress = false;
            var success = false;
            var fallbackUsed = false;
            try
            {
                ShowEditorProgress("Remote Control - Run Companion App", "Running app preflight...", 0.18f, ref showedProgress);
                if (!CanRunApp(out var runReason))
                {
                    Debug.LogError($"[RemoteControl] Run preflight failed: {runReason}");
                    return false;
                }

                var runReadiness = EvaluateRunAppReadiness(
                    includeAdbProbe: true,
                    allowAdbRestartRecovery: true);
                if (!runReadiness.canRunInstalledApp)
                {
                    Debug.LogError($"[RemoteControl] Run preflight failed: {runReadiness.installedAppReason}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Run Companion App", "Resolving ADB executable...", 0.44f, ref showedProgress);
                if (!TryResolveAdbForCompanion(out var adbExecutable, out runReason))
                {
                    Debug.LogError($"[RemoteControl] Run preflight failed: {runReason}");
                    return false;
                }

                ShowEditorProgress("Remote Control - Run Companion App", "Configuring adb reverse (USB fallback)...", 0.66f, ref showedProgress);
                EnsureAdbReverseForStandbyPort(adbExecutable);

                ShowEditorProgress("Remote Control - Run Companion App", "Launching app via adb...", 0.80f, ref showedProgress);
                var packageId = GetCompanionPackageId();
                var activityComponent = $"{packageId}/.MainActivity";

                if (runReadiness.canRunCurrentBuild)
                {
                    Debug.Log("[RemoteControl] Run App using current build/install path readiness.");
                }
                else
                {
                    Debug.LogWarning(
                        $"[RemoteControl] Run App is launching an already installed companion only. " +
                        $"Current build path is not ready ({runReadiness.currentBuildReason}).");
                }

                // Best-effort restart so latest installed APK code path is guaranteed to run.
                _ = RunProcess(
                    Directory.GetCurrentDirectory(),
                    adbExecutable,
                    $"shell am force-stop {packageId}",
                    timeoutMs: AdbForceStopTimeoutMs,
                    timeoutLabel: "ADB force-stop companion");

                if (RunProcess(
                        Directory.GetCurrentDirectory(),
                        adbExecutable,
                        $"shell am start -n {activityComponent} -a android.intent.action.MAIN -c android.intent.category.LAUNCHER",
                        timeoutMs: AdbLaunchTimeoutMs,
                        timeoutLabel: "ADB launch companion"))
                {
                    success = true;
                    return true;
                }

                Debug.LogWarning("[RemoteControl] Activity launch via am start failed. Falling back to monkey launcher.");
                fallbackUsed = true;
                success = RunProcess(
                    Directory.GetCurrentDirectory(),
                    adbExecutable,
                    $"shell monkey -p {packageId} -c android.intent.category.LAUNCHER 1",
                    timeoutMs: AdbLaunchTimeoutMs,
                    timeoutLabel: "ADB monkey launch companion");
                return success;
            }
            finally
            {
                ClearEditorProgress(showedProgress);
                RefreshDiagnosticsAfterOperation(
                    stage: "run_app",
                    target: "companion_app",
                    reason: success ? "completed" : "run_failed_or_interrupted",
                    success: success,
                    clearAdbProbe: true,
                    fallback: fallbackUsed);
            }
        }

        private static bool AcceptAndroidSdkLicensesInternal()
        {
            if (_dependencyDownloadInProgress)
            {
                Debug.LogWarning("[RemoteControl] License acceptance blocked because dependency download is in progress.");
                return false;
            }

            var showedProgress = false;
            var success = false;
            try
            {
                ShowEditorProgress("Remote Control - Accept SDK Licenses", "Resolving Android toolchain...", 0.12f, ref showedProgress);

                var projectPath = GetAndroidProjectPath();
                var toolchain = ResolveAndroidToolchain(projectPath);
                if (!TryValidateBuildToolchain(toolchain, out var reason))
                {
                    Debug.LogError($"[RemoteControl] SDK license acceptance preflight failed: {reason}");
                    return false;
                }

                if (VerifyAndroidSdkLicenseState(toolchain.sdkRoot, out var alreadyAcceptedStatus))
                {
                    Debug.Log($"[RemoteControl] Android SDK licenses already accepted. {alreadyAcceptedStatus}");
                    return true;
                }

                var sdkManager = toolchain.sdkManagerExecutable ?? ResolveSdkManagerExecutable(toolchain.sdkRoot);
                if (string.IsNullOrWhiteSpace(sdkManager))
                {
                    Debug.LogError(
                        $"[RemoteControl] sdkmanager executable not found under Android SDK. " +
                        $"Toolchain={FormatToolchainSummary(toolchain)}. Reinstall Android Build Support in Unity Hub.");
                    return false;
                }

                ShowEditorProgress("Remote Control - Accept SDK Licenses", "Running sdkmanager --licenses...", 0.45f, ref showedProgress);
                var environment = BuildProcessEnvironment(toolchain);
                var acceptInput = BuildAffirmativeInputLines(96);
                var execution = RunProcessDetailed(
                    workingDirectory: Directory.GetCurrentDirectory(),
                    fileName: sdkManager,
                    arguments: $"--licenses --sdk_root=\"{toolchain.sdkRoot}\"",
                    environmentVariables: environment,
                    standardInput: acceptInput,
                    timeoutMs: SdkLicenseAcceptanceTimeoutMs,
                    timeoutLabel: "sdkmanager --licenses");

                if (!execution.started || execution.exitCode != 0)
                {
                    Debug.LogError(
                        $"[RemoteControl] sdkmanager --licenses failed. " +
                        $"Source={toolchain.sourceLabel ?? "-"}, " +
                        $"SDKManager={sdkManager}, ExitCode={execution.exitCode}, " +
                        $"StdOut={SummarizeProcessOutput(execution.standardOutput)}, " +
                        $"StdErr={SummarizeProcessOutput(execution.standardError)}. " +
                        "Open Unity Hub > Android Build Support and validate SDK installation.");
                    return false;
                }

                ShowEditorProgress("Remote Control - Accept SDK Licenses", "Verifying license state...", 0.92f, ref showedProgress);
                if (!VerifyAndroidSdkLicenseState(toolchain.sdkRoot, out var verifyStatus))
                {
                    Debug.LogError($"[RemoteControl] SDK license verification failed after acceptance step: {verifyStatus}");
                    return false;
                }

                Debug.Log($"[RemoteControl] Android SDK licenses accepted. {verifyStatus}");
                success = true;
                return true;
            }
            finally
            {
                ClearEditorProgress(showedProgress);
                RefreshDiagnosticsAfterOperation(
                    stage: "accept_sdk_licenses",
                    target: "android_sdk",
                    reason: success ? "completed" : "license_acceptance_failed_or_interrupted",
                    success: success,
                    clearAdbProbe: false,
                    fallback: false);
            }
        }

        /// <summary>
        /// Returns true when local dependency payload required for build is present and valid.
        /// </summary>
        public static bool AreCompanionDependenciesReady(out string reason)
        {
            var projectPath = GetAndroidProjectPath();
            if (!Directory.Exists(projectPath))
            {
                reason = $"Android project missing: {projectPath}";
                return false;
            }

            if (!VerifyWebRtcAarPresent(projectPath, out reason))
            {
                reason = $"Missing WebRTC AAR: {reason}";
                return false;
            }

            if (!VerifyWebRtcAarChecksum(projectPath, out reason))
            {
                reason = $"Invalid WebRTC checksum: {reason}";
                return false;
            }

            if (!VerifyLocalRuntimeLibraries(projectPath, out reason))
            {
                reason = $"Runtime deps missing: {reason}";
                return false;
            }

            reason = "Ready";
            return true;
        }

        /// <summary>
        /// Returns true only when all required local files/prerequisites for APK build are ready.
        /// </summary>
        public static bool CanBuildDebugApk(out string reason)
        {
            var projectPath = GetAndroidProjectPath();
            if (!Directory.Exists(projectPath))
            {
                reason = $"Android project missing: {projectPath}";
                return false;
            }

            if (_dependencyDownloadInProgress)
            {
                reason = "Dependency download is in progress.";
                return false;
            }

            if (!VerifyWebRtcAarPresent(projectPath, out reason))
            {
                reason = $"Missing WebRTC AAR: {reason}";
                return false;
            }

            if (!VerifyWebRtcAarChecksum(projectPath, out reason))
            {
                reason = $"Invalid WebRTC checksum: {reason}";
                return false;
            }

            if (!VerifyLocalRuntimeLibraries(projectPath, out reason))
            {
                reason = $"Runtime deps missing: {reason}";
                return false;
            }

            var toolchain = ResolveAndroidToolchain(projectPath);
            if (!TryValidateBuildToolchain(toolchain, out reason))
            {
                return false;
            }

            if (!VerifyAndroidSdkPackagesForCompanion(toolchain.sdkRoot, projectPath, out reason))
            {
                reason = $"SDK packages missing: {reason}";
                return false;
            }

            if (!VerifyAndroidSdkLicenseState(toolchain.sdkRoot, out reason))
            {
                reason = $"SDK license not ready: {reason}";
                return false;
            }

            reason = "Ready";
            return true;
        }

        /// <summary>
        /// Returns true when ADB install can run (build prerequisites + APK file + adb tool are ready).
        /// </summary>
        public static bool CanInstallDebugApk(out string reason)
        {
            return CanInstallDebugApk(
                out reason,
                includeAdbProbe: true,
                allowAdbRestartRecovery: false);
        }

        private static bool CanInstallDebugApk(
            out string reason,
            bool includeAdbProbe,
            bool allowAdbRestartRecovery)
        {
            if (!CanBuildDebugApk(out var buildReason))
            {
                reason = $"Build prerequisites missing: {buildReason}";
                return false;
            }

            if (!TryResolveInstallApkPath(out _, out reason))
            {
                return false;
            }

            if (!TryResolveAdbForCompanion(out var adbExecutable, out reason))
            {
                return false;
            }

            if (!includeAdbProbe)
            {
                reason = "Ready";
                return true;
            }

            var status = ProbeAdbInstallTargetStatus(
                adbExecutable,
                allowRestartRecovery: allowAdbRestartRecovery,
                allowCachedTimeoutFallback: true);
            if (!status.isReady)
            {
                reason = $"ADB device not ready: {status.summary}";
                return false;
            }

            reason = "Ready";
            return true;
        }

        /// <summary>
        /// Returns true when app run command can execute on either the current-build path
        /// or the installed-app-only fallback path.
        /// </summary>
        public static bool CanRunApp(out string reason)
        {
            var readiness = EvaluateRunAppReadiness(
                includeAdbProbe: true,
                allowAdbRestartRecovery: false);
            reason = readiness.canRunCurrentBuild
                ? "Ready"
                : readiness.canRunInstalledApp
                    ? $"Installed app launch ready. Current build path blocked: {readiness.currentBuildReason}"
                    : readiness.installedAppReason;
            return readiness.canRunCurrentBuild || readiness.canRunInstalledApp;
        }

        private static RunAppReadiness EvaluateRunAppReadiness(
            bool includeAdbProbe,
            bool allowAdbRestartRecovery)
        {
            var hasPackageId = !string.IsNullOrWhiteSpace(GetCompanionPackageId());
            var packageIdReason = hasPackageId ? "Ready" : "Companion package id is empty.";

            var canBuild = CanBuildDebugApk(out var buildReason);
            var canInstall = CanInstallDebugApk(
                out var installReason,
                includeAdbProbe: includeAdbProbe,
                allowAdbRestartRecovery: allowAdbRestartRecovery);

            var canRunCurrentBuild = canInstall && hasPackageId;
            var currentBuildReason = !canBuild
                ? $"Build prerequisites missing: {buildReason}"
                : !canInstall
                    ? installReason
                    : packageIdReason;

            var canRunInstalledApp = false;
            var installedAppReason = packageIdReason;
            if (hasPackageId)
            {
                if (!TryResolveAdbForCompanion(out var adbExecutable, out var adbReason))
                {
                    installedAppReason = adbReason;
                }
                else if (!includeAdbProbe)
                {
                    canRunInstalledApp = true;
                    installedAppReason = "Ready";
                }
                else
                {
                    var adbStatus = ProbeAdbInstallTargetStatus(
                        adbExecutable,
                        allowRestartRecovery: allowAdbRestartRecovery,
                        allowCachedTimeoutFallback: true);
                    canRunInstalledApp = adbStatus.isReady;
                    installedAppReason = adbStatus.isReady
                        ? "Ready"
                        : $"ADB device not ready: {adbStatus.summary}";
                }
            }

            var runModeSummary = canRunCurrentBuild
                ? "Ready for Build -> Install -> Run path"
                : canRunInstalledApp
                    ? "Can launch installed companion only"
                    : "Run path blocked";

            return new RunAppReadiness(
                canRunCurrentBuild,
                canRunInstalledApp,
                currentBuildReason,
                installedAppReason,
                runModeSummary);
        }

        private static void EnsureCliStep(bool ok, string stepName)
        {
            if (ok)
            {
                return;
            }

            throw new InvalidOperationException($"Android companion CLI step failed: {stepName}");
        }
    }
}
