using System;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class SignalingServer
    {
        private static bool IsPendingHelloClient(ClientConnection client)
        {
            return client != null &&
                   (ConnectionState)Volatile.Read(ref client.connectionState) == ConnectionState.PendingHello;
        }

        private static bool IsAuthenticatedClient(ClientConnection client)
        {
            return client != null &&
                   (ConnectionState)Volatile.Read(ref client.connectionState) == ConnectionState.Authenticated &&
                   client.isAuthenticated;
        }

        private static bool TryPromoteClientToAuthenticated(ClientConnection client, DateTime authenticatedAtUtc)
        {
            if (client == null)
            {
                return false;
            }

            if (Interlocked.CompareExchange(
                    ref client.connectionState,
                    (int)ConnectionState.Authenticated,
                    (int)ConnectionState.PendingHello) != (int)ConnectionState.PendingHello)
            {
                return false;
            }

            client.isAuthenticated = true;
            client.authenticatedAtUtc = authenticatedAtUtc;
            return true;
        }

        private static bool TryBeginClientClose(ClientConnection client, out bool wasAuthenticated)
        {
            wasAuthenticated = false;
            if (client == null)
            {
                return false;
            }

            var previousState = (ConnectionState)Interlocked.Exchange(ref client.connectionState, (int)ConnectionState.Closing);
            if (previousState == ConnectionState.Closing || previousState == ConnectionState.Closed)
            {
                return false;
            }

            wasAuthenticated = previousState == ConnectionState.Authenticated && client.isAuthenticated;
            return true;
        }

        private static void MarkClientClosed(ClientConnection client)
        {
            if (client == null)
            {
                return;
            }

            client.isAuthenticated = false;
            Interlocked.Exchange(ref client.connectionState, (int)ConnectionState.Closed);
        }

        private Task CloseClientAsync(ClientConnection client, WebSocketCloseStatus closeStatus, string reason)
        {
            if (client == null)
            {
                return Task.CompletedTask;
            }

            if (!_clients.TryRemove(client.clientId, out _))
            {
                return Task.CompletedTask;
            }

            if (!TryBeginClientClose(client, out var wasAuthenticated))
            {
                return Task.CompletedTask;
            }

            client.lastCloseReason = string.IsNullOrWhiteSpace(reason) ? "unknown" : reason.Trim();

            try
            {
                client.reader?.Dispose();
            }
            catch
            {
                // Ignore reader dispose errors.
            }

            try
            {
                client.writer?.Dispose();
            }
            catch
            {
                // Ignore writer dispose errors.
            }

            try
            {
                client.tcpClient?.Close();
                client.tcpClient?.Dispose();
            }
            catch
            {
                // Ignore socket dispose errors.
            }

            MarkClientClosed(client);
            if (wasAuthenticated)
            {
                NotifyClientDisconnected(client);
            }

            return Task.CompletedTask;
        }

        private void NotifyClientConnected(ClientConnection client)
        {
            if (client == null)
            {
                return;
            }

            try
            {
                ClientConnected?.Invoke(client);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RemoteControl] ClientConnected listener failed: {ex.Message}");
            }
        }

        private void NotifyClientDisconnected(ClientConnection client)
        {
            if (client == null)
            {
                return;
            }

            try
            {
                ClientDisconnected?.Invoke(client);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RemoteControl] ClientDisconnected listener failed: {ex.Message}");
            }
        }

        private void NotifyMessageReceived(ClientConnection client, ControlMessage message)
        {
            if (client == null || message == null)
            {
                return;
            }

            try
            {
                MessageReceived?.Invoke(client, message);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RemoteControl] MessageReceived listener failed: {ex.Message}");
            }
        }

        private static bool IsSocketAlive(ClientConnection client)
        {
            if (client == null || client.tcpClient == null)
            {
                return false;
            }

            try
            {
                if (!client.tcpClient.Connected)
                {
                    return false;
                }

                var socket = client.tcpClient.Client;
                if (socket == null)
                {
                    return false;
                }

                var disconnected = socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0;
                return !disconnected;
            }
            catch
            {
                return false;
            }
        }
    }
}
