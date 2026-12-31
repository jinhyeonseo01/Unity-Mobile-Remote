using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: shared input transport priority policy (critical vs low-latency).
    /// Inputs: normalized remote input frames/phases.
    /// Outputs: policy decisions consumed by queueing/dispatch components.
    /// Threading: stateless pure helpers.
    /// Failure handling: deterministic boolean policy; no side effects.
    /// </summary>
    internal static class RemoteInputDeliveryPolicy
    {
        public static bool IsCriticalTouchPhase(TouchPhase phase)
        {
            return phase == TouchPhase.Began ||
                   phase == TouchPhase.Ended ||
                   phase == TouchPhase.Canceled;
        }

        public static bool HasCriticalTouch(in RemoteTouchBatch batch)
        {
            var touches = batch.Touches;
            if (touches == null || touches.Length == 0)
            {
                return false;
            }

            for (var i = 0; i < touches.Length; i++)
            {
                if (IsCriticalTouchPhase(touches[i].Phase))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsCriticalPointerAction(RemotePointerAction action)
        {
            return action == RemotePointerAction.ButtonDown || action == RemotePointerAction.ButtonUp;
        }

        public static bool IsLowLatencyPointerAction(RemotePointerAction action)
        {
            return action == RemotePointerAction.Move || action == RemotePointerAction.Scroll;
        }

        public static bool MustDeliver(bool lowLatency)
        {
            return !lowLatency;
        }
    }
}
