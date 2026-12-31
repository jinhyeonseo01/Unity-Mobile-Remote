using System;
using System.Collections.Generic;
using System.Net;
using System.Net.WebSockets;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        // Drops disconnected routes after a short retention window so the device list
        // reflects current connectivity instead of accumulating stale reconnect attempts.
        private void PruneDisconnectedDevices(DateTime nowUtc)
        {
            if (_devices.Count == 0)
            {
                return;
            }

            var removedAny = false;
            var retention = TimeSpan.FromSeconds(DisconnectedDeviceRetentionSeconds);
            _staleDeviceKeyBuffer.Clear();
            foreach (var pair in _devices)
            {
                var device = pair.Value;
                if (device == null || device.connected)
                {
                    continue;
                }

                if (nowUtc - device.lastSeenUtc < retention)
                {
                    continue;
                }

                _staleDeviceKeyBuffer.Add(pair.Key);
            }

            if (_staleDeviceKeyBuffer.Count == 0)
            {
                return;
            }

            for (var i = 0; i < _staleDeviceKeyBuffer.Count; i++)
            {
                removedAny |= _devices.Remove(_staleDeviceKeyBuffer[i]);
            }

            _staleDeviceKeyBuffer.Clear();
            if (removedAny)
            {
                RaiseDevicesChanged();
            }
        }

        // Removes stale disconnected routes for the same physical device when a fresh route is active.
        private void PruneDisconnectedRoutesForDevice(string deviceId, string keepClientId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            _staleRouteKeyBuffer.Clear();
            foreach (var pair in _devices)
            {
                var route = pair.Value;
                if (route == null)
                {
                    continue;
                }

                if (!string.Equals(route.deviceId, deviceId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(route.clientId, keepClientId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (route.connected)
                {
                    continue;
                }

                _staleRouteKeyBuffer.Add(pair.Key);
            }

            for (var i = 0; i < _staleRouteKeyBuffer.Count; i++)
            {
                _devices.Remove(_staleRouteKeyBuffer[i]);
            }

            _staleRouteKeyBuffer.Clear();
        }

        // Keeps one connected route per connection path(usb/wifi/unknown) for one physical device.
        // This prevents route list growth from repeated reconnects on the same transport.
        private void PruneSupersededConnectedRoutesForDevice(string deviceId, string keepClientId)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || _devices.Count == 0)
            {
                return;
            }

            var bestClientByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var bestScoreByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var bestSeenByPath = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

            foreach (var pair in _devices)
            {
                var route = pair.Value;
                if (route == null || !route.connected)
                {
                    continue;
                }

                if (!string.Equals(route.deviceId, deviceId, StringComparison.Ordinal))
                {
                    continue;
                }

                var pathKey = NormalizeConnectionPath(route.connectionPath);
                var score = ResolveConnectedRouteRetentionScore(pair.Key, keepClientId);

                if (!bestClientByPath.TryGetValue(pathKey, out _))
                {
                    bestClientByPath[pathKey] = pair.Key;
                    bestScoreByPath[pathKey] = score;
                    bestSeenByPath[pathKey] = route.lastSeenUtc;
                    continue;
                }

                var currentBestScore = bestScoreByPath[pathKey];
                var currentBestSeen = bestSeenByPath[pathKey];
                if (score > currentBestScore ||
                    (score == currentBestScore && route.lastSeenUtc > currentBestSeen))
                {
                    bestClientByPath[pathKey] = pair.Key;
                    bestScoreByPath[pathKey] = score;
                    bestSeenByPath[pathKey] = route.lastSeenUtc;
                }
            }

            if (bestClientByPath.Count == 0)
            {
                return;
            }

            _staleRouteKeyBuffer.Clear();
            foreach (var pair in _devices)
            {
                var route = pair.Value;
                if (route == null || !route.connected)
                {
                    continue;
                }

                if (!string.Equals(route.deviceId, deviceId, StringComparison.Ordinal))
                {
                    continue;
                }

                var pathKey = NormalizeConnectionPath(route.connectionPath);
                if (!bestClientByPath.TryGetValue(pathKey, out var winnerClientId))
                {
                    continue;
                }

                if (string.Equals(pair.Key, winnerClientId, StringComparison.Ordinal))
                {
                    continue;
                }

                _staleRouteKeyBuffer.Add(pair.Key);
            }

            if (_staleRouteKeyBuffer.Count == 0)
            {
                return;
            }

            var removedCount = 0;
            for (var i = 0; i < _staleRouteKeyBuffer.Count; i++)
            {
                var staleClientId = _staleRouteKeyBuffer[i];
                if (_devices.Remove(staleClientId))
                {
                    removedCount += 1;
                    _ = _signalingServer?.DisconnectAsync(
                        staleClientId,
                        WebSocketCloseStatus.NormalClosure,
                        "superseded_route");
                }
            }

            _staleRouteKeyBuffer.Clear();
            if (removedCount > 0)
            {
                EmitLog($"Pruned superseded connected routes: deviceId={deviceId}, removed={removedCount}");
            }
        }

        private int ResolveConnectedRouteRetentionScore(string clientId, string keepClientId)
        {
            if (!string.IsNullOrWhiteSpace(clientId) &&
                string.Equals(clientId, keepClientId, StringComparison.Ordinal))
            {
                return 3;
            }

            if (!string.IsNullOrWhiteSpace(clientId) &&
                string.Equals(clientId, _activeClientId, StringComparison.Ordinal))
            {
                return 2;
            }

            return 1;
        }

        private static string ResolveStableDeviceGroupKey(RemoteDeviceInfo device, string fallbackKey)
        {
            if (device == null)
            {
                return string.IsNullOrWhiteSpace(fallbackKey) ? string.Empty : fallbackKey;
            }

            if (!string.IsNullOrWhiteSpace(device.deviceId))
            {
                return device.deviceId;
            }

            if (!string.IsNullOrWhiteSpace(device.clientId))
            {
                return device.clientId;
            }

            return string.IsNullOrWhiteSpace(fallbackKey) ? string.Empty : fallbackKey;
        }

        private static bool IsCandidateConnectionPreferred(RemoteDeviceInfo candidate, RemoteDeviceInfo current)
        {
            return CompareConnectionPreference(candidate, current) > 0;
        }

        private static int CompareConnectionPreference(RemoteDeviceInfo left, RemoteDeviceInfo right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            var leftConnected = left != null && left.connected;
            var rightConnected = right != null && right.connected;
            if (leftConnected != rightConnected)
            {
                return leftConnected ? 1 : -1;
            }

            var leftPriority = ResolveConnectionPriority(left);
            var rightPriority = ResolveConnectionPriority(right);
            if (leftPriority != rightPriority)
            {
                return leftPriority.CompareTo(rightPriority);
            }

            var leftSeenUtc = left != null ? left.lastSeenUtc : DateTime.MinValue;
            var rightSeenUtc = right != null ? right.lastSeenUtc : DateTime.MinValue;
            return leftSeenUtc.CompareTo(rightSeenUtc);
        }

        private sealed class DevicePreferenceComparer : IComparer<RemoteDeviceInfo>
        {
            public static readonly DevicePreferenceComparer Instance = new DevicePreferenceComparer();

            private DevicePreferenceComparer()
            {
            }

            public int Compare(RemoteDeviceInfo x, RemoteDeviceInfo y)
            {
                // Descending preference order for UI: connected > route priority > latest seen.
                return CompareConnectionPreference(y, x);
            }
        }

        // Higher priority means "better default route" when no explicit override exists.
        // Current policy: USB(2) > Wi-Fi(1) > unknown(0)
        private static int ResolveConnectionPriority(RemoteDeviceInfo device)
        {
            var path = NormalizeConnectionPath(device != null ? device.connectionPath : null);
            if (path == ConnectionPathUnknown)
            {
                path = ResolveConnectionPath(device != null ? device.remoteAddress : null);
            }

            if (path == ConnectionPathUsb)
            {
                return 2;
            }

            if (path == ConnectionPathWifi)
            {
                return 1;
            }

            return 0;
        }

        private static string NormalizeConnectionPath(string connectionPath)
        {
            if (string.IsNullOrWhiteSpace(connectionPath))
            {
                return ConnectionPathUnknown;
            }

            if (string.Equals(connectionPath, ConnectionPathUsb, StringComparison.OrdinalIgnoreCase))
            {
                return ConnectionPathUsb;
            }

            if (string.Equals(connectionPath, ConnectionPathWifi, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(connectionPath, "wi-fi", StringComparison.OrdinalIgnoreCase))
            {
                return ConnectionPathWifi;
            }

            return ConnectionPathUnknown;
        }

        // Infers route class from signaling socket remote endpoint.
        // Loopback endpoints are treated as USB-tunneled connections.
        private static string ResolveConnectionPath(string remoteAddress)
        {
            var host = ExtractRemoteHost(remoteAddress);
            if (string.IsNullOrWhiteSpace(host))
            {
                return ConnectionPathUnknown;
            }

            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                return ConnectionPathUsb;
            }

            if (!IPAddress.TryParse(host, out var ipAddress))
            {
                return ConnectionPathUnknown;
            }

            return IPAddress.IsLoopback(ipAddress)
                ? ConnectionPathUsb
                : ConnectionPathWifi;
        }

        // Parses host part from endpoint text generated by TcpClient.RemoteEndPoint.
        // Supports IPv4 "host:port" and IPv6 "[host]:port".
        private static string ExtractRemoteHost(string remoteAddress)
        {
            if (string.IsNullOrWhiteSpace(remoteAddress))
            {
                return string.Empty;
            }

            var trimmed = remoteAddress.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                var bracketEnd = trimmed.IndexOf(']');
                if (bracketEnd > 1)
                {
                    return trimmed.Substring(1, bracketEnd - 1);
                }
            }

            var lastColon = trimmed.LastIndexOf(':');
            if (lastColon > 0 && trimmed.IndexOf(':') == lastColon)
            {
                return trimmed.Substring(0, lastColon);
            }

            return trimmed;
        }
    }
}
