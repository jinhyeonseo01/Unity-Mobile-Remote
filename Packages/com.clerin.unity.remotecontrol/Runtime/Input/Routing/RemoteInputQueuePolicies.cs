using System.Collections.Concurrent;
using System.Threading;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: bound touch queue growth by dropping oldest entries.
    /// Inputs: queue item and max queue depth.
    /// Outputs: updated queue.
    /// Threading: lock-free queue + atomic counters.
    /// Failure handling: no-throw; enqueue always attempts.
    /// </summary>
    internal interface ITouchQueuePolicy
    {
        void Enqueue(ConcurrentQueue<RemoteTouchBatch> queue, RemoteTouchBatch batch, int maxQueued, ref int queuedCount);
    }

    internal sealed class DropOldestTouchQueuePolicy : ITouchQueuePolicy
    {
        public void Enqueue(ConcurrentQueue<RemoteTouchBatch> queue, RemoteTouchBatch batch, int maxQueued, ref int queuedCount)
        {
            while (Volatile.Read(ref queuedCount) >= maxQueued)
            {
                if (!queue.TryDequeue(out _))
                {
                    break;
                }

                Interlocked.Decrement(ref queuedCount);
            }

            queue.Enqueue(batch);
            Interlocked.Increment(ref queuedCount);
        }
    }

    /// <summary>
    /// Responsibility: bound pointer queue while preserving button edge events.
    /// Inputs: pointer frame + max queue depth.
    /// Outputs: updated queue with button down/up preserved.
    /// Threading: lock-free queue + atomic counters.
    /// Failure handling: no-throw; enqueue always attempts.
    /// </summary>
    internal interface IPointerQueuePolicy
    {
        void Enqueue(ConcurrentQueue<RemotePointerFrame> queue, RemotePointerFrame frame, int maxQueued, ref int queuedCount);
    }

    internal sealed class PreserveButtonPointerQueuePolicy : IPointerQueuePolicy
    {
        public void Enqueue(ConcurrentQueue<RemotePointerFrame> queue, RemotePointerFrame frame, int maxQueued, ref int queuedCount)
        {
            if (!RemoteInputDeliveryPolicy.IsCriticalPointerAction(frame.Action))
            {
                while (Volatile.Read(ref queuedCount) >= maxQueued)
                {
                    if (!queue.TryDequeue(out _))
                    {
                        break;
                    }

                    Interlocked.Decrement(ref queuedCount);
                }
            }

            queue.Enqueue(frame);
            Interlocked.Increment(ref queuedCount);
        }
    }

    /// <summary>
    /// Responsibility: latest-only latch for high-rate frames (sensor/gamepad).
    /// Inputs: newest frame.
    /// Outputs: consume-latest semantics.
    /// Threading: lock-protected.
    /// Failure handling: no-throw state transitions.
    /// </summary>
    internal sealed class LatestValueLatch<T> where T : struct
    {
        private readonly object _gate = new object();
        private bool _hasValue;
        private T _value;

        public void SetLatest(in T value)
        {
            lock (_gate)
            {
                _value = value;
                _hasValue = true;
            }
        }

        public bool TryConsume(out T value)
        {
            lock (_gate)
            {
                if (!_hasValue)
                {
                    value = default;
                    return false;
                }

                value = _value;
                _hasValue = false;
                return true;
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _hasValue = false;
                _value = default;
            }
        }
    }
}
