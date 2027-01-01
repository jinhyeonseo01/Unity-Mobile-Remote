using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// One encoder with the textures that feed it and the flow control that belongs to its size and rate. None of it
    /// can change while in use, so other settings or another picture size need a new one.
    /// </summary>
    sealed class VideoPipeline : IDisposable
    {
        public readonly VideoSettings Settings;
        public readonly Vector2Int Size;
        public readonly NativeEncoder Encoder;
        public readonly FlowControl Flow;

        /// <summary>As large as the game's picture.</summary>
        public readonly RenderTexture Screen;
        /// <summary>As large as the video.</summary>
        public readonly RenderTexture Frame;
        public readonly IntPtr FramePointer;

        VideoPipeline(int width, int height, VideoSettings settings, Vector2Int size, int bitrate, bool wireless, NativeEncoder encoder)
        {
            Settings = settings;
            Size = size;
            Encoder = encoder;
            Flow = new FlowControl(bitrate, settings.Fps, wireless);
            Screen = CreateTexture(width, height);
            Frame = CreateTexture(size.x, size.y);
            FramePointer = Frame.GetNativeTexturePtr();
        }

        /// <summary>Returns null and the reason when this machine cannot encode.</summary>
        public static VideoPipeline Create(int width, int height, VideoSettings settings, bool wireless, out string error)
        {
            var size = settings.EncodeSize(width, height);
            var bitrate = settings.MaxBitrate(size);
            var encoder = NativeEncoder.Create(size.x, size.y, settings.Fps, bitrate, out error);
            return encoder == null ? null : new VideoPipeline(width, height, settings, size, bitrate, wireless, encoder);
        }

        public bool Fits(int width, int height, VideoSettings settings) =>
            Screen.width == width && Screen.height == height && Settings.Equals(settings);

        static RenderTexture CreateTexture(int width, int height)
        {
            // The bytes must end up display-encoded. In a linear project Unity captures linear values,
            // and an sRGB target encodes them on write.
            var format = QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.B8G8R8A8_SRGB : GraphicsFormat.B8G8R8A8_UNorm;
            var texture = new RenderTexture(width, height, 0, format) { hideFlags = HideFlags.HideAndDontSave, name = "Mobile Remote" };
            texture.Create();
            return texture;
        }

        /// <summary>Main thread only.</summary>
        public void Dispose()
        {
            Encoder.Dispose();
            foreach (var texture in new[] { Screen, Frame })
            {
                texture.Release();
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
