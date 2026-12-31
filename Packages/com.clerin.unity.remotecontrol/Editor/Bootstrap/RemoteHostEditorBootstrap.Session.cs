using System;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class RemoteHostEditorBootstrap
    {
        private const double AutoStartRetryIntervalSeconds = 0.35d;
        private const double AutoStartRetryTimeoutSeconds = 10d;
        private const double AutoStartWaitingLogIntervalSeconds = 2d;
        private const double StandbyStartRetryCooldownSeconds = 1.5d;
        private const double StandbyUsbReverseRecoveryIntervalSeconds = 0.8d;

        private static bool _pendingAutoStartSession;
        private static string _pendingAutoStartDeviceId;
        private static double _pendingAutoStartDeadlineAt;
        private static double _pendingAutoStartNextAttemptAt;
        private static double _pendingAutoStartNextWaitingLogAt;
        private static bool _pendingStagedResolutionApply;
        private static string _pendingStagedResolutionApplyDeviceId;
        private static string _pendingStagedResolutionApplyReason;
        private static int _pendingStagedResolutionApplyQueuedUpdateSequence;
        private static bool _pendingDeferredSessionBootstrapStart;
        private static string _pendingDeferredSessionBootstrapStartDeviceId;
        private static string _pendingDeferredSessionBootstrapStartReason;
        private static int _pendingDeferredSessionBootstrapStartQueuedUpdateSequence;
        private static bool _pendingStagedPlayModeSessionBootstrap;
        private static string _pendingStagedPlayModeSessionDeviceId;
        private static double _pendingStagedPlayModeSessionQueuedAt;
        private static bool _pendingStandbyStartReversePrime;
        private static bool _pendingStandbyStart;
        private static double _pendingStandbyStartQueuedAt;
        private static double _nextStandbyRetryAt;
        private static double _nextUsbReverseRecoveryAt;
        private static int _editorUpdateSequence;

        /// <summary>
        /// Starts standby host if currently stopped.
        /// </summary>
        public static void EnsureStandby()
        {
            Initialize();
            if (Host.State != HostRuntimeState.Stopped)
            {
                return;
            }

            var now = EditorApplication.timeSinceStartup;
            if (now < _nextStandbyRetryAt || _pendingStandbyStart)
            {
                return;
            }

            _pendingStandbyStart = true;
            _pendingStandbyStartQueuedAt = now;
            Debug.Log("[RemoteControl] standby_start_queued: stage=request,target=editor_standby,fallback=0");
        }

        public static void StopStandby()
        {
            _nextStandbyRetryAt = 0d;
            _nextLiveResolutionSyncAt = 0d;
            _nextStreamingResolutionSyncAt = 0d;
            _lastAppliedResolutionSignature = null;
            CancelStandbyRuntimeMaintenance();
            RemoteControlEditorInputFocusUtility.SetOverride(false);
            Host.StopStandby();
        }

        /// <summary>
        /// Persists selected target device and requests session start.
        /// </summary>
        public static bool TryStartSession(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return false;
            }

            Initialize();
            SelectedDeviceId = deviceId;
            if (!Application.isPlaying)
            {
                PrepareSessionForNextPlay(deviceId);
                return false;
            }

            EnsureStandby();
            var readiness = GetSelectedRouteReadiness(deviceId);
            if (!readiness.CanStartSession)
            {
                QueueAutoStartSession(deviceId);
                return false;
            }

            if (readiness.CanApplyGameViewResolution)
            {
                QueueStagedGameViewResolutionApply(deviceId, "manual_start");
            }
            else
            {
                QueueDeferredSessionBootstrapStart(deviceId, "manual_start");
            }

            ClearAutoStartRetryLoop();
            return true;
        }

        /// <summary>
        /// Marks one device as "ready to stream on next play mode", keeping standby active in edit mode.
        /// </summary>
        public static void PrepareSessionForNextPlay(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            Initialize();
            SelectedDeviceId = deviceId;
            EnsureStandby();
            QueuePreparedPlayStartDevice(deviceId);
        }

        public static void StopSession()
        {
            Host.StopSession();
        }

        /// <summary>
        /// Schedules short-lived retry loop for play-start auto session.
        /// Used when device reconnect timing lags behind play mode transition.
        /// </summary>
        private static void QueueAutoStartSession(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            _pendingAutoStartSession = true;
            _pendingAutoStartDeviceId = deviceId;
            _pendingAutoStartDeadlineAt = EditorApplication.timeSinceStartup + AutoStartRetryTimeoutSeconds;
            _pendingAutoStartNextAttemptAt = EditorApplication.timeSinceStartup + AutoStartRetryIntervalSeconds;
            _pendingAutoStartNextWaitingLogAt = 0d;
        }

        private static void QueueStagedPlayModeSessionBootstrap(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            _pendingStagedPlayModeSessionBootstrap = true;
            _pendingStagedPlayModeSessionDeviceId = deviceId;
            _pendingStagedPlayModeSessionQueuedAt = EditorApplication.timeSinceStartup;
            Debug.Log($"[RemoteControl] Play-mode session bootstrap staged for next editor tick ({deviceId}).");
        }

        private static void ClearStagedPlayModeSessionBootstrap()
        {
            _pendingStagedPlayModeSessionBootstrap = false;
            _pendingStagedPlayModeSessionDeviceId = null;
            _pendingStagedPlayModeSessionQueuedAt = 0d;
        }

        private static void QueueDeferredSessionBootstrapStart(string deviceId, string reason)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            _pendingDeferredSessionBootstrapStart = true;
            _pendingDeferredSessionBootstrapStartDeviceId = deviceId;
            _pendingDeferredSessionBootstrapStartReason = string.IsNullOrWhiteSpace(reason)
                ? "unknown"
                : reason.Trim();
            _pendingDeferredSessionBootstrapStartQueuedUpdateSequence = _editorUpdateSequence;
            Debug.Log(
                $"[RemoteControl] session_start_staged: device={deviceId},reason={_pendingDeferredSessionBootstrapStartReason},fallback=0");
        }

        private static void QueueStagedGameViewResolutionApply(string deviceId, string reason)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            _pendingStagedResolutionApply = true;
            _pendingStagedResolutionApplyDeviceId = deviceId;
            _pendingStagedResolutionApplyReason = string.IsNullOrWhiteSpace(reason)
                ? "unknown"
                : reason.Trim();
            _pendingStagedResolutionApplyQueuedUpdateSequence = _editorUpdateSequence;
            Debug.Log(
                $"[RemoteControl] gameview_resolution_staged: device={deviceId},reason={_pendingStagedResolutionApplyReason},fallback=0");
        }

        private static void ClearStagedGameViewResolutionApply()
        {
            _pendingStagedResolutionApply = false;
            _pendingStagedResolutionApplyDeviceId = null;
            _pendingStagedResolutionApplyReason = null;
            _pendingStagedResolutionApplyQueuedUpdateSequence = 0;
        }

        private static void ClearDeferredSessionBootstrapStart()
        {
            _pendingDeferredSessionBootstrapStart = false;
            _pendingDeferredSessionBootstrapStartDeviceId = null;
            _pendingDeferredSessionBootstrapStartReason = null;
            _pendingDeferredSessionBootstrapStartQueuedUpdateSequence = 0;
        }

        private static void ProcessStagedPlayModeSessionBootstrap()
        {
            if (!_pendingStagedPlayModeSessionBootstrap)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                ClearStagedPlayModeSessionBootstrap();
                return;
            }

            var deviceId = _pendingStagedPlayModeSessionDeviceId;
            ClearStagedPlayModeSessionBootstrap();
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            EnsureStandby();
            var readiness = GetSelectedRouteReadiness(deviceId);
            if (!readiness.CanStartSession)
            {
                Debug.Log($"[RemoteControl] Staged play-mode bootstrap fell back to retry loop ({deviceId}).");
                QueueAutoStartSession(deviceId);
                return;
            }

            if (readiness.CanApplyGameViewResolution)
            {
                QueueStagedGameViewResolutionApply(deviceId, "play_mode_bootstrap");
                Debug.Log($"[RemoteControl] Staged play-mode bootstrap queued GameView resolution apply for {deviceId}.");
                return;
            }

            QueueDeferredSessionBootstrapStart(deviceId, "play_mode_bootstrap");
            Debug.Log($"[RemoteControl] Staged play-mode bootstrap deferred session start for {deviceId}.");
        }

        /// <summary>
        /// Clears all pending auto-start retry state.
        /// </summary>
        private static void ClearAutoStartSession()
        {
            ClearAutoStartRetryLoop();
            ClearStagedGameViewResolutionApply();
            ClearDeferredSessionBootstrapStart();
            ClearStagedPlayModeSessionBootstrap();
        }

        private static void ClearAutoStartRetryLoop()
        {
            _pendingAutoStartSession = false;
            _pendingAutoStartDeviceId = null;
            _pendingAutoStartDeadlineAt = 0d;
            _pendingAutoStartNextAttemptAt = 0d;
            _pendingAutoStartNextWaitingLogAt = 0d;
        }

        private static void ProcessStagedGameViewResolutionApply()
        {
            if (!_pendingStagedResolutionApply)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                ClearStagedGameViewResolutionApply();
                return;
            }

            if (_pendingStagedResolutionApplyQueuedUpdateSequence >= _editorUpdateSequence)
            {
                return;
            }

            var deviceId = _pendingStagedResolutionApplyDeviceId;
            var reason = _pendingStagedResolutionApplyReason;
            ClearStagedGameViewResolutionApply();

            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            if (Host.State == HostRuntimeState.Stopped)
            {
                EnsureStandby();
                QueueAutoStartSession(deviceId);
                return;
            }

            var readiness = GetSelectedRouteReadiness(deviceId);
            if (!readiness.CanStartSession)
            {
                Debug.Log(
                    $"[RemoteControl] Staged GameView resolution apply returned to retry loop ({deviceId}, reason={reason ?? "unknown"}).");
                QueueAutoStartSession(deviceId);
                return;
            }

            if (readiness.CanApplyGameViewResolution)
            {
                TryApplySelectedDeviceGameViewResolution(readiness);
            }

            QueueDeferredSessionBootstrapStart(deviceId, reason ?? "resolution_apply");
            Debug.Log(
                $"[RemoteControl] Staged GameView resolution apply deferred session start for {deviceId} (reason={reason ?? "unknown"}).");
        }

        private static void ProcessDeferredSessionBootstrapStart()
        {
            if (!_pendingDeferredSessionBootstrapStart)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                ClearDeferredSessionBootstrapStart();
                return;
            }

            if (_pendingDeferredSessionBootstrapStartQueuedUpdateSequence >= _editorUpdateSequence)
            {
                return;
            }

            var deviceId = _pendingDeferredSessionBootstrapStartDeviceId;
            var reason = _pendingDeferredSessionBootstrapStartReason;
            ClearDeferredSessionBootstrapStart();

            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            if (Host.State == HostRuntimeState.Stopped)
            {
                EnsureStandby();
                QueueAutoStartSession(deviceId);
                return;
            }

            var readiness = GetSelectedRouteReadiness(deviceId);
            if (!readiness.CanStartSession || !TryStartSessionWithPreferredRoute(deviceId))
            {
                Debug.Log(
                    $"[RemoteControl] Deferred session bootstrap returned to retry loop ({deviceId}, reason={reason ?? "unknown"}).");
                QueueAutoStartSession(deviceId);
                return;
            }

            Debug.Log(
                $"[RemoteControl] Deferred session bootstrap started session for {deviceId} (reason={reason ?? "unknown"}).");
        }

        /// <summary>
        /// Editor update hook that retries auto-start until timeout or success.
        /// </summary>
        private enum PendingAutoStartSessionAction
        {
            WaitForSelectedRoute = 0,
            EnsureStandbyThenRetry = 1,
            QueueStagedResolutionApply = 2,
            QueueDeferredSessionStart = 3,
            ClearAlreadyStreaming = 4,
            ClearTimedOut = 5,
        }

        private static PendingAutoStartSessionAction DecidePendingAutoStartSessionAction(
            HostRuntimeState hostState,
            bool timedOut,
            bool canStartSession,
            bool canApplyGameViewResolution)
        {
            if (timedOut)
            {
                return PendingAutoStartSessionAction.ClearTimedOut;
            }

            if (hostState == HostRuntimeState.Streaming)
            {
                return PendingAutoStartSessionAction.ClearAlreadyStreaming;
            }

            if (hostState == HostRuntimeState.Stopped)
            {
                return PendingAutoStartSessionAction.EnsureStandbyThenRetry;
            }

            if (!canStartSession)
            {
                return PendingAutoStartSessionAction.WaitForSelectedRoute;
            }

            return canApplyGameViewResolution
                ? PendingAutoStartSessionAction.QueueStagedResolutionApply
                : PendingAutoStartSessionAction.QueueDeferredSessionStart;
        }

        private static void UpdatePendingAutoStartSession()
        {
            if (!_pendingAutoStartSession)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                ClearAutoStartSession();
                return;
            }

            var now = EditorApplication.timeSinceStartup;
            if (now < _pendingAutoStartNextAttemptAt)
            {
                return;
            }

            var deviceId = _pendingAutoStartDeviceId;
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                ClearAutoStartSession();
                return;
            }

            var readiness = GetSelectedRouteReadiness(deviceId);
            switch (DecidePendingAutoStartSessionAction(
                        Host.State,
                        now >= _pendingAutoStartDeadlineAt,
                        readiness.CanStartSession,
                        readiness.CanApplyGameViewResolution))
            {
                case PendingAutoStartSessionAction.ClearTimedOut:
                    Debug.LogWarning($"[RemoteControl] Auto-start timed out while waiting for selected route authentication ({deviceId}).");
                    ClearAutoStartSession();
                    return;

                case PendingAutoStartSessionAction.ClearAlreadyStreaming:
                    ClearAutoStartSession();
                    return;

                case PendingAutoStartSessionAction.EnsureStandbyThenRetry:
                    EnsureStandby();
                    _pendingAutoStartNextAttemptAt = now + AutoStartRetryIntervalSeconds;
                    return;

                case PendingAutoStartSessionAction.WaitForSelectedRoute:
                    if (now >= _pendingAutoStartNextWaitingLogAt)
                    {
                        Debug.Log($"[RemoteControl] Auto-start waiting for selected route authentication ({deviceId}).");
                        _pendingAutoStartNextWaitingLogAt = now + AutoStartWaitingLogIntervalSeconds;
                    }

                    _pendingAutoStartNextAttemptAt = now + AutoStartRetryIntervalSeconds;
                    return;

                case PendingAutoStartSessionAction.QueueStagedResolutionApply:
                    QueueStagedGameViewResolutionApply(deviceId, "auto_start_retry");
                    ClearAutoStartRetryLoop();
                    return;

                case PendingAutoStartSessionAction.QueueDeferredSessionStart:
                    QueueDeferredSessionBootstrapStart(deviceId, "auto_start_retry");
                    ClearAutoStartRetryLoop();
                    return;
            }
        }

        private static RemoteHostService.AuthenticatedRouteReadiness GetSelectedRouteReadiness(string deviceId)
        {
            return GetSelectedRouteReadinessSnapshot(deviceId).SelectedRouteReadiness;
        }

        private static RemoteHostService.AuthenticatedRouteReadinessSnapshot GetSelectedRouteReadinessSnapshot(string deviceId)
        {
            return Host.GetAuthenticatedRouteReadinessSnapshot(deviceId, GetPreferredRouteClientId(deviceId));
        }

        /// <summary>
        /// Uses persisted preferred route when available, otherwise host-side auto route selection is applied.
        /// </summary>
        private static bool TryStartSessionWithPreferredRoute(string deviceId)
        {
            var preferredClientId = GetPreferredRouteClientId(deviceId);
            return Host.TryStartSession(deviceId, preferredClientId);
        }
    }
}
