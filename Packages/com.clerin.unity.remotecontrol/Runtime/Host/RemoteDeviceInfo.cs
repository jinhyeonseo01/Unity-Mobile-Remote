using System;

namespace Clerin.UnityRemoteControl
{
    [Serializable]
    public sealed class RemoteDeviceInfo
    {
        public string clientId;
        public string deviceId;
        public string displayName;
        public string platform;
        public string appVersion;
        public bool supportsTouch;
        public bool supportsSensors;
        public int screenWidth;
        public int screenHeight;
        public string remoteAddress;
        public string connectionPath;
        public DateTime connectedAtUtc;
        public DateTime lastSeenUtc;
        public DateTime lastHelloAtUtc;
        public string lastHelloDisplaySignature;
        public bool connected;

        public RemoteDeviceInfo Clone()
        {
            return (RemoteDeviceInfo)MemberwiseClone();
        }
    }
}
