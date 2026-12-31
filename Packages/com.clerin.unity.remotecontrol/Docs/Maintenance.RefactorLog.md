# Maintenance Refactor Log

## 2026-03-10 (Host Streaming Status Routed To Diagnostics-Only Channel)

### Scope
- host WebRTC hot-path status fan-out 에서 operational log 와 diagnostics snapshot 을 분리해, Unity Console spam 과 repeated string churn 을 줄이면서 Remote Control profiler/status parsing 은 유지.

### Host / Editor
- 변경:
  - `Runtime/Host/RemoteHostService.cs`
    - `StreamingStatusEmitted` diagnostics-only status event 추가
  - `Runtime/Host/RemoteHostService.State.cs`
    - diagnostics-only status raise helper 추가
  - `Runtime/Host/RemoteHostService.Session.cs`
    - `OnWebRtcStatusChanged(...)` 를 operational log vs diagnostics-only routing 으로 분기
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.cs`
    - neutral status dedupe cache 추가
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.VideoPolicy.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Negotiation.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.FrameCopy.cs`
    - `video_params`, `video_track`, codec snapshot, final-frame/copy-mode/graphics-sync timeout status 를 source-level dedupe 후 emit 하도록 정리
  - `Editor/UI/Window/Controller/RemoteControlWindowController.cs`
  - `Editor/UI/Window/Controller/RemoteControlWindowController.Logs.cs`
    - diagnostics-only host status 를 window log/profiler parsing 경로에 직접 연결
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - diagnostics-only routing 및 neutral status dedupe 회귀 추가

### Docs / Planning
- 갱신:
  - `Docs/Architecture.Diagnostics.Telemetry.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `TODOS.md`
  - `CURRENT_PLAN.md`

## 2026-03-10 (Bootstrap Standby Maintenance Logs Routed To Remote Control Window)

### Scope
- standby/runtime maintenance 로그(`adb_reverse_prime_*`, maintenance-only `gameview_resolution_sync_deferred`)는 계속 남기되, Unity Console 대신 Remote Control window log surface 로 보내 console spam 을 줄임.

### Editor / UI
- 추가:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Logging.cs`
    - bootstrap-only `BootstrapLogEmitted` event sink
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs`
    - low-noise standby maintenance 로그를 `EmitBootstrapLog(...)` 로 전환
  - `Editor/UI/Window/Controller/RemoteControlWindowController.cs`
  - `Editor/UI/Window/Controller/RemoteControlWindowController.Logs.cs`
    - bootstrap log event 를 기존 window log queue 에 연결
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - bootstrap log routing 회귀 추가

### Docs
- 갱신:
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-10 (Dormant Standby Reverse Log Throttling)

### Scope
- device-less standby idle recovery 는 그대로 유지하되, `adb.exe: no devices/emulators found` 를 warning-spam 대상이 아니라 dormant USB loopback 상태로 분류해 repeated retry logs 를 줄임.

### Editor / Bootstrap
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs`
    - `no devices/emulators found` 감지 helper 추가
    - dormant no-device 상태와 throttled failure log window 추가
    - repeated `standby_recovery` start/ready log throttling 추가
    - maintenance-only standby reverse 동안 `gameview_resolution_sync_deferred` log suppression 추가
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - dormant no-device detection / throttling / deferred-log suppression 회귀 추가
    - repeated standby-recovery start/ready log throttling 회귀 추가

### Docs
- 갱신:
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`

## 2026-03-10 (Build-Tool-Owned Interruption Cleanup)

### Scope
- build/download modal progress 와 active operation gate cleanup ownership 을 bootstrap lifecycle 에서 Android build tooling 쪽으로 되돌려, orphaned progress bar 방지는 유지하면서 lifecycle coupling 을 줄임.
- continuity/execution loop 파일도 현재 다음 우선순위에 맞게 갱신.

### Editor / BuildTools
- 추가:
  - `Editor/BuildTools/AndroidCompanionBuildTools.Lifecycle.cs`
    - build-tool-owned `beforeAssemblyReload` / `EditorApplication.quitting` cleanup hook
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
    - Android build-tool interruption cleanup 직접 호출 제거
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - build-tool lifecycle cleanup ownership 회귀 추가
    - bootstrap lifecycle 이 build-tool 상태를 건드리지 않는 회귀 추가

### Docs / Continuity
- 갱신:
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`
  - `TODOS.md`
  - `CURRENT_PLAN.md`

## 2026-03-09 (Authenticated-Route Readiness Snapshot Unification)

### Scope
- host/device registry 와 editor bootstrap 이 각각 들고 있던 selected-route readiness, any-authenticated-route, session-start 가능 여부, GameView resolution 적용 가능 여부를 하나의 snapshot 으로 묶어 auth-first readiness drift 를 줄임.
- continuity/execution loop 파일도 루트에 추가해 현재 plan / changelog / decisions 를 작업 흐름과 함께 추적.

### Host / Editor
- 추가:
  - `Runtime/Host/RemoteHostService.Devices.Readiness.cs`
    - `AuthenticatedRouteReadinessSnapshot`
    - `GetAuthenticatedRouteReadinessSnapshot(selectedDeviceId, preferredClientId)`
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
    - selected-route readiness / any-authenticated-route 판정을 host snapshot 기반으로 통일
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Resolution.cs`
    - GameView resolution apply 가능 여부를 host readiness snapshot 에서 읽도록 변경
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs`
    - runtime standby reverse scheduling 판단도 host snapshot 의 any-authenticated-route 기준으로 통일
- 추가:
  - 루트 continuity/execution loop 파일
    - `AGENT_RULES.md`
    - `CURRENT_PLAN.md`
    - `CHANGELOG_AGENT.md`
    - `DECISIONS.md`

### Tests / Docs
- 변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - host readiness snapshot 회귀 추가
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - bootstrap snapshot usage 회귀 추가
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `TODOS.md`

## 2026-03-09 (Conservative Post-Transition Layout Settling)

### Scope
- orientation/fullscreen recovery 직후 transient renderer/frame aspect match 때문에 `FILL` 이 너무 빨리 적용되어 화면이 확대/크롭되어 보이던 문제를 줄이기 위해 Android playout layout 결정을 보수적으로 변경.
- `FILL` 은 이제 same-aspect 후보가 짧은 settle window 동안 유지된 뒤에만 확정하고, 그 전에는 provisional `video_layout_mode:settling_fit` 를 사용한다.

### Android
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRemoteVideoPlayoutController.kt`
    - `RtcVideoLayoutDecision`, `RtcVideoLayoutSettler` 추가
    - fullscreen `FILL` 후보가 stable signature 를 일정 시간 유지하기 전까지는 `FIT` scaling + `settling_fit` status token 으로 머무르도록 조정
    - frame size/fullscreen state 가 바뀌면 pending fill settle 상태를 reset 하고 delayed reapply 를 예약
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt`
    - `video_layout_mode:settling_fit` user-facing 문구 매핑 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/values/strings.xml`
    - provisional settling-fit 설명 문구 추가

### Tests / Docs
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt`
    - fill settle window / reset behavior 회귀 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionStatusTextTests.kt`
    - `video_layout_mode:settling_fit` 문구 회귀 추가
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
  - `TODOS.md`

## 2026-03-09 (Deferred Session Start After GameView Resolution Sync)

### Scope
- staged standby start 이후에도 남아 있던 first `Play` / authenticated-route auto-start hitch 를 더 줄이기 위해, `GameView` resolution apply 와 실제 session bootstrap 을 같은 editor update 에 바로 연달아 수행하지 않도록 한 단계 더 분리.
- repeated `GameView` resolution apply 의 reflection 탐색 비용을 줄이기 위해 `RemoteControlGameViewUtility` 에 reflection metadata cache 를 추가.

### Editor
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
    - `QueueDeferredSessionBootstrapStart()` / `ProcessDeferredSessionBootstrapStart()` 추가
    - staged play bootstrap 과 authenticated-route auto-start retry 는 이제 readiness 확인 후 `GameView` resolution apply 를 수행하고, 실제 `TryStartSessionWithPreferredRoute()` 는 다음 editor update 의 deferred stage 로 넘김
    - auto-start retry state 와 deferred session-start state 를 분리해 same-tick session bootstrap 을 방지
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
    - editor update sequence 를 추적하고 `ProcessDeferredSessionBootstrapStart()` 를 `GameView` resolution sync 뒤 별도 stage 로 실행
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs`
    - deferred session-start 가 pending 인 동안 live resolution sync 도 같이 defer
  - `Editor/GameView/RemoteControlGameViewUtility.cs`
    - `GameViewSizes`, `GameViewSizeGroup`, `GameView`, `GameViewSize` reflection metadata cache 추가
    - size lookup/add/select 에 필요한 method/property/constructor 탐색을 매 호출마다 반복하지 않도록 조정

### Tests / Docs
- 변경:
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - deferred session-start queue/clear 회귀 추가
    - deferred session-start pending 동안 `ShouldDeferGameViewResolutionSync()` 가 true 인지 검증 추가
- 갱신:
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `TODOS.md`

## 2026-03-09 (Expected Disconnect Fault Suppression On Android Companion)

### Scope
- intentional disconnect / teardown 경로가 Android companion 에서 `app_runtime_error` telemetry 나 "unexpected exit" 성격의 runtime warning 으로 잘못 surface 되는 문제를 차단.
- control close status 도 expected close 와 unexpected transport close 를 구분하도록 정리.

