<div align="center">

[English](README.md) · [한국어](README.ko.md) · **日本語** · [简体中文](README.zh-CN.md)

# Mobile Remote for Unity

**ビルドせずに、エディターから直接 Unity のゲームを実機でプレイできます。**

![Unity 6000.7+](https://img.shields.io/badge/Unity-6000.7%2B-222c37?logo=unity&logoColor=white) ![Android 8.0+](https://img.shields.io/badge/Android-8.0%2B-34a853?logo=android&logoColor=white) ![Windows editor](https://img.shields.io/badge/Editor-Windows-0078d4) [![Version](https://img.shields.io/github/v/release/jinhyeonseo01/Unity-Mobile-Remote?label=version&color=ff7340)](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/releases/latest) [![License Apache 2.0](https://img.shields.io/badge/license-Apache_2.0-5c6bc0)](LICENSE)

<img src="Docs/images/hero.png" alt="イメージ図：Unity エディターの Device Simulator と、USB で接続した Android スマートフォンで同じゲームが動き、指でキューブをドラッグしている" width="100%">

[クイックスタート](#クイックスタート) · [Wi-Fi](#wi-fi-でプレイする) · [対応機能](#対応機能) · [映像設定](#映像設定ごとの通信量と遅延) · [仕組み](#仕組み) · [ユーザーガイド](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md)

</div>

最新の Unity（6000.7 以降）に合わせて新しく作られた、[Unity Remote](https://docs.unity3d.com/Manual/UnityRemote5.html) の代替ツールです。エディターで Play を押すと、手元のスマートフォンにゲームが表示されます。タッチしたり、傾けたり、回したりすると、実機で動いているかのようにゲームが反応します。スクリプトや値を変えて、すぐにもう一度試せます。

- **すぐに反応します。** キャプチャからスマートフォンの画面に表示されるまで約 20–30 ms、最大 120 fps です。
- **サウンドもスマートフォンから聞こえます。** ゲームの音をスマートフォンで聞けます。PC は無音にもできます。
- **実機と同じ見た目です。** Device Simulator が、接続したスマートフォンの解像度、セーフエリア、カットアウト、向き、言語に合わせます。
- **ゲームはそのままで使えます。** 入力は通常の Input System デバイスとして届きます。シーンやスクリプトに追加するものはありません。
- **何も残しません。** エディターでのみ動作し、ビルドには何も追加せず、プロジェクト設定も変更しません。
- **問題の原因を知らせます。** 小さなウィンドウ 1 つに、次にすることと、ゲームの動作を妨げている原因を表示します。

<div align="center">
<img src="https://github.com/user-attachments/assets/818ca123-6584-4360-86d9-600433e0e71d" alt="アニメーション：両手でスマートフォンを横向きに持ってデモシーンをプレイし、後ろのモニターの Unity エディターにも指のマーカーを含む同じ画面が表示されている" width="100%">
<br><sub>スマートフォンでデモシーンをプレイしている様子です。後ろのエディターがタッチや傾きにそのまま追従します。</sub>
</div>

## クイックスタート

1. Package Manager で **+ > Install package from git URL** を選び、次のアドレスを入力します。

   ```
   https://github.com/jinhyeonseo01/Unity-Mobile-Remote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

2. スマートフォンで **USB デバッグ** をオンにし、USB で接続します。
3. **Window > Mobile Remote** を開き、**Install app** を押します。
4. **Play** を押します。

Windows で動作する Unity 6000.7 以降と Android Build Support、Input System を使うプロジェクト、Android 8.0 以降のスマートフォンが必要です。スマートフォンの準備、設定、トラブルシューティングは[ユーザーガイド](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md)をご覧ください。

> [!TIP]
> Package Manager から **Remote Demo** サンプルをインポートすると、用意されたシーンでタッチ、ピンチ、ボタン、傾き、サウンドをすぐに試せます。

## Wi-Fi でプレイする

ケーブルが必要なのは最初の接続だけです。その後は、Android のワイヤレス デバッグ（ワイヤレス `adb`）を通じて、エディターがネットワーク上のスマートフォンを自動で見つけます。Android 11 以降が必要です。

1. ケーブルをつないだままクイックスタートを済ませ、スマートフォンと PC を同じネットワークに接続します。
2. スマートフォンで **設定 > 開発者向けオプション** を開き、**ワイヤレス デバッグ** をオンにして、このネットワークでの使用を許可します。
3. **Window > Mobile Remote** で **Also use over Wi-Fi** をオンにします。
4. ウィンドウに **Wi-Fi is ready. You can unplug the cable.** と表示されたら、ケーブルを抜いて **Play** を押します。

ケーブルをつなげば、いつでもケーブル接続に戻ります。あとでスマートフォンが見つからなくなったら、**ワイヤレス デバッグ** がオンのままか確認してください。再起動やネットワークの変更で、Android がオフにすることがあります。

<details>
<summary>ウィンドウから接続できない場合：adb で手動接続する</summary>

アドレスとポートは、スマートフォンの **ワイヤレス デバッグ** 画面に表示されます。`<Unity>` は使用しているエディターのバージョンのフォルダーです。

```powershell
cd "<Unity>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools"
.\adb connect 192.168.1.20:37000
```

USB で一度も接続したことのない PC が拒否される場合は、同じ画面で **ペア設定コードによるデバイスのペア設定** を選び、先にペア設定をしてください。ペア設定用のアドレスはポートが異なります。

```powershell
.\adb pair 192.168.1.20:42000
```

会社やゲスト用のネットワークでは、機器どうしの接続が遮断されていることがよくあります。その場合はケーブルを使ってください。

</details>

Wi-Fi は試験的な機能です。映像の転送中はアプリが自動で Wi-Fi の低遅延モードを要求しますが、短いカクつきが起こることがあります。[Wi-Fi で映像がカクつく理由（英語）](Packages/com.clerin.unity.remotecontrol/Documentation~/WifiLatency.md)と[ケーブルとの比較](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md#wi-fi-で使う試験的)をご覧ください。

## 対応機能

| | 内容 |
|---|---|
| **タッチ** | 複数の指と圧力。`Touchscreen`、`EnhancedTouch`、UI で利用可能 |
| **センサー** | 加速度、ジャイロスコープ、重力、線形加速度、姿勢、磁場、照度、近接、気圧、ヒンジの角度、デバイスの向き、コンパス、位置情報 |
| **キーボード** | uGUI、TextMesh Pro、UI Toolkit の入力欄でスマートフォンのキーボードを使用 |
| **画面** | 解像度、DPI、セーフエリア、カットアウト、4 方向の回転。回転はスマートフォンとゲームのどちらからでも反映 |
| **システム** | 戻るボタン（すばやく 3 回押すとアプリを終了）、アプリを離れたときの一時停止、機種、言語、ネットワークの種類 |
| **映像** | 1080・60 fps から、実機の解像度・120 fps までのプリセット、または自分で決めた値 |
| **サウンド** | ゲームの音をスマートフォンで再生。Unity が音を生成してから約 60 ms。PC は無音にできます |

iPhone、macOS と Linux のエディター、振動、FMOD Studio と Wwise の音、旧 `Input.touches` にはまだ対応していません。[非対応の一覧](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md#非対応)もご覧ください。

<!-- Temporary: remove together with CoveredGameLimit.cs when Unity has fixed the bug. -->
**既知の Unity のバグ：** Direct3D 12 では、プレイ中のゲームが別のタブに隠れると、エディターのメモリが毎秒数 GB ずつ増えることがあります。Unity が修正するまで、スマートフォンの接続中は、隠れたゲームを約 60 fps に抑えます。[詳細はこちら](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md#unity-のバグに対する一時的な回避策)。

> [!NOTE]
> ゲームは PC 上で動作します。性能、発熱、メモリ使用量は実際のビルドで確認してください。

## 映像設定ごとの通信量と遅延

プリセットを選ぶか、**Custom** を選んで解像度、フレームレート、ビットレートを自分で決めます。プレイ中にも変更できます。ゲームは動き続け、スマートフォンの映像だけが 0.5 秒足らず止まります。

| プリセット | 1440 × 3120 の機種での解像度 | フレームレート | 最大通信量 | 遅延 | 向いている用途 |
|---|---|---|---|---|---|
| **Smooth** | 1080 × 2340 | 120 fps | 36 Mbps | 23 ms | 速いアクションやスクロール |
| **Balanced**（既定） | 1080 × 2340 | 60 fps | 24 Mbps | 24 ms | ほとんどのゲーム |
| **Sharp** | 1440 × 3120（実機の解像度） | 60 fps | 43 Mbps | 27 ms | 小さな文字や細かい表現 |
| **Ultra** | 1440 × 3120（実機の解像度） | 120 fps | 65 Mbps | 25 ms | 速い動きと細かい表現の両方 |
| **Custom** | 720、1080、または実機の解像度 | 30、60、120 fps | 4–150 Mbps、または自動 | 23–32 ms | 遅いケーブルや PC、自分で調整したい場合 |

*最大通信量*は上限であり、常にこれだけ使うわけではありません。変化の少ない画面ではずっと少なく、デモシーンはどのプリセットでも 5 Mbps 未満でした。*遅延*は、フレームをキャプチャしてからスマートフォンの画面に表示されるまでの時間の中央値で、上限まで使う複雑なシーンで測定しました。

サウンドは、どの設定でも約 1.5 Mbps を追加で使います。同じ瞬間の映像より約 35 ms 遅れて聞こえ、映像を遅らせることはありません。

[Wi-Fi](#wi-fi-でプレイする) では、1440 × 3120、120 fps での遅延は約 28 ms ですが、短いカクつきがあります。[ケーブルとの比較](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md#wi-fi-で使う試験的)をご覧ください。

ビットレートを自動にしたときの、解像度とフレームレートごとの測定値です。

| 短辺 | 30 fps | 60 fps | 120 fps |
|---|---|---|---|
| 720 | 7 Mbps · 25 ms | 11 Mbps · 24 ms | 16 Mbps · 25 ms |
| 1080 | 16 Mbps · 27 ms | 24 Mbps · 24 ms | 36 Mbps · 23 ms |
| 1440 | 27 Mbps · 29 ms | 42 Mbps · 27 ms | 65 Mbps · 25 ms |

Galaxy S26 Ultra（120 Hz）と GeForce RTX 4080 SUPER を USB で接続して測定しました。遅延の大半はディスプレイの次の更新を待つ時間で、エンコード、USB、デコードは合わせて 6–12 ms です。各設定で何が変わるかは[ユーザーガイド](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md#映像設定の選び方)で説明しています。

## 仕組み

```mermaid
flowchart LR
    T["タッチ、センサー、<br/>キーボード"]:::phone -- "制御ソケット" --> I["Input System<br/>デバイス"]:::pc
    I --> G["ゲーム"]:::pc --> E["ハードウェア H.264<br/>エンコーダー"]:::pc
    E -- "映像ソケット" --> D["ハードウェアデコーダー<br/>と画面"]:::phone
    G --> A["ゲームの<br/>サウンド"]:::pc -- "サウンドソケット" --> S["スピーカー"]:::phone
    classDef phone fill:#ff7340,stroke:#c9501f,color:#1a0f0a
    classDef pc fill:#2f6fd0,stroke:#1f4f9a,color:#ffffff
```

<sub>オレンジ：スマートフォン。青：Unity エディター。</sub>

フレームは圧縮されるまでグラフィックスカード上にとどまります。入力、映像、サウンドは別々のソケットを使うため、大きな映像がタッチや音を遅らせることはありません。フレームを溜めることもなく、スマートフォンが追いつかないときは、エディターがエンコードの前にフレームを飛ばします。どのソケットも USB 上の `adb` を経由し、エディターは PC 自身のアドレスでのみ接続を受け付けます。

## ドキュメント

| ドキュメント | 内容 |
|---|---|
| [ユーザーガイド](Packages/com.clerin.unity.remotecontrol/Documentation~/README.ja.md) | 準備、設定、トラブルシューティング、非対応の機能 |
| [開発ガイド](Docs/Development.md) | アプリとエンコーダーのビルド、テスト、リリース（英語） |
| [アーキテクチャ](Docs/Architecture.md) | 各部分の構成（英語） |
| [プロトコル](Docs/Protocol.md) | エディターとスマートフォンの間のすべてのメッセージ（英語） |

## 今後の予定

Wi-Fi でのカクつきを減らし、iOS アプリと macOS エディターに対応する予定です。詳しくは[計画](REDESIGN_PLAN.md)（韓国語）をご覧ください。

## コントリビューション

コードを書かなくても協力できます。

- [お手元の環境で映像をテストする](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/1)：特に AMD と Intel のグラフィックスでの結果を求めています。
- [iOS アプリとリリースの仕組みを作る](https://github.com/jinhyeonseo01/Unity-Mobile-Remote/issues/2)

はじめに短い[コントリビューションガイド](CONTRIBUTING.md)（英語）をお読みください。AI ツールを使ってもかまいませんが、テストをすべて終えてからプルリクエストを送ってください。

## ライセンス

[Apache License 2.0](LICENSE) です。このプロジェクトまたは改変版を再配布する場合は、著作権表示を残し、[NOTICE](NOTICE) ファイルの内容を含めてください。このツールで作ったゲームには本プロジェクトのコードが含まれないため、表示は不要です。

---

<sub>Unity Technologies とは提携しておらず、承認も受けていない独立したプロジェクトです。Unity は Unity Technologies の商標、Android は Google LLC の商標です。</sub>
