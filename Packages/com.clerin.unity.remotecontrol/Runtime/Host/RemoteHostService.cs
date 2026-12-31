using System;
using System.Collections.Generic;
using UnityEngine;

namespace Clerin.UnityRemoteControl
{
    [Serializable]
    public sealed class HostDiscoveryResponse
    {
        public string serviceType = "_u6remote._tcp.local";
        public string hostName;
        public string hostAddress;
        public int standbyPort;
        public int discoveryPort;
        public bool enableMdnsDiscovery;
        public bool enableManualIpFallback;
        public string app = "UnityRemoteControlHost";
        public string appVersion = "0.1.0";
        public string hostState;
    }

    /// <summary>
    /// Coordinates host lifecycle, host-finding, signaling, WebRTC session, and input injection.
    /// This is the central runtime service used by the editor bootstrap/window.
    /// </summary>
    public sealed partial class RemoteHostService : IRemoteHostService, IDisposable
    {
        private enum PendingDynamicReconfigureValidationPhase
        {
            None = 0,
            DynamicReconfigure = 1,
            StableStreamRollback = 2,
        }

        private const double DefaultHeartbeatSweepIntervalSeconds = 1d;
        private const double DefaultPingIntervalSeconds = 2d;
        private const long DefaultLatencyWindowMs = 1000;
        private const long DefaultPendingPingExpireMs = 10000;
        private const int DefaultMaxPendingPings = 128;
        private const int DefaultDiscoveryPortOffset = 1;
        private const double DefaultClockOffsetSmoothing = 0.2d;
        private const double DefaultMaxReasonableLatencyMs = 5000d;
        private const double DisconnectedDeviceRetentionSeconds = 6d;
        private const int StandbyPortFallbackCount = 6;
        private const int DefaultStandbyPort = 19090;
        private const int MinBindablePort = 1024;
        private const int MaxBindablePort = 65535;
        private const string ConnectionPathUsb = "usb";
        private const string ConnectionPathWifi = "wifi";
        private const string ConnectionPathUnknown = "unknown";
        private const string RestartReasonDisplayChange = "display_change";
        private const double ActiveControllerDisconnectGraceSeconds = 3d;
        private const double DisplayChangeRestartAreaDeltaThreshold = 0.08d;
        private const double DisplayChangeRestartDebounceSeconds = 0d;
        private const double DynamicReconfigureDisplaySettleSeconds = 0.18d;
        private const double DynamicReconfigureReadyValidationTimeoutSeconds = 1.25d;
        private const double StableStreamRollbackReadyValidationTimeoutSeconds = 1.25d;
        private const double DynamicReconfigureValidationProbeRetryIntervalSeconds = 0.25d;
        private const int DynamicReconfigureValidationProbeMaxAttempts = 4;
        private const int StableStreamRollbackRequiredFreshProbeEvidenceCount = 1;
        private const double StableStreamRollbackRecoveredFramesPerSecondThreshold = 1d;
        private const double StableStreamRollbackRecoveredBitrateKbpsThreshold = 64d;
        private const double FreshHelloDeferredStartTimeoutSeconds = 0.45d;
        private const double StandbyHeartbeatSweepIntervalSeconds = 0.5d;
        private const double StreamingHeartbeatSweepIntervalSeconds = 1.0d;
        private const double StandbyHeartbeatTimeoutSeconds = 1.0d;
        private const double StreamingHeartbeatTimeoutSeconds = 5.0d;
        private const double StandbyPingIntervalSeconds = 0.5d;

