# Clerin Unity Remote Control

[English](../README.md) · **한국어** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

Unity 에디터에서 플레이 중인 게임을 Android 휴대폰에서 보고 조작합니다. 빌드하지 않고도 휴대폰에서 실행하는 것처럼 시험할 수 있습니다.

- 화면은 하드웨어로 압축한 H.264 영상으로 USB를 통해 전달됩니다. 캡처해서 휴대폰에 표시할 때까지 약 20–30 ms가 걸립니다(Galaxy S26 Ultra와 RTX 4080 SUPER로 [측정](#영상-설정-고르기)).
- 터치, 센서, 키보드, 뒤로 가기 버튼이 게임에 전달됩니다.
- Device Simulator가 휴대폰의 해상도, 안전 영역, 방향, 언어를 따릅니다. 휴대폰을 돌리면 게임도 함께 돌아갑니다.
- 에디터에서만 동작하며 게임 빌드에는 아무것도 추가하지 않습니다.

## 필요한 것

| | |
|---|---|
| PC | Windows, 하드웨어 H.264 인코더가 있는 그래픽 카드 |
| Unity | 6000.7 이상, Direct3D 11 또는 12로 실행, **Android Build Support** 설치 |
| 프로젝트 | Input System 사용(Player 설정의 Active Input Handling이 *Input System Package* 또는 *Both*) |
| 휴대폰 | Android 8.0 이상, 데이터 전송이 되는 USB 케이블 |

## 설치

1. **Window > Package Management > Package Manager**를 엽니다.
2. **+ > Install package from git URL**을 선택하고 아래 주소를 넣습니다. PC에 Git이 설치되어 있어야 합니다.

   ```
   https://github.com/jinhyeonseo01/UnityAndroidIOSRemote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## 휴대폰 준비(처음 한 번)

1. **설정 > 휴대전화 정보 > 소프트웨어 정보**에서 **빌드번호**를 일곱 번 눌러 개발자 옵션을 켭니다.
2. **설정 > 개발자 옵션**에서 **USB 디버깅**을 켭니다.
3. 휴대폰을 USB로 PC에 연결하고, 휴대폰에 뜨는 **USB 디버깅 허용** 메시지를 확인합니다.

메뉴 이름은 제조사마다 조금 다릅니다.

## 시작하기

1. Unity에서 **Window > Unity Remote**를 엽니다. 창에는 항상 다음에 할 일이 표시됩니다.
2. **Install app**을 누릅니다. 앱이 설치되고 휴대폰에서 열립니다.
3. **Play**를 누릅니다. 휴대폰에 게임이 나타납니다.

앱(약 0.7MB)은 처음 한 번 이 저장소의 GitHub 릴리즈에서 내려받으므로, 그때 PC가 인터넷에 연결되어 있어야 합니다. 새 버전의 앱이 있으면 창에 **Update app**이 나타납니다.

다음부터는 휴대폰에서 앱을 열고 Play만 누르면 됩니다. 케이블을 뺐다가 다시 꽂으면 휴대폰이 알아서 다시 연결합니다.

연결된 휴대폰이 없으면 Play는 평소처럼 동작합니다. 보기, 시뮬레이션 기기, 품질 단계가 원래 상태로 유지됩니다. 플레이 중에 휴대폰이 연결되면 그때 에디터가 휴대폰에 맞게 바뀝니다.

준비된 씬으로 시험하려면 Package Manager에서 이 패키지의 **Samples**에 있는 **Remote Demo**를 가져오세요. 이 샘플은 Unity UI(`com.unity.ugui`)를 씁니다.

## 게임에 전달되는 것

| 휴대폰 | 게임에서 |
|---|---|
| 터치 | Input System의 `Touchscreen`, `EnhancedTouch`, UI. 여러 손가락과 압력 지원 |
| 센서 | `Accelerometer`, `Gyroscope`, `GravitySensor`, `LinearAccelerationSensor`, `AttitudeSensor`, `MagneticFieldSensor`, `LightSensor`, `ProximitySensor`. 게임이 `InputSystem.EnableDevice`로 켠 것만 전송 |
| 키보드 | uGUI `InputField`, `TMP_InputField`, UI Toolkit `TextField`를 누르면 열림 |
| 뒤로 가기 버튼 | Escape 키 |
| 앱을 벗어나거나 돌아오기 | 게임이 일시정지되고 `OnApplicationFocus`와 `OnApplicationPause`가 호출됨 |
| 화면 | `Screen`의 해상도, `dpi`, `safeArea`, `cutouts`, `orientation` |
| 기기 정보 | `UnityEngine.Device.SystemInfo`의 모델, OS, 메모리. `UnityEngine.Device.Application`의 언어와 네트워크 종류 |

게임이 `Screen.orientation`으로 방향을 고정하면 휴대폰도 따릅니다. Play가 끝나면 에디터의 보기, 시뮬레이션 기기, 품질 단계가 원래대로 돌아갑니다.

## 설정

| 설정 | 의미 |
|---|---|
| **Video** | 영상의 해상도, 프레임 속도, 비트레이트: *Smooth*, *Balanced*(기본값), *Sharp*, *Custom*. [아래 참고](#영상-설정-고르기) |
| **Show phone in** | *Device Simulator*(기본값), *Game View*(해상도만 따름), *Do Not Change*(바꾸지 않음) |
| **Phone sensors** | 휴대폰의 센서를 쓸지 여부 |
| **Pause with app** | 앱을 벗어나면 게임을 일시정지할지 여부 |
| **Android quality level** | Android 빌드가 처음 쓰는 품질 단계로 플레이할지 여부. 다음 Play부터 적용 |

플레이 중에도 설정을 바꿀 수 있고, 품질 단계를 뺀 나머지는 바로 적용됩니다. 게임과 연결은 계속 유지됩니다. 해상도, 프레임 속도, 비트레이트를 바꾸면 영상을 새로 시작하므로 화면이 0.1–0.2초쯤 멈춥니다.

설정은 이 PC의 사용자별로 저장됩니다. 프로젝트 파일은 바뀌지 않습니다.

## 영상 설정 고르기

### 프리셋과 Custom의 차이

프리셋과 *Custom*은 같은 방식으로 영상을 보냅니다. 값을 누가 정하느냐만 다릅니다.

| | 프리셋 | Custom |
|---|---|---|
| 해상도(짧은 변) | *Smooth*, *Balanced*: 1080. *Sharp*: 휴대폰 원래 해상도 | **Resolution**: 720, 1080 또는 *Original* |
| 프레임 속도 | *Smooth*: 120. *Balanced*, *Sharp*: 60 | **Frame rate**: 30, 60 또는 120 |
| 비트레이트 | 항상 자동 | **Bitrate (Mbps)**: 0이면 자동, 또는 4–150 |

다음은 양쪽에 똑같이 적용됩니다.

- 휴대폰의 원래 해상도보다 크게 보내지 않고, 화면이 표시할 수 있는 것보다 많은 프레임을 보내지 않습니다. 60 Hz 휴대폰에서는 *Smooth*도 60 fps로 보냅니다.
- 비트레이트는 상한입니다. 케이블이나 휴대폰이 따라오지 못하면 저절로 낮아졌다가 나중에 회복합니다.
- 자동 상한은 1080 × 2340, 60 fps에서 24 Mbps입니다. 픽셀 수에 비례해 늘고, 프레임 속도가 두 배가 되면 절반쯤 늘어납니다. 범위는 4–80 Mbps입니다.

### 전송량과 지연

| 프리셋 | 영상 크기 | 프레임 속도 | 상한 | 실제 사용, 복잡한 씬 | 실제 사용, 단순한 씬 | 지연 |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |

*Custom*의 다른 조합입니다. 비트레이트는 자동, 씬은 복잡한 씬입니다.

| 짧은 변 | 프레임 속도 | 상한 | 실제 사용 | 지연 |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |
| 1440 | 120 fps | 64.7 Mbps | 64.7 Mbps | 25.3 ms |

1080, 60 fps의 복잡한 씬에서 비트레이트만 바꾼 결과입니다.

| 비트레이트 | 실제 사용 | 지연 |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0(자동: 24) | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*지연*은 프레임을 캡처해서 휴대폰 화면에 표시할 때까지의 시간이며, 측정마다 마지막 240프레임의 중앙값입니다. 휴대폰은 Galaxy S26 Ultra(1440 × 3120, 120 Hz), 그래픽 카드는 GeForce RTX 4080 SUPER입니다. 복잡한 씬은 움직이며 도는 상자 700개, 단순한 씬은 Remote Demo입니다. 지연의 대부분은 디스플레이의 다음 갱신을 기다리는 시간이라서, 잴 때마다 2–5 ms 차이가 나는 것은 정상입니다.

### 어떤 것을 고를까

- 처음에는 *Balanced*를 쓰세요.
- 움직임이 더 부드러워야 하고 게임이 120 fps를 낸다면 *Smooth*.
- 작은 글씨나 가는 선을 확인한다면 *Sharp*.
- 느린 PC, 허브, 휴대폰에서 화면이 끊긴다면 *Custom*에서 720, 60 fps로 하거나 비트레이트를 낮추세요.
- 빠른 장면이 뭉개져 보인다면 *Custom*에서 비트레이트를 40–50 정도로 올리세요. 지나치게 높이면 지연만 늘어납니다.

## 문제 해결

창의 **Environment**에 문제가 표시되며, 바로 고칠 수 있는 것에는 버튼이 함께 나옵니다.

| 문제 | 해결 방법 |
|---|---|
| *Android tools not found* | Unity Hub에서 이 에디터에 Android Build Support 추가 |
| *Connect a phone by USB*가 사라지지 않음 | USB 디버깅, 케이블(충전만 되는 것도 있음), 휴대폰의 USB 모드(파일 전송) 확인 |
| *Allow USB debugging* | 휴대폰에 뜬 메시지 확인 |
| `INSTALL_FAILED_UPDATE_INCOMPATIBLE`로 설치 실패 | 서명이 다른 앱이 이미 설치되어 있음. 휴대폰에서 Unity Remote를 지우고 다시 설치 |
| 영상이 멈추고 휴대폰에 다른 탭이 게임을 가렸다고 나옴 | Simulator나 Game 탭을 앞으로 꺼내기. Unity는 가려진 탭을 그리지 않음 |
| 화면이 끊김 | 휴대폰의 절전 모드와 화면 주사율, 게임 자체의 fps 확인. *Sharp*에서만 끊기면 *Balanced* 사용 |
| 터치가 먹지 않음 | 게임이 `Input.touches`를 쓰는지 확인(아래 참고) |

## 지원하지 않는 것

- 아이폰, macOS와 Linux 에디터, Wi-Fi, 소리
- 여러 휴대폰 동시 사용. 둘 이상 연결하면 한 대만 사용
- 옛 `Input.touches`와 `Input.GetTouch`
- 코드에서 `TouchScreenKeyboard.Open`으로 직접 여는 키보드, `TouchScreenKeyboard.area`와 `visible`
- 진동, 카메라, 마이크, GPS
- `UnityEngine.SystemInfo`와 `UnityEngine.Application`에서 읽는 기기 정보. 이 값은 PC의 것이며, `UnityEngine.Device`에 있는 같은 이름의 클래스가 휴대폰의 값을 줌

게임은 PC에서 실행됩니다. **성능, 발열, 메모리 사용량은 휴대폰에 실제로 빌드해서 확인하세요.**

아직 시험하지 못한 것: Direct3D 11로 실행한 에디터, NVIDIA가 아닌 그래픽 카드, Android 12 이하에서의 키보드와 뒤로 가기 버튼.

## 보안

에디터는 PC 자신의 주소(127.0.0.1)에서만 연결을 받으며, 휴대폰은 USB 디버깅을 통해서만 접근합니다. 앱에는 인터넷 권한이 없습니다. 내려받은 앱은 이 패키지에 적힌 체크섬과 일치할 때만 설치합니다.
