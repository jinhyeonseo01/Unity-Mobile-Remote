<div align="center">

**English** · [한국어](README.ko.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# Mobile Remote for Unity

**Play your Unity game on a real phone, straight from the editor. No build needed.**

![Unity 6000.7+](https://img.shields.io/badge/Unity-6000.7%2B-222c37?logo=unity&logoColor=white) ![Android 8.0+](https://img.shields.io/badge/Android-8.0%2B-34a853?logo=android&logoColor=white) ![Windows editor](https://img.shields.io/badge/Editor-Windows-0078d4) [![Version](https://img.shields.io/github/v/release/jinhyeonseo01/Unity-Mobile-Remote?label=version&color=ff7340)](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest) [![License Apache 2.0](https://img.shields.io/badge/license-Apache_2.0-5c6bc0)](LICENSE)

<img src="Docs/images/hero.png" alt="Illustration: a game plays in the Unity editor's Device Simulator and on an Android phone connected by USB, with a finger dragging the cube" width="100%">

[Quick start](#quick-start) · [Wi-Fi](#play-over-wi-fi) · [What works](#what-works) · [Video settings](#video-settings-bandwidth-and-latency) · [How it works](#how-it-works) · [Full guide](Packages/com.clerin.unity.remotecontrol/README.md)

</div>

A modern alternative to [Unity Remote](https://docs.unity3d.com/Manual/UnityRemote5.html), built for the latest Unity (6000.7 and newer). Press Play in the editor and the game appears on the phone in your hand. Touch it, tilt it, turn it: the game reacts as if it were running there. Change a script or a value and try it again right away.

- **Feels immediate.** About 20–30 ms from capture to the phone's display, at up to 120 fps.
- **You hear it too.** The game's sound plays on the phone, and the PC stays silent if you like.
- **Looks like the phone.** The Device Simulator takes on the connected phone's resolution, safe area, cutouts, orientation and language.
- **Works with your game as it is.** Input arrives as ordinary Input System devices. There is nothing to add to your scenes or scripts.
- **Leaves nothing behind.** It runs only in the editor, adds nothing to your builds and does not change your project settings.
- **Tells you what is wrong.** One small window shows the next step and points out what keeps the game from running well.

<div align="center">
<img src="https://github.com/user-attachments/assets/818ca123-6584-4360-86d9-600433e0e71d" alt="Animation: two hands play the demo scene on a phone in landscape; the Unity editor on the monitor behind it shows the same picture, finger markers included" width="100%">
<br><sub>The demo scene, played on a phone. The editor behind it follows every touch and tilt.</sub>
</div>

## Quick start

1. In the Package Manager, choose **+ > Install package from git URL**:

   ```
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

2. Turn on **USB debugging** on the phone and connect it by USB.
3. Open **Window > Mobile Remote** and press **Install app**.
4. Press **Play**.

You need Unity 6000.7 or newer on Windows with Android Build Support, a project that uses the Input System, and a phone with Android 8.0 or newer. The [full guide](Packages/com.clerin.unity.remotecontrol/README.md) covers phone setup, settings and troubleshooting.

> [!TIP]
> Import the **Remote Demo** sample from the Package Manager to try touch, pinch, buttons, tilt and sound in a ready-made scene.

## Play over Wi-Fi

You need the cable only for the first connection. After that, the editor finds the phone on your network by itself, through Android's wireless debugging (wireless `adb`). This takes Android 11 or newer.

1. Follow the quick start with the cable connected, and put the phone and the PC on the same network.
2. On the phone, open **Settings > Developer options**, turn on **Wireless debugging** and allow it on this network.
3. In **Window > Mobile Remote**, turn on **Also use over Wi-Fi**.
4. When the window says **Wi-Fi is ready. You can unplug the cable.**, unplug the cable and press **Play**.

Plug the cable in at any time and it is used again. If the phone is not found later, check that **Wireless debugging** is still on: Android may turn it off when the phone restarts or changes the network.

<details>
<summary>The window cannot connect? Use adb by hand</summary>

The phone shows its address and port under **Wireless debugging**. `<Unity>` is the folder of your editor version.

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb connect 192.168.1.20:37000
```

If the phone refuses a PC that it has never met over USB, choose **Pair device with pairing code** there and pair first. The address for pairing has a different port.

```powershell
.\adb pair 192.168.1.20:42000
```

Company and guest networks often keep devices apart. Use the cable there.

</details>

Wi-Fi is experimental. The app automatically requests low-latency Wi-Fi while streaming, but short stutters can still occur. See [why Wi-Fi can stutter](Packages/com.clerin.unity.remotecontrol/Documentation~/WifiLatency.md) and [how it compares with a cable](Packages/com.clerin.unity.remotecontrol/README.md#over-wi-fi-experimental).

## What works

| | What you get |
|---|---|
| **Touch** | Several fingers with pressure, through `Touchscreen`, `EnhancedTouch` and UI |
| **Sensors** | Accelerometer, gyroscope, gravity, linear acceleration, attitude, magnetic field, light, proximity, air pressure, hinge angle, device orientation, compass and location |
| **Keyboard** | The phone's own keyboard for uGUI, TextMesh Pro and UI Toolkit text fields |
| **Screen** | Resolution, DPI, safe area, cutouts and all four orientations, in both directions |
| **System** | Back button (three quick presses close the app), pausing when you leave the app, device model, language and network type |
| **Video** | Presets from 1080 at 60 fps up to the phone's own resolution at 120 fps, or your own values |
| **Sound** | The game's sound on the phone, about 60 ms after Unity mixes it; the PC can stay silent |

Not included yet: iPhones, macOS and Linux editors, vibration, sound from FMOD Studio and Wwise, and the old `Input.touches`. See [all limits](Packages/com.clerin.unity.remotecontrol/README.md#not-supported).

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
**Known Unity bug:** on Direct3D 12, the editor's memory can grow by gigabytes per second while another tab covers the playing game. Until Unity fixes it, the package slows a covered game to about 60 fps while a phone is connected. See [the details](Packages/com.clerin.unity.remotecontrol/README.md#temporary-workaround-for-a-unity-bug).

> [!NOTE]
> The game still runs on your PC. Check performance, heat and memory use with a real build.

## Video settings, bandwidth and latency

Pick a preset, or choose **Custom** and set the resolution, frame rate and bitrate yourself. You can change them while playing: the game keeps running and the picture on the phone pauses for less than half a second.

| Preset | Resolution on a 1440 × 3120 phone | Frame rate | Data at most | Delay | Good for |
|---|---|---|---|---|---|
| **Smooth** | 1080 × 2340 | 120 fps | 36 Mbps | 23 ms | Fast action and scrolling |
| **Balanced** (default) | 1080 × 2340 | 60 fps | 24 Mbps | 24 ms | Most games |
| **Sharp** | 1440 × 3120, the phone's own | 60 fps | 43 Mbps | 27 ms | Small text and fine detail |
| **Ultra** | 1440 × 3120, the phone's own | 120 fps | 65 Mbps | 25 ms | Fast movement at full detail |
| **Custom** | 720, 1080 or the phone's own | 30, 60 or 120 fps | 4 to 150 Mbps, or automatic | 23–32 ms | Slow cables or PCs, or your own balance |

*Data at most* is a limit, not a constant load. A picture that hardly changes needs far less: the demo scene used less than 5 Mbps with every preset. *Delay* is the median time from capturing a frame to the phone's display showing it, measured with a busy scene that reaches the limit.

Sound adds about 1.5 Mbps to any of these. It is heard about 35 ms after the matching picture and does not slow the picture down.

[Over Wi-Fi](#play-over-wi-fi), 1440 × 3120 at 120 fps takes about 28 ms, but with short stutters. See [the comparison with a cable](Packages/com.clerin.unity.remotecontrol/README.md#over-wi-fi-experimental).

Every combination of resolution and frame rate, with automatic bitrate:

| Short side | 30 fps | 60 fps | 120 fps |
|---|---|---|---|
| 720 | 7 Mbps · 25 ms | 11 Mbps · 24 ms | 16 Mbps · 25 ms |
| 1080 | 16 Mbps · 27 ms | 24 Mbps · 24 ms | 36 Mbps · 23 ms |
| 1440 | 27 Mbps · 29 ms | 42 Mbps · 27 ms | 65 Mbps · 25 ms |

Measured over USB with a Galaxy S26 Ultra (120 Hz) and a GeForce RTX 4080 SUPER. Most of the delay is spent waiting for the display's next refresh; encoding, USB and decoding together take 6–12 ms. The [full guide](Packages/com.clerin.unity.remotecontrol/README.md#choosing-video-settings) explains what each setting changes.

## How it works

```mermaid
flowchart LR
    T["Touch, sensors,<br/>keyboard"]:::phone -- "control socket" --> I["Input System<br/>devices"]:::pc
    I --> G["Your game"]:::pc --> E["Hardware H.264<br/>encoder"]:::pc
    E -- "video socket" --> D["Hardware decoder<br/>and display"]:::phone
    G --> A["The game's<br/>sound"]:::pc -- "sound socket" --> S["Speaker"]:::phone
    classDef phone fill:#ff7340,stroke:#c9501f,color:#1a0f0a
    classDef pc fill:#2f6fd0,stroke:#1f4f9a,color:#ffffff
```

<sub>Orange: the phone. Blue: the Unity editor.</sub>

The frame stays on the graphics card until it is compressed. Input, video and sound use separate sockets, so a large picture delays neither a touch nor the sound. Frames are never queued: when the phone falls behind, the editor skips frames before encoding them. All sockets go through `adb` over USB, and the editor listens only on the PC's own address.

## Documentation

| Document | Contents |
|---|---|
| [User guide](Packages/com.clerin.unity.remotecontrol/README.md) | Setup, settings, troubleshooting and limits |
| [Development guide](Docs/Development.md) | Building the app and the encoder, testing, releasing |
| [Architecture](Docs/Architecture.md) | How the parts fit together |
| [Protocol](Docs/Protocol.md) | Every message between the editor and the phone |

## What's next

Smoother Wi-Fi, an iOS app and support for the macOS editor. The [plan](REDESIGN_PLAN.md) (Korean) has the details.

## Contributing

Help is welcome, with or without code:

- [Test the video on your hardware](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/1), above all with AMD or Intel graphics.
- [Help build the iOS app](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/2) and its release pipeline.

Please read the [contributing guide](CONTRIBUTING.md) first. It is short. AI tools are allowed, but test your change fully before you open a pull request.

## License

[Apache License 2.0](LICENSE). If you redistribute this project or a modified version, keep the copyright notices and include the contents of the [NOTICE](NOTICE) file. Games you make with it contain none of its code and need no notice.

---

<sub>An independent project, not affiliated with or endorsed by Unity Technologies. Unity is a trademark of Unity Technologies; Android is a trademark of Google LLC.</sub>
