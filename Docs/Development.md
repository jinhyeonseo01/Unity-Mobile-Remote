# 개발 가이드

구조는 [Architecture.md](Architecture.md), 메시지 형식은 [Protocol.md](Protocol.md), 계획과 진행 상황은 [REDESIGN_PLAN.md](../REDESIGN_PLAN.md)에 있다.

## 저장소

```
Packages/com.clerin.unity.remotecontrol/
  Core/Editor/      패키지 코드
  Core/PlayMode/    프레임 알림용 MonoBehaviour 하나
  Core/Plugins/     빌드한 인코더 DLL
  Core/Tests/       에디터 테스트
  Companion~/       빌드한 앱 (UnityRemote.apk)
  Samples~/         샘플
Companion/Android/  앱 소스
Native/Encoder/     인코더 소스와 시험 프로그램
Docs/               개발 문서
Assets/, ProjectSettings/  패키지를 개발할 때 쓰는 빈 프로젝트
```

## 준비

- Unity 6000.7.1f1과 Android Build Support. 앱 빌드에 필요한 JDK, SDK, Gradle이 함께 들어 있다.
- 인코더를 고칠 때만: Visual Studio의 C++ 도구와 CMake 3.24 이상.

처음 열면 `Assets`에 씬이 없다. Package Manager에서 **Remote Demo** 샘플을 가져온다. `Assets/Samples`는 git에 올리지 않으므로, **샘플을 고쳤으면 `Samples~/RemoteDemo`에 다시 복사한다.** 샘플 스크립트는 패키지를 참조하지 않는 평범한 게임 코드로 유지한다.

## 앱 빌드

```powershell
Companion/Android/build.ps1
```

다른 위치의 Unity를 쓰면 `-Editor "<Unity 폴더>/Editor"`를 붙인다. 단위 테스트까지 돌리고 APK를 `Companion~`에 넣는다. `-SkipTests`로 테스트를 건너뛸 수 있다.

- 서명은 빌드한 PC의 디버그 키(`%USERPROFILE%/.android/debug.keystore`)를 쓴다. **키가 다르면 이미 설치된 앱을 업데이트할 수 없고, 지운 뒤 다시 설치해야 한다.** 배포용 APK는 항상 같은 PC에서 빌드하거나 키를 안전하게 옮긴다. 키는 저장소에 넣지 않는다.
- 앱의 버전은 `app/build.gradle.kts`의 `versionName`과 `versionCode`다.

## 인코더 빌드

```powershell
cmake -S Native/Encoder -B Native/Encoder/build -DUNITY_PLUGIN_API="<Unity 폴더>/Editor/Data/PluginAPI"
```

```powershell
cmake --build Native/Encoder/build --config Release
```

`build/Release/UnityRemoteEncoder.dll`을 `Core/Plugins/x86_64`에 복사한다. 에디터가 DLL을 쓰고 있으면 덮어쓸 수 없으므로 Unity를 닫고 복사한다.

휴대폰과 Unity 없이 인코더만 시험할 수 있다.

```powershell
Native/Encoder/build/Release/encoder_test d3d12 1080 2340 60 5 24000000 out.h264
```

```powershell
Native/Encoder/build/Release/encoder_test restart d3d12 1080 2340 20
```

첫 번째는 지연과 비트레이트를 재고 영상을 파일로 저장한다(파일 이름은 생략 가능). 두 번째는 인코더를 반복해서 다시 만들며 메모리가 늘지 않는지 본다. `d3d11`도 확인한다.

## 테스트

- 에디터: **Window > General > Test Runner**의 EditMode. 프로토콜 바이트, 터치 나누기, 흐름 제어, 시계, 화면 방향을 검사한다.
- 앱: `build.ps1`이 함께 돌린다.

자동 테스트로 알 수 없는 것은 휴대폰으로 확인한다.

1. Play 시작과 종료. 끝난 뒤 보기, 기기, 품질이 원래대로 돌아오는지.
2. 탭, 드래그, 두 손가락. 휴대폰을 네 방향으로 돌리기.
3. 케이블을 뺐다 꽂기. 앱을 나갔다 돌아오기.
4. 입력 필드에 한글 입력.
5. 창의 지연 표시. 캡처부터 표시까지 중앙값 35ms 이하(60Hz 휴대폰은 45ms).

## 지킬 것

- 사용자가 읽는 글(두 README, 창, 앱의 기본 문구)은 영어로, `Docs`와 계획은 한국어로 쓴다. 앱에는 한국어 문구도 함께 둔다.
- 두 README는 영어가 원본이고 한국어, 일본어, 중국어(간체) 번역이 있다(저장소 첫 화면은 `README.<언어>.md`, 패키지는 `Documentation~/README.<언어>.md`). 영어를 고치면 번역도 함께 고친다.
- Play 중에는 `AssetDatabase.SaveAssets`를 부르지 않는다. 실행용으로 줄어든 품질 설정이 `ProjectSettings`에 저장되어 Mobile 단계가 사라진 적이 있다.
- 사용자의 프로젝트에 파일을 만들지 않고 설정도 바꾸지 않는다. Play 동안 바꾼 것은 끝나면 되돌린다.
- 게임 빌드에 아무것도 넣지 않는다.
- Unity 내부 API는 [Architecture.md의 표](Architecture.md#unity-내부에-기대는-곳)에 있는 파일에서만 쓰고, 없어졌을 때의 대안을 둔다.
- 프레임을 쌓아 두지 않는다.
- 게임 탭을 가린 채 Play를 오래 두지 않는다. Unity 문제로 메모리가 빠르게 늘 수 있다.

## 새 버전 내기

1. 버전을 올린다: 패키지는 `package.json`, 앱은 `app/build.gradle.kts`. 앱을 고치지 않았으면 앱 버전은 그대로 둔다.
2. 앱을 고쳤으면 `build.ps1`, 인코더를 고쳤으면 DLL을 새로 빌드한다.
3. [재현 시험](UnityBug-CoveredGameView/README.md)을 다시 돌린다. 고쳐졌으면 `CoveredGameLimit.cs`와 `RemoteHost.Update`의 호출을 지운다.
4. 모든 테스트와 휴대폰 확인을 한다.
5. 새 프로젝트에 git 주소로 설치해 패키지 README만 보고 끝까지 따라가 본다.
