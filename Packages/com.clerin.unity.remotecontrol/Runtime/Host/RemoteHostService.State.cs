using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private string ResolveHostState()
        {
            return State switch
            {
                HostRuntimeState.Standby => "standby",
                HostRuntimeState.Streaming => "streaming",
                _ => "stopped",
            };
        }

        private ControlMessage BuildHostStateControlMessage()
        {
            return new ControlMessage
            {
                type = "host_state",
                hostState = ResolveHostState(),
                enableManualIpFallback = _settings != null && _settings.enableManualIpFallback,
                enableSensors = _settings != null && _settings.enableSensors ? 1 : 0,
                decodeOnlyVideo = _settings != null && _settings.companionDecodeOnlyMode ? 1 : 0,
                videoBufferFrames = ResolveCompanionVideoBufferFrames(),
                videoBufferMs = ResolveLegacyCompanionVideoBufferMs(),
                targetFrameRate = ResolveCompanionTargetFrameRate(),
                pairingToken = ResolvePairingTokenForClient(),
            };
        }

        private ControlMessage BuildPingControlMessage(string pingId, string sessionId, long hostTimestampMs)
        {
            var message = new ControlMessage
            {
                type = "ping",
                pingId = pingId,
                sessionId = sessionId,
                hostTimestampMs = hostTimestampMs,
            };

            if (_webrtcSession != null &&
                _webrtcSession.TryGetLatestVideoFrameCorrelation(out var hostVideoFrameTimestampMs, out var hostVideoFrameSequence))
            {
                message.hostVideoFrameTimestampMs = hostVideoFrameTimestampMs;
                message.hostVideoFrameSequence = hostVideoFrameSequence;
            }

            return message;
        }

        private bool TrySendHostStateToClient(string clientId, RemoteHostFaultSeverity severity, string failureMessage, string context = null)
        {
            return TrySendControlMessage(
                clientId,
                BuildHostStateControlMessage(),
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                severity,
                failureMessage,
                context);
        }

        private void TryBroadcastHostState(RemoteHostFaultSeverity severity, string failureMessage)
        {
            TryBroadcastControlMessage(
                BuildHostStateControlMessage(),
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                severity,
                failureMessage);
        }

        private bool ShouldStopSessionOnWebRtcFault()
        {
            return _settings == null || _settings.stopSessionOnWebRtcFault;
        }

        private bool ShouldStopSessionOnControllerDisconnect()
        {
            return _settings == null || _settings.stopSessionOnControllerDisconnect;
        }

        private bool ShouldStopSessionOnControllerHeartbeatTimeout()
        {
            return _settings == null || _settings.stopSessionOnControllerHeartbeatTimeout;
        }

        private void TransitionTo(HostRuntimeState nextState)
        {
            if (State == nextState)
            {
                return;
            }

            State = nextState;
            AlignPipelineStateToRuntime(nextState);
            RaiseStateChanged();

            if (_signalingServer != null)
            {
                _stateBroadcastService.TryBroadcastHostState(
                    RemoteHostFaultSeverity.Info,
                    "Failed to broadcast host_state transition.");
            }
        }

        private void TrackPipelineEvent(HostSessionPipelineEvent evt, string context = null)
        {
            if (!_sessionStateMachine.TryTransition(evt, out var previous, out var next) || previous == next)
            {
                return;
            }

            var contextSuffix = string.IsNullOrWhiteSpace(context) ? string.Empty : $" ({context})";
            EmitLog($"Pipeline state: {previous} -> {next} [{evt}]{contextSuffix}");
        }

        private void AlignPipelineStateToRuntime(HostRuntimeState runtimeState)
        {
            var mapped = runtimeState switch
            {
                HostRuntimeState.Standby => HostSessionPipelineState.Standby,
                HostRuntimeState.Streaming => HostSessionPipelineState.Streaming,
                _ => HostSessionPipelineState.Stopped,
            };

            _sessionStateMachine.Force(mapped);
        }

        private void EmitLog(string message)
        {
            Debug.Log($"[RemoteControl] {message}");
            RaiseLogEmitted(message);
        }

        private void RaiseStateChanged()
        {
            var listeners = StateChanged;
            if (listeners == null)
            {
                return;
            }

            foreach (Action handler in listeners.GetInvocationList())
            {
                try
                {
                    handler();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] StateChanged listener failed: {ex.Message}");
                }
            }
        }

        private void RaiseDevicesChanged()
        {
            var listeners = DevicesChanged;
            if (listeners == null)
            {
                return;
            }

            foreach (Action handler in listeners.GetInvocationList())
            {
                try
                {
                    handler();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] DevicesChanged listener failed: {ex.Message}");
                }
            }
        }

        private void RaiseLogEmitted(string message)
        {
            var listeners = LogEmitted;
            if (listeners == null)
            {
                return;
            }

            foreach (Action<string> handler in listeners.GetInvocationList())
            {
                try
                {
                    handler(message);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] LogEmitted listener failed: {ex.Message}");
                }
            }
        }

        private void RaiseStreamingStatusEmitted(string status)
        {
            var listeners = StreamingStatusEmitted;
            if (listeners == null)
            {
                return;
            }

            foreach (Action<string> handler in listeners.GetInvocationList())
            {
                try
                {
                    handler(status);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] StreamingStatusEmitted listener failed: {ex.Message}");
                }
            }
        }

        private static long UtcNowUnixMs()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private void ForceResetHostStateAfterFault(HostRuntimeState nextState)
        {
            TrackPipelineEvent(HostSessionPipelineEvent.FaultRaised, $"force_reset->{nextState}");
            EmitSafetyCleanupLog(
                stage: "force_reset",
                target: nextState.ToString(),
                reason: "fault_recovery",
                fallback: true,
                cleanupApplied: true);
            try
            {
                if (_webrtcSession != null)
                {
                    _webrtcSession.LocalSdpReady -= OnLocalSdpReady;
                    _webrtcSession.LocalIceCandidateReady -= OnLocalIceCandidateReady;
                    _webrtcSession.InputBinaryReceived -= OnInputBinaryReceived;
                    _webrtcSession.StatusChanged -= OnWebRtcStatusChanged;
                    _webrtcSession.Stop();
                    _webrtcSession = null;
                }
            }
            catch
            {
                // Fault cleanup should never rethrow.
            }

            try
            {
                if (_signalingServer != null)
                {
                    _signalingServer.ClientConnected -= OnClientConnected;
                    _signalingServer.ClientDisconnected -= OnClientDisconnected;
                    _signalingServer.MessageReceived -= OnControlMessageReceived;
                    _signalingServer.Stop();
                    _signalingServer = null;
                }
            }
            catch
            {
                // Fault cleanup should never rethrow.
            }

            try
            {
                _udpDiscoveryResponder?.Stop();
            }
            catch
            {
                // Fault cleanup should never rethrow.
            }

            _udpDiscoveryResponder = null;
            _devices.Clear();
            _leaseState.ReleaseAll();
            ClearPendingSessionRecoveryState();
            ClearSessionBootstrapMilestones();
            _activeClientId = null;
            _activeDeviceId = null;
            _activeSessionId = null;
            _inputRouter.ResetSessionState();
            ResetLatencyState();
            _runtimePolicy.Restore();
            RaiseDevicesChanged();

            if (State != nextState)
            {
                State = nextState;
                AlignPipelineStateToRuntime(nextState);
                RaiseStateChanged();
            }
            else
            {
                AlignPipelineStateToRuntime(nextState);
            }
        }

        private void ReportFault(
            RemoteHostFaultCode code,
            RemoteHostFaultSeverity severity,
            string message,
            Exception ex = null,
            string context = null)
        {
            var fault = new RemoteHostFault
            {
                code = code,
                severity = severity,
                message = message,
                context = context,
                timestampUtc = DateTime.UtcNow,
                exceptionType = ex != null ? ex.GetType().FullName : string.Empty,
                exceptionMessage = ex != null ? ex.Message : string.Empty,
                exceptionStackTrace = ex != null ? ex.StackTrace : string.Empty,
            };

            try
            {
                (_faultSink ?? _defaultFaultSink).Publish(fault);
            }
            catch
            {
                // Fault sink failures should not break host runtime.
            }

            try
            {
                FaultOccurred?.Invoke(fault);
            }
            catch
            {
                // Event listeners are external; ignore failures.
            }

            if (severity >= RemoteHostFaultSeverity.Warning)
            {
                EmitLog($"Fault {code}: {message}");
            }
        }
    }
}
