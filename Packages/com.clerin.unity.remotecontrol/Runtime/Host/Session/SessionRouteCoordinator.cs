using System;

namespace Clerin.UnityRemoteControl
{
    internal enum DisplayChangeHandlingMode
    {
        None = 0,
        DynamicReconfigure = 1,
        RestartLastResort = 2,
    }

    internal readonly struct DisplayChangeDecision
    {
        public static DisplayChangeDecision None => new DisplayChangeDecision(DisplayChangeHandlingMode.None, false, null);

        public DisplayChangeDecision(DisplayChangeHandlingMode handlingMode, bool isOrientationFlip, string reason)
        {
            HandlingMode = handlingMode;
            IsOrientationFlip = isOrientationFlip;
            Reason = reason;
        }

        public DisplayChangeHandlingMode HandlingMode { get; }

        public bool IsOrientationFlip { get; }

        public string Reason { get; }
    }

    /// <summary>
    /// Responsibility: centralize active-session route/display restart decisions.
    /// Inputs: previous/current remote display metrics + active-session context.
    /// Outputs: restart recommendation + display baseline normalization.
    /// Threading: host lifecycle lock only.
    /// Failure handling: invalid input returns conservative "no restart".
    /// </summary>
    internal sealed class SessionRouteCoordinator
    {
        public void ResolveDisplayChangeBaseline(
            int previousScreenWidth,
            int previousScreenHeight,
            int activeSessionScreenWidth,
            int activeSessionScreenHeight,
            out int baselineScreenWidth,
            out int baselineScreenHeight)
        {
            baselineScreenWidth = previousScreenWidth;
            baselineScreenHeight = previousScreenHeight;
            if (baselineScreenWidth > 0 && baselineScreenHeight > 0)
            {
                return;
            }

            if (activeSessionScreenWidth > 0 && activeSessionScreenHeight > 0)
            {
                baselineScreenWidth = activeSessionScreenWidth;
                baselineScreenHeight = activeSessionScreenHeight;
            }
        }

        public bool HasFreshHelloSinceConnect(RemoteDeviceInfo route)
        {
            if (route == null)
            {
                return false;
            }

            if (route.screenWidth <= 0 || route.screenHeight <= 0)
            {
                return false;
            }

            if (route.connectedAtUtc == DateTime.MinValue || route.lastHelloAtUtc == DateTime.MinValue)
            {
                return false;
            }

            return route.lastHelloAtUtc >= route.connectedAtUtc;
        }

        public bool ShouldWaitForFreshHelloBeforeFirstAutoResolutionStart(
            RemoteDeviceInfo route,
            bool forceRestart,
            bool hasActiveWebRtcSession,
            VideoResolutionMode resolutionMode)
        {
            if (route == null || forceRestart || hasActiveWebRtcSession)
            {
                return false;
            }

            if (resolutionMode != VideoResolutionMode.AutoMobileAspect)
            {
                return false;
            }

            return !HasFreshHelloSinceConnect(route);
        }

        public bool ShouldRestartForDisplayChange(
            SignalingServer.ClientConnection client,
            string activeClientId,
            bool hasActiveWebRtcSession,
            bool isPlaying,
            VideoResolutionMode resolutionMode,
            int previousScreenWidth,
            int previousScreenHeight,
            double displayChangeRestartAreaDeltaThreshold,
            bool hasPendingDisplayChangeRestart,
            bool currentSessionHealthy)
        {
            return EvaluateDisplayChangeTransition(
                client,
                activeClientId,
                hasActiveWebRtcSession,
                isPlaying,
                resolutionMode,
                previousScreenWidth,
                previousScreenHeight,
                displayChangeRestartAreaDeltaThreshold,
                hasPendingDisplayChangeRestart,
                currentSessionHealthy).HandlingMode == DisplayChangeHandlingMode.RestartLastResort;
        }

