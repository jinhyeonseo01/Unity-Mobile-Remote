using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private static bool RestartAdbServerInternal(bool logOnSuccess)
        {
            var success = false;
            try
            {
                if (!TryResolveAdbForCompanion(out var adbExecutable, out var reason))
                {
                    Debug.LogError($"[RemoteControl] Cannot restart ADB server: {reason}");
                    return false;
                }

                if (!TryRestartAdbServer(adbExecutable, out var restartReason))
                {
                    Debug.LogError($"[RemoteControl] Failed to restart ADB server: {restartReason}");
                    return false;
                }

                if (logOnSuccess)
                {
                    Debug.Log($"[RemoteControl] ADB server restarted. {restartReason}");
                }

                success = true;
                return true;
            }
            finally
            {
                RefreshDiagnosticsAfterOperation(
                    stage: "restart_adb",
                    target: "adb_server",
                    reason: success ? "completed" : "restart_failed_or_interrupted",
                    success: success,
                    clearAdbProbe: true,
                    fallback: false);
            }
        }

        private static bool TryResolveAdbForCompanion(out string adbExecutable, out string reason)
        {
            var toolchain = ResolveAndroidToolchain(GetAndroidProjectPath());
            adbExecutable = ResolveAdbExecutable(toolchain);
            if (string.IsNullOrWhiteSpace(adbExecutable))
            {
                reason = "ADB executable not found. Install Android SDK platform-tools or add adb to PATH.";
                return false;
            }

            reason = "Ready";
            return true;
        }

        private static void EnsureAdbReverseForStandbyPort(string adbExecutable, bool suppressLogs = false)
        {
            if (string.IsNullOrWhiteSpace(adbExecutable))
            {
                return;
            }

            var configuredBasePort = ResolveConfiguredStandbyPort();
            var activePort = ResolveActiveStandbyPortOrDefault();
            var mappings = BuildStandbyReversePortMappings(configuredBasePort, activePort);
            var removeTargets = new HashSet<int>(mappings.Select(mapping => mapping.devicePort));

            foreach (var port in removeTargets)
            {
                var removeSpec = $"tcp:{port}";
                TryRunAdbCommand(
                    adbExecutable,
                    $"reverse --remove {removeSpec}",
                    AdbReverseTimeoutMs,
                    out _,
                    out _,
                    out _,
                    out _);
            }

            var mappedPorts = new List<string>();
            var firstError = string.Empty;
            foreach (var mapping in mappings)
            {
                var deviceSpec = $"tcp:{mapping.devicePort}";
                var hostSpec = $"tcp:{mapping.hostPort}";
                if (TryRunAdbCommand(
                        adbExecutable,
                        $"reverse {deviceSpec} {hostSpec}",
                        AdbReverseTimeoutMs,
                        out _,
                        out _,
                        out _,
                        out var reverseReason))
                {
                    mappedPorts.Add($"{mapping.devicePort}->{mapping.hostPort}");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(firstError))
                {
                    firstError = reverseReason;
                }
            }

            if (mappedPorts.Count > 0)
            {
                if (!suppressLogs)
                {
                    Debug.Log($"[RemoteControl] adb reverse configured for standby ports: {string.Join(", ", mappedPorts)}.");
                }
            }
            else if (!suppressLogs)
            {
                Debug.LogWarning(
                    $"[RemoteControl] adb reverse setup failed for standby port {activePort}. " +
                    $"USB loopback fallback may be unavailable. ({firstError})");
            }
        }

        private static List<(int devicePort, int hostPort)> BuildStandbyReversePortMappings(int configuredBasePort, int activePort)
        {
            var devicePorts = new HashSet<int>();
            for (var i = 0; i < AdbReversePortFallbackCount; i++)
            {
                var configuredCandidate = configuredBasePort + i;
                if (configuredCandidate >= 1024 && configuredCandidate <= 65535)
                {
                    devicePorts.Add(configuredCandidate);
                }

                var activeCandidate = activePort + i;
                if (activeCandidate >= 1024 && activeCandidate <= 65535)
                {
                    devicePorts.Add(activeCandidate);
                }
            }

            return devicePorts
                .OrderBy(port => port)
                .Select(port => (devicePort: port, hostPort: activePort))
                .ToList();
        }

        private static int ResolveActiveStandbyPortOrDefault()
        {
            try
            {
                var active = RemoteHostEditorBootstrap.Host.ActiveStandbyPort;
                if (active >= 1024 && active <= 65535)
                {
                    return active;
                }
            }
            catch
            {
                // Fall back to configured standby port.
            }

            return ResolveConfiguredStandbyPort();
        }

        private static int ResolveConfiguredStandbyPort()
        {
            var settings = RemoteHostEditorBootstrap.Settings;
            var configured = settings != null ? settings.standbyPort : DefaultStandbyPort;
            return Mathf.Clamp(configured, 1024, 65535);
        }

        private static bool TryProbeAdbDevices(string adbExecutable, out AdbDeviceProbeResult probe, out string reason)
        {
            probe = new AdbDeviceProbeResult();
            reason = null;

            if (string.IsNullOrWhiteSpace(adbExecutable))
            {
                reason = "ADB executable path is empty.";
                return false;
            }

            if (!TryRunAdbCommand(
                    adbExecutable,
                    "devices",
                    AdbProbeTimeoutMs,
                    out var exitCode,
                    out var stdOut,
                    out var stdErr,
                    out reason))
            {
                return false;
            }

            _ = exitCode;
            _ = stdErr;
            ParseAdbDevicesOutput(stdOut, probe);
            reason = BuildAdbInstallTargetSummary(probe);
            return true;
        }

        private static bool TryRestartAdbServer(string adbExecutable, out string reason)
        {
            reason = null;
            if (string.IsNullOrWhiteSpace(adbExecutable))
            {
                reason = "ADB executable path is empty.";
                return false;
            }

            ClearCachedAdbProbeResult();
            var killFailed = false;
            var killFailureReason = string.Empty;
            if (!TryRunAdbCommand(
                    adbExecutable,
                    "kill-server",
                    AdbRestartTimeoutMs,
                    out var killExitCode,
                    out var killStdOut,
                    out var killStdErr,
                    out var killReason,
                    treatNonZeroExitAsFailure: false))
            {
                killFailed = true;
                killFailureReason = killReason;
                if (TryForceTerminateAdbProcess(adbExecutable, out var forceKillReason))
                {
                    Debug.LogWarning(
                        $"[RemoteControl] adb kill-server timed out/failed. " +
                        $"Force-killed adb process and continuing restart ({forceKillReason}).");
                }
                else
                {
                    Debug.LogWarning(
                        $"[RemoteControl] adb kill-server failed ({killReason}); " +
                        $"force-kill fallback did not confirm success ({forceKillReason}). " +
                        "Continuing to start-server.");
                }
            }

            if (!killFailed && killExitCode != 0)
            {
                Debug.LogWarning(
                    $"[RemoteControl] adb kill-server exited with code {killExitCode}. " +
                    $"{FirstMeaningfulAdbMessage(killStdErr, killStdOut) ?? "Continuing to start-server."}");
            }

            if (!TryRunAdbCommand(
                    adbExecutable,
                    "start-server",
                    AdbRestartTimeoutMs,
                    out var startExitCode,
                    out var startStdOut,
                    out var startStdErr,
                    out var startReason,
                    treatNonZeroExitAsFailure: false))
            {
                reason = killFailed
                    ? $"adb start-server failed after kill fallback ({killFailureReason}): {startReason}"
                    : $"adb start-server failed: {startReason}";
                return false;
            }

            if (startExitCode != 0)
            {
                reason = FirstMeaningfulAdbMessage(startStdErr, startStdOut) ?? $"adb start-server exited with code {startExitCode}.";
                return false;
            }

            reason = killFailed
                ? "kill-server fallback used; start-server completed."
                : "kill-server/start-server completed.";
            return true;
        }

        private static bool TryForceTerminateAdbProcess(string adbExecutable, out string reason)
        {
            reason = null;
            if (string.IsNullOrWhiteSpace(adbExecutable))
            {
                reason = "ADB executable path is empty.";
                return false;
            }

            if (!IsWindows())
            {
                reason = "Force-kill fallback is currently implemented for Windows only.";
                return false;
            }

            var adbFileName = Path.GetFileName(adbExecutable);
            if (string.IsNullOrWhiteSpace(adbFileName))
            {
                adbFileName = "adb.exe";
            }

            if (!TryRunCommandWithTimeout(
                    fileName: "taskkill",
                    arguments: $"/F /T /IM {adbFileName}",
                    workingDirectory: Directory.GetCurrentDirectory(),
                    timeoutMs: AdbForceKillTimeoutMs,
                    exitCode: out var exitCode,
                    stdOut: out var stdOut,
                    stdErr: out var stdErr,
                    reason: out var commandReason))
            {
                reason = commandReason;
                return false;
            }

            if (exitCode == 0)
            {
                reason = "taskkill completed.";
                return true;
            }

            var message = FirstMeaningfulAdbMessage(stdErr, stdOut) ?? $"taskkill exit={exitCode}";
            if (message.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("no running instance", StringComparison.OrdinalIgnoreCase) >= 0 ||
                message.IndexOf("not running", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                reason = message;
                return true;
            }

            reason = message;
            return false;
        }

        private static bool TryRunAdbCommand(
            string adbExecutable,
            string arguments,
            int timeoutMs,
            out int exitCode,
            out string stdOut,
            out string stdErr,
            out string reason,
            bool treatNonZeroExitAsFailure = true)
        {
            exitCode = -1;
            stdOut = string.Empty;
            stdErr = string.Empty;
            reason = null;

            if (string.IsNullOrWhiteSpace(adbExecutable))
            {
                reason = "ADB executable path is empty.";
                return false;
            }

            if (!TryRunCommandWithTimeout(
                    fileName: adbExecutable,
                    arguments: arguments,
                    workingDirectory: Directory.GetCurrentDirectory(),
                    timeoutMs: timeoutMs,
                    exitCode: out exitCode,
                    stdOut: out stdOut,
                    stdErr: out stdErr,
                    reason: out var commandReason))
            {
                reason = commandReason;
                return false;
            }

            if (treatNonZeroExitAsFailure && exitCode != 0)
            {
                var meaningful = FirstMeaningfulAdbMessage(stdErr, stdOut);
                reason = meaningful ?? $"adb {arguments} exited with code {exitCode}.";
                return false;
            }

            return true;
        }

        private static string FirstMeaningfulAdbMessage(params string[] sources)
        {
            if (sources == null)
            {
                return null;
            }

            foreach (var source in sources)
            {
                if (string.IsNullOrWhiteSpace(source))
                {
                    continue;
                }

                var lines = source.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rawLine in lines)
                {
                    var line = rawLine?.Trim();
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    if (line.StartsWith("* daemon", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    return line;
                }
            }

            return null;
        }

        private static string ResolveAdbExecutable(AndroidToolchainPaths toolchain)
        {
            if (!string.IsNullOrWhiteSpace(toolchain?.adbExecutable))
            {
                return toolchain.adbExecutable;
            }

            return FindExecutableOnPath(IsWindows() ? "adb.exe" : "adb");
        }

        private static string ResolveAdbExecutableFromSdk(string sdkRoot)
        {
            var adbCandidate = CombineIfNotNull(sdkRoot, "platform-tools", IsWindows() ? "adb.exe" : "adb");
            if (!string.IsNullOrWhiteSpace(adbCandidate) && File.Exists(adbCandidate))
            {
                return adbCandidate;
            }

            return null;
        }
    }
}
