# Mobile Remote for Unity

**English** · [한국어](Documentation~/README.ko.md) · [日本語](Documentation~/README.ja.md) · [简体中文](Documentation~/README.zh-CN.md)

See and control the game playing in your Unity editor on an Android phone. Test it as if it were running on the phone, without making a build.

- The picture travels over USB as hardware-encoded H.264. From capture to the phone's display it takes about 20–30 ms ([measured](#choosing-video-settings) with a Galaxy S26 Ultra and an RTX 4080 SUPER).
- Touches, sensors, the keyboard and the back button reach the game.
- The game's sound plays on the phone, about 60 ms after Unity mixes it.
- The Device Simulator takes on the phone's resolution, safe area, orientation and language. Turn the phone and the game turns too.
- It works only in the editor and adds nothing to your game builds.

## Requirements

| | |
|---|---|
| PC | Windows and a graphics card with a hardware H.264 encoder |
| Unity | 6000.7 or newer, running on Direct3D 11 or 12, with **Android Build Support** installed |
| Project | The Input System (Active Input Handling in the Player settings is *Input System Package* or *Both*) |
| Phone | Android 8.0 or newer and a USB cable that carries data |

## Install

1. Open **Window > Package Management > Package Manager**.
2. Choose **+ > Install package from git URL** and enter the address below. Git must be installed on the PC.

   ```
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## Prepare the phone (once)

1. In **Settings > About phone > Software information**, tap **Build number** seven times to turn on the developer options.
2. In **Settings > Developer options**, turn on **USB debugging**.
3. Connect the phone to the PC by USB and confirm the **Allow USB debugging** message on the phone.

Menu names differ a little between manufacturers.

## Start

1. In Unity, open **Window > Mobile Remote**. The window always shows the next thing to do.
2. Press **Install app**. The app is installed and opens on the phone.
3. Press **Play**. The game appears on the phone.

**Install app** takes the newest app (about 0.7 MB) from this repository's [GitHub releases](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest), so the PC needs an internet connection then. While the window is open and a phone with the app is connected, the editor looks for a newer release at most once an hour and offers **Update app**. The app follows the phone's language: English, Korean, Japanese or Simplified Chinese, and English for all others.

From then on, just open the app on the phone and press Play. If you unplug the cable and plug it in again, the phone reconnects by itself.

With several phones, choose one under **Phone** in the window; the list appears only when there is a choice. The editor remembers it, and a phone you are playing on stays in use when another one is connected. A phone that is on the cable and on [Wi-Fi](#over-wi-fi-experimental) at the same time is listed once: it uses the cable, and changes to Wi-Fi when you unplug it. Only phones that answer are listed, so one that left the Wi-Fi disappears within about 10 seconds.

Two buttons in the window help with the connection:

- **Refresh devices** looks for all phones again at once, over USB and Wi-Fi. A phone you are playing on stays connected. The editor also looks by itself every few seconds.
- **Performance test** measures for about 15 seconds how fast the connection is and whether it stands still at times, and says whether that is enough for the chosen video. It is available while the game is not playing and stores nothing on the phone.

If two Unity editors are open, the one that connected first keeps the phone. The other one says which project uses it and gets the phone when that editor is closed, or at once with **Use the phone here**.

To close the app while the game plays, press back three times quickly. The phone shows a notice after the second press, and the game goes on in the editor. Going to the home screen instead pauses the game until you return or resume it in the editor.

Without a connected phone, Play works as usual: the view, the simulated device and the quality level stay as you left them. If the phone connects while the game is playing, the editor switches to it then.

To try it with a ready-made scene, import **Remote Demo** from this package's **Samples** in the Package Manager. The sample uses Unity UI (`com.unity.ugui`).

## What reaches the game

| Phone | In the game |
|---|---|
| Touch | `Touchscreen`, `EnhancedTouch` and UI through the Input System, with several fingers and pressure |
| Sensors | `Accelerometer`, `Gyroscope`, `BiasCorrectedGyroscope`, `GravitySensor`, `LinearAccelerationSensor`, `AttitudeSensor`, `MagneticFieldSensor`, `LightSensor`, `ProximitySensor`, `PressureSensor`, `HingeAngle`, `DeviceOrientationSensor`, `CompassSensor`. Sensors the phone does not have are missing, as in a build. They are on from the start; the game can turn them off with `InputSystem.DisableDevice`. In a real build it has to turn them on with `InputSystem.EnableDevice`. `samplingFrequency` sets how often the phone measures |
| Location | `LocationSensor`, once the game turns it on with `InputSystem.EnableDevice`. The phone then asks for permission. The location goes only to your editor |
| Keyboard | Opens when you tap a uGUI `InputField`, a `TMP_InputField` or a UI Toolkit `TextField` |
| Back button | The Escape key. Three quick presses close the app, and the game goes on in the editor |
| Leaving and returning to the app | The game pauses, and `OnApplicationFocus`, `OnApplicationPause` and `Application.focusChanged` are called |
| Screen | Resolution, `dpi`, `safeArea`, `cutouts` and `orientation` of `Screen` |
| Device details | Model, OS, memory, processor and whether there is GPS in `UnityEngine.Device.SystemInfo`; language and network type in `UnityEngine.Device.Application` |

If the game fixes its orientation with `Screen.orientation`, the phone follows. If the phone's rotation is locked, the screen stays as it would in a build. When Play ends, the editor's view, simulated device and quality level return to what they were.

## Settings

| Setting | Meaning |
|---|---|
| **Video** | Resolution, frame rate and bitrate of the picture: *Smooth*, *Balanced* (default), *Sharp*, *Ultra* or *Custom*. [See below](#choosing-video-settings). |
| **Show phone in** | *Device Simulator* (default), *Game View* (takes only the resolution) or *Do Not Change* |
| **Camera and corners** | Whether the Device Simulator shows the phone's camera and round corners over the game (default: on). Only in the editor's view; the game does not change. Round corners need Android 12 or newer. Some phones only tell the area around the camera, not its exact place; it is then drawn in the middle of that area |
| **Phones in the Device Simulator** | Every phone model that was connected stays in the Device Simulator's device list, for example as *SM-S948N (Mobile Remote)*. When a phone connects, an open Simulator selects it once; you can then choose another device. Choose the phone there to see your game with its resolution, safe area, camera and corners, also without the phone. Connecting the phone again updates it. Nothing is added to the project; **Remove** takes a phone off the list |
| **Play sound on** | *Phone* (default), *Phone And Computer* or *Computer*. Without a phone, the sound always comes from the PC. [See below](#sound) |
| **Phone sensors** | Whether to use the phone's sensors |
| **Pause with app** | Whether leaving the app pauses the game |
| **Android quality level** | Whether to play with the quality level Android builds start with. Applies from the next Play |

You can change settings while playing, and apart from the quality level they apply at once. The game and the connection keep running. A new resolution, frame rate or bitrate starts the video again, which pauses the picture for about 0.1–0.2 seconds.

Settings are stored for you on this PC. Your project's files are not changed.

## Sound

The phone plays everything the game's `AudioListener` hears, in stereo. Use the phone's volume buttons to set the volume. The editor's *Mute Audio* button silences only the PC.

- Sound is heard about 60 ms after Unity mixes it, which is about 35 ms after the matching picture (measured with a Galaxy S26 Ultra). Judge exact timing, as in rhythm games, with a real build.
- It is not compressed and uses about 1.5 Mbps. It has its own connection, so it does not slow down the picture or touches.
- If sound arrives late, the app keeps a slightly larger reserve. A short gap is possible at the first Play after you open the app.

## Choosing video settings

### Presets and Custom

The presets and *Custom* use the same video path. They differ in who chooses the values.

| | Presets | Custom |
|---|---|---|
| Resolution (short side) | *Smooth*, *Balanced*: 1080. *Sharp*, *Ultra*: the phone's own | **Resolution**: 720, 1080 or *Original* |
| Frame rate | *Smooth*, *Ultra*: 120. *Balanced*, *Sharp*: 60 | **Frame rate**: 30, 60 or 120 |
| Bitrate | Always automatic | **Bitrate (Mbps)**: 0 for automatic, or 4 to 150 |

These rules apply to both:

- The picture is never larger than the phone's own resolution and never has more frames than its display can show. On a 60 Hz phone, *Smooth* and *Ultra* send 60 fps.
- The bitrate is an upper limit. When the cable or the phone falls behind, it drops by itself and recovers later.
- The automatic limit is 24 Mbps for 1080 × 2340 at 60 fps. It grows with the number of pixels, and by about half when the frame rate doubles. It stays between 4 and 80 Mbps.

### Bandwidth and delay

| Preset | Encoded size | Frame rate | Limit | Used, busy scene | Used, simple scene | Delay |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |
| *Ultra* | 1440 × 3120 | 120 fps | 64.7 Mbps | 64.7 Mbps | < 5 Mbps | 25.3 ms |

The other combinations in *Custom*, with automatic bitrate and the busy scene:

| Short side | Frame rate | Limit | Used | Delay |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |

What changing only the bitrate does, at 1080 and 60 fps with the busy scene:

| Bitrate | Used | Delay |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0 (automatic: 24) | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*Delay* is the median from capturing a frame to the phone's display showing it, over the last 240 frames of each run. The phone was a Galaxy S26 Ultra (1440 × 3120, 120 Hz), the graphics card a GeForce RTX 4080 SUPER. The busy scene was 700 moving, turning cubes; the simple scene was the Remote Demo. Differences of 2–5 ms between runs are normal, because most of the delay is waiting for the display's next refresh.

### Over Wi-Fi (experimental)

Set it up once, with the cable connected. The phone needs Android 11 or newer.

1. Connect the phone and the PC to the same network.
2. In the window, turn on **Also use over Wi-Fi**.
3. If the window asks for it, turn on **Wireless debugging** on the phone. **Show developer options on the phone** takes you to the right place.
4. When the window says **Wi-Fi is ready**, unplug the cable.

From now on the editor finds this phone by itself, also after you restart the editor. Plug the cable in and it is used again. Other phones on the network are left alone.

The app automatically requests Android’s low-latency mode while streaming over Wi-Fi. No extra setup is needed. [Why Wi-Fi can still stutter](Documentation~/WifiLatency.md) shows the timing measurements and explains when to use a cable.

- **The phone is no longer found**: Android may turn wireless debugging off when the phone restarts or changes the network. Turn it on again; the editor does the rest.
- **The phone is never found**: company and guest networks often keep devices apart. Use the cable there.
- **Stop using Wi-Fi**: turn **Also use over Wi-Fi** off. Turn wireless debugging off as well when you no longer need it, and use it only on networks you trust.

If the window does not manage to connect, you can do it by hand. The addresses are shown on the phone under **Wireless debugging**; the one for `pair` appears after **Pair device with pairing code** and has a different port. `<Unity>` is the folder of your editor version.

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb pair 192.168.1.20:42000
.\adb connect 192.168.1.20:37000
```

