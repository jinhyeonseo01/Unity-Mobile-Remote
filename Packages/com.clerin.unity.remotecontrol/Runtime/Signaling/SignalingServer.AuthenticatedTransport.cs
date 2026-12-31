using System;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class SignalingServer
    {
        private void SendSerializedFrame(ClientConnection client, string payloadJson)
        {
            if (!IsAuthenticatedClient(client) || string.IsNullOrWhiteSpace(payloadJson))
            {
                return;
            }

            var lockTaken = false;
            var shouldClose = false;
            var closeReason = string.Empty;
            Exception sendException = null;
            try
            {
                if (!Monitor.TryEnter(client.sendGate, SendGateAcquireTimeoutMs))
                {
                    // Contention on send gate can happen transiently during reconnect/restart bursts.
                    // Dropping one control frame is safer than force-closing an otherwise healthy route.
                    Debug.LogWarning($"[RemoteControl] Send gate timeout for client {client.clientId}. Dropping control frame.");
                    return;
                }

                lockTaken = true;
                if (!_clients.ContainsKey(client.clientId) || client.writer == null || !IsAuthenticatedClient(client))
                {
                    return;
                }

                client.writer.WriteLine(payloadJson);
                client.writer.Flush();
            }
            catch (Exception ex)
            {
                shouldClose = true;
                closeReason = "send_failed";
                sendException = ex;
                Debug.LogWarning($"[RemoteControl] Failed to send message to {client.clientId}: {ex.Message}");
            }
            finally
            {
                if (lockTaken)
                {
                    Monitor.Exit(client.sendGate);
                }
            }

            if (shouldClose)
            {
                var closeStatus = string.Equals(closeReason, "send_gate_timeout", StringComparison.Ordinal)
                    ? WebSocketCloseStatus.PolicyViolation
                    : WebSocketCloseStatus.InternalServerError;
                _ = CloseClientAsync(client, closeStatus, closeReason);
                throw sendException ?? new IOException(closeReason);
            }
        }

        private async Task TrySendAuthenticatedHostStateAsync(ClientConnection client)
        {
            if (!IsAuthenticatedClient(client))
            {
                return;
            }

            try
            {
                await SendAsync(client.clientId, new ControlMessage
                {
                    type = "host_state",
                    hostState = HostStateResolver?.Invoke() ?? "standby",
                    enableManualIpFallback = ManualIpFallbackResolver != null && ManualIpFallbackResolver(),
                    enableSensors = SensorStreamingEnabledResolver != null && SensorStreamingEnabledResolver() ? 1 : 0,
                    pairingToken = PairingTokenResolver != null ? PairingTokenResolver() : string.Empty,
                });
                Debug.Log($"[RemoteControl] host_state_ack_sent: clientId={client.clientId}, deviceId={client.deviceId ?? "-"}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RemoteControl] Failed to send host_state to authenticated client {client.clientId}: {ex.Message}");
            }
        }
    }
}
