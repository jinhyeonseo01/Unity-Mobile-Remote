# Unity Remote Control 코드베이스 기능/파일 맵

이 문서는 `com.clerin.unity.remotecontrol` 패키지의 코드가 커졌을 때
빠르게 "어떤 기능이 어디 파일에 있는지" 찾기 위한 유지보수용 인덱스다.

`CompanionApps~` 경로는 Unity import 대상이 아닌 외부 companion app 작업공간을 뜻한다.
즉 `Runtime`, `Editor`, `Tests` 는 Unity 패키지 코드 경계이고, `CompanionApps~` 는 Android/iOS companion workspace 경계다.

추가 구조 규칙:
- `Editor/GameView`, `Editor/Settings`, `Editor/UI/Window` 로 editor helper/UI/persistence 경계를 나눈다.
- `Runtime/Input/Protocol`, `Runtime/Input/Routing`, `Runtime/Input/Injectors` 로 입력 계약/큐 정책/주입기를 나눈다.
- `Runtime/WebRTC/HostSession`, `Runtime/WebRTC/Utilities` 로 WebRTC 세션/캡처와 보조 유틸 경계를 나눈다.
- `Tests/EditMode/*`, `Tests/PlayMode/*` 는 도메인별 하위 폴더로 분리한다.

## 1. 아키텍처 개요

`Unity Editor(Host)` + `Android Companion(Client)` + `iOS Skeleton` 3축 구조.

1. Editor 부팅 시 bootstrap 초기화(standby는 수동 시작).
2. Android 앱이 UDP host-find + TCP(JSON line)로 Host에 등록.
3. Editor에서 대상 디바이스 선택 후 Play 중 세션 시작.
4. WebRTC로 영상 송출, DataChannel로 입력/센서 수신.
5. Unity Input System에 터치/센서 이벤트 주입.

## 2. 기능 단위별 코드 맵

### 2.1 Host 수명주기/상태 관리

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| 런타임 싱글턴 진입점 | `Runtime/Host/RemoteHostRuntime.cs` | `RemoteHostRuntime.Instance`, `FlushPendingInput()`, `Tick(double)` |
| Host 서비스 인터페이스 | `Runtime/Host/Interfaces.cs` | `IRemoteHostService`, `IInputInjectionService`, `IHostStandbyLifecycleService`, `IHostDeviceRegistry`, `IHostSessionOrchestrator`, `IHostStateBroadcastService` |
| Host facade/root shell | `Runtime/Host/RemoteHostService.cs` | facade: `StartStandby`, `GetDiscoveredDevices`, `GetDeviceConnections`, `TryStartSession(deviceId, preferredClientId)`, `StopSession`, `FlushPendingInput`, `Tick` |
| Host lifecycle partial | `Runtime/Host/RemoteHostService.Lifecycle.cs` | `StartStandbyCore`, `StopStandbyCore`, `RefreshDiscoveryCore`, discovery payload/port helper |
| Host tick partial | `Runtime/Host/RemoteHostService.Tick.cs` | `FlushPendingInputCore`, `TickCore`, heartbeat/ping sweep, latency snapshot, disconnect grace |
| Host device registry partial | `Runtime/Host/RemoteHostService.Devices.cs` | `GetDiscoveredDevicesCore`, `GetDeviceConnectionsCore`, `ResolvePreferredSessionDevice`, session-start readiness gate |
| Host readiness snapshot partial | `Runtime/Host/RemoteHostService.Devices.Readiness.cs` | `SelectedRouteReadiness`, any-authenticated-route count, shared readiness snapshot for host/editor bootstrap |
| Host device hello partial | `Runtime/Host/RemoteHostService.Devices.Hello.cs` | authenticated route log, `HandleHello`, settled hello baseline + display-change restart/grace, hello-authoritative device upsert |
| Host device route policy partial | `Runtime/Host/RemoteHostService.Devices.Routes.cs` | disconnected/superseded route prune, preferred route ordering, connection path inference |
| Host control partial | `Runtime/Host/RemoteHostService.Control.cs` | `OnControlMessageReceived`, `HandleAnswer`, `HandleIceCandidate`, `HandleTelemetryEvent`, route rebind, pong -> control latency/display frame age update |
| Host session partial | `Runtime/Host/RemoteHostService.Session.cs` | `TryStartSessionCore`, fresh-hello deferred start, WebRTC callback bridge, typed WebRTC status routing |
| Host WebRTC status classifier | `Runtime/Host/HostWebRtcStatusSignal.cs` | `HostWebRtcStatusSignal`, `HostWebRtcStatusClassifier`, raw WebRTC status -> typed bootstrap/recovery routing seam |
| Host session recovery partial | `Runtime/Host/RemoteHostService.Session.Recovery.cs` | display-change restart coalescing, deferred restart/stop lifecycle, dynamic reconfigure recovery/validation |
| Host session cleanup partial | `Runtime/Host/RemoteHostService.Session.Cleanup.cs` | `StopSessionInternal`, pending session recovery cleanup, dynamic reconfigure cleanup helpers, safety cleanup log |
| Host session milestones partial | `Runtime/Host/RemoteHostService.Session.Milestones.cs` | session bootstrap milestone reset/clear/log helpers |
| Host state/fault partial | `Runtime/Host/RemoteHostService.State.cs` | `BuildHostStateControlMessage`, shared `BuildPingControlMessage`, `TransitionTo`, `ForceResetHostStateAfterFault`, `ReportFault` |
| Host 내부 service/context/handler | `Runtime/Host/HostRuntimeServices.cs` | `HostStandbyLifecycleService`, `HostDeviceRegistry`, `HostSessionOrchestrator`, `HostStateBroadcastService`, `HostControlContext`, typed control handlers |
| Tick stage 파이프라인 | `Runtime/Host/Pipeline/HostTickPipeline.cs` | `HostTickPipeline`, `DelegateHostTickStage` |
| Control 라우팅 | `Runtime/Host/Control/ControlMessageRouter.cs` | `ControlMessageRouter`, `DelegateHostControlMessageHandler` |
| 세션 route/display 판단 | `Runtime/Host/Session/SessionRouteCoordinator.cs` | fresh-hello start gate, `ShouldRestartForDisplayChange`, `ResolveDisplayChangeBaseline` |
| 레이턴시 추정 | `Runtime/Host/Telemetry/HostLatencyEstimator.cs` | `TrackPendingPing`, `TryRecordPong`, `TryTranslateClientTimestampToHostClock`, `AverageLatencyMs` |
| display frame age 추정 | `Runtime/Host/Telemetry/HostDisplayFrameAgeEstimator.cs` | correlated host frame timestamp + translated client render timestamp rolling average |
| steady-state telemetry tracker | `Runtime/Telemetry/HostSteadyStateTelemetryTracker.cs` | host-owned summary for control latency/display age/sender throughput/configured video params/graphics-sync/decode jitter |
| steady-state telemetry model | `Runtime/Telemetry/SteadyStateTelemetrySnapshot.cs` | `SteadyStateTelemetrySnapshot`, `SteadyStateDecodeJitterSummary` |
| status payload parsing util | `Runtime/Telemetry/RemoteControlStatusParsing.cs` | `TryParseNamedDouble`, `TryParseNamedDeltaInt`, `TryParseNamedString`, `TryParseSuffixInt` |
| 스트리밍 런타임 정책 | `Runtime/Host/Policy/StreamingRuntimePolicyService.cs` | `Apply`, `EnsureActive`, `Restore` |
| 단일 제어권 lease | `Runtime/Host/ControlLeaseState.cs` | `Acquire`, `Release`, `ReleaseAll` |
| 디바이스 메타 모델 | `Runtime/Host/RemoteDeviceInfo.cs` | `RemoteDeviceInfo`, hello freshness/connect timestamps, `Clone()` |
| 호스트 설정 자산 | `Runtime/Host/RemoteHostSettings.cs` | `RemoteHostSettings`, `VideoResolutionMode`, `VideoAutoQuality`, `HostRuntimeState` |
| Editor Android build 설정 자산 | `Editor/RemoteControlEditorBuildSettings.cs` | `RemoteControlEditorBuildSettings` |

