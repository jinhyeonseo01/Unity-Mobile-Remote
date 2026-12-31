using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Owns a single host-side WebRTC peer (video out + input DataChannel in).
    /// </summary>
    public sealed partial class WebRtcHostSession : IDisposable
    {
        public event Action<string, string> LocalSdpReady;
        public event Action<string, string, int> LocalIceCandidateReady;
        public event Action<byte[]> InputBinaryReceived;
        public event Action<string> StatusChanged;

        private readonly RemoteHostSettings _settings;
        private int _remoteScreenWidth;
        private int _remoteScreenHeight;
        private bool _hasEmittedVideoParams;
        private uint _lastVideoParamsFps;
        private ulong _lastVideoParamsMinBitrate;
        private ulong _lastVideoParamsMaxBitrate;
        private string _lastVideoCodecStatusKey;
        private string _lastVideoCodecStatusValue;
        private bool _hasEmittedVideoTrack;
        private Vector2Int _lastVideoTrackResolution;
        private uint _lastVideoTrackFps;
        private string _lastVideoTrackCameraName;
        private string _lastVideoTrackCaptureName;
        private int _lastGraphicsSyncTimeoutMs = int.MinValue;
        private bool _emittedFinalFrameCaptureStatus;
        private bool _emittedFinalFrameOrientationStatus;
        private bool _emittedTrackCopyModeStatus;
        private long _latestVideoFrameTimestampMs;
        private long _latestVideoFrameSequence;

        public bool IsConnected { get; private set; }
        public double OutboundVideoBitrateKbps { get; private set; } = double.NaN;
        public double OutboundVideoFramesPerSecond { get; private set; } = double.NaN;
        public ulong OutboundVideoBytesSentTotal { get; private set; }

        public WebRtcHostSession(RemoteHostSettings settings, int remoteScreenWidth = 0, int remoteScreenHeight = 0)
        {
            _settings = settings;
            _remoteScreenWidth = remoteScreenWidth;
            _remoteScreenHeight = remoteScreenHeight;
        }

        /// <summary>
        /// Creates peer, track, and data channels; then emits local offer/ICE via callbacks.
        /// </summary>
        public void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            IsConnected = false;
            ResetVideoSenderStats();
            ResetNeutralStatusEmissionState();
            UpdateStatus("webrtc_starting");
            ConfigureGraphicsSyncTimeout();

            InitializePeerConnection();
            CreateInputDataChannels();
            _pendingInitialOfferStart = true;
            BeginWebRtcUpdateLoop();
        }

        /// <summary>
        /// Advances WebRTC coroutine and flushes pending SDP operation states.
        /// </summary>
        public void Tick()
        {
            if (!_started)
            {
                return;
            }

            AdvanceWebRtcUpdateLoop();
            ValidateFinalFrameCopyHealth();
            TickPendingVideoOutputReconfigure();
            UpdateVideoSenderStats();
            TickPendingOfferStart();
            CompletePendingSessionDescriptionOperations();
        }

        /// <summary>
        /// Applies remote SDP (offer/answer). Host flow expects answer in normal path.
        /// </summary>
        public void ApplyRemoteSdp(string sdpType, string sdp)
        {
            ApplyRemoteSdpInternal(sdpType, sdp);
        }

        /// <summary>
        /// Adds remote ICE candidate received over signaling channel.
        /// </summary>
        public void AddRemoteIceCandidate(string candidate, string sdpMid, int sdpMLineIndex)
        {
            AddRemoteIceCandidateInternal(candidate, sdpMid, sdpMLineIndex);
        }

        /// <summary>
        /// Fully releases peer-side resources and returns to cold state.
        /// </summary>
        public void Stop()
        {
            IsConnected = false;

            CloseAndDisposeInputChannel(ref _inputCriticalChannel);
            CloseAndDisposeInputChannel(ref _inputFastChannel);
            CloseAndDisposeInputChannel(ref _inputLegacyChannel);

            try
            {
                _videoTrack?.Dispose();
            }
            catch
            {
                // Ignore track dispose errors.
            }
            _videoTrack = null;
            _videoSender = null;
            ReleaseCaptureResources();
            ReleasePendingVideoOutputReconfigure();
            ReleaseVideoOutputReconfigureValidationResources();

            try
            {
                _peer?.Close();
            }
            catch
            {
                // Ignore peer shutdown errors.
            }

            try
            {
                _peer?.Dispose();
            }
            catch
            {
                // Ignore peer dispose errors.
            }
            _peer = null;

            _createOfferOp = null;
            _setLocalDescOp = null;
            _setRemoteDescOp = null;
            _offerRequested = false;
            _pendingInitialOfferStart = false;
            _waitingForCamera = false;
            ResetVideoSenderStats();
            _nextCameraAttachAttemptAt = 0d;
            _nextCameraWaitingStatusAt = 0d;

            _webRtcUpdateLoop = null;
            _started = false;
            ResetNeutralStatusEmissionState();
            UpdateStatus("webrtc_stopped");
        }

        public void Dispose()
        {
            Stop();
        }

        internal bool TryGetLatestVideoFrameCorrelation(out long hostVideoFrameTimestampMs, out long hostVideoFrameSequence)
        {
            hostVideoFrameTimestampMs = _latestVideoFrameTimestampMs;
            hostVideoFrameSequence = _latestVideoFrameSequence;
            return hostVideoFrameTimestampMs > 0 && hostVideoFrameSequence > 0;
        }

        private void UpdateStatus(string value)
        {
            StatusChanged?.Invoke(value);
        }

        private void ResetNeutralStatusEmissionState()
        {
            _hasEmittedVideoParams = false;
            _lastVideoParamsFps = 0u;
            _lastVideoParamsMinBitrate = 0ul;
            _lastVideoParamsMaxBitrate = 0ul;
            _lastVideoCodecStatusKey = null;
            _lastVideoCodecStatusValue = null;
            _hasEmittedVideoTrack = false;
            _lastVideoTrackResolution = default;
            _lastVideoTrackFps = 0u;
            _lastVideoTrackCameraName = null;
            _lastVideoTrackCaptureName = null;
            _lastGraphicsSyncTimeoutMs = int.MinValue;
            _emittedFinalFrameCaptureStatus = false;
            _emittedFinalFrameOrientationStatus = false;
            _emittedTrackCopyModeStatus = false;
        }

        private void RecordLatestVideoFrameCorrelation()
        {
            _latestVideoFrameSequence++;
            _latestVideoFrameTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private void ResetLatestVideoFrameCorrelation()
        {
            _latestVideoFrameTimestampMs = 0L;
            _latestVideoFrameSequence = 0L;
        }

        private void EmitVideoParamsIfChanged(uint maxFps, ulong minBitrate, ulong maxBitrate)
        {
            if (_hasEmittedVideoParams &&
                _lastVideoParamsFps == maxFps &&
                _lastVideoParamsMinBitrate == minBitrate &&
                _lastVideoParamsMaxBitrate == maxBitrate)
            {
                return;
            }

            _hasEmittedVideoParams = true;
            _lastVideoParamsFps = maxFps;
            _lastVideoParamsMinBitrate = minBitrate;
            _lastVideoParamsMaxBitrate = maxBitrate;
            UpdateStatus($"video_params:fps={maxFps},min={minBitrate},max={maxBitrate}");
        }

        private void EmitVideoCodecStatusIfChanged(string statusKey, string statusValue = null)
        {
            if (string.IsNullOrWhiteSpace(statusKey))
            {
                return;
            }

            var normalizedValue = string.IsNullOrWhiteSpace(statusValue) ? null : statusValue.Trim();
            if (string.Equals(_lastVideoCodecStatusKey, statusKey, StringComparison.Ordinal) &&
                string.Equals(_lastVideoCodecStatusValue, normalizedValue, StringComparison.Ordinal))
            {
                return;
            }

            _lastVideoCodecStatusKey = statusKey;
            _lastVideoCodecStatusValue = normalizedValue;
            UpdateStatus(normalizedValue == null ? statusKey : $"{statusKey}:{normalizedValue}");
        }

        private void EmitVideoTrackIfChanged(Vector2Int resolution, uint fps, string cameraName, string captureName)
        {
            var normalizedCameraName = string.IsNullOrWhiteSpace(cameraName) ? "-" : cameraName.Trim();
            var normalizedCaptureName = string.IsNullOrWhiteSpace(captureName) ? "-" : captureName.Trim();
            if (_hasEmittedVideoTrack &&
                _lastVideoTrackResolution == resolution &&
                _lastVideoTrackFps == fps &&
                string.Equals(_lastVideoTrackCameraName, normalizedCameraName, StringComparison.Ordinal) &&
                string.Equals(_lastVideoTrackCaptureName, normalizedCaptureName, StringComparison.Ordinal))
            {
                return;
            }

            _hasEmittedVideoTrack = true;
            _lastVideoTrackResolution = resolution;
            _lastVideoTrackFps = fps;
            _lastVideoTrackCameraName = normalizedCameraName;
            _lastVideoTrackCaptureName = normalizedCaptureName;
            UpdateStatus($"video_track:{resolution.x}x{resolution.y}@{fps} source={normalizedCameraName} capture={normalizedCaptureName}");
        }

        private void EmitGraphicsSyncTimeoutIfChanged(int timeoutMs)
        {
            if (_lastGraphicsSyncTimeoutMs == timeoutMs)
            {
                return;
            }

            _lastGraphicsSyncTimeoutMs = timeoutMs;
            UpdateStatus($"graphics_sync_timeout:{timeoutMs}ms");
        }

        private void EmitFinalFrameCaptureConfigurationIfNeeded()
        {
            if (!_emittedFinalFrameCaptureStatus)
            {
                _emittedFinalFrameCaptureStatus = true;
                UpdateStatus("video_capture_final_frame:composited_end_of_frame");
            }

            if (!_emittedFinalFrameOrientationStatus)
            {
                _emittedFinalFrameOrientationStatus = true;
                UpdateStatus("video_capture_final_frame_orientation:no_flip");
            }

            if (_emittedTrackCopyModeStatus)
            {
                return;
            }

            _emittedTrackCopyModeStatus = true;
            UpdateStatus("video_track_copy_mode:direct");
        }
    }
}
