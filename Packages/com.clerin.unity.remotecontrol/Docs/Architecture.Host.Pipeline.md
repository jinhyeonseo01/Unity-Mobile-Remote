# Host 파이프라인 아키텍처

## 목적
`RemoteHostService`를 얇은 오케스트레이터로 유지하고, 세션/정책/제어/지연추정을 단계 모듈로 분리해 변경 영향도를 줄인다.

## 구성 요소
- `Runtime/Host/RemoteHostRuntime.cs`
  - 에디터 런타임 진입점. 전체 host tick과 pre-tick input fast lane bridge 제공.
- `Runtime/Host/RemoteHostService.cs`
  - root shell. public facade, shared state, constructor wiring 담당.
- `Runtime/Host/RemoteHostService.Lifecycle.cs`
  - standby/discovery start-stop-refresh, discover payload, port/address helper.
- `Runtime/Host/RemoteHostService.Tick.cs`
  - tick stage entry, pre-tick input fast lane, heartbeat/ping sweep, latency snapshot, disconnect grace 처리.
- `Runtime/Host/RemoteHostService.Devices.cs`
  - device snapshot/readiness shell, device selection normalization, preferred route resolve.
- `Runtime/Host/RemoteHostService.Devices.Hello.cs`
  - signaling connect/disconnect, `hello` 적용, display-change restart baseline/policy, reconnect grace arm.
- `Runtime/Host/RemoteHostService.Devices.Routes.cs`
  - disconnected/superseded route pruning, preferred route ordering, connection path inference.
- `Runtime/Host/RemoteHostService.Control.cs`
  - control message dispatch, pairing token 검증, route rebind/reconnect recovery, pong 기반 control latency/display frame age 갱신.
- `Runtime/Host/RemoteHostService.Session.cs`
  - session bootstrap, fresh-hello deferred start, WebRTC callback bridge, typed WebRTC status signal routing.
- `Runtime/Host/HostWebRtcStatusSignal.cs`
  - raw WebRTC status -> `HostWebRtcStatusSignal` classifier seam for bootstrap milestone, recovery, diagnostics routing, and generic fault handling.
- `Runtime/Host/RemoteHostService.Session.Recovery.cs`
  - deferred restart/stop lifecycle, display-change restart coalescing, dynamic reconfigure recovery/validation.
- `Runtime/Host/RemoteHostService.Session.Cleanup.cs`
  - session stop/teardown, pending recovery state cleanup, safety cleanup logging.
- `Runtime/Host/RemoteHostService.Session.Milestones.cs`
  - session bootstrap milestone state reset/clear/logging.
- `Runtime/Host/RemoteHostService.State.cs`
  - host_state payload, shared ping builder with latest host video-frame correlation sideband, runtime/pipeline transition, fault/log/event broadcast.
- `Runtime/Host/HostRuntimeServices.cs`
  - standby lifecycle, device registry, session orchestrator, host-state broadcast service와 control handler/context 제공.
- `Runtime/Host/Pipeline/HostTickPipeline.cs`
  - tick stage 순차 실행 및 stage별 예외 콜백.
- `Runtime/Host/Control/ControlMessageRouter.cs`
  - `ControlMessage.type` 기반 핸들러 라우팅.
- `Runtime/Host/Session/SessionRouteCoordinator.cs`
  - display 변경/route rebind/세션 재시작 판단.
- `Runtime/Host/Telemetry/HostLatencyEstimator.cs`
  - ping/pong 기반 one-way latency 추정, clock offset smoothing, client timestamp -> host clock translation 재사용 지점.
- `Runtime/Host/Telemetry/HostDisplayFrameAgeEstimator.cs`
  - echoed host frame timestamp + translated client render timestamp 기반 steady-state mobile display frame age 평균 집계.
- `Runtime/Host/Policy/StreamingRuntimePolicyService.cs`
  - streaming 동안 `runInBackground`, `targetFrameRate` 정책 적용/복원.

## Tick 단계 순서
`Editor/Bootstrap/RemoteHostEditorBootstrap.Lifecycle.cs`는 각 `EditorApplication.update` 초입에서
`RemoteHostRuntime.FlushPendingInput()`을 먼저 호출해 main-thread turn 초반에 queued remote input만
가볍게 비운다. 이후 기존 editor bootstrap work와 전체 host tick이 이어진다.

