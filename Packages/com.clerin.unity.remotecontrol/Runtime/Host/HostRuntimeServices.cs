using System;
using System.Collections.Generic;

namespace Clerin.UnityRemoteControl
{
    internal sealed class HostStandbyLifecycleService : IHostStandbyLifecycleService
    {
        private readonly Func<int> _getActiveStandbyPort;
        private readonly Action<RemoteHostSettings> _startStandby;
        private readonly Action _stopStandby;
        private readonly Action _refreshDiscovery;

        public HostStandbyLifecycleService(
            Func<int> getActiveStandbyPort,
            Action<RemoteHostSettings> startStandby,
            Action stopStandby,
            Action refreshDiscovery)
        {
            _getActiveStandbyPort = getActiveStandbyPort ?? throw new ArgumentNullException(nameof(getActiveStandbyPort));
            _startStandby = startStandby ?? throw new ArgumentNullException(nameof(startStandby));
            _stopStandby = stopStandby ?? throw new ArgumentNullException(nameof(stopStandby));
            _refreshDiscovery = refreshDiscovery ?? throw new ArgumentNullException(nameof(refreshDiscovery));
        }

        public int ActiveStandbyPort => _getActiveStandbyPort();

        public void StartStandby(RemoteHostSettings settings)
        {
            _startStandby(settings);
        }

        public void StopStandby()
        {
            _stopStandby();
        }

        public void RefreshDiscovery()
        {
            _refreshDiscovery();
        }
    }

    internal sealed class HostDeviceRegistry : IHostDeviceRegistry
    {
        private readonly Func<IReadOnlyList<RemoteDeviceInfo>> _getDiscoveredDevices;
        private readonly Func<string, IReadOnlyList<RemoteDeviceInfo>> _getDeviceConnections;
        private readonly Action<SignalingServer.ClientConnection> _onClientConnected;
        private readonly Action<SignalingServer.ClientConnection> _onClientDisconnected;
        private readonly Action<SignalingServer.ClientConnection, ControlMessage> _handleHello;
        private readonly Action<DateTime> _pruneDisconnectedDevices;

        public HostDeviceRegistry(
            Func<IReadOnlyList<RemoteDeviceInfo>> getDiscoveredDevices,
            Func<string, IReadOnlyList<RemoteDeviceInfo>> getDeviceConnections,
            Action<SignalingServer.ClientConnection> onClientConnected,
            Action<SignalingServer.ClientConnection> onClientDisconnected,
            Action<SignalingServer.ClientConnection, ControlMessage> handleHello,
            Action<DateTime> pruneDisconnectedDevices)
        {
            _getDiscoveredDevices = getDiscoveredDevices ?? throw new ArgumentNullException(nameof(getDiscoveredDevices));
            _getDeviceConnections = getDeviceConnections ?? throw new ArgumentNullException(nameof(getDeviceConnections));
            _onClientConnected = onClientConnected ?? throw new ArgumentNullException(nameof(onClientConnected));
            _onClientDisconnected = onClientDisconnected ?? throw new ArgumentNullException(nameof(onClientDisconnected));
            _handleHello = handleHello ?? throw new ArgumentNullException(nameof(handleHello));
            _pruneDisconnectedDevices = pruneDisconnectedDevices ?? throw new ArgumentNullException(nameof(pruneDisconnectedDevices));
        }

        public IReadOnlyList<RemoteDeviceInfo> GetDiscoveredDevices() => _getDiscoveredDevices();

        public IReadOnlyList<RemoteDeviceInfo> GetDeviceConnections(string deviceId) => _getDeviceConnections(deviceId);

        public void OnClientConnected(SignalingServer.ClientConnection client) => _onClientConnected(client);

        public void OnClientDisconnected(SignalingServer.ClientConnection client) => _onClientDisconnected(client);

        public void HandleHello(SignalingServer.ClientConnection client, ControlMessage message) => _handleHello(client, message);

        public void PruneDisconnectedDevices(DateTime nowUtc) => _pruneDisconnectedDevices(nowUtc);
    }

    internal sealed class HostSessionOrchestrator : IHostSessionOrchestrator
    {
        private readonly Func<string, bool> _tryStartSession;
        private readonly Func<string, string, bool> _tryStartSessionWithPreferredRoute;
        private readonly Func<string, string, bool, bool> _tryStartSessionCore;
        private readonly Action _stopSession;
        private readonly Action _tickApplyRuntimeInputAndPolicy;
        private readonly Action _tickWebRtc;
        private readonly Action _tickInputUpdate;
        private readonly Action _tickDisconnectGrace;
        private readonly Action _processDeferredLifecycleActions;

