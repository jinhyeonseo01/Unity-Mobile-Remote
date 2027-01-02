# Protocol

Protocol number **1**, lowest supported number **1**.

It is defined in three places that always change together: the package's `Core/Editor/Protocol`, the app's `Protocol.kt` and `Messages.kt`, and this document. Tests on both sides check the code that really sends and reads against the same example bytes (`ProtocolTests.cs`, `ProtocolTest.kt`).

## Connection

The editor listens on a free TCP port of 127.0.0.1. adb connects the phone's Unix socket `localabstract:com.clerin.unity.remote` to that port (`adb reverse`). The phone's side does not use TCP because delayed ACKs held up some frames by 40 ms.

The app connects two or three times.

1. **Control socket** (role 0): input and state. Connects first.
2. **Video socket** (role 1): only video and the answers to it. It must send the same `clientId` as the control socket. Without a matching control socket, the editor closes it.
3. **Sound socket** (role 2): only sound and the answers to it. Connected only while the sound flag in `STATE` is on. The same `clientId` rule applies as for video.

When a new control socket connects, the editor closes the earlier one.

| Time limit | Value |
|---|---|
| Greeting | 3 s (both sides) |
| `PING` from editor to app | every 0.25 s |
| Editor drops an app that does not answer | 3 s |
| App drops a silent editor | 15 s (long, because the editor may be stopped at a breakpoint) |
| App retries | control 0.4 s, video and sound 0.2 s |

## Message format

```
[u16 type][u32 content length][content]
```

- All numbers are little-endian.
- `str` is `[u16 number of bytes][UTF-8]`.
- The content of a message from the app is at most 64 KiB, from the editor at most 16 MiB. Anything larger ends the connection. Text of input fields is cut at 32 KiB.
- Times are in microseconds on **the sender's clock**: `System.nanoTime` in the app, `QueryPerformanceCounter` in the editor.

## Compatibility rules

- Skip messages of an unknown type.
- Add fields only at the end. The receiver ignores remaining bytes. Before reading a new field, check how much is left (for example the standstill time in `PING`).
- The formats of `HELLO` and `HELLO_ACK` never change. Even different versions must be able to show why they do not work together.
- Raise the protocol number only for a change that these rules cannot handle. The two sides connect if their ranges [lowest, current] overlap. The versions of the package and the app play no part in that decision.

## Greeting

Every socket begins with this.

**HELLO (1)** app → editor

| Type | Field |
|---|---|
| u32 | `0x54524D43` |
| u16 | Protocol number |
| u16 | Lowest supported number |
| u8 | Role: 0 control, 1 video, 2 sound. Only from another editor: 3 asks who is there, 4 takes the phone |
| u64 | `clientId`, random for each start of the app |
| str | App version |

**HELLO_ACK (2)** editor → app

| Type | Field |
|---|---|
| u32 | `0x54524D43` |
| u16 | Protocol number |
| u16 | Lowest supported number |
| u8 | Result: 0 fine, 1 app too old, 2 package too old, 3 no control socket (reserved, not sent at present) |
| str | Package version |
| str | Project name |

If the result is not 0, the editor closes the socket.

Two editors on the same PC greet each other with the same messages, as only one of them can have the phone's tunnel. The one that finds the tunnel leading elsewhere sends role 3 to that port. An answer means that another editor has the phone, and its project name is shown to the user. Role 4 tells the other editor that the tunnel leads here now, so that it ends its connection to the app. Both sockets end after the answer.

## Control socket: app → editor

After connecting, the app first sends `DEVICE_INFO`, `ENVIRONMENT` and `LOCATION`, and sends them again whenever a value changes.

**DEVICE_INFO (10)**, for the way the phone is being held

| Type | Field |
|---|---|
| i32 × 2 | Width, height (pixels) |
| f32 | DPI |
| f32 | The display's highest refresh rate |
| u8 | Orientation: 0 portrait, 1 landscape left, 2 upside down, 3 landscape right |
| i32 × 4 | Margins that avoid the cutouts: left, top, right, bottom |
| u8 | Number of cutouts, then for each i32 × 4: left, top, right, bottom coordinates |
| str × 3 | Manufacturer, model, OS |
| i32 | Memory (MB) |
| str × 2 | GPU (empty at present), decoder name |
| u8 | Whether the decoder has low latency |
| f32 | The fps the decoder guarantees at this resolution, 0 if not supported |
| u32 | A bit for each sensor number the phone has. Apps before 0.9.3 do not send it and have 0 to 7 |
| i32 × 2 | Number of processor cores, and the highest frequency of any of them (MHz). Apps before 0.9.6 do not send this field and the ones below |
| str × 3 | Kind of processor in Unity's words, its model, its manufacturer. The last two are empty before Android 12 |
| i32 | Radius of the display's corners (pixels), -1 if unknown, as before Android 12 |
| u8 | Number of cutout outlines, then for each u8 number of points and f32 × 2 per point: x, y in the same pixels as the cutouts. None before Android 12 |

**TOUCH (11)**

| Type | Field |
|---|---|
| i64 | Time of the touch |
| u8 | Number of fingers, then for each the fields below |
| u8 | Finger number |
| u8 | Phase: 1 began, 2 moved, 3 ended, 4 canceled |
| f32 × 2 | Position. The video's top left is (0, 0), its bottom right (1, 1) |
| f32 | Pressure |
| f32 | Radius, as a fraction of the video's width |

