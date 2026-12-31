# Clerin Unity Remote Control

[English](../README.md) · [한국어](README.ko.md) · [日本語](README.ja.md) · **简体中文**

在 Android 手机上查看并操作 Unity 编辑器中正在运行的游戏。无需打包，就能像在手机上运行一样进行测试。

- 画面以硬件编码的 H.264 视频通过 USB 传输。从捕获到手机显示约 20–30 ms（使用 Galaxy S26 Ultra 和 RTX 4080 SUPER [实测](#选择视频设置)）。
- 触摸、传感器、键盘和返回键都会传给游戏。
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
   https://github.com/jinhyeonseo01/UnityAndroidIOSRemote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## 准备手机（只需一次）

1. 在 **设置 > 关于手机 > 软件信息** 中，连续点击 **编译编号** 七次，打开开发者选项。
2. 在 **设置 > 开发者选项** 中，打开 **USB 调试**。
3. 用 USB 将手机连接到电脑，并在手机上确认 **允许 USB 调试** 的提示。

不同厂商的菜单名称略有不同。

## 开始使用

1. 在 Unity 中打开 **Window > Unity Remote**。窗口始终会显示下一步该做什么。
2. 点击 **Install app**。应用会安装到手机上并自动打开。
3. 按下 **Play**。游戏就会出现在手机上。

应用（约 0.7 MB）仅在首次安装时从本仓库的 GitHub Releases 下载，届时电脑需要联网。有新版应用时，窗口会显示 **Update app**。

以后只需在手机上打开应用，再按 Play 即可。拔掉数据线后重新插上，手机会自动重新连接。

没有连接手机时，Play 的行为与平常一样：视图、模拟设备和质量等级都保持原样。如果在游戏运行过程中连接手机，编辑器会在那时切换为与手机一致。

想用现成的场景试用，可以在 Package Manager 中从本包的 **Samples** 导入 **Remote Demo**。该示例使用 Unity UI（`com.unity.ugui`）。

## 传给游戏的内容

| 手机 | 游戏中 |
|---|---|
| 触摸 | Input System 的 `Touchscreen`、`EnhancedTouch` 和 UI，支持多指和压力 |
| 传感器 | `Accelerometer`、`Gyroscope`、`GravitySensor`、`LinearAccelerationSensor`、`AttitudeSensor`、`MagneticFieldSensor`、`LightSensor`、`ProximitySensor`。只发送游戏通过 `InputSystem.EnableDevice` 启用的传感器 |
| 键盘 | 点击 uGUI 的 `InputField`、`TMP_InputField` 或 UI Toolkit 的 `TextField` 时打开 |
| 返回键 | Escape 键 |
| 离开和返回应用 | 游戏暂停，并调用 `OnApplicationFocus` 和 `OnApplicationPause` |
| 屏幕 | `Screen` 的分辨率、`dpi`、`safeArea`、`cutouts` 和 `orientation` |
| 设备信息 | `UnityEngine.Device.SystemInfo` 中的型号、操作系统和内存；`UnityEngine.Device.Application` 中的语言和网络类型 |

如果游戏用 `Screen.orientation` 固定了方向，手机也会跟随。Play 结束后，编辑器的视图、模拟设备和质量等级会恢复原样。

## 设置

| 设置 | 含义 |
|---|---|
| **Video** | 画面的分辨率、帧率和码率：*Smooth*、*Balanced*（默认）、*Sharp* 或 *Custom*。[见下文](#选择视频设置) |
| **Show phone in** | *Device Simulator*（默认）、*Game View*（只采用分辨率）或 *Do Not Change*（不更改） |
| **Phone sensors** | 是否使用手机的传感器 |
| **Pause with app** | 离开应用时是否暂停游戏 |
| **Android quality level** | 是否使用 Android 构建启动时的质量等级。从下一次 Play 起生效 |

游玩过程中也可以更改设置，除质量等级外都会立即生效。游戏和连接会继续保持。更改分辨率、帧率或码率会重新开始视频，因此画面会停顿约 0.1–0.2 秒。

设置按用户保存在这台电脑上，不会更改项目文件。

## 选择视频设置

### 预设与 Custom 的区别

预设和 *Custom* 以同样的方式传输视频，区别只在于由谁来决定数值。

| | 预设 | Custom |
|---|---|---|
| 分辨率（短边） | *Smooth*、*Balanced*：1080。*Sharp*：手机原生分辨率 | **Resolution**：720、1080 或 *Original* |
| 帧率 | *Smooth*：120。*Balanced*、*Sharp*：60 | **Frame rate**：30、60 或 120 |
| 码率 | 始终自动 | **Bitrate (Mbps)**：0 为自动，或 4–150 |

以下规则对两者都适用：

- 画面不会超过手机的原生分辨率，帧数也不会超过屏幕所能显示的数量。在 60 Hz 的手机上，*Smooth* 也以 60 fps 发送。
- 码率是上限。数据线或手机跟不上时会自动降低，之后再恢复。
- 自动上限在 1080 × 2340、60 fps 时为 24 Mbps。它随像素数成比例增加，帧率翻倍时约增加一半，范围为 4–80 Mbps。

### 带宽与延迟

| 预设 | 视频尺寸 | 帧率 | 上限 | 实际占用（复杂场景） | 实际占用（简单场景） | 延迟 |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |

*Custom* 的其他组合，码率为自动，使用复杂场景：

| 短边 | 帧率 | 上限 | 实际占用 | 延迟 |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |
| 1440 | 120 fps | 64.7 Mbps | 64.7 Mbps | 25.3 ms |

在 1080、60 fps 的复杂场景中，只改变码率的结果：

| 码率 | 实际占用 | 延迟 |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0（自动：24） | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*延迟*是从捕获一帧到手机屏幕显示该帧的时间，取每次测量最后 240 帧的中位数。手机为 Galaxy S26 Ultra（1440 × 3120，120 Hz），显卡为 GeForce RTX 4080 SUPER。复杂场景是 700 个边移动边旋转的方块，简单场景是 Remote Demo。延迟大部分用在等待屏幕的下一次刷新，因此每次测量相差 2–5 ms 属于正常。

### 该选哪一个

- 先从 *Balanced* 开始。
- 希望动作更流畅，且游戏能达到 120 fps：*Smooth*。
- 需要检查小字或细线：*Sharp*。
- 在较慢的电脑、集线器或手机上画面卡顿：在 *Custom* 中使用 720 和 60 fps，或降低码率。
- 快速场景出现马赛克：在 *Custom* 中把码率提高到 40–50 左右。码率过高只会增加延迟。

## 故障排除

窗口中的 **Environment** 会列出存在的问题，能直接修复的会提供按钮。

| 问题 | 解决方法 |
|---|---|
| *Android tools not found* | 在 Unity Hub 中为该编辑器添加 Android Build Support |
| *Connect a phone by USB* 一直不消失 | 检查 USB 调试、数据线（有些只能充电）以及手机的 USB 模式（文件传输） |
| *Allow USB debugging* | 在手机上确认提示 |
| 安装失败并显示 `INSTALL_FAILED_UPDATE_INCOMPATIBLE` | 手机上已有签名不同的同一应用。从手机上卸载 Unity Remote 后重新安装 |
| 画面停止，手机提示其他标签页遮住了游戏 | 将 Simulator 或 Game 标签页切换到最前面。Unity 不会绘制被遮住的标签页 |
| 画面卡顿 | 检查手机的省电模式和刷新率，以及游戏自身的 fps。如果只有 *Sharp* 卡顿，请使用 *Balanced* |
| 触摸没有反应 | 检查游戏是否使用了 `Input.touches`（见下文） |

## 不支持的功能

- iPhone、macOS 和 Linux 编辑器、Wi-Fi 和声音
- 同时使用多部手机。连接多部时只会使用其中一部
- 旧的 `Input.touches` 和 `Input.GetTouch`
- 代码通过 `TouchScreenKeyboard.Open` 打开的键盘，以及 `TouchScreenKeyboard.area` 和 `visible`
- 振动、摄像头、麦克风和 GPS
- 从 `UnityEngine.SystemInfo` 和 `UnityEngine.Application` 读取的设备信息。它们描述的是电脑；`UnityEngine.Device` 中的同名类描述的才是手机

游戏在电脑上运行。**性能、发热和内存占用请在手机上用真实构建来检查。**

尚未测试：以 Direct3D 11 运行的编辑器、NVIDIA 以外的显卡，以及 Android 12 或更早版本上的键盘和返回键。

## 安全

编辑器只在电脑自身的地址（127.0.0.1）上接受连接，手机只能通过 USB 调试访问。应用没有互联网权限。下载的应用只有在与本包中记录的校验和一致时才会安装。