### Android
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionDisconnectFaultPolicy.kt`
    - expected disconnect suppression window
    - neutral control-close status classification
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt`
    - expected disconnect suppression window tracking 추가
    - intentional teardown 중 발생한 non-fatal runtime throwable 은 telemetry/status fault surface 로 승격하지 않고 verbose warning 으로만 남김
    - session restart / host session resume 시 suppression window clear
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteController.kt`
    - expected close reason 에 대해 `Control channel closed (...)` 대신 neutral disconnect status 사용
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt`
    - neutral expected-close status helper 추가

### Tests / Docs
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionDisconnectFaultPolicyTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionStatusTextTests.kt`
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Diagnostics.Telemetry.md`
  - `Docs/Codebase.FileMap.md`
  - `TODOS.md`

## 2026-03-09 (Stable-Stream Rollback Validation Lifecycle)

### Scope
- `dynamic_reconfigure` 가 실제로 실패해 `stable_stream` fallback 으로 내려간 경우, old stream rollback 을 곧바로 성공으로 간주하지 않고 별도 validation lifecycle 로 승격.
- rollback 이 stalled 상태로 오래 남지 않도록 `rollback_started -> rollback_ready -> restart_last_resort` 경계를 분리.

### Host / Android
- 변경:
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.FrameCopy.cs`
    - rollback 을 `TryBeginVideoOutputRollbackToStableStream()` + `ConfirmPendingVideoOutputRollbackReady()` 경계로 분리
    - `orientation_dynamic_reconfigure_fallback_stable_stream_started`
    - `orientation_dynamic_reconfigure_fallback_stable_stream_track_replaced`
    - `orientation_dynamic_reconfigure_fallback_stable_stream_ready`
    - `orientation_dynamic_reconfigure_fallback_restart`
    토큰을 명시
  - `Runtime/Host/RemoteHostService.cs`
  - `Runtime/Host/RemoteHostService.Session.cs`
    - rollback 전용 validation phase / immediate probe burst / timeout-to-restart 규칙 추가
  - Android companion status / telemetry mapping
    - provisional rollback 과 settled rollback 상태를 구분해 user-facing status 와 telemetry 에 반영

### Tests / Docs
- 변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - rollback validation probe / fresh pong ready / timeout restart 회귀 추가
  - Android JVM tests for rollback status tokens
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
  - `Docs/Architecture.Diagnostics.Telemetry.md`
  - `TODOS.md`

## 2026-03-09 (Staged Standby Start + Headless Runtime Reverse Maintenance)

### Scope
- `Start Standby`, first `Play`, device-less standby start 에서 editor main thread 가 synchronous standby/reverse maintenance 때문에 멈추는 체감을 줄이기 위해 bootstrap hot path 를 staged state machine 으로 재구성.
- runtime USB loopback `adb reverse` 를 Android build workflow UI/progress/process state 에서 떼어내 bootstrap-owned headless coordinator 로 이동.

### Editor / BuildTools
- 추가:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs`
    - pending standby-start stage
    - background `adb reverse` work item / generation token
    - one-shot prime + idle recovery poll
    - `gameview_resolution_sync_deferred` helper
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
    - `EnsureStandby()` 가 이제 pending standby-start intent 만 세우고 즉시 `Host.StartStandby()` 를 호출하지 않음
    - old synchronous standby reverse prime/recovery helper 제거
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
    - `OnEditorUpdate()` 순서를 `pending standby start -> runtime reverse poll -> staged play bootstrap -> auto-start retry -> input/resolution sync -> runtime tick` 으로 고정
    - reload/quit cleanup 이 staged standby maintenance state 도 함께 정리하도록 조정
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Resolution.cs`
    - runtime standby maintenance 가 pending 인 동안 live GameView resolution sync 를 defer
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.cs`
    - runtime-safe `StandbyReverseSnapshot` / reverse mapping helper 추가
    - build/install/run workflow 와 분리된 headless reverse coordinator 가 사용할 pure snapshot 경계 제공

### Tests
- 변경:
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - `EnsureStandby()` 가 staged intent 만 세우는지 회귀 추가
    - runtime standby reverse scheduling guard / cancellation / resolution-sync defer 회귀 추가

### Docs
- 갱신:
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `TODOS.md`

## 2026-03-09 (Editor Interruption Cleanup For Orphaned Build Progress)

### Scope
- assembly reload / editor quit 과 Android build-tool workflow 가 겹칠 때 modal progress bar 와 stale busy state 가 editor 에 남는 문제를 예방.

### Editor
- 변경:
  - `Editor/BuildTools/AndroidCompanionBuildTools.Execution.cs`
    - `HandleEditorInterruptionCleanup()` 추가
    - `EditorUtility.ClearProgressBar()` 강제 정리
    - dependency download progress state / active top-level operation gate / diagnostics invalidate 를 interruption cleanup 에서 함께 reset
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
    - `OnBeforeAssemblyReload()` 와 `OnEditorQuitting()` 에 build-tool interruption cleanup 호출 추가
    - build workflow finally 가 domain reload 전에 실행되지 못한 경우에도 orphaned progress popup 이 남지 않도록 보강

### Docs
- 갱신:
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/Maintenance.RefactorLog.md`

## 2026-03-09 (Orientation Transition Flap Suppression + Reconfigure Ready Validation)

### Scope
- fullscreen/orientation 전환 중 Android authoritative `hello` 가 preferred-orientation 정규화 때문에 뒤집히지 않도록 정리.
- host dynamic reconfigure 가 `ReplaceTrack()` 직후를 성공으로 간주하지 않고, fresh decode/render evidence 가 확인된 뒤에만 `ready` 로 확정되도록 변경.
- 목표는 `dynamic_reconfigure -> stable_stream -> restart` 순서를 실제 continuity 기준으로 안정화하는 것.

### Host / Android
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactory.kt`
    - authoritative `hello.screenWidth/screenHeight` 를 preferred streaming orientation 으로 다시 뒤집지 않고, settled actual display metrics 그대로 사용
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt`
    - display transition token / `lastSettledDisplaySignature` 추가
    - actual display signature 기준 settle 및 duplicate hello suppression 강화
  - `Runtime/Host/RemoteHostService.cs`
  - `Runtime/Host/RemoteHostService.Devices.Hello.cs`
  - `Runtime/Host/RemoteHostService.Session.cs`
  - `Runtime/Host/RemoteHostService.Control.cs`
    - route-level flap suppression state, `display_change_suppressed_flap`, `display_change_settled` structured log 추가
    - `orientation_dynamic_reconfigure_track_replaced` 와 `orientation_dynamic_reconfigure_ready` 를 분리
    - pong decode/render timestamp 기준 post-`ReplaceTrack` validation window 추가
    - periodic ping cadence 와 분리된 reconfigure validation ping burst 를 추가해 false `client_ready_timeout` fallback 을 줄임
    - validation timeout 시 old stream rollback 기반 `stable_stream` fallback, 그마저 불가한 경우 restart-last-resort 로 하향
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.FrameCopy.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.cs`
    - staged reconfigure 중 old track/texture rollback 상태 유지
    - `ConfirmPendingVideoOutputReconfigureReady()` 와 old-stream rollback helper 추가

### Tests
- 변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - display-change flap coalescing 회귀 추가
    - fresh render evidence 없이는 reconfigure `ready` 가 확정되지 않는지 검증
    - `track_replaced` 직후 immediate validation probe 와 retry scheduling 회귀 추가
    - validation timeout 후 restart fallback queue 회귀 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactoryTests.kt`
    - preferred orientation 과 무관하게 authoritative `hello` dimensions 가 actual display metrics 를 유지하는지 검증
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt`
    - 단일 fullscreen/orientation transition 당 settled signature 기반 `hello` 1회와 expected signature 유지 회귀 추가

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (SignalingServer Auth-First Handshake / Lifecycle Split)

### Scope
- `SignalingServer.cs` 안에 몰려 있던 auth-first state machine 을 `PendingAuth`, `AuthenticatedTransport`, `ConnectionLifecycle` 경계로 분리.
- 외부 protocol / public facade 는 유지한 채, pending hello timeout / first-frame validation / authenticated host_state ack / authenticated-only disconnect 규칙을 내부 helper 와 state enum 으로 명시.

### Runtime
- 추가:
  - `Runtime/Signaling/SignalingServer.PendingAuth.cs`
  - `Runtime/Signaling/SignalingServer.AuthenticatedTransport.cs`
  - `Runtime/Signaling/SignalingServer.ConnectionLifecycle.cs`
- 변경:
  - `Runtime/Signaling/SignalingServer.cs`
    - public facade, accept loop, `HandleClientAsync` shell 만 남기고 partial class 로 전환
    - `ClientConnection` 에 explicit connection state enum 기반 lifecycle 추가
    - `DisconnectAsync()` 가 authenticated route 에만 적용되도록 정리
    - `Clients` / `IsClientConnected()` 가 explicit authenticated state helper 를 기준으로 동작하도록 정리
  - `Runtime/Signaling/SignalingServer.PendingAuth.cs`
    - pending socket 생성, `pending_hello_timeout`, `invalid_first_frame`, `hello_received`, `hello` 승격 처리 분리
    - `hello` 는 여전히 `MessageReceived -> ClientConnected -> host_state ack` 순서를 유지
  - `Runtime/Signaling/SignalingServer.AuthenticatedTransport.cs`
    - authenticated-only send gate / `host_state_ack_sent` 송신 분리
  - `Runtime/Signaling/SignalingServer.ConnectionLifecycle.cs`
    - `PendingHello -> Authenticated -> Closing -> Closed` 상태 전이 helper, authenticated/pending close 후처리, event notify 분리

