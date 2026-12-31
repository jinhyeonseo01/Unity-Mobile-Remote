using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Responsibility: resolve WebRTC video sender encoding profile from host settings.
    /// Inputs: runtime settings + negotiated resolution/fps.
    /// Outputs: max fps and bitrate envelope for sender parameters.
    /// Threading: stateless pure helpers.
    /// Failure handling: clamps invalid values to safe defaults.
    /// </summary>
    internal static class WebRtcVideoSenderProfileResolver
    {
        private const int HighResolutionPixelThreshold = 1920 * 1080;

        public static (uint maxFps, ulong minBitrate, ulong maxBitrate) Resolve(RemoteHostSettings settings, Vector2Int resolution, uint targetFps)
        {
            if (settings != null && settings.qualityMode == VideoQualityMode.Manual)
            {
                return ResolveManualEncodingProfile(settings, targetFps);
            }

            var profile = settings != null ? settings.autoQualityProfile : VideoAutoProfile.Balanced;
            return ResolveAutoEncodingProfile(profile, resolution, targetFps);
        }

        public static uint ResolveEffectiveTargetFramerate(RemoteHostSettings settings, Vector2Int resolution)
        {
            var configured = ResolveTargetFramerate(settings);
            if (settings == null)
            {
                return configured;
            }

            var configuredCap = settings.highResolutionFpsCap;
            if (configuredCap <= 0)
            {
                return configured;
            }

            var pixelCount = Math.Max(0, resolution.x) * Math.Max(0, resolution.y);
            if (pixelCount < HighResolutionPixelThreshold)
            {
                return configured;
            }

            var cap = (uint)Mathf.Clamp(configuredCap, 15, 120);
            return Math.Min(configured, cap);
        }

        private static uint ResolveTargetFramerate(RemoteHostSettings settings)
        {
            var target = settings != null ? settings.targetFrameRate : 60;
            return (uint)Mathf.Clamp(target, 15, 120);
        }

        private static (uint maxFps, ulong minBitrate, ulong maxBitrate) ResolveManualEncodingProfile(RemoteHostSettings settings, uint targetFps)
        {
            var minKbps = Math.Max(500, settings.manualMinBitrateKbps);
            var maxKbps = Math.Max(minKbps + 500, settings.manualMaxBitrateKbps);
            var minBitrate = ToBitsPerSecond(minKbps);
            var maxBitrate = ToBitsPerSecond(maxKbps);
            return (targetFps, minBitrate, maxBitrate);
        }

        private static (uint maxFps, ulong minBitrate, ulong maxBitrate) ResolveAutoEncodingProfile(VideoAutoProfile profile, Vector2Int resolution, uint targetFps)
        {
            var pixelRate = resolution.x * (double)resolution.y * Math.Max(1u, targetFps);
            var (bitsPerPixel, minRatio, minClampMbps, maxClampMbps) = ResolveAutoProfileParameters(profile);
            maxClampMbps = ResolveProgressiveMaxClampMbps(profile, targetFps, maxClampMbps);

            var estimatedMax = (ulong)Mathf.Clamp(
                (float)(pixelRate * bitsPerPixel),
                minClampMbps * 1_000_000f,
                maxClampMbps * 1_000_000f);

            var estimatedMin = (ulong)Mathf.Clamp(
                (float)(estimatedMax * minRatio),
                (minClampMbps * 0.6f) * 1_000_000f,
                estimatedMax);

            if (estimatedMax <= estimatedMin)
            {
                estimatedMax = estimatedMin + 500_000ul;
            }

            return (targetFps, estimatedMin, estimatedMax);
        }

        private static (double bitsPerPixel, float minRatio, float minClampMbps, float maxClampMbps) ResolveAutoProfileParameters(VideoAutoProfile profile)
        {
            return profile switch
            {
                VideoAutoProfile.LowLatency => (0.085d, 0.45f, 2f, 16f),
                VideoAutoProfile.Quality => (0.25d, 0.72f, 8f, 60f),
                _ => (0.14d, 0.55f, 4f, 30f),
            };
        }

        private static float ResolveProgressiveMaxClampMbps(VideoAutoProfile profile, uint targetFps, float baseMaxClampMbps)
        {
            if (profile == VideoAutoProfile.Quality)
            {
                return baseMaxClampMbps;
            }

            if (targetFps >= 110u)
            {
                return baseMaxClampMbps * 1.4f;
            }

            if (targetFps >= 85u)
            {
                return baseMaxClampMbps * 1.2f;
            }

            return baseMaxClampMbps;
        }

        private static ulong ToBitsPerSecond(int kbps)
        {
            return (ulong)Math.Max(0, kbps) * 1_000ul;
        }
    }
}
