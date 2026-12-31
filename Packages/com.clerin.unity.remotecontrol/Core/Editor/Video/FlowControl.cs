using System.Collections.Generic;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Never lets frames queue up between the editor and the phone: a new frame is captured only while
    /// fewer than <see cref="k_MaxInFlight"/> are unconfirmed. Also lowers the bitrate when delivery slows down.
    /// Thread safe.
    /// </summary>
    sealed class FlowControl
    {
        const int k_MaxInFlight = 2;
        const int k_MinBitrate = 3_000_000;
        const int k_SlowFramesToDrop = 3;
        const int k_FastFramesToRaise = 48;
        const long k_LostAfterUs = 1_000_000;

        readonly Dictionary<ulong, long> m_InFlight = new Dictionary<ulong, long>();
        readonly long m_SlowUs;
        readonly int m_MaxBitrate;
        int m_SlowFrames;
        int m_FastFrames;

        public FlowControl(int maxBitrate, int fps)
        {
            m_MaxBitrate = maxBitrate;
            Bitrate = maxBitrate;
            // Delivery that takes longer than half a frame leaves no room for the rest of the pipeline.
            m_SlowUs = 500_000 / fps;
        }

        public int Bitrate { get; private set; }

        /// <summary>Frames on their way that the phone has not confirmed.</summary>
        public int InFlight
        {
            get
            {
                lock (m_InFlight)
                    return m_InFlight.Count;
            }
        }

        public bool CanCapture(long nowUs)
        {
            lock (m_InFlight)
            {
                if (m_InFlight.Count < k_MaxInFlight)
                    return true;
                // The encoder may drop a frame it could not take; such a frame is never confirmed.
                ulong lost = 0;
                foreach (var pair in m_InFlight)
                    if (nowUs - pair.Value > k_LostAfterUs)
                        lost = pair.Key;
                return lost != 0 && m_InFlight.Remove(lost);
            }
        }

        public void Captured(ulong frameId, long nowUs)
        {
            lock (m_InFlight)
                m_InFlight[frameId] = nowUs;
        }

        /// <summary>Returns true when the bitrate changed. <paramref name="deliveryUs"/> is encoder output to phone.</summary>
        public bool Confirmed(ulong frameId, long deliveryUs)
        {
            lock (m_InFlight)
            {
                m_InFlight.Remove(frameId);
                if (deliveryUs > m_SlowUs)
                {
                    m_FastFrames = 0;
                    if (++m_SlowFrames < k_SlowFramesToDrop)
                        return false;
                    m_SlowFrames = 0;
                    return SetBitrate(Bitrate / 10 * 7);
                }
                m_SlowFrames = 0;
                if (++m_FastFrames < k_FastFramesToRaise)
                    return false;
                m_FastFrames = 0;
                return SetBitrate(Bitrate / 20 * 23);
            }
        }

        bool SetBitrate(int value)
        {
            value = System.Math.Clamp(value, k_MinBitrate, m_MaxBitrate);
            if (value == Bitrate)
                return false;
            Bitrate = value;
            return true;
        }
    }
}
