using System;
using UnityEngine;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private bool EnsureFinalCompositedFrameCapture(Camera sourceCamera, Vector2Int resolution)
        {
            if (!IsStreamableCamera(sourceCamera))
            {
                return false;
            }

            var reuseExisting =
                _finalFrameCopyActive &&
                _streamSourceCamera == sourceCamera &&
                _captureTexture != null &&
                _captureTexture.width == resolution.x &&
                _captureTexture.height == resolution.y &&
                _finalFrameCaptureDriver != null;
            if (reuseExisting)
            {
                return true;
            }

            ReleaseCaptureResources();
            _streamSourceCamera = sourceCamera;
            _captureTexture = CreateCaptureTexture(resolution, depthBufferBits: 24);
            _finalFrameScratchTexture = CreateCaptureTexture(resolution, depthBufferBits: 0);
            _activeCaptureResolution = resolution;

            if (!EnsureFinalFrameCaptureDriver())
            {
                ReleaseCaptureResources();
                return false;
            }

            _finalFrameCaptureDriver.Bind(this);
            _finalFrameCopyActive = true;
            _finalFrameCopyFailureReported = false;
            _finalFrameCopyValidating = true;
            _finalFrameFirstCopyReported = false;
            _finalFrameCopiedFrameCount = 0;
            _finalFrameCopyStartedAt = Time.realtimeSinceStartupAsDouble;
            EmitFinalFrameCaptureConfigurationIfNeeded();
            return true;
        }

        private bool EnsureFinalFrameCaptureDriver()
        {
            if (_finalFrameCaptureDriver != null)
            {
                return true;
            }

            var go = new GameObject("__RemoteControlFinalFrameCaptureDriver")
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            try
            {
                _finalFrameCaptureDriver = go.AddComponent<EndOfFrameCaptureDriver>();
                return _finalFrameCaptureDriver != null;
            }
            catch
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(go);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }

                _finalFrameCaptureDriver = null;
                return false;
            }
        }

        private void OnFinalCompositedFrameCaptured()
        {
            if (!_finalFrameCopyActive || _captureTexture == null || _finalFrameScratchTexture == null)
            {
                return;
            }

            try
            {
                ScreenCapture.CaptureScreenshotIntoRenderTexture(_finalFrameScratchTexture);
                Graphics.Blit(_finalFrameScratchTexture, _captureTexture);
                RecordLatestVideoFrameCorrelation();
                _finalFrameCopiedFrameCount++;
                if (!_finalFrameFirstCopyReported)
                {
                    _finalFrameFirstCopyReported = true;
                    UpdateStatus("video_capture_final_frame_first_copy");
                }

                CopyPendingReconfigureFrameIfNeeded();
                CopyValidationRollbackFrameIfNeeded();
            }
            catch (Exception ex)
            {
                if (!_finalFrameCopyFailureReported)
                {
                    _finalFrameCopyFailureReported = true;
                    UpdateStatus($"video_capture_final_frame_error:{ex.Message}");
                }

                if (_pendingVideoOutputReconfigure && !_pendingReconfigureFailureReported)
                {
                    _pendingReconfigureFailureReported = true;
                    UpdateStatus($"orientation_dynamic_reconfigure_error:{ex.Message}");
                }
            }
        }

        private void ValidateFinalFrameCopyHealth()
        {
            if (!_finalFrameCopyActive || !_finalFrameCopyValidating)
            {
                return;
            }

            if (_finalFrameCopiedFrameCount > 0)
            {
                _finalFrameCopyValidating = false;
                return;
            }

            if (_finalFrameCopyFailureReported)
            {
                _finalFrameCopyValidating = false;
                UpdateStatus("video_capture_final_frame_failed:copy_error");
                return;
            }

            var elapsed = Time.realtimeSinceStartupAsDouble - _finalFrameCopyStartedAt;
            if (elapsed < FinalFrameCopyValidationTimeoutSeconds)
            {
                return;
            }

            _finalFrameCopyValidating = false;
            UpdateStatus("video_capture_final_frame_failed:no_first_copy");
        }

        private static void DirectCopyTexture(Texture source, RenderTexture destination)
        {
            if (source == null || destination == null)
            {
                return;
            }

            Graphics.Blit(source, destination);
        }

        private void CopyPendingReconfigureFrameIfNeeded()
        {
            if (!_pendingVideoOutputReconfigure ||
                _pendingReconfigureCaptureTexture == null ||
                _pendingReconfigureScratchTexture == null)
            {
                return;
            }

            ScreenCapture.CaptureScreenshotIntoRenderTexture(_pendingReconfigureScratchTexture);
            Graphics.Blit(_pendingReconfigureScratchTexture, _pendingReconfigureCaptureTexture);
            _pendingReconfigureCopiedFrameCount++;
            if (_pendingReconfigureFirstCopyReported)
            {
                return;
            }

            _pendingReconfigureFirstCopyReported = true;
            UpdateStatus(
                $"orientation_dynamic_reconfigure_staged_first_copy:resolution={_pendingReconfigureResolution.x}x{_pendingReconfigureResolution.y}");
        }

        private void CopyValidationRollbackFrameIfNeeded()
        {
            if (!_awaitingReconfigureReadyValidation || _reconfigureValidationPreviousCaptureTexture == null)
            {
                return;
            }

            Graphics.Blit(_finalFrameScratchTexture, _reconfigureValidationPreviousCaptureTexture);
        }

        internal bool TryBeginVideoOutputReconfigure(int remoteScreenWidth, int remoteScreenHeight, string reason)
        {
            if (_peer == null || _videoSender == null || _videoTrack == null)
            {
                return false;
            }

            if (_streamSourceCamera == null || !IsStreamableCamera(_streamSourceCamera))
            {
                return false;
            }

            if (!_finalFrameCopyActive || _captureTexture == null || _finalFrameScratchTexture == null)
            {
                return false;
            }

            if (_pendingVideoOutputReconfigure)
            {
                return false;
            }

            if (_awaitingReconfigureReadyValidation)
            {
                return false;
            }

            var targetResolution = ResolveResolution(_settings, remoteScreenWidth, remoteScreenHeight);
            if (targetResolution.x <= 0 || targetResolution.y <= 0)
            {
                return false;
            }

            var normalizedReason = string.IsNullOrWhiteSpace(reason) ? "display_change" : reason.Trim();
            var currentResolution = _activeCaptureResolution;
            if (currentResolution.x == targetResolution.x && currentResolution.y == targetResolution.y)
            {
                _remoteScreenWidth = remoteScreenWidth;
                _remoteScreenHeight = remoteScreenHeight;
                UpdateStatus("orientation_recovery_path:dynamic_reconfigure");
                UpdateStatus(
                    $"orientation_dynamic_reconfigure_ready:resolution={currentResolution.x}x{currentResolution.y};reason=noop_{normalizedReason}");
                return true;
            }

            try
            {
                _pendingReconfigureCaptureTexture = CreateCaptureTexture(targetResolution, depthBufferBits: 24);
                _pendingReconfigureScratchTexture = CreateCaptureTexture(targetResolution, depthBufferBits: 0);
                _pendingReconfigureVideoTrack = new VideoStreamTrack(_pendingReconfigureCaptureTexture, CopyTextureForTrack);
                _pendingReconfigureResolution = targetResolution;
                _pendingReconfigureRemoteScreenWidth = remoteScreenWidth;
                _pendingReconfigureRemoteScreenHeight = remoteScreenHeight;
                _pendingReconfigureReason = normalizedReason;
                _pendingVideoOutputReconfigure = true;
                _pendingReconfigureFailureReported = false;
                _pendingReconfigureFirstCopyReported = false;
                _pendingReconfigureCopiedFrameCount = 0;
                _pendingReconfigureStartedAt = Time.realtimeSinceStartupAsDouble;
                UpdateStatus("orientation_recovery_path:dynamic_reconfigure");
                UpdateStatus(
                    $"orientation_dynamic_reconfigure_started:resolution={targetResolution.x}x{targetResolution.y};reason={normalizedReason}");
                return true;
            }
            catch (Exception ex)
            {
                ReleasePendingVideoOutputReconfigure();
                UpdateStatus("orientation_recovery_path:stable_stream");
                UpdateStatus($"orientation_dynamic_reconfigure_fallback_stable_stream_ready:reason=stage_prepare_error:{ex.Message}");
                return false;
            }
        }

        private void TickPendingVideoOutputReconfigure()
        {
            if (!_pendingVideoOutputReconfigure)
            {
                return;
            }

            if (_pendingReconfigureFailureReported)
            {
                FailPendingVideoOutputReconfigure("stage_copy_error");
                return;
            }

            if (_pendingReconfigureCopiedFrameCount > 0)
            {
                CompletePendingVideoOutputReconfigure();
                return;
            }

            var elapsed = Time.realtimeSinceStartupAsDouble - _pendingReconfigureStartedAt;
            if (elapsed < DynamicReconfigureValidationTimeoutSeconds)
            {
                return;
            }

            FailPendingVideoOutputReconfigure("stage_timeout");
        }

        private void CompletePendingVideoOutputReconfigure()
        {
            if (_videoSender == null || _pendingReconfigureVideoTrack == null)
            {
                FailPendingVideoOutputReconfigure("sender_missing");
                return;
            }

            if (!_videoSender.ReplaceTrack(_pendingReconfigureVideoTrack))
            {
                FailPendingVideoOutputReconfigure("replace_track_failed");
                return;
            }

            ReleaseVideoOutputReconfigureValidationResources();
            var previousTrack = _videoTrack;
            var previousCaptureTexture = _captureTexture;
            var previousScratchTexture = _finalFrameScratchTexture;
            var previousResolution = _activeCaptureResolution;
            var previousRemoteScreenWidth = _remoteScreenWidth;
            var previousRemoteScreenHeight = _remoteScreenHeight;
            var reason = _pendingReconfigureReason ?? "display_change";
            _videoTrack = _pendingReconfigureVideoTrack;
            _captureTexture = _pendingReconfigureCaptureTexture;
            _finalFrameScratchTexture = _pendingReconfigureScratchTexture;
            _activeCaptureResolution = _pendingReconfigureResolution;
            _remoteScreenWidth = _pendingReconfigureRemoteScreenWidth;
            _remoteScreenHeight = _pendingReconfigureRemoteScreenHeight;
            _pendingReconfigureVideoTrack = null;
            _pendingReconfigureCaptureTexture = null;
            _pendingReconfigureScratchTexture = null;
            _pendingVideoOutputReconfigure = false;
            _pendingReconfigureFailureReported = false;
            _pendingReconfigureFirstCopyReported = false;
            _pendingReconfigureCopiedFrameCount = 0;
            _pendingReconfigureStartedAt = 0d;
            _pendingReconfigureRemoteScreenWidth = 0;
            _pendingReconfigureRemoteScreenHeight = 0;
            _pendingReconfigureReason = null;
            _awaitingReconfigureReadyValidation = true;
            _reconfigureValidationPreviousVideoTrack = previousTrack;
            _reconfigureValidationPreviousCaptureTexture = previousCaptureTexture;
            _reconfigureValidationPreviousScratchTexture = previousScratchTexture;
            _reconfigureValidationPreviousResolution = previousResolution;
            _reconfigureValidationPreviousRemoteScreenWidth = previousRemoteScreenWidth;
            _reconfigureValidationPreviousRemoteScreenHeight = previousRemoteScreenHeight;
            _reconfigureValidationReason = reason;

            ApplyVideoSenderRuntimeTuning();
            ApplyVideoCodecPreferenceIfConfigured();
            var targetFps = WebRtcVideoSenderProfileResolver.ResolveEffectiveTargetFramerate(_settings, _activeCaptureResolution);
            ApplyVideoSenderProfile(_activeCaptureResolution, targetFps);
            UpdateStatus(
                $"orientation_dynamic_reconfigure_track_replaced:resolution={_activeCaptureResolution.x}x{_activeCaptureResolution.y};reason={reason}");
            UpdateStatus(
                $"video_track:{_activeCaptureResolution.x}x{_activeCaptureResolution.y}@{targetFps} source={_streamSourceCamera?.name ?? "-"} capture=FinalCompositedFrameCopy");
        }

        private void FailPendingVideoOutputReconfigure(string reason)
        {
            ReleasePendingVideoOutputReconfigure();
            UpdateStatus("orientation_recovery_path:stable_stream");
            UpdateStatus($"orientation_dynamic_reconfigure_fallback_stable_stream_ready:reason={reason}");
        }

        internal void ConfirmPendingVideoOutputReconfigureReady()
        {
            if (!_awaitingReconfigureReadyValidation)
            {
                return;
            }

            var reason = string.IsNullOrWhiteSpace(_reconfigureValidationReason)
                ? "display_change"
                : _reconfigureValidationReason;
            ReleaseVideoOutputReconfigureValidationResources();
            UpdateStatus(
                $"orientation_dynamic_reconfigure_ready:resolution={_activeCaptureResolution.x}x{_activeCaptureResolution.y};reason={reason}");
        }

        internal bool TryBeginVideoOutputRollbackToStableStream(string reason)
        {
            if (!_awaitingReconfigureReadyValidation ||
                _videoSender == null ||
                _reconfigureValidationPreviousVideoTrack == null ||
                _reconfigureValidationPreviousCaptureTexture == null ||
                _reconfigureValidationPreviousScratchTexture == null)
            {
                return false;
            }

            if (!_videoSender.ReplaceTrack(_reconfigureValidationPreviousVideoTrack))
            {
                return false;
            }

            var fallbackTrack = _reconfigureValidationPreviousVideoTrack;
            var fallbackCaptureTexture = _reconfigureValidationPreviousCaptureTexture;
            var fallbackScratchTexture = _reconfigureValidationPreviousScratchTexture;
            var fallbackResolution = _reconfigureValidationPreviousResolution;
            var fallbackRemoteScreenWidth = _reconfigureValidationPreviousRemoteScreenWidth;
            var fallbackRemoteScreenHeight = _reconfigureValidationPreviousRemoteScreenHeight;
            ClearVideoOutputReconfigureValidationState();

            var provisionalTrack = _videoTrack;
            var provisionalCaptureTexture = _captureTexture;
            var provisionalScratchTexture = _finalFrameScratchTexture;
            _videoTrack = fallbackTrack;
            _captureTexture = fallbackCaptureTexture;
            _finalFrameScratchTexture = fallbackScratchTexture;
            _activeCaptureResolution = fallbackResolution;
            _remoteScreenWidth = fallbackRemoteScreenWidth;
            _remoteScreenHeight = fallbackRemoteScreenHeight;
            _awaitingRollbackReadyValidation = true;
            _rollbackValidationReason = string.IsNullOrWhiteSpace(reason) ? "client_ready_timeout" : reason.Trim();

            ApplyVideoSenderRuntimeTuning();
            ApplyVideoCodecPreferenceIfConfigured();
            var targetFps = WebRtcVideoSenderProfileResolver.ResolveEffectiveTargetFramerate(_settings, _activeCaptureResolution);
            ApplyVideoSenderProfile(_activeCaptureResolution, targetFps);
            UpdateStatus($"orientation_dynamic_reconfigure_fallback_stable_stream_started:reason={_rollbackValidationReason}");
            UpdateStatus(
                $"orientation_dynamic_reconfigure_fallback_stable_stream_track_replaced:resolution={_activeCaptureResolution.x}x{_activeCaptureResolution.y};reason={_rollbackValidationReason}");
            UpdateStatus(
                $"video_track:{_activeCaptureResolution.x}x{_activeCaptureResolution.y}@{targetFps} source={_streamSourceCamera?.name ?? "-"} capture=FinalCompositedFrameCopy");

            DisposeVideoTrack(provisionalTrack);
            DestroyRenderTexture(provisionalCaptureTexture);
            DestroyRenderTexture(provisionalScratchTexture);
            return true;
        }

        internal void ConfirmPendingVideoOutputRollbackReady()
        {
            if (!_awaitingRollbackReadyValidation)
            {
                return;
            }

            var reason = string.IsNullOrWhiteSpace(_rollbackValidationReason)
                ? "client_ready_timeout"
                : _rollbackValidationReason;
            ClearVideoOutputRollbackValidationState();
            UpdateStatus("orientation_recovery_path:stable_stream");
            UpdateStatus($"orientation_dynamic_reconfigure_fallback_stable_stream_ready:reason={reason}");
        }

        internal void NotifyOrientationRecoveryRestartLastResort(string reason)
        {
            var normalizedReason = string.IsNullOrWhiteSpace(reason) ? "rollback_timeout" : reason.Trim();
            ClearVideoOutputRollbackValidationState();
            UpdateStatus("orientation_recovery_path:restart");
            UpdateStatus($"orientation_dynamic_reconfigure_fallback_restart:reason={normalizedReason}");
        }

        private void ReleasePendingVideoOutputReconfigure()
        {
            DisposeVideoTrack(_pendingReconfigureVideoTrack);
            DestroyRenderTexture(_pendingReconfigureCaptureTexture);
            DestroyRenderTexture(_pendingReconfigureScratchTexture);
            _pendingReconfigureVideoTrack = null;
            _pendingReconfigureCaptureTexture = null;
            _pendingReconfigureScratchTexture = null;
            _pendingVideoOutputReconfigure = false;
            _pendingReconfigureFailureReported = false;
            _pendingReconfigureFirstCopyReported = false;
            _pendingReconfigureCopiedFrameCount = 0;
            _pendingReconfigureStartedAt = 0d;
            _pendingReconfigureResolution = default;
            _pendingReconfigureRemoteScreenWidth = 0;
            _pendingReconfigureRemoteScreenHeight = 0;
            _pendingReconfigureReason = null;
        }

        private void ReleaseVideoOutputReconfigureValidationResources()
        {
            DisposeVideoTrack(_reconfigureValidationPreviousVideoTrack);
            DestroyRenderTexture(_reconfigureValidationPreviousCaptureTexture);
            DestroyRenderTexture(_reconfigureValidationPreviousScratchTexture);
            ClearVideoOutputReconfigureValidationState();
            ClearVideoOutputRollbackValidationState();
        }

        private void ClearVideoOutputReconfigureValidationState()
        {
            _awaitingReconfigureReadyValidation = false;
            _reconfigureValidationPreviousVideoTrack = null;
            _reconfigureValidationPreviousCaptureTexture = null;
            _reconfigureValidationPreviousScratchTexture = null;
            _reconfigureValidationPreviousResolution = default;
            _reconfigureValidationPreviousRemoteScreenWidth = 0;
            _reconfigureValidationPreviousRemoteScreenHeight = 0;
            _reconfigureValidationReason = null;
        }

        private void ClearVideoOutputRollbackValidationState()
        {
            _awaitingRollbackReadyValidation = false;
            _rollbackValidationReason = null;
        }
    }
}
