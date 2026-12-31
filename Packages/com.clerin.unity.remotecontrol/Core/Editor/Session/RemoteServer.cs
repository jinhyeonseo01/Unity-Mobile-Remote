using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Accepts the phone's control and video sockets on the loopback address and checks that both sides
    /// speak the same protocol. Everything here runs on background threads.
    /// </summary>
    sealed class RemoteServer : IDisposable
    {
        public sealed class Client
        {
            public Connection Connection;
            public HelloMessage Hello;
        }

        const int k_HandshakeTimeoutMs = 3000;

        readonly TcpListener m_Listener;
        readonly string m_EditorVersion;
        readonly string m_Project;
        readonly ConcurrentDictionary<Connection, byte> m_Open = new ConcurrentDictionary<Connection, byte>();
        volatile bool m_Stopped;

        /// <param name="preferredPort">Reused after a script reload so the phone's tunnel stays valid.</param>
        public RemoteServer(int preferredPort, string editorVersion, string project)
        {
            m_EditorVersion = editorVersion;
            m_Project = project;
            try
            {
                m_Listener = Listen(preferredPort);
            }
            catch (SocketException) when (preferredPort != 0)
            {
                m_Listener = Listen(0);
            }
            Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
            new Thread(Accept) { IsBackground = true, Name = "Unity Remote listener" }.Start();
        }

        public int Port { get; }

        /// <summary>
        /// Raised on the client's own thread after a successful handshake. The handler reads messages until the
        /// connection ends; the connection is closed when it returns.
        /// </summary>
        public Action<Client> Connected;

        /// <summary>A phone app that cannot talk to this package version, with the reason.</summary>
        public volatile string Incompatible;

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
                new Thread(() => Serve(new Connection(socket))) { IsBackground = true, Name = "Unity Remote client" }.Start();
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
                connection.Send(new WireWriter().Begin(MessageType.HelloAck)
                    .U32(Wire.Magic).U16(Wire.Protocol).U16(Wire.MinProtocol).U8((byte)result)
                    .Str(m_EditorVersion).Str(m_Project).End());
                if (result != HelloResult.Ok)
                {
                    Incompatible = result == HelloResult.AppOutdated
                        ? "The app on the phone is older than this package. Update the app."
                        : "The app on the phone is newer than this package. Update the package.";
                    return;
                }
                Incompatible = null;
                connection.SetReceiveTimeout(0);
                Connected?.Invoke(new Client { Connection = connection, Hello = hello });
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