### 2.2 Find/Found

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| UDP host-find 응답 서버 | `Runtime/Discovery/UdpDiscoveryResponder.cs` | `Start`, `Stop`, `ReceiveLoopAsync` |
| Host find 응답 스키마 | `Runtime/Host/RemoteHostService.cs` | `HostDiscoveryResponse`, `BuildDiscoverJson()` |
| Android host-find 클라이언트 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/net/DiscoveryClient.kt` | `discover(...)` |

### 2.3 Control Signaling (TCP JSON line)

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| 서버 facade / listener shell | `Runtime/Signaling/SignalingServer.cs` | public facade: `Start`, `Stop`, `SendAsync`, `BroadcastAsync`, `DisconnectAsync`, accept loop + `HandleClientAsync` shell |
| signaling pending-auth 경계 | `Runtime/Signaling/SignalingServer.PendingAuth.cs` | pending socket 생성, first-frame validation, `pending_hello_timeout`, `invalid_first_frame`, `hello` -> authenticated 승격 |
| signaling authenticated transport 경계 | `Runtime/Signaling/SignalingServer.AuthenticatedTransport.cs` | authenticated-only `SendSerializedFrame`, `host_state` ack send |
| signaling connection lifecycle 경계 | `Runtime/Signaling/SignalingServer.ConnectionLifecycle.cs` | explicit connection state enum, authenticated/pending close, event notify, socket liveness |
| Unity측 JSON DTO | `Runtime/Signaling/ControlMessage.cs` | `ControlMessage`, `ToJson`, `TryFromJson`, optional host video-frame correlation sideband |
| Android측 JSON DTO | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/ControlMessage.kt` | `ControlMessage`, `HostDiscoveryResponse`, optional host video-frame correlation sideband |
| Android TCP 세션 클라이언트 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/net/SessionClient.kt` | `connect`, `send`, `close`, `shutdown` |

### 2.4 WebRTC 영상/입력 전송

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| Unity Host Peer shell | `Runtime/WebRTC/HostSession/WebRtcHostSession.cs` | public session contract: `Start`, `ApplyRemoteSdp`, `AddRemoteIceCandidate`, `Tick`, `Stop`, latest video-frame correlation snapshot getter |
| WebRTC negotiation partial | `Runtime/WebRTC/HostSession/WebRtcHostSession.Negotiation.cs` | peer setup, offer lifecycle, SDP/ICE apply, camera attach retry |
| 영상 캡처 shell | `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.cs` | final-frame-only capture shell, graphics sync timeout, staged dynamic reconfigure shared state |
| 영상 프레임 복사 partial | `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.FrameCopy.cs` | end-of-frame copy, capture correlation snapshot update, staged first-copy validation, `ReplaceTrack`-based dynamic reconfigure |
| 영상 lifecycle partial | `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.Lifecycle.cs` | final-frame capture release/teardown helper |
| 영상 인코딩/codec policy partial | `Runtime/WebRTC/HostSession/WebRtcHostSession.VideoPolicy.cs` | `ResolveResolution`, `ApplyVideoSenderProfile`, `ApplyVideoCodecPreference` |
| 입력 DataChannel partial | `Runtime/WebRTC/HostSession/WebRtcHostSession.Input.cs` | `CreateInputDataChannels`, `AttachInputChannel`, `CloseAndDisposeInputChannel` |
| sender stats partial | `Runtime/WebRTC/HostSession/WebRtcHostSession.Stats.cs` | bitrate/fps/keyframe counter snapshot, sender stats reset |
| WebRTC stats reader | `Runtime/WebRTC/Utilities/WebRtcStatsValueReader.cs` | typed stats extraction helper |
| video sender profile resolver | `Runtime/WebRTC/Utilities/WebRtcVideoSenderProfileResolver.cs` | bitrate/framerate/profile resolution helper |
| Android WebRTC facade | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcClient.kt` | `start`, `applyRemoteOfferAndCreateAnswer`, `sendInputBinary`, adaptive buffer evidence/effective-buffer callback orchestration |
| Android peer/factory/SDP/ICE | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcPeerConnectionFacade.kt` | async worker bootstrap + `start`, `applyRemoteOfferAndCreateAnswer`, `addRemoteIceCandidate`, `close` |
| Android effective video buffer state | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcEffectiveVideoBufferController.kt` | requested/effective/decode-only/fallback state + adaptive policy application |
| Android buffered playout scheduler | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcBufferedPlayoutScheduler.kt` | buffered frame lifetime, queue/drain timing, rebuffer/catch-up scheduling |
| Android remote frame timestamp observer | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRemoteFrameTimestampObserver.kt` | probe arm/reset + decode/render timestamp event rules |
| Android renderer layout controller | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRendererLayoutController.kt` | fullscreen FIT/FILL settle + delayed reapply + renderer scaling/hardware-scaler application |
| Android remote video playout shell | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRemoteVideoPlayoutController.kt` | renderer shell, helper wiring, sink rebind/status emission |
| Android adaptive buffer policy | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcAdaptiveBufferPolicy.kt` | bounded hysteresis buffer-step policy from jitter/freeze/queue evidence |
| Android network stats probe | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcNetworkStatsProbe.kt` | `onFrameDecoded`, `noteHostPingReceived`, `getStats` snapshot/RTT/download 계산 + adaptive evidence feed |

