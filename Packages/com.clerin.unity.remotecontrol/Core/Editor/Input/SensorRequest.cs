namespace Clerin.UnityRemote
{
    /// <summary>Which of the phone's sensors the game has enabled, and how it wants them.</summary>
    sealed class SensorRequest
    {
        public const int SensorCount = (int)RemoteSensor.Location + 1;

        /// <summary>Nothing. Do not change it.</summary>
        public static readonly SensorRequest None = new SensorRequest();

        /// <summary>Bit per <see cref="RemoteSensor"/>.</summary>
        public uint Sensors;
        /// <summary>Samples per second for each <see cref="RemoteSensor"/>.</summary>
        public readonly float[] Frequencies = new float[SensorCount];
        /// <summary>In meters, for the location only.</summary>
        public float LocationAccuracy, LocationDistance;

        public void Clear()
        {
            Sensors = 0;
            System.Array.Clear(Frequencies, 0, SensorCount);
        }

        public void Add(RemoteSensor sensor, float frequency)
        {
            Sensors |= 1u << (int)sensor;
            // Two devices of the game can read the same sensor.
            Frequencies[(int)sensor] = System.Math.Max(Frequencies[(int)sensor], frequency);
        }
    }
}
