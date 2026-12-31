using System;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        internal enum RemoteControlWindowTab
        {
            Dashboard = 0,
            Devices = 1,
            Settings = 2,
            Build = 3,
            Profiler = 4,
            Logs = 5,
        }

        internal enum RemoteControlWindowLayoutMode
        {
            Compact,
            Dense,
            Comfortable,
        }

        internal enum RemoteControlWindowValueTier
        {
            Core,
            Advanced,
        }

        internal enum RemoteControlWindowValueKey
        {
            HostState,
            SessionState,
            SelectedDevice,
            BuildReadiness,
            StreamingPreset,
            BuildOutputPath,
            WarningSummary,
            ProjectPath,
            LocalCachePath,
            Toolchain,
            TargetSdk,
            WebRtcSha256,
            HeartbeatTimeout,
            MaxPendingPings,
            DiscoveryPortOffset,
            ClockOffsetSmoothing,
        }

        internal enum UiStatusTone
        {
            Neutral,
            Success,
            Warning,
            Failure,
            Running,
        }

        internal enum RemoteControlWindowPrimaryAction
        {
            None,
            StartStandby,
            StopStandby,
            StartSession,
            StopSession,
            DownloadDependencies,
            AcceptSdkLicenses,
            BuildClientApk,
            InstallApk,
            RunApp,
        }

        internal struct PendingLogEntry
        {
            public DateTime localTime;
            public string message;
        }

        internal struct ProfilerSample
        {
            public double timeSec;
            public double latencyMs;
            public double frameAgeMs;
            public double bitrateKbps;
            public double fps;
        }

        internal struct ProfilerEvent
        {
            public double timeSec;
            public string label;
            public UiStatusTone tone;
        }

        internal struct DecodeJitterSample
        {
            public double timeSec;
            public double deltaMs;
            public double avgMs;
            public string mode;
        }

        internal enum ProfilerMetric
        {
            LatencyMs,
            FrameAgeMs,
            BitrateMbps,
            Fps,
        }

        internal sealed class RemoteControlWindowViewState
        {
            public RemoteControlWindowLayoutMode LayoutMode;
            public HostRuntimeState HostState;
            public string SessionSummary;
            public UiStatusTone SessionTone;
            public string SelectedDeviceId;
            public string ConnectedDeviceSummary;
            public bool HasConnectedDevice;
            public bool SelectedDeviceConnected;
            public string BuildReadinessSummary;
            public UiStatusTone BuildReadinessTone;
            public string StreamingPresetSummary;
            public string BuildOutputPath;
            public string WarningSummary;
            public bool IsPlaying;
            public bool CanStartSelectedSession;
            public AndroidBuildDiagnosticsModel BuildDiagnostics;
        }

        internal sealed class RemoteControlWindowActionHint
        {
            public string Title;
            public string Summary;
            public RemoteControlWindowPrimaryAction PrimaryAction;
            public RemoteControlWindowPrimaryAction SecondaryAction;
        }
    }

    internal static class RemoteControlWindowLayoutPolicy
    {
        internal static RemoteControlWindow.RemoteControlWindowLayoutMode Evaluate(float width, float height)
        {
            if (height < 760f || width < 1040f)
            {
                return RemoteControlWindow.RemoteControlWindowLayoutMode.Compact;
            }

            if (height < 900f || width < 1280f)
            {
                return RemoteControlWindow.RemoteControlWindowLayoutMode.Dense;
            }

            return RemoteControlWindow.RemoteControlWindowLayoutMode.Comfortable;
        }

        internal static float ResolveProfilerGraphHeight(RemoteControlWindow.RemoteControlWindowLayoutMode mode)
        {
            return mode switch
            {
                RemoteControlWindow.RemoteControlWindowLayoutMode.Compact => 96f,
                RemoteControlWindow.RemoteControlWindowLayoutMode.Dense => 118f,
                _ => 140f,
            };
        }

        internal static bool UseVerticalActionLayout(RemoteControlWindow.RemoteControlWindowLayoutMode mode)
        {
            return mode == RemoteControlWindow.RemoteControlWindowLayoutMode.Compact;
        }
    }

    internal static class RemoteControlWindowValueTierPolicy
    {
        internal static RemoteControlWindow.RemoteControlWindowValueTier GetTier(RemoteControlWindow.RemoteControlWindowValueKey key)
        {
            return key switch
            {
                RemoteControlWindow.RemoteControlWindowValueKey.ProjectPath => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.LocalCachePath => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.Toolchain => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.TargetSdk => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.WebRtcSha256 => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.HeartbeatTimeout => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.MaxPendingPings => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.DiscoveryPortOffset => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                RemoteControlWindow.RemoteControlWindowValueKey.ClockOffsetSmoothing => RemoteControlWindow.RemoteControlWindowValueTier.Advanced,
                _ => RemoteControlWindow.RemoteControlWindowValueTier.Core,
            };
        }

        internal static bool IsVisibleByDefault(RemoteControlWindow.RemoteControlWindowValueKey key)
        {
            return GetTier(key) == RemoteControlWindow.RemoteControlWindowValueTier.Core;
        }
    }

    internal static class RemoteControlWindowActionPolicy
    {
        internal static RemoteControlWindow.RemoteControlWindowActionHint BuildDashboardHint(
            RemoteControlWindow.RemoteControlWindowViewState viewState)
        {
            if (viewState == null)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Dashboard unavailable",
                    Summary = "Wait for the window state to initialize.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (viewState.HostState == HostRuntimeState.Streaming)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "A session is already live",
                    Summary = "Keep streaming, or stop the current session before changing device, orientation policy, or build state.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.StopSession,
                };
            }

            if (!viewState.SelectedDeviceConnected && !viewState.HasConnectedDevice && viewState.BuildDiagnostics != null)
            {
                var buildHint = BuildBuildHint(viewState.BuildDiagnostics);
                if (buildHint.PrimaryAction != RemoteControlWindow.RemoteControlWindowPrimaryAction.None)
                {
                    return new RemoteControlWindow.RemoteControlWindowActionHint
                    {
                        Title = buildHint.PrimaryAction == RemoteControlWindow.RemoteControlWindowPrimaryAction.RunApp
                            ? "Launch the companion app first"
                            : buildHint.Title,
                        Summary = buildHint.PrimaryAction == RemoteControlWindow.RemoteControlWindowPrimaryAction.RunApp
                            ? "Get the mobile companion running first. Once it authenticates a control route, keep standby active and then start the session."
                            : buildHint.Summary,
                        PrimaryAction = buildHint.PrimaryAction,
                    };
                }
            }

            if (viewState.HostState == HostRuntimeState.Stopped)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Start standby after the app is ready",
                    Summary = "Keep the host discoverable so the running companion app can authenticate a control route.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.StartStandby,
                };
            }

            if (!viewState.IsPlaying)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Enter Play mode to stream",
                    Summary = "Standby is ready. Switch the editor into Play mode before starting a device session.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (string.IsNullOrWhiteSpace(viewState.SelectedDeviceId) || viewState.SelectedDeviceId == "-")
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Select a device",
                    Summary = "Choose the active companion route in the Devices tab, then return here to start streaming.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (viewState.CanStartSelectedSession)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Start the selected session",
                    Summary = "The host is ready, Play mode is active, and the selected device has a connected control route.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.StartSession,
                };
            }

            return new RemoteControlWindow.RemoteControlWindowActionHint
            {
                Title = "Keep the route authenticated",
                Summary = "Wait for the running companion app to authenticate the selected route, or choose a different connected route before starting the session.",
                PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
            };
        }

        internal static RemoteControlWindow.RemoteControlWindowActionHint BuildBuildHint(AndroidBuildDiagnosticsModel diagnostics)
        {
            if (diagnostics == null)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Build diagnostics unavailable",
                    Summary = "Refresh the build state before starting the Android companion workflow.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (diagnostics.OperationInProgress)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = diagnostics.ActiveOperation,
                    Summary = "Wait for the current Android operation to finish before starting another build action.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (!diagnostics.DependenciesReady)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Download companion dependencies",
                    Summary = "Fetch the local runtime files and bundled WebRTC dependency before trying to build the client APK.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.DownloadDependencies,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (!diagnostics.SdkLicenseReady)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Accept Android SDK licenses",
                    Summary = "The build toolchain is present, but Gradle cannot compile the companion until the SDK licenses are accepted.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.AcceptSdkLicenses,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (!diagnostics.CanBuild)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Resolve the build blocker",
                    Summary = string.IsNullOrWhiteSpace(diagnostics.BuildReason)
                        ? "Finish the remaining build prerequisites, then retry the workflow."
                        : diagnostics.BuildReason,
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (!diagnostics.CanInstall)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = "Build the current APK",
                    Summary = "The toolchain is ready. Produce the latest debug APK before install or run can target the current build.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.BuildClientApk,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.None,
                };
            }

            if (!diagnostics.CanRunCurrentBuild)
            {
                return new RemoteControlWindow.RemoteControlWindowActionHint
                {
                    Title = diagnostics.CanRunInstalledApp
                        ? "Install the latest build or run the app"
                        : "Install the latest build",
                    Summary = diagnostics.CanRunInstalledApp
                        ? "The debug APK is ready. Install it to update the device, or run the currently installed companion while you keep the new build ready."
                        : "The debug APK is ready. Install it onto the selected device before launching the app.",
                    PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.InstallApk,
                    SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.RunApp,
                };
            }

            return new RemoteControlWindow.RemoteControlWindowActionHint
            {
                Title = "Install again or run the app",
                Summary = "The latest APK exists and the current build can launch. Reinstall if you want to refresh the device state, or run the app directly.",
                PrimaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.InstallApk,
                SecondaryAction = RemoteControlWindow.RemoteControlWindowPrimaryAction.RunApp,
            };
        }
    }
}
