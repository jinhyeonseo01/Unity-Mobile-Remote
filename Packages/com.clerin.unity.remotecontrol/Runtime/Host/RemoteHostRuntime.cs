using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public static class RemoteHostRuntime
    {
        private static readonly RemoteHostService InstanceValue = new RemoteHostService();

        public static RemoteHostService Instance => InstanceValue;

        public static void Tick(double timeSeconds)
        {
            InstanceValue.Tick(timeSeconds);
        }

        public static void FlushPendingInput()
        {
            InstanceValue.FlushPendingInput();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration()
        {
            // Keep singleton lifetime stable across domain reloads.
        }
    }
}
