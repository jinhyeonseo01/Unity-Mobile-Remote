using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private void OnClientConnected(SignalingServer.ClientConnection client)
        {
            lock (_lifecycleGate)
            {
                EmitLog(
                    $"route_authenticated: clientId={client.clientId}, remote={client.remoteAddress}, " +
                    $"deviceId={client.deviceId ?? "-"}");
            }
        }

        private void OnClientDisconnected(SignalingServer.ClientConnection client)
        {
            lock (_lifecycleGate)
            {
                MarkClientRouteDisconnected(client.clientId, removeImmediately: false);

                var disconnectReason = string.IsNullOrWhiteSpace(client.lastCloseReason)
                    ? "unknown"
                    : client.lastCloseReason;
                EmitLog(
                    $"route_closed_authenticated: clientId={client.clientId}, remote={client.remoteAddress}, " +
                    $"reason={disconnectReason}");

                if (client.clientId == _activeClientId && ShouldStopSessionOnControllerDisconnect())
                {
                    ArmActiveControllerDisconnectGrace(client);
                }

                RaiseDevicesChanged();
            }
        }

        private void HandleHello(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            var previousScreenWidth = client.screenWidth;
            var previousScreenHeight = client.screenHeight;

            ApplyHelloToClientConnection(client, msg);
            client.lastHelloAtUtc = DateTime.UtcNow;
            client.lastHelloDisplaySignature = $"{client.screenWidth}x{client.screenHeight}";
            var reboundActiveRoute = HandlePotentialActiveControllerReconnect(client);
            UpsertDeviceFromClientConnection(client);
            reboundActiveRoute |= TryRecoverActiveControllerRouteFromHello(client);

            EmitLog(
                $"Device hello: deviceId={client.deviceId}, clientId={client.clientId}, name={client.displayName}, " +
                $"screen={client.screenWidth}x{client.screenHeight}");
            PruneSupersededConnectedRoutesForDevice(client.deviceId, client.clientId);
            PruneDisconnectedRoutesForDevice(client.deviceId, client.clientId);
            RaiseDevicesChanged();

            if (reboundActiveRoute)
            {
                RestartSessionNegotiationAfterRouteRebind(client, "hello_route_rebind");
            }

            ResolveDisplayChangeBaseline(previousScreenWidth, previousScreenHeight, out var baselineScreenWidth, out var baselineScreenHeight);
            var displayChangeDecision = EvaluateActiveSessionDisplayChangeTransition(
                client,
                baselineScreenWidth,
                baselineScreenHeight);
            if (displayChangeDecision.HandlingMode == DisplayChangeHandlingMode.DynamicReconfigure)
            {
                QueueDeferredDynamicVideoReconfigure(
                    client.deviceId,
                    client.clientId,
                    baselineScreenWidth,
                    baselineScreenHeight,
                    client.screenWidth,
                    client.screenHeight,
                    displayChangeDecision.Reason ?? RestartReasonDisplayChange);
                return;
            }

            if (displayChangeDecision.HandlingMode == DisplayChangeHandlingMode.RestartLastResort)
            {
                EmitLog(
                    $"display_change_detected: device={client.deviceId}, route={client.clientId}, " +
                    $"from={baselineScreenWidth}x{baselineScreenHeight}, to={client.screenWidth}x{client.screenHeight}");
                EmitLog(
                    $"orientation_dynamic_reconfigure_fallback_restart: device={client.deviceId}, route={client.clientId}, " +
                    $"from={baselineScreenWidth}x{baselineScreenHeight}, to={client.screenWidth}x{client.screenHeight}, " +
                    $"reason={displayChangeDecision.Reason ?? "display_change"}.");
                EmitLog(
                    $"Active device display changed: {baselineScreenWidth}x{baselineScreenHeight} -> " +
                    $"{client.screenWidth}x{client.screenHeight}. Restarting session for updated auto resolution.");
                QueueDeferredSessionRestart(
                    client.deviceId,
                    client.clientId,
                    RestartReasonDisplayChange,
                    debounceSeconds: DisplayChangeRestartDebounceSeconds);
            }
        }

        private void ResolveDisplayChangeBaseline(int previousScreenWidth, int previousScreenHeight, out int baselineScreenWidth, out int baselineScreenHeight)
        {
            _sessionRouteCoordinator.ResolveDisplayChangeBaseline(
                previousScreenWidth,
                previousScreenHeight,
                _activeSessionScreenWidth,
                _activeSessionScreenHeight,
                out baselineScreenWidth,
                out baselineScreenHeight);
        }

        private void ApplyHelloToClientConnection(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            client.deviceId = string.IsNullOrWhiteSpace(msg.deviceId) ? client.clientId : msg.deviceId;
            client.displayName = string.IsNullOrWhiteSpace(msg.displayName) ? client.remoteAddress : msg.displayName;
            client.platform = msg.platform;
            client.appVersion = msg.appVersion;
            client.supportsTouch = msg.supportsTouch;
            client.supportsSensors = msg.supportsSensors;
            client.screenWidth = Math.Max(0, msg.screenWidth);
            client.screenHeight = Math.Max(0, msg.screenHeight);
        }

        private DisplayChangeDecision EvaluateActiveSessionDisplayChangeTransition(SignalingServer.ClientConnection client, int previousScreenWidth, int previousScreenHeight)
        {
            return _sessionRouteCoordinator.EvaluateDisplayChangeTransition(
                client,
                _activeClientId,
                _webrtcSession != null,
                Application.isPlaying,
                _settings != null ? _settings.resolutionMode : VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth,
                previousScreenHeight,
                DisplayChangeRestartAreaDeltaThreshold,
                _pendingForcedSessionRestart &&
                    string.Equals(_pendingRestartReason, RestartReasonDisplayChange, StringComparison.OrdinalIgnoreCase),
                _webrtcSession != null && _webrtcSession.IsConnected);
        }

        private void QueueDeferredDynamicVideoReconfigure(
            string deviceId,
            string clientId,
            int baselineScreenWidth,
            int baselineScreenHeight,
            int screenWidth,
            int screenHeight,
            string reason)
        {
            if (string.IsNullOrWhiteSpace(deviceId) ||
                string.IsNullOrWhiteSpace(clientId) ||
                baselineScreenWidth <= 0 ||
                baselineScreenHeight <= 0 ||
                screenWidth <= 0 ||
                screenHeight <= 0)
            {
                return;
            }

            var normalizedReason = string.IsNullOrWhiteSpace(reason)
                ? RestartReasonDisplayChange
                : reason.Trim();
            var isSameRoutePending =
                _pendingDynamicVideoReconfigure &&
                string.Equals(deviceId, _pendingDynamicReconfigureDeviceId, StringComparison.Ordinal) &&
                string.Equals(clientId, _pendingDynamicReconfigureClientId, StringComparison.Ordinal);
            if (isSameRoutePending)
            {
                EmitLog(
                    $"display_change_suppressed_flap: device={deviceId}, route={clientId}, " +
                    $"from={_pendingDynamicReconfigureBaselineScreenWidth}x{_pendingDynamicReconfigureBaselineScreenHeight}, " +
                    $"pending={_pendingDynamicReconfigureScreenWidth}x{_pendingDynamicReconfigureScreenHeight}, " +
                    $"latest={screenWidth}x{screenHeight}, reason={normalizedReason}.");
            }
            else
            {
                EmitLog(
                    $"display_change_detected: device={deviceId}, route={clientId}, " +
                    $"from={baselineScreenWidth}x{baselineScreenHeight}, to={screenWidth}x{screenHeight}");
            }

            _pendingDynamicVideoReconfigure = true;
            _pendingDynamicReconfigureDeviceId = deviceId;
            _pendingDynamicReconfigureClientId = clientId;
            _pendingDynamicReconfigureScreenWidth = screenWidth;
            _pendingDynamicReconfigureScreenHeight = screenHeight;
            _pendingDynamicReconfigureBaselineScreenWidth = isSameRoutePending
                ? _pendingDynamicReconfigureBaselineScreenWidth
                : baselineScreenWidth;
            _pendingDynamicReconfigureBaselineScreenHeight = isSameRoutePending
                ? _pendingDynamicReconfigureBaselineScreenHeight
                : baselineScreenHeight;
            _pendingDynamicReconfigureReason = normalizedReason;
            _pendingDynamicReconfigureNotBeforeUtc = DateTime.UtcNow.AddSeconds(DynamicReconfigureDisplaySettleSeconds);
        }

        private void ArmActiveControllerDisconnectGrace(SignalingServer.ClientConnection client)
        {
            _pendingActiveControllerDisconnectClientId = client.clientId;
            _pendingActiveControllerDisconnectDeviceId = string.IsNullOrWhiteSpace(client.deviceId)
                ? _activeDeviceId
                : client.deviceId;
            _pendingActiveControllerDisconnectAtUtc = DateTime.UtcNow;
            TrackPipelineEvent(HostSessionPipelineEvent.ControllerDisconnected, $"route={client.clientId}");

            ReportFault(
                RemoteHostFaultCode.ActiveControllerDisconnected,
                RemoteHostFaultSeverity.Warning,
                $"Active controller disconnected. Waiting {ActiveControllerDisconnectGraceSeconds:0.0}s for reconnect before stopping session.",
                context: $"clientId={client.clientId}");
        }
    }
}
