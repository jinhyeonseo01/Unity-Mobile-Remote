using System;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class RemoteHostEditorBootstrap
    {
        private const double LiveResolutionSyncIntervalSeconds = 0.4d;
        private const double StreamingResolutionSyncIntervalSeconds = 0.8d;

        private static double _nextLiveResolutionSyncAt;
        private static double _nextStreamingResolutionSyncAt;

        private static void TryApplySelectedDeviceGameViewResolution(string selectedDeviceId)
        {
            var readinessSnapshot = GetSelectedRouteReadinessSnapshot(selectedDeviceId);
            TryApplySelectedDeviceGameViewResolution(readinessSnapshot.SelectedRouteReadiness);
        }

        private static void TryApplySelectedDeviceGameViewResolution(RemoteHostService.AuthenticatedRouteReadiness readiness)
        {
            if (!readiness.CanApplyGameViewResolution || readiness.Route == null)
            {
                return;
            }

            var targetDevice = readiness.Route;
            var signature = $"{readiness.NormalizedDeviceId}:{targetDevice.screenWidth}x{targetDevice.screenHeight}";
            if (string.Equals(_lastAppliedResolutionSignature, signature, StringComparison.Ordinal))
            {
                return;
            }

            if (RemoteControlGameViewUtility.TryApplyRemoteDeviceResolution(
                    targetDevice.screenWidth,
                    targetDevice.screenHeight,
                    out var status))
            {
                _lastAppliedResolutionSignature = signature;
                Debug.Log($"[RemoteControl] GameView resolution applied to device size {targetDevice.screenWidth}x{targetDevice.screenHeight} ({status}).");
                return;
            }

            Debug.LogWarning(
                $"[RemoteControl] Failed to apply GameView resolution for device {targetDevice.deviceId} " +
                $"({targetDevice.screenWidth}x{targetDevice.screenHeight}): {status}");
        }

        private static void SyncSelectedDeviceGameViewResolutionLive()
        {
            var now = EditorApplication.timeSinceStartup;
            if (Host.State == HostRuntimeState.Stopped)
            {
                return;
            }

            var selectedDeviceId = SelectedDeviceId;
            if (string.IsNullOrWhiteSpace(selectedDeviceId))
            {
                _lastAppliedResolutionSignature = null;
                return;
            }

            if (ShouldDeferGameViewResolutionSync(now))
            {
                return;
            }

            if (Host.State == HostRuntimeState.Streaming)
            {
                // Keep stream capture stable: while streaming, apply at lower cadence and only for auto-mobile-aspect.
                if (!Application.isPlaying || Settings.resolutionMode != VideoResolutionMode.AutoMobileAspect)
                {
                    return;
                }

                if (now < _nextStreamingResolutionSyncAt)
                {
                    return;
                }

                _nextStreamingResolutionSyncAt = now + StreamingResolutionSyncIntervalSeconds;
                TryApplySelectedDeviceGameViewResolution(GetSelectedRouteReadiness(selectedDeviceId));
                return;
            }

            if (now < _nextLiveResolutionSyncAt)
            {
                return;
            }

            _nextLiveResolutionSyncAt = now + LiveResolutionSyncIntervalSeconds;
            TryApplySelectedDeviceGameViewResolution(GetSelectedRouteReadiness(selectedDeviceId));
        }

        private static void SyncEditorInputBehaviorOverride()
        {
            var shouldForceGameViewInput = Application.isPlaying && Host.State == HostRuntimeState.Streaming;
            RemoteControlEditorInputFocusUtility.SetOverride(shouldForceGameViewInput);
        }

    }
}
