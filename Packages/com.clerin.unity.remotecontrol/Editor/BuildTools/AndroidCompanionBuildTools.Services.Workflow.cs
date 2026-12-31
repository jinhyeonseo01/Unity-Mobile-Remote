using System.IO;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private sealed class DefaultAndroidBuildWorkflowService : IAndroidBuildWorkflowService
        {
            private readonly IAndroidBuildOperationService _operation;
            private readonly IAndroidBuildToolchainService _toolchain;
            private readonly IAndroidBuildDependencyService _dependency;
            private readonly IAndroidBuildAdbService _adb;
            private readonly IAndroidBuildOutputService _output;

            public DefaultAndroidBuildWorkflowService(
                IAndroidBuildOperationService operation,
                IAndroidBuildToolchainService toolchain,
                IAndroidBuildDependencyService dependency,
                IAndroidBuildAdbService adb,
                IAndroidBuildOutputService output)
            {
                _operation = operation;
                _toolchain = toolchain;
                _dependency = dependency;
                _adb = adb;
                _output = output;
            }

            public bool BuildDebugApk()
            {
                return RunExclusiveTopLevelOperation("Build Companion APK", BuildDebugApkInternal);
            }

            public bool PrepareLocalGradleCache()
            {
                return RunExclusiveTopLevelOperation("Prepare Local Gradle Cache", _toolchain.PrepareLocalGradleCache);
            }

            public bool DownloadCompanionDependencies()
            {
                return RunExclusiveTopLevelOperation("Download Companion Dependencies", _dependency.DownloadCompanionDependencies);
            }

            public bool AcceptAndroidSdkLicenses()
            {
                return RunExclusiveTopLevelOperation("Accept Android SDK Licenses", _toolchain.AcceptAndroidSdkLicenses);
            }

            public bool RestartAdbServer()
            {
                return RunExclusiveTopLevelOperation("Restart ADB Server", _adb.RestartAdbServer);
            }

            public bool InstallDebugApk()
            {
                return RunExclusiveTopLevelOperation("Install Companion APK", _adb.InstallDebugApk);
            }

            public bool RunApp()
            {
                return RunExclusiveTopLevelOperation("Run Companion App", _adb.RunApp);
            }

            public bool CanBuildDebugApk(out string reason)
            {
                var projectPath = _toolchain.GetAndroidProjectPath();
                if (!Directory.Exists(projectPath))
                {
                    reason = $"Android project missing: {projectPath}";
                    return false;
                }

                if (_operation.IsDependencyDownloadInProgress())
                {
                    reason = "Dependency download is in progress.";
                    return false;
                }

                if (!_dependency.IsWebRtcAarReady(out reason))
                {
                    reason = $"Missing WebRTC AAR: {reason}";
                    return false;
                }

                if (!_dependency.IsWebRtcAarChecksumValid(out reason))
                {
                    reason = $"Invalid WebRTC checksum: {reason}";
                    return false;
                }

                if (!_dependency.AreLocalRuntimeDependenciesReady(out reason))
                {
                    reason = $"Runtime deps missing: {reason}";
                    return false;
                }

                if (!_toolchain.IsBuildToolchainValid(out reason))
                {
                    return false;
                }

                if (!_toolchain.IsAndroidSdkPackagesReady(out reason))
                {
                    reason = $"SDK packages missing: {reason}";
                    return false;
                }

                if (!_toolchain.IsAndroidSdkLicenseReady(out reason))
                {
                    reason = $"SDK license not ready: {reason}";
                    return false;
                }

                reason = "Ready";
                return true;
            }

            public bool CanInstallDebugApk(out string reason)
            {
                if (!CanBuildDebugApk(out var buildReason))
                {
                    reason = $"Build prerequisites missing: {buildReason}";
                    return false;
                }

                if (!_output.TryResolveInstallApkPath(out _, out reason))
                {
                    return false;
                }

                if (!_adb.IsAdbAvailable(out reason))
                {
                    return false;
                }

                if (!_adb.IsAdbInstallTargetReady(out reason))
                {
                    return false;
                }

                reason = "Ready";
                return true;
            }

            public bool CanRunApp(out string reason)
            {
                return AndroidCompanionBuildTools.CanRunApp(out reason);
            }
        }
    }
}