        public DisplayChangeDecision EvaluateDisplayChangeTransition(
            SignalingServer.ClientConnection client,
            string activeClientId,
            bool hasActiveWebRtcSession,
            bool isPlaying,
            VideoResolutionMode resolutionMode,
            int previousScreenWidth,
            int previousScreenHeight,
            double displayChangeRestartAreaDeltaThreshold,
            bool hasPendingDisplayChangeRestart,
            bool currentSessionHealthy)
        {
            if (!ShouldConsiderDisplayChange(
                    client,
                    activeClientId,
                    hasActiveWebRtcSession,
                    isPlaying,
                    resolutionMode,
                    previousScreenWidth,
                    previousScreenHeight))
            {
                return DisplayChangeDecision.None;
            }

            var hasMeaningfulDisplayDelta = IsOrientationFlip(
                previousScreenWidth,
                previousScreenHeight,
                client.screenWidth,
                client.screenHeight) ||
                HasAreaDelta(
                    previousScreenWidth,
                    previousScreenHeight,
                    client.screenWidth,
                    client.screenHeight,
                    displayChangeRestartAreaDeltaThreshold);
            if (!hasMeaningfulDisplayDelta)
            {
                return DisplayChangeDecision.None;
            }

            var isOrientationFlip = IsOrientationFlip(
                previousScreenWidth,
                previousScreenHeight,
                client.screenWidth,
                client.screenHeight);
            if (hasPendingDisplayChangeRestart)
            {
                return new DisplayChangeDecision(
                    DisplayChangeHandlingMode.RestartLastResort,
                    isOrientationFlip,
                    reason: "restart_pending");
            }

            if (!currentSessionHealthy)
            {
                return new DisplayChangeDecision(
                    DisplayChangeHandlingMode.RestartLastResort,
                    isOrientationFlip,
                    reason: "session_unhealthy");
            }

            return new DisplayChangeDecision(
                DisplayChangeHandlingMode.DynamicReconfigure,
                isOrientationFlip,
                isOrientationFlip ? "orientation_flip" : "area_delta");
        }

        public bool IsOrientationFlip(int previousScreenWidth, int previousScreenHeight, int currentScreenWidth, int currentScreenHeight)
        {
            if (previousScreenWidth <= 0 || previousScreenHeight <= 0)
            {
                return false;
            }

            if (currentScreenWidth <= 0 || currentScreenHeight <= 0)
            {
                return false;
            }

            var previousLandscape = previousScreenWidth >= previousScreenHeight;
            var currentLandscape = currentScreenWidth >= currentScreenHeight;
            return previousLandscape != currentLandscape;
        }

        private bool ShouldConsiderDisplayChange(
            SignalingServer.ClientConnection client,
            string activeClientId,
            bool hasActiveWebRtcSession,
            bool isPlaying,
            VideoResolutionMode resolutionMode,
            int previousScreenWidth,
            int previousScreenHeight)
        {
            if (client == null || !hasActiveWebRtcSession || !isPlaying)
            {
                return false;
            }

            if (resolutionMode != VideoResolutionMode.AutoMobileAspect)
            {
                return false;
            }

            if (!string.Equals(client.clientId, activeClientId, StringComparison.Ordinal))
            {
                return false;
            }

            if (previousScreenWidth <= 0 || previousScreenHeight <= 0)
            {
                return false;
            }

            if (client.screenWidth <= 0 || client.screenHeight <= 0)
            {
                return false;
            }

            return true;
        }

        private bool HasAreaDelta(
            int previousScreenWidth,
            int previousScreenHeight,
            int currentScreenWidth,
            int currentScreenHeight,
            double displayChangeRestartAreaDeltaThreshold)
        {
            var previousArea = Math.Max(1d, previousScreenWidth * (double)previousScreenHeight);
            var currentArea = Math.Max(1d, currentScreenWidth * (double)currentScreenHeight);
            var areaDeltaRatio = Math.Abs(currentArea - previousArea) / previousArea;
            return areaDeltaRatio >= displayChangeRestartAreaDeltaThreshold;
        }
    }
}
