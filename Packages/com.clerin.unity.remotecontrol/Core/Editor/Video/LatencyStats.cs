using System;
using System.Collections.Generic;

namespace Clerin.UnityRemote
{
    /// <summary>Where the time of a typical frame went, in milliseconds.</summary>
    struct LatencyReport
    {
        public int Frames;
        public float Fps;
        public float Encode, Transport, Decode, Display, Total;
        /// <summary>One frame in twenty takes longer than this.</summary>
        public float TotalP95;
    }

    /// <summary>
    /// Follows every frame from its capture to the phone's display and reports the last few seconds.
    /// All times are on the editor's clock. Thread safe.
    /// </summary>
    sealed class LatencyStats
    {
        const int k_Window = 240;
        /// <summary>Frames the phone skipped are never reported as shown; forget them after this many newer ones.</summary>
        const ulong k_ForgetAfter = 120;

        struct Way
        {
            public long CapturedUs, EncodedUs, ReceivedUs;
        }

        struct Sample
        {
            public long ShownUs;
            public float Encode, Transport, Decode, Display, Total;
        }

        readonly Dictionary<ulong, Way> m_OnTheWay = new Dictionary<ulong, Way>();
        readonly Sample[] m_Samples = new Sample[k_Window];
        readonly float[] m_Sorted = new float[k_Window];
        readonly object m_Lock = new object();
        int m_Count;

        public void Captured(ulong frameId, long nowUs)
        {
            lock (m_Lock)
            {
                m_OnTheWay[frameId] = new Way { CapturedUs = nowUs };
                if (frameId > k_ForgetAfter)
                    m_OnTheWay.Remove(frameId - k_ForgetAfter);
            }
        }

        /// <summary>Returns when the frame was captured, or 0 when it is not known.</summary>
        public long Encoded(ulong frameId, long encodedUs)
        {
            lock (m_Lock)
            {
                if (!m_OnTheWay.TryGetValue(frameId, out var way))
                    return 0;
                way.EncodedUs = encodedUs;
                m_OnTheWay[frameId] = way;
                return way.CapturedUs;
            }
        }

        /// <summary>Returns how long the way from the encoder to the phone took, or null when the frame is not known.</summary>
        public long? Received(ulong frameId, long receivedUs)
        {
            lock (m_Lock)
            {
                if (!m_OnTheWay.TryGetValue(frameId, out var way))
                    return null;
                way.ReceivedUs = receivedUs;
                m_OnTheWay[frameId] = way;
                return receivedUs - way.EncodedUs;
            }
        }

        public void Shown(ulong frameId, long decodedUs, long shownUs)
        {
            lock (m_Lock)
            {
                if (!m_OnTheWay.Remove(frameId, out var way) || way.ReceivedUs == 0)
                    return;
                m_Samples[m_Count++ % k_Window] = new Sample
                {
                    ShownUs = shownUs,
                    Encode = (way.EncodedUs - way.CapturedUs) / 1000f,
                    Transport = (way.ReceivedUs - way.EncodedUs) / 1000f,
                    Decode = (decodedUs - way.ReceivedUs) / 1000f,
                    Display = (shownUs - decodedUs) / 1000f,
                    Total = (shownUs - way.CapturedUs) / 1000f,
                };
            }
        }

        /// <summary>Start over, so that numbers of different sizes and rates do not mix.</summary>
        public void Clear()
        {
            lock (m_Lock)
            {
                m_OnTheWay.Clear();
                m_Count = 0;
            }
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
