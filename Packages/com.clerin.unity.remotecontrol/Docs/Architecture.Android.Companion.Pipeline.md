# Android Companion 파이프라인 아키텍처

## 목적
`MainActivity`와 `RtcClient`의 과도한 책임을 분리해 lifecycle/입력/텔레메트리/RTC 경로를 독립적으로 유지보수한다.

## 상위 구성
- `MainActivity.kt`
  - Activity lifecycle + view binding + helper orchestration shell.
  - runtime non-fullscreen portrait/landscape baseline apply 도 직접 트리거한다.
  - activity-owned `SurfaceViewRenderer` lifetime 최종 owner 이기도 하다. normal session reset/disconnect 는 renderer 를 release 하지 않고, activity destroy 에서만 release 한다.
  - Session/control/overlay/input wiring은 companion helper factory를 통해 조립하고, control dispatch/hello payload/status-popup-overlay fan-out/runtime error telemetry는 dedicated helper에 위임한다.
- `CompanionActivityComponentFactory.kt`
  - session/control/standby/control-router/overlay/input bridge callback factory.
  - video surface/overlay layer attach를 묶어 `MainActivity`가 lifecycle shell에 집중하도록 돕는다.
- `CompanionActivityStatusCoordinator.kt`
  - `updateStatus` dedupe, fullscreen reconnect popup refresh, resolved RTC overlay text fan-out, performance overlay refresh handoff owner.
  - provider/callback seam만 가지고 실제 view/controller 적용은 `MainActivity`가 넘긴 callback으로만 수행한다.
- `CompanionAppConfig.kt`
  - Android companion 전역 상수, timing, protocol, preference source-of-truth.
- `CompanionControlMessageDispatcher.kt`
  - ping fast-path, main-thread handoff, handshake completion, control router dispatch shell.
- `CompanionHelloMessageFactory.kt`
  - stable device id, app version, settled actual display size를 authoritative 값으로 담는 `hello` payload builder.
  - preferred streaming orientation은 renderer/layout 정책에는 쓰지만 authoritative display signature 자체를 다시 뒤집지 않는다.
- `CompanionPerformanceOverlayPresenter.kt`
  - performance overlay snapshot/text assembly helper.
  - RTC 줄은 raw token 이 아니라 runtime 이 이미 resolve 한 display text 를 그대로 사용한다.
- `CompanionRuntimeErrorReporter.kt`
  - active session 기준 runtime error telemetry send gate와 payload send helper.
- `CompanionStatusText.kt`
  - resource-backed status/overlay formatter와 companion UI 상태 텍스트 helper.
  - adaptive playout effective buffer 변경(`video_buffer_frames:*`)도 user-facing RTC status 로 정규화한다.
  - fullscreen reconnect popup 도 여기서 짧은 title/body copy 로 정규화한다.
- `CompanionManualConnectController.kt`
  - manual fallback availability, advanced section state, host:port parsing.
- `CompanionErrorTelemetrySupport.kt`
  - uncaught-exception safety-net과 runtime error telemetry payload formatter.
- `session/CompanionControlRouteController.kt`
  - control socket lifecycle, hello/heartbeat, mode-aware handshake watchdog, route health.
- `session/CompanionControlRouteSupport.kt`
  - fast reconnect policy, delayed action scheduling, heartbeat loop, timing policy helper.
- `session/CompanionStandbyLoop.kt`
  - discovery/loopback probing, standby reconnect policy.
  - popup-state용 minimal `Idle/Search` phase 도 함께 노출한다.
- `session/CompanionSessionRuntime.kt`
  - session state, ping/pong flush, host frame-correlation sideband echo, telemetry drain, sensor lifecycle, `RtcClient` orchestration.
  - host-requested video buffer ceiling과 companion effective playout buffer를 분리해 유지하고 overlay 는 effective 값만 노출한다.
- `session/CompanionNormalizedRtcStatus.kt`
  - raw RTC status -> `CompanionNormalizedRtcStatus` single-normalization seam.
  - UI text, telemetry eligibility/payload, overlay RTC text fan-out 전에 one-pass normalize 를 담당한다.
- `session/CompanionSessionRuntimeSupport.kt`
  - runtime hint normalization, shared RTC telemetry event DTO, sensor streaming helper.
- `session/CompanionLatencyPongFactory.kt`
  - immediate/render-aware/fallback pong payload builder. host frame-correlation sideband 를 모든 pong 경로에서 동일하게 보존한다.
- `session/CompanionSessionCoordinator.kt`
  - ping->pong pending/fallback flush 조정. pending pong 가 host frame-correlation sideband 를 잃지 않게 유지한다.
- `session/ControlRouteHealthTracker.kt`
  - inbound evidence + local socket writability 분리 추적 및 운영 상태 판정.
- `input/CompanionInputDispatcher.kt`
  - 입력 시퀀스 카운터 및 binary encoder 호출.
  - touch path 는 `TouchSample` list 를 직접 encode 해 intermediate touch DTO churn 을 줄이고, rich touch v2 payload 를 그대로 실어 보낸다.
