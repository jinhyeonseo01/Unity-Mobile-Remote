# Unity Remote Control Host (v0.1.0)

Unity 6 editor package for low-latency LAN remote preview/control.

GitHub: https://github.com/jinhyeonseo01/UnityAndroidIOSRemote

## Package
- Package id: `com.clerin.unity.remotecontrol`
- Main runtime namespace: `Clerin.UnityRemoteControl`

## Install (Git UPM)
Use Unity Package Manager `Add package from git URL...` with:
- `https://github.com/jinhyeonseo01/UnityAndroidIOSRemote.git?path=/Packages/com.clerin.unity.remotecontrol`

## Included
- Editor lifecycle bootstrap (`InitializeOnLoad`, manual standby start).
- Signaling server (TCP newline JSON).
- UDP LAN host-find responder (`U6REMOTE_DISCOVER_V1`).
- WebRTC host session (video + input DataChannel).
- Input System injection path (touch/sensor/keyboard/pointer/gamepad).
- Editor window (`Window/Remote Control/Host`).
- Android companion template project (`CompanionApps~/Android/UnityRemoteCompanion`).
- Android auto-standby loop (app launch -> auto find/reconnect host).
- Android fullscreen companion UI (mode picker, floating action anchor, radial menu).
- Host pipeline modules (`HostTickPipeline`, `ControlMessageRouter`, `SessionRouteCoordinator`, `HostLatencyEstimator`, `StreamingRuntimePolicyService`).
- Android companion modules (`CompanionSessionCoordinator`, `CompanionInputDispatcher`, `CompanionTelemetryBridge`, `RtcInputChannelMux`, `RtcStatsCollector`).
- iOS protocol/state-machine skeleton (`CompanionApps~/iOS`).

## Workspace Layout
- `Runtime`, `Editor`, `Tests` are Unity-imported package contents.
- `CompanionApps~` contains external companion app workspaces that should stay editable in-place but hidden from Unity asset import.

## Quick Start
1. Open Unity project.
2. Open `Window > Remote Control > Host`.
3. Enter Play Mode.
4. Build/install/run Android companion from `Tools > Remote Control > Android`.
5. Launch Android app (it auto-finds host and stays in standby connect loop).
6. In editor window: select device and start session.

## Editor Build Settings
- Android companion build output/package/targetSdk override settings are stored in `Assets/RemoteControl/RemoteControlEditorBuildSettings.asset`.
- Runtime streaming/network/security settings remain in `Assets/RemoteControl/RemoteHostSettings.asset`.

## Protocol
- Control channel: TCP newline JSON (`hello`, `host_state`, `start_session`, `offer`, `answer`, `ice_candidate`, `stop_session`).
- Input channel: WebRTC DataChannel binary.
  - Header: version(1) + type(1) + seq(4) + timestampMs(8), little-endian.
  - TouchBatch type=1.
  - SensorFrame type=2.
  - KeyEvent type=3.
  - PointerEvent type=4.
  - GamepadState type=5.

## Runtime Notes
- Companion `hello` includes current screen size; when mobile orientation changes, host first tries same-session dynamic reconfigure, then falls back to stable-stream continuity, and only restarts as a last resort.
- Video playout buffer is profile-driven (`Manual`, `Auto-LowLatency`, `Auto-Balanced`, `Auto-Quality`) and sent from host to companion.
- Input transport uses split channels:
  - `input_critical`: reliable/ordered for must-deliver events.
  - `input_fast`: unordered low-latency for high-frequency streams.
  - `input`: legacy fallback.

## Dependencies
- `com.unity.inputsystem` `1.18.0`
- `com.unity.webrtc` `3.0.0`

## Documentation
- LAN low-latency/hardware-codec profile spec:
  - `Docs/TransportProfile.LAN.LowLatency.md`
  - includes virtual sensor mirroring spec (Android -> Editor Input System device emulation).
- Code navigation/file responsibility map:
  - `Docs/Codebase.FileMap.md`
- Active architecture/spec documents:
  - `Docs/Architecture.Host.Pipeline.md`
  - `Docs/Architecture.Android.Companion.Pipeline.md`
  - `Docs/Architecture.Protocol.Contracts.md`
  - `Docs/Architecture.Diagnostics.Telemetry.md`
  - `Docs/Architecture.Android.SeamlessOrientation.Recovery.Design.md`
- Operational notes:
  - `Docs/AndroidBuildReliability.md`
- Historical / analysis notes:
  - `Docs/Architecture.Refactor.Migration.md`
  - `Docs/Streaming.Jitter.RootCause.Analysis.2026-02-25.md`
- Maintenance/refactor change log:
  - `Docs/Maintenance.RefactorLog.md`

## CLI
- `Clerin.UnityRemoteControl.Editor.AndroidCompanionBuildTools.CliBuildDebugApk`
- `Clerin.UnityRemoteControl.Editor.AndroidCompanionBuildTools.CliInstallDebugApk`
- `Clerin.UnityRemoteControl.Editor.AndroidCompanionBuildTools.CliRunApp`
- `Clerin.UnityRemoteControl.Editor.AndroidCompanionBuildTools.CliBuildInstallRunDebugApk`

## Known Limits (v1)
- Single controller lease.
- LAN-first operation.
- Android is implementation target; iOS is scaffolding only.


