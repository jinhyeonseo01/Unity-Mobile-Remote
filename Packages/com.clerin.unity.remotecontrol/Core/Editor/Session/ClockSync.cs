namespace Clerin.UnityRemote
{
    /// <summary>
    /// Estimates how far the phone's clock is ahead of <see cref="EditorClock"/>. The answer with the shortest
    /// round trip of the recent past is the most accurate one. Thread safe.
    /// </summary>
    sealed class ClockSync
    {
        const int k_Window = 32;

        readonly (long rtt, long offset)[] m_Samples = new (long, long)[k_Window];
        readonly object m_Lock = new object();
        int m_Count;
        long m_Offset;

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
