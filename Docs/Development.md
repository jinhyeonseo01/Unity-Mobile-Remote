# 개발 가이드

구조는 [Architecture.md](Architecture.md), 메시지 형식은 [Protocol.md](Protocol.md), 계획과 진행 상황은 [REDESIGN_PLAN.md](../REDESIGN_PLAN.md)에 있다.

## 저장소

```
Packages/com.clerin.unity.remotecontrol/
  Core/Editor/      패키지 코드
  Core/PlayMode/    프레임 알림용 MonoBehaviour 하나
  Core/Plugins/     빌드한 인코더 DLL
  Core/Tests/       에디터 테스트
  Companion~/       직접 빌드한 앱(UnityRemote.apk, git 제외)
  Samples~/         샘플
Companion/Android/  앱 소스
Native/Encoder/     인코더 소스와 시험 프로그램
.github/workflows/  배포
Tools/              빌드 스크립트가 함께 쓰는 것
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

Unity는 이 프로젝트의 버전에 맞춰 Unity Hub의 설치 위치에서 찾는다(`Tools/FindUnity.ps1`). 다른 곳에 있으면 `-Editor "<Unity 폴더>/Editor"`를 붙이거나 환경 변수 `UNITY_EDITOR`에 적는다. 단위 테스트까지 돌리고 APK를 `Companion~`에 넣는다. `-SkipTests`로 테스트를 건너뛸 수 있다.

- **`Companion~/UnityRemote.apk`가 있으면 에디터는 항상 이 파일을 설치한다.** 휴대폰의 앱과 다르면 창에 **Update app**이 나오므로, 빌드하고 누르기만 하면 된다. 이 파일은 git에 올라가지 않는다. 배포된 앱으로 시험하려면 파일을 지운다.
- 파일이 없으면 GitHub의 **최신 릴리즈**에서 앱을 받아 프로젝트의 `Library/UnityRemote`에 두고 계속 쓴다. 릴리즈의 `app.json`에 앱의 버전, 해시, 통신 규격이 있다. 최신 앱이 지금 패키지와 통신할 수 없을 만큼 새것이면 패키지와 같은 버전의 릴리즈에서 받는다. 휴대폰에 앱이 있고 창이 열려 있으면 새 릴리즈가 있는지 한 시간에 한 번까지만 확인한다.
- 앱의 버전은 `package.json`의 버전을 그대로 쓴다. 따로 적는 곳은 없다.
- 서명은 빌드한 PC의 디버그 키를 쓴다. **배포된 앱과 키가 달라서 서로 덮어 설치할 수 없다.** 오갈 때는 휴대폰의 앱을 먼저 지운다. 배포용 키로 빌드하려면 `~/.gradle/gradle.properties`에 `unityRemoteKeystore`(파일 경로)와 `unityRemoteKeystorePassword`를 적는다.

## 인코더 빌드

```powershell
Native/Encoder/build.ps1
```

D3D12와 D3D11에서 시험까지 하고 DLL을 `Core/Plugins/x86_64`에 넣는다. 열려 있는 에디터는 다시 시작한 뒤부터 새 DLL을 쓴다. 그래서 **DLL의 함수와 구조체 모양을 바꾸면 에디터를 다시 시작할 때까지 새 C# 코드와 맞지 않는다.**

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

- 사용자가 읽는 글(두 README, 창, 앱의 기본 문구)은 영어로, `Docs`와 계획은 한국어로 쓴다. 앱에는 한국어, 일본어, 중국어(간체) 문구도 함께 둔다(`values-ko`, `values-ja`, `values-zh`). 문구를 더하거나 고치면 모두 함께 고친다. 빠진 것은 `TranslationTest`가 찾는다.
- 두 README는 영어가 원본이고 한국어, 일본어, 중국어(간체) 번역이 있다(저장소 첫 화면은 `README.<언어>.md`, 패키지는 `Documentation~/README.<언어>.md`). 영어를 고치면 번역도 함께 고친다.
- Play 중에는 `AssetDatabase.SaveAssets`를 부르지 않는다. 실행용으로 줄어든 품질 설정이 `ProjectSettings`에 저장되어 Mobile 단계가 사라진 적이 있다.
- 사용자의 프로젝트에 파일을 만들지 않고 설정도 바꾸지 않는다. Play 동안 바꾼 것은 끝나면 되돌린다.
- 게임 빌드에 아무것도 넣지 않는다.
- Unity 내부 API는 [Architecture.md의 표](Architecture.md#unity-내부에-기대는-곳)에 있는 파일에서만 쓰고, 없어졌을 때의 대안을 둔다.
- 프레임을 쌓아 두지 않는다.
- 게임 탭을 가린 채 Play를 오래 두지 않는다. Unity 문제로 메모리가 빠르게 늘 수 있다.

## 새 버전 내기

1. 인코더를 고쳤으면 DLL을 새로 빌드해 커밋한다. GitHub에서는 빌드하지 않는다.
2. [재현 시험](UnityBug-CoveredGameView/README.md)을 다시 돌린다. 고쳐졌으면 `CoveredGameLimit.cs`와 `RemoteHost.Update`의 호출, README 8개의 안내(`Temporary: remove together with CoveredGameLimit.cs` 주석이 붙은 곳)를 지운다. 고쳐지지 않았으면 그대로 배포한다.
3. 에디터 테스트와 휴대폰 확인을 하고 기본 브랜치에 올린다.
4. `package.json`의 버전을 올려 커밋하고, 그 커밋에 같은 버전의 태그를 달아 올린다.

   ```powershell
   git tag v0.3.0; git push origin main v0.3.0
   ```

   GitHub의 **Actions > Release > Run workflow**에 버전을 적어도 된다. 이때는 버전 커밋과 태그도 자동으로 만든다.
5. 새 프로젝트에 git 주소로 설치해 패키지 README만 보고 끝까지 따라가 본다.

[release.yml](../.github/workflows/release.yml)이 하는 일: 태그와 `package.json`의 버전이 같은지 본다 → 앱을 테스트하고 빌드해 서명한다 → 릴리즈를 만들어 `UnityRemote.apk`와 `app.json`을 붙인다. 앱은 릴리즈마다 새로 빌드한다. 에디터는 항상 최신 릴리즈를 보므로, 릴리즈가 공개되는 순간 모든 사용자에게 새 앱이 안내된다. GitHub 웹에서 릴리즈를 먼저 만들면 앱이 붙기까지 몇 분 동안 새로 설치할 수 없으니 태그를 올리는 쪽을 쓴다. Secrets 같은 설정 때문에 실패했으면 고친 뒤 Actions에서 **Re-run jobs**를 누르고, 코드를 고쳐야 하면 태그를 지우고 새 커밋에 다시 단다. 버튼으로 실행해 마지막 단계만 실패했으면 Releases에서 초안을 직접 공개한다.

- 저장소가 공개여야 한다. 비공개 저장소의 릴리즈는 에디터가 내려받지 못한다.
- 기본 브랜치에 보호 규칙을 걸면 버튼으로 실행한 배포가 커밋을 올리지 못한다. 태그로 배포하거나, 규칙에서 GitHub Actions를 예외로 둔다.
- 통신 규격이 바뀐 코드는 배포할 때 기본 브랜치에 합친다. 태그 없이 설치한 사용자는 기본 브랜치의 코드와 최신 릴리즈의 앱을 쓴다.
- 저장소를 옮기거나 이름을 바꾸면 `AppFile.cs`의 `k_Releases`도 바꾼다.

### 서명 키 (처음 한 번)

키를 잃어버리거나 바꾸면 사용자는 앱을 지우고 다시 설치해야 한다. 키는 프로젝트의 `Signing` 폴더에 둔다. Git이 무시하는 폴더라 저장소에는 올라가지 않지만, 프로젝트를 지우거나 `git clean -x`를 하면 함께 사라진다. **키 파일과 비밀번호는 프로젝트 밖에도 두 곳 이상 보관한다.**

1. 프로젝트 폴더에서 키를 만든다. 비밀번호를 물으면 새로 정해 적는다. 별칭 `unityremote`는 바꾸지 않는다.

   ```powershell
   & "<Unity 폴더>/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool.exe" -genkeypair -storetype PKCS12 -keystore "Signing/unityremote.keystore" -alias unityremote -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Unity Remote"
   ```

2. 키 파일을 글자로 바꿔 클립보드에 넣는다.

   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD/Signing/unityremote.keystore")) | Set-Clipboard
   ```

3. GitHub 저장소의 **Settings > Secrets and variables > Actions**에 두 개를 추가한다: `ANDROID_KEYSTORE`에 클립보드의 내용, `ANDROID_KEYSTORE_PASSWORD`에 비밀번호.
