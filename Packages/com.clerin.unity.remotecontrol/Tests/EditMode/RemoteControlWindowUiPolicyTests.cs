using Clerin.UnityRemoteControl.Editor;
using NUnit.Framework;
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class RemoteControlWindowUiPolicyTests
    {
        [Test]
        public void LayoutPolicy_UsesHeightAndWidthThresholds()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowLayoutPolicy");
            Assert.That(
                InvokeStatic(policyType, "Evaluate", 1039f, 920f).ToString(),
                Is.EqualTo("Compact"));
            Assert.That(
                InvokeStatic(policyType, "Evaluate", 1400f, 759f).ToString(),
                Is.EqualTo("Compact"));
            Assert.That(
                InvokeStatic(policyType, "Evaluate", 1100f, 820f).ToString(),
                Is.EqualTo("Dense"));
            Assert.That(
                InvokeStatic(policyType, "Evaluate", 1400f, 950f).ToString(),
                Is.EqualTo("Comfortable"));
        }

        [Test]
        public void ValueTierPolicy_HidesLowSignalDiagnosticsByDefault()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowValueTierPolicy");
            var keyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindow+RemoteControlWindowValueKey");
            Assert.That(
                (bool)InvokeStatic(policyType, "IsVisibleByDefault", Enum.Parse(keyType, "HostState")),
                Is.True);
            Assert.That(
                (bool)InvokeStatic(policyType, "IsVisibleByDefault", Enum.Parse(keyType, "BuildOutputPath")),
                Is.True);
            Assert.That(
                (bool)InvokeStatic(policyType, "IsVisibleByDefault", Enum.Parse(keyType, "ProjectPath")),
                Is.False);
            Assert.That(
                (bool)InvokeStatic(policyType, "IsVisibleByDefault", Enum.Parse(keyType, "LocalCachePath")),
                Is.False);
            Assert.That(
                (bool)InvokeStatic(policyType, "IsVisibleByDefault", Enum.Parse(keyType, "WebRtcSha256")),
                Is.False);
            Assert.That(
                (bool)InvokeStatic(policyType, "IsVisibleByDefault", Enum.Parse(keyType, "MaxPendingPings")),
                Is.False);
        }

        [Test]
        public void LayoutPolicy_ShrinksProfilerGraphHeightInCompactMode()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowLayoutPolicy");
            var modeType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindow+RemoteControlWindowLayoutMode");
            var compact = Enum.Parse(modeType, "Compact");
            var dense = Enum.Parse(modeType, "Dense");
            var comfortable = Enum.Parse(modeType, "Comfortable");
            Assert.That(
                (float)InvokeStatic(policyType, "ResolveProfilerGraphHeight", compact),
                Is.LessThan((float)InvokeStatic(policyType, "ResolveProfilerGraphHeight", dense)));
            Assert.That(
                (float)InvokeStatic(policyType, "ResolveProfilerGraphHeight", dense),
                Is.LessThan((float)InvokeStatic(policyType, "ResolveProfilerGraphHeight", comfortable)));
        }

        [Test]
        public void WindowBuildReadinessSummary_DistinguishesInstalledAppOnlyFromCurrentBuildPath()
        {
            var windowType = typeof(RemoteControlWindow);
            var diagnostics = new AndroidBuildDiagnosticsModel(
                isValid: true,
                includesAdbProbe: true,
                capturedAt: 0d,
                operationInProgress: false,
                downloading: false,
                progress01: 0f,
                activeOperation: "Idle",
                projectPath: "project",
                apkOutputPath: "apk",
                localCachePath: "cache",
                toolchain: "toolchain",
                targetSdk: "sdk",
                localGradleCache: "cache",
                localRuntimeDeps: "deps",
                webRtcAar: "webrtc",
                webRtcSha256: "sha",
                sdkPackages: "packages",
                sdkLicense: "license",
                dependencyStatus: "idle",
                webRtcAarReady: true,
                dependenciesReady: true,
                sdkPackagesReady: true,
                sdkLicenseReady: true,
                adbInstallTargetStatus: "Ready",
                adbInstallTargetReady: true,
                canBuild: true,
                canInstall: false,
                buildReason: "Ready",
                installReason: "Install current build first",
                canRunCurrentBuild: false,
                canRunInstalledApp: true,
                runCurrentBuildReason: "Install current build first",
                runInstalledAppReason: "Ready",
                runModeSummary: "Can launch installed companion only",
                compatibilityAdvisory: string.Empty);

            var summary = (string)InvokeStatic(windowType, "ResolveBuildReadinessSummary", diagnostics);
            var warning = (string)InvokeStatic(windowType, "ResolveWarningSummary", diagnostics);

            Assert.That(summary, Does.Contain("Installed app"));
            Assert.That(warning, Does.Contain("Installed app launch only"));
        }

        [Test]
        public void ActionPolicy_PicksStartStandby_WhenHostIsStopped()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowActionPolicy");
            var viewStateType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindow+RemoteControlWindowViewState");
            var hostStateType = GetTypeByName("Clerin.UnityRemoteControl.HostRuntimeState");

            var viewState = Activator.CreateInstance(viewStateType);
            viewStateType.GetField("HostState").SetValue(viewState, Enum.Parse(hostStateType, "Stopped"));
            viewStateType.GetField("IsPlaying").SetValue(viewState, false);
            viewStateType.GetField("SelectedDeviceId").SetValue(viewState, "-");
            viewStateType.GetField("CanStartSelectedSession").SetValue(viewState, false);

            var hint = InvokeStatic(policyType, "BuildDashboardHint", viewState);
            var hintType = hint.GetType();

            Assert.That(hintType.GetField("Title").GetValue(hint).ToString(), Does.Contain("Start standby"));
            Assert.That(hintType.GetField("PrimaryAction").GetValue(hint).ToString(), Is.EqualTo("StartStandby"));
        }

        [Test]
        public void SessionStartAvailability_DisablesStartWhileHostIsAlreadyStreaming()
        {
            var windowType = typeof(RemoteControlWindow);
            var hostStateType = GetTypeByName("Clerin.UnityRemoteControl.HostRuntimeState");

            var canStartWhileStandby = (bool)InvokeStatic(
                windowType,
                "IsSessionStartAvailable",
                Enum.Parse(hostStateType, "Standby"),
                true,
                "device-1",
                true);
            var canStartWhileStreaming = (bool)InvokeStatic(
                windowType,
                "IsSessionStartAvailable",
                Enum.Parse(hostStateType, "Streaming"),
                true,
                "device-1",
                true);

            Assert.That(canStartWhileStandby, Is.True);
            Assert.That(canStartWhileStreaming, Is.False);
        }

        [Test]
        public void ActionPolicy_PicksRunAppFirst_WhenNoAuthenticatedRouteExistsYet()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowActionPolicy");
            var viewStateType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindow+RemoteControlWindowViewState");
            var hostStateType = GetTypeByName("Clerin.UnityRemoteControl.HostRuntimeState");

            var viewState = Activator.CreateInstance(viewStateType);
            viewStateType.GetField("HostState").SetValue(viewState, Enum.Parse(hostStateType, "Stopped"));
            viewStateType.GetField("IsPlaying").SetValue(viewState, false);
            viewStateType.GetField("SelectedDeviceId").SetValue(viewState, "device-1");
            viewStateType.GetField("CanStartSelectedSession").SetValue(viewState, false);
            viewStateType.GetField("HasConnectedDevice").SetValue(viewState, false);
            viewStateType.GetField("SelectedDeviceConnected").SetValue(viewState, false);
            viewStateType.GetField("BuildDiagnostics").SetValue(viewState, new AndroidBuildDiagnosticsModel(
                isValid: true,
                includesAdbProbe: true,
                capturedAt: 0d,
                operationInProgress: false,
                downloading: false,
                progress01: 0f,
                activeOperation: "Idle",
                projectPath: "project",
                apkOutputPath: "apk",
                localCachePath: "cache",
                toolchain: "toolchain",
                targetSdk: "sdk",
                localGradleCache: "cache",
                localRuntimeDeps: "deps",
                webRtcAar: "webrtc",
                webRtcSha256: "sha",
                sdkPackages: "packages",
                sdkLicense: "license",
                dependencyStatus: "Ready",
                webRtcAarReady: true,
                dependenciesReady: true,
                sdkPackagesReady: true,
                sdkLicenseReady: true,
                adbInstallTargetStatus: "Ready",
                adbInstallTargetReady: true,
                canBuild: true,
                canInstall: true,
                buildReason: "Ready",
                installReason: "Ready",
                canRunCurrentBuild: true,
                canRunInstalledApp: true,
                runCurrentBuildReason: "Ready",
                runInstalledAppReason: "Ready",
                runModeSummary: "Current build can launch",
                compatibilityAdvisory: string.Empty));

            var hint = InvokeStatic(policyType, "BuildDashboardHint", viewState);
            var hintType = hint.GetType();

            Assert.That(hintType.GetField("Title").GetValue(hint).ToString(), Does.Contain("Launch the companion app"));
            Assert.That(hintType.GetField("PrimaryAction").GetValue(hint).ToString(), Is.EqualTo("RunApp"));
        }

        [Test]
        public void ActionPolicy_PicksDependencyDownload_WhenBuildDependenciesAreMissing()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowActionPolicy");
            var diagnostics = new AndroidBuildDiagnosticsModel(
                isValid: true,
                includesAdbProbe: true,
                capturedAt: 0d,
                operationInProgress: false,
                downloading: false,
                progress01: 0f,
                activeOperation: "Idle",
                projectPath: "project",
                apkOutputPath: "apk",
                localCachePath: "cache",
                toolchain: "toolchain",
                targetSdk: "sdk",
                localGradleCache: "cache",
                localRuntimeDeps: "deps",
                webRtcAar: "webrtc",
                webRtcSha256: "sha",
                sdkPackages: "packages",
                sdkLicense: "license",
                dependencyStatus: "Missing WebRTC",
                webRtcAarReady: false,
                dependenciesReady: false,
                sdkPackagesReady: true,
                sdkLicenseReady: true,
                adbInstallTargetStatus: "Ready",
                adbInstallTargetReady: true,
                canBuild: false,
                canInstall: false,
                buildReason: "Dependencies missing",
                installReason: "Build first",
                canRunCurrentBuild: false,
                canRunInstalledApp: false,
                runCurrentBuildReason: "Build first",
                runInstalledAppReason: "Install first",
                runModeSummary: "Build required",
                compatibilityAdvisory: string.Empty);

            var hint = InvokeStatic(policyType, "BuildBuildHint", diagnostics);
            var hintType = hint.GetType();

            Assert.That(hintType.GetField("PrimaryAction").GetValue(hint).ToString(), Is.EqualTo("DownloadDependencies"));
        }

        [Test]
        public void ActionPolicy_ShowsInstallAndRunTogether_WhenApkAlreadyExists()
        {
            var policyType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowActionPolicy");
            var diagnostics = new AndroidBuildDiagnosticsModel(
                isValid: true,
                includesAdbProbe: true,
                capturedAt: 0d,
                operationInProgress: false,
                downloading: false,
                progress01: 0f,
                activeOperation: "Idle",
                projectPath: "project",
                apkOutputPath: "apk",
                localCachePath: "cache",
                toolchain: "toolchain",
                targetSdk: "sdk",
                localGradleCache: "cache",
                localRuntimeDeps: "deps",
                webRtcAar: "webrtc",
                webRtcSha256: "sha",
                sdkPackages: "packages",
                sdkLicense: "license",
                dependencyStatus: "Ready",
                webRtcAarReady: true,
                dependenciesReady: true,
                sdkPackagesReady: true,
                sdkLicenseReady: true,
                adbInstallTargetStatus: "Ready",
                adbInstallTargetReady: true,
                canBuild: true,
                canInstall: true,
                buildReason: "Ready",
                installReason: "Ready",
                canRunCurrentBuild: false,
                canRunInstalledApp: true,
                runCurrentBuildReason: "Install current build first",
                runInstalledAppReason: "Ready",
                runModeSummary: "Installed app launch available",
                compatibilityAdvisory: string.Empty);

            var hint = InvokeStatic(policyType, "BuildBuildHint", diagnostics);
            var hintType = hint.GetType();

            Assert.That(hintType.GetField("PrimaryAction").GetValue(hint).ToString(), Is.EqualTo("InstallApk"));
            Assert.That(hintType.GetField("SecondaryAction").GetValue(hint).ToString(), Is.EqualTo("RunApp"));
        }

        [Test]
        public void Chrome_ActionButtonUsesNeutralSurfaceAndToneBorder()
        {
            var chromeType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowChrome");
            var toneType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindow+UiStatusTone");
            var runningTone = Enum.Parse(toneType, "Running");
            var mutedBackground = (Color)chromeType.GetField("PanelBackgroundMuted", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);
            var expectedBorder = InvokeStatic(chromeType, "ResolveToneBorderColor", runningTone);

            var createActionButton = chromeType.GetMethod(
                "CreateActionButton",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(createActionButton, Is.Not.Null);

            var button = (Button)createActionButton.Invoke(
                null,
                new object[] { "Run App", runningTone, new Action(() => { }), false });

            Assert.That(button.style.backgroundColor.value, Is.EqualTo(mutedBackground));
            Assert.That(button.style.borderBottomColor.value, Is.EqualTo((Color)expectedBorder));
        }

        [Test]
        public void Chrome_ActionButtonHoverAndPressedStatesUseDistinctSurfaces()
        {
            var chromeType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowChrome");
            var stateType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowChrome+InteractiveButtonState");

            var normal = (Color)InvokeStatic(chromeType, "ResolveActionButtonBackground", false, Enum.Parse(stateType, "Normal"), true);
            var hovered = (Color)InvokeStatic(chromeType, "ResolveActionButtonBackground", false, Enum.Parse(stateType, "Hovered"), true);
            var pressed = (Color)InvokeStatic(chromeType, "ResolveActionButtonBackground", false, Enum.Parse(stateType, "Pressed"), true);

            Assert.That(hovered, Is.Not.EqualTo(normal));
            Assert.That(pressed, Is.Not.EqualTo(normal));
            Assert.That(hovered.grayscale, Is.GreaterThan(normal.grayscale));
            Assert.That(pressed.grayscale, Is.LessThan(normal.grayscale));
        }

        [Test]
        public void Chrome_TabButtonHoverPromotesTextWithoutExtraStatusColor()
        {
            var chromeType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowChrome");
            var stateType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindowChrome+InteractiveButtonState");
            var textPrimary = (Color)chromeType.GetField("TextPrimary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);
            var textSecondary = (Color)chromeType.GetField("TextSecondary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);

            var normal = (Color)InvokeStatic(chromeType, "ResolveTabButtonText", false, Enum.Parse(stateType, "Normal"), true);
            var hovered = (Color)InvokeStatic(chromeType, "ResolveTabButtonText", false, Enum.Parse(stateType, "Hovered"), true);
            var selected = (Color)InvokeStatic(chromeType, "ResolveTabButtonText", true, Enum.Parse(stateType, "Normal"), true);

            Assert.That(normal, Is.EqualTo(textSecondary));
            Assert.That(hovered, Is.EqualTo(textPrimary));
            Assert.That(selected, Is.EqualTo(textPrimary));
        }

        [Test]
        public void BuildDiagnosticsStatusFormatting_UsesPassWarningFailedPrefixes()
        {
            var windowType = typeof(RemoteControlWindow);
            var toneType = GetTypeByName("Clerin.UnityRemoteControl.Editor.RemoteControlWindow+UiStatusTone");

            var passText = (string)InvokeStatic(windowType, "FormatDiagnosticStatusText", "Ready (compileSdk 36)", Enum.Parse(toneType, "Success"));
            var warningText = (string)InvokeStatic(windowType, "FormatDiagnosticStatusText", "AGP 8.7.2 was tested up to compileSdk 35", Enum.Parse(toneType, "Warning"));
            var failedText = (string)InvokeStatic(windowType, "FormatDiagnosticStatusText", "Missing (platform-tools)", Enum.Parse(toneType, "Failure"));

            Assert.That(passText, Is.EqualTo("(Pass) Ready (compileSdk 36)"));
            Assert.That(warningText, Is.EqualTo("(Warning) AGP 8.7.2 was tested up to compileSdk 35"));
            Assert.That(failedText, Is.EqualTo("(Failed) Missing (platform-tools)"));
        }

        [Test]
        public void BuildDiagnosticsStatusTone_RecognizesReadyWarningAndMissingPatterns()
        {
            var windowType = typeof(RemoteControlWindow);

            Assert.That(InvokeStatic(windowType, "ResolveDiagnosticStatusTone", "Ready (cmdline-tools 16.0)").ToString(), Is.EqualTo("Success"));
            Assert.That(InvokeStatic(windowType, "ResolveDiagnosticStatusTone", "Warning: compileSdk 36 advisory").ToString(), Is.EqualTo("Warning"));
            Assert.That(InvokeStatic(windowType, "ResolveDiagnosticStatusTone", "Missing (build-tools 36.0.0)").ToString(), Is.EqualTo("Failure"));
        }

        private static Type GetTypeByName(string fullName)
        {
            var assembly = typeof(RemoteControlWindow).Assembly;
            var type = assembly.GetType(fullName, throwOnError: false);
            if (type == null)
            {
                var allTypes = assembly.GetTypes();
                for (var i = 0; i < allTypes.Length; i++)
                {
                    if (string.Equals(allTypes[i].FullName, fullName, StringComparison.Ordinal))
                    {
                        type = allTypes[i];
                        break;
                    }
                }
            }

            Assert.That(type, Is.Not.Null, $"Missing type: {fullName}");
            return type;
        }

        private static object InvokeStatic(Type owner, string methodName, params object[] args)
        {
            var method = owner.GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(method, Is.Not.Null, $"Missing method: {owner.FullName}.{methodName}");
            return method.Invoke(null, args);
        }
    }
}
