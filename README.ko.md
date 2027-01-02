<div align="center">

[English](README.md) · **한국어** · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# Mobile Remote for Unity

**빌드하지 않고, 에디터에서 바로 실제 휴대폰으로 Unity 게임을 플레이하세요.**

![Unity 6000.7+](https://img.shields.io/badge/Unity-6000.7%2B-222c37?logo=unity&logoColor=white) ![Android 8.0+](https://img.shields.io/badge/Android-8.0%2B-34a853?logo=android&logoColor=white) ![Windows editor](https://img.shields.io/badge/Editor-Windows-0078d4) [![Version](https://img.shields.io/github/v/release/jinhyeonseo01/Unity-Mobile-Remote?label=version&color=ff7340)](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest) [![License Apache 2.0](https://img.shields.io/badge/license-Apache_2.0-5c6bc0)](LICENSE)

<img src="Docs/images/hero.png" alt="설명 그림: Unity 에디터의 Device Simulator와 USB로 연결한 Android 휴대폰에서 같은 게임이 실행되고, 손가락으로 상자를 끌고 있다" width="100%">

[빠른 시작](#빠른-시작) · [Wi-Fi](#wi-fi로-플레이하기) · [지원하는 기능](#지원하는-기능) · [영상 설정](#영상-설정에-따른-전송량과-지연) · [작동 방식](#작동-방식) · [사용 설명서](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md)

</div>

최신 Unity(6000.7 이상)에 맞춰 새로 만든 [Unity Remote](https://docs.unity3d.com/Manual/UnityRemote5.html)의 대안입니다. 에디터에서 Play를 누르면 손에 든 휴대폰에 게임이 나타납니다. 터치하고, 기울이고, 돌리면 휴대폰에서 실행 중인 것처럼 게임이 반응합니다. 스크립트나 값을 고친 뒤 바로 다시 해 볼 수 있습니다.

- **바로 반응합니다.** 화면을 캡처해서 휴대폰에 표시할 때까지 약 20–30 ms이고, 최대 120 fps까지 보냅니다.
- **소리도 휴대폰에서 납니다.** 게임 소리를 휴대폰에서 듣고, 원하면 PC는 조용하게 둘 수 있습니다.
- **휴대폰과 같은 화면입니다.** Device Simulator가 연결한 휴대폰의 해상도, 안전 영역, 컷아웃, 방향, 언어를 따릅니다.
- **게임을 고칠 필요가 없습니다.** 입력은 일반 Input System 장치로 들어옵니다. 씬이나 스크립트에 추가할 것이 없습니다.
- **흔적을 남기지 않습니다.** 에디터에서만 동작하며, 빌드에 아무것도 넣지 않고 프로젝트 설정도 바꾸지 않습니다.
- **무엇이 문제인지 알려 줍니다.** 작은 창 하나가 다음에 할 일과 게임이 원활하지 않은 원인을 보여 줍니다.

<div align="center">
<img src="https://github.com/user-attachments/assets/818ca123-6584-4360-86d9-600433e0e71d" alt="애니메이션: 두 손으로 휴대폰을 가로로 들고 데모 씬을 플레이하고, 뒤쪽 모니터의 Unity 에디터에 손가락 표시까지 같은 화면이 나타난다" width="100%">
<br><sub>휴대폰으로 데모 씬을 플레이하는 모습입니다. 뒤의 에디터가 터치와 기울임을 그대로 따라갑니다.</sub>
</div>

## 빠른 시작

1. Package Manager에서 **+ > Install package from git URL**을 선택하고 다음 주소를 넣습니다.

   ```
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

2. 휴대폰에서 **USB 디버깅**을 켜고 USB로 연결합니다.
3. **Window > Mobile Remote**를 열고 **Install app**을 누릅니다.
4. **Play**를 누릅니다.

Windows에서 실행하는 Unity 6000.7 이상과 Android Build Support, Input System을 쓰는 프로젝트, Android 8.0 이상의 휴대폰이 필요합니다. 휴대폰 준비, 설정, 문제 해결은 [사용 설명서](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md)에 있습니다.

> [!TIP]
> Package Manager에서 **Remote Demo** 샘플을 가져오면 준비된 씬에서 터치, 핀치, 버튼, 기울이기, 소리를 바로 시험할 수 있습니다.

## Wi-Fi로 플레이하기

케이블은 처음 연결할 때만 필요합니다. 그다음부터는 Android의 무선 디버깅(무선 `adb`)을 통해 에디터가 네트워크에서 휴대폰을 알아서 찾습니다. Android 11 이상이어야 합니다.

1. 케이블을 꽂은 채 빠른 시작을 끝내고, 휴대폰과 PC를 같은 네트워크에 연결합니다.
2. 휴대폰에서 **설정 > 개발자 옵션**을 열어 **무선 디버깅**을 켜고, 이 네트워크에서 허용합니다.
3. **Window > Mobile Remote**에서 **Also use over Wi-Fi**를 켭니다.
4. 창에 **Wi-Fi is ready. You can unplug the cable.**이 나오면 케이블을 빼고 **Play**를 누릅니다.

언제든 케이블을 꽂으면 다시 케이블을 씁니다. 나중에 휴대폰을 찾지 못하면 **무선 디버깅**이 켜져 있는지 확인하세요. 휴대폰을 다시 켜거나 네트워크를 바꾸면 Android가 끌 수 있습니다.

<details>
<summary>창에서 연결되지 않나요? adb로 직접 연결하기</summary>

주소와 포트는 휴대폰의 **무선 디버깅** 화면에 나옵니다. `<Unity>`는 사용하는 에디터 버전의 폴더입니다.

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb connect 192.168.1.20:37000
```

USB로 연결한 적이 없는 PC라서 휴대폰이 거부하면, 같은 화면에서 **페어링 코드로 기기 페어링**을 골라 먼저 페어링하세요. 페어링용 주소는 포트가 다릅니다.

```powershell
.\adb pair 192.168.1.20:42000
```

회사나 손님용 네트워크는 기기끼리의 연결을 막는 경우가 많습니다. 그런 곳에서는 케이블을 쓰세요.

</details>

Wi-Fi는 아직 시험용입니다. 앱이 영상 전송 중에 자동으로 Wi-Fi 저지연 모드를 요청하지만 가끔 짧게 끊길 수 있습니다. [Wi-Fi에서 화면이 끊기는 이유(영문)](Packages/com.clerin.unity.remotecontrol/Documentation~/WifiLatency.md)와 [유선 비교 결과](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md#wi-fi로-쓰기시험용)를 참고하세요.

## 지원하는 기능

| | 내용 |
|---|---|
| **터치** | 여러 손가락과 압력. `Touchscreen`, `EnhancedTouch`, UI에서 사용 |
| **센서** | 가속도, 자이로스코프, 중력, 선형 가속도, 자세, 자기장, 조도, 근접, 기압, 접힘 각도, 기기 방향, 나침반, 위치 |
| **키보드** | uGUI, TextMesh Pro, UI Toolkit 입력란에서 휴대폰의 키보드 사용 |
| **화면** | 해상도, DPI, 안전 영역, 컷아웃, 네 방향 회전. 회전은 휴대폰과 게임 양쪽에서 적용 |
| **시스템** | 뒤로 가기 버튼(빠르게 세 번 누르면 앱 종료), 앱을 벗어날 때 일시정지, 기기 모델, 언어, 네트워크 종류 |
| **영상** | 1080, 60 fps부터 휴대폰 원래 해상도, 120 fps까지의 프리셋, 또는 직접 정한 값 |
| **소리** | 게임 소리를 휴대폰에서 재생. Unity가 소리를 만든 뒤 약 60 ms. PC는 조용하게 둘 수 있음 |

아이폰, macOS와 Linux 에디터, 진동, FMOD Studio와 Wwise의 소리, 옛 `Input.touches`는 아직 지원하지 않습니다. [지원하지 않는 것 전체 보기](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md#지원하지-않는-것)

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
**알려진 Unity 버그:** Direct3D 12에서 플레이 중인 게임이 다른 탭에 가려지면 에디터 메모리가 초당 몇 GB씩 늘어날 수 있습니다. Unity가 고칠 때까지, 휴대폰이 연결된 동안 가려진 게임을 약 60 fps로 늦춥니다. [자세히 보기](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md#unity-버그-때문에-넣은-임시-조치)

> [!NOTE]
> 게임은 PC에서 실행됩니다. 성능, 발열, 메모리 사용량은 실제 빌드로 확인하세요.

## 영상 설정에 따른 전송량과 지연

프리셋을 고르거나, **Custom**을 선택해 해상도, 프레임 속도, 비트레이트를 직접 정합니다. 플레이 중에도 바꿀 수 있습니다. 게임은 계속 실행되고 휴대폰 화면만 0.5초 안쪽으로 잠깐 멈춥니다.

| 프리셋 | 1440 × 3120 휴대폰에서의 해상도 | 프레임 속도 | 최대 전송량 | 지연 | 알맞은 경우 |
|---|---|---|---|---|---|
| **Smooth** | 1080 × 2340 | 120 fps | 36 Mbps | 23 ms | 빠른 액션과 스크롤 |
| **Balanced** (기본값) | 1080 × 2340 | 60 fps | 24 Mbps | 24 ms | 대부분의 게임 |
| **Sharp** | 1440 × 3120, 휴대폰 원래 해상도 | 60 fps | 43 Mbps | 27 ms | 작은 글씨와 세밀한 표현 |
| **Ultra** | 1440 × 3120, 휴대폰 원래 해상도 | 120 fps | 65 Mbps | 25 ms | 빠른 움직임과 세밀한 표현 모두 |
| **Custom** | 720, 1080 또는 휴대폰 원래 해상도 | 30, 60, 120 fps | 4–150 Mbps 또는 자동 | 23–32 ms | 느린 케이블이나 PC, 직접 조절하고 싶을 때 |

*최대 전송량*은 상한이며 늘 그만큼 쓰는 것은 아닙니다. 변화가 적은 화면은 훨씬 적게 씁니다. 데모 씬은 어느 프리셋에서도 5 Mbps를 넘지 않았습니다. *지연*은 프레임을 캡처해서 휴대폰 화면에 표시할 때까지 걸린 시간의 중앙값이며, 상한까지 쓰는 복잡한 씬에서 쟀습니다.

소리는 어느 설정에서든 약 1.5 Mbps를 더 씁니다. 같은 순간의 화면보다 약 35 ms 늦게 들리며, 영상을 늦추지 않습니다.

[Wi-Fi](#wi-fi로-플레이하기)에서는 1440 × 3120, 120 fps의 지연이 약 28 ms지만 짧게 끊길 때가 있습니다. [유선과 비교](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md#wi-fi로-쓰기시험용)

비트레이트를 자동으로 두었을 때의 해상도와 프레임 속도별 측정값입니다.

| 짧은 변 | 30 fps | 60 fps | 120 fps |
|---|---|---|---|
| 720 | 7 Mbps · 25 ms | 11 Mbps · 24 ms | 16 Mbps · 25 ms |
| 1080 | 16 Mbps · 27 ms | 24 Mbps · 24 ms | 36 Mbps · 23 ms |
| 1440 | 27 Mbps · 29 ms | 42 Mbps · 27 ms | 65 Mbps · 25 ms |

Galaxy S26 Ultra(120 Hz)와 GeForce RTX 4080 SUPER를 USB로 연결해 쟀습니다. 지연의 대부분은 디스플레이의 다음 갱신을 기다리는 시간이고, 인코딩, USB, 디코딩은 합쳐서 6–12 ms입니다. 설정마다 무엇이 달라지는지는 [사용 설명서](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md#영상-설정-고르기)에 있습니다.

## 작동 방식

```mermaid
flowchart LR
    T["터치, 센서,<br/>키보드"]:::phone -- "제어 소켓" --> I["Input System<br/>장치"]:::pc
    I --> G["게임"]:::pc --> E["하드웨어 H.264<br/>인코더"]:::pc
    E -- "영상 소켓" --> D["하드웨어 디코더와<br/>화면"]:::phone
    G --> A["게임<br/>소리"]:::pc -- "소리 소켓" --> S["스피커"]:::phone
    classDef phone fill:#ff7340,stroke:#c9501f,color:#1a0f0a
    classDef pc fill:#2f6fd0,stroke:#1f4f9a,color:#ffffff
```

<sub>주황색: 휴대폰. 파란색: Unity 에디터.</sub>

프레임은 압축될 때까지 그래픽 카드 안에 머뭅니다. 입력, 영상, 소리는 서로 다른 소켓을 쓰므로 큰 화면이 터치나 소리를 늦추지 않습니다. 프레임을 쌓아 두지 않으며, 휴대폰이 따라오지 못하면 에디터가 인코딩하기 전에 프레임을 건너뜁니다. 소켓은 모두 USB의 `adb`를 거치고, 에디터는 PC 자신의 주소에서만 연결을 받습니다.

## 문서

| 문서 | 내용 |
|---|---|
| [사용 설명서](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ko.md) | 준비, 설정, 문제 해결, 지원하지 않는 것 |
| [개발 가이드](Docs/Development.md) | 앱과 인코더 빌드, 테스트, 배포 (영어) |
| [구조](Docs/Architecture.md) | 각 부분이 맞물리는 방식 (영어) |
| [프로토콜](Docs/Protocol.md) | 에디터와 휴대폰이 주고받는 모든 메시지 (영어) |

## 다음 계획

Wi-Fi에서 덜 끊기게 하고, iOS 앱과 macOS 에디터를 지원할 예정입니다. 자세한 내용은 [계획](REDESIGN_PLAN.md)에 있습니다.

## 기여하기

코드를 쓰지 않아도 도울 수 있습니다.

- [가지고 있는 기기에서 영상 시험하기](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/1): 특히 AMD와 Intel 그래픽의 결과가 필요합니다.
- [iOS 앱과 배포 파이프라인 만들기](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/2)

먼저 짧은 [기여 안내](CONTRIBUTING.md)(영어)를 읽어 주세요. AI를 써도 되지만, 시험을 모두 마친 뒤에 PR을 열어 주세요.

## 라이선스

[Apache License 2.0](LICENSE)입니다. 이 프로젝트나 고친 버전을 재배포할 때는 저작권 표시를 유지하고 [NOTICE](NOTICE) 파일의 내용을 함께 넣어야 합니다. 이 도구로 만든 게임에는 이 프로젝트의 코드가 들어가지 않으므로 표시할 필요가 없습니다.

---

<sub>Unity Technologies와 관련이 없고 보증도 받지 않은 독립 프로젝트입니다. Unity는 Unity Technologies의 상표이며, Android는 Google LLC의 상표입니다.</sub>
