using UnityEngine;
using DeviceOrientation = UnityEngine.InputSystem.DeviceOrientation;

namespace Clerin.UnityRemote
{
    /// <summary>How the phone is held, worked out from its acceleration.</summary>
    static class PhoneOrientation
    {
        /// <summary>
        /// A new direction must be this much clearer than the current one, which puts the change about 8 degrees
        /// behind the diagonal. Otherwise the value would flicker while the phone is held diagonally.
        /// </summary>
        const float k_Lead = 1.3f;

        /// <param name="acceleration">In g, in Unity's directions: (0, -1, 0) for an upright phone.</param>
        /// <param name="current">The orientation so far, kept while the phone is shaken or held in between.</param>
        public static DeviceOrientation From(Vector3 acceleration, DeviceOrientation current)
        {
            // Far from 1 g the phone is being shaken or dropped, and the direction says nothing about gravity.
            if (acceleration.magnitude is < 0.7f or > 1.3f)
                return current;
            var (x, y, z) = (Mathf.Abs(acceleration.x), Mathf.Abs(acceleration.y), Mathf.Abs(acceleration.z));
            var next = z >= x && z >= y ? acceleration.z < 0 ? DeviceOrientation.FaceUp : DeviceOrientation.FaceDown
                : y >= x ? acceleration.y < 0 ? DeviceOrientation.Portrait : DeviceOrientation.PortraitUpsideDown
                : acceleration.x < 0 ? DeviceOrientation.LandscapeLeft : DeviceOrientation.LandscapeRight;
            var along = current switch
            {
                DeviceOrientation.Portrait => -acceleration.y,
                DeviceOrientation.PortraitUpsideDown => acceleration.y,
                DeviceOrientation.LandscapeLeft => -acceleration.x,
                DeviceOrientation.LandscapeRight => acceleration.x,
                DeviceOrientation.FaceUp => -acceleration.z,
                DeviceOrientation.FaceDown => acceleration.z,
                _ => 0,
            };
            return Mathf.Max(x, y, z) > along * k_Lead ? next : current;
        }
    }
}
