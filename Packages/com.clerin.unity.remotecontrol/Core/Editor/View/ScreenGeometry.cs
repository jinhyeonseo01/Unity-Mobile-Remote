using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>Safe area and cutouts of the phone in one orientation, in pixels from the bottom left like Unity's Screen.</summary>
    struct OrientationGeometry
    {
        public ScreenOrientation Orientation;
        public Rect SafeArea;
        public Rect[] Cutouts;
    }

    /// <summary>
    /// The phone reports its screen the way it is held right now. This turns that into the four orientations
    /// a game can see. One quarter turn moves the portrait top edge to the left: landscape left.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class ScreenGeometry
    {
        static readonly ScreenOrientation[] s_Orientations =
        {
            ScreenOrientation.Portrait, ScreenOrientation.LandscapeLeft, ScreenOrientation.PortraitUpsideDown, ScreenOrientation.LandscapeRight,
        };

        public static Vector2Int PortraitSize(DeviceInfo info) =>
            info.Rotation % 2 == 0 ? new Vector2Int(info.Width, info.Height) : new Vector2Int(info.Height, info.Width);

        /// <summary>The Simulator counts degrees clockwise.</summary>
        public static int SimulatorDegrees(int quarterTurns) => (360 - 90 * (quarterTurns & 3)) % 360;

        public static OrientationGeometry[] All(DeviceInfo info)
        {
            var size = new Vector2Int(info.Width, info.Height);
            var safe = new RectInt(info.InsetLeft, info.InsetTop,
                info.Width - info.InsetLeft - info.InsetRight, info.Height - info.InsetTop - info.InsetBottom);
            var cutouts = info.Cutouts.ToArray();
            var result = new OrientationGeometry[4];
            for (var i = 0; i < 4; i++)
            {
                var turns = (info.Rotation + i) & 3;
                result[turns] = new OrientationGeometry
                {
                    Orientation = s_Orientations[turns],
                    SafeArea = FromBottom(safe, size.y),
                    Cutouts = cutouts.Select(c => FromBottom(c, size.y)).ToArray(),
                };
                safe = Turn(safe, size.x);
                cutouts = cutouts.Select(c => Turn(c, size.x)).ToArray();
                size = new Vector2Int(size.y, size.x);
            }
            return result;
        }

        /// <summary>The outlines of the cutouts in portrait, from the bottom left.</summary>
        public static Vector2[][] PortraitShapes(DeviceInfo info)
        {
            var size = new Vector2(info.Width, info.Height);
            var shapes = info.CutoutShapes;
            for (var turns = info.Rotation; turns % 4 != 0; turns++)
            {
                var width = size.x;
                shapes = shapes.Select(s => s.Select(p => new Vector2(p.y, width - p.x)).ToArray()).ToArray();
                size = new Vector2(size.y, size.x);
            }
            return shapes.Select(s => s.Select(p => new Vector2(p.x, size.y - p.y)).ToArray()).ToArray();
        }

        static RectInt Turn(RectInt r, int width) => new RectInt(r.y, width - r.xMax, r.height, r.width);

        static Rect FromBottom(RectInt r, int height) => new Rect(r.x, height - r.yMax, r.width, r.height);
    }
}
