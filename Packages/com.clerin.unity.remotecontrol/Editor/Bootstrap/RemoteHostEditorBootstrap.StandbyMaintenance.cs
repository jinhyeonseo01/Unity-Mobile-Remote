using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class RemoteHostEditorBootstrap
    {
        private const int RuntimeStandbyAdbReverseTimeoutMs = 6000;
        private const int RuntimeStandbyAdbWaitSliceMs = 120;
        private const double ResolutionSyncDeferredLogIntervalSeconds = 1.5d;
        private const double NoDeviceStandbyReverseLogIntervalSeconds = 30d;
        private const double StandbyRecoveryStartLogIntervalSeconds = 30d;
        private const double StandbyRecoveryReadyLogIntervalSeconds = 30d;

        private sealed class StandbyReverseWorkItem
        {
            public int generation;
            public string stage;
            public Task<StandbyReverseWorkResult> task;
        }

        private readonly struct StandbyReverseWorkResult
        {
            public StandbyReverseWorkResult(
                bool started,
                bool succeeded,
                string reason,
                IReadOnlyList<string> mappedPorts)
            {
                Started = started;
                Succeeded = succeeded;
                Reason = string.IsNullOrWhiteSpace(reason) ? "-" : reason.Trim();
                MappedPorts = mappedPorts ?? Array.Empty<string>();
            }

            public bool Started { get; }

            public bool Succeeded { get; }

            public string Reason { get; }

            public IReadOnlyList<string> MappedPorts { get; }
        }

        private static StandbyReverseWorkItem _activeStandbyReverseWorkItem;
        private static int _standbyReverseGeneration;
        private static double _nextResolutionSyncDeferredLogAt;
        private static double _nextNoDeviceStandbyReverseLogAt;
        private static double _nextStandbyRecoveryStartLogAt;
        private static double _nextStandbyRecoveryReadyLogAt;
        private static bool _standbyReverseDormantNoDevice;

        private static void ProcessPendingStandbyStart(double nowSeconds)
        {
            if (!_pendingStandbyStart)
            {
                return;
            }

            if (Host.State != HostRuntimeState.Stopped)
            {
                _pendingStandbyStart = false;
                _pendingStandbyStartQueuedAt = 0d;
                return;
            }

            if (nowSeconds < _nextStandbyRetryAt)
            {
                return;
            }

            _pendingStandbyStart = false;
            _pendingStandbyStartQueuedAt = 0d;
            Debug.Log("[RemoteControl] standby_started_staged: stage=editor_update,target=editor_standby,fallback=0");
            Host.StartStandby(Settings);
            if (Host.State == HostRuntimeState.Stopped)
            {
                _nextStandbyRetryAt = nowSeconds + StandbyStartRetryCooldownSeconds;
                return;
            }

            _nextStandbyRetryAt = 0d;
            _nextUsbReverseRecoveryAt = nowSeconds + StandbyUsbReverseRecoveryIntervalSeconds;
            _pendingStandbyStartReversePrime = ShouldQueueImmediateStandbyReversePrime();
            if (_pendingStandbyStartReversePrime)
            {
                EmitBootstrapLog("[RemoteControl] adb_reverse_prime_queued: stage=standby_start,target=usb_loopback,fallback=0");
            }
        }

        private static void PollStandbyReverseCoordinator(double nowSeconds)
        {
            if (_activeStandbyReverseWorkItem != null && _activeStandbyReverseWorkItem.task.IsCompleted)
            {
                ConsumeCompletedStandbyReverseWork(nowSeconds);
            }

            if (Host.State != HostRuntimeState.Standby)
            {
                _pendingStandbyStartReversePrime = false;
                _nextUsbReverseRecoveryAt = 0d;
                ClearStandbyReverseLoggingState();
                return;
            }

            var readinessSnapshot = GetSelectedRouteReadinessSnapshot(SelectedDeviceId);
            var hasAuthenticatedRoute = readinessSnapshot.HasAnyAuthenticatedRoute;
            var buildOperationInProgress = AndroidCompanionBuildTools.IsOperationInProgress();
            if (!CanScheduleRuntimeStandbyReverseMaintenance(
                    Host.State,
                    hasAuthenticatedRoute,
                    buildOperationInProgress,
                    _activeStandbyReverseWorkItem != null))
            {
                if (hasAuthenticatedRoute)
                {
                    _pendingStandbyStartReversePrime = false;
                    ClearStandbyReverseLoggingState();
                }

                return;
            }

            if (_pendingStandbyStartReversePrime)
            {
                _pendingStandbyStartReversePrime = false;
                StartStandbyReverseWork(
                    stage: "standby_start",
                    nowSeconds: nowSeconds,
                    isRetry: false);
                return;
            }

            if (nowSeconds < _nextUsbReverseRecoveryAt)
            {
                return;
            }

            StartStandbyReverseWork(
                stage: "standby_recovery",
                nowSeconds: nowSeconds,
                isRetry: true);
        }

        private static void StartStandbyReverseWork(string stage, double nowSeconds, bool isRetry)
        {
            if (!AndroidCompanionBuildTools.TryCreateStandbyReverseSnapshot(out var snapshot, out var reason))
            {
                LogStandbyReverseFailure(stage, reason, nowSeconds);
                _nextUsbReverseRecoveryAt = nowSeconds + StandbyUsbReverseRecoveryIntervalSeconds;
                return;
            }

            if (!isRetry)
            {
                EmitBootstrapLog("[RemoteControl] adb_reverse_prime_started: stage=standby_start,target=usb_loopback,fallback=0");
            }
            else if (ShouldLogStandbyRecoveryStart(nowSeconds))
            {
                EmitBootstrapLog("[RemoteControl] adb_reverse_prime_started: stage=standby_recovery,target=usb_loopback,fallback=1");
            }

            _activeStandbyReverseWorkItem = new StandbyReverseWorkItem
            {
                generation = _standbyReverseGeneration,
                stage = stage,
                task = Task.Run(() => ExecuteStandbyReverse(snapshot)),
            };
        }

        private static void ConsumeCompletedStandbyReverseWork(double nowSeconds)
        {
            var workItem = _activeStandbyReverseWorkItem;
            _activeStandbyReverseWorkItem = null;
            if (workItem == null)
            {
                return;
            }

            if (workItem.generation != _standbyReverseGeneration)
            {
                _nextUsbReverseRecoveryAt = nowSeconds + StandbyUsbReverseRecoveryIntervalSeconds;
                return;
            }

            StandbyReverseWorkResult result;
            try
            {
                result = workItem.task.Result;
            }
            catch (Exception ex)
            {
                LogStandbyReverseFailure(workItem.stage, ex.GetBaseException().Message, nowSeconds);
                _nextUsbReverseRecoveryAt = nowSeconds + StandbyUsbReverseRecoveryIntervalSeconds;
                return;
            }

            if (result.Succeeded)
            {
                ClearStandbyReverseDormantNoDeviceState();
                if (ShouldLogStandbyReverseReady(workItem.stage, nowSeconds))
                {
                    EmitBootstrapLog(
                        $"[RemoteControl] adb_reverse_prime_ready: stage={workItem.stage},target=usb_loopback," +
                        $"reason={result.Reason},mapped={string.Join(", ", result.MappedPorts)},fallback={(string.Equals(workItem.stage, "standby_start", StringComparison.Ordinal) ? 0 : 1)}");
                }
            }
            else
            {
                LogStandbyReverseFailure(workItem.stage, result.Reason, nowSeconds);
            }

            _nextUsbReverseRecoveryAt = nowSeconds + StandbyUsbReverseRecoveryIntervalSeconds;
        }

        private static void CancelStandbyRuntimeMaintenance()
        {
            _pendingStandbyStart = false;
            _pendingStandbyStartQueuedAt = 0d;
            _pendingStandbyStartReversePrime = false;
            _nextUsbReverseRecoveryAt = 0d;
            _nextResolutionSyncDeferredLogAt = 0d;
            ClearStandbyReverseLoggingState();
            _standbyReverseGeneration++;
            _activeStandbyReverseWorkItem = null;
        }

        private static bool ShouldDeferGameViewResolutionSync(double nowSeconds)
        {
            var shouldDefer =
                _pendingStandbyStart ||
                _pendingStandbyStartReversePrime ||
                _activeStandbyReverseWorkItem != null ||
                _pendingStagedResolutionApply ||
                _pendingDeferredSessionBootstrapStart;
            if (!shouldDefer || nowSeconds < _nextResolutionSyncDeferredLogAt)
            {
                return shouldDefer;
            }

            if (ShouldSuppressDeferredResolutionSyncLogForStandbyMaintenanceOnly())
            {
                return true;
            }

            _nextResolutionSyncDeferredLogAt = nowSeconds + ResolutionSyncDeferredLogIntervalSeconds;
            EmitBootstrapLog("[RemoteControl] gameview_resolution_sync_deferred: reason=standby_runtime_maintenance_pending,fallback=0");
            return true;
        }

        private static bool ShouldQueueImmediateStandbyReversePrime()
        {
            if (Application.isPlaying)
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(SelectedDeviceId))
            {
                return true;
            }

            return _pendingAutoStartSession ||
                   _pendingStagedPlayModeSessionBootstrap ||
                   _pendingStagedResolutionApply ||
                   _pendingDeferredSessionBootstrapStart;
        }

        private static bool CanScheduleRuntimeStandbyReverseMaintenance(
            HostRuntimeState hostState,
            bool hasAuthenticatedRoute,
            bool buildOperationInProgress,
            bool hasActiveWorkItem)
        {
            return hostState == HostRuntimeState.Standby &&
                   !hasAuthenticatedRoute &&
                   !buildOperationInProgress &&
                   !hasActiveWorkItem;
        }

        private static bool ShouldSuppressDeferredResolutionSyncLogForStandbyMaintenanceOnly()
        {
            return !_pendingStandbyStart &&
                   !_pendingStandbyStartReversePrime &&
                   _activeStandbyReverseWorkItem != null &&
                   !_pendingStagedResolutionApply &&
                   !_pendingDeferredSessionBootstrapStart;
        }

        private static bool ShouldLogStandbyRecoveryStart(double nowSeconds)
        {
            if (_standbyReverseDormantNoDevice)
            {
                return false;
            }

            if (nowSeconds < _nextStandbyRecoveryStartLogAt)
            {
                return false;
            }

            _nextStandbyRecoveryStartLogAt = nowSeconds + StandbyRecoveryStartLogIntervalSeconds;
            return true;
        }

        private static bool ShouldLogStandbyReverseReady(string stage, double nowSeconds)
        {
            if (!string.Equals(stage, "standby_recovery", StringComparison.Ordinal))
            {
                return true;
            }

            if (nowSeconds < _nextStandbyRecoveryReadyLogAt)
            {
                return false;
            }

            _nextStandbyRecoveryReadyLogAt = nowSeconds + StandbyRecoveryReadyLogIntervalSeconds;
            return true;
        }

        private static StandbyReverseWorkResult ExecuteStandbyReverse(AndroidCompanionBuildTools.StandbyReverseSnapshot snapshot)
        {
            if (string.IsNullOrWhiteSpace(snapshot.AdbExecutable))
            {
                return new StandbyReverseWorkResult(
                    started: false,
                    succeeded: false,
                    reason: "ADB executable missing.",
                    mappedPorts: Array.Empty<string>());
            }

            var mappedPorts = new List<string>();
            string firstError = null;
            for (var i = 0; i < snapshot.Mappings.Length; i++)
            {
                var mapping = snapshot.Mappings[i];
                if (!TryRunStandbyAdbCommand(
                        snapshot.AdbExecutable,
                        $"reverse --remove tcp:{mapping.DevicePort}",
                        out _))
                {
                    // Ignore remove failures; the subsequent reverse command is authoritative.
                }

                if (TryRunStandbyAdbCommand(
                        snapshot.AdbExecutable,
                        $"reverse tcp:{mapping.DevicePort} tcp:{mapping.HostPort}",
                        out var mappingReason))
                {
                    mappedPorts.Add($"{mapping.DevicePort}->{mapping.HostPort}");
                }
                else if (string.IsNullOrWhiteSpace(firstError))
                {
                    firstError = mappingReason;
                }
            }

            if (mappedPorts.Count > 0)
            {
                return new StandbyReverseWorkResult(
                    started: true,
                    succeeded: true,
                    reason: "Ready",
                    mappedPorts: mappedPorts);
            }

            return new StandbyReverseWorkResult(
                started: true,
                succeeded: false,
                reason: string.IsNullOrWhiteSpace(firstError) ? "No reverse mappings applied." : firstError,
                mappedPorts: mappedPorts);
        }

        private static bool TryRunStandbyAdbCommand(string adbExecutable, string arguments, out string reason)
        {
            reason = null;
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = adbExecutable,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                using var process = new Process
                {
                    StartInfo = startInfo,
                };
                if (!process.Start())
                {
                    reason = "Process start failed.";
                    return false;
                }

                var outputBuilder = new StringBuilder();
                var errorBuilder = new StringBuilder();
                var startedAtUtc = DateTime.UtcNow;
                while (!process.WaitForExit(RuntimeStandbyAdbWaitSliceMs))
                {
                    if ((DateTime.UtcNow - startedAtUtc).TotalMilliseconds < RuntimeStandbyAdbReverseTimeoutMs)
                    {
                        continue;
                    }

                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                        // Best effort.
                    }

                    reason = $"{arguments} timed out after {RuntimeStandbyAdbReverseTimeoutMs} ms.";
                    return false;
                }

                outputBuilder.Append(process.StandardOutput.ReadToEnd());
                errorBuilder.Append(process.StandardError.ReadToEnd());
                if (process.ExitCode == 0)
                {
                    reason = "Ready";
                    return true;
                }

                var processMessage = errorBuilder.Length > 0
                    ? errorBuilder.ToString().Trim()
                    : outputBuilder.ToString().Trim();
                reason = string.IsNullOrWhiteSpace(processMessage)
                    ? $"{arguments} exited with code {process.ExitCode}."
                    : processMessage;
                return false;
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return false;
            }
        }

        private static bool IsDormantNoDeviceStandbyReverseReason(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                return false;
            }

            return reason.IndexOf("no devices/emulators found", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ClearStandbyReverseDormantNoDeviceState()
        {
            _standbyReverseDormantNoDevice = false;
            _nextNoDeviceStandbyReverseLogAt = 0d;
        }

        private static void ClearStandbyReverseLoggingState()
        {
            ClearStandbyReverseDormantNoDeviceState();
            _nextStandbyRecoveryStartLogAt = 0d;
            _nextStandbyRecoveryReadyLogAt = 0d;
        }

        private static void LogStandbyReverseFailure(string stage, string reason, double nowSeconds)
        {
            if (IsDormantNoDeviceStandbyReverseReason(reason))
            {
                _standbyReverseDormantNoDevice = true;
                if (nowSeconds < _nextNoDeviceStandbyReverseLogAt)
                {
                    return;
                }

                _nextNoDeviceStandbyReverseLogAt = nowSeconds + NoDeviceStandbyReverseLogIntervalSeconds;
                EmitBootstrapLog(
                    $"[RemoteControl] adb_reverse_prime_failed: stage={stage},target=usb_loopback,reason={reason},fallback={(string.Equals(stage, "standby_start", StringComparison.Ordinal) ? 0 : 1)},dormant=1");
                return;
            }

            ClearStandbyReverseDormantNoDeviceState();
            EmitBootstrapLog(
                $"[RemoteControl] adb_reverse_prime_failed: stage={stage},target=usb_loopback,reason={reason},fallback={(string.Equals(stage, "standby_start", StringComparison.Ordinal) ? 0 : 1)}");
        }
    }
}