### Tests
- 변경:
  - `Tests/EditMode/Protocol/SignalingServerTransportTests.cs`
    - pending socket 에 대한 public disconnect ignore 회귀 추가
    - authenticated client + pending socket 공존 시 broadcast 가 pending socket 을 건드리지 않는지 회귀 추가

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Documentation Inventory Cleanup)

### Scope
- 현재 구현과 문서 인벤토리 사이의 어긋남을 줄이기 위해 README / maintenance index / file map / protocol / telemetry 문서의 역할과 분류를 다시 정리.
- active spec, operational note, historical reference 를 구분해 이후 유지보수 시 잘못된 문서를 canonical source 로 읽는 위험을 낮추는 것이 목적.

### Docs
- 갱신:
  - `README.md`
    - orientation recovery 설명을 restart/renegotiation 모델에서 dynamic-reconfigure-first 기준으로 수정
    - active spec / operational note / historical note 문서 분류 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/README.md`
    - orientation change 설명을 current dynamic-reconfigure-first baseline 으로 수정
  - `Docs/AI.Maintenance.Index.md`
    - active spec / operational note / historical note 문서 상태 분류 추가
  - `Docs/Codebase.FileMap.md`
    - 문서 인벤토리에 분류 컬럼 추가
    - `AndroidBuildReliability.md`, `Streaming.Jitter.RootCause.Analysis.2026-02-25.md` 를 명시적 inventory 로 추가
  - `Docs/Architecture.Protocol.Contracts.md`
    - minimum compatibility contract vs wider DTO inventory scope 를 분리 설명
    - parity guard test 를 명시
  - `Docs/Architecture.Diagnostics.Telemetry.md`
    - `video_status`, `video_layout_mode:*`, `orientation_recovery_path:*` 의미와 parser/status 연동 규칙 추가
  - `Docs/AndroidBuildReliability.md`
    - operational note 성격과 canonical build spec 연결을 명시
  - `Docs/Architecture.Refactor.Migration.md`
  - `Docs/Streaming.Jitter.RootCause.Analysis.2026-02-25.md`
    - historical reference 성격을 문서 상단에 명시

## 2026-03-09 (Fallback UX Clarification + MainActivity Shell Split)

### Scope
- dynamic orientation recovery 이후 남아 있던 fallback UX ambiguity 를 상태 문구/문서 기준으로 정리.
- `MainActivity.kt` 를 lifecycle/view-binding/helper orchestration shell 쪽으로 한 번 더 얇게 만들고, control dispatch/hello payload/overlay snapshot/runtime error telemetry 책임을 dedicated helper 로 분리.

### Android
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionControlMessageDispatcher.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactory.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionPerformanceOverlayPresenter.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionRuntimeErrorReporter.kt`
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt`
    - helper 생성/조립 + lifecycle/view binding orchestration shell 로 축소
    - ping fast-path / main-thread handoff / router dispatch 를 `CompanionControlMessageDispatcher` 로 이관
    - stable device id/app version/screen size/preferred orientation 기반 `hello` payload 조합을 `CompanionHelloMessageFactory` 로 이관
    - performance overlay snapshot/text 조합을 `CompanionPerformanceOverlayPresenter` 로 이관
    - active session 기준 runtime error telemetry send 를 `CompanionRuntimeErrorReporter` 로 이관
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt`
    - `video_layout_mode:fit/fill` 와 `orientation_recovery_path:*` 를 user-facing 상태 문구로 명시
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupport.kt`
    - `orientation_recovery_path:*` 상태를 `video_status` telemetry 로 승격
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/values/strings.xml`
    - bars/crop 설명이 포함된 `FIT/FILL` 문구와 `dynamic_reconfigure / stable_stream / restart` recovery-path 문구 추가

### Tests
- 추가/변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionHelloMessageFactoryTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionControlMessageDispatcherTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionRuntimeErrorReporterTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionStatusTextTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupportTests.kt`

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Final-Frame Dynamic Orientation Reconfigure)

### Scope
- host capture path 를 `FinalCompositedFrameCopy` 하나로 단일화.
- `AutoMobileAspect` orientation flip 에서 같은 `sessionId` / peer 를 유지한 채 host-side dynamic resolution reconfigure 를 시도하고, 실패 시에만 stable-stream / restart fallback 으로 내려가도록 변경.
- wire protocol / session message / public setting 추가 없이 orientation recovery 주 경로를 재구성하는 것이 목적.

### Host / Android
- 변경:
  - `Runtime/Host/RemoteHostSettings.cs`
    - `VideoCaptureMode` enum 과 `captureMode` setting 제거
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs`
    - legacy `Install URP Capture Feature` recovery action 제거
  - `Editor/GameView/RemoteControlUrpCaptureFeatureInstaller.cs`
  - `Runtime/WebRTC/Capture/RemoteControlUrpCaptureFeature.cs`
    - obsolete URP capture installer / renderer feature 제거
  - `Runtime/Host/Session/SessionRouteCoordinator.cs`
    - orientation flip / area-delta 를 `DynamicReconfigure` vs `RestartLastResort` 로 분기
  - `Runtime/Host/RemoteHostService.Devices.Hello.cs`
    - `HandleHello()` 가 orientation display change 를 받았을 때 `orientation_dynamic_reconfigure_started` 를 queue 하고, unhealthy case 만 restart fallback 으로 보냄
  - `Runtime/Host/RemoteHostService.Session.cs`
    - deferred dynamic video reconfigure queue / lifecycle / resolution state update 추가
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture*.cs`
    - fallback capture path 제거
    - staged final-frame capture + `RTCRtpSender.ReplaceTrack()` 기반 dynamic reconfigure lifecycle 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcRemoteVideoPlayoutController.kt`
    - explicit `RtcVideoLayoutMode(FIT/FILL)` + `RtcVideoLayoutPolicy` 추가
    - reconfigured stream dimension 또는 fallback continuity path 모두에서 `video_layout_mode:*` status 를 유지
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupport.kt`
    - `video_layout_mode:*` 를 `video_status` telemetry 로 승격
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt`
    - `video_layout_mode:fit/fill` 을 user-facing status text 로 매핑

### Tests
- 추가/변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - eligible orientation flip / area-delta 는 `DynamicReconfigure`, unhealthy case 는 restart-last-resort 로 가는지 회귀 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt`
    - non-fullscreen FIT, fullscreen same-aspect FILL, fullscreen large-mismatch FIT playout policy 회귀 추가

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
  - `Docs/AI.Editor.Settings.Spec.md`
  - `Docs/TransportProfile.LAN.LowLatency.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Explicit Stop/Start Input Channel Recovery)

### Scope
- editor 에서 `Stop Session -> Start Session` 을 빠르게 반복했을 때 영상은 복구되지만 input data channel 만 죽어 있던 경로를 정리.
- explicit stop 이후 Android RTC/data-channel teardown 이 다음 session bootstrap 과 겹치지 않게 만드는 것이 목적.

### Android
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcInputChannelMux.kt`
    - input data channel teardown 시 dispose 전에 explicit `close()` 를 호출해 SCTP/data-channel close 를 더 명확히 수행
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcPeerConnectionFacade.kt`
    - `close()` 가 worker-thread dispose block 완료를 bounded wait 로 한 번 drain 하도록 정리
    - explicit stop 직후 새 session start 가 old peer/data-channel disposal 과 겹쳐 stale input channel state 를 남기지 않게 조정

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Maintenance.RefactorLog.md`

## 2026-03-09 (Auth-First Connectivity Regression Recovery)

### Scope
- auth-first route model 도입 후 생긴 USB loopback standby 회귀를 복구.
- standby start 직후 `adb reverse` priming, fallback standby port reverse mapping, handshake-stage observability 를 실제 연결 복구 흐름에 맞게 고정.

### Host / Editor / Android
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
    - standby start 직후 one-shot `adb reverse` prime intent 를 세우고, 첫 editor update maintenance tick 에서만 즉시 실행
    - authenticated route 가 없을 때만 reverse prime/recovery 를 유지하고, auto-start waiting reason 을 selected-route authentication 기준으로 고정
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Execution.cs`
    - configured standby base port range 와 active fallback standby port range 를 모두 device-side reverse mapping 후보로 잡아 active standby port 하나로 reverse
  - `Runtime/Signaling/SignalingServer.cs`
    - `tcp_accept_pending`, `hello_received`, `host_state_ack_sent`, `pending_hello_timeout`, `invalid_first_frame` structured log 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteController.kt`
    - handshake failure reason 을 `connect_failure` / `pending_hello_timeout` / `host_state_missing` 로 분리
    - actual handshake completion 시 `loopback_candidate_authenticated` 를 structured log 로 남기고, pre-handshake socket error 를 connect failure 로 분류
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoop.kt`
    - standby-start burst window 유지
    - connect failure 는 짧은 backoff, pending hello timeout 은 긴 handshake backoff 로 분리
    - structured standby loopback connect/timeout logs 정리

