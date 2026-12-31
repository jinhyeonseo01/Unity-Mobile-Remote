using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Net;
using System.Net.Sockets;
using Clerin.UnityRemoteControl;
using Clerin.UnityRemoteControl.Editor;
using NUnit.Framework;
using UnityEditor;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class AndroidCompanionBuildToolsTests
    {
        private const string SelectedDeviceIdPrefKey = "Clerin.UnityRemoteControl.SelectedDeviceId";
        private const string PreferredRouteMapPrefKey = "Clerin.UnityRemoteControl.PreferredRouteMap";
        private const string ResumeStandbyAfterReloadPrefKey = "Clerin.UnityRemoteControl.ResumeStandbyAfterReload";
        private const string PendingPlayStartDevicePrefKey = "Clerin.UnityRemoteControl.PendingPlayStartDeviceId";

        private readonly List<string> _tempRoots = new List<string>();

        [TearDown]
        public void TearDown()
        {
            for (var i = 0; i < _tempRoots.Count; i++)
            {
                try
                {
                    if (Directory.Exists(_tempRoots[i]))
                    {
                        Directory.Delete(_tempRoots[i], true);
                    }
                }
                catch
                {
                    // Ignore cleanup failures for temp test roots.
                }
            }

            _tempRoots.Clear();
            InvokePrivateStaticMethod(
                typeof(AndroidCompanionBuildTools),
                "HandleEditorInterruptionCleanup",
                "test_teardown",
                "android_build_tool_state",
                "tear_down");
            RemoteHostEditorBootstrap.StopStandby();
            AndroidCompanionBuildTools.ResetServicesForTests();
            ClearBootstrapEditorPrefsState();
        }

        [Test]
        public void VerifyAndroidSdkPackagesForCompanion_AutoSelectsNewestInstalledCompileSdk()
        {
            var sdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35, 36 }, includeSdkManager: true);

            var ready = AndroidCompanionBuildTools.VerifyAndroidSdkPackagesForCompanion(sdkRoot, 35, out var status);

            Assert.That(ready, Is.True, status);
            Assert.That(status, Does.Contain("compileSdk 36"));
            Assert.That(status, Does.Contain("minimum 35"));
            Assert.That(status, Does.Contain("36.0.0"));
        }

        [Test]
        public void TryResolveCompanionCompileSdkVersion_RespectsTargetSdkOverrideFloor()
        {
            var sdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35, 36 }, includeSdkManager: true);

            var ready = AndroidCompanionBuildTools.TryResolveCompanionCompileSdkVersionForTests(
                sdkRoot,
                minimumCompileSdk: 35,
                targetSdkOverride: 36,
                out var compileSdkVersion,
                out var status);

            Assert.That(ready, Is.True, status);
            Assert.That(compileSdkVersion, Is.EqualTo(36));
            Assert.That(status, Does.Contain("minimum 36"));
        }

        [Test]
        public void ResolveSdkManagerExecutable_PicksVersionedCmdlineToolsFolder()
        {
            var sdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);

            var sdkManager = AndroidCompanionBuildTools.ResolveSdkManagerExecutableForTests(sdkRoot);

            Assert.That(sdkManager, Is.Not.Null);
            Assert.That(sdkManager, Does.Contain(Path.Combine("cmdline-tools", "16.0", "bin")));
        }

        [Test]
        public void ResolveSdkManagerExecutable_PrefersCmdlineToolsOverLegacyToolsFolder()
        {
            var sdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);
            var legacySdkManager = Path.Combine(sdkRoot, "tools", "bin", "sdkmanager.bat");
            Directory.CreateDirectory(Path.GetDirectoryName(legacySdkManager) ?? sdkRoot);
            File.WriteAllText(legacySdkManager, "@echo off");

            var sdkManager = AndroidCompanionBuildTools.ResolveSdkManagerExecutableForTests(sdkRoot);

            Assert.That(sdkManager, Is.Not.Null);
            Assert.That(sdkManager, Does.Contain(Path.Combine("cmdline-tools", "16.0", "bin")));
            Assert.That(sdkManager, Does.Not.Contain(Path.Combine("tools", "bin")));
        }

        [Test]
        public void ResolvePreferredToolchain_PrefersEditorEmbeddedWhenBothCandidatesAreValid()
        {
            var gradleExecutable = CreateExecutableFile("gradle.bat");
            var embeddedSdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);
            var embeddedJdkRoot = CreateDirectory("embedded-jdk");
            var embeddedNdkRoot = CreateDirectory("embedded-ndk");
            var externalSdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "35.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);
            var externalJdkRoot = CreateDirectory("external-jdk");
            var externalNdkRoot = CreateDirectory("external-ndk");

            var sourceLabel = AndroidCompanionBuildTools.ResolvePreferredToolchainSourceLabelForTests(
                embeddedSdkRoot,
                embeddedJdkRoot,
                embeddedNdkRoot,
                externalSdkRoot,
                externalJdkRoot,
                externalNdkRoot,
                gradleExecutable);

            Assert.That(sourceLabel, Is.EqualTo("Editor Embedded"));
        }

        [Test]
        public void ResolvePreferredToolchain_FallsBackToExternalWhenEmbeddedIsIncomplete()
        {
            var gradleExecutable = CreateExecutableFile("gradle.bat");
            var embeddedSdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);
            var externalSdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "35.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);
            var externalJdkRoot = CreateDirectory("external-jdk");
            var externalNdkRoot = CreateDirectory("external-ndk");

            var sourceLabel = AndroidCompanionBuildTools.ResolvePreferredToolchainSourceLabelForTests(
                embeddedSdkRoot: embeddedSdkRoot,
                embeddedJdkRoot: null,
                embeddedNdkRoot: null,
                externalSdkRoot: externalSdkRoot,
                externalJdkRoot: externalJdkRoot,
                externalNdkRoot: externalNdkRoot,
                gradleExecutable: gradleExecutable);

            Assert.That(sourceLabel, Is.EqualTo("External Tools"));
        }

        [Test]
        public void VerifyAndroidSdkPackagesForCompanion_FailsWhenRequiredPlatformIsMissing()
        {
            var sdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 34 }, includeSdkManager: true);

            var ready = AndroidCompanionBuildTools.VerifyAndroidSdkPackagesForCompanion(sdkRoot, 35, out var status);

            Assert.That(ready, Is.False);
            Assert.That(status, Does.Contain("minimum compileSdk 35"));
            Assert.That(status, Does.Not.Contain("license"));
        }

        [Test]
        public void LicenseStateAndPackageState_AreEvaluatedIndependently()
        {
            var sdkRoot = CreateSdkRoot(buildToolsVersions: new[] { "36.0.0" }, platformApiLevels: new[] { 35 }, includeSdkManager: true);

            var packagesReady = AndroidCompanionBuildTools.VerifyAndroidSdkPackagesForCompanion(sdkRoot, 35, out var packageStatus);
            var licenseReady = AndroidCompanionBuildTools.VerifyAndroidSdkLicenseStateForTests(sdkRoot, out var licenseStatus);

            Assert.That(packagesReady, Is.True, packageStatus);
            Assert.That(licenseReady, Is.False);
            Assert.That(licenseStatus, Does.Contain("License file missing"));
        }

        [Test]
        public void RemoteControlEditorBuildSettings_OnValidate_NormalizesAndroidBuildFields()
        {
            var settings = UnityEngine.ScriptableObject.CreateInstance<RemoteControlEditorBuildSettings>();
            try
            {
                settings.androidOutputDirectory = "   ";
                settings.androidOutputApkName = "bad/name.apk";
                settings.androidCompanionPackageId = "   ";
                settings.androidTargetSdkOverride = -3;

                typeof(RemoteControlEditorBuildSettings)
                    .GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(settings, null);

                Assert.That(settings.androidOutputDirectory, Is.EqualTo("Build/AndroidCompanion"));
                Assert.That(settings.androidOutputApkName, Is.EqualTo("UnityRemoteCompanion-debug.apk"));
                Assert.That(settings.androidCompanionPackageId, Is.EqualTo("com.clerin.unity.remote.companion"));
                Assert.That(settings.androidTargetSdkOverride, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void GetConfiguredOutputApkPath_UsesEditorBuildSettings()
        {
            var originalBuildSettings = GetPrivateStaticField<RemoteControlEditorBuildSettings>(
                typeof(RemoteHostEditorBootstrap),
                "_buildSettings");
            var overrideSettings = UnityEngine.ScriptableObject.CreateInstance<RemoteControlEditorBuildSettings>();
            try
            {
                overrideSettings.androidOutputDirectory = "Build/TestCompanionOutput";
                overrideSettings.androidOutputApkName = "CustomCompanion.apk";
                typeof(RemoteControlEditorBuildSettings)
                    .GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(overrideSettings, null);
                SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_buildSettings", overrideSettings);

                var outputApkPath = AndroidCompanionBuildTools.GetConfiguredOutputApkPath();

                Assert.That(outputApkPath.Replace('\\', '/'), Does.EndWith("Build/TestCompanionOutput/CustomCompanion.apk"));
            }
            finally
            {
                SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_buildSettings", originalBuildSettings);
                UnityEngine.Object.DestroyImmediate(overrideSettings);
            }
        }

        [Test]
        public void CompatibilityAdapters_ExposeSamePathsAndArtifactSummaries()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();

            Assert.That(
                AndroidCompanionBuildTools.EnvironmentService.GetAndroidProjectPath(),
                Is.EqualTo(AndroidCompanionBuildTools.GetAndroidProjectPath()));
            Assert.That(
                AndroidCompanionBuildTools.ArtifactsService.GetConfiguredOutputApkPath(),
                Is.EqualTo(AndroidCompanionBuildTools.GetConfiguredOutputApkPath()));
            Assert.That(
                AndroidCompanionBuildTools.ArtifactsService.GetLocalRuntimeDependenciesStatusSummary(),
                Is.EqualTo(AndroidCompanionBuildTools.GetLocalRuntimeDependenciesStatusSummary()));
        }

        [Test]
        public void DiagnosticsService_AutomaticallyIncludesAdbProbe_WhenBuildToolsAreIdle()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();
            AndroidCompanionBuildTools.DiagnosticsService.Invalidate();

            var diagnostics = AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(
                forceRefresh: true,
                includeAdbProbe: false);

            Assert.That(diagnostics.IncludesAdbProbe, Is.True);
            Assert.That(diagnostics.AdbInstallTargetStatus, Does.Not.Contain("Deferred"));
        }

        [Test]
        public void RefreshDiagnosticsAfterOperation_ClearsCachedAdbProbe_WhenRequested()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_cachedAdbProbeReady", true);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_cachedAdbProbeSummary", "Ready");
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_cachedAdbProbeAtUtc", DateTime.UtcNow);

            InvokePrivateStaticMethod(
                typeof(AndroidCompanionBuildTools),
                "RefreshDiagnosticsAfterOperation",
                "run_app",
                "companion_app",
                "completed",
                true,
                true,
                false);

            Assert.That(GetPrivateStaticValue<bool>(typeof(AndroidCompanionBuildTools), "_cachedAdbProbeReady"), Is.False);
            Assert.That(GetPrivateStaticField<string>(typeof(AndroidCompanionBuildTools), "_cachedAdbProbeSummary"), Is.Null);
            Assert.That(GetPrivateStaticValue<DateTime>(typeof(AndroidCompanionBuildTools), "_cachedAdbProbeAtUtc"), Is.EqualTo(DateTime.MinValue));
        }

        [Test]
        public void AndroidBuildToolLifecycleCleanup_ResetsOperationAndDependencyState()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_activeOperationName", "Build Debug APK");
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_activeOperationStartedAtUtc", DateTime.UtcNow);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_dependencyDownloadInProgress", true);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_dependencyDownloadProgress01", 0.75f);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_dependencyDownloadStatus", "Downloading...");

            InvokePrivateStaticMethod(typeof(AndroidCompanionBuildTools), "OnBeforeAssemblyReload");

            Assert.That(AndroidCompanionBuildTools.GetActiveOperationStatusSummary(), Is.EqualTo("Idle"));
            Assert.That(GetPrivateStaticValue<bool>(typeof(AndroidCompanionBuildTools), "_dependencyDownloadInProgress"), Is.False);
            Assert.That(GetPrivateStaticValue<float>(typeof(AndroidCompanionBuildTools), "_dependencyDownloadProgress01"), Is.Zero);
            Assert.That(
                GetPrivateStaticField<string>(typeof(AndroidCompanionBuildTools), "_dependencyDownloadStatus"),
                Is.EqualTo("Interrupted (domain_reload)"));
        }

        [Test]
        public void BootstrapLifecycleCleanup_DoesNotOwnAndroidBuildToolState()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();
            ClearBootstrapEditorPrefsState();
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_activeOperationName", "Build Debug APK");
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_activeOperationStartedAtUtc", DateTime.UtcNow);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_dependencyDownloadInProgress", true);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_dependencyDownloadProgress01", 0.5f);
            SetPrivateStaticField(typeof(AndroidCompanionBuildTools), "_dependencyDownloadStatus", "Downloading...");

            InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "OnBeforeAssemblyReload");

            Assert.That(GetPrivateStaticField<string>(typeof(AndroidCompanionBuildTools), "_activeOperationName"), Is.EqualTo("Build Debug APK"));
            Assert.That(GetPrivateStaticValue<bool>(typeof(AndroidCompanionBuildTools), "_dependencyDownloadInProgress"), Is.True);
            Assert.That(GetPrivateStaticValue<float>(typeof(AndroidCompanionBuildTools), "_dependencyDownloadProgress01"), Is.EqualTo(0.5f));
            Assert.That(GetPrivateStaticField<string>(typeof(AndroidCompanionBuildTools), "_dependencyDownloadStatus"), Is.EqualTo("Downloading..."));
        }

        [Test]
        public void RemoteControlWindowController_CapturesBootstrapLogsWithoutConsoleDependency()
        {
            var controller = new RemoteControlWindowController();
            var host = new RemoteHostService();
            try
            {
                controller.Attach(host);

                RemoteHostEditorBootstrap.RecordBootstrapLogForTests("[RemoteControl] adb_reverse_prime_ready: stage=standby_recovery,target=usb_loopback,reason=Ready,fallback=1");
                controller.FlushPendingLogs(shouldTrackProfiler: false);

                Assert.That(controller.Logs, Has.Some.Contains("adb_reverse_prime_ready"));
            }
            finally
            {
                controller.Detach();
            }
        }

        [Test]
        public void BuildStandbyReversePortMappings_MapsConfiguredAndActiveFallbackPortsToActiveStandbyPort()
        {
            var result = InvokePrivateStaticMethod(
                typeof(AndroidCompanionBuildTools),
                "BuildStandbyReversePortMappings",
                19090,
                19092) as System.Collections.IEnumerable;

            Assert.That(result, Is.Not.Null);
            var mappings = new List<(int devicePort, int hostPort)>();
            foreach (var item in result)
            {
                var itemType = item.GetType();
                mappings.Add(
                    (
                        (int)itemType.GetField("Item1")?.GetValue(item),
                        (int)itemType.GetField("Item2")?.GetValue(item)
                    ));
            }

            Assert.That(mappings, Has.Count.EqualTo(4));
            Assert.That(mappings, Is.EqualTo(new[]
            {
                (19090, 19092),
                (19091, 19092),
                (19092, 19092),
                (19093, 19092),
            }));
        }

        [Test]
        public void ResolveAndroidGradlePluginCompatibilityAdvisory_ReportsNonBlockingCompileSdkWarning()
        {
            var root = CreateDirectory("agp");
            var rootBuildGradlePath = Path.Combine(root, "build.gradle.kts");
            File.WriteAllText(rootBuildGradlePath, "plugins {\n    id(\"com.android.application\") version \"8.7.2\" apply false\n}\n");

            var advisory = AndroidCompanionBuildTools.ResolveAndroidGradlePluginCompatibilityAdvisoryForTests(
                rootBuildGradlePath,
                compileSdkVersion: 36);

            Assert.That(advisory, Does.Contain("AGP 8.7.2"));
            Assert.That(advisory, Does.Contain("compileSdk 35"));
            Assert.That(advisory, Does.Contain("compileSdk 36"));
        }

        [Test]
        public void WorkflowService_ReadinessMatchesStaticFacade()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();

            var staticCanBuild = AndroidCompanionBuildTools.CanBuildDebugApk(out var staticBuildReason);
            var workflowCanBuild = AndroidCompanionBuildTools.WorkflowService.CanBuildDebugApk(out var workflowBuildReason);
            Assert.That(workflowCanBuild, Is.EqualTo(staticCanBuild));
            Assert.That(workflowBuildReason, Is.EqualTo(staticBuildReason));

            var staticCanInstall = AndroidCompanionBuildTools.CanInstallDebugApk(out var staticInstallReason);
            var workflowCanInstall = AndroidCompanionBuildTools.WorkflowService.CanInstallDebugApk(out var workflowInstallReason);
            Assert.That(workflowCanInstall, Is.EqualTo(staticCanInstall));
            Assert.That(workflowInstallReason, Is.EqualTo(staticInstallReason));

            var staticCanRun = AndroidCompanionBuildTools.CanRunApp(out var staticRunReason);
            var workflowCanRun = AndroidCompanionBuildTools.WorkflowService.CanRunApp(out var workflowRunReason);
            Assert.That(workflowCanRun, Is.EqualTo(staticCanRun));
            Assert.That(workflowRunReason, Is.EqualTo(staticRunReason));
        }

        [Test]
        public void PreferredRouteClientId_ReloadsFromEditorPrefsAfterBootstrapCacheReset()
        {
            ClearBootstrapEditorPrefsState();

            RemoteHostEditorBootstrap.SetPreferredRouteClientId("device-1", "client-usb");

            GetPrivateStaticField<Dictionary<string, string>>(typeof(RemoteHostEditorBootstrap), "PreferredRouteClientByDevice")?.Clear();
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_preferredRouteMapLoaded", false);

            var reloaded = RemoteHostEditorBootstrap.GetPreferredRouteClientId("device-1");

            Assert.That(reloaded, Is.EqualTo("client-usb"));
        }

        [Test]
        public void PreparedPlayStartDeviceIntent_IsConsumedOnce()
        {
            ClearBootstrapEditorPrefsState();

            InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "QueuePreparedPlayStartDevice", "device-prepared");

            var first = InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "ConsumePreparedPlayStartDevice") as string;
            var second = InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "ConsumePreparedPlayStartDevice") as string;

            Assert.That(first, Is.EqualTo("device-prepared"));
            Assert.That(second, Is.EqualTo(string.Empty));
        }

        [Test]
        public void ResumeStandbyIntent_IsConsumedOnce()
        {
            ClearBootstrapEditorPrefsState();
            EditorPrefs.SetBool(ResumeStandbyAfterReloadPrefKey, true);

            var first = InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "ConsumeStandbyResumeIntent");
            var second = InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "ConsumeStandbyResumeIntent");

            Assert.That(first, Is.EqualTo(true));
            Assert.That(second, Is.EqualTo(false));
        }

        [Test]
        public void SelectedDeviceId_OnlyClearsResolutionSignatureWhenValueChanges()
        {
            ClearBootstrapEditorPrefsState();

            RemoteHostEditorBootstrap.SelectedDeviceId = "device-a";
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_lastAppliedResolutionSignature", "device-a:1080x2400");

            RemoteHostEditorBootstrap.SelectedDeviceId = "device-a";
            var unchangedSignature = GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_lastAppliedResolutionSignature");

            RemoteHostEditorBootstrap.SelectedDeviceId = "device-b";
            var clearedSignature = GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_lastAppliedResolutionSignature");

            Assert.That(unchangedSignature, Is.EqualTo("device-a:1080x2400"));
            Assert.That(clearedSignature, Is.Null);
        }

        [Test]
        public void GetSelectedRouteReadiness_UsesHostAuthenticatedRouteSnapshot()
        {
            ClearBootstrapEditorPrefsState();
            var host = RemoteHostEditorBootstrap.Host;
            var signalingServer = new SignalingServer();
            TcpClient hostSocket = null;
            TcpClient remoteSocket = null;

            try
            {
                CreateConnectedTcpPair(out hostSocket, out remoteSocket);
                SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_lastAppliedResolutionSignature", null);
                SetPrivateField(host, "_signalingServer", signalingServer);
                RemoteHostEditorBootstrap.SetPreferredRouteClientId("device-a", "route-a");

                var clients = GetPrivateField<ConcurrentDictionary<string, SignalingServer.ClientConnection>>(signalingServer, "_clients");
                clients["route-a"] = new SignalingServer.ClientConnection
                {
                    clientId = "route-a",
                    deviceId = "device-a",
                    screenWidth = 1080,
                    screenHeight = 2280,
                    lastSeenUtc = DateTime.UtcNow,
                    isAuthenticated = true,
                    tcpClient = hostSocket,
                    remoteAddress = "127.0.0.1:19090",
                };
                SetClientConnectionState(clients["route-a"], "Authenticated");

                var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(host, "_devices");
                devices.Clear();
                devices["route-a"] = new RemoteDeviceInfo
                {
                    clientId = "route-a",
                    deviceId = "device-a",
                    screenWidth = 1080,
                    screenHeight = 2280,
                    connected = true,
                    lastSeenUtc = DateTime.UtcNow,
                };

                var readiness = InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "GetSelectedRouteReadiness", "device-a");
                Assert.That(readiness, Is.Not.Null);

                var readinessType = readiness.GetType();
                Assert.That(readinessType.GetProperty("CanStartSession")?.GetValue(readiness), Is.EqualTo(true));
                Assert.That(readinessType.GetProperty("CanApplyGameViewResolution")?.GetValue(readiness), Is.EqualTo(true));
                Assert.That(readinessType.GetProperty("NormalizedDeviceId")?.GetValue(readiness), Is.EqualTo("device-a"));
                var route = readinessType.GetProperty("Route")?.GetValue(readiness) as RemoteDeviceInfo;
                Assert.That(route, Is.Not.Null);
                Assert.That(route.clientId, Is.EqualTo("route-a"));
            }
            finally
            {
                GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(host, "_devices")?.Clear();
                SetPrivateField(host, "_signalingServer", null);
                remoteSocket?.Dispose();
                hostSocket?.Dispose();
            }
        }

        [Test]
        public void GetSelectedRouteReadinessSnapshot_UsesHostRouteReadinessAndAnyAuthenticatedRouteCount()
        {
            ClearBootstrapEditorPrefsState();
            var host = RemoteHostEditorBootstrap.Host;
            var signalingServer = new SignalingServer();
            TcpClient hostSocket = null;
            TcpClient remoteSocket = null;

            try
            {
                CreateConnectedTcpPair(out hostSocket, out remoteSocket);
                SetPrivateField(host, "_signalingServer", signalingServer);
                RemoteHostEditorBootstrap.SetPreferredRouteClientId("device-a", "route-a");

                var clients = GetPrivateField<ConcurrentDictionary<string, SignalingServer.ClientConnection>>(signalingServer, "_clients");
                clients["route-a"] = new SignalingServer.ClientConnection
                {
                    clientId = "route-a",
                    deviceId = "device-a",
                    screenWidth = 1080,
                    screenHeight = 2280,
                    lastSeenUtc = DateTime.UtcNow,
                    isAuthenticated = true,
                    tcpClient = hostSocket,
                    remoteAddress = "127.0.0.1:19090",
                };
                SetClientConnectionState(clients["route-a"], "Authenticated");

                var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(host, "_devices");
                devices.Clear();
                devices["route-a"] = new RemoteDeviceInfo
                {
                    clientId = "route-a",
                    deviceId = "device-a",
                    screenWidth = 1080,
                    screenHeight = 2280,
                    connected = true,
                    lastSeenUtc = DateTime.UtcNow,
                };
                devices["route-b"] = new RemoteDeviceInfo
                {
                    clientId = "route-b",
                    deviceId = "device-b",
                    screenWidth = 1440,
                    screenHeight = 3120,
                    connected = true,
                    lastSeenUtc = DateTime.UtcNow,
                };

                var snapshot = InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "GetSelectedRouteReadinessSnapshot", "device-a");
                Assert.That(snapshot, Is.Not.Null);

                var snapshotType = snapshot.GetType();
                Assert.That(snapshotType.GetProperty("HasAnyAuthenticatedRoute")?.GetValue(snapshot), Is.EqualTo(true));
                Assert.That(snapshotType.GetProperty("AuthenticatedRouteCount")?.GetValue(snapshot), Is.EqualTo(2));
                Assert.That(snapshotType.GetProperty("CanStartSession")?.GetValue(snapshot), Is.EqualTo(true));

                var selectedReadiness = snapshotType.GetProperty("SelectedRouteReadiness")?.GetValue(snapshot);
                Assert.That(selectedReadiness, Is.Not.Null);
                var readinessType = selectedReadiness.GetType();
                Assert.That(readinessType.GetProperty("NormalizedDeviceId")?.GetValue(selectedReadiness), Is.EqualTo("device-a"));
            }
            finally
            {
                GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(host, "_devices")?.Clear();
                SetPrivateField(host, "_signalingServer", null);
                remoteSocket?.Dispose();
                hostSocket?.Dispose();
            }
        }

        [Test]
        public void EnsureStandby_QueuesPendingStandbyStart_WithoutStartingImmediately()
        {
            ClearBootstrapEditorPrefsState();
            RemoteHostEditorBootstrap.StopStandby();
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextStandbyRetryAt", 0d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart", false);

            RemoteHostEditorBootstrap.EnsureStandby();

            Assert.That(GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart"), Is.True);
            Assert.That(RemoteHostEditorBootstrap.Host.State, Is.EqualTo(HostRuntimeState.Stopped));
        }

        [Test]
        public void CanScheduleRuntimeStandbyReverseMaintenance_OnlyAllowsIdleStandbyWithoutConnectedRoute()
        {
            var ready = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "CanScheduleRuntimeStandbyReverseMaintenance",
                HostRuntimeState.Standby,
                false,
                false,
                false);
            var blockedByState = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "CanScheduleRuntimeStandbyReverseMaintenance",
                HostRuntimeState.Stopped,
                false,
                false,
                false);
            var blockedByRoute = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "CanScheduleRuntimeStandbyReverseMaintenance",
                HostRuntimeState.Standby,
                true,
                false,
                false);
            var blockedByBuildOperation = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "CanScheduleRuntimeStandbyReverseMaintenance",
                HostRuntimeState.Standby,
                false,
                true,
                false);
            var blockedByActiveWork = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "CanScheduleRuntimeStandbyReverseMaintenance",
                HostRuntimeState.Standby,
                false,
                false,
                false);

            Assert.That(ready, Is.EqualTo(true));
            Assert.That(blockedByState, Is.EqualTo(false));
            Assert.That(blockedByRoute, Is.EqualTo(false));
            Assert.That(blockedByBuildOperation, Is.EqualTo(false));
            Assert.That(blockedByActiveWork, Is.EqualTo(false));
        }

        [Test]
        public void CancelStandbyRuntimeMaintenance_ClearsPendingBootstrapAndReverseState()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartQueuedAt", 12d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartReversePrime", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextUsbReverseRecoveryAt", 13d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt", 14d);
            var initialGeneration = GetPrivateStaticValue<int>(typeof(RemoteHostEditorBootstrap), "_standbyReverseGeneration");

            InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "CancelStandbyRuntimeMaintenance");

            Assert.That(GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart"), Is.False);
            Assert.That(GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartQueuedAt"), Is.Zero);
            Assert.That(GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartReversePrime"), Is.False);
            Assert.That(GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextUsbReverseRecoveryAt"), Is.Zero);
            Assert.That(GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt"), Is.Zero);
            Assert.That(GetPrivateStaticValue<int>(typeof(RemoteHostEditorBootstrap), "_standbyReverseGeneration"), Is.EqualTo(initialGeneration + 1));
        }

        [Test]
        public void ShouldDeferGameViewResolutionSync_ReturnsTrueWhileStandbyMaintenanceIsPending()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt", 0d);

            var deferred = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldDeferGameViewResolutionSync",
                5d);

            Assert.That(deferred, Is.EqualTo(true));
            Assert.That(
                GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt"),
                Is.GreaterThan(5d));
        }

        [Test]
        public void IsDormantNoDeviceStandbyReverseReason_DetectsAdbNoDeviceFailures()
        {
            var dormant = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "IsDormantNoDeviceStandbyReverseReason",
                "adb.exe: no devices/emulators found");
            var nonDormant = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "IsDormantNoDeviceStandbyReverseReason",
                "adb.exe: device offline");

            Assert.That(dormant, Is.EqualTo(true));
            Assert.That(nonDormant, Is.EqualTo(false));
        }

        [Test]
        public void LogStandbyReverseFailure_ThrottlesRepeatedNoDeviceWarnings()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_standbyReverseDormantNoDevice", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextNoDeviceStandbyReverseLogAt", 0d);

            InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "LogStandbyReverseFailure",
                "standby_recovery",
                "adb.exe: no devices/emulators found",
                5d);
            var firstNextLogAt = GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextNoDeviceStandbyReverseLogAt");

            InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "LogStandbyReverseFailure",
                "standby_recovery",
                "adb.exe: no devices/emulators found",
                6d);

            Assert.That(GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_standbyReverseDormantNoDevice"), Is.True);
            Assert.That(firstNextLogAt, Is.GreaterThan(5d));
            Assert.That(
                GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextNoDeviceStandbyReverseLogAt"),
                Is.EqualTo(firstNextLogAt));
        }

        [Test]
        public void ShouldSuppressDeferredResolutionSyncLogForStandbyMaintenanceOnly_ReturnsTrue()
        {
            var workItemType = typeof(RemoteHostEditorBootstrap).GetNestedType("StandbyReverseWorkItem", BindingFlags.NonPublic);
            var workItem = Activator.CreateInstance(workItemType, nonPublic: true);

            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartReversePrime", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_activeStandbyReverseWorkItem", workItem);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart", false);

            var suppressed = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldSuppressDeferredResolutionSyncLogForStandbyMaintenanceOnly");

            Assert.That(suppressed, Is.EqualTo(true));
        }

        [Test]
        public void ShouldLogStandbyRecoveryStart_ThrottlesRepeatedRetryLogs()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_standbyReverseDormantNoDevice", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextStandbyRecoveryStartLogAt", 0d);

            var first = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldLogStandbyRecoveryStart",
                5d);
            var nextLogAt = GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextStandbyRecoveryStartLogAt");
            var second = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldLogStandbyRecoveryStart",
                6d);

            Assert.That(first, Is.EqualTo(true));
            Assert.That(nextLogAt, Is.GreaterThan(5d));
            Assert.That(second, Is.EqualTo(false));
        }

        [Test]
        public void ShouldLogStandbyReverseReady_ThrottlesRepeatedStandbyRecoveryReadyLogs()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextStandbyRecoveryReadyLogAt", 0d);

            var first = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldLogStandbyReverseReady",
                "standby_recovery",
                10d);
            var nextLogAt = GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextStandbyRecoveryReadyLogAt");
            var second = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldLogStandbyReverseReady",
                "standby_recovery",
                11d);
            var standbyStart = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldLogStandbyReverseReady",
                "standby_start",
                11d);

            Assert.That(first, Is.EqualTo(true));
            Assert.That(nextLogAt, Is.GreaterThan(10d));
            Assert.That(second, Is.EqualTo(false));
            Assert.That(standbyStart, Is.EqualTo(true));
        }

        [Test]
        public void QueueDeferredSessionBootstrapStart_StoresDeviceReasonAndCurrentUpdateSequence()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_editorUpdateSequence", 7);

            InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "QueueDeferredSessionBootstrapStart",
                "device-a",
                "auto_start_retry");

            Assert.That(
                GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart"),
                Is.True);
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartDeviceId"),
                Is.EqualTo("device-a"));
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartReason"),
                Is.EqualTo("auto_start_retry"));
            Assert.That(
                GetPrivateStaticValue<int>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartQueuedUpdateSequence"),
                Is.EqualTo(7));
        }

        [Test]
        public void QueueStagedGameViewResolutionApply_StoresDeviceReasonAndCurrentUpdateSequence()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_editorUpdateSequence", 11);

            InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "QueueStagedGameViewResolutionApply",
                "device-resolution",
                "auto_start_retry");

            Assert.That(
                GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply"),
                Is.True);
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyDeviceId"),
                Is.EqualTo("device-resolution"));
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyReason"),
                Is.EqualTo("auto_start_retry"));
            Assert.That(
                GetPrivateStaticValue<int>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyQueuedUpdateSequence"),
                Is.EqualTo(11));
        }

        [Test]
        public void ClearAutoStartSession_ClearsDeferredSessionBootstrapStartState()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartDeviceId", "device-a");
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartReason", "play_mode_bootstrap");
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartQueuedUpdateSequence", 12);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyDeviceId", "device-a");
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyReason", "auto_start_retry");
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyQueuedUpdateSequence", 13);

            InvokePrivateStaticMethod(typeof(RemoteHostEditorBootstrap), "ClearAutoStartSession");

            Assert.That(
                GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart"),
                Is.False);
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartDeviceId"),
                Is.Null);
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartReason"),
                Is.Null);
            Assert.That(
                GetPrivateStaticValue<int>(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartQueuedUpdateSequence"),
                Is.Zero);
            Assert.That(
                GetPrivateStaticValue<bool>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply"),
                Is.False);
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyDeviceId"),
                Is.Null);
            Assert.That(
                GetPrivateStaticField<string>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyReason"),
                Is.Null);
            Assert.That(
                GetPrivateStaticValue<int>(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyQueuedUpdateSequence"),
                Is.Zero);
        }

        [Test]
        public void DecidePendingAutoStartSessionAction_WaitsForSelectedRoute_WhenReadinessIsNotReady()
        {
            var action = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "DecidePendingAutoStartSessionAction",
                HostRuntimeState.Standby,
                false,
                false,
                false);

            Assert.That(action?.ToString(), Is.EqualTo("WaitForSelectedRoute"));
        }

        [Test]
        public void DecidePendingAutoStartSessionAction_EnsuresStandbyThenRetries_WhenHostIsStopped()
        {
            var action = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "DecidePendingAutoStartSessionAction",
                HostRuntimeState.Stopped,
                false,
                true,
                true);

            Assert.That(action?.ToString(), Is.EqualTo("EnsureStandbyThenRetry"));
        }

        [Test]
        public void DecidePendingAutoStartSessionAction_QueuesStagedResolutionApply_WhenSelectedRouteHasResolution()
        {
            var action = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "DecidePendingAutoStartSessionAction",
                HostRuntimeState.Standby,
                false,
                true,
                true);

            Assert.That(action?.ToString(), Is.EqualTo("QueueStagedResolutionApply"));
        }

        [Test]
        public void DecidePendingAutoStartSessionAction_QueuesDeferredSessionStart_WhenSelectedRouteIsReadyWithoutResolution()
        {
            var action = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "DecidePendingAutoStartSessionAction",
                HostRuntimeState.Standby,
                false,
                true,
                false);

            Assert.That(action?.ToString(), Is.EqualTo("QueueDeferredSessionStart"));
        }

        [Test]
        public void ShouldDeferGameViewResolutionSync_ReturnsTrueWhileDeferredSessionBootstrapStartIsPending()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt", 0d);

            var deferred = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldDeferGameViewResolutionSync",
                8d);

            Assert.That(deferred, Is.EqualTo(true));
            Assert.That(
                GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt"),
                Is.GreaterThan(8d));
        }

        [Test]
        public void ShouldDeferGameViewResolutionSync_ReturnsTrueWhileStagedResolutionApplyIsPending()
        {
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply", true);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt", 0d);

            var deferred = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldDeferGameViewResolutionSync",
                9d);

            Assert.That(deferred, Is.EqualTo(true));
            Assert.That(
                GetPrivateStaticValue<double>(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt"),
                Is.GreaterThan(9d));
        }

        [Test]
        public void ShouldQueueImmediateStandbyReversePrime_ReturnsFalseWithoutSelectionOrPlay()
        {
            ClearBootstrapEditorPrefsState();
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingAutoStartSession", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedPlayModeSessionBootstrap", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart", false);

            var shouldQueue = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldQueueImmediateStandbyReversePrime");

            Assert.That(shouldQueue, Is.EqualTo(false));
        }

        [Test]
        public void ShouldQueueImmediateStandbyReversePrime_ReturnsTrueWithSelectedDevice()
        {
            ClearBootstrapEditorPrefsState();
            RemoteHostEditorBootstrap.SelectedDeviceId = "device-selected";

            var shouldQueue = InvokePrivateStaticMethod(
                typeof(RemoteHostEditorBootstrap),
                "ShouldQueueImmediateStandbyReversePrime");

            Assert.That(shouldQueue, Is.EqualTo(true));
        }

        [Test]
        public void TryConvertToProjectRelativePath_KeepsPathsPortableInsideProject()
        {
            var absolutePath = Path.Combine(Directory.GetCurrentDirectory(), "Build", "AndroidCompanion");

            var normalized = RemoteHostEditorSettingsUtility.TryConvertToProjectRelativePath(absolutePath);

            Assert.That(normalized, Is.EqualTo("Build/AndroidCompanion"));
        }

        private string CreateSdkRoot(IEnumerable<string> buildToolsVersions, IEnumerable<int> platformApiLevels, bool includeSdkManager)
        {
            var sdkRoot = CreateDirectory("sdk");
            foreach (var version in buildToolsVersions)
            {
                Directory.CreateDirectory(Path.Combine(sdkRoot, "build-tools", version));
            }

            foreach (var apiLevel in platformApiLevels)
            {
                Directory.CreateDirectory(Path.Combine(sdkRoot, "platforms", $"android-{apiLevel}"));
            }

            Directory.CreateDirectory(Path.Combine(sdkRoot, "platform-tools"));
            File.WriteAllText(Path.Combine(sdkRoot, "platform-tools", "adb.exe"), string.Empty);
            if (includeSdkManager)
            {
                var sdkManagerPath = Path.Combine(sdkRoot, "cmdline-tools", "16.0", "bin", "sdkmanager.bat");
                Directory.CreateDirectory(Path.GetDirectoryName(sdkManagerPath) ?? sdkRoot);
                File.WriteAllText(sdkManagerPath, "@echo off");
            }

            return sdkRoot;
        }

        private string CreateExecutableFile(string fileName)
        {
            var root = CreateDirectory("exec");
            var filePath = Path.Combine(root, fileName);
            File.WriteAllText(filePath, "@echo off");
            return filePath;
        }

        private string CreateDirectory(string label)
        {
            var root = Path.Combine(Path.GetTempPath(), $"UnityRemoteControlTests_{label}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            _tempRoots.Add(root);
            return root;
        }

        private static T GetPrivateStaticField<T>(Type owner, string fieldName) where T : class
        {
            return owner
                .GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null) as T;
        }

        private static T GetPrivateStaticValue<T>(Type owner, string fieldName)
        {
            var value = owner
                .GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null);
            if (value is T typed)
            {
                return typed;
            }

            return default;
        }

        private static void SetPrivateStaticField(Type owner, string fieldName, object value)
        {
            owner
                .GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)
                ?.SetValue(null, value);
        }

        private static object InvokePrivateStaticMethod(Type owner, string methodName, params object[] args)
        {
            return owner
                .GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic)
                ?.Invoke(null, args);
        }

        private static void ClearBootstrapEditorPrefsState()
        {
            EditorPrefs.DeleteKey(SelectedDeviceIdPrefKey);
            EditorPrefs.DeleteKey(PreferredRouteMapPrefKey);
            EditorPrefs.DeleteKey(ResumeStandbyAfterReloadPrefKey);
            EditorPrefs.DeleteKey(PendingPlayStartDevicePrefKey);

            GetPrivateStaticField<Dictionary<string, string>>(typeof(RemoteHostEditorBootstrap), "PreferredRouteClientByDevice")?.Clear();
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_preferredRouteMapLoaded", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_lastAppliedResolutionSignature", null);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStart", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartQueuedAt", 0d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStandbyStartReversePrime", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextStandbyRetryAt", 0d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextUsbReverseRecoveryAt", 0d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_nextResolutionSyncDeferredLogAt", 0d);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_standbyReverseGeneration", 0);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_activeStandbyReverseWorkItem", null);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_editorUpdateSequence", 0);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApply", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyDeviceId", null);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyReason", null);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingStagedResolutionApplyQueuedUpdateSequence", 0);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStart", false);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartDeviceId", null);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartReason", null);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_pendingDeferredSessionBootstrapStartQueuedUpdateSequence", 0);
        }

        private static void CreateConnectedTcpPair(out TcpClient hostSocket, out TcpClient remoteSocket)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var endpoint = (IPEndPoint)listener.LocalEndpoint;
                remoteSocket = new TcpClient();
                var acceptTask = listener.AcceptTcpClientAsync();
                remoteSocket.Connect(IPAddress.Loopback, endpoint.Port);
                hostSocket = acceptTask.GetAwaiter().GetResult();
            }
            finally
            {
                listener.Stop();
            }
        }

        private static void SetClientConnectionState(SignalingServer.ClientConnection client, string stateName)
        {
            var stateType = typeof(SignalingServer).GetNestedType("ConnectionState", BindingFlags.NonPublic);
            var field = typeof(SignalingServer.ClientConnection).GetField("connectionState", BindingFlags.Instance | BindingFlags.NonPublic);
            field?.SetValue(client, (int)Enum.Parse(stateType, stateName));
        }

        private static T GetPrivateField<T>(object instance, string fieldName) where T : class
        {
            return instance
                .GetType()
                .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(instance) as T;
        }

        private static void SetPrivateField(object instance, string fieldName, object value)
        {
            instance
                .GetType()
                .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(instance, value);
        }
    }
}
