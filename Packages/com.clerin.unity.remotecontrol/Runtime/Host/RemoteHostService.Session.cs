using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        private bool TryStartSessionCore(string deviceId)
        {
            return TryStartSessionCore(deviceId, null);
        }

        private bool TryStartSessionCore(string deviceId, string preferredClientId)
        {
            return TryStartSessionCore(deviceId, preferredClientId, forceRestart: false, bypassFreshHelloGate: false);
        }

        private bool TryStartSessionCore(string deviceId, string preferredClientId, bool forceRestart)
        {
            return TryStartSessionCore(deviceId, preferredClientId, forceRestart, bypassFreshHelloGate: false);
        }

        private bool TryStartSessionCore(string deviceId, string preferredClientId, bool forceRestart, bool bypassFreshHelloGate)
        {
            lock (_lifecycleGate)
            {
                if (_signalingServer == null || _settings == null)
                {
                    EmitLog("Cannot start session: standby is not running.");
                    return false;
                }

                if (!Application.isPlaying)
                {
                    EmitLog("Cannot start session: enter Play mode first.");
                    return false;
                }

                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    EmitLog("Cannot start session: missing device id.");
                    return false;
                }

                var device = ResolvePreferredSessionDevice(deviceId, preferredClientId);
                if (!IsRouteReadyForSessionStart(device, deviceId))
                {
                    return false;
                }

                if (!bypassFreshHelloGate &&
                    _sessionRouteCoordinator.ShouldWaitForFreshHelloBeforeFirstAutoResolutionStart(
                        device,
                        forceRestart,
                        _webrtcSession != null,
                        _settings.resolutionMode))
                {
                    QueueDeferredSessionStartAwaitingFreshHello(device.deviceId, device.clientId);
                    EmitLog(
                        $"Deferring session start until fresh hello arrives: device={device.deviceId}, route={device.clientId}, " +
                        $"fallback={Math.Round(FreshHelloDeferredStartTimeoutSeconds * 1000d)}ms.");
                    return true;
                }

                if (!forceRestart &&
                    _webrtcSession != null &&
                    _webrtcSession.IsConnected &&
                    string.Equals(_activeDeviceId, device.deviceId, StringComparison.Ordinal) &&
                    string.Equals(_activeClientId, device.clientId, StringComparison.Ordinal))
                {
                    EmitLog($"Start session skipped: already active for device {_activeDeviceId} on route {_activeClientId}.");
                    return true;
                }

                if (!_leaseState.Acquire(device.deviceId))
                {
                    EmitLog($"Cannot start session: lease held by {_leaseState.ControllerDeviceId}.");
                    return false;
                }

                StopSessionInternal(notifyPeers: !forceRestart);

                if (!_leaseState.Acquire(device.deviceId))
                {
                    EmitLog($"Cannot start session after reset: lease held by {_leaseState.ControllerDeviceId}.");
                    return false;
                }

                _activeClientId = device.clientId;
                _activeDeviceId = device.deviceId;
                _activeSessionId = Guid.NewGuid().ToString("N");
                _activeSessionScreenWidth = Math.Max(0, device.screenWidth);
                _activeSessionScreenHeight = Math.Max(0, device.screenHeight);
                ResetSessionBootstrapMilestones();
                EmitSessionBootstrapMilestone("session_bootstrap_started");
                _inputRouter.SetSensorInjectionEnabled(_settings.enableSensors);
                _inputRouter.ResetSessionState();
                ResetLatencyState();
                _runtimePolicy.Apply(_settings, EmitLog);

                if (_settings.enableSensors && !device.supportsSensors)
                {
                    EmitLog($"Device {_activeDeviceId} reports no sensor support. Running touch-only.");
                }

                try
                {
                    _webrtcSession = new WebRtcHostSession(_settings, device.screenWidth, device.screenHeight);
                    _webrtcSession.LocalSdpReady += OnLocalSdpReady;
                    _webrtcSession.LocalIceCandidateReady += OnLocalIceCandidateReady;
                    _webrtcSession.InputBinaryReceived += OnInputBinaryReceived;
                    _webrtcSession.StatusChanged += OnWebRtcStatusChanged;
                    EmitSessionBootstrapMilestone("webrtc_session_created");
                    _webrtcSession.Start();
                }
                catch (Exception ex)
                {
                    ReportFault(
                        RemoteHostFaultCode.WebRtcSessionFailed,
                        RemoteHostFaultSeverity.Error,
                        "Failed to initialize WebRTC host session.",
                        ex,
                        context: $"deviceId={device.deviceId}");
                    StopSessionInternal(notifyPeers: false);
                    return false;
                }

                if (_settings.resolutionMode == VideoResolutionMode.AutoMobileAspect)
                {
                    EmitLog($"Auto resolution with device aspect {device.screenWidth}x{device.screenHeight}.");
                }

                if (_settings.qualityMode == VideoQualityMode.Manual)
                {
                    EmitLog($"Manual quality profile: {_settings.manualMinBitrateKbps}-{_settings.manualMaxBitrateKbps} kbps.");
                }
                else
                {
                    EmitLog($"Auto quality profile: {_settings.autoQualityProfile}.");
                }

                EmitLog($"Companion video buffer: {ResolveCompanionVideoBufferFrames()} frame(s).");
                EmitLog($"Companion decode-only diagnostics: {((_settings != null && _settings.companionDecodeOnlyMode) ? "enabled" : "disabled")}.");

                var sentLease = TrySendControlMessage(_activeClientId, new ControlMessage
                {
                    type = "lease_granted",
                    sessionId = _activeSessionId,
                    selectedDeviceId = _activeDeviceId,
                },
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                RemoteHostFaultSeverity.Error,
                "Failed to send lease_granted control message.",
                context: $"clientId={_activeClientId}; sessionId={_activeSessionId}");

                var sentStart = TrySendControlMessage(_activeClientId, new ControlMessage
                {
                    type = "start_session",
                    sessionId = _activeSessionId,
                    selectedDeviceId = _activeDeviceId,
                    enableSensors = _settings.enableSensors ? 1 : 0,
                    decodeOnlyVideo = _settings != null && _settings.companionDecodeOnlyMode ? 1 : 0,
                    videoBufferFrames = ResolveCompanionVideoBufferFrames(),
                    videoBufferMs = ResolveLegacyCompanionVideoBufferMs(),
                    targetFrameRate = ResolveCompanionTargetFrameRate(),
                    pairingToken = _settings.enablePairingToken ? _settings.pairingToken : string.Empty,
                },
                RemoteHostFaultCode.ControlMessageHandlingFailed,
                RemoteHostFaultSeverity.Error,
                "Failed to send start_session control message.",
                context: $"clientId={_activeClientId}; sessionId={_activeSessionId}");

                if (!sentLease || !sentStart)
                {
                    StopSessionInternal(notifyPeers: false);
                    return false;
                }

                ClearPendingDeferredSessionStart();
                TransitionTo(HostRuntimeState.Streaming);
                TrackPipelineEvent(HostSessionPipelineEvent.SessionStarted, $"session_started:{_activeDeviceId}");
                EmitLog($"Session started for device {_activeDeviceId}.");
                return true;
            }
        }

        private void StopSessionCore()
        {
            lock (_lifecycleGate)
            {
                StopSessionInternal(notifyPeers: true);
            }
        }

        private void OnLocalSdpReady(string sdpType, string sdp)
        {
            if (_signalingServer == null || string.IsNullOrWhiteSpace(_activeClientId))
            {
                return;
            }

            if (string.Equals(sdpType, "offer", StringComparison.OrdinalIgnoreCase))
            {
                EmitSessionBootstrapMilestoneOnce(ref _sessionBootstrapOfferSentLogged, "offer_sent");
            }

            TrySendControlMessage(_activeClientId, new ControlMessage
            {
                type = sdpType,
                sessionId = _activeSessionId,
                sdpType = sdpType,
                sdp = sdp,
                enableSensors = _settings != null && _settings.enableSensors ? 1 : 0,
                decodeOnlyVideo = _settings != null && _settings.companionDecodeOnlyMode ? 1 : 0,
                videoBufferFrames = ResolveCompanionVideoBufferFrames(),
                videoBufferMs = ResolveLegacyCompanionVideoBufferMs(),
                targetFrameRate = ResolveCompanionTargetFrameRate(),
                pairingToken = ResolvePairingTokenForClient(),
            },
            RemoteHostFaultCode.ControlMessageHandlingFailed,
            RemoteHostFaultSeverity.Warning,
            "Failed to send local SDP to active client.",
            context: $"clientId={_activeClientId}; sessionId={_activeSessionId}; sdpType={sdpType}");
        }

        private void OnLocalIceCandidateReady(string candidate, string sdpMid, int sdpMLineIndex)
        {
            if (_signalingServer == null || string.IsNullOrWhiteSpace(_activeClientId))
            {
                return;
            }

            TrySendControlMessage(_activeClientId, new ControlMessage
            {
                type = "ice_candidate",
                sessionId = _activeSessionId,
                candidate = candidate,
                sdpMid = sdpMid,
                sdpMLineIndex = sdpMLineIndex,
                pairingToken = ResolvePairingTokenForClient(),
            },
            RemoteHostFaultCode.ControlMessageHandlingFailed,
            RemoteHostFaultSeverity.Warning,
            "Failed to send local ICE candidate to active client.",
            context: $"clientId={_activeClientId}; sessionId={_activeSessionId}");
        }

        private void OnInputBinaryReceived(byte[] payload)
        {
            try
            {
                _inputRouter.EnqueueBinary(payload);
            }
            catch (Exception ex)
            {
                ReportFault(
                    RemoteHostFaultCode.InputProcessingFailed,
                    RemoteHostFaultSeverity.Error,
                    "Failed to enqueue incoming input payload.",
                    ex,
                    context: $"payloadLength={(payload != null ? payload.Length : 0)}");
            }
        }

        private void OnWebRtcStatusChanged(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return;
            }

            var signal = HostWebRtcStatusClassifier.Classify(status);
            _steadyStateTelemetryTracker.ApplyStreamingStatus(signal.RawStatus);
            RouteWebRtcStatus(signal);

            switch (signal.Kind)
            {
                case HostWebRtcStatusSignalKind.OfferRequested:
                    EmitSessionBootstrapMilestoneOnce(ref _sessionBootstrapOfferRequestedLogged, "offer_requested");
                    return;

                case HostWebRtcStatusSignalKind.AnswerApplied:
                    EmitSessionBootstrapMilestoneOnce(ref _sessionBootstrapAnswerAppliedLogged, "answer_applied");
                    return;

                case HostWebRtcStatusSignalKind.PeerDisconnected:
                    lock (_lifecycleGate)
                    {
                        if (_webrtcSession == null ||
                            string.IsNullOrWhiteSpace(_activeDeviceId) ||
                            string.IsNullOrWhiteSpace(_activeClientId) ||
                            _signalingServer == null ||
                            !_signalingServer.IsClientConnected(_activeClientId))
                        {
                            return;
                        }

                        QueueDeferredSessionRestart(_activeDeviceId, _activeClientId, "peer_disconnected");
                    }

                    return;

                case HostWebRtcStatusSignalKind.DynamicReconfigureTrackReplaced:
                    BeginPendingDynamicReconfigureValidation(signal.RawStatus);
                    return;

                case HostWebRtcStatusSignalKind.DynamicReconfigureReady:
                    TryApplyDynamicReconfigureResolution(signal.RawStatus);
                    ClearPendingDynamicVideoReconfigureValidation();
                    return;

                case HostWebRtcStatusSignalKind.DynamicReconfigureFallbackStableStreamReady:
                case HostWebRtcStatusSignalKind.DynamicReconfigureFallbackRestart:
                    ClearPendingDynamicVideoReconfigureValidation();
                    return;

                case HostWebRtcStatusSignalKind.FailureOrClosed:
                    ReportFault(
                        RemoteHostFaultCode.WebRtcSessionFailed,
                        RemoteHostFaultSeverity.Warning,
                        "WebRTC status indicates failure/closed state.",
                        context: signal.RawStatus);

                    if ((_settings == null || _settings.stopSessionOnWebRtcFault) && _webrtcSession != null)
                    {
                        lock (_lifecycleGate)
                        {
                            QueueDeferredSessionStop(notifyPeers: true, $"webrtc_status:{signal.RawStatus}");
                        }
                    }

                    return;
            }
        }

        private void RouteWebRtcStatus(HostWebRtcStatusSignal signal)
        {
            if (signal.IsDiagnosticsOnly)
            {
                RaiseStreamingStatusEmitted(signal.RawStatus);
                return;
            }

            EmitLog($"WebRTC: {signal.RawStatus}");
        }

        private void QueueDeferredSessionStartAwaitingFreshHello(string deviceId, string clientId)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(clientId))
            {
                return;
            }

            _pendingDeferredSessionStart = true;
            _pendingDeferredSessionStartDeviceId = deviceId;
            _pendingDeferredSessionStartClientId = clientId;
            _pendingDeferredSessionStartDeadlineAtUtc = DateTime.UtcNow.AddSeconds(FreshHelloDeferredStartTimeoutSeconds);
        }

        private void ClearPendingDeferredSessionStart()
        {
            _pendingDeferredSessionStart = false;
            _pendingDeferredSessionStartDeviceId = null;
            _pendingDeferredSessionStartClientId = null;
            _pendingDeferredSessionStartDeadlineAtUtc = DateTime.MinValue;
        }

        private void ProcessDeferredSessionStart()
        {
            var pendingDeviceId = _pendingDeferredSessionStartDeviceId;
            var pendingClientId = _pendingDeferredSessionStartClientId;
            if (string.IsNullOrWhiteSpace(pendingDeviceId) || string.IsNullOrWhiteSpace(pendingClientId))
            {
                ClearPendingDeferredSessionStart();
                return;
            }

            if (!Application.isPlaying || _signalingServer == null)
            {
                EmitLog("Deferred session start skipped because runtime is not ready.");
                ClearPendingDeferredSessionStart();
                return;
            }

            if (_webrtcSession != null || State == HostRuntimeState.Streaming)
            {
                ClearPendingDeferredSessionStart();
                return;
            }

            if (!_devices.TryGetValue(pendingClientId, out var route) || route == null || !route.connected)
            {
                EmitLog($"Deferred session start canceled because route is no longer connected ({pendingDeviceId}, {pendingClientId}).");
                ClearPendingDeferredSessionStart();
                return;
            }

            if (_sessionRouteCoordinator.HasFreshHelloSinceConnect(route))
            {
                ClearPendingDeferredSessionStart();
                EmitLog(
                    $"Fresh hello received for deferred session start: device={pendingDeviceId}, route={pendingClientId}, " +
                    $"display={route.lastHelloDisplaySignature ?? "-"}.");
                if (!TryStartSessionCore(pendingDeviceId, pendingClientId, forceRestart: false, bypassFreshHelloGate: true))
                {
                    EmitLog($"Deferred session start failed after fresh hello ({pendingDeviceId}, {pendingClientId}).");
                }
                return;
            }

            if (_pendingDeferredSessionStartDeadlineAtUtc > DateTime.UtcNow)
            {
                return;
            }

            ClearPendingDeferredSessionStart();
            EmitLog(
                $"Fresh hello did not arrive in time; starting session with current route state ({pendingDeviceId}, {pendingClientId}).");
            if (!TryStartSessionCore(pendingDeviceId, pendingClientId, forceRestart: false, bypassFreshHelloGate: true))
            {
                EmitLog($"Deferred session start fallback failed ({pendingDeviceId}, {pendingClientId}).");
            }
        }

        private int ResolveCompanionVideoBufferFrames()
        {
            if (_settings == null)
            {
                return 1;
            }

            int configuredBufferFrames;
            if (_settings.qualityMode == VideoQualityMode.Manual)
            {
                configuredBufferFrames = _settings.manualVideoBufferFrames;
            }
            else
            {
                configuredBufferFrames = _settings.autoQualityProfile switch
                {
                    VideoAutoProfile.LowLatency => _settings.lowLatencyVideoBufferFrames,
                    VideoAutoProfile.Quality => _settings.qualityVideoBufferFrames,
                    _ => _settings.balancedVideoBufferFrames,
                };
            }

            return NormalizeCompanionVideoBufferFrames(configuredBufferFrames);
        }

        private int ResolveLegacyCompanionVideoBufferMs()
        {
            var frames = ResolveCompanionVideoBufferFrames();
            return frames <= 1 ? 0 : 20;
        }

        private int ResolveCompanionTargetFrameRate()
        {
            var configuredTarget = _settings != null ? _settings.targetFrameRate : 60;
            if (configuredTarget <= 0)
            {
                configuredTarget = 60;
            }

            return Mathf.Clamp(configuredTarget, 15, 240);
        }

        private static int NormalizeCompanionVideoBufferFrames(int configuredValue)
        {
            if (configuredValue > 8)
            {
                return 2;
            }

            if (configuredValue < 0)
            {
                return 0;
            }

            return Mathf.Clamp(configuredValue, 0, 8);
        }
    }
}
