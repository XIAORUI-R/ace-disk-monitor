﻿// ACE 硬盘监控 - 原生 WinForms 版（中文）
// 编译：见 build-exe.cmd，或手动：
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /out:ACE硬盘监控.exe /reference:System.Management.dll ace-monitor.cs
// 纯读取系统性能计数器，不注入、不改内存、不加载驱动，安全无害。
//
// v2 优化（依据逆向分析报告）：
//   P0-1  采样改用 NtQuerySystemInformation(SystemProcessInformation) 内核一次查询（~3ms），替换 WMI 全表枚举（~50ms）
//   P0-2  采样移到后台线程，UI 线程只做判定与渲染
//   P0-3  累计读取阈值默认 4GB -> 50GB（避免完整校验游戏目录误报）
//   P0-4  自适应基线改为滚动窗口 + 最小样本数 + 硬下限（修复单样本 sigma=0 误报）
//   P0-5  全局异常处理 + 滚动日志 + 界面显示数据来源状态
//   P1-1  持续时长按真实秒数累加（不再按 tick 计数）
//   P1-2  采样间隔异常（>3xInterval）时丢弃样本并重建基线（不再硬截断到 5 秒）
//   P1-3  阈值文案与实际判定对齐
//   P1-4  告警分支改为互斥 if/else，扫描优先

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AceDiskMonitor
{
    // ============================================================ 多语言
    public static class L10n
    {
        public static readonly string[] Codes = new string[] { "zh-CN", "zh-TW", "en", "ja", "ko", "de", "fr", "es", "pt", "ru" };
        public static readonly string[] Names = new string[] { "简体中文", "繁體中文", "English", "日本語", "한국어", "Deutsch", "Français", "Español", "Português", "Русский" };
        public static string Lang = "zh-CN";
        private static readonly Dictionary<string, Dictionary<string, string>> Table = Build();
        public static string T(string key)
        {
            Dictionary<string, string> d; string v;
            if (Table.TryGetValue(Lang, out d) && d.TryGetValue(key, out v)) return v;
            if (Table["zh-CN"].TryGetValue(key, out v)) return v;
            return key;
        }
        // 数字格式跟随所选语言而非系统区域
        public static CultureInfo Culture
        {
            get { try { return CultureInfo.GetCultureInfo(Lang); } catch { return CultureInfo.InvariantCulture; } }
        }
        public static string F(string key, params object[] args)
        {
            try { return string.Format(Culture, T(key), args); }
            catch { return T(key); }
        }
        public static void Load()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\AceDiskMonitor", false))
                {
                    if (k == null) return;
                    string v = k.GetValue("Language") as string;
                    if (v != null && Table.ContainsKey(v)) Lang = v;
                }
            }
            catch { }
        }
        public static void Save()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\AceDiskMonitor"))
                    k.SetValue("Language", Lang);
            }
            catch { }
        }
        private static Dictionary<string, Dictionary<string, string>> Build()
        {
            var t = new Dictionary<string, Dictionary<string, string>>();
            t["zh-CN"] = new Dictionary<string, string> { {"AppTitle","ACE 硬盘监控"}, {"Waiting","等待 ACE 进程…"}, {"DataSource","数据来源：{0}"}, {"Initializing","初始化中…"}, {"AutoStart","开机自启动"}, {"ReadSpeed","读取速度"}, {"WriteSpeed","写入速度"}, {"ReadIops","读取 IOPS"}, {"PerSec","次/秒"}, {"MetaOps","元数据操作"}, {"ChartTitle","磁盘活动趋势（最近 180 秒）"}, {"SessionInfo","会话信息"}, {"ProcCount","进程数"}, {"SessionDuration","会话时长"}, {"TotalRead","累计读取"}, {"TotalWrite","累计写入"}, {"PeakRead","峰值读取"}, {"PeakWrite","峰值写入"}, {"AlarmCount","报警次数"}, {"ThresholdTitle","当前阈值"}, {"ProcDetailTitle","ACE 进程明细"}, {"TrayShow","显示主窗口"}, {"TrayExit","退出监控"}, {"ThresholdText","写入报警：写 ≥ {0:N1} MB/s 持续 {1} 秒\n突发写入报警：单进程写 ≥ {2:N1} MB/s\n累计写入报警：单次会话 ≥ {3:N0} GB\n（读取、扫描、元数据不报警）"}, {"DurHMS","{0}时{1:00}分{2:00}秒"}, {"DurMS","{0}分{1:00}秒"}, {"DurS","{0:N0}秒"}, {"LogAutoStartOn","已启用开机自启动：{0}"}, {"LogAutoStartOff","已关闭开机自启动"}, {"LogAutoStartFail","自启动操作失败：{0}"}, {"LogSamplerEx","采样线程异常：{0}"}, {"Monitoring","监控中 · ACE 进程数 {0}"}, {"LogSessionStart","会话开始，检测到 ACE 进程数：{0}"}, {"LogBaseline","自适应基线建立，阈值更新：持续写入 {0:N1} MB/s，突发写入 {1:N1} MB/s，累计写入 {2:N0} GB"}, {"SustainedWrite","持续写入：{0:N1} MB/s 持续 {1:N1} 秒"}, {"SpikeWrite","突发写入：{0} 写 {1:N1} MB/s"}, {"BannerAlarm","⚠ 警告：ACE 磁盘活动异常 —— {0}"}, {"LogAlarm","报警：{0}"}, {"BannerAlarmCont","⚠ 警告仍在持续：{0}"}, {"StatusAlarm","⚠ 检测到异常磁盘活动"}, {"BannerTotal","⚠ 累计写入已达 {0:N2} GB（阈值 {1:N0} GB）"}, {"LogTotalAlarm","累计写入报警：{0} GB"}, {"LogSessionEnd","会话结束"}, {"ProcLine","{0} PID {1,-6} 读 {2,6:N2} MB/s  写 {3,6:N2} MB/s  元数据 {4,6:N0}/s"}, {"ProcReady","ACE 进程已就绪，暂无磁盘活动"}, {"NoAce","未检测到 ACE 进程。启动游戏后会自动开始监控。"}, {"LogUiEx","UI 处理异常：{0}"}, {"LogUnhandledUi","未处理 UI 异常：{0}"}, {"LogUnhandled","未处理异常：{0}"}, {"Unknown","未知"}, {"DiagKernelFail","内核查询失败 0x{0}，已退回 WMI"}, {"DiagKernelOk","内核进程信息查询（结构体自检通过）"}, {"DiagLayoutFail","结构体自检失败，已退回 WMI 全表查询（较慢）"}, {"DiagWmiEx","WMI 查询异常（WmiPrvSE 未响应或无权限）"}, {"LegendRead","读取"}, {"LegendWrite","写入"}, {"TrayMute1h","静音 1 小时"}, {"TrayUnmute","恢复声音"}, {"LogMuteOn","已静音 1 小时（至 {0}）"}, {"LogMuteOff","已恢复声音"}, {"JoinSep","；"} };
            t["zh-TW"] = new Dictionary<string, string> { {"AppTitle","ACE 硬碟監控"}, {"Waiting","等待 ACE 程序…"}, {"DataSource","資料來源：{0}"}, {"Initializing","初始化中…"}, {"AutoStart","開機自動啟動"}, {"ReadSpeed","讀取速度"}, {"WriteSpeed","寫入速度"}, {"ReadIops","讀取 IOPS"}, {"PerSec","次/秒"}, {"MetaOps","中繼資料操作"}, {"ChartTitle","磁碟活動趨勢（最近 180 秒）"}, {"SessionInfo","工作階段資訊"}, {"ProcCount","程序數"}, {"SessionDuration","工作階段時長"}, {"TotalRead","累計讀取"}, {"TotalWrite","累計寫入"}, {"PeakRead","峰值讀取"}, {"PeakWrite","峰值寫入"}, {"AlarmCount","警報次數"}, {"ThresholdTitle","目前閾值"}, {"ProcDetailTitle","ACE 程序明細"}, {"TrayShow","顯示主視窗"}, {"TrayExit","結束監控"}, {"ThresholdText","寫入警報：寫 ≥ {0:N1} MB/s 持續 {1} 秒\n突發寫入警報：單一程序寫 ≥ {2:N1} MB/s\n累計寫入警報：單次工作階段 ≥ {3:N0} GB\n（讀取、掃描、中繼資料不警報）"}, {"DurHMS","{0}時{1:00}分{2:00}秒"}, {"DurMS","{0}分{1:00}秒"}, {"DurS","{0:N0}秒"}, {"LogAutoStartOn","已啟用開機自動啟動：{0}"}, {"LogAutoStartOff","已關閉開機自動啟動"}, {"LogAutoStartFail","自動啟動操作失敗：{0}"}, {"LogSamplerEx","取樣執行緒異常：{0}"}, {"Monitoring","監控中 · ACE 程序數 {0}"}, {"LogSessionStart","工作階段開始，偵測到 ACE 程序數：{0}"}, {"LogBaseline","自適應基線建立，閾值更新：持續寫入 {0:N1} MB/s，突發寫入 {1:N1} MB/s，累計寫入 {2:N0} GB"}, {"SustainedWrite","持續寫入：{0:N1} MB/s 持續 {1:N1} 秒"}, {"SpikeWrite","突發寫入：{0} 寫 {1:N1} MB/s"}, {"BannerAlarm","⚠ 警告：ACE 磁碟活動異常 —— {0}"}, {"LogAlarm","警報：{0}"}, {"BannerAlarmCont","⚠ 警告仍在持續：{0}"}, {"StatusAlarm","⚠ 偵測到異常磁碟活動"}, {"BannerTotal","⚠ 累計寫入已達 {0:N2} GB（閾值 {1:N0} GB）"}, {"LogTotalAlarm","累計寫入警報：{0} GB"}, {"LogSessionEnd","工作階段結束"}, {"ProcLine","{0} PID {1,-6} 讀 {2,6:N2} MB/s  寫 {3,6:N2} MB/s  中繼資料 {4,6:N0}/s"}, {"ProcReady","ACE 程序已就緒，暫無磁碟活動"}, {"NoAce","未偵測到 ACE 程序。啟動遊戲後會自動開始監控。"}, {"LogUiEx","UI 處理異常：{0}"}, {"LogUnhandledUi","未處理 UI 異常：{0}"}, {"LogUnhandled","未處理異常：{0}"}, {"Unknown","未知"}, {"DiagKernelFail","核心查詢失敗 0x{0}，已退回 WMI"}, {"DiagKernelOk","核心程序資訊查詢（結構自檢通過）"}, {"DiagLayoutFail","結構自檢失敗，已退回 WMI 全表查詢（較慢）"}, {"DiagWmiEx","WMI 查詢異常（WmiPrvSE 未回應或無權限）"}, {"LegendRead","讀取"}, {"LegendWrite","寫入"}, {"TrayMute1h","靜音 1 小時"}, {"TrayUnmute","恢復聲音"}, {"LogMuteOn","已靜音 1 小時（至 {0}）"}, {"LogMuteOff","已恢復聲音"}, {"JoinSep","；"} };
            t["en"] = new Dictionary<string, string> { {"AppTitle","ACE Disk Monitor"}, {"Waiting","Waiting for ACE processes…"}, {"DataSource","Data source: {0}"}, {"Initializing","Initializing…"}, {"AutoStart","Start at boot"}, {"ReadSpeed","Read speed"}, {"WriteSpeed","Write speed"}, {"ReadIops","Read IOPS"}, {"PerSec","/s"}, {"MetaOps","Metadata ops"}, {"ChartTitle","Disk activity trend (last 180 s)"}, {"SessionInfo","Session info"}, {"ProcCount","Processes"}, {"SessionDuration","Session duration"}, {"TotalRead","Total read"}, {"TotalWrite","Total written"}, {"PeakRead","Peak read"}, {"PeakWrite","Peak write"}, {"AlarmCount","Alarms"}, {"ThresholdTitle","Current thresholds"}, {"ProcDetailTitle","ACE process details"}, {"TrayShow","Show main window"}, {"TrayExit","Exit monitor"}, {"ThresholdText","Write alarm: write ≥ {0:N1} MB/s for {1} s\nSpike write alarm: single process ≥ {2:N1} MB/s\nTotal write alarm: per session ≥ {3:N0} GB\n(reads, scans, metadata do not alarm)"}, {"DurHMS","{0}h {1:00}m {2:00}s"}, {"DurMS","{0}m {1:00}s"}, {"DurS","{0:N0}s"}, {"LogAutoStartOn","Auto-start enabled: {0}"}, {"LogAutoStartOff","Auto-start disabled"}, {"LogAutoStartFail","Auto-start operation failed: {0}"}, {"LogSamplerEx","Sampler thread exception: {0}"}, {"Monitoring","Monitoring · ACE processes: {0}"}, {"LogSessionStart","Session started, ACE processes detected: {0}"}, {"LogBaseline","Adaptive baseline established, thresholds updated: sustained write {0:N1} MB/s, spike write {1:N1} MB/s, total write {2:N0} GB"}, {"SustainedWrite","Sustained write: {0:N1} MB/s for {1:N1} s"}, {"SpikeWrite","Spike write: {0} wrote {1:N1} MB/s"}, {"BannerAlarm","⚠ Warning: abnormal ACE disk activity —— {0}"}, {"LogAlarm","Alarm: {0}"}, {"BannerAlarmCont","⚠ Warning still ongoing: {0}"}, {"StatusAlarm","⚠ Abnormal disk activity detected"}, {"BannerTotal","⚠ Total written reached {0:N2} GB (threshold {1:N0} GB)"}, {"LogTotalAlarm","Total write alarm: {0} GB"}, {"LogSessionEnd","Session ended"}, {"ProcLine","{0} PID {1,-6} R {2,6:N2} MB/s  W {3,6:N2} MB/s  Meta {4,6:N0}/s"}, {"ProcReady","ACE processes ready, no disk activity yet"}, {"NoAce","No ACE process detected. Monitoring starts automatically when the game launches."}, {"LogUiEx","UI processing exception: {0}"}, {"LogUnhandledUi","Unhandled UI exception: {0}"}, {"LogUnhandled","Unhandled exception: {0}"}, {"Unknown","unknown"}, {"DiagKernelFail","Kernel query failed 0x{0}, fell back to WMI"}, {"DiagKernelOk","Kernel process info query (layout self-check passed)"}, {"DiagLayoutFail","Layout self-check failed, fell back to full WMI query (slower)"}, {"DiagWmiEx","WMI query error (WmiPrvSE not responding or no permission)"}, {"LegendRead","Read"}, {"LegendWrite","Write"}, {"TrayMute1h","Mute for 1 hour"}, {"TrayUnmute","Unmute"}, {"LogMuteOn","Muted for 1 hour (until {0})"}, {"LogMuteOff","Sound restored"}, {"JoinSep","; "} };
            t["ja"] = new Dictionary<string, string> { {"AppTitle","ACE ディスクモニター"}, {"Waiting","ACE プロセス待機中…"}, {"DataSource","データソース：{0}"}, {"Initializing","初期化中…"}, {"AutoStart","起動時に自動開始"}, {"ReadSpeed","読み取り速度"}, {"WriteSpeed","書き込み速度"}, {"ReadIops","読み取り IOPS"}, {"PerSec","回/秒"}, {"MetaOps","メタデータ操作"}, {"ChartTitle","ディスク活動の推移（直近180秒）"}, {"SessionInfo","セッション情報"}, {"ProcCount","プロセス数"}, {"SessionDuration","セッション時間"}, {"TotalRead","累計読み取り"}, {"TotalWrite","累計書き込み"}, {"PeakRead","ピーク読み取り"}, {"PeakWrite","ピーク書き込み"}, {"AlarmCount","アラーム回数"}, {"ThresholdTitle","現在のしきい値"}, {"ProcDetailTitle","ACE プロセス詳細"}, {"TrayShow","メインウィンドウを表示"}, {"TrayExit","監視を終了"}, {"ThresholdText","書き込みアラーム：書 ≥ {0:N1} MB/s が {1} 秒継続\n急増書き込みアラーム：単一プロセス ≥ {2:N1} MB/s\n累計書き込みアラーム：1セッション ≥ {3:N0} GB\n（読み取り・スキャン・メタデータは対象外）"}, {"DurHMS","{0}時間{1:00}分{2:00}秒"}, {"DurMS","{0}分{1:00}秒"}, {"DurS","{0:N0}秒"}, {"LogAutoStartOn","自動開始を有効化：{0}"}, {"LogAutoStartOff","自動開始を無効化"}, {"LogAutoStartFail","自動開始の操作に失敗：{0}"}, {"LogSamplerEx","サンプリングスレッド例外：{0}"}, {"Monitoring","監視中 · ACE プロセス数 {0}"}, {"LogSessionStart","セッション開始、ACE プロセス検出：{0}"}, {"LogBaseline","適応ベースライン確立、しきい値更新：継続書き込み {0:N1} MB/s、急増書き込み {1:N1} MB/s、累計書き込み {2:N0} GB"}, {"SustainedWrite","継続書き込み：{0:N1} MB/s が {1:N1} 秒"}, {"SpikeWrite","急増書き込み：{0} が {1:N1} MB/s"}, {"BannerAlarm","⚠ 警告：ACE ディスク活動異常 —— {0}"}, {"LogAlarm","アラーム：{0}"}, {"BannerAlarmCont","⚠ 警告継続中：{0}"}, {"StatusAlarm","⚠ 異常なディスク活動を検出"}, {"BannerTotal","⚠ 累計書き込み {0:N2} GB 到達（しきい値 {1:N0} GB）"}, {"LogTotalAlarm","累計書き込みアラーム：{0} GB"}, {"LogSessionEnd","セッション終了"}, {"ProcLine","{0} PID {1,-6} 読 {2,6:N2} MB/s  書 {3,6:N2} MB/s  メタ {4,6:N0}/s"}, {"ProcReady","ACE プロセス準備完了、ディスク活動なし"}, {"NoAce","ACE プロセス未検出。ゲーム起動後に自動で監視開始。"}, {"LogUiEx","UI 処理例外：{0}"}, {"LogUnhandledUi","未処理 UI 例外：{0}"}, {"LogUnhandled","未処理例外：{0}"}, {"Unknown","不明"}, {"DiagKernelFail","カーネル照会失敗 0x{0}、WMI にフォールバック"}, {"DiagKernelOk","カーネルプロセス情報照会（レイアウト自己診断合格）"}, {"DiagLayoutFail","レイアウト自己診断失敗、WMI 全件照会にフォールバック（低速）"}, {"DiagWmiEx","WMI 照会エラー（WmiPrvSE 無応答または権限なし）"}, {"LegendRead","読み取り"}, {"LegendWrite","書き込み"}, {"TrayMute1h","1時間ミュート"}, {"TrayUnmute","ミュート解除"}, {"LogMuteOn","1時間ミュート（{0} まで）"}, {"LogMuteOff","サウンドを復元"}, {"JoinSep","；"} };
            t["ko"] = new Dictionary<string, string> { {"AppTitle","ACE 디스크 모니터"}, {"Waiting","ACE 프로세스 대기 중…"}, {"DataSource","데이터 소스: {0}"}, {"Initializing","초기화 중…"}, {"AutoStart","부팅 시 자동 시작"}, {"ReadSpeed","읽기 속도"}, {"WriteSpeed","쓰기 속도"}, {"ReadIops","읽기 IOPS"}, {"PerSec","회/초"}, {"MetaOps","메타데이터 작업"}, {"ChartTitle","디스크 활동 추세(최근 180초)"}, {"SessionInfo","세션 정보"}, {"ProcCount","프로세스 수"}, {"SessionDuration","세션 시간"}, {"TotalRead","누적 읽기"}, {"TotalWrite","누적 쓰기"}, {"PeakRead","최대 읽기"}, {"PeakWrite","최대 쓰기"}, {"AlarmCount","알람 횟수"}, {"ThresholdTitle","현재 임계값"}, {"ProcDetailTitle","ACE 프로세스 세부 정보"}, {"TrayShow","메인 창 표시"}, {"TrayExit","모니터 종료"}, {"ThresholdText","쓰기 알람: 쓰기 ≥ {0:N1} MB/s, {1}초 지속\n급증 쓰기 알람: 단일 프로세스 ≥ {2:N1} MB/s\n누적 쓰기 알람: 세션당 ≥ {3:N0} GB\n(읽기·스캔·메타데이터는 알람 없음)"}, {"DurHMS","{0}시간 {1:00}분 {2:00}초"}, {"DurMS","{0}분 {1:00}초"}, {"DurS","{0:N0}초"}, {"LogAutoStartOn","자동 시작 활성화: {0}"}, {"LogAutoStartOff","자동 시작 비활성화"}, {"LogAutoStartFail","자동 시작 작업 실패: {0}"}, {"LogSamplerEx","샘플링 스레드 예외: {0}"}, {"Monitoring","모니터링 중 · ACE 프로세스 {0}개"}, {"LogSessionStart","세션 시작, ACE 프로세스 감지: {0}"}, {"LogBaseline","적응형 기준선 설정, 임계값 업데이트: 지속 쓰기 {0:N1} MB/s, 급증 쓰기 {1:N1} MB/s, 누적 쓰기 {2:N0} GB"}, {"SustainedWrite","지속 쓰기: {0:N1} MB/s, {1:N1}초 지속"}, {"SpikeWrite","급증 쓰기: {0} 쓰기 {1:N1} MB/s"}, {"BannerAlarm","⚠ 경고: ACE 디스크 활동 이상 —— {0}"}, {"LogAlarm","알람: {0}"}, {"BannerAlarmCont","⚠ 경고 지속 중: {0}"}, {"StatusAlarm","⚠ 비정상 디스크 활동 감지"}, {"BannerTotal","⚠ 누적 쓰기 {0:N2} GB 도달(임계값 {1:N0} GB)"}, {"LogTotalAlarm","누적 쓰기 알람: {0} GB"}, {"LogSessionEnd","세션 종료"}, {"ProcLine","{0} PID {1,-6} 읽기 {2,6:N2} MB/s  쓰기 {3,6:N2} MB/s  메타 {4,6:N0}/s"}, {"ProcReady","ACE 프로세스 준비 완료, 디스크 활동 없음"}, {"NoAce","ACE 프로세스 미감지. 게임 실행 후 자동으로 모니터링 시작."}, {"LogUiEx","UI 처리 예외: {0}"}, {"LogUnhandledUi","처리되지 않은 UI 예외: {0}"}, {"LogUnhandled","처리되지 않은 예외: {0}"}, {"Unknown","알 수 없음"}, {"DiagKernelFail","커널 쿼리 실패 0x{0}, WMI로 대체"}, {"DiagKernelOk","커널 프로세스 정보 쿼리(레이아웃 자체 검사 통과)"}, {"DiagLayoutFail","레이아웃 자체 검사 실패, WMI 전체 쿼리로 대체(느림)"}, {"DiagWmiEx","WMI 쿼리 오류(WmiPrvSE 응답 없음 또는 권한 없음)"}, {"LegendRead","읽기"}, {"LegendWrite","쓰기"}, {"TrayMute1h","1시간 음소거"}, {"TrayUnmute","음소거 해제"}, {"LogMuteOn","1시간 음소거({0}까지)"}, {"LogMuteOff","소리 복원됨"}, {"JoinSep","; "} };
            t["de"] = new Dictionary<string, string> { {"AppTitle","ACE Festplatten-Monitor"}, {"Waiting","Warte auf ACE-Prozesse…"}, {"DataSource","Datenquelle: {0}"}, {"Initializing","Initialisierung…"}, {"AutoStart","Beim Start ausführen"}, {"ReadSpeed","Lesegeschwindigkeit"}, {"WriteSpeed","Schreibgeschwindigkeit"}, {"ReadIops","Lese-IOPS"}, {"PerSec","/s"}, {"MetaOps","Metadaten-Ops"}, {"ChartTitle","Festplattenaktivität (letzte 180 s)"}, {"SessionInfo","Sitzungsinfo"}, {"ProcCount","Prozesse"}, {"SessionDuration","Sitzungsdauer"}, {"TotalRead","Gesamt gelesen"}, {"TotalWrite","Gesamt geschrieben"}, {"PeakRead","Spitze Lesen"}, {"PeakWrite","Spitze Schreiben"}, {"AlarmCount","Alarme"}, {"ThresholdTitle","Aktuelle Schwellen"}, {"ProcDetailTitle","ACE-Prozessdetails"}, {"TrayShow","Hauptfenster anzeigen"}, {"TrayExit","Monitor beenden"}, {"ThresholdText","Schreibalarm: Schreiben ≥ {0:N1} MB/s für {1} s\nSpitzen-Schreibalarm: Einzelprozess ≥ {2:N1} MB/s\nGesamt-Schreibalarm: pro Sitzung ≥ {3:N0} GB\n(Lesen, Scans, Metadaten lösen keinen Alarm aus)"}, {"DurHMS","{0} Std. {1:00} Min. {2:00} Sek."}, {"DurMS","{0} Min. {1:00} Sek."}, {"DurS","{0:N0} Sek."}, {"LogAutoStartOn","Autostart aktiviert: {0}"}, {"LogAutoStartOff","Autostart deaktiviert"}, {"LogAutoStartFail","Autostart-Vorgang fehlgeschlagen: {0}"}, {"LogSamplerEx","Ausnahme im Sampling-Thread: {0}"}, {"Monitoring","Überwachung · ACE-Prozesse: {0}"}, {"LogSessionStart","Sitzung gestartet, ACE-Prozesse erkannt: {0}"}, {"LogBaseline","Adaptive Basislinie erstellt, Schwellen aktualisiert: anhaltendes Schreiben {0:N1} MB/s, Schreibspitze {1:N1} MB/s, Gesamt {2:N0} GB"}, {"SustainedWrite","Anhaltendes Schreiben: {0:N1} MB/s für {1:N1} s"}, {"SpikeWrite","Schreibspitze: {0} schrieb {1:N1} MB/s"}, {"BannerAlarm","⚠ Warnung: abnormale ACE-Festplattenaktivität —— {0}"}, {"LogAlarm","Alarm: {0}"}, {"BannerAlarmCont","⚠ Warnung dauert an: {0}"}, {"StatusAlarm","⚠ Abnormale Festplattenaktivität erkannt"}, {"BannerTotal","⚠ Gesamt geschrieben {0:N2} GB erreicht (Schwelle {1:N0} GB)"}, {"LogTotalAlarm","Gesamt-Schreibalarm: {0} GB"}, {"LogSessionEnd","Sitzung beendet"}, {"ProcLine","{0} PID {1,-6} L {2,6:N2} MB/s  S {3,6:N2} MB/s  Meta {4,6:N0}/s"}, {"ProcReady","ACE-Prozesse bereit, noch keine Festplattenaktivität"}, {"NoAce","Kein ACE-Prozess erkannt. Überwachung startet automatisch beim Spielstart."}, {"LogUiEx","Ausnahme bei UI-Verarbeitung: {0}"}, {"LogUnhandledUi","Unbehandelte UI-Ausnahme: {0}"}, {"LogUnhandled","Unbehandelte Ausnahme: {0}"}, {"Unknown","unbekannt"}, {"DiagKernelFail","Kernel-Abfrage fehlgeschlagen 0x{0}, Rückfall auf WMI"}, {"DiagKernelOk","Kernel-Prozessinfo-Abfrage (Layout-Selbsttest bestanden)"}, {"DiagLayoutFail","Layout-Selbsttest fehlgeschlagen, Rückfall auf vollständige WMI-Abfrage (langsamer)"}, {"DiagWmiEx","WMI-Abfragefehler (WmiPrvSE antwortet nicht oder keine Berechtigung)"}, {"LegendRead","Lesen"}, {"LegendWrite","Schreiben"}, {"TrayMute1h","1 Stunde stumm"}, {"TrayUnmute","Ton an"}, {"LogMuteOn","1 Stunde stumm (bis {0})"}, {"LogMuteOff","Ton wieder an"}, {"JoinSep","; "} };
            t["fr"] = new Dictionary<string, string> { {"AppTitle","Moniteur disque ACE"}, {"Waiting","En attente des processus ACE…"}, {"DataSource","Source de données : {0}"}, {"Initializing","Initialisation…"}, {"AutoStart","Démarrer au boot"}, {"ReadSpeed","Vitesse de lecture"}, {"WriteSpeed","Vitesse d'écriture"}, {"ReadIops","IOPS lecture"}, {"PerSec","/s"}, {"MetaOps","Opérations métadonnées"}, {"ChartTitle","Activité disque (180 dernières s)"}, {"SessionInfo","Infos de session"}, {"ProcCount","Processus"}, {"SessionDuration","Durée de session"}, {"TotalRead","Total lu"}, {"TotalWrite","Total écrit"}, {"PeakRead","Pic lecture"}, {"PeakWrite","Pic écriture"}, {"AlarmCount","Alertes"}, {"ThresholdTitle","Seuils actuels"}, {"ProcDetailTitle","Détails des processus ACE"}, {"TrayShow","Afficher la fenêtre principale"}, {"TrayExit","Quitter le moniteur"}, {"ThresholdText","Alerte écriture : écriture ≥ {0:N1} Mo/s pendant {1} s\nAlerte pic d'écriture : un processus ≥ {2:N1} Mo/s\nAlerte écriture totale : par session ≥ {3:N0} Go\n(lecture, scan, métadonnées sans alerte)"}, {"DurHMS","{0} h {1:00} min {2:00} s"}, {"DurMS","{0} min {1:00} s"}, {"DurS","{0:N0} s"}, {"LogAutoStartOn","Démarrage auto activé : {0}"}, {"LogAutoStartOff","Démarrage auto désactivé"}, {"LogAutoStartFail","Échec de l'opération de démarrage auto : {0}"}, {"LogSamplerEx","Exception du thread d'échantillonnage : {0}"}, {"Monitoring","Surveillance · processus ACE : {0}"}, {"LogSessionStart","Session démarrée, processus ACE détectés : {0}"}, {"LogBaseline","Base adaptative établie, seuils mis à jour : écriture soutenue {0:N1} Mo/s, pic {1:N1} Mo/s, total {2:N0} Go"}, {"SustainedWrite","Écriture soutenue : {0:N1} Mo/s pendant {1:N1} s"}, {"SpikeWrite","Pic d'écriture : {0} a écrit {1:N1} Mo/s"}, {"BannerAlarm","⚠ Avertissement : activité disque ACE anormale —— {0}"}, {"LogAlarm","Alerte : {0}"}, {"BannerAlarmCont","⚠ Avertissement toujours en cours : {0}"}, {"StatusAlarm","⚠ Activité disque anormale détectée"}, {"BannerTotal","⚠ Total écrit atteint {0:N2} Go (seuil {1:N0} Go)"}, {"LogTotalAlarm","Alerte écriture totale : {0} Go"}, {"LogSessionEnd","Session terminée"}, {"ProcLine","{0} PID {1,-6} L {2,6:N2} Mo/s  É {3,6:N2} Mo/s  Méta {4,6:N0}/s"}, {"ProcReady","Processus ACE prêts, aucune activité disque"}, {"NoAce","Aucun processus ACE détecté. La surveillance démarre au lancement du jeu."}, {"LogUiEx","Exception de traitement UI : {0}"}, {"LogUnhandledUi","Exception UI non gérée : {0}"}, {"LogUnhandled","Exception non gérée : {0}"}, {"Unknown","inconnu"}, {"DiagKernelFail","Échec de requête noyau 0x{0}, repli sur WMI"}, {"DiagKernelOk","Requête d'infos processus noyau (auto-test de structure réussi)"}, {"DiagLayoutFail","Échec de l'auto-test de structure, repli sur requête WMI complète (plus lente)"}, {"DiagWmiEx","Erreur de requête WMI (WmiPrvSE ne répond pas ou pas d'autorisation)"}, {"LegendRead","Lecture"}, {"LegendWrite","Écriture"}, {"TrayMute1h","Silence 1 heure"}, {"TrayUnmute","Réactiver le son"}, {"LogMuteOn","Silence 1 heure (jusqu'à {0})"}, {"LogMuteOff","Son réactivé"}, {"JoinSep"," ; "} };
            t["es"] = new Dictionary<string, string> { {"AppTitle","Monitor de disco ACE"}, {"Waiting","Esperando procesos ACE…"}, {"DataSource","Fuente de datos: {0}"}, {"Initializing","Inicializando…"}, {"AutoStart","Iniciar al arrancar"}, {"ReadSpeed","Velocidad de lectura"}, {"WriteSpeed","Velocidad de escritura"}, {"ReadIops","IOPS de lectura"}, {"PerSec","/s"}, {"MetaOps","Ops de metadatos"}, {"ChartTitle","Actividad del disco (últimos 180 s)"}, {"SessionInfo","Info de sesión"}, {"ProcCount","Procesos"}, {"SessionDuration","Duración de sesión"}, {"TotalRead","Total leído"}, {"TotalWrite","Total escrito"}, {"PeakRead","Pico de lectura"}, {"PeakWrite","Pico de escritura"}, {"AlarmCount","Alarmas"}, {"ThresholdTitle","Umbrales actuales"}, {"ProcDetailTitle","Detalles de procesos ACE"}, {"TrayShow","Mostrar ventana principal"}, {"TrayExit","Salir del monitor"}, {"ThresholdText","Alarma de escritura: escritura ≥ {0:N1} MB/s durante {1} s\nAlarma de pico: un proceso ≥ {2:N1} MB/s\nAlarma de total: por sesión ≥ {3:N0} GB\n(lectura, escaneo y metadatos no alarman)"}, {"DurHMS","{0} h {1:00} min {2:00} s"}, {"DurMS","{0} min {1:00} s"}, {"DurS","{0:N0} s"}, {"LogAutoStartOn","Inicio automático activado: {0}"}, {"LogAutoStartOff","Inicio automático desactivado"}, {"LogAutoStartFail","Fallo en la operación de inicio automático: {0}"}, {"LogSamplerEx","Excepción del hilo de muestreo: {0}"}, {"Monitoring","Monitoreando · procesos ACE: {0}"}, {"LogSessionStart","Sesión iniciada, procesos ACE detectados: {0}"}, {"LogBaseline","Línea base adaptativa establecida, umbrales actualizados: escritura sostenida {0:N1} MB/s, pico {1:N1} MB/s, total {2:N0} GB"}, {"SustainedWrite","Escritura sostenida: {0:N1} MB/s durante {1:N1} s"}, {"SpikeWrite","Pico de escritura: {0} escribió {1:N1} MB/s"}, {"BannerAlarm","⚠ Advertencia: actividad de disco ACE anormal —— {0}"}, {"LogAlarm","Alarma: {0}"}, {"BannerAlarmCont","⚠ Advertencia aún en curso: {0}"}, {"StatusAlarm","⚠ Actividad de disco anormal detectada"}, {"BannerTotal","⚠ Total escrito alcanzó {0:N2} GB (umbral {1:N0} GB)"}, {"LogTotalAlarm","Alarma de escritura total: {0} GB"}, {"LogSessionEnd","Sesión finalizada"}, {"ProcLine","{0} PID {1,-6} L {2,6:N2} MB/s  E {3,6:N2} MB/s  Meta {4,6:N0}/s"}, {"ProcReady","Procesos ACE listos, sin actividad de disco"}, {"NoAce","No se detectó proceso ACE. El monitoreo inicia al lanzar el juego."}, {"LogUiEx","Excepción de procesamiento UI: {0}"}, {"LogUnhandledUi","Excepción UI no controlada: {0}"}, {"LogUnhandled","Excepción no controlada: {0}"}, {"Unknown","desconocido"}, {"DiagKernelFail","Fallo de consulta del núcleo 0x{0}, se usó WMI"}, {"DiagKernelOk","Consulta de procesos del núcleo (autoprueba de estructura OK)"}, {"DiagLayoutFail","Autoprueba de estructura fallida, consulta WMI completa (más lenta)"}, {"DiagWmiEx","Error de consulta WMI (WmiPrvSE no responde o sin permiso)"}, {"LegendRead","Lectura"}, {"LegendWrite","Escritura"}, {"TrayMute1h","Silenciar 1 hora"}, {"TrayUnmute","Activar sonido"}, {"LogMuteOn","Silenciado 1 hora (hasta {0})"}, {"LogMuteOff","Sonido restaurado"}, {"JoinSep","; "} };
            t["pt"] = new Dictionary<string, string> { {"AppTitle","Monitor de disco ACE"}, {"Waiting","Aguardando processos ACE…"}, {"DataSource","Fonte de dados: {0}"}, {"Initializing","Inicializando…"}, {"AutoStart","Iniciar na inicialização"}, {"ReadSpeed","Velocidade de leitura"}, {"WriteSpeed","Velocidade de escrita"}, {"ReadIops","IOPS de leitura"}, {"PerSec","/s"}, {"MetaOps","Ops de metadados"}, {"ChartTitle","Atividade do disco (últimos 180 s)"}, {"SessionInfo","Info da sessão"}, {"ProcCount","Processos"}, {"SessionDuration","Duração da sessão"}, {"TotalRead","Total lido"}, {"TotalWrite","Total escrito"}, {"PeakRead","Pico de leitura"}, {"PeakWrite","Pico de escrita"}, {"AlarmCount","Alarmes"}, {"ThresholdTitle","Limites atuais"}, {"ProcDetailTitle","Detalhes dos processos ACE"}, {"TrayShow","Mostrar janela principal"}, {"TrayExit","Sair do monitor"}, {"ThresholdText","Alarme de escrita: escrita ≥ {0:N1} MB/s por {1} s\nAlarme de pico: um processo ≥ {2:N1} MB/s\nAlarme de total: por sessão ≥ {3:N0} GB\n(leitura, varredura e metadados não alarmam)"}, {"DurHMS","{0} h {1:00} min {2:00} s"}, {"DurMS","{0} min {1:00} s"}, {"DurS","{0:N0} s"}, {"LogAutoStartOn","Inicialização automática ativada: {0}"}, {"LogAutoStartOff","Inicialização automática desativada"}, {"LogAutoStartFail","Falha na operação de inicialização automática: {0}"}, {"LogSamplerEx","Exceção da thread de amostragem: {0}"}, {"Monitoring","Monitorando · processos ACE: {0}"}, {"LogSessionStart","Sessão iniciada, processos ACE detectados: {0}"}, {"LogBaseline","Linha de base adaptativa estabelecida, limites atualizados: escrita sustentada {0:N1} MB/s, pico {1:N1} MB/s, total {2:N0} GB"}, {"SustainedWrite","Escrita sustentada: {0:N1} MB/s por {1:N1} s"}, {"SpikeWrite","Pico de escrita: {0} escreveu {1:N1} MB/s"}, {"BannerAlarm","⚠ Aviso: atividade de disco ACE anormal —— {0}"}, {"LogAlarm","Alarme: {0}"}, {"BannerAlarmCont","⚠ Aviso ainda em curso: {0}"}, {"StatusAlarm","⚠ Atividade de disco anormal detectada"}, {"BannerTotal","⚠ Total escrito atingiu {0:N2} GB (limite {1:N0} GB)"}, {"LogTotalAlarm","Alarme de escrita total: {0} GB"}, {"LogSessionEnd","Sessão encerrada"}, {"ProcLine","{0} PID {1,-6} L {2,6:N2} MB/s  E {3,6:N2} MB/s  Meta {4,6:N0}/s"}, {"ProcReady","Processos ACE prontos, sem atividade de disco"}, {"NoAce","Nenhum processo ACE detectado. O monitoramento inicia ao abrir o jogo."}, {"LogUiEx","Exceção de processamento da UI: {0}"}, {"LogUnhandledUi","Exceção de UI não tratada: {0}"}, {"LogUnhandled","Exceção não tratada: {0}"}, {"Unknown","desconhecido"}, {"DiagKernelFail","Falha na consulta do kernel 0x{0}, usando WMI"}, {"DiagKernelOk","Consulta de processos do kernel (autoteste de estrutura OK)"}, {"DiagLayoutFail","Autoteste de estrutura falhou, consulta WMI completa (mais lenta)"}, {"DiagWmiEx","Erro de consulta WMI (WmiPrvSE não responde ou sem permissão)"}, {"LegendRead","Leitura"}, {"LegendWrite","Escrita"}, {"TrayMute1h","Silenciar por 1 hora"}, {"TrayUnmute","Reativar som"}, {"LogMuteOn","Silenciado por 1 hora (até {0})"}, {"LogMuteOff","Som restaurado"}, {"JoinSep","; "} };
            t["ru"] = new Dictionary<string, string> { {"AppTitle","Монитор диска ACE"}, {"Waiting","Ожидание процессов ACE…"}, {"DataSource","Источник данных: {0}"}, {"Initializing","Инициализация…"}, {"AutoStart","Запуск при загрузке"}, {"ReadSpeed","Скорость чтения"}, {"WriteSpeed","Скорость записи"}, {"ReadIops","IOPS чтения"}, {"PerSec","/с"}, {"MetaOps","Операции метаданных"}, {"ChartTitle","Активность диска (последние 180 с)"}, {"SessionInfo","Информация о сессии"}, {"ProcCount","Процессы"}, {"SessionDuration","Длительность сессии"}, {"TotalRead","Всего прочитано"}, {"TotalWrite","Всего записано"}, {"PeakRead","Пик чтения"}, {"PeakWrite","Пик записи"}, {"AlarmCount","Тревоги"}, {"ThresholdTitle","Текущие пороги"}, {"ProcDetailTitle","Детали процессов ACE"}, {"TrayShow","Показать главное окно"}, {"TrayExit","Выйти из монитора"}, {"ThresholdText","Тревога записи: запись ≥ {0:N1} МБ/с в течение {1} с\nТревога всплеска: один процесс ≥ {2:N1} МБ/с\nТревога суммарной записи: за сессию ≥ {3:N0} ГБ\n(чтение, сканирование, метаданные без тревоги)"}, {"DurHMS","{0} ч {1:00} мин {2:00} с"}, {"DurMS","{0} мин {1:00} с"}, {"DurS","{0:N0} с"}, {"LogAutoStartOn","Автозапуск включён: {0}"}, {"LogAutoStartOff","Автозапуск отключён"}, {"LogAutoStartFail","Ошибка операции автозапуска: {0}"}, {"LogSamplerEx","Исключение потока выборки: {0}"}, {"Monitoring","Мониторинг · процессов ACE: {0}"}, {"LogSessionStart","Сессия начата, обнаружено процессов ACE: {0}"}, {"LogBaseline","Адаптивная база установлена, пороги обновлены: устойчивая запись {0:N1} МБ/с, всплеск {1:N1} МБ/с, суммарно {2:N0} ГБ"}, {"SustainedWrite","Устойчивая запись: {0:N1} МБ/с в течение {1:N1} с"}, {"SpikeWrite","Всплеск записи: {0} записал {1:N1} МБ/с"}, {"BannerAlarm","⚠ Предупреждение: аномальная активность диска ACE —— {0}"}, {"LogAlarm","Тревога: {0}"}, {"BannerAlarmCont","⚠ Предупреждение продолжается: {0}"}, {"StatusAlarm","⚠ Обнаружена аномальная активность диска"}, {"BannerTotal","⚠ Суммарная запись достигла {0:N2} ГБ (порог {1:N0} ГБ)"}, {"LogTotalAlarm","Тревога суммарной записи: {0} ГБ"}, {"LogSessionEnd","Сессия завершена"}, {"ProcLine","{0} PID {1,-6} Ч {2,6:N2} МБ/с  З {3,6:N2} МБ/с  Мета {4,6:N0}/с"}, {"ProcReady","Процессы ACE готовы, активности диска нет"}, {"NoAce","Процесс ACE не обнаружен. Мониторинг начнётся при запуске игры."}, {"LogUiEx","Исключение обработки UI: {0}"}, {"LogUnhandledUi","Необработанное исключение UI: {0}"}, {"LogUnhandled","Необработанное исключение: {0}"}, {"Unknown","неизвестно"}, {"DiagKernelFail","Ошибка запроса ядра 0x{0}, переход на WMI"}, {"DiagKernelOk","Запрос процессов ядра (самопроверка структуры пройдена)"}, {"DiagLayoutFail","Самопроверка структуры не пройдена, полный запрос WMI (медленнее)"}, {"DiagWmiEx","Ошибка запроса WMI (WmiPrvSE не отвечает или нет прав)"}, {"LegendRead","Чтение"}, {"LegendWrite","Запись"}, {"TrayMute1h","Без звука 1 час"}, {"TrayUnmute","Включить звук"}, {"LogMuteOn","Без звука 1 час (до {0})"}, {"LogMuteOff","Звук включён"}, {"JoinSep","; "} };
            return t;
        }
    }

    // ============================================================ 进程 IO 采样器（内核查询 + WMI 兜底）
    public enum IoSource
    {
        KernelQuery = 0,   // 内核进程信息一次查询（推荐，~3ms，不需进程句柄）
        Wmi = 1,           // 结构体自检失败时兜底
        Unavailable = 2    // 都不可用
    }

    public sealed class ProcIoSnapshot
    {
        public int Pid;
        public string Name = "";
        public string Path = "";
        public ulong ReadBytes;
        public ulong WriteBytes;
        public ulong ReadOps;
        public ulong WriteOps;
        public ulong OtherOps;
        public long CreateTicks;               // FILETIME ticks，用于判别 PID 复用
        public IoSource Source;
        public bool CountersValid { get { return Source != IoSource.Unavailable; } }
    }

    public static class AceProcessSampler
    {
        const int SystemProcessInformation = 5;
        const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
        const int PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        static readonly int OffNext = 0x00;
        static readonly int OffImageName;
        static readonly int OffPid;
        static readonly int OffCreate;
        static readonly int OffRO, OffWO, OffOO, OffR, OffW, OffOT;
        static readonly int MinEntrySize;

        static AceProcessSampler()
        {
            if (IntPtr.Size == 8)
            {
                OffImageName = 0x38; OffPid = 0x50; OffCreate = 0x20;
                OffRO = 0xD0; OffWO = 0xD8; OffOO = 0xE0;
                OffR = 0xE8; OffW = 0xF0; OffOT = 0xF8;
                MinEntrySize = 0x100;
            }
            else
            {
                OffImageName = 0x38; OffPid = 0x44; OffCreate = 0x20;
                OffRO = 0x88; OffWO = 0x90; OffOO = 0x98;
                OffR = 0xA0; OffW = 0xA8; OffOT = 0xB0;
                MinEntrySize = 0xB8;
            }
        }

        static readonly int SelfPid = System.Diagnostics.Process.GetCurrentProcess().Id;
        static readonly Regex NameRe = new Regex(@"^(SGuard|ACE-|AntiCheatExpert)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex PathRe = new Regex(@"\\AntiCheatExpert\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string[] ExtraKeywords = new string[0];

        private static string diagKey = "";
        private static string diagArg = "";
        public static string Diagnostics
        {
            get { return diagKey == "" ? "" : L10n.F(diagKey, diagArg); }
        }
        private static void SetDiag(string key, string arg) { diagKey = key; diagArg = arg ?? ""; }

        static bool? layoutOk;
        static DateTime lastLayoutAttempt = DateTime.MinValue;
        // 路径缓存：键 PID:CreateTicks，避免每秒对每个进程 OpenProcess
        static readonly Dictionary<string, string> pathCache = new Dictionary<string, string>();
        static IntPtr buffer;
        static int bufferSize = 4 << 20;

        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int infoClass, IntPtr info, int length, out int returnLength);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetProcessIoCounters(IntPtr process, out IO_COUNTERS counters);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        static bool NameMatches(string exeName)
        {
            if (string.IsNullOrEmpty(exeName)) return false;
            if (NameRe.IsMatch(exeName)) return true;
            var kw = ExtraKeywords;
            if (kw != null)
                for (int i = 0; i < kw.Length; i++)
                    if (!string.IsNullOrEmpty(kw[i]) && exeName.IndexOf(kw[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
            return false;
        }

        public static List<ProcIoSnapshot> Snapshot()
        {
            if (layoutOk == null) layoutOk = ValidateLayout();
            // 内核路径失败后每 60 秒重试一次，不永久退回 WMI
            else if (layoutOk == false && (DateTime.Now - lastLayoutAttempt).TotalSeconds >= 60)
                layoutOk = ValidateLayout();
            if (layoutOk == true) return SnapshotKernel();
            return SnapshotWmi();
        }

        static string CachedPath(int pid, long createTicks)
        {
            string key = pid + ":" + createTicks;
            string path;
            if (pathCache.TryGetValue(key, out path)) return path;
            path = TryGetPath(pid);
            if (pathCache.Count > 4096) pathCache.Clear();
            pathCache[key] = path;
            return path;
        }

        // ---------- 主路径：内核查询 ----------
        static List<ProcIoSnapshot> SnapshotKernel()
        {
            var result = new List<ProcIoSnapshot>(8);
            if (!EnsureBuffer()) return SnapshotWmi();   // 内核失败退回 WMI

            int off = 0, guard = 0;
            while (guard++ < 8192)
            {
                if (off < 0 || off + MinEntrySize > bufferSize) break;

                int next = Marshal.ReadInt32(buffer, off + OffNext);
                ushort nameLen = (ushort)Marshal.ReadInt16(buffer, off + OffImageName);
                IntPtr namePtr = Marshal.ReadIntPtr(buffer, off + OffImageName + IntPtr.Size);
                long pid = IntPtr.Size == 8 ? Marshal.ReadInt64(buffer, off + OffPid) : Marshal.ReadInt32(buffer, off + OffPid);
                long created = Marshal.ReadInt64(buffer, off + OffCreate);

                string name = "";
                long lo = buffer.ToInt64();
                if (nameLen > 0 && nameLen <= 520 && namePtr.ToInt64() >= lo && namePtr.ToInt64() + nameLen <= lo + bufferSize)
                    name = Marshal.PtrToStringUni(namePtr, nameLen / 2);

                // 名字不中时再查路径（与 README 一致），路径走缓存
                bool match = pid > 0 && pid != SelfPid && NameMatches(name);
                string path = "";
                if (pid > 0 && pid != SelfPid && !match)
                {
                    path = CachedPath((int)pid, created);
                    match = path.Length > 0 && PathRe.IsMatch(path);
                }
                if (match)
                {
                    if (path == "") path = CachedPath((int)pid, created);
                    result.Add(new ProcIoSnapshot
                    {
                        Pid = (int)pid,
                        Name = name,
                        Path = path,
                        CreateTicks = created,
                        ReadOps = (ulong)Marshal.ReadInt64(buffer, off + OffRO),
                        WriteOps = (ulong)Marshal.ReadInt64(buffer, off + OffWO),
                        OtherOps = (ulong)Marshal.ReadInt64(buffer, off + OffOO),
                        ReadBytes = (ulong)Marshal.ReadInt64(buffer, off + OffR),
                        WriteBytes = (ulong)Marshal.ReadInt64(buffer, off + OffW),
                        Source = IoSource.KernelQuery
                    });
                }

                if (next == 0) break;
                off += next;
            }
            return result;
        }

        static bool EnsureBuffer()
        {
            if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(bufferSize);
            int needed;
            int st = NtQuerySystemInformation(SystemProcessInformation, buffer, bufferSize, out needed);
            for (int i = 0; i < 3 && (st == StatusInfoLengthMismatch || st < 0); i++)
            {
                if (st != StatusInfoLengthMismatch && needed <= bufferSize) break;
                Marshal.FreeHGlobal(buffer);
                bufferSize = Math.Max(bufferSize * 2, needed + 65536);
                buffer = Marshal.AllocHGlobal(bufferSize);
                st = NtQuerySystemInformation(SystemProcessInformation, buffer, bufferSize, out needed);
            }
            if (st != 0) { SetDiag("DiagKernelFail", st.ToString("X8")); return false; }
            return true;
        }

        static string TryGetPath(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(1024);
                int len = sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref len) ? sb.ToString(0, len) : "";
            }
            finally { CloseHandle(h); }
        }

        static bool ValidateLayout()
        {
            lastLayoutAttempt = DateTime.Now;
            int myPid = Process.GetCurrentProcess().Id;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (!EnsureBuffer()) { layoutOk = false; return false; }

                int off = 0, guard = 0;
                while (guard++ < 8192)
                {
                    if (off + MinEntrySize > bufferSize) break;
                    int next = Marshal.ReadInt32(buffer, off + OffNext);
                    long pid = IntPtr.Size == 8 ? Marshal.ReadInt64(buffer, off + OffPid) : Marshal.ReadInt32(buffer, off + OffPid);
                    if (pid == myPid)
                    {
                        ulong r = (ulong)Marshal.ReadInt64(buffer, off + OffR);
                        ulong w = (ulong)Marshal.ReadInt64(buffer, off + OffW);
                        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, myPid);
                        if (h == IntPtr.Zero) break;
                        IO_COUNTERS c;
                        bool ok = GetProcessIoCounters(h, out c);
                        CloseHandle(h);
                        // 区间判定：两次读取之间自身有 I/O，API 值应略大于内核值；
                        // 容差取 max(16MB, 1%)，偏移错位时差值通常远超容差
                        ulong tolR = Math.Max(16UL * 1024 * 1024, r / 100);
                        ulong tolW = Math.Max(16UL * 1024 * 1024, w / 100);
                        if (ok && c.ReadTransferCount >= r && c.ReadTransferCount - r <= tolR
                               && c.WriteTransferCount >= w && c.WriteTransferCount - w <= tolW)
                        {
                            SetDiag("DiagKernelOk", "");
                            return true;
                        }
                        break;
                    }
                    if (next == 0) break;
                    off += next;
                }
                System.Threading.Thread.Sleep(50);
            }
            SetDiag("DiagLayoutFail", "");
            return false;
        }

        // ---------- 兜底路径：WMI（补齐 Dispose，带超时） ----------
        static List<ProcIoSnapshot> SnapshotWmi()
        {
            // WMI 可能挂起无超时：放后台线程，5 秒未回就放弃本轮（线程只写本地结果）
            List<ProcIoSnapshot> result = null;
            var th = new System.Threading.Thread((System.Threading.ThreadStart)delegate { result = SnapshotWmiCore(); });
            th.IsBackground = true;
            th.Start();
            if (!th.Join(5000))
            {
                SetDiag("DiagWmiEx", "");
                return new List<ProcIoSnapshot>(0);
            }
            return result ?? new List<ProcIoSnapshot>(0);
        }

        static List<ProcIoSnapshot> SnapshotWmiCore()
        {
            var result = new List<ProcIoSnapshot>(8);
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId,Name,ExecutablePath,ReadTransferCount,WriteTransferCount,ReadOperationCount,WriteOperationCount,OtherOperationCount,CreationDate FROM Win32_Process"))
                using (ManagementObjectCollection col = searcher.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string name = (o["Name"] as string) ?? "";
                            string path = (o["ExecutablePath"] as string) ?? "";
                            if ((int)ToU64(o["ProcessId"]) == SelfPid) continue;
                            if (!NameMatches(name) && !(path.Length > 0 && PathRe.IsMatch(path))) continue;
                            result.Add(new ProcIoSnapshot
                            {
                                Pid = (int)ToU64(o["ProcessId"]),
                                Name = name,
                                Path = path,
                                CreateTicks = ParseCreationTicks(o["CreationDate"] as string),
                                ReadBytes = ToU64(o["ReadTransferCount"]),
                                WriteBytes = ToU64(o["WriteTransferCount"]),
                                ReadOps = ToU64(o["ReadOperationCount"]),
                                WriteOps = ToU64(o["WriteOperationCount"]),
                                OtherOps = ToU64(o["OtherOperationCount"]),
                                Source = IoSource.Wmi
                            });
                        }
                    }
                }
            }
            catch
            {
                SetDiag("DiagWmiEx", "");
            }
            return result;
        }

        static long ParseCreationTicks(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            try { return ManagementDateTimeConverter.ToDateTime(s).ToFileTimeUtc(); }
            catch { return 0; }
        }

        static ulong ToU64(object o)
        {
            if (o == null) return 0;
            try { return Convert.ToUInt64(o); } catch { return 0; }
        }

        public static void Release()
        {
            if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; }
            pathCache.Clear();
        }
    }

    // ============================================================ 趋势图控件
    public class TrendChart : Control
    {
        private List<float> readData = new List<float>();
        private List<float> writeData = new List<float>();
        public int MaxPoints = 180;
        public Color ReadColor = Color.FromArgb(56, 189, 248);
        public Color WriteColor = Color.FromArgb(250, 204, 21);
        public Color GridColor = Color.FromArgb(40, 50, 64);
        public Color LabelColor = Color.FromArgb(120, 130, 150);
        public float ScaleMax = 30f;

        private readonly Pen gridPen;
        private readonly SolidBrush lblBrush;
        private readonly Font lblFont;
        private readonly Pen readPen, writePen;
        private readonly SolidBrush readBrush, writeBrush;

        public TrendChart()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(22, 28, 38);
            gridPen = new Pen(GridColor, 1);
            lblBrush = new SolidBrush(LabelColor);
            lblFont = new Font("Segoe UI", 7.5f);
            readPen = new Pen(ReadColor, 2f) { LineJoin = LineJoin.Round };
            writePen = new Pen(WriteColor, 2f) { LineJoin = LineJoin.Round };
            readBrush = new SolidBrush(ReadColor);
            writeBrush = new SolidBrush(WriteColor);
        }

        public void AddSample(float read, float write)
        {
            readData.Add(read);
            writeData.Add(write);
            if (readData.Count > MaxPoints) readData.RemoveAt(0);
            if (writeData.Count > MaxPoints) writeData.RemoveAt(0);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(22, 28, 38));
            int w = Width, h = Height;
            int padL = 46, padR = 8, padT = 10, padB = 22;
            int plotW = w - padL - padR;
            int plotH = h - padT - padB;
            if (plotW <= 0 || plotH <= 0) return;

            float maxVal = Math.Max(ScaleMax, 10f);
            foreach (var v in readData) if (v > maxVal) maxVal = v * 1.15f;
            foreach (var v in writeData) if (v > maxVal) maxVal = v * 1.15f;

            int gridLines = 4;
            for (int i = 0; i <= gridLines; i++)
            {
                float y = padT + plotH * i / (float)gridLines;
                g.DrawLine(gridPen, padL, y, padL + plotW, y);
                float val = maxVal * (1 - i / (float)gridLines);
                g.DrawString(val.ToString("0.#", L10n.Culture), lblFont, lblBrush, 2, y - 7);
            }
            g.DrawString("MB/s", lblFont, lblBrush, 4, padT - 2);

            var now = DateTime.Now;
            for (int i = 0; i <= 2; i++)
            {
                float x = padL + plotW * i / 2f;
                float y = padT + plotH + 4;
                var t = now.AddSeconds(-(2 - i) * MaxPoints / 2.0);
                g.DrawString(t.ToString("HH:mm:ss"), lblFont, lblBrush, x - 22, y);
            }

            DrawSeries(g, readData, readPen, padL, padT, plotW, plotH, maxVal);
            DrawSeries(g, writeData, writePen, padL, padT, plotW, plotH, maxVal);

            int lx = padL + 8, ly = padT + 4;
            string legendR = L10n.T("LegendRead"), legendW = L10n.T("LegendWrite");
            g.FillRectangle(readBrush, lx, ly, 10, 10);
            g.DrawString(legendR, lblFont, readBrush, lx + 14, ly - 1);
            int lx2 = lx + 14 + (int)g.MeasureString(legendR, lblFont).Width + 12;
            g.FillRectangle(writeBrush, lx2, ly, 10, 10);
            g.DrawString(legendW, lblFont, writeBrush, lx2 + 14, ly - 1);
        }

        private void DrawSeries(Graphics g, List<float> data, Pen pen, int padL, int padT, int plotW, int plotH, float maxVal)
        {
            if (data.Count < 2) return;
            float stepX = plotW / (float)(MaxPoints - 1);
            int start = MaxPoints - data.Count;
            for (int i = 1; i < data.Count; i++)
            {
                float x0 = padL + (start + i - 1) * stepX;
                float x1 = padL + (start + i) * stepX;
                float y0 = padT + plotH - (data[i - 1] / maxVal) * plotH;
                float y1 = padT + plotH - (data[i] / maxVal) * plotH;
                g.DrawLine(pen, x0, y0, x1, y1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                gridPen.Dispose(); lblBrush.Dispose(); lblFont.Dispose();
                readPen.Dispose(); writePen.Dispose(); readBrush.Dispose(); writeBrush.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ============================================================ 进程快照（用于判定）
    public class AceProc
    {
        public int Pid;
        public string Name = "";
        public string Path = "";
        public ulong R, W, RO, WO, OO;   // 累计计数
        public long Born;                 // CreateTicks 标识
    }

    public class AceSample
    {
        public int Pid;
        public string Name = "";
        public double R, W, RO, WO, OO;  // 速率
    }

    // ============================================================ 主窗体
    public class MainForm : Form
    {
        // 阈值参数
        private double Interval = 1.0;
        // 阈值默认值；可被注册表 HKCU\Software\AceDiskMonitor 的
        // WriteSustainMBps / WriteSpikeMBps / CumulativeGB 覆盖（见 LoadSettings）
        private double SpikeMBps = 60.0;
        private double WriteMBps = 10.0; private int WriteSustain = 3;
        private double TotalGB = 50.0;      // 默认 50GB，避免完整校验游戏目录误报
        private bool Adaptive = true; private int BaselineSec = 60;
        private DateTime muteUntil = DateTime.MinValue;

        // 主题色
        private static readonly Color C_Bg = Color.FromArgb(18, 22, 30);
        private static readonly Color C_Panel = Color.FromArgb(28, 34, 46);
        private static readonly Color C_Text = Color.FromArgb(226, 232, 240);
        private static readonly Color C_Sub = Color.FromArgb(120, 130, 150);
        private static readonly Color C_Accent = Color.FromArgb(56, 189, 248);
        private static readonly Color C_Green = Color.FromArgb(74, 222, 128);
        private static readonly Color C_Red = Color.FromArgb(248, 113, 113);
        private static readonly Color C_RedBg = Color.FromArgb(127, 29, 29);
        private static readonly Color C_Idle = Color.FromArgb(100, 116, 139);

        // UI 控件
        private Panel statusDot, banner;
        private Label statusText, timeLabel, threshText, sourceLabel;
        private Label metricReadV, metricWriteV, metricIopsV, metricMetaV;
        private TrendChart chart;
        private RichTextBox procBox;
        private CheckBox autoStartCheck;
        private ComboBox langBox;
        private Label chartTitle, infoTitle, threshTitle, procTitle, bannerLabel;
        private Label[] metricTitles = new Label[4];
        private Label[] metricUnits = new Label[4];
        private Dictionary<string, Label> infoKeyLabels = new Dictionary<string, Label>();
        private ToolStripMenuItem trayShowItem, trayExitItem, trayMuteItem;
        private Icon trayIconImage;
        private int lastAceCount = 0;
        private string bannerKey = "";
        private object[] bannerArgs = new object[0];
        private string bannerDetailKey = "";        // 横幅细节存 key+原始参数，切语言重排
        private object[] bannerDetailArgs = new object[0];
        private List<Font> ownedFonts = new List<Font>();
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private Dictionary<string, Label> infoRows = new Dictionary<string, Label>();
        private bool allowExit = false;
        private bool scaling = false;
        private Size baseFormSize;
        private Dictionary<Control, Rectangle> baseBounds = new Dictionary<Control, Rectangle>();
        private Dictionary<Control, float> baseFontSize = new Dictionary<Control, float>();
        private Dictionary<string, Font> fontCache = new Dictionary<string, Font>();
        private Timer resizeDebounce;

        // 监控状态
        private Dictionary<int, AceProc> prev = new Dictionary<int, AceProc>();
        private bool sessionActive = false;
        private DateTime sessionStart;
        private long sessReadBytes = 0, sessWriteBytes = 0;
        private double sessPeakRead = 0, sessPeakWrite = 0;
        private int sessAlarms = 0;
        private double writeSustainSec = 0;  // 真实秒数
        private bool inAlarm = false, totalLatched = false, baseDone = false;
        private DateTime alarmStart, lastBeep = DateTime.MinValue, sessionEpoch;
        private double effWriteMBps, effSpikeMBps;
private List<double> baseW = new List<double>();
        private System.Threading.Timer timer;   // 后台采样 timer（System.Threading.Timer）
        private DateTime? lastSampleAt = null;

        // 后台采样线程相关
        private readonly object gate = new object();
        private List<ProcIoSnapshot> lastSnap = new List<ProcIoSnapshot>();
        private long snapSeq = 0, lastSnapSeq = 0, processedSeq = 0;
        private DateTime lastSnapAt = DateTime.MinValue;
        private int sampling = 0;   // Timer 重入 guard
        // UI 缓存（隐藏到托盘时只判定不渲染，恢复显示时用缓存刷一次）
        private bool uiAcePresent = false;
        private double uiTotR = 0, uiTotW = 0, uiTotRO = 0, uiTotOO = 0;
        private List<AceSample> uiSamples = new List<AceSample>();

        public MainForm()
        {
            L10n.Load();
            LoadSettings();
            CleanupOldLogs();
            FixAutoStartPath();
            BuildUI();
            StartActivateListener();
            ResetEffectiveThresholds();
            UpdateThresholdText();
            UpdateSourceLabel();
        }

        // ------------------------------------------------------------ 日志
        private static string logDirCache = null;
        private static readonly object logGate = new object();
        private static readonly Dictionary<string, DateTime> logRate = new Dictionary<string, DateTime>();

        private static string LogDir()
        {
            if (logDirCache != null) return logDirCache;
            try
            {
                logDirCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AceDiskMonitor", "log");
                Directory.CreateDirectory(logDirCache);
            }
            catch { logDirCache = ""; }
            return logDirCache;
        }

        // rateKey 非空时同类日志 1 分钟最多一条（异常刷屏防护）
        public static void Log(string msg, string rateKey = null)
        {
            try
            {
                lock (logGate)
                {
                    if (rateKey != null)
                    {
                        DateTime last;
                        if (logRate.TryGetValue(rateKey, out last) && (DateTime.Now - last).TotalSeconds < 60) return;
                        logRate[rateKey] = DateTime.Now;
                    }
                    string dir = LogDir();
                    if (dir == "") return;
                    string file = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    File.AppendAllText(file, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        private static void CleanupOldLogs()
        {
            try
            {
                string dir = LogDir();
                if (dir == "" || !Directory.Exists(dir)) return;
                DateTime cutoff = DateTime.Now.AddDays(-30);
                foreach (string f in Directory.GetFiles(dir, "*.log"))
                {
                    try { if (File.GetLastWriteTime(f) < cutoff) File.Delete(f); } catch { }
                }
            }
            catch { }
        }

        // ------------------------------------------------------------ 设置（注册表）
        private void LoadSettings()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\AceDiskMonitor", false))
                {
                    if (k == null) return;
                    double v;
                    if (TryRegDouble(k, "WriteSustainMBps", out v) && v > 0 && v <= 10000) WriteMBps = v;
                    if (TryRegDouble(k, "WriteSpikeMBps", out v) && v > 0 && v <= 10000) SpikeMBps = v;
                    if (TryRegDouble(k, "CumulativeGB", out v) && v > 0 && v <= 100000) TotalGB = v;
                    object mu = k.GetValue("MuteUntilTicks");
                    if (mu != null)
                    {
                        long ticks;
                        if (long.TryParse(mu.ToString(), out ticks) && ticks > 0)
                            muteUntil = new DateTime(ticks);
                    }
                }
            }
            catch { }
        }

        private static bool TryRegDouble(Microsoft.Win32.RegistryKey k, string name, out double v)
        {
            v = 0;
            object o = k.GetValue(name);
            if (o == null) return false;
            return double.TryParse(o.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                || double.TryParse(o.ToString(), out v);
        }

        private void SaveMute()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\AceDiskMonitor"))
                    k.SetValue("MuteUntilTicks", muteUntil.Ticks.ToString(CultureInfo.InvariantCulture));
            }
            catch { }
        }

        private bool IsMuted { get { return DateTime.Now < muteUntil; } }

        // ------------------------------------------------------------ UI 构建
        private Panel MakeCard(int x, int y, int w, int h)
        {
            var p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(w, h);
            p.BackColor = C_Panel;
            p.Padding = new Padding(14);
            return p;
        }

        private Label MakeLabel(string text, int x, int y, int w, int h, Font f, Color c, bool right = false)
        {
            var l = new Label();
            l.Text = text; l.Location = new Point(x, y); l.Size = new Size(w, h);
            l.ForeColor = c; l.Font = f; l.BackColor = Color.Transparent;
            l.TextAlign = right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            return l;
        }

        private void RegisterScale(Control c)
        {
            if (c == null) return;
            baseBounds[c] = new Rectangle(c.Location, c.Size);
            if (c.Font != null) baseFontSize[c] = c.Font.Size;
        }

        private void ApplyScale()
        {
            if (scaling || baseFormSize.Width <= 0 || baseFormSize.Height <= 0) return;
            scaling = true;
            float sx = (float)ClientSize.Width / baseFormSize.Width;
            float sy = (float)ClientSize.Height / baseFormSize.Height;
            float fs = Math.Min(sx, sy);
            SuspendLayout();
            try
            {
                foreach (var kv in baseBounds)
                {
                    Control c = kv.Key;
                    if (c == null || c.IsDisposed) continue;
                    Rectangle b = kv.Value;
                    c.Location = new Point((int)(b.X * sx), (int)(b.Y * sy));
                    c.Size = new Size((int)(b.Width * sx), (int)(b.Height * sy));
                    if (baseFontSize.ContainsKey(c) && c.Font != null)
                    {
                        float target = baseFontSize[c] * fs;
                        float cur = c.Font.Size;
                        if (Math.Abs(target - cur) > 0.5f)
                        {
                            try
                            {
                                Font cached = GetScaledFont(c.Font, target);
                                if (cached != null) c.Font = cached;
                            }
                            catch { }
                        }
                    }
                }
            }
            finally { ResumeLayout(); }
            scaling = false;
        }

        private Font GetScaledFont(Font baseFont, float size)
        {
            string key = baseFont.FontFamily.Name + "|" + (int)baseFont.Style + "|" + size.ToString("0.0");
            Font cached;
            if (fontCache.TryGetValue(key, out cached)) return cached;
            cached = new Font(baseFont.FontFamily, size, baseFont.Style);
            fontCache[key] = cached;
            return cached;
        }

        private void BuildUI()
        {
            Text = L10n.T("AppTitle");
            Size = new Size(860, 620);
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = C_Bg;
            ForeColor = C_Text;
            Font = new Font("Microsoft YaHei UI", 9f);
            baseFormSize = new Size(860, 620);

            var fBold11 = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            var f9 = new Font("Microsoft YaHei UI", 9f);
            var fBold9 = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            var f85 = new Font("Microsoft YaHei UI", 8.5f);
            var f8 = new Font("Microsoft YaHei UI", 8f);
            var fConsolas = new Font("Consolas", 22f, FontStyle.Bold);
            var fConsolasSmall = new Font("Consolas", 8.5f);
            ownedFonts.AddRange(new Font[] { fBold11, f9, fBold9, f85, f8, fConsolas, fConsolasSmall });

            // 顶部状态栏
            var topBar = MakeCard(12, 12, 820, 92);
            topBar.Padding = new Padding(18);

            statusDot = new Panel();
            statusDot.Size = new Size(14, 14);
            statusDot.Location = new Point(2, 4);
            statusDot.BackColor = C_Idle;
            using (var gp = new GraphicsPath()) { gp.AddEllipse(0, 0, 14, 14); statusDot.Region = new Region(gp); }

            statusText = MakeLabel(L10n.T("Waiting"), 24, 0, 440, 24, fBold11, C_Sub);

            // 数据来源标签（P0-5：显示采样方式）
            sourceLabel = MakeLabel(L10n.F("DataSource", L10n.T("Initializing")), 24, 26, 460, 18, f8, C_Sub);

            timeLabel = MakeLabel("", 0, 0, 175, 24, f9, C_Sub, true);
            timeLabel.Location = new Point(632, 4);

            autoStartCheck = new CheckBox();
            autoStartCheck.Text = L10n.T("AutoStart");
            autoStartCheck.Location = new Point(500, 2);
            autoStartCheck.Size = new Size(200, 24);
            autoStartCheck.ForeColor = C_Sub;
            autoStartCheck.Font = f9;
            autoStartCheck.Checked = IsAutoStartEnabled();
            autoStartCheck.CheckedChanged += AutoStartCheck_Changed;

            topBar.Controls.Add(statusDot);
            topBar.Controls.Add(statusText);
            topBar.Controls.Add(sourceLabel);
            langBox = new ComboBox();
            langBox.DropDownStyle = ComboBoxStyle.DropDownList;
            langBox.Location = new Point(500, 32);
            langBox.Size = new Size(130, 24);
            langBox.Font = f9;
            langBox.BackColor = C_Panel;
            langBox.ForeColor = C_Text;
            foreach (string n in L10n.Names) langBox.Items.Add(n);
            langBox.SelectedIndex = Math.Max(0, Array.IndexOf(L10n.Codes, L10n.Lang));
            langBox.SelectedIndexChanged += delegate
            {
                int idx = langBox.SelectedIndex;
                if (idx < 0 || idx >= L10n.Codes.Length) return;
                if (L10n.Lang == L10n.Codes[idx]) return;
                L10n.Lang = L10n.Codes[idx];
                L10n.Save();
                ApplyLanguage();
            };

            topBar.Controls.Add(autoStartCheck);
            topBar.Controls.Add(langBox);
            topBar.Controls.Add(timeLabel);
            Controls.Add(topBar);
            RegisterScale(topBar);
            RegisterScale(statusDot);
            RegisterScale(timeLabel);
            RegisterScale(statusText);
            RegisterScale(sourceLabel);
            RegisterScale(autoStartCheck);
            RegisterScale(langBox);

            // 指标卡
            int metricsY = 116, cardW = 196, cardH = 84, gap = 12;
            var defs = new[] { new { K = "read", T = "ReadSpeed", U = "MB/s" },
                               new { K = "write", T = "WriteSpeed", U = "MB/s" },
                               new { K = "iops", T = "ReadIops", U = "PerSec" },
                               new { K = "meta", T = "MetaOps", U = "PerSec" } };
            var metricValues = new Dictionary<string, Label>();
            for (int i = 0; i < defs.Length; i++)
            {
                int x = 12 + i * (cardW + gap);
                var card = MakeCard(x, metricsY, cardW, cardH);
                var t = MakeLabel(L10n.T(defs[i].T), 0, 2, cardW, 18, f85, C_Sub);
                var v = MakeLabel("0.00", 0, 24, cardW, 40, fConsolas, C_Accent);
                var u = MakeLabel(defs[i].U == "MB/s" ? "MB/s" : L10n.T(defs[i].U), 0, 62, cardW, 16, f8, C_Sub);
                metricTitles[i] = t; metricUnits[i] = u;
                card.Controls.Add(t); card.Controls.Add(v); card.Controls.Add(u);
                Controls.Add(card);
                metricValues[defs[i].K] = v;
                RegisterScale(card);
                RegisterScale(t);
                RegisterScale(v);
                RegisterScale(u);
            }
            metricReadV = metricValues["read"]; metricWriteV = metricValues["write"];
            metricIopsV = metricValues["iops"]; metricMetaV = metricValues["meta"];

            // 趋势图（左列）
            var chartCard = MakeCard(12, 212, 500, 260);
            chartTitle = MakeLabel(L10n.T("ChartTitle"), 0, 0, 500, 20, fBold9, C_Text);
            chart = new TrendChart();
            chart.Location = new Point(0, 26);
            chart.Size = new Size(472, 220);
            chartCard.Controls.Add(chartTitle);
            chartCard.Controls.Add(chart);
            Controls.Add(chartCard);
            RegisterScale(chartCard);
            RegisterScale(chartTitle);
            RegisterScale(chart);

            // 右侧会话信息（右列）
            var infoCard = MakeCard(524, 212, 308, 260);
            infoTitle = MakeLabel(L10n.T("SessionInfo"), 0, 0, 308, 20, fBold9, C_Text);
            infoCard.Controls.Add(infoTitle);
            RegisterScale(infoTitle);
            var infoDefs = new[] { "ProcCount", "SessionDuration", "TotalRead", "TotalWrite", "PeakRead", "PeakWrite", "AlarmCount" };
            int iy = 28;
            foreach (var d in infoDefs)
            {
                var k = MakeLabel(L10n.T(d), 0, iy, 140, 22, f9, C_Sub);
                var v = MakeLabel(d == "SessionDuration" ? "—" : (d == "ProcCount" || d == "AlarmCount" ? "0" : (d == "TotalRead" || d == "TotalWrite") ? "0.0 GB" : "0.00 MB/s"), 140, iy, 150, 22, fBold9, C_Text, true);
                infoCard.Controls.Add(k);
                infoCard.Controls.Add(v);
                infoRows[d] = v;
                infoKeyLabels[d] = k;
                RegisterScale(k);
                RegisterScale(v);
                iy += 26;
            }
            Controls.Add(infoCard);
            RegisterScale(infoCard);

            // 阈值说明（右下角）
            var threshCard = MakeCard(524, 484, 308, 110);
            threshTitle = MakeLabel(L10n.T("ThresholdTitle"), 0, 0, 308, 20, fBold9, C_Text);
            threshCard.Controls.Add(threshTitle);
            threshText = MakeLabel("", 0, 24, 308, 76, f8, C_Sub);
            threshCard.Controls.Add(threshText);
            Controls.Add(threshCard);
            RegisterScale(threshCard);
            RegisterScale(threshTitle);
            RegisterScale(threshText);

            // 进程明细（底部）
            var procCard = MakeCard(12, 484, 500, 110);
            procTitle = MakeLabel(L10n.T("ProcDetailTitle"), 0, 0, 500, 20, fBold9, C_Text);
            procCard.Controls.Add(procTitle);
            procBox = new RichTextBox();
            procBox.Location = new Point(0, 24);
            procBox.Size = new Size(472, 76);
            procBox.BackColor = Color.FromArgb(22, 28, 38);
            procBox.ForeColor = C_Text;
            procBox.BorderStyle = BorderStyle.None;
            procBox.ReadOnly = true;
            procBox.Font = fConsolasSmall;
            procCard.Controls.Add(procBox);
            Controls.Add(procCard);
            RegisterScale(procCard);
            RegisterScale(procTitle);
            RegisterScale(procBox);

            // 报警横幅
            banner = new Panel();
            banner.Dock = DockStyle.Top;
            banner.Height = 0;
            banner.BackColor = C_RedBg;
            banner.Visible = false;
            bannerLabel = new Label();
            bannerLabel.Dock = DockStyle.Fill;
            bannerLabel.TextAlign = ContentAlignment.MiddleCenter;
            bannerLabel.ForeColor = Color.White;
            bannerLabel.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            ownedFonts.Add(bannerLabel.Font);
            banner.Controls.Add(bannerLabel);
            Controls.Add(banner);
            banner.BringToFront();

            // 系统托盘
            BuildTray();
        }

        private void BuildTray()
        {
            trayMenu = new ContextMenuStrip();
            trayShowItem = new ToolStripMenuItem(L10n.T("TrayShow"));
            var showItem = trayShowItem;
            showItem.Click += delegate { ShowFromTray(); };
            trayMuteItem = new ToolStripMenuItem(L10n.T(IsMuted ? "TrayUnmute" : "TrayMute1h"));
            trayMuteItem.Click += delegate
            {
                if (IsMuted)
                {
                    muteUntil = DateTime.MinValue;
                    Log(L10n.T("LogMuteOff"));
                }
                else
                {
                    muteUntil = DateTime.Now.AddHours(1);
                    Log(L10n.F("LogMuteOn", muteUntil.ToString("HH:mm")));
                }
                SaveMute();
                trayMuteItem.Text = L10n.T(IsMuted ? "TrayUnmute" : "TrayMute1h");
            };
            trayExitItem = new ToolStripMenuItem(L10n.T("TrayExit"));
            var exitItem = trayExitItem;
            exitItem.Click += delegate { allowExit = true; Close(); };
            trayMenu.Items.Add(showItem);
            trayMenu.Items.Add(trayMuteItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(exitItem);

            trayIcon = new NotifyIcon();
            trayIcon.Text = L10n.T("AppTitle");
            try { trayIconImage = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); trayIcon.Icon = trayIconImage; this.Icon = trayIconImage; }
            catch { trayIcon.Icon = SystemIcons.Application; }
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { ShowFromTray(); };
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            RenderUi(DateTime.Now);   // 恢复显示立即用缓存刷一次
        }

        // ------------------------------------------------------------ 阈值
        private void ResetEffectiveThresholds()
        {
            effWriteMBps = WriteMBps; effSpikeMBps = SpikeMBps;
        }

        // P0-4：滚动窗口 + 最小样本数 + 硬下限的自适应基线
        private void UpdateAdaptive()
        {
            const int MinSamples = 20;   // 至少 20 个安静样本才启用自适应，避免单样本 sigma=0 误报

            double wMean, wStd;
            Stats(baseW, out wMean, out wStd);

            if (baseW.Count >= MinSamples && wStd > 0)
            {
                // mean + 2.5σ + 硬下限；突发阈值绑有效持续写入阈值（默认 10→60 即 6 倍）
                effWriteMBps = Math.Max(WriteMBps, wMean + 2.5 * wStd);
                effSpikeMBps = Math.Max(SpikeMBps, effWriteMBps * 6.0);
            }
            else
            {
                ResetEffectiveThresholds();   // 样本不足或 σ=0，退回硬编码默认
            }
        }

        private void Stats(List<double> list, out double mean, out double std)
        {
            if (list.Count == 0) { mean = 0; std = 0; return; }
            double sum = 0; foreach (var v in list) sum += v;
            mean = sum / list.Count;
            double ss = 0; foreach (var v in list) ss += (v - mean) * (v - mean);
            std = Math.Sqrt(ss / list.Count);
        }

        private void UpdateThresholdText()
        {
            // 仅写入报警：读取不报警
            threshText.Text =
                L10n.F("ThresholdText",
                    effWriteMBps, WriteSustain, effSpikeMBps, TotalGB);
        }

        private void UpdateSourceLabel()
        {
            string src = AceProcessSampler.Diagnostics ?? "";
            if (src == "") src = L10n.T("Initializing");
            sourceLabel.Text = L10n.F("DataSource", src);
        }

        // ------------------------------------------------------------ 工具
        private static long ToLong(object o) { try { return o == null ? 0 : Convert.ToInt64(o); } catch { return 0; } }

        private string FormatDuration(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var ts = TimeSpan.FromSeconds(seconds);
            if (ts.TotalHours >= 1) return L10n.F("DurHMS", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            if (ts.TotalMinutes >= 1) return L10n.F("DurMS", ts.Minutes, ts.Seconds);
            return L10n.F("DurS", ts.TotalSeconds);
        }

        private void Beep()
        {
            if (IsMuted) return;
            try { System.Media.SystemSounds.Hand.Play(); } catch { }
        }

        private void ShowBanner(string key, params object[] args)
        {
            bannerKey = key; bannerArgs = args;
            bannerDetailKey = ""; bannerDetailArgs = new object[0];
            RenderBanner();
            banner.Height = 44;
            banner.Visible = true;
        }

        // 细节（如持续/突发写入）存 key+原始参数，切语言时按新语言重排
        private void ShowBannerDetail(string key, string detailKey, params object[] detailArgs)
        {
            bannerKey = key; bannerArgs = new object[0];
            bannerDetailKey = detailKey; bannerDetailArgs = detailArgs;
            RenderBanner();
            banner.Height = 44;
            banner.Visible = true;
        }

        private void RenderBanner()
        {
            if (bannerLabel == null || bannerKey == "") return;
            if (bannerDetailKey != "")
                bannerLabel.Text = L10n.F(bannerKey, L10n.F(bannerDetailKey, bannerDetailArgs));
            else
                bannerLabel.Text = L10n.F(bannerKey, bannerArgs);
        }

        // 进程名按显示宽度（CJK=2）截断/补齐到 22，避免等宽字体下列错位
        private static string PadName(string name)
        {
            if (name == null) name = "";
            int w = 0; int cut = name.Length;
            for (int i = 0; i < name.Length; i++)
            {
                int cw = name[i] >= 0x1100 ? 2 : 1;
                if (w + cw > 22) { cut = i; break; }
                w += cw;
            }
            string t = name.Substring(0, cut);
            return t + new string(' ', Math.Max(0, 22 - w));
        }

        private void ApplyLanguage()
        {
            Text = L10n.T("AppTitle");
            if (trayIcon != null) trayIcon.Text = L10n.T("AppTitle");
            if (trayShowItem != null) trayShowItem.Text = L10n.T("TrayShow");
            if (trayExitItem != null) trayExitItem.Text = L10n.T("TrayExit");
            if (autoStartCheck != null) autoStartCheck.Text = L10n.T("AutoStart");
            string[] metricKeys = new string[] { "ReadSpeed", "WriteSpeed", "ReadIops", "MetaOps" };
            for (int i = 0; i < 4; i++)
            {
                if (metricTitles[i] != null) metricTitles[i].Text = L10n.T(metricKeys[i]);
                if (metricUnits[i] != null && i >= 2) metricUnits[i].Text = L10n.T("PerSec");
            }
            if (chartTitle != null) chartTitle.Text = L10n.T("ChartTitle");
            if (infoTitle != null) infoTitle.Text = L10n.T("SessionInfo");
            foreach (var kv in infoKeyLabels) kv.Value.Text = L10n.T(kv.Key);
            if (threshTitle != null) threshTitle.Text = L10n.T("ThresholdTitle");
            if (procTitle != null) procTitle.Text = L10n.T("ProcDetailTitle");
            UpdateThresholdText();
            UpdateSourceLabel();
            if (inAlarm) { statusText.Text = L10n.T("StatusAlarm"); }
            else if (sessionActive) { statusText.Text = L10n.F("Monitoring", lastAceCount); }
            else { statusText.Text = L10n.T("Waiting"); }
            if (trayMuteItem != null) trayMuteItem.Text = L10n.T(IsMuted ? "TrayUnmute" : "TrayMute1h");
            if (banner.Visible) RenderBanner();
            if (chart != null) chart.Invalidate();
        }

        private void HideBanner() { banner.Visible = false; banner.Height = 0; }

        // ------------------------------------------------------------ 自启动（P1-7：改用注册表 Run 键，带引号真实路径）
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "ACE硬盘监控";

        private string CurrentExePath()
        {
            try { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
            catch { return ""; }
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    return k.GetValue(RunValueName) != null;
                }
            }
            catch { return false; }
        }

        // exe 移动/改名后 Run 值指向旧路径：启动时自动修正为当前路径
        private void FixAutoStartPath()
        {
            try
            {
                string exe = CurrentExePath();
                if (exe == "") return;
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    object v = k.GetValue(RunValueName);
                    if (v != null && v.ToString() != "\"" + exe + "\"")
                    {
                        k.SetValue(RunValueName, "\"" + exe + "\"");
                        Log(L10n.F("LogAutoStartOn", exe));
                    }
                }
            }
            catch { }
        }

        // 单实例激活：监听命名事件（第二实例 Set 后激活窗口），不靠窗口标题
        private System.Threading.Thread activateThread;
        private void StartActivateListener()
        {
            var ev = Program.ActivateEvent;
            if (ev == null) return;
            activateThread = new System.Threading.Thread((System.Threading.ThreadStart)delegate
            {
                while (!allowExit)
                {
                    try { if (!ev.WaitOne(500)) continue; }
                    catch { break; }
                    if (allowExit) break;
                    try { BeginInvoke((Action)ShowFromTray); }
                    catch { break; }
                }
            });
            activateThread.IsBackground = true;
            activateThread.Start();
        }

        private void AutoStartCheck_Changed(object sender, EventArgs e)
        {
            try
            {
                if (autoStartCheck.Checked)
                {
                    // 启用：写入 HKCU Run 键，指向当前 exe 真实路径（带引号）
                    string exe = CurrentExePath();
                    if (exe == "") { autoStartCheck.Checked = false; return; }
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        k.SetValue(RunValueName, "\"" + exe + "\"");
                    }
                    Log(L10n.F("LogAutoStartOn", exe));
                }
                else
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                    {
                        if (k != null) k.DeleteValue(RunValueName, false);
                    }
                    Log(L10n.T("LogAutoStartOff"));
                }
            }
            catch (Exception ex)
            {
                Log(L10n.F("LogAutoStartFail", ex.Message));
                autoStartCheck.CheckedChanged -= AutoStartCheck_Changed;
                autoStartCheck.Checked = IsAutoStartEnabled();
                autoStartCheck.CheckedChanged += AutoStartCheck_Changed;
            }
        }

        // ------------------------------------------------------------ 采样（后台线程）
        private void StartSampler()
        {
            timer = new System.Threading.Timer(_ =>
            {
                // 重入 guard：上一轮未完（WMI 慢/系统卡）就跳过本轮，防静态缓冲竞态
                if (System.Threading.Interlocked.Exchange(ref sampling, 1) == 1) return;
                try
                {
                    DateTime at = DateTime.Now;
                    var snap = AceProcessSampler.Snapshot();
                    long seq = System.Threading.Interlocked.Increment(ref snapSeq);
                    lock (gate) { lastSnap = snap; lastSnapSeq = seq; lastSnapAt = at; }
                    try { BeginInvoke((Action)ProcessSample); }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                }
                catch (Exception ex)
                {
                    Log(L10n.F("LogSamplerEx", ex.Message), "sampler");
                }
                finally { System.Threading.Interlocked.Exchange(ref sampling, 0); }
            }, null, 0, (int)(Interval * 1000));
        }

        // ------------------------------------------------------------ 主循环（UI 线程，轻量）
        private void ProcessSample()
        {
            try
            {
                List<ProcIoSnapshot> snap; long seq; DateTime now;
                lock (gate) { snap = lastSnap; seq = lastSnapSeq; now = lastSnapAt; }
                if (seq <= processedSeq) return;   // UI 队列积压时只处理最新快照
                processedSeq = seq;
                bool uiVisible = Visible && WindowState != FormWindowState.Minimized;
                if (uiVisible)
                {
                    timeLabel.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    UpdateSourceLabel();
                }

                // 把快照转成 AceProc map
                var curMap = new Dictionary<int, AceProc>();
                foreach (var s in snap)
                {
                    curMap[s.Pid] = new AceProc
                    {
                        Pid = s.Pid,
                        Name = s.Name,
                        Path = s.Path,
                        R = s.ReadBytes,
                        W = s.WriteBytes,
                        RO = s.ReadOps,
                        WO = s.WriteOps,
                        OO = s.OtherOps,
                        Born = s.CreateTicks
                    };
                }

                int aceCount = curMap.Count;
                lastAceCount = aceCount;
                bool acePresent = aceCount > 0;

                // P1-2：计算真实 elapsed；异常间隔（>3×Interval）丢弃样本并重建基线
                double dt = 0;
                if (lastSampleAt.HasValue) dt = (now - lastSampleAt.Value).TotalSeconds;
                lastSampleAt = now;
                if (dt > 3 * Interval)
                {
                    prev.Clear();          // 丢弃异常间隔，重建基线
                    dt = 0;
                }

                var samples = new List<AceSample>();
                double totR = 0, totW = 0, totRO = 0, totWO = 0, totOO = 0;
                long deltaR = 0, deltaW = 0;

                if (dt > 0)
                {
                    foreach (var kv in curMap)
                    {
                        var c = kv.Value;
                        if (!prev.ContainsKey(kv.Key)) continue;
                        var pv = prev[kv.Key];
                        if (pv.Born != c.Born) continue;   // PID 复用则跳过
                        long dR = (long)Math.Max(0L, (long)c.R - (long)pv.R);
                        long dW = (long)Math.Max(0L, (long)c.W - (long)pv.W);
                        long dRO = (long)Math.Max(0L, (long)c.RO - (long)pv.RO);
                        long dWO = (long)Math.Max(0L, (long)c.WO - (long)pv.WO);
                        long dOO = (long)Math.Max(0L, (long)c.OO - (long)pv.OO);
                        double r = dR / dt / (1024.0 * 1024.0);
                        double w = dW / dt / (1024.0 * 1024.0);
                        double ro = dRO / dt;
                        double wo = dWO / dt;
                        double oo = dOO / dt;
                        totR += r; totW += w; totRO += ro; totWO += wo; totOO += oo;
                        deltaR += dR; deltaW += dW;
                        samples.Add(new AceSample { Pid = c.Pid, Name = c.Name, R = r, W = w, RO = ro, WO = wo, OO = oo });
                    }
                }

                // 会话开始
                if (acePresent && !sessionActive)
                {
                    sessionActive = true;
                    sessionStart = now;
                    sessionEpoch = now;
                    sessReadBytes = 0; sessWriteBytes = 0;
                    sessPeakRead = 0; sessPeakWrite = 0; sessAlarms = 0;
                    totalLatched = false; inAlarm = false; baseDone = false;
                    writeSustainSec = 0;
                    baseW.Clear();
                    ResetEffectiveThresholds();
                    if (uiVisible)
                    {
                        UpdateThresholdText();
                        statusText.Text = L10n.F("Monitoring", aceCount);
                        statusText.ForeColor = C_Green;
                        statusDot.BackColor = C_Green;
                    }
                    Log(L10n.F("LogSessionStart", aceCount));
                }

                var kinds = new List<string>();
                double sysGB = 0;

                if (acePresent && dt > 0)
                {
                    sessReadBytes += deltaR;
                    sessWriteBytes += deltaW;
                    sysGB = sessWriteBytes / (1024.0 * 1024.0 * 1024.0);

                    // P0-4：滚动窗口基线（前 BaselineSec 秒内，安静样本入样）
                    if (Adaptive && !baseDone)
                    {
                        double el = (now - sessionEpoch).TotalSeconds;
                        if (el <= BaselineSec)
                        {
                            if (totR < 3.0 && totW < 3.0)
                            {
                                baseW.Add(totW);
                                if (baseW.Count > 300) baseW.RemoveAt(0);
                            }
                        }
                        else { baseDone = true; UpdateAdaptive(); if (uiVisible) UpdateThresholdText(); Log(L10n.F("LogBaseline", effWriteMBps, effSpikeMBps, TotalGB)); }
                    }

                    if (totR > sessPeakRead) sessPeakRead = totR;
                    if (totW > sessPeakWrite) sessPeakWrite = totW;

                    // 按真实秒数累加持续时长（仅写入参与报警）
                    if (totW >= effWriteMBps) writeSustainSec += dt; else writeSustainSec = 0;
                    bool writeSustained = writeSustainSec >= WriteSustain;

                    // 仅对写入报警：读取、扫描、元数据、IOPS 一律不报警
                    double peakProcW = 0; string peakProcName = "";
                    foreach (var s in samples) if (s.W > peakProcW) { peakProcW = s.W; peakProcName = s.Name; }
                    bool spikeWriteHit = peakProcW >= effSpikeMBps;

                    string kindKey = ""; object[] kindArgs = new object[0];
                    if (writeSustained)
                    {
                        kindKey = "SustainedWrite"; kindArgs = new object[] { totW, writeSustainSec };
                        kinds.Add(L10n.F(kindKey, kindArgs));
                    }
                    else if (spikeWriteHit)
                    {
                        kindKey = "SpikeWrite"; kindArgs = new object[] { peakProcName, peakProcW };
                        kinds.Add(L10n.F(kindKey, kindArgs));
                    }

                    bool alarmNow = kinds.Count > 0;
                    if (alarmNow)
                    {
                        if (!inAlarm)
                        {
                            inAlarm = true; alarmStart = now; lastBeep = now; sessAlarms++;
                            ShowBannerDetail("BannerAlarm", kindKey, kindArgs);
                            Beep();
                            Log(L10n.F("LogAlarm", string.Join(L10n.T("JoinSep"), kinds)));
                        }
                        else if ((now - lastBeep).TotalSeconds >= 12)
                        {
                            lastBeep = now;
                            ShowBannerDetail("BannerAlarmCont", kindKey, kindArgs);
                            Beep();
                        }
                        if (uiVisible)
                        {
                            statusDot.BackColor = C_Red;
                            statusText.Text = L10n.T("StatusAlarm");
                            statusText.ForeColor = C_Red;
                        }
                    }
                    else
                    {
                        if (inAlarm) { inAlarm = false; HideBanner(); }
                        if (sessionActive && uiVisible)
                        {
                            statusDot.BackColor = C_Green;
                            statusText.Text = L10n.F("Monitoring", aceCount);
                            statusText.ForeColor = C_Green;
                        }
                    }

                    // 累计写入阈值（默认 50GB）
                    if (!totalLatched && sysGB >= TotalGB)
                    {
                        totalLatched = true; sessAlarms++;
                        ShowBanner("BannerTotal", sysGB, TotalGB);
                        Beep();
                        Log(L10n.F("LogTotalAlarm", sysGB.ToString("N2", L10n.Culture)));
                    }
                }
                else if (!acePresent)
                {
                    writeSustainSec = 0;
                    if (inAlarm) { inAlarm = false; HideBanner(); }
                    if (uiVisible)
                    {
                        statusDot.BackColor = C_Idle;
                        statusText.Text = L10n.T("Waiting");
                        statusText.ForeColor = C_Sub;
                    }
                }

                if (sessionActive && !acePresent)
                {
                    sessionActive = false; inAlarm = false; HideBanner();
                    if (uiVisible)
                    {
                        statusDot.BackColor = C_Idle;
                        statusText.Text = L10n.T("Waiting");
                        statusText.ForeColor = C_Sub;
                    }
                    Log(L10n.T("LogSessionEnd"));
                }

                // 更新 UI 缓存；隐藏到托盘时跳过渲染（只做上面的报警判定）
                uiAcePresent = acePresent;
                uiTotR = totR; uiTotW = totW; uiTotRO = totRO; uiTotOO = totOO;
                uiSamples = samples;
                if (uiVisible)
                {
                    chart.AddSample((float)totR, (float)totW);
                    RenderUi(now);
                }

                prev = curMap;
            }
            catch (Exception ex)
            {
                Log(L10n.F("LogUiEx", ex.Message), "ui");
            }
        }

        private void RenderUi(DateTime now)
        {
            if (metricReadV == null) return;
            if (uiAcePresent)
            {
                metricReadV.Text = uiTotR.ToString("N2", L10n.Culture);
                metricWriteV.Text = uiTotW.ToString("N2", L10n.Culture);
                metricIopsV.Text = uiTotRO.ToString("N0", L10n.Culture);
                metricMetaV.Text = uiTotOO.ToString("N0", L10n.Culture);
                infoRows["ProcCount"].Text = lastAceCount.ToString(L10n.Culture);
                infoRows["SessionDuration"].Text = FormatDuration((now - sessionStart).TotalSeconds);
                infoRows["TotalRead"].Text = (sessReadBytes / (1024.0 * 1024.0 * 1024.0)).ToString("N2", L10n.Culture) + " GB";
                infoRows["TotalWrite"].Text = (sessWriteBytes / (1024.0 * 1024.0 * 1024.0)).ToString("N2", L10n.Culture) + " GB";
                infoRows["PeakRead"].Text = sessPeakRead.ToString("N2", L10n.Culture) + " MB/s";
                infoRows["PeakWrite"].Text = sessPeakWrite.ToString("N2", L10n.Culture) + " MB/s";
                infoRows["AlarmCount"].Text = sessAlarms.ToString(L10n.Culture);
                var lines = new List<string>();
                foreach (var sm in uiSamples.OrderByDescending(x => x.R))
                    lines.Add(L10n.F("ProcLine", PadName(sm.Name), sm.Pid, sm.R, sm.W, sm.OO));
                if (lines.Count == 0) lines.Add(L10n.T("ProcReady"));
                procBox.Text = string.Join("\n", lines);
            }
            else
            {
                metricReadV.Text = "0.00";
                metricWriteV.Text = "0.00";
                metricIopsV.Text = "0";
                metricMetaV.Text = "0";
                procBox.Text = L10n.T("NoAce");
                infoRows["SessionDuration"].Text = "—";
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            baseFormSize = ClientSize;
            StartSampler();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized)
            {
                Hide();
                return;
            }
            if (resizeDebounce == null)
            {
                resizeDebounce = new Timer();
                resizeDebounce.Interval = 30;
                resizeDebounce.Tick += delegate { resizeDebounce.Stop(); ApplyScale(); };
            }
            resizeDebounce.Stop();
            resizeDebounce.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowExit)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (timer != null)
            {
                // 等正在执行的采样回调结束再释放非托管缓冲，防 use-after-free
                using (var done = new System.Threading.ManualResetEvent(false))
                {
                    if (timer.Dispose(done)) done.WaitOne(3000);
                }
                timer = null;
            }
            if (resizeDebounce != null) { resizeDebounce.Stop(); resizeDebounce.Dispose(); }
            if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); }
            if (trayMenu != null) trayMenu.Dispose();
            if (trayIconImage != null) trayIconImage.Dispose();
            if (statusDot != null && statusDot.Region != null) statusDot.Region.Dispose();
            foreach (var f in fontCache.Values) f.Dispose();
            fontCache.Clear();
            foreach (var f in ownedFonts) f.Dispose();
            ownedFonts.Clear();
            AceProcessSampler.Release();
            base.OnFormClosing(e);
        }
    }

    public static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        // 单实例激活事件：已有实例监听，第二实例 Set 后激活其窗口
        public static System.Threading.EventWaitHandle ActivateEvent;

        private static string WindowTitle { get { return L10n.T("AppTitle"); } }
        private static System.Threading.Mutex singleMutex;

        [STAThread]
        public static void Main()
        {
            L10n.Load();
            try { SetProcessDPIAware(); } catch { }   // 高分屏下避免系统位图拉伸模糊
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // P0-5：全局异常处理
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs ex)
            {
                try { MainForm.Log(L10n.F("LogUnhandledUi", ex.Exception.Message), "unhandled-ui"); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ex)
            {
                try { MainForm.Log(L10n.F("LogUnhandled", ex.ExceptionObject == null ? L10n.T("Unknown") : ex.ExceptionObject.ToString()), "unhandled"); } catch { }
            };

            bool createdNew = false;
            try
            {
                // Local\ 命名空间：普通权限即可用，同一用户会话内共享，用于单实例判断足够
                singleMutex = new System.Threading.Mutex(true, @"Local\AceDiskMonitor_SingleInstance", out createdNew);
            }
            catch (UnauthorizedAccessException)
            {
                createdNew = true; // 权限不足时退化为允许启动，避免程序无法运行
            }
            catch (System.Threading.AbandonedMutexException)
            {
                createdNew = true; // 上一个实例异常退出未释放，接管互斥量
            }
            if (!createdNew)
            {
                ActivateExistingInstance();
                return;
            }
            try
            {
                bool evNew;
                ActivateEvent = new System.Threading.EventWaitHandle(false,
                    System.Threading.EventResetMode.AutoReset,
                    @"Local\AceDiskMonitor_Activate", out evNew);
            }
            catch { ActivateEvent = null; }

            Application.Run(new MainForm());

            GC.KeepAlive(singleMutex);
            singleMutex.ReleaseMutex();
            singleMutex.Close();
        }

        private static void ActivateExistingInstance()
        {
            try
            {
                // 首选命名事件通知已有实例（不依赖其界面语言/标题）
                using (var ev = System.Threading.EventWaitHandle.OpenExisting(@"Local\AceDiskMonitor_Activate"))
                {
                    ev.Set();
                    return;
                }
            }
            catch { }
            try
            {
                IntPtr hwnd = FindWindow(null, WindowTitle);
                if (hwnd != IntPtr.Zero)
                {
                    ShowWindow(hwnd, 9);
                    SetForegroundWindow(hwnd);
                }
            }
            catch { }
        }
    }
}