### 2.5 Input Binary Protocol + Unity Input System 주입

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| 입력 메시지 모델 | `Runtime/Input/Protocol/RemoteInputModels.cs` | `RemoteTouchBatch`, rich `RemoteTouchPoint(radius/flags)`, `RemoteSensorFrame`, `RemoteKeyFrame`, `RemotePointerFrame`, `RemoteGamepadFrame`, `ParsedInputMessage` |
| 입력 바이너리 facade | `Runtime/Input/Protocol/InputBinaryProtocol.cs` | public version/header constants + type dispatch facade |
| 입력 바이너리 primitives | `Runtime/Input/Protocol/InputBinaryCodecPrimitives.cs` | little-endian read/write + header read/write helper |
| 입력 바이너리 touch codec | `Runtime/Input/Protocol/InputBinaryTouchCodec.cs` | touch v2 point layout encode/parse + clamp/mask |
| 입력 바이너리 sensor codec | `Runtime/Input/Protocol/InputBinarySensorCodec.cs` | sensor encode + legacy/extended parse compatibility |
| 입력 바이너리 key codec | `Runtime/Input/Protocol/InputBinaryKeyCodec.cs` | key payload encode/parse + gamepad-source flag |
| 입력 바이너리 pointer codec | `Runtime/Input/Protocol/InputBinaryPointerCodec.cs` | pointer payload encode/parse + source/button clamp |
| 입력 바이너리 gamepad codec | `Runtime/Input/Protocol/InputBinaryGamepadCodec.cs` | gamepad payload encode/parse + stick/trigger clamp |
| 라우팅/시퀀스 중복 제거 | `Runtime/Input/Routing/RemoteInputRouter.cs` | `EnqueueBinary`, `Update`, `ResetSessionState` |
| 센서 latest-only coalescing | `Runtime/Input/Routing/RemoteInputRouter.cs` | `EnqueueLatestSensorPayload`, `TryConsumeLatestSensorFrame` |
| 입력 좌표 매핑 | `Runtime/Input/Routing/RemoteInputCoordinateMapper.cs` | host viewport 좌표 매핑 helper |
| 입력 전달 정책 | `Runtime/Input/Routing/RemoteInputDeliveryPolicy.cs` | route별 enqueue policy helper |
| 터치 주입 | `Runtime/Input/Injectors/TouchInputInjector.cs` | `Inject(in RemoteTouchBatch)`, `Reset()`, local realtime translation of companion touch timestamps + `radius` / `indirectTouch` replay |
| 센서 주입(가상 디바이스) | `Runtime/Input/Injectors/SensorInputInjector.cs` | `Inject(in RemoteSensorFrame)`, `EnsureDevices()` |
| 키보드 주입 | `Runtime/Input/Injectors/KeyboardInputInjector.cs` | `Inject(in RemoteKeyFrame)`, `Reset()`, mapped hardware key + printable text fallback + unsupported non-text warning |
| 포인터/마우스 주입 | `Runtime/Input/Injectors/MouseInputInjector.cs` | `Inject(in RemotePointerFrame)`, `Reset()`, source-aware `Mouse` / `Pen` injection |
| 게임패드 주입 | `Runtime/Input/Injectors/GamepadInputInjector.cs` | `Inject(in RemoteGamepadFrame)` |
| Android 입력 바이너리 생성 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/InputBinaryEncoder.kt` | `encodeTouchBatch`, `encodeTouchBatchFromSamples`, `encodeSensorFrame`, `encodeKeyFrame`, `encodePointerFrame`, `encodeGamepadFrame`, touch v2 radius/flags encode |
| Android 터치 캡처 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/input/InputCaptureView.kt` | `onTouchEvent`, `onTouchBatch(eventTimeMs, reusedTouches)`, reusable sample pool, normalized radius + indirect/stylus/eraser flags |
| Android 센서 캡처 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/sensor/SensorCapture.kt` | `start`, `onSensorChanged`, `stop` |

### 2.6 Editor 통합 (자동부팅/UI/빌드툴)

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| Editor bootstrap root | `Editor/Bootstrap/RemoteHostEditorBootstrap.cs` | `[InitializeOnLoad]`, `Settings`, `BuildSettings`, `SelectedDeviceId`, `Host` |
| Editor bootstrap logging helper | `Editor/Bootstrap/RemoteHostEditorBootstrap.Logging.cs` | bootstrap-only log event sink for Remote Control window surface |
| Editor bootstrap lifecycle | `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs` | `Initialize`, `EnsureLifecycleHooksRegistered`, `OnEditorUpdate`, `OnPlayModeStateChanged`, pre-tick input fast lane |
| Editor bootstrap session helper | `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs` | `EnsureStandby`, `TryStartSession`, `PrepareSessionForNextPlay`, staged play-start bootstrap, deferred session-start-after-resolution stage, host readiness snapshot-based authenticated-route auto-start retry |
| Editor bootstrap standby maintenance helper | `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs` | pending standby start stage, headless runtime `adb reverse` coordinator, staged reverse prime/recovery, resolution-sync defer |
| Editor bootstrap resolution helper | `Editor/Bootstrap/RemoteHostEditorBootstrap.Resolution.cs` | authenticated selected-route 기준 GameView resolution sync |
| Editor bootstrap preference helper | `Editor/Bootstrap/RemoteHostEditorBootstrap.Preferences.cs` | preferred route map, standby resume intent, prepared play device intent |
| GameView helper | `Editor/GameView/RemoteControlGameViewUtility.cs` | cached GameView reflection + size/query/apply helper |
| Settings asset 생성/로드 | `Editor/Settings/RemoteHostEditorSettingsUtility.cs` | `LoadOrCreateSettingsAsset`, `LoadOrCreateBuildSettingsAsset`, `TryConvertToProjectRelativePath` |
| EditorWindow 공용 뼈대 | `Editor/UI/Window/RemoteControlWindow.cs` | `ShowWindow`, `CreateGUI`, `BuildUi`, `BuildViewState`, `RenderActiveTab` |
| Window 공통 상태/controller root | `Editor/UI/Window/Controller/RemoteControlWindowController.cs` | `Attach`, `Detach`, `RequestRepaint`, `ConsumePendingRepaint`, route preference proxy, host diagnostics event attach |
| Window log buffer/controller helper | `Editor/UI/Window/Controller/RemoteControlWindowController.Logs.cs` | `FlushPendingLogs`, `ClearLogs`, `RecordLogForTests`, diagnostics-only host WebRTC status queueing |
| Window profiler/controller shell | `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.cs` | `CollectProfilerSample`, `BuildProfilerWindowSamples`, `ClearProfilerData`, `ParseProfilerStatusForTests`, separate `frameAgeMs` capture |
| Window profiler/controller analysis helper | `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.Analysis.cs` | `BuildProfilerHints`, `TrackProfilerEventFromLog`, `ParseWebRtcStatusForProfiler` (event history/counters only; steady-state summary uses host snapshot) |
| Window 공통 chrome/helper | `Editor/UI/Window/RemoteControlWindow.Chrome.cs` | neutral-first UI Toolkit section/summary/badge/action primitive |
| Window header helper | `Editor/UI/Window/RemoteControlWindow.Header.cs` | compact status badge strip + meta line (`Display Age` vs `Control Latency` split) |
| Window device helper | `Editor/UI/Window/Tabs/RemoteControlWindow.Devices.Helpers.cs` | device card, route selector, filter/path helper |
| Window profiler helper | `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.Helpers.cs` | UI Toolkit line chart/timeline + normalized series helper + `FrameAgeMs` metric resolution |
| Dashboard 탭 renderer | `Editor/UI/Window/Tabs/RemoteControlWindow.Overview.cs` | `BuildDashboardTab`, `RefreshDashboardTab`, next-step/task-flow surface |
| Devices 탭 renderer | `Editor/UI/Window/Tabs/RemoteControlWindow.Devices.cs` | `BuildDevicesTab`, `RefreshDevicesTab` |
| Profiler 탭 renderer | `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.cs` | `BuildProfilerTab`, `RefreshProfilerTab`, separate Display Age summary/graph |
| Logs 탭 renderer | `Editor/UI/Window/Tabs/RemoteControlWindow.Logs.cs` | `BuildLogsTab`, `RefreshLogsTab` |
| Build 탭/진단 UI | `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs` | `BuildBuildTab`, `RefreshBuildTab`, `GetBuildDiagnostics`, build action guard |
| Settings 탭 orchestration shell | `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.cs` | `BuildSettingsTab`, `RefreshSettingsTab`, `ApplySerializedSettingsIfChanged` |
| Settings connection/runtime partial | `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.ConnectionRuntime.cs` | connection core + advanced network/runtime section |
| Settings streaming partial | `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.Streaming.cs` | streaming core + advanced section + `ApplyStreamingPreset` |
| Settings build partial | `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.Build.cs` | build output core + targetSdk override advanced section |
| Android 작업 엔트리/가드 | `Editor/BuildTools/AndroidCompanionBuildTools.Execution.cs` | `BuildDebugApk`, `Cli*`, `RunExclusiveTopLevelOperation`, `RunGradleCommandWithFallback`, `GetActiveOperationStatusSummary` |
| Android build-tool lifecycle cleanup | `Editor/BuildTools/AndroidCompanionBuildTools.Lifecycle.cs` | build-tool-owned reload/quit interruption cleanup hook |
| Android build service 계약 | `Editor/BuildTools/AndroidBuildContracts.cs` | `AndroidBuildDiagnosticsModel`, public facade 계약 + internal `Toolchain/Dependency/Adb/Output` service 계약 |
| Android facade/service 조립 shell | `Editor/BuildTools/AndroidCompanionBuildTools.Services.cs` | `OperationService`, `EnvironmentService`, `ArtifactsService`, `DiagnosticsService`, `WorkflowService`, compatibility adapter |
| Android diagnostics facade partial | `Editor/BuildTools/AndroidCompanionBuildTools.Services.Diagnostics.cs` | `DefaultAndroidBuildDiagnosticsService`, idle auto ADB probe, hybrid run readiness/advisory, `GetDiagnostics`, `Invalidate` |
| Android workflow facade partial | `Editor/BuildTools/AndroidCompanionBuildTools.Services.Workflow.cs` | `DefaultAndroidBuildWorkflowService`, `BuildDebugApk`, `CanBuild/CanInstall/CanRun` hybrid parity |
| Android workflow partial | `Editor/BuildTools/AndroidCompanionBuildTools.Workflow.cs` | `BuildDebugApkInternal`, `InstallDebugApkInternal`, hybrid `RunAppInternal`, `CanBuild/CanInstall/CanRun` |
| Android output partial | `Editor/BuildTools/AndroidCompanionBuildTools.Output.cs` | project/dependency/output path, APK 선택/freshness/export, package id |
| Android toolchain shell | `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.cs` | shared constants, public summary/readiness API, shared helper |
| Android toolchain resolve partial | `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Resolve.cs` | toolchain candidate resolve/validate, path/env/local.properties |
| Android SDK validation partial | `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Sdk.cs` | `compileSdk`/`targetSdk`, AGP compatibility advisory, Gradle parsing, package/license, sdkmanager |
| Android Gradle cache partial | `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.GradleCache.cs` | local cache status, partial zip repair, warm-up |
| Android ADB shell | `Editor/BuildTools/AndroidCompanionBuildTools.Adb.cs` | public adb summary/readiness/reverse entrypoint |
| Android ADB probe partial | `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Probe.cs` | adb target probe/cache reuse/recovery/parse helper |
| Android ADB execution partial | `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Execution.cs` | build/install/run adb restart/reverse/command execution helper |
| Android dependency shell | `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.cs` | WebRTC/runtime deps 검증, checksum cache, summary state |
| Android dependency download partial | `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.Download.cs` | dependency download/retry/progress/speed estimate |
| Android process partial | `Editor/BuildTools/AndroidCompanionBuildTools.Process.cs` | `RunProcess*`, timeout, stdout/stderr collection |
| Android root shell | `Editor/BuildTools/AndroidCompanionBuildTools.cs` | window open facade + partial class shell |

### 2.7 Android 앱 오케스트레이션

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| 앱 메인 shell/UI | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt` | lifecycle shell, view binding, runtime non-fullscreen baseline apply, helper assembly/orchestration, `dispatchKeyEvent`, `dispatchGenericMotionEvent` |
| activity 상태/popup/overlay fan-out | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionActivityStatusCoordinator.kt` | status dedupe + fullscreen reconnect popup resolve/apply + resolved RTC overlay text fan-out + performance overlay refresh handoff |
| activity component factory | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionActivityComponentFactory.kt` | video layer attach + session/control/standby/overlay/input callback factory |
| companion shared config | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionAppConfig.kt` | timing/protocol/input/preferences source-of-truth |
| control message dispatcher | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionControlMessageDispatcher.kt` | ping fast-path, main-thread handoff, handshake completion, router dispatch shell |
| hello payload factory | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactory.kt` | stable device id/app version/screen size/preferred orientation 기반 `hello` payload builder |
| performance overlay presenter | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionPerformanceOverlayPresenter.kt` | overlay snapshot/text assembly + resolved RTC display text cache/input |
| runtime error reporter | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionRuntimeErrorReporter.kt` | active-session gated runtime error telemetry send helper |
| disconnect fault policy helper | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionDisconnectFaultPolicy.kt` | expected teardown suppression window + neutral close status classification |
| status/overlay formatter | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt` | `CompanionStatusText`, `CompanionPerformanceOverlayFormatter`, normalized RTC status -> user-facing text formatting helper |
| manual connect helper | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionManualConnectController.kt` | manual fallback availability, advanced toggle, host:port parse |
| crash/runtime error helper | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionErrorTelemetrySupport.kt` | `CompanionCrashSafetyNet`, `CompanionErrorTelemetryFormatter` |
| control route controller | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteController.kt` | `connectToHost`, `sendControl`, mode-aware handshake watchdog, `refreshHelloForDisplayTransition`, `isControlRouteOperational` |
| control route support helper | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteSupport.kt` | reconnect window, delayed action, heartbeat loop, timing policy helper |
| standby/discovery loop | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoop.kt` | `start`, `findAndConnect`, `markHandshakeTimeout`, handshake-authoritative loopback candidate selection |
| control message router | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlMessageRouter.kt` | typed dispatch for host control message categories |
| session runtime/RTC orchestration | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntime.kt` | requested/effective buffer split, normalized RTC status fan-out, `handlePingControlMessage`, `handleOfferMessage`, `reset`, `sendInputBinary`, host frame-correlation pong echo |
| normalized RTC status seam | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionNormalizedRtcStatus.kt` | `CompanionNormalizedRtcStatus`, raw RTC status -> typed kind + telemetry event normalization |
| session identity restart policy | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionIdentityPolicy.kt` | incoming `sessionId` change 시 RTC 재생성 필요 여부 판단 |
| session runtime support helper | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupport.kt` | runtime hint normalize, shared RTC telemetry event DTO, sensor lifecycle helper |
| latency pong payload factory | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionLatencyPongFactory.kt` | render-aware pong payload builder + host frame-correlation sideband carry-through |
| 세션 pong 코디네이터 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionCoordinator.kt` | `enqueuePendingPong`, `flushPendingPongsOnFrame`, pending/fallback host frame sideband retention |
| control route health 추적기 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/ControlRouteHealthTracker.kt` | `markInbound`, `markSocketWritable`, `isOperational` |
| 입력 시퀀스/인코딩 분리 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/input/CompanionInputDispatcher.kt` | `encodeTouchBatch`, `encodeTouchBatchFromSamples`, `encodeSensorFrame`, `encodeKeyFrame`, `encodePointerFrame`, `encodeGamepadFrame` |
| 입력 이벤트 bridge | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/input/CompanionInputEventBridge.kt` | `bind`, `dispatchKeyEvent`, `dispatchGenericMotionEvent`, `sendBackKeyToHost`, touch direct encode path |
| 텔레메트리 브리지 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/telemetry/CompanionTelemetryBridge.kt` | `enqueue`, `clear` |
| 전체화면 UI 제어 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/FullscreenUiController.kt` | `applySystemUi`, `setSustainedPerformanceMode` |
| 전체화면 상태 controller | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt` | `showModePicker`, `exitFullscreen`, settled display-transition hello policy, `handleSystemBack`, `preferredStreamingMode` |
| non-fullscreen baseline controller | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionMainScreenLayoutController.kt` | portrait/landscape baseline reflow, adaptive left rail width clamp, `videoContainer` margin/weight restore |
| floating anchor controller | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFloatingAnchorController.kt` | `show`, `hide`, `toggleMenu`, `resetAnchorPosition` |
| quick-action overlay controller | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/QuickActionOverlayController.kt` | popup/scrim/performance overlay visibility |
| RTC 입력 채널 mux | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcInputChannelMux.kt` | `sendInputBinary`, `flushPendingCriticalInputs` |
| RTC 지터/통계 수집기 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcStatsCollector.kt` | `onDecodedFrame`, `DecodeNetworkStatsSnapshot`, adaptive jitter spike evidence |
| UI 레이아웃 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/layout/activity_main.xml` | `topPanelScrollContainer` wrapper + runtime portrait/landscape baseline + video container |
| 권한/런처 설정 | `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/AndroidManifest.xml` | INTERNET/NETWORK/WIFI 권한, `MainActivity` |

### 2.8 iOS 스켈레톤

| 기능 | 파일 | 핵심 타입/엔트리 |
|---|---|---|
| 제어 메시지 DTO | `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Protocol/ControlMessage.swift` | `ControlMessage`, host video-frame correlation sideband parity |
| 입력 DTO | `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputFrames.swift` | `TouchPointPayload` rich touch v2 parity DTO, `SensorFramePayload` |
| 입력 계약 상수 | `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputBinaryProtocolConstants.swift` | version/header/message type parity constants |
| 상태머신 인터페이스 | `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Session/SessionStateMachine.swift` | `SessionState`, `SessionTransport`, `SessionCoordinator` |

### 2.9 테스트

| 기능 | 파일 | 검증 포인트 |
|---|---|---|
| Control JSON 라운드트립 | `Tests/EditMode/Protocol/ControlMessageTests.cs` | `ControlMessage` serialize/deserialize |
| signaling transport auth-first | `Tests/EditMode/Protocol/SignalingServerTransportTests.cs` | `hello` 이전 no-route/no-host-state, pending hello timeout, invalid first frame drop, pending-socket public surface ignore, authenticated send/broadcast/disconnect |
| Input binary 파서 | `Tests/EditMode/Protocol/InputBinaryProtocolTests.cs` | touch/sensor/key/pointer/gamepad 라운드트립 + 버전 오류 |
| 계약 스냅샷 | `Tests/EditMode/Protocol/ProtocolContractSnapshotTests.cs` | Control/Input 계약 필드 고정 |
| protocol parity guard | `Tests/EditMode/Protocol/ProtocolParityGuardTests.cs` | Unity/Android/iOS control/input contract drift guard |
| Host 파이프라인/지연추정 | `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs` | stage 순서/실패격리 + latency/frame-age estimator 경계 + input fast-lane stopped/reset/dedup 회귀 + route ordering/deferred lifecycle/host-state/reconnect + fresh-hello/display-change/liveness budget 회귀 |
| editor UI policy | `Tests/EditMode/RemoteControlWindowUiPolicyTests.cs` | layout mode/value tier/profiler graph density + installed-app-only build summary + next-step/chrome policy |
| Android build toolchain/정규화 | `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs` | compileSdk 선택, toolchain fallback, package/license 분리, idle ADB probe/advisory/readiness parity, standby reverse port mapping, settings normalization |
| telemetry payload parser | `Tests/EditMode/Telemetry/TelemetryPayloadParserTests.cs` | telemetry parse/field coercion 회귀 |
| Android control router | `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlMessageRouterTests.kt` | control message type dispatch contract |
| Android control reconnect watchdog | `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlRouteControllerTests.kt` | active-stream handshake timeout recycle + fast reconnect window |
| Android latency pong carry-through | `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionSessionLatencyPongTests.kt` | host frame-correlation sideband preserve across factory/pending flush |
| Android standby loopback selection | `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoopTests.kt` | single outstanding loopback connect, last-successful endpoint priority, connect-vs-handshake backoff |
| Android UI controller state | `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt` | fullscreen mode entry/exit + floating anchor position/menu gating + orientation layout policy |
| 주입/라우터 동작 | `Tests/PlayMode/Input/TouchInputInjectionPlayModeTests.cs` | 터치/센서/키보드/포인터 주입 + rich touch radius/indirect replay + host fast-lane touch flush + 센서 latest-only + keyboard reset/fallback |

## 3. End-to-End 실행 경로 (코드 추적용)

1. Editor 부팅  
   `Editor/Bootstrap/RemoteHostEditorBootstrap.cs` -> `Initialize()`

2. Standby 서버 기동  
   `Runtime/Host/RemoteHostService.cs` -> `StartStandby()`  
   -> `Runtime/Signaling/SignalingServer.cs` 시작  
   -> `Runtime/Discovery/UdpDiscoveryResponder.cs` 시작

3. Android 앱 standby 연결  
   `MainActivity.kt` -> `CompanionStandbyLoop.start()`  
   -> `DiscoveryClient.discover()`  
   -> `SessionClient.connect()`  
   -> `CompanionControlRouteController.refreshHelloForDisplayTransition()/sendControl()`

4. Editor에서 세션 시작  
   `RemoteControlWindow` 또는 bootstrap에서 `TryStartSession(deviceId)` 호출  
   -> bootstrap이 route preference(`clientId`)를 조회  
   -> `RemoteHostService.TryStartSession(deviceId, preferredClientId)`  
   -> route 미지정 시 USB 우선 자동 선택  
   -> auto-resolution first start 이고 fresh `hello` display baseline 이 없으면 짧은 deferred-start gate 사용

5. WebRTC 협상  
   Host: `WebRtcHostSession.Start()`가 offer 생성  
   Client: `RtcClient.applyRemoteOfferAndCreateAnswer()`가 answer 생성  
   양측 ICE 교환: `ice_candidate`

6. 영상/입력 스트림 동작  
   영상: Host `WebRtcHostSession` -> Client `RtcPeerConnectionFacade` -> `RtcRemoteVideoPlayoutController.attachRemoteVideoTrack()`  
   입력: Client `sendInputBinary()` -> Host `RemoteInputRouter.EnqueueBinary()` -> Injector

7. Unity Input System 반영  
   터치: `TouchInputInjector.Inject()`  
   센서: `SensorInputInjector.Inject()` (Remote 가상 디바이스)  
   키보드/포인터/게임패드: `KeyboardInputInjector`, `MouseInputInjector`, `GamepadInputInjector`
   포인터는 `RemotePointerSource` 에 따라 `Mouse` / `RemoteTouchpad` / `Pen` 으로 나뉘어 주입된다.

## 4. 파일 인덱스 (전체)

### 4.1 저장소 루트

| 파일 | 역할 |
|---|---|
| `REDESIGN_PLAN.md` | 전면 개편 계획과 진행 상태 |

### 4.2 패키지 루트/문서

이 섹션부터의 경로는 패키지 루트 `Packages/com.clerin.unity.remotecontrol/` 기준 상대 경로다.

| 파일 | 분류 | 역할 |
|---|---|---|
| `package.json` | Package metadata | UPM 메타데이터, Unity/의존 패키지 버전 선언 |
| `README.md` | Entry doc | 패키지 개요, 빠른 시작, CLI, 제한사항 |
| `Docs/Architecture.Host.Pipeline.md` | Active architecture | Host 단계 파이프라인 아키텍처 |
| `Docs/Architecture.Android.Companion.Pipeline.md` | Active architecture | Android companion 파이프라인 아키텍처 |
| `Docs/Architecture.Protocol.Contracts.md` | Active architecture | minimum cross-runtime signaling/input 계약 명세 + DTO parity 가이드 |
| `Docs/Architecture.Diagnostics.Telemetry.md` | Active architecture | telemetry/status 이벤트 스키마와 host/editor 파서 동기화 명세 |
| `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md` | Active architecture | current orientation recovery baseline 과 추천 구조 설명 |
| `Docs/AndroidBuildReliability.md` | Operational note | pinned WebRTC AAR / local dependency / build reliability 운영 메모 |
| `Docs/TransportProfile.LAN.LowLatency.md` | Operational note | 저지연/하드웨어 코덱/입력 전송 프로파일 명세 |
| `Docs/Maintenance.RefactorLog.md` | Historical log | 리팩토링/유지보수 변경 이력 |
| `Docs/Architecture.Refactor.Migration.md` | Historical note | 리팩토링 마이그레이션 노트 |
| `Docs/Streaming.Jitter.RootCause.Analysis.2026-02-25.md` | Historical analysis | 과거 지터 원인 분석과 당시 대응 기록 |
| `Docs/Codebase.FileMap.md` | Active index | 이 파일. 코드베이스 기능/파일 맵 |

### 4.3 Runtime (Unity)

| 파일 | 역할 |
|---|---|
| `Runtime/com.clerin.unity.remotecontrol.Runtime.asmdef` | Runtime 어셈블리 정의 |
| `Runtime/Discovery/UdpDiscoveryResponder.cs` | UDP host-find probe 응답 서버 |
| `Runtime/Host/ControlLeaseState.cs` | 단일 컨트롤러 lease 상태 |
| `Runtime/Host/Interfaces.cs` | Host/Input 주입 인터페이스 |
| `Runtime/Host/HostRuntimeServices.cs` | Host 내부 service/context/typed handler |
| `Runtime/Host/RemoteDeviceInfo.cs` | 연결 디바이스 모델 + hello freshness/connect timestamp |
| `Runtime/Host/RemoteHostRuntime.cs` | Host 서비스 싱글턴 + pre-tick input/tick 브리지 |
| `Runtime/Host/RemoteHostService.cs` | Host public facade/root shell |
| `Runtime/Host/RemoteHostService.Lifecycle.cs` | standby/discovery lifecycle partial |
| `Runtime/Host/RemoteHostService.Tick.cs` | pre-tick input fast lane + tick/heartbeat/latency partial |
| `Runtime/Host/RemoteHostService.Devices.cs` | device registry/readiness partial |
| `Runtime/Host/RemoteHostService.Devices.Hello.cs` | hello/disconnect/display-change partial |
| `Runtime/Host/RemoteHostService.Devices.Routes.cs` | route prune/preference/path inference partial |
| `Runtime/Host/RemoteHostService.Control.cs` | control handling partial |
| `Runtime/Host/RemoteHostService.Session.cs` | session bootstrap/fresh-hello deferred start partial + typed WebRTC status routing |
| `Runtime/Host/HostWebRtcStatusSignal.cs` | raw WebRTC status -> typed host bootstrap/recovery signal classifier |
| `Runtime/Host/RemoteHostService.Session.Recovery.cs` | deferred restart/stop lifecycle + dynamic reconfigure recovery/validation partial |
| `Runtime/Host/RemoteHostService.Session.Cleanup.cs` | session stop/cleanup partial + pending recovery reset helpers |
| `Runtime/Host/RemoteHostService.Session.Milestones.cs` | session bootstrap milestone tracking/logging partial |
| `Runtime/Host/RemoteHostService.State.cs` | host-state/fault/log partial |
| `Runtime/Host/Pipeline/HostTickPipeline.cs` | Host tick stage 파이프라인 |
| `Runtime/Host/Control/ControlMessageRouter.cs` | Control message 라우터 |
| `Runtime/Host/Session/SessionRouteCoordinator.cs` | fresh-hello start gate + display/route 재협상 판단 |
| `Runtime/Host/Telemetry/HostLatencyEstimator.cs` | ping/pong one-way latency 추정 + client render timestamp host-clock translation |
| `Runtime/Host/Telemetry/HostDisplayFrameAgeEstimator.cs` | steady-state mobile display frame age rolling average |
| `Runtime/Telemetry/HostSteadyStateTelemetryTracker.cs` | host-owned steady-state telemetry snapshot tracker |
| `Runtime/Telemetry/SteadyStateTelemetrySnapshot.cs` | steady-state telemetry snapshot + nested decode-jitter summary model |
| `Runtime/Host/Policy/StreamingRuntimePolicyService.cs` | runInBackground/targetFrameRate 정책 |
| `Runtime/Host/RemoteHostSettings.cs` | runtime ScriptableObject 설정값 |
| `Runtime/AssemblyInfo.cs` | `InternalsVisibleTo` 테스트 접근 설정 |
| `Runtime/Input/Protocol/InputBinaryProtocol.cs` | 입력 바이너리 protocol public facade + header/type dispatch |
| `Runtime/Input/Protocol/InputBinaryCodecPrimitives.cs` | 입력 바이너리 header + little-endian read/write helper |
| `Runtime/Input/Protocol/InputBinaryTouchCodec.cs` | touch v2 codec |
| `Runtime/Input/Protocol/InputBinarySensorCodec.cs` | sensor codec + legacy compatibility parse |
| `Runtime/Input/Protocol/InputBinaryKeyCodec.cs` | key codec |
| `Runtime/Input/Protocol/InputBinaryPointerCodec.cs` | pointer codec |
| `Runtime/Input/Protocol/InputBinaryGamepadCodec.cs` | gamepad codec |
| `Runtime/Input/Protocol/RemoteInputModels.cs` | 입력 데이터 모델 + `RemoteTouchFlags` / radius-rich touch point |
| `Runtime/Input/Routing/RemoteInputRouter.cs` | 입력 큐/시퀀스/라우팅 |
| `Runtime/Input/Routing/RemoteInputCoordinateMapper.cs` | 입력 좌표/viewport 매핑 |
| `Runtime/Input/Routing/RemoteInputDeliveryPolicy.cs` | 입력 전송 정책 helper |
| `Runtime/Input/Routing/RemoteInputQueuePolicies.cs` | touch/pointer/latest-only 큐 정책 |
| `Runtime/Input/Injectors/KeyboardInputInjector.cs` | 키보드 입력 주입 |
| `Runtime/Input/Injectors/MouseInputInjector.cs` | source-aware 포인터 입력 주입 (`Mouse` / `RemoteTouchpad` / `Pen`) |
| `Runtime/Input/Injectors/GamepadInputInjector.cs` | 게임패드 입력 주입 |
| `Runtime/Input/Injectors/SensorInputInjector.cs` | 센서 가상 디바이스 주입 |
| `Runtime/Input/Injectors/TouchInputInjector.cs` | 터치 입력 주입 + radius/indirectTouch replay |
| `Runtime/Telemetry/CompanionTelemetryPayloadParser.cs` | companion telemetry payload parser |
| `Runtime/Telemetry/RemoteControlStatusParsing.cs` | shared WebRTC/status payload parsing utility |
| `Runtime/Signaling/ControlMessage.cs` | signaling JSON DTO + optional host video-frame correlation sideband |
| `Runtime/Signaling/SignalingServer.cs` | TCP signaling 서버 |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.cs` | Host WebRTC 세션 root shell/public contract + latest capture correlation snapshot |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.Negotiation.cs` | Host WebRTC negotiation/peer partial |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.cs` | Host WebRTC final-frame-only capture shell/shared state |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.FrameCopy.cs` | Host WebRTC final-frame copy + capture correlation snapshot + dynamic reconfigure partial |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.Lifecycle.cs` | Host WebRTC final-frame capture release/teardown partial |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.VideoPolicy.cs` | Host WebRTC resolution/codec/profile partial |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.Input.cs` | Host WebRTC input channel partial |
| `Runtime/WebRTC/HostSession/WebRtcHostSession.Stats.cs` | Host WebRTC sender stats partial |
| `Runtime/WebRTC/Utilities/WebRtcStatsValueReader.cs` | sender stats typed read helper |
| `Runtime/WebRTC/Utilities/WebRtcVideoSenderProfileResolver.cs` | video sender profile resolver |