**SENSOR (12)**: u8 sensor number, i64 time, f32 × 4 values. The app converts units and directions to Unity's before sending.

| Number | Sensor | Values |
|---|---|---|
| 0 | Accelerometer | x, y, z (g) |
| 1 | Gyroscope | x, y, z (rad/s) |
| 2 | Gravity | x, y, z (g) |
| 3 | Linear acceleration | x, y, z (g) |
| 4 | Attitude | quaternion x, y, z, w |
| 5 | Magnetic field | x, y, z (µT) |
| 6 | Light | lx |
| 7 | Proximity | cm |
| 8 | Air pressure | hPa |
| 9 | Hinge angle | degrees |
| 10 | Device orientation | the number of Unity's `DeviceOrientation`. Sent when it changes. "Flat" begins where Android's `OrientationEventListener` says so |
| 11 | Compass | magnetic heading, true heading, accuracy (degrees, negative if unreliable), 0, then three more f32: the magnetic field x, y, z (µT). Headings are those of the top of the screen |
| 12 | Location | sent as `LOCATION`, not as `SENSOR` |

**Others**

| Type | Content |
|---|---|
| KEY (13) | u8 key: 1 Back. On three quick presses, the third is not sent and closes the app instead |
| PONG (14) | i64 time received in `PING`, i64 the app's time |
| TEXT (15) | u32 field number, u32 revision number, u8 state (0 typing, 1 done, 2 closed), i32 cursor position, str the whole text |
| APP_STATE (16) | u8: 1 when the user leaves the app. Connecting again counts as returning. Not sent when Back closes the app, so the game does not pause |
| ENVIRONMENT (17) | str language tag, u8 network (0 none, 1 mobile data, 2 local network), u8 battery saver, f32 current refresh rate |
| LOCATION (18) | u8 status (the numbers of Unity's `LocationServiceStatus`), u8 whether location services are on, i64 time in ms since 1970, f32 × 5: latitude, longitude, altitude, horizontal and vertical accuracy (m) |

## Control socket: editor → app

| Type | Content |
|---|---|
| PING (40) | i64 the editor's time, u32 how long the main thread has been standing still (ms) |
| STATE (41) | u8 play state (0 editing, 1 playing, 2 paused), u8 allowed orientations, u8 flags, str project name, str video error |
| SENSOR_REQUEST (42) | u32, a bit for each sensor number to turn on. f32 × 2: accuracy and least distance for the location (m). Then for each bit that is set, in order, f32 samples per second. Editors before 0.9.3 send only the bits, which means 100 |
| KEYBOARD (43) | See the table below |

- **Allowed orientations**: 1 portrait, 2 upside down, 4 landscape left, 8 landscape right.
- **Flags**: 1 do not draw beside the cutouts, 2 the video has stopped because another tab covers the game, 4 connect the sound socket, 8 turn the screen even if the user locked the rotation, 16 the editor is using wireless adb.

The app uses bit 16 to request low-latency Wi-Fi during foreground video playback. A phone can be on Wi-Fi while the tunnel uses USB, so the phone's network type cannot tell the two apart. Older editors leave the bit clear and older apps ignore it.

**KEYBOARD (43)**: if the keyboard is not to be shown, nothing after the field number is sent.

| Type | Field |
|---|---|
| u8 | Whether to show it |
| u32 | Field number. Goes up each time the focus changes |
| u32 | Last revision number received. It lets the app tell text changed by the game from text that arrives late |
| u8 | `TouchScreenKeyboardType` |
| u8 | Flags: 1 multiple lines, 2 password |
| i32 | Character limit, 0 for none |
| str × 2 | Text, placeholder |

## Video socket

Editor → app

| Type | Content |
|---|---|
| VIDEO_CONFIG (50) | i32 width, i32 height, u8 codec (0 H.264). Sent whenever the size or settings change; the next frame is a key frame |
| VIDEO_FRAME (51) | u64 frame number, i64 capture time, u8 whether it is a key frame, the rest is H.264 Annex B |

App → editor

| Type | Content |
|---|---|
| VIDEO_RECEIVED (20) | u64 frame number, i64 time received. Sent at once, as flow control waits for it |
| VIDEO_SHOWN (21) | u64 frame number, i64 time decoded, i64 target presentation time. The app schedules the frame without measuring physical display time. Skipped frames send no report |
| VIDEO_NEED_KEY_FRAME (22) | No content |

The editor captures no new frame while 2 frames (over USB) or 60 ms worth of frames (over wireless adb) are unanswered. A frame without an answer for 1 second counts as lost.

## Sound socket

Editor → app

| Type | Content |
|---|---|
| SOUND (60) | i64 time the first sample was made, i32 samples per second, the rest is 16-bit stereo samples (left, then right) |

One block is sent each time Unity produces sound: 1024 samples with the default settings, about 21 ms. A message does not depend on the ones before or after it, so there is no separate configuration message.

App → editor

| Type | Content |
|---|---|
| SOUND_PLAYED (30) | i64 time a certain sample was made (editor's clock), i64 time that sample leaves the speaker (app's clock), u32 how often the sound has run out on this connection. About once a second |