- `input/CompanionInputEventBridge.kt`
  - touch/key/pointer/gamepad를 input binary transport로 연결.
  - touch batch 는 `InputCaptureView` 가 넘겨준 `eventTimeMs + reused List<TouchSample>` 를 즉시 direct encode 경로로 보내며, source `MotionEvent.eventTime` 을 touch header timestamp 로 유지한다.
  - normalized `radiusXNorm/radiusYNorm` 와 `Indirect/Stylus/Eraser` flags 도 touch payload 에 함께 실어 보낸다.
  - key frame 은 raw Android `keyCode` / `unicodeChar` / `metaState` 를 그대로 보내고, host Unity injector 가 mapped hardware key / printable text fallback / unsupported non-text warning 경계로 처리한다.
  - pointer batch 는 source 값을 그대로 유지해 host Unity injector 가 mouse / touchpad / stylus 를 서로 다른 device semantics 로 재생할 수 있게 한다.
- `telemetry/CompanionTelemetryBridge.kt`
  - telemetry queue/drain 브리지.
- `ui/FullscreenUiController.kt`
  - fullscreen/system bar/sustained performance 제어.
- `ui/CompanionFullscreenController.kt`
  - fullscreen mode state, display-transition settle policy, hidden-overlay back behavior.
  - intentional disconnect / activity destroy 경로에서는 display-transition `hello` refresh 없이 baseline UI 를 복원하는 teardown-only fullscreen unwind 도 담당한다.
- `ui/CompanionMainScreenLayoutController.kt`
  - non-fullscreen portrait/landscape baseline controller.
  - `topPanelScrollContainer` left rail 폭 clamp, root orientation, `videoContainer` margin/weight 를 현재 orientation 기준으로 다시 적용한다.
- `ui/CompanionFloatingAnchorController.kt`
  - quick-action anchor drag, persistence, popup positioning.
- `ui/CompanionFullscreenConnectionPopupState.kt`
  - fullscreen reconnect popup 상태 resolver + normalized popup content contract.
- `rtc/RtcClient.kt`
  - WebRTC facade/orchestration shell.
  - `RtcNetworkStatsProbe` 가 만든 adaptive buffer evidence 를 playout controller 로 전달하고, effective buffer 변경을 runtime/overlay 쪽으로 다시 올린다.
  - normal session reset 과 final activity destroy 를 구분한다. session reset 은 peer/factory/input state 만 닫고, final destroy 에서만 shared EGL teardown 을 수행한다.
- `rtc/RtcPeerConnectionFacade.kt`
  - peer/factory/SDP/ICE/datachannel/remote track event bridge.
  - EGL / `PeerConnectionFactory` / peer 생성은 dedicated RTC worker thread 로 bootstrap 하고, UI callback handoff 만 main thread 로 되돌린다.
  - shared EGL base 는 session reset 사이에 유지하고, final destroy 에서만 release 한다.
- `rtc/RtcEffectiveVideoBufferController.kt`
  - requested/effective buffer state, decode-only remember/restore, fallback-direct zeroing, adaptive policy application owner.
  - typed buffer transition 만 반환하고 status string 은 직접 만들지 않는다.
- `rtc/RtcBufferedPlayoutScheduler.kt`
  - buffered frame queue, drain clock, rebuffer wait, catch-up, queue trim, frame lifetime owner.
  - typed enqueue/drain result 를 반환하고, 실제 renderer 호출과 status emission 은 하지 않는다.
- `rtc/RtcRemoteFrameTimestampObserver.kt`
  - render timestamp probe arm/reset, decode/render timestamp event rule owner.
  - direct decode path 의 immediate render timestamp 와 buffered render callback timestamp semantics 를 typed result 로만 정리한다.
- `rtc/RtcRendererLayoutController.kt`
  - fullscreen render-profile state, last decoded frame dimensions, `RtcVideoLayoutSettler`, delayed settled reapply scheduling, renderer scaling/hardware-scaler application owner.
  - `RtcVideoLayoutPolicy`, `RtcVideoLayoutSettler`, `RtcVideoLayoutDecision`, `RtcVideoLayoutMode` canonical layout types 도 이 boundary 아래에서 유지한다.
- `rtc/RtcRemoteVideoPlayoutController.kt`
  - renderer shell + helper wiring.
  - direct/buffered/decode-only sink attach/rebind, outward status emission owner.
  - session close 시에는 activity-owned renderer 를 release 하거나 재-init state 를 버리지 않고, sink detach + helper reset 만 수행한다.
  - buffer state, buffered drain scheduling, render timestamp probe state, renderer layout settle/reapply state는 helper로 분리했지만, 현재 step에서는 `video_buffer_frames:*`, `video_sink_mode:*`, `video_layout_mode:*`, `render_scale:*` 토큰은 여전히 controller 가 최종 emission 한다.
- `rtc/RtcAdaptiveBufferPolicy.kt`
  - degraded/stable sample 기반의 bounded hysteresis buffer-step 정책.
  - `queueDepth`, decode jitter spike, freeze delta, jitter-buffer average delta 를 받아 effective buffer step-up/step-down 결정을 만든다.
- `rtc/RtcNetworkStatsProbe.kt`
  - `getStats` polling, throughput/RTT/jitter snapshot, decode jitter diagnostics input.
  - decode-time evidence 를 jitter telemetry 와 adaptive buffer policy 양쪽에 공급한다.
- `rtc/RtcInputChannelMux.kt`
  - `critical/fast/legacy` 채널 선택과 must-deliver 큐.
- `rtc/RtcStatsCollector.kt`
  - decode jitter spike v2 payload 생성.

