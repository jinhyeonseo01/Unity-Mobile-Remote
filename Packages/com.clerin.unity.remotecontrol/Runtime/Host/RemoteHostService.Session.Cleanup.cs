using System;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private void StopSessionInternal(bool notifyPeers)
        {
            EmitSafetyCleanupLog(
                stage: "stop_session",
                target: string.IsNullOrWhiteSpace(_activeDeviceId) ? "host_session" : _activeDeviceId,
                reason: notifyPeers ? "explicit_stop" : "silent_stop",
                fallback: false,
                cleanupApplied: true);
            ClearPendingSessionRecoveryState();
            var hadActiveSession =
                _webrtcSession != null ||
                !string.IsNullOrWhiteSpace(_activeSessionId) ||
                !string.IsNullOrWhiteSpace(_activeDeviceId);

            if (_webrtcSession != null)
            {
                _webrtcSession.LocalSdpReady -= OnLocalSdpReady;
                _webrtcSession.LocalIceCandidateReady -= OnLocalIceCandidateReady;
                _webrtcSession.InputBinaryReceived -= OnInputBinaryReceived;
                _webrtcSession.StatusChanged -= OnWebRtcStatusChanged;
                _webrtcSession.Stop();
                _webrtcSession = null;
            }

            _inputRouter.ResetSessionState();

            if (notifyPeers && _signalingServer != null && !string.IsNullOrWhiteSpace(_activeClientId))
            {
                TrySendControlMessage(_activeClientId, new ControlMessage
                {
                    type = "stop_session",
                    sessionId = _activeSessionId,
                },
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                RemoteHostFaultSeverity.Info,
                "Failed to send stop_session during session teardown.",
                context: $"clientId={_activeClientId}; sessionId={_activeSessionId}");

                TrySendControlMessage(_activeClientId, new ControlMessage
                {
                    type = "lease_revoked",
                    sessionId = _activeSessionId,
                },
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                RemoteHostFaultSeverity.Info,
                "Failed to send lease_revoked during session teardown.",
                context: $"clientId={_activeClientId}; sessionId={_activeSessionId}");
            }

            if (!string.IsNullOrWhiteSpace(_activeDeviceId))
            {
                _leaseState.Release(_activeDeviceId);
            }

            _activeClientId = null;
            _activeDeviceId = null;
            _activeSessionId = null;
            _activeSessionScreenWidth = 0;
            _activeSessionScreenHeight = 0;
            _latestClientDecodeTimestampMs = 0;
            _latestClientRenderTimestampMs = 0;
            ClearPendingActiveControllerDisconnect();
            ResetLatencyState();
            _runtimePolicy.Restore();

            if (_signalingServer != null)
            {
                TransitionTo(HostRuntimeState.Standby);
                if (hadActiveSession)
                {
                    TrackPipelineEvent(HostSessionPipelineEvent.SessionStopped, "session_stop->standby");
                }
            }
            else
            {
                TransitionTo(HostRuntimeState.Stopped);
                if (hadActiveSession)
                {
                    TrackPipelineEvent(HostSessionPipelineEvent.SessionStopped, "session_stop->stopped");
                }
            }

            ClearSessionBootstrapMilestones();
        }

        private void ClearPendingSessionRecoveryState()
        {
            ClearPendingDeferredSessionStart();
            ClearPendingDynamicVideoReconfigure();
            ClearPendingDynamicVideoReconfigureValidation();
            _pendingForcedSessionRestart = false;
            _pendingRestartDeviceId = null;
            _pendingRestartClientId = null;
            _pendingRestartReason = null;
            _pendingRestartNotBeforeUtc = DateTime.MinValue;
            _pendingDeferredStopSession = false;
            _pendingDeferredStopNotifyPeers = false;
            _pendingDeferredStopReason = null;
        }

        private void ClearPendingDynamicVideoReconfigure()
        {
            _pendingDynamicVideoReconfigure = false;
            _pendingDynamicReconfigureDeviceId = null;
            _pendingDynamicReconfigureClientId = null;
            _pendingDynamicReconfigureScreenWidth = 0;
            _pendingDynamicReconfigureScreenHeight = 0;
            _pendingDynamicReconfigureBaselineScreenWidth = 0;
            _pendingDynamicReconfigureBaselineScreenHeight = 0;
            _pendingDynamicReconfigureReason = null;
            _pendingDynamicReconfigureNotBeforeUtc = DateTime.MinValue;
        }

        private void ClearPendingDynamicVideoReconfigureValidation()
        {
            _pendingDynamicReconfigureValidation = false;
            _pendingDynamicReconfigureValidationDeviceId = null;
            _pendingDynamicReconfigureValidationClientId = null;
            _pendingDynamicReconfigureValidationScreenWidth = 0;
            _pendingDynamicReconfigureValidationScreenHeight = 0;
            _pendingDynamicReconfigureValidationReason = null;
            _pendingDynamicReconfigureValidationPhase = PendingDynamicReconfigureValidationPhase.None;
            _pendingDynamicReconfigureValidationBaselineDecodeTimestampMs = 0;
            _pendingDynamicReconfigureValidationBaselineRenderTimestampMs = 0;
            _pendingDynamicReconfigureValidationBaselineOutboundBytesSentTotal = 0ul;
            _pendingDynamicReconfigureValidationBaselineOutboundBitrateKbps = double.NaN;
            _pendingDynamicReconfigureValidationBaselineOutboundFramesPerSecond = double.NaN;
            _pendingDynamicReconfigureValidationProbeSentCount = 0;
            _pendingDynamicReconfigureValidationFreshEvidenceCount = 0;
            _pendingDynamicReconfigureValidationSenderEvidenceCount = 0;
            _pendingDynamicReconfigureValidationStartedAtUtc = DateTime.MinValue;
            _pendingDynamicReconfigureValidationLastProbeAtUtc = DateTime.MinValue;
            _pendingDynamicReconfigureValidationProbeIds.Clear();
            _pendingDynamicReconfigureValidationDeadlineAtUtc = DateTime.MinValue;
        }

        private void EmitSafetyCleanupLog(string stage, string target, string reason, bool fallback, bool cleanupApplied)
        {
            EmitLog(
                $"safety_cleanup:stage={stage},target={target},reason={reason},fallback={(fallback ? 1 : 0)}," +
                $"cleanup_applied={(cleanupApplied ? 1 : 0)}");
        }
    }
}
