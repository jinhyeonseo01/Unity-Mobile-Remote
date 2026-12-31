using System.Collections.Generic;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Hands received touches to the game frame by frame. A tap that began and ended between two frames
    /// is spread over two, so code that polls the touch phase never misses it. After the game stood still
    /// (paused, or the editor was busy) only what the fingers do now counts. Thread safe.
    /// </summary>
    sealed class TouchQueue
    {
        /// <summary>Touches are not replayed after the game stood still for longer than this.</summary>
        public const long StandstillUs = 1_000_000;

        readonly Queue<RemoteTouch> m_Pending = new Queue<RemoteTouch>();
        readonly HashSet<byte> m_Began = new HashSet<byte>();
        readonly HashSet<byte> m_Ended = new HashSet<byte>();
        /// <summary>The latest touch of every finger the game knows to be down.</summary>
        readonly Dictionary<byte, RemoteTouch> m_Down = new Dictionary<byte, RemoteTouch>();
        long m_LastFrameUs;

        public void Enqueue(in RemoteTouch touch)
        {
            lock (m_Pending)
                m_Pending.Enqueue(touch);
        }

        /// <summary>Lets go of every finger. The connection it was reported on is gone, so its end will never arrive.</summary>
        public void CancelAll()
        {
            lock (m_Pending)
            {
                m_Pending.Clear();
                foreach (var down in m_Down.Values)
                {
                    var touch = down;
                    touch.Phase = RemoteTouchPhase.Canceled;
                    m_Pending.Enqueue(touch);
                }
            }
        }

        /// <summary>True when the game has seen the end of every touch.</summary>
        public bool IsIdle
        {
            get
            {
                lock (m_Pending)
                    return m_Pending.Count == 0 && m_Down.Count == 0;
            }
        }

        /// <summary>Moves everything that belongs to the next game frame into <paramref name="frame"/>, in order.</summary>
        public void TakeFrame(List<RemoteTouch> frame, long nowUs)
        {
            var standstill = m_LastFrameUs != 0 && nowUs - m_LastFrameUs > StandstillUs;
            m_LastFrameUs = nowUs;
            frame.Clear();
            m_Began.Clear();
            m_Ended.Clear();
            lock (m_Pending)
            {
                if (standstill)
                    KeepOnlyCurrentState();
                while (m_Pending.Count > 0)
                {
                    var touch = m_Pending.Peek();
                    var ends = touch.Phase is RemoteTouchPhase.Ended or RemoteTouchPhase.Canceled;
                    // Stop before an end whose begin is in this frame, and before a new begin after an end.
                    if (ends && m_Began.Contains(touch.PointerId) ||
                        touch.Phase == RemoteTouchPhase.Began && m_Ended.Contains(touch.PointerId))
                        return;
                    if (ends)
                    {
                        m_Ended.Add(touch.PointerId);
                        m_Down.Remove(touch.PointerId);
                    }
                    else if (touch.Phase == RemoteTouchPhase.Began)
                    {
                        m_Began.Add(touch.PointerId);
                        m_Down[touch.PointerId] = touch;
                    }
                    else if (m_Down.ContainsKey(touch.PointerId))
                        m_Down[touch.PointerId] = touch;
                    frame.Add(m_Pending.Dequeue());
                }
            }
        }

        void KeepOnlyCurrentState()
        {
            var released = new Dictionary<byte, RemoteTouch>();
            var held = new Dictionary<byte, RemoteTouch>();
            foreach (var touch in m_Pending)
            {
                if (touch.Phase is RemoteTouchPhase.Ended or RemoteTouchPhase.Canceled)
                {
                    held.Remove(touch.PointerId);
                    // Only the finger the game knows about needs to be let go; taps in between never happened.
                    if (m_Down.ContainsKey(touch.PointerId))
                        released.TryAdd(touch.PointerId, touch);
                }
                else
                    held[touch.PointerId] = touch;
            }
            m_Pending.Clear();
            foreach (var touch in released.Values)
                m_Pending.Enqueue(touch);
            foreach (var pair in held)
            {
                var touch = pair.Value;
                touch.Phase = m_Down.ContainsKey(pair.Key) && !released.ContainsKey(pair.Key) ? RemoteTouchPhase.Moved : RemoteTouchPhase.Began;
                m_Pending.Enqueue(touch);
            }
        }

        /// <summary>Decodes one Touch message: [i64 time][u8 count] then per touch id, phase, x, y, pressure, radius.</summary>
        public static void Read(WireReader r, List<RemoteTouch> touches)
        {
            touches.Clear();
            var time = r.I64();
            var count = r.U8();
            for (var i = 0; i < count; i++)
            {
                var touch = new RemoteTouch
                {
                    PhoneTimeUs = time,
                    PointerId = r.U8(),
                    Phase = (RemoteTouchPhase)r.U8(),
                    Position = new UnityEngine.Vector2(r.F32(), r.F32()),
                    Pressure = r.F32(),
                    Radius = r.F32(),
                };
                if (touch.Phase is < RemoteTouchPhase.Began or > RemoteTouchPhase.Canceled)
                    throw new ProtocolException("Unknown touch phase");
                touches.Add(touch);
            }
        }
    }
}
