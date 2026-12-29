[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE 硬盘监控（ACE Disk Monitor）

一个 Windows 小工具：实时查看 **ACE（AntiCheatExpert）相关进程** 的磁盘 I/O，并在出现**异常写入**时提醒你。

它只用系统进程 I/O 计数器做展示——不注入、不 Hook、不读写其他进程内存、不加载/修改驱动，也不需要管理员权限。

> ⚠️ **免责声明**
> 本项目仅通过系统 API 读取本机进程的 I/O 计数器，**不与游戏、反作弊组件或任何安全软件交互**，与腾讯 / ACE 官方无任何关联。
> 在部分游戏的服务条款下，使用任何第三方工具都可能存在争议，请自行评估并承担使用风险。
> 本项目按 MIT 协议「按原样（AS IS）」提供，不附带任何明示或暗示的担保。

---

## 功能特性

- **自动发现 ACE 进程**：进程名匹配 `^(SGuard|ACE-|AntiCheatExpert)`，或可执行文件路径包含 `\AntiCheatExpert\`。
- **每秒一次采样**，界面实时显示 4 个指标：
  - 读取速度（MB/s）
  - 写入速度（MB/s）
  - 读取 IOPS（次/秒）
  - 元数据操作（次/秒，用 `OtherOperationCount` 近似）
- **只对写入报警**（三种，红色横幅 + 提示音 + 日志）：
  - **持续写入**：全部 ACE 进程合计写入 ≥ 10 MB/s 且连续 ≥ 3 秒
  - **突发写入**：单个 ACE 进程写入 ≥ 60 MB/s
  - **累计写入**：单次会话累计写入 ≥ 50 GB（每次会话只报一次）
  - 读取速度、读取 IOPS、元数据操作**只显示、不报警**：SSD 寿命主要由写入决定，读取几乎不产生磨损，大量读取多为游戏加载或文件校验。
- **自适应基线**：每次会话开始后的 60 秒内收集安静样本（读写均 < 3 MB/s）；样本数 ≥ 20 时，有效阈值抬高到 `max(默认阈值, 均值 + 2.5×标准差)`，避免因机器本身 I/O 噪声误报；样本不足或标准差为 0 时退回默认阈值。
- **低开销采样**：优先用 `NtQuerySystemInformation(SystemProcessInformation)` 一次内核查询（约 3 ms）拿全系统进程 I/O 计数；启动时用自身进程的 `GetProcessIoCounters` 对比做结构体布局自检，失败自动回退 WMI `Win32_Process`（约 50 ms）。界面「数据来源」一行会显示当前实际使用的路径。
- **界面**：顶部状态栏（状态圆点 / 状态文字 / 数据来源 / 开机自启动复选框 / 时间）、4 个指标卡、最近 180 秒读写趋势图、会话信息（进程数、会话时长、累计读取、累计写入、峰值读取、峰值写入、报警次数）、当前阈值说明、ACE 进程明细。
- **托盘常驻**：点窗口关闭按钮只是隐藏到托盘；双击托盘图标恢复；托盘右键菜单「显示主窗口 / 退出监控」。
- **单实例**：重复启动会激活已有窗口，不会开第二个。
- **开机自启动**：勾选即写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（值名 `ACE硬盘监控`，值为带引号的 exe 完整路径），无需管理员权限。
- **日志**：`%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log`（按天追加；报警、会话起止、自适应阈值更新、异常都会记录）。
- **全局异常处理**：UI 线程与非 UI 线程的未处理异常均写入日志，不弹崩溃框。
- **窗口缩放**：控件位置与字号按比例缩放（最小 720×520）。
- **零依赖**：仅依赖 Windows 自带的 .NET Framework 4.x，单文件编译，不需要安装 .NET SDK / Visual Studio / PowerShell。

## 界面

<!-- 运行后截图保存为 docs/screenshot.png，并取消下一行注释 -->
<!-- ![screenshot](docs/screenshot.png) -->

| 区域 | 内容 |
|---|---|
| 顶部状态栏 | 状态灯、状态文字（等待 ACE 进程… / 监控中 · ACE 进程数 n / ⚠ 检测到异常磁盘活动）、数据来源、开机自启动复选框、当前时间 |
| 指标卡 | 读取速度、写入速度、读取 IOPS、元数据操作 |
| 趋势图 | 最近 180 个采样点（约 180 秒），青色 = 读取，黄色 = 写入 |
| 会话信息 | 进程数、会话时长、累计读取、累计写入、峰值读取、峰值写入、报警次数 |
| 当前阈值 | 实时显示当前生效的写入报警阈值（自适应后会更新） |
| ACE 进程明细 | 每个 ACE 进程的 PID、读/写 MB/s、元数据操作/秒 |
| 报警横幅 | 条件触发时出现在窗口顶部红底白字，并伴随系统提示音（持续期间每 12 秒重报一次） |

## 运行环境

- Windows 10 / 11 x64（使用系统自带的 .NET Framework 4.x）
- 不需要管理员权限
- 32 位分支仅保留了结构体偏移，**未经验证**，建议只用 x64

## 快速开始

### 方式 A：直接运行编译好的程序

1. 双击 `build-exe.cmd` 生成 `ACE-Disk-Monitor.exe`（或下载 Release 里的 exe）；
2. 双击 `ACE-Disk-Monitor.exe`；
3. 启动游戏或等 ACE 进程出现，界面会自动进入「监控中 · ACE 进程数 n」；
4. 关闭窗口 = 缩小到托盘；要彻底退出请右键托盘图标 →「退出监控」。

### 方式 B：命令行手动编译

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

（`csc.exe` 是 Windows 自带 .NET Framework 4.x 的 C# 编译器，位于 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`。）

### 重新生成图标（可选）

```bat
python make-icon.py
```

纯 Python 标准库实现，输出多尺寸 `ace-monitor.ico`（16/32/48/64/128/256），无需 PIL。

## 报警规则与阈值

阈值目前写在 `ace-monitor.cs` 的 `MainForm` 字段里（没有设置界面/配置文件），修改后重新编译即可。

| 字段 | 默认值 | 说明 |
|---|---:|---|
| `Interval` | 1.0 | 采样间隔（秒） |
| `WriteMBps` | 10.0 | 持续写入阈值（MB/s，全部 ACE 进程合计） |
| `WriteSustain` | 3 | 持续写入需连续达到的秒数 |
| `SpikeMBps` | 60.0 | 突发写入阈值（单进程，MB/s） |
| `TotalGB` | 50.0 | 单次会话累计写入报警阈值（GB） |
| `Adaptive` | true | 是否启用自适应基线 |
| `BaselineSec` | 60 | 会话开始后用于收集安静样本的秒数 |
| `UpdateAdaptive` 里系数 | 2.5σ | 有效阈值 = `max(默认阈值, 均值 + 2.5×标准差)`，最少 20 个样本 |
| `ReadMBps` / `ReadSustain` | 15.0 / 3 | 读取类阈值（v2 已不参与报警，仅保留字段与显示） |
| `ReadIOPS` / `IopsSustain` | 1000 / 3 | 读取 IOPS 阈值（同上，不参与报警） |
| `MetaIOPS` / `MetaSustain` | 2000 / 3 | 元数据操作阈值（同上，不参与报警） |
| `ScanMode` | true | 保留字段（同上，不参与报警） |

> 说明：自适应后，突发写入阈值取 `max(60, 3 × 有效持续读取阈值)`；只有「持续写入 / 突发写入 / 累计写入」会真正触发报警。

## 目录结构

```
ace-monitor.cs        主程序源码（C# WinForms，单文件，v2：只对写入报警）
build-exe.cmd         一键编译脚本（调用系统自带 .NET Framework 4.x 的 csc.exe，输出 ACE-Disk-Monitor.exe）
ace-monitor.ico       程序图标
make-icon.py          纯标准库生成图标（Python 3）
legacy/               早期 PowerShell 版本（v1，含读取/扫描类报警，保留作参考）
  ace-monitor-ui.ps1      PowerShell + WinForms 图形界面版
  ace-monitor-ui.cmd      启动 GUI 版（有控制台窗口）
  ace-disk-monitor.ps1    PowerShell 控制台版（参数最全：自检 / 定时 / 日志 / System 监控）
  ace-disk-monitor.cmd    启动脚本（实际调用 ace-monitor-ui.ps1）
```

## Legacy PowerShell 版本（legacy/）

v1 是纯 PowerShell 5.1 实现，不需要编译，打开就能改：

- 采样用 WMI `Win32_Process`（每轮约 50 ms），没有内核快查路径。
- **报警包含读取类**：持续读取（≥15 MB/s × 3）、突发读取（单进程 ≥60 MB/s）、读取 IOPS（≥1000 × 3）、扫描（持续读取 + 元数据 ≥2000 次/秒 × 3，`-ScanMode`）、累计**读取**（`-TotalGB`，默认 4 GB）等。

### 图形界面版

双击 `legacy\ace-monitor-ui.cmd`（或 `legacy\ace-disk-monitor.cmd`），界面与 v2 类似，但阈值文案是读取/写入/扫描全套。

### 控制台版

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

常用参数（完整说明见脚本头部 `.PARAMETER` 注释）：

| 参数 | 默认 | 说明 |
|---|---|---|
| `-Interval` | 1.0 | 采样间隔（秒） |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | 持续读取阈值（MB/s）与连续样本数 |
| `-SpikeMBps` | 60 | 单进程突发读取阈值（MB/s） |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | 持续写入阈值（MB/s）与连续样本数 |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | 读取 IOPS 阈值 |
| `-TotalGB` | 4 | 单会话累计**读取**报警阈值（GB） |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | 元数据操作阈值（扫描判定用） |
| `-ScanMode` | true | 扫描判定需同时满足持续读取与元数据阈值 |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | 自适应基线：会话前 N 秒安静样本（读写 < 3 MB/s）计算 `均值 + 系数×标准差` |
| `-CooldownSec` | 12 | 报警横幅与提示音的重复间隔（秒） |
| `-DurationSec` | 0 | 运行 N 秒后自动退出（0 = 一直运行） |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | 可选：同时监控 `System`（PID 4）的 I/O（>0 时启用） |
| `-LogDir` | `.\ace-monitor-logs` | 日志目录（`ace-monitor-events.log`、`ace-monitor-samples.csv`） |
| `-NamePattern` / `-PathPattern` | 见脚本 | ACE 进程识别正则 |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | 静音 / 无色 / 只输出事件与报警 |
| `-SelfTest` / `-SelfTestScan` | — | 自检模式：只看脚本自身并制造读写/枚举负载，用于验证报警链路，不用于日常监控 |

> 注意：legacy 脚本里「累计报警」统计的是**累计读取**，与 v2 的「累计写入」不同。

## 注意事项 / 已知限制

1. **只统计 ACE 进程用户态的 I/O**：进程名/路径匹配不到的进程不会被计入（若 ACE 改名会漏）；内核驱动或 `System`（PID 4）代发的磁盘 I/O 在 C# 版中**看不到**（legacy 控制台版可用 `-SystemMBps` 顺带观察 System，但只是粗粒度）。
2. **`OtherOperationCount` 只是「元数据操作」的近似**：它包含 FSCTL、设备控制、管道等所有非读/写操作，只能作相对参考；在 v2 中它已不参与报警。
3. **内核快查依赖 x64 结构体偏移**（`SYSTEM_PROCESS_INFORMATION`：0x38 / 0x50 / 0xD0 等）。程序启动时会自检；若未来的 Windows 版本改了布局，会自动回退到 WMI（界面「数据来源」会显示），不会崩溃，但此时采样成本更高。
4. **采样间隔异常**（> 3×Interval，例如系统休眠/卡顿）时会丢弃该次样本并重建基线，避免把长间隔的字节差算成瞬时高速度。
5. **关闭 ≠ 退出**：点窗口的 × 只是隐藏到托盘，退出请用托盘右键菜单；程序为单实例。
6. **未签名 exe 提示**：首次运行可能触发 SmartScreen 或杀软误报（程序读取进程 I/O 计数器、写 HKCU 的 Run 键）。建议先看源码再自行用 `build-exe.cmd` 编译；仓库默认 `.gitignore` 忽略编译产物 exe。
7. **阈值写死在源码**：v2 无设置界面/配置文件，改阈值需修改 `ace-monitor.cs` 后重新编译。
8. **日志不自动清理**：位于 `%LOCALAPPDATA%\AceDiskMonitor\log\`，按天一个文件，需自行定期删除。
9. **仅 Windows**：不支持 macOS / Linux。
10. **`build-exe.cmd` 为纯 ASCII 脚本**（避免不同代码页的 cmd 乱码），输出文件名为 `ACE-Disk-Monitor.exe`，可按需改名；legacy 的 `ace-monitor-ui.ps1` 为 UTF-8 with BOM（PowerShell 5.1 识别中文所需）。
11. **合规提醒**：在 GitHub 公开时请注意项目定位为「磁盘 I/O 观察/SSD 写入寿命诊断」工具，避免出现「绕过、破解、隐藏、对抗反作弊」等描述；不要提交任何游戏文件、驱动或逆向资料。

## 二次开发提示

- 想监控其他程序：修改 `AceProcessSampler` 中的 `NameRe` / `PathRe` 正则，或往 `ExtraKeywords` 字符串数组里加关键词（目前未暴露到界面）。
- 想改报警逻辑/阈值/UI：看 `MainForm` 的字段区（阈值）、`BuildUI()`（界面）、`ProcessSample()`（判定与刷新）。
- 想换图标：改 `make-icon.py` 后运行 `python make-icon.py`，再重新编译。

## 许可

[MIT](LICENSE) © 2026 Lingxiaorui