## 세션 처리 흐름
1. `MainActivity`가 signaling `ControlMessage` 수신.
2. `CompanionControlRouteController`가 control route health/handshake 상태를 갱신하고, standby connect 와 active-stream reconnect 에 서로 다른 handshake/stale timeout budget 을 적용한다.
3. host 는 auto-resolution 첫 세션 시작 시 post-connect fresh `hello` display baseline 이 아직 없으면 짧은 deferred-start window 동안 대기한다.
4. fresh `hello`가 도착하면 그 display signature 를 기준으로 첫 `start_session` 을 시작하고, timeout 이 지나면 current route state 로 degraded fallback start 한다.
5. `CompanionSessionRuntime`이 host runtime hint를 normalize 하고 status/telemetry 변환을 적용한다.
   - raw RTC status 는 `CompanionNormalizedRtcStatus` 로 한 번만 normalize 한 뒤 user-facing status text, telemetry enqueue, overlay RTC text 로 fan-out 한다.
6. `CompanionSessionRuntime`이 `start_session/offer/ice_candidate`를 `RtcClient` facade로 전달.
7. `RtcPeerConnectionFacade` 는 worker thread 에서 RTC bootstrap 을 수행하고, peer 준비 전 도착한 offer/ICE 는 pending queue 로 유지한다.
8. 새 `sessionId` 가 도착하면 `CompanionSessionRuntime` 은 기존 `RtcClient` 를 닫고 새 peer/bootstrap 경로로 다시 시작해 orientation restart 중 old-peer 재사용을 피한다.
9. ping 수신 시 `CompanionSessionCoordinator`가 pong 시점을 결정하고, host frame-correlation sideband 가 있으면 pending/fallback 경로까지 함께 보관한다.
10. frame render callback 또는 fallback timeout에서 pong flush. 이때 Android 는 host sideband 를 그대로 echo 하고, host 는 그 값과 `clientRenderTimestampMs` 를 조합해 display frame age 를 계산한다.
11. explicit `stop_session` / `lease_revoked` 를 받으면 Android 는 기존 `RtcClient` 와 input data channels 를 fully-close 한 뒤 다음 session start 를 받는다.
12. 따라서 editor 에서 `Stop Session -> Start Session` 을 연달아 수행해도 stale SCTP/data-channel teardown 이 다음 세션 input open 을 막지 않도록 유지한다.

## control reconnect / liveness 흐름
1. standby connect 는 `standbyHandshakeTimeoutMs` 와 standby stale timeout budget 을 사용한다.
2. active RTC session 중 control reconnect 는 `streamingReconnectHandshakeTimeoutMs` 와 streaming stale timeout budget 을 사용한다.
3. streaming reconnect handshake 가 timeout 되면 `CompanionControlRouteController` 는 control socket 을 recycle 하고 fast reconnect window 를 연다.
4. 이때 active RTC session 은 즉시 닫지 않고 control route 복구를 우선한다.
5. host 쪽 active-controller disconnect grace 는 Android streaming reconnect watchdog 보다 길게 유지해 짧은 control reconnect 동안 stream 을 불필요하게 끊지 않는다.

## standby discovery / route authentication 흐름
1. Android standby loop 는 더 이상 signaling port 에 raw TCP reachability probe 를 대량으로 만들지 않는다.
2. loopback fallback 은 `127.0.0.1 -> 10.0.2.2`, `last successful endpoint -> last known standby port -> default port range` 우선순위로 실제 control connect 를 한 번에 하나만 시도한다.
3. loopback endpoint 의 성공 기준은 단순 `TCP connected` 가 아니라 `hello -> host_state` handshake completion 이다.
4. handshake timeout 이 나면 해당 endpoint 는 `loopbackHandshakeBackoffMs` 동안 backoff 되고, standby loop 는 다음 후보나 UDP discovery fallback 으로 넘어간다.
5. fast reconnect window 에서는 마지막 성공 loopback endpoint 를 다시 최우선으로 시도한다.
6. host `SignalingServer` 는 TCP accept 직후 socket 을 `pending unauthenticated` 로만 유지한다.
7. 내부적으로는 이 경로를 `PendingAuth`, `AuthenticatedTransport`, `ConnectionLifecycle` 경계로 분리해 accept/read/auth/send/close state machine 을 한 경로로만 유지한다.
8. `hello` 를 받기 전까지 host 는
   - device registry 를 갱신하지 않고
   - `DevicesChanged` 를 발생시키지 않고
   - 기본 route connected/disconnected 로그를 남기지 않고
   - `host_state` 를 보내지 않는다.
9. 첫 유효 inbound frame 이 `hello` 면 route 가 authenticated 로 승격되고, 그 시점에만 device registry 갱신과 `route_authenticated` 로그, authenticated `host_state` ack 송신이 일어난다.
10. `hello` 없이 `remote_eof` 또는 timeout 으로 끝난 pending socket 은 probe/drop 으로 간주되고 기본 log surface 에서 숨겨진다.
11. `RemoteDeviceInfo.connected` 의 의미는 TCP accept 가 아니라 `hello-authenticated control route` 이다.

