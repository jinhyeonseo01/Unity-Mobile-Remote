using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    [Serializable]
    public sealed class ControlMessage
    {
        public string type;
        public string sessionId;
        public string selectedDeviceId;

        public string clientId;
        public string deviceId;
        public string displayName;
        public string platform;
        public string appVersion;
        public bool supportsTouch;
        public bool supportsSensors;
        public int screenWidth;
        public int screenHeight;

        public string hostState;
        public bool enableManualIpFallback;
        public int enableSensors = -1;
        public int decodeOnlyVideo = -1;
        public int videoBufferFrames = -1;
        public int videoBufferMs = -1;
        public int targetFrameRate = -1;
        public string pairingToken;
        public string pingId;
        public long hostTimestampMs;
        public long hostVideoFrameTimestampMs;
        public long hostVideoFrameSequence;
        public long clientReceiveTimestampMs;
        public long clientSendTimestampMs;
        public long clientDecodeTimestampMs;
        public long clientRenderTimestampMs;
        public string telemetryType;
        public string telemetryPayload;

        public string sdpType;
        public string sdp;
        public string candidate;
        public string sdpMid;
        public int sdpMLineIndex;

        public string error;

        public string ToJson()
        {
            return JsonUtility.ToJson(this);
        }

        public static bool TryFromJson(string json, out ControlMessage message)
        {
            message = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                message = JsonUtility.FromJson<ControlMessage>(json);
                return message != null && !string.IsNullOrWhiteSpace(message.type);
            }
            catch
            {
                return false;
            }
        }
    }
}
