using System;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Keeps the connection alive while the main thread is busy, for example during a long garbage collection or
    /// asset import, and tells the phone for how long the game has not moved. Without a connection it keeps the way
    /// to the editor open.
    /// </summary>
    sealed class Heartbeat : IDisposable
    {
        const int k_IntervalMs = 250;
        const long k_SilenceUs = 3_000_000;
        const long k_TunnelCheckUs = 3_000_000;

        readonly ManualResetEventSlim m_Stop = new ManualResetEventSlim();
        readonly Func<PhoneSession> m_Session;
        readonly Action m_OpenTunnel;
        long m_LastUpdateUs = EditorClock.NowUs();

        /// <summary>Both are called on the heartbeat's own thread.</summary>
        public Heartbeat(Func<PhoneSession> session, Action openTunnel)
        {
            m_Session = session;
            m_OpenTunnel = openTunnel;
            new Thread(Run) { IsBackground = true, Name = "Unity Remote heartbeat" }.Start();
        }

        /// <summary>Call on every editor update.</summary>
        public void EditorUpdated() => Interlocked.Exchange(ref m_LastUpdateUs, EditorClock.NowUs());

        void Run()
        {
            var message = new WireWriter();
            var last = EditorClock.NowUs();
            var nextTunnel = last + k_TunnelCheckUs;
            while (!m_Stop.Wait(k_IntervalMs))
            {
                var now = EditorClock.NowUs();
                var session = m_Session();
                // A breakpoint stops this thread as well; the phone was not silent, we were not listening.
                if (now - last > 4 * k_IntervalMs * 1000)
                    session?.HeardAt(now);
                last = now;
                if (session == null)
                {
                    // Unity's Android tools or another editor may have removed the tunnel.
                    if (now >= nextTunnel)
                    {
                        m_OpenTunnel();
                        nextTunnel = EditorClock.NowUs() + k_TunnelCheckUs;
                    }
                    continue;
                }
                nextTunnel = now + k_TunnelCheckUs;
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
