using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    sealed class PhoneFrameTests
    {
        const int k_Border = 24;
        static readonly Vector2Int s_Screen = new Vector2Int(1440, 3120);

        Texture2D m_Frame;

        [TearDown]
        public void Delete() => Object.DestroyImmediate(m_Frame);

        void Create(int cornerRadius, params Rect[] cutouts) => Create(cornerRadius, cutouts, new Vector2[0][]);

        void Create(int cornerRadius, Rect[] cutouts, params Vector2[][] shapes) =>
            m_Frame = PhoneFrame.Create(s_Screen, k_Border, cornerRadius, cutouts, shapes, true);

        /// <summary>At a point of the screen in the phone's pixels, from its bottom left.</summary>
        bool Covered(int x, int y) => m_Frame.GetPixel((x + k_Border) / 2, (y + k_Border) / 2).a > 0.5f;

        [Test]
        public void OnlyTheEdgeAndTheCornersAreCovered()
        {
            Create(105);
            Assert.IsTrue(Covered(-12, 1500) && Covered(1452, 1500) && Covered(700, -12) && Covered(700, 3132));
            Assert.IsTrue(Covered(4, 4) && Covered(1435, 4) && Covered(4, 3115) && Covered(1435, 3115));
            Assert.IsFalse(Covered(-22, -22) || Covered(1461, 3141), "outside the phone");
            Assert.IsFalse(Covered(720, 1560) || Covered(2, 110) || Covered(110, 2) || Covered(40, 40), "on the screen");
        }

        [Test]
        public void UnknownCornersStaySquare()
        {
            Create(0);
            Assert.IsFalse(Covered(2, 2) || Covered(1437, 3117));
            Assert.IsTrue(Covered(-22, -22));
        }

        [Test]
        public void ANarrowAreaIsAHoleInItsMiddle()
        {
            Create(105, new Rect(680, 2981, 80, 139));
            AssertHoleInTheMiddle();
        }

        void AssertHoleInTheMiddle()
        {
            Assert.IsTrue(Covered(720, 3050) && Covered(720, 3014) && Covered(720, 3086) && Covered(684, 3050) && Covered(756, 3050));
            Assert.IsFalse(Covered(720, 3006) || Covered(720, 3095) || Covered(684, 3014) || Covered(756, 3086));
        }

        [Test]
        public void ThePhonesOwnShapeComesFirst()
        {
            var circle = new Vector2[64];
            for (var i = 0; i < circle.Length; i++)
                circle[i] = new Vector2(720, 3040) + 30 * new Vector2(Mathf.Cos(i * Mathf.PI / 32), Mathf.Sin(i * Mathf.PI / 32));
            Create(105, new[] { new Rect(680, 2981, 80, 139) }, circle);
            Assert.IsTrue(Covered(720, 3040) && Covered(720, 3014) && Covered(720, 3066) && Covered(694, 3040) && Covered(746, 3040));
            Assert.IsFalse(Covered(720, 3005) || Covered(720, 3075) || Covered(685, 3040) || Covered(696, 3016));
        }

        [Test]
        public void ARectangleIsNotTheShapeOfACamera()
        {
            Create(105, new[] { new Rect(680, 2981, 80, 139) },
                new[] { new Vector2(720, 3120), new Vector2(680, 3120), new Vector2(680, 2981), new Vector2(760, 2981), new Vector2(760, 3120) });
            AssertHoleInTheMiddle();
        }

        [Test]
        public void AWideAreaIsANotchAtItsEdge()
        {
            Create(105, new Rect(500, 3020, 440, 100));
            Assert.IsTrue(Covered(504, 3116) && Covered(935, 3116) && Covered(720, 3024));
            Assert.IsFalse(Covered(504, 3024) || Covered(490, 3116));
        }

        [Test]
        public void CamerasCanBeOnAnyEdge()
        {
            Create(0, new Rect(0, 1500, 139, 80), new Rect(1380, 1500, 60, 300), new Rect(500, 0, 400, 90));
            Assert.IsTrue(Covered(69, 1540) && Covered(1436, 1504) && Covered(1384, 1650) && Covered(504, 4) && Covered(700, 86));
            Assert.IsFalse(Covered(20, 1540) || Covered(120, 1540) || Covered(1384, 1504) || Covered(504, 86));
        }
    }
}
