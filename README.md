# UnityAndroidIOSRemote

Unity Editor에서 모바일(주로 Android) 디바이스를 원격 컨트롤/미리보기하기 위한 프로젝트입니다.  
핵심 기능은 `Packages/com.clerin.unity.remotecontrol` 패키지로 제공됩니다.

## 이 프로젝트가 하는 일
- Unity Editor에서 원격 호스트(Standby/Session) 실행
- Android Companion 앱과 연결(USB/사설망)
- WebRTC 기반 저지연 화면 전송 + 모바일 입력(터치/키/센서) 전송
- Editor UI에서 빌드/설치/실행/디바이스 선택/세션 제어

## 주요 경로
- 패키지 루트: `Packages/com.clerin.unity.remotecontrol`
- 패키지 상세 문서: `Packages/com.clerin.unity.remotecontrol/README.md`
- Android Companion: `Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android/UnityRemoteCompanion`

`CompanionApps~` 아래 경로는 Unity import 대상이 아닌 외부 작업공간이다.
Android/iOS companion 프로젝트는 여기서 유지하고, Unity 패키지 에셋/스크립트 import 경계와 분리한다.

## 앱 실행 절차 (권장)
### 1) 최초 설치가 필요한 경우
1. Unity에서 `Window > Remote Control > Host`를 연다.
2. `Build` 탭에서 `Install APK (ADB)`를 실행한다.
3. 설치가 실패하면 `Refresh ADB`를 먼저 실행하고 다시 `Install APK (ADB)`를 시도한다.
4. 그래도 실패하면 `Kill/Restart ADB` 실행 후 `Install APK (ADB)`를 다시 시도한다.
5. 설치가 완료되면 `Run App (ADB)`를 실행한다.
6. `Devices` 탭 또는 `Overview` 탭에서 디바이스가 잡히는지 확인한다.
7. 디바이스가 보이면 `Prepare For Play`를 누른다.

### 2) 이미 설치되어 있는 경우
1. Unity에서 `Window > Remote Control > Host`를 연다.
2. `Build` 탭에서 `Run App (ADB)`를 실행한다.
3. `Devices` 탭 또는 `Overview` 탭에서 디바이스가 잡히는지 확인한다.
4. 디바이스가 보이면 `Prepare For Play`를 누른다.

## Android USB 연결 필수 설정 (중요)
USB 연결로 디바이스를 인식하려면 **USB 디버깅을 반드시 켜야 합니다**.

1. 개발자 옵션 활성화
- 경로: `설정 > 휴대전화 정보 > 소프트웨어 정보 > 빌드번호`
- `빌드번호`를 7회 탭해서 개발자 옵션을 활성화

2. USB 디버깅 활성화
- 경로: `설정 > 개발자 옵션 > USB 디버깅`
- `USB 디버깅` ON

3. USB 연결 모드 확인
- 케이블 연결 후 USB 모드를 `파일 전송(MTP)` 또는 데이터 전송 가능 모드로 설정

4. PC 신뢰 승인
- 휴대폰에 뜨는 `USB 디버깅 허용(RSA 지문)` 팝업에서 허용
- 필요하면 `항상 이 컴퓨터 허용` 체크

5. 연결 확인
- `adb devices`에서 기기가 `device` 상태로 보이는지 확인

참고: 제조사/OS 버전에 따라 메뉴 이름이 조금 다를 수 있지만, 기본 흐름은 동일합니다.


