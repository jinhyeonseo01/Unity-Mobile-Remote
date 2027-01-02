# Architecture

This tool makes the editor's Play Mode respond to a phone as if the game were running on it. It has three parts.

| Part | Location | What it does |
|---|---|---|
| Unity package (C#) | `Packages/com.clerin.unity.remotecontrol` | Connection, input, matching the screen, capture, window |
| Encoder (C++) | `Native/Encoder` | Compresses the picture on the GPU to H.264 |
| Phone app (Kotlin) | `Companion/Android` | Plays video and sound, sends touches, sensors and keyboard |

```
 Phone app                                       Unity editor
┌───────────────────┐  socket 1: control, input ┌─────────────────────────────┐
│ touch, sensors,   │ ────────────────────────▶ │ RemoteHost ─▶ PlayInput     │
│ keyboard, device  │ ◀──────────────────────── │     └──────▶ PhoneView      │
│                   │  socket 2: video          │                             │
│ VideoDecoder      │ ◀──────────────────────── │ VideoStream ─▶ encoder DLL  │
│                   │  socket 3: sound          │                             │
│ SoundPlayer       │ ◀──────────────────────── │ SoundStream                 │
└───────────────────┘                           └─────────────────────────────┘
          adb reverse (USB or wireless adb), the editor listens on 127.0.0.1 only
```

The sockets are separate so that a large video frame never delays touches or sound. Input keeps working when the video stops. [Protocol.md](Protocol.md) describes the messages.

## Package

The folders in `Core/Editor`:

| Folder | Main files | Role |
|---|---|---|
| `Session` | `RemoteHost` | Starts with the editor and links the connected phone to the running game. The classes below do the work |
| | `RemoteServer`, `Connection` | Accepting sockets and greeting; reading and writing whole messages |
| | `PhoneSession` | Everything belonging to one connection: phone details, clock, time of the last answer, video and sound sockets. Thrown away as a whole when the connection ends |
| | `Heartbeat` | Checks the connection. Runs apart from the main thread |
| | `PlaySession` | Everything belonging to one Play: its frames, video and sound streams, and what is done for the game on every update. Thrown away as a whole when the game ends |
| | `PlayWatch` | Tells when a game starts and ends. See "Start and end of a game" below |
| | `FrameEnd` | Tells when a frame is completely drawn, for one Play |
| | `GameFrames` | Game speed, being covered, and single steps while paused, for one Play |
| | `EditorClock`, `ClockSync` | The editor's time and the difference to the phone's clock, taken from the fastest of the last 32 round trips |
| | `AppSwitch` | Pauses the game and sends `OnApplicationPause` and `focusChanged` when the user leaves the app |
| | `RemoteSettings` | The choices made in the window. Stored on this PC only |
| | `CoveredGameLimit` | **Temporary code.** See "Known Unity bug" below |
| `Protocol` | `Wire` | Message types, reading and writing |
| | `PhoneMessages`, `EditorMessages` | What the phone sends and what the editor sends. The field layout is only here |
| `Input` | `PlayInput` | The way in for input. Turns the classes below on and off with the connection |
| | `RemoteInput`, `TouchQueue` | The Input System's virtual touchscreen and back button; splitting touches over frames |
| | `RemoteSensors`, `SensorChoices` | The virtual sensors, which answer the game like those of a build; what the game did with them, for the time after a reconnect |
| | `PhoneKeyboard`, `GameTextField` | Keeps the phone's keyboard and the text in step; finds the focused input field (uGUI, TMP, UI Toolkit) |
| `Video` | `VideoStream` | Capture and sending |
| | `VideoPipeline` | One set of encoder, flow control and textures. Recreated as a whole when the size or settings change |
| | `FlowControl` | Limits unconfirmed frames to 2 over USB and 60 ms worth over wireless adb, and adjusts the bitrate |
| | `NativeEncoder` | Calls the encoder DLL |
| | `LatencyStats` | Collects each frame's times and gives the latency of each stage |
| `Sound` | `SoundStream` | Sends the game's sound uncompressed |
| `View` | `PhoneView` | Matches the view and quality level to the phone during Play, and undoes it afterwards |
| | `SimulatorView`, `EditorInternals` | Where Unity's internal APIs are used. See the table below |
| | `PhoneProfiles` | Remembers each phone model that was connected, on this PC only, and keeps them in the Device Simulator's list |
| | `PhoneFrame` | The picture of the phone's edge, round corners and camera that the Device Simulator lays over the game |
| | `ScreenGeometry` | Turns the safe area and cutouts all four ways |
| `Adb` | `AdbClient` | Talks to the adb server directly |
| | `PhoneList` | Turns the lines (connections) of adb's list into phones and chooses the one to use |
| | `WifiLink` | Finds the phones the user enabled on the network and connects them through adb |
| | `PhoneLink` | Checks that phones answer and keeps a tunnel open only on the one in use |
| | `LinkTest`, `LinkReport` | Measures the way to the phone with plain shell commands over adb, so the app is not involved; what the numbers mean for the chosen video |
| | `OtherEditor` | Asks another Unity editor on this PC whether it has the phone, and takes the phone from it |
| | `InstalledApp` | Finds out which app a phone has |
| | `AppInstaller` | Installs the app in the background and knows whether it should be updated |
| | `AppFile` | Decides which app to install: the one built here if there is one, otherwise the one from the newest GitHub release |
| `UI` | `RemoteWindow` | The window: what the phone is doing and the next step. Its parts are the sections below |
| | `PhoneSection`, `ConnectionSection`, `WifiSection`, `EnvironmentSection`, `VideoSection` | One part of the window each: its elements and how they are kept up to date |
| | `Ui` | The few kinds of elements the window is made of |
| | `RemoteToolbar` | Toolbar button |
| | `EnvironmentChecks` | Checks of this PC, the project and the phone |

### Lifetime of state

State with the same lifetime lives in one object. At the end the object is thrown away, so there is no list of things to reset.

| Lifetime | Objects |
|---|---|
| Until scripts are reloaded | `RemoteServer`, `PhoneLink`, `WifiLink`, `AppInstaller`, `Heartbeat`, `PlayWatch`, `PlayInput` |
| One phone connection | `PhoneSession` |
| One Play | `PlaySession` with `FrameEnd` and `GameFrames` |
| While connected during Play | `VideoStream`, `SoundStream`, `RemoteInput` |
| While the video size and settings stay the same | `VideoPipeline` |

Classes with static fields that outlive Play carry `[NoAutoStaticsCleanup]`. It keeps Unity from clearing them in projects that do not reload the domain.

### Start and end of a game

`PlayWatch` compares `EditorApplication.isPlaying` and `isPlayingOrWillChangePlaymode` with what it knew before, on every editor update and on every play mode event. Do not tie anything to a single `PlayModeStateChange`: when the user opens a scene during Play, Unity goes straight to `EnteredEditMode` without `ExitingPlayMode` (6000.7.1f1). Whatever belongs to a game lives in the `PlaySession` that `RemoteHost.BeginPlay` makes and `EndPlay` throws away; `PhoneView.Restore` follows once the editor is in Edit Mode.

`Core/PlayMode` only has `EditorSoundTap`, which listens to the game's sound. It is separate because an editor-only assembly cannot contain MonoBehaviours.

### Nothing in builds

A game built from a project with this package contains none of it: `Core/Editor` is for the editor platform only, `Core/PlayMode` needs `UNITY_EDITOR`, and the encoder DLL is enabled for the editor only. `EditorSoundTap` sits on the game's listener only during Play and is marked as not to be saved. `BuildTests` checks the first three.

### Threads

- **Main thread**: `RemoteHost.Update` (sending the state) and `PlaySession.Update` (matching the screen, streams), delivering input, capture.
- **One per socket**: only puts received messages into queues or shared fields. Never calls the Unity API.
- **Sending video**: takes packets from the encoder and sends them.
- **Sending sound**: sends the blocks filled by Unity's audio thread. The audio thread never waits; when sending falls behind, new blocks are dropped.
- **Checking the connection**: sends a `PING` every 0.25 seconds. It keeps the connection alive while the main thread stands still and tells the phone for how long it has. After 3 seconds without any answer it closes the connection.
- **adb list**: only receives what adb reports about phones coming and going.
- **adb work**: checks that phones answer, chooses the phone, opens the tunnel.
- **Wi-Fi**: finds the phones the user enabled and connects them through adb. Never wakes up when none is enabled.

`s_SessionLock` in `RemoteHost` guards the moment a connection changes. Values shared by several threads are bundled into one `volatile` object so that they can be read at once. Reading field by field could mix values from different moments.

### Choosing the phone

adb's list is not taken at its word. When Wi-Fi suddenly drops, adb keeps listing the phone as `device` (for more than 49 seconds in a test on 2027-01-01).

- **Only phones that answer are listed.** Each is sent a `getprop` every 3 seconds. After two in a row without an answer within 1.5 seconds, the phone counts as gone; a single one may just be slow Wi-Fi. A phone whose app is connected is not asked, as the app's answers to `PING` serve the same purpose.
- **Connections are told apart by adb's `transport_id`.** A phone that is plugged in again is a new connection, so nothing of its old state remains.
- **Phones are told apart by serial number.** One connected over both USB and Wi-Fi counts as one phone and uses USB.
- **Only the phone in use has a tunnel.** A tunnel left on another phone is closed only if it belongs to this editor. If that phone did not answer at the time, its tunnel is closed when it returns.
- Order of choice: the phone in use during a game, the one the user chose, the one in use, the first one.

### Two editors, one phone

A phone has one tunnel, so only one editor can use it. Opening the tunnel blindly would take the phone from an editor whose game is playing: the running video would go on, but the next Play would wait for a video that reaches the wrong editor.

- **Ask before opening.** If the tunnel leads to another port, `OtherEditor` greets that port. If an editor answers, this one waits and the window names the other project.
- **The first editor keeps the phone.** The next one gets it within a few seconds after the first is closed, or at once with **Use the phone here**, which also ends the other editor's connection.
- **A short silence does not count.** An editor that was there and stops answering is probably reloading its scripts, so its tunnel is left alone for 60 seconds. After adb restarts, the editor that had the phone gets 6 seconds to open its tunnel again. Closing a Unity editor stops the adb server, so this happens often.
- **A tunnel left by a crash is taken over**, because nobody was ever seen at its end.

While the app is not connected, the editor also checks every 3 seconds whether the app is still installed (`pm path`), so the window offers **Install app** after it was removed.

### Connecting over Wi-Fi

`WifiLink` only connects phones with "Also use over Wi-Fi" turned on in the window. Everything after that (choosing, the tunnel, switching to and from the cable) is done by `PhoneLink` as described above.

The phone lists the same reverse tunnels over USB and Wi-Fi. `PhoneLink` checks the port to identify the editor and the transport to identify the connection. If the cable returns while this editor's tunnel still uses Wi-Fi, it rebinds the tunnel and closes the old session so its open sockets reconnect over USB. For an unrecognized transport name it binds once when selecting the route.

The editor uses the same route for video flow control and the wireless flag in `STATE`. On the phone, `WifiLatency` requests Android's low-latency Wi-Fi mode only while wireless video is active, the app is in the foreground and the game is playing and visible. See [Wi-Fi latency measurements](../Packages/com.clerin.unity.remotecontrol/Documentation~/WifiLatency.md).

- **It connects by name.** With wireless debugging on, a phone announces itself over mDNS as `adb-<serial number>-<random>._adb-tls-connect._tcp`. The name is found with `host:mdns:services` and sent with `host:connect:<name>`; adb then looks up the current address and port. So no address is stored.
- **A PC allowed over USB needs no pairing.** The phone uses the same list of allowed PCs for both.
- **Dead connections are replaced.** adb keeps broken connections in its list and replies `already connected`. If it does so while the phone is not answering, the phone is disconnected and connected again.
- **The cable is used to ask why it does not work.** The Android version and the wireless debugging setting (`adb_wifi_enabled`) are only read, never changed.
- The adb connection stays when the editor closes.

## App

| File | Role |
|---|---|
| `MainActivity` | Screen layout and lifecycle. Brings what the editor sends to the screen, and what happens on the phone to the editor |
| `RemoteClient` | Connecting the sockets and retrying |
| `Protocol`, `Messages` | Message types and contents. The field layout is only here |
| `PhoneScreen`, `PhoneProcessor` | Screen size, cutouts, corners, refresh rate, allowed orientations; the processor |
| `PhoneDecoder`, `VideoDecoder`, `FramePacer` | Choosing a decoder, decoding, timing the display |
| `SoundPlayer`, `SoundBuffer` | Sound output; storing just enough to avoid gaps |
| `SensorSender` with `OrientationSender` and `CompassSender`, `LocationSender` | Sensors; location and its permission |
| `PhoneSettings`, `KeyboardBar` | Environment such as language and network; keyboard |
| `StatusView` | Guidance and notices while the game is not visible |

## The way of the video

1. `FrameEnd` reports after `Awaitable.EndOfFrameAsync`, which needs no object in the game, and `VideoStream.Capture` takes the final picture as a texture, UI overlays included. Only when stepping through frames while paused is the view's texture read instead.
2. The picture is scaled to the size to send and handed to the DLL on the render thread. The DLL copies it within the GPU through shared textures (4). Unity's device must open them before the DLL makes its video views of them; the other way round, Windows never gives their memory back. The raw picture never goes through the CPU.
3. The DLL converts BGRA to NV12 on its own D3D11 device and feeds a Media Foundation hardware encoder, in low-latency mode, without B-frames, and with key frames only on request.
4. The sending thread sends the packets. The app answers with `VIDEO_RECEIVED` as soon as one arrives.
5. The app decodes with `MediaCodec` straight to the screen's surface. `FramePacer` keeps the game's frame spacing while fitting it to the display's refresh.

The principle is to **never queue up**. H.264 frames refer to earlier ones, so a compressed frame is never dropped. The PC only drops frames before compressing, the phone only after decoding. If the phone misses a frame, it asks for a new key frame with `VIDEO_NEED_KEY_FRAME`.

When the resolution or settings change, a new `VideoPipeline` is created and everything is sent again, beginning with `VIDEO_CONFIG`. When Play ends, the editor closes the video socket and the app gives the phone's decoder back.

## The way of the sound

1. `EditorSoundTap` sits on the game's `AudioListener` and receives the final sound in `OnAudioFilterRead`, after the mixer and with the listener's volume applied. The editor's Mute Audio makes no difference. Effects run in the order of the components, so it moves to the end when one is added later. When the sound should only play on the phone, it is zeroed after reading to keep the PC silent.
2. `SoundStream` converts it to 16-bit stereo and sends it. More channels are mixed down.
3. The app's `SoundBuffer` stores enough for 10 ms to remain just before the next block arrives. Each time it runs out, it adds 5 ms (up to 60 ms). As the clocks of PC and phone differ slightly, it changes the playback speed by up to 0.3% to hold that amount.
4. `SoundPlayer` plays through `AudioTrack` in low-latency mode and tells the editor when the sound really leaves the speaker.

Sound is not synchronized with the video. It is about 35 ms behind the picture, which is hard to notice, and matching them would mean delaying the video.

Sound that bypasses the `AudioListener` (FMOD Studio, Wwise, sources without a mixer group that have Bypass Listener Effects on) is not captured and keeps playing on the PC.

## The way of the input

- Input is delivered in `InputSystem.onBeforeUpdate`, so a received touch takes effect in that very frame.
- A short tap that goes down and up between two frames is spread over two frames. If the game stood still for more than 1 second, the touches of that time are not replayed; only the current state of the fingers is applied.
- When the connection is lost, all fingers are lifted.
- The editor has no focus while you touch the phone. A temporary copy of the input settings lets the game receive input regardless of focus. The project's settings file is not changed. The Input System then no longer switches the PC's own mouse, pen, touchscreen and keyboard off without focus, so `PcInput` does, while another window than the game's is in use. It switches on again only what it switched off itself. Marking their events as handled is not enough: that holds back input actions but not the state of the device. `Application.isFocused` is not used, because it stays true after a click on another window when the game runs in the Simulator.
- Only the sensors that the game enabled are requested.

## Matching the screen

`PhoneProfiles` keeps the device message of every phone model that was connected (manufacturer and model number) in `EditorPrefs`, and replaces it when the phone says something else. `SimulatorView` lists these phones in every open Device Simulator as devices that exist only in memory. No file is created in the project. Unity makes its device list anew when assets change, scripts reload or a Simulator opens, so the list is checked four times a second, and right after a script reload so that the first `Awake` already sees the chosen phone. Without a remembered phone, the Simulator is not touched. A phone that connects is selected once in an open Simulator, if **Show phone in** is set to it; outside Play, the selection is otherwise left to the user. Coming back after a script reload (within 15 seconds) or a short loss of the connection (3 seconds) does not count as connecting.

During Play, `PhoneView` switches to the Device Simulator and selects the connected phone. If this fails because an internal API has changed, the Game view is used.

The earlier values are kept in `SessionState`. They survive a script reload during Play, so they can be restored when Play ends.

## Where it relies on Unity internals

Check these first when upgrading Unity.

| Location | What it uses | If it is gone |
|---|---|---|
| `View/SimulatorView.cs` | The Device Simulator's device list, selection, rotation, language and network | The Game view is used and the window says why |
| `View/EditorInternals.cs` | The Game view's selected resolution, quality levels per platform, the view's render texture, the common type of both views | The resolution is not restored, the quality is not changed, single steps while paused do not appear on the phone, clicks in other windows may reach a game in the Simulator |
| `Input/GameTextField.cs` | The list of UI Toolkit panels, character validation of `TMP_InputField` | The keyboard does not open for some fields, or characters are not validated |

## Known Unity bug

In the D3D12 editor of Unity 6000.7.1f1, memory grows by about 2 GB per second while another tab covers the game's tab during Play. It also happens without this package. [UnityBug-CoveredGameView](UnityBug-CoveredGameView/README.md) has the steps to reproduce it and the bug report.

While a phone is connected, `CoveredGameLimit` prevents this by slowing the game to about 60 fps. It is temporary code and will be removed together with the notes in the READMEs once Unity fixes the bug. Until then it is part of the releases.
