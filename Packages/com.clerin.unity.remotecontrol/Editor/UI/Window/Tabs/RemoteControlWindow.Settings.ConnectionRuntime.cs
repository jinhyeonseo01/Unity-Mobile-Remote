using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private IntegerField _settingsStandbyPortField;
        private Toggle _settingsAutoStartOnPlayField;
        private Toggle _settingsEnableDiscoveryField;
        private Toggle _settingsAllowManualHostField;
        private Toggle _settingsRequirePairingField;
        private TextField _settingsPairingTokenField;

        private Toggle _settingsUseCustomIceField;
        private VisualElement _settingsCustomIceContainer;
        private TextField _settingsStunField;
        private TextField _settingsTurnField;
        private TextField _settingsTurnUserField;
        private TextField _settingsTurnCredentialField;

        private IntegerField _settingsHeartbeatTimeoutField;
        private IntegerField _settingsHeartbeatSweepField;
        private IntegerField _settingsPingIntervalField;
        private IntegerField _settingsMaxQueuedTouchesField;
        private IntegerField _settingsLatencyWindowField;
        private IntegerField _settingsPendingPingExpireField;
        private IntegerField _settingsMaxPendingPingsField;
        private IntegerField _settingsFindPortOffsetField;
        private IntegerField _settingsMaxReasonableLatencyField;
        private FloatField _settingsClockOffsetSmoothingField;
        private Toggle _settingsStopOnWebRtcFaultField;
        private Toggle _settingsStopOnDisconnectField;
        private Toggle _settingsStopOnHeartbeatTimeoutField;

        private void BuildConnectionSecuritySection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Connection",
                "Routine setup only. Advanced networking details stay below Advanced.",
                out _,
                out _);
            _settingsStandbyPortField = CreateRuntimeIntField("Standby Port", nameof(RemoteHostSettings.standbyPort));
            _settingsAutoStartOnPlayField = CreateRuntimeToggle("Auto Start Stream On Play", nameof(RemoteHostSettings.autoStartStreamOnPlay));
            _settingsEnableDiscoveryField = CreateRuntimeToggle("Enable Host Discovery", nameof(RemoteHostSettings.enableMdnsDiscovery));
            _settingsAllowManualHostField = CreateRuntimeToggle("Allow Manual Host Address", nameof(RemoteHostSettings.enableManualIpFallback));
            _settingsRequirePairingField = CreateRuntimeToggle("Require Pairing Token", nameof(RemoteHostSettings.enablePairingToken));
            _settingsPairingTokenField = CreateRuntimeTextField("Pairing Token", nameof(RemoteHostSettings.pairingToken));
            section.Add(_settingsStandbyPortField);
            section.Add(_settingsAutoStartOnPlayField);
            section.Add(_settingsEnableDiscoveryField);
            section.Add(_settingsAllowManualHostField);
            section.Add(_settingsRequirePairingField);
            section.Add(_settingsPairingTokenField);
            parent.Add(section);
        }

        private void RefreshConnectionSecuritySection()
        {
            if (_settingsStandbyPortField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedSettings.Update();
            _settingsStandbyPortField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.standbyPort)).intValue);
            _settingsAutoStartOnPlayField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.autoStartStreamOnPlay)).boolValue);
            _settingsEnableDiscoveryField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.enableMdnsDiscovery)).boolValue);
            _settingsAllowManualHostField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.enableManualIpFallback)).boolValue);
            var pairingEnabled = FindProperty(nameof(RemoteHostSettings.enablePairingToken)).boolValue;
            _settingsRequirePairingField.SetValueWithoutNotify(pairingEnabled);
            _settingsPairingTokenField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.pairingToken)).stringValue ?? string.Empty);
            _settingsPairingTokenField.style.display = pairingEnabled ? DisplayStyle.Flex : DisplayStyle.None;
            _settingsPairingTokenField.SetEnabled(pairingEnabled);
            _suppressSettingsCallbacks = false;
        }

        private void BuildAdvancedNetworkSection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Advanced Network",
                "Only override ICE infrastructure when default discovery or NAT behavior is insufficient.",
                out _,
                out _);
            _settingsUseCustomIceField = CreateRuntimeToggle("Use Custom ICE Servers", nameof(RemoteHostSettings.useCustomIceServers));
            section.Add(_settingsUseCustomIceField);

            _settingsCustomIceContainer = new VisualElement();
            _settingsStunField = CreateRuntimeTextField("STUN URL", nameof(RemoteHostSettings.stunUrl));
            _settingsTurnField = CreateRuntimeTextField("TURN URL", nameof(RemoteHostSettings.turnUrl));
            _settingsTurnUserField = CreateRuntimeTextField("TURN Username", nameof(RemoteHostSettings.turnUsername));
            _settingsTurnCredentialField = CreateRuntimeTextField("TURN Credential", nameof(RemoteHostSettings.turnCredential));
            _settingsCustomIceContainer.Add(_settingsStunField);
            _settingsCustomIceContainer.Add(_settingsTurnField);
            _settingsCustomIceContainer.Add(_settingsTurnUserField);
            _settingsCustomIceContainer.Add(_settingsTurnCredentialField);
            section.Add(_settingsCustomIceContainer);
            parent.Add(section);
        }

        private void RefreshAdvancedNetworkSection()
        {
            if (_settingsUseCustomIceField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedSettings.Update();
            var customIce = FindProperty(nameof(RemoteHostSettings.useCustomIceServers)).boolValue;
            _settingsUseCustomIceField.SetValueWithoutNotify(customIce);
            _settingsStunField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.stunUrl)).stringValue ?? string.Empty);
            _settingsTurnField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.turnUrl)).stringValue ?? string.Empty);
            _settingsTurnUserField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.turnUsername)).stringValue ?? string.Empty);
            _settingsTurnCredentialField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.turnCredential)).stringValue ?? string.Empty);
            _settingsCustomIceContainer.style.display = customIce ? DisplayStyle.Flex : DisplayStyle.None;
            _suppressSettingsCallbacks = false;
        }

        private void BuildAdvancedRuntimeRecoverySection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Advanced Runtime & Recovery",
                "These values are intentionally hidden from the default setup path because they affect recovery behavior and telemetry smoothing.",
                out _,
                out _);
            _settingsHeartbeatTimeoutField = CreateRuntimeIntField("Heartbeat Timeout (sec)", nameof(RemoteHostSettings.heartbeatTimeoutSeconds));
            _settingsHeartbeatSweepField = CreateRuntimeIntField("Heartbeat Sweep Interval (sec)", nameof(RemoteHostSettings.heartbeatSweepIntervalSeconds));
            _settingsPingIntervalField = CreateRuntimeIntField("Ping Interval (sec)", nameof(RemoteHostSettings.pingIntervalSeconds));
            _settingsMaxQueuedTouchesField = CreateRuntimeIntField("Max Queued Touch Batches", nameof(RemoteHostSettings.maxQueuedTouchBatches));
            _settingsLatencyWindowField = CreateRuntimeIntField("Latency Avg Window (ms)", nameof(RemoteHostSettings.latencyAverageWindowMs));
            _settingsPendingPingExpireField = CreateRuntimeIntField("Pending Ping Expire (ms)", nameof(RemoteHostSettings.pendingPingExpireMs));
            _settingsMaxPendingPingsField = CreateRuntimeIntField("Max Pending Pings", nameof(RemoteHostSettings.maxPendingPings));
            _settingsFindPortOffsetField = CreateRuntimeIntField("Find Port Offset", nameof(RemoteHostSettings.discoveryPortOffset));
            _settingsMaxReasonableLatencyField = CreateRuntimeIntField("Max Reasonable Latency (ms)", nameof(RemoteHostSettings.maxReasonableLatencyMs));
            _settingsClockOffsetSmoothingField = CreateRuntimeFloatField("Clock Offset Smoothing", nameof(RemoteHostSettings.clockOffsetSmoothing));
            _settingsStopOnWebRtcFaultField = CreateRuntimeToggle("Stop Session On WebRTC Fault", nameof(RemoteHostSettings.stopSessionOnWebRtcFault));
            _settingsStopOnDisconnectField = CreateRuntimeToggle("Stop Session On Controller Disconnect", nameof(RemoteHostSettings.stopSessionOnControllerDisconnect));
            _settingsStopOnHeartbeatTimeoutField = CreateRuntimeToggle("Stop Session On Heartbeat Timeout", nameof(RemoteHostSettings.stopSessionOnControllerHeartbeatTimeout));

            section.Add(_settingsHeartbeatTimeoutField);
            section.Add(_settingsHeartbeatSweepField);
            section.Add(_settingsPingIntervalField);
            section.Add(_settingsMaxQueuedTouchesField);
            section.Add(_settingsLatencyWindowField);
            section.Add(_settingsPendingPingExpireField);
            section.Add(_settingsMaxPendingPingsField);
            section.Add(_settingsFindPortOffsetField);
            section.Add(_settingsMaxReasonableLatencyField);
            section.Add(_settingsClockOffsetSmoothingField);
            section.Add(_settingsStopOnWebRtcFaultField);
            section.Add(_settingsStopOnDisconnectField);
            section.Add(_settingsStopOnHeartbeatTimeoutField);
            parent.Add(section);
        }

        private void RefreshAdvancedRuntimeRecoverySection()
        {
            if (_settingsHeartbeatTimeoutField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedSettings.Update();
            _settingsHeartbeatTimeoutField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.heartbeatTimeoutSeconds)).intValue);
            _settingsHeartbeatSweepField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.heartbeatSweepIntervalSeconds)).intValue);
            _settingsPingIntervalField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.pingIntervalSeconds)).intValue);
            _settingsMaxQueuedTouchesField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.maxQueuedTouchBatches)).intValue);
            _settingsLatencyWindowField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.latencyAverageWindowMs)).intValue);
            _settingsPendingPingExpireField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.pendingPingExpireMs)).intValue);
            _settingsMaxPendingPingsField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.maxPendingPings)).intValue);
            _settingsFindPortOffsetField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.discoveryPortOffset)).intValue);
            _settingsMaxReasonableLatencyField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.maxReasonableLatencyMs)).intValue);
            _settingsClockOffsetSmoothingField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.clockOffsetSmoothing)).floatValue);
            _settingsStopOnWebRtcFaultField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.stopSessionOnWebRtcFault)).boolValue);
            _settingsStopOnDisconnectField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.stopSessionOnControllerDisconnect)).boolValue);
            _settingsStopOnHeartbeatTimeoutField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.stopSessionOnControllerHeartbeatTimeout)).boolValue);
            _suppressSettingsCallbacks = false;
        }
    }
}
