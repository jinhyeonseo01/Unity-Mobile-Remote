using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    sealed class ScreenGeometryTests
    {
        // A camera hole at the top of a 1440 x 3120 phone, as each way of holding it reports it.
        static DeviceInfo Portrait => new DeviceInfo { Width = 1440, Height = 3120, Rotation = 0, InsetTop = 139, Cutouts = new[] { new RectInt(680, 0, 80, 139) }, CutoutShapes = Point(700, 30) };
        static DeviceInfo LandscapeLeft => new DeviceInfo { Width = 3120, Height = 1440, Rotation = 1, InsetLeft = 139, Cutouts = new[] { new RectInt(0, 680, 139, 80) }, CutoutShapes = Point(30, 740) };
        static DeviceInfo UpsideDown => new DeviceInfo { Width = 1440, Height = 3120, Rotation = 2, InsetBottom = 139, Cutouts = new[] { new RectInt(680, 2981, 80, 139) }, CutoutShapes = Point(740, 3090) };
        static DeviceInfo LandscapeRight => new DeviceInfo { Width = 3120, Height = 1440, Rotation = 3, InsetRight = 139, Cutouts = new[] { new RectInt(2981, 680, 139, 80) }, CutoutShapes = Point(3090, 700) };

        static Vector2[][] Point(float x, float y) => new[] { new[] { new Vector2(x, y) } };

        [Test]
        public void EveryWayOfHoldingThePhoneGivesTheSameFourOrientations()
        {
            foreach (var info in new[] { Portrait, LandscapeLeft, UpsideDown, LandscapeRight })
            {
                Assert.AreEqual(new Vector2Int(1440, 3120), ScreenGeometry.PortraitSize(info));
                Assert.AreEqual(new Vector2(700, 3090), ScreenGeometry.PortraitShapes(info)[0][0]);
                var all = ScreenGeometry.All(info);
                Check(all[0], ScreenOrientation.Portrait, new Rect(0, 0, 1440, 2981), new Rect(680, 2981, 80, 139));
                Check(all[1], ScreenOrientation.LandscapeLeft, new Rect(139, 0, 2981, 1440), new Rect(0, 680, 139, 80));
                Check(all[2], ScreenOrientation.PortraitUpsideDown, new Rect(0, 139, 1440, 2981), new Rect(680, 0, 80, 139));
                Check(all[3], ScreenOrientation.LandscapeRight, new Rect(0, 0, 2981, 1440), new Rect(2981, 680, 139, 80));
            }
        }

        static void Check(OrientationGeometry actual, ScreenOrientation orientation, Rect safeArea, Rect cutout)
        {
            Assert.AreEqual(orientation, actual.Orientation);
            Assert.AreEqual(safeArea, actual.SafeArea);
            Assert.AreEqual(new[] { cutout }, actual.Cutouts);
        }

        [Test]
        public void SimulatorTurnsTheOtherWay()
        {
            Assert.AreEqual(new[] { 0, 270, 180, 90 }, System.Array.ConvertAll(new[] { 0, 1, 2, 3 }, ScreenGeometry.SimulatorDegrees));
        }
    }
}
