using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Watches the frames of one Play: how fast the game renders, whether it is seen at all, and single steps
    /// while paused. Main thread only.
    /// </summary>
    sealed class GameFrames
    {
        const long k_CoveredUs = 100_000;
        const long k_HiddenUs = 700_000;
        /// <summary>After a stall or pause the first picture is only a frame away.</summary>
        const int k_UnseenFrames = 5;
        /// <summary>A longer frame was a pause or an import and says nothing about the game's speed.</summary>
        const float k_LongestFrameUs = 500_000;

        long m_RenderedUs = EditorClock.NowUs();
        int m_RenderedFrame = Time.frameCount;
        int m_UpdatedFrame;
        float m_FrameUs;

        /// <summary>How fast the game itself renders; 0 when unknown.</summary>
        public float Fps => m_FrameUs > 0 ? 1_000_000 / m_FrameUs : 0;

        /// <summary>Frames pass without a picture, because another tab covers the game.</summary>
        public bool IsCovered => UnseenFor(k_CoveredUs);

        /// <summary>Covered for long enough to tell the user, not only while tabs change.</summary>
        public bool IsHidden => UnseenFor(k_HiddenUs);

        bool UnseenFor(long us) => !EditorApplication.isPaused && EditorClock.NowUs() - m_RenderedUs > us &&
            Time.frameCount - m_RenderedFrame > k_UnseenFrames;

        /// <summary>Call when a frame was rendered.</summary>
        public void Rendered()
        {
            m_RenderedFrame = Time.frameCount;
            var now = EditorClock.NowUs();
            var frameUs = (float)(now - m_RenderedUs);
            if (frameUs < k_LongestFrameUs)
                m_FrameUs = m_FrameUs == 0 ? frameUs : Mathf.Lerp(m_FrameUs, frameUs, 0.02f);
            m_RenderedUs = now;
        }

        /// <summary>
        /// Call on every editor update. True when a step was taken while paused: no end-of-frame code runs for it.
        /// That is one update later, so the view has certainly been drawn.
        /// </summary>
        public bool TakeStep()
        {
            var frame = Time.frameCount;
            var settled = frame == m_UpdatedFrame;
            m_UpdatedFrame = frame;
            if (!EditorApplication.isPaused)
                return false;
            m_RenderedUs = EditorClock.NowUs();
            if (!settled || frame == m_RenderedFrame)
                return false;
            m_RenderedFrame = frame;
            return true;
        }
    }
}