### 4.4 Editor (Unity)

| 파일 | 역할 |
|---|---|
| `Editor/com.clerin.unity.remotecontrol.Editor.asmdef` | Editor 어셈블리 정의 |
| `Editor/AssemblyInfo.cs` | EditMode 테스트용 `InternalsVisibleTo` |
| `Editor/RemoteControlEditorBuildSettings.cs` | editor-only Android build settings 자산 |
| `Editor/Bootstrap/RemoteHostEditorBootstrap.cs` | 에디터 bootstrap root/public facade |
| `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs` | 에디터 lifecycle/update/play-mode 연동 + pre-tick input fast lane |
| `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs` | standby/session auto-start orchestration + play-enter staged continuation |
| `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs` | staged standby start + headless runtime reverse coordinator + resolution sync defer |
| `Editor/Bootstrap/RemoteHostEditorBootstrap.Resolution.cs` | GameView resolution sync helper |
| `Editor/Bootstrap/RemoteHostEditorBootstrap.Preferences.cs` | preferred route + resume intent persistence |
| `Editor/GameView/RemoteControlGameViewUtility.cs` | GameView helper |
| `Editor/BuildTools/AndroidCompanionBuildTools.Execution.cs` | Android top-level 작업 엔트리/재진입 가드/timeout 정책 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Lifecycle.cs` | Android build-tool-owned editor reload/quit cleanup hook |
| `Editor/BuildTools/AndroidBuildContracts.cs` | Android diagnostics model + public/internal service contracts |
| `Editor/BuildTools/AndroidCompanionBuildTools.Services.cs` | Android service registry + compatibility facade shell |
| `Editor/BuildTools/AndroidCompanionBuildTools.Services.Diagnostics.cs` | Android diagnostics cache/idle auto probe/hybrid run/advisory facade 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Services.Workflow.cs` | Android workflow facade/reason ordering/hybrid run parity 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Workflow.cs` | Android top-level workflow 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Output.cs` | Android output path/APK freshness/export 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.cs` | Android toolchain shared shell/public summary/helper 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Resolve.cs` | Android toolchain resolve/validate/path/env 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Sdk.cs` | Android SDK/package/license/compileSdk/AGP advisory 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.GradleCache.cs` | Android local Gradle cache 상태/repair/warm-up 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Adb.cs` | Android adb public summary/reverse shell |
| `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Probe.cs` | Android adb probe/cache/recovery 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Execution.cs` | Android build/install/run용 adb restart/reverse/command execution 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.cs` | Android dependency verification/checksum shell |
| `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.Download.cs` | Android dependency download/retry/progress 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.Process.cs` | Android process runner 구현 |
| `Editor/BuildTools/AndroidCompanionBuildTools.cs` | Android partial shell + window open facade |
| `Editor/UI/Window/RemoteControlWindow.cs` | EditorWindow 공용 골격/lifecycle/UI Toolkit shell/view-state dispatch |
| `Editor/UI/Window/Controller/RemoteControlWindowController.cs` | window 공통 상태/controller |
| `Editor/UI/Window/Controller/RemoteControlWindowController.Logs.cs` | window log queue/flush helper + diagnostics-only host WebRTC status intake |
| `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.cs` | window profiler sample/history shell + `frameAgeMs` sampling |
| `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.Analysis.cs` | window profiler hint/log/WebRTC parsing helper |
| `Editor/UI/Window/RemoteControlWindow.Chrome.cs` | window 공통 neutral-first UI Toolkit chrome/helper |
| `Editor/UI/Window/RemoteControlWindow.Header.cs` | window compact status badge/header renderer + `Display Age` / `Control Latency` split |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Devices.Helpers.cs` | device card/route/filter helper |
| `Editor/UI/Window/RemoteControlWindow.Models.cs` | layout/value-tier/view-state + next-step action policy + profiler nested model 타입 |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.Helpers.cs` | profiler chart/timeline helper + `FrameAgeMs` metric routing |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Overview.cs` | Dashboard next-step/task-flow renderer |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Devices.cs` | Devices 탭 renderer |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.cs` | Profiler 탭 renderer + separate display-age graph |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Logs.cs` | Logs 탭 renderer |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs` | Build 탭 workflow summary/actions/advanced diagnostics UI |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.cs` | Settings 탭 orchestration/save shell + core/advanced foldout |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.ConnectionRuntime.cs` | Settings 탭 connection core + advanced network/runtime section partial |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.Streaming.cs` | Settings 탭 streaming core/advanced + preset section partial |
| `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.Build.cs` | Settings 탭 Android build output core + advanced override section |
| `Editor/Settings/RemoteHostEditorSettingsUtility.cs` | settings asset 생성/로드 유틸 |

