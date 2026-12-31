using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow : EditorWindow
    {
        private static readonly string[] TabLabels = { "Dashboard", "Devices", "Settings", "Build", "Profiler", "Logs" };
        private const double BusyRepaintIntervalSec = 0.10d;
        private const double IdleRepaintIntervalSec = 0.50d;
        private const float MinWindowWidth = 980f;
        private const float MinWindowHeight = 760f;

        private SerializedObject _serializedSettings;
        private SerializedObject _serializedBuildSettings;
        private readonly RemoteControlWindowController _controller = new RemoteControlWindowController();
        private readonly List<Button> _tabButtons = new List<Button>(6);

        private VisualElement _windowRoot;
        private VisualElement _tabContentRoot;
        private RemoteControlWindowLayoutMode _layoutMode;
        private double _lastUiRepaintAt;
        private bool _showSettingsAdvanced;
        private bool _showBuildDiagnostics;
        private bool _suppressSettingsCallbacks;

        [MenuItem("Window/Remote Control/Host")]
        public static void ShowWindow()
        {
            var window = GetWindow<RemoteControlWindow>("Remote Control");
            window.minSize = new Vector2(MinWindowWidth, MinWindowHeight);
        }

        private RemoteControlWindowTab ActiveTab
        {
            get
            {
                var clamped = Mathf.Clamp(_controller.SelectedTab, 0, TabLabels.Length - 1);
                return (RemoteControlWindowTab)clamped;
            }
            set => _controller.SelectedTab = (int)value;
        }

        private void OnEnable()
        {
            minSize = new Vector2(MinWindowWidth, MinWindowHeight);
            _serializedSettings = new SerializedObject(RemoteHostEditorBootstrap.Settings);
            _serializedBuildSettings = new SerializedObject(RemoteHostEditorBootstrap.BuildSettings);
            _controller.Attach(RemoteHostEditorBootstrap.Host);
            InvalidateBuildDiagnostics();

            if (rootVisualElement != null && rootVisualElement.childCount == 0)
            {
                BuildUi();
            }
        }

        private void CreateGUI()
        {
            BuildUi();
        }

        private void OnDisable()
        {
            _controller.Detach();
        }

        private void OnInspectorUpdate()
        {
            var profilerActive = IsProfilerCollectionActive();
            _controller.FlushPendingLogs(shouldTrackProfiler: profilerActive);
            if (profilerActive)
            {
                _controller.CollectProfilerSample(RemoteHostEditorBootstrap.Host);
            }

            var now = EditorApplication.timeSinceStartup;
            var interval = AndroidCompanionBuildTools.IsDependencyDownloadInProgress()
                ? BusyRepaintIntervalSec
                : IdleRepaintIntervalSec;
            var requestedByEvent = _controller.ConsumePendingRepaint();
            if (!requestedByEvent && now - _lastUiRepaintAt < interval)
            {
                return;
            }

            _lastUiRepaintAt = now;
            RefreshUi();
            Repaint();
        }

        private void BuildUi()
        {
            if (rootVisualElement == null)
            {
                return;
            }

            EnsureSerializedSettings();
            EnsureBuildSerializedSettings();

            _layoutMode = RemoteControlWindowLayoutPolicy.Evaluate(position.width, position.height);
            rootVisualElement.Clear();
            _tabButtons.Clear();

            _windowRoot = RemoteControlWindowChrome.CreateRoot();
            _windowRoot.RegisterCallback<GeometryChangedEvent>(OnWindowGeometryChanged);
            rootVisualElement.Add(_windowRoot);

            BuildHeaderChrome(_windowRoot);
            BuildTabStrip(_windowRoot);

            _tabContentRoot = new ScrollView
            {
                style =
                {
                    flexGrow = 1f,
                    flexShrink = 1f,
                },
            };
            _windowRoot.Add(_tabContentRoot);

            RefreshUi(rebuildTab: true);
        }

        private void BuildTabStrip(VisualElement parent)
        {
            var strip = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    marginBottom = 10f,
                },
            };

            for (var i = 0; i < TabLabels.Length; i++)
            {
                var index = i;
                var button = RemoteControlWindowChrome.CreateTabButton(TabLabels[i], () =>
                {
                    ActiveTab = (RemoteControlWindowTab)index;
                    RenderActiveTab();
                    RefreshTabSelection();
                });
                _tabButtons.Add(button);
                strip.Add(button);
            }

            parent.Add(strip);
        }

        private void RefreshTabSelection()
        {
            var active = (int)ActiveTab;
            for (var i = 0; i < _tabButtons.Count; i++)
            {
                RemoteControlWindowChrome.SetTabButtonSelected(_tabButtons[i], i == active);
            }
        }

        private void RefreshUi(bool rebuildTab = false)
        {
            if (_windowRoot == null || _tabContentRoot == null)
            {
                BuildUi();
                return;
            }

            var viewState = BuildViewState();
            RefreshHeaderChrome(viewState);
            RefreshTabSelection();

            if (rebuildTab)
            {
                RenderActiveTab();
                return;
            }

            RefreshActiveTab(viewState);
        }

        private void RenderActiveTab()
        {
            if (_tabContentRoot == null)
            {
                return;
            }

            _tabContentRoot.Clear();
            switch (ActiveTab)
            {
                case RemoteControlWindowTab.Dashboard:
                    BuildDashboardTab(_tabContentRoot);
                    break;
                case RemoteControlWindowTab.Devices:
                    BuildDevicesTab(_tabContentRoot);
                    break;
                case RemoteControlWindowTab.Settings:
                    BuildSettingsTab(_tabContentRoot);
                    break;
                case RemoteControlWindowTab.Build:
                    BuildBuildTab(_tabContentRoot);
                    break;
                case RemoteControlWindowTab.Profiler:
                    BuildProfilerTab(_tabContentRoot);
                    break;
                case RemoteControlWindowTab.Logs:
                    BuildLogsTab(_tabContentRoot);
                    break;
            }

            RefreshActiveTab(BuildViewState());
        }

        private void RefreshActiveTab(RemoteControlWindowViewState viewState)
        {
            switch (ActiveTab)
            {
                case RemoteControlWindowTab.Dashboard:
                    RefreshDashboardTab(viewState);
                    break;
                case RemoteControlWindowTab.Devices:
                    RefreshDevicesTab(viewState);
                    break;
                case RemoteControlWindowTab.Settings:
                    RefreshSettingsTab(viewState);
                    break;
                case RemoteControlWindowTab.Build:
                    RefreshBuildTab(viewState);
                    break;
                case RemoteControlWindowTab.Profiler:
                    RefreshProfilerTab(viewState);
                    break;
                case RemoteControlWindowTab.Logs:
                    RefreshLogsTab(viewState);
                    break;
            }
        }

        private RemoteControlWindowViewState BuildViewState()
        {
            var host = RemoteHostEditorBootstrap.Host;
            var diagnostics = GetBuildDiagnostics(includeAdbProbe: false);
            var selectedDeviceId = _controller.SelectedDeviceId;
            var selectedConnected = false;
            if (!string.IsNullOrWhiteSpace(selectedDeviceId))
            {
                var routes = host.GetDeviceConnections(selectedDeviceId);
                for (var i = 0; i < routes.Count; i++)
                {
                    if (routes[i] != null && routes[i].connected)
                    {
                        selectedConnected = true;
                        break;
                    }
                }
            }

            var devices = host.GetDiscoveredDevices();
            var connectedCount = 0;
            for (var i = 0; i < devices.Count; i++)
            {
                if (devices[i] != null && devices[i].connected)
                {
                    connectedCount++;
                }
            }

            var sessionSummary = host.State == HostRuntimeState.Streaming
                ? (EditorApplication.isPlaying ? "Streaming live" : "Streaming while editor is not in Play mode")
                : (EditorApplication.isPlaying ? "Ready to start session" : "Enter Play mode to stream");
            var sessionTone = host.State == HostRuntimeState.Streaming
                ? UiStatusTone.Running
                : (EditorApplication.isPlaying ? UiStatusTone.Success : UiStatusTone.Neutral);

            var buildReadinessSummary = ResolveBuildReadinessSummary(diagnostics);
            var buildTone = ResolveBuildReadinessTone(diagnostics);

            return new RemoteControlWindowViewState
            {
                LayoutMode = _layoutMode,
                HostState = host.State,
                SessionSummary = sessionSummary,
                SessionTone = sessionTone,
                SelectedDeviceId = string.IsNullOrWhiteSpace(selectedDeviceId) ? "-" : selectedDeviceId,
                ConnectedDeviceSummary = $"{connectedCount}/{devices.Count} connected",
                HasConnectedDevice = connectedCount > 0,
                SelectedDeviceConnected = selectedConnected,
                BuildReadinessSummary = buildReadinessSummary,
                BuildReadinessTone = buildTone,
                StreamingPresetSummary = DescribeStreamingPreset(RemoteHostEditorBootstrap.Settings),
                BuildOutputPath = diagnostics.ApkOutputPath,
                WarningSummary = ResolveWarningSummary(diagnostics),
                IsPlaying = EditorApplication.isPlaying,
                CanStartSelectedSession = IsSessionStartAvailable(
                    host.State,
                    EditorApplication.isPlaying,
                    selectedDeviceId,
                    selectedConnected),
                BuildDiagnostics = diagnostics,
            };
        }

        private static bool IsSessionStartAvailable(
            HostRuntimeState hostState,
            bool isPlaying,
            string selectedDeviceId,
            bool selectedConnected)
        {
            return hostState == HostRuntimeState.Standby &&
                   isPlaying &&
                   !string.IsNullOrWhiteSpace(selectedDeviceId) &&
                   selectedConnected;
        }

        private static string ResolveWarningSummary(AndroidBuildDiagnosticsModel diagnostics)
        {
            if (diagnostics.OperationInProgress)
            {
                return $"Build tools busy: {diagnostics.ActiveOperation}";
            }

            if (!diagnostics.CanRunCurrentBuild && diagnostics.CanRunInstalledApp)
            {
                return $"Installed app launch only: {diagnostics.RunCurrentBuildReason}";
            }

            if (!diagnostics.CanBuild)
            {
                return diagnostics.BuildReason;
            }

            if (!diagnostics.CanInstall)
            {
                return diagnostics.InstallReason;
            }

            if (!string.IsNullOrWhiteSpace(diagnostics.CompatibilityAdvisory))
            {
                return diagnostics.CompatibilityAdvisory;
            }

            if (!diagnostics.CanRun)
            {
                return diagnostics.RunReason;
            }

            return "No blocking issue detected.";
        }

        private static string ResolveBuildReadinessSummary(AndroidBuildDiagnosticsModel diagnostics)
        {
            if (diagnostics.CanRunCurrentBuild)
            {
                return "Ready for Build -> Install -> Run";
            }

            if (diagnostics.CanRunInstalledApp)
            {
                return diagnostics.CanBuild
                    ? "Installed app can launch; install current build first"
                    : "Installed app can launch; build path needs setup";
            }

            if (diagnostics.CanBuild)
            {
                return "Build ready, device/run path needs setup";
            }

            return $"Blocked: {diagnostics.BuildReason}";
        }

        private static UiStatusTone ResolveBuildReadinessTone(AndroidBuildDiagnosticsModel diagnostics)
        {
            if (diagnostics.CanRunCurrentBuild)
            {
                return UiStatusTone.Success;
            }

            if (diagnostics.CanRunInstalledApp || diagnostics.CanBuild)
            {
                return UiStatusTone.Running;
            }

            return UiStatusTone.Failure;
        }

        private static string DescribeStreamingPreset(RemoteHostSettings settings)
        {
            if (settings == null)
            {
                return "-";
            }

            if (settings.qualityMode == VideoQualityMode.Manual)
            {
                return $"Manual {settings.targetFrameRate} fps";
            }

            return $"{settings.autoQualityProfile} / {settings.targetFrameRate} fps";
        }

        private void OnWindowGeometryChanged(GeometryChangedEvent evt)
        {
            var nextMode = RemoteControlWindowLayoutPolicy.Evaluate(evt.newRect.width, evt.newRect.height);
            if (nextMode == _layoutMode)
            {
                return;
            }

            _layoutMode = nextMode;
            BuildUi();
        }

        private bool IsProfilerCollectionActive()
        {
            return _controller.IsProfilerCollectionActive((int)RemoteControlWindowTab.Profiler, RemoteHostEditorBootstrap.Host);
        }

        private void EnsureSerializedSettings()
        {
            if (_serializedSettings == null)
            {
                _serializedSettings = new SerializedObject(RemoteHostEditorBootstrap.Settings);
            }
        }

        private SerializedProperty FindProperty(string name)
        {
            return _serializedSettings.FindProperty(name);
        }

        private void EnsureBuildSerializedSettings()
        {
            if (_serializedBuildSettings == null)
            {
                _serializedBuildSettings = new SerializedObject(RemoteHostEditorBootstrap.BuildSettings);
            }
        }

        private SerializedProperty FindBuildProperty(string name)
        {
            return _serializedBuildSettings.FindProperty(name);
        }

        private static void SetInteractiveButtonEnabled(Button button, bool enabled)
        {
            if (button == null)
            {
                return;
            }

            button.SetEnabled(enabled);
            RemoteControlWindowChrome.RefreshInteractiveButton(button);
        }
    }
}