`RemoteHostService.Tick.cs`의 정규 tick stage 순서는 아래처럼 그대로 고정한다.
1. `runtime_input_policy`
2. `webrtc_tick`
3. `input_update`
4. `disconnect_grace`
5. `heartbeat_sweep`

이 순서는 입력 적용이 WebRTC tick 이후 실행되도록 보장한다. `input_update` stage는 제거되지 않고,
pre-tick fast lane 이후에 같은 editor loop 안으로 늦게 도착한 입력을 한 번 더 비우는 secondary drain으로 남는다.

## 제어 메시지 처리
- root `RemoteHostService.cs`는 `ControlMessageRouter`에 핸들러를 등록한다.
- handler 등록은 `HostControlContext` + typed handler(`HelloControlMessageHandler` 등) 조합으로 수행한다.
- 기본 등록 타입:
  - `hello`
  - `heartbeat`
  - `client_disconnect`
  - `ping`
  - `pong`
  - `answer`
  - `ice_candidate`
  - `telemetry_event`
  - `stop_session`

## 내부 서비스 경계
- standby lifecycle: signaling/discovery start-stop-refresh
- device registry: route upsert/device snapshot, hello/disconnect reconciliation, route pruning and preferred-device ordering
- session orchestrator: start/stop/restart, deferred lifecycle, active session tick stages
- host-state broadcast: `host_state` payload 생성과 send/broadcast

## host WebRTC status normalization
- `WebRtcHostSession.StatusChanged(string)`는 그대로 raw string 을 올린다.
- `RemoteHostService.Session.cs` 는 그 raw string 을 즉시 `HostWebRtcStatusSignal` 로 정규화한 뒤에만 milestone/recovery/fault routing 을 수행한다.
- diagnostics-only 여부도 classifier 결과(`IsDiagnosticsOnly`)를 재사용하므로, status token rename/addition 이 bootstrap correctness 와 editor diagnostics routing 에 서로 다른 방식으로 드리프트하지 않게 유지한다.
- outward `LogEmitted` / `StreamingStatusEmitted` payload 와 WebRTC raw status 문자열 자체는 그대로 유지한다.

## heartbeat 동작
- companion `heartbeat` 수신 시 host는 해당 route의 `lastSeen`/device 연결 상태를 갱신한다.
- host는 `heartbeat_ack`를 즉시 회신해 companion route-health 판단이 ping 주기 변동에 과민하지 않도록 보조한다.

## steady-state display age telemetry
- host final-frame capture copy 가 성공하면 `WebRtcHostSession` 이 session-scoped latest video-frame correlation snapshot(`hostVideoFrameTimestampMs`, `hostVideoFrameSequence`)을 갱신한다.
- periodic ping 과 dynamic-reconfigure validation ping 은 모두 같은 ping builder 를 사용하고, latest capture correlation snapshot 이 있으면 그 값을 sideband 로 함께 보낸다.
- Android 는 immediate pong / pending pong / fallback flush 어느 경로에서도 host frame sideband 를 그대로 echo 하고, 기존 `clientDecodeTimestampMs` / `clientRenderTimestampMs` 의미는 유지한다.
- host 는 `HostLatencyEstimator` 로 기존 control-path latency 와 clock offset smoothing 을 유지하고, `HostDisplayFrameAgeEstimator` 로 translated render timestamp 기준 mobile display frame age 를 별도 평균으로 계산한다.
- editor diagnostics surface 는 이 두 metric 을 섞지 않고 `Display Age` 와 `Control Latency` 로 분리해 보여준다. 기존 `Mobile RX` 는 계속 host sender throughput 의미를 유지한다.

## 장애 처리 원칙
- stage 실패는 `HostTickPipeline`에서 흡수하지 않고 `onStageError`로 위임한다.
- `RemoteHostService`는 stage 이름별 fault code/severity를 매핑해 기록한다.
- 정책 복원 실패는 teardown 연쇄장애 방지를 위해 best-effort로 처리한다.
