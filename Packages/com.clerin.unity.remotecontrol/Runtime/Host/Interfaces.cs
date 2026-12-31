using System.Collections.Generic;
using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    public interface IRemoteHostService
    {
        HostRuntimeState State { get; }
        bool IsStandby { get; }
        SteadyStateTelemetrySnapshot CurrentSteadyStateTelemetry { get; }
        double OneSecondAveragePcToMobileLatencyMs { get; }
        double OneSecondAverageMobileDisplayFrameAgeMs { get; }
        double MobileDownloadKbps { get; }
        double MobileDownloadFps { get; }
        IReadOnlyList<RemoteDeviceInfo> GetDiscoveredDevices();
        void RefreshDiscovery();
        void StartStandby(RemoteHostSettings settings);
        void StopStandby();
        bool TryStartSession(string deviceId);
        void StopSession();
        void FlushPendingInput();
    }

    public interface IInputInjectionService
    {
        void EnqueueTouchBatch(RemoteTouchBatch batch);
        void EnqueueSensorFrame(RemoteSensorFrame frame);
    }

    /// <summary>
    /// Internal execution unit for host tick pipeline.
    /// </summary>
    internal interface IHostTickStage
    {
        string Name { get; }
        void Execute();
    }

    /// <summary>
    /// Internal control-message handler abstraction used by routing layer.
    /// </summary>
    internal interface IHostControlMessageHandler
    {
        string MessageType { get; }
        void Handle(SignalingServer.ClientConnection client, ControlMessage message);
    }

    /// <summary>
    /// Internal one-way latency estimator abstraction.
    /// </summary>
    internal interface ILatencyEstimator
    {
        double AverageLatencyMs { get; }
        void Reset();
        void TrackPendingPing(string pingId, long hostSendTimestampMs, int maxPendingPings);
        bool TryResolveTrackedPing(string pingId, out long hostSendTimestampMs);
        void EvictExpiredPendingPings(long nowTimestampMs, long pendingPingExpireMs);
        bool TryTranslateClientTimestampToHostClock(long clientTimestampMs, out double hostTimestampMs);
        bool TryRecordPong(
            long hostSendTimestampMs,
            long hostReceiveTimestampMs,
            ControlMessage message,
            long latencyWindowMs,
            double maxReasonableLatencyMs,
            double clockOffsetSmoothing,
            out double updatedAverageLatencyMs);
    }

    internal interface IHostStandbyLifecycleService
    {
        int ActiveStandbyPort { get; }
        void StartStandby(RemoteHostSettings settings);
        void StopStandby();
        void RefreshDiscovery();
    }

    internal interface IHostDeviceRegistry
    {
        IReadOnlyList<RemoteDeviceInfo> GetDiscoveredDevices();
        IReadOnlyList<RemoteDeviceInfo> GetDeviceConnections(string deviceId);
        void OnClientConnected(SignalingServer.ClientConnection client);
        void OnClientDisconnected(SignalingServer.ClientConnection client);
        void HandleHello(SignalingServer.ClientConnection client, ControlMessage message);
        void PruneDisconnectedDevices(DateTime nowUtc);
    }

    internal interface IHostSessionOrchestrator
    {
        bool TryStartSession(string deviceId);
        bool TryStartSession(string deviceId, string preferredClientId);
        bool TryStartSession(string deviceId, string preferredClientId, bool forceRestart);
        void StopSession();
        void TickApplyRuntimeInputAndPolicy();
        void TickWebRtc();
        void TickInputUpdate();
        void TickDisconnectGrace();
        void ProcessDeferredLifecycleActions();
    }

    internal interface IHostStateBroadcastService
    {
        ControlMessage BuildHostStateControlMessage();
        bool TrySendHostStateToClient(string clientId, RemoteHostFaultSeverity severity, string failureMessage, string context = null);
        void TryBroadcastHostState(RemoteHostFaultSeverity severity, string failureMessage);
    }

    public enum RemoteHostFaultCode
    {
        Unknown = 0,
        StartStandbyFailed = 100,
        StopStandbyFailed = 101,
        TickFailed = 102,
        InputProcessingFailed = 110,
        WebRtcSessionFailed = 120,
        DiscoveryRestartFailed = 130,
        ControlMessageHandlingFailed = 140,
        UnknownControlMessage = 141,
        ActiveControllerDisconnected = 150,
        ActiveControllerHeartbeatTimeout = 151,
    }

    public enum RemoteHostFaultSeverity
    {
        Info,
        Warning,
        Error,
        Critical,
    }

    /// <summary>
    /// Structured fault payload used for diagnostics and future recovery policies.
    /// </summary>
    [Serializable]
    public sealed class RemoteHostFault
    {
        public RemoteHostFaultCode code;
        public RemoteHostFaultSeverity severity;
        public string message;
        public string context;
        public DateTime timestampUtc;
        public string exceptionType;
        public string exceptionMessage;
        public string exceptionStackTrace;
    }

    /// <summary>
    /// Extension point for plugging custom fault routing/observability behavior.
    /// </summary>
    public interface IRemoteHostFaultSink
    {
        void Publish(RemoteHostFault fault);
    }

    /// <summary>
    /// Default sink writes structured fault information to Unity console.
    /// </summary>
    public sealed class DefaultRemoteHostFaultSink : IRemoteHostFaultSink
    {
        public void Publish(RemoteHostFault fault)
        {
            if (fault == null)
            {
                return;
            }

            var summary = $"[RemoteControl][Fault] {fault.code} ({fault.severity}) {fault.message}";
            if (!string.IsNullOrWhiteSpace(fault.context))
            {
                summary += $" | context={fault.context}";
            }

            if (fault.severity == RemoteHostFaultSeverity.Info)
            {
                Debug.Log(summary);
                return;
            }

            if (fault.severity == RemoteHostFaultSeverity.Warning)
            {
                Debug.LogWarning(summary);
                return;
            }

            if (!string.IsNullOrWhiteSpace(fault.exceptionStackTrace))
            {
                summary += Environment.NewLine + fault.exceptionStackTrace;
            }

            Debug.LogError(summary);
        }
    }
}
