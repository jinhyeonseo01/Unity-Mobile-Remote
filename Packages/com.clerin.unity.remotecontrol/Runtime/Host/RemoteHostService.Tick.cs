using System;
using System.Threading.Tasks;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private void TickCore(double editorTimeSeconds)
        {
            lock (_lifecycleGate)
            {
                _currentTickEditorTimeSeconds = editorTimeSeconds;
                _tickPipeline.Execute(_tickStages, OnTickStageError);
                _sessionOrchestrator.ProcessDeferredLifecycleActions();
            }
        }

        private void FlushPendingInputCore()
        {
            lock (_lifecycleGate)
            {
                if (State == HostRuntimeState.Stopped)
                {
                    return;
                }

                try
                {
                    _sessionOrchestrator.TickInputUpdate();
                }
                catch (Exception ex)
                {
                    HandleInputUpdateStageFailure(ex, "stage=input_update; lane=fast_lane");
                }
            }
        }

        private void OnTickStageError(IHostTickStage stage, Exception ex)
        {
            var stageName = stage != null ? stage.Name : "unknown";
            switch (stageName)
            {
                case "runtime_input_policy":
                    ReportFault(
                        RemoteHostFaultCode.InputProcessingFailed,
                        RemoteHostFaultSeverity.Warning,
                        "Failed to apply runtime input settings during tick.",
                        ex,
                        context: $"stage={stageName}");
                    break;
                case "webrtc_tick":
                    ReportFault(
                        RemoteHostFaultCode.WebRtcSessionFailed,
                        RemoteHostFaultSeverity.Error,
                        "WebRTC session tick failed. Resetting active session.",
                        ex,
                        context: $"stage={stageName}");
                    if (ShouldStopSessionOnWebRtcFault())
                    {
                        StopSessionInternal(notifyPeers: true);
                    }
                    break;
                case "input_update":
                    HandleInputUpdateStageFailure(ex, $"stage={stageName}");
                    break;
                default:
                    ReportFault(
                        RemoteHostFaultCode.TickFailed,
                        RemoteHostFaultSeverity.Error,
                        "Unhandled host tick stage failure.",
                        ex,
                        context: $"stage={stageName}");
                    break;
            }
        }

        private void TickApplyRuntimeInputAndPolicyStage()
        {
            if (_settings != null)
            {
                _inputRouter.SetSensorInjectionEnabled(_settings.enableSensors);
                _inputRouter.SetMaxQueuedTouchBatches(_settings.maxQueuedTouchBatches);
            }

            if (_webrtcSession != null)
            {
                _runtimePolicy.EnsureActive(_settings);
            }
        }

        private void TickWebRtcStage()
        {
            _webrtcSession?.Tick();
            SyncStreamingTelemetrySnapshot();
        }

        private void TickInputUpdateStage()
        {
            // Process freshly arrived data-channel input in the same host tick when possible.
            ExecuteInputUpdateStage();
        }

        private void ExecuteInputUpdateStage()
        {
            // Drain queued remote input on the main thread before or during the broader host tick.
            _inputRouter.Update();
        }

        private void HandleInputUpdateStageFailure(Exception ex, string context)
        {
            ReportFault(
                RemoteHostFaultCode.InputProcessingFailed,
                RemoteHostFaultSeverity.Error,
                "Failed to process queued remote input.",
                ex,
                context: context);
            _inputRouter.ResetSessionState();
        }

        private void TickDisconnectGraceStage()
        {
            UpdatePendingActiveControllerDisconnectTimeout();
        }

        private void TickHeartbeatAndPingStage()
        {
            if (_settings == null || _signalingServer == null)
            {
                return;
            }

            if (_currentTickEditorTimeSeconds - _lastHeartbeatSweepAt < ResolveHeartbeatSweepIntervalSeconds())
            {
                return;
            }

            _lastHeartbeatSweepAt = _currentTickEditorTimeSeconds;
            TryDispatchPeriodicPing();
            _latencyEstimator.EvictExpiredPendingPings(UtcNowUnixMs(), ResolvePendingPingExpireMs());
            SweepHeartbeatTimeouts();
        }

        private void TryDispatchPeriodicPing()
        {
            if (_currentTickEditorTimeSeconds - _lastPingAt < ResolvePingIntervalSeconds())
            {
                return;
            }

            _lastPingAt = _currentTickEditorTimeSeconds;
            _pingCounter++;
            var pingId = _pingCounter.ToString();
            var maxPendingPings = ResolveMaxPendingPings();
            var pingSessionId = _activeSessionId;

            var signalingServer = _signalingServer;

            _ = Task.Run(async () =>
            {
                try
                {
                    if (signalingServer == null)
                    {
                        return;
                    }

                    var hostTimestampMs = UtcNowUnixMs();
                    ControlMessage pingMessage;
                    lock (_lifecycleGate)
                    {
                        if (!ReferenceEquals(_signalingServer, signalingServer))
                        {
                            return;
                        }

                        if (!string.Equals(_activeSessionId, pingSessionId, StringComparison.Ordinal))
                        {
                            return;
                        }

                        pingMessage = BuildPingControlMessage(pingId, pingSessionId, hostTimestampMs);
                        _latencyEstimator.TrackPendingPing(pingId, hostTimestampMs, maxPendingPings);
                    }

                    await signalingServer.BroadcastAsync(pingMessage);
                }
                catch
                {
                    // Ignore transient ping dispatch errors.
                }
            });
        }

        private void SweepHeartbeatTimeouts()
        {
            var timeout = TimeSpan.FromSeconds(ResolveHeartbeatTimeoutSeconds());
            var now = DateTime.UtcNow;
            _deviceRegistry.PruneDisconnectedDevices(now);
            _staleClientBuffer.Clear();
            foreach (var client in _signalingServer.Clients)
            {
                if (now - client.lastSeenUtc > timeout)
                {
                    _staleClientBuffer.Add(client);
                }
            }

            if (_staleClientBuffer.Count == 0)
            {
                return;
            }

            for (var i = 0; i < _staleClientBuffer.Count; i++)
            {
                var stale = _staleClientBuffer[i];
                var isStaleActiveController = string.Equals(stale.clientId, _activeClientId, StringComparison.Ordinal);
                if (isStaleActiveController)
                {
                    ReportFault(
                        RemoteHostFaultCode.ActiveControllerHeartbeatTimeout,
                        RemoteHostFaultSeverity.Warning,
                        "Active controller heartbeat timed out. Releasing control lease and returning to standby.",
                        context: $"clientId={stale.clientId}");
                    if (ShouldStopSessionOnControllerHeartbeatTimeout())
                    {
                        StopSessionInternal(notifyPeers: false);
                    }
                }

                TrySendControlMessage(stale.clientId, new ControlMessage
                {
                    type = "error",
                    error = "heartbeat_timeout",
                },
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                RemoteHostFaultSeverity.Info,
                "Failed to send heartbeat timeout error message.",
                context: $"clientId={stale.clientId}");

                _ = _signalingServer.DisconnectAsync(stale.clientId, System.Net.WebSockets.WebSocketCloseStatus.PolicyViolation, "heartbeat_timeout");
            }

            _staleClientBuffer.Clear();
        }

        private void UpdatePendingActiveControllerDisconnectTimeout()
        {
            if (string.IsNullOrWhiteSpace(_pendingActiveControllerDisconnectClientId))
            {
                return;
            }

            if (!ShouldStopSessionOnControllerDisconnect())
            {
                ClearPendingActiveControllerDisconnect();
                return;
            }

            if (string.IsNullOrWhiteSpace(_activeClientId) || _webrtcSession == null)
            {
                ClearPendingActiveControllerDisconnect();
                return;
            }

            if (!string.Equals(_activeClientId, _pendingActiveControllerDisconnectClientId, StringComparison.Ordinal))
            {
                ClearPendingActiveControllerDisconnect();
                return;
            }

            var elapsedSeconds = (DateTime.UtcNow - _pendingActiveControllerDisconnectAtUtc).TotalSeconds;
            if (elapsedSeconds < ActiveControllerDisconnectGraceSeconds)
            {
                return;
            }

            ReportFault(
                RemoteHostFaultCode.ActiveControllerDisconnected,
                RemoteHostFaultSeverity.Warning,
                "Active controller did not reconnect within grace window. Session was stopped.",
                context: $"clientId={_pendingActiveControllerDisconnectClientId}");

            StopSessionInternal(notifyPeers: false);
            ClearPendingActiveControllerDisconnect();
        }

        private void ClearPendingActiveControllerDisconnect()
        {
            _pendingActiveControllerDisconnectClientId = null;
            _pendingActiveControllerDisconnectDeviceId = null;
            _pendingActiveControllerDisconnectAtUtc = DateTime.MinValue;
        }

        private double ResolveHeartbeatSweepIntervalSeconds()
        {
            if (_settings == null)
            {
                return DefaultHeartbeatSweepIntervalSeconds;
            }

            var configuredSeconds = Math.Max(0.2d, _settings.heartbeatSweepIntervalSeconds);
            if (State == HostRuntimeState.Standby)
            {
                return Math.Min(configuredSeconds, StandbyHeartbeatSweepIntervalSeconds);
            }

            if (State == HostRuntimeState.Streaming)
            {
                return Math.Min(configuredSeconds, StreamingHeartbeatSweepIntervalSeconds);
            }

            return configuredSeconds;
        }

        private double ResolveHeartbeatTimeoutSeconds()
        {
            var configuredSeconds = _settings == null
                ? 2d
                : Math.Max(1d, Math.Min(60d, _settings.heartbeatTimeoutSeconds));

            if (State == HostRuntimeState.Standby)
            {
                return Math.Min(configuredSeconds, StandbyHeartbeatTimeoutSeconds);
            }

            if (State == HostRuntimeState.Streaming)
            {
                return Math.Min(configuredSeconds, StreamingHeartbeatTimeoutSeconds);
            }

            return configuredSeconds;
        }

        private double ResolvePingIntervalSeconds()
        {
            if (_settings == null)
            {
                return DefaultPingIntervalSeconds;
            }

            var configuredSeconds = Math.Max(0.5d, _settings.pingIntervalSeconds);
            if (State == HostRuntimeState.Standby)
            {
                return Math.Min(configuredSeconds, StandbyPingIntervalSeconds);
            }

            return configuredSeconds;
        }

        private long ResolveLatencyWindowMs()
        {
            if (_settings == null)
            {
                return DefaultLatencyWindowMs;
            }

            return Math.Max(200, _settings.latencyAverageWindowMs);
        }

        private long ResolvePendingPingExpireMs()
        {
            if (_settings == null)
            {
                return DefaultPendingPingExpireMs;
            }

            return Math.Max(1000, _settings.pendingPingExpireMs);
        }

        private int ResolveMaxPendingPings()
        {
            if (_settings == null)
            {
                return DefaultMaxPendingPings;
            }

            return Math.Max(16, _settings.maxPendingPings);
        }

        private int ResolveDiscoveryPortOffset()
        {
            if (_settings == null)
            {
                return DefaultDiscoveryPortOffset;
            }

            return Math.Max(1, _settings.discoveryPortOffset);
        }

        private double ResolveMaxReasonableLatencyMs()
        {
            if (_settings == null)
            {
                return DefaultMaxReasonableLatencyMs;
            }

            return Math.Max(500d, _settings.maxReasonableLatencyMs);
        }

        private double ResolveClockOffsetSmoothing()
        {
            if (_settings == null)
            {
                return DefaultClockOffsetSmoothing;
            }

            return Math.Max(0.05d, Math.Min(0.8d, _settings.clockOffsetSmoothing));
        }

        private void ResetLatencyState()
        {
            _latencyEstimator.Reset();
            _displayFrameAgeEstimator.Reset();
            _steadyStateTelemetryTracker.Reset();
        }

        private void SyncStreamingTelemetrySnapshot()
        {
            if (_webrtcSession == null || State != HostRuntimeState.Streaming)
            {
                _steadyStateTelemetryTracker.UpdateSenderThroughput(double.NaN, double.NaN);
                return;
            }

            _steadyStateTelemetryTracker.UpdateSenderThroughput(
                _webrtcSession.OutboundVideoBitrateKbps,
                _webrtcSession.OutboundVideoFramesPerSecond);
        }
    }
}
