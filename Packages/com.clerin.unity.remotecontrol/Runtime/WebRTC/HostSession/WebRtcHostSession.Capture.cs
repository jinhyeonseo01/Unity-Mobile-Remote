using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private const string CaptureTextureName = "__RemoteControlCaptureTexture";
        private const int DefaultGraphicsSyncTimeoutMs = 20;
        private const int MinGraphicsSyncTimeoutMs = 4;
        private const int MaxGraphicsSyncTimeoutMs = 20;
        private const uint NanosecondsPerMillisecond = 1_000_000u;
        private const double FinalFrameCopyValidationTimeoutSeconds = 1.0d;
        private const double DynamicReconfigureValidationTimeoutSeconds = 0.35d;

        private sealed class EndOfFrameCaptureDriver : MonoBehaviour
        {
            private WebRtcHostSession _session;
            private Coroutine _loop;

            public void Bind(WebRtcHostSession session)
            {
                _session = session;
                if (_loop == null)
                {
                    _loop = StartCoroutine(CaptureLoop());
                }
            }

            public void Unbind(WebRtcHostSession session)
            {
                if (_session == session)
                {
                    _session = null;
                }
            }

            private IEnumerator CaptureLoop()
            {
                while (true)
                {
                    yield return new WaitForEndOfFrame();
                    _session?.OnFinalCompositedFrameCaptured();
                }
            }
        }

        private Camera _streamSourceCamera;
        private RenderTexture _captureTexture;
        private RenderTexture _finalFrameScratchTexture;
        private Vector2Int _activeCaptureResolution;
        private EndOfFrameCaptureDriver _finalFrameCaptureDriver;
        private bool _finalFrameCopyActive;
        private bool _finalFrameCopyFailureReported;
        private bool _finalFrameCopyValidating;
        private bool _finalFrameFirstCopyReported;
        private int _finalFrameCopiedFrameCount;
        private double _finalFrameCopyStartedAt;
        private RenderTexture _pendingReconfigureCaptureTexture;
        private RenderTexture _pendingReconfigureScratchTexture;
        private VideoStreamTrack _pendingReconfigureVideoTrack;
        private Vector2Int _pendingReconfigureResolution;
        private int _pendingReconfigureRemoteScreenWidth;
        private int _pendingReconfigureRemoteScreenHeight;
        private string _pendingReconfigureReason;
        private bool _pendingVideoOutputReconfigure;
        private bool _pendingReconfigureFailureReported;
        private bool _pendingReconfigureFirstCopyReported;
        private int _pendingReconfigureCopiedFrameCount;
        private double _pendingReconfigureStartedAt;
        private bool _awaitingReconfigureReadyValidation;
        private VideoStreamTrack _reconfigureValidationPreviousVideoTrack;
        private RenderTexture _reconfigureValidationPreviousCaptureTexture;
        private RenderTexture _reconfigureValidationPreviousScratchTexture;
        private Vector2Int _reconfigureValidationPreviousResolution;
        private int _reconfigureValidationPreviousRemoteScreenWidth;
        private int _reconfigureValidationPreviousRemoteScreenHeight;
        private string _reconfigureValidationReason;
        private bool _awaitingRollbackReadyValidation;
        private string _rollbackValidationReason;

        private bool TryCreateVideoTrack(Camera sourceCamera, Vector2Int resolution, out VideoStreamTrack track)
        {
            track = null;
            if (!EnsureFinalCompositedFrameCapture(sourceCamera, resolution))
            {
                return false;
            }

            track = new VideoStreamTrack(_captureTexture, CopyTextureForTrack);
            return true;
        }

        private void ConfigureGraphicsSyncTimeout()
        {
            try
            {
                var timeoutMs = ResolveGraphicsSyncTimeoutMs();
                WebRTC.SetGraphicsSyncTimeout((uint)timeoutMs * NanosecondsPerMillisecond);
                EmitGraphicsSyncTimeoutIfChanged(timeoutMs);
            }
            catch (System.Exception ex)
            {
                UpdateStatus($"graphics_sync_timeout_error:{ex.Message}");
            }
        }

        private int ResolveGraphicsSyncTimeoutMs()
        {
            var configuredCeilingMs = Mathf.Clamp(
                _settings != null ? _settings.graphicsSyncTimeoutMs : DefaultGraphicsSyncTimeoutMs,
                1,
                1000);

            var resolution = ResolveResolution(_settings, _remoteScreenWidth, _remoteScreenHeight);
            var targetFps = WebRtcVideoSenderProfileResolver.ResolveEffectiveTargetFramerate(_settings, resolution);
            if (targetFps == 0)
            {
                return configuredCeilingMs;
            }

            // Responsiveness-first: keep sync wait near one frame budget, then cap by configured ceiling.
            var frameBudgetMs = 1000f / targetFps;
            var responsiveTargetMs = Mathf.Clamp(
                Mathf.RoundToInt(frameBudgetMs * 0.9f),
                MinGraphicsSyncTimeoutMs,
                MaxGraphicsSyncTimeoutMs);
            return System.Math.Min(configuredCeilingMs, responsiveTargetMs);
        }

        private void CopyTextureForTrack(Texture source, RenderTexture destination)
        {
            DirectCopyTexture(source, destination);
        }

        private static RenderTexture CreateCaptureTexture(Vector2Int resolution, int depthBufferBits)
        {
            var format = WebRTC.GetSupportedRenderTextureFormat(SystemInfo.graphicsDeviceType);
            var texture = new RenderTexture(resolution.x, resolution.y, depthBufferBits, format)
            {
                name = CaptureTextureName,
                useMipMap = false,
                autoGenerateMips = false,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.Create();
            return texture;
        }

        private static Camera TryGetStreamingCamera()
        {
            var camera = Camera.main;
            if (IsStreamableCamera(camera))
            {
                return camera;
            }

            Camera bestDisplay1 = null;
            Camera bestFallback = null;
            var cameras = Camera.allCameras;
            for (var i = 0; i < cameras.Length; i++)
            {
                var candidate = cameras[i];
                if (!IsStreamableCamera(candidate))
                {
                    continue;
                }

                if (candidate.targetDisplay == 0)
                {
                    if (bestDisplay1 == null || candidate.depth > bestDisplay1.depth)
                    {
                        bestDisplay1 = candidate;
                    }

                    continue;
                }

                if (bestFallback == null || candidate.depth > bestFallback.depth)
                {
                    bestFallback = candidate;
                }
            }

            return bestDisplay1 ?? bestFallback;
        }

        private static bool IsStreamableCamera(Camera camera)
        {
            return camera != null &&
                   camera.enabled &&
                   camera.gameObject.activeInHierarchy &&
                   camera.cameraType == CameraType.Game;
        }
    }
}
