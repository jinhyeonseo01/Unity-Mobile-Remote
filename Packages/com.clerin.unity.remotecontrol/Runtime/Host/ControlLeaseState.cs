namespace Clerin.UnityRemoteControl
{
    public sealed class ControlLeaseState
    {
        public string ControllerDeviceId { get; private set; }

        public bool Acquire(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return false;
            }

            if (ControllerDeviceId == null)
            {
                ControllerDeviceId = deviceId;
                return true;
            }

            return ControllerDeviceId == deviceId;
        }

        public void Release(string deviceId)
        {
            if (ControllerDeviceId == deviceId)
            {
                ControllerDeviceId = null;
            }
        }

        public void ReleaseAll()
        {
            ControllerDeviceId = null;
        }
    }
}
