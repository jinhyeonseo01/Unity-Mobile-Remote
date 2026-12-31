using UnityEditor;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private sealed class DefaultAndroidBuildDiagnosticsService : IAndroidBuildDiagnosticsService
        {
            private readonly IAndroidBuildOperationService _operation;
            private readonly IAndroidBuildToolchainService _toolchain;
            private readonly IAndroidBuildDependencyService _dependency;
            private readonly IAndroidBuildAdbService _adb;
            private readonly IAndroidBuildOutputService _output;
            private readonly IAndroidBuildWorkflowService _workflow;
            private AndroidBuildDiagnosticsModel _cached;

            public DefaultAndroidBuildDiagnosticsService(
                IAndroidBuildOperationService operation,
                IAndroidBuildToolchainService toolchain,
                IAndroidBuildDependencyService dependency,
                IAndroidBuildAdbService adb,
                IAndroidBuildOutputService output,
                IAndroidBuildWorkflowService workflow)
            {
                _operation = operation;
                _toolchain = toolchain;
                _dependency = dependency;
                _adb = adb;
                _output = output;
                _workflow = workflow;
            }

            public AndroidBuildDiagnosticsModel GetDiagnostics(bool forceRefresh = false, bool includeAdbProbe = true)
            {
                var now = EditorApplication.timeSinceStartup;
                var busy = _operation.IsDependencyDownloadInProgress();
                var operationInProgress = _operation.IsOperationInProgress();
                var shouldCollectAdbProbe = includeAdbProbe || !operationInProgress;
                var refreshInterval = busy ? DiagnosticsBusyRefreshIntervalSec : DiagnosticsIdleRefreshIntervalSec;
                if (!forceRefresh &&
                    _cached != null &&
                    _cached.IsValid &&
                    now - _cached.CapturedAt < refreshInterval &&
                    (!shouldCollectAdbProbe || _cached.IncludesAdbProbe))
                {
                    return _cached;
                }

                var hasAdbProbe = false;
                var adbInstallTargetReady = false;
                string adbInstallTargetStatus;
                if (shouldCollectAdbProbe)
                {
                    adbInstallTargetStatus = _adb.GetAdbInstallTargetStatusSummary(out adbInstallTargetReady);
                    hasAdbProbe = true;
                }
                else if (_cached != null && _cached.IncludesAdbProbe)
                {
                    adbInstallTargetReady = _cached.AdbInstallTargetReady;
                    adbInstallTargetStatus = _cached.AdbInstallTargetStatus;
                    hasAdbProbe = true;
                }
                else
                {
                    adbInstallTargetStatus = operationInProgress
                        ? "Deferred while build tools are busy"
                        : "Deferred";
                }

                var webRtcAarReady = _dependency.IsWebRtcAarReady(out _);
                var dependenciesReady = _dependency.AreCompanionDependenciesReady(out _);
                var sdkPackagesReady = _toolchain.IsAndroidSdkPackagesReady(out _);
                var sdkLicenseReady = _toolchain.IsAndroidSdkLicenseReady(out _);
                var compatibilityAdvisory = _toolchain.GetCompatibilityAdvisorySummary();
                var canBuild = _workflow.CanBuildDebugApk(out var buildReason);

                bool canInstall;
                string installReason;
                if (!canBuild)
                {
                    canInstall = false;
                    installReason = $"Build prerequisites missing: {buildReason}";
                }
                else if (!_output.TryResolveInstallApkPath(out _, out installReason))
                {
                    canInstall = false;
                }
                else if (!hasAdbProbe)
                {
                    canInstall = false;
                    installReason = operationInProgress
                        ? "ADB probe deferred while build tools are busy."
                        : "ADB probe unavailable.";
                }
                else if (!adbInstallTargetReady)
                {
                    canInstall = false;
                    installReason = $"ADB device not ready: {adbInstallTargetStatus}";
                }
                else
                {
                    canInstall = true;
                    installReason = "Ready";
                }

                var hasPackageId = !string.IsNullOrWhiteSpace(_output.GetCompanionPackageId());
                var packageIdReason = hasPackageId ? "Ready" : "Companion package id is empty.";
                var canRunCurrentBuild = canInstall && hasPackageId;
                var runCurrentBuildReason = !canBuild
                    ? $"Build prerequisites missing: {buildReason}"
                    : !canInstall
                        ? installReason
                        : packageIdReason;
                var canRunInstalledApp = hasAdbProbe && adbInstallTargetReady && hasPackageId;
                var runInstalledAppReason = !hasPackageId
                    ? packageIdReason
                    : !hasAdbProbe
                        ? (operationInProgress ? "ADB probe deferred while build tools are busy." : "ADB probe unavailable.")
                        : adbInstallTargetReady
                            ? "Ready"
                            : $"ADB device not ready: {adbInstallTargetStatus}";
                var runModeSummary = canRunCurrentBuild
                    ? "Ready for Build -> Install -> Run path"
                    : canRunInstalledApp
                        ? "Can launch installed companion only"
                        : "Run path blocked";

                _cached = new AndroidBuildDiagnosticsModel(
                    isValid: true,
                    includesAdbProbe: hasAdbProbe,
                    capturedAt: now,
                    operationInProgress: operationInProgress,
                    downloading: busy,
                    progress01: _operation.GetDependencyDownloadProgress01(),
                    activeOperation: _operation.GetActiveOperationStatusSummary(),
                    projectPath: _toolchain.GetAndroidProjectPath(),
                    apkOutputPath: _output.GetConfiguredOutputApkPath(),
                    localCachePath: _toolchain.GetLocalGradleUserHomePath(),
                    toolchain: _toolchain.GetAndroidToolchainSummary(),
                    targetSdk: _toolchain.GetAndroidTargetSdkStatusSummary(),
                    localGradleCache: _toolchain.GetLocalGradleCacheStatusSummary(),
                    localRuntimeDeps: _dependency.GetLocalRuntimeDependenciesStatusSummary(),
                    webRtcAar: _dependency.GetWebRtcAarStatusSummary(),
                    webRtcSha256: _dependency.GetWebRtcAarChecksumStatusSummary(),
                    sdkPackages: _toolchain.GetAndroidSdkPackagesStatusSummary(),
                    sdkLicense: _toolchain.GetAndroidSdkLicenseStatusSummary(),
                    dependencyStatus: _operation.GetDependencyDownloadStatusSummary(),
                    webRtcAarReady: webRtcAarReady,
                    dependenciesReady: dependenciesReady,
                    sdkPackagesReady: sdkPackagesReady,
                    sdkLicenseReady: sdkLicenseReady,
                    adbInstallTargetStatus: adbInstallTargetStatus,
                    adbInstallTargetReady: adbInstallTargetReady,
                    canBuild: canBuild,
                    canInstall: canInstall,
                    buildReason: buildReason,
                    installReason: installReason,
                    canRunCurrentBuild: canRunCurrentBuild,
                    canRunInstalledApp: canRunInstalledApp,
                    runCurrentBuildReason: runCurrentBuildReason,
                    runInstalledAppReason: runInstalledAppReason,
                    runModeSummary: runModeSummary,
                    compatibilityAdvisory: compatibilityAdvisory);
                return _cached;
            }

            public void Invalidate()
            {
                _cached = null;
            }
        }
    }
}