### Tests
- 추가/변경:
  - `Tests/EditMode/Protocol/SignalingServerTransportTests.cs`
    - invalid first frame 가 authenticated route/device churn 없이 drop 되는지 회귀 추가
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - standby reverse port mapping 이 configured/fallback 후보를 active port 로 모두 묶는지 검증
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlRouteControllerTests.kt`
    - streaming reconnect handshake timeout reason 회귀 보강
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoopTests.kt`
    - connect failure short backoff 회귀 추가

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Hello-Authoritative Route Authentication + Probe Churn Removal)

### Scope
- connected Android device 상태에서 Play-mode 진입 시 발생하던 `remote_eof` signaling churn, fake route/device registration, delayed auto-start 지연을 줄이기 위해 control route authority 시점을 `hello` 기준으로 재정의.
- Android standby loop 의 raw TCP reachability probe 를 제거하고, 실제 control handshake 성공만 route 성공으로 간주하도록 정리.

### Host / Editor / Android
- 변경:
  - `Runtime/Signaling/SignalingServer.cs`
    - TCP accept 직후 socket 을 pending unauthenticated 상태로 유지
    - 첫 유효 inbound frame 을 `hello` 로 강제하고, 그 이후에만 authenticated route 로 승격
    - authenticated route 에만 `host_state` ack, `SendAsync`, `BroadcastAsync`, `ClientConnected/Disconnected` 를 적용
    - pending hello timeout 을 1.0s 로 두고 unauthenticated drop 은 기본 route log surface 에서 숨김
  - `Runtime/Host/RemoteHostService.Devices.Hello.cs`
    - `OnClientConnected` 는 authenticated route log 만 남기고, 실제 device registry 갱신은 `HandleHello` 에서만 수행
    - authenticated route 종료만 `route_closed_authenticated` 로 기록
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Resolution.cs`
    - Play-mode 진입 시 staged bootstrap 을 유지하되, authenticated route 가 확인되기 전에는 GameView resolution 과 auto-start session bootstrap 을 깊게 진행하지 않도록 정리
    - standby start 직후 첫 editor update 에서 동기 `adb reverse` recovery 를 바로 실행하지 않도록 초기 maintenance 시점을 늦춤
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoop.kt`
    - `isTcpPortReachable()` 기반 raw TCP pre-probe 제거
    - loopback fallback 을 handshake-authoritative connect attempt 로 전환
    - 마지막 성공 endpoint 우선, handshake timeout backoff, single outstanding connect attempt 정책 추가

### Tests
- 추가/변경:
  - `Tests/EditMode/Protocol/SignalingServerTransportTests.cs`
    - `hello` 이후에만 authenticated `host_state` 를 받고, raw TCP connect without hello 는 device/auth/log churn 을 만들지 않는지 검증
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - `OnClientConnected` 만으로 route/device 가 생성되지 않는지 검증
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoopTests.kt`
    - single outstanding loopback connect, last-successful endpoint priority, handshake backoff 회귀 추가

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`

## 2026-03-09 (Display-Change Restart Root Cause Documentation)

### Scope
- fullscreen/orientation transition 정상화 이후, 실제 문제 원인과 authoritative restart flow 를 spec 문서에 명시.
- same-orientation fullscreen 과 orientation flip 이 왜 서로 다른 경로를 타는지, stale pong / old-peer reuse 문제가 무엇이었는지 문서 기준으로 정리.

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
    - fullscreen/orientation restart 문제의 증상, 원인, current authoritative flow, 로그 해석 기준 추가
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
    - current restart-path baseline 이 session-scoped milestone + Android RTC client recreation 기준으로 정상화되었음을 명시

### Notes
- 이번 항목은 제품 코드 변경이 아니라 문서 정합성 보강이다.
- orientation flip 후 남는 지연은 이제 false-ready/stale-session artifact 와 분리해서 해석해야 한다.

## 2026-03-09 (RTC Bootstrap Staging + Interruption Safety Audit + Seamless Orientation Design)

### Scope
- 남아 있던 `P1_SOON` backlog 중 RTC bootstrap blocking 완화, interruption-safe cleanup 정리, restart-based orientation latency common-case 단축을 처리.
- `P2_LATER` seamless orientation recovery 는 제품 코드 전환 대신 설계 문서와 future backlog 재편으로 마감.

### Editor / Host / Android
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
    - `EnteredPlayMode` 에서 즉시 깊은 session start 를 수행하지 않고 staged next-tick bootstrap 으로 넘김
    - assembly reload / editor quit 시 bootstrap interruption cleanup 로그 추가
  - `Runtime/Host/RemoteHostService.Session.cs`
  - `Runtime/Host/RemoteHostService.Control.cs`
  - `Runtime/Host/RemoteHostService.Devices.Hello.cs`
  - `Runtime/Host/RemoteHostService.Lifecycle.cs`
  - `Runtime/Host/RemoteHostService.State.cs`
    - session bootstrap milestone log (`session_bootstrap_started`, `webrtc_session_created`, `offer_requested`, `offer_sent`, `answer_applied`, `first_frame_*`) 추가
    - stop/fault/standby stop 시 pending deferred start/restart state 와 bootstrap timing state 를 함께 정리
    - display-change debounce 를 제거하고 duplicate coalescing 만 유지
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Negotiation.cs`
    - `Start()` 는 initial offer kickoff 을 다음 tick 으로 넘기고 offer/answer milestone status 를 명시적으로 발행
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcPeerConnectionFacade.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcClient.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionIdentityPolicy.kt`
    - EGL/PeerConnectionFactory/peer 생성 을 dedicated worker thread 로 이동
    - peer 준비 전 offer/ICE pending queue 추가
    - 새 `sessionId` 수신 시 old `RtcClient` 를 닫고 새 peer/bootstrap 으로 재시작하도록 정리
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntime.kt`
    - first decoded/rendered frame milestone status 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt`
    - settled signature 가 이미 확보된 경우 orientation settle delay 를 우회하고 즉시 single hello path 를 사용
    - transition verbose log 에 `elapsedMs` 추가

### Build / Safety
- 변경:
  - `Editor/BuildTools/AndroidCompanionBuildTools.Execution.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Workflow.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Execution.cs`
    - top-level Android 작업 완료/실패/중단 후 diagnostics invalidate + interruption safety log 추가
    - restart ADB / install / run 후 stale cached ADB probe 를 비우도록 정리

### Tests
- 추가/변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - session stop 시 pending recovery/bootstrap state cleanup 회귀 추가
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - post-operation diagnostics helper 가 cached ADB probe 를 정리하는지 검증
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt`
    - display transition settled log 에 elapsed marker 가 남는지 검증

### Docs
- 추가:
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Display Transition Recovery + Editor UX Cleanup)

### Scope
- fullscreen/orientation 전환 중 `hello -> display_change -> restart` churn 을 줄여 체감 복구 시간을 단축.
- editor Dashboard/Build surface 를 neutral-first chrome, width-first layout, task-first next-step flow 로 정리.

### Android / Host Session
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt`
    - fullscreen enter/exit/config change 를 display-transition token 으로 묶고 settled signature 기준 single hello refresh 로 정리
    - orientation 이 실제로 바뀌지 않는 fullscreen toggle 은 `hello_refresh_suppressed` 로 끝나도록 조정
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionActivityComponentFactory.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt`
    - fullscreen verbose transition logging wiring 추가
  - `Runtime/Host/RemoteHostService.cs`
    - display-change restart debounce 를 단축
  - `Runtime/Host/RemoteHostService.Session.cs`
    - duplicate display-change restart queue 를 coalesce 하고 display-change 전용 log reason 을 명시

### Editor UI
- 변경:
  - `Editor/UI/Window/RemoteControlWindow.Models.cs`
    - Dashboard/Build `Next Step` action policy 추가
  - `Editor/UI/Window/RemoteControlWindow.Chrome.cs`
    - neutral-first surface token, rectangular badge/button, width-first key/value/card layout 으로 전환
  - `Editor/UI/Window/RemoteControlWindow.cs`
    - tab selected chrome 을 neutral + active border 방식으로 정리
  - `Editor/UI/Window/RemoteControlWindow.Header.cs`
    - header copy 와 status badge styling 단순화
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Overview.cs`
    - Dashboard 를 next-step + task-flow group 중심으로 재구성
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs`
    - Build 탭에 next-step CTA 를 추가하고 primary workflow 와 recovery surface 의 위계를 더 명확히 함
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.Helpers.cs`
    - timeline tone source 를 border semantics 기준으로 정리

