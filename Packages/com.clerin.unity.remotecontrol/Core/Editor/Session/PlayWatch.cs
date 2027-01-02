using System;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Tells when a game starts and ends by looking at what the editor does, not by waiting for its events. Unity
    /// leaves some out: opening a scene ends Play without ExitingPlayMode. Whatever the way, a game that began also
    /// ends here, and the editor is put back once after it. Main thread only.
    /// </summary>
    sealed class PlayWatch
    {
        readonly Action m_Begin, m_End, m_Restore;
        bool m_Restored;

        /// <param name="begin">A game plays.</param>
        /// <param name="end">It does not any more. Still during Play when Unity announces the end.</param>
        /// <param name="restore">Called in Edit Mode after a game, and at first, because scripts may have reloaded meanwhile.</param>
        public PlayWatch(Action begin, Action end, Action restore)
        {
            m_Begin = begin;
            m_End = end;
            m_Restore = restore;
        }

        public bool IsPlaying { get; private set; }

        /// <summary>Call on every editor update, and on play mode events to notice a change at once.</summary>
        /// <param name="isPlaying">EditorApplication.isPlaying</param>
        /// <param name="willPlay">EditorApplication.isPlayingOrWillChangePlaymode, which is false as soon as Play is about to end.</param>
        public void Update(bool isPlaying, bool willPlay)
        {
            if (isPlaying && willPlay)
            {
                if (IsPlaying)
                    return;
                IsPlaying = true;
                m_Restored = false;
                m_Begin();
                return;
            }
            End();
            if (isPlaying || m_Restored)
                return;
            // Noted first: an exception must not repeat on every editor update.
            m_Restored = true;
            m_Restore();
        }

        /// <summary>Ends the game if there is one, because the scripts go away.</summary>
        public void End()
        {
            if (!IsPlaying)
                return;
            IsPlaying = false;
            m_End();
        }
    }
}
