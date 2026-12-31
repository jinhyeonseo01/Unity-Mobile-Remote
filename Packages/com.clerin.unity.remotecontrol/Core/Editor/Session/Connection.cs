using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>One framed socket. Reads on its own thread; writes may come from any thread.</summary>
    sealed class Connection : IDisposable
    {
        public delegate void MessageHandler(MessageType type, ReadOnlySpan<byte> payload);

        readonly Socket m_Socket;
        readonly object m_SendLock = new object();
        readonly byte[] m_Header = new byte[Wire.HeaderSize];
        byte[] m_Payload = new byte[1024];
        int m_Closed;

        public Connection(Socket socket)
        {
            m_Socket = socket;
            m_Socket.NoDelay = true;
        }

        public bool IsOpen => m_Closed == 0;

        /// <summary>Reads one message. Throws when the peer closed or broke the protocol.</summary>
        public ReadOnlySpan<byte> Read(out MessageType type)
        {
            Fill(m_Header, Wire.HeaderSize);
            var header = new WireReader(m_Header);
            type = (MessageType)header.U16();
            var length = header.U32();
            if (length > Wire.MaxControlPayload)
                throw new ProtocolException("Message is too large");
            if (m_Payload.Length < length)
                m_Payload = new byte[length];
            Fill(m_Payload, (int)length);
            return new ReadOnlySpan<byte>(m_Payload, 0, (int)length);
        }

        void Fill(byte[] buffer, int count)
        {
            for (var read = 0; read < count;)
            {
                var n = m_Socket.Receive(buffer, read, count - read, SocketFlags.None);
                if (n <= 0)
                    throw new EndOfStreamException("The phone closed the connection");
                read += n;
            }
        }

        public void SetReceiveTimeout(int milliseconds) => m_Socket.ReceiveTimeout = milliseconds;

        /// <summary>Returns false once the connection is gone.</summary>
        public bool Send(ArraySegment<byte> message) => Send(message, default);

        public bool Send(ArraySegment<byte> head, ArraySegment<byte> body)
        {
            try
            {
                lock (m_SendLock)
                {
                    SendAll(head);
                    if (body.Count > 0)
                        SendAll(body);
                }
                return true;
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                Dispose();
                return false;
            }
        }

        void SendAll(ArraySegment<byte> data)
        {
            for (var sent = 0; sent < data.Count;)
                sent += m_Socket.Send(data.Array, data.Offset + sent, data.Count - sent, SocketFlags.None);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref m_Closed, 1) != 0)
                return;
            try
            {
                m_Socket.Shutdown(SocketShutdown.Both);
            }
            catch (SocketException) { }
            m_Socket.Dispose();
        }
    }
}
