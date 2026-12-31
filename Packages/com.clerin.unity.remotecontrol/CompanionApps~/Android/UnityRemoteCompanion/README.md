# Unity Remote Companion (Android)

## Requirements
- Android Studio is optional (CLI-only workflow supported)
- Java 17 (or Unity-installed OpenJDK)
- Android SDK with platform 35 or newer
- The selected Unity SDK must contain at least one platform at or above the companion minimum compile SDK
- At least one Android `build-tools` version installed
- Android SDK license accepted for the selected SDK
- Connected device + `adb` in PATH
- Runtime dependencies default to `app/libs/runtime`, and can be redirected with `-PremoteControlDepsDir=<path>`

`compileSdk` is selected automatically from the newest installed Android platform in the chosen Unity SDK that satisfies the companion minimum. `targetSdk` can be overridden from the Unity Remote Control build settings UI; use `0` to keep the project default.

## Build
From this folder:

```powershell
cd Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android/UnityRemoteCompanion
$env:GRADLE_USER_HOME = "$PWD/../../../../../Library/RemoteControlGradleCache/unity-remotecontrol-android"
$depsRoot = "$PWD/../../../../../Library/RemoteControlAndroidDeps"
.\gradlew.bat :app:verifyWebRtcAar :app:assembleDebug --no-daemon -PremoteControlDepsDir="$depsRoot"
```

One-time local cache warm-up (downloads wrapper distribution into project-local cache):

```powershell
cd Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android/UnityRemoteCompanion
$env:GRADLE_USER_HOME = "$PWD/../../../../../Library/RemoteControlGradleCache/unity-remotecontrol-android"
.\gradlew.bat --no-daemon --version
```

Shortcut script from package root:

```powershell
cd Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android
.\build_companion.ps1 -Action build-debug
```

`build_companion.ps1` attempts to auto-detect Unity Hub Android SDK/NDK/OpenJDK for this Unity project version and writes `local.properties` automatically.
It also always forces `GRADLE_USER_HOME` to a project-local path (`<UnityProject>/Library/RemoteControlGradleCache/unity-remotecontrol-android`, standalone fallback: `%LOCALAPPDATA%/UnityRemoteCompanion/gradle-user-home`) to avoid global Gradle cache lock conflicts.

If SDK licenses are not accepted:

```powershell
# Example path: adjust to your SDK root
<SDK>\cmdline-tools\<version>\bin\sdkmanager.bat --licenses
```

If Unity's embedded SDK is installed under a read-only path, `sdkmanager --licenses` may fail until you switch Unity External Tools to a writable SDK location.

Maintainer refresh command for vendored runtime dependencies:

```powershell
.\gradlew.bat :app:vendorRuntimeDeps --no-daemon
```

One-shot local dependency sync (WebRTC + runtime libs):

```powershell
.\gradlew.bat :app:prepareLocalDependencies --no-daemon --refresh-dependencies -PremoteControlDepsDir="$depsRoot"
```

Helper + Robolectric JVM tests:

```powershell
.\gradlew.bat :app:testDebugUnitTest --no-daemon -PremoteControlDepsDir="$depsRoot"
```

Current unit-test scope is intentionally narrow:
- manual connect parsing/state transitions
- status/performance overlay formatting
- touch input direct-encode parity and touch sequence progression
- runtime error telemetry payload formatting
- control reconnect policy and runtime hint helper logic
- control message router dispatch contracts
- `activity_main` default resource binding and advanced/manual section defaults
- quick-action overlay fullscreen/hide-until-exit visibility behavior
- fullscreen mode picker enter/exit shell behavior
- floating-anchor default positioning and fullscreen menu gating

## Install & Run
```powershell
adb devices
# APK is generated under Unity project Library/RemoteControlAndroidBuild/app/outputs/apk/debug/
$apk = Join-Path (Resolve-Path "$PWD/../../../../../").Path "Library/RemoteControlAndroidBuild/app/outputs/apk/debug/app-debug.apk"
adb install -r "$apk"
adb shell monkey -p com.clerin.unity.remote.companion 1
```

## Runtime Flow
1. Tap `Auto Detect (USB / Wi-Fi)` to probe loopback first, then UDP standby host-find.
2. If auto detect cannot attach, open `Advanced` and enter `host[:port]`.
3. Tap `Connect to Manual Host` only for the fallback path.
4. In Unity editor window, select this device and start session during Play mode.

## Companion Behavior Notes
- Companion sends `hello` with current `screenWidth/screenHeight`.
- On configuration/orientation changes, companion refreshes settled `hello` so host can first try same-session dynamic reconfigure, then stable-stream fallback, and only restart as a last resort.
- Fullscreen mode is local UI mode (immersive + render profile), not a transport/protocol mode change.
- User-facing status/quick-action/fullscreen strings are sourced from `app/src/main/res/values/strings.xml` and formatted through companion helper classes instead of inline literals.
- Input transport is split:
  - Critical path (reliable): key/button/down-up semantics.
  - Fast path (low-latency): move/scroll/sensor/high-rate gamepad axes.