## play-mode auto-start 흐름
1. `EnteredPlayMode` 에서는 standby resume intent 와 selected-device auto-start intent 만 확정한다.
2. 실제 session bootstrap 은 다음 editor update tick 의 staged continuation 으로 넘긴다.
3. standby ensure 후에도 selected device 에 authenticated route 가 아직 없으면 auto-start 는 `waiting_for_selected_route_authentication` 상태로 대기만 한다.
4. GameView resolution 적용은 authenticated selected route 가 확인된 뒤에만 수행한다.
5. host/editor 는 selected route readiness, session-start 가능 여부, GameView resolution 적용 가능 여부, any-authenticated-route 존재 여부를 `AuthenticatedRouteReadinessSnapshot` 하나에서 함께 읽고, auth-first route model 과 auto-start 판정이 같은 source-of-truth 를 사용한다.
6. authenticated route 가 준비된 직후에도 resolution apply 를 바로 session start 와 같은 editor update 에서 묶지 않고, `staged GameView resolution apply -> deferred session start` 두 단계로 다음 update 들에 분산한다.
7. `EnsureStandby()` 는 pending standby-start intent 만 세우고, 실제 `Host.StartStandby()` 는 다음 editor update 의 staged bootstrap 단계에서 한 번만 수행한다.
8. staged standby start 가 성공하면 bootstrap 전용 headless standby reverse coordinator 가 필요 시 one-shot `adb reverse` prime intent 를 세우고, 첫 editor update maintenance tick 에서 background reverse job 을 시작한다.
9. 이 one-shot prime 은 play-mode auto-start, selected device, staged/deferred session bootstrap 같이 실제 연결/세션 필요가 있을 때만 큐잉되고, device-less standby start 는 idle recovery cadence 로만 유지한다.
10. one-shot prime 실패 후에는 standby 유지 중 idle recovery tick 이 같은 coordinator 경로를 다시 시도한다.
11. 따라서 connected device 가 있는 상태에서도 Play 진입 직후 `tcp_accept -> remote_eof` churn, fake route/device registry 반영, synchronous adb reverse hot-path 비용, resolution sync + session bootstrap 동시 실행이 bootstrap 을 막지 않게 유지한다.

## USB loopback / fallback standby port 흐름

1. host standby port 가 기본 `19090` 을 못 쓰면 fallback port 로 올라갈 수 있다.
2. editor 는 `adb reverse` 를 구성할 때 `configured standby base port range` 와 `active fallback standby port range` 를 모두 device-side candidate 로 잡고, 이들을 현재 active standby port 하나로 reverse 한다.
3. 예를 들어 host 가 `19092` 로 fallback 되었으면 device 쪽 `19090~19093` 후보를 모두 `host tcp:19092` 로 reverse 해 Android loopback 후보와 host active port 가 어긋나지 않게 맞춘다.
4. Android standby loop 는 `last successful endpoint -> last known standby port -> default port range` 순서로 loopback 후보를 만들고, handshake-authoritative connect attempt 로만 평가한다.
5. standby start 직후에는 짧은 startup burst window 동안 USB loopback 후보를 더 빠른 주기로 다시 시도해, 막 살아난 `adb reverse` 를 빠르게 잡아낸다.

## handshake-stage observability

- host structured logs
  - `tcp_accept_pending`
  - `hello_received`
  - `route_authenticated`
  - `host_state_ack_sent`
  - `pending_hello_timeout`
  - `invalid_first_frame`
  - `route_closed_authenticated`
- Android structured logs
  - `loopback_candidate_connecting`
  - `loopback_candidate_connect_failed`
  - `loopback_candidate_handshake_timeout`
  - `loopback_candidate_authenticated`
  - `adb_reverse_prime_started`
  - `adb_reverse_prime_ready`
  - `adb_reverse_prime_failed`
- 기본 사용자 log surface 에는 unauthenticated probe/drop churn 을 계속 숨기되, 위 structured log 로는 어느 handshake stage 에서 막혔는지 빠르게 좁힐 수 있게 유지한다.
- standby idle recovery 에서 `adb_reverse_prime_failed` reason 이 `no devices/emulators found` 인 경우는 hard failure 가 아니라 dormant USB loopback 상태로 취급한다. recovery retry 는 유지하지만 repeated start/fail warnings 는 throttled 되고, dormant-only maintenance 때문에 `gameview_resolution_sync_deferred` 가 계속 도배되지 않게 한다.
- standby idle recovery 가 반복 성공하는 경우에도 `adb_reverse_prime_started`, `adb_reverse_prime_ready`, maintenance-only `gameview_resolution_sync_deferred` 는 low-noise idle maintenance 신호로 취급해 throttled 또는 suppressed 한다. 주기적 recovery 자체는 유지되지만 normal editor log surface 에는 state change 성격의 로그만 남긴다.
- 이 low-noise standby maintenance 로그는 Unity Console 이 아니라 Remote Control window log surface 로 우선 보낸다. 목적은 runtime recovery visibility 는 유지하면서 editor console spam 을 줄이는 것이다.

