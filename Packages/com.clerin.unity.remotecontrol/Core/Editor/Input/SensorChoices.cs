using System;
using System.Collections.Generic;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// What the game did with the sensor devices: enabled, disabled or sped them up. The devices disappear while the
    /// phone is away, so this lets the next ones continue like the old ones. Lasts for one Play.
    /// </summary>
    sealed class SensorChoices
    {
        public readonly Dictionary<Type, (bool enabled, float frequency)> Devices = new Dictionary<Type, (bool, float)>();
        public (float accuracy, float distance)? Location;

        public void Clear()
        {
            Devices.Clear();
            Location = null;
        }
    }
}
