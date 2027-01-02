<div align="center">

[English](README.md) · [한국어](README.ko.md) · [日本語](README.ja.md) · **简体中文**

# Mobile Remote for Unity

**无需打包，直接从编辑器在真实手机上试玩你的 Unity 游戏。**

![Unity 6000.7+](https://img.shields.io/badge/Unity-6000.7%2B-222c37?logo=unity&logoColor=white) ![Android 8.0+](https://img.shields.io/badge/Android-8.0%2B-34a853?logo=android&logoColor=white) ![Windows editor](https://img.shields.io/badge/Editor-Windows-0078d4) [![Version](https://img.shields.io/github/v/release/jinhyeonseo01/Unity-Mobile-Remote?label=version&color=ff7340)](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest) [![License Apache 2.0](https://img.shields.io/badge/license-Apache_2.0-5c6bc0)](LICENSE)

<img src="Docs/images/hero.png" alt="示意图：同一款游戏同时在 Unity 编辑器的 Device Simulator 和通过 USB 连接的 Android 手机上运行，手指正在拖动方块" width="100%">

[快速开始](#快速开始) · [Wi-Fi](#通过-wi-fi-游玩) · [支持的功能](#支持的功能) · [视频设置](#视频设置对应的带宽与延迟) · [工作原理](#工作原理) · [使用指南](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md)

</div>

为最新版 Unity（6000.7 及更高版本）全新打造的 [Unity Remote](https://docs.unity3d.com/Manual/UnityRemote5.html) 替代工具。在编辑器中按下 Play，游戏就会出现在你手中的手机上。触摸、倾斜或旋转手机，游戏的反应就像真的在手机上运行一样。修改脚本或数值后，马上就能再试一次。

- **响应迅速。** 从捕获画面到手机显示约 20–30 ms，最高 120 fps。
- **声音也在手机上播放。** 可以在手机上听到游戏的声音，电脑也可以保持静音。
- **与手机一致。** Device Simulator 会采用所连手机的分辨率、安全区域、挖孔、方向和语言。
- **无需改动游戏。** 输入以普通的 Input System 设备形式到达，场景和脚本都不需要添加任何内容。
- **不留痕迹。** 只在编辑器中运行，不会向构建中添加任何内容，也不会修改项目设置。
- **告诉你哪里有问题。** 一个小窗口会显示下一步操作，并指出影响游戏流畅运行的原因。

<div align="center">
<img src="https://github.com/user-attachments/assets/818ca123-6584-4360-86d9-600433e0e71d" alt="动画：双手横持手机游玩演示场景，后方显示器上的 Unity 编辑器同步显示相同画面，包括手指标记" width="100%">
<br><sub>在手机上游玩演示场景。后方的编辑器会同步响应每一次触摸和倾斜。</sub>
</div>

## 快速开始

1. 在 Package Manager 中选择 **+ > Install package from git URL**，输入以下地址：

   ```
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

2. 在手机上打开 **USB 调试**，并用 USB 连接。
3. 打开 **Window > Mobile Remote**，点击 **Install app**。
4. 按下 **Play**。

你需要在 Windows 上运行的 Unity 6000.7 或更高版本及 Android Build Support、使用 Input System 的项目，以及 Android 8.0 或更高版本的手机。手机准备、设置和故障排除请参阅[使用指南](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md)。

> [!TIP]
> 从 Package Manager 导入 **Remote Demo** 示例，即可在现成的场景中试用触摸、双指缩放、按钮、倾斜和声音。

## 通过 Wi-Fi 游玩

只有首次连接需要数据线。之后，编辑器会通过 Android 的无线调试（无线 `adb`）自动在网络中找到手机。需要 Android 11 或更高版本。

1. 连接数据线，完成快速开始中的步骤，并让手机和电脑连接到同一网络。
2. 在手机上打开 **设置 > 开发者选项**，开启 **无线调试**，并允许在此网络上使用。
3. 在 **Window > Mobile Remote** 中开启 **Also use over Wi-Fi**。
4. 当窗口显示 **Wi-Fi is ready. You can unplug the cable.** 时，拔掉数据线并按下 **Play**。

随时插上数据线，就会重新使用数据线。如果以后找不到手机，请确认 **无线调试** 仍处于开启状态：手机重启或更换网络时，Android 可能会将其关闭。

<details>
<summary>窗口无法连接？用 adb 手动连接</summary>

手机的 **无线调试** 页面会显示地址和端口。`<Unity>` 是你所用编辑器版本的文件夹。

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb connect 192.168.1.20:37000
```

如果电脑从未通过 USB 连接过该手机而被拒绝，请先在同一页面选择 **使用配对码配对设备** 进行配对。配对地址的端口不同。

```powershell
.\adb pair 192.168.1.20:42000
```

公司网络和访客网络通常会阻止设备互相连接，此时请使用数据线。

</details>

Wi-Fi 功能仍属试验性。传输画面时，应用会自动请求 Wi-Fi 低延迟模式，但偶尔仍会出现短暂卡顿。参见 [Wi-Fi 画面卡顿的原因（英文）](Packages/com.clerin.unity.remotecontrol/Documentation~/WifiLatency.md)和[与数据线的比较](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md#通过-wi-fi-使用试验性)。

## 支持的功能

| | 内容 |
|---|---|
| **触摸** | 多指触摸与压力，可通过 `Touchscreen`、`EnhancedTouch` 和 UI 使用 |
| **传感器** | 加速度计、陀螺仪、重力、线性加速度、姿态、磁场、光线、距离、气压、铰链角度、设备方向、指南针和位置 |
| **键盘** | 在 uGUI、TextMesh Pro 和 UI Toolkit 输入框中使用手机自带键盘 |
| **屏幕** | 分辨率、DPI、安全区域、挖孔和四个方向的旋转；旋转在手机与游戏之间双向同步 |
| **系统** | 返回键（快速按三次关闭应用）、离开应用时暂停、设备型号、语言和网络类型 |
| **视频** | 从 1080、60 fps 到手机原生分辨率、120 fps 的预设，也可以自定义数值 |
| **声音** | 在手机上播放游戏声音，从 Unity 混音到发声约 60 ms；电脑可以保持静音 |

暂不支持 iPhone、macOS 和 Linux 编辑器、振动、FMOD Studio 和 Wwise 的声音，以及旧的 `Input.touches`。参见[全部限制](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md#不支持的功能)。

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
**已知的 Unity 错误：** 在 Direct3D 12 下，正在运行的游戏被其他标签页遮住时，编辑器内存可能每秒增长数 GB。在 Unity 修复之前，连接手机期间，本包会将被遮住的游戏降到约 60 fps。[查看详情](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md#针对-unity-错误的临时措施)。

> [!NOTE]
> 游戏仍在电脑上运行。性能、发热和内存占用请用真实构建来检查。

## 视频设置对应的带宽与延迟

可以选择一个预设，也可以选择 **Custom** 自行设置分辨率、帧率和码率。游玩过程中也能更改：游戏继续运行，只有手机画面会停顿不到半秒。

| 预设 | 在 1440 × 3120 手机上的分辨率 | 帧率 | 最大带宽 | 延迟 | 适用场景 |
|---|---|---|---|---|---|
| **Smooth** | 1080 × 2340 | 120 fps | 36 Mbps | 23 ms | 快节奏动作和滚动 |
| **Balanced**（默认） | 1080 × 2340 | 60 fps | 24 Mbps | 24 ms | 大多数游戏 |
| **Sharp** | 1440 × 3120，手机原生分辨率 | 60 fps | 43 Mbps | 27 ms | 小字和精细画面 |
| **Ultra** | 1440 × 3120，手机原生分辨率 | 120 fps | 65 Mbps | 25 ms | 快速动作与精细画面兼顾 |
| **Custom** | 720、1080 或手机原生分辨率 | 30、60 或 120 fps | 4–150 Mbps，或自动 | 23–32 ms | 数据线或电脑较慢，或想自行权衡 |

*最大带宽*是上限，并不会一直占用这么多。变化很少的画面所需要的少得多：演示场景在任何预设下都不到 5 Mbps。*延迟*是从捕获一帧到手机屏幕显示该帧所用时间的中位数，在会用满上限的复杂场景中测得。

无论采用哪种设置，声音都会额外占用约 1.5 Mbps。声音比对应的画面晚约 35 ms，不会拖慢画面。

[通过 Wi-Fi](#通过-wi-fi-游玩) 以 1440 × 3120、120 fps 运行时，延迟约 28 ms，但会有短暂卡顿。参见[与数据线的比较](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md#通过-wi-fi-使用试验性)。

码率设为自动时，各种分辨率与帧率组合的实测值：

| 短边 | 30 fps | 60 fps | 120 fps |
|---|---|---|---|
| 720 | 7 Mbps · 25 ms | 11 Mbps · 24 ms | 16 Mbps · 25 ms |
| 1080 | 16 Mbps · 27 ms | 24 Mbps · 24 ms | 36 Mbps · 23 ms |
| 1440 | 27 Mbps · 29 ms | 42 Mbps · 27 ms | 65 Mbps · 25 ms |

使用 Galaxy S26 Ultra（120 Hz）和 GeForce RTX 4080 SUPER 通过 USB 测得。延迟大部分用在等待屏幕的下一次刷新；编码、USB 传输和解码合计 6–12 ms。各项设置的具体作用见[使用指南](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md#选择视频设置)。

## 工作原理

```mermaid
flowchart LR
    T["触摸、传感器、<br/>键盘"]:::phone -- "控制套接字" --> I["Input System<br/>设备"]:::pc
    I --> G["游戏"]:::pc --> E["硬件 H.264<br/>编码器"]:::pc
    E -- "视频套接字" --> D["硬件解码器<br/>与屏幕"]:::phone
    G --> A["游戏<br/>声音"]:::pc -- "声音套接字" --> S["扬声器"]:::phone
    classDef phone fill:#ff7340,stroke:#c9501f,color:#1a0f0a
    classDef pc fill:#2f6fd0,stroke:#1f4f9a,color:#ffffff
```

<sub>橙色：手机。蓝色：Unity 编辑器。</sub>

画面在压缩之前一直留在显卡上。输入、视频和声音使用不同的套接字，因此大画面不会拖慢触摸或声音。画面帧从不排队：手机跟不上时，编辑器会在编码之前跳过一些帧。所有套接字都经由 USB 上的 `adb` 传输，编辑器只在电脑自身的地址上接受连接。

## 文档

| 文档 | 内容 |
|---|---|
| [使用指南](Packages/com.clerin.unity.remotecontrol/Documentation~/README.zh-CN.md) | 准备、设置、故障排除和限制 |
| [开发指南](Docs/Development.md) | 构建应用和编码器、测试、发布（英语） |
| [架构](Docs/Architecture.md) | 各部分如何配合（英语） |
| [协议](Docs/Protocol.md) | 编辑器与手机之间的所有消息（英语） |

## 后续计划

接下来将减少 Wi-Fi 下的卡顿，并计划支持 iOS 应用和 macOS 编辑器。详情见[计划](REDESIGN_PLAN.md)（韩语）。

## 参与贡献

不写代码也可以帮忙：

- [在你的硬件上测试视频](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/1)，尤其需要 AMD 和 Intel 显卡的结果。
- [一起开发 iOS 应用](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/2)及其发布流程。

请先阅读简短的[贡献指南](CONTRIBUTING.md)（英语）。可以使用 AI 工具，但请在完成全部测试之后再提交拉取请求。

## 许可证

[Apache License 2.0](LICENSE)。重新分发本项目或其修改版本时，请保留版权声明，并包含 [NOTICE](NOTICE) 文件的内容。用它制作的游戏不包含本项目的代码，无需附加声明。

---

<sub>本项目为独立项目，与 Unity Technologies 没有关联，也未获其认可。Unity 是 Unity Technologies 的商标，Android 是 Google LLC 的商标。</sub>
