using System;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private void QueueDeferredSessionRestart(
            string deviceId,
            string clientId,
            string reason,
            double debounceSeconds = 0d)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(clientId))
            {
                return;
            }

            var normalizedReason = string.IsNullOrWhiteSpace(reason) ? "unknown" : reason.Trim();
            var isDisplayChangeRestart = string.Equals(
                normalizedReason,
                RestartReasonDisplayChange,
                StringComparison.OrdinalIgnoreCase);
            var shouldDebounce = debounceSeconds > 0d;
            var requestedNotBeforeUtc = shouldDebounce
                ? DateTime.UtcNow.AddSeconds(debounceSeconds)
                : DateTime.UtcNow;

            if (_pendingForcedSessionRestart &&
                !string.Equals(_pendingRestartReason, RestartReasonDisplayChange, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(normalizedReason, RestartReasonDisplayChange, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (isDisplayChangeRestart &&
                _pendingForcedSessionRestart &&
                string.Equals(_pendingRestartReason, RestartReasonDisplayChange, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_pendingRestartDeviceId, deviceId, StringComparison.Ordinal) &&
                string.Equals(_pendingRestartClientId, clientId, StringComparison.Ordinal))
            {
                if (_pendingRestartNotBeforeUtc == DateTime.MinValue || requestedNotBeforeUtc < _pendingRestartNotBeforeUtc)
                {
                    _pendingRestartNotBeforeUtc = requestedNotBeforeUtc;
                }

                EmitLog(
                    $"display_change_coalesced: device={deviceId}, route={clientId}, " +
                    $"notBefore={_pendingRestartNotBeforeUtc:O}");
                return;
            }

            _pendingForcedSessionRestart = true;
            _pendingRestartDeviceId = deviceId;
            _pendingRestartClientId = clientId;
            _pendingRestartReason = normalizedReason;
            _pendingRestartNotBeforeUtc = requestedNotBeforeUtc;

            if (shouldDebounce)
            {
                var debounceMs = Math.Max(0, (int)Math.Round(debounceSeconds * 1000d));
                if (isDisplayChangeRestart)
                {
                    EmitLog(
                        $"display_change_restart_started: device={deviceId}, route={clientId}, " +
                        $"debounce={debounceMs}ms.");
                }
                else
                {
                    EmitLog(
                        $"Deferred session restart queued: device={deviceId}, route={clientId}, " +
                        $"reason={_pendingRestartReason}, debounce={debounceMs}ms.");
                }
                return;
            }

            if (isDisplayChangeRestart)
            {
                EmitLog($"display_change_restart_started: device={deviceId}, route={clientId}, debounce=0ms.");
            }
            else
            {
                EmitLog($"Deferred session restart queued: device={deviceId}, route={clientId}, reason={_pendingRestartReason}.");
            }
        }

        private void QueueDeferredSessionStop(bool notifyPeers, string reason)
        {
            _pendingDeferredStopSession = true;
            _pendingDeferredStopNotifyPeers |= notifyPeers;
            if (!string.IsNullOrWhiteSpace(reason))
            {
                _pendingDeferredStopReason = reason.Trim();
            }

            EmitLog($"Deferred session stop queued: notifyPeers={_pendingDeferredStopNotifyPeers}, reason={_pendingDeferredStopReason ?? "unknown"}.");
        }

        private void ProcessDeferredLifecycleActions()
        {
            if (_pendingDeferredStopSession)
            {
                var notifyPeers = _pendingDeferredStopNotifyPeers;
                var reason = _pendingDeferredStopReason;
                _pendingDeferredStopSession = false;
                _pendingDeferredStopNotifyPeers = false;
                _pendingDeferredStopReason = null;
                EmitLog($"Processing deferred session stop ({reason ?? "unknown"}).");
                StopSessionInternal(notifyPeers);
            }

            if (_pendingDeferredSessionStart)
            {
                ProcessDeferredSessionStart();
            }

            if (_pendingDynamicReconfigureValidation)
            {
                ProcessPendingDynamicReconfigureValidation();
            }

            if (_pendingDynamicVideoReconfigure)
            {
                ProcessDeferredDynamicVideoReconfigure();
            }

            if (!_pendingForcedSessionRestart)
            {
                return;
            }

            if (_pendingRestartNotBeforeUtc > DateTime.UtcNow)
            {
                return;
            }

            var restartDeviceId = _pendingRestartDeviceId;
            var restartClientId = _pendingRestartClientId;
            var restartReason = _pendingRestartReason;
            var isDisplayChangeRestart = string.Equals(
                restartReason,
                RestartReasonDisplayChange,
                StringComparison.OrdinalIgnoreCase);
            _pendingForcedSessionRestart = false;
            _pendingRestartDeviceId = null;
            _pendingRestartClientId = null;
            _pendingRestartReason = null;
            _pendingRestartNotBeforeUtc = DateTime.MinValue;

            if (!Application.isPlaying || _signalingServer == null)
            {
                if (isDisplayChangeRestart)
                {
                    EmitLog(
                        $"display_change_restart_skipped: device={restartDeviceId}, route={restartClientId}, " +
                        $"reason=runtime_not_ready.");
                }
                else
                {
                    EmitLog($"Deferred session restart skipped (runtime not ready): reason={restartReason ?? "unknown"}.");
                }
                return;
            }

            if (isDisplayChangeRestart)
            {
                EmitLog($"display_change_restart_started: device={restartDeviceId}, route={restartClientId}, phase=apply.");
            }
            else
            {
                EmitLog($"Processing deferred session restart on route {restartClientId} ({restartReason ?? "unknown"}).");
            }

            if (!TryStartSessionCore(restartDeviceId, restartClientId, forceRestart: true))
            {
                if (isDisplayChangeRestart)
                {
                    EmitLog(
                        $"display_change_restart_fallback: device={restartDeviceId}, route={restartClientId}, " +
                        $"reason={restartReason ?? "unknown"}.");
                }
                else
                {
                    EmitLog($"Deferred session restart failed ({restartDeviceId}, {restartClientId}, reason={restartReason ?? "unknown"}).");
                }
            }
        }

        private void ProcessDeferredDynamicVideoReconfigure()
        {
            if (_pendingDynamicReconfigureNotBeforeUtc > DateTime.UtcNow || _pendingDynamicReconfigureValidation)
            {
                return;
            }

            var deviceId = _pendingDynamicReconfigureDeviceId;
            var clientId = _pendingDynamicReconfigureClientId;
            var baselineScreenWidth = _pendingDynamicReconfigureBaselineScreenWidth;
            var baselineScreenHeight = _pendingDynamicReconfigureBaselineScreenHeight;
            var screenWidth = _pendingDynamicReconfigureScreenWidth;
            var screenHeight = _pendingDynamicReconfigureScreenHeight;
            var reason = _pendingDynamicReconfigureReason;
            ClearPendingDynamicVideoReconfigure();

            if (!Application.isPlaying ||
                _webrtcSession == null ||
                string.IsNullOrWhiteSpace(_activeDeviceId) ||
                string.IsNullOrWhiteSpace(_activeClientId))
            {
                EmitLog(
                    $"orientation_dynamic_reconfigure_fallback_stable_stream_ready: device={deviceId ?? "-"}, route={clientId ?? "-"}, " +
                    $"reason=runtime_not_ready.");
                return;
            }

            if (baselineScreenWidth == screenWidth && baselineScreenHeight == screenHeight)
            {
                EmitLog(
                    $"display_change_suppressed_flap: device={deviceId ?? "-"}, route={clientId ?? "-"}, " +
                    $"from={baselineScreenWidth}x{baselineScreenHeight}, latest={screenWidth}x{screenHeight}, reason=returned_to_baseline.");
                return;
            }

            if (!string.Equals(deviceId, _activeDeviceId, StringComparison.Ordinal) ||
                !string.Equals(clientId, _activeClientId, StringComparison.Ordinal))
            {
                EmitLog(
                    $"orientation_dynamic_reconfigure_fallback_stable_stream_ready: device={deviceId ?? "-"}, route={clientId ?? "-"}, " +
                    $"reason=route_changed.");
                return;
            }

            EmitLog(
                $"display_change_settled: device={deviceId}, route={clientId}, " +
                $"from={baselineScreenWidth}x{baselineScreenHeight}, to={screenWidth}x{screenHeight}");
            EmitLog(
                $"orientation_dynamic_reconfigure_started: device={deviceId}, route={clientId}, " +
                $"from={baselineScreenWidth}x{baselineScreenHeight}, to={screenWidth}x{screenHeight}, " +
                $"reason={reason ?? "orientation_flip"}.");
            EmitLog(
                $"Active device display changed: {baselineScreenWidth}x{baselineScreenHeight} -> " +
                $"{screenWidth}x{screenHeight}. Reconfiguring current session output without restarting.");

            if (!_webrtcSession.TryBeginVideoOutputReconfigure(screenWidth, screenHeight, reason))
            {
                EmitLog(
                    $"orientation_dynamic_reconfigure_fallback_stable_stream_ready: device={deviceId}, route={clientId}, " +
                    $"reason=begin_failed.");
            }
        }

        private void BeginPendingDynamicReconfigureValidation(string status)
        {
            if (!TryParseResolutionFromStatus(status, out var width, out var height))
            {
                return;
            }

            var reason =
                TryParseStatusValue(status, "reason", out var reasonValue) && !string.IsNullOrWhiteSpace(reasonValue)
                    ? reasonValue
                    : RestartReasonDisplayChange;
            BeginPendingDynamicReconfigureValidationCore(
                _activeDeviceId,
                _activeClientId,
                width,
                height,
                reason,
                _latestClientDecodeTimestampMs,
                _latestClientRenderTimestampMs,
                PendingDynamicReconfigureValidationPhase.DynamicReconfigure,
                DynamicReconfigureReadyValidationTimeoutSeconds);
        }

        private void BeginPendingStableStreamRollbackValidation(string deviceId, string clientId, string reason)
        {
            BeginPendingDynamicReconfigureValidationCore(
                deviceId,
                clientId,
                _activeSessionScreenWidth,
                _activeSessionScreenHeight,
                string.IsNullOrWhiteSpace(reason) ? "client_ready_timeout" : reason,
                _latestClientDecodeTimestampMs,
                _latestClientRenderTimestampMs,
                PendingDynamicReconfigureValidationPhase.StableStreamRollback,
                StableStreamRollbackReadyValidationTimeoutSeconds);
        }

        private void BeginPendingDynamicReconfigureValidationCore(
            string deviceId,
            string clientId,
            int screenWidth,
            int screenHeight,
            string reason,
            long baselineDecodeTimestampMs,
            long baselineRenderTimestampMs,
            PendingDynamicReconfigureValidationPhase phase,
            double timeoutSeconds)
        {
            _pendingDynamicReconfigureValidation = true;
            _pendingDynamicReconfigureValidationDeviceId = deviceId;
            _pendingDynamicReconfigureValidationClientId = clientId;
            _pendingDynamicReconfigureValidationScreenWidth = screenWidth;
            _pendingDynamicReconfigureValidationScreenHeight = screenHeight;
            _pendingDynamicReconfigureValidationReason = reason;
            _pendingDynamicReconfigureValidationPhase = phase;
            _pendingDynamicReconfigureValidationBaselineDecodeTimestampMs = baselineDecodeTimestampMs;
            _pendingDynamicReconfigureValidationBaselineRenderTimestampMs = baselineRenderTimestampMs;
            _pendingDynamicReconfigureValidationBaselineOutboundBytesSentTotal = _webrtcSession != null
                ? _webrtcSession.OutboundVideoBytesSentTotal
                : 0ul;
            _pendingDynamicReconfigureValidationBaselineOutboundBitrateKbps = _webrtcSession != null
                ? _webrtcSession.OutboundVideoBitrateKbps
                : double.NaN;
            _pendingDynamicReconfigureValidationBaselineOutboundFramesPerSecond = _webrtcSession != null
                ? _webrtcSession.OutboundVideoFramesPerSecond
                : double.NaN;
            _pendingDynamicReconfigureValidationProbeSentCount = 0;
            _pendingDynamicReconfigureValidationFreshEvidenceCount = 0;
            _pendingDynamicReconfigureValidationSenderEvidenceCount = 0;
            _pendingDynamicReconfigureValidationStartedAtUtc = DateTime.UtcNow;
            _pendingDynamicReconfigureValidationLastProbeAtUtc = DateTime.MinValue;
            _pendingDynamicReconfigureValidationProbeIds.Clear();
            _pendingDynamicReconfigureValidationDeadlineAtUtc = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            TryQueuePendingDynamicReconfigureValidationProbe(isRetry: false);
        }

        private void ProcessPendingDynamicReconfigureValidation()
        {
            if (!_pendingDynamicReconfigureValidation)
            {
                return;
            }

            var nowUtc = DateTime.UtcNow;
            if (_pendingDynamicReconfigureValidationProbeSentCount <= 0)
            {
                TryQueuePendingDynamicReconfigureValidationProbe(isRetry: false);
                nowUtc = DateTime.UtcNow;
            }
            else if (ShouldRetryPendingDynamicReconfigureValidationProbe(nowUtc))
            {
                TryQueuePendingDynamicReconfigureValidationProbe(isRetry: true);
                nowUtc = DateTime.UtcNow;
            }

            if (_pendingDynamicReconfigureValidationDeadlineAtUtc > nowUtc)
            {
                return;
            }

            if (_pendingDynamicReconfigureValidationPhase == PendingDynamicReconfigureValidationPhase.None)
            {
                ClearPendingDynamicVideoReconfigureValidation();
                return;
            }

            var deviceId = _pendingDynamicReconfigureValidationDeviceId;
            var clientId = _pendingDynamicReconfigureValidationClientId;
            var reason = _pendingDynamicReconfigureValidationReason ?? RestartReasonDisplayChange;
            if (_pendingDynamicReconfigureValidationPhase == PendingDynamicReconfigureValidationPhase.DynamicReconfigure)
            {
                var fallbackReason = "client_ready_timeout";
                var stableStreamRecovered = _webrtcSession != null &&
                    _webrtcSession.TryBeginVideoOutputRollbackToStableStream(fallbackReason);
                if (stableStreamRecovered)
                {
                    BeginPendingStableStreamRollbackValidation(deviceId, clientId, fallbackReason);
                    EmitLog(
                        $"orientation_dynamic_reconfigure_fallback_stable_stream_started: device={deviceId ?? "-"}, route={clientId ?? "-"}, " +
                        $"reason={fallbackReason}.");
                    return;
                }

                ClearPendingDynamicVideoReconfigureValidation();
                _webrtcSession?.NotifyOrientationRecoveryRestartLastResort(fallbackReason);
                EmitLog(
                    $"orientation_dynamic_reconfigure_fallback_restart: device={deviceId ?? "-"}, route={clientId ?? "-"}, " +
                    $"reason={fallbackReason}.");
                QueueDeferredSessionRestart(
                    deviceId,
                    clientId,
                    string.IsNullOrWhiteSpace(reason) ? RestartReasonDisplayChange : reason,
                    debounceSeconds: DisplayChangeRestartDebounceSeconds);
                return;
            }

            var rollbackTimeoutReason = ResolveStableStreamRollbackTimeoutReason();
            ClearPendingDynamicVideoReconfigureValidation();
            _webrtcSession?.NotifyOrientationRecoveryRestartLastResort(rollbackTimeoutReason);
            EmitLog(
                $"orientation_dynamic_reconfigure_fallback_restart: device={deviceId ?? "-"}, route={clientId ?? "-"}, " +
                $"reason={rollbackTimeoutReason}.");
            QueueDeferredSessionRestart(
                deviceId,
                clientId,
                string.IsNullOrWhiteSpace(reason) ? RestartReasonDisplayChange : reason,
                debounceSeconds: DisplayChangeRestartDebounceSeconds);
        }

        private void TryConfirmPendingDynamicReconfigureValidation(ControlMessage msg)
        {
            if (!_pendingDynamicReconfigureValidation || _webrtcSession == null || msg == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(msg.pingId) ||
                !_pendingDynamicReconfigureValidationProbeIds.Contains(msg.pingId))
            {
                return;
            }

            _pendingDynamicReconfigureValidationProbeIds.Remove(msg.pingId);

            var hasFreshDecode =
                msg.clientDecodeTimestampMs > 0 &&
                msg.clientDecodeTimestampMs > _pendingDynamicReconfigureValidationBaselineDecodeTimestampMs;
            var hasFreshRender =
                msg.clientRenderTimestampMs > 0 &&
                msg.clientRenderTimestampMs > _pendingDynamicReconfigureValidationBaselineRenderTimestampMs;
            if (!hasFreshRender &&
                !(_pendingDynamicReconfigureValidationBaselineRenderTimestampMs <= 0 && hasFreshDecode))
            {
                return;
            }

            if (_pendingDynamicReconfigureValidationPhase == PendingDynamicReconfigureValidationPhase.DynamicReconfigure)
            {
                _webrtcSession.ConfirmPendingVideoOutputReconfigureReady();
                ClearPendingDynamicVideoReconfigureValidation();
            }
            else if (_pendingDynamicReconfigureValidationPhase == PendingDynamicReconfigureValidationPhase.StableStreamRollback)
            {
                _pendingDynamicReconfigureValidationFreshEvidenceCount++;
                if (msg.clientDecodeTimestampMs > 0)
                {
                    _pendingDynamicReconfigureValidationBaselineDecodeTimestampMs = msg.clientDecodeTimestampMs;
                }

                if (msg.clientRenderTimestampMs > 0)
                {
                    _pendingDynamicReconfigureValidationBaselineRenderTimestampMs = msg.clientRenderTimestampMs;
                }

                var hasSenderRecoveryEvidence = HasPendingDynamicReconfigureSenderRecoveryEvidence(out var senderRecoverySummary);
                if (hasSenderRecoveryEvidence)
                {
                    _pendingDynamicReconfigureValidationSenderEvidenceCount++;
                }

                if (_pendingDynamicReconfigureValidationFreshEvidenceCount < StableStreamRollbackRequiredFreshProbeEvidenceCount ||
                    !hasSenderRecoveryEvidence)
                {
                    EmitLog(
                        $"orientation_dynamic_reconfigure_fallback_stable_stream_confirm_pending: device={_pendingDynamicReconfigureValidationDeviceId ?? "-"}, " +
                        $"route={_pendingDynamicReconfigureValidationClientId ?? "-"}, sessionId={_activeSessionId ?? "-"}, " +
                        $"freshEvidence={_pendingDynamicReconfigureValidationFreshEvidenceCount}/{StableStreamRollbackRequiredFreshProbeEvidenceCount}, " +
                        $"senderRecovery={(hasSenderRecoveryEvidence ? 1 : 0)}, sender={senderRecoverySummary}.");
                    TryQueuePendingDynamicReconfigureValidationProbe(isRetry: true);
                    return;
                }

                _webrtcSession.ConfirmPendingVideoOutputRollbackReady();
                ClearPendingDynamicVideoReconfigureValidation();
            }
        }

        private bool ShouldRetryPendingDynamicReconfigureValidationProbe(DateTime nowUtc)
        {
            if (!_pendingDynamicReconfigureValidation)
            {
                return false;
            }

            if (_pendingDynamicReconfigureValidationProbeSentCount <= 0 ||
                _pendingDynamicReconfigureValidationProbeSentCount >= DynamicReconfigureValidationProbeMaxAttempts)
            {
                return false;
            }

            if (_pendingDynamicReconfigureValidationDeadlineAtUtc <= nowUtc)
            {
                return false;
            }

            if (_pendingDynamicReconfigureValidationLastProbeAtUtc == DateTime.MinValue)
            {
                return true;
            }

            return (nowUtc - _pendingDynamicReconfigureValidationLastProbeAtUtc).TotalSeconds >=
                   DynamicReconfigureValidationProbeRetryIntervalSeconds;
        }

        private bool TryQueuePendingDynamicReconfigureValidationProbe(bool isRetry)
        {
            if (!_pendingDynamicReconfigureValidation ||
                _signalingServer == null ||
                string.IsNullOrWhiteSpace(_pendingDynamicReconfigureValidationClientId) ||
                string.IsNullOrWhiteSpace(_activeSessionId) ||
                !string.Equals(_pendingDynamicReconfigureValidationClientId, _activeClientId, StringComparison.Ordinal))
            {
                return false;
            }

            _pingCounter++;
            var pingId = _pingCounter.ToString();
            var hostTimestampMs = UtcNowUnixMs();
            var maxPendingPings = ResolveMaxPendingPings();
            var signalingServer = _signalingServer;
            var clientId = _pendingDynamicReconfigureValidationClientId;
            var sessionId = _activeSessionId;
            var pingMessage = BuildPingControlMessage(pingId, sessionId, hostTimestampMs);

            _pendingDynamicReconfigureValidationProbeSentCount++;
            _pendingDynamicReconfigureValidationLastProbeAtUtc = DateTime.UtcNow;
            _pendingDynamicReconfigureValidationProbeIds.Add(pingId);
            _latencyEstimator.TrackPendingPing(pingId, hostTimestampMs, maxPendingPings);

            var phase = _pendingDynamicReconfigureValidationPhase == PendingDynamicReconfigureValidationPhase.StableStreamRollback
                ? "stable_stream_rollback"
                : "dynamic_reconfigure";
            EmitLog(
                $"{(isRetry ? "orientation_dynamic_reconfigure_validation_probe_retry" : "orientation_dynamic_reconfigure_validation_probe_sent")}: " +
                $"device={_pendingDynamicReconfigureValidationDeviceId ?? "-"}, route={clientId}, sessionId={sessionId}, " +
                $"pingId={pingId}, attempt={_pendingDynamicReconfigureValidationProbeSentCount}, phase={phase}");

            _ = Task.Run(async () =>
            {
                try
                {
                    await signalingServer.SendAsync(clientId, pingMessage);
                }
                catch
                {
                    // Validation probes are best-effort. Timeout logic will decide whether to fall back.
                }
            });

            return true;
        }

        private string ResolveStableStreamRollbackTimeoutReason()
        {
            var hasFreshClientEvidence = _pendingDynamicReconfigureValidationFreshEvidenceCount > 0;
            var hasSenderRecoveryEvidence = HasPendingDynamicReconfigureSenderRecoveryEvidence(out _);

            if (hasFreshClientEvidence && !hasSenderRecoveryEvidence)
            {
                return "rollback_no_sender_recovery";
            }

            if (!hasFreshClientEvidence && hasSenderRecoveryEvidence)
            {
                return "rollback_no_client_ready";
            }

            return "rollback_media_stall";
        }

        private bool HasPendingDynamicReconfigureSenderRecoveryEvidence(out string summary)
        {
            summary = "session_missing";
            if (_webrtcSession == null)
            {
                return false;
            }

            var currentBytesSentTotal = _webrtcSession.OutboundVideoBytesSentTotal;
            var currentFramesPerSecond = _webrtcSession.OutboundVideoFramesPerSecond;
            var currentBitrateKbps = _webrtcSession.OutboundVideoBitrateKbps;
            var bytesDelta = currentBytesSentTotal > _pendingDynamicReconfigureValidationBaselineOutboundBytesSentTotal
                ? currentBytesSentTotal - _pendingDynamicReconfigureValidationBaselineOutboundBytesSentTotal
                : 0ul;
            var hasRecoveredFps =
                !double.IsNaN(currentFramesPerSecond) &&
                currentFramesPerSecond >= StableStreamRollbackRecoveredFramesPerSecondThreshold;
            var hasRecoveredBitrate =
                !double.IsNaN(currentBitrateKbps) &&
                currentBitrateKbps >= StableStreamRollbackRecoveredBitrateKbpsThreshold;
            summary =
                $"bytesDelta={bytesDelta},fps={FormatValidationMetric(currentFramesPerSecond)},txKbps={FormatValidationMetric(currentBitrateKbps)}";
            return bytesDelta > 0ul && (hasRecoveredFps || hasRecoveredBitrate);
        }

        private static string FormatValidationMetric(double value)
        {
            return double.IsNaN(value)
                ? "-"
                : value.ToString("F1", CultureInfo.InvariantCulture);
        }

        private void TryApplyDynamicReconfigureResolution(string status)
        {
            if (!TryParseResolutionFromStatus(status, out var width, out var height))
            {
                return;
            }

            _activeSessionScreenWidth = Math.Max(0, width);
            _activeSessionScreenHeight = Math.Max(0, height);
        }

        private static bool TryParseResolutionFromStatus(string status, out int width, out int height)
        {
            width = 0;
            height = 0;

            const string token = "resolution=";
            var resolutionIndex = status.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (resolutionIndex < 0)
            {
                return false;
            }

            var valueStart = resolutionIndex + token.Length;
            var valueEnd = status.IndexOf(';', valueStart);
            var value = valueEnd >= 0
                ? status.Substring(valueStart, valueEnd - valueStart)
                : status.Substring(valueStart);
            var separatorIndex = value.IndexOf('x');
            if (separatorIndex <= 0 || separatorIndex >= value.Length - 1)
            {
                return false;
            }

            if (!int.TryParse(value.Substring(0, separatorIndex), out width) ||
                !int.TryParse(value.Substring(separatorIndex + 1), out height))
            {
                width = 0;
                height = 0;
                return false;
            }

            return true;
        }

        private static bool TryParseStatusValue(string status, string key, out string value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(status) || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var token = $"{key}=";
            var keyIndex = status.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (keyIndex < 0)
            {
                return false;
            }

            var valueStart = keyIndex + token.Length;
            var valueEnd = status.IndexOf(';', valueStart);
            value = valueEnd >= 0
                ? status.Substring(valueStart, valueEnd - valueStart)
                : status.Substring(valueStart);
            return !string.IsNullOrWhiteSpace(value);
        }
    }
}
