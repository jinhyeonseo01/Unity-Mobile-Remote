# 프로토콜 계약 명세

이 문서는 `ControlMessage` 와 input binary protocol 의 **최소 호환 계약(minimum compatibility contract)** 을 고정한다.

즉 이 문서는 "현재 DTO의 전체 필드 목록" 자체를 대신하지 않는다.

- full DTO inventory / drift guard source-of-truth:
  - `Runtime/Signaling/ControlMessage.cs`
  - `CompanionApps~/Android/.../protocol/ControlMessage.kt`
  - `CompanionApps~/iOS/.../Protocol/ControlMessage.swift`
  - `Tests/EditMode/Protocol/ProtocolParityGuardTests.cs`
- 이 문서의 역할:
  - 필드 제거/개명 시 가장 위험한 호환 핵심을 분명히 하는 것
  - 필드가 추가되더라도 어떤 성격의 그룹인지 분리해서 읽게 하는 것

## 1. ControlMessage 계약

### 유지 대상(호환 핵심)
- `type`
- `sessionId`
- `selectedDeviceId`
- `deviceId`
- `pairingToken`
- `sdpType`, `sdp`
- `candidate`, `sdpMid`, `sdpMLineIndex`
- `pingId`, `hostTimestampMs`
- `clientReceiveTimestampMs`, `clientSendTimestampMs`
- `clientDecodeTimestampMs`, `clientRenderTimestampMs`
- `videoBufferFrames`, `targetFrameRate`, `decodeOnlyVideo`
- `telemetryType`, `telemetryPayload`

### 현재 공통 DTO에 존재하지만 "최소 계약"보다 넓은 필드
- route / companion identity
  - `clientId`
  - `displayName`
  - `platform`
  - `appVersion`
  - `supportsTouch`
  - `supportsSensors`
  - `screenWidth`, `screenHeight`
- host 상태 / runtime hint
  - `hostState`
  - `enableManualIpFallback`
  - `enableSensors`
  - `videoBufferMs`
  - `error`
- diagnostics timing sideband
  - `hostVideoFrameTimestampMs`
  - `hostVideoFrameSequence`

위 필드도 현재 Unity / Android / iOS DTO에는 같이 존재하며, parity guard 대상이다.
다만 protocol compatibility 관점에서는 다음 두 층으로 읽는다.

1. 필드 이름/의미가 바뀌면 즉시 session/signaling 을 깨뜨리는 최소 계약
2. 현재 구현이 사용하는 wider DTO inventory

따라서 새 필드를 추가할 때는 "이 문서의 최소 계약에 승격해야 하는가"와 "DTO parity guard에만 추가하면 되는가"를 구분한다.

### 변경 원칙
- signaling/입력 전달 핵심 필드는 제거/이름 변경 금지.
- `clientId` 는 현재 host route bookkeeping 필드이며 최소 호환 계약보다 넓은 DTO inventory 에 속한다.
- 부가 진단 필드는 `telemetryPayload` 또는 wider control DTO sideband 로 확장한다.
- steady-state display-age correlation 필드(`hostVideoFrameTimestampMs`, `hostVideoFrameSequence`)는 ping/pong diagnostics surface 이며, minimum compatibility contract 으로 승격되지는 않는다.
- DTO field set 자체의 drift 는 `ProtocolParityGuardTests` 로 막고, 최소 계약 drift 는 이 문서 + snapshot test 로 막는다.

## 2. Input Binary 계약

### Header (Little Endian, 고정)
- `version` (1 byte)
- `type` (1 byte)
- `sequence` (4 bytes, uint32)
- `timestampMs` (8 bytes, uint64)

### Message type
- `1`: TouchBatch
- `2`: SensorFrame
- `3`: KeyEvent
- `4`: PointerEvent
- `5`: GamepadState

### 호환 규칙
- `version` 불일치 payload는 파싱 실패로 처리.
- seq 역행/중복은 host 라우터에서 폐기 가능.
- sensor 확장 필드는 legacy payload 길이와 공존 가능해야 한다.
- current touch contract 는 `version = 2` hard cutover 기준이다.
- implementation boundary
  - public facade 는 `Runtime/Input/Protocol/InputBinaryProtocol.cs` 에 유지한다.
  - type별 payload layout/legacy compatibility/clamping 소유권은 internal codec helper로 분리한다.

### TouchBatch v2 point layout
- point layout:
  - `[touchId:int32]`
  - `[phase:byte]`
  - `[flags:byte]`
  - `[reserved:uint16]`
  - `[xNorm:float]`
  - `[yNorm:float]`
  - `[pressure:float]`
  - `[radiusXNorm:float]`
  - `[radiusYNorm:float]`
- `flags`
  - bit 0: `Indirect`
  - bit 1: `Stylus`
  - bit 2: `Eraser`
- `timestampMs`
  - touch batch header timestamp 는 generic send time 이 아니라 companion touch-source `eventTime` 이다.
- hard cutover rule
  - old `version = 1` touch payload 는 backward compatibility parse 를 두지 않고 실패로 처리한다.

## 3. 테스트 가드
- `Tests/EditMode/Protocol/ProtocolContractSnapshotTests.cs`
  - Control JSON 핵심 필드 포함 여부.
  - Binary header 타입별 안정성.
- `Tests/EditMode/Protocol/ProtocolParityGuardTests.cs`
  - Unity / Android / iOS `ControlMessage` 필드 집합 parity.
  - input protocol constants parity.
- `Tests/EditMode/Protocol/InputBinaryProtocolTests.cs`
  - frame 타입별 round-trip + legacy payload 파싱.

