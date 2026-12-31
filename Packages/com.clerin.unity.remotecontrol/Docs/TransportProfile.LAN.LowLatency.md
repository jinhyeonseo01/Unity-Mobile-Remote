# Unity Remote Control 전송 프로파일 명세 (LAN / Low Latency)

이 문서는 본 프로젝트에서 채택할 **하드웨어 인코딩/디코딩 + 저지연 전송/수신** 기준을 정의한다.  
범위는 **Unity Editor Host ↔ Android Companion (내부망/LAN)** 이다.

## 1) 목표
- 유선/무선 LAN에서 조작 가능한 체감 지연 확보.
- 버퍼는 짧게 유지하되, 프레임 누락/드랍은 최소한으로 제어.
- 디바이스별 하드웨어 코덱 경로를 기본 경로로 사용.

## 2) 채택 아키텍처
1. 제어 시그널링: TCP(JSON line).
2. 영상 전송: WebRTC (SRTP, RTP/RTCP).
3. 입력/센서: WebRTC DataChannel(바이너리 프레임).
4. Host find: LAN host-find(현재 UDP host-find + host metadata 응답).

## 3) 코덱/파이프라인 정책
### 3.1 송신(Host)
- 기본 코덱: **H.264**.
- 목표: 하드웨어 인코딩 경로 우선.
- 저지연 인코딩 정책:
  - B-frame 비활성 또는 최소화.
  - GOP(키프레임 간격) 짧게 유지(권장 1~2초).
  - 프레임 큐 적체 시 오래된 프레임 우선 폐기.

### 3.2 수신(Android)
- 목표: 하드웨어 디코딩 경로 우선.
- 재생 정책:
  - 짧은 jitter/playout buffer 유지.
  - 늦게 도착한 프레임은 재생 지연 증가 대신 폐기.

## 4) 지연/복구 트레이드오프 정책
- 지연 우선 정책:
  - 긴 재전송 대기보다 다음 최신 프레임 재생을 우선.
- 손실 복구 정책:
  - RTCP 기반 피드백(NACK/PLI 계열)은 활성 유지.
  - LAN 기본값에서는 과도한 복구로 지연이 증가하지 않게 보수적으로 운용.

## 5) 입력 채널 정책
- Touch/Sensor/Keyboard/Pointer/Gamepad는 DataChannel binary로 전송.
- 모든 입력 프레임은 `seq + timestampMs`를 포함.
- Host는 중복/역순 시퀀스를 폐기하고 최신 입력을 우선 반영.
- 현재 기본:
  - `input_critical`: reliable + ordered (`Began/Ended/Canceled`, 키 입력, 버튼 입력 등 must-deliver 이벤트).
  - `input_fast`: unordered + `maxRetransmits=0` (`Moved`, 센서/게임패드 축/포인터 이동 같은 고주기 스트림).
  - `input` 레거시 채널은 하위호환 fallback으로 유지.
- Host 라우팅:
  - Touch는 순서 보장을 위해 bounded queue 처리.
  - Sensor는 최신값 슬롯(latest-only)으로 coalescing 처리.
  - Gamepad 축 스트림도 latest-only로 coalescing 처리.
  - Pointer는 버튼 down/up은 유지하고 move/scroll은 과적 시 오래된 이벤트를 trim 가능.

## 6) 품질 목표 (LAN)
- 첫 프레임 표시: 3초 이내.
- 입력 반영 지연: p95 120ms 이내.
- 정상 LAN에서 체감 끊김 최소화(프레임 드랍은 순간 허용, 지연 누적은 비허용).

## 7) 프로젝트 반영 범위
### v1 (현재 기준)
- WebRTC 기반 영상/입력 구조 채택.
- 입력 프로토콜(seq/timestamp, touch/sensor/key/pointer/gamepad binary) 반영.
- 단일 제어자 lease 모델.
- LAN 우선 운영.
- H.264 코덱 우선 협상(하드웨어 코덱 경로 유도).
- DataChannel 이중화(critical vs fast) 반영.
- Companion `videoBufferFrames` host hint를 playout ceiling 으로 동기화하고, companion 이 local jitter/freeze/queue evidence 안에서 effective buffer를 `0..ceiling` 범위로 적응시킨다.
- 모바일 orientation 변경 시 `hello(screenWidth/height)` 갱신을 통해 auto-aspect 재협상 가능.

### v1.1 (다음 단계 권장)
- 송신 bitrate/GOP/키프레임 주기 설정을 `RemoteHostSettings`로 외부화.
- 수신 측 짧은 버퍼 정책(플레이아웃 힌트) 튜닝 포인트 노출.
- 네트워크 지표(RTT/loss/jitter) 기반 동적 프로파일 전환.