## 상태/UI 처리 흐름
1. `MainActivity`는 `CompanionStatusText`, `CompanionManualConnectController`, `CompanionActivityComponentFactory`, `CompanionControlMessageDispatcher`, `CompanionHelloMessageFactory`, `CompanionActivityStatusCoordinator`, `CompanionPerformanceOverlayPresenter`, `CompanionRuntimeErrorReporter`를 조립하고 호출 순서만 관리한다.
2. discovery/control/runtime/fullscreen/quick-action 경로는 user-facing 상태 문구를 직접 만들지 않고 `CompanionStatusText`를 사용한다.
3. manual fallback 허용 여부와 advanced section 토글은 `CompanionManualConnectController`가 계산하고, Activity는 view state만 적용한다.
4. inbound control message는 `CompanionControlMessageDispatcher`가 ping fast-path, main-thread handoff, host handshake completion, router dispatch 순서로 흘린다.
5. control route `hello` payload는 `CompanionHelloMessageFactory`가 stable device id, app version, settled actual screen size를 authoritative 값으로 묶고, preferred streaming orientation은 로컬 renderer/layout 정책에만 반영한다.
6. `CompanionActivityStatusCoordinator` 는 상태 텍스트 apply dedupe, fullscreen reconnect popup state resolve, resolved RTC display text fan-out, performance overlay refresh handoff 를 한 군데서 정리한다.
7. performance overlay는 `CompanionPerformanceOverlayPresenter`가 snapshot을 만들고, RTC status는 runtime 이 이미 resolve 한 display text 만 받아 cache key / 최종 문구에 사용한다.
   target buffer 줄은 host-requested ceiling 이 아니라 현재 effective adaptive buffer 값을 보여준다.
8. fatal/runtime throwable은 `CompanionCrashSafetyNet` + `CompanionRuntimeErrorReporter`를 통해 active session 기준 control telemetry payload로 축약된다.
9. intentional quick-action disconnect 와 activity destroy 는 fullscreen 이 켜져 있어도 display-transition `hello` refresh 를 보내지 않는 teardown-only fullscreen unwind 로 standard controls baseline 을 먼저 복원한 뒤 control/RTC teardown 으로 들어간다.
10. fullscreen reconnect popup 은 raw status string 을 파싱하지 않고 `fullscreen + standby phase + control route + session runtime` 을 합친 normalized state (`Disconnected / Waiting / Retrying`) 에서만 표시된다.
11. 이 popup 은 critical overlay 라서 `Hide Overlay Until Exit` 중에도 유지되지만, quick-action menu/scrim 은 항상 그 위 z-order 를 유지한다.
12. non-fullscreen baseline 은 `layout-land` 분기 대신 runtime controller 가 관리한다. Activity 가 config-change 로 recreate 되지 않기 때문에 portrait/landscape reflow 는 `topPanelScrollContainer` + `videoContainer` layout params 를 직접 다시 적용하는 방식이 canonical 이다.

## fullscreen / orientation transition 흐름
1. fullscreen enter/exit 와 orientation change 는 모두 `display transition` 으로 취급한다.
2. `CompanionFullscreenController` 는 fullscreen UI apply 자체와 actual display signature change 를 분리한다.
3. fullscreen UI 만 바뀌고 display signature 가 유지되면 `hello_refresh_suppressed` 로 끝나고 추가 `hello` 를 보내지 않는다.
4. orientation 이 실제로 바뀌는 경우에는 `display_transition_started` 후 settled actual display signature 를 기다렸다가 authoritative `hello_refresh_sent` 를 한 번만 보낸다.
5. target signature 와 settled signature 가 이미 일치하면 `configChangeHelloRefreshDelayMs` 를 추가로 기다리지 않고 즉시 settle 한다.
6. duplicate `onConfigurationChanged()` / fullscreen callbacks 가 와도 같은 transition token 안에서는 single settled `hello` 만 보낸다.
7. host 는 active route 의 duplicate display-change hello 를 받더라도 route-level flap suppression 으로 `display_change_suppressed_flap` 또는 `display_change_settled` 로 정리한다.
8. intentional disconnect / activity destroy 에서 쓰는 teardown-only fullscreen unwind 는 이 display-transition flow 바깥에 있으며, `display_transition_*` / `hello_refresh_*` 를 새로 만들지 않는다.
9. orientation flip 이 active mobile session 에서 발생하면 host 는 먼저 `dynamic_reconfigure eligible` 인지 판단한다.
10. eligible 이면 `orientation_dynamic_reconfigure_started` 를 기록하고 같은 `sessionId` / peer 에서 새 final-frame capture surface + 새 `VideoStreamTrack` 를 stage 한다.
11. staged first copy 가 확보되면 `RTCRtpSender.ReplaceTrack(newTrack)` 으로 전송 해상도를 교체하고 `orientation_dynamic_reconfigure_track_replaced` 를 기록한다.
12. host 는 `ReplaceTrack()` 직후를 성공으로 간주하지 않고, 현재 `sessionId` 기준 fresh decode/render evidence 가 도착한 뒤에만 `orientation_dynamic_reconfigure_ready` 를 기록한다.
13. validation timeout 이면 old stream rollback 이 가능한 경우 먼저 `orientation_dynamic_reconfigure_fallback_stable_stream_started` 로 rollback validation 을 시작하고, fresh decode/render evidence 가 오면 `orientation_dynamic_reconfigure_fallback_stable_stream_ready` 로 확정한다. rollback validation 도 실패하면 `orientation_dynamic_reconfigure_fallback_restart` 또는 `display_change_restart_*` 경로로 내려간다.

## fullscreen / orientation recovery baseline

### 현재 기본 정책

