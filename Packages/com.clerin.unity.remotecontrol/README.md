# Clerin Unity Remote Control

**English** · [한국어](Documentation~/README.ko.md) · [日本語](Documentation~/README.ja.md) · [简体中文](Documentation~/README.zh-CN.md)

See and control the game playing in your Unity editor on an Android phone. Test it as if it were running on the phone, without making a build.

- The picture travels over USB as hardware-encoded H.264. From capture to the phone's display it takes about 20–30 ms ([measured](#choosing-video-settings) with a Galaxy S26 Ultra and an RTX 4080 SUPER).
- Touches, sensors, the keyboard and the back button reach the game.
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
   https://github.com/jinhyeonseo01/UnityAndroidIOSRemote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## Prepare the phone (once)

1. In **Settings > About phone > Software information**, tap **Build number** seven times to turn on the developer options.
2. In **Settings > Developer options**, turn on **USB debugging**.
3. Connect the phone to the PC by USB and confirm the **Allow USB debugging** message on the phone.

Menu names differ a little between manufacturers.

## Start

1. In Unity, open **Window > Unity Remote**. The window always shows the next thing to do.
2. Press **Install app**. The app is installed and opens on the phone.
3. Press **Play**. The game appears on the phone.

The app (about 0.7 MB) is downloaded from this repository's GitHub releases the first time, so the PC needs an internet connection then. When a newer app is available, the window offers **Update app**.

From then on, just open the app on the phone and press Play. If you unplug the cable and plug it in again, the phone reconnects by itself.

Without a connected phone, Play works as usual: the view, the simulated device and the quality level stay as you left them. If the phone connects while the game is playing, the editor switches to it then.

To try it with a ready-made scene, import **Remote Demo** from this package's **Samples** in the Package Manager. The sample uses Unity UI (`com.unity.ugui`).

## What reaches the game

| Phone | In the game |
|---|---|
| Touch | `Touchscreen`, `EnhancedTouch` and UI through the Input System, with several fingers and pressure |
| Sensors | `Accelerometer`, `Gyroscope`, `GravitySensor`, `LinearAccelerationSensor`, `AttitudeSensor`, `MagneticFieldSensor`, `LightSensor`, `ProximitySensor`. Only those the game turns on with `InputSystem.EnableDevice` are sent |
| Keyboard | Opens when you tap a uGUI `InputField`, a `TMP_InputField` or a UI Toolkit `TextField` |
| Back button | The Escape key |
| Leaving and returning to the app | The game pauses, and `OnApplicationFocus` and `OnApplicationPause` are called |
| Screen | Resolution, `dpi`, `safeArea`, `cutouts` and `orientation` of `Screen` |
| Device details | Model, OS and memory in `UnityEngine.Device.SystemInfo`; language and network type in `UnityEngine.Device.Application` |

If the game fixes its orientation with `Screen.orientation`, the phone follows. When Play ends, the editor's view, simulated device and quality level return to what they were.

## Settings

