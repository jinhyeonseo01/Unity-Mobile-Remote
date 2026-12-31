using System.Runtime.InteropServices;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Estimates how far the phone's clock is ahead of ours. The answer with the shortest round trip
    /// of the recent past is the most accurate one.
    /// </summary>
    sealed class ClockSync
    {
        const int k_Window = 32;

        readonly (long rtt, long offset)[] m_Samples = new (long, long)[k_Window];
        readonly object m_Lock = new object();
        int m_Count;
        long m_Offset;

#if UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long ticks);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long ticksPerSecond);

        static readonly long s_Frequency = QueryPerformanceFrequency(out var frequency) ? frequency : 1;
#endif

        /// <summary>
        /// Microseconds on the clock the native encoder stamps packets with. Stopwatch counts from
        /// another starting point in Unity, so the two must not be mixed.
        /// </summary>
        public static long NowUs()
        {
#if UNITY_EDITOR_WIN
            QueryPerformanceCounter(out var ticks);
            return ticks / s_Frequency * 1_000_000 + ticks % s_Frequency * 1_000_000 / s_Frequency;
#else
            return System.Diagnostics.Stopwatch.GetTimestamp() * 1_000_000 / System.Diagnostics.Stopwatch.Frequency;
#endif
        }

        public bool IsReady
        {
            get
            {
                lock (m_Lock)
                    return m_Count > 0;
            }
        }

        public void Add(long sentUs, long phoneUs, long receivedUs)
        {
            lock (m_Lock)
            {
                m_Samples[m_Count++ % k_Window] = (receivedUs - sentUs, phoneUs - (sentUs + receivedUs) / 2);
                var best = m_Samples[0];
                for (var i = 1; i < k_Window && i < m_Count; i++)
                    if (m_Samples[i].rtt < best.rtt)
                        best = m_Samples[i];
                m_Offset = best.offset;
            }
        }

        public long PhoneToLocal(long phoneUs)
        {
            lock (m_Lock)
                return phoneUs - m_Offset;
        }
    }
}
