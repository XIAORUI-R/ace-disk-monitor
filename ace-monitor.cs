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
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AceDiskMonitor
{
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

        static readonly Regex NameRe = new Regex(@"^(SGuard|ACE-|AntiCheatExpert)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex PathRe = new Regex(@"\\AntiCheatExpert\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string[] ExtraKeywords = new string[0];

        public static string Diagnostics { get; private set; }

        static bool? layoutOk;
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
            if (layoutOk == true) return SnapshotKernel();
            return SnapshotWmi();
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

                if (pid > 0 && NameMatches(name))
                {
                    result.Add(new ProcIoSnapshot
                    {
                        Pid = (int)pid,
                        Name = name,
                        Path = TryGetPath((int)pid),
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
            if (st != 0) { Diagnostics = "内核查询失败 0x" + st.ToString("X8") + "，已退回 WMI"; return false; }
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
                        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, myPid);
                        if (h == IntPtr.Zero) break;
                        IO_COUNTERS c;
                        bool ok = GetProcessIoCounters(h, out c);
                        CloseHandle(h);
                        if (ok && c.ReadTransferCount == r && c.WriteTransferCount == (ulong)Marshal.ReadInt64(buffer, off + OffW))
                        {
                            Diagnostics = "内核进程信息查询（结构体自检通过）";
                            return true;
                        }
                        break;
                    }
                    if (next == 0) break;
                    off += next;
                }
                System.Threading.Thread.Sleep(50);
            }
            Diagnostics = "结构体自检失败，已退回 WMI 全表查询（较慢）";
            return false;
        }

        // ---------- 兜底路径：WMI（补齐 Dispose） ----------
        static List<ProcIoSnapshot> SnapshotWmi()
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
                            if (!NameMatches(name) && !(path.Length > 0 && PathRe.IsMatch(path))) continue;
                            result.Add(new ProcIoSnapshot
                            {
                                Pid = (int)ToU64(o["ProcessId"]),
                                Name = name,
                                Path = path,
                                CreateTicks = 0,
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
                Diagnostics = "WMI 查询异常（WmiPrvSE 未响应或无权限）";
            }
            return result;
        }

        static ulong ToU64(object o)
        {
            if (o == null) return 0;
            try { return Convert.ToUInt64(o); } catch { return 0; }
        }

        public static void Release()
        {
            if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; }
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
                g.DrawString(val.ToString("0.#"), lblFont, lblBrush, 2, y - 7);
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
            g.FillRectangle(readBrush, lx, ly, 10, 10);
            g.DrawString("读取", lblFont, readBrush, lx + 14, ly - 1);
            g.FillRectangle(writeBrush, lx + 60, ly, 10, 10);
            g.DrawString("写入", lblFont, writeBrush, lx + 74, ly - 1);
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
        private double ReadMBps = 15.0; private int ReadSustain = 3;
        private double SpikeMBps = 60.0;
        private double WriteMBps = 10.0; private int WriteSustain = 3;
        private double ReadIOPS = 1000.0; private int IopsSustain = 3;
        private double TotalGB = 50.0;      // P0-3：默认 4GB -> 50GB，避免完整校验游戏目录误报
        private bool Adaptive = true; private int BaselineSec = 60;   // P0-4：基线窗口拉长到 60 秒
        private double AdaptiveFactor = 3.0;
        private double MetaIOPS = 2000.0; private int MetaSustain = 3;
        private bool ScanMode = true;
        private bool NoBeep = false;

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
        private double readSustainSec = 0, writeSustainSec = 0, iopsSustainSec = 0, metaSustainSec = 0;  // P1-1：真实秒数
        private bool inAlarm = false, totalLatched = false, baseDone = false;
        private DateTime alarmStart, lastBeep = DateTime.MinValue, sessionEpoch;
        private double effReadMBps, effWriteMBps, effReadIOPS, effMetaIOPS, effSpikeMBps;
        private List<double> baseR = new List<double>(), baseW = new List<double>(),
            baseIO = new List<double>(), baseOO = new List<double>();
        private System.Threading.Timer timer;   // 后台采样 timer（System.Threading.Timer）
        private DateTime? lastSampleAt = null;

        // 后台采样线程相关
        private readonly object gate = new object();
        private List<ProcIoSnapshot> lastSnap = new List<ProcIoSnapshot>();

        public MainForm()
        {
            BuildUI();
            ResetEffectiveThresholds();
            UpdateThresholdText();
            UpdateSourceLabel();
        }

        // ------------------------------------------------------------ 日志
        private static string LogDir()
        {
            try { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AceDiskMonitor", "log"); }
            catch { return ""; }
        }

        private static void Log(string msg)
        {
            try
            {
                string dir = LogDir();
                if (dir == "") return;
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                File.AppendAllText(file, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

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
            Text = "ACE 硬盘监控";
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

            // 顶部状态栏
            var topBar = MakeCard(12, 12, 820, 92);
            topBar.Padding = new Padding(18);

            statusDot = new Panel();
            statusDot.Size = new Size(14, 14);
            statusDot.Location = new Point(2, 4);
            statusDot.BackColor = C_Idle;
            using (var gp = new GraphicsPath()) { gp.AddEllipse(0, 0, 14, 14); statusDot.Region = new Region(gp); }

            statusText = MakeLabel("等待 ACE 进程…", 24, 0, 320, 24, fBold11, C_Sub);

            // 数据来源标签（P0-5：显示采样方式）
            sourceLabel = MakeLabel("数据来源：初始化中…", 24, 26, 460, 18, f8, C_Sub);

            timeLabel = MakeLabel("", 0, 0, 150, 24, f9, C_Sub, true);
            timeLabel.Location = new Point(640, 4);

            autoStartCheck = new CheckBox();
            autoStartCheck.Text = "开机自启动";
            autoStartCheck.Location = new Point(500, 2);
            autoStartCheck.Size = new Size(130, 24);
            autoStartCheck.ForeColor = C_Sub;
            autoStartCheck.Font = f9;
            autoStartCheck.Checked = IsAutoStartEnabled();
            autoStartCheck.CheckedChanged += AutoStartCheck_Changed;

            topBar.Controls.Add(statusDot);
            topBar.Controls.Add(statusText);
            topBar.Controls.Add(sourceLabel);
            topBar.Controls.Add(autoStartCheck);
            topBar.Controls.Add(timeLabel);
            Controls.Add(topBar);
            RegisterScale(topBar);
            RegisterScale(statusText);
            RegisterScale(sourceLabel);
            RegisterScale(autoStartCheck);

            // 指标卡
            int metricsY = 116, cardW = 196, cardH = 84, gap = 12;
            var defs = new[] { new { K = "read", T = "读取速度", U = "MB/s" },
                               new { K = "write", T = "写入速度", U = "MB/s" },
                               new { K = "iops", T = "读取 IOPS", U = "次/秒" },
                               new { K = "meta", T = "元数据操作", U = "次/秒" } };
            var metricValues = new Dictionary<string, Label>();
            for (int i = 0; i < defs.Length; i++)
            {
                int x = 12 + i * (cardW + gap);
                var card = MakeCard(x, metricsY, cardW, cardH);
                var t = MakeLabel(defs[i].T, 0, 2, cardW, 18, f85, C_Sub);
                var v = MakeLabel("0.00", 0, 24, cardW, 40, fConsolas, C_Accent);
                var u = MakeLabel(defs[i].U, 0, 62, cardW, 16, f8, C_Sub);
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
            var chartTitle = MakeLabel("磁盘活动趋势（最近 180 秒）", 0, 0, 500, 20, fBold9, C_Text);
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
            var infoTitle = MakeLabel("会话信息", 0, 0, 308, 20, fBold9, C_Text);
            infoCard.Controls.Add(infoTitle);
            RegisterScale(infoTitle);
            var infoDefs = new[] { "进程数", "会话时长", "累计读取", "累计写入", "峰值读取", "峰值写入", "报警次数" };
            int iy = 28;
            foreach (var d in infoDefs)
            {
                var k = MakeLabel(d, 0, iy, 110, 22, f9, C_Sub);
                var v = MakeLabel(d == "会话时长" ? "—" : (d == "进程数" || d == "报警次数" ? "0" : d.Contains("累计") ? "0.0 GB" : "0.00 MB/s"), 110, iy, 180, 22, fBold9, C_Text, true);
                infoCard.Controls.Add(k);
                infoCard.Controls.Add(v);
                infoRows[d] = v;
                RegisterScale(k);
                RegisterScale(v);
                iy += 26;
            }
            Controls.Add(infoCard);
            RegisterScale(infoCard);

            // 阈值说明（右下角）
            var threshCard = MakeCard(524, 484, 308, 110);
            var threshTitle = MakeLabel("当前阈值", 0, 0, 308, 20, fBold9, C_Text);
            threshCard.Controls.Add(threshTitle);
            threshText = MakeLabel("", 0, 24, 308, 76, f8, C_Sub);
            threshCard.Controls.Add(threshText);
            Controls.Add(threshCard);
            RegisterScale(threshCard);
            RegisterScale(threshTitle);
            RegisterScale(threshText);

            // 进程明细（底部）
            var procCard = MakeCard(12, 484, 500, 110);
            var procTitle = MakeLabel("ACE 进程明细", 0, 0, 500, 20, fBold9, C_Text);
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
            var bannerLabel = new Label();
            bannerLabel.Dock = DockStyle.Fill;
            bannerLabel.TextAlign = ContentAlignment.MiddleCenter;
            bannerLabel.ForeColor = Color.White;
            bannerLabel.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            banner.Controls.Add(bannerLabel);
            Controls.Add(banner);
            banner.BringToFront();

            // 系统托盘
            BuildTray();
        }

        private void BuildTray()
        {
            trayMenu = new ContextMenuStrip();
            var showItem = new ToolStripMenuItem("显示主窗口");
            showItem.Click += delegate { ShowFromTray(); };
            var exitItem = new ToolStripMenuItem("退出监控");
            exitItem.Click += delegate { allowExit = true; Close(); };
            trayMenu.Items.Add(showItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(exitItem);

            trayIcon = new NotifyIcon();
            trayIcon.Text = "ACE 硬盘监控";
            try { trayIcon.Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); }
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
        }

        // ------------------------------------------------------------ 阈值
        private void ResetEffectiveThresholds()
        {
            effReadMBps = ReadMBps; effWriteMBps = WriteMBps;
            effReadIOPS = ReadIOPS; effMetaIOPS = MetaIOPS; effSpikeMBps = SpikeMBps;
        }

        // P0-4：滚动窗口 + 最小样本数 + 硬下限的自适应基线
        private void UpdateAdaptive()
        {
            const int MinSamples = 20;   // 至少 20 个安静样本才启用自适应，避免单样本 sigma=0 误报

            double rMean, rStd, wMean, wStd, ioMean, ioStd, ooMean, ooStd;
            Stats(baseR, out rMean, out rStd);
            Stats(baseW, out wMean, out wStd);
            Stats(baseIO, out ioMean, out ioStd);
            Stats(baseOO, out ooMean, out ooStd);

            if (baseR.Count >= MinSamples && rStd > 0)
            {
                // 用 P95 近似（mean + 3σ 对短窗口不稳定，改用更温和的 mean + 2.5σ + 硬下限）
                effReadMBps = Math.Max(ReadMBps, rMean + 2.5 * rStd);
                effWriteMBps = Math.Max(WriteMBps, wMean + 2.5 * wStd);
                effReadIOPS = Math.Max(ReadIOPS, ioMean + 2.5 * ioStd);
                effMetaIOPS = Math.Max(MetaIOPS, ooMean + 2.5 * ooStd);
                effSpikeMBps = Math.Max(SpikeMBps, effReadMBps * 3.0);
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
                string.Format("写入报警：写 ≥ {0:N1} MB/s 持续 {1} 秒\n突发写入报警：单进程写 ≥ {2:N1} MB/s\n累计写入报警：单次会话 ≥ {3:N0} GB\n（读取、扫描、元数据不报警）",
                    effWriteMBps, WriteSustain, effSpikeMBps, TotalGB);
        }

        private void UpdateSourceLabel()
        {
            string src = AceProcessSampler.Diagnostics ?? "";
            if (src == "") src = "初始化中…";
            sourceLabel.Text = "数据来源：" + src;
        }

        // ------------------------------------------------------------ 工具
        private static long ToLong(object o) { try { return o == null ? 0 : Convert.ToInt64(o); } catch { return 0; } }

        private string FormatDuration(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var ts = TimeSpan.FromSeconds(seconds);
            if (ts.TotalHours >= 1) return string.Format("{0}时{1:00}分{2:00}秒", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            if (ts.TotalMinutes >= 1) return string.Format("{0}分{1:00}秒", ts.Minutes, ts.Seconds);
            return string.Format("{0:N0}秒", ts.TotalSeconds);
        }

        private void Beep()
        {
            if (NoBeep) return;
            try { System.Media.SystemSounds.Hand.Play(); } catch { }
        }

        private void ShowBanner(string text)
        {
            var lbl = banner.Controls[0] as Label;
            if (lbl != null) lbl.Text = text;
            banner.Height = 44;
            banner.Visible = true;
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
                    Log("已启用开机自启动：" + exe);
                }
                else
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                    {
                        if (k != null) k.DeleteValue(RunValueName, false);
                    }
                    Log("已关闭开机自启动");
                }
            }
            catch (Exception ex)
            {
                Log("自启动操作失败：" + ex.Message);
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
                try
                {
                    var snap = AceProcessSampler.Snapshot();
                    lock (gate) { lastSnap = snap; }
                    try { BeginInvoke((Action)ProcessSample); }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                }
                catch (Exception ex)
                {
                    Log("采样线程异常：" + ex.Message);
                }
            }, null, 0, (int)(Interval * 1000));
        }

        // ------------------------------------------------------------ 主循环（UI 线程，轻量）
        private void ProcessSample()
        {
            try
            {
                List<ProcIoSnapshot> snap;
                lock (gate) { snap = lastSnap; }

                var now = DateTime.Now;
                timeLabel.Text = now.ToString("yyyy-MM-dd HH:mm:ss");
                if (sourceLabel.Text != "数据来源：" + AceProcessSampler.Diagnostics)
                    UpdateSourceLabel();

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
                    readSustainSec = 0; writeSustainSec = 0; iopsSustainSec = 0; metaSustainSec = 0;
                    baseR.Clear(); baseW.Clear(); baseIO.Clear(); baseOO.Clear();
                    ResetEffectiveThresholds();
                    UpdateThresholdText();
                    statusText.Text = "监控中 · ACE 进程数 " + aceCount;
                    statusText.ForeColor = C_Green;
                    statusDot.BackColor = C_Green;
                    Log("会话开始，检测到 ACE 进程数：" + aceCount);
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
                                baseR.Add(totR); baseW.Add(totW); baseIO.Add(totRO); baseOO.Add(totOO);
                                // 滚动窗口上限
                                if (baseR.Count > 300) { baseR.RemoveAt(0); baseW.RemoveAt(0); baseIO.RemoveAt(0); baseOO.RemoveAt(0); }
                            }
                        }
                        else { baseDone = true; UpdateAdaptive(); UpdateThresholdText(); Log("自适应基线建立，阈值更新：读 " + effReadMBps.ToString("N1") + " MB/s"); }
                    }

                    if (totR > sessPeakRead) sessPeakRead = totR;
                    if (totW > sessPeakWrite) sessPeakWrite = totW;

                    // P1-1：按真实秒数累加持续时长
                    if (totR >= effReadMBps) readSustainSec += dt; else readSustainSec = 0;
                    if (totW >= effWriteMBps) writeSustainSec += dt; else writeSustainSec = 0;
                    if (totRO >= effReadIOPS) iopsSustainSec += dt; else iopsSustainSec = 0;
                    if (totOO >= effMetaIOPS) metaSustainSec += dt; else metaSustainSec = 0;

                    bool readSustained = readSustainSec >= ReadSustain;
                    bool writeSustained = writeSustainSec >= WriteSustain;
                    bool iopsSustained = iopsSustainSec >= IopsSustain;
                    bool metaSustained = metaSustainSec >= MetaSustain;

                    // 仅对写入报警：读取、扫描、元数据、IOPS 一律不报警
                    double peakProcW = 0; string peakProcName = "";
                    foreach (var s in samples) if (s.W > peakProcW) { peakProcW = s.W; peakProcName = s.Name; }
                    bool spikeWriteHit = peakProcW >= effSpikeMBps;

                    if (writeSustained)
                    {
                        kinds.Add(string.Format("持续写入：{0:N1} MB/s 持续 {1:N1} 秒", totW, writeSustainSec));
                    }
                    else if (spikeWriteHit)
                    {
                        kinds.Add(string.Format("突发写入：{0} 写 {1:N1} MB/s", peakProcName, peakProcW));
                    }

                    bool alarmNow = kinds.Count > 0;
                    if (alarmNow)
                    {
                        if (!inAlarm)
                        {
                            inAlarm = true; alarmStart = now; lastBeep = now; sessAlarms++;
                            ShowBanner("⚠ 警告：ACE 磁盘活动异常 —— " + string.Join("；", kinds));
                            Beep();
                            Log("报警：" + string.Join("；", kinds));
                        }
                        else if ((now - lastBeep).TotalSeconds >= 12)
                        {
                            lastBeep = now;
                            ShowBanner("⚠ 警告仍在持续：" + string.Join("；", kinds));
                            Beep();
                        }
                        statusDot.BackColor = C_Red;
                        statusText.Text = "⚠ 检测到异常磁盘活动";
                        statusText.ForeColor = C_Red;
                    }
                    else
                    {
                        if (inAlarm) { inAlarm = false; HideBanner(); }
                        if (sessionActive)
                        {
                            statusDot.BackColor = C_Green;
                            statusText.Text = "监控中 · ACE 进程数 " + aceCount;
                            statusText.ForeColor = C_Green;
                        }
                    }

                    // 累计写入阈值（默认 50GB）
                    if (!totalLatched && sysGB >= TotalGB)
                    {
                        totalLatched = true; sessAlarms++;
                        ShowBanner(string.Format("⚠ 累计写入已达 {0:N2} GB（阈值 {1:N0} GB）", sysGB, TotalGB));
                        Beep();
                        Log("累计写入报警：" + sysGB.ToString("N2") + " GB");
                    }
                }
                else if (!acePresent)
                {
                    readSustainSec = 0; writeSustainSec = 0; iopsSustainSec = 0; metaSustainSec = 0;
                    if (inAlarm) { inAlarm = false; HideBanner(); }
                    statusDot.BackColor = C_Idle;
                    statusText.Text = "等待 ACE 进程…";
                    statusText.ForeColor = C_Sub;
                }

                if (sessionActive && !acePresent)
                {
                    sessionActive = false; inAlarm = false; HideBanner();
                    statusDot.BackColor = C_Idle;
                    statusText.Text = "等待 ACE 进程…";
                    statusText.ForeColor = C_Sub;
                    Log("会话结束");
                }

                // 更新 UI
                if (acePresent)
                {
                    metricReadV.Text = totR.ToString("N2");
                    metricWriteV.Text = totW.ToString("N2");
                    metricIopsV.Text = totRO.ToString("N0");
                    metricMetaV.Text = totOO.ToString("N0");
                    chart.AddSample((float)totR, (float)totW);

                    infoRows["进程数"].Text = aceCount.ToString();
                    infoRows["会话时长"].Text = FormatDuration((now - sessionStart).TotalSeconds);
                    infoRows["累计读取"].Text = (sessReadBytes / (1024.0 * 1024.0 * 1024.0)).ToString("N2") + " GB";
                    infoRows["累计写入"].Text = (sessWriteBytes / (1024.0 * 1024.0 * 1024.0)).ToString("N2") + " GB";
                    infoRows["峰值读取"].Text = sessPeakRead.ToString("N2") + " MB/s";
                    infoRows["峰值写入"].Text = sessPeakWrite.ToString("N2") + " MB/s";
                    infoRows["报警次数"].Text = sessAlarms.ToString();

                    var lines = new List<string>();
                    foreach (var s in samples.OrderByDescending(x => x.R))
                        lines.Add(string.Format("{0,-22} PID {1,-6} 读 {2,6:N2} MB/s  写 {3,6:N2} MB/s  元数据 {4,6:N0}/s", s.Name, s.Pid, s.R, s.W, s.OO));
                    if (lines.Count == 0) lines.Add("ACE 进程已就绪，暂无磁盘活动");
                    procBox.Text = string.Join("\n", lines);
                }
                else
                {
                    metricReadV.Text = "0.00";
                    metricWriteV.Text = "0.00";
                    metricIopsV.Text = "0";
                    metricMetaV.Text = "0";
                    chart.AddSample(0, 0);
                    procBox.Text = "未检测到 ACE 进程。启动游戏后会自动开始监控。";
                    infoRows["会话时长"].Text = "—";
                }

                prev = curMap;
            }
            catch (Exception ex)
            {
                Log("UI 处理异常：" + ex.Message);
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
            if (timer != null) { timer.Dispose(); }
            if (resizeDebounce != null) { resizeDebounce.Stop(); resizeDebounce.Dispose(); }
            if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); }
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

        private const string WindowTitle = "ACE 硬盘监控";
        private static System.Threading.Mutex singleMutex;

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // P0-5：全局异常处理
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs ex)
            {
                try { MainForm_Log("未处理 UI 异常：" + ex.Exception.Message); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ex)
            {
                try { MainForm_Log("未处理异常：" + (ex.ExceptionObject == null ? "未知" : ex.ExceptionObject.ToString())); } catch { }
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

            Application.Run(new MainForm());

            GC.KeepAlive(singleMutex);
            singleMutex.ReleaseMutex();
            singleMutex.Close();
        }

        private static void MainForm_Log(string msg)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AceDiskMonitor", "log");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                File.AppendAllText(file, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private static void ActivateExistingInstance()
        {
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
