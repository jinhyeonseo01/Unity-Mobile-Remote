# 리팩토링 마이그레이션 노트

이 문서는 **historical migration note** 다.
현재 구조의 canonical spec 으로 읽지 말고, active architecture 는 아래 문서를 먼저 본다.

- `Docs/Architecture.Host.Pipeline.md`
- `Docs/Architecture.Android.Companion.Pipeline.md`
- `Docs/Architecture.Protocol.Contracts.md`
- `Docs/Architecture.Diagnostics.Telemetry.md`

## 대상 버전
- 작성일: 2026-02-25
- 범위: Core(Runtime Host) + Android Companion

## 1) Host 내부 구조 변경

### 이전
- `RemoteHostService`에 tick/제어/정책/지연추정 로직이 집중.

### 이후
- tick: `HostTickPipeline`
- control routing: `ControlMessageRouter`
- route/display 판단: `SessionRouteCoordinator`
- latency 추정: `HostLatencyEstimator`
- runtime policy: `StreamingRuntimePolicyService`

### 호환성
- `IRemoteHostService` public 계약 유지.
- signaling 핵심 필드 유지.

## 2) Android 구조 변경

### MainActivity 분리
- control route: `CompanionControlRouteController`
- standby/discovery: `CompanionStandbyLoop`
- session runtime: `CompanionSessionRuntime`
- input bridge: `CompanionInputEventBridge`
- floating/fullscreen UI: `CompanionFloatingAnchorController`, `CompanionFullscreenController`, `FullscreenUiController`

### RtcClient 분리
- input datachannel mux: `RtcInputChannelMux`
- decode jitter telemetry: `RtcStatsCollector`
- peer/factory/SDP/ICE shell: `RtcPeerConnectionFacade`
- remote renderer/playout shell: `RtcRemoteVideoPlayoutController`
- decode-time `getStats` probe: `RtcNetworkStatsProbe`

## 3) 진단 스키마 변경
- jitter payload: `schema=v2` 표준화.
- 레거시 임시 필드(`cb_*`, `main_*`, `drain_*`, `enqueue_*`) 제거.

## 4) 테스트/검증 체크리스트
- `ProtocolContractSnapshotTests` 통과.
- `HostPipelineAndLatencyTests` 통과.
- Unity EditMode namespace 필터 통과.
- Android는 로컬 runtime/AAR 의존성 배치 후 Kotlin compile 재확인.

## 5) 롤백 포인트
- Host 모듈은 내부 구현 분리이며 외부 API는 동일하므로, 문제 시
  - stage 등록 순서
  - control router 매핑
  - latency estimator 호출 경로
  를 우선 점검한다.
- Android는 `RtcInputChannelMux`/`RtcStatsCollector` 분리 지점에서
  기존 동작과 동일한 채널 우선순위 및 must-deliver 큐 동작을 확인한다.
- Android UI/runtime 쪽은 `CompanionControlRouteController`/`CompanionSessionRuntime`/`CompanionInputEventBridge`
  경계에서 기존 control reconnect, ping/pong, 입력 전송 흐름이 유지되는지 확인한다.
