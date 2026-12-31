using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class SignalingServer
    {
        private readonly struct PendingReadResult
        {
            public PendingReadResult(bool shouldClose, string line, string closeReason)
            {
                ShouldClose = shouldClose;
                Line = line;
                CloseReason = closeReason;
            }

            public bool ShouldClose { get; }
            public string Line { get; }
            public string CloseReason { get; }
        }

        private readonly struct InboundFrameResult
        {
            public InboundFrameResult(bool shouldContinue, bool shouldDispatch, string closeReason, ControlMessage message)
            {
                ShouldContinue = shouldContinue;
                ShouldDispatch = shouldDispatch;
                CloseReason = closeReason;
                Message = message;
            }

            public bool ShouldContinue { get; }
            public bool ShouldDispatch { get; }
            public string CloseReason { get; }
            public ControlMessage Message { get; }
        }

        private ClientConnection CreatePendingClientConnection(TcpClient tcpClient, StreamReader reader, StreamWriter writer)
        {
            var remote = tcpClient.Client?.RemoteEndPoint?.ToString() ?? "unknown";
            var client = new ClientConnection
            {
                clientId = Guid.NewGuid().ToString("N"),
                remoteAddress = remote,
                connectedAtUtc = DateTime.UtcNow,
                lastSeenUtc = DateTime.UtcNow,
                tcpClient = tcpClient,
                reader = reader,
                writer = writer,
            };

            _clients[client.clientId] = client;
            Debug.Log($"[RemoteControl] tcp_accept_pending: clientId={client.clientId}, remote={client.remoteAddress}");
            return client;
        }

        private async Task<PendingReadResult> ReadNextClientFrameAsync(ClientConnection client, CancellationToken ct)
        {
            try
            {
                if (IsPendingHelloClient(client))
                {
                    var pendingReadTask = client.reader.ReadLineAsync();
                    var completed = await Task.WhenAny(pendingReadTask, Task.Delay(PendingHelloTimeoutMs, ct));
                    if (completed != pendingReadTask)
                    {
                        Debug.Log($"[RemoteControl] pending_hello_timeout: clientId={client.clientId}, remote={client.remoteAddress}");
                        return new PendingReadResult(shouldClose: true, line: null, closeReason: "pending_hello_timeout");
                    }

                    return new PendingReadResult(shouldClose: false, line: pendingReadTask.Result, closeReason: null);
                }

                return new PendingReadResult(shouldClose: false, line: await client.reader.ReadLineAsync(), closeReason: null);
            }
            catch (IOException)
            {
                return new PendingReadResult(shouldClose: true, line: null, closeReason: "remote_eof");
            }
            catch (ObjectDisposedException)
            {
                return new PendingReadResult(shouldClose: true, line: null, closeReason: "remote_eof");
            }
        }

        private async Task<InboundFrameResult> HandleInboundControlFrameAsync(ClientConnection client, string line)
        {
            if (!ControlMessage.TryFromJson(line, out var message))
            {
                if (IsPendingHelloClient(client))
                {
                    Debug.LogWarning($"[RemoteControl] invalid_first_frame: clientId={client.clientId}, remote={client.remoteAddress}, type=parse_failed");
                    return new InboundFrameResult(shouldContinue: false, shouldDispatch: false, closeReason: "invalid_control_frame", message: null);
                }

                return new InboundFrameResult(shouldContinue: true, shouldDispatch: false, closeReason: null, message: null);
            }

            if (!IsPendingHelloClient(client))
            {
                return new InboundFrameResult(shouldContinue: true, shouldDispatch: true, closeReason: null, message);
            }

            if (!string.Equals(message.type, "hello", StringComparison.Ordinal))
            {
                Debug.LogWarning($"[RemoteControl] invalid_first_frame: clientId={client.clientId}, remote={client.remoteAddress}, type={message.type}");
                return new InboundFrameResult(
                    shouldContinue: false,
                    shouldDispatch: false,
                    closeReason: $"unauthenticated_message:{message.type}",
                    message: null);
            }

            Debug.Log($"[RemoteControl] hello_received: clientId={client.clientId}, remote={client.remoteAddress}");
            ApplyHelloToClientConnection(client, message);

            var authenticatedAtUtc = DateTime.UtcNow;
            if (!TryPromoteClientToAuthenticated(client, authenticatedAtUtc))
            {
                return new InboundFrameResult(shouldContinue: false, shouldDispatch: false, closeReason: "auth_state_transition_failed", message: null);
            }

            client.lastHelloAtUtc = authenticatedAtUtc;
            client.lastHelloDisplaySignature = $"{client.screenWidth}x{client.screenHeight}";

            // Preserve existing ordering: hello is routed to host before ClientConnected/authenticated host_state ack.
            NotifyMessageReceived(client, message);
            NotifyClientConnected(client);
            await TrySendAuthenticatedHostStateAsync(client);

            return new InboundFrameResult(shouldContinue: true, shouldDispatch: false, closeReason: null, message: null);
        }

        private static void ApplyHelloToClientConnection(ClientConnection client, ControlMessage message)
        {
            if (client == null || message == null)
            {
                return;
            }

            client.deviceId = string.IsNullOrWhiteSpace(message.deviceId) ? client.clientId : message.deviceId;
            client.displayName = string.IsNullOrWhiteSpace(message.displayName) ? client.remoteAddress : message.displayName;
            client.platform = message.platform;
            client.appVersion = message.appVersion;
            client.supportsTouch = message.supportsTouch;
            client.supportsSensors = message.supportsSensors;
            client.screenWidth = Math.Max(0, message.screenWidth);
            client.screenHeight = Math.Max(0, message.screenHeight);
        }
    }
}