### Tests
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt`
    - same-orientation fullscreen toggle no-hello, orientation transition single-settled-hello 회귀 추가
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - duplicate display-change restart coalescing 로그 회귀 추가
  - `Tests/EditMode/RemoteControlWindowUiPolicyTests.cs`
    - dashboard/build next-step policy와 neutral button surface 회귀 추가

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Build Flow Cleanup + Session/Liveness Stabilization)

### Scope
- Android build backlog의 남은 `P1/P2` 항목을 정리.
- Build tab action 계층, hybrid `Run App`, idle 자동 ADB probe, AGP compatibility advisory를 diagnostics/source-of-truth 로 반영.
- host first-session fresh-hello gate, Android streaming reconnect watchdog, cross-runtime liveness budget을 정렬.

### Editor Build / UI
- 변경:
  - `Editor/BuildTools/AndroidBuildContracts.cs`
    - `AndroidBuildDiagnosticsModel`에 `CanRunCurrentBuild`, `CanRunInstalledApp`, `RunCurrentBuildReason`, `RunInstalledAppReason`, `RunModeSummary`, `CompatibilityAdvisory` 추가
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.cs`
    - toolchain service가 compatibility advisory summary를 facade로 노출
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.Diagnostics.cs`
    - idle 상태에서 자동 ADB probe, hybrid run readiness, compatibility advisory cache 조립으로 갱신
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.Workflow.cs`
    - workflow facade의 `CanRunApp`를 static hybrid semantics와 직접 맞춤
  - `Editor/BuildTools/AndroidCompanionBuildTools.Workflow.cs`
    - `Run App`이 current build/install path 와 installed-app-only fallback 을 구분하도록 재정렬
  - `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Sdk.cs`
    - root Gradle AGP version 기반 non-blocking compatibility advisory 계산 추가
  - `Editor/UI/Window/RemoteControlWindow.cs`
  - `Editor/UI/Window/RemoteControlWindow.Header.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs`
    - Build/Dashboard가 primary workflow 와 recovery tools 를 분리하고 hybrid run/advisory 상태를 표시하도록 갱신

### Host / Android Session
- 변경:
  - `Runtime/Host/RemoteDeviceInfo.cs`
  - `Runtime/Signaling/SignalingServer.cs`
    - route/client 에 hello freshness stamp + display signature 저장
  - `Runtime/Host/Session/SessionRouteCoordinator.cs`
    - first auto-resolution start 에 fresh hello 가 필요한지 판단하는 gate 추가
  - `Runtime/Host/RemoteHostService.cs`
    - host active-controller disconnect grace 확장 + deferred fresh-hello start state 추가
  - `Runtime/Host/RemoteHostService.Devices.cs`
  - `Runtime/Host/RemoteHostService.Devices.Hello.cs`
    - connect/hello 에서 freshness/display baseline stamp 동기화
  - `Runtime/Host/RemoteHostService.Session.cs`
    - fresh hello 도착 전 첫 세션 시작을 짧게 defer 하고 timeout fallback 경로를 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteSupport.kt`
    - standby vs streaming reconnect timeout policy helper 추가
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteController.kt`
    - streaming reconnect 에서도 handshake watchdog 이 실제 arm 되고 timeout 시 fast reconnect recovery 로 내려가도록 수정

### Tests
- 추가:
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - idle auto ADB probe behavior + AGP/compileSdk advisory 검증
  - `Tests/EditMode/RemoteControlWindowUiPolicyTests.cs`
    - installed-app-only build summary/warning 정책 검증
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - fresh-hello start gate + host grace vs Android reconnect watchdog 관계 검증
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/ControlRouteTimingPolicyTests.kt`
    - standby vs streaming handshake/stale budget 선택 검증
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlRouteControllerTests.kt`
    - active-stream reconnect handshake timeout recovery 검증
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/build.gradle.kts`
    - `kotlinx-coroutines-test` 추가로 controller watchdog 테스트 지원

### Docs
- 갱신:
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Editor UI Backlog Closure + Protocol Parity Guard)

### Scope
- 남아 있던 editor UI backlog를 `UI Toolkit` 기반으로 정리.
- `Dashboard` 중심 정보 구조, height-aware layout policy, core/advanced value tier를 도입.
- Unity/Android/iOS control/input 계약 drift를 빠르게 잡는 parity guard를 추가.

### Editor UI
- 변경:
  - `Editor/UI/Window/RemoteControlWindow.cs`
    - `CreateGUI()` 기반 UI Toolkit shell, view-state 조합, tab dispatch, layout-mode refresh 중심으로 재구성
  - `Editor/UI/Window/RemoteControlWindow.Models.cs`
    - layout mode, value tier, view-state, profiler graph density policy 추가
  - `Editor/UI/Window/RemoteControlWindow.Chrome.cs`
    - IMGUI chrome cache 대신 section card / summary card / status badge / action button UI Toolkit primitive로 교체
  - `Editor/UI/Window/RemoteControlWindow.Header.cs`
    - large metric header 제거, compact status badge strip + meta line으로 축소
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Overview.cs`
    - `Overview`를 `Dashboard` home surface로 재구성
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs`
    - workflow summary/actions 중심 기본 surface + diagnostics foldout으로 재구성
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Settings*.cs`
    - core setup와 advanced runtime/network/build override를 분리한 UI Toolkit settings surface로 재구성
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Devices*.cs`
    - global host action 중복 제거, device/route/session decision 전용 surface로 정리
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Logs.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler*.cs`
    - logs/profiler도 UI Toolkit 기반으로 통일

### Protocol Guard
- 추가:
  - `Tests/EditMode/Protocol/ProtocolParityGuardTests.cs`
  - `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputBinaryProtocolConstants.swift`
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/ControlMessage.kt`
    - `clientId` 추가로 Unity DTO와 직렬화 필드 정렬
  - `CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Protocol/ControlMessage.swift`
    - Unity control contract 전체 optional field set으로 확장

### Tests
- 추가:
  - `Tests/EditMode/RemoteControlWindowUiPolicyTests.cs`
  - `Tests/EditMode/Protocol/ProtocolParityGuardTests.cs`
- 검증 범위:
  - width/height 기반 layout mode 분기
  - core vs advanced value visibility 정책
  - profiler graph density policy
  - Unity/Android/iOS control contract field parity
  - Unity/Android/iOS input protocol header/message type parity

### Docs
- 갱신:
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/AI.Editor.Settings.Spec.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Android Companion P2 Backlog Closure)

### Scope
- 남겨뒀던 Android companion `P2_LATER` 두 항목을 마감.
- `MainActivity`의 callback/wiring 조립 책임을 helper factory로 이동.
- fullscreen/floating-anchor/control-router에 대한 JVM/Robolectric 회귀 테스트를 추가.

### Android Companion
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionActivityComponentFactory.kt`
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt`
    - view bind 후 session/control/standby/router/overlay/input bridge를 factory로 조립하는 lifecycle shell로 축소
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFloatingAnchorController.kt`
    - 추가 Robolectric 검증 기준에 맞춰 shell/controller 경계를 문서화

### Tests
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlMessageRouterTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/ui/CompanionUiControllersRobolectricTests.kt`
- 검증 범위:
  - host control message type별 router dispatch contract
  - fullscreen mode picker enter/exit shell behavior
  - floating anchor default position restore + fullscreen menu gating

### Docs
- 갱신:
  - `CompanionApps~/Android/UnityRemoteCompanion/README.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Settings Regression + Signaling Transport Coverage)

### Scope
- 남겨뒀던 `P1_SOON` follow-up 두 개를 처리.
- Settings split 후 저장/diagnostics 경계 회귀를 EditMode 테스트로 고정.
- TCP signaling transport의 직접 테스트를 추가하고, 더 이상 사용되지 않는 discover resolver contract를 정리.

### Runtime / Editor
- 변경:
  - `Runtime/Signaling/SignalingServer.cs`
    - 사용되지 않던 `DiscoverJsonResolver` contract 제거
  - `Runtime/Host/RemoteHostService.Lifecycle.cs`
    - signaling server 조립에서 stale discover resolver wiring 제거

### Tests
- 추가:
  - `Tests/EditMode/RemoteControlWindowSettingsRegressionTests.cs`
  - `Tests/EditMode/Protocol/SignalingServerTransportTests.cs`
- 검증 범위:
  - Settings runtime-only save는 diagnostics cache를 유지
  - Settings build change는 diagnostics invalidation을 발생
  - streaming preset이 관련 runtime field cluster를 함께 갱신
  - signaling TCP initial `host_state`, direct send, broadcast, disconnect

### Docs
- 갱신:
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Editor Settings + Android BuildTools + Capture + Profiler Follow-up)

### Scope
- 남아 있던 editor settings/buildtools/runtime capture/profiler backlog를 partial 분리로 정리.
- Android companion JVM test 범위를 Robolectric UI/resource 경계까지 확장.
- 관련 AI spec/file map/README/TODO backlog를 새 partial 구조 기준으로 동기화.

### Editor / Runtime
- 추가:
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.ConnectionRuntime.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.Streaming.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.Build.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.Diagnostics.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.Workflow.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.Download.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Probe.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.Execution.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.FrameCopy.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.Fallback.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.Lifecycle.cs`
  - `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.Analysis.cs`
- 변경:
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.cs`
    - settings tab orchestration shell + single save/invalidation path만 유지
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.cs`
    - service registry 조합과 compatibility adapter만 유지
  - `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.cs`
    - dependency verification/checksum 상태 경계만 유지
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.cs`
    - public adb summary/reverse entrypoint shell만 유지
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.cs`
    - capture strategy selection + shared state shell만 유지
  - `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.cs`
    - sample/history buffer ownership만 유지

### Android Tests
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/AndroidCompanionUiRobolectricTests.kt`
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/build.gradle.kts`
    - Robolectric + Android resources 포함 unit-test 설정 추가

### Docs
- 갱신:
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/AI.Editor.Settings.Spec.md`
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `CompanionApps~/Android/UnityRemoteCompanion/README.md`
  - `TODOS.md`

## 2026-03-09 (Android Companion Follow-up Batch 1)

