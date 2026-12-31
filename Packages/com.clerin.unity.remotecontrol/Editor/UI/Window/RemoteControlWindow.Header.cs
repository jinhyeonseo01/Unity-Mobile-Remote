using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private Label _headerMetaLabel;
        private Label _hostBadge;
        private Label _playModeBadge;
        private Label _deviceBadge;
        private Label _buildBadge;

        private void BuildHeaderChrome(VisualElement parent)
        {
            var card = RemoteControlWindowChrome.CreateSectionCard(
                "Unity Remote Control",
                "Keep the normal path obvious. Advanced setup and diagnostics stay behind their own tabs and foldouts.",
                out _,
                out _);
            card.style.marginBottom = 8f;

            var badgeRow = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    marginBottom = 6f,
                },
            };
            _hostBadge = RemoteControlWindowChrome.CreateStatusBadge("Host", UiStatusTone.Neutral);
            _playModeBadge = RemoteControlWindowChrome.CreateStatusBadge("Mode", UiStatusTone.Neutral);
            _deviceBadge = RemoteControlWindowChrome.CreateStatusBadge("Device", UiStatusTone.Neutral);
            _buildBadge = RemoteControlWindowChrome.CreateStatusBadge("Build", UiStatusTone.Neutral);
            badgeRow.Add(_hostBadge);
            badgeRow.Add(_playModeBadge);
            badgeRow.Add(_deviceBadge);
            badgeRow.Add(_buildBadge);
            card.Add(badgeRow);

            _headerMetaLabel = new Label
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                    whiteSpace = WhiteSpace.Normal,
                },
            };
            card.Add(_headerMetaLabel);
            parent.Add(card);
        }

        private void RefreshHeaderChrome(RemoteControlWindowViewState viewState)
        {
            var host = RemoteHostEditorBootstrap.Host;
            var telemetry = host.CurrentSteadyStateTelemetry;
            var latencyMs = telemetry.ControlLatencyMs;
            var displayFrameAgeMs = telemetry.DisplayFrameAgeMs;
            var latencyText = double.IsNaN(latencyMs) ? "-" : $"{latencyMs:F1} ms";
            var displayFrameAgeText = double.IsNaN(displayFrameAgeMs) ? "-" : $"{displayFrameAgeMs:F1} ms";
            var mobileRxText = FormatMobileRxMetric(telemetry.SenderBitrateKbps, telemetry.SenderFps);
            var buildSummary = viewState.BuildDiagnostics?.CanRunCurrentBuild == true
                ? "Ready"
                : viewState.BuildDiagnostics?.CanRunInstalledApp == true
                    ? "Installed App Only"
                    : "Attention";
            UpdateBadge(_hostBadge, $"Host: {host.State}", ResolveHostStateTone(host.State));
            UpdateBadge(_playModeBadge, viewState.IsPlaying ? "Play Mode" : "Edit Mode", viewState.IsPlaying ? UiStatusTone.Running : UiStatusTone.Neutral);
            UpdateBadge(_deviceBadge, $"Device: {viewState.SelectedDeviceId}", string.IsNullOrWhiteSpace(_controller.SelectedDeviceId) ? UiStatusTone.Neutral : UiStatusTone.Success);
            UpdateBadge(_buildBadge, $"Build: {buildSummary}", viewState.BuildReadinessTone);

            if (_headerMetaLabel != null)
            {
                _headerMetaLabel.text =
                    $"Standby Port {host.ActiveStandbyPort}  |  Display Age {displayFrameAgeText}  |  Control Latency {latencyText}  |  Mobile RX {mobileRxText}  |  Devices {viewState.ConnectedDeviceSummary}";
            }
        }

        private static void UpdateBadge(Label badge, string text, UiStatusTone tone)
        {
            if (badge == null)
            {
                return;
            }

            badge.text = text;
            badge.style.backgroundColor = RemoteControlWindowChrome.PanelBackgroundMuted;
            badge.style.borderLeftColor = RemoteControlWindowChrome.ResolveToneBorderColor(tone);
            badge.style.borderRightColor = RemoteControlWindowChrome.ResolveToneBorderColor(tone);
            badge.style.borderTopColor = RemoteControlWindowChrome.ResolveToneBorderColor(tone);
            badge.style.borderBottomColor = RemoteControlWindowChrome.ResolveToneBorderColor(tone);
            badge.style.color = RemoteControlWindowChrome.ResolveToneTextColor(tone);
        }
    }
}
