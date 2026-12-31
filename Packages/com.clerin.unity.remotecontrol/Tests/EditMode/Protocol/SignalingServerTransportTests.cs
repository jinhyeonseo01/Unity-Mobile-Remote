using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class SignalingServerTransportTests
    {
        [Test]
        public void Start_ConnectThenHello_SendsAuthenticatedHostStateFrameFromResolvers()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "streaming",
                ManualIpFallbackResolver = () => true,
                SensorStreamingEnabledResolver = () => true,
                PairingTokenResolver = () => "pair-123",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;
            StreamReader reader = null;

            try
            {
                server.Start(port);
                client = ConnectClient(port);
                reader = CreateReader(client);
                AuthenticateClient(client);

                var message = ReadControlMessage(reader);

                Assert.That(message.type, Is.EqualTo("host_state"));
                Assert.That(message.hostState, Is.EqualTo("streaming"));
                Assert.That(message.enableManualIpFallback, Is.True);
                Assert.That(message.enableSensors, Is.EqualTo(1));
                Assert.That(message.pairingToken, Is.EqualTo("pair-123"));
            }
            finally
            {
                reader?.Dispose();
                client?.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void SendAsync_DeliversControlMessageToConnectedClient()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;
            StreamReader reader = null;

            try
            {
                server.Start(port);
                client = ConnectClient(port);
                reader = CreateReader(client);
                AuthenticateClient(client);
                _ = ReadControlMessage(reader); // authenticated host_state
                var connectedClient = WaitForClientCount(server, expectedCount: 1).Single();

                server.SendAsync(
                    connectedClient.clientId,
                    new ControlMessage
                    {
                        type = "ping",
                        pingId = "ping-42",
                        hostTimestampMs = 1234,
                    }).GetAwaiter().GetResult();

                var message = ReadControlMessage(reader);
                Assert.That(message.type, Is.EqualTo("ping"));
                Assert.That(message.pingId, Is.EqualTo("ping-42"));
                Assert.That(message.hostTimestampMs, Is.EqualTo(1234));
            }
            finally
            {
                reader?.Dispose();
                client?.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void BroadcastAsync_DeliversControlMessageToAllConnectedClients()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient clientA = null;
            TcpClient clientB = null;
            StreamReader readerA = null;
            StreamReader readerB = null;

            try
            {
                server.Start(port);
                clientA = ConnectClient(port);
                readerA = CreateReader(clientA);
                AuthenticateClient(clientA);
                _ = ReadControlMessage(readerA);

                clientB = ConnectClient(port);
                readerB = CreateReader(clientB);
                AuthenticateClient(clientB);
                _ = ReadControlMessage(readerB);

                Assert.That(WaitForClientCount(server, expectedCount: 2).Count, Is.EqualTo(2));

                server.BroadcastAsync(new ControlMessage
                {
                    type = "telemetry_event",
                    telemetryType = "broadcast_check",
                    telemetryPayload = "all-clients",
                }).GetAwaiter().GetResult();

                var messageA = ReadControlMessage(readerA);
                var messageB = ReadControlMessage(readerB);
                Assert.That(messageA.type, Is.EqualTo("telemetry_event"));
                Assert.That(messageA.telemetryType, Is.EqualTo("broadcast_check"));
                Assert.That(messageA.telemetryPayload, Is.EqualTo("all-clients"));
                Assert.That(messageB.type, Is.EqualTo("telemetry_event"));
                Assert.That(messageB.telemetryType, Is.EqualTo("broadcast_check"));
                Assert.That(messageB.telemetryPayload, Is.EqualTo("all-clients"));
            }
            finally
            {
                readerA?.Dispose();
                readerB?.Dispose();
                clientA?.Dispose();
                clientB?.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void DisconnectAsync_ClosesClientAndReportsLastCloseReason()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;
            StreamReader reader = null;
            var disconnectedEvent = new ManualResetEventSlim(false);
            SignalingServer.ClientConnection disconnectedClient = null;

            try
            {
                server.ClientDisconnected += OnClientDisconnected;
                server.Start(port);
                client = ConnectClient(port);
                reader = CreateReader(client);
                AuthenticateClient(client);
                _ = ReadControlMessage(reader);
                var connectedClient = WaitForClientCount(server, expectedCount: 1).Single();

                server.DisconnectAsync(connectedClient.clientId, WebSocketCloseStatus.PolicyViolation, "policy_test")
                    .GetAwaiter()
                    .GetResult();

                Assert.That(disconnectedEvent.Wait(TimeSpan.FromSeconds(2)), Is.True, "Timed out waiting for ClientDisconnected.");
                Assert.That(disconnectedClient, Is.Not.Null);
                Assert.That(disconnectedClient.clientId, Is.EqualTo(connectedClient.clientId));
                Assert.That(disconnectedClient.lastCloseReason, Is.EqualTo("policy_test"));
                Assert.That(server.IsClientConnected(connectedClient.clientId), Is.False);
                Assert.That(ReadLineWithTimeout(reader), Is.Null);
            }
            finally
            {
                server.ClientDisconnected -= OnClientDisconnected;
                reader?.Dispose();
                client?.Dispose();
                server.Dispose();
            }

            void OnClientDisconnected(SignalingServer.ClientConnection connection)
            {
                disconnectedClient = connection;
                disconnectedEvent.Set();
            }
        }

        [Test]
        public void Start_RawTcpConnectWithoutHello_DoesNotAuthenticateOrSendHostState()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;
            StreamReader reader = null;
            var connectedEvent = new ManualResetEventSlim(false);

            try
            {
                server.ClientConnected += OnClientConnected;
                server.Start(port);
                client = ConnectClient(port);
                reader = CreateReader(client);

                Assert.That(ReadLineWithTimeout(reader, timeoutMs: 250, failOnTimeout: false), Is.Null);
                Assert.That(connectedEvent.IsSet, Is.False);
                Assert.That(server.Clients.Count(), Is.EqualTo(0));
            }
            finally
            {
                server.ClientConnected -= OnClientConnected;
                reader?.Dispose();
                client?.Dispose();
                server.Dispose();
            }

            void OnClientConnected(SignalingServer.ClientConnection _)
            {
                connectedEvent.Set();
            }
        }

        [Test]
        public void Start_PendingConnectionWithoutHello_IsRemovedAfterTimeout()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;

            try
            {
                server.Start(port);
                client = ConnectClient(port);

                var pendingConnected = WaitForInternalClientCount(server, expectedCount: 1, timeoutMs: 1000);
                Assert.That(pendingConnected, Is.True, "Pending unauthenticated socket was not tracked internally.");

                var deadline = DateTime.UtcNow.AddSeconds(3);
                while (DateTime.UtcNow < deadline)
                {
                    if (GetInternalClientCount(server) == 0)
                    {
                        return;
                    }

                    Thread.Sleep(25);
                }

                Assert.Fail("Pending unauthenticated socket was not removed after hello timeout.");
            }
            finally
            {
                client?.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void Start_InvalidFirstFrame_ClosesPendingSocketWithoutAuthenticatingClient()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;
            StreamReader reader = null;
            var connectedEvent = new ManualResetEventSlim(false);

            try
            {
                server.ClientConnected += OnClientConnected;
                server.Start(port);
                client = ConnectClient(port);
                reader = CreateReader(client);
                WriteRawFrame(client, new ControlMessage
                {
                    type = "ping",
                    pingId = "probe",
                }.ToJson());

                Assert.That(ReadLineWithTimeout(reader, timeoutMs: 500, failOnTimeout: false), Is.Null);
                Assert.That(connectedEvent.IsSet, Is.False);
                Assert.That(server.Clients.Count(), Is.EqualTo(0));

                var deadline = DateTime.UtcNow.AddSeconds(2);
                while (DateTime.UtcNow < deadline)
                {
                    if (GetInternalClientCount(server) == 0)
                    {
                        return;
                    }

                    Thread.Sleep(25);
                }

                Assert.Fail("Invalid first frame client was not removed from pending socket registry.");
            }
            finally
            {
                server.ClientConnected -= OnClientConnected;
                reader?.Dispose();
                client?.Dispose();
                server.Dispose();
            }

            void OnClientConnected(SignalingServer.ClientConnection _)
            {
                connectedEvent.Set();
            }
        }

        [Test]
        public void DisconnectAsync_PendingClientId_DoesNotClosePendingSocket()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient client = null;

            try
            {
                server.Start(port);
                client = ConnectClient(port);

                Assert.That(WaitForInternalClientCount(server, expectedCount: 1, timeoutMs: 1000), Is.True);
                var pendingClient = GetOnlyInternalClient(server);
                Assert.That(server.Clients.Count(), Is.EqualTo(0));

                server.DisconnectAsync(pendingClient.clientId, WebSocketCloseStatus.PolicyViolation, "should_ignore_pending")
                    .GetAwaiter()
                    .GetResult();

                Assert.That(GetInternalClientCount(server), Is.EqualTo(1), "Pending socket should remain owned by hello-timeout/EOF lifecycle.");
                Assert.That(server.Clients.Count(), Is.EqualTo(0));
            }
            finally
            {
                client?.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void BroadcastAsync_SkipsPendingSocketsAndOnlyTargetsAuthenticatedClients()
        {
            var server = new SignalingServer
            {
                HostStateResolver = () => "standby",
            };
            var port = ReserveEphemeralPort();
            TcpClient authenticatedClient = null;
            TcpClient pendingClient = null;
            StreamReader authenticatedReader = null;
            StreamReader pendingReader = null;

            try
            {
                server.Start(port);

                authenticatedClient = ConnectClient(port);
                authenticatedReader = CreateReader(authenticatedClient);
                AuthenticateClient(authenticatedClient);
                _ = ReadControlMessage(authenticatedReader);

                pendingClient = ConnectClient(port);
                pendingReader = CreateReader(pendingClient);

                Assert.That(WaitForClientCount(server, expectedCount: 1).Count, Is.EqualTo(1));
                Assert.That(WaitForInternalClientCount(server, expectedCount: 2, timeoutMs: 1000), Is.True);

                server.BroadcastAsync(new ControlMessage
                {
                    type = "telemetry_event",
                    telemetryType = "authenticated_only",
                    telemetryPayload = "payload",
                }).GetAwaiter().GetResult();

                var authenticatedMessage = ReadControlMessage(authenticatedReader);
                Assert.That(authenticatedMessage.telemetryType, Is.EqualTo("authenticated_only"));
                Assert.That(ReadLineWithTimeout(pendingReader, timeoutMs: 250, failOnTimeout: false), Is.Null);
                Assert.That(server.Clients.Count(), Is.EqualTo(1));
            }
            finally
            {
                authenticatedReader?.Dispose();
                pendingReader?.Dispose();
                authenticatedClient?.Dispose();
                pendingClient?.Dispose();
                server.Dispose();
            }
        }

        private static TcpClient ConnectClient(int port)
        {
            var client = new TcpClient();
            client.NoDelay = true;
            client.Connect(IPAddress.Loopback, port);
            return client;
        }

        private static StreamReader CreateReader(TcpClient client)
        {
            return new StreamReader(client.GetStream(), Encoding.UTF8, true, 8192, true);
        }

        private static void AuthenticateClient(TcpClient client)
        {
            WriteRawFrame(client, new ControlMessage
            {
                type = "hello",
                deviceId = "device-a",
                displayName = "Device A",
                screenWidth = 1080,
                screenHeight = 2280,
            }.ToJson());
        }

        private static void WriteRawFrame(TcpClient client, string json)
        {
            using var writer = new StreamWriter(client.GetStream(), Encoding.UTF8, 8192, true)
            {
                NewLine = "\n",
                AutoFlush = true,
            };
            writer.WriteLine(json);
        }

        private static ControlMessage ReadControlMessage(StreamReader reader)
        {
            var line = ReadLineWithTimeout(reader);
            Assert.That(line, Is.Not.Null.And.Not.Empty, "Expected a control frame.");
            Assert.That(ControlMessage.TryFromJson(line, out var message), Is.True, line);
            return message;
        }

        private static string ReadLineWithTimeout(StreamReader reader, int timeoutMs = 2000, bool failOnTimeout = true)
        {
            var readTask = Task.Run(() => reader.ReadLine());
            if (!readTask.Wait(timeoutMs))
            {
                if (failOnTimeout)
                {
                    Assert.Fail("Timed out waiting for TCP control frame.");
                }

                return null;
            }
            return readTask.Result;
        }

        private static System.Collections.Generic.IReadOnlyList<SignalingServer.ClientConnection> WaitForClientCount(SignalingServer server, int expectedCount, int timeoutMs = 2000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                var clients = server.Clients.ToArray();
                if (clients.Length == expectedCount)
                {
                    return clients;
                }

                Thread.Sleep(15);
            }

            Assert.Fail($"Timed out waiting for {expectedCount} connected signaling clients.");
            return Array.Empty<SignalingServer.ClientConnection>();
        }

        private static bool WaitForInternalClientCount(SignalingServer server, int expectedCount, int timeoutMs)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (GetInternalClientCount(server) == expectedCount)
                {
                    return true;
                }

                Thread.Sleep(15);
            }

            return false;
        }

        private static SignalingServer.ClientConnection GetOnlyInternalClient(SignalingServer server)
        {
            var field = typeof(SignalingServer).GetField("_clients", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "Failed to access SignalingServer._clients");
            var dictionary = field.GetValue(server);
            var valuesProperty = dictionary?.GetType().GetProperty("Values");
            Assert.That(valuesProperty, Is.Not.Null, "Failed to access SignalingServer._clients.Values");
            var values = valuesProperty.GetValue(dictionary) as System.Collections.IEnumerable;
            Assert.That(values, Is.Not.Null, "Failed to enumerate SignalingServer._clients.Values");

            foreach (var value in values)
            {
                return value as SignalingServer.ClientConnection;
            }

            Assert.Fail("Expected at least one internal signaling client.");
            return null;
        }

        private static int GetInternalClientCount(SignalingServer server)
        {
            var field = typeof(SignalingServer).GetField("_clients", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "Failed to access SignalingServer._clients");
            var dictionary = field.GetValue(server);
            var countProperty = dictionary?.GetType().GetProperty("Count");
            Assert.That(countProperty, Is.Not.Null, "Failed to access SignalingServer._clients.Count");
            return (int)countProperty.GetValue(dictionary);
        }

        private static int ReserveEphemeralPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                listener.Start();
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }
    }
}
