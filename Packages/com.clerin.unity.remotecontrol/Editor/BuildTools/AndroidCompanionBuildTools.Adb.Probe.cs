using System;
using System.Collections.Generic;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private static AdbProbeStatus ProbeAdbInstallTargetStatus(
            string adbExecutable,
            bool allowRestartRecovery,
            bool allowCachedTimeoutFallback)
        {
            if (!TryProbeAdbDevices(adbExecutable, out var probe, out var probeReason))
            {
                var timeout = IsAdbProbeTimeout(probeReason);
                if (timeout && allowRestartRecovery)
                {
                    if (TryRestartAdbServer(adbExecutable, out var restartReason))
                    {
                        if (TryProbeAdbDevices(adbExecutable, out probe, out probeReason))
                        {
                            var recoveredReady = probe.readyCount > 0;
                            var recoveredSummary = BuildAdbInstallTargetSummary(probe);
                            CacheAdbProbeResult(recoveredReady, recoveredSummary);
                            return new AdbProbeStatus(
                                recoveredReady,
                                $"ADB recovered after restart ({recoveredSummary})",
                                usedCachedResult: false,
                                recoveredByRestart: true);
                        }

                        probeReason = $"after restart, probe failed: {probeReason}";
                    }
                    else
                    {
                        probeReason = $"{probeReason}; restart failed: {restartReason}";
                    }
                }

                if (timeout &&
                    allowCachedTimeoutFallback &&
                    TryGetRecentCachedAdbProbeResult(out var cachedReady, out var cachedSummary, out var cacheAgeSeconds))
                {
                    return new AdbProbeStatus(
                        cachedReady,
                        $"ADB probe timed out; using cached status ({cacheAgeSeconds:0.#}s old, {cachedSummary})",
                        usedCachedResult: true);
                }

                return new AdbProbeStatus(false, $"ADB Probe Failed ({probeReason})");
            }

            var ready = probe.readyCount > 0;
            var summary = BuildAdbInstallTargetSummary(probe);
            if (!ready && allowRestartRecovery && probe.offlineCount > 0)
            {
                var recoveryNotes = new List<string>(3);
                var recoveryAttempted = false;

                if (TryRunAdbCommand(
                        adbExecutable,
                        "reconnect offline",
                        AdbRestartTimeoutMs,
                        out var reconnectExitCode,
                        out var reconnectStdOut,
                        out var reconnectStdErr,
                        out var reconnectReason,
                        treatNonZeroExitAsFailure: false))
                {
                    recoveryAttempted = true;
                    if (reconnectExitCode == 0)
                    {
                        recoveryNotes.Add("adb reconnect offline:ok");
                    }
                    else
                    {
                        var reconnectMessage = FirstMeaningfulAdbMessage(reconnectStdErr, reconnectStdOut);
                        recoveryNotes.Add($"adb reconnect offline exit={reconnectExitCode}{(string.IsNullOrWhiteSpace(reconnectMessage) ? string.Empty : $" ({reconnectMessage})")}");
                    }
                }
                else
                {
                    recoveryNotes.Add($"adb reconnect offline failed ({reconnectReason})");
                }

                if (recoveryAttempted)
                {
                    System.Threading.Thread.Sleep(220);
                    if (TryProbeAdbDevices(adbExecutable, out var reconnectProbe, out _))
                    {
                        ready = reconnectProbe.readyCount > 0;
                        summary = BuildAdbInstallTargetSummary(reconnectProbe);
                        probe = reconnectProbe;
                        if (ready)
                        {
                            CacheAdbProbeResult(true, summary);
                            return new AdbProbeStatus(
                                true,
                                $"ADB recovered from offline state ({summary})",
                                usedCachedResult: false,
                                recoveredByRestart: true);
                        }
                    }
                }

                if (TryRestartAdbServer(adbExecutable, out var restartReason))
                {
                    recoveryAttempted = true;
                    recoveryNotes.Add($"adb restart:ok ({restartReason})");
                    System.Threading.Thread.Sleep(280);
                    if (TryProbeAdbDevices(adbExecutable, out var restartedProbe, out _))
                    {
                        ready = restartedProbe.readyCount > 0;
                        summary = BuildAdbInstallTargetSummary(restartedProbe);
                        probe = restartedProbe;
                        if (ready)
                        {
                            CacheAdbProbeResult(true, summary);
                            return new AdbProbeStatus(
                                true,
                                $"ADB recovered after restart ({summary})",
                                usedCachedResult: false,
                                recoveredByRestart: true);
                        }
                    }
                }
                else
                {
                    recoveryNotes.Add($"adb restart failed ({restartReason})");
                }

                if (recoveryAttempted)
                {
                    summary = $"ADB recovery attempted: {string.Join("; ", recoveryNotes)}. {summary}";
                }
            }

            CacheAdbProbeResult(ready, summary);
            return new AdbProbeStatus(ready, summary);
        }

        private static void CacheAdbProbeResult(bool isReady, string summary)
        {
            _cachedAdbProbeReady = isReady;
            _cachedAdbProbeSummary = string.IsNullOrWhiteSpace(summary) ? "-" : summary.Trim();
            _cachedAdbProbeAtUtc = DateTime.UtcNow;
        }

        private static void ClearCachedAdbProbeResult()
        {
            _cachedAdbProbeReady = false;
            _cachedAdbProbeSummary = null;
            _cachedAdbProbeAtUtc = DateTime.MinValue;
        }

        private static bool TryGetRecentCachedAdbProbeResult(out bool isReady, out string summary, out double ageSeconds)
        {
            isReady = false;
            summary = null;
            ageSeconds = 0d;

            if (_cachedAdbProbeAtUtc == DateTime.MinValue)
            {
                return false;
            }

            var elapsed = DateTime.UtcNow - _cachedAdbProbeAtUtc;
            ageSeconds = Math.Max(0d, elapsed.TotalSeconds);
            if (elapsed.TotalSeconds > AdbProbeCacheFallbackSeconds)
            {
                return false;
            }

            isReady = _cachedAdbProbeReady;
            summary = string.IsNullOrWhiteSpace(_cachedAdbProbeSummary) ? "-" : _cachedAdbProbeSummary;
            return true;
        }

        private static bool IsAdbProbeTimeout(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                return false;
            }

            return reason.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ParseAdbDevicesOutput(string output, AdbDeviceProbeResult probe)
        {
            if (probe == null)
            {
                return;
            }

            var lines = (output ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rawLine in lines)
            {
                var line = rawLine?.Trim();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                if (line.StartsWith("List of devices attached", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("* daemon", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("adb server", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var columns = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (columns.Length < 2)
                {
                    probe.totalCount++;
                    probe.otherCount++;
                    continue;
                }

                var serial = columns[0];
                var state = columns[1].Trim().ToLowerInvariant();

                probe.totalCount++;
                switch (state)
                {
                    case "device":
                        probe.readyCount++;
                        if (!string.IsNullOrWhiteSpace(serial) && probe.readySerials.Count < 3)
                        {
                            probe.readySerials.Add(serial);
                        }
                        break;
                    case "unauthorized":
                        probe.unauthorizedCount++;
                        break;
                    case "offline":
                        probe.offlineCount++;
                        break;
                    default:
                        probe.otherCount++;
                        break;
                }
            }
        }

        private static string BuildAdbInstallTargetSummary(AdbDeviceProbeResult probe)
        {
            if (probe == null)
            {
                return "ADB status unavailable.";
            }

            if (probe.totalCount <= 0)
            {
                return "No devices detected. Connect USB device and enable USB debugging.";
            }

            if (probe.readyCount > 0)
            {
                var serialSuffix = probe.readySerials.Count > 0
                    ? $" (serial: {string.Join(", ", probe.readySerials)})"
                    : string.Empty;
                return $"Ready {probe.readyCount}, Unauthorized {probe.unauthorizedCount}, Offline {probe.offlineCount}, Other {probe.otherCount}{serialSuffix}";
            }

            if (probe.unauthorizedCount > 0)
            {
                return $"No authorized device. Unauthorized {probe.unauthorizedCount}. Check USB debugging authorization prompt on device.";
            }

            if (probe.offlineCount > 0)
            {
                return $"No online device. Offline {probe.offlineCount}. Reconnect cable or restart adb server.";
            }

            return $"No installable device. Unauthorized {probe.unauthorizedCount}, Offline {probe.offlineCount}, Other {probe.otherCount}.";
        }
    }
}