| 1440 × 3120 at 120 fps | Cable | Wi-Fi |
|---|---|---|
| Delay, median | 22 ms | 27–28 ms |
| Delay that 1 in 20 frames exceeds | 30 ms | 43–53 ms |
| Frames shown | 119 fps | 92–111 fps |
| Sound delay | about 60 ms | about 75–95 ms |

Measured with the same phone and PC and the Remote Demo, over good 5 GHz Wi-Fi (802.11ac) with the PC wired to the router, in two runs of about 27 seconds each. Every 3 seconds or so, this network answered more slowly for 0.6–0.8 seconds. The picture then stuttered and lost some quality. Your network may do better or worse; a cable is always the smoother choice.

### Which one to choose

- Start with *Balanced*.
- Movement should look smoother, and the game reaches 120 fps: *Smooth*.
- You check small text or thin lines: *Sharp*.
- You want both, and the game reaches 120 fps at the phone's full resolution: *Ultra*.
- The picture stutters on a slow PC, hub or phone: *Custom* with 720 and 60 fps, or a lower bitrate.
- Fast scenes look blocky: *Custom* with a higher bitrate, such as 40 to 50. Very high values only add delay.

## Troubleshooting

**Environment** in the window lists what is wrong and offers a button where it can fix it.

| Problem | What to do |
|---|---|
| *Android tools not found* | Add Android Build Support to this editor in the Unity Hub |
| *Connect a phone by USB* does not go away | Check USB debugging, the cable (some only charge) and the phone's USB mode (file transfer) |
| *Allow USB debugging* | Confirm the message on the phone |
| A second phone is missing under **Phone** | Confirm the **Allow USB debugging** message on it. The window says when a phone waits for that |
| A phone does not appear | Press **Refresh devices**. If that does not help, unplug the cable and plug it in again |
| Installing fails with `INSTALL_FAILED_UPDATE_INCOMPATIBLE` | A copy of the app with a different signature is installed. Remove Mobile Remote for Unity from the phone and install again |
| The picture stops and the phone says that another tab covers the game | Bring the Simulator or Game tab to the front. Unity does not draw a covered tab |
| The picture stutters | Check the phone's power saving and refresh rate, and the game's own fps. If only *Sharp* or *Ultra* stutters, use *Balanced* |
| You are not sure whether the cable or the Wi-Fi is the problem | Stop the game and press **Performance test** |
| No sound on the phone | Turn up the phone's media volume and check **Play sound on**. Sound from FMOD Studio and Wwise stays on the PC (see below) |
| No sound on the PC | The phone plays it. Set **Play sound on** to *Phone And Computer* or *Computer* |
| Touches do nothing | Check whether the game uses `Input.touches` (see below) |

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
## Temporary workaround for a Unity bug

