using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    internal static class RemoteInputCoordinateMapper
    {
        public static Vector2 ToUnityScreenPosition(float xNorm, float yNorm)
        {
            var x = Mathf.Clamp01(xNorm) * Screen.width;
            // Companion sends normalized coordinates in top-left origin; Unity input expects bottom-left origin.
            var y = (1f - Mathf.Clamp01(yNorm)) * Screen.height;
            return new Vector2(x, y);
        }
    }
}
