[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE 硬碟監控（ACE Disk Monitor）

一個 Windows 小工具：即時查看 **ACE（AntiCheatExpert）相關行程** 的磁碟 I/O，並在出現**異常寫入**時提醒你。

它只用系統行程 I/O 計數器做展示——不注入、不 Hook、不讀寫其他行程記憶體、不載入/修改驅動程式，也不需要系統管理員權限。

> ⚠️ **免責聲明**
> 本專案僅透過系統 API 讀取本機行程的 I/O 計數器，**不與遊戲、反作弊元件或任何安全軟體互動**，與騰訊 / ACE 官方無任何關聯。
> 在部分遊戲的服務條款下，使用任何第三方工具都可能存在爭議，請自行評估並承擔使用風險。
> 本專案按 MIT 授權「按原樣（AS IS）」提供，不附帶任何明示或暗示的擔保。

---

## 功能特性

- **自動發現 ACE 行程**：行程名稱符合 `^(SGuard|ACE-|AntiCheatExpert)`，或可執行檔路徑包含 `\AntiCheatExpert\`。
- **每秒一次取樣**，介面即時顯示 4 個指標：
  - 讀取速度（MB/s）
  - 寫入速度（MB/s）
  - 讀取 IOPS（次/秒）
  - 中繼資料操作（次/秒，用 `OtherOperationCount` 近似）
- **只對寫入警報**（三種，紅色橫幅 + 提示音 + 日誌）：
  - **持續寫入**：全部 ACE 行程合計寫入 ≥ 10 MB/s 且連續 ≥ 3 秒
  - **突發寫入**：單個 ACE 行程寫入 ≥ 60 MB/s
  - **累計寫入**：單次工作階段累計寫入 ≥ 50 GB（每次工作階段只報一次）
  - 讀取速度、讀取 IOPS、中繼資料操作**只顯示、不警報**：SSD 壽命主要由寫入決定，讀取幾乎不產生磨損，大量讀取多為遊戲載入或檔案驗證。
- **自適應基準**：每次工作階段開始後的 60 秒內收集安靜樣本（讀寫均 < 3 MB/s）；樣本數 ≥ 20 時，有效門檻提高到 `max(預設門檻, 平均值 + 2.5×標準差)`，避免因機器本身 I/O 雜訊誤報；樣本不足或標準差為 0 時退回預設門檻。
- **低開銷取樣**：優先用 `NtQuerySystemInformation(SystemProcessInformation)` 一次核心查詢（約 3 ms）取得全系統行程 I/O 計數；啟動時用自身行程的 `GetProcessIoCounters` 對比做結構體布局自我檢查，失敗自動退回 WMI `Win32_Process`（約 50 ms）。介面「資料來源」一行會顯示目前實際使用的路徑。
- **介面**：頂部狀態列（狀態圓點 / 狀態文字 / 資料來源 / 開機自動啟動核取方塊 / 時間）、4 個指標卡、最近 180 秒讀寫趨勢圖、工作階段資訊（行程數、工作階段時長、累計讀取、累計寫入、峰值讀取、峰值寫入、警報次數）、目前門檻說明、ACE 行程明細。
- **系統匣常駐**：點視窗關閉按鈕只是隱藏到系統匣；雙擊系統匣圖示還原；系統匣右鍵選單「显示主窗口 / 退出监控」。
- **單一執行個體**：重複啟動會啟用既有視窗，不會開第二個。
- **開機自動啟動**：勾選即寫入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（值名 `ACE硬盘监控`，值為帶引號的 exe 完整路徑），無需系統管理員權限。
- **日誌**：`%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log`（按天附加；警報、工作階段起止、自適應門檻更新、例外都會記錄）。
- **全域例外處理**：UI 執行緒與非 UI 執行緒的未處理例外均寫入日誌，不彈出當機對話方塊。
- **視窗縮放**：控制項位置與字型大小按比例縮放（最小 720×520）。
- **零相依性**：僅依賴 Windows 內建的 .NET Framework 4.x，單檔案編譯，不需要安裝 .NET SDK / Visual Studio / PowerShell。

## 介面

<!-- 執行後截圖儲存為 docs/screenshot.png，並取消下一行註解 -->
<!-- ![screenshot](docs/screenshot.png) -->

| 區域 | 內容 |
|---|---|
| 頂部狀態列 | 狀態燈、狀態文字（等待 ACE 进程… / 监控中 · ACE 进程数 n / ⚠ 检测到异常磁盘活动）、資料來源、開機自動啟動核取方塊、目前時間 |
| 指標卡 | 讀取速度、寫入速度、讀取 IOPS、中繼資料操作 |
| 趨勢圖 | 最近 180 個取樣點（約 180 秒），青色 = 讀取，黃色 = 寫入 |
| 工作階段資訊 | 行程數、工作階段時長、累計讀取、累計寫入、峰值讀取、峰值寫入、警報次數 |
| 目前門檻 | 即時顯示目前生效的寫入警報門檻（自適應後會更新） |
| ACE 行程明細 | 每個 ACE 行程的 PID、讀/寫 MB/s、中繼資料操作/秒 |
| 警報橫幅 | 條件觸發時出現在視窗頂部紅底白字，並伴隨系統提示音（持續期間每 12 秒重報一次） |

## 執行環境

- Windows 10 / 11 x64（使用系統內建的 .NET Framework 4.x）
- 不需要系統管理員權限
- 32 位元分支僅保留了結構體偏移，**未經驗證**，建議只用 x64

## 快速開始

### 方式 A：直接執行編譯好的程式

1. 雙擊 `build-exe.cmd` 產生 `ACE-Disk-Monitor.exe`（或下載 Release 裡的 exe）；
2. 雙擊 `ACE-Disk-Monitor.exe`；
3. 啟動遊戲或等 ACE 行程出現，介面會自動進入「监控中 · ACE 进程数 n」；
4. 關閉視窗 = 縮小到系統匣；要徹底結束請右鍵系統匣圖示 →「退出监控」。

### 方式 B：命令列手動編譯

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

（`csc.exe` 是 Windows 內建 .NET Framework 4.x 的 C# 編譯器，位於 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`。）

### 重新產生圖示（可選）

```bat
python make-icon.py
```

純 Python 標準函式庫實作，輸出多尺寸 `ace-monitor.ico`（16/32/48/64/128/256），無需 PIL。

## 警報規則與門檻

門檻目前寫在 `ace-monitor.cs` 的 `MainForm` 欄位裡（沒有設定介面/設定檔），修改後重新編譯即可。

| 欄位 | 預設值 | 說明 |
|---|---:|---|
| `Interval` | 1.0 | 取樣間隔（秒） |
| `WriteMBps` | 10.0 | 持續寫入門檻（MB/s，全部 ACE 行程合計） |
| `WriteSustain` | 3 | 持續寫入需連續達到的秒數 |
| `SpikeMBps` | 60.0 | 突發寫入門檻（單一行程，MB/s） |
| `TotalGB` | 50.0 | 單次工作階段累計寫入警報門檻（GB） |
| `Adaptive` | true | 是否啟用自適應基準 |
| `BaselineSec` | 60 | 工作階段開始後用於收集安靜樣本的秒數 |
| `UpdateAdaptive` 裡係數 | 2.5σ | 有效門檻 = `max(預設門檻, 平均值 + 2.5×標準差)`，最少 20 個樣本 |
| `ReadMBps` / `ReadSustain` | 15.0 / 3 | 讀取類門檻（v2 已不參與警報，僅保留欄位與顯示） |
| `ReadIOPS` / `IopsSustain` | 1000 / 3 | 讀取 IOPS 門檻（同上，不參與警報） |
| `MetaIOPS` / `MetaSustain` | 2000 / 3 | 中繼資料操作門檻（同上，不參與警報） |
| `ScanMode` | true | 保留欄位（同上，不參與警報） |

> 說明：自適應後，突發寫入門檻取 `max(60, 3 × 有效持續讀取門檻)`；只有「持續寫入 / 突發寫入 / 累計寫入」會真正觸發警報。

## 目錄結構

```
ace-monitor.cs        主程式原始碼（C# WinForms，單檔案，v2：只對寫入警報）
build-exe.cmd         一鍵編譯腳本（呼叫系統內建 .NET Framework 4.x 的 csc.exe，輸出 ACE-Disk-Monitor.exe）
ace-monitor.ico       程式圖示
make-icon.py          純標準函式庫產生圖示（Python 3）
legacy/               早期 PowerShell 版本（v1，含讀取/掃描類警報，保留作參考）
  ace-monitor-ui.ps1      PowerShell + WinForms 圖形介面版
  ace-monitor-ui.cmd      啟動 GUI 版（有主控台視窗）
  ace-disk-monitor.ps1    PowerShell 主控台版（參數最全：自我檢查 / 定時 / 日誌 / System 監控）
  ace-disk-monitor.cmd    啟動腳本（實際呼叫 ace-monitor-ui.ps1）
```

## Legacy PowerShell 版本（legacy/）

v1 是純 PowerShell 5.1 實作，不需要編譯，打開就能改：

- 取樣用 WMI `Win32_Process`（每輪約 50 ms），沒有核心快速查詢路徑。
- **警報包含讀取類**：持續讀取（≥15 MB/s × 3）、突發讀取（單一行程 ≥60 MB/s）、讀取 IOPS（≥1000 × 3）、掃描（持續讀取 + 中繼資料 ≥2000 次/秒 × 3，`-ScanMode`）、累計**讀取**（`-TotalGB`，預設 4 GB）等。

### 圖形介面版

雙擊 `legacy\ace-monitor-ui.cmd`（或 `legacy\ace-disk-monitor.cmd`），介面與 v2 類似，但門檻文案是讀取/寫入/掃描全套。

### 主控台版

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

常用參數（完整說明見腳本開頭 `.PARAMETER` 註解）：

| 參數 | 預設 | 說明 |
|---|---|---|
| `-Interval` | 1.0 | 取樣間隔（秒） |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | 持續讀取門檻（MB/s）與連續樣本數 |
| `-SpikeMBps` | 60 | 單一行程突發讀取門檻（MB/s） |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | 持續寫入門檻（MB/s）與連續樣本數 |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | 讀取 IOPS 門檻 |
| `-TotalGB` | 4 | 單一工作階段累計**讀取**警報門檻（GB） |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | 中繼資料操作門檻（掃描判定用） |
| `-ScanMode` | true | 掃描判定需同時滿足持續讀取與中繼資料門檻 |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | 自適應基準：工作階段前 N 秒安靜樣本（讀寫 < 3 MB/s）計算 `平均值 + 係數×標準差` |
| `-CooldownSec` | 12 | 警報橫幅與提示音的重複間隔（秒） |
| `-DurationSec` | 0 | 執行 N 秒後自動結束（0 = 一直執行） |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | 可選：同時監控 `System`（PID 4）的 I/O（>0 時啟用） |
| `-LogDir` | `.\ace-monitor-logs` | 日誌目錄（`ace-monitor-events.log`、`ace-monitor-samples.csv`） |
| `-NamePattern` / `-PathPattern` | 見腳本 | ACE 行程識別正規表示式 |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | 靜音 / 無色 / 只輸出事件與警報 |
| `-SelfTest` / `-SelfTestScan` | — | 自我檢查模式：只看腳本自身並製造讀寫/列舉負載，用於驗證警報鏈路，不用於日常監控 |

> 注意：legacy 腳本裡「累計警報」統計的是**累計讀取**，與 v2 的「累計寫入」不同。

## 注意事項 / 已知限制

1. **只統計 ACE 行程使用者態的 I/O**：行程名稱/路徑比對不到的行程不會被計入（若 ACE 改名會漏）；核心驅動程式或 `System`（PID 4）代發的磁碟 I/O 在 C# 版中**看不到**（legacy 主控台版可用 `-SystemMBps` 順帶觀察 System，但只是粗粒度）。
2. **`OtherOperationCount` 只是「中繼資料操作」的近似**：它包含 FSCTL、裝置控制、管道等所有非讀/寫操作，只能作相對參考；在 v2 中它已不參與警報。
3. **核心快速查詢依賴 x64 結構體偏移**（`SYSTEM_PROCESS_INFORMATION`：0x38 / 0x50 / 0xD0 等）。程式啟動時會自我檢查；若未來的 Windows 版本改了布局，會自動退回 WMI（介面「資料來源」會顯示），不會當機，但此時取樣成本更高。
4. **取樣間隔異常**（> 3×Interval，例如系統休眠/卡頓）時會捨棄該次樣本並重建基準，避免把長間隔的位元組差算成瞬時高速度。
5. **關閉 ≠ 結束**：點視窗的 × 只是隱藏到系統匣，結束請用系統匣右鍵選單；程式為單一執行個體。
6. **未簽署 exe 提示**：首次執行可能觸發 SmartScreen 或防毒軟體誤報（程式讀取行程 I/O 計數器、寫 HKCU 的 Run 鍵）。建議先看原始碼再自行用 `build-exe.cmd` 編譯；儲存庫預設 `.gitignore` 忽略編譯產物 exe。
7. **門檻寫死在原始碼**：v2 無設定介面/設定檔，改門檻需修改 `ace-monitor.cs` 後重新編譯。
8. **日誌不自動清理**：位於 `%LOCALAPPDATA%\AceDiskMonitor\log\`，按天一個檔案，需自行定期刪除。
9. **僅 Windows**：不支援 macOS / Linux。
10. **`build-exe.cmd` 為純 ASCII 腳本**（避免不同字碼頁的 cmd 亂碼），輸出檔名為 `ACE-Disk-Monitor.exe`，可按需改名；legacy 的 `ace-monitor-ui.ps1` 為 UTF-8 with BOM（PowerShell 5.1 識別中文所需）。
11. **合規提醒**：在 GitHub 公開時請注意專案定位為「磁碟 I/O 觀察/SSD 寫入壽命診斷」工具，避免出現「繞過、破解、隱藏、對抗反作弊」等描述；不要提交任何遊戲檔案、驅動程式或逆向資料。

## 二次開發提示

- 想監控其他程式：修改 `AceProcessSampler` 中的 `NameRe` / `PathRe` 正規表示式，或往 `ExtraKeywords` 字串陣列裡加關鍵字（目前未暴露到介面）。
- 想改警報邏輯/門檻/UI：看 `MainForm` 的欄位區（門檻）、`BuildUI()`（介面）、`ProcessSample()`（判定與重新整理）。
- 想換圖示：改 `make-icon.py` 後執行 `python make-icon.py`，再重新編譯。

## 授權

[MIT](LICENSE) © 2026 Lingxiaorui
