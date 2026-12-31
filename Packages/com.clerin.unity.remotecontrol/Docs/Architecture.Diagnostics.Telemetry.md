# Diagnostics / Telemetry 명세

이 문서는 현재 companion -> host -> editor 로 올라오는 **telemetry payload** 와 **status-style telemetry token** 의 의미를 고정한다.

범위:
- companion 이 `telemetry_event` 로 보내는 payload / token
- host log relay 형식
- editor parser / user-facing status surface 가 기대하는 최소 의미

범위 밖:
- 모든 runtime log 문자열의 완전한 인벤토리
- host 쪽 내부 milestone log (`orientation_dynamic_reconfigure_*` 등)의 전체 사전

## 목적
지터/병목 분석에 필요한 최소 필드만 유지하고, 임시 계측(`//Temp`) 의존을 제거한다.

## 이벤트 타입
- `telemetry_event` (`ControlMessage.type`)
  - `telemetryType=video_decode_jitter_spike`
  - `telemetryType=video_status`
  - `telemetryType=app_runtime_error` / `app_crash`

### runtime error suppression rule
- `app_runtime_error`
  - active session 이 있을 때만 전송된다.
  - `manual_close`, `shutdown`, `control_reconnect`, host-driven session stop 같은 expected disconnect teardown 동안 발생한 non-fatal cleanup noise 는 telemetry 로 올리지 않는다.
  - 즉 "transport/session teardown 중 발생한 secondary exception" 과 "실제 companion runtime fault" 는 구분되어야 한다.

## `video_status` token 규칙

`video_status` 는 수치 payload 보다 "현재 companion playout / recovery 상태"를 짧은 token 으로 전달할 때 쓴다.

### 현재 사용 중인 token 카테고리
- renderer / sink 상태
  - `video_sink_mode:direct`
  - `video_sink_mode:buffered`
  - `video_track_attached`
- layout / fullscreen playout 상태
  - `video_layout_mode:fit`
  - `video_layout_mode:fill`
- orientation recovery path 상태
  - `orientation_recovery_path:dynamic_reconfigure`
  - `orientation_recovery_path:stable_stream`
  - `orientation_recovery_path:restart`

### 해석 원칙
- `video_layout_mode:fit`
  - frame 전체를 보존하는 continuity-first playout
  - bars 가 남을 수 있다
- `video_layout_mode:fill`
  - same-aspect fullscreen 또는 bars 감소를 위한 crop-first playout
  - 바깥 가장자리가 잘릴 수 있다
- `orientation_recovery_path:*`
  - orientation change 이후 어떤 복구 경로가 실제로 사용되었는지 나타낸다
  - `dynamic_reconfigure`: same peer/session 에서 host output resolution 재동기화 성공
  - `stable_stream`: old stream 유지 + Android layout adaptation fallback
  - `restart`: 마지막 복구 수단

Editor/user-facing surface 는 이 token 을 raw telemetry 그대로 노출하지 않고 status text helper 를 거친 설명형 문구로 변환할 수 있다.
알 수 없는 `video_status` token 은 안전하게 무시하거나 raw diagnostic string 으로만 유지해야 한다.

## `video_decode_jitter_spike` v2 payload
payload는 `k=v` CSV 형태이며 `schema=v2`를 반드시 포함한다.

### 필수 키
- `schema`
- `delta`
- `avg`
- `threshold`
- `burst`
- `frames_since_last_spike`
- `queue_depth`
- `gc_count`
- `gc_time`
- `mode`

### 네트워크 보조 키
- `net_age`
- `net_jitter`
- `net_rtt`
- `net_jb_avg`
- `net_jb_emit`
- `net_jb_emit_d`
- `net_jb_avg_d`
- `net_pkt_recv`
- `net_pkt_recv_d`
- `net_pkt_lost`
- `net_pkt_lost_d`
- `net_frames_dec`
- `net_frames_dec_d`
- `net_freeze`
- `net_freeze_d`

### 레거시 필드 정책
아래 필드는 v2에서 제거 대상이다.
- `cb_*`
- `main_*`
- `enqueue_*`
- `drain_*`

Editor parser는 v2 필드가 없더라도 안전하게 degrade 해야 한다.

## Host/Editor 파서 동기화
- Host는 `CompanionTelemetry: <type>:<payload>` 형식으로 로그 전달.
- Host는 steady-state streaming diagnostics 를 `IRemoteHostService.CurrentSteadyStateTelemetry` 로도 유지한다.
  - 포함 필드:
    - `Display Age`
    - `Control Latency`
    - sender bitrate / fps
    - configured `video_params`
    - `graphics_sync_timeout`
    - decode-jitter summary (`spikeCount`, last delta/avg/threshold/burst/frames/gc/mode)
  - update source:
    - pong -> control latency / display age
    - WebRTC tick -> sender throughput
    - `video_params:*`, `graphics_sync_timeout:*` -> host streaming status parser
    - `telemetryType=video_decode_jitter_spike` -> companion telemetry payload parser
- Host WebRTC status routing 은 두 경로로 나뉜다.
  - `LogEmitted`
    - Unity Console 과 Remote Control log surface 양쪽에 남겨야 하는 operational log 전용.
    - 예: `peer_state:*`, `offer_*`, `answer_applied`, `input_channel_*`, `orientation_dynamic_reconfigure_*`, `orientation_recovery_path:*`, `*failed*`, `*timeout*`, `*closed*`.
  - `StreamingStatusEmitted`
    - high-frequency WebRTC diagnostics snapshot 전용.
    - 예: `video_keyframe_stats:*`, `video_params:*`, `video_track:*`, `video_track_copy_mode:*`, 정상 `video_capture_final_frame:*`, `graphics_sync_timeout:*`, 성공/기본 codec snapshot.
    - Remote Control window 는 이 diagnostics event 를 직접 받아 profiler/status parser 에 넣고, Unity Console 에는 fan-out 하지 않는다.
- Editor header / profiler summary surface 는 steady-state values 를 raw status parsing 이 아니라 host snapshot 에서 읽는다.
- Editor `RemoteControlWindow.ParseWebRtcStatusForProfiler(...)`는 이제 steady-state summary 를 직접 만들지 않고 event history / non-steady-state counters 에만 남는다.
  - 유지 대상:
    - `video_keyframe_stats:*`
    - `video_capture_fallback:*`
    - `video_params_error:*`
    - timeout / peer disconnect event history
  - decode-jitter chart sample insertion은 raw jitter string 재파싱이 아니라 host snapshot `spikeCount` 증가를 기준으로 한다.
- 따라서 host hot path 에서 주기적으로 반복되는 neutral WebRTC snapshot 은
  - source-level dedupe 후
  - diagnostics-only event 로 라우팅되고
  - operational transition/failure log 만 Console 에 남는 것이 현재 정책이다.
- user-facing Android 상태 surface 는 `video_status` token 을 `CompanionStatusText` 를 통해 설명형 문구로 바꾼다.
- orientation recovery rollback token 은 provisional/settled/restart 단계를 구분한다.
  - `orientation_dynamic_reconfigure_fallback_stable_stream_started:*`
  - `orientation_dynamic_reconfigure_fallback_stable_stream_ready:*`
  - `orientation_dynamic_reconfigure_fallback_restart:*`
- 따라서 새로운 `video_status` token 을 추가할 때는
  1. Android telemetry emit
  2. Android status text mapping
  3. 필요 시 editor diagnostic interpretation
  를 함께 갱신해야 한다.
