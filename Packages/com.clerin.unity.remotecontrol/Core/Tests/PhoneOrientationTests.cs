using NUnit.Framework;
using UnityEngine;
using DeviceOrientation = UnityEngine.InputSystem.DeviceOrientation;

namespace Clerin.UnityRemote.Tests
{
    sealed class PhoneOrientationTests
    {
        [TestCase(0, -1, 0, DeviceOrientation.Portrait)]
        [TestCase(0, 1, 0, DeviceOrientation.PortraitUpsideDown)]
        [TestCase(-1, 0, 0, DeviceOrientation.LandscapeLeft)]
        [TestCase(1, 0, 0, DeviceOrientation.LandscapeRight)]
        [TestCase(0, 0, -1, DeviceOrientation.FaceUp)]
        [TestCase(0, 0, 1, DeviceOrientation.FaceDown)]
        public void EveryDirection(float x, float y, float z, DeviceOrientation expected)
        {
            foreach (DeviceOrientation current in System.Enum.GetValues(typeof(DeviceOrientation)))
                Assert.AreEqual(expected, PhoneOrientation.From(new Vector3(x, y, z), current), $"from {current}");
        }

        [Test]
        public void DoesNotFlickerOnTheDiagonal()
        {
            Assert.AreEqual(DeviceOrientation.Portrait, PhoneOrientation.From(Turned(49), DeviceOrientation.Portrait));
            Assert.AreEqual(DeviceOrientation.LandscapeLeft, PhoneOrientation.From(Turned(41), DeviceOrientation.LandscapeLeft));
            Assert.AreEqual(DeviceOrientation.LandscapeLeft, PhoneOrientation.From(Turned(55), DeviceOrientation.Portrait));
            Assert.AreEqual(DeviceOrientation.Portrait, PhoneOrientation.From(Turned(35), DeviceOrientation.LandscapeLeft));
        }

        [Test]
        public void KeepsTheOrientationWhileShakenOrFalling()
        {
            Assert.AreEqual(DeviceOrientation.Portrait, PhoneOrientation.From(new Vector3(-3, 0, 0), DeviceOrientation.Portrait));
            Assert.AreEqual(DeviceOrientation.Portrait, PhoneOrientation.From(new Vector3(-0.1f, 0, 0), DeviceOrientation.Portrait));
        }

        // Upright at 0 degrees, landscape left at 90.
        static Vector3 Turned(float degrees) => new Vector3(-Mathf.Sin(degrees * Mathf.Deg2Rad), -Mathf.Cos(degrees * Mathf.Deg2Rad), 0);
    }
}