### Scope
- Android companion shell에 남아 있던 app config/manual-connect/status/crash 책임을 helper 경계로 정리.
- `CompanionControlRouteController`, `CompanionStandbyLoop`, `CompanionSessionRuntime`가 resource-backed status/helper modules를 직접 사용하도록 정렬.
- Android app 모듈에 pure helper 대상 JVM unit test 경로를 추가하고 Android docs/file map/TODO backlog를 현재 구조 기준으로 동기화.

### Android Companion
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionAppConfig.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionStatusText.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionManualConnectController.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/CompanionErrorTelemetrySupport.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteSupport.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupport.kt`
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt`
    - lifecycle + view wiring + host message 진입 shell만 남기고 config/manual-connect/overlay/crash helper를 조립하도록 정리
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionControlRouteController.kt`
    - control facade는 유지하고 reconnect/heartbeat/watchdog/status formatting을 helper에 위임
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionStandbyLoop.kt`
    - auto detect/status 문구를 resource-backed status helper 경유로 통일
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntime.kt`
    - host runtime hint normalize, RTC telemetry mapping, sensor lifecycle helper를 사용하도록 정리
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFullscreenController.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/CompanionFloatingAnchorController.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/ui/QuickActionOverlayController.kt`
    - fullscreen/quick-action/content-description 문자열과 preference key defaults를 shared config/resource 기준으로 통일
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/layout/activity_main.xml`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/res/values/strings.xml`
    - main screen/manual connect/status/quick action/performance overlay 문자열 resource 추가

### Tests
- 추가:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/TestStringResolver.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionManualConnectControllerTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionStatusTextTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionPerformanceOverlayFormatterTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/CompanionErrorTelemetryFormatterTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionSessionRuntimeSupportTests.kt`
  - `CompanionApps~/Android/UnityRemoteCompanion/app/src/test/java/com/clerin/unity/remote/companion/session/CompanionControlRouteSupportTests.kt`
- 변경:
  - `CompanionApps~/Android/UnityRemoteCompanion/app/build.gradle.kts`
    - Android app module local JVM test dependency(`junit:junit:4.13.2`) 추가

### Docs
- 갱신:
  - `CompanionApps~/Android/UnityRemoteCompanion/README.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/Maintenance.RefactorLog.md`
  - `TODOS.md`

## 2026-03-09 (Runtime WebRTC + Device Partial Follow-up)

### Scope
- `WebRtcHostSession`에 남아 있던 negotiation/capture/video policy/input/stats 책임을 partial 파일로 재분리.
- `RemoteHostService.Devices`에 남아 있던 registry/hello/route policy 책임을 세 갈래 partial로 재정렬.
- public 계약, signaling/control schema, runtime host wiring은 유지하고 source-of-truth ownership과 EditMode helper coverage만 확장.

### Runtime
- 추가:
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Negotiation.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Capture.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.VideoPolicy.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Input.cs`
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.Stats.cs`
  - `Runtime/Host/RemoteHostService.Devices.Hello.cs`
  - `Runtime/Host/RemoteHostService.Devices.Routes.cs`
- 변경:
  - `Runtime/WebRTC/HostSession/WebRtcHostSession.cs`
    - root shell + public entrypoint + shared cross-part state만 유지
  - `Runtime/Host/RemoteHostService.Devices.cs`
    - device snapshot/readiness/upsert shell만 유지

### Tests
- 변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - resolution normalize, H.264 preference ordering, codec fallback helper 검증 추가
    - `ResolveConnectionPath` 분류 검증 추가
    - superseded route prune scoring/retention 회귀 검증 추가
    - `HandleHello` route prune 회귀 검증 추가

### Docs
- 갱신:
  - `Docs/Codebase.FileMap.md`
  - `Docs/Architecture.Host.Pipeline.md`
  - `TODOS.md`

## 2026-03-09 (Android Toolchain Partial Follow-up)

### Scope
- `AndroidCompanionBuildTools.Toolchain.cs`에 남아 있던 resolve/sdk/cache 책임을 partial 파일로 재분리.
- public/internal 계약, Build UI 동작, EditMode test hook 시그니처는 유지하고 source-of-truth ownership만 재배치.

### Editor Build/UI
- 추가:
  - `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Resolve.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.Sdk.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.GradleCache.cs`
- 변경:
  - `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.cs`
    - 공용 상수, toolchain shell, public summary/readiness API, shared helper만 유지
    - toolchain path resolve/validate, SDK/package/license 판정, local Gradle cache warm-up 구현은 새 partial로 이동

### Tests
- 코드 변경 없음:
  - 기존 `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs` coverage와 helper 시그니처를 유지해 compileSdk/toolchain/package/license/cache 계약을 계속 고정

### Docs
- 갱신:
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-09 (RemoteHostService Partial Split)

### Scope
- `RemoteHostService`에 남아 있던 lifecycle/device/control/session/state/tick 책임을 partial 파일로 분리.
- `HostRuntimeServices` public/internal 계약은 유지하고, `RemoteHostService`는 root shell + shared state + wiring만 남김.

### Runtime
- 추가:
  - `Runtime/Host/RemoteHostService.Lifecycle.cs`
  - `Runtime/Host/RemoteHostService.Tick.cs`
  - `Runtime/Host/RemoteHostService.Devices.cs`
  - `Runtime/Host/RemoteHostService.Control.cs`
    - pong milestone 은 active `sessionId` 와 일치하는 응답만 반영해 stale session pong 가 새 bootstrap 로그를 오염시키지 않도록 정리
  - `Runtime/Host/RemoteHostService.Session.cs`
  - `Runtime/Host/RemoteHostService.State.cs`
- 변경:
  - `Runtime/Host/RemoteHostService.cs`
    - public facade, shared state, constructor wiring, `Dispose`만 유지
    - standby/discovery, route registry, control handling, deferred lifecycle, host-state/fault broadcast 구현은 partial로 이동
  - `Runtime/Host/HostRuntimeServices.cs`
    - 계약 변경 없이 새 partial ownership을 source-of-truth로 계속 위임

### Tests
- 변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - physical device dedupe + USB 우선 route aggregation 검증 추가
    - route detail priority ordering 검증 추가
    - deferred restart debounce/runtime-not-ready 회귀 검증 추가
    - `host_state` payload runtime hint 유지 검증 추가
    - active controller reconnect rebind/grace clear 검증 추가

### Docs
- 갱신:
  - `Docs/Architecture.Host.Pipeline.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-09 (Editor Bootstrap Partial Split)

### Scope
- `RemoteHostEditorBootstrap.cs`에 섞여 있던 lifecycle/session/resolution/preferences 책임을 partial 파일로 분리.
- public static facade는 유지하고, editor bootstrap 내부 정리만 수행.

### Editor Build/UI
- 추가:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Resolution.cs`
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.Preferences.cs`
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.cs`
    - `[InitializeOnLoad]`, settings/build settings cache, `SelectedDeviceId`, `Host`만 남김
    - lifecycle hook/session retry/resolution sync/EditorPrefs persistence는 partial helper로 이동

### Tests
- 변경:
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - preferred route map reload 회귀 검증 추가
    - prepared-play intent one-shot consume 검증 추가
    - standby resume intent one-shot consume 검증 추가
    - selected device 변경 시 resolution signature reset 검증 추가

### Docs
- 갱신:
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-09 (Android BuildTools Service Boundary Refactor)

### Scope
- `AndroidCompanionBuildTools` 단일 파일에 섞여 있던 workflow/toolchain/adb/dependency/output/process 책임을 partial 파일로 재정렬.
- public facade(`OperationService`, `EnvironmentService`, `ArtifactsService`, `DiagnosticsService`, `WorkflowService`)는 유지하면서, 내부 source-of-truth 를 `Toolchain/Dependency/Adb/Output` service 로 분리.

### Editor Build/UI
- 추가:
  - `Editor/BuildTools/AndroidCompanionBuildTools.Workflow.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Output.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Toolchain.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Adb.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Dependencies.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Process.cs`
- 변경:
  - `Editor/BuildTools/AndroidBuildContracts.cs`
    - internal `IAndroidBuildToolchainService`, `IAndroidBuildDependencyService`, `IAndroidBuildAdbService`, `IAndroidBuildOutputService` 추가
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.cs`
    - internal source-of-truth service 먼저 조립
    - `EnvironmentService`, `ArtifactsService` 를 compatibility adapter 로 축소
    - `DiagnosticsService`, `WorkflowService` 가 mixed static facade 대신 internal service 조합을 직접 사용
  - `Editor/BuildTools/AndroidCompanionBuildTools.cs`
    - root shell + `OpenWindow()` facade만 유지

### Tests
- 변경:
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - compatibility adapter path/summary parity 검증 추가
    - deferred ADB diagnostics 회귀 검증 추가
    - static facade 와 `WorkflowService` readiness reason parity 검증 추가

### Docs
- 갱신:
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-09 (Window Controller Partial Split)

### Scope
- `RemoteControlWindowController.cs`에 남아 있던 log/profiler 유지보수 책임을 partial 파일로 분리.
- 최근 `RemoteControlWindow` partial 분리 흐름에 맞춰 controller도 root/common state와 feature helper를 파일 단위로 정렬.

### Editor Build/UI
- 추가:
  - `Editor/UI/Window/Controller/RemoteControlWindowController.Logs.cs`
  - `Editor/UI/Window/Controller/RemoteControlWindowController.Profiler.cs`