### 4.5 CompanionApps~/Android

이 섹션은 Unity가 직접 import 하지 않는 Android companion workspace 다.

| 파일 | 역할 |
|---|---|
| `CompanionApps~/Android/build_companion.ps1` | 빌드/설치/실행 PowerShell 스크립트 |
| `CompanionApps~/Android/UnityRemoteCompanion/README.md` | Android 앱 빌드/실행 가이드 |
| `CompanionApps~/Android/UnityRemoteCompanion/build.gradle.kts` | 루트 Gradle plugin 선언 |
| `CompanionApps~/Android/UnityRemoteCompanion/gradle.properties` | Gradle 공통 JVM/빌드 속성 |
| `CompanionApps~/Android/UnityRemoteCompanion/gradlew` | Linux/macOS용 Gradle wrapper 스크립트 |
| `CompanionApps~/Android/UnityRemoteCompanion/gradlew.bat` | Windows용 Gradle wrapper 스크립트 |
| `CompanionApps~/Android/UnityRemoteCompanion/settings.gradle.kts` | Gradle 프로젝트/리포지토리 설정 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/build.gradle.kts` | Android app 모듈 빌드 설정 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/proguard-rules.pro` | release minify 규칙 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/AndroidManifest.xml` | 권한/Activity 선언 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/HostEndpoint.kt` | control route endpoint value object |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt` | 앱 메인 lifecycle shell + view binding + runtime non-fullscreen baseline apply + intentional fullscreen disconnect teardown ordering + final activity destroy renderer release + helper assembly/orchestration |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionActivityStatusCoordinator.kt` | status text dedupe + fullscreen reconnect popup resolve/apply + resolved RTC overlay text fan-out + overlay refresh handoff |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionActivityComponentFactory.kt` | activity callback factory + video layer/overlay composition helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionAppConfig.kt` | Android companion shared constants/timing/protocol/preferences |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionControlMessageDispatcher.kt` | ping fast-path + main-thread handoff + router dispatch helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactory.kt` | stable device id/app version/screen size/preferred orientation 기반 hello payload helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionPerformanceOverlayPresenter.kt` | performance overlay snapshot/text presenter consuming resolved RTC display text |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionRuntimeErrorReporter.kt` | active-session gated runtime error telemetry send helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt` | resource-backed status/performance overlay/fullscreen reconnect popup formatting helper over normalized RTC status |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionManualConnectController.kt` | manual connect UI state/host:port parse helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionErrorTelemetrySupport.kt` | crash safety-net + runtime error telemetry payload helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteController.kt` | control socket lifecycle/send/health/mode-aware handshake |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteSupport.kt` | control reconnect/heartbeat/watchdog/timing helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoop.kt` | standby auto-connect/discovery/loopback probing + minimal searching/idle phase surface |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlMessageRouter.kt` | control message type dispatch helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntime.kt` | RTC/session state + requested/effective playout buffer tracking + normalized RTC status fan-out + render-aware ping/pong + host frame sideband echo + sensor/runtime hints |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionNormalizedRtcStatus.kt` | raw RTC status -> normalized kind/telemetry event seam for UI + overlay + telemetry fan-out |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionIdentityPolicy.kt` | session swap 시 old RTC client close + recreate policy helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupport.kt` | runtime hint normalize/shared RTC telemetry event DTO/sensor lifecycle helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionLatencyPongFactory.kt` | latency pong payload builder + host frame sideband carry-through |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionCoordinator.kt` | ping/pong pending + fallback flush + host frame sideband retention |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/ControlRouteHealthTracker.kt` | inbound evidence + socket writability 기반 운영 상태 판정 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/input/CompanionInputDispatcher.kt` | 입력 시퀀스/encode 분리 + direct touch encode entrypoint |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/input/CompanionInputEventBridge.kt` | key/pointer/gamepad/touch -> input binary bridge + immediate touch direct encode path + source eventTime forwarding |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/input/InputCaptureView.kt` | 멀티터치 캡처 View + source eventTime + reusable `TouchSample` pool/active list + normalized radius/indirect/stylus/eraser flags |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/net/DiscoveryClient.kt` | UDP host-find 클라이언트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/net/SessionClient.kt` | signaling TCP 클라이언트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/ControlMessage.kt` | control JSON DTO + optional host video-frame correlation sideband |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/InputBinaryEncoder.kt` | 입력 바이너리 encoder + direct rich-touch v2 sample fast path |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcClient.kt` | 모바일 WebRTC facade/orchestration shell + session reset vs final destroy split |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcPeerConnectionFacade.kt` | peer/factory/SDP/ICE/datachannel bridge + worker-thread RTC bootstrap + shared EGL retained across session resets |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcEffectiveVideoBufferController.kt` | requested/effective/decode-only/fallback buffer state + adaptive policy application helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcBufferedPlayoutScheduler.kt` | buffered queue/drain timing + frame lifetime + rebuffer/catch-up helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRemoteFrameTimestampObserver.kt` | render timestamp probe state + decoded/rendered callback rule helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRendererLayoutController.kt` | fullscreen render-profile state + `RtcVideoLayoutSettler` + delayed layout reapply + renderer scaling application helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRemoteVideoPlayoutController.kt` | renderer shell + helper wiring + direct/buffered/decode-only sink attach/rebind + outward status emission + session-close detach/reset while preserving renderer init state |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcAdaptiveBufferPolicy.kt` | local adaptive buffer hysteresis policy helper |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcNetworkStatsProbe.kt` | decode-time `getStats` polling + RTT/download snapshot + adaptive evidence feed |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcInputChannelMux.kt` | input critical/fast/legacy 채널 mux |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcStatsCollector.kt` | decode jitter v2 payload 생성기 + adaptive jitter spike signal |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/sensor/SensorCapture.kt` | 센서 수집/샘플링 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/telemetry/CompanionTelemetryBridge.kt` | telemetry queue/drain |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/FullscreenUiController.kt` | fullscreen/system UI 제어 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt` | fullscreen state/orientation/display-transition settle/hidden-overlay back flow + no-hello teardown unwind |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionMainScreenLayoutController.kt` | non-fullscreen portrait/landscape baseline controller + adaptive left rail width clamp |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenConnectionPopupState.kt` | fullscreen reconnect popup normalized state/content contract |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFloatingAnchorController.kt` | quick-action anchor drag/persistence/menu positioning |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/QuickActionOverlayController.kt` | quick-action popup/scrim/performance overlay + centered fullscreen reconnect popup |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/layout/activity_main.xml` | `topPanelScrollContainer` wrapper 를 포함한 canonical 메인 레이아웃 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/values/colors.xml` | 앱 색상 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/values/strings.xml` | 앱 문자열 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/values/themes.xml` | 앱 테마 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/TestStringResolver.kt` | Android JVM 테스트용 resource resolver stub |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactoryTests.kt` | hello payload/device id/orientation sizing helper 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionManualConnectControllerTests.kt` | manual connect parsing/view-state 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionStatusTextTests.kt` | status text mapping/formatting 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionControlMessageDispatcherTests.kt` | ping fast-path/main-thread handoff/router dispatch 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionPerformanceOverlayFormatterTests.kt` | performance overlay formatting 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionErrorTelemetryFormatterTests.kt` | runtime error telemetry payload formatting 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionRuntimeErrorReporterTests.kt` | active-session gated runtime error telemetry send 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/input/CompanionTouchInputEncodingTests.kt` | rich touch v2 direct touch encode parity/sequence 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/AndroidCompanionUiRobolectricTests.kt` | Robolectric 기반 activity_main/quick-action overlay 기본 UI-state 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenConnectionPopupStateResolverTests.kt` | fullscreen reconnect popup state resolver 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupportTests.kt` | runtime hint/normalized RTC status helper 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlRouteSupportTests.kt` | control reconnect policy helper 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlMessageRouterTests.kt` | control message router dispatch 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlRouteControllerTests.kt` | active-stream reconnect handshake timeout 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt` | fullscreen/floating-anchor Robolectric UI-state + single-settled-hello + orientation layout mode 테스트 |

