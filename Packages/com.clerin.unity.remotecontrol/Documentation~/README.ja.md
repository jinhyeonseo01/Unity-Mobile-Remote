# Clerin Unity Remote Control

[English](../README.md) · [한국어](README.ko.md) · **日本語** · [简体中文](README.zh-CN.md)

Unity エディターでプレイ中のゲームを、Android スマートフォンで表示して操作します。ビルドしなくても、スマートフォンで動いているかのようにテストできます。

- 映像はハードウェアでエンコードした H.264 として USB で送られます。キャプチャからスマートフォンの画面に表示されるまで約 20–30 ms です（Galaxy S26 Ultra と RTX 4080 SUPER で[測定](#映像設定の選び方)）。
- タッチ、センサー、キーボード、戻るボタンがゲームに届きます。
- Device Simulator がスマートフォンの解像度、セーフエリア、向き、言語に合わせます。スマートフォンを回すとゲームも回ります。
- エディターでのみ動作し、ゲームのビルドには何も追加しません。

## 必要なもの

| | |
|---|---|
| PC | Windows と、ハードウェア H.264 エンコーダーを備えたグラフィックスカード |
| Unity | 6000.7 以降。Direct3D 11 または 12 で動作し、**Android Build Support** をインストール済み |
| プロジェクト | Input System を使用（Player 設定の Active Input Handling が *Input System Package* または *Both*） |
| スマートフォン | Android 8.0 以降と、データ通信に対応した USB ケーブル |

## インストール

1. **Window > Package Management > Package Manager** を開きます。
2. **+ > Install package from git URL** を選び、次のアドレスを入力します。PC に Git がインストールされている必要があります。

   ```
   https://github.com/jinhyeonseo01/UnityAndroidIOSRemote.git?path=/Packages/com.clerin.unity.remotecontrol
   ```

## スマートフォンの準備（最初の 1 回）

1. **設定 > 端末情報 > ソフトウェア情報** で **ビルド番号** を 7 回タップし、開発者向けオプションを有効にします。
2. **設定 > 開発者向けオプション** で **USB デバッグ** をオンにします。
3. スマートフォンを USB で PC に接続し、スマートフォンに表示される **USB デバッグの許可** を確認します。

メニューの名前はメーカーによって少し異なります。

## はじめる

1. Unity で **Window > Unity Remote** を開きます。ウィンドウには常に次にすることが表示されます。
2. **Install app** を押します。アプリがインストールされ、スマートフォンで開きます。
3. **Play** を押します。スマートフォンにゲームが表示されます。

アプリ（約 0.7 MB）は最初の一度だけこのリポジトリの GitHub リリースからダウンロードされるため、そのとき PC にインターネット接続が必要です。新しいアプリがあると、ウィンドウに **Update app** が表示されます。

次回からは、スマートフォンでアプリを開いて Play を押すだけです。ケーブルを抜いても、もう一度つなげば自動で再接続します。

スマートフォンが接続されていないときは、Play は通常どおり動作します。ビュー、シミュレートするデバイス、品質レベルは元のまま変わりません。プレイ中にスマートフォンが接続されると、その時点でエディターがスマートフォンに合わせて切り替わります。

用意されたシーンで試すには、Package Manager でこのパッケージの **Samples** から **Remote Demo** をインポートします。このサンプルは Unity UI（`com.unity.ugui`）を使います。

## ゲームに届くもの

| スマートフォン | ゲーム内 |
|---|---|
| タッチ | Input System の `Touchscreen`、`EnhancedTouch`、UI。複数の指と圧力に対応 |
| センサー | `Accelerometer`、`Gyroscope`、`GravitySensor`、`LinearAccelerationSensor`、`AttitudeSensor`、`MagneticFieldSensor`、`LightSensor`、`ProximitySensor`。ゲームが `InputSystem.EnableDevice` で有効にしたものだけを送信 |
| キーボード | uGUI の `InputField`、`TMP_InputField`、UI Toolkit の `TextField` をタップすると開く |
| 戻るボタン | Escape キー |
| アプリを離れる、戻る | ゲームが一時停止し、`OnApplicationFocus` と `OnApplicationPause` が呼ばれる |
| 画面 | `Screen` の解像度、`dpi`、`safeArea`、`cutouts`、`orientation` |
| 端末の情報 | `UnityEngine.Device.SystemInfo` の機種、OS、メモリ。`UnityEngine.Device.Application` の言語とネットワークの種類 |

ゲームが `Screen.orientation` で向きを固定すると、スマートフォンもそれに従います。Play を終えると、エディターのビュー、シミュレートするデバイス、品質レベルは元に戻ります。

## 設定

| 設定 | 意味 |
|---|---|
| **Video** | 映像の解像度、フレームレート、ビットレート：*Smooth*、*Balanced*（既定）、*Sharp*、*Custom*。[下記参照](#映像設定の選び方) |
| **Show phone in** | *Device Simulator*（既定）、*Game View*（解像度のみ合わせる）、*Do Not Change*（変更しない） |
| **Phone sensors** | スマートフォンのセンサーを使うかどうか |
| **Pause with app** | アプリを離れたときにゲームを一時停止するかどうか |
| **Android quality level** | Android ビルドが最初に使う品質レベルでプレイするかどうか。次の Play から適用 |

設定はプレイ中にも変更でき、品質レベル以外はすぐに反映されます。ゲームと接続はそのまま続きます。解像度、フレームレート、ビットレートを変えると映像を開始し直すため、画面が約 0.1–0.2 秒止まります。

設定はこの PC にユーザーごとに保存されます。プロジェクトのファイルは変更されません。

## 映像設定の選び方

### プリセットと Custom の違い

プリセットと *Custom* は同じ方法で映像を送ります。違うのは、値を誰が決めるかだけです。

| | プリセット | Custom |
|---|---|---|
| 解像度（短辺） | *Smooth*、*Balanced*：1080。*Sharp*：実機の解像度 | **Resolution**：720、1080、または *Original* |
| フレームレート | *Smooth*：120。*Balanced*、*Sharp*：60 | **Frame rate**：30、60、または 120 |
| ビットレート | 常に自動 | **Bitrate (Mbps)**：0 で自動、または 4–150 |

次の点はどちらにも当てはまります。

- 実機の解像度より大きい映像や、画面が表示できる数を超えるフレームは送りません。60 Hz のスマートフォンでは *Smooth* も 60 fps で送ります。
- ビットレートは上限です。ケーブルやスマートフォンが追いつかないときは自動で下がり、後で回復します。
- 自動の上限は 1080 × 2340、60 fps で 24 Mbps です。ピクセル数に比例して増え、フレームレートが 2 倍になると約 5 割増えます。範囲は 4–80 Mbps です。

### 通信量と遅延

| プリセット | 映像サイズ | フレームレート | 上限 | 実使用量（複雑なシーン） | 実使用量（単純なシーン） | 遅延 |
|---|---|---|---|---|---|---|
| *Smooth* | 1080 × 2340 | 120 fps | 36.4 Mbps | 36.3 Mbps | 2.7 Mbps | 23.1 ms |
| *Balanced* | 1080 × 2340 | 60 fps | 24.0 Mbps | 23.9 Mbps | 1.4 Mbps | 23.9 ms |
| *Sharp* | 1440 × 3120 | 60 fps | 42.7 Mbps | 42.4 Mbps | 1.9 Mbps | 26.6 ms |

*Custom* のほかの組み合わせです。ビットレートは自動、シーンは複雑なシーンです。

| 短辺 | フレームレート | 上限 | 実使用量 | 遅延 |
|---|---|---|---|---|
| 720 | 30 fps | 7.0 Mbps | 6.8 Mbps | 24.8 ms |
| 720 | 60 fps | 10.7 Mbps | 10.8 Mbps | 23.5 ms |
| 720 | 120 fps | 16.2 Mbps | 16.2 Mbps | 24.9 ms |
| 1080 | 30 fps | 15.8 Mbps | 16.0 Mbps | 27.2 ms |
| 1440 | 30 fps | 28.1 Mbps | 26.8 Mbps | 29.0 ms |
| 1440 | 120 fps | 64.7 Mbps | 64.7 Mbps | 25.3 ms |

1080、60 fps の複雑なシーンで、ビットレートだけを変えた結果です。

| ビットレート | 実使用量 | 遅延 |
|---|---|---|
| 10 | 9.9 Mbps | 25.5 ms |
| 0（自動：24） | 23.9 Mbps | 23.9 ms |
| 50 | 50.0 Mbps | 26.0 ms |
| 100 | 97.6 Mbps | 31.5 ms |

*遅延*は、フレームをキャプチャしてからスマートフォンの画面に表示されるまでの時間で、各測定の最後の 240 フレームの中央値です。スマートフォンは Galaxy S26 Ultra（1440 × 3120、120 Hz）、グラフィックスカードは GeForce RTX 4080 SUPER です。複雑なシーンは動きながら回る 700 個のキューブ、単純なシーンは Remote Demo です。遅延の大半はディスプレイの次の更新を待つ時間なので、測定ごとに 2–5 ms の差が出るのは正常です。

### どれを選ぶか

- まずは *Balanced* を使ってください。
- 動きをもっと滑らかにしたく、ゲームが 120 fps を出せるなら *Smooth*。
- 小さな文字や細い線を確認するなら *Sharp*。
- 遅い PC、ハブ、スマートフォンで映像がカクつくなら、*Custom* で 720、60 fps にするか、ビットレートを下げてください。
- 速い場面でブロック状のノイズが見えるなら、*Custom* でビットレートを 40–50 程度に上げてください。上げすぎても遅延が増えるだけです。

## トラブルシューティング

ウィンドウの **Environment** に問題が一覧表示され、その場で直せるものにはボタンが付きます。

| 問題 | 対処 |
|---|---|
| *Android tools not found* | Unity Hub でこのエディターに Android Build Support を追加 |
| *Connect a phone by USB* が消えない | USB デバッグ、ケーブル（充電専用のものもあります）、スマートフォンの USB モード（ファイル転送）を確認 |
| *Allow USB debugging* | スマートフォンに表示されたメッセージを確認 |
| `INSTALL_FAILED_UPDATE_INCOMPATIBLE` でインストールに失敗する | 署名の異なるアプリがインストール済みです。スマートフォンから Unity Remote を削除して、もう一度インストール |
| 映像が止まり、別のタブがゲームを隠しているとスマートフォンに表示される | Simulator または Game タブを前面に出す。Unity は隠れたタブを描画しません |
| 映像がカクつく | スマートフォンの省電力モードとリフレッシュレート、ゲーム自体の fps を確認。*Sharp* だけでカクつくなら *Balanced* を使用 |
| タッチが効かない | ゲームが `Input.touches` を使っていないか確認（下記参照） |

## 非対応

- iPhone、macOS と Linux のエディター、Wi-Fi、サウンド
- 複数のスマートフォンの同時使用。2 台以上接続した場合は 1 台だけを使用
- 旧 `Input.touches` と `Input.GetTouch`
- コードから `TouchScreenKeyboard.Open` で開くキーボード、`TouchScreenKeyboard.area` と `visible`
- 振動、カメラ、マイク、GPS
- `UnityEngine.SystemInfo` と `UnityEngine.Application` から読む端末の情報。これらは PC の値です。`UnityEngine.Device` にある同名のクラスがスマートフォンの値を返します

ゲームは PC 上で動作します。**性能、発熱、メモリ使用量は、スマートフォンでの実際のビルドで確認してください。**

未検証のもの：Direct3D 11 で動作するエディター、NVIDIA 以外のグラフィックスカード、Android 12 以前でのキーボードと戻るボタン。

## セキュリティ

エディターは PC 自身のアドレス（127.0.0.1）でのみ接続を受け付け、スマートフォンは USB デバッグを通してのみ接続します。アプリにはインターネットの権限がありません。ダウンロードしたアプリは、このパッケージに記載されたチェックサムと一致する場合にのみインストールされます。
