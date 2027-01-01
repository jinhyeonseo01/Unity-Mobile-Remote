using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Talks to another Unity editor that uses this package on the same computer. The phone has one tunnel, so only one
    /// editor can have it.
    /// </summary>
    static class OtherEditor
    {
        /// <summary>It answers at once, even while its main thread is busy. Only a script reload keeps it silent.</summary>
        const int k_AnswerMs = 500;

        /// <param name="port">Where the phone's tunnel leads to.</param>
        /// <returns>The name of the project that is open there, or null without an editor.</returns>
        public static string Find(int port) => Greet(port, SocketRole.Editor);

        /// <summary>Makes it end its connection to the phone, whose tunnel leads here already.</summary>
        public static void TakePhone(int port) => Greet(port, SocketRole.TakePhone);

        static string Greet(int port, SocketRole role)
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                // Windows tries a closed port for two seconds.
                var connecting = socket.BeginConnect(IPAddress.Loopback, port, null, null);
                if (!connecting.AsyncWaitHandle.WaitOne(k_AnswerMs) || !socket.Connected)
                    return null;
                using var connection = new Connection(socket);
                connection.SetReceiveTimeout(k_AnswerMs);
                connection.Send(new WireWriter().Hello(role));
                var answer = new WireReader(connection.Read(out var type));
                return type == MessageType.HelloAck ? HelloAckMessage.Read(answer).Project : null;
            }
            catch (Exception e) when (e is IOException or SocketException)
            {
                return null;
            }
        }
    }
}
