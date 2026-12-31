using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private Label _buildNextStepTitle;
        private Label _buildNextStepSummary;
        private VisualElement _buildNextStepActionRow;
        private Button _buildPrimaryActionButton;
        private Button _buildSecondaryActionButton;
        private RemoteControlWindowPrimaryAction _buildPrimaryAction;
        private RemoteControlWindowPrimaryAction _buildSecondaryAction;
        private Label _buildOutputPathValue;
        private Label _buildWorkflowValue;
        private Label _buildReadinessValue;
        private Label _buildRunModeValue;
        private Label _buildDependencyValue;
        private HelpBox _buildWarningBox;
        private ProgressBar _buildProgressBar;
        private Button _buildPrepareCacheButton;
        private Button _buildDownloadDepsButton;
        private Button _buildAcceptLicensesButton;
        private Button _buildBuildButton;
        private Button _buildInstallButton;
        private Button _buildRunButton;
        private Button _buildRestartAdbButton;
        private Button _buildRefreshAdbButton;
        private Button _buildRefreshStatusButton;
        private Button _buildOpenFolderButton;
        private Foldout _buildDiagnosticsFoldout;
        private Label _buildProjectPathValue;
        private Label _buildLocalCacheValue;
        private Label _buildToolchainValue;
        private Label _buildTargetSdkValue;
        private Label _buildWebRtcShaValue;
        private Label _buildSdkPackagesValue;
        private Label _buildSdkLicenseValue;
        private Label _buildAdbDeviceValue;
        private Label _buildGradleCacheValue;
        private Label _buildLocalDepsValue;
        private Label _buildCompatibilityValue;

        private void BuildBuildTab(VisualElement parent)
        {
            var nextStepSection = RemoteControlWindowChrome.CreateSectionCard(
                "Next Step",
                null,
                out _,
                out _);
            _buildNextStepTitle = new Label("-")
            {
                style =
                {
                    unityFontStyleAndWeight = FontStyle.Bold,
                    fontSize = 14f,
                    color = RemoteControlWindowChrome.TextPrimary,
                    marginBottom = 4f,
                    whiteSpace = WhiteSpace.Normal,
                },
            };
            _buildNextStepSummary = new Label("-")
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                    whiteSpace = WhiteSpace.Normal,
                    marginBottom = 8f,
                },
            };
            _buildPrimaryActionButton = RemoteControlWindowChrome.CreateActionButton(
                "Next Action",
                UiStatusTone.Running,
                () => ExecutePrimaryAction(_buildPrimaryAction),
                primary: true);
            _buildSecondaryActionButton = RemoteControlWindowChrome.CreateActionButton(
                "Secondary Action",
                UiStatusTone.Neutral,
                () => ExecutePrimaryAction(_buildSecondaryAction));
            _buildNextStepActionRow = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                },
            };
            _buildNextStepActionRow.Add(_buildPrimaryActionButton);
            _buildNextStepActionRow.Add(_buildSecondaryActionButton);
            nextStepSection.Add(_buildNextStepTitle);
            nextStepSection.Add(_buildNextStepSummary);
            nextStepSection.Add(_buildNextStepActionRow);
            parent.Add(nextStepSection);

            var workflowSection = RemoteControlWindowChrome.CreateSectionCard(
                "Android Companion Build",
                null,
                out _,
                out _);
            workflowSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Workflow", "-", out _buildWorkflowValue));
            workflowSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Readiness", "-", out _buildReadinessValue));
            workflowSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Run Mode", "-", out _buildRunModeValue));
            workflowSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Dependency Status", "-", out _buildDependencyValue));
            workflowSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("APK Output", "-", out _buildOutputPathValue));
            _buildProgressBar = new ProgressBar
            {
                style =
                {
                    marginTop = 4f,
                    marginBottom = 8f,
                },
            };
            workflowSection.Add(_buildProgressBar);
            _buildWarningBox = RemoteControlWindowChrome.CreateHelpBox("-", HelpBoxMessageType.Info);
            workflowSection.Add(_buildWarningBox);
            parent.Add(workflowSection);

            var primaryActionsSection = RemoteControlWindowChrome.CreateSectionCard(
                "Primary Workflow",
                "Normal path only. Troubleshooting actions stay in the secondary section below.",
                out _,
                out _);
            var primaryActions = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                },
            };
            _buildDownloadDepsButton = RemoteControlWindowChrome.CreateActionButton("Download Dependencies", UiStatusTone.Running, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.DownloadCompanionDependencies);
                RefreshUi();
            });
            _buildAcceptLicensesButton = RemoteControlWindowChrome.CreateActionButton("Accept SDK Licenses", UiStatusTone.Neutral, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.AcceptAndroidSdkLicenses);
                RefreshUi();
            });
            _buildBuildButton = RemoteControlWindowChrome.CreateActionButton("Build Client APK", UiStatusTone.Success, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.BuildDebugApk);
                RefreshUi();
            });
            _buildInstallButton = RemoteControlWindowChrome.CreateActionButton("Install APK", UiStatusTone.Success, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.InstallDebugApk);
                RefreshUi();
            });
            _buildRunButton = RemoteControlWindowChrome.CreateActionButton("Run App", UiStatusTone.Running, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.RunApp);
                RefreshUi();
            });
            primaryActions.Add(_buildDownloadDepsButton);
            primaryActions.Add(_buildAcceptLicensesButton);
            primaryActions.Add(_buildBuildButton);
            primaryActions.Add(_buildInstallButton);
            primaryActions.Add(_buildRunButton);
            primaryActionsSection.Add(primaryActions);
            parent.Add(primaryActionsSection);

            var utilitiesSection = RemoteControlWindowChrome.CreateSectionCard(
                "Recovery & Utilities",
                "Use these only for recovery, cache warm-up, or manual troubleshooting.",
                out _,
                out _);
            var utilityActions = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                },
            };
            _buildPrepareCacheButton = RemoteControlWindowChrome.CreateActionButton("Warm Local Gradle Cache", UiStatusTone.Running, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.PrepareLocalGradleCache);
                RefreshUi();
            });
            _buildRestartAdbButton = RemoteControlWindowChrome.CreateActionButton("Kill/Restart ADB", UiStatusTone.Running, () =>
            {
                var diagnostics = GetBuildDiagnostics(includeAdbProbe: false);
                ExecuteBuildToolAction(AndroidCompanionBuildTools.RestartAdbServer, ref diagnostics, includeAdbProbe: true);
                RefreshUi();
            });
            _buildRefreshAdbButton = RemoteControlWindowChrome.CreateActionButton("Refresh ADB", UiStatusTone.Running, () =>
            {
                RefreshAdbDeviceState();
                RefreshUi();
            });
            _buildRefreshStatusButton = RemoteControlWindowChrome.CreateActionButton("Refresh Status", UiStatusTone.Neutral, () =>
            {
                var diagnostics = GetBuildDiagnostics(includeAdbProbe: false);
                RefreshBuildDiagnostics(ref diagnostics, includeAdbProbe: false);
                RefreshUi();
            });
            _buildOpenFolderButton = RemoteControlWindowChrome.CreateActionButton("Open APK Folder", UiStatusTone.Success, () =>
            {
                AndroidCompanionBuildTools.ArtifactsService.OpenConfiguredOutputFolder();
            });
            utilityActions.Add(_buildPrepareCacheButton);
            utilityActions.Add(_buildRestartAdbButton);
            utilityActions.Add(_buildRefreshAdbButton);
            utilityActions.Add(_buildRefreshStatusButton);
            utilityActions.Add(_buildOpenFolderButton);
            utilitiesSection.Add(utilityActions);
            parent.Add(utilitiesSection);

            var diagnosticsSection = RemoteControlWindowChrome.CreateSectionCard(
                "Diagnostics",
                "Advanced values remain available, but do not compete with the main build workflow.",
                out _,
                out _);
            _buildDiagnosticsFoldout = new Foldout { text = "Show Advanced Diagnostics", value = _showBuildDiagnostics };
            _buildDiagnosticsFoldout.RegisterValueChangedCallback(evt =>
            {
                _showBuildDiagnostics = evt.newValue;
            });
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Project Path", "-", out _buildProjectPathValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Local Cache Path", "-", out _buildLocalCacheValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Toolchain", "-", out _buildToolchainValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Target SDK", "-", out _buildTargetSdkValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("WebRTC SHA256", "-", out _buildWebRtcShaValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("SDK Packages", "-", out _buildSdkPackagesValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("SDK License", "-", out _buildSdkLicenseValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("ADB Device", "-", out _buildAdbDeviceValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Local Gradle Cache", "-", out _buildGradleCacheValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Local Runtime Deps", "-", out _buildLocalDepsValue));
            _buildDiagnosticsFoldout.Add(RemoteControlWindowChrome.CreateKeyValueRow("Compatibility", "-", out _buildCompatibilityValue));
            diagnosticsSection.Add(_buildDiagnosticsFoldout);
            parent.Add(diagnosticsSection);
        }

        private void RefreshBuildTab(RemoteControlWindowViewState viewState)
        {
            if (_buildWorkflowValue == null || viewState.BuildDiagnostics == null)
            {
                return;
            }

            var diagnostics = viewState.BuildDiagnostics;
            var busy = IsBuildUiBusy(diagnostics);
            var buildHint = RemoteControlWindowActionPolicy.BuildBuildHint(diagnostics);
            _buildWorkflowValue.text = diagnostics.OperationInProgress ? diagnostics.ActiveOperation : "Idle";
            _buildReadinessValue.text = viewState.BuildReadinessSummary;
            _buildRunModeValue.text = diagnostics.RunModeSummary;
            _buildDependencyValue.text = diagnostics.DependencyStatus;
            _buildOutputPathValue.text = diagnostics.ApkOutputPath;
            _buildProgressBar.value = diagnostics.Progress01 * 100f;
            _buildProgressBar.title = BuildDownloadProgressLabel(diagnostics);
            _buildPrimaryAction = buildHint.PrimaryAction;
            _buildSecondaryAction = buildHint.SecondaryAction;
            _buildNextStepTitle.text = buildHint.Title;
            _buildNextStepSummary.text = buildHint.Summary;
            _buildPrimaryActionButton.text = ResolvePrimaryActionLabel(buildHint.PrimaryAction);
            _buildPrimaryActionButton.style.display = buildHint.PrimaryAction == RemoteControlWindowPrimaryAction.None
                ? DisplayStyle.None
                : DisplayStyle.Flex;
            _buildSecondaryActionButton.text = ResolvePrimaryActionLabel(buildHint.SecondaryAction);
            _buildSecondaryActionButton.style.display = buildHint.SecondaryAction == RemoteControlWindowPrimaryAction.None
                ? DisplayStyle.None
                : DisplayStyle.Flex;
            _buildNextStepActionRow.style.display =
                buildHint.PrimaryAction == RemoteControlWindowPrimaryAction.None &&
                buildHint.SecondaryAction == RemoteControlWindowPrimaryAction.None
                    ? DisplayStyle.None
                    : DisplayStyle.Flex;
            ApplyActionTone(_buildPrimaryActionButton, ResolvePrimaryActionTone(buildHint.PrimaryAction));
            ApplyActionTone(_buildSecondaryActionButton, ResolvePrimaryActionTone(buildHint.SecondaryAction));
            SetInteractiveButtonEnabled(_buildPrimaryActionButton, IsPrimaryActionEnabled(buildHint.PrimaryAction, viewState, diagnostics));
            SetInteractiveButtonEnabled(_buildSecondaryActionButton, IsPrimaryActionEnabled(buildHint.SecondaryAction, viewState, diagnostics));

            if (diagnostics.OperationInProgress)
            {
                _buildWarningBox.messageType = HelpBoxMessageType.Info;
                _buildWarningBox.text = $"Build tools busy: {diagnostics.ActiveOperation}";
            }
            else if (!diagnostics.CanRunCurrentBuild && diagnostics.CanRunInstalledApp)
            {
                _buildWarningBox.messageType = HelpBoxMessageType.Warning;
                _buildWarningBox.text = $"Installed app launch only. Current build path needs setup: {diagnostics.RunCurrentBuildReason}";
            }
            else if (!diagnostics.CanBuild)
            {
                _buildWarningBox.messageType = HelpBoxMessageType.Warning;
                _buildWarningBox.text = $"Build blocked: {diagnostics.BuildReason}";
            }
            else if (!string.IsNullOrWhiteSpace(diagnostics.CompatibilityAdvisory))
            {
                _buildWarningBox.messageType = HelpBoxMessageType.Warning;
                _buildWarningBox.text = diagnostics.CompatibilityAdvisory;
            }
            else
            {
                _buildWarningBox.messageType = HelpBoxMessageType.Info;
                _buildWarningBox.text = "No blocking issue detected.";
            }

            SetInteractiveButtonEnabled(_buildPrepareCacheButton, !busy);
            SetInteractiveButtonEnabled(_buildDownloadDepsButton, !busy);
            SetInteractiveButtonEnabled(_buildAcceptLicensesButton, !busy && !diagnostics.SdkLicenseReady);
            SetInteractiveButtonEnabled(_buildBuildButton, !busy && diagnostics.CanBuild);
            SetInteractiveButtonEnabled(_buildInstallButton, !busy && diagnostics.CanInstall);
            SetInteractiveButtonEnabled(_buildRunButton, !busy && diagnostics.CanRun);
            SetInteractiveButtonEnabled(_buildRestartAdbButton, !busy);
            SetInteractiveButtonEnabled(_buildRefreshAdbButton, !busy);
            SetInteractiveButtonEnabled(_buildRefreshStatusButton, !busy);
            SetInteractiveButtonEnabled(_buildOpenFolderButton, true);
            _buildDiagnosticsFoldout.SetValueWithoutNotify(_showBuildDiagnostics);

            _buildProjectPathValue.text = diagnostics.ProjectPath;
            _buildLocalCacheValue.text = diagnostics.LocalCachePath;
            _buildToolchainValue.text = diagnostics.Toolchain;
            _buildTargetSdkValue.text = diagnostics.TargetSdk;
            ApplyDiagnosticStatusValue(_buildWebRtcShaValue, diagnostics.WebRtcSha256);
            ApplyDiagnosticStatusValue(_buildSdkPackagesValue, diagnostics.SdkPackages, diagnostics.SdkPackagesReady ? UiStatusTone.Success : UiStatusTone.Failure);
            ApplyDiagnosticStatusValue(_buildSdkLicenseValue, diagnostics.SdkLicense, diagnostics.SdkLicenseReady ? UiStatusTone.Success : UiStatusTone.Failure);
            ApplyDiagnosticStatusValue(_buildAdbDeviceValue, diagnostics.AdbInstallTargetStatus, diagnostics.AdbInstallTargetReady ? UiStatusTone.Success : UiStatusTone.Failure);
            ApplyDiagnosticStatusValue(_buildGradleCacheValue, diagnostics.LocalGradleCache);
            ApplyDiagnosticStatusValue(_buildLocalDepsValue, diagnostics.LocalRuntimeDeps);
            ApplyDiagnosticStatusValue(
                _buildCompatibilityValue,
                string.IsNullOrWhiteSpace(diagnostics.CompatibilityAdvisory) ? "No compatibility advisory." : diagnostics.CompatibilityAdvisory,
                string.IsNullOrWhiteSpace(diagnostics.CompatibilityAdvisory) ? UiStatusTone.Success : UiStatusTone.Warning);
        }

        private static string BuildDownloadProgressLabel(AndroidBuildDiagnosticsModel diagnostics)
        {
            var percent = $"{Mathf.RoundToInt(diagnostics.Progress01 * 100f)}%";
            var status = string.IsNullOrWhiteSpace(diagnostics.DependencyStatus) ? string.Empty : diagnostics.DependencyStatus.Trim();
            if (string.IsNullOrWhiteSpace(status))
            {
                return diagnostics.OperationInProgress ? diagnostics.ActiveOperation : percent;
            }

            var combined = $"{percent} - {status}";
            const int maxLength = 120;
            return combined.Length <= maxLength ? combined : $"{combined.Substring(0, maxLength - 3)}...";
        }

        private static AndroidBuildDiagnosticsModel GetBuildDiagnostics(bool forceRefresh = false, bool includeAdbProbe = true)
        {
            return AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(forceRefresh, includeAdbProbe);
        }

        private static void InvalidateBuildDiagnostics()
        {
            AndroidCompanionBuildTools.DiagnosticsService.Invalidate();
        }

        private void RefreshAdbDeviceState()
        {
            if (AndroidCompanionBuildTools.OperationService.IsOperationInProgress())
            {
                Debug.LogWarning("[RemoteControl] Refresh ADB blocked because another Android build operation is in progress.");
                return;
            }

            InvalidateBuildDiagnostics();
            GetBuildDiagnostics(forceRefresh: true, includeAdbProbe: true);
        }

        private void RunBuildAction(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (AndroidCompanionBuildTools.OperationService.IsOperationInProgress())
            {
                Debug.LogWarning($"[RemoteControl] Build action blocked: {AndroidCompanionBuildTools.OperationService.GetActiveOperationStatusSummary()}");
                return;
            }

            action();
            InvalidateBuildDiagnostics();
        }

        private void ExecuteBuildToolAction(Action action, ref AndroidBuildDiagnosticsModel diagnostics, bool includeAdbProbe)
        {
            if (action == null)
            {
                return;
            }

            if (AndroidCompanionBuildTools.OperationService.IsOperationInProgress())
            {
                Debug.LogWarning($"[RemoteControl] Build tool action blocked: {AndroidCompanionBuildTools.OperationService.GetActiveOperationStatusSummary()}");
                return;
            }

            action();
            RefreshBuildDiagnostics(ref diagnostics, includeAdbProbe);
        }

        private static void RefreshBuildDiagnostics(ref AndroidBuildDiagnosticsModel diagnostics, bool includeAdbProbe)
        {
            InvalidateBuildDiagnostics();
            diagnostics = GetBuildDiagnostics(forceRefresh: true, includeAdbProbe: includeAdbProbe);
        }

        private static bool IsBuildUiBusy(AndroidBuildDiagnosticsModel diagnostics)
        {
            return diagnostics.OperationInProgress || diagnostics.Downloading;
        }

        private static void ApplyDiagnosticStatusValue(Label label, string rawValue, UiStatusTone? explicitTone = null)
        {
            if (label == null)
            {
                return;
            }

            var tone = explicitTone ?? ResolveDiagnosticStatusTone(rawValue);
            label.text = FormatDiagnosticStatusText(rawValue, tone);
            label.style.color = new StyleColor(RemoteControlWindowChrome.ResolveToneTextColor(tone));
        }

        private static UiStatusTone ResolveDiagnosticStatusTone(string rawValue)
        {
            var value = string.IsNullOrWhiteSpace(rawValue) ? string.Empty : rawValue.Trim();
            if (string.IsNullOrEmpty(value))
            {
                return UiStatusTone.Neutral;
            }

            if (StartsWithStatusToken(value, "Ready", "Accepted", "Valid", "Available"))
            {
                return UiStatusTone.Success;
            }

            if (StartsWithStatusToken(value, "Warning", "Advisory"))
            {
                return UiStatusTone.Warning;
            }

            if (StartsWithStatusToken(value, "Missing", "Invalid", "Unavailable", "Blocked", "Failed", "Error"))
            {
                return UiStatusTone.Failure;
            }

            return UiStatusTone.Neutral;
        }

        private static bool StartsWithStatusToken(string value, params string[] tokens)
        {
            for (var i = 0; i < tokens.Length; i++)
            {
                if (value.StartsWith(tokens[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string FormatDiagnosticStatusText(string rawValue, UiStatusTone tone)
        {
            var value = string.IsNullOrWhiteSpace(rawValue) ? "-" : rawValue.Trim();
            var prefix = tone switch
            {
                UiStatusTone.Success => "(Pass)",
                UiStatusTone.Warning => "(Warning)",
                UiStatusTone.Failure => "(Failed)",
                _ => string.Empty,
            };

            if (string.IsNullOrEmpty(prefix) || value == "-")
            {
                return value;
            }

            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }

            return $"{prefix} {value}";
        }
    }
}