        public HostSessionOrchestrator(
            Func<string, bool> tryStartSession,
            Func<string, string, bool> tryStartSessionWithPreferredRoute,
            Func<string, string, bool, bool> tryStartSessionCore,
            Action stopSession,
            Action tickApplyRuntimeInputAndPolicy,
            Action tickWebRtc,
            Action tickInputUpdate,
            Action tickDisconnectGrace,
            Action processDeferredLifecycleActions)
        {
            _tryStartSession = tryStartSession ?? throw new ArgumentNullException(nameof(tryStartSession));
            _tryStartSessionWithPreferredRoute = tryStartSessionWithPreferredRoute ?? throw new ArgumentNullException(nameof(tryStartSessionWithPreferredRoute));
            _tryStartSessionCore = tryStartSessionCore ?? throw new ArgumentNullException(nameof(tryStartSessionCore));
            _stopSession = stopSession ?? throw new ArgumentNullException(nameof(stopSession));
            _tickApplyRuntimeInputAndPolicy = tickApplyRuntimeInputAndPolicy ?? throw new ArgumentNullException(nameof(tickApplyRuntimeInputAndPolicy));
            _tickWebRtc = tickWebRtc ?? throw new ArgumentNullException(nameof(tickWebRtc));
            _tickInputUpdate = tickInputUpdate ?? throw new ArgumentNullException(nameof(tickInputUpdate));
            _tickDisconnectGrace = tickDisconnectGrace ?? throw new ArgumentNullException(nameof(tickDisconnectGrace));
            _processDeferredLifecycleActions = processDeferredLifecycleActions ?? throw new ArgumentNullException(nameof(processDeferredLifecycleActions));
        }

        public bool TryStartSession(string deviceId) => _tryStartSession(deviceId);

        public bool TryStartSession(string deviceId, string preferredClientId) => _tryStartSessionWithPreferredRoute(deviceId, preferredClientId);

        public bool TryStartSession(string deviceId, string preferredClientId, bool forceRestart) => _tryStartSessionCore(deviceId, preferredClientId, forceRestart);

        public void StopSession() => _stopSession();

        public void TickApplyRuntimeInputAndPolicy() => _tickApplyRuntimeInputAndPolicy();

        public void TickWebRtc() => _tickWebRtc();

        public void TickInputUpdate() => _tickInputUpdate();

        public void TickDisconnectGrace() => _tickDisconnectGrace();

        public void ProcessDeferredLifecycleActions() => _processDeferredLifecycleActions();
    }

    internal sealed class HostStateBroadcastService : IHostStateBroadcastService
    {
        private readonly Func<ControlMessage> _buildHostStateControlMessage;
        private readonly Func<string, RemoteHostFaultSeverity, string, string, bool> _trySendHostStateToClient;
        private readonly Action<RemoteHostFaultSeverity, string> _tryBroadcastHostState;

        public HostStateBroadcastService(
            Func<ControlMessage> buildHostStateControlMessage,
            Func<string, RemoteHostFaultSeverity, string, string, bool> trySendHostStateToClient,
            Action<RemoteHostFaultSeverity, string> tryBroadcastHostState)
        {
            _buildHostStateControlMessage = buildHostStateControlMessage ?? throw new ArgumentNullException(nameof(buildHostStateControlMessage));
            _trySendHostStateToClient = trySendHostStateToClient ?? throw new ArgumentNullException(nameof(trySendHostStateToClient));
            _tryBroadcastHostState = tryBroadcastHostState ?? throw new ArgumentNullException(nameof(tryBroadcastHostState));
        }

        public ControlMessage BuildHostStateControlMessage() => _buildHostStateControlMessage();

        public bool TrySendHostStateToClient(string clientId, RemoteHostFaultSeverity severity, string failureMessage, string context = null)
        {
            return _trySendHostStateToClient(clientId, severity, failureMessage, context);
        }

        public void TryBroadcastHostState(RemoteHostFaultSeverity severity, string failureMessage)
        {
            _tryBroadcastHostState(severity, failureMessage);
        }
    }

