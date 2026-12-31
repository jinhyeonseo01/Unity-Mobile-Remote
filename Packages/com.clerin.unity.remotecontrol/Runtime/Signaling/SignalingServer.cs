using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Lightweight signaling server for LAN usage.
    /// Uses TCP newline-delimited JSON control frames so it works reliably in Unity Editor Mono runtime
    /// (HttpListener WebSocket accept is not implemented there).
    /// </summary>
    public sealed partial class SignalingServer : IDisposable
    {
        private const int ClientSendTimeoutMs = 250;
        private const int SendGateAcquireTimeoutMs = 120;
        private const int PendingHelloTimeoutMs = 1000;

        private enum ConnectionState
        {
            PendingHello = 0,
            Authenticated = 1,
            Closing = 2,
            Closed = 3,
        }

        public sealed class ClientConnection
        {
            public string clientId;
            public string remoteAddress;
            public DateTime connectedAtUtc;
            public DateTime lastSeenUtc;
            public string lastCloseReason;
            public string deviceId;
            public string displayName;
            public string platform;
            public string appVersion;
            public bool supportsTouch;
            public bool supportsSensors;
            public int screenWidth;
            public int screenHeight;
            public DateTime lastHelloAtUtc;
            public string lastHelloDisplaySignature;
            public bool isAuthenticated;
            public DateTime authenticatedAtUtc;

            internal TcpClient tcpClient;
            internal StreamReader reader;
            internal StreamWriter writer;
            internal readonly object sendGate = new object();
            internal int connectionState = (int)ConnectionState.PendingHello;
        }

        private readonly ConcurrentDictionary<string, ClientConnection> _clients = new ConcurrentDictionary<string, ClientConnection>();
        private TcpListener _listener;
        private CancellationTokenSource _cts;

        public event Action<ClientConnection> ClientConnected;
        public event Action<ClientConnection> ClientDisconnected;
        public event Action<ClientConnection, ControlMessage> MessageReceived;

        public Func<string> HostStateResolver;
        public Func<bool> ManualIpFallbackResolver;
        public Func<bool> SensorStreamingEnabledResolver;
        public Func<string> PairingTokenResolver;

        public IEnumerable<ClientConnection> Clients => _clients.Values.Where(IsAuthenticatedClient);

        /// <summary>
        /// Returns true when the specified client id is currently connected to signaling.
        /// </summary>
        public bool IsClientConnected(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId) || !_clients.TryGetValue(clientId, out var client))
            {
                return false;
            }

            return IsAuthenticatedClient(client) && IsSocketAlive(client);
        }

        /// <summary>
        /// Starts listener on all interfaces for TCP signaling.
        /// </summary>
        public void Start(int port)
        {
            Stop();

            _listener = new TcpListener(IPAddress.Any, port);
            // Do not enable SO_REUSEADDR for TCP signaling listener.
            // On Windows this can allow multiple listeners on the same port and route clients to the wrong process.
            _listener.Start();

            _cts = new CancellationTokenSource();
            _ = AcceptLoopAsync(_cts.Token);

            Debug.Log($"[RemoteControl] Signaling TCP listening on 0.0.0.0:{port}");
        }

        /// <summary>
        /// Stops listener and closes all active client sockets.
        /// </summary>
        public void Stop()
        {
            try
            {
                _cts?.Cancel();
            }
            catch
            {
                // Ignore shutdown races.
            }

            if (_listener != null)
            {
                try
                {
                    _listener.Stop();
                }
                catch
                {
                    // Ignore listener shutdown errors.
                }
            }

            foreach (var pair in _clients.Values)
            {
                _ = CloseClientAsync(pair, WebSocketCloseStatus.NormalClosure, "Server shutdown");
            }

            _listener = null;
            _cts?.Dispose();
            _cts = null;
        }

        /// <summary>
        /// Sends one control message to one connected client.
        /// </summary>
        public Task SendAsync(string clientId, ControlMessage message)
        {
            if (string.IsNullOrWhiteSpace(clientId) || message == null)
            {
                return Task.CompletedTask;
            }

            if (!_clients.TryGetValue(clientId, out var client) || !IsAuthenticatedClient(client))
            {
                return Task.CompletedTask;
            }

            var payloadJson = message.ToJson();
            SendSerializedFrame(client, payloadJson);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Forcefully closes one authenticated client connection, useful for heartbeat/policy timeouts.
        /// Pending unauthenticated sockets are left to their own timeout/EOF lifecycle.
        /// </summary>
        public Task DisconnectAsync(string clientId, WebSocketCloseStatus closeStatus, string reason)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return Task.CompletedTask;
            }

            if (!_clients.TryGetValue(clientId, out var client) || !IsAuthenticatedClient(client))
            {
                return Task.CompletedTask;
            }

            return CloseClientAsync(client, closeStatus, reason);
        }

        /// <summary>
        /// Broadcasts one control message to all currently connected authenticated clients.
        /// </summary>
        public Task BroadcastAsync(ControlMessage message)
        {
            if (message == null)
            {
                return Task.CompletedTask;
            }

            return Task.Run(() =>
            {
                foreach (var client in _clients.Values)
                {
                    if (!IsAuthenticatedClient(client))
                    {
                        continue;
                    }

                    try
                    {
                        _ = SendAsync(client.clientId, message);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[RemoteControl] Broadcast send failed for {client.clientId}: {ex.Message}");
                    }
                }
            });
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient tcpClient;
                try
                {
                    if (_listener == null)
                    {
                        break;
                    }

                    tcpClient = await _listener.AcceptTcpClientAsync();
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (ct.IsCancellationRequested)
                    {
                        break;
                    }

                    Debug.LogWarning($"[RemoteControl] Signaling accept loop error: {ex.Message}");
                    continue;
                }

                _ = HandleClientAsync(tcpClient, ct);
            }
        }

        private async Task HandleClientAsync(TcpClient tcpClient, CancellationToken ct)
        {
            ClientConnection client = null;
            var closeReason = "remote_eof";
            try
            {
                tcpClient.NoDelay = true;
                tcpClient.SendTimeout = ClientSendTimeoutMs;
                if (tcpClient.Client != null)
                {
                    tcpClient.Client.SendTimeout = ClientSendTimeoutMs;
                }

                var stream = tcpClient.GetStream();
                var reader = new StreamReader(stream, Encoding.UTF8, true, 8192, true);
                var writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, true)
                {
                    NewLine = "\n",
                    AutoFlush = true,
                };

                client = CreatePendingClientConnection(tcpClient, reader, writer);

                while (!ct.IsCancellationRequested)
                {
                    var readResult = await ReadNextClientFrameAsync(client, ct);
                    if (readResult.ShouldClose)
                    {
                        closeReason = readResult.CloseReason;
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(readResult.Line))
                    {
                        continue;
                    }

                    client.lastSeenUtc = DateTime.UtcNow;
                    var inboundResult = await HandleInboundControlFrameAsync(client, readResult.Line);
                    if (!inboundResult.ShouldContinue)
                    {
                        closeReason = inboundResult.CloseReason;
                        break;
                    }

                    if (inboundResult.ShouldDispatch)
                    {
                        NotifyMessageReceived(client, inboundResult.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    closeReason = $"read_error:{ex.GetType().Name}";
                    Debug.LogWarning($"[RemoteControl] Client loop ended with error: {ex.Message}");
                }
            }
            finally
            {
                await CloseClientAsync(client, WebSocketCloseStatus.NormalClosure, closeReason);

                if (client == null)
                {
                    try
                    {
                        tcpClient?.Close();
                        tcpClient?.Dispose();
                    }
                    catch
                    {
                        // Ignore dispose errors.
                    }
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