        private readonly object _lifecycleGate = new object();
        private readonly Dictionary<string, RemoteDeviceInfo> _devices = new Dictionary<string, RemoteDeviceInfo>();
        private readonly Dictionary<string, RemoteDeviceInfo> _preferredDeviceByGroupBuffer = new Dictionary<string, RemoteDeviceInfo>(StringComparer.Ordinal);
        private readonly List<RemoteDeviceInfo> _deviceSortBuffer = new List<RemoteDeviceInfo>(32);
        private readonly List<string> _staleDeviceKeyBuffer = new List<string>(32);
        private readonly List<string> _staleRouteKeyBuffer = new List<string>(16);
        private readonly List<SignalingServer.ClientConnection> _staleClientBuffer = new List<SignalingServer.ClientConnection>(8);
        private readonly ControlLeaseState _leaseState = new ControlLeaseState();
        private readonly RemoteInputRouter _inputRouter = new RemoteInputRouter();
        private readonly HostTickPipeline _tickPipeline = new HostTickPipeline();
        private readonly List<IHostTickStage> _tickStages = new List<IHostTickStage>(6);
        private readonly ControlMessageRouter _controlMessageRouter = new ControlMessageRouter();
        private readonly SessionRouteCoordinator _sessionRouteCoordinator = new SessionRouteCoordinator();
        private readonly ILatencyEstimator _latencyEstimator = new HostLatencyEstimator();
        private readonly HostDisplayFrameAgeEstimator _displayFrameAgeEstimator = new HostDisplayFrameAgeEstimator();
        private readonly HostSteadyStateTelemetryTracker _steadyStateTelemetryTracker = new HostSteadyStateTelemetryTracker();
        private readonly StreamingRuntimePolicyService _runtimePolicy = new StreamingRuntimePolicyService();
        private readonly HostSessionStateMachine _sessionStateMachine = new HostSessionStateMachine();
        private readonly IHostStandbyLifecycleService _standbyLifecycleService;
        private readonly IHostDeviceRegistry _deviceRegistry;
        private readonly IHostSessionOrchestrator _sessionOrchestrator;
        private readonly IHostStateBroadcastService _stateBroadcastService;
        private readonly HostControlContext _controlContext;

        private SignalingServer _signalingServer;
        private UdpDiscoveryResponder _udpDiscoveryResponder;
        private WebRtcHostSession _webrtcSession;