- `세로 -> 세로 fullscreen` 과 같은 same-orientation toggle 은 기존처럼 restart 없이 즉시 반응한다.
- `세로 -> 가로 fullscreen` / `가로 -> 세로 fullscreen` 은 `AutoMobileAspect` 일 때 이제 먼저 host-side dynamic reconfigure 를 시도한다.
- host 는 orientation flip 후 같은 peer/session 안에서 전송 해상도를 다시 계산하고, `FinalCompositedFrameCopy` staged path 가 첫 valid frame 을 만들면 `ReplaceTrack()` 으로 새 stream resolution 을 적용한다.
- 단, `ReplaceTrack()` 직후를 성공으로 보지 않고 reconfigure 전용 validation ping burst 를 보내 fresh decode/render pong evidence 가 확인된 뒤에만 `ready` 로 확정한다.
- Android 는 새 stream dimension 이 들어오면 renderer policy 를 다시 계산하고, mismatch 가 크면 `FIT`, same-aspect fullscreen 후보면 먼저 provisional `video_layout_mode:settling_fit` 로 머문 뒤 짧은 settle window 가 지나면 `FILL` 로 승격한다.
- `FIT` 은 frame 전체를 유지하는 대신 black bars 가 남을 수 있고, `FILL` 은 bars 를 줄이는 대신 바깥 가장자리를 crop 할 수 있다. `settling_fit` 은 stale/transient aspect match 때문에 잘못 확대된 `FILL` 이 보이지 않도록 full-frame visible 상태를 잠깐 유지하는 안전장치다.
- dynamic reconfigure 가 실패하면 stable-stream continuity fallback 이 동작하고, Android 는 현재 stream 을 유지한 채 `FIT/FILL` 로만 복구한다. continuity 자체가 불가능한 경우에만 기존 `display_change` restart 가 발동한다.

### 왜 이 경로가 필요한가

이전 구조에서는 orientation flip 이 곧바로 restart-based recovery 또는 stable-stream-only continuity 를 의미했다.

- same-orientation fullscreen toggle 은 `hello_refresh_suppressed` 로 끝나서 빨랐다.
- portrait/landscape flip 은 한때 새 display signature `hello` 후 host restart 로 이어졌고, 이후 stable-stream prototype 에서는 restart 를 피하는 대신 host stream resolution 이 세션 시작 값에 고정돼 있었다.
- 그 과정에서 stale `pong` 가 새 session `first_frame_*` milestone 을 오염시키거나, Android 가 old `RtcClient` 를 재사용해 실제 reconnect 지연이 과장될 수 있었다.

현재 baseline 은 위 두 보정점을 유지하면서, orientation recovery 의 1차 경로를 dynamic reconfigure 로 승격한다.

- host `ping/pong` milestone 은 active `sessionId` 기준으로만 집계한다.
- orientation reconfigure validation 은 normal periodic ping cadence 와 별개로 즉시 probe 를 보내 false `client_ready_timeout` 을 줄인다.
- Android 는 새 `sessionId` 가 들어오면 old `RtcClient` 를 닫고 새 peer/bootstrap 으로 다시 시작한다.
- 동시에 orientation flip common-case 는 restart 대신 same-session `ReplaceTrack()` 기반 host output resolution 재동기화를 먼저 시도하고, short-lived display signature flap 은 한 번의 authoritative settled change 로 억제한다.

### 현재 authoritative flow

```mermaid
sequenceDiagram
    participant UI as Android Fullscreen UI
    participant FS as CompanionFullscreenController
    participant CR as CompanionControlRouteController
    participant HH as Host HandleHello
    participant HC as SessionRouteCoordinator
    participant WS as WebRtcHostSession
    participant RT as CompanionSessionRuntime
    participant RC as RtcRemoteVideoPlayoutController
    participant HS as RemoteHostService.Session

    UI->>FS: portrait -> landscape fullscreen
    FS->>FS: settle display transition
    FS->>CR: send single settled hello(actual display signature)
    CR->>HH: hello(screen=3120x1440)
    HH->>HC: EvaluateDisplayChangeTransition()
    alt dynamic-reconfigure eligible
        HC-->>HH: orientation_dynamic_reconfigure_started
        HH->>HS: QueueDeferredDynamicVideoReconfigure(...)
        HS->>WS: TryBeginVideoOutputReconfigure(...)
        WS-->>HS: orientation_dynamic_reconfigure_staged_first_copy
        WS-->>HS: orientation_dynamic_reconfigure_track_replaced
        HS->>HS: wait fresh decode/render evidence
        WS-->>HS: orientation_dynamic_reconfigure_ready
        RT->>RC: recompute playout layout mode
        RC-->>RT: video_layout_mode:settling_fit|fit|fill
    else stable-stream fallback
        HC-->>HH: orientation_dynamic_reconfigure_fallback_stable_stream_started
        HH-->>HS: restore previous track + validate rollback continuity
        alt rollback ready
            HC-->>HH: orientation_dynamic_reconfigure_fallback_stable_stream_ready
            RT->>RC: recompute playout layout mode
            RC-->>RT: video_layout_mode:settling_fit|fit|fill
        else rollback timeout
            HC-->>HH: orientation_dynamic_reconfigure_fallback_restart
            HH->>HS: QueueDeferredSessionRestart(reason=display_change)
        end
    else restart fallback
        HC-->>HH: orientation_dynamic_reconfigure_fallback_restart
        HH->>HS: QueueDeferredSessionRestart(reason=display_change)
        HS->>HS: StopSessionInternal(notifyPeers=false)
        HS->>CR: lease_granted(sessionId=new)
        HS->>CR: start_session(sessionId=new)
    end
```

### 로그 해석 기준

정상 dynamic reconfigure orientation recovery 에서는 아래 순서의 로그가 보이는 것이 맞다.

