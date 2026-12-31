using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        private sealed class ProcessExecutionResult
        {
            public bool started;
            public int exitCode = -1;
            public bool timedOut;
            public string standardOutput;
            public string standardError;
            public Exception exception;
        }

        private static bool RunProcess(
            string workingDirectory,
            string fileName,
            string arguments,
            IDictionary<string, string> environmentVariables = null,
            Action<string> onOutputLine = null,
            string standardInput = null,
            int timeoutMs = 0,
            string timeoutLabel = null)
        {
            var result = RunProcessDetailed(
                workingDirectory,
                fileName,
                arguments,
                environmentVariables,
                onOutputLine,
                standardInput,
                timeoutMs,
                timeoutLabel);
            return result.started && result.exitCode == 0;
        }

        private static ProcessExecutionResult RunProcessDetailed(
            string workingDirectory,
            string fileName,
            string arguments,
            IDictionary<string, string> environmentVariables = null,
            Action<string> onOutputLine = null,
            string standardInput = null,
            int timeoutMs = 0,
            string timeoutLabel = null)
        {
            try
            {
                var safeTimeoutMs = Math.Max(0, timeoutMs);
                var processLabel = string.IsNullOrWhiteSpace(timeoutLabel)
                    ? Path.GetFileName(fileName)
                    : timeoutLabel.Trim();
                var startInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = !string.IsNullOrEmpty(standardInput),
                    CreateNoWindow = true,
                };

                if (environmentVariables != null)
                {
                    foreach (var pair in environmentVariables)
                    {
                        if (string.IsNullOrWhiteSpace(pair.Key))
                        {
                            continue;
                        }

                        startInfo.EnvironmentVariables[pair.Key] = pair.Value ?? string.Empty;
                    }
                }

                var stdOutBuilder = new StringBuilder();
                var stdErrBuilder = new StringBuilder();
                var stdOutQueue = new ConcurrentQueue<string>();
                var stdErrQueue = new ConcurrentQueue<string>();

                using var process = new Process
                {
                    StartInfo = startInfo,
                };

                process.OutputDataReceived += (_, eventArgs) =>
                {
                    if (!string.IsNullOrEmpty(eventArgs.Data))
                    {
                        stdOutQueue.Enqueue(eventArgs.Data);
                    }
                };
                process.ErrorDataReceived += (_, eventArgs) =>
                {
                    if (!string.IsNullOrEmpty(eventArgs.Data))
                    {
                        stdErrQueue.Enqueue(eventArgs.Data);
                    }
                };

                if (!process.Start())
                {
                    Debug.LogError("[RemoteControl] Failed to start process.");
                    return new ProcessExecutionResult
                    {
                        started = false,
                    };
                }

                if (!string.IsNullOrEmpty(standardInput))
                {
                    try
                    {
                        process.StandardInput.Write(standardInput);
                        process.StandardInput.Flush();
                        process.StandardInput.Close();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[RemoteControl] Failed to write process stdin: {ex.Message}");
                    }
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                var startedAtUtc = DateTime.UtcNow;
                while (!process.WaitForExit(ProcessWaitSliceMs))
                {
                    FlushProcessLineQueue(stdOutQueue, stdOutBuilder, onOutputLine);
                    FlushProcessLineQueue(stdErrQueue, stdErrBuilder, onOutputLine);
                    if (safeTimeoutMs <= 0
                        || (DateTime.UtcNow - startedAtUtc).TotalMilliseconds < safeTimeoutMs)
                    {
                        continue;
                    }

                    try
                    {
                        process.Kill();
                    }
                    catch (Exception killException)
                    {
                        Debug.LogWarning($"[RemoteControl] Failed to terminate timed out process {processLabel}: {killException.Message}");
                    }

                    try
                    {
                        process.WaitForExit(ProcessWaitSliceMs);
                    }
                    catch
                    {
                        // Best-effort wait after timeout/kill.
                    }

                    FlushProcessLineQueue(stdOutQueue, stdOutBuilder, onOutputLine);
                    FlushProcessLineQueue(stdErrQueue, stdErrBuilder, onOutputLine);

                    var timeoutStdOut = stdOutBuilder.ToString();
                    var timeoutStdErr = stdErrBuilder.ToString();
                    var timeoutMessage = $"{processLabel} timed out after {safeTimeoutMs} ms.";
                    if (string.IsNullOrWhiteSpace(timeoutStdErr))
                    {
                        timeoutStdErr = timeoutMessage;
                    }
                    else
                    {
                        timeoutStdErr = $"{timeoutStdErr.TrimEnd()}{Environment.NewLine}{timeoutMessage}";
                    }

                    Debug.LogError($"[RemoteControl] {timeoutMessage} Command={fileName} {arguments}");
                    return new ProcessExecutionResult
                    {
                        started = true,
                        exitCode = -1,
                        timedOut = true,
                        standardOutput = timeoutStdOut,
                        standardError = timeoutStdErr,
                    };
                }

                process.WaitForExit();
                FlushProcessLineQueue(stdOutQueue, stdOutBuilder, onOutputLine);
                FlushProcessLineQueue(stdErrQueue, stdErrBuilder, onOutputLine);

                var stdOut = stdOutBuilder.ToString();
                var stdErr = stdErrBuilder.ToString();

                if (!string.IsNullOrWhiteSpace(stdOut))
                {
                    Debug.Log($"[RemoteControl][Process] {stdOut}");
                }

                if (!string.IsNullOrWhiteSpace(stdErr))
                {
                    Debug.LogWarning($"[RemoteControl][Process] {stdErr}");
                }

                Debug.Log($"[RemoteControl] Command exited with code {process.ExitCode}: {fileName} {arguments}");
                return new ProcessExecutionResult
                {
                    started = true,
                    exitCode = process.ExitCode,
                    standardOutput = stdOut,
                    standardError = stdErr,
                };
            }
            catch (Exception ex)
            {
                Debug.LogError($"[RemoteControl] Command failed ({fileName} {arguments}): {ex.Message}");
                return new ProcessExecutionResult
                {
                    started = false,
                    exception = ex,
                    standardError = ex.Message,
                };
            }
        }

        private static void FlushProcessLineQueue(
            ConcurrentQueue<string> lineQueue,
            StringBuilder sink,
            Action<string> onOutputLine)
        {
            if (lineQueue == null || sink == null)
            {
                return;
            }

            while (lineQueue.TryDequeue(out var line))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                sink.AppendLine(line);
                if (onOutputLine == null)
                {
                    continue;
                }

                try
                {
                    onOutputLine(line);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] Output line handler failed: {ex.Message}");
                }
            }
        }

        private static bool TryRunCommandWithTimeout(
            string fileName,
            string arguments,
            string workingDirectory,
            int timeoutMs,
            out int exitCode,
            out string stdOut,
            out string stdErr,
            out string reason)
        {
            exitCode = -1;
            stdOut = string.Empty;
            stdErr = string.Empty;
            reason = null;

            if (string.IsNullOrWhiteSpace(fileName))
            {
                reason = "Executable path is empty.";
                return false;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments ?? string.Empty,
                    WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Directory.GetCurrentDirectory() : workingDirectory,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                var stdOutBuilder = new StringBuilder();
                var stdErrBuilder = new StringBuilder();
                using var process = new Process
                {
                    StartInfo = startInfo,
                };

                process.OutputDataReceived += (_, eventArgs) =>
                {
                    if (!string.IsNullOrEmpty(eventArgs.Data))
                    {
                        stdOutBuilder.AppendLine(eventArgs.Data);
                    }
                };
                process.ErrorDataReceived += (_, eventArgs) =>
                {
                    if (!string.IsNullOrEmpty(eventArgs.Data))
                    {
                        stdErrBuilder.AppendLine(eventArgs.Data);
                    }
                };

                if (!process.Start())
                {
                    reason = $"Failed to start process: {fileName}";
                    return false;
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(Math.Max(500, timeoutMs)))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                        // Ignore process kill failures after timeout.
                    }

                    reason = $"{Path.GetFileName(fileName)} {arguments} timed out.";
                    return false;
                }

                process.WaitForExit();
                exitCode = process.ExitCode;
                stdOut = stdOutBuilder.ToString();
                stdErr = stdErrBuilder.ToString();
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return false;
            }
        }
    }
}
