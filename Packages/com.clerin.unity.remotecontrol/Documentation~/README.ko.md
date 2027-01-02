# Mobile Remote for Unity

[English](../README.md) · **한국어** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

Unity 에디터에서 플레이 중인 게임을 Android 휴대폰에서 보고 조작합니다. 빌드하지 않고도 휴대폰에서 실행하는 것처럼 시험할 수 있습니다.

- 화면은 하드웨어로 압축한 H.264 영상으로 USB를 통해 전달됩니다. 캡처해서 휴대폰에 표시할 때까지 약 20–30 ms가 걸립니다(Galaxy S26 Ultra와 RTX 4080 SUPER로 [측정](#영상-설정-고르기)).
- 터치, 센서, 키보드, 뒤로 가기 버튼이 게임에 전달됩니다.
- 게임 소리가 휴대폰에서 납니다. Unity가 소리를 만든 뒤 약 60 ms가 걸립니다.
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
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## 휴대폰 준비(처음 한 번)

1. **설정 > 휴대전화 정보 > 소프트웨어 정보**에서 **빌드번호**를 일곱 번 눌러 개발자 옵션을 켭니다.
2. **설정 > 개발자 옵션**에서 **USB 디버깅**을 켭니다.
3. 휴대폰을 USB로 PC에 연결하고, 휴대폰에 뜨는 **USB 디버깅 허용** 메시지를 확인합니다.

메뉴 이름은 제조사마다 조금 다릅니다.

## 시작하기

1. Unity에서 **Window > Mobile Remote**를 엽니다. 창에는 항상 다음에 할 일이 표시됩니다.
2. **Install app**을 누릅니다. 앱이 설치되고 휴대폰에서 열립니다.
3. **Play**를 누릅니다. 휴대폰에 게임이 나타납니다.

**Install app**은 이 저장소의 [GitHub 릴리즈](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest)에서 최신 앱(약 0.7MB)을 받으므로, 그때 PC가 인터넷에 연결되어 있어야 합니다. 창이 열려 있고 앱이 설치된 휴대폰이 연결되어 있으면 에디터가 한 시간에 한 번까지 새 릴리즈를 확인하고, 있으면 **Update app**을 보여 줍니다. 앱은 휴대폰 언어에 따라 영어, 한국어, 일본어, 중국어(간체)로 나오고, 그 밖의 언어에서는 영어로 나옵니다.

다음부터는 휴대폰에서 앱을 열고 Play만 누르면 됩니다. 케이블을 뺐다가 다시 꽂으면 휴대폰이 알아서 다시 연결합니다.

휴대폰이 여러 대면 창의 **Phone**에서 고르세요. 이 목록은 고를 것이 있을 때만 나옵니다. 고른 휴대폰은 에디터가 기억하며, 플레이 중에 다른 휴대폰을 연결해도 쓰던 휴대폰이 바뀌지 않습니다. 케이블과 [Wi-Fi](#wi-fi로-쓰기시험용)에 함께 연결된 휴대폰은 한 번만 나옵니다. 이때는 케이블을 쓰고, 케이블을 빼면 Wi-Fi로 넘어갑니다. 실제로 응답하는 휴대폰만 나오므로, Wi-Fi에서 벗어난 휴대폰은 약 10초 안에 사라집니다.

연결에 도움이 되는 버튼이 창에 두 개 있습니다.

- **Refresh devices**: USB와 Wi-Fi에서 모든 휴대폰을 바로 다시 찾습니다. 플레이 중인 휴대폰의 연결은 유지됩니다. 누르지 않아도 에디터가 몇 초마다 찾습니다.
- **Performance test**: 약 15초 동안 연결 속도와 중간에 멈추는지를 재고, 고른 영상 설정에 충분한지 알려 줍니다. 게임을 플레이하지 않을 때 쓸 수 있으며, 휴대폰에 아무것도 저장하지 않습니다.

Unity 에디터를 두 개 열면 먼저 연결한 쪽이 휴대폰을 계속 씁니다. 다른 에디터의 창에는 어느 프로젝트가 쓰고 있는지 나오며, 그 에디터를 닫으면 자동으로 이어받고 **Use the phone here**를 누르면 바로 가져옵니다.

플레이 중에 앱을 끄려면 뒤로 가기를 빠르게 세 번 누르세요. 두 번 누르면 휴대폰에 안내가 뜨고, 앱이 꺼져도 게임은 에디터에서 계속됩니다. 홈 화면으로 나가면 돌아오거나 에디터에서 재개할 때까지 게임이 일시정지됩니다.

연결된 휴대폰이 없으면 Play는 평소처럼 동작합니다. 보기, 시뮬레이션 기기, 품질 단계가 원래 상태로 유지됩니다. 플레이 중에 휴대폰이 연결되면 그때 에디터가 휴대폰에 맞게 바뀝니다.

준비된 씬으로 시험하려면 Package Manager에서 이 패키지의 **Samples**에 있는 **Remote Demo**를 가져오세요. 이 샘플은 Unity UI(`com.unity.ugui`)를 씁니다.

## 게임에 전달되는 것

| 휴대폰 | 게임에서 |
|---|---|
| 터치 | Input System의 `Touchscreen`, `EnhancedTouch`, UI. 여러 손가락과 압력 지원 |
| 센서 | `Accelerometer`, `Gyroscope`, `BiasCorrectedGyroscope`, `GravitySensor`, `LinearAccelerationSensor`, `AttitudeSensor`, `MagneticFieldSensor`, `LightSensor`, `ProximitySensor`, `PressureSensor`, `HingeAngle`, `DeviceOrientationSensor`, `CompassSensor`. 휴대폰에 없는 센서는 빌드에서처럼 없음. 처음부터 켜져 있으며, 게임이 `InputSystem.DisableDevice`로 끌 수 있음. 실제 빌드에서는 게임이 `InputSystem.EnableDevice`로 켜야 함. 측정 주기는 `samplingFrequency`로 정함 |
| 위치 | `LocationSensor`. 게임이 `InputSystem.EnableDevice`로 켜면 휴대폰이 권한을 물음. 위치는 내 에디터로만 전송됨 |
| 키보드 | uGUI `InputField`, `TMP_InputField`, UI Toolkit `TextField`를 누르면 열림 |
| 뒤로 가기 버튼 | Escape 키. 빠르게 세 번 누르면 앱이 꺼지고, 게임은 에디터에서 계속됨 |
| 앱을 벗어나거나 돌아오기 | 게임이 일시정지되고 `OnApplicationFocus`, `OnApplicationPause`, `Application.focusChanged`가 호출됨 |
| 화면 | `Screen`의 해상도, `dpi`, `safeArea`, `cutouts`, `orientation` |
| 기기 정보 | `UnityEngine.Device.SystemInfo`의 모델, OS, 메모리, CPU, GPS 유무. `UnityEngine.Device.Application`의 언어와 네트워크 종류 |

게임이 `Screen.orientation`으로 방향을 고정하면 휴대폰도 따릅니다. 휴대폰의 화면 회전이 잠겨 있으면 빌드에서처럼 화면이 돌아가지 않습니다. Play가 끝나면 에디터의 보기, 시뮬레이션 기기, 품질 단계가 원래대로 돌아갑니다.

## 설정

| 설정 | 의미 |
|---|---|
| **Video** | 영상의 해상도, 프레임 속도, 비트레이트: *Smooth*, *Balanced*(기본값), *Sharp*, *Ultra*, *Custom*. [아래 참고](#영상-설정-고르기) |
| **Show phone in** | *Device Simulator*(기본값), *Game View*(해상도만 따름), *Do Not Change*(바꾸지 않음) |
| **Camera and corners** | Device Simulator에서 휴대폰의 카메라와 둥근 모서리를 게임 위에 표시할지(기본값: 켜짐). 에디터에서 보이는 모습만 바뀌고 게임은 그대로입니다. 둥근 모서리는 Android 12 이상에서 표시됩니다. 카메라의 정확한 위치 대신 그 주변 영역만 알려 주는 휴대폰에서는 영역의 한가운데에 그립니다 |
| **Phones in the Device Simulator** | 연결한 적이 있는 휴대폰은 모델마다 하나씩 Device Simulator의 기기 목록에 남습니다(예: *SM-S948N (Mobile Remote)*). 휴대폰이 연결되면 열려 있는 Simulator에서 한 번 자동으로 선택되며, 그 뒤에는 다른 기기로 바꿀 수 있습니다. 목록에서 고르면 휴대폰 없이도 그 해상도, 안전 영역, 카메라, 모서리로 게임을 볼 수 있습니다. 휴대폰을 다시 연결하면 최신 값으로 바뀝니다. 프로젝트에는 아무것도 추가되지 않으며, **Remove**로 목록에서 지울 수 있습니다 |
| **Play sound on** | 소리가 날 곳: *Phone*(기본값), *Phone And Computer*(양쪽), *Computer*. 휴대폰이 없으면 항상 PC에서 남. [아래 참고](#소리) |
| **Phone sensors** | 휴대폰의 센서를 쓸지 여부 |
| **Pause with app** | 앱을 벗어나면 게임을 일시정지할지 여부 |
| **Android quality level** | Android 빌드가 처음 쓰는 품질 단계로 플레이할지 여부. 다음 Play부터 적용 |

플레이 중에도 설정을 바꿀 수 있고, 품질 단계를 뺀 나머지는 바로 적용됩니다. 게임과 연결은 계속 유지됩니다. 해상도, 프레임 속도, 비트레이트를 바꾸면 영상을 새로 시작하므로 화면이 0.1–0.2초쯤 멈춥니다.

설정은 이 PC의 사용자별로 저장됩니다. 프로젝트 파일은 바뀌지 않습니다.

## 소리

게임의 `AudioListener`에 들리는 모든 소리가 휴대폰에서 스테레오로 납니다. 소리 크기는 휴대폰의 음량 버튼으로 조절합니다. 에디터의 *Mute Audio* 버튼은 PC 소리만 끕니다.

- Unity가 소리를 만든 뒤 약 60 ms 후에 들립니다. 같은 순간의 화면보다 약 35 ms 늦습니다(Galaxy S26 Ultra로 측정). 리듬 게임처럼 정확한 박자가 중요하면 실제 빌드로 확인하세요.
- 압축하지 않으며 약 1.5 Mbps를 씁니다. 별도의 연결을 쓰므로 영상과 터치를 늦추지 않습니다.
- 소리가 늦게 도착하면 앱이 여유분을 조금 늘립니다. 앱을 연 뒤 첫 Play에서는 소리가 짧게 끊길 수 있습니다.

## 영상 설정 고르기

### 프리셋과 Custom의 차이

프리셋과 *Custom*은 같은 방식으로 영상을 보냅니다. 값을 누가 정하느냐만 다릅니다.

| | 프리셋 | Custom |
|---|---|---|
| 해상도(짧은 변) | *Smooth*, *Balanced*: 1080. *Sharp*, *Ultra*: 휴대폰 원래 해상도 | **Resolution**: 720, 1080 또는 *Original* |
| 프레임 속도 | *Smooth*, *Ultra*: 120. *Balanced*, *Sharp*: 60 | **Frame rate**: 30, 60 또는 120 |
| 비트레이트 | 항상 자동 | **Bitrate (Mbps)**: 0이면 자동, 또는 4–150 |

다음은 양쪽에 똑같이 적용됩니다.

- 휴대폰의 원래 해상도보다 크게 보내지 않고, 화면이 표시할 수 있는 것보다 많은 프레임을 보내지 않습니다. 60 Hz 휴대폰에서는 *Smooth*와 *Ultra*도 60 fps로 보냅니다.
- 비트레이트는 상한입니다. 케이블이나 휴대폰이 따라오지 못하면 저절로 낮아졌다가 나중에 회복합니다.
- 자동 상한은 1080 × 2340, 60 fps에서 24 Mbps입니다. 픽셀 수에 비례해 늘고, 프레임 속도가 두 배가 되면 절반쯤 늘어납니다. 범위는 4–80 Mbps입니다.

### 전송량과 지연

| 프리셋 | 영상 크기 | 프레임 속도 | 상한 | 실제 사용, 복잡한 씬 | 실제 사용, 단순한 씬 | 지연 |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |
| *Ultra* | 1440 × 3120 | 120 fps | 64.7 Mbps | 64.7 Mbps | < 5 Mbps | 25.3 ms |

*Custom*의 다른 조합입니다. 비트레이트는 자동, 씬은 복잡한 씬입니다.

| 짧은 변 | 프레임 속도 | 상한 | 실제 사용 | 지연 |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |

1080, 60 fps의 복잡한 씬에서 비트레이트만 바꾼 결과입니다.

| 비트레이트 | 실제 사용 | 지연 |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0(자동: 24) | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*지연*은 프레임을 캡처해서 휴대폰 화면에 표시할 때까지의 시간이며, 측정마다 마지막 240프레임의 중앙값입니다. 휴대폰은 Galaxy S26 Ultra(1440 × 3120, 120 Hz), 그래픽 카드는 GeForce RTX 4080 SUPER입니다. 복잡한 씬은 움직이며 도는 상자 700개, 단순한 씬은 Remote Demo입니다. 지연의 대부분은 디스플레이의 다음 갱신을 기다리는 시간이라서, 잴 때마다 2–5 ms 차이가 나는 것은 정상입니다.

### Wi-Fi로 쓰기(시험용)

케이블을 연결한 상태에서 처음 한 번만 설정하면 됩니다. Android 11 이상이 필요합니다.

1. 휴대폰과 PC를 같은 네트워크에 연결하세요.
2. 창에서 **Also use over Wi-Fi**를 켜세요.
3. 창에 안내가 나오면 휴대폰에서 **무선 디버깅**을 켜세요. **Show developer options on the phone** 버튼을 누르면 휴대폰에 해당 설정 화면이 열립니다.
4. 창에 **Wi-Fi is ready**라고 나오면 케이블을 빼세요.

그다음부터는 에디터가 이 휴대폰을 알아서 찾아 연결하며, 에디터를 다시 켜도 마찬가지입니다. 케이블을 꽂으면 다시 케이블을 씁니다. 같은 네트워크의 다른 휴대폰은 건드리지 않습니다.

Wi-Fi로 영상을 전송할 때 앱이 자동으로 Android에 저지연 모드를 요청합니다. 추가 설정은 필요 없습니다. [Wi-Fi에서 화면이 끊기는 이유(영문)](WifiLatency.md)에서 측정 결과와 유선 연결을 권장하는 상황을 확인할 수 있습니다.

- **잘 되다가 찾지 못할 때**: 휴대폰을 다시 켜거나 네트워크를 바꾸면 Android가 무선 디버깅을 끌 수 있습니다. 다시 켜면 에디터가 알아서 연결합니다.
- **처음부터 찾지 못할 때**: 회사나 손님용 네트워크는 기기끼리의 통신을 막는 경우가 많습니다. 이런 곳에서는 케이블을 쓰세요.
- **그만 쓰려면**: **Also use over Wi-Fi**를 끄세요. 더 쓰지 않을 때는 무선 디버깅도 끄고, 믿을 수 있는 네트워크에서만 쓰세요.

창에서 연결되지 않으면 직접 연결할 수도 있습니다. 주소는 휴대폰의 **무선 디버깅** 화면에 나옵니다. `pair`에 쓸 주소는 **페어링 코드로 기기 페어링**을 누르면 나오며 포트가 다릅니다. `<Unity>`는 사용하는 에디터 버전의 폴더입니다.

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb pair 192.168.1.20:42000
.\adb connect 192.168.1.20:37000
```

| 1440 × 3120, 120 fps | 케이블 | Wi-Fi |
|---|---|---|
| 지연(중앙값) | 22 ms | 27–28 ms |
| 20프레임 중 1프레임이 넘는 지연 | 30 ms | 43–53 ms |
| 실제로 표시한 프레임 | 119 fps | 92–111 fps |
| 소리 지연 | 약 60 ms | 약 75–95 ms |

같은 휴대폰과 PC에서 Remote Demo로 쟀습니다. 신호가 좋은 5 GHz Wi-Fi(802.11ac)였고 PC는 공유기에 유선으로 연결했으며, 약 27초씩 두 번 쟀습니다. 이 네트워크는 약 3초마다 0.6–0.8초 동안 응답이 느려졌고, 그때 화면이 끊기고 화질도 조금 떨어졌습니다. 결과는 네트워크에 따라 더 좋거나 나쁠 수 있으며, 케이블이 언제나 더 부드럽습니다.

### 어떤 것을 고를까

- 처음에는 *Balanced*를 쓰세요.
- 움직임이 더 부드러워야 하고 게임이 120 fps를 낸다면 *Smooth*.
- 작은 글씨나 가는 선을 확인한다면 *Sharp*.
- 둘 다 필요하고 게임이 휴대폰 원래 해상도에서 120 fps를 낸다면 *Ultra*.
- 느린 PC, 허브, 휴대폰에서 화면이 끊긴다면 *Custom*에서 720, 60 fps로 하거나 비트레이트를 낮추세요.
- 빠른 장면이 뭉개져 보인다면 *Custom*에서 비트레이트를 40–50 정도로 올리세요. 지나치게 높이면 지연만 늘어납니다.

## 문제 해결

창의 **Environment**에 문제가 표시되며, 바로 고칠 수 있는 것에는 버튼이 함께 나옵니다.

| 문제 | 해결 방법 |
|---|---|
| *Android tools not found* | Unity Hub에서 이 에디터에 Android Build Support 추가 |
| *Connect a phone by USB*가 사라지지 않음 | USB 디버깅, 케이블(충전만 되는 것도 있음), 휴대폰의 USB 모드(파일 전송) 확인 |
| *Allow USB debugging* | 휴대폰에 뜬 메시지 확인 |
| 두 번째 휴대폰이 **Phone**에 없음 | 그 휴대폰에서 **USB 디버깅 허용** 메시지 확인. 허용을 기다리는 휴대폰이 있으면 창에 표시됨 |
| 휴대폰이 나타나지 않음 | **Refresh devices** 누르기. 그래도 없으면 케이블을 뺐다가 다시 꽂기 |
| `INSTALL_FAILED_UPDATE_INCOMPATIBLE`로 설치 실패 | 서명이 다른 앱이 이미 설치되어 있음. 휴대폰에서 Mobile Remote for Unity를 지우고 다시 설치 |
| 영상이 멈추고 휴대폰에 다른 탭이 게임을 가렸다고 나옴 | Simulator나 Game 탭을 앞으로 꺼내기. Unity는 가려진 탭을 그리지 않음 |
| 화면이 끊김 | 휴대폰의 절전 모드와 화면 주사율, 게임 자체의 fps 확인. *Sharp*나 *Ultra*에서만 끊기면 *Balanced* 사용 |
| 케이블이나 Wi-Fi가 문제인지 알고 싶음 | 게임을 멈추고 **Performance test** 누르기 |
| 휴대폰에서 소리가 나지 않음 | 휴대폰의 미디어 음량을 높이고 **Play sound on** 확인. FMOD Studio와 Wwise의 소리는 PC에서 남(아래 참고) |
| PC에서 소리가 나지 않음 | 휴대폰에서 나고 있음. **Play sound on**을 *Phone And Computer*나 *Computer*로 변경 |
| 터치가 먹지 않음 | 게임이 `Input.touches`를 쓰는지 확인(아래 참고) |

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
## Unity 버그 때문에 넣은 임시 조치

휴대폰으로 플레이하는 동안 다른 탭이 Simulator나 Game 탭을 가리면, 이 패키지는 게임을 약 60 fps로 늦춥니다. Unity 에디터 자체의 버그를 막기 위한 임시 조치입니다.

- **버그**: Direct3D 12에서 플레이 중인 게임이 다른 탭에 가려지면 Unity가 프레임 제한 없이 게임을 돌리고, 에디터 메모리가 초당 약 2 GB씩 늘어납니다. 실제 프로젝트에서는 1분 남짓 만에 약 50 GB까지 늘었습니다.
- **이 패키지가 원인은 아님**: 패키지가 없는 빈 프로젝트에서도 일어납니다. Windows 11, GeForce RTX 4080 SUPER에서 Unity 6000.7.1f1로 쟀습니다. Direct3D 11에서는 나타나지 않았습니다.
- **Unity의 상황**: 2027년 1월 1일 기준으로 Unity 이슈 트래커에서 이 버그를 찾지 못했습니다. 컴퓨트 셰이더를 쓸 때 생기는 [비슷한 이슈](https://issuetracker.unity.com/issues/6527/memory-leak-when-dispatching-compute-shaders-and-no-camera-is-rendering)는 *Won't Fix*로 닫혀 있습니다.
- **달라지는 점**: 게임 탭이 보이는 동안에는 아무 차이가 없습니다. 휴대폰이 연결되지 않았을 때는 이 패키지가 막아 주지 않으므로, 플레이 중인 게임을 오래 가려 두지 마세요.

Unity가 버그를 고치면 이 조치와 이 항목을 지울 예정입니다. [측정 결과와 재현 방법](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/tree/main/Docs/UnityBug-CoveredGameView)은 저장소에 있습니다.

## 지원하지 않는 것

- 아이폰, macOS와 Linux 에디터
- 여러 휴대폰 동시 사용. 둘 이상 연결하면 한 대만 사용
- 옛 `Input.touches`와 `Input.GetTouch`
- 코드에서 `TouchScreenKeyboard.Open`으로 직접 여는 키보드, `TouchScreenKeyboard.area`와 `visible`
- 진동, 카메라, 마이크
- 예전 방식인 `Input.location`, `Input.compass`, `Input.gyro`, `Input.acceleration`
- S펜 같은 펜을 `Pen`으로 읽기. 터치로는 동작함
- Unity의 `AudioListener`를 거치지 않는 소리: FMOD Studio, Wwise, 그리고 믹서 그룹 없이 *Bypass Listener Effects*를 켠 `AudioSource`. 이런 소리는 PC에서 남
- `UnityEngine.SystemInfo`와 `UnityEngine.Application`에서 읽는 기기 정보. 이 값은 PC의 것이며, `UnityEngine.Device`에 있는 같은 이름의 클래스가 휴대폰의 값을 줌

게임은 PC에서 실행됩니다. **성능, 발열, 메모리 사용량은 휴대폰에 실제로 빌드해서 확인하세요.**

아직 시험하지 못한 것: Direct3D 11로 실행한 에디터, NVIDIA가 아닌 그래픽 카드, 플레이 중에 걸려 온 전화, Android 12 이하에서의 키보드와 뒤로 가기 버튼.

## 보안

에디터는 PC 자신의 주소(127.0.0.1)에서만 연결을 받으며, 휴대폰은 USB 디버깅이나 무선 디버깅을 통해서만 접근합니다. 앱에는 인터넷 권한이 없습니다. 내려받은 앱은 이 패키지에 적힌 체크섬과 일치할 때만 설치합니다.

## 라이선스

[Apache License 2.0](../LICENSE.md)입니다. 이 프로젝트나 고친 버전을 재배포할 때는 저작권 표시를 유지하고 [NOTICE](../NOTICE.md) 파일의 내용을 함께 넣어야 합니다. 이 도구로 만든 게임에는 이 프로젝트의 코드가 들어가지 않으므로 표시할 필요가 없습니다.
