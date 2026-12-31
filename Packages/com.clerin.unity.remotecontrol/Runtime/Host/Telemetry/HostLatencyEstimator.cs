using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: maintain pending ping ledger and estimate host->mobile one-way latency.
    /// Inputs: ping send/receive timestamps and companion pong payload timestamps.
    /// Outputs: rolling average latency in configured window.
    /// Threading: call from host lifecycle lock only.
    /// Failure handling: invalid samples are ignored (returns false).
    /// </summary>
    internal sealed class HostLatencyEstimator : ILatencyEstimator
    {
        private readonly struct LatencySample
        {
            public readonly long HostReceiveTimestampMs;
            public readonly double OneWayLatencyMs;

            public LatencySample(long hostReceiveTimestampMs, double oneWayLatencyMs)
            {
                HostReceiveTimestampMs = hostReceiveTimestampMs;
                OneWayLatencyMs = oneWayLatencyMs;
            }
        }

        private readonly Dictionary<string, long> _pendingPingSentAtMs = new Dictionary<string, long>();
        private readonly Queue<string> _pendingPingOrder = new Queue<string>();
        private readonly Queue<LatencySample> _latencySamples = new Queue<LatencySample>();

        private bool _hasClockOffsetEstimate;
        private double _clockOffsetMs;
        private double _averageLatencyMs = double.NaN;

        public double AverageLatencyMs => _averageLatencyMs;

        public void Reset()
        {
            _pendingPingSentAtMs.Clear();
            _pendingPingOrder.Clear();
            _latencySamples.Clear();
            _hasClockOffsetEstimate = false;
            _clockOffsetMs = 0d;
            _averageLatencyMs = double.NaN;
        }

        public void TrackPendingPing(string pingId, long hostSendTimestampMs, int maxPendingPings)
        {
            if (string.IsNullOrWhiteSpace(pingId) || hostSendTimestampMs <= 0)
            {
                return;
            }

            _pendingPingSentAtMs[pingId] = hostSendTimestampMs;
            _pendingPingOrder.Enqueue(pingId);
            while (_pendingPingOrder.Count > Math.Max(16, maxPendingPings))
            {
                var stalePingId = _pendingPingOrder.Dequeue();
                _pendingPingSentAtMs.Remove(stalePingId);
            }
        }

        public bool TryResolveTrackedPing(string pingId, out long hostSendTimestampMs)
        {
            hostSendTimestampMs = 0L;
            if (string.IsNullOrWhiteSpace(pingId))
            {
                return false;
            }

            if (!_pendingPingSentAtMs.TryGetValue(pingId, out hostSendTimestampMs))
            {
                return false;
            }

            _pendingPingSentAtMs.Remove(pingId);
            return true;
        }

        public void EvictExpiredPendingPings(long nowTimestampMs, long pendingPingExpireMs)
        {
            var expireMs = Math.Max(1000, pendingPingExpireMs);
            while (_pendingPingOrder.Count > 0)
            {
                var oldestPingId = _pendingPingOrder.Peek();
                if (!_pendingPingSentAtMs.TryGetValue(oldestPingId, out var hostSendTimestampMs))
                {
                    _pendingPingOrder.Dequeue();
                    continue;
                }

                if (nowTimestampMs - hostSendTimestampMs <= expireMs)
                {
                    break;
                }

                _pendingPingOrder.Dequeue();
                _pendingPingSentAtMs.Remove(oldestPingId);
            }
        }

        public bool TryTranslateClientTimestampToHostClock(long clientTimestampMs, out double hostTimestampMs)
        {
            hostTimestampMs = 0d;
            if (!_hasClockOffsetEstimate || clientTimestampMs <= 0)
            {
                return false;
            }

            hostTimestampMs = clientTimestampMs - _clockOffsetMs;
            return !double.IsNaN(hostTimestampMs) && !double.IsInfinity(hostTimestampMs);
        }

        public bool TryRecordPong(
            long hostSendTimestampMs,
            long hostReceiveTimestampMs,
            ControlMessage message,
            long latencyWindowMs,
            double maxReasonableLatencyMs,
            double clockOffsetSmoothing,
            out double updatedAverageLatencyMs)
        {
            updatedAverageLatencyMs = _averageLatencyMs;
            var oneWayLatencyMs = EstimateOneWayLatencyMs(
                hostSendTimestampMs,
                hostReceiveTimestampMs,
                message,
                Math.Max(500d, maxReasonableLatencyMs),
                Math.Max(0.05d, Math.Min(0.8d, clockOffsetSmoothing)));
            if (double.IsNaN(oneWayLatencyMs))
            {
                return false;
            }

            _latencySamples.Enqueue(new LatencySample(hostReceiveTimestampMs, oneWayLatencyMs));
            var windowMs = Math.Max(200, latencyWindowMs);
            while (_latencySamples.Count > 0 &&
                   hostReceiveTimestampMs - _latencySamples.Peek().HostReceiveTimestampMs > windowMs)
            {
                _latencySamples.Dequeue();
            }

            if (_latencySamples.Count == 0)
            {
                _averageLatencyMs = double.NaN;
                updatedAverageLatencyMs = _averageLatencyMs;
                return true;
            }

            var sum = 0d;
            foreach (var sample in _latencySamples)
            {
                sum += sample.OneWayLatencyMs;
            }

            _averageLatencyMs = sum / _latencySamples.Count;
            updatedAverageLatencyMs = _averageLatencyMs;
            return true;
        }

        private double EstimateOneWayLatencyMs(
            long hostSendTimestampMs,
            long hostReceiveTimestampMs,
            ControlMessage message,
            double maxReasonableLatencyMs,
            double clockOffsetSmoothing)
        {
            if (hostSendTimestampMs <= 0 || hostReceiveTimestampMs <= hostSendTimestampMs)
            {
                return double.NaN;
            }

            var hostRttMs = hostReceiveTimestampMs - hostSendTimestampMs;
            if (message == null || message.clientReceiveTimestampMs <= 0)
            {
                return ClampLatency(hostRttMs * 0.5d, maxReasonableLatencyMs);
            }

            var clientReceiveTimestampMs = message.clientReceiveTimestampMs;
            var clientSendTimestampMs = message.clientSendTimestampMs > 0
                ? message.clientSendTimestampMs
                : clientReceiveTimestampMs;
            if (clientSendTimestampMs < clientReceiveTimestampMs)
            {
                clientSendTimestampMs = clientReceiveTimestampMs;
            }

            var networkRttMs = hostRttMs - (clientSendTimestampMs - clientReceiveTimestampMs);
            if (networkRttMs < 0d)
            {
                networkRttMs = hostRttMs;
            }

            if (networkRttMs < 0d || networkRttMs > maxReasonableLatencyMs * 2d)
            {
                return double.NaN;
            }

            var measuredOffsetMs =
                ((clientReceiveTimestampMs - hostSendTimestampMs) + (clientSendTimestampMs - hostReceiveTimestampMs)) * 0.5d;
            if (!_hasClockOffsetEstimate)
            {
                _clockOffsetMs = measuredOffsetMs;
                _hasClockOffsetEstimate = true;
            }
            else
            {
                _clockOffsetMs += (measuredOffsetMs - _clockOffsetMs) * clockOffsetSmoothing;
            }

            var clientDeliveryTimestampMs = ResolveClientDeliveryTimestampMs(message, clientReceiveTimestampMs);
            var oneWayLatencyMs = clientDeliveryTimestampMs - (hostSendTimestampMs + _clockOffsetMs);
            if (oneWayLatencyMs < 0d || oneWayLatencyMs > maxReasonableLatencyMs)
            {
                oneWayLatencyMs = networkRttMs * 0.5d;
            }

            return ClampLatency(oneWayLatencyMs, maxReasonableLatencyMs);
        }

        private static long ResolveClientDeliveryTimestampMs(ControlMessage message, long clientReceiveTimestampMs)
        {
            if (message == null)
            {
                return clientReceiveTimestampMs;
            }

            var decodeTimestampMs = message.clientDecodeTimestampMs;
            var renderTimestampMs = message.clientRenderTimestampMs;
            var candidateDeliveryTimestampMs = Math.Max(decodeTimestampMs, renderTimestampMs);
            return candidateDeliveryTimestampMs >= clientReceiveTimestampMs
                ? candidateDeliveryTimestampMs
                : clientReceiveTimestampMs;
        }

        private static double ClampLatency(double latencyMs, double maxReasonableLatencyMs)
        {
            if (double.IsNaN(latencyMs) || double.IsInfinity(latencyMs))
            {
                return double.NaN;
            }

            return Math.Max(0d, Math.Min(maxReasonableLatencyMs, latencyMs));
        }
    }
}
