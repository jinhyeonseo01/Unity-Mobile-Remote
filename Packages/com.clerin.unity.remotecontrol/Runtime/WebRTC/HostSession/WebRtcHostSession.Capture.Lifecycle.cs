using UnityEngine;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private void ReleaseCaptureResources()
        {
            DetachFinalFrameCopyHook();
            DestroyRenderTexture(_captureTexture);
            DestroyRenderTexture(_finalFrameScratchTexture);
            _captureTexture = null;
            _finalFrameScratchTexture = null;
            _streamSourceCamera = null;
            _activeCaptureResolution = default;
            ResetLatestVideoFrameCorrelation();
        }

        private void DetachFinalFrameCopyHook()
        {
            _finalFrameCopyActive = false;
            _finalFrameCopyFailureReported = false;
            _finalFrameCopyValidating = false;
            _finalFrameFirstCopyReported = false;
            _finalFrameCopiedFrameCount = 0;
            _finalFrameCopyStartedAt = 0d;

            if (_finalFrameCaptureDriver == null)
            {
                return;
            }

            try
            {
                _finalFrameCaptureDriver.Unbind(this);
            }
            catch
            {
                // Ignore final-frame capture unbind failures during teardown.
            }

            try
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_finalFrameCaptureDriver.gameObject);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_finalFrameCaptureDriver.gameObject);
                }
            }
            catch
            {
                // Ignore final-frame capture driver destroy failures during teardown.
            }

            _finalFrameCaptureDriver = null;
        }

        private static void DestroyRenderTexture(RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            try
            {
                texture.Release();
            }
            catch
            {
                // Ignore texture release failures during teardown.
            }

            try
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(texture);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            catch
            {
                // Ignore texture destroy failures.
            }
        }

        private static void DisposeVideoTrack(VideoStreamTrack track)
        {
            if (track == null)
            {
                return;
            }

            try
            {
                track.Dispose();
            }
            catch
            {
                // Ignore track dispose failures during teardown.
            }
        }
    }
}
