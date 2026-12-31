using System.Collections.Generic;
using System.Threading;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindowController
    {
        private const int MaxPendingLogs = 512;
        private const int MaxLogs = 300;
        private const double ProfilerHistorySeconds = 300d;
        private const int MaxProfilerSamples = 4096;
        private const int MaxProfilerEvents = 512;
        private const double ProfilerSampleIntervalSec = 0.10d;

        private RemoteHostService _host;
        private int _pendingRepaint;
        private readonly object _pendingLogGate = new object();
        private readonly Queue<RemoteControlWindow.PendingLogEntry> _pendingLogs = new Queue<RemoteControlWindow.PendingLogEntry>();
        private readonly List<string> _logs = new List<string>();
        private readonly List<RemoteControlWindow.ProfilerSample> _profilerSamples = new List<RemoteControlWindow.ProfilerSample>(1024);
        private readonly List<RemoteControlWindow.ProfilerEvent> _profilerEvents = new List<RemoteControlWindow.ProfilerEvent>(256);
        private readonly List<RemoteControlWindow.DecodeJitterSample> _decodeJitterSamples = new List<RemoteControlWindow.DecodeJitterSample>(128);
        private readonly List<RemoteControlWindow.ProfilerSample> _profilerWindowCache = new List<RemoteControlWindow.ProfilerSample>(512);
        private readonly List<string> _profilerHintBuffer = new List<string>(8);
        private SteadyStateTelemetrySnapshot _latestSteadyStateTelemetry = SteadyStateTelemetrySnapshot.Empty;
        private double _lastProfilerSampleAt;
        private int _lastObservedDecodeJitterSpikeCount;
        private int _hostGcEventCount;
        private int _lastHostGcGen0Count = -1;
        private int _lastHostGcGen1Count = -1;
        private int _lastHostGcGen2Count = -1;
        private int _videoKeyframeStatsEventCount;
        private int _videoPliDeltaTotal;
        private int _videoFirDeltaTotal;
        private int _videoParamErrorCount;
        private int _captureFallbackCount;
        private int _webrtcTimeoutCount;
        private int _peerDisconnectCount;

        public int SelectedTab { get; set; }
        public string DeviceFilter { get; set; } = string.Empty;
        public bool AutoScrollLogs { get; set; } = true;
        public int ProfilerWindowSeconds { get; set; } = 45;
        public bool ProfilerAutoScale { get; set; } = true;
        public IReadOnlyList<string> Logs => _logs;
        internal IReadOnlyList<RemoteControlWindow.ProfilerSample> ProfilerWindowCache => _profilerWindowCache;
        internal IReadOnlyList<RemoteControlWindow.ProfilerEvent> ProfilerEvents => _profilerEvents;
        internal IReadOnlyList<RemoteControlWindow.DecodeJitterSample> DecodeJitterSamples => _decodeJitterSamples;
        internal SteadyStateTelemetrySnapshot LatestSteadyStateTelemetry => _latestSteadyStateTelemetry;
        public int LastConfiguredVideoFps => _latestSteadyStateTelemetry.ConfiguredVideoFps;
        public double LastConfiguredMinBitrateKbps => _latestSteadyStateTelemetry.ConfiguredMinBitrateKbps;
        public double LastConfiguredMaxBitrateKbps => _latestSteadyStateTelemetry.ConfiguredMaxBitrateKbps;
        public int LastGraphicsSyncTimeoutMs => _latestSteadyStateTelemetry.GraphicsSyncTimeoutMs;
        public int DecodeJitterSpikeCount => _latestSteadyStateTelemetry.DecodeJitter.SpikeCount;
        public double LastDecodeJitterDeltaMs => _latestSteadyStateTelemetry.DecodeJitter.LastDeltaMs;
        public double LastDecodeJitterAvgMs => _latestSteadyStateTelemetry.DecodeJitter.LastAvgMs;
        public double LastDecodeJitterThresholdMs => _latestSteadyStateTelemetry.DecodeJitter.LastThresholdMs;
        public int LastDecodeJitterBurstCount => _latestSteadyStateTelemetry.DecodeJitter.LastBurstCount;
        public int LastDecodeFramesSinceJitterSpike => _latestSteadyStateTelemetry.DecodeJitter.LastFramesSinceSpike;
        public int MobileGcStepOnJitterCount => _latestSteadyStateTelemetry.DecodeJitter.MobileGcStepOnJitterCount;
        public string LastDecodeJitterMode => string.IsNullOrWhiteSpace(_latestSteadyStateTelemetry.DecodeJitter.LastMode)
            ? "-"
            : _latestSteadyStateTelemetry.DecodeJitter.LastMode;
        public int HostGcEventCount => _hostGcEventCount;
        public int VideoKeyframeStatsEventCount => _videoKeyframeStatsEventCount;
        public int VideoPliDeltaTotal => _videoPliDeltaTotal;
        public int VideoFirDeltaTotal => _videoFirDeltaTotal;
        public int VideoParamErrorCount => _videoParamErrorCount;
        public int CaptureFallbackCount => _captureFallbackCount;
        public int WebRtcTimeoutCount => _webrtcTimeoutCount;
        public int PeerDisconnectCount => _peerDisconnectCount;
        public string SelectedDeviceId
        {
            get => RemoteHostEditorBootstrap.SelectedDeviceId;
            set => RemoteHostEditorBootstrap.SelectedDeviceId = value;
        }

        public void Attach(RemoteHostService host)
        {
            if (ReferenceEquals(_host, host))
            {
                return;
            }

            Detach();
            _host = host;

            if (_host == null)
            {
                return;
            }

            _latestSteadyStateTelemetry = _host.CurrentSteadyStateTelemetry;
            _lastObservedDecodeJitterSpikeCount = _latestSteadyStateTelemetry.DecodeJitter.SpikeCount;
            _host.StateChanged += OnHostStateChanged;
            _host.DevicesChanged += OnHostDevicesChanged;
            _host.LogEmitted += OnHostLogEmitted;
            _host.StreamingStatusEmitted += OnHostStreamingStatusEmitted;
            RemoteHostEditorBootstrap.BootstrapLogEmitted += OnBootstrapLogEmitted;
        }

        public void Detach()
        {
            if (_host != null)
            {
                _host.StateChanged -= OnHostStateChanged;
                _host.DevicesChanged -= OnHostDevicesChanged;
                _host.LogEmitted -= OnHostLogEmitted;
                _host.StreamingStatusEmitted -= OnHostStreamingStatusEmitted;
                RemoteHostEditorBootstrap.BootstrapLogEmitted -= OnBootstrapLogEmitted;
            }

            _host = null;
            _latestSteadyStateTelemetry = SteadyStateTelemetrySnapshot.Empty;
            _lastObservedDecodeJitterSpikeCount = 0;
            Interlocked.Exchange(ref _pendingRepaint, 0);
        }

        public void RequestRepaint()
        {
            Interlocked.Exchange(ref _pendingRepaint, 1);
        }

        public bool ConsumePendingRepaint()
        {
            return Interlocked.Exchange(ref _pendingRepaint, 0) == 1;
        }

        public bool IsProfilerCollectionActive(int profilerTabIndex, RemoteHostService host)
        {
            return SelectedTab == profilerTabIndex &&
                   host != null &&
                   host.State == HostRuntimeState.Streaming;
        }

        public string GetPreferredRouteClientId(string deviceId)
        {
            return RemoteHostEditorBootstrap.GetPreferredRouteClientId(deviceId);
        }

        public void SetPreferredRouteClientId(string deviceId, string clientId)
        {
            RemoteHostEditorBootstrap.SetPreferredRouteClientId(deviceId, clientId);
        }

        private void OnHostStateChanged()
        {
            RequestRepaint();
        }

        private void OnHostDevicesChanged()
        {
            RequestRepaint();
        }
    }
}