- 변경:
  - `Editor/UI/Window/Controller/RemoteControlWindowController.cs`
    - attach/detach, repaint, selected state, route preference proxy 같은 root controller 책임만 유지
    - log queue flush/enqueue와 profiler sample/parser 책임은 partial helper로 이동

### Docs
- 갱신:
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-09 (Window Controller/Chrome + Host Facade Services)

### Scope
- `RemoteControlWindow.cs`에서 남아 있던 header/chrome/log/profiler/device helper 책임을 root file 밖으로 이동.
- `RemoteControlWindowController`가 log/profiler buffer와 host event attach/detach를 직접 소유하도록 확장.
- `RemoteHostService` public facade 위에 standby/device/session/state-broadcast service와 typed control handler/context 경계를 추가.

### Editor Build/UI
- 추가:
  - `Editor/UI/Window/RemoteControlWindow.Models.cs`
  - `Editor/UI/Window/RemoteControlWindow.Chrome.cs`
  - `Editor/UI/Window/RemoteControlWindow.Header.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Devices.Helpers.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.Helpers.cs`
- 변경:
  - `Editor/UI/Window/RemoteControlWindow.cs`
    - lifecycle + toolbar + active tab dispatch + serialized settings bootstrap만 유지
  - `Editor/UI/Window/Controller/RemoteControlWindowController.cs`
    - pending log queue, log window, profiler sample/event/jitter buffer, route/selection proxy, repaint 요청을 직접 소유
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs`
    - 공용 chrome/style helper를 `RemoteControlWindowChrome` 경유로 사용
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Logs.cs`
    - log source를 controller로 전환
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.cs`
    - profiler window state/source를 controller로 전환

### Runtime
- 추가:
  - `Runtime/Host/HostRuntimeServices.cs`
- 변경:
  - `Runtime/Host/Interfaces.cs`
    - `IHostStandbyLifecycleService`, `IHostDeviceRegistry`, `IHostSessionOrchestrator`, `IHostStateBroadcastService` 추가
  - `Runtime/Host/RemoteHostService.cs`
    - public facade가 내부 service wrapper를 통해 standby/device/session/state-broadcast 책임을 호출하도록 정리
    - `ControlMessageRouter` 등록이 typed handler + `HostControlContext` 기반으로 변경

### Tests
- 변경:
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`
    - `RemoteControlWindowController` log/profiler/repaint 회귀 검증 추가
    - typed control handler delegate wiring 검증 추가

### Docs
- 갱신:
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/Architecture.Host.Pipeline.md`
  - `Docs/Codebase.FileMap.md`

## 2026-03-08 (Editor Build/UI Settings+Services Split)

### Scope
- Android build 설정을 runtime settings 에서 editor-only asset 으로 분리.
- Android build public entry/UI를 service 경계(`Operation/Environment/Artifacts/Diagnostics/Workflow`) 뒤로 재정렬.
- `RemoteControlWindow` 공통 상태를 controller로 분리하고 탭 entry renderer 를 partial 파일로 분리.

### Editor Build/UI
- 추가:
  - `Editor/RemoteControlEditorBuildSettings.cs`
  - `Editor/BuildTools/AndroidBuildContracts.cs`
  - `Editor/BuildTools/AndroidCompanionBuildTools.Services.cs`
  - `Editor/UI/Window/Controller/RemoteControlWindowController.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Overview.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Devices.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Profiler.cs`
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Logs.cs`
- 변경:
  - `Editor/Bootstrap/RemoteHostEditorBootstrap.cs`
    - runtime settings 와 별도로 `BuildSettings` 자산 로드 추가
  - `Editor/Settings/RemoteHostEditorSettingsUtility.cs`
    - `LoadOrCreateBuildSettingsAsset()` 추가
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Build.cs`
    - `BuildDiagnosticsSnapshot` 제거
    - `AndroidBuildDiagnosticsModel` + `DiagnosticsService` 기반으로 전환
  - `Editor/UI/Window/Tabs/RemoteControlWindow.Settings.cs`
    - runtime/build `SerializedObject` 분리
    - Android build 섹션이 `RemoteControlEditorBuildSettings` 를 직접 편집하도록 변경
  - `Editor/UI/Window/RemoteControlWindow.cs`
    - lifecycle + toolbar + tab dispatch 중심으로 축소
  - `Editor/BuildTools/AndroidCompanionBuildTools.Execution.cs`
    - menu/CLI entry가 `WorkflowService` facade를 통해 실행되도록 정리
  - `Editor/BuildTools/AndroidCompanionBuildTools.cs`
    - Android build 설정 조회를 `RemoteControlEditorBuildSettings` 로 전환

### Runtime
- 변경:
  - `Runtime/Host/RemoteHostSettings.cs`
    - Android build 전용 serialized 필드 제거

### Tests
- 변경:
  - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - build settings normalization 대상이 `RemoteControlEditorBuildSettings` 로 변경
    - configured APK path 가 editor build settings 를 따르는지 검증 추가

### Docs
- 갱신:
  - `Docs/AI.Editor.AndroidBuild.Spec.md`
  - `Docs/AI.Editor.BuildUi.Spec.md`
  - `Docs/AI.Editor.Settings.Spec.md`
  - `Docs/AI.Editor.SafetyGuards.Spec.md`
  - `Docs/AI.Maintenance.Index.md`
  - `Docs/Codebase.FileMap.md`
  - `README.md`

## 2026-02-26 (App+Editor Reconnect/Status Modularization)

### Scope
- Android control route health 판단을 `MainActivity`에서 분리해 reconnect 정책 변경 영향을 축소.
- Editor WebRTC/status 파싱 유틸을 `RemoteControlWindow`에서 분리해 UI/파싱 책임을 분리.
- reconnect 루프 원인 분석 중 추가했던 stale route 강제 recycle/close-hint 경로를 정리.

### Android Companion
- 추가:
  - `session/ControlRouteHealthTracker.kt`
- 변경:
  - `MainActivity.kt`
    - route health 관련 상태(`last inbound`, `last heartbeat tx`)를 tracker로 이관
    - `isControlRouteOperational` 판단을 tracker 호출로 단순화
    - stale route 강제 recycle 경로 제거
    - `hello.error=prev_control_close:*` 힌트 경로 제거

### Host/Editor
- 변경:
  - `Runtime/Host/RemoteHostService.cs`
    - `hello` 로그 close-hint 출력 제거
  - `Editor/UI/Window/RemoteControlWindow.cs`
    - status 파싱 메서드 블록 제거 후 유틸 호출로 전환
- 추가:
  - `Editor/UI/Diagnostics/RemoteControlStatusParsing.cs`

### Docs
- 갱신:
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Host.Pipeline.md`
  - `Docs/Codebase.FileMap.md`

## 2026-02-25 (Core+Android Pipeline Modularization)

### Scope
- Host tick/control/latency/policy 내부 책임을 모듈 인터페이스 중심으로 분리.
- Android Companion에서 session/input/telemetry/UI 책임을 `MainActivity` 외부 모듈로 분리.
- RtcClient 내부에서 input channel mux/decoded jitter collector를 독립 컴포넌트로 분리.
- jitter telemetry를 `schema=v2` 중심으로 정리하고 Editor profiler parser를 v2 기준으로 동기화.
- 계약/파이프라인 테스트 추가 및 문서 체계 신설.

### Host(Runtime)
- 추가:
  - `Runtime/Host/Pipeline/HostTickPipeline.cs`
  - `Runtime/Host/Control/ControlMessageRouter.cs`
  - `Runtime/Host/Session/SessionRouteCoordinator.cs`
  - `Runtime/Host/Telemetry/HostLatencyEstimator.cs`
  - `Runtime/Host/Policy/StreamingRuntimePolicyService.cs`
  - `Runtime/Input/Routing/RemoteInputQueuePolicies.cs`
- 변경:
  - `Runtime/Host/Interfaces.cs`에 내부 계약 인터페이스(`IHostTickStage`, `IHostControlMessageHandler`, `ILatencyEstimator`) 추가
  - `Runtime/Host/RemoteHostService.cs`에서 stage 파이프라인/라우터/추정기/정책 서비스 사용
- 테스트 접근:
  - `Runtime/AssemblyInfo.cs` (`InternalsVisibleTo` for EditMode tests)

### Android Companion
- 추가:
  - `session/CompanionSessionCoordinator.kt`
  - `input/CompanionInputDispatcher.kt`
  - `telemetry/CompanionTelemetryBridge.kt`
  - `ui/FullscreenUiController.kt`
  - `rtc/RtcInputChannelMux.kt`
  - `rtc/RtcStatsCollector.kt`
- 변경:
  - `MainActivity.kt`가 coordinator/dispatcher/bridge/controller를 사용하도록 정리
  - `RtcClient.kt` must-deliver 큐/채널 선택 책임을 `RtcInputChannelMux`로 이관
  - `RtcClient.kt` decode jitter spike payload 생성을 `RtcStatsCollector`로 이관

### Diagnostics/Telemetry
- v2 payload 표준화 유지:
  - `schema=v2`
  - `delta/avg/threshold/burst/frames_since_last_spike`
  - `queue_depth`, `gc_count`, `gc_time`, `mode`
  - `net_*` 보조 필드
- 제거:
  - `cb_*`, `main_*`, `drain_*`, `enqueue_*` 임시 필드
- Editor profiler:
  - `RemoteControlWindow` jitter 이벤트 요약을 v2 필드 기반으로 정리

