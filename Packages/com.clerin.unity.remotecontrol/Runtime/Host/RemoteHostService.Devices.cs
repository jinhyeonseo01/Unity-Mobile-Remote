using System;
using System.Collections.Generic;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        /// <summary>
        /// Returns one row per physical device.
        /// If one device has multiple routes (USB/Wi-Fi), choose preferred variant with this order:
        /// connected > route priority(USB > Wi-Fi > unknown) > latest heartbeat.
        /// </summary>
        private IReadOnlyList<RemoteDeviceInfo> GetDiscoveredDevicesCore()
        {
            lock (_lifecycleGate)
            {
                if (_devices.Count == 0)
                {
                    return Array.Empty<RemoteDeviceInfo>();
                }

                _preferredDeviceByGroupBuffer.Clear();
                foreach (var pair in _devices)
                {
                    var route = pair.Value;
                    if (route == null)
                    {
                        continue;
                    }

                    var groupKey = ResolveStableDeviceGroupKey(route, pair.Key);
                    if (string.IsNullOrWhiteSpace(groupKey))
                    {
                        continue;
                    }

                    if (_preferredDeviceByGroupBuffer.TryGetValue(groupKey, out var currentPreferred))
                    {
                        if (IsCandidateConnectionPreferred(route, currentPreferred))
                        {
                            _preferredDeviceByGroupBuffer[groupKey] = route;
                        }
                    }
                    else
                    {
                        _preferredDeviceByGroupBuffer[groupKey] = route;
                    }
                }

                if (_preferredDeviceByGroupBuffer.Count == 0)
                {
                    return Array.Empty<RemoteDeviceInfo>();
                }

                _deviceSortBuffer.Clear();
                foreach (var preferred in _preferredDeviceByGroupBuffer.Values)
                {
                    if (preferred != null)
                    {
                        _deviceSortBuffer.Add(preferred);
                    }
                }

                _deviceSortBuffer.Sort(DevicePreferenceComparer.Instance);
                var clones = new List<RemoteDeviceInfo>(_deviceSortBuffer.Count);
                for (var i = 0; i < _deviceSortBuffer.Count; i++)
                {
                    clones.Add(_deviceSortBuffer[i].Clone());
                }

                return clones;
            }
        }

        /// <summary>
        /// Returns all active/inactive route variants for one physical device.
        /// Used by editor UI route selector and explicit route start.
        /// </summary>
        private IReadOnlyList<RemoteDeviceInfo> GetDeviceConnectionsCore(string deviceId)
        {
            lock (_lifecycleGate)
            {
                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    return Array.Empty<RemoteDeviceInfo>();
                }

                var normalizedDeviceId = ResolveDeviceIdFromSelection(deviceId);
                if (string.IsNullOrWhiteSpace(normalizedDeviceId))
                {
                    return Array.Empty<RemoteDeviceInfo>();
                }

                var connections = new List<RemoteDeviceInfo>();
                foreach (var route in _devices.Values)
                {
                    if (route == null)
                    {
                        continue;
                    }

                    if (!string.Equals(route.deviceId, normalizedDeviceId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!route.connected)
                    {
                        continue;
                    }

                    connections.Add(route.Clone());
                }

                if (connections.Count == 0)
                {
                    return Array.Empty<RemoteDeviceInfo>();
                }

                connections.Sort(DevicePreferenceComparer.Instance);
                return connections;
            }
        }

        private void UpsertDeviceFromClientConnection(SignalingServer.ClientConnection client)
        {
            EnsureDevice(client.clientId, info => ApplyClientConnectionToDeviceInfo(info, client));
        }

        private void EnsureDevice(string key, Action<RemoteDeviceInfo> update)
        {
            if (!_devices.TryGetValue(key, out var info))
            {
                info = new RemoteDeviceInfo();
                _devices[key] = info;
            }

            update?.Invoke(info);
            RaiseDevicesChanged();
        }

        /// <summary>
        /// Resolves one concrete connection route for session start.
        /// - explicit preferred route(clientId) if valid/connected
        /// - otherwise auto selection (USB-preferred ordering)
        /// </summary>
        private RemoteDeviceInfo ResolvePreferredSessionDevice(string selectedDeviceId, string preferredClientId)
        {
            if (string.IsNullOrWhiteSpace(selectedDeviceId))
            {
                return null;
            }

            var normalizedDeviceId = ResolveDeviceIdFromSelection(selectedDeviceId);
            if (string.IsNullOrWhiteSpace(normalizedDeviceId))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(preferredClientId) &&
                _devices.TryGetValue(preferredClientId, out var preferredRoute) &&
                preferredRoute.connected &&
                string.Equals(preferredRoute.deviceId, normalizedDeviceId, StringComparison.Ordinal))
            {
                return preferredRoute;
            }

            RemoteDeviceInfo bestRoute = null;
            foreach (var route in _devices.Values)
            {
                if (route == null)
                {
                    continue;
                }

                if (!string.Equals(route.deviceId, normalizedDeviceId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (bestRoute == null || IsCandidateConnectionPreferred(route, bestRoute))
                {
                    bestRoute = route;
                }
            }

            if (bestRoute != null)
            {
                return bestRoute;
            }

            return _devices.TryGetValue(selectedDeviceId, out var byClientId)
                ? byClientId
                : null;
        }

        // Session-start gate:
        // Device list "connected" means hello-authenticated control route.
        // Re-check signaling liveness and recent heartbeat before entering WebRTC start.
        private bool IsRouteReadyForSessionStart(RemoteDeviceInfo route, string requestedDeviceId)
        {
            var readiness = EvaluateAuthenticatedRouteReadiness(
                requestedDeviceId,
                route != null ? route.clientId : null);
            if (readiness.CanStartSession)
            {
                return true;
            }

            switch (readiness.State)
            {
                case AuthenticatedRouteReadinessState.SignalingDisconnected:
                    EmitLog(
                        $"Cannot start session: signaling route not connected " +
                        $"({requestedDeviceId}, clientId={readiness.Route?.clientId}).");
                    return false;
                case AuthenticatedRouteReadinessState.HeartbeatStale:
                    EmitLog(
                        $"Cannot start session: route heartbeat stale " +
                        $"({requestedDeviceId}, clientId={readiness.Route?.clientId}).");
                    return false;
                default:
                    EmitLog($"Cannot start session: device not connected ({requestedDeviceId}).");
                    return false;
            }
        }

        /// <summary>
        /// Normalizes selection key to physical device id.
        /// Accepts either deviceId or transient clientId.
        /// </summary>
        private string ResolveDeviceIdFromSelection(string selectedDeviceId)
        {
            if (string.IsNullOrWhiteSpace(selectedDeviceId))
            {
                return string.Empty;
            }

            if (_devices.TryGetValue(selectedDeviceId, out var byClientId))
            {
                if (!string.IsNullOrWhiteSpace(byClientId.deviceId))
                {
                    return byClientId.deviceId;
                }

                if (!string.IsNullOrWhiteSpace(byClientId.clientId))
                {
                    return byClientId.clientId;
                }
            }

            return selectedDeviceId;
        }

        private void ApplyClientConnectionToDeviceInfo(RemoteDeviceInfo device, SignalingServer.ClientConnection client)
        {
            device.clientId = client.clientId;
            device.deviceId = ResolveClientDeviceId(client);
            device.displayName = ResolveClientDisplayName(client);
            device.platform = client.platform;
            device.appVersion = client.appVersion;
            device.supportsTouch = client.supportsTouch;
            device.supportsSensors = client.supportsSensors;
            device.screenWidth = client.screenWidth;
            device.screenHeight = client.screenHeight;
            device.remoteAddress = client.remoteAddress;
            device.connectionPath = ResolveConnectionPath(client.remoteAddress);
            device.connectedAtUtc = client.connectedAtUtc;
            device.connected = true;
            device.lastSeenUtc = DateTime.UtcNow;
            device.lastHelloAtUtc = client.lastHelloAtUtc;
            device.lastHelloDisplaySignature = client.lastHelloDisplaySignature;
        }

        private static string ResolveClientDeviceId(SignalingServer.ClientConnection client)
        {
            return string.IsNullOrWhiteSpace(client.deviceId)
                ? client.clientId
                : client.deviceId;
        }

        private static string ResolveClientDisplayName(SignalingServer.ClientConnection client)
        {
            return string.IsNullOrWhiteSpace(client.displayName)
                ? client.remoteAddress
                : client.displayName;
        }
    }
}
