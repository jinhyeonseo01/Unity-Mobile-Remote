# 구조

휴대폰에서 조작하면 에디터의 Play Mode가 그 휴대폰에서 실행 중인 것처럼 반응하게 하는 도구다. 세 부분으로 나뉜다.

| 부분 | 위치 | 하는 일 |
|---|---|---|
| Unity 패키지 (C#) | `Packages/com.clerin.unity.remotecontrol` | 연결, 입력 전달, 화면 맞춤, 캡처, 창 |
| 인코더 (C++) | `Native/Encoder` | GPU 화면을 H.264로 압축 |
| 휴대폰 앱 (Kotlin) | `Companion/Android` | 영상 표시, 터치·센서·키보드 전송 |

```
 휴대폰 앱                                      Unity 에디터
┌───────────────────┐   소켓 1: 제어 + 입력   ┌─────────────────────────────┐
│ 터치·센서·키보드   │ ──────────────────────▶ │ RemoteHost ─▶ RemoteInput   │
│ 화면·환경 정보     │ ◀────────────────────── │     └──────▶ PhoneView      │
│                   │   소켓 2: 영상          │                             │
│ VideoDecoder      │ ◀────────────────────── │ VideoStream ─▶ 인코더 DLL    │
└───────────────────┘                         └─────────────────────────────┘
                 adb reverse (USB), 에디터는 127.0.0.1에서만 수신
```

영상과 입력의 소켓을 나눈 이유는 큰 영상 프레임이 터치를 늦추지 않게 하기 위해서다. 영상이 멈춰도 입력은 동작한다. 메시지 형식은 [Protocol.md](Protocol.md)에 있다.

## 패키지

`Core/Editor`의 폴더별 역할이다.

| 폴더 | 핵심 파일 | 역할 |
|---|---|---|
| `Session` | `RemoteHost` | 전체를 묶는다. 에디터와 함께 시작하고 스크립트를 다시 불러올 때 멈췄다가 다시 시작한다 |
| | `RemoteServer`, `Connection` | 소켓 수신과 첫 인사, 메시지 단위 읽기와 쓰기 |
| | `ClockSync` | 휴대폰 시계와의 차이를 추정한다. 최근 32회 중 왕복이 가장 짧은 값을 쓴다 |
| | `AppSwitch` | 앱을 나가면 게임을 멈추고 `OnApplicationPause`를 보낸다 |
| | `CoveredGameLimit` | **임시 코드.** 아래 "알려진 Unity 문제" 참고 |
| `Protocol` | `Wire`, `Messages` | 메시지 종류와 형식 |
| `Input` | `RemoteInput` | Input System에 가상 터치스크린과 센서를 만들고 값을 넣는다 |
| | `TouchQueue` | 터치를 프레임별로 나눈다 |
| | `PhoneKeyboard` | 포커스를 받은 입력 필드를 찾아 휴대폰 키보드와 맞춘다 |
| `Video` | `VideoStream` | 캡처, 인코더, 전송을 잇는다 |
| | `FlowControl` | 확인받지 못한 프레임을 2장으로 제한하고 비트레이트를 조절한다 |
| | `NativeEncoder` | 인코더 DLL 호출 |
| | `LatencyStats` | 구간별 지연 |
| `View` | `PhoneView` | Play 동안 보기와 품질 단계를 휴대폰에 맞추고, 끝나면 되돌린다 |
| | `SimulatorView` | Device Simulator의 내부 API를 쓰는 유일한 파일 |
| | `ScreenGeometry` | safe area와 컷아웃을 네 방향으로 바꾼다 |
| `Adb` | `AdbClient`, `PhoneLink` | adb 서버와 직접 통신해 휴대폰을 찾고 통로를 연다 |
| `UI` | `RemoteWindow`, `RemoteToolbar`, `EnvironmentChecks` | 창, 툴바 버튼, 환경 확인 |

`Core/PlayMode`에는 프레임이 다 그려진 시점을 알리는 `FrameHook` 하나만 있다. 에디터 전용 어셈블리에는 MonoBehaviour를 둘 수 없어서 따로 뺐고, `UNITY_EDITOR` 조건으로 게임 빌드에서 제외한다.

### 스레드

- **메인 스레드**: `RemoteHost.Update`(상태 전송, 화면 맞춤), 입력 전달, 캡처.
- **소켓마다 하나**: 받은 메시지를 큐나 공유 필드에 넣기만 한다. Unity API를 부르지 않는다.
- **영상 전송**: 인코더에서 패킷을 꺼내 보낸다.
- **연결 확인**: 0.25초마다 `PING`을 보낸다. 메인 스레드가 멈춰도 연결을 유지하고, 얼마나 멈췄는지 휴대폰에 알린다. 3초 동안 아무 응답이 없으면 연결을 닫는다.
- **adb**: 휴대폰의 연결과 분리를 지켜본다.

메인 스레드가 아닌 곳에서 쓰는 값은 `RemoteHost`의 `s_Lock`으로 지키거나 `volatile`이다.

## 영상이 가는 길

1. `FrameHook`이 `WaitForEndOfFrame` 뒤에 알리면 `VideoStream.Capture`가 최종 화면을 텍스처로 받는다. UI 오버레이까지 들어 있다. 일시정지 중 한 프레임씩 넘길 때만 보기의 텍스처를 읽는다.
2. 보낼 크기로 줄여 렌더 스레드에서 DLL에 넘긴다. DLL은 공유 텍스처(4장)로 GPU 안에서 복사한다. 원본 화면은 CPU로 내려오지 않는다.
3. DLL은 자기 D3D11 장치에서 BGRA를 NV12로 바꾸고 Media Foundation 하드웨어 인코더에 넣는다. 저지연 모드, B프레임 없음, 키프레임은 요청할 때만 만든다.
4. 전송 스레드가 패킷을 보낸다. 앱은 받자마자 `VIDEO_RECEIVED`로 응답한다.
5. 앱은 `MediaCodec`으로 화면 표면에 바로 디코딩하고, `FramePacer`가 게임에서의 프레임 간격을 화면 갱신에 맞춰 유지한다.

원칙은 **쌓지 않는다**이다. H.264는 앞 프레임을 참조하므로 압축한 프레임은 버리지 않는다. PC는 압축하기 전에, 휴대폰은 디코딩한 뒤에만 버린다. 휴대폰이 프레임을 놓치면 `VIDEO_NEED_KEY_FRAME`으로 새 키프레임을 요청한다.

해상도나 설정이 바뀌면 인코더를 새로 만들고 `VIDEO_CONFIG`부터 다시 보낸다.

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
| `View/PhoneView.cs` | Game 보기의 선택된 해상도 번호, 플랫폼별 품질 단계 | 해상도를 되돌리지 않음, 품질을 바꾸지 않음 |
| `Video/PlayModeViewTexture.cs` | 보기의 렌더 텍스처 | 일시정지 중 한 프레임 넘기기가 휴대폰에 보이지 않음 |
| `Input/PhoneKeyboard.cs` | UI Toolkit 패널 목록, `TMP_InputField`의 글자 검사 | 일부 필드에서 키보드가 열리지 않거나 글자 검사가 빠짐 |

## 알려진 Unity 문제

Unity 6000.7.1f1의 D3D12 에디터에서는 Play 중 게임 탭이 다른 탭에 가려지면 메모리가 초당 약 2GB씩 늘어난다. 우리 패키지가 없어도 일어난다. 재현 방법과 신고 내용은 [UnityBug-CoveredGameView](UnityBug-CoveredGameView/README.md)에 있다.

휴대폰이 연결된 동안에는 `CoveredGameLimit`이 게임을 약 60fps로 늦춰 막는다. Unity가 고칠 것을 전제로 한 임시 코드이며 배포할 때 지운다.
