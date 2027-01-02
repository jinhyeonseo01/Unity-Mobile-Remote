using System;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The picture that the Device Simulator lays over the game: the phone's edge, its round corners and its camera.
    /// By itself, the Simulator draws a plain rectangle around devices without such a picture.
    /// </summary>
    static class PhoneFrame
    {
        // The Simulator stretches the picture, and usually shows the phone much smaller than it is.
        const int k_PixelSize = 2;

        static readonly Color32 s_Camera = new Color32(12, 12, 12, 255);

        /// <summary>A polygon, or a round rectangle when there is no outline.</summary>
        struct Camera
        {
            public Rect Bounds;
            public Vector2[] Outline;
        }

        /// <summary>For the phone in portrait. All lengths are in the phone's pixels, cutouts and their shapes from the bottom left.</summary>
        /// <param name="readable">Keeps a second copy in main memory, for scripts that read the pixels.</param>
        public static Texture2D Create(Vector2Int screen, int border, int cornerRadius, Rect[] cutouts, Vector2[][] shapes, bool readable = false)
        {
            int width = (screen.x + 2 * border) / k_PixelSize, height = (screen.y + 2 * border) / k_PixelSize;
            // The same grey as the Simulator's own edge.
            Color32 edge = EditorGUIUtility.isProSkin ? new Color32(100, 100, 100, 255) : new Color32(217, 217, 217, 255);
            var inside = new Rect(Vector2.zero, screen);
            var outside = new Rect(-border, -border, screen.x + 2 * border, screen.y + 2 * border);
            // The game's picture is square. A rounder edge would leave its corners in view.
            var outsideRadius = cornerRadius > 0 ? Mathf.Min(cornerRadius + border, border * 3.4f) : 0;
            var cameras = Array.ConvertAll(cutouts, c => FindCamera(c, shapes, screen));

            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
            {
                var row = (y + 0.5f) * k_PixelSize - border;
                var onlyEdge = row > cornerRadius + k_PixelSize && row < screen.y - cornerRadius - k_PixelSize &&
                    !Array.Exists(cameras, c => row > c.Bounds.yMin - k_PixelSize && row < c.Bounds.yMax + k_PixelSize);
                for (var x = 0; x < width; x++)
                {
                    // Most of the picture is the empty screen.
                    if (onlyEdge && x == border / k_PixelSize + 1)
                        x = width - border / k_PixelSize - 1;
                    var point = new Vector2((x + 0.5f) * k_PixelSize - border, row);
                    var color = edge;
                    var cover = Mathf.Min(Cover(outside, outsideRadius, point), 1 - Cover(inside, cornerRadius, point));
                    foreach (var camera in cameras)
                    {
                        var c = Mathf.Min(Cover(camera, point), 1 - cover);
                        if (c <= 0)
                            continue;
                        color = s_Camera;
                        cover = c;
                    }
                    color.a = (byte)(255 * cover);
                    pixels[y * width + x] = color;
                }
            }
            // Linear, or a project in linear color space shows it darker than the editor's own colors.
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true)
            {
                name = "Mobile Remote phone frame", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, !readable);
            return texture;
        }

        static Camera FindCamera(Rect area, Vector2[][] shapes, Vector2Int screen)
        {
            foreach (var shape in shapes)
            {
                if (shape.Length < 3)
                    continue;
                Vector2 min = shape[0], max = shape[0];
                float size = 0;
                for (int i = 0, j = shape.Length - 1; i < shape.Length; j = i++)
                {
                    min = Vector2.Min(min, shape[i]);
                    max = Vector2.Max(max, shape[i]);
                    size += (shape[j].x * shape[i].y - shape[i].x * shape[j].y) / 2;
                }
                var bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                // A rectangle is the area again, not what the camera looks like.
                if (area.Contains(bounds.center) && Mathf.Abs(size) < 0.96f * bounds.width * bounds.height)
                    return new Camera { Bounds = bounds, Outline = shape };
            }
            return new Camera { Bounds = Guess(area, screen) };
        }

        /// <summary>
        /// The area reaches to the edge of the display, and nothing says where in it the camera is. When it is deeper than wide,
        /// we take it for a round hole in the middle. Otherwise it is a notch.
        /// </summary>
        static Rect Guess(Rect area, Vector2Int screen)
        {
            float left = area.xMin, right = screen.x - area.xMax, bottom = area.yMin, top = screen.y - area.yMax;
            var nearest = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
            var vertical = nearest == top || nearest == bottom;
            var breadth = vertical ? area.width : area.height;
            if (breadth < (vertical ? area.height : area.width))
                return new Rect(area.center - new Vector2(breadth, breadth) / 2, new Vector2(breadth, breadth));
            // It goes on past the edge, so that only its inner corners are round.
            if (vertical)
                return new Rect(area.x, nearest == top ? area.yMin : area.yMin - area.height, area.width, area.height * 2);
            return new Rect(nearest == right ? area.xMin : area.xMin - area.width, area.y, area.width * 2, area.height);
        }

        static float Cover(in Camera camera, Vector2 point)
        {
            var bounds = camera.Bounds;
            if (camera.Outline == null)
                return Cover(bounds, Mathf.Min(bounds.width, bounds.height) / 2, point);
            if (Cover(bounds, 0, point) <= 0)
                return 0;
            var inside = false;
            var nearest = float.MaxValue;
            var outline = camera.Outline;
            for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
            {
                Vector2 a = outline[j], side = outline[i] - a, toPoint = point - a;
                var along = Mathf.Clamp01(Vector2.Dot(toPoint, side) / Mathf.Max(side.sqrMagnitude, 1e-6f));
                nearest = Mathf.Min(nearest, (toPoint - along * side).sqrMagnitude);
                if (a.y > point.y != outline[i].y > point.y && point.x < a.x + side.x * (point.y - a.y) / side.y)
                    inside = !inside;
            }
            return Cover(inside ? -Mathf.Sqrt(nearest) : Mathf.Sqrt(nearest));
        }

        /// <summary>How much of a pixel at this point lies within the rounded rectangle, from 0 to 1.</summary>
        static float Cover(Rect rect, float radius, Vector2 point)
        {
            var x = Mathf.Abs(point.x - rect.center.x) - rect.width / 2 + radius;
            var y = Mathf.Abs(point.y - rect.center.y) - rect.height / 2 + radius;
            var distance = x > 0 && y > 0 ? Mathf.Sqrt(x * x + y * y) : Mathf.Max(x, y);
            return Cover(distance - radius);
        }

        static float Cover(float distance) => Mathf.Clamp01(0.5f - distance / k_PixelSize);
    }
}
