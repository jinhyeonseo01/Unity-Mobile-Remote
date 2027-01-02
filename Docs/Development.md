# Development guide

[Architecture.md](Architecture.md) describes the structure, [Protocol.md](Protocol.md) the messages, and [REDESIGN_PLAN.md](../REDESIGN_PLAN.md) the plan and progress (Korean).

## Repository

```
Packages/com.clerin.unity.remotecontrol/
  Core/Editor/      Package code
  Core/PlayMode/    The component that listens to the game's sound
  Core/Plugins/     The built encoder DLL
  Core/Tests/       Editor tests
  Companion~/       An app you built yourself (UnityRemote.apk, not in git)
  Samples~/         Samples
Companion/Android/  App source
Native/Encoder/     Encoder source and its test program
.github/workflows/  Releases
Tools/              Shared by the build scripts
Docs/               Development documents
Assets/RemoteDemo/  The demo scene, the same as the sample
Assets/, ProjectSettings/  The project for working on the package
```

## Setup

- Unity 6000.7.1f1 with Android Build Support. It brings the JDK, SDK and Gradle that the app build needs.
- Only for changing the encoder: the Visual Studio C++ tools and CMake 3.24 or newer.

The demo scene is in `Assets/RemoteDemo`; a fresh copy of the project opens it by itself. People who install the package get it as the **Remote Demo** sample, so **after changing the demo, copy its files to `Samples~/RemoteDemo`.** A test fails while the two differ. Do not import the sample into this project: both use the same asset IDs. Keep the sample scripts ordinary game code that does not reference the package.

## Building the app

```powershell
Companion/Android/build.ps1
```

The script looks for this project's Unity version where Unity Hub installs it (`Tools/FindUnity.ps1`). If yours is elsewhere, add `-Editor "<Unity folder>/Editor"` or set the environment variable `UNITY_EDITOR`. It runs the unit tests and puts the APK into `Companion~`. `-SkipTests` skips the tests.

- **While `Companion~/UnityRemote.apk` exists, the editor always installs that file.** When it differs from the app on the phone, the window shows **Update app**, so you only need to build and click. The file is not in git. Delete it to test with the released app.
- Without that file, the editor downloads the app from the **newest GitHub release** and keeps it in the project's `Library/UnityRemote`. The release's `app.json` holds the app's version, hash and protocol. If the newest app is too new to talk to this package, the editor uses the release with the package's own version. While the window is open and a phone with the app is connected, it looks for a newer release at most once an hour.
- The app takes its version from `package.json`. It is written nowhere else.
- The build is signed with your PC's debug key. **The released app has a different key, so neither can be installed over the other.** Uninstall the app from the phone when switching. To build with the release key, put `unityRemoteKeystore` (file path) and `unityRemoteKeystorePassword` into `~/.gradle/gradle.properties`.

## Building the encoder

```powershell
Native/Encoder/build.ps1
```

This also tests the encoder on D3D12 and D3D11, then puts the DLL into `Core/Plugins/x86_64`. An open editor uses the new DLL only after a restart. So **when you change the DLL's functions or structs, it does not match the new C# code until you restart the editor.**

You can test the encoder alone, without a phone or Unity.

```powershell
Native/Encoder/build/Release/encoder_test d3d12 1080 2340 60 5 24000000 out.h264
```

```powershell
Native/Encoder/build/Release/encoder_test restart d3d12 1080 2340 20
```

The first measures latency and bitrate and saves the video (the file name is optional). The second recreates the encoder again and again and fails when the graphics memory grows. It reads what the Task Manager shows, because DXGI's own numbers leave out leaked memory. Check `d3d11` too.

## Tests

- Editor: EditMode in **Window > General > Test Runner**. Covers the protocol bytes, splitting touches, flow control, clocks, screen orientation, finding phones, two editors sharing one, choosing the app to install, the sensor devices, and the demo being the same as the sample.
- App: `build.ps1` runs them.

Check on a phone what automatic tests cannot tell.

1. Start and stop Play. Afterwards the view, device and quality level are back to what they were.
2. Tap, drag, two fingers. Turn the phone all four ways.
3. Unplug the cable and plug it in again. Leave the app and return.
4. Type into an input field, including a language composed from several keys, such as Korean.
5. The latency shown in the window. The median from capture to display is at most 35 ms (45 ms on a 60 Hz phone).

