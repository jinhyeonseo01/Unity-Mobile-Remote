using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public sealed class UdpDiscoveryResponder : IDisposable
    {
        public const string DiscoveryMagic = "U6REMOTE_DISCOVER_V1";
        private const int DefaultDiscoveryPortOffset = 1;

        private readonly object _lifecycleGate = new object();
        private UdpClient _udpClient;
        private CancellationTokenSource _cts;
        private Func<string> _responseJsonResolver;
        private DateTime _lastProbeLogAtUtc = DateTime.MinValue;
        private const double ProbeLogIntervalSeconds = 1.0d;

        public Action<string> LogEmitter { get; set; }

        public int DiscoveryPort { get; private set; }

        public void Start(int standbyPort, Func<string> responseJsonResolver, int discoveryPortOffset = DefaultDiscoveryPortOffset)
        {
            Stop();

            lock (_lifecycleGate)
            {
                _responseJsonResolver = responseJsonResolver;
                var offset = Math.Max(1, discoveryPortOffset);
                DiscoveryPort = standbyPort + offset;

                try
                {
                    _udpClient = new UdpClient(AddressFamily.InterNetwork)
                    {
                        EnableBroadcast = true,
                    };
                    _udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    _udpClient.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                }
                catch (Exception ex)
                {
                    EmitLog($"UDP host-find bind failed on {DiscoveryPort}: {ex.Message}", warning: true);
                    Stop();
                    return;
                }

                _cts = new CancellationTokenSource();
                _ = ReceiveLoopAsync(_cts.Token);

                EmitLog($"UDP host-find responder active on port {DiscoveryPort}");
            }
        }

        public void Stop()
        {
            lock (_lifecycleGate)
            {
                try
                {
                    _cts?.Cancel();
                }
                catch
                {
                    // Ignore cancellation races.
                }

                _cts?.Dispose();
                _cts = null;

                try
                {
                    _udpClient?.Close();
                    _udpClient?.Dispose();
                }
                catch
                {
                    // Ignore close races.
                }

                _udpClient = null;
                _responseJsonResolver = null;
            }
        }

        private async Task ReceiveLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                UdpReceiveResult receiveResult;
                try
                {
                    receiveResult = await _udpClient.ReceiveAsync();
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    if (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    continue;
                }

                if (ct.IsCancellationRequested)
                {
                    break;
                }

                var request = Encoding.UTF8.GetString(receiveResult.Buffer);
                if (!request.StartsWith(DiscoveryMagic, StringComparison.Ordinal))
                {
                    continue;
                }

                if ((DateTime.UtcNow - _lastProbeLogAtUtc).TotalSeconds >= ProbeLogIntervalSeconds)
                {
                    _lastProbeLogAtUtc = DateTime.UtcNow;
                    EmitLog($"UDP host-find probe received from {receiveResult.RemoteEndPoint}");
                }

                var payload = _responseJsonResolver?.Invoke();
                if (string.IsNullOrWhiteSpace(payload))
                {
                    continue;
                }

                var bytes = Encoding.UTF8.GetBytes(payload);
                try
                {
                    await _udpClient.SendAsync(bytes, bytes.Length, receiveResult.RemoteEndPoint);
                }
                catch
                {
                    // Ignore transient send errors.
                }
            }
        }

        private void EmitLog(string message, bool warning = false)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var full = $"[RemoteControl] {message}";
            if (warning)
            {
                Debug.LogWarning(full);
            }
            else
            {
                Debug.Log(full);
            }

            try
            {
                LogEmitter?.Invoke(message);
            }
            catch
            {
                // Ignore logging callback failures to keep discovery loop resilient.
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
