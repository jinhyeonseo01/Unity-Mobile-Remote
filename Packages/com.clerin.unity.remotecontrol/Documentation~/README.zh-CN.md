# Mobile Remote for Unity

[English](../README.md) · [한국어](README.ko.md) · [日本語](README.ja.md) · **简体中文**

在 Android 手机上查看并操作 Unity 编辑器中正在运行的游戏。无需打包，就能像在手机上运行一样进行测试。

- 画面以硬件编码的 H.264 视频通过 USB 传输。从捕获到手机显示约 20–30 ms（使用 Galaxy S26 Ultra 和 RTX 4080 SUPER [实测](#选择视频设置)）。
- 触摸、传感器、键盘和返回键都会传给游戏。
- 游戏声音在手机上播放，从 Unity 混音到发声约 60 ms。
- Device Simulator 会采用手机的分辨率、安全区域、方向和语言。旋转手机，游戏也会随之旋转。
- 只在编辑器中工作，不会向游戏构建中添加任何内容。

## 要求

| | |
|---|---|
| 电脑 | Windows，以及带有硬件 H.264 编码器的显卡 |
| Unity | 6000.7 或更高版本，使用 Direct3D 11 或 12 运行，并已安装 **Android Build Support** |
| 项目 | 使用 Input System（Player 设置中的 Active Input Handling 为 *Input System Package* 或 *Both*） |
| 手机 | Android 8.0 或更高版本，以及可传输数据的 USB 线 |

## 安装

1. 打开 **Window > Package Management > Package Manager**。
2. 选择 **+ > Install package from git URL**，输入以下地址。电脑上必须已安装 Git。

   ```
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## 准备手机（只需一次）

1. 在 **设置 > 关于手机 > 软件信息** 中，连续点击 **编译编号** 七次，打开开发者选项。
2. 在 **设置 > 开发者选项** 中，打开 **USB 调试**。
3. 用 USB 将手机连接到电脑，并在手机上确认 **允许 USB 调试** 的提示。

不同厂商的菜单名称略有不同。

## 开始使用

1. 在 Unity 中打开 **Window > Mobile Remote**。窗口始终会显示下一步该做什么。
2. 点击 **Install app**。应用会安装到手机上并自动打开。
3. 按下 **Play**。游戏就会出现在手机上。

**Install app** 会从本仓库的 [GitHub Releases](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest) 下载最新的应用（约 0.7 MB），届时电脑需要联网。当窗口打开且已连接装有应用的手机时，编辑器最多每小时检查一次新版本，如有新版则显示 **Update app**。应用界面跟随手机语言，支持英语、韩语、日语和简体中文；其他语言则显示英文。

以后只需在手机上打开应用，再按 Play 即可。拔掉数据线后重新插上，手机会自动重新连接。

有多部手机时，请在窗口的 **Phone** 中选择；只有存在多个选项时才会显示该列表。编辑器会记住所选的手机，运行游戏时再连接其他手机，也不会更换正在使用的手机。同时通过数据线和 [Wi-Fi](#通过-wi-fi-使用试验性) 连接的手机只显示一次：优先使用数据线，拔掉后自动切换到 Wi-Fi。列表只显示有响应的手机，因此离开 Wi-Fi 的手机会在约 10 秒内消失。

窗口中有两个与连接有关的按钮：

- **Refresh devices**：立即通过 USB 和 Wi-Fi 重新查找所有手机。正在运行游戏的手机会保持连接。即使不按，编辑器也会每隔几秒自动查找。
- **Performance test**：用约 15 秒测量连接速度以及是否会中途停顿，并告诉您是否足以满足所选的视频设置。在游戏未运行时可用，不会在手机上保存任何内容。

如果同时打开两个 Unity 编辑器，先连接的编辑器会继续使用手机。另一个编辑器的窗口会显示哪个项目正在使用手机；关闭那个编辑器后会自动接管，按 **Use the phone here** 则立即切换过来。

要在游玩过程中关闭应用，请快速按三次返回键。按第二次后手机会显示提示；应用关闭后，游戏会在编辑器中继续运行。如果只是回到主屏幕，游戏会暂停，直到你返回应用或在编辑器中继续运行。

没有连接手机时，Play 的行为与平常一样：视图、模拟设备和质量等级都保持原样。如果在游戏运行过程中连接手机，编辑器会在那时切换为与手机一致。

想用现成的场景试用，可以在 Package Manager 中从本包的 **Samples** 导入 **Remote Demo**。该示例使用 Unity UI（`com.unity.ugui`）。

## 传给游戏的内容

| 手机 | 游戏中 |
|---|---|
| 触摸 | Input System 的 `Touchscreen`、`EnhancedTouch` 和 UI，支持多指和压力 |
| 传感器 | `Accelerometer`、`Gyroscope`、`BiasCorrectedGyroscope`、`GravitySensor`、`LinearAccelerationSensor`、`AttitudeSensor`、`MagneticFieldSensor`、`LightSensor`、`ProximitySensor`、`PressureSensor`、`HingeAngle`、`DeviceOrientationSensor`、`CompassSensor`。手机没有的传感器与构建中一样不存在。默认全部开启，游戏可以用 `InputSystem.DisableDevice` 关闭。在实际构建中，游戏需要用 `InputSystem.EnableDevice` 开启。测量频率由 `samplingFrequency` 决定 |
| 位置 | `LocationSensor`。游戏用 `InputSystem.EnableDevice` 开启后，手机会请求权限。位置只发送到你的编辑器 |
| 键盘 | 点击 uGUI 的 `InputField`、`TMP_InputField` 或 UI Toolkit 的 `TextField` 时打开 |
| 返回键 | Escape 键。快速按三次会关闭应用，游戏在编辑器中继续运行 |
| 离开和返回应用 | 游戏暂停，并调用 `OnApplicationFocus`、`OnApplicationPause` 和 `Application.focusChanged` |
| 屏幕 | `Screen` 的分辨率、`dpi`、`safeArea`、`cutouts` 和 `orientation` |
| 设备信息 | `UnityEngine.Device.SystemInfo` 中的型号、操作系统、内存、处理器以及是否支持 GPS；`UnityEngine.Device.Application` 中的语言和网络类型 |

如果游戏用 `Screen.orientation` 固定了方向，手机也会跟随。如果手机锁定了屏幕旋转，画面会像在构建中一样不旋转。Play 结束后，编辑器的视图、模拟设备和质量等级会恢复原样。

## 设置

| 设置 | 含义 |
|---|---|
| **Video** | 画面的分辨率、帧率和码率：*Smooth*、*Balanced*（默认）、*Sharp*、*Ultra* 或 *Custom*。[见下文](#选择视频设置) |
| **Show phone in** | *Device Simulator*（默认）、*Game View*（只采用分辨率）或 *Do Not Change*（不更改） |
| **Camera and corners** | 是否在 Device Simulator 中显示手机的摄像头和圆角（默认开启）。只改变编辑器中的显示，不影响游戏。圆角需要 Android 12 或更高版本。有些手机只提供摄像头周围的区域而不提供准确位置，此时画在该区域的中央 |
| **Phones in the Device Simulator** | 连接过的手机会按型号各保留一个在 Device Simulator 的设备列表中（例如 *SM-S948N (Mobile Remote)*）。手机连接时，已打开的 Simulator 会自动选择它一次，之后可以改选其他设备。在列表中选择它，即使没有连接手机，也能以它的分辨率、安全区域、摄像头和圆角查看游戏。再次连接手机时会更新为最新的值。不会向项目添加任何内容；点击 **Remove** 可将其从列表中移除 |
| **Play sound on** | 声音播放位置：*Phone*（默认）、*Phone And Computer*（两者）或 *Computer*。没有手机时始终由电脑播放。[见下文](#声音) |
| **Phone sensors** | 是否使用手机的传感器 |
| **Pause with app** | 离开应用时是否暂停游戏 |
| **Android quality level** | 是否使用 Android 构建启动时的质量等级。从下一次 Play 起生效 |

游玩过程中也可以更改设置，除质量等级外都会立即生效。游戏和连接会继续保持。更改分辨率、帧率或码率会重新开始视频，因此画面会停顿约 0.1–0.2 秒。

设置按用户保存在这台电脑上，不会更改项目文件。

## 声音

手机会以立体声播放游戏的 `AudioListener` 听到的所有声音。用手机的音量键调节音量。编辑器的 *Mute Audio* 按钮只会让电脑静音。

- 从 Unity 混音到发声约 60 ms，比对应的画面晚约 35 ms（使用 Galaxy S26 Ultra 测得）。如果像节奏游戏那样需要精确的时机，请用真实构建来判断。
- 声音不压缩，约占用 1.5 Mbps。它使用单独的连接，不会拖慢画面或触摸。
- 声音到达较晚时，应用会略微增加缓冲。打开应用后的第一次 Play 可能会出现短暂的断音。

## 选择视频设置

### 预设与 Custom 的区别

预设和 *Custom* 以同样的方式传输视频，区别只在于由谁来决定数值。

| | 预设 | Custom |
|---|---|---|
| 分辨率（短边） | *Smooth*、*Balanced*：1080。*Sharp*、*Ultra*：手机原生分辨率 | **Resolution**：720、1080 或 *Original* |
| 帧率 | *Smooth*、*Ultra*：120。*Balanced*、*Sharp*：60 | **Frame rate**：30、60 或 120 |
| 码率 | 始终自动 | **Bitrate (Mbps)**：0 为自动，或 4–150 |

以下规则对两者都适用：

- 画面不会超过手机的原生分辨率，帧数也不会超过屏幕所能显示的数量。在 60 Hz 的手机上，*Smooth* 和 *Ultra* 也以 60 fps 发送。
- 码率是上限。数据线或手机跟不上时会自动降低，之后再恢复。
- 自动上限在 1080 × 2340、60 fps 时为 24 Mbps。它随像素数成比例增加，帧率翻倍时约增加一半，范围为 4–80 Mbps。

### 带宽与延迟

| 预设 | 视频尺寸 | 帧率 | 上限 | 实际占用（复杂场景） | 实际占用（简单场景） | 延迟 |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |
| *Ultra* | 1440 × 3120 | 120 fps | 64.7 Mbps | 64.7 Mbps | < 5 Mbps | 25.3 ms |

*Custom* 的其他组合，码率为自动，使用复杂场景：

| 短边 | 帧率 | 上限 | 实际占用 | 延迟 |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |

在 1080、60 fps 的复杂场景中，只改变码率的结果：

| 码率 | 实际占用 | 延迟 |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0（自动：24） | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*延迟*是从捕获一帧到手机屏幕显示该帧的时间，取每次测量最后 240 帧的中位数。手机为 Galaxy S26 Ultra（1440 × 3120，120 Hz），显卡为 GeForce RTX 4080 SUPER。复杂场景是 700 个边移动边旋转的方块，简单场景是 Remote Demo。延迟大部分用在等待屏幕的下一次刷新，因此每次测量相差 2–5 ms 属于正常。

### 通过 Wi-Fi 使用（试验性）

只需在连接数据线时设置一次。需要 Android 11 或更高版本。

1. 将手机和电脑连接到同一网络。
2. 在窗口中打开 **Also use over Wi-Fi**。
3. 如果窗口给出提示，请在手机上打开**无线调试**。点击 **Show developer options on the phone** 按钮，手机会打开相应的设置页面。
4. 窗口显示 **Wi-Fi is ready** 后，拔掉数据线。

此后编辑器会自动找到并连接这部手机，重启编辑器后也是如此。插上数据线后会重新使用数据线。同一网络中的其他手机不受影响。

通过 Wi-Fi 传输画面时，应用会自动向 Android 请求低延迟模式，无需额外设置。[Wi-Fi 画面卡顿的原因（英文）](WifiLatency.md)介绍了实测结果以及何时建议使用数据线。

- **之前可用，后来找不到手机**：手机重启或更换网络时，Android 可能会关闭无线调试。重新打开后，编辑器会自动连接。
- **始终找不到手机**：公司和访客网络通常会阻止设备之间通信。在这种环境下请使用数据线。
- **停止使用**：关闭 **Also use over Wi-Fi**。不再需要时也请关闭无线调试，并且只在可信任的网络中使用。

如果窗口无法连接，也可以手动连接。地址显示在手机的**无线调试**界面中；`pair` 所用的地址在点击**使用配对码配对设备**后显示，端口不同。`<Unity>` 是所用编辑器版本的文件夹。

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb pair 192.168.1.20:42000
.\adb connect 192.168.1.20:37000
```

| 1440 × 3120，120 fps | 数据线 | Wi-Fi |
|---|---|---|
| 延迟（中位数） | 22 ms | 27–28 ms |
| 每 20 帧中有 1 帧超过的延迟 | 30 ms | 43–53 ms |
| 实际显示的帧率 | 119 fps | 92–111 fps |
| 声音延迟 | 约 60 ms | 约 75–95 ms |

使用同一部手机和电脑，在 Remote Demo 中测得。Wi-Fi 为信号良好的 5 GHz（802.11ac），电脑以有线方式连接路由器，共测两次，每次约 27 秒。该网络大约每 3 秒会有 0.6–0.8 秒响应变慢，此时画面会卡顿，画质也略有下降。结果因网络而异，但数据线始终更流畅。

### 该选哪一个

- 先从 *Balanced* 开始。
- 希望动作更流畅，且游戏能达到 120 fps：*Smooth*。
- 需要检查小字或细线：*Sharp*。
- 两者都需要，且游戏在手机原生分辨率下能达到 120 fps：*Ultra*。
- 在较慢的电脑、集线器或手机上画面卡顿：在 *Custom* 中使用 720 和 60 fps，或降低码率。
- 快速场景出现马赛克：在 *Custom* 中把码率提高到 40–50 左右。码率过高只会增加延迟。

## 故障排除

窗口中的 **Environment** 会列出存在的问题，能直接修复的会提供按钮。

| 问题 | 解决方法 |
|---|---|
| *Android tools not found* | 在 Unity Hub 中为该编辑器添加 Android Build Support |
| *Connect a phone by USB* 一直不消失 | 检查 USB 调试、数据线（有些只能充电）以及手机的 USB 模式（文件传输） |
| *Allow USB debugging* | 在手机上确认提示 |
| **Phone** 中没有第二部手机 | 在那部手机上确认**允许 USB 调试**的提示。有手机等待允许时，窗口会显示提示 |
| 手机没有出现 | 按 **Refresh devices**。如果仍未出现，请重新插拔数据线 |
| 安装失败并显示 `INSTALL_FAILED_UPDATE_INCOMPATIBLE` | 手机上已有签名不同的同一应用。从手机上卸载 Mobile Remote for Unity 后重新安装 |
| 画面停止，手机提示其他标签页遮住了游戏 | 将 Simulator 或 Game 标签页切换到最前面。Unity 不会绘制被遮住的标签页 |
| 画面卡顿 | 检查手机的省电模式和刷新率，以及游戏自身的 fps。如果只有 *Sharp* 或 *Ultra* 卡顿，请使用 *Balanced* |
| 想知道是不是数据线或 Wi-Fi 的问题 | 停止游戏，然后按 **Performance test** |
| 手机没有声音 | 调高手机的媒体音量，并检查 **Play sound on**。FMOD Studio 和 Wwise 的声音由电脑播放（见下文） |
| 电脑没有声音 | 声音正在手机上播放。将 **Play sound on** 设为 *Phone And Computer* 或 *Computer* |
| 触摸没有反应 | 检查游戏是否使用了 `Input.touches`（见下文） |

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
## 针对 Unity 错误的临时措施

在手机上游玩时，如果其他标签页遮住了 Simulator 或 Game 标签页，本包会将游戏降到约 60 fps。这是为了防范 Unity 编辑器自身错误的临时措施。

- **错误**：在 Direct3D 12 下，正在运行的游戏被其他标签页遮住时，Unity 会不限帧率地运行游戏，编辑器内存每秒增长约 2 GB。在实际项目中，一分多钟就达到了约 50 GB。
- **并非由本包引起**：在没有本包的空项目中同样会发生。测试环境为 Windows 11、GeForce RTX 4080 SUPER 和 Unity 6000.7.1f1。Direct3D 11 下未出现。
- **Unity 的情况**：截至 2027 年 1 月 1 日，我们未在 Unity 问题跟踪器中找到此错误。一个使用计算着色器时出现的[类似问题](https://issuetracker.unity.com/issues/6527/memory-leak-when-dispatching-compute-shaders-and-no-camera-is-rendering)已以 *Won't Fix* 关闭。
- **影响**：游戏标签页可见时没有任何变化。未连接手机时，本包不会进行保护，因此请勿长时间遮住正在运行的游戏。

Unity 修复该错误后，此措施和本节将被删除。[测量结果和复现方法](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/tree/main/Docs/UnityBug-CoveredGameView)在仓库中（韩语和英语）。

## 不支持的功能

- iPhone、macOS 和 Linux 编辑器
- 同时使用多部手机。连接多部时只会使用其中一部
- 旧的 `Input.touches` 和 `Input.GetTouch`
- 代码通过 `TouchScreenKeyboard.Open` 打开的键盘，以及 `TouchScreenKeyboard.area` 和 `visible`
- 振动、摄像头和麦克风
- 旧的 `Input.location`、`Input.compass`、`Input.gyro` 和 `Input.acceleration`
- 把 S Pen 等触控笔作为 `Pen` 读取。它们可以当作触摸使用
- 不经过 Unity `AudioListener` 的声音：FMOD Studio、Wwise，以及未设置混音器组且启用 *Bypass Listener Effects* 的 `AudioSource`。这些声音由电脑播放
- 从 `UnityEngine.SystemInfo` 和 `UnityEngine.Application` 读取的设备信息。它们描述的是电脑；`UnityEngine.Device` 中的同名类描述的才是手机

游戏在电脑上运行。**性能、发热和内存占用请在手机上用真实构建来检查。**

尚未测试：以 Direct3D 11 运行的编辑器、NVIDIA 以外的显卡、游玩过程中的来电，以及 Android 12 或更早版本上的键盘和返回键。

## 安全

编辑器只在电脑自身的地址（127.0.0.1）上接受连接，手机只能通过 USB 调试或无线调试访问。应用没有互联网权限。下载的应用只有在与本包中记录的校验和一致时才会安装。

## 许可证

[Apache License 2.0](../LICENSE.md)。重新分发本项目或其修改版本时，请保留版权声明，并包含 [NOTICE](../NOTICE.md) 文件的内容。用它制作的游戏不包含本项目的代码，无需附加声明。