- `display_change_detected`
- 필요 시 `display_change_suppressed_flap`
- 최종 `display_change_settled`
- `orientation_dynamic_reconfigure_started`
- `orientation_dynamic_reconfigure_staged_first_copy`
- `orientation_dynamic_reconfigure_track_replaced`
- 이후 host 는 reconfigure validation probe 를 즉시 보내고, fresh decode/render evidence 가 확인된 뒤에만 `orientation_dynamic_reconfigure_ready` 를 기록한다.

## host WebRTC status routing

- host 는 WebRTC status 를 두 채널로 나눈다.
  - `LogEmitted`
    - operational log.
    - Unity Console 과 Remote Control window 둘 다에 남겨야 하는 상태 전환/실패만 보낸다.
  - `StreamingStatusEmitted`
    - high-frequency diagnostics snapshot.
    - `video_keyframe_stats:*`, `video_params:*`, `video_track:*`, `video_track_copy_mode:*`, 정상 `video_capture_final_frame:*`, `graphics_sync_timeout:*`, 성공/기본 codec snapshot 을 보낸다.
- `RemoteControlWindowController` 는 diagnostics-only status 도 기존 profiler/status parser 에 넣어 해석을 유지한다.
- 따라서 host hot path 에서 자주 반복되는 neutral WebRTC snapshot 은 Remote Control diagnostics surface 에는 남지만, Unity Console 에는 더 이상 그대로 fan-out 하지 않는다.
- `orientation_dynamic_reconfigure_ready`
- Android: `orientation_recovery_path:dynamic_reconfigure`
- Android: `video_layout_mode:settling_fit`, `video_layout_mode:fit`, 또는 `video_layout_mode:fill`
- 기존 `sessionId` / peer 유지 + 새 stream resolution 적용
- first frame continuity 유지

stable-stream fallback 으로 내려간 경우에는 아래 로그가 보이는 것이 맞다.

- `display_change_detected`
- 필요 시 `display_change_suppressed_flap`
- 최종 `display_change_settled`
- `orientation_dynamic_reconfigure_started`
- `orientation_dynamic_reconfigure_fallback_stable_stream_started`
- `orientation_dynamic_reconfigure_fallback_stable_stream_ready`
- Android: `orientation_recovery_path:stable_stream`
- Android: `video_layout_mode:settling_fit`, `video_layout_mode:fit`, 또는 `video_layout_mode:fill`
- 기존 `sessionId` / peer 유지

restart fallback 으로 내려간 경우에는 아래 로그가 보이는 것이 맞다.

- `display_change_detected`
- `orientation_dynamic_reconfigure_fallback_restart`
- Android: `orientation_recovery_path:restart`
- `display_change_restart_started`
- `session_bootstrap_started`
- `offer_requested`
- `offer_sent`
- `answer_applied`
- Android: `Companion RTC session identity changed ... Recreating RTC client.`
- `peer_state:Connected`
- `first_frame_decoded`
- `first_frame_rendered`
- `first_frame_ready`

추가로 `Ignored stale pong ...` 가 fallback restart 직후 잠깐 보이는 것은 이상이 아니라,
이전 session 에서 늦게 도착한 metric 이 새 session milestone 을 오염시키지 못하게 막았다는 뜻이다.

## bootstrap / latency milestone 로그

- host session bootstrap milestone:
  - `session_bootstrap_started`
  - `webrtc_session_created`
  - `offer_requested`
  - `offer_sent`
  - `answer_applied`
  - `first_frame_decoded`
  - `first_frame_rendered`
  - `first_frame_ready`
- Android display transition milestone:
  - `display_transition_started`
  - `display_transition_settled`
  - `hello_refresh_suppressed`
  - `hello_refresh_sent`
- host milestone 은 active `sessionId` 와 일치하는 pong 에서만 진행시켜 stale session pong 가 새 세션 `first_frame_*` 를 오염시키지 않게 유지한다.
- 각 milestone 로그는 가능한 한 `elapsedMs` 또는 device/route/session context 를 포함해 transition 지연 구간을 로그만으로 좁힐 수 있게 유지한다.

## 입력 처리 흐름
1. 입력 캡처(`InputCaptureView`, 키/포인터/게임패드).
   - touch 는 `eventTimeMs + reused List<TouchSample>` callback 으로 source event time 과 sample list 를 함께 올린다.
   - `InputCaptureView` 는 active event list 와 sample pool 을 재사용하므로 callback consumer 는 리스트나 sample object 를 retain 하지 않고 즉시 소비해야 한다.
   - 각 touch sample 은 normalized radius 와 indirect/stylus/eraser flags 를 함께 가진다.
2. `CompanionInputEventBridge`가 이벤트를 `CompanionInputDispatcher`로 encode한다. touch 는 `TouchSample` list 그대로 direct encode 하고 batch header timestamp 에 `MotionEvent.eventTime` 을 넣어, host Unity injector 가 local input timeline 으로 relative touch timing 을 다시 번역할 수 있게 한다. rich touch v2 payload 는 normalized radius 와 flags 를 그대로 유지하되, stylus/eraser contact 도 이번 단계에서는 `Touchscreen` 으로만 재생한다. keyboard 는 raw Android key data 를 유지해 host Unity side 가 mapped hardware key / printable text fallback / unsupported non-text warning 경계로 처리한다. pointer 는 `RemotePointerSource` 를 유지해 host Unity side 가 mouse / touchpad / stylus 를 다른 injected device semantics 로 구분한다. 나머지 입력만 typed payload DTO 를 거친다.
3. `CompanionSessionRuntime.sendInputBinary(...)` -> `RtcClient.sendInputBinary(...)` 호출.
4. `RtcInputChannelMux`가
   - must-deliver: reliable 채널 우선 + retry queue
   - low-latency: fast 채널 우선
   정책으로 전송.