| Setting | Meaning |
|---|---|
| **Video** | Resolution, frame rate and bitrate of the picture: *Smooth*, *Balanced* (default), *Sharp* or *Custom*. [See below](#choosing-video-settings). |
| **Show phone in** | *Device Simulator* (default), *Game View* (takes only the resolution) or *Do Not Change* |
| **Phone sensors** | Whether to use the phone's sensors |
| **Pause with app** | Whether leaving the app pauses the game |
| **Android quality level** | Whether to play with the quality level Android builds start with. Applies from the next Play |

You can change settings while playing, and apart from the quality level they apply at once. The game and the connection keep running. A new resolution, frame rate or bitrate starts the video again, which pauses the picture for about 0.1–0.2 seconds.

Settings are stored for you on this PC. Your project's files are not changed.

## Choosing video settings

### Presets and Custom

The presets and *Custom* use the same video path. They differ in who chooses the values.

| | Presets | Custom |
|---|---|---|
| Resolution (short side) | *Smooth*, *Balanced*: 1080. *Sharp*: the phone's own | **Resolution**: 720, 1080 or *Original* |
| Frame rate | *Smooth*: 120. *Balanced*, *Sharp*: 60 | **Frame rate**: 30, 60 or 120 |
| Bitrate | Always automatic | **Bitrate (Mbps)**: 0 for automatic, or 4 to 150 |

These rules apply to both:

- The picture is never larger than the phone's own resolution and never has more frames than its display can show. On a 60 Hz phone, *Smooth* sends 60 fps.
- The bitrate is an upper limit. When the cable or the phone falls behind, it drops by itself and recovers later.
- The automatic limit is 24 Mbps for 1080 × 2340 at 60 fps. It grows with the number of pixels, and by about half when the frame rate doubles. It stays between 4 and 80 Mbps.

### Bandwidth and delay

| Preset | Encoded size | Frame rate | Limit | Used, busy scene | Used, simple scene | Delay |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |

The other combinations in *Custom*, with automatic bitrate and the busy scene:

| Short side | Frame rate | Limit | Used | Delay |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |
| 1440 | 120 fps | 64.7 Mbps | 64.7 Mbps | 25.3 ms |

What changing only the bitrate does, at 1080 and 60 fps with the busy scene:

| Bitrate | Used | Delay |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0 (automatic: 24) | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*Delay* is the median from capturing a frame to the phone's display showing it, over the last 240 frames of each run. The phone was a Galaxy S26 Ultra (1440 × 3120, 120 Hz), the graphics card a GeForce RTX 4080 SUPER. The busy scene was 700 moving, turning cubes; the simple scene was the Remote Demo. Differences of 2–5 ms between runs are normal, because most of the delay is waiting for the display's next refresh.

### Which one to choose

- Start with *Balanced*.
- Movement should look smoother, and the game reaches 120 fps: *Smooth*.
- You check small text or thin lines: *Sharp*.
- The picture stutters on a slow PC, hub or phone: *Custom* with 720 and 60 fps, or a lower bitrate.
- Fast scenes look blocky: *Custom* with a higher bitrate, such as 40 to 50. Very high values only add delay.

## Troubleshooting

**Environment** in the window lists what is wrong and offers a button where it can fix it.

| Problem | What to do |
|---|---|
| *Android tools not found* | Add Android Build Support to this editor in the Unity Hub |
| *Connect a phone by USB* does not go away | Check USB debugging, the cable (some only charge) and the phone's USB mode (file transfer) |
| *Allow USB debugging* | Confirm the message on the phone |
| Installing fails with `INSTALL_FAILED_UPDATE_INCOMPATIBLE` | A copy of the app with a different signature is installed. Remove Unity Remote from the phone and install again |
| The picture stops and the phone says that another tab covers the game | Bring the Simulator or Game tab to the front. Unity does not draw a covered tab |
| The picture stutters | Check the phone's power saving and refresh rate, and the game's own fps. If only *Sharp* stutters, use *Balanced* |
| Touches do nothing | Check whether the game uses `Input.touches` (see below) |

## Not supported

- iPhones, the macOS and Linux editors, Wi-Fi and sound
- Several phones at once. If more than one is connected, only one is used
- The old `Input.touches` and `Input.GetTouch`
- Keyboards that code opens with `TouchScreenKeyboard.Open`, and `TouchScreenKeyboard.area` and `visible`
- Vibration, camera, microphone and GPS
- Device details read from `UnityEngine.SystemInfo` and `UnityEngine.Application`. Those describe the PC; the classes of the same name in `UnityEngine.Device` describe the phone

The game runs on the PC. **Check performance, heat and memory use with a real build on the phone.**

Not tested yet: the editor on Direct3D 11, graphics cards from makers other than NVIDIA, and the keyboard and back button on Android 12 or older.

## Security

The editor accepts connections only on the PC's own address (127.0.0.1), and the phone reaches it only through USB debugging. The app does not have the internet permission. The editor installs a downloaded app only if it matches the checksum in this package.
