using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Accepts the phone's sockets on the loopback address and checks that both sides
    /// speak the same protocol. Everything here runs on background threads.
    /// </summary>
    sealed class RemoteServer : IDisposable
    {
        const int k_HandshakeTimeoutMs = 3000;

        readonly TcpListener m_Listener;
        readonly string m_EditorVersion;
        readonly string m_Project;
        readonly Action<Connection, HelloMessage> m_Serve;
        readonly ConcurrentDictionary<Connection, byte> m_Open = new ConcurrentDictionary<Connection, byte>();
        volatile bool m_Stopped;

        /// <param name="preferredPort">Reused after a script reload so the phone's tunnel stays valid.</param>
        /// <param name="serve">
        /// Called on the connection's own thread after a successful greeting. It reads messages until the connection
        /// ends, which <see cref="Connection.Read"/> reports with an exception; then the connection is closed.
        /// </param>
        public RemoteServer(int preferredPort, string editorVersion, string project, Action<Connection, HelloMessage> serve)
        {
            m_EditorVersion = editorVersion;
            m_Project = project;
            m_Serve = serve;
            try
            {
                m_Listener = Listen(preferredPort);
            }
            catch (SocketException) when (preferredPort != 0)
            {
                m_Listener = Listen(0);
            }
            Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
            new Thread(Accept) { IsBackground = true, Name = "Mobile Remote listener" }.Start();
        }

        public int Port { get; }

        /// <summary>Whether the app that greeted last can talk to this package, and otherwise which of them is too old.</summary>
        public volatile HelloResult LastGreeting = HelloResult.Ok;

        static TcpListener Listen(int port)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start(4);
            return listener;
        }

        void Accept()
        {
            while (!m_Stopped)
            {
                Socket socket;
                try
                {
                    socket = m_Listener.AcceptSocket();
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
                {
                    if (m_Stopped)
                        return;
                    Thread.Sleep(50);
                    continue;
                }
                new Thread(() => Serve(new Connection(socket))) { IsBackground = true, Name = "Mobile Remote client" }.Start();
            }
        }

        void Serve(Connection connection)
        {
            m_Open[connection] = 0;
            try
            {
                if (m_Stopped)
                    return;
                connection.SetReceiveTimeout(k_HandshakeTimeoutMs);
                var payload = connection.Read(out var type);
                if (type != MessageType.Hello)
                    throw new ProtocolException("Expected a greeting");
                var hello = HelloMessage.Read(new WireReader(payload));
                var result = hello.Check();
                connection.Send(new WireWriter().HelloAck(result, m_EditorVersion, m_Project));
                if (hello.Role < SocketRole.Editor)
                {
                    LastGreeting = result;
                    if (result != HelloResult.Ok)
                        return;
                }
                connection.SetReceiveTimeout(0);
                m_Serve(connection, hello);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
            {
                // The phone left, was unplugged, or something else connected to the port.
            }
            finally
            {
                connection.Dispose();
                m_Open.TryRemove(connection, out _);
            }
        }

        public void Dispose()
        {
            m_Stopped = true;
            m_Listener.Stop();
            foreach (var pair in m_Open)
                pair.Key.Dispose();
        }
    }
}
