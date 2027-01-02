using System;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Tells when a frame, including overlay UI, has been rendered. Needs no object in the game. Nothing is told for
    /// frames without a picture, as when another tab covers the game or it is paused. Main thread only.
    /// </summary>
    sealed class FrameEnd : IDisposable
    {
        readonly Action m_Rendered;
        bool m_Stopped;

        public FrameEnd(Action rendered)
        {
            m_Rendered = rendered;
            Follow();
        }

        public void Dispose() => m_Stopped = true;

        async void Follow()
        {
            while (true)
            {
                // A cancellation token would allocate memory on every frame.
                await Awaitable.EndOfFrameAsync();
                if (m_Stopped)
                    return;
                try
                {
                    m_Rendered();
                }
                catch (Exception exception)
                {
                    // One bad frame must not end the picture.
                    Debug.LogException(exception);
                }
            }
        }
    }
}
