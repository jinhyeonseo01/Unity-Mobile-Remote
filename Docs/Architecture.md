# 구조

휴대폰에서 조작하면 에디터의 Play Mode가 그 휴대폰에서 실행 중인 것처럼 반응하게 하는 도구다. 세 부분으로 나뉜다.

| 부분 | 위치 | 하는 일 |
|---|---|---|
| Unity 패키지 (C#) | `Packages/com.clerin.unity.remotecontrol` | 연결, 입력 전달, 화면 맞춤, 캡처, 창 |
| 인코더 (C++) | `Native/Encoder` | GPU 화면을 H.264로 압축 |
| 휴대폰 앱 (Kotlin) | `Companion/Android` | 영상과 소리 재생, 터치·센서·키보드 전송 |

```
 휴대폰 앱                                      Unity 에디터
┌───────────────────┐   소켓 1: 제어 + 입력   ┌─────────────────────────────┐
│ 터치·센서·키보드   │ ──────────────────────▶ │ RemoteHost ─▶ PlayInput     │
│ 화면·환경 정보     │ ◀────────────────────── │     └──────▶ PhoneView      │
│                   │   소켓 2: 영상          │                             │
│ VideoDecoder      │ ◀────────────────────── │ VideoStream ─▶ 인코더 DLL    │
│                   │   소켓 3: 소리          │                             │
│ SoundPlayer       │ ◀────────────────────── │ SoundStream                 │
└───────────────────┘                         └─────────────────────────────┘
                 adb reverse (USB), 에디터는 127.0.0.1에서만 수신
```

소켓을 나눈 이유는 큰 영상 프레임이 터치나 소리를 늦추지 않게 하기 위해서다. 영상이 멈춰도 입력은 동작한다. 메시지 형식은 [Protocol.md](Protocol.md)에 있다.

## 패키지

`Core/Editor`의 폴더별 역할이다.

| 폴더 | 핵심 파일 | 역할 |
|---|---|---|
| `Session` | `RemoteHost` | 에디터와 함께 시작하고, 연결된 휴대폰과 실행 중인 게임을 이어 준다. 일은 아래 클래스가 한다 |
| | `RemoteServer`, `Connection` | 소켓 수신과 첫 인사, 메시지 단위 읽기와 쓰기 |
| | `PhoneSession` | 연결 하나에 딸린 모든 것: 휴대폰 정보, 시계, 마지막 응답 시각, 영상과 소리 소켓. 연결이 끝나면 통째로 버린다 |
| | `Heartbeat` | 연결 확인과 adb 통로 되살리기. 메인 스레드와 따로 돈다 |
| | `GameFrames` | Play 한 번 동안의 게임 속도, 가려짐, 일시정지 중 한 프레임 넘기기 |
| | `EditorClock`, `ClockSync` | 에디터의 시각, 휴대폰 시계와의 차이. 최근 32회 중 왕복이 가장 짧은 값을 쓴다 |
| | `AppSwitch` | 앱을 나가면 게임을 멈추고 `OnApplicationPause`를 보낸다 |
| | `RemoteSettings` | 창에서 고른 값. 이 PC에만 저장한다 |
| | `CoveredGameLimit` | **임시 코드.** 아래 "알려진 Unity 문제" 참고 |
| `Protocol` | `Wire` | 메시지 종류, 읽기와 쓰기 |
| | `PhoneMessages`, `EditorMessages` | 휴대폰이 보내는 내용과 에디터가 보내는 내용. 필드 배치는 여기에만 있다 |
| `Input` | `PlayInput` | 입력의 입구. 연결 상태에 맞춰 아래 셋을 켜고 끈다 |
| | `RemoteInput`, `TouchQueue` | Input System의 가상 터치스크린과 센서, 터치를 프레임별로 나누기 |
| | `PhoneKeyboard`, `GameTextField` | 휴대폰 키보드와 글 맞추기, 포커스를 받은 입력 필드(uGUI, TMP, UI Toolkit) 찾기 |
| `Video` | `VideoStream` | 캡처와 전송 |
| | `VideoPipeline` | 인코더와 흐름 제어, 텍스처 한 벌. 크기나 설정이 바뀌면 통째로 새로 만든다 |
| | `FlowControl` | 확인받지 못한 프레임을 USB에서는 2장, 무선 adb에서는 60ms분으로 제한하고 비트레이트를 조절한다 |
| | `NativeEncoder` | 인코더 DLL 호출 |
| | `LatencyStats` | 프레임별 시각을 모아 구간별 지연을 낸다 |
| `Sound` | `SoundStream` | 게임 소리를 압축하지 않고 전송 |
| `View` | `PhoneView` | Play 동안 보기와 품질 단계를 휴대폰에 맞추고, 끝나면 되돌린다 |
| | `SimulatorView`, `EditorInternals` | Unity 내부 API를 쓰는 곳. 아래 표 참고 |
| | `ScreenGeometry` | safe area와 컷아웃을 네 방향으로 바꾼다 |
| `Adb` | `AdbClient` | adb 서버와 직접 통신한다 |
| | `PhoneList` | adb 목록의 줄(연결)을 휴대폰으로 바꾸고, 쓸 휴대폰을 고른다 |
| | `WifiLink` | 사용자가 켠 휴대폰을 네트워크에서 찾아 adb로 연결한다 |
| | `PhoneLink` | 휴대폰의 응답을 확인하고, 쓰는 휴대폰에만 통로를 열어 둔다 |
| | `AppFile` | 설치할 앱을 정한다: 직접 빌드한 것이 있으면 그것, 없으면 GitHub 최신 릴리즈에서 받은 것 |
| `UI` | `RemoteWindow`, `RemoteToolbar`, `EnvironmentChecks` | 창, 툴바 버튼, 환경 확인 |

### 상태의 수명

상태는 수명이 같은 것끼리 한 객체에 둔다. 끝날 때 객체를 버리면 되므로 따로 지울 목록이 없다.

| 수명 | 객체 |
|---|---|
| 스크립트를 다시 불러올 때까지 | `RemoteServer`, `PhoneLink`, `WifiLink`, `Heartbeat`, `PlayInput` |
| 휴대폰 연결 하나 | `PhoneSession` |
| Play 한 번 | `GameFrames`, `RemoteInput` |
| 연결과 Play가 겹치는 동안 | `VideoStream`, `SoundStream` |
| 영상 크기와 설정이 같은 동안 | `VideoPipeline` |

Play를 넘어 남는 정적 필드가 있는 클래스에는 `[NoAutoStaticsCleanup]`을 붙인다. 도메인을 다시 불러오지 않는 프로젝트에서 Unity가 값을 지우지 않게 하기 위해서다.

`Core/PlayMode`에는 프레임이 다 그려진 시점을 알리는 `FrameHook`과 게임 소리를 듣는 `SoundTap`만 있다. 에디터 전용 어셈블리에는 MonoBehaviour를 둘 수 없어서 따로 뺐고, `UNITY_EDITOR` 조건으로 게임 빌드에서 제외한다.

### 스레드

- **메인 스레드**: `RemoteHost.Update`(상태 전송, 화면 맞춤), 입력 전달, 캡처.
- **소켓마다 하나**: 받은 메시지를 큐나 공유 필드에 넣기만 한다. Unity API를 부르지 않는다.
- **영상 전송**: 인코더에서 패킷을 꺼내 보낸다.
- **소리 전송**: Unity의 오디오 스레드가 채운 묶음을 보낸다. 오디오 스레드는 절대 기다리지 않으며, 밀리면 새 묶음을 버린다.
- **연결 확인**: 0.25초마다 `PING`을 보낸다. 메인 스레드가 멈춰도 연결을 유지하고, 얼마나 멈췄는지 휴대폰에 알린다. 3초 동안 아무 응답이 없으면 연결을 닫는다.
- **adb 목록**: adb가 알려 주는 연결과 분리를 받기만 한다.
- **adb 작업**: 휴대폰에 응답을 확인하고, 휴대폰을 고르고, 통로를 연다.
- **Wi-Fi 연결**: 사용자가 켠 휴대폰을 찾아 adb로 연결한다. 켠 휴대폰이 없으면 깨어나지 않는다.

연결이 바뀌는 순간은 `RemoteHost`의 `s_SessionLock`으로 지킨다. 여러 스레드가 함께 쓰는 값은 한 번에 읽을 수 있게 객체 하나로 묶고 `volatile`로 둔다. 필드를 하나씩 읽으면 서로 다른 시점의 값이 섞일 수 있다.

### 휴대폰 고르기

adb 목록을 그대로 믿지 않는다. Wi-Fi가 갑자기 끊기면 adb는 그 휴대폰을 계속 `device`로 보여 준다(2027-01-01 시험에서 49초 넘게).

- **응답해야 목록에 나온다.** 3초마다 `getprop`을 보내고, 1.5초 안에 답이 없는 일이 두 번 이어지면 없는 휴대폰으로 본다. 한 번은 Wi-Fi가 잠깐 늦은 것일 수 있다. 앱이 연결된 휴대폰에는 묻지 않는다. 앱의 `PING` 응답이 그 역할을 한다.
- **연결은 adb의 `transport_id`로 구분한다.** 다시 꽂은 휴대폰은 새 연결이므로 예전 상태가 남지 않는다.
- **휴대폰은 시리얼 번호로 구분한다.** USB와 Wi-Fi로 함께 연결되면 한 대로 보고 USB를 쓴다.
- **통로는 쓰는 휴대폰에만 연다.** 다른 휴대폰에 남은 통로는 이 에디터 것일 때만 닫는다. 바꿀 때 응답이 없던 휴대폰은 돌아왔을 때 닫는다.
- 고르는 순서: 게임 중이면 쓰던 휴대폰 → 사용자가 고른 휴대폰 → 쓰던 휴대폰 → 첫 번째.

### Wi-Fi 연결

창의 "Also use over Wi-Fi"를 켠 휴대폰만 `WifiLink`가 연결한다. 연결된 다음의 일(고르기, 통로, 케이블과의 전환)은 위와 같이 `PhoneLink`가 한다.

- **이름으로 연결한다.** 무선 디버깅을 켠 휴대폰은 mDNS로 `adb-<시리얼 번호>-<무작위>._adb-tls-connect._tcp`라는 이름을 알린다. `host:mdns:services`로 찾아 `host:connect:<이름>`을 보내면 adb가 그때의 주소와 포트를 알아낸다. 그래서 주소를 저장하지 않는다.
- **USB로 허용한 PC는 페어링이 필요 없다.** 휴대폰의 허용 목록이 USB와 같다.
- **죽은 연결은 다시 맺는다.** adb는 끊긴 연결을 목록에 남겨 두고 `already connected`라고 답한다. 휴대폰이 응답하지 않는데 이렇게 답하면 끊고 다시 연결한다.
- **안 되는 이유는 케이블로 묻는다.** Android 버전과 무선 디버깅 설정(`adb_wifi_enabled`)을 읽기만 하고, 바꾸지 않는다.
- 에디터를 꺼도 adb 연결은 그대로 둔다.

## 앱

| 파일 | 역할 |
|---|---|
| `MainActivity` | 화면 구성과 수명. 에디터가 보낸 것을 화면에, 휴대폰에서 일어난 일을 에디터에 잇는다 |
| `RemoteClient` | 소켓의 연결과 재시도 |
| `Protocol`, `Messages` | 메시지 종류와 내용. 필드 배치는 여기에만 있다 |
| `PhoneScreen` | 화면 크기, 컷아웃, 주사율, 허용 방향 |
| `PhoneDecoder`, `VideoDecoder`, `FramePacer` | 디코더 고르기, 디코딩, 표시 시각 맞추기 |
| `SoundPlayer`, `SoundBuffer` | 소리 출력, 끊기지 않을 만큼만 모아 두기 |
| `SensorSender`, `PhoneSettings`, `KeyboardBar` | 센서, 언어와 네트워크 같은 환경, 키보드 |
| `StatusView` | 게임이 보이지 않을 때의 안내와 알림 |

## 영상이 가는 길

1. `FrameHook`이 `WaitForEndOfFrame` 뒤에 알리면 `VideoStream.Capture`가 최종 화면을 텍스처로 받는다. UI 오버레이까지 들어 있다. 일시정지 중 한 프레임씩 넘길 때만 보기의 텍스처를 읽는다.
2. 보낼 크기로 줄여 렌더 스레드에서 DLL에 넘긴다. DLL은 공유 텍스처(4장)로 GPU 안에서 복사한다. 원본 화면은 CPU로 내려오지 않는다.
3. DLL은 자기 D3D11 장치에서 BGRA를 NV12로 바꾸고 Media Foundation 하드웨어 인코더에 넣는다. 저지연 모드, B프레임 없음, 키프레임은 요청할 때만 만든다.
4. 전송 스레드가 패킷을 보낸다. 앱은 받자마자 `VIDEO_RECEIVED`로 응답한다.
5. 앱은 `MediaCodec`으로 화면 표면에 바로 디코딩하고, `FramePacer`가 게임에서의 프레임 간격을 화면 갱신에 맞춰 유지한다.

원칙은 **쌓지 않는다**이다. H.264는 앞 프레임을 참조하므로 압축한 프레임은 버리지 않는다. PC는 압축하기 전에, 휴대폰은 디코딩한 뒤에만 버린다. 휴대폰이 프레임을 놓치면 `VIDEO_NEED_KEY_FRAME`으로 새 키프레임을 요청한다.

해상도나 설정이 바뀌면 `VideoPipeline`을 새로 만들고 `VIDEO_CONFIG`부터 다시 보낸다.

## 소리가 가는 길

1. `SoundTap`이 게임의 `AudioListener`에 붙어 `OnAudioFilterRead`로 최종 소리를 받는다. 믹서를 거친 소리와 리스너의 음량까지 반영된 값이다. 에디터의 Mute Audio와는 상관없이 받는다. 휴대폰에서만 들을 때는 받은 뒤 0으로 지워 PC를 조용하게 한다.
2. `SoundStream`이 16비트 스테레오로 바꿔 보낸다. 채널이 더 많으면 섞는다.
3. 앱의 `SoundBuffer`가 다음 묶음이 오기 직전에 10ms가 남도록 모아 둔다. 모자라서 끊기면 5ms씩 늘린다(최대 60ms). PC와 휴대폰의 시계가 조금 다르므로 재생 속도를 최대 0.3% 바꿔 남은 양을 맞춘다.
4. `SoundPlayer`가 `AudioTrack`의 저지연 모드로 재생하고, 실제로 스피커에서 나오는 시각을 에디터에 알린다.

영상과 시각을 맞추지는 않는다. 소리가 화면보다 약 35ms 늦지만 느끼기 어렵고, 맞추려면 영상을 늦춰야 한다.

`AudioListener`를 거치지 않는 소리(FMOD Studio, Wwise, 믹서 그룹 없이 Bypass Listener Effects를 켠 소스)는 받지 못하며 PC에서 그대로 난다.

## 입력이 가는 길

- `InputSystem.onBeforeUpdate`에서 넣으므로 받은 터치가 그 프레임에 바로 반영된다.
- 두 프레임 사이에 눌렀다 뗀 짧은 탭은 두 프레임으로 나눠 전달한다. 게임이 1초 넘게 멈췄다면 그동안의 터치는 재생하지 않고 현재 손가락 상태만 반영한다.
- 연결이 끊기면 누르고 있던 손가락을 모두 뗀다.
- 휴대폰을 만지는 동안 에디터는 포커스가 없으므로, 입력 설정의 임시 사본을 만들어 포커스와 상관없이 받게 한다. 프로젝트의 설정 파일은 바꾸지 않는다.
- 센서는 게임이 켠 것만 요청한다.

## 화면 맞춤

`PhoneView`가 Device Simulator로 바꾸고, 연결된 휴대폰을 메모리에만 있는 기기로 넣는다. 프로젝트에 파일이 생기지 않는다. 내부 API가 바뀌어 실패하면 Game 보기로 넘어간다.

바꾸기 전의 값은 `SessionState`에 둔다. Play 중에 스크립트를 다시 불러와도 남아 있어, Play가 끝나면 되돌릴 수 있다.

## Unity 내부에 기대는 곳

Unity를 올릴 때 먼저 확인할 곳이다.

| 위치 | 쓰는 것 | 없어지면 |
|---|---|---|
| `View/SimulatorView.cs` | Device Simulator의 기기 선택, 회전, 언어, 네트워크 | Game 보기로 넘어가고 창에 이유를 표시 |
| `View/EditorInternals.cs` | Game 보기의 선택된 해상도 번호, 플랫폼별 품질 단계, 보기의 렌더 텍스처 | 해상도를 되돌리지 않음, 품질을 바꾸지 않음, 일시정지 중 한 프레임 넘기기가 휴대폰에 보이지 않음 |
| `Input/GameTextField.cs` | UI Toolkit 패널 목록, `TMP_InputField`의 글자 검사 | 일부 필드에서 키보드가 열리지 않거나 글자 검사가 빠짐 |

## 알려진 Unity 문제

Unity 6000.7.1f1의 D3D12 에디터에서는 Play 중 게임 탭이 다른 탭에 가려지면 메모리가 초당 약 2GB씩 늘어난다. 우리 패키지가 없어도 일어난다. 재현 방법과 신고 내용은 [UnityBug-CoveredGameView](UnityBug-CoveredGameView/README.md)에 있다.

휴대폰이 연결된 동안에는 `CoveredGameLimit`이 게임을 약 60fps로 늦춰 막는다. 임시 코드이며, Unity가 고치면 README의 안내와 함께 지운다. 그 전까지는 배포에도 들어간다.