        private RemoteHostSettings _settings;
        private string _activeClientId;
        private string _activeDeviceId;
        private string _activeSessionId;
        private int _activeSessionScreenWidth;
        private int _activeSessionScreenHeight;
        private string _pendingActiveControllerDisconnectClientId;
        private string _pendingActiveControllerDisconnectDeviceId;
        private DateTime _pendingActiveControllerDisconnectAtUtc = DateTime.MinValue;
        private int _standbyPort = DefaultStandbyPort;
        private double _lastHeartbeatSweepAt;
        private double _lastPingAt;
        private uint _pingCounter;
        private double _currentTickEditorTimeSeconds;
        private bool _pendingForcedSessionRestart;
        private string _pendingRestartDeviceId;
        private string _pendingRestartClientId;
        private string _pendingRestartReason;
        private DateTime _pendingRestartNotBeforeUtc = DateTime.MinValue;
        private bool _pendingDynamicVideoReconfigure;
        private string _pendingDynamicReconfigureDeviceId;
        private string _pendingDynamicReconfigureClientId;
        private int _pendingDynamicReconfigureScreenWidth;
        private int _pendingDynamicReconfigureScreenHeight;
        private int _pendingDynamicReconfigureBaselineScreenWidth;
        private int _pendingDynamicReconfigureBaselineScreenHeight;
        private string _pendingDynamicReconfigureReason;
        private DateTime _pendingDynamicReconfigureNotBeforeUtc = DateTime.MinValue;
        private bool _pendingDynamicReconfigureValidation;
        private string _pendingDynamicReconfigureValidationDeviceId;
        private string _pendingDynamicReconfigureValidationClientId;
        private int _pendingDynamicReconfigureValidationScreenWidth;
        private int _pendingDynamicReconfigureValidationScreenHeight;
        private string _pendingDynamicReconfigureValidationReason;
        private PendingDynamicReconfigureValidationPhase _pendingDynamicReconfigureValidationPhase = PendingDynamicReconfigureValidationPhase.None;
        private long _pendingDynamicReconfigureValidationBaselineDecodeTimestampMs;
        private long _pendingDynamicReconfigureValidationBaselineRenderTimestampMs;
        private ulong _pendingDynamicReconfigureValidationBaselineOutboundBytesSentTotal;
        private double _pendingDynamicReconfigureValidationBaselineOutboundBitrateKbps = double.NaN;
        private double _pendingDynamicReconfigureValidationBaselineOutboundFramesPerSecond = double.NaN;
        private int _pendingDynamicReconfigureValidationProbeSentCount;
        private int _pendingDynamicReconfigureValidationFreshEvidenceCount;
        private int _pendingDynamicReconfigureValidationSenderEvidenceCount;
        private DateTime _pendingDynamicReconfigureValidationStartedAtUtc = DateTime.MinValue;
        private DateTime _pendingDynamicReconfigureValidationLastProbeAtUtc = DateTime.MinValue;
        private readonly HashSet<string> _pendingDynamicReconfigureValidationProbeIds = new HashSet<string>(StringComparer.Ordinal);
        private DateTime _pendingDynamicReconfigureValidationDeadlineAtUtc = DateTime.MinValue;
        private long _latestClientDecodeTimestampMs;
        private long _latestClientRenderTimestampMs;
        private bool _pendingDeferredSessionStart;
        private string _pendingDeferredSessionStartDeviceId;
        private string _pendingDeferredSessionStartClientId;
        private DateTime _pendingDeferredSessionStartDeadlineAtUtc = DateTime.MinValue;
        private bool _pendingDeferredStopSession;
        private bool _pendingDeferredStopNotifyPeers;
        private string _pendingDeferredStopReason;
        private DateTime _sessionBootstrapStartedAtUtc = DateTime.MinValue;
        private bool _sessionBootstrapOfferRequestedLogged;
        private bool _sessionBootstrapOfferSentLogged;
        private bool _sessionBootstrapAnswerAppliedLogged;
        private bool _sessionBootstrapFirstFrameDecodedLogged;
        private bool _sessionBootstrapFirstFrameRenderedLogged;
        private bool _sessionBootstrapFirstFrameReadyLogged;

        private readonly IRemoteHostFaultSink _defaultFaultSink = new DefaultRemoteHostFaultSink();
        private IRemoteHostFaultSink _faultSink;

        public HostRuntimeState State { get; private set; } = HostRuntimeState.Stopped;
        public bool IsStandby => State == HostRuntimeState.Standby;