### 4.6 CompanionApps~/iOS Skeleton

이 섹션은 Unity가 직접 import 하지 않는 iOS companion skeleton workspace 다.

| 파일 | 역할 |
|---|---|
| `CompanionApps~/iOS/UnityRemoteCompanionIOS/README.md` | iOS 스켈레톤 범위 설명 |
| `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputFrames.swift` | rich touch v2 parity 입력 DTO |
| `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputBinaryProtocolConstants.swift` | input binary protocol parity constants |
| `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Protocol/ControlMessage.swift` | signaling DTO |
| `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Session/SessionStateMachine.swift` | 상태머신/전송 인터페이스 |

### 4.7 Tests

| 파일 | 역할 |
|---|---|
| `Tests/EditMode/com.clerin.unity.remotecontrol.Tests.EditMode.asmdef` | EditMode 테스트 어셈블리 |
| `Tests/EditMode/RemoteControlWindowSettingsRegressionTests.cs` | Settings 저장/preset/diagnostics invalidation 회귀 테스트 |
| `Tests/EditMode/Protocol/ControlMessageTests.cs` | Control JSON 테스트 |
| `Tests/EditMode/Protocol/InputBinaryProtocolTests.cs` | Binary protocol 테스트 |
| `Tests/EditMode/Protocol/ProtocolContractSnapshotTests.cs` | Control/Input 계약 스냅샷 테스트 |
| `Tests/EditMode/Protocol/ProtocolParityGuardTests.cs` | Unity/Android/iOS protocol parity guard 테스트 |
| `Tests/EditMode/Protocol/SignalingServerTransportTests.cs` | signaling TCP initial host_state/send/broadcast/disconnect 테스트 |
| `Tests/EditMode/TouchInputTimingTests.cs` | remote touch timestamp -> local input time translator 규칙 테스트 |
| `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs` | Host tick/latency estimator + input fast-lane safety/dedup + fresh-hello/liveness budget 테스트 |
| `Tests/EditMode/RemoteControlWindowUiPolicyTests.cs` | editor layout mode/value tier/build summary policy 테스트 |
| `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs` | Android build settings/toolchain/compileSdk/idle ADB probe/advisory/service parity 테스트 |
| `Tests/EditMode/Telemetry/TelemetryPayloadParserTests.cs` | telemetry payload parser 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/` | Android companion helper/resource JVM 테스트 (manual connect/status/overlay/telemetry) |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactoryTests.kt` | Android hello payload/device id/orientation sizing helper 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionActivityStatusCoordinatorTests.kt` | Android activity status/popup/overlay fan-out helper 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionControlMessageDispatcherTests.kt` | Android ping fast-path/main-thread handoff/router dispatch 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionRuntimeErrorReporterTests.kt` | Android active-session gated runtime error telemetry send 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/input/CompanionInputEventBridgeRobolectricTests.kt` | Android touch batch eventTime + radius/flag capture 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/input/CompanionTouchInputEncodingTests.kt` | Android rich touch v2 direct encode parity/sequence 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/AndroidCompanionUiRobolectricTests.kt` | Android companion Robolectric UI/resource binding 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/rtc/RtcAdaptiveBufferPolicyTests.kt` | Android adaptive buffer hysteresis/cooldown 정책 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/rtc/RtcEffectiveVideoBufferControllerTests.kt` | Android effective buffer helper state-transition 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/rtc/RtcBufferedPlayoutSchedulerTests.kt` | Android buffered playout scheduler queue/drain/rebuffer 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/rtc/RtcRemoteFrameTimestampObserverTests.kt` | Android render timestamp probe helper 규칙 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/rtc/RtcRendererLayoutControllerRobolectricTests.kt` | Android renderer layout helper settle/reapply Robolectric 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/rtc/RtcRemoteVideoPlayoutControllerAdaptiveRobolectricTests.kt` | Android playout controller effective-buffer clamp + render timestamp observer/layout wiring Robolectric 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/` | Android companion session/control helper JVM 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeRobolectricTests.kt` | Android runtime requested/effective buffer state/reset Robolectric 테스트 |
| `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/` | Android companion fullscreen/floating-anchor Robolectric 테스트 |
| `Tests/PlayMode/com.clerin.unity.remotecontrol.Tests.PlayMode.asmdef` | PlayMode 테스트 어셈블리 |
| `Tests/PlayMode/Input/TouchInputInjectionPlayModeTests.cs` | 주입/라우팅 + rich touch radius/indirect replay + host fast-lane flush 테스트 |

## 5. 유지보수 규칙 (권장)

1. 새 기능 추가 시 이 문서의 "2. 기능 단위별 코드 맵"과 "4. 파일 인덱스"를 함께 업데이트.
2. 신규 엔트리 함수가 생기면 표의 "핵심 타입/엔트리" 컬럼에 함수명 추가.
3. 프로토콜 변경 시 `Runtime/Input/Protocol/InputBinaryProtocol.cs`, Android `InputBinaryEncoder.kt`, iOS `InputBinaryProtocolConstants.swift` / `InputFrames.swift`를 항상 동기 수정.
4. signaling 필드 변경 시 Unity `Runtime/Signaling/ControlMessage.cs`, Android `ControlMessage.kt`, iOS `ControlMessage.swift`를 동시 검토.