    internal sealed class HostControlContext
    {
        public HostControlContext(
            Action<SignalingServer.ClientConnection, ControlMessage> handleHello,
            Action<SignalingServer.ClientConnection, ControlMessage> handleHeartbeat,
            Action<SignalingServer.ClientConnection, ControlMessage> handleClientDisconnect,
            Action<SignalingServer.ClientConnection, ControlMessage> handlePing,
            Action<SignalingServer.ClientConnection, ControlMessage> handlePong,
            Action<SignalingServer.ClientConnection, ControlMessage> handleAnswer,
            Action<SignalingServer.ClientConnection, ControlMessage> handleIceCandidate,
            Action<SignalingServer.ClientConnection, ControlMessage> handleTelemetryEvent,
            Action<SignalingServer.ClientConnection, ControlMessage> handleStopSession)
        {
            HandleHello = handleHello ?? throw new ArgumentNullException(nameof(handleHello));
            HandleHeartbeat = handleHeartbeat ?? throw new ArgumentNullException(nameof(handleHeartbeat));
            HandleClientDisconnect = handleClientDisconnect ?? throw new ArgumentNullException(nameof(handleClientDisconnect));
            HandlePing = handlePing ?? throw new ArgumentNullException(nameof(handlePing));
            HandlePong = handlePong ?? throw new ArgumentNullException(nameof(handlePong));
            HandleAnswer = handleAnswer ?? throw new ArgumentNullException(nameof(handleAnswer));
            HandleIceCandidate = handleIceCandidate ?? throw new ArgumentNullException(nameof(handleIceCandidate));
            HandleTelemetryEvent = handleTelemetryEvent ?? throw new ArgumentNullException(nameof(handleTelemetryEvent));
            HandleStopSession = handleStopSession ?? throw new ArgumentNullException(nameof(handleStopSession));
        }

        public Action<SignalingServer.ClientConnection, ControlMessage> HandleHello { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandleHeartbeat { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandleClientDisconnect { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandlePing { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandlePong { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandleAnswer { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandleIceCandidate { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandleTelemetryEvent { get; }
        public Action<SignalingServer.ClientConnection, ControlMessage> HandleStopSession { get; }
    }

    internal abstract class HostControlMessageHandlerBase : IHostControlMessageHandler
    {
        private readonly Action<SignalingServer.ClientConnection, ControlMessage> _handle;

        protected HostControlMessageHandlerBase(string messageType, Action<SignalingServer.ClientConnection, ControlMessage> handle)
        {
            MessageType = messageType;
            _handle = handle ?? throw new ArgumentNullException(nameof(handle));
        }

        public string MessageType { get; }

        public void Handle(SignalingServer.ClientConnection client, ControlMessage message)
        {
            _handle(client, message);
        }
    }

    internal sealed class HelloControlMessageHandler : HostControlMessageHandlerBase
    {
        public HelloControlMessageHandler(HostControlContext context) : base("hello", context.HandleHello) { }
    }

    internal sealed class HeartbeatControlMessageHandler : HostControlMessageHandlerBase
    {
        public HeartbeatControlMessageHandler(HostControlContext context) : base("heartbeat", context.HandleHeartbeat) { }
    }

    internal sealed class ClientDisconnectControlMessageHandler : HostControlMessageHandlerBase
    {
        public ClientDisconnectControlMessageHandler(HostControlContext context) : base("client_disconnect", context.HandleClientDisconnect) { }
    }

    internal sealed class PingControlMessageHandler : HostControlMessageHandlerBase
    {
        public PingControlMessageHandler(HostControlContext context) : base("ping", context.HandlePing) { }
    }

    internal sealed class PongControlMessageHandler : HostControlMessageHandlerBase
    {
        public PongControlMessageHandler(HostControlContext context) : base("pong", context.HandlePong) { }
    }

    internal sealed class AnswerControlMessageHandler : HostControlMessageHandlerBase
    {
        public AnswerControlMessageHandler(HostControlContext context) : base("answer", context.HandleAnswer) { }
    }

    internal sealed class IceCandidateControlMessageHandler : HostControlMessageHandlerBase
    {
        public IceCandidateControlMessageHandler(HostControlContext context) : base("ice_candidate", context.HandleIceCandidate) { }
    }

    internal sealed class TelemetryEventControlMessageHandler : HostControlMessageHandlerBase
    {
        public TelemetryEventControlMessageHandler(HostControlContext context) : base("telemetry_event", context.HandleTelemetryEvent) { }
    }

    internal sealed class StopSessionControlMessageHandler : HostControlMessageHandlerBase
    {
        public StopSessionControlMessageHandler(HostControlContext context) : base("stop_session", context.HandleStopSession) { }
    }
}
