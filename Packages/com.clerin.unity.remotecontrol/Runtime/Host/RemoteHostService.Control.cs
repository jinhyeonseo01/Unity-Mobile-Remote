using System;
using System.Net.WebSockets;
using System.Threading.Tasks;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private void OnControlMessageReceived(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (msg == null || string.IsNullOrWhiteSpace(msg.type))
            {
                ReportFault(
                    RemoteHostFaultCode.ControlMessageHandlingFailed,
                    RemoteHostFaultSeverity.Info,
                    "Ignored empty or invalid control message.",
                    context: $"clientId={client?.clientId}");
                return;
            }

            lock (_lifecycleGate)
            {
                client.lastSeenUtc = DateTime.UtcNow;

                try
                {
                    if (!_controlMessageRouter.TryRoute(client, msg))
                    {
                        ReportFault(
                            RemoteHostFaultCode.UnknownControlMessage,
                            RemoteHostFaultSeverity.Info,
                            "Received unsupported control message type.",
                            context: $"type={msg.type}; clientId={client.clientId}");
                    }
                }
                catch (Exception ex)
                {
                    ReportFault(
                        RemoteHostFaultCode.ControlMessageHandlingFailed,
                        RemoteHostFaultSeverity.Error,
                        "Unhandled exception while processing control message.",
                        ex,
                        context: $"type={msg.type}; clientId={client.clientId}");
                }
            }
        }

        private bool HandlePotentialActiveControllerReconnect(SignalingServer.ClientConnection client)
        {
            if (client == null || string.IsNullOrWhiteSpace(_pendingActiveControllerDisconnectClientId))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(client.deviceId) ||
                !string.Equals(client.deviceId, _pendingActiveControllerDisconnectDeviceId, StringComparison.Ordinal))
            {
                return false;
            }

            var rebound = false;
            if (!string.Equals(_activeClientId, client.clientId, StringComparison.Ordinal))
            {
                EmitLog($"Active controller reconnected on a new route. Rebinding {_activeClientId} -> {client.clientId}.");
                _activeClientId = client.clientId;
                rebound = true;
            }

            EmitLog($"Active controller reconnect recovered within grace window ({client.deviceId}).");
            TrackPipelineEvent(HostSessionPipelineEvent.ControllerRebound, $"route={client.clientId}");
            TrackPipelineEvent(HostSessionPipelineEvent.SessionStarted, "controller_reconnect_recovered");
            ClearPendingActiveControllerDisconnect();
            return rebound;
        }

        private bool TryRecoverActiveControllerRouteFromHello(SignalingServer.ClientConnection client)
        {
            if (client == null || _webrtcSession == null)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(_activeDeviceId) ||
                string.IsNullOrWhiteSpace(client.deviceId) ||
                !string.Equals(_activeDeviceId, client.deviceId, StringComparison.Ordinal))
            {
                return false;
            }

            if (string.Equals(_activeClientId, client.clientId, StringComparison.Ordinal))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(_pendingActiveControllerDisconnectClientId))
            {
                return false;
            }

            if (_signalingServer != null && _signalingServer.IsClientConnected(_activeClientId))
            {
                return false;
            }

            EmitLog($"Recovering active controller route on hello {_activeClientId} -> {client.clientId}.");
            _activeClientId = client.clientId;
            TrackPipelineEvent(HostSessionPipelineEvent.ControllerRebound, $"hello_route={client.clientId}");
            TrackPipelineEvent(HostSessionPipelineEvent.SessionStarted, "hello_route_recovered");
            return true;
        }

        private void RestartSessionNegotiationAfterRouteRebind(SignalingServer.ClientConnection client, string reason)
        {
            if (client == null || _webrtcSession == null)
            {
                return;
            }

            if (_webrtcSession.IsConnected)
            {
                EmitLog($"Active route changed to {client.clientId} ({reason}); keeping current WebRTC session.");
                return;
            }

            EmitLog($"Active route changed. Restarting session on {client.clientId} ({reason}).");
            TrackPipelineEvent(HostSessionPipelineEvent.RecoveringStarted, reason);
            QueueDeferredSessionRestart(client.deviceId, client.clientId, reason);
        }

        private bool TryRebindActiveControllerForSessionMessage(SignalingServer.ClientConnection client, ControlMessage msg, string messageType)
        {
            if (client == null || msg == null || _webrtcSession == null)
            {
                return false;
            }

            if (string.Equals(client.clientId, _activeClientId, StringComparison.Ordinal))
            {
                return true;
            }

            if (!IsMessageForActiveSession(msg))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(_activeDeviceId) ||
                string.IsNullOrWhiteSpace(client.deviceId) ||
                !string.Equals(client.deviceId, _activeDeviceId, StringComparison.Ordinal))
            {
                return false;
            }

            EmitLog($"Rebinding active route from session message({messageType}) {_activeClientId} -> {client.clientId}.");
            _activeClientId = client.clientId;
            return true;
        }

        private void HandlePing(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            var receiveTimestampMs = UtcNowUnixMs();
            TrySendControlMessage(client.clientId, new ControlMessage
            {
                type = "pong",
                pingId = msg.pingId,
                hostTimestampMs = msg.hostTimestampMs,
                clientReceiveTimestampMs = receiveTimestampMs,
                clientSendTimestampMs = UtcNowUnixMs(),
            },
            RemoteHostFaultCode.ControlMessageHandlingFailed,
            RemoteHostFaultSeverity.Info,
            "Failed to send pong response.",
            context: $"clientId={client.clientId}; pingId={msg.pingId}");
        }

        private void HandleHeartbeat(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (client == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(msg.deviceId))
            {
                client.deviceId = msg.deviceId;
            }

            if (!string.IsNullOrWhiteSpace(msg.displayName))
            {
                client.displayName = msg.displayName;
            }

            client.lastSeenUtc = DateTime.UtcNow;
            if (_devices.TryGetValue(client.clientId, out var device) && device != null)
            {
                device.connected = true;
                device.lastSeenUtc = client.lastSeenUtc;
                if (!string.IsNullOrWhiteSpace(client.deviceId))
                {
                    device.deviceId = client.deviceId;
                }
            }

            var signalingServer = _signalingServer;
            if (signalingServer == null)
            {
                return;
            }

            var heartbeatAck = new ControlMessage
            {
                type = "heartbeat_ack",
                hostState = ResolveHostState(),
                sessionId = _activeSessionId,
                pairingToken = ResolvePairingTokenForClient(),
            };

            _ = Task.Run(async () =>
            {
                try
                {
                    await signalingServer.SendAsync(client.clientId, heartbeatAck);
                }
                catch
                {
                    // Heartbeat ack send failures are transient and recovered by next cycle.
                }
            });
        }

        private void HandleClientDisconnect(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (client == null || _signalingServer == null)
            {
                return;
            }

            var reason = string.IsNullOrWhiteSpace(msg?.error) ? "client_shutdown" : msg.error.Trim();
            EmitLog($"Client requested disconnect: clientId={client.clientId}, reason={reason}");
            if (MarkClientRouteDisconnected(client.clientId, removeImmediately: true))
            {
                EmitLog($"Client route removed immediately: clientId={client.clientId}");
                RaiseDevicesChanged();
            }

            _ = _signalingServer.DisconnectAsync(client.clientId, WebSocketCloseStatus.NormalClosure, $"client_disconnect:{reason}");
        }

        private void HandleStopSessionControlMessage(SignalingServer.ClientConnection client, ControlMessage _)
        {
            if (client != null && string.Equals(client.clientId, _activeClientId, StringComparison.Ordinal))
            {
                QueueDeferredSessionStop(notifyPeers: false, "remote_stop_session");
            }
        }

        private bool MarkClientRouteDisconnected(string clientId, bool removeImmediately)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return false;
            }

            if (!_devices.TryGetValue(clientId, out var device) || device == null)
            {
                return false;
            }

            if (removeImmediately)
            {
                return _devices.Remove(clientId);
            }

            var wasConnected = device.connected;
            device.connected = false;
            device.lastSeenUtc = DateTime.UtcNow;
            return wasConnected;
        }

        private void HandlePong(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (!IsActiveController(client) || string.IsNullOrWhiteSpace(msg.pingId))
            {
                return;
            }

            if (!string.Equals(msg.sessionId, _activeSessionId, StringComparison.Ordinal))
            {
                EmitLog(
                    $"Ignored stale pong: pingId={msg.pingId}, sessionId={msg.sessionId ?? "-"}, " +
                    $"activeSessionId={_activeSessionId ?? "-"}.");
                return;
            }

            if (msg.clientDecodeTimestampMs > 0)
            {
                _latestClientDecodeTimestampMs = msg.clientDecodeTimestampMs;
                EmitSessionBootstrapMilestoneOnce(ref _sessionBootstrapFirstFrameDecodedLogged, "first_frame_decoded");
            }

            if (msg.clientRenderTimestampMs > 0)
            {
                _latestClientRenderTimestampMs = msg.clientRenderTimestampMs;
                EmitSessionBootstrapMilestoneOnce(ref _sessionBootstrapFirstFrameRenderedLogged, "first_frame_rendered");
                EmitSessionBootstrapMilestoneOnce(ref _sessionBootstrapFirstFrameReadyLogged, "first_frame_ready");
            }

            TryConfirmPendingDynamicReconfigureValidation(msg);

            var hostReceiveTimestampMs = UtcNowUnixMs();
            _latencyEstimator.TryResolveTrackedPing(msg.pingId, out var trackedHostSendTimestampMs);

            var hostSendTimestampMs = msg.hostTimestampMs > 0 ? msg.hostTimestampMs : trackedHostSendTimestampMs;
            if (_latencyEstimator.TryRecordPong(
                hostSendTimestampMs,
                hostReceiveTimestampMs,
                msg,
                ResolveLatencyWindowMs(),
                ResolveMaxReasonableLatencyMs(),
                ResolveClockOffsetSmoothing(),
                out var updatedAverageLatencyMs))
            {
                _steadyStateTelemetryTracker.UpdateControlLatency(updatedAverageLatencyMs);
            }

            if (_displayFrameAgeEstimator.TryRecordPong(
                    hostReceiveTimestampMs,
                    msg,
                    _latencyEstimator,
                    ResolveLatencyWindowMs(),
                    ResolveMaxReasonableLatencyMs(),
                    out var updatedAverageFrameAgeMs))
            {
                _steadyStateTelemetryTracker.UpdateDisplayFrameAge(updatedAverageFrameAgeMs);
            }
        }

        private void HandleAnswer(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (!IsMessageForActiveSession(msg) || string.IsNullOrWhiteSpace(msg.sdp))
            {
                return;
            }

            if (!IsActiveController(client) && !TryRebindActiveControllerForSessionMessage(client, msg, "answer"))
            {
                EmitLog(
                    $"Ignored answer from non-active route: clientId={client.clientId}, activeClientId={_activeClientId}, " +
                    $"sessionId={msg.sessionId}, activeSessionId={_activeSessionId}, deviceId={client.deviceId}, activeDeviceId={_activeDeviceId}");
                return;
            }

            if (!IsPairingTokenValid(msg))
            {
                SendInvalidPairingToken(client.clientId);
                return;
            }

            _webrtcSession?.ApplyRemoteSdp("answer", msg.sdp);
        }

        private void HandleIceCandidate(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (!IsMessageForActiveSession(msg))
            {
                return;
            }

            if (!IsActiveController(client) && !TryRebindActiveControllerForSessionMessage(client, msg, "ice_candidate"))
            {
                return;
            }

            if (!IsPairingTokenValid(msg))
            {
                SendInvalidPairingToken(client.clientId);
                return;
            }

            _webrtcSession?.AddRemoteIceCandidate(msg.candidate, msg.sdpMid, msg.sdpMLineIndex);
        }

        private void HandleTelemetryEvent(SignalingServer.ClientConnection client, ControlMessage msg)
        {
            if (!IsMessageForActiveSession(msg))
            {
                return;
            }

            if (!IsActiveController(client) && !TryRebindActiveControllerForSessionMessage(client, msg, "telemetry_event"))
            {
                return;
            }

            if (!IsPairingTokenValid(msg))
            {
                SendInvalidPairingToken(client.clientId);
                return;
            }

            var telemetryType = string.IsNullOrWhiteSpace(msg.telemetryType) ? "unknown" : msg.telemetryType.Trim();
            var telemetryPayload = string.IsNullOrWhiteSpace(msg.telemetryPayload) ? string.Empty : msg.telemetryPayload.Trim();
            _steadyStateTelemetryTracker.ApplyCompanionTelemetry(telemetryType, telemetryPayload);
            var message = string.IsNullOrEmpty(telemetryPayload)
                ? $"CompanionTelemetry: {telemetryType}"
                : $"CompanionTelemetry: {telemetryType}:{telemetryPayload}";
            EmitLog(message);
        }

        private bool IsActiveController(SignalingServer.ClientConnection client)
        {
            return client.clientId == _activeClientId && _webrtcSession != null;
        }

        private bool IsMessageForActiveSession(ControlMessage msg)
        {
            return !string.IsNullOrWhiteSpace(_activeSessionId) &&
                   string.Equals(msg.sessionId, _activeSessionId, StringComparison.Ordinal);
        }

        private void SendInvalidPairingToken(string clientId)
        {
            TrySendControlMessage(clientId, new ControlMessage
            {
                type = "error",
                error = "invalid_pairing_token",
            },
            RemoteHostFaultCode.ControlMessageHandlingFailed,
            RemoteHostFaultSeverity.Warning,
            "Failed to send invalid pairing token response.",
            context: $"clientId={clientId}");
        }

        private string ResolvePairingTokenForClient()
        {
            return _settings != null && _settings.enablePairingToken ? _settings.pairingToken : string.Empty;
        }

        private bool IsPairingTokenValid(ControlMessage message)
        {
            if (_settings == null || !_settings.enablePairingToken)
            {
                return true;
            }

            return string.Equals(message.pairingToken, _settings.pairingToken, StringComparison.Ordinal);
        }

        private bool TrySendControlMessage(
            string clientId,
            ControlMessage message,
            RemoteHostFaultCode faultCode,
            RemoteHostFaultSeverity faultSeverity,
            string faultMessage,
            string context = null)
        {
            if (_signalingServer == null || string.IsNullOrWhiteSpace(clientId) || message == null)
            {
                return false;
            }

            if (!_signalingServer.IsClientConnected(clientId))
            {
                ReportFault(
                    faultCode,
                    faultSeverity,
                    faultMessage,
                    context: $"clientId={clientId};type={message.type};reason=client_not_connected;{context}");
                return false;
            }

            try
            {
                var signalingServer = _signalingServer;
                if (signalingServer == null)
                {
                    return false;
                }

                signalingServer.SendAsync(clientId, message).GetAwaiter().GetResult();
                return true;
            }
            catch (Exception ex)
            {
                ReportFault(faultCode, faultSeverity, faultMessage, ex, context);
                return false;
            }
        }

        private bool TryBroadcastControlMessage(
            ControlMessage message,
            RemoteHostFaultCode faultCode,
            RemoteHostFaultSeverity faultSeverity,
            string faultMessage,
            string context = null)
        {
            if (_signalingServer == null || message == null)
            {
                return false;
            }

            try
            {
                var signalingServer = _signalingServer;
                if (signalingServer == null)
                {
                    return false;
                }

                signalingServer.BroadcastAsync(message).GetAwaiter().GetResult();
                return true;
            }
            catch (Exception ex)
            {
                ReportFault(faultCode, faultSeverity, faultMessage, ex, context);
                return false;
            }
        }
    }
}
