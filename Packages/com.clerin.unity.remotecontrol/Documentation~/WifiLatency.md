# Why Wi-Fi can still stutter

If the picture on your phone briefly falls behind every few seconds while the Unity editor stays smooth, try the same scene over USB. For a quick comparison, stop Play mode and run **Performance test** once on each connection. Use USB when consistent frame timing matters.

On one Samsung phone, **330 of 333 video frames that took over 20 ms to arrive** lined up with requests in Samsung's Wi-Fi power management log. Even a small ping from the phone to the router slowed down. This makes power management on the wireless link the leading explanation on this device. The evidence does not establish the exact cause or tell us how often other phones experience it.

## What the app does automatically

With both the editor package and phone app updated, the editor tells the app which connection carries the video. The app requests [Android's low-latency Wi-Fi mode](https://source.android.com/docs/core/connect/wifi-low-latency) while the game is playing over Wi-Fi and the app is in the foreground. You do not need to change any power settings. The request can increase power use, so the app releases it when you pause, hide the game view, leave the app, stop streaming or switch to USB.

Android and the device decide how to handle the request. We verified on the phone that the mode activated during wireless playback, switched off on pause, came back on resume and switched off again on USB. The cable stayed connected while we changed the route in the editor.

An earlier editor bug could leave the stream on wireless Android Debug Bridge (ADB) after USB reconnected. The editor now checks which connection owns the tunnel, even if the port stays the same. The measurements below used a deliberate Wi-Fi connection after that fix and before the app added the low-latency request.

## Where the time went

We connected a Samsung SM-S948N running Android 17 to a 5 GHz Wi-Fi network (802.11ac) and the PC to the same router over Ethernet. We streamed at 1080 × 2340 with a target of 120 fps for 40 seconds. Delivery time runs from the end of encoding on the PC to receipt on the phone.

![Video delivery peaks repeatedly exceed 30 ms during the eight shaded intervals in Samsung's Wi-Fi log.](WifiLatency.svg)

Samsung's log showed requests for scheduled power management (PM) lasting about one second, often three seconds apart. Some cycles had no request. The last interval continued past the end of the recording.

| Video measurement | During PM requests | Outside PM requests |
|---|---:|---:|
| Frame reports | 695 | 3,901 |
| Median delivery time | 18.48 ms | 1.87 ms |
| 95th percentile delivery time | 37.17 ms | 5.73 ms |
| Deliveries over 20 ms | 330 | 3 |
| Median time from capture to scheduled presentation | 44.33 ms | 27.29 ms |

At 120 fps a new frame is due every 8.33 ms. A burst of late arrivals can leave several frames competing for the same display refresh. The phone reported 4,596 frames with 4,257 distinct presentation targets. These are times the app scheduled, so the counts cannot tell us exactly how many frames reached the screen. The stream also reached its minimum target bitrate of 3 Mbps during all eight intervals. Lowering the bitrate alone did not prevent the spikes.

### How we matched the clocks

We measured a clock offset of about 70 ms over USB. After correcting for it, we matched each frame's scheduled presentation time to the interval between `Setup requested 8192 40960` and `Teardown requested` in the `ScheduledPmControl history` section of `dumpsys sem_wifi`. These boundaries are approximate. Excluding 150 ms on either side of every boundary still left 237 deliveries over 20 ms inside the intervals and none outside.

## Does wireless ADB explain the delay?

We sent video over USB and measured four round trips simultaneously for 32 seconds. The ADB probes echoed 32 bytes. The table includes successful replies only.

| Path | Median | 95th percentile |
|---|---:|---:|
| PC to router, wired ping | 0.46 ms | 0.62 ms |
| PC to phone, USB ADB | 0.75 ms | 1.49 ms |
| PC to phone, wireless ADB | 4.26 ms | 33.02 ms |
| PC to phone, Wi-Fi ping | 2.67 ms | 31.82 ms |

We grouped probes by their start time in 100 ms intervals. In all 85 intervals where a phone ping took over 20 ms, a wireless ADB round trip also took over 20 ms. A separate test took both the PC and ADB out of the path. The phone pinged the router directly 200 times. All 30 replies over 20 ms fell within PM intervals. ADB may add overhead, but the spikes also occurred without it.

## How much did low-latency mode help?

We used a separate foreground test app to switch Android's [low-latency Wi-Fi lock](https://developer.android.com/reference/android/net/wifi/WifiManager#WIFI_MODE_FULL_LOW_LATENCY) on and off. Android's lock manager confirmed each change. We measured 32-byte wireless ADB round trips for 32 seconds per run.

| Wi-Fi lock | Run 1, 95th percentile | Run 2, 95th percentile |
|---|---:|---:|
| Off | 33.79 ms | 35.04 ms |
| On | 32.84 ms | 35.22 ms |

The request alone did not consistently reduce the slowest round trips on this phone. This probe tested the Android mode in isolation. We have yet to measure its effect on full video playback in the updated app.

To confirm the cause, we would need to repeat the same stream with Samsung's scheduled PM requests disabled and verify that they disappear from the log. We left the phone and router settings unchanged.

[Back to Wi-Fi setup](../README.md#over-wi-fi-experimental)