        public int ActiveStandbyPort
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _standbyPort > 0 ? _standbyPort : DefaultStandbyPort;
                }
            }
        }

        public IRemoteHostFaultSink FaultSink
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _faultSink ?? _defaultFaultSink;
                }
            }
            set
            {
                lock (_lifecycleGate)
                {
                    _faultSink = value ?? _defaultFaultSink;
                }
            }
        }

        public double OneSecondAveragePcToMobileLatencyMs
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _steadyStateTelemetryTracker.Current.ControlLatencyMs;
                }
            }
        }

        public double OneSecondAverageMobileDisplayFrameAgeMs
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _steadyStateTelemetryTracker.Current.DisplayFrameAgeMs;
                }
            }
        }

        public double MobileDownloadKbps
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _steadyStateTelemetryTracker.Current.SenderBitrateKbps;
                }
            }
        }

        public double MobileDownloadFps
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _steadyStateTelemetryTracker.Current.SenderFps;
                }
            }
        }

        public SteadyStateTelemetrySnapshot CurrentSteadyStateTelemetry
        {
            get
            {
                lock (_lifecycleGate)
                {
                    return _steadyStateTelemetryTracker.Current;
                }
            }
        }

        public event Action StateChanged;
        public event Action DevicesChanged;
        public event Action<string> LogEmitted;
        public event Action<string> StreamingStatusEmitted;
        public event Action<RemoteHostFault> FaultOccurred;

        public RemoteHostService()
        {
            _standbyLifecycleService = new HostStandbyLifecycleService(
                () =>
                {
                    lock (_lifecycleGate)
                    {
                        return _standbyPort > 0 ? _standbyPort : DefaultStandbyPort;
                    }
                },
                StartStandbyCore,
                StopStandbyCore,
                RefreshDiscoveryCore);
            _deviceRegistry = new HostDeviceRegistry(
                GetDiscoveredDevicesCore,
                GetDeviceConnectionsCore,
                OnClientConnected,
                OnClientDisconnected,
                HandleHello,
                PruneDisconnectedDevices);
            _sessionOrchestrator = new HostSessionOrchestrator(
                TryStartSessionCore,
                TryStartSessionCore,
                TryStartSessionCore,
                StopSessionCore,
                TickApplyRuntimeInputAndPolicyStage,
                TickWebRtcStage,
                ExecuteInputUpdateStage,
                TickDisconnectGraceStage,
                ProcessDeferredLifecycleActions);
            _stateBroadcastService = new HostStateBroadcastService(
                BuildHostStateControlMessage,
                TrySendHostStateToClient,
                TryBroadcastHostState);
            _controlContext = new HostControlContext(
                _deviceRegistry.HandleHello,
                HandleHeartbeat,
                HandleClientDisconnect,
                HandlePing,
                HandlePong,
                HandleAnswer,
                HandleIceCandidate,
                HandleTelemetryEvent,
                HandleStopSessionControlMessage);

            _controlMessageRouter.Register(new HelloControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new HeartbeatControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new ClientDisconnectControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new PingControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new PongControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new AnswerControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new IceCandidateControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new TelemetryEventControlMessageHandler(_controlContext));
            _controlMessageRouter.Register(new StopSessionControlMessageHandler(_controlContext));

            _tickStages.Add(new DelegateHostTickStage("runtime_input_policy", _sessionOrchestrator.TickApplyRuntimeInputAndPolicy));
            _tickStages.Add(new DelegateHostTickStage("webrtc_tick", _sessionOrchestrator.TickWebRtc));
            _tickStages.Add(new DelegateHostTickStage("input_update", TickInputUpdateStage));
            _tickStages.Add(new DelegateHostTickStage("disconnect_grace", _sessionOrchestrator.TickDisconnectGrace));
            _tickStages.Add(new DelegateHostTickStage("heartbeat_sweep", TickHeartbeatAndPingStage));
        }

        public void StartStandby(RemoteHostSettings settings)
        {
            _standbyLifecycleService.StartStandby(settings);
        }

        public void StopStandby()
        {
            _standbyLifecycleService.StopStandby();
        }

        public IReadOnlyList<RemoteDeviceInfo> GetDiscoveredDevices()
        {
            return _deviceRegistry.GetDiscoveredDevices();
        }

        public IReadOnlyList<RemoteDeviceInfo> GetDeviceConnections(string deviceId)
        {
            return _deviceRegistry.GetDeviceConnections(deviceId);
        }

        public void RefreshDiscovery()
        {
            _standbyLifecycleService.RefreshDiscovery();
        }

        public bool TryStartSession(string deviceId)
        {
            return _sessionOrchestrator.TryStartSession(deviceId);
        }

        public bool TryStartSession(string deviceId, string preferredClientId)
        {
            return _sessionOrchestrator.TryStartSession(deviceId, preferredClientId);
        }

        public void StopSession()
        {
            _sessionOrchestrator.StopSession();
        }

        public void Tick(double editorTimeSeconds)
        {
            TickCore(editorTimeSeconds);
        }

        public void FlushPendingInput()
        {
            FlushPendingInputCore();
        }

        public void Dispose()
        {
            StopStandby();
        }
    }
}