## 영상/지터 계측 흐름
1. `RtcRemoteVideoPlayoutController` decode callback 진입.
2. `RtcNetworkStatsProbe`가 `getStats` snapshot/GC sample을 갱신.
3. `RtcStatsCollector`가 decode interval/jitter spike 판단.
4. `RtcNetworkStatsProbe` 는 같은 decode sample 에서 `queueDepth`, `jitterSpike`, `freezeCountDelta`, `jitterBufferAvgDeltaMs` 를 모아 `RtcAdaptiveBufferEvidence` 를 만들고, `RtcRemoteVideoPlayoutController` 의 local policy input 으로 넘긴다.
5. `RtcEffectiveVideoBufferController` 는 `RtcAdaptiveBufferPolicy` 를 사용해 host-requested ceiling 안에서 effective buffer frame count 를 `+1/-1` step 으로만 조정하고, typed transition 으로 controller shell 에 전달한다.
6. `RtcBufferedPlayoutScheduler` 는 effective buffer 값에 맞춰 buffered queue trim/rebuffer wait/catch-up 을 계산하고, controller shell 은 실제 renderer 호출과 drain scheduling handoff 만 수행한다.
7. `RtcRemoteFrameTimestampObserver` 는 stats-sink decode probe 와 buffered render callback 양쪽에서 decode/render timestamp rule 을 담당하고, controller shell 은 그 typed result 를 `RtcClient` callback 으로만 전달한다.
8. `RtcRendererLayoutController` 는 decoded frame dimension 변화와 fullscreen render-profile state를 받아 `FIT/FILL/settling_fit` settle 및 `SurfaceViewRenderer` scaling reapply 를 담당하고, controller shell 은 그 결과만 기존 `video_layout_mode:*` / `render_scale:*` status 로 방출한다.
9. effective buffer 가 실제로 바뀌었을 때만 `video_buffer_frames:<effective>` status 가 발생하고, `CompanionSessionRuntime`/overlay 는 이 값을 현재 playout buffer 로 반영한다.
10. spike 발생 시 `video_decode_jitter_spike:schema=v2,...` 상태 이벤트 생성.
11. `CompanionSessionRuntime`이 `telemetry_event`로 host에 전달.

## steady-state display age correlation 흐름
1. host periodic ping / validation ping 이 latest capture correlation snapshot 을 sideband 로 같이 실어 보낸다.
2. Android immediate pong path 는 그 sideband 를 그대로 echo 한다.
3. buffered mode 에서는 `CompanionSessionCoordinator.PendingPong` 가 같은 sideband 를 보존하고, render callback 또는 fallback timeout flush 시에도 잃지 않는다.
4. Android 는 이번 단계에서 display frame age 를 로컬 계산하지 않는다. 기존 render-aware pong flow 만 유지한다.
5. host 는 echoed host frame timestamp 와 `clientRenderTimestampMs` 를 합쳐 steady-state `Display Age` metric 을 계산한다.

## 스레딩 원칙
- UI/lifecycle: Main thread.
- RTC bootstrap: `RtcPeerConnectionFacade` dedicated worker thread.
- telemetry drain: IO coroutine.
- DataChannel 전송 큐: `RtcInputChannelMux` 내부 synchronized gate.
- decode callback: WebRTC callback thread (짧은 작업만 수행).
- renderer bind, status/UI 반영, control handshake state는 main thread source-of-truth 로 유지한다.
- control route health: `ControlRouteHealthTracker`는 volatile 필드 기반으로 cross-thread read/write 허용.

## 수동 확인 체크리스트
- Auto Detect: USB loopback 우선, 실패 시 UDP host-find fallback.
- First session start: auto-resolution 에서 첫 `hello` display baseline 후 start 되는지, 필요 시 짧은 deferred fallback 만 쓰는지 확인.
- Manual connect: `Advanced` 토글, host:port parsing, host 정책에 따른 manual fallback disable 상태.
- Fullscreen quick actions: performance overlay, reset anchor, hide-until-exit, disconnect, exit fullscreen.
- Fullscreen/orientation transition: orientation 이 바뀌지 않는 fullscreen toggle 에서는 stream restart 가 없어야 하고, orientation flip 에서는 same-session dynamic reconfigure 가 기본이며, 실패 시 stable-stream continuity 또는 display-change restart fallback 으로 내려가야 한다.
- Active stream reconnect: control reconnect 중 video session 유지 상태 문구 확인, longer reconnect watchdog 후 retry 로 진입하는지 확인.
- Runtime hint status: decode-only, sensor enable/disable, host state, RTC status.
- Crash/runtime warning telemetry: `app_crash` / `app_runtime_error` payload가 active session 기준으로만 전송되는지 확인.
- Expected disconnect teardown: `manual_close`, `shutdown`, `control_reconnect`, host-driven session stop 같은 intentional teardown 은 neutral disconnect status 로만 surface 되고, `app_runtime_error` 또는 "unexpected exit" 성격의 runtime warning 으로 승격되지 않아야 한다.
