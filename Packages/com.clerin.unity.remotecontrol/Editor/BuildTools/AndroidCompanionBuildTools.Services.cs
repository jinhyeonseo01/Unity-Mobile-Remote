using UnityEditor;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private const double DiagnosticsBusyRefreshIntervalSec = 0.10d;
        private const double DiagnosticsIdleRefreshIntervalSec = 2.0d;

        private static AndroidBuildServiceRegistry _serviceRegistry;

        public static IAndroidBuildOperationService OperationService => ServiceRegistry.Operation;
        public static IAndroidBuildEnvironmentService EnvironmentService => ServiceRegistry.Environment;
        public static IAndroidBuildArtifactsService ArtifactsService => ServiceRegistry.Artifacts;
        public static IAndroidBuildDiagnosticsService DiagnosticsService => ServiceRegistry.Diagnostics;
        public static IAndroidBuildWorkflowService WorkflowService => ServiceRegistry.Workflow;

        internal static void ResetServicesForTests()
        {
            _serviceRegistry = null;
        }

        private static AndroidBuildServiceRegistry ServiceRegistry => _serviceRegistry ??= AndroidBuildServiceRegistry.CreateDefault();

        private sealed class AndroidBuildServiceRegistry
        {
            private AndroidBuildServiceRegistry(
                IAndroidBuildOperationService operation,
                IAndroidBuildToolchainService toolchain,
                IAndroidBuildDependencyService dependency,
                IAndroidBuildAdbService adb,
                IAndroidBuildOutputService output,
                IAndroidBuildEnvironmentService environment,
                IAndroidBuildArtifactsService artifacts,
                IAndroidBuildDiagnosticsService diagnostics,
                IAndroidBuildWorkflowService workflow)
            {
                Operation = operation;
                Toolchain = toolchain;
                Dependency = dependency;
                Adb = adb;
                Output = output;
                Environment = environment;
                Artifacts = artifacts;
                Diagnostics = diagnostics;
                Workflow = workflow;
            }

            public IAndroidBuildOperationService Operation { get; }
            public IAndroidBuildToolchainService Toolchain { get; }
            public IAndroidBuildDependencyService Dependency { get; }
            public IAndroidBuildAdbService Adb { get; }
            public IAndroidBuildOutputService Output { get; }
            public IAndroidBuildEnvironmentService Environment { get; }
            public IAndroidBuildArtifactsService Artifacts { get; }
            public IAndroidBuildDiagnosticsService Diagnostics { get; }
            public IAndroidBuildWorkflowService Workflow { get; }

            public static AndroidBuildServiceRegistry CreateDefault()
            {
                var operation = new DefaultAndroidBuildOperationService();
                var toolchain = new DefaultAndroidBuildToolchainService();
                var dependency = new DefaultAndroidBuildDependencyService();
                var adb = new DefaultAndroidBuildAdbService();
                var output = new DefaultAndroidBuildOutputService();
                var environment = new DefaultAndroidBuildEnvironmentService(toolchain, adb);
                var artifacts = new DefaultAndroidBuildArtifactsService(toolchain, dependency, output);
                var workflow = new DefaultAndroidBuildWorkflowService(operation, toolchain, dependency, adb, output);
                var diagnostics = new DefaultAndroidBuildDiagnosticsService(operation, toolchain, dependency, adb, output, workflow);
                return new AndroidBuildServiceRegistry(operation, toolchain, dependency, adb, output, environment, artifacts, diagnostics, workflow);
            }
        }

        private sealed class DefaultAndroidBuildOperationService : IAndroidBuildOperationService
        {
            public bool IsOperationInProgress()
            {
                lock (OperationGate)
                {
                    return !string.IsNullOrWhiteSpace(_activeOperationName);
                }
            }

            public string GetActiveOperationStatusSummary()
            {
                lock (OperationGate)
                {
                    if (string.IsNullOrWhiteSpace(_activeOperationName))
                    {
                        return "Idle";
                    }

                    var elapsed = _activeOperationStartedAtUtc == System.DateTime.MinValue
                        ? System.TimeSpan.Zero
                        : System.DateTime.UtcNow - _activeOperationStartedAtUtc;
                    elapsed = elapsed < System.TimeSpan.Zero ? System.TimeSpan.Zero : elapsed;
                    return $"{_activeOperationName} ({elapsed:mm\\:ss})";
                }
            }

            public bool IsDependencyDownloadInProgress()
            {
                return AndroidCompanionBuildTools.IsDependencyDownloadInProgress();
            }

            public float GetDependencyDownloadProgress01()
            {
                return AndroidCompanionBuildTools.GetDependencyDownloadProgress01();
            }

            public string GetDependencyDownloadStatusSummary()
            {
                return AndroidCompanionBuildTools.GetDependencyDownloadStatusSummary();
            }
        }

        private sealed class DefaultAndroidBuildToolchainService : IAndroidBuildToolchainService
        {
            public string GetAndroidProjectPath() => AndroidCompanionBuildTools.GetAndroidProjectPath();
            public string GetAndroidDependencyRootPath() => AndroidCompanionBuildTools.GetAndroidDependencyRootPath();
            public string GetLocalGradleUserHomePath() => AndroidCompanionBuildTools.GetLocalGradleUserHomePath();
            public string GetAndroidToolchainSummary() => AndroidCompanionBuildTools.GetAndroidToolchainSummary();
            public string GetAndroidTargetSdkStatusSummary() => AndroidCompanionBuildTools.GetAndroidTargetSdkStatusSummary();
            public string GetLocalGradleCacheStatusSummary() => AndroidCompanionBuildTools.GetLocalGradleCacheStatusSummary();
            public bool IsBuildToolchainValid(out string reason) => AndroidCompanionBuildTools.IsBuildToolchainReady(out reason);
            public string GetAndroidSdkPackagesStatusSummary() => AndroidCompanionBuildTools.GetAndroidSdkPackagesStatusSummary();
            public bool IsAndroidSdkPackagesReady(out string reason) => AndroidCompanionBuildTools.IsAndroidSdkPackagesReady(out reason);
            public string GetAndroidSdkLicenseStatusSummary() => AndroidCompanionBuildTools.GetAndroidSdkLicenseStatusSummary();
            public bool IsAndroidSdkLicenseReady(out string reason) => AndroidCompanionBuildTools.IsAndroidSdkLicenseReady(out reason);
            public string GetCompatibilityAdvisorySummary() => AndroidCompanionBuildTools.GetCompatibilityAdvisorySummary();
            public bool PrepareLocalGradleCache() => AndroidCompanionBuildTools.PrepareLocalGradleCacheInternal();
            public bool AcceptAndroidSdkLicenses() => AndroidCompanionBuildTools.AcceptAndroidSdkLicensesInternal();
        }

        private sealed class DefaultAndroidBuildDependencyService : IAndroidBuildDependencyService
        {
            public string GetWebRtcAarStatusSummary() => AndroidCompanionBuildTools.GetWebRtcAarStatusSummary();
            public bool IsWebRtcAarReady(out string reason) => AndroidCompanionBuildTools.IsWebRtcAarReady(out reason);
            public string GetWebRtcAarChecksumStatusSummary() => AndroidCompanionBuildTools.GetWebRtcAarChecksumStatusSummary();
            public bool IsWebRtcAarChecksumValid(out string reason) => AndroidCompanionBuildTools.IsWebRtcAarChecksumValid(out reason);
            public string GetLocalRuntimeDependenciesStatusSummary() => AndroidCompanionBuildTools.GetLocalRuntimeDependenciesStatusSummary();
            public bool AreLocalRuntimeDependenciesReady(out string reason) => AndroidCompanionBuildTools.AreLocalRuntimeDependenciesReady(out reason);
            public bool AreCompanionDependenciesReady(out string reason) => AndroidCompanionBuildTools.AreCompanionDependenciesReady(out reason);
            public bool DownloadCompanionDependencies() => AndroidCompanionBuildTools.DownloadCompanionDependenciesInternal();
        }

        private sealed class DefaultAndroidBuildAdbService : IAndroidBuildAdbService
        {
            public bool IsAdbAvailable(out string reason) => AndroidCompanionBuildTools.IsAdbAvailable(out reason);
            public string GetAdbInstallTargetStatusSummary(out bool isReady) => AndroidCompanionBuildTools.GetAdbInstallTargetStatusSummary(out isReady);
            public bool IsAdbInstallTargetReady(out string reason) => AndroidCompanionBuildTools.IsAdbInstallTargetReady(out reason);
            public bool RestartAdbServer() => AndroidCompanionBuildTools.RestartAdbServerInternal(logOnSuccess: true);
            public bool InstallDebugApk() => AndroidCompanionBuildTools.InstallDebugApkInternal();
            public bool RunApp() => AndroidCompanionBuildTools.RunAppInternal();
        }

        private sealed class DefaultAndroidBuildOutputService : IAndroidBuildOutputService
        {
            public string GetConfiguredOutputDirectoryPath() => AndroidCompanionBuildTools.GetConfiguredOutputDirectoryPath();
            public string GetConfiguredOutputApkPath() => AndroidCompanionBuildTools.GetConfiguredOutputApkPath();
            public string GetDebugApkPath() => AndroidCompanionBuildTools.GetDebugApkPath();
            public string GetCompanionPackageId() => AndroidCompanionBuildTools.GetCompanionPackageId();
            public bool TryResolveInstallApkPath(out string apkPath, out string reason) => AndroidCompanionBuildTools.TryResolveInstallApkPath(out apkPath, out reason);
            public bool OpenConfiguredOutputFolder() => AndroidCompanionBuildTools.OpenConfiguredOutputFolder();
        }

        private sealed class DefaultAndroidBuildEnvironmentService : IAndroidBuildEnvironmentService
        {
            private readonly IAndroidBuildToolchainService _toolchain;
            private readonly IAndroidBuildAdbService _adb;

            public DefaultAndroidBuildEnvironmentService(
                IAndroidBuildToolchainService toolchain,
                IAndroidBuildAdbService adb)
            {
                _toolchain = toolchain;
                _adb = adb;
            }

            public string GetAndroidProjectPath() => _toolchain.GetAndroidProjectPath();
            public string GetLocalGradleUserHomePath() => _toolchain.GetLocalGradleUserHomePath();
            public string GetAndroidToolchainSummary() => _toolchain.GetAndroidToolchainSummary();
            public string GetAndroidTargetSdkStatusSummary() => _toolchain.GetAndroidTargetSdkStatusSummary();
            public string GetAndroidSdkPackagesStatusSummary() => _toolchain.GetAndroidSdkPackagesStatusSummary();
            public bool IsAndroidSdkPackagesReady(out string reason) => _toolchain.IsAndroidSdkPackagesReady(out reason);
            public string GetAndroidSdkLicenseStatusSummary() => _toolchain.GetAndroidSdkLicenseStatusSummary();
            public bool IsAndroidSdkLicenseReady(out string reason) => _toolchain.IsAndroidSdkLicenseReady(out reason);
            public string GetAdbInstallTargetStatusSummary(out bool isReady) => _adb.GetAdbInstallTargetStatusSummary(out isReady);
        }

        private sealed class DefaultAndroidBuildArtifactsService : IAndroidBuildArtifactsService
        {
            private readonly IAndroidBuildToolchainService _toolchain;
            private readonly IAndroidBuildDependencyService _dependency;
            private readonly IAndroidBuildOutputService _output;

            public DefaultAndroidBuildArtifactsService(
                IAndroidBuildToolchainService toolchain,
                IAndroidBuildDependencyService dependency,
                IAndroidBuildOutputService output)
            {
                _toolchain = toolchain;
                _dependency = dependency;
                _output = output;
            }

            public string GetConfiguredOutputDirectoryPath() => _output.GetConfiguredOutputDirectoryPath();
            public string GetConfiguredOutputApkPath() => _output.GetConfiguredOutputApkPath();
            public string GetDebugApkPath() => _output.GetDebugApkPath();
            public bool OpenConfiguredOutputFolder() => _output.OpenConfiguredOutputFolder();
            public string GetLocalGradleCacheStatusSummary() => _toolchain.GetLocalGradleCacheStatusSummary();
            public string GetWebRtcAarStatusSummary() => _dependency.GetWebRtcAarStatusSummary();
            public bool IsWebRtcAarReady(out string reason) => _dependency.IsWebRtcAarReady(out reason);
            public string GetWebRtcAarChecksumStatusSummary() => _dependency.GetWebRtcAarChecksumStatusSummary();
            public string GetLocalRuntimeDependenciesStatusSummary() => _dependency.GetLocalRuntimeDependenciesStatusSummary();
            public bool AreCompanionDependenciesReady(out string reason) => _dependency.AreCompanionDependenciesReady(out reason);
        }
    }
}
