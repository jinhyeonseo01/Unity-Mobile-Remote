using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private readonly List<RemoteDeviceInfo> _filteredDevices = new List<RemoteDeviceInfo>(64);

        private VisualElement CreateDeviceCard(RemoteDeviceInfo device)
        {
            var host = RemoteHostEditorBootstrap.Host;
            var connectionOptions = host.GetDeviceConnections(device.deviceId);
            var preferredRoute = ResolvePreferredDeviceRoute(device, connectionOptions);
            var isSelected = string.Equals(_controller.SelectedDeviceId, device.deviceId, StringComparison.Ordinal);
            var isRunning = device.connected &&
                            isSelected &&
                            host.State == HostRuntimeState.Streaming &&
                            EditorApplication.isPlaying;
            var statusTone = !device.connected
                ? UiStatusTone.Failure
                : (isRunning ? UiStatusTone.Running : UiStatusTone.Success);
            var statusLabel = !device.connected ? "Disconnected" : (isRunning ? "Running" : "Connected");

            var card = RemoteControlWindowChrome.CreateSectionCard(
                $"{device.displayName} [{device.platform}]",
                isSelected ? "Currently selected target device." : "Select target, route, and per-device session action here.",
                out _,
                out _);
            card.style.backgroundColor = isSelected
                ? new StyleColor(new Color(0.17f, 0.24f, 0.31f, 1f))
                : new StyleColor(RemoteControlWindowChrome.PanelBackground);

            var badgeRow = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    marginBottom = 6f,
                },
            };
            badgeRow.Add(RemoteControlWindowChrome.CreateStatusBadge(statusLabel, statusTone));
            badgeRow.Add(RemoteControlWindowChrome.CreateStatusBadge(BuildDevicePathLabel(preferredRoute), UiStatusTone.Neutral));
            card.Add(badgeRow);

            card.Add(RemoteControlWindowChrome.CreateKeyValueRow("Device ID", device.deviceId, out _));
            card.Add(RemoteControlWindowChrome.CreateKeyValueRow("Version", string.IsNullOrWhiteSpace(device.appVersion) ? "-" : device.appVersion, out _));
            card.Add(RemoteControlWindowChrome.CreateKeyValueRow("Capabilities", $"Touch={device.supportsTouch}, Sensors={device.supportsSensors}", out _));
            card.Add(RemoteControlWindowChrome.CreateKeyValueRow(
                "Screen",
                device.screenWidth > 0 && device.screenHeight > 0 ? $"{device.screenWidth}x{device.screenHeight}" : "-",
                out _));

            if (connectionOptions.Count > 1)
            {
                card.Add(CreateRouteSelector(device.deviceId, connectionOptions));
            }

            var actionRow = new VisualElement
            {
                style =
                {
                    flexDirection = RemoteControlWindowLayoutPolicy.UseVerticalActionLayout(_layoutMode)
                        ? FlexDirection.Column
                        : FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    marginTop = 6f,
                },
            };

            var selectButton = RemoteControlWindowChrome.CreateActionButton(
                isSelected ? "Selected Target" : "Select Target",
                isSelected ? UiStatusTone.Success : UiStatusTone.Running,
                () =>
                {
                    _controller.SelectedDeviceId = device.deviceId;
                    RefreshUi();
                });
            actionRow.Add(selectButton);

            var prepareButton = RemoteControlWindowChrome.CreateActionButton("Prepare Next Play", UiStatusTone.Neutral, () =>
            {
                RemoteHostEditorBootstrap.PrepareSessionForNextPlay(device.deviceId);
                RefreshUi();
            });
            actionRow.Add(prepareButton);

            var startSessionButton = RemoteControlWindowChrome.CreateActionButton("Start Session", UiStatusTone.Running, () =>
            {
                _controller.SelectedDeviceId = device.deviceId;
                RemoteHostEditorBootstrap.TryStartSession(device.deviceId);
                RefreshUi();
            });
            SetInteractiveButtonEnabled(
                startSessionButton,
                IsSessionStartAvailable(
                    host.State,
                    EditorApplication.isPlaying,
                    device.deviceId,
                    device.connected));
            actionRow.Add(startSessionButton);
            card.Add(actionRow);

            return card;
        }

        private VisualElement CreateRouteSelector(string deviceId, IReadOnlyList<RemoteDeviceInfo> routes)
        {
            var container = new VisualElement
            {
                style =
                {
                    marginBottom = 8f,
                },
            };

            var options = new List<string>(routes.Count + 1) { "Auto (USB priority)" };
            for (var i = 0; i < routes.Count; i++)
            {
                options.Add(BuildConnectionOptionLabel(routes[i]));
            }

            var preferredClientId = _controller.GetPreferredRouteClientId(deviceId);
            var selectedIndex = 0;
            if (!string.IsNullOrWhiteSpace(preferredClientId))
            {
                for (var i = 0; i < routes.Count; i++)
                {
                    if (string.Equals(routes[i].clientId, preferredClientId, StringComparison.Ordinal))
                    {
                        selectedIndex = i + 1;
                        break;
                    }
                }
            }

            var popup = new PopupField<string>("Route", options, selectedIndex);
            popup.RegisterValueChangedCallback(evt =>
            {
                var nextIndex = options.IndexOf(evt.newValue);
                if (nextIndex <= 0)
                {
                    _controller.SetPreferredRouteClientId(deviceId, string.Empty);
                }
                else
                {
                    var selectedRoute = routes[Mathf.Clamp(nextIndex - 1, 0, routes.Count - 1)];
                    _controller.SetPreferredRouteClientId(deviceId, selectedRoute.clientId);
                }

                RefreshUi();
            });
            container.Add(popup);
            return container;
        }

        private static void BuildFilteredDevices(IReadOnlyList<RemoteDeviceInfo> source, string filter, List<RemoteDeviceInfo> destination)
        {
            destination?.Clear();
            if (destination == null || source == null || source.Count == 0)
            {
                return;
            }

            for (var i = 0; i < source.Count; i++)
            {
                var device = source[i];
                if (device == null || !MatchesDeviceFilter(device, filter))
                {
                    continue;
                }

                destination.Add(device);
            }
        }

        private static bool MatchesDeviceFilter(RemoteDeviceInfo device, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
            {
                return true;
            }

            var query = filter.Trim();
            return ContainsIgnoreCase(device.displayName, query) ||
                   ContainsIgnoreCase(device.deviceId, query) ||
                   ContainsIgnoreCase(device.platform, query) ||
                   ContainsIgnoreCase(device.appVersion, query);
        }

        private static bool ContainsIgnoreCase(string value, string query)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                   value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private RemoteDeviceInfo ResolvePreferredDeviceRoute(RemoteDeviceInfo fallback, IReadOnlyList<RemoteDeviceInfo> routes)
        {
            if (fallback == null)
            {
                return null;
            }

            if (routes == null || routes.Count == 0)
            {
                return fallback;
            }

            var preferredClientId = _controller.GetPreferredRouteClientId(fallback.deviceId);
            if (!string.IsNullOrWhiteSpace(preferredClientId))
            {
                for (var i = 0; i < routes.Count; i++)
                {
                    if (string.Equals(routes[i].clientId, preferredClientId, StringComparison.Ordinal))
                    {
                        return routes[i];
                    }
                }
            }

            return routes[0];
        }

        private static string BuildDevicePathLabel(RemoteDeviceInfo device)
        {
            if (device == null)
            {
                return "-";
            }

            var displayPath = ResolveConnectionPathName(device.connectionPath);
            return string.IsNullOrWhiteSpace(device.remoteAddress)
                ? displayPath
                : $"{displayPath} ({device.remoteAddress})";
        }

        private static string ResolveConnectionPathName(string connectionPath)
        {
            if (string.Equals(connectionPath, "usb", StringComparison.OrdinalIgnoreCase))
            {
                return "USB";
            }

            if (string.Equals(connectionPath, "wifi", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(connectionPath, "wi-fi", StringComparison.OrdinalIgnoreCase))
            {
                return "Wi-Fi";
            }

            return "Unknown";
        }

        private static string BuildConnectionOptionLabel(RemoteDeviceInfo route)
        {
            if (route == null)
            {
                return "-";
            }

            var path = ResolveConnectionPathName(route.connectionPath);
            var state = route.connected ? "Connected" : "Disconnected";
            var address = string.IsNullOrWhiteSpace(route.remoteAddress) ? "-" : route.remoteAddress;
            return $"{path} | {state} | {address}";
        }

        private static string FormatMobileRxMetric(double kbps, double fps)
        {
            if (double.IsNaN(kbps) || double.IsInfinity(kbps) || kbps < 0d)
            {
                return "-";
            }

            var bitrateText = kbps >= 1000d
                ? $"{kbps / 1000d:F2} Mbps"
                : $"{kbps:F0} kbps";
            if (double.IsNaN(fps) || double.IsInfinity(fps) || fps <= 0d)
            {
                return bitrateText;
            }

            return $"{bitrateText} @ {fps:F0} fps";
        }

        private static UiStatusTone ResolveHostStateTone(HostRuntimeState state)
        {
            return state switch
            {
                HostRuntimeState.Streaming => UiStatusTone.Running,
                HostRuntimeState.Standby => UiStatusTone.Success,
                _ => UiStatusTone.Neutral,
            };
        }
    }
}