### Tests
- 추가:
  - `Tests/EditMode/Protocol/ProtocolContractSnapshotTests.cs` 보강 (`schema=v2`)
  - `Tests/EditMode/Host/HostPipelineAndLatencyTests.cs`

### Docs
- 신규:
  - `Docs/Architecture.Host.Pipeline.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Protocol.Contracts.md`
  - `Docs/Architecture.Diagnostics.Telemetry.md`
  - `Docs/Architecture.Refactor.Migration.md`
- 갱신:
  - `README.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/TransportProfile.LAN.LowLatency.md`

## 2026-02-25 (Streaming Jitter Root-Cause Investigation)

### Scope
- Investigated periodic streaming jitter and intermittent black-screen negotiation failures.
- Added targeted telemetry in companion decode path and network stats probe.
- Hardened host control-route recovery and streaming runtime policy.

### Result Doc
- See `Docs/Streaming.Jitter.RootCause.Analysis.2026-02-25.md` for full analysis, evidence, applied fixes, and verification checklist.

## 2026-02-23 (Input Mirroring + Companion/Host Maintainability)

### Scope
- Refactored Android control-message handling into smaller handlers and shared runtime-hint helpers.
- Refactored gamepad axis update flow into focused helper methods (stick/trigger/dpad).
- Refactored host `hello` handling by splitting client-update/device-upsert/state-reply responsibilities.
- Consolidated host-state control message construction/sending to reduce duplicated payload logic.
- Updated package docs/spec map to reflect current protocol and runtime behavior.

### Android Companion Refactor
- File: `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/MainActivity.kt`
- Changes:
  - Added control message constants to avoid string literal drift.
  - Split `handleControlMessage` into:
    - `handlePingControlMessage`
    - `handleHostStateMessage`
    - `handleStartSessionMessage`
    - `handleOfferMessage`
    - `handleIceCandidateMessage`
    - `handleSessionStoppedByHost`
  - Added shared host runtime hint helpers:
    - `applyHostRuntimeHints`
    - `applyPairingTokenIfPresent`
    - `applyVideoBufferIfPresent`
  - Split gamepad motion parsing into:
    - `updateGamepadStickAxes`
    - `updateGamepadTriggerAxes`
    - `updateGamepadDpadAxes`
  - Added helper predicates:
    - `isCriticalTouchSample`
    - `isLowLatencyPointerAction`
  - Added maintenance comment clarifying why `scheduleHelloRefresh` must run during active session.

### Host Runtime Refactor
- File: `Runtime/Host/RemoteHostService.cs`
- Changes:
  - Split `HandleHello` internals into:
    - `ApplyHelloToClientConnection`
    - `UpsertDeviceFromClientConnection`
  - Added host-state payload helpers:
    - `BuildHostStateControlMessage`
    - `TrySendHostStateToClient`
    - `TryBroadcastHostState`
  - `TransitionTo` now uses shared host-state broadcaster helper.
  - Added comment in display-change restart gate to document `AutoMobileAspect` renegotiation intent.

### Documentation Sync
- Updated:
  - `README.md`
  - `Docs/Codebase.FileMap.md`
  - `Docs/TransportProfile.LAN.LowLatency.md`
- New/updated spec points:
  - Input binary types now include key/pointer/gamepad.
  - Runtime input injector map includes keyboard/mouse/gamepad injectors.
  - Companion fullscreen/orientation + auto-aspect renegotiation behavior documented.
  - Profile-driven companion video buffer behavior documented.

## 2026-02-23

### Scope
- Refactored multi-route device handling (USB/Wi-Fi) around one physical device identity (`deviceId`).
- Added per-device route selection in editor UI while keeping default auto selection policy (USB preferred).
- Added function-level maintenance comments for route resolution and play-mode auto-start control flow.

### Host Runtime Refactor
- File: `Runtime/Host/RemoteHostService.cs`
- Added physical-device route APIs:
  - `GetDeviceConnections(deviceId)` returns all route variants for one device.
  - `TryStartSession(deviceId, preferredClientId)` supports explicit route start.
- Consolidated route ordering logic through shared helpers:
  - `EnumerateConnectionsByDeviceId(...)`
  - `OrderConnectionsByPreference(...)`
  - route priority: `USB > Wi-Fi > Unknown`
- `GetDiscoveredDevices()` now deduplicates by physical device and returns one preferred row per device.
- Added comments explaining:
  - route priority policy
  - endpoint-to-route inference
  - grouping key intent (physical identity vs transient client identity)

### Editor Bootstrap Refactor
- File: `Editor/Bootstrap/RemoteHostEditorBootstrap.cs`
- Added persisted route preference map per device:
  - key: `deviceId`
  - value: preferred `clientId`
- Storage format changed to JSON payload in `EditorPrefs` for safer parsing and easier extension.
- Added comments for:
  - route preference load/save flow
  - play-mode auto-start retry queue lifecycle
  - preferred-route session start wrapper

### Editor UI Refactor
- File: `Editor/UI/Window/RemoteControlWindow.cs`
- Device cards now show selected route path line (`Path`).
- When one device has 2+ routes, UI renders `Route` dropdown:
  - `Auto (USB 우선)` (default)
  - explicit route options (`USB/Wi-Fi | Connected/Disconnected | address`)
- Added comments for UI route-resolution and route-selector behavior.

### Behavioral Notes
- Default behavior is unchanged for users who do not pick an explicit route:
  - host auto-selects route with USB priority.
- Explicit route selections are persisted in editor preferences and reused on manual start / auto-start-on-play.
- Device list remains one row per physical device; route variants are exposed in selector only when needed.

### Verification Checklist
1. Connect one phone via USB+tunneled loopback and Wi-Fi simultaneously.
2. Open `Window > Remote Control > Host` and verify one device row is shown.
3. Confirm `Route` dropdown appears and default is `Auto (USB 우선)`.
4. Switch to explicit Wi-Fi route and start session in Play mode.
5. Switch back to `Auto (USB 우선)` and verify USB route is preferred again.

## 2026-02-22

### Scope
- Refactored editor build UI diagnostics flow for lower editor overhead.
- Consolidated Android build tool preflight helpers for install/run paths.
- Added inline maintenance hints on key control points.

### Editor UI Optimization
- File: `Editor/UI/Window/RemoteControlWindow.cs`
- Added `BuildDiagnosticsSnapshot` cache to avoid repeated filesystem/toolchain checks in the same GUI frame.
- Added refresh throttling:
  - busy (`dependency download in progress`): `0.10s`
  - idle: `0.33s`
- Added explicit `Refresh Status` button in Build tab for immediate re-evaluation.
- Build/Install/Run button enable states now consume one shared diagnostics snapshot.

### Build Tool Refactor
- File: `Editor/BuildTools/AndroidCompanionBuildTools.cs`
- Added helper extraction:
  - `TryResolveInstallApkPath(...)`
  - `TryResolveAdbForCompanion(...)`
- `InstallDebugApkInternal` / `RunAppInternal` now reuse those helpers.
- `CanInstallDebugApk` / `CanRunApp` now reuse shared helper logic to reduce duplication.
- Added short comments at preflight and dependency pipeline stages.

### Behavioral Notes
- Standby remains manual start (`Start Standby`) by design.
- Build output default remains under `Build/AndroidCompanion`.
- Build tab status values are snapshot-based; if instant refresh is needed, use `Refresh Status`.

### Verification Checklist
1. Open `Window > Remote Control > Host`.
2. Go to Build tab and confirm:
   - status rows render without noticeable editor stutter
   - `Refresh Status` immediately updates values
3. Change Android output path in Settings and verify Build tab reflects it.
4. Trigger dependency download and confirm progress row + progress bar update continuously.
5. Confirm Build/Install/Run button enable/disable state updates after each action.



- 2026-03-09: editor bootstrap hot path 를 한 단계 더 분리해 first `Play` / selected-route auto-start 시 reflection-heavy `GameView` resolution apply 와 실제 session bootstrap 이 같은 editor update 에 겹치지 않게 정리.
  - Files:
    - `Editor/Bootstrap/RemoteHostEditorBootstrap.Session.cs`
    - `Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`
    - `Editor/Bootstrap/RemoteHostEditorBootstrap.StandbyMaintenance.cs`
    - `Tests/EditMode/BuildTools/AndroidCompanionBuildToolsTests.cs`
    - `Docs/AI.Editor.SafetyGuards.Spec.md`
    - `Docs/AI.Editor.AndroidBuild.Spec.md`
    - `Docs/Architecture.Android.Companion.Pipeline.md`
    - `TODOS.md`
  - Changes:
    - staged play bootstrap 과 authenticated-route auto-start retry 가 readiness 확인 후 직접 session start 를 queue 하기 전에 `GameView` resolution apply 를 별도 staged step 으로 한 번 더 분리
    - live resolution sync 는 staged resolution apply 또는 deferred session-start 가 pending 인 동안 defer 하도록 강화
    - standby start 직후 one-shot reverse prime 은 selected device / play-mode auto-start / pending session bootstrap 이 있는 경우에만 큐잉되고, device-less standby start 는 idle recovery cadence 로 유지
  - Why:
    - staged standby start 이후에도 first `Play` 와 selected-route auto-start 구간에 남아 있던 same-tick reflection + session bootstrap 겹침을 줄이고, device 없는 standby start 에서 불필요한 immediate reverse prime churn 을 줄이기 위해
