using System;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        /// <summary>
        /// Starts standby services (TCP signaling + UDP host-find) and begins advertising host state.
        /// </summary>
        private void StartStandbyCore(RemoteHostSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            lock (_lifecycleGate)
            {
                try
                {
                    _settings = settings;
                    var preferredStandbyPort = NormalizeStandbyPort(settings.standbyPort);
                    _standbyPort = preferredStandbyPort;
                    _inputRouter.SetSensorInjectionEnabled(settings.enableSensors);
                    _inputRouter.SetMaxQueuedTouchBatches(settings.maxQueuedTouchBatches);

                    if (_signalingServer != null)
                    {
                        // Allow live toggling of sensor/host-find flags without forcing full teardown.
                        RestartDiscoveryIfNeeded();
                        EmitLog("Standby already active.");
                        return;
                    }

                    _inputRouter.ResetSessionState();

                    Exception lastPortBindException = null;
                    for (var attempt = 0; attempt < StandbyPortFallbackCount; attempt++)
                    {
                        var candidatePort = preferredStandbyPort + attempt;
                        if (candidatePort < MinBindablePort || candidatePort > MaxBindablePort)
                        {
                            break;
                        }

                        var candidateServer = new SignalingServer
                        {
                            HostStateResolver = ResolveHostState,
                            ManualIpFallbackResolver = () => _settings != null && _settings.enableManualIpFallback,
                            SensorStreamingEnabledResolver = () => _settings != null && _settings.enableSensors,
                            PairingTokenResolver = ResolvePairingTokenForClient,
                        };
                        candidateServer.ClientConnected += OnClientConnected;
                        candidateServer.ClientDisconnected += OnClientDisconnected;
                        candidateServer.MessageReceived += OnControlMessageReceived;

                        try
                        {
                            candidateServer.Start(candidatePort);
                            _signalingServer = candidateServer;
                            _standbyPort = candidatePort;
                            if (candidatePort != preferredStandbyPort)
                            {
                                EmitLog($"Configured standby port {preferredStandbyPort} is unavailable. Using fallback port {_standbyPort}.");
                            }

                            lastPortBindException = null;
                            break;
                        }
                        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse ||
                                                          ex.SocketErrorCode == SocketError.AccessDenied)
                        {
                            lastPortBindException = ex;
                            candidateServer.ClientConnected -= OnClientConnected;
                            candidateServer.ClientDisconnected -= OnClientDisconnected;
                            candidateServer.MessageReceived -= OnControlMessageReceived;
                            candidateServer.Stop();
                        }
                        catch
                        {
                            candidateServer.ClientConnected -= OnClientConnected;
                            candidateServer.ClientDisconnected -= OnClientDisconnected;
                            candidateServer.MessageReceived -= OnControlMessageReceived;
                            candidateServer.Stop();
                            throw;
                        }
                    }

                    if (_signalingServer == null)
                    {
                        if (lastPortBindException != null)
                        {
                            throw new InvalidOperationException(
                                $"Failed to bind standby TCP listener on ports {preferredStandbyPort}-{Math.Min(MaxBindablePort, preferredStandbyPort + StandbyPortFallbackCount - 1)}.",
                                lastPortBindException);
                        }

                        throw new InvalidOperationException("Failed to start standby signaling server.");
                    }

                    RestartDiscoveryIfNeeded();

                    TransitionTo(HostRuntimeState.Standby);
                    TrackPipelineEvent(HostSessionPipelineEvent.StandbyStarted, "start_standby");
                    EmitLog($"Standby started. Port={_standbyPort}");
                }
                catch (Exception ex)
                {
                    ReportFault(
                        RemoteHostFaultCode.StartStandbyFailed,
                        RemoteHostFaultSeverity.Critical,
                        "Failed to start standby host runtime.",
                        ex,
                        context: $"standbyPort={settings.standbyPort}");
                    ForceResetHostStateAfterFault(HostRuntimeState.Stopped);
                }
            }
        }

        /// <summary>
        /// Stops the host entirely and clears current session/device runtime state.
        /// </summary>
        private void StopStandbyCore()
        {
            lock (_lifecycleGate)
            {
                try
                {
                    EmitSafetyCleanupLog(
                        stage: "stop_standby",
                        target: "host_runtime",
                        reason: "standby_stop",
                        fallback: false,
                        cleanupApplied: true);
                    // Stop-standby should not be treated as "close companion app".
                    // We tear down host runtime locally and close signaling socket;
                    // companion remains alive and falls back to standby-wait UI.
                    StopSessionInternal(notifyPeers: false);

                    if (_signalingServer != null)
                    {
                        _signalingServer.ClientConnected -= OnClientConnected;
                        _signalingServer.ClientDisconnected -= OnClientDisconnected;
                        _signalingServer.MessageReceived -= OnControlMessageReceived;
                        _signalingServer.Stop();
                        _signalingServer = null;
                    }

                    _udpDiscoveryResponder?.Stop();
                    _udpDiscoveryResponder = null;

                    _devices.Clear();
                    _leaseState.ReleaseAll();
                    _activeClientId = null;
                    _activeDeviceId = null;
                    _activeSessionId = null;
                    _standbyPort = DefaultStandbyPort;
                    _inputRouter.ResetSessionState();
                    ResetLatencyState();

                    TransitionTo(HostRuntimeState.Stopped);
                    TrackPipelineEvent(HostSessionPipelineEvent.StandbyStopped, "stop_standby");
                    RaiseDevicesChanged();
                    EmitLog("Standby stopped.");
                }
                catch (Exception ex)
                {
                    ReportFault(
                        RemoteHostFaultCode.StopStandbyFailed,
                        RemoteHostFaultSeverity.Error,
                        "Unexpected error while stopping standby runtime.",
                        ex);
                    ForceResetHostStateAfterFault(HostRuntimeState.Stopped);
                }
            }
        }

        private void RefreshDiscoveryCore()
        {
            lock (_lifecycleGate)
            {
                if (_signalingServer == null)
                {
                    EmitLog("Host-find refresh skipped: standby is not running.");
                    RaiseDevicesChanged();
                    return;
                }

                RestartDiscoveryIfNeeded();
                RaiseDevicesChanged();
                EmitLog("Host-find refresh requested.");
            }
        }

        /// <summary>
        /// Applies host-find setting changes without restarting signaling server.
        /// </summary>
        private void RestartDiscoveryIfNeeded()
        {
            _udpDiscoveryResponder?.Stop();
            _udpDiscoveryResponder = null;

            if (_settings == null || !_settings.enableMdnsDiscovery)
            {
                EmitLog("Host-find responder disabled by settings.");
                return;
            }

            try
            {
                _udpDiscoveryResponder = new UdpDiscoveryResponder();
                _udpDiscoveryResponder.LogEmitter = EmitLog;
                _udpDiscoveryResponder.Start(_standbyPort, BuildDiscoverJson, ResolveDiscoveryPortOffset());
            }
            catch (Exception ex)
            {
                _udpDiscoveryResponder?.Stop();
                _udpDiscoveryResponder = null;
                ReportFault(
                    RemoteHostFaultCode.DiscoveryRestartFailed,
                    RemoteHostFaultSeverity.Warning,
                    "Failed to restart host-find responder. Standby continues without host-find.",
                    ex);
            }
        }

        private string BuildDiscoverJson()
        {
            var response = new HostDiscoveryResponse
            {
                hostName = Environment.MachineName,
                hostAddress = ResolveLocalIPv4Address(),
                standbyPort = _standbyPort > 0 ? _standbyPort : DefaultStandbyPort,
                discoveryPort = _udpDiscoveryResponder != null ? _udpDiscoveryResponder.DiscoveryPort : 0,
                enableMdnsDiscovery = _settings != null && _settings.enableMdnsDiscovery,
                enableManualIpFallback = _settings != null && _settings.enableManualIpFallback,
                hostState = ResolveHostState(),
            };
            return JsonUtility.ToJson(response);
        }

        private int NormalizeStandbyPort(int configuredPort)
        {
            var normalized = Mathf.Clamp(configuredPort, MinBindablePort, MaxBindablePort);
            if (normalized != configuredPort)
            {
                EmitLog($"Invalid standby port {configuredPort} adjusted to {normalized}.");
            }

            return normalized;
        }

        private static string ResolveLocalIPv4Address()
        {
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    {
                        return ip.ToString();
                    }
                }
            }
            catch
            {
                // Ignore lookup failures.
            }

            return "127.0.0.1";
        }
    }
}
