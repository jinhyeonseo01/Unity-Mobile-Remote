using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: enforce and restore runtime policy during active streaming.
    /// Inputs: current host settings and application runtime state.
    /// Outputs: runInBackground / targetFrameRate policy application.
    /// Threading: call from host lifecycle lock on main thread.
    /// Failure handling: restore failures are swallowed to avoid teardown cascading faults.
    /// </summary>
    internal sealed class StreamingRuntimePolicyService
    {
        private bool _runInBackgroundPolicyApplied;
        private bool _runInBackgroundBeforeStreaming;
        private bool _targetFrameRatePolicyApplied;
        private int _targetFrameRateBeforeStreaming = -1;

        public void Apply(RemoteHostSettings settings, Action<string> log)
        {
            if (!Application.isPlaying || _runInBackgroundPolicyApplied)
            {
                return;
            }

            _runInBackgroundBeforeStreaming = Application.runInBackground;
            if (!Application.runInBackground)
            {
                Application.runInBackground = true;
                log?.Invoke("Streaming runtime policy: Application.runInBackground forced to true.");
            }

            _runInBackgroundPolicyApplied = true;

            if (_targetFrameRatePolicyApplied)
            {
                return;
            }

            _targetFrameRateBeforeStreaming = Application.targetFrameRate;
            var configuredTarget = settings != null ? settings.targetFrameRate : 60;
            var desiredTargetFrameRate = Mathf.Clamp(configuredTarget, 15, 240);
            if (Application.targetFrameRate != desiredTargetFrameRate)
            {
                Application.targetFrameRate = desiredTargetFrameRate;
                log?.Invoke($"Streaming runtime policy: Application.targetFrameRate forced to {desiredTargetFrameRate}.");
            }

            _targetFrameRatePolicyApplied = true;
        }

        public void EnsureActive(RemoteHostSettings settings)
        {
            if (!_runInBackgroundPolicyApplied || !Application.isPlaying)
            {
                return;
            }

            if (!Application.runInBackground)
            {
                Application.runInBackground = true;
            }

            if (!_targetFrameRatePolicyApplied)
            {
                return;
            }

            var configuredTarget = settings != null ? settings.targetFrameRate : 60;
            var desiredTargetFrameRate = Mathf.Clamp(configuredTarget, 15, 240);
            if (Application.targetFrameRate != desiredTargetFrameRate)
            {
                Application.targetFrameRate = desiredTargetFrameRate;
            }
        }

        public void Restore()
        {
            if (!_runInBackgroundPolicyApplied)
            {
                return;
            }

            try
            {
                if (Application.runInBackground != _runInBackgroundBeforeStreaming)
                {
                    Application.runInBackground = _runInBackgroundBeforeStreaming;
                }
            }
            catch
            {
                // Ignore restore failures during teardown.
            }
            finally
            {
                _runInBackgroundPolicyApplied = false;
            }

            if (!_targetFrameRatePolicyApplied)
            {
                return;
            }

            try
            {
                if (Application.targetFrameRate != _targetFrameRateBeforeStreaming)
                {
                    Application.targetFrameRate = _targetFrameRateBeforeStreaming;
                }
            }
            catch
            {
                // Ignore restore failures during teardown.
            }
            finally
            {
                _targetFrameRatePolicyApplied = false;
            }
        }
    }
}
