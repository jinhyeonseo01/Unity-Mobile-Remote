# 전면 개편 계획 (Unity 6.7)

작성 2027-01-01 · 상태: **진행 중 (묶음 1)** · 대상 에디터 6000.7.1f1

첫 버전 범위: Windows 에디터 + Android + USB. Wi-Fi는 다음 버전, iOS와 macOS 에디터는 별도로 다룬다.

목표: 휴대폰에서 조작하면 에디터의 Play Mode가 **그 휴대폰에서 실행 중인 것처럼** 반응하게 한다. 화면·터치·센서뿐 아니라 해상도, safe area, DPI, 회전까지 맞춘다.

이 문서가 프로젝트의 유일한 계획이자 진행 기록이다.

**진행 상태**
- [x] 청소: 파일, 패키지, git 이력, 옛 에이전트 지침. 6000.7.1f1에서 컴파일 오류 0
- [ ] 묶음 1: 1단계 + 2단계. 끝나면 사용자가 실기기로 확인하고, 통과한 뒤 옛 코드를 지운다
- [ ] 묶음 2: 3단계 + 4단계. 끝나면 사용자가 확인한다
- [ ] 묶음 3: 5단계와 휴대폰 정리

**시험 휴대폰**: Galaxy S26 Ultra (Android 17). 사용자의 개인 기기이므로 최종 앱 하나만 설치하고, 저장공간·시스템 설정을 건드리지 않으며, 끝나면 앱 하나만 남긴다. 시작 상태: 리모트 관련 앱 없음.

**주의**: 옛 WebRTC 코드는 Edit Mode에서 실행하지 않는다. 동기화 컨텍스트가 없어 에디터가 멈춘다.

## 1. 결론

기존 코드를 고쳐 쓰지 않고, 핵심을 작게 다시 만든다.

1. **영상 전송을 WebRTC에서 "하드웨어 H.264 직접 전송"으로 바꾼다.** scrcpy와 같은 방식이다. JPEG 같은 중간 단계를 두지 않고 처음부터 이 경로를 만든다. 1단계에서 실기기로 검증하고, 기준에 못 미치면 WebRTC 포크로 물러선다.
2. **입력을 영상에서 분리한다.** 영상이 끊기거나 꺼져도 터치는 동작한다.
3. **Device Simulator와 연동한다.** 연결된 휴대폰의 실제 화면 정보를 에디터에 적용한다.
4. **에디터 안의 Gradle 빌드를 없앤다.** 빌드된 APK를 패키지에 넣고 설치만 한다.
5. **에디터 전용 패키지로 만든다.** 사용자의 게임 빌드에 아무것도 넣지 않는다.

## 2. 확인된 사실

| 사실 | 근거 | 의미 |
|---|---|---|
| 우리 패키지는 6.7에서 오류 없이 컴파일된다 | 에디터 콘솔: 오류 0, 경고 1 | 이행 자체는 막히지 않는다 |
| `com.unity.webrtc` 3.0.0은 지원 종료 상태다 | 에디터 로그 "no longer supported on this editor version", Unity 포럼 | 장기 의존 불가 |
| Android용 `libwebrtc.aar`(62MB)가 Android 빌드 대상으로 켜져 있다 | 플러그인 `.meta` | 이 도구를 설치한 게임의 APK에 딸려 들어갈 수 있다 |
| 런타임 어셈블리가 모든 플랫폼 대상이다 | `Runtime.asmdef` | 에디터 도구가 제품 빌드에 포함된다 |
| `adb reverse`는 제어용 TCP 포트에만 쓰이고 영상은 ICE로 간다 | `StandbyMaintenance.cs`, `RtcPeerConnectionFacade.kt` | "USB 연결"이어도 영상과 입력은 Wi-Fi를 탄다(코드상 판단) |
| 입력이 WebRTC DataChannel에 묶여 있고, 버전이 다르면 조용히 버린다 | `RemoteInputRouter.cs` | 미해결 P0 "터치/센서가 안 옴"의 유력한 원인 |
| `GetDevice<Touchscreen>()`으로 기존 장치를 가져다 쓰고, 만든 가상 장치를 제거하지 않는다 | Injector 코드, `RemoveDevice` 0건 | 터치 노트북에서 충돌하고 세션 후 장치가 남는다 |
| 페어링 토큰 기본값이 `123456`이고 모든 네트워크에서 수신한다 | `RemoteHostSettings.cs`, `SignalingServer.cs` | 같은 네트워크의 누구나 조작 가능 |
| 해상도 변경에 내부 API 리플렉션 298줄을 쓴다 | `RemoteControlGameViewUtility.cs` | 공개 API `PlayModeWindow`로 대체 가능 |
| `Screen.safeArea/dpi/orientation/cutouts`는 시뮬레이터 값을 따른다 | 6.7 IL 확인 | 게임 코드 수정 없이 실기기 값 재현 가능 |
| `SystemInfo`, `Application.platform`은 `UnityEngine.Device.*`로 읽을 때만 시뮬레이션된다 | 6.7 IL 확인 | 문서에 한계로 명시해야 한다 |
| 패키지가 URP를 참조하지만 사용하지 않는다 | 코드 검색 0건 | 참조 제거 완료 |

