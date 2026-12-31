using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private Label _dashboardHostStateValue;
        private Label _dashboardSessionValue;
        private Label _dashboardSelectedDeviceValue;
        private Label _dashboardBuildValue;
        private Label _dashboardNextStepTitle;
        private Label _dashboardNextStepSummary;
        private Button _dashboardPrimaryActionButton;
        private RemoteControlWindowPrimaryAction _dashboardPrimaryAction;
        private VisualElement _dashboardStandbyActionRow;
        private VisualElement _dashboardSessionActionRow;
        private VisualElement _dashboardCompanionActionRow;
        private Button _dashboardStartStandbyButton;
        private Button _dashboardStopStandbyButton;
        private Button _dashboardStartSessionButton;
        private Button _dashboardStopSessionButton;
        private Button _dashboardBuildButton;
        private Button _dashboardInstallButton;
        private Button _dashboardRunButton;
        private Label _dashboardStreamingPresetValue;
        private Label _dashboardBuildOutputValue;
        private Label _dashboardWarningValue;

        private void BuildDashboardTab(VisualElement parent)
        {
            var summarySection = RemoteControlWindowChrome.CreateSectionCard(
                "Dashboard",
                null,
                out _,
                out _);
            var summaryWrap = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                },
            };
            summaryWrap.Add(RemoteControlWindowChrome.CreateSummaryCard("Host State", "-", out _dashboardHostStateValue));
            summaryWrap.Add(RemoteControlWindowChrome.CreateSummaryCard("Session State", "-", out _dashboardSessionValue));
            summaryWrap.Add(RemoteControlWindowChrome.CreateSummaryCard("Selected Device", "-", out _dashboardSelectedDeviceValue));
            summaryWrap.Add(RemoteControlWindowChrome.CreateSummaryCard("Build Readiness", "-", out _dashboardBuildValue));
            summarySection.Add(summaryWrap);
            parent.Add(summarySection);

            var nextStepSection = RemoteControlWindowChrome.CreateSectionCard(
                "Next Step",
                null,
                out _,
                out _);
            _dashboardNextStepTitle = new Label("-")
            {
                style =
                {
                    unityFontStyleAndWeight = UnityEngine.FontStyle.Bold,
                    fontSize = 14f,
                    color = RemoteControlWindowChrome.TextPrimary,
                    marginBottom = 4f,
                    whiteSpace = WhiteSpace.Normal,
                },
            };
            _dashboardNextStepSummary = new Label("-")
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                    whiteSpace = WhiteSpace.Normal,
                    marginBottom = 8f,
                },
            };
            _dashboardPrimaryActionButton = RemoteControlWindowChrome.CreateActionButton(
                "Next Action",
                UiStatusTone.Running,
                () => ExecutePrimaryAction(_dashboardPrimaryAction),
                primary: true);
            nextStepSection.Add(_dashboardNextStepTitle);
            nextStepSection.Add(_dashboardNextStepSummary);
            nextStepSection.Add(_dashboardPrimaryActionButton);
            parent.Add(nextStepSection);

            var actionsSection = RemoteControlWindowChrome.CreateSectionCard(
                "Task Flow",
                null,
                out _,
                out _);
            actionsSection.Add(CreateDashboardActionGroup(
                "1. Companion App",
                "Make sure the mobile companion is built, installed, and running before standby/session work.",
                out _dashboardCompanionActionRow));
            _dashboardBuildButton = RemoteControlWindowChrome.CreateActionButton("Build Client APK", UiStatusTone.Success, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.BuildDebugApk);
                RefreshUi();
            });
            _dashboardInstallButton = RemoteControlWindowChrome.CreateActionButton("Install APK", UiStatusTone.Success, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.InstallDebugApk);
                RefreshUi();
            });
            _dashboardRunButton = RemoteControlWindowChrome.CreateActionButton("Run App", UiStatusTone.Running, () =>
            {
                RunBuildAction(AndroidCompanionBuildTools.RunApp);
                RefreshUi();
            });
            _dashboardCompanionActionRow.Add(_dashboardBuildButton);
            _dashboardCompanionActionRow.Add(_dashboardInstallButton);
            _dashboardCompanionActionRow.Add(_dashboardRunButton);

            actionsSection.Add(CreateDashboardActionGroup(
                "2. Standby",
                "Keep the host discoverable so the running companion app can authenticate and stay connected.",
                out _dashboardStandbyActionRow));
            _dashboardStartStandbyButton = RemoteControlWindowChrome.CreateActionButton("Start Standby", UiStatusTone.Running, () =>
            {
                RemoteHostEditorBootstrap.EnsureStandby();
                RefreshUi();
            });
            _dashboardStopStandbyButton = RemoteControlWindowChrome.CreateActionButton("Stop Standby", UiStatusTone.Neutral, () =>
            {
                RemoteHostEditorBootstrap.StopStandby();
                RefreshUi();
            });
            _dashboardStandbyActionRow.Add(_dashboardStartStandbyButton);
            _dashboardStandbyActionRow.Add(_dashboardStopStandbyButton);

            actionsSection.Add(CreateDashboardActionGroup(
                "3. Session",
                "Start or stop the selected device session once Play mode and the authenticated control route are ready.",
                out _dashboardSessionActionRow));
            _dashboardStartSessionButton = RemoteControlWindowChrome.CreateActionButton("Start Session", UiStatusTone.Running, () =>
            {
                RemoteHostEditorBootstrap.TryStartSession(_controller.SelectedDeviceId);
                RefreshUi();
            });
            _dashboardStopSessionButton = RemoteControlWindowChrome.CreateActionButton("Stop Session", UiStatusTone.Failure, () =>
            {
                RemoteHostEditorBootstrap.StopSession();
                RefreshUi();
            });
            _dashboardSessionActionRow.Add(_dashboardStartSessionButton);
            _dashboardSessionActionRow.Add(_dashboardStopSessionButton);
            parent.Add(actionsSection);

            var contextSection = RemoteControlWindowChrome.CreateSectionCard(
                "Core Context",
                null,
                out _,
                out _);
            contextSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Streaming Preset", "-", out _dashboardStreamingPresetValue));
            contextSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Build Output Path", "-", out _dashboardBuildOutputValue));
            contextSection.Add(RemoteControlWindowChrome.CreateKeyValueRow("Current Blocker", "-", out _dashboardWarningValue));
            parent.Add(contextSection);
        }

        private void RefreshDashboardTab(RemoteControlWindowViewState viewState)
        {
            if (_dashboardHostStateValue == null)
            {
                return;
            }

            var host = RemoteHostEditorBootstrap.Host;
            var buildDiagnostics = viewState.BuildDiagnostics;
            _dashboardHostStateValue.text = host.State.ToString();
            _dashboardSessionValue.text = viewState.SessionSummary;
            _dashboardSelectedDeviceValue.text = viewState.SelectedDeviceId;
            _dashboardBuildValue.text = viewState.BuildReadinessSummary;
            _dashboardStreamingPresetValue.text = viewState.StreamingPresetSummary;
            _dashboardBuildOutputValue.text = string.IsNullOrWhiteSpace(viewState.BuildOutputPath) ? "-" : viewState.BuildOutputPath;
            _dashboardWarningValue.text = viewState.WarningSummary;

            RefreshActionRow(_dashboardStandbyActionRow);
            RefreshActionRow(_dashboardSessionActionRow);
            RefreshActionRow(_dashboardCompanionActionRow);

            var hint = RemoteControlWindowActionPolicy.BuildDashboardHint(viewState);
            _dashboardPrimaryAction = hint.PrimaryAction;
            _dashboardNextStepTitle.text = hint.Title;
            _dashboardNextStepSummary.text = hint.Summary;
            _dashboardPrimaryActionButton.text = ResolvePrimaryActionLabel(hint.PrimaryAction);
            _dashboardPrimaryActionButton.style.display = hint.PrimaryAction == RemoteControlWindowPrimaryAction.None
                ? DisplayStyle.None
                : DisplayStyle.Flex;
            ApplyActionTone(_dashboardPrimaryActionButton, ResolvePrimaryActionTone(hint.PrimaryAction));
            SetInteractiveButtonEnabled(_dashboardPrimaryActionButton, IsPrimaryActionEnabled(hint.PrimaryAction, viewState, buildDiagnostics));

            SetInteractiveButtonEnabled(_dashboardStartStandbyButton, host.State == HostRuntimeState.Stopped);
            SetInteractiveButtonEnabled(_dashboardStopStandbyButton, host.State != HostRuntimeState.Stopped);
            SetInteractiveButtonEnabled(_dashboardStartSessionButton, viewState.CanStartSelectedSession);
            SetInteractiveButtonEnabled(_dashboardStopSessionButton, host.State == HostRuntimeState.Streaming);
            SetInteractiveButtonEnabled(_dashboardBuildButton, buildDiagnostics != null && !IsBuildUiBusy(buildDiagnostics) && buildDiagnostics.CanBuild);
            SetInteractiveButtonEnabled(_dashboardInstallButton, buildDiagnostics != null && !IsBuildUiBusy(buildDiagnostics) && buildDiagnostics.CanInstall);
            SetInteractiveButtonEnabled(_dashboardRunButton, buildDiagnostics != null && !IsBuildUiBusy(buildDiagnostics) && buildDiagnostics.CanRun);
        }

        private void ExecutePrimaryAction(RemoteControlWindowPrimaryAction action)
        {
            switch (action)
            {
                case RemoteControlWindowPrimaryAction.StartStandby:
                    RemoteHostEditorBootstrap.EnsureStandby();
                    break;
                case RemoteControlWindowPrimaryAction.StopStandby:
                    RemoteHostEditorBootstrap.StopStandby();
                    break;
                case RemoteControlWindowPrimaryAction.StartSession:
                    RemoteHostEditorBootstrap.TryStartSession(_controller.SelectedDeviceId);
                    break;
                case RemoteControlWindowPrimaryAction.StopSession:
                    RemoteHostEditorBootstrap.StopSession();
                    break;
                case RemoteControlWindowPrimaryAction.DownloadDependencies:
                    RunBuildAction(AndroidCompanionBuildTools.DownloadCompanionDependencies);
                    break;
                case RemoteControlWindowPrimaryAction.AcceptSdkLicenses:
                    RunBuildAction(AndroidCompanionBuildTools.AcceptAndroidSdkLicenses);
                    break;
                case RemoteControlWindowPrimaryAction.BuildClientApk:
                    RunBuildAction(AndroidCompanionBuildTools.BuildDebugApk);
                    break;
                case RemoteControlWindowPrimaryAction.InstallApk:
                    RunBuildAction(AndroidCompanionBuildTools.InstallDebugApk);
                    break;
                case RemoteControlWindowPrimaryAction.RunApp:
                    RunBuildAction(AndroidCompanionBuildTools.RunApp);
                    break;
                default:
                    return;
            }

            RefreshUi();
        }

        private static string ResolvePrimaryActionLabel(RemoteControlWindowPrimaryAction action)
        {
            return action switch
            {
                RemoteControlWindowPrimaryAction.StartStandby => "Start Standby",
                RemoteControlWindowPrimaryAction.StopStandby => "Stop Standby",
                RemoteControlWindowPrimaryAction.StartSession => "Start Session",
                RemoteControlWindowPrimaryAction.StopSession => "Stop Session",
                RemoteControlWindowPrimaryAction.DownloadDependencies => "Download Dependencies",
                RemoteControlWindowPrimaryAction.AcceptSdkLicenses => "Accept SDK Licenses",
                RemoteControlWindowPrimaryAction.BuildClientApk => "Build Client APK",
                RemoteControlWindowPrimaryAction.InstallApk => "Install APK",
                RemoteControlWindowPrimaryAction.RunApp => "Run App",
                _ => "Next Action",
            };
        }

        private static UiStatusTone ResolvePrimaryActionTone(RemoteControlWindowPrimaryAction action)
        {
            return action switch
            {
                RemoteControlWindowPrimaryAction.StopSession => UiStatusTone.Failure,
                RemoteControlWindowPrimaryAction.BuildClientApk => UiStatusTone.Success,
                RemoteControlWindowPrimaryAction.InstallApk => UiStatusTone.Success,
                RemoteControlWindowPrimaryAction.RunApp => UiStatusTone.Running,
                RemoteControlWindowPrimaryAction.DownloadDependencies => UiStatusTone.Running,
                _ => UiStatusTone.Running,
            };
        }

        private static bool IsPrimaryActionEnabled(
            RemoteControlWindowPrimaryAction action,
            RemoteControlWindowViewState viewState,
            AndroidBuildDiagnosticsModel buildDiagnostics)
        {
            var busy = buildDiagnostics != null && IsBuildUiBusy(buildDiagnostics);
            return action switch
            {
                RemoteControlWindowPrimaryAction.StartStandby => viewState.HostState == HostRuntimeState.Stopped,
                RemoteControlWindowPrimaryAction.StopStandby => viewState.HostState != HostRuntimeState.Stopped,
                RemoteControlWindowPrimaryAction.StartSession => viewState.CanStartSelectedSession,
                RemoteControlWindowPrimaryAction.StopSession => viewState.HostState == HostRuntimeState.Streaming,
                RemoteControlWindowPrimaryAction.DownloadDependencies => buildDiagnostics != null && !busy,
                RemoteControlWindowPrimaryAction.AcceptSdkLicenses => buildDiagnostics != null && !busy && !buildDiagnostics.SdkLicenseReady,
                RemoteControlWindowPrimaryAction.BuildClientApk => buildDiagnostics != null && !busy && buildDiagnostics.CanBuild,
                RemoteControlWindowPrimaryAction.InstallApk => buildDiagnostics != null && !busy && buildDiagnostics.CanInstall,
                RemoteControlWindowPrimaryAction.RunApp => buildDiagnostics != null && !busy && buildDiagnostics.CanRun,
                _ => false,
            };
        }

        private static VisualElement CreateDashboardActionGroup(
            string title,
            string summary,
            out VisualElement actionRow)
        {
            var container = new VisualElement
            {
                style =
                {
                    marginBottom = 10f,
                },
            };
            var titleLabel = new Label(title)
            {
                style =
                {
                    unityFontStyleAndWeight = UnityEngine.FontStyle.Bold,
                    color = RemoteControlWindowChrome.TextPrimary,
                    marginBottom = 2f,
                },
            };
            var summaryLabel = new Label(summary)
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                    whiteSpace = WhiteSpace.Normal,
                    marginBottom = 6f,
                },
            };
            actionRow = new VisualElement();
            RefreshActionRow(actionRow);
            container.Add(titleLabel);
            container.Add(summaryLabel);
            container.Add(actionRow);
            return container;
        }

        private static void RefreshActionRow(VisualElement row)
        {
            if (row == null)
            {
                return;
            }

            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
        }

        private static void ApplyActionTone(Button button, UiStatusTone tone)
        {
            RemoteControlWindowChrome.UpdateActionButtonTone(button, tone);
        }
    }
}
