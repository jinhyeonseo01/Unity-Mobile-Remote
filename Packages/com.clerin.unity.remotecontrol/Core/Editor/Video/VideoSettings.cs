using System;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>In the order of the window. The numbers are stored in the user's preferences.</summary>
    enum VideoPreset { Smooth = 0, Balanced = 1, Sharp = 2, Ultra = 4, Custom = 3 }

    /// <summary>What the user asked the video to look like.</summary>
    readonly struct VideoSettings : IEquatable<VideoSettings>
    {
        public const int Original = 0;
        public const int MinMegabits = 4;
        public const int MaxMegabits = 150;

        /// <summary>Largest length of the short side in pixels, or <see cref="Original"/>.</summary>
        public readonly int ShortSide;
        public readonly int Fps;
        /// <summary>Megabits per second, or 0 to choose from size and frame rate.</summary>
        public readonly int Megabits;

        public VideoSettings(int shortSide, int fps, int megabits)
        {
            ShortSide = shortSide;
            Fps = fps;
            Megabits = megabits <= 0 ? 0 : Mathf.Clamp(megabits, MinMegabits, MaxMegabits);
        }

        /// <summary>The same settings with some of them changed.</summary>
        public VideoSettings With(int? shortSide = null, int? fps = null, int? megabits = null) =>
            new VideoSettings(shortSide ?? ShortSide, fps ?? Fps, megabits ?? Megabits);

        public static VideoSettings For(VideoPreset preset, VideoSettings custom) => preset switch
        {
            VideoPreset.Smooth => new VideoSettings(1080, 120, 0),
            VideoPreset.Balanced => new VideoSettings(1080, 60, 0),
            VideoPreset.Sharp => new VideoSettings(Original, 60, 0),
            VideoPreset.Ultra => new VideoSettings(Original, 120, 0),
            _ => custom,
        };

        /// <summary>More frames than the phone's display shows only cost time.</summary>
        public VideoSettings LimitTo(float refreshRate) =>
            refreshRate >= 24 && Fps > Mathf.CeilToInt(refreshRate) ? With(fps: Mathf.RoundToInt(refreshRate)) : this;

        public Vector2Int EncodeSize(int width, int height)
        {
            var scale = ShortSide == Original ? 1f : Mathf.Min(1f, ShortSide / (float)Mathf.Min(width, height));
            // H.264 needs even sizes.
            return new Vector2Int(Even(width * scale), Even(height * scale));
        }

        static int Even(float value) => Mathf.Max(2, Mathf.RoundToInt(value / 2) * 2);

        /// <summary>
        /// 24 Mbps for 1080 x 2340 at 60 fps, in proportion to the pixels. Neighbouring frames are more alike at
        /// higher rates, so those need less than their share.
        /// </summary>
        public int MaxBitrate(Vector2Int size)
        {
            if (Megabits > 0)
                return Megabits * 1_000_000;
            var pixels = size.x * (float)size.y / (1080 * 2340);
            return (int)(1_000_000 * Mathf.Clamp(24 * pixels * Mathf.Pow(Fps / 60f, 0.6f), MinMegabits, 80));
        }

        public bool Equals(VideoSettings other) => ShortSide == other.ShortSide && Fps == other.Fps && Megabits == other.Megabits;
        public override bool Equals(object other) => other is VideoSettings settings && Equals(settings);
        public override int GetHashCode() => HashCode.Combine(ShortSide, Fps, Megabits);
    }
}
