using System;

namespace Clerin.UnityRemote
{
    /// <summary>Where the time of one frame went, in milliseconds.</summary>
    struct LatencyReport
    {
        public int Frames;
        public float Fps;
        public float Encode, Transport, Decode, Display, Total, TotalP95;
    }

    /// <summary>Rolling per-stage latency of the last few seconds. Thread safe.</summary>
    sealed class LatencyStats
    {
        const int k_Window = 240;

        struct Sample
        {
            public long ShownUs;
            public float Encode, Transport, Decode, Display, Total;
        }

        readonly Sample[] m_Samples = new Sample[k_Window];
        readonly float[] m_Sorted = new float[k_Window];
        readonly object m_Lock = new object();
        int m_Count;

        /// <summary>All times on the editor clock.</summary>
        public void Add(long capturedUs, long encodedUs, long receivedUs, long decodedUs, long shownUs)
        {
            lock (m_Lock)
                m_Samples[m_Count++ % k_Window] = new Sample
                {
                    ShownUs = shownUs,
                    Encode = (encodedUs - capturedUs) / 1000f,
                    Transport = (receivedUs - encodedUs) / 1000f,
                    Decode = (decodedUs - receivedUs) / 1000f,
                    Display = (shownUs - decodedUs) / 1000f,
                    Total = (shownUs - capturedUs) / 1000f,
                };
        }

        /// <summary>Start over, so that numbers of different sizes and rates do not mix.</summary>
        public void Clear()
        {
            lock (m_Lock)
                m_Count = 0;
        }

        public LatencyReport Report()
        {
            lock (m_Lock)
            {
                var count = Math.Min(m_Count, k_Window);
                if (count < 2)
                    return default;
                long first = long.MaxValue, last = long.MinValue;
                for (var i = 0; i < count; i++)
                {
                    first = Math.Min(first, m_Samples[i].ShownUs);
                    last = Math.Max(last, m_Samples[i].ShownUs);
                }
                return new LatencyReport
                {
                    Frames = count,
                    Fps = last > first ? (count - 1) * 1_000_000f / (last - first) : 0,
                    Encode = Percentile(count, 0.5f, s => s.Encode),
                    Transport = Percentile(count, 0.5f, s => s.Transport),
                    Decode = Percentile(count, 0.5f, s => s.Decode),
                    Display = Percentile(count, 0.5f, s => s.Display),
                    Total = Percentile(count, 0.5f, s => s.Total),
                    TotalP95 = Percentile(count, 0.95f, s => s.Total),
                };
            }
        }

        float Percentile(int count, float p, Func<Sample, float> value)
        {
            for (var i = 0; i < count; i++)
                m_Sorted[i] = value(m_Samples[i]);
            Array.Sort(m_Sorted, 0, count);
            return m_Sorted[Math.Min(count - 1, (int)(count * p))];
        }
    }
}
