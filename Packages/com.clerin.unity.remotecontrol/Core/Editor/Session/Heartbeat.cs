using System;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Keeps the connection alive while the main thread is busy, for example during a long garbage collection or
    /// asset import, and tells the phone for how long the game has not moved.
    /// </summary>
    sealed class Heartbeat : IDisposable
    {
        const int k_IntervalMs = 250;
        const long k_SilenceUs = 3_000_000;

        readonly ManualResetEventSlim m_Stop = new ManualResetEventSlim();
        readonly Func<PhoneSession> m_Session;
        long m_LastUpdateUs = EditorClock.NowUs();

        /// <param name="session">Called on the heartbeat's own thread.</param>
        public Heartbeat(Func<PhoneSession> session)
        {
            m_Session = session;
            new Thread(Run) { IsBackground = true, Name = "Mobile Remote heartbeat" }.Start();
        }

        /// <summary>Call on every editor update.</summary>
        public void EditorUpdated() => Interlocked.Exchange(ref m_LastUpdateUs, EditorClock.NowUs());

        void Run()
        {
            var message = new WireWriter();
            var last = EditorClock.NowUs();
            while (!m_Stop.Wait(k_IntervalMs))
            {
                var now = EditorClock.NowUs();
                var session = m_Session();
                // A breakpoint stops this thread as well; the phone was not silent, we were not listening.
                if (now - last > 4 * k_IntervalMs * 1000)
                    session?.HeardAt(now);
                last = now;
                if (session == null)
                    continue;
                if (now - session.LastHeardUs > k_SilenceUs)
                {
                    session.Dispose();
                    continue;
                }
                var stalledMs = (uint)((now - Interlocked.Read(ref m_LastUpdateUs)) / 1000);
                session.Send(message.Ping(EditorClock.NowUs(), stalledMs));
            }
        }

        public void Dispose() => m_Stop.Set();
    }
}