## 8) 구현 가이드(요약)
- 무조건 “무손실”을 목표로 하지 않는다.  
  지연 누적이 시작되면 오래된 프레임/입력은 과감히 버리고 최신 상태를 유지한다.
- 프로파일 기본값은 `1080p60`으로 제공한다.
- 해상도 모드는 `Fixed1080p/Fixed720p/Fixed540p/AutoMobileAspect`를 지원한다.
- `AutoMobileAspect`일 때 `Full/Half/Quarter` 품질 스케일로 모바일 해상도 비율을 유지한다.
- `AutoMobileAspect`에서 모바일 orientation이 바뀌면 기본은 same-session host dynamic reconfigure(`ReplaceTrack`)를 시도하고, 실패 시에만 stable-stream continuity fallback 또는 세션 재시작 fallback 으로 내려간다.
- TURN/STUN은 필요 시 설정 기반으로만 활성화하며, LAN 기본 경로는 직접 연결을 우선한다.
- Companion buffered mode는 고정 playout clock(목표 FPS 기반)으로 drain하고, 밀릴 때 제한된 catch-up으로 지연 누적을 완화한다.
- first-pass adaptive playout은 Android companion-local 에 머문다. host bitrate/FPS profile 은 아직 고정이고, companion 만 decode jitter spike / freeze delta / jitter-buffer average delta / queue depth evidence로 effective buffer frame count를 step-up 또는 step-down 한다.

## 8.1 진단 텔레메트리(v2)
- decode jitter 이벤트 payload는 `schema=v2`를 포함한다.
- 최소 유지 필드:
  - `delta`, `avg`, `threshold`, `burst`, `frames_since_last_spike`
  - `queue_depth`, `gc_count`, `gc_time`, `mode`
  - `net_jitter`, `net_rtt`, `net_pkt_lost_d` 등 네트워크 보조 필드
- 임시 stage timer 필드(`cb_*`, `main_*`, `drain_*`, `enqueue_*`)는 제거됐다.

## 9) 센서 미러링 명세 (Virtual Sensor Device)
목표는 Android 센서를 에디터로 전송해, Unity Play Mode에서 **Input System 기준으로 센서 디바이스가 실제 연결된 것처럼** 인식시키는 것이다.

### 9.1 적용 레벨
- 동일성 보장 레벨: **Unity Input System abstraction 레벨**.
- 비목표: 안드로이드 OS/드라이버 레벨의 완전 동일 에뮬레이션.

### 9.2 데이터 경로
1. Android Sensor API 수집 (`accelerometer`, `gyroscope`, `rotation vector`).
2. DataChannel binary `SensorFrame(msgType=2)` 전송 (`seq`, `timestampMs`, validity flags 포함).
3. Host 수신 후 메인 스레드에서 Input System 이벤트로 주입.

### 9.3 Host 가상 디바이스 정책
- Host는 센서 프레임 최초 수신 시 또는 세션 시작 시 아래 디바이스를 확보한다.
  - `InputSystem.AddDevice<Accelerometer>("RemoteAccelerometer")`
  - `InputSystem.AddDevice<Gyroscope>("RemoteGyroscope")`
  - `InputSystem.AddDevice<AttitudeSensor>("RemoteAttitude")`
- 이미 존재하면 재사용한다.
- 주입은 `QueueDeltaStateEvent`를 사용한다.
- 중복/역순 시퀀스는 폐기하고 최신 프레임 우선 정책을 유지한다.

### 9.4 샘플링/버퍼 정책
- 네트워크 수신 샘플은 짧은 버퍼(또는 최신값 캐시) 전략을 사용한다.
- 메인 루프에서는 가능한 최신 센서 프레임을 우선 반영한다.
- 지연 누적을 막기 위해 오래된 센서 프레임은 폐기 가능하다.

### 9.5 좌표/정합 정책
- v1 기본: Android 원본 축 기반 값을 전달/주입한다.
- v1.1 권장: 축 변환(좌표계 정합) 옵션을 설정값으로 노출해 프로젝트별 보정 가능하게 한다.

### 9.6 엔진 코드 호환 조건
- 게임 코드가 `UnityEngine.InputSystem`의 센서 디바이스를 읽는 구조여야 한다.
- Legacy Input 경로(`Input.gyro` 등)는 본 명세의 동일성 보장 범위 밖이다.

### 9.7 수용 기준 (Acceptance)
- Play Mode에서 `InputSystem.GetDevice<Gyroscope>()`, `GetDevice<Accelerometer>()`가 null이 아니어야 한다.
- 센서 프레임 수신 중 해당 control 값(`angularVelocity`, `acceleration`, `attitude`)이 지속 갱신되어야 한다.
- 세션 종료 시 센서 업데이트가 중단되고, 재세션 시작 시 다시 갱신되어야 한다.
