using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: track rendered mobile frame age relative to the originating host capture time.
    /// Inputs: host-correlated frame timestamps echoed through pong and a host clock translator.
    /// Outputs: rolling average display frame age in milliseconds.
    /// Threading: call from host lifecycle lock only.
    /// Failure handling: invalid or untranslatable samples are ignored (returns false).
    /// </summary>
    internal sealed class HostDisplayFrameAgeEstimator
    {
        private readonly struct FrameAgeSample
        {
            public readonly long HostReceiveTimestampMs;
            public readonly double FrameAgeMs;

            public FrameAgeSample(long hostReceiveTimestampMs, double frameAgeMs)
            {
                HostReceiveTimestampMs = hostReceiveTimestampMs;
                FrameAgeMs = frameAgeMs;
            }
        }

        private readonly Queue<FrameAgeSample> _frameAgeSamples = new Queue<FrameAgeSample>();
        private double _averageFrameAgeMs = double.NaN;

        public double AverageFrameAgeMs => _averageFrameAgeMs;

        public void Reset()
        {
            _frameAgeSamples.Clear();
            _averageFrameAgeMs = double.NaN;
        }

        public bool TryRecordPong(
            long hostReceiveTimestampMs,
            ControlMessage message,
            ILatencyEstimator latencyEstimator,
            long latencyWindowMs,
            double maxReasonableLatencyMs,
            out double updatedAverageFrameAgeMs)
        {
            updatedAverageFrameAgeMs = _averageFrameAgeMs;
            if (hostReceiveTimestampMs <= 0 || message == null || latencyEstimator == null)
            {
                return false;
            }

            if (message.hostVideoFrameTimestampMs <= 0 || message.clientRenderTimestampMs <= 0)
            {
                return false;
            }

            if (!latencyEstimator.TryTranslateClientTimestampToHostClock(
                    message.clientRenderTimestampMs,
                    out var renderedAtHostClockMs))
            {
                return false;
            }

            var maxFrameAgeMs = Math.Max(500d, maxReasonableLatencyMs);
            var frameAgeMs = renderedAtHostClockMs - message.hostVideoFrameTimestampMs;
            if (double.IsNaN(frameAgeMs) || double.IsInfinity(frameAgeMs) ||
                frameAgeMs < 0d || frameAgeMs > maxFrameAgeMs)
            {
                return false;
            }

            _frameAgeSamples.Enqueue(new FrameAgeSample(hostReceiveTimestampMs, frameAgeMs));
            var windowMs = Math.Max(200, latencyWindowMs);
            while (_frameAgeSamples.Count > 0 &&
                   hostReceiveTimestampMs - _frameAgeSamples.Peek().HostReceiveTimestampMs > windowMs)
            {
                _frameAgeSamples.Dequeue();
            }

            if (_frameAgeSamples.Count == 0)
            {
                _averageFrameAgeMs = double.NaN;
                updatedAverageFrameAgeMs = _averageFrameAgeMs;
                return true;
            }

            var sum = 0d;
            foreach (var sample in _frameAgeSamples)
            {
                sum += sample.FrameAgeMs;
            }

            _averageFrameAgeMs = sum / _frameAgeSamples.Count;
            updatedAverageFrameAgeMs = _averageFrameAgeMs;
            return true;
        }
    }
}
