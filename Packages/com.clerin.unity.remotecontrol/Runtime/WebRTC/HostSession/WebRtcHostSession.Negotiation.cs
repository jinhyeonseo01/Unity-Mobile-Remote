using System;
using System.Collections;
using UnityEngine;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private const double CameraAttachRetryIntervalSeconds = 0.25d;
        private const double CameraAttachStatusIntervalSeconds = 2d;

        private RTCPeerConnection _peer;
        private VideoStreamTrack _videoTrack;
        private RTCRtpSender _videoSender;
        private RTCSessionDescriptionAsyncOperation _createOfferOp;
        private RTCSetSessionDescriptionAsyncOperation _setLocalDescOp;
        private RTCSetSessionDescriptionAsyncOperation _setRemoteDescOp;
        private IEnumerator _webRtcUpdateLoop;
        private RTCSdpType _pendingRemoteDescriptionType = RTCSdpType.Offer;
        private bool _started;
        private bool _offerRequested;
        private bool _pendingInitialOfferStart;
        private bool _waitingForCamera;
        private double _nextCameraAttachAttemptAt;
        private double _nextCameraWaitingStatusAt;

        private void InitializePeerConnection()
        {
            var rtcConfig = BuildRtcConfiguration();
            _peer = new RTCPeerConnection(ref rtcConfig);
            _peer.OnIceCandidate = candidate =>
            {
                if (candidate == null)
                {
                    return;
                }

                LocalIceCandidateReady?.Invoke(candidate.Candidate, candidate.SdpMid, candidate.SdpMLineIndex ?? 0);
            };

            _peer.OnConnectionStateChange = state =>
            {
                IsConnected = state == RTCPeerConnectionState.Connected;
                UpdateStatus($"peer_state:{state}");
            };

            _peer.OnDataChannel = channel => AttachInputChannel(channel);
        }

        private void BeginWebRtcUpdateLoop()
        {
            _webRtcUpdateLoop = WebRTC.Update();
        }

        private void AdvanceWebRtcUpdateLoop()
        {
            _webRtcUpdateLoop?.MoveNext();
        }

        private void TickPendingOfferStart()
        {
            if (_offerRequested)
            {
                return;
            }

            var forceStatus = _pendingInitialOfferStart;
            _pendingInitialOfferStart = false;
            var now = Time.realtimeSinceStartupAsDouble;
            if (_waitingForCamera && now < _nextCameraAttachAttemptAt)
            {
                return;
            }

            TryStartOfferWithVideoTrack(forceStatus);
        }

        private void CompletePendingSessionDescriptionOperations()
        {
            if (_createOfferOp != null && _createOfferOp.IsDone)
            {
                if (_createOfferOp.IsError)
                {
                    UpdateStatus($"offer_error:{_createOfferOp.Error.message}");
                    _offerRequested = false;
                }
                else
                {
                    var desc = _createOfferOp.Desc;
                    _setLocalDescOp = _peer.SetLocalDescription(ref desc);
                    UpdateStatus("offer_sent");
                    LocalSdpReady?.Invoke("offer", desc.sdp);
                }
                _createOfferOp = null;
            }

            if (_setLocalDescOp != null && _setLocalDescOp.IsDone)
            {
                if (_setLocalDescOp.IsError)
                {
                    UpdateStatus($"set_local_error:{_setLocalDescOp.Error.message}");
                }
                _setLocalDescOp = null;
            }

            if (_setRemoteDescOp != null && _setRemoteDescOp.IsDone)
            {
                if (_setRemoteDescOp.IsError)
                {
                    UpdateStatus($"set_remote_error:{_setRemoteDescOp.Error.message}");
                }
                else
                {
                    if (_pendingRemoteDescriptionType == RTCSdpType.Answer)
                    {
                        UpdateStatus("answer_applied");
                    }
                    UpdateStatus($"remote_{_pendingRemoteDescriptionType}_applied");
                }
                _setRemoteDescOp = null;
            }
        }

        private void ApplyRemoteSdpInternal(string sdpType, string sdp)
        {
            if (_peer == null || string.IsNullOrWhiteSpace(sdpType) || string.IsNullOrWhiteSpace(sdp))
            {
                return;
            }

            var type = sdpType.Equals("answer", StringComparison.OrdinalIgnoreCase) ? RTCSdpType.Answer : RTCSdpType.Offer;
            var desc = new RTCSessionDescription
            {
                type = type,
                sdp = sdp,
            };

            _pendingRemoteDescriptionType = type;
            _setRemoteDescOp = _peer.SetRemoteDescription(ref desc);
        }

        private void AddRemoteIceCandidateInternal(string candidate, string sdpMid, int sdpMLineIndex)
        {
            if (_peer == null || string.IsNullOrWhiteSpace(candidate))
            {
                return;
            }

            var init = new RTCIceCandidateInit
            {
                candidate = candidate,
                sdpMid = sdpMid,
                sdpMLineIndex = sdpMLineIndex,
            };

            _peer.AddIceCandidate(new RTCIceCandidate(init));
        }

        private void TryStartOfferWithVideoTrack(bool forceStatus = false)
        {
            if (_peer == null || _offerRequested || _createOfferOp != null)
            {
                return;
            }

            if (TryAttachVideoTrack())
            {
                _waitingForCamera = false;
                BeginCreateOffer();
                _offerRequested = true;
                return;
            }

            var now = Time.realtimeSinceStartupAsDouble;
            _waitingForCamera = true;
            _nextCameraAttachAttemptAt = now + CameraAttachRetryIntervalSeconds;
            if (forceStatus || now >= _nextCameraWaitingStatusAt)
            {
                _nextCameraWaitingStatusAt = now + CameraAttachStatusIntervalSeconds;
                UpdateStatus("camera_waiting:No active game camera. Press Play and ensure one enabled Camera renders Display 1.");
            }
        }

        private bool TryAttachVideoTrack()
        {
            if (_peer == null)
            {
                return false;
            }

            if (_videoTrack != null && _videoSender != null)
            {
                return true;
            }

            var camera = TryGetStreamingCamera();
            if (camera == null)
            {
                return false;
            }

            try
            {
                var resolution = ResolveResolution(_settings, _remoteScreenWidth, _remoteScreenHeight);
                var targetFps = WebRtcVideoSenderProfileResolver.ResolveEffectiveTargetFramerate(_settings, resolution);
                if (!TryCreateVideoTrack(camera, resolution, out var track))
                {
                    return false;
                }

                _videoTrack = track;
                _videoSender = _peer.AddTrack(_videoTrack);
                ApplyVideoCodecPreferenceIfConfigured();
                ApplyVideoSenderRuntimeTuning();
                ApplyVideoSenderProfile(resolution, targetFps);
                EmitVideoTrackIfChanged(resolution, targetFps, camera.name, "FinalCompositedFrameCopy");
                return true;
            }
            catch (Exception ex)
            {
                UpdateStatus($"camera_attach_error:{ex.Message}");
                return false;
            }
        }

        private void BeginCreateOffer()
        {
            if (_peer == null)
            {
                return;
            }

            UpdateStatus("offer_requested");
            _createOfferOp = _peer.CreateOffer();
        }
    }
}