| H.264 인코더 개발 조건이 갖춰져 있다 | Media Foundation 조회에서 `NVIDIA H.264 Encoder MFT` 확인. Visual Studio 2026 C++, Windows SDK, CMake, Unity D3D12 플러그인 헤더 설치됨 | 추가 설치 없이 시작할 수 있다 |

**아직 모르는 것**
- Unity(D3D12) 화면을 CPU 복사 없이 인코더에 넘길 수 있는지. 1단계의 첫 확인 항목이다.
- AMD/Intel GPU에서의 동작. 이 PC에는 NVIDIA만 있다.
- 6.7 Play Mode에서 기존 WebRTC 영상이 실제로 나오는지. 코덱 목록 조회(H.264 NvCodec)까지만 확인했다.
- Simulator 화면에서도 최종 화면 캡처가 되는지.
- 직접 전송 방식의 실제 지연 시간.

## 3. 유사 프로젝트에서 얻은 것

| 프로젝트 | 방식 | 가져올 점 / 한계 |
|---|---|---|
| [scrcpy](https://github.com/Genymobile/scrcpy/blob/master/doc/develop.md) | `adb reverse`, 영상/제어 소켓 분리, H.264 | 전송 구조의 기준. 서버와 클라이언트 버전 일치를 강제한다 |
| [HyperSonic Remote](https://github.com/wabiplant/hypersonic-remote-for-unity-receiver) (MIT) | UDP 입력 + 별도 TCP 영상 | [입력 우선 설계](https://dev.to/wabiplant/building-an-input-first-remote-for-unity-separating-the-touch-channel-from-the-video-channel-1pe). 프레임 사이에 끝난 탭을 잃지 않는 손가락별 큐. iPhone 전용 |
| [unity-playlink](https://github.com/alvaris924/unity-playlink) | JPEG, 최대 24fps, 브라우저 | 앱 설치가 없다. 재사용 라이선스 없음, Tailscale 필수 |
| Unity Remote 5 / Input System | 내장 `UnityRemoteSupport` | 가상 장치에 `Remote` 표시를 하고 연결 종료 시 제거한다 |
| [com.fdgs.webrtc](https://github.com/FireDragonGameStudio/com.unity.webrtc.fdgs) | WebRTC 커뮤니티 포크(M156) | 대체안. git 패키지라 [우리 `package.json`의 의존성으로 선언할 수 없다](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-git-dependencies/upm-git) |

조사한 도구 중 **실기기 safe area·DPI 반영이나 레거시 Input 지원을 내세운 곳은 없었다.** 첫 버전은 실기기 재현을 차별점으로 삼는다.

**차용점** (코드가 아니라 설계만 가져온다)

| 출처 | 가져오는 것 | 다르게 하는 것 |
|---|---|---|
| scrcpy | 영상과 제어 소켓 분리, `adb reverse`, 버퍼 없이 최신 화면 표시 | 버전이 완전히 같아야 하는 규칙은 완화 |
| HyperSonic Remote | 영상과 무관한 터치, 짧은 탭도 한 프레임씩 보장 | UDP 대신 USB 위의 TCP |
| unity-playlink | 휴대폰 응답 속도에 따른 화질 조절 | JPEG 대신 H.264 비트레이트 조절 |
| Unity 내장 리모트 | 가상 장치 생성과 종료 시 제거 | 영상 전송 방식은 참고하지 않음 |

## 4. 목표 구조

```
 휴대폰 (Kotlin)                               Unity 에디터 (Editor 전용)
┌──────────────────┐   소켓 1: 제어 + 입력   ┌──────────────────────────────┐
│ 터치/센서 수집    │ ──────────────────────▶ │ Session ─▶ Input 주입         │
│ 화면 정보        │ ◀────────────────────── │    └────▶ Device Mirror      │
│                  │   소켓 2: 영상          │                              │
│ MediaCodec 디코더 │ ◀────────────────────── │ Capture ─▶ Encoder(네이티브)  │
└──────────────────┘                         └──────────────────────────────┘
          USB: adb reverse  /  다음 버전 Wi-Fi: 같은 프로토콜, QR 페어링
```

### 영상
- 캡처: 현재와 같은 `ScreenCapture` 최종 화면. UI 오버레이까지 포함된다.
- 인코더: 얇은 C++ 플러그인. Windows 표준인 Media Foundation 하나로 NVIDIA·AMD·Intel의 하드웨어 인코더를 쓴다. 지연이 기준을 넘으면 NVENC 직접 호출을 추가한다. D3D12가 우선이다(현재 에디터 기본값).
- JPEG 대체 경로는 만들지 않는다. 하드웨어 인코더가 없으면 원인을 화면에 표시하고, 터치와 센서는 계속 동작한다.
- 지연과 버퍼 관리는 5장을 따른다.
- 회전하면 인코더를 새 해상도로 재시작하고 키프레임을 보낸다. 지금의 3단계 회전 복구(동적 재구성 → 롤백 → 재시작)는 없앤다.

### 입력
- `InputSystem.onBeforeUpdate`에서 주입해 해당 프레임에 바로 반영한다.
- 전용 가상 장치만 사용하고, 세션이 끝나면 제거한다.
- 짧은 탭도 Began과 Ended가 각각 한 프레임씩 보이도록 보장한다.
- 레거시 `Input.touches`는 첫 버전에서 제외한다. 비공개 API `Input.SimulateTouch`에 의존해야 하기 때문이다.

### 실기기 재현 (Device Mirror)
- 휴대폰이 해상도, DPI, safe area, 컷아웃, 회전, 기기 정보를 보낸다.
- 그 값으로 `.device` 정의를 만들어 Simulator 보기에 적용한다.
- Simulator를 원하지 않으면 Game 보기 + `PlayModeWindow.SetCustomRenderingResolution`을 쓴다.

### 연결과 보안
- USB는 PC 내부 주소(127.0.0.1)에서만 수신한다.
- (다음 버전) Wi-Fi는 직접 켜야 하고, QR의 일회용 무작위 키로만 연결된다. 고정 토큰은 없앤다.
- 버전 호환 규칙은 6장을 따른다.

### 6.8(CoreCLR) 대비
- `AppDomain` 사용과 전역 static 상태를 없애고, 백그라운드 작업은 도메인 리로드 때 취소한다.

## 5. 지연과 버퍼

원칙: **쌓지 않는다. 밀리면 인코딩하기 전에 건너뛴다.**

예상치(1080p 60fps, USB). 측정값이 아니라 추정이며 1단계에서 실측으로 바꾼다.

| 구간 | 예상 |
|---|---|
| 인코딩 | 3~8ms |
| USB 전송 (20Mbps에서 프레임당 약 42KB) | 1~4ms |
| 휴대폰 디코딩 | 5~15ms |
| 화면 갱신 대기 | 8~25ms |
| 캡처 → 휴대폰 표시 | 약 20~50ms |
| 터치 → 결과 표시 (게임 프레임 포함) | 약 50~90ms |

- **흐름 제어**: 휴대폰이 프레임마다 응답한다. 응답을 받지 못한 프레임은 최대 2장이다. TCP와 `adb` 내부에 쌓이는 양도 이것으로 제한한다. `TCP_NODELAY`를 켠다.
- **버리는 위치**: H.264는 앞 프레임을 참조하므로 인코딩한 프레임은 버리지 않는다. PC는 인코딩 전에, 휴대폰은 디코딩 후에만 버리고 가장 최신 화면을 표시한다.
- **인코더**: 저지연 모드, B프레임 없음. 키프레임은 시작·회전·복구 요청 때만 보내고 크기를 제한한다. 영상과 터치가 같은 케이블을 쓰기 때문이다.
- **화질 조절**: 응답이 느려지면 비트레이트를 빨리 낮추고, 안정되면 천천히 올린다. 시작값은 느린 프레임 3장에 한 단계 내림, 빠른 프레임 48장에 한 단계 올림.
- **디코더**: Android 11 이상은 `KEY_LOW_LATENCY`를 쓴다. 프레임을 쌓아두는 기종을 막기 위해 SPS에 재정렬 0을 명시하고 실기기로 확인한다.
- **포커스**: 휴대폰을 만지는 동안 에디터가 포커스를 잃어도 게임 속도가 떨어지지 않게 한다.
- **측정**: 양쪽 시계 차이를 보정해 캡처·인코딩·수신·디코딩·표시 시각을 기록하고 에디터 창에 표시한다. 최종 판정은 고속 카메라로 교차 확인한다.

## 6. 프로토콜과 호환성

- **형식**: 메시지마다 종류와 길이를 둔다. 모르는 종류는 건너뛰고, 필드는 뒤에만 추가한다.
- **첫 인사**: 프로토콜 번호와 지원 기능을 교환한다. 이 메시지의 형식은 영구히 고정해, 버전이 달라도 양쪽 화면에 원인과 "앱 업데이트" 버튼을 표시한다. 조용히 버리지 않는다.
- **비교 기준**: 패키지 버전이 아니라 프로토콜 번호로 비교한다. 앱은 현재와 바로 이전 번호를 지원한다. 패키지 버전이 다른 Unity 프로젝트를 오갈 때 앱을 매번 다시 설치하지 않게 하기 위해서다.
- **앱 서명**: 서명 키를 하나로 유지한다. 키가 바뀌면 앱을 지우고 다시 설치해야 한다. 키는 저장소에 넣지 않는다.
- **호환하지 않는 것**: 기존 앱, scrcpy, Unity Remote 앱. 공개 전이라 이전 프로토콜은 이어가지 않는다.
- **터치 시각**: 휴대폰의 터치 발생 시각(`MotionEvent.eventTime`)을 함께 보내 에디터 시간으로 변환한다. 옛 구현에서 이어받는다.

예상 위험: 제어 프로토콜은 낮음, 기종별 디코더 지연은 높음.

## 7. 폴더와 의존성

```
Packages/com.clerin.unity.remotecontrol/
  Editor/        Session, Transport, Input, Video, DeviceMirror, Adb, UI(UXML/USS)
  PlayMode/      캡처용 MonoBehaviour만. UNITY_EDITOR 조건으로 게임 빌드에서 제외
  Plugins/       인코더 DLL (Editor 전용)
  Companion~/    서명된 APK
  Samples~/      데모 씬 (현재 Assets/RemoteControlSamples)
  Documentation~/ 사용자 문서
  Tests/
Companion/Android/   앱 소스 (패키지 밖으로 이동)
Native/Encoder/      플러그인 소스 (CMake)
Docs/                개발 문서
```

**패키지 의존성**: `com.unity.inputsystem`과 실제 쓰는 내장 모듈(screencapture, uielements, jsonserialize 등)만 남긴다. 최소 버전은 6000.7이다.

**프로젝트에서 제거**: 불필요한 패키지와 옛 MCP는 정리를 마쳤다(직접 의존성 51개 → 9개). WebRTC는 1단계 통과 후 제거한다.
**유지**: URP와 uGUI(데모용), test-framework, IDE 패키지, `com.unity.pipeline`(현재 MCP).

## 8. UI/UX

**에디터 창**: 현재 탭 6개에 최소 크기 980×760이다. 도킹 가능한 좁은 단일 화면으로 바꾼다.

- 상단: 기기 이름, 연결 상태, 지연 시간, FPS
- 중앙: 상황에 맞는 **버튼 하나**. "휴대폰을 USB로 연결하세요" → "앱 설치" → "연결됨, Play를 누르세요"
- 하단: 화질 3단계, 센서 켜기/끄기, Simulator/Game 보기 선택
- 접힘: 고급 설정, 진단 로그
- "Standby", "Session", "Lease" 같은 내부 용어는 화면에서 없앤다.
- 메인 툴바에 연결 상태와 바로가기를 둔다.

**휴대폰 앱**: 켜면 바로 연결을 시도하고, 연결되면 곧바로 전체 화면이다. 끊기면 마지막 화면 위에 "다시 연결 중"만 표시한다. 메뉴는 떠 있는 버튼 대신 가장자리 제스처로 연다. 게임 터치를 가리지 않기 위해서다.

## 9. 단계

각 단계는 통과 기준을 만족해야 다음으로 간다. 옛 코드는 사용자가 묶음 1을 확인하기 전까지 지우지 않는다.

| 단계 | 내용 | 통과 기준 |
|---|---|---|
| **1-1. 인코더** | D3D12 화면 → Media Foundation H.264. 휴대폰 없이 파일로 저장 | 1080p 60fps, CPU 복사 없음, 저장한 영상이 정상 재생 |
| **1-2. 휴대폰 재생** | `adb reverse` → MediaCodec | 캡처 → 표시 50ms 이하, 10분 연속 안정, 회전 후 복구. 전송을 일부러 늦춰도 지연이 누적되지 않음 |
| **1-3. 터치 왕복** | 휴대폰 터치 → Input System | 영상을 꺼도 터치 동작. 짧은 탭 누락 0 |
| **2. 핵심 재작성** | 세션, 프로토콜, 입력, 재연결. 옛 Runtime/BuildTools 제거 | Play 진입·종료와 케이블 분리에서 자동 복구. 버전이 다른 앱에서 원인과 업데이트 안내 표시. 게임 빌드에 포함물 0 |
| **3. 실기기 재현** | Device Mirror, 회전, 센서 | safe area·DPI·회전 값이 실기기와 일치 |
| **4. UI/UX** | 에디터 창, 앱 화면 | USB 연결부터 첫 화면까지 클릭 2회 이하 |
| **5. 마무리** | 문서, 샘플, 0.2.0 | 새 프로젝트에 설치해 README만으로 동작 |
| 다음 버전 | Wi-Fi: 탐색, QR 페어링, 품질 자동 조절 | 키 없는 접속 거부. 손실 환경에서 입력 유지 |

1단계가 기준에 못 미치면 `com.fdgs.webrtc`를 패키지에 내장하고, 나머지 설계는 그대로 간다. 영상 전송은 인터페이스 하나로 격리한다.

## 10. 문서와 테스트 정리

- 옛 에이전트 지침과 상태 기록(`AGENTS.md`, `AGENT_RULES.md`, `DECISIONS.md`, `TODOS.md` 등)과 패키지의 `AI.*.md`는 삭제했다. 미해결이던 "터치/센서가 안 옴"은 2단계의 새 입력 경로로 대체한다.
- 남은 패키지 문서 11개는 옛 코드의 참고 자료다. 2단계에서 옛 코드와 함께 지우고 네 개로 새로 쓴다: 사용자 README, 구조, 프로토콜, 개발 가이드.
- 테스트는 비공개 멤버를 리플렉션으로 검사하는 대신 공개 동작을 검사한다. C#과 Kotlin은 같은 바이트 예시 파일로 프로토콜을 검증한다.
- 템플릿 파일, 루트 로그, `SKILLS/`는 삭제했다. 남은 삭제 후보는 iOS Swift 뼈대(118줄)다.

## 11. 감수해야 할 점

- C++ 플러그인을 직접 유지해야 한다. 가장 큰 비용이자 위험이다. 그래서 1-1에서 인코더만 따로 먼저 검증한다.
- WebRTC를 버리면 브라우저 기반 iPhone 클라이언트라는 지름길도 없어진다. iOS는 이번 범위에서 빼고, 이후 네이티브 앱으로 다룬다(Mac 필요).
- 에디터 GPU 성능이 휴대폰과 같아지지는 않는다. 성능 측정은 여전히 실제 빌드로 해야 한다.
- 진동(`Handheld.Vibrate`)과 화상 키보드는 가로챌 공개 API를 확인하지 못했다. 2단계 이후 별도로 조사한다.