While the game plays on a phone and another tab covers the Simulator or Game tab, this package slows the game to about 60 fps. It is a temporary protection against a bug in the Unity editor itself.

- **The bug**: on Direct3D 12, when another tab covers the playing game, Unity runs it without a frame rate limit, and the editor's memory grows by about 2 GB per second. In a real project it reached about 50 GB in a little over a minute.
- **Not caused by this package**: it also happens in an empty project without it. Measured with Unity 6000.7.1f1 on Windows 11 and a GeForce RTX 4080 SUPER. Direct3D 11 did not show it.
- **Unity's side**: as of January 1, 2027, we found no entry for this bug in Unity's issue tracker. A [similar one](https://issuetracker.unity.com/issues/6527/memory-leak-when-dispatching-compute-shaders-and-no-camera-is-rendering) that needs compute shaders is closed as *Won't Fix*.
- **What you notice**: nothing while the game's tab is visible. Without a connected phone, this package does not step in, so avoid covering a playing game for long.

This protection and this section will be removed when Unity has fixed the bug. The [measurements and a test project](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/tree/main/Docs/UnityBug-CoveredGameView) are in the repository.

## Not supported

- iPhones and the macOS and Linux editors
- Several phones at once. If more than one is connected, only one is used
- The old `Input.touches` and `Input.GetTouch`
- Keyboards that code opens with `TouchScreenKeyboard.Open`, and `TouchScreenKeyboard.area` and `visible`
- Vibration, camera and microphone
- The old `Input.location`, `Input.compass`, `Input.gyro` and `Input.acceleration`
- The S Pen and other pens as a `Pen`. They work as touch
- Sound that does not pass Unity's `AudioListener`: FMOD Studio, Wwise, and an `AudioSource` with *Bypass Listener Effects* and no mixer group. The PC plays it instead
- Device details read from `UnityEngine.SystemInfo` and `UnityEngine.Application`. Those describe the PC; the classes of the same name in `UnityEngine.Device` describe the phone

The game runs on the PC. **Check performance, heat and memory use with a real build on the phone.**

Not tested yet: the editor on Direct3D 11, graphics cards from makers other than NVIDIA, a phone call during play, and the keyboard and back button on Android 12 or older.

## Security

The editor accepts connections only on the PC's own address (127.0.0.1), and the phone reaches it only through USB or wireless debugging. The app does not have the internet permission. The editor installs a downloaded app only if it matches the checksum in this package.

## License

[Apache License 2.0](LICENSE.md). If you redistribute this project or a modified version, keep the copyright notices and include the contents of the [NOTICE](NOTICE.md) file. Games you make with it contain none of its code and need no notice.
