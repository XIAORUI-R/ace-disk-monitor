[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE Disk Monitor

A small Windows utility that shows the disk I/O of **ACE (AntiCheatExpert) related processes** in real time and alerts you when **abnormal writes** occur.

It only displays data from system process I/O counters — no injection, no hooking, no reading or writing other processes' memory, no loading or modifying drivers, and no administrator privileges required.

> ⚠️ **Disclaimer**
> This project only reads the I/O counters of local processes through system APIs. **It does not interact with games, anti-cheat components, or any security software**, and it has no affiliation whatsoever with Tencent or the official ACE team.
> Under some games' terms of service, using any third-party tool may be controversial; please assess the risks yourself and use it at your own risk.
> This project is provided under the MIT license "AS IS", without any express or implied warranty.

---

## Features

- **Automatic ACE process discovery**: process names matching `^(SGuard|ACE-|AntiCheatExpert)`, or executable paths containing `\AntiCheatExpert\`.
- **Sampling once per second**, with 4 metrics shown in real time:
  - Read speed (MB/s)
  - Write speed (MB/s)
  - Read IOPS (operations/sec)
  - Metadata operations (operations/sec, approximated with `OtherOperationCount`)
- **Alerts on writes only** (three kinds, red banner + alert sound + log):
  - **Sustained writes**: total writes across all ACE processes ≥ 10 MB/s for ≥ 3 consecutive seconds
  - **Burst writes**: a single ACE process writing ≥ 60 MB/s
  - **Cumulative writes**: ≥ 50 GB written in a single session (alerted only once per session)
  - Read speed, read IOPS, and metadata operations are **display-only, never alerted**: SSD lifespan is mainly determined by writes, reads cause almost no wear, and heavy reading is usually game loading or file verification.
- **Adaptive baseline**: during the first 60 seconds of each session it collects quiet samples (both reads and writes < 3 MB/s); with ≥ 20 samples, the effective threshold is raised to `max(default threshold, mean + 2.5×standard deviation)` to avoid false alarms from the machine's own I/O noise; with too few samples or a standard deviation of 0, it falls back to the default threshold.
- **Low-overhead sampling**: prefers a single kernel query via `NtQuerySystemInformation(SystemProcessInformation)` (about 3 ms) to get I/O counters for all system processes; at startup it self-checks the structure layout against its own process's `GetProcessIoCounters`, and on failure automatically falls back to WMI `Win32_Process` (about 50 ms). The "data source" line in the UI shows which path is actually in use.
- **UI**: top status bar (status dot / status text / data source / start-on-boot checkbox / clock), 4 metric cards, a read/write trend chart for the last 180 seconds, session info (process count, session duration, cumulative reads, cumulative writes, peak read, peak write, alert count), current threshold description, and ACE process details.
- **System tray resident**: clicking the window's close button only hides it to the tray; double-click the tray icon to restore; the tray context menu offers "显示主窗口 / 退出监控" (Show main window / Exit monitoring).
- **Single instance**: launching it again activates the existing window instead of opening a second one.
- **Start on boot**: checking the box writes to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value name `ACE硬盘监控`, value is the quoted full path of the exe); no administrator privileges needed.
- **Logging**: `%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log` (appended daily, kept for 30 days; alerts, session start/end, adaptive threshold updates, and exceptions are all recorded).
- **Global exception handling**: unhandled exceptions on both UI and non-UI threads are written to the log instead of showing a crash dialog.
- **Window scaling**: control positions and font sizes scale proportionally (minimum 720×520).
- **Zero dependencies**: only relies on the .NET Framework 4.x built into Windows, compiled from a single file; no .NET SDK / Visual Studio / PowerShell installation required.

## Interface

<!-- Save a screenshot as docs/screenshot.png after running, and uncomment the next line -->
<!-- ![screenshot](docs/screenshot.png) -->

| Area | Contents |
|---|---|
| Top status bar | Status light, status text (等待 ACE 进程… / 监控中 · ACE 进程数 n / ⚠ 检测到异常磁盘活动), data source, start-on-boot checkbox, current time |
| Metric cards | Read speed, write speed, read IOPS, metadata operations |
| Trend chart | Last 180 samples (about 180 seconds), cyan = reads, yellow = writes |
| Session info | Process count, session duration, cumulative reads, cumulative writes, peak read, peak write, alert count |
| Current thresholds | Shows the write alert thresholds currently in effect in real time (updated after adaptation) |
| ACE process details | Each ACE process's PID, read/write MB/s, metadata operations/sec |
| Alert banner | When triggered, appears at the top of the window in white text on red, with a system alert sound (re-alerts every 12 seconds while it persists) |

## Requirements

- Windows 10 / 11 x64 (using the built-in .NET Framework 4.x)
- No administrator privileges required
- The 32-bit branch only retains the structure offsets and is **unverified**; x64 is recommended

## Quick Start

### Option A: Run the compiled program directly

1. Double-click `build-exe.cmd` to generate `ACE-Disk-Monitor.exe` (or download the exe from Releases);
2. Double-click `ACE-Disk-Monitor.exe`;
3. Launch the game or wait for ACE processes to appear; the UI automatically switches to "监控中 · ACE 进程数 n" (Monitoring · n ACE processes);
4. Closing the window = minimizing to the tray; to exit completely, right-click the tray icon → "退出监控" (Exit monitoring).

### Option B: Compile manually from the command line

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

(`csc.exe` is the C# compiler from the .NET Framework 4.x built into Windows, located at `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`.)

### Regenerate the icon (optional)

```bat
python make-icon.py
```

Implemented with the pure Python standard library; outputs a multi-size `ace-monitor.ico` (16/32/48/64/128/256), no PIL required.

## Alert Rules and Thresholds

Threshold defaults live in the `MainForm` fields in `ace-monitor.cs`; three of them can be overridden in the registry under `HKCU\Software\AceDiskMonitor` (string or numeric values, restart to apply): `WriteSustainMBps` (sustained-write MB/s), `WriteSpikeMBps` (burst-write MB/s), `CumulativeGB` (cumulative-write GB). The tray context menu offers "Mute for 1 hour / Unmute"; the mute state is also stored in the registry.

| Field | Default | Description |
|---|---:|---|
| `Interval` | 1.0 | Sampling interval (seconds) |
| `WriteMBps` | 10.0 | Sustained-write threshold (MB/s, total across all ACE processes) |
| `WriteSustain` | 3 | Consecutive seconds the sustained-write threshold must be met |
| `SpikeMBps` | 60.0 | Burst-write threshold (single process, MB/s) |
| `TotalGB` | 50.0 | Cumulative-write alert threshold per session (GB) |
| `Adaptive` | true | Whether the adaptive baseline is enabled |
| `BaselineSec` | 60 | Seconds after session start used to collect quiet samples |
| Coefficient in `UpdateAdaptive` | 2.5σ | Effective threshold = `max(default threshold, mean + 2.5×standard deviation)`, at least 20 samples |

> Note: after adaptation, the burst-write threshold is `max(burst default, 6 × effective sustained-write threshold)` (default 10 MB/s → 60 MB/s); only "sustained writes / burst writes / cumulative writes" actually trigger alerts, while reads/scans/metadata are display-only.

## Directory Structure

```
ace-monitor.cs        Main program source (C# WinForms, single file, v2: alerts on writes only)
build-exe.cmd         One-click build script (calls the built-in .NET Framework 4.x csc.exe, outputs ACE-Disk-Monitor.exe)
ace-monitor.ico       Program icon
make-icon.py          Generates the icon with the pure standard library (Python 3)
legacy/               Early PowerShell version (v1, includes read/scan alerts, kept for reference)
  ace-monitor-ui.ps1      PowerShell + WinForms GUI version
  ace-monitor-ui.cmd      Launches the GUI version (with a console window)
  ace-disk-monitor.ps1    PowerShell console version (most complete parameters: self-test / timing / logging / System monitoring)
  ace-disk-monitor.cmd    Launch script (actually calls ace-monitor-ui.ps1)
```

## Legacy PowerShell Version (legacy/)

v1 is a pure PowerShell 5.1 implementation; no compilation needed, just open and edit:

- Sampling uses WMI `Win32_Process` (about 50 ms per round), with no fast kernel query path.
- **Alerts include read categories**: sustained reads (≥15 MB/s × 3), burst reads (single process ≥60 MB/s), read IOPS (≥1000 × 3), scanning (sustained reads + metadata ≥2000 ops/sec × 3, `-ScanMode`), cumulative **reads** (`-TotalGB`, default 4 GB), etc.

### GUI version

Double-click `legacy\ace-monitor-ui.cmd` (or `legacy\ace-disk-monitor.cmd`); the UI is similar to v2, but the threshold text covers the full read/write/scan set.

### Console version

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

Common parameters (see the `.PARAMETER` comments at the top of the script for full details):

| Parameter | Default | Description |
|---|---|---|
| `-Interval` | 1.0 | Sampling interval (seconds) |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | Sustained-read threshold (MB/s) and consecutive sample count |
| `-SpikeMBps` | 60 | Single-process burst-read threshold (MB/s) |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | Sustained-write threshold (MB/s) and consecutive sample count |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | Read IOPS threshold |
| `-TotalGB` | 4 | Cumulative **read** alert threshold per session (GB) |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | Metadata operations threshold (used for scan detection) |
| `-ScanMode` | true | Scan detection requires both sustained reads and the metadata threshold |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | Adaptive baseline: quiet samples in the first N seconds of a session (reads/writes < 3 MB/s) compute `mean + factor×standard deviation` |
| `-CooldownSec` | 12 | Repeat interval for the alert banner and sound (seconds) |
| `-DurationSec` | 0 | Exit automatically after N seconds (0 = run forever) |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | Optional: also monitor the I/O of `System` (PID 4) (enabled when >0) |
| `-LogDir` | `.\ace-monitor-logs` | Log directory (`ace-monitor-events.log`, `ace-monitor-samples.csv`) |
| `-NamePattern` / `-PathPattern` | See script | Regexes for identifying ACE processes |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | Mute / no color / only output events and alerts |
| `-SelfTest` / `-SelfTestScan` | — | Self-test mode: watches only the script itself and generates read/write/enumeration load to verify the alert chain; not for everyday monitoring |

> Note: in the legacy script the "cumulative alert" counts **cumulative reads**, unlike v2's "cumulative writes".

## Notes / Known Limitations

1. **Only user-mode I/O of ACE processes is counted**: processes whose name/path don't match are not included (if ACE is renamed, it will be missed); disk I/O issued on behalf by kernel drivers or `System` (PID 4) is **not visible** in the C# version (the legacy console version can observe System via `-SystemMBps`, but only coarsely).
2. **`OtherOperationCount` is only an approximation of "metadata operations"**: it includes FSCTL, device control, pipes, and all other non-read/write operations, so it is only a relative reference; in v2 it no longer participates in alerts.
3. **The fast kernel query depends on x64 structure offsets** (`SYSTEM_PROCESS_INFORMATION`: 0x38 / 0x50 / 0xD0, etc.). The program self-checks at startup; if a future Windows version changes the layout, it automatically falls back to WMI (shown in the UI's "data source") and won't crash, but sampling then costs more.
4. **Abnormal sampling intervals** (> 3×Interval, e.g. system sleep/stutter) discard that sample and rebuild the baseline, avoiding counting a long interval's byte delta as an instantaneous high speed.
5. **Close ≠ exit**: clicking the window's × only hides it to the tray; exit via the tray context menu; the program is single-instance.
6. **Unsigned exe warnings**: the first run may trigger SmartScreen or antivirus false positives (the program reads process I/O counters and writes the HKCU Run key). It is recommended to read the source first and compile it yourself with `build-exe.cmd`; the repository's default `.gitignore` ignores the compiled exe.
7. **No settings UI for thresholds**: the three write thresholds can be overridden via the registry (see "Alert Rules and Thresholds"); other parameters require editing the source and recompiling.
8. **Automatic log cleanup**: located in `%LOCALAPPDATA%\AceDiskMonitor\log\`, one file per day; logs older than 30 days are deleted at startup, and the same kind of exception is logged at most once per minute.
9. **Windows only**: macOS / Linux are not supported.
10. **`build-exe.cmd` is a pure ASCII script** (to avoid garbled text in cmd under different code pages); the output file is named `ACE-Disk-Monitor.exe` and can be renamed as needed; legacy's `ace-monitor-ui.ps1` is UTF-8 with BOM (required for PowerShell 5.1 to recognize Chinese).
11. **Compliance reminder**: when publishing on GitHub, keep the project positioned as a "disk I/O observation / SSD write-lifespan diagnostics" tool, and avoid descriptions like "bypass, crack, hide, counter anti-cheat"; do not commit any game files, drivers, or reverse-engineering materials.

## Development Tips

- To monitor other programs: modify the `NameRe` / `PathRe` regexes in `AceProcessSampler`, or add keywords to the `ExtraKeywords` string array (not currently exposed in the UI).
- To change alert logic/thresholds/UI: see the field area of `MainForm` (thresholds), `BuildUI()` (UI), and `ProcessSample()` (detection and refresh).
- To change the icon: edit `make-icon.py`, run `python make-icon.py`, then recompile.

## License

[MIT](LICENSE) © 2026 Lingxiaorui
