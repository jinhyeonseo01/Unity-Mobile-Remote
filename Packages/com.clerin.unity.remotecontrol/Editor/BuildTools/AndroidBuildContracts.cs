namespace Clerin.UnityRemoteControl.Editor
{
    public sealed class AndroidBuildDiagnosticsModel
    {
        public AndroidBuildDiagnosticsModel(
            bool isValid,
            bool includesAdbProbe,
            double capturedAt,
            bool operationInProgress,
            bool downloading,
            float progress01,
            string activeOperation,
            string projectPath,
            string apkOutputPath,
            string localCachePath,
            string toolchain,
            string targetSdk,
            string localGradleCache,
            string localRuntimeDeps,
            string webRtcAar,
            string webRtcSha256,
            string sdkPackages,
            string sdkLicense,
            string dependencyStatus,
            bool webRtcAarReady,
            bool dependenciesReady,
            bool sdkPackagesReady,
            bool sdkLicenseReady,
            string adbInstallTargetStatus,
            bool adbInstallTargetReady,
            bool canBuild,
            bool canInstall,
            string buildReason,
            string installReason,
            bool canRunCurrentBuild,
            bool canRunInstalledApp,
            string runCurrentBuildReason,
            string runInstalledAppReason,
            string runModeSummary,
            string compatibilityAdvisory)
        {
            IsValid = isValid;
            IncludesAdbProbe = includesAdbProbe;
            CapturedAt = capturedAt;
            OperationInProgress = operationInProgress;
            Downloading = downloading;
            Progress01 = progress01;
            ActiveOperation = activeOperation;
            ProjectPath = projectPath;
            ApkOutputPath = apkOutputPath;
            LocalCachePath = localCachePath;
            Toolchain = toolchain;
            TargetSdk = targetSdk;
            LocalGradleCache = localGradleCache;
            LocalRuntimeDeps = localRuntimeDeps;
            WebRtcAar = webRtcAar;
            WebRtcSha256 = webRtcSha256;
            SdkPackages = sdkPackages;
            SdkLicense = sdkLicense;
            DependencyStatus = dependencyStatus;
            WebRtcAarReady = webRtcAarReady;
            DependenciesReady = dependenciesReady;
            SdkPackagesReady = sdkPackagesReady;
            SdkLicenseReady = sdkLicenseReady;
            AdbInstallTargetStatus = adbInstallTargetStatus;
            AdbInstallTargetReady = adbInstallTargetReady;
            CanBuild = canBuild;
            CanInstall = canInstall;
            BuildReason = buildReason;
            InstallReason = installReason;
            CanRunCurrentBuild = canRunCurrentBuild;
            CanRunInstalledApp = canRunInstalledApp;
            RunCurrentBuildReason = runCurrentBuildReason;
            RunInstalledAppReason = runInstalledAppReason;
            RunModeSummary = runModeSummary;
            CompatibilityAdvisory = compatibilityAdvisory;
            CanRun = CanRunCurrentBuild || CanRunInstalledApp;
            RunReason = CanRunCurrentBuild
                ? "Ready"
                : CanRunInstalledApp
                    ? $"Installed app launch ready. Current build path blocked: {RunCurrentBuildReason}"
                    : RunInstalledAppReason;
        }

        public bool IsValid { get; }
        public bool IncludesAdbProbe { get; }
        public double CapturedAt { get; }
        public bool OperationInProgress { get; }
        public bool Downloading { get; }
        public float Progress01 { get; }
        public string ActiveOperation { get; }
        public string ProjectPath { get; }
        public string ApkOutputPath { get; }
        public string LocalCachePath { get; }
        public string Toolchain { get; }
        public string TargetSdk { get; }
        public string LocalGradleCache { get; }
        public string LocalRuntimeDeps { get; }
        public string WebRtcAar { get; }
        public string WebRtcSha256 { get; }
        public string SdkPackages { get; }
        public string SdkLicense { get; }
        public string DependencyStatus { get; }
        public bool WebRtcAarReady { get; }
        public bool DependenciesReady { get; }
        public bool SdkPackagesReady { get; }
        public bool SdkLicenseReady { get; }
        public string AdbInstallTargetStatus { get; }
        public bool AdbInstallTargetReady { get; }
        public bool CanBuild { get; }
        public bool CanInstall { get; }
        public bool CanRunCurrentBuild { get; }
        public bool CanRunInstalledApp { get; }
        public bool CanRun { get; }
        public string BuildReason { get; }
        public string InstallReason { get; }
        public string RunCurrentBuildReason { get; }
        public string RunInstalledAppReason { get; }
        public string RunModeSummary { get; }
        public string CompatibilityAdvisory { get; }
        public string RunReason { get; }
    }

    public interface IAndroidBuildOperationService
    {
        bool IsOperationInProgress();
        string GetActiveOperationStatusSummary();
        bool IsDependencyDownloadInProgress();
        float GetDependencyDownloadProgress01();
        string GetDependencyDownloadStatusSummary();
    }

    internal interface IAndroidBuildToolchainService
    {
        string GetAndroidProjectPath();
        string GetAndroidDependencyRootPath();
        string GetLocalGradleUserHomePath();
        string GetAndroidToolchainSummary();
        string GetAndroidTargetSdkStatusSummary();
        string GetLocalGradleCacheStatusSummary();
        bool IsBuildToolchainValid(out string reason);
        string GetAndroidSdkPackagesStatusSummary();
        bool IsAndroidSdkPackagesReady(out string reason);
        string GetAndroidSdkLicenseStatusSummary();
        bool IsAndroidSdkLicenseReady(out string reason);
        string GetCompatibilityAdvisorySummary();
        bool PrepareLocalGradleCache();
        bool AcceptAndroidSdkLicenses();
    }

    internal interface IAndroidBuildDependencyService
    {
        string GetWebRtcAarStatusSummary();
        bool IsWebRtcAarReady(out string reason);
        string GetWebRtcAarChecksumStatusSummary();
        bool IsWebRtcAarChecksumValid(out string reason);
        string GetLocalRuntimeDependenciesStatusSummary();
        bool AreLocalRuntimeDependenciesReady(out string reason);
        bool AreCompanionDependenciesReady(out string reason);
        bool DownloadCompanionDependencies();
    }

    internal interface IAndroidBuildAdbService
    {
        bool IsAdbAvailable(out string reason);
        string GetAdbInstallTargetStatusSummary(out bool isReady);
        bool IsAdbInstallTargetReady(out string reason);
        bool RestartAdbServer();
        bool InstallDebugApk();
        bool RunApp();
    }

    internal interface IAndroidBuildOutputService
    {
        string GetConfiguredOutputDirectoryPath();
        string GetConfiguredOutputApkPath();
        string GetDebugApkPath();
        string GetCompanionPackageId();
        bool TryResolveInstallApkPath(out string apkPath, out string reason);
        bool OpenConfiguredOutputFolder();
    }

    public interface IAndroidBuildEnvironmentService
    {
        string GetAndroidProjectPath();
        string GetLocalGradleUserHomePath();
        string GetAndroidToolchainSummary();
        string GetAndroidTargetSdkStatusSummary();
        string GetAndroidSdkPackagesStatusSummary();
        bool IsAndroidSdkPackagesReady(out string reason);
        string GetAndroidSdkLicenseStatusSummary();
        bool IsAndroidSdkLicenseReady(out string reason);
        string GetAdbInstallTargetStatusSummary(out bool isReady);
    }

    public interface IAndroidBuildArtifactsService
    {
        string GetConfiguredOutputDirectoryPath();
        string GetConfiguredOutputApkPath();
        string GetDebugApkPath();
        bool OpenConfiguredOutputFolder();
        string GetLocalGradleCacheStatusSummary();
        string GetWebRtcAarStatusSummary();
        bool IsWebRtcAarReady(out string reason);
        string GetWebRtcAarChecksumStatusSummary();
        string GetLocalRuntimeDependenciesStatusSummary();
        bool AreCompanionDependenciesReady(out string reason);
    }

    public interface IAndroidBuildDiagnosticsService
    {
        AndroidBuildDiagnosticsModel GetDiagnostics(bool forceRefresh = false, bool includeAdbProbe = true);
        void Invalidate();
    }

    public interface IAndroidBuildWorkflowService
    {
        bool BuildDebugApk();
        bool PrepareLocalGradleCache();
        bool DownloadCompanionDependencies();
        bool AcceptAndroidSdkLicenses();
        bool RestartAdbServer();
        bool InstallDebugApk();
        bool RunApp();
        bool CanBuildDebugApk(out string reason);
        bool CanInstallDebugApk(out string reason);
        bool CanRunApp(out string reason);
    }
}
