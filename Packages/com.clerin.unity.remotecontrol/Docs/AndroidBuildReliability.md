# Android Build Reliability (WebRTC AAR Pinned)

This document is an **operational note**, not the canonical source for the full editor build UI/workflow.


Use this note when the topic is specifically pinned WebRTC AAR, vendored runtime dependencies, local Gradle cache, or SDK/license reliability details.

## Purpose
This project pins WebRTC to a local AAR so Android companion builds do not depend on a removed Maven coordinate (`org.webrtc:google-webrtc:1.0.32006`).

## Pinned Artifact
- Preferred file location: `Library/RemoteControlAndroidDeps/webrtc-android-137.7151.05.aar`
- Preferred checksum file: `Library/RemoteControlAndroidDeps/webrtc-android-137.7151.05.aar.sha256`
- Legacy fallback (embedded package): `app/libs/webrtc-android-137.7151.05.aar`
- SHA-256: `2343a6462b66130e0ac4ed62cbcf5592aac7d5cf8d55c13e3db18a118023d57b`

## Source
- webrtc-sdk Android releases: `https://github.com/webrtc-sdk/android/releases`
- Maven index for `io.github.webrtc-sdk:android`: `https://repo.maven.apache.org/maven2/io/github/webrtc-sdk/android/`

## Build Behavior
- Gradle uses local file dependency only:
  - `implementation(files(webRtcAarFile))`
- Runtime app dependencies are vendored as local artifacts:
  - `implementation(fileTree(runtimeLibsDir))`
- Local dependency root is configurable:
  - default: `app/libs`
  - override: `-PremoteControlDepsDir=<path>`
- Remote `org.webrtc` dependencies are blocked by a guard in `app/build.gradle.kts`.
- `preBuild` depends on `verifyWebRtcAar`:
  - verifies AAR file exists
  - verifies SHA-256 matches `.sha256`
- `preBuild` also depends on `verifyLocalRuntimeDeps`:
  - verifies runtime dependency directory exists
  - verifies required runtime artifacts are present
- `preBuild` also depends on `verifyLocalRuntimeWiring`:
  - verifies required local artifacts are actually present on `debugCompileClasspath`

## Editor Preflight
`AndroidCompanionBuildTools` runs checks before build:
1. WebRTC AAR exists
2. WebRTC SHA-256 is valid
3. Local runtime dependency bundle exists (`Library/RemoteControlAndroidDeps/runtime`, legacy fallback: `app/libs/runtime`)
4. Android SDK package state is compatible with the companion app (`compileSdk` auto-follows the newest installed platform that meets the minimum SDK floor and any UI-configured `targetSdk` override, at least one `build-tools` installed, `sdkmanager` available)
5. Android SDK license state is accepted for the selected toolchain
6. Top-level Android build actions run under an exclusive editor-side operation gate so overlapping Gradle/ADB invocations are blocked instead of racing each other

## Updating WebRTC AAR
1. Download new AAR release.
2. Replace file in local dependency root (`Library/RemoteControlAndroidDeps/`) with new versioned name.
3. Recalculate SHA-256 and update `<aar>.sha256`.
4. Update constants and dependency reference in:
   - `app/build.gradle.kts`
   - `Editor/BuildTools/AndroidCompanionBuildTools.cs`
5. Run build and dependency verification.

## Updating Vendored Runtime Dependencies
1. Ensure network access is available for one-time refresh.
2. Run from Unity (`Tools > Remote Control > Android > Download Companion Dependencies`) or:
```powershell
.\gradlew.bat :app:vendorRuntimeDeps --no-daemon -PremoteControlDepsDir=<project>/Library/RemoteControlAndroidDeps
```
3. Verify `Library/RemoteControlAndroidDeps/runtime` contains required `.aar/.jar`.
4. Do not commit downloaded dependency artifacts (`Library/`).

## Recalculate SHA-256 (PowerShell)
```powershell
(Get-FileHash -Algorithm SHA256 .\Library\RemoteControlAndroidDeps\webrtc-android-<version>.aar).Hash.ToLowerInvariant()
```

## Android SDK License Acceptance
If build fails with Android SDK license errors:
1. Run sdkmanager license acceptance:
```powershell
<SDK>\cmdline-tools\<version>\bin\sdkmanager.bat --licenses
```
2. Ensure the SDK contains the companion app `compileSdk` platform and at least one installed `build-tools` version.
3. If the Unity Editor installation path is read-only, license acceptance may fail until the SDK is moved to a writable location or External Tools points to a writable SDK.
4. Re-run `Build Client APK`.

## Editor UX Safety
- Build tab status refresh and ADB refresh are disabled while another Android build action is running.
- Long-running Gradle, `sdkmanager`, and direct ADB process calls have explicit timeouts so the editor does not wait forever on a stalled child process.
- Android output directories selected inside the Unity project are stored as project-relative paths to keep package settings portable across machines.

## Troubleshooting Checklist
1. `WebRTC AAR` shows `Missing` in editor build tab.
2. `WebRTC SHA256` shows `Invalid` in editor build tab.
3. `SDK Packages` shows `Missing`.
4. `SDK License` shows `Needs Acceptance`.
5. `local.properties` is missing SDK path.
6. A remote `org.webrtc` dependency was reintroduced.
