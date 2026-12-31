using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        internal readonly struct StandbyReversePortMapping
        {
            public StandbyReversePortMapping(int devicePort, int hostPort)
            {
                DevicePort = devicePort;
                HostPort = hostPort;
            }

            public int DevicePort { get; }

            public int HostPort { get; }
        }

        internal readonly struct StandbyReverseSnapshot
        {
            public StandbyReverseSnapshot(string adbExecutable, int configuredBasePort, int activeHostPort, StandbyReversePortMapping[] mappings)
            {
                AdbExecutable = adbExecutable;
                ConfiguredBasePort = configuredBasePort;
                ActiveHostPort = activeHostPort;
                Mappings = mappings ?? Array.Empty<StandbyReversePortMapping>();
            }

            public string AdbExecutable { get; }

            public int ConfiguredBasePort { get; }

            public int ActiveHostPort { get; }

            public StandbyReversePortMapping[] Mappings { get; }
        }

        private const int DefaultStandbyPort = 19090;
        private const int AdbProbeTimeoutMs = 5000;
        private const int AdbRestartTimeoutMs = 8000;
        private const int AdbReverseTimeoutMs = 6000;
        private const int AdbForceKillTimeoutMs = 5000;
        private const int AdbReversePortFallbackCount = 6;
        private const double AdbProbeCacheFallbackSeconds = 30d;

        private static bool _cachedAdbProbeReady;
        private static string _cachedAdbProbeSummary;
        private static DateTime _cachedAdbProbeAtUtc = DateTime.MinValue;

        private sealed class AdbDeviceProbeResult
        {
            public int totalCount;
            public int readyCount;
            public int unauthorizedCount;
            public int offlineCount;
            public int otherCount;
            public List<string> readySerials = new List<string>();
        }

        private readonly struct AdbProbeStatus
        {
            public readonly bool isReady;
            public readonly string summary;
            public readonly bool usedCachedResult;
            public readonly bool recoveredByRestart;

            public AdbProbeStatus(
                bool isReady,
                string summary,
                bool usedCachedResult = false,
                bool recoveredByRestart = false)
            {
                this.isReady = isReady;
                this.summary = string.IsNullOrWhiteSpace(summary) ? "-" : summary.Trim();
                this.usedCachedResult = usedCachedResult;
                this.recoveredByRestart = recoveredByRestart;
            }
        }

        internal static bool TryEnsureAdbReverseForStandby(out string reason)
        {
            return TryEnsureAdbReverseForStandby(out reason, suppressLogs: false);
        }

        internal static bool TryEnsureAdbReverseForStandby(out string reason, bool suppressLogs)
        {
            if (!TryResolveAdbForCompanion(out var adbExecutable, out reason))
            {
                return false;
            }

            try
            {
                EnsureAdbReverseForStandbyPort(adbExecutable, suppressLogs);
                reason = "Ready";
                return true;
            }
            catch (Exception ex)
            {
                reason = $"ADB reverse setup failed: {ex.Message}";
                return false;
            }
        }

        internal static bool TryCreateStandbyReverseSnapshot(out StandbyReverseSnapshot snapshot, out string reason)
        {
            snapshot = default;
            if (!TryResolveAdbForCompanion(out var adbExecutable, out reason))
            {
                return false;
            }

            var configuredBasePort = ResolveConfiguredStandbyPort();
            var activeHostPort = ResolveActiveStandbyPortOrDefault();
            var mappings = BuildStandbyReversePortMappings(configuredBasePort, activeHostPort);
            var snapshotMappings = new StandbyReversePortMapping[mappings.Count];
            for (var i = 0; i < mappings.Count; i++)
            {
                snapshotMappings[i] = new StandbyReversePortMapping(
                    mappings[i].devicePort,
                    mappings[i].hostPort);
            }

            snapshot = new StandbyReverseSnapshot(
                adbExecutable,
                configuredBasePort,
                activeHostPort,
                snapshotMappings);
            reason = "Ready";
            return true;
        }

        internal static bool IsAdbAvailable(out string reason)
        {
            return TryResolveAdbForCompanion(out _, out reason);
        }

        public static string GetAdbInstallTargetStatusSummary(out bool isReady)
        {
            if (!TryResolveAdbForCompanion(out var adbExecutable, out var adbReason))
            {
                isReady = false;
                return $"ADB Missing ({adbReason})";
            }

            var status = ProbeAdbInstallTargetStatus(
                adbExecutable,
                allowRestartRecovery: false,
                allowCachedTimeoutFallback: true);
            isReady = status.isReady;
            return status.summary;
        }

        public static bool IsAdbInstallTargetReady(out string reason)
        {
            var summary = GetAdbInstallTargetStatusSummary(out var ready);
            reason = summary;
            return ready;
        }
    }
}
