[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE ディスク監視（ACE Disk Monitor）

**ACE（AntiCheatExpert）関連プロセス** のディスク I/O をリアルタイムに表示し、**異常な書き込み**が発生したときに通知する Windows 用の小さなツールです。

システムのプロセス I/O カウンターを表示するだけです——インジェクションなし、Hook なし、他プロセスのメモリの読み書きなし、ドライバーの読み込み/変更なし、管理者権限も不要です。

> ⚠️ **免責事項**
> 本プロジェクトはシステム API を通じてローカルプロセスの I/O カウンターを読み取るだけであり、**ゲーム、アンチチートコンポーネント、その他のセキュリティソフトウェアとは一切やり取りしません**。Tencent / ACE 公式とは一切関係ありません。
> 一部のゲームの利用規約では、サードパーティ製ツールの使用自体が問題となる場合があります。リスクはご自身で評価し、自己責任でご使用ください。
> 本プロジェクトは MIT ライセンスのもと「現状のまま（AS IS）」で提供され、明示・黙示を問わずいかなる保証も伴いません。

---

## 機能

- **ACE プロセスの自動検出**：プロセス名が `^(SGuard|ACE-|AntiCheatExpert)` に一致するか、実行ファイルのパスに `\AntiCheatExpert\` が含まれるもの。
- **1 秒ごとのサンプリング**で、4 つの指標をリアルタイム表示：
  - 読み取り速度（MB/s）
  - 書き込み速度（MB/s）
  - 読み取り IOPS（回/秒）
  - メタデータ操作（回/秒、`OtherOperationCount` で近似）
- **書き込みのみアラート**（3 種類、赤いバナー + 通知音 + ログ）：
  - **持続的書き込み**：全 ACE プロセス合計の書き込みが ≥ 10 MB/s で ≥ 3 秒連続
  - **バースト書き込み**：単一の ACE プロセスの書き込みが ≥ 60 MB/s
  - **累積書き込み**：1 セッションの累積書き込みが ≥ 50 GB（セッションごとに 1 回だけ通知）
  - 読み取り速度、読み取り IOPS、メタデータ操作は**表示のみでアラートしません**：SSD の寿命は主に書き込みで決まり、読み取りではほとんど摩耗せず、大量の読み取りはたいていゲームの読み込みやファイル検証だからです。
- **適応的ベースライン**：各セッション開始後 60 秒以内に静かなサンプル（読み書きとも < 3 MB/s）を収集し、サンプル数が ≥ 20 の場合、有効な閾値を `max(デフォルト閾値, 平均 + 2.5×標準偏差)` まで引き上げて、マシン自体の I/O ノイズによる誤報を防ぎます。サンプル不足または標準偏差が 0 の場合はデフォルト閾値に戻ります。
- **低オーバーヘッドなサンプリング**：まず `NtQuerySystemInformation(SystemProcessInformation)` による 1 回のカーネルクエリ（約 3 ms）で全システムプロセスの I/O カウンターを取得します。起動時に自プロセスの `GetProcessIoCounters` と比較して構造体レイアウトを自己チェックし、失敗した場合は自動的に WMI `Win32_Process`（約 50 ms）にフォールバックします。UI の「データソース」行に、実際に使用中の経路が表示されます。
- **UI**：上部ステータスバー（ステータスドット / ステータステキスト / データソース / スタートアップ登録チェックボックス / 時刻）、4 つの指標カード、直近 180 秒の読み書きトレンドグラフ、セッション情報（プロセス数、セッション時間、累積読み取り、累積書き込み、ピーク読み取り、ピーク書き込み、アラート回数）、現在の閾値の説明、ACE プロセスの詳細。
- **タスクトレイ常駐**：ウィンドウの閉じるボタンを押してもトレイに隠れるだけです。トレイアイコンをダブルクリックで復元、トレイの右クリックメニューは「显示主窗口 / 退出监控」（メインウィンドウを表示 / 監視を終了）です。
- **シングルインスタンス**：再度起動すると既存のウィンドウがアクティブになり、2 つ目は開きません。
- **スタートアップ登録**：チェックすると `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` に書き込みます（値名 `ACE硬盘监控`、値は引用符付きの exe フルパス）。管理者権限は不要です。
- **ログ**：`%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log`（日ごとに追記。アラート、セッションの開始/終了、適応的閾値の更新、例外がすべて記録されます）。
- **グローバル例外処理**：UI スレッドと非 UI スレッドの未処理例外はどちらもログに書き込まれ、クラッシュダイアログは表示されません。
- **ウィンドウのスケーリング**：コントロールの位置とフォントサイズが比例してスケールします（最小 720×520）。
- **依存関係ゼロ**：Windows 標準の .NET Framework 4.x のみに依存し、単一ファイルでコンパイルできます。.NET SDK / Visual Studio / PowerShell のインストールは不要です。

## インターフェース

<!-- 実行後のスクリーンショットを docs/screenshot.png として保存し、次の行のコメントを外してください -->
<!-- ![screenshot](docs/screenshot.png) -->

| 領域 | 内容 |
|---|---|
| 上部ステータスバー | ステータスランプ、ステータステキスト（等待 ACE 进程… / 监控中 · ACE 进程数 n / ⚠ 检测到异常磁盘活动）、データソース、スタートアップ登録チェックボックス、現在時刻 |
| 指標カード | 読み取り速度、書き込み速度、読み取り IOPS、メタデータ操作 |
| トレンドグラフ | 直近 180 サンプル（約 180 秒）、シアン = 読み取り、黄 = 書き込み |
| セッション情報 | プロセス数、セッション時間、累積読み取り、累積書き込み、ピーク読み取り、ピーク書き込み、アラート回数 |
| 現在の閾値 | 現在有効な書き込みアラート閾値をリアルタイム表示（適応後に更新） |
| ACE プロセス詳細 | 各 ACE プロセスの PID、読み/書き MB/s、メタデータ操作/秒 |
| アラートバナー | 条件が満たされるとウィンドウ上部に赤地に白文字で表示され、システム通知音が鳴ります（継続中は 12 秒ごとに再通知） |

## 動作環境

- Windows 10 / 11 x64（標準の .NET Framework 4.x を使用）
- 管理者権限は不要
- 32 ビット版は構造体オフセットが残っているだけで**未検証**です。x64 の使用を推奨します

## クイックスタート

### 方法 A：コンパイル済みプログラムを直接実行

1. `build-exe.cmd` をダブルクリックして `ACE-Disk-Monitor.exe` を生成します（または Release の exe をダウンロード）；
2. `ACE-Disk-Monitor.exe` をダブルクリックします；
3. ゲームを起動するか ACE プロセスが現れるのを待つと、UI が自動的に「监控中 · ACE 进程数 n」（監視中 · ACE プロセス数 n）に切り替わります；
4. ウィンドウを閉じる = トレイに最小化。完全に終了するには、トレイアイコンを右クリック →「退出监控」（監視を終了）を選んでください。

### 方法 B：コマンドラインで手動コンパイル

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

（`csc.exe` は Windows 標準の .NET Framework 4.x の C# コンパイラで、`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\` にあります。）

### アイコンの再生成（任意）

```bat
python make-icon.py
```

純粋な Python 標準ライブラリで実装されており、マルチサイズの `ace-monitor.ico`（16/32/48/64/128/256）を出力します。PIL は不要です。

## アラートルールと閾値

閾値は現在 `ace-monitor.cs` の `MainForm` フィールドに書かれています（設定 UI / 設定ファイルはありません）。変更したら再コンパイルしてください。

| フィールド | デフォルト | 説明 |
|---|---:|---|
| `Interval` | 1.0 | サンプリング間隔（秒） |
| `WriteMBps` | 10.0 | 持続的書き込み閾値（MB/s、全 ACE プロセス合計） |
| `WriteSustain` | 3 | 持続的書き込みが連続して満たすべき秒数 |
| `SpikeMBps` | 60.0 | バースト書き込み閾値（単一プロセス、MB/s） |
| `TotalGB` | 50.0 | 1 セッションの累積書き込みアラート閾値（GB） |
| `Adaptive` | true | 適応的ベースラインを有効にするか |
| `BaselineSec` | 60 | セッション開始後に静かなサンプルを収集する秒数 |
| `UpdateAdaptive` 内の係数 | 2.5σ | 有効な閾値 = `max(デフォルト閾値, 平均 + 2.5×標準偏差)`、最低 20 サンプル |
| `ReadMBps` / `ReadSustain` | 15.0 / 3 | 読み取り系閾値（v2 ではアラートに参加せず、フィールドと表示のみ保持） |
| `ReadIOPS` / `IopsSustain` | 1000 / 3 | 読み取り IOPS 閾値（同上、アラートしません） |
| `MetaIOPS` / `MetaSustain` | 2000 / 3 | メタデータ操作閾値（同上、アラートしません） |
| `ScanMode` | true | 保持フィールド（同上、アラートしません） |

> 注：適応後、バースト書き込み閾値は `max(60, 3 × 有効な持続的読み取り閾値)` になります。実際にアラートを発するのは「持続的書き込み / バースト書き込み / 累積書き込み」だけです。

## ディレクトリ構成

```
ace-monitor.cs        メインプログラムのソース（C# WinForms、単一ファイル、v2：書き込みのみアラート）
build-exe.cmd         ワンクリックビルドスクリプト（標準の .NET Framework 4.x の csc.exe を呼び出し、ACE-Disk-Monitor.exe を出力）
ace-monitor.ico       プログラムアイコン
make-icon.py          純標準ライブラリでアイコンを生成（Python 3）
legacy/               初期の PowerShell 版（v1、読み取り/スキャン系アラートを含み、参考用に保持）
  ace-monitor-ui.ps1      PowerShell + WinForms GUI 版
  ace-monitor-ui.cmd      GUI 版を起動（コンソールウィンドウあり）
  ace-disk-monitor.ps1    PowerShell コンソール版（パラメータが最も充実：自己テスト / タイミング / ログ / System 監視）
  ace-disk-monitor.cmd    起動スクリプト（実際には ace-monitor-ui.ps1 を呼び出す）
```

## Legacy PowerShell 版（legacy/）

v1 は純粋な PowerShell 5.1 実装で、コンパイル不要、開いてそのまま編集できます：

- サンプリングには WMI `Win32_Process`（1 ラウンド約 50 ms）を使用し、カーネルの高速クエリ経路はありません。
- **アラートには読み取り系も含まれます**：持続的読み取り（≥15 MB/s × 3）、バースト読み取り（単一プロセス ≥60 MB/s）、読み取り IOPS（≥1000 × 3）、スキャン（持続的読み取り + メタデータ ≥2000 回/秒 × 3、`-ScanMode`）、累積**読み取り**（`-TotalGB`、デフォルト 4 GB）など。

### GUI 版

`legacy\ace-monitor-ui.cmd`（または `legacy\ace-disk-monitor.cmd`）をダブルクリックします。UI は v2 に似ていますが、閾値の文言は読み取り/書き込み/スキャンのフルセットです。

### コンソール版

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

よく使うパラメータ（詳細はスクリプト冒頭の `.PARAMETER` コメントを参照）：

| パラメータ | デフォルト | 説明 |
|---|---|---|
| `-Interval` | 1.0 | サンプリング間隔（秒） |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | 持続的読み取り閾値（MB/s）と連続サンプル数 |
| `-SpikeMBps` | 60 | 単一プロセスのバースト読み取り閾値（MB/s） |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | 持続的書き込み閾値（MB/s）と連続サンプル数 |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | 読み取り IOPS 閾値 |
| `-TotalGB` | 4 | 1 セッションの累積**読み取り**アラート閾値（GB） |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | メタデータ操作閾値（スキャン判定用） |
| `-ScanMode` | true | スキャン判定には持続的読み取りとメタデータ閾値の両方が必要 |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | 適応的ベースライン：セッション開始後 N 秒の静かなサンプル（読み書き < 3 MB/s）で `平均 + 係数×標準偏差` を計算 |
| `-CooldownSec` | 12 | アラートバナーと通知音の繰り返し間隔（秒） |
| `-DurationSec` | 0 | N 秒実行後に自動終了（0 = ずっと実行） |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | 任意：`System`（PID 4）の I/O も監視（>0 で有効） |
| `-LogDir` | `.\ace-monitor-logs` | ログディレクトリ（`ace-monitor-events.log`、`ace-monitor-samples.csv`） |
| `-NamePattern` / `-PathPattern` | スクリプト参照 | ACE プロセス識別用の正規表現 |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | 消音 / 色なし / イベントとアラートのみ出力 |
| `-SelfTest` / `-SelfTestScan` | — | 自己テストモード：スクリプト自身だけを監視し、読み書き/列挙の負荷を生成してアラート経路を検証。日常の監視には使いません |

> 注：legacy スクリプトの「累積アラート」は**累積読み取り**を数えるもので、v2 の「累積書き込み」とは異なります。

## 注意事項 / 既知の制限

1. **ACE プロセスのユーザーモード I/O のみを集計**：名前/パスが一致しないプロセスは含まれません（ACE が改名されると見逃します）。カーネルドライバーや `System`（PID 4）が代行するディスク I/O は C# 版では**見えません**（legacy コンソール版では `-SystemMBps` で System をついでに観察できますが、粗い粒度です）。
2. **`OtherOperationCount` は「メタデータ操作」の近似に過ぎません**：FSCTL、デバイス制御、パイプなど読み/書き以外のすべての操作を含むため、相対的な参考にしかなりません。v2 ではアラートに参加しなくなりました。
3. **カーネルの高速クエリは x64 構造体オフセットに依存します**（`SYSTEM_PROCESS_INFORMATION`：0x38 / 0x50 / 0xD0 など）。プログラムは起動時に自己チェックします。将来の Windows バージョンでレイアウトが変わっても、自動的に WMI にフォールバックし（UI の「データソース」に表示）、クラッシュはしませんが、サンプリングコストは高くなります。
4. **サンプリング間隔の異常**（> 3×Interval、システムのスリープ/カクつきなど）では、そのサンプルを破棄してベースラインを再構築し、長い間隔のバイト差を瞬間的な高速と誤認しないようにします。
5. **閉じる ≠ 終了**：ウィンドウの × を押してもトレイに隠れるだけです。終了はトレイの右クリックメニューから。プログラムはシングルインスタンスです。
6. **未署名 exe の警告**：初回実行時に SmartScreen やアンチウイルスの誤検知が起きる場合があります（プログラムはプロセス I/O カウンターを読み、HKCU の Run キーを書きます）。まずソースを確認し、`build-exe.cmd` で自分でコンパイルすることを推奨します。リポジトリのデフォルト `.gitignore` はコンパイル済み exe を無視します。
7. **閾値はソースにハードコード**：v2 には設定 UI / 設定ファイルがありません。閾値を変えるには `ace-monitor.cs` を編集して再コンパイルが必要です。
8. **ログは自動削除されません**：`%LOCALAPPDATA%\AceDiskMonitor\log\` に 1 日 1 ファイルで保存されます。定期的に自分で削除してください。
9. **Windows のみ**：macOS / Linux はサポートしていません。
10. **`build-exe.cmd` は純 ASCII スクリプトです**（コードページの違いによる cmd の文字化けを避けるため）。出力ファイル名は `ACE-Disk-Monitor.exe` で、必要に応じて変更できます。legacy の `ace-monitor-ui.ps1` は UTF-8 with BOM です（PowerShell 5.1 が中国語を認識するために必要）。
11. **コンプライアンス上の注意**：GitHub で公開する際は、プロジェクトを「ディスク I/O 観察 / SSD 書き込み寿命診断」ツールとして位置づけ、「回避、クラック、隠蔽、アンチチートへの対抗」といった表現を避けてください。ゲームファイル、ドライバー、リバースエンジニアリング資料はコミットしないでください。

## 開発のヒント

- 他のプログラムを監視したい場合：`AceProcessSampler` 内の `NameRe` / `PathRe` 正規表現を変更するか、`ExtraKeywords` 文字列配列にキーワードを追加してください（現在 UI には公開されていません）。
- アラートロジック/閾値/UI を変更したい場合：`MainForm` のフィールド領域（閾値）、`BuildUI()`（UI）、`ProcessSample()`（判定と更新）を参照してください。
- アイコンを変更したい場合：`make-icon.py` を編集し、`python make-icon.py` を実行してから再コンパイルしてください。

## ライセンス

[MIT](LICENSE) © 2026 Lingxiaorui