## Rules

- Write everything for users and the documents in `Docs` in English. The plan stays Korean. The app also has Korean, Japanese and Simplified Chinese texts (`values-ko`, `values-ja`, `values-zh`). Change all of them together; `TranslationTest` finds missing ones.
- The English READMEs are the originals, with translations into Korean, Japanese and Simplified Chinese (`README.<language>.md` for the repository's front page, `Documentation~/README.<language>.md` for the package). Change the translations along with the English.
- Do not call `AssetDatabase.SaveAssets` during Play. It once saved the reduced quality settings of a running game to `ProjectSettings`, and the Mobile level was gone.
- Do not create files or change settings in the user's project. Undo after Play whatever was changed for it.
- Add nothing to game builds.
- Use Unity's internal APIs only in the files listed in [Architecture.md](Architecture.md#where-it-relies-on-unity-internals), and have a fallback for when they are gone.
- Do not queue up frames.
- Do not leave Play running for long with the game's tab covered. A Unity bug can make memory grow quickly.

## Releasing a version

1. If you changed the encoder, build and commit the DLL. GitHub does not build it.
2. Run the [bug reproduction](UnityBug-CoveredGameView/README.md) again. If Unity has fixed the bug, remove `CoveredGameLimit.cs`, its call in `RemoteHost.Update` and the notes in the eight READMEs (marked with the comment `Temporary: remove together with CoveredGameLimit.cs`). If not, release as it is.
3. Run the editor tests, check on a phone, and push to the default branch.
4. Raise the version in `package.json`, commit, and push a tag with the same version on that commit.

   ```powershell
   git tag v0.9.6; git push origin main v0.9.6
   ```

   Or enter the version in **Actions > Release > Run workflow** on GitHub, which also makes the version commit and the tag.
5. Install the package from its git URL into a new project and follow the package README from start to end.

What [release.yml](../.github/workflows/release.yml) does: it checks that the tag and `package.json` have the same version, tests, builds and signs the app, then creates the release with `UnityRemote.apk` and `app.json`. If `Companion/Android` has not changed since the newest release, it attaches that release's app again instead of building one. Its `app.json` still names the version it was built for, so users are not asked to update an app that is the same. One kind of tag is therefore enough for both cases.

- The editor always looks at the newest release, so a new app is offered to all users as soon as its release is public.
- Push a tag rather than creating the release on the GitHub website. There, nobody can install the app for the few minutes until it is attached.
- If a run fails because of a setting such as a secret, fix it and choose **Re-run jobs** in Actions. If the code needs a fix, delete the tag and set it again on the new commit.
- If a run started with the button fails only at its last step, publish the draft yourself under Releases.
- The repository has to be public. The editor cannot download from the releases of a private one.
- With a protection rule on the default branch, a release started with the button cannot push its commit. Release by tag, or exempt GitHub Actions in the rule.
- Merge code with a changed protocol into the default branch only when releasing. Users who installed without a tag have the default branch's code and the newest release's app.
- If the repository moves or is renamed, change `k_Releases` in `AppFile.cs`.

### Signing key (once)

If the key is lost or replaced, users have to uninstall the app and install it again. Keep the key in the project's `Signing` folder. Git ignores that folder, so the key never reaches the repository, but it is gone if you delete the project or run `git clean -x`. **Keep the key file and the password in at least two places outside the project as well.**

1. Create the key from the project folder. Choose a new password when asked. Do not change the alias `unityremote`.

   ```powershell
   & "<Unity folder>/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool.exe" -genkeypair -storetype PKCS12 -keystore "Signing/unityremote.keystore" -alias unityremote -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Unity Remote"
   ```

2. Copy the key file to the clipboard as text.

   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD/Signing/unityremote.keystore")) | Set-Clipboard
   ```

3. Add two secrets under **Settings > Secrets and variables > Actions** in the GitHub repository: `ANDROID_KEYSTORE` with the clipboard's content and `ANDROID_KEYSTORE_PASSWORD` with the password.
