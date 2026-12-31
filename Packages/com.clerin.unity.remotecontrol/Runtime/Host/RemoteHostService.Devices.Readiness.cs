using System;
using System.Net.WebSockets;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class RemoteHostService
    {
        internal enum AuthenticatedRouteReadinessState
        {
            MissingSelection = 0,
            NoAuthenticatedRoute = 1,
            SignalingDisconnected = 2,
            HeartbeatStale = 3,
            Ready = 4,
        }

        internal readonly struct AuthenticatedRouteReadiness
        {
            public AuthenticatedRouteReadiness(
                string requestedSelectionId,
                string normalizedDeviceId,
                string preferredClientId,
                RemoteDeviceInfo route,
                AuthenticatedRouteReadinessState state,
                string reason)
            {
                RequestedSelectionId = requestedSelectionId ?? string.Empty;
                NormalizedDeviceId = normalizedDeviceId ?? string.Empty;
                PreferredClientId = preferredClientId ?? string.Empty;
                Route = route;
                State = state;
                Reason = reason ?? string.Empty;
            }

            public string RequestedSelectionId { get; }
            public string NormalizedDeviceId { get; }
            public string PreferredClientId { get; }
            public RemoteDeviceInfo Route { get; }
            public AuthenticatedRouteReadinessState State { get; }
            public string Reason { get; }

            public bool HasAuthenticatedRoute => Route != null && Route.connected;
            public bool CanStartSession => State == AuthenticatedRouteReadinessState.Ready;
            public bool CanApplyGameViewResolution =>
                CanStartSession &&
                Route != null &&
                Route.screenWidth > 0 &&
                Route.screenHeight > 0;
        }

        internal readonly struct AuthenticatedRouteReadinessSnapshot
        {
            public AuthenticatedRouteReadinessSnapshot(
                AuthenticatedRouteReadiness selectedRouteReadiness,
                int authenticatedRouteCount)
            {
                SelectedRouteReadiness = selectedRouteReadiness;
                AuthenticatedRouteCount = Math.Max(0, authenticatedRouteCount);
            }

            public AuthenticatedRouteReadiness SelectedRouteReadiness { get; }
            public int AuthenticatedRouteCount { get; }
            public bool HasAnyAuthenticatedRoute => AuthenticatedRouteCount > 0;
            public bool HasSelectedAuthenticatedRoute => SelectedRouteReadiness.HasAuthenticatedRoute;
            public bool CanStartSession => SelectedRouteReadiness.CanStartSession;
            public bool CanApplyGameViewResolution => SelectedRouteReadiness.CanApplyGameViewResolution;
        }

        internal AuthenticatedRouteReadiness GetAuthenticatedRouteReadiness(string selectedDeviceId, string preferredClientId)
        {
            lock (_lifecycleGate)
            {
                return EvaluateAuthenticatedRouteReadiness(selectedDeviceId, preferredClientId);
            }
        }

        internal AuthenticatedRouteReadinessSnapshot GetAuthenticatedRouteReadinessSnapshot(string selectedDeviceId, string preferredClientId)
        {
            lock (_lifecycleGate)
            {
                return new AuthenticatedRouteReadinessSnapshot(
                    EvaluateAuthenticatedRouteReadiness(selectedDeviceId, preferredClientId),
                    CountAuthenticatedRoutes());
            }
        }

        private AuthenticatedRouteReadiness EvaluateAuthenticatedRouteReadiness(string selectedDeviceId, string preferredClientId)
        {
            if (string.IsNullOrWhiteSpace(selectedDeviceId))
            {
                return new AuthenticatedRouteReadiness(
                    requestedSelectionId: selectedDeviceId,
                    normalizedDeviceId: string.Empty,
                    preferredClientId: preferredClientId,
                    route: null,
                    state: AuthenticatedRouteReadinessState.MissingSelection,
                    reason: "missing_selection");
            }

            var normalizedDeviceId = ResolveDeviceIdFromSelection(selectedDeviceId);
            var route = ResolvePreferredSessionDevice(selectedDeviceId, preferredClientId);
            if (route == null || !route.connected)
            {
                return BuildAuthenticatedRouteReadiness(
                    selectedDeviceId,
                    normalizedDeviceId,
                    preferredClientId,
                    route,
                    AuthenticatedRouteReadinessState.NoAuthenticatedRoute,
                    "no_authenticated_route");
            }

            if (_signalingServer == null ||
                string.IsNullOrWhiteSpace(route.clientId) ||
                !_signalingServer.IsClientConnected(route.clientId))
            {
                MarkRouteUnavailable(route);
                return BuildAuthenticatedRouteReadiness(
                    selectedDeviceId,
                    normalizedDeviceId,
                    preferredClientId,
                    route,
                    AuthenticatedRouteReadinessState.SignalingDisconnected,
                    "signaling_disconnected");
            }

            var staleAgeMs = (DateTime.UtcNow - route.lastSeenUtc).TotalMilliseconds;
            var staleThresholdMs = Math.Max(1000d, ResolveHeartbeatTimeoutSeconds() * 2000d);
            if (staleAgeMs > staleThresholdMs)
            {
                MarkRouteUnavailable(route);
                _ = _signalingServer.DisconnectAsync(route.clientId, WebSocketCloseStatus.PolicyViolation, "stale_route_start");
                return BuildAuthenticatedRouteReadiness(
                    selectedDeviceId,
                    normalizedDeviceId,
                    preferredClientId,
                    route,
                    AuthenticatedRouteReadinessState.HeartbeatStale,
                    "heartbeat_stale");
            }

            return BuildAuthenticatedRouteReadiness(
                selectedDeviceId,
                normalizedDeviceId,
                preferredClientId,
                route,
                AuthenticatedRouteReadinessState.Ready,
                "ready");
        }

        private AuthenticatedRouteReadiness BuildAuthenticatedRouteReadiness(
            string selectedDeviceId,
            string normalizedDeviceId,
            string preferredClientId,
            RemoteDeviceInfo route,
            AuthenticatedRouteReadinessState state,
            string reason)
        {
            return new AuthenticatedRouteReadiness(
                requestedSelectionId: selectedDeviceId,
                normalizedDeviceId: normalizedDeviceId,
                preferredClientId: preferredClientId,
                route: route?.Clone(),
                state: state,
                reason: reason);
        }

        private int CountAuthenticatedRoutes()
        {
            if (_devices.Count == 0)
            {
                return 0;
            }

            var count = 0;
            foreach (var route in _devices.Values)
            {
                if (route != null && route.connected)
                {
                    count++;
                }
            }

            return count;
        }

        private void MarkRouteUnavailable(RemoteDeviceInfo route)
        {
            if (route == null || !route.connected)
            {
                return;
            }

            route.connected = false;
            route.lastSeenUtc = DateTime.UtcNow;
            RaiseDevicesChanged();
        }
    }
}
