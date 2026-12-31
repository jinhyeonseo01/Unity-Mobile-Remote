using UnityEngine;
using UnityEngine.Serialization;

namespace Clerin.UnityRemoteControl
{
    public enum VideoResolutionMode
    {
        Fixed1080p,
        Fixed720p,
        Fixed540p,
        AutoMobileAspect,
    }

    public enum VideoAutoQuality
    {
        Full,
        Half,
        Quarter,
    }

    public enum VideoQualityMode
    {
        Manual,
        Auto,
    }

    public enum VideoCodecPreference
    {
        H264 = 0,
        VP8 = 1,
        VP9 = 2,
        AV1 = 3,
    }

    public enum VideoAutoProfile
    {
        LowLatency,
        Balanced,
        // Uses much higher bitrate envelope to keep output close to source quality.
        Quality,
    }

    public enum HostRuntimeState
    {
        Stopped,
        Standby,
        Streaming,
    }

    /// <summary>
    /// Single source of configurable runtime values used by host runtime and editor tooling.
    /// </summary>
    [CreateAssetMenu(fileName = "RemoteHostSettings", menuName = "Remote Control/Host Settings")]
    public sealed class RemoteHostSettings : ScriptableObject
    {
        [Header("Host")]
        public int standbyPort = 19090;
        public bool autoStandbyOnEditorLaunch = false;
        public bool autoStartStreamOnPlay = true;

        [Header("Find")]
        public bool enableMdnsDiscovery = true;
        public bool enableManualIpFallback = true;

        [Header("Input")]
        public bool enableSensors = true;

        [Header("Video")]
        [Tooltip("Fixed presets use explicit output size. Auto follows mobile aspect ratio with scale factor.")]
        public VideoResolutionMode resolutionMode = VideoResolutionMode.Fixed1080p;
        [Tooltip("Auto resolution scale applied when Resolution Mode is AutoMobileAspect.")]
        public VideoAutoQuality autoQuality = VideoAutoQuality.Full;
        [Range(15, 120)]
        [Tooltip("Target outgoing stream framerate (host encoder cap).")]
        public int targetFrameRate = 60;
        [Tooltip("Preferred outgoing video codec. Default is H264 for widest Android hardware compatibility.")]
        public VideoCodecPreference preferredVideoCodec = VideoCodecPreference.H264;
        [Range(5, 120)]
        [Tooltip("Upper bound for graphics sync timeout in WebRTC texture copy/encode path. Runtime auto-derives a responsiveness-first timeout from target FPS and clamps by this value.")]
        public int graphicsSyncTimeoutMs = 20;
        [HideInInspector]
        [Tooltip("Legacy toggle kept for backward compatibility. Use highResolutionFpsCap (0=Target FPS) instead.")]
        public bool enableHighResolutionFpsCap = true;
        [Range(0, 120)]
        [Tooltip("Optional FPS ceiling for 1080p+ streams. 0 uses Target Frame Rate (single-setting behavior).")]
        public int highResolutionFpsCap = 0;

        [Header("Video Quality")]
        [Tooltip("Manual uses explicit bitrate values. Auto selects bitrate envelope from profile.")]
        public VideoQualityMode qualityMode = VideoQualityMode.Auto;
        public VideoAutoProfile autoQualityProfile = VideoAutoProfile.Balanced;
        [Min(500)]
        public int manualMinBitrateKbps = 8_000;
        [Min(1_000)]
        public int manualMaxBitrateKbps = 25_000;
        [FormerlySerializedAs("manualVideoBufferMs")]
        [Range(0, 8)]
        [Tooltip("Manual quality mode video playout buffer on mobile (frames). 0 disables intentional playout delay buffering.")]
        public int manualVideoBufferFrames = 2;
        [FormerlySerializedAs("lowLatencyVideoBufferMs")]
        [Range(0, 8)]
        [Tooltip("Auto profile=LowLatency video buffer on mobile (frames). 0 disables intentional playout delay buffering.")]
        public int lowLatencyVideoBufferFrames = 0;
        [FormerlySerializedAs("balancedVideoBufferMs")]
        [Range(0, 8)]
        [Tooltip("Auto profile=Balanced video buffer on mobile (frames). 0 disables intentional playout delay buffering.")]
        public int balancedVideoBufferFrames = 0;
        [FormerlySerializedAs("qualityVideoBufferMs")]
        [Range(0, 8)]
        [Tooltip("Auto profile=Quality video buffer on mobile (frames). 0 disables intentional playout delay buffering.")]
        public int qualityVideoBufferFrames = 0;
        [Tooltip("Companion diagnostics mode: keep decode telemetry active while detaching renderer sink (decode-only path).")]
        public bool companionDecodeOnlyMode = false;

        [Header("Network")]
        public bool useCustomIceServers = false;
        public string stunUrl = "stun:stun.l.google.com:19302";
        public string turnUrl = string.Empty;
        public string turnUsername = string.Empty;
        public string turnCredential = string.Empty;

        [Header("Security")]
        public bool enablePairingToken = true;
        public string pairingToken = "123456";

        [Header("Runtime")]
        [Range(1, 30)]
        public int heartbeatTimeoutSeconds = 8;
        [Range(1, 5)]
        public int heartbeatSweepIntervalSeconds = 1;
        [Range(1, 10)]
        [Tooltip("Control ping interval for standby/streaming latency telemetry. Runtime enforces a minimum of 0.5s.")]
        public int pingIntervalSeconds = 2;
        [Range(200, 5000)]
        public int latencyAverageWindowMs = 1000;
        [Range(1000, 30000)]
        public int pendingPingExpireMs = 10000;
        [Range(16, 512)]
        public int maxPendingPings = 128;
        [Range(16, 512)]
        public int maxQueuedTouchBatches = 128;
        [Range(1, 16)]
        public int discoveryPortOffset = 1;
        [Range(1000, 10000)]
        public int maxReasonableLatencyMs = 5000;
        [Range(0.05f, 0.8f)]
        public float clockOffsetSmoothing = 0.2f;
        [Tooltip("If enabled, terminate active session when WebRTC transport errors/failures occur.")]
        public bool stopSessionOnWebRtcFault = true;
        [Tooltip("If enabled, terminate active session when the selected controller disconnects.")]
        public bool stopSessionOnControllerDisconnect = true;
        [Tooltip("If enabled, terminate active session when active controller heartbeat times out.")]
        public bool stopSessionOnControllerHeartbeatTimeout = true;

        [FormerlySerializedAs("preferH264Codec")]
        [SerializeField, HideInInspector]
        private bool _legacyPreferH264Codec = true;

        [SerializeField, HideInInspector]
        private bool _preferredVideoCodecMigrated;

        private void OnEnable()
        {
            MigrateLegacyCodecPreference();
        }

        private void OnValidate()
        {
            MigrateLegacyCodecPreference();
        }

        private void MigrateLegacyCodecPreference()
        {
            if (_preferredVideoCodecMigrated)
            {
                return;
            }

            preferredVideoCodec = _legacyPreferH264Codec
                ? VideoCodecPreference.H264
                : VideoCodecPreference.VP8;
            _preferredVideoCodecMigrated = true;
        }
    }
}
