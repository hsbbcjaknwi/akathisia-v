using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace akathisia
{
    public static class AppMeta
    {
        public const string Name = "akathisia-v";
        public const string Ver = "2.0";
        public const string FileVer = "2.0.0.0";
        public const string Author = "hsbbcjaknwi";
        public const string BuildDate = "2026-12-30";
    }

    internal static class MonoClock
    {
        static readonly double TickToMs = 1000.0 / Stopwatch.Frequency;
        public static long NowMs() { return (long)(Stopwatch.GetTimestamp() * TickToMs); }
    }

    // ================= 配置 =================
    public class Cfg
    {
        public const string DefaultGameProc = "VALORANT-Win64-Shipping";

        public int DeskW = 1920, DeskH = 1080, DeskHz = 220;
        public int GameW = 1568, GameH = 1080, GameHz = 220;
        public int PrepareW = 1280, PrepareH = 882, PrepareHz = 220, PrepareWaitMs = 2200;
        public string GameProc = DefaultGameProc;
        public int PollMs = 500, VerifyMs = 1500, RetryCount = 2, CooldownSec = 90, DeviceSettleMs = 1200;
        public int FocusMode = 1, FocusDebounceMs = 600, SettleMs = 1000;
        public string DeviceMode = "keep";
        public string DeviceInstanceId = "";
        public int AutoStart = 0, StartMinimized = 1, StartGuard = 1, NvBoost = 0, StretchFix = 1;

        public static string Dir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string IniPath { get { return Path.Combine(Dir, "akathisia-v.ini"); } }
        public static string LegacyIniPath { get { return Path.Combine(Dir, "akathisia.ini"); } }
        public static string LogPath { get { return Path.Combine(Dir, "akathisia-v.log"); } }
        public static bool Exists() { return File.Exists(IniPath) || File.Exists(LegacyIniPath); }

        static readonly char[] ProcSeps = new char[] { ',', ';', '|', '\r', '\n' };

        public static string SanitizeProcList(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            // Fast path: single clean token without separators, whitespace edges, or .exe suffix
            int rawLen = raw.Length;
            if (rawLen > 0 && raw[0] > ' ' && raw[rawLen - 1] > ' '
                && raw.IndexOfAny(ProcSeps) < 0
                && !raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return raw;
            }
            string[] parts = raw.Split(ProcSeps, StringSplitOptions.RemoveEmptyEntries);
            List<string> clean = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p = p.Substring(0, p.Length - 4).Trim();
                if (p.Length == 0) continue;
                bool dup = false;
                for (int j = 0; j < clean.Count; j++)
                    if (string.Equals(clean[j], p, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (!dup) clean.Add(p);
            }
            return clean.Count == 0 ? "" : (clean.Count == 1 ? clean[0] : string.Join(",", clean.ToArray()));
        }

        public void Sanitize()
        {
            DeskW = Clamp(DeskW, 320, 16384);
            DeskH = Clamp(DeskH, 240, 16384);
            DeskHz = Clamp(DeskHz, 24, 1000);
            GameW = Clamp(GameW, 320, 16384);
            GameH = Clamp(GameH, 240, 16384);
            GameHz = Clamp(GameHz, 24, 1000);
            PrepareW = Clamp(PrepareW, 0, 16384);
            PrepareH = Clamp(PrepareH, 0, 16384);
            PrepareHz = Clamp(PrepareHz, 0, 1000);
            PrepareWaitMs = Clamp(PrepareWaitMs, 0, 10000);
            PollMs = Clamp(PollMs, 100, 5000);
            VerifyMs = Clamp(VerifyMs, 200, 10000);
            RetryCount = Clamp(RetryCount, 0, 10);
            CooldownSec = Clamp(CooldownSec, 5, 600);
            DeviceSettleMs = Clamp(DeviceSettleMs, 0, 10000);
            FocusMode = FocusMode != 0 ? 1 : 0;
            FocusDebounceMs = Clamp(FocusDebounceMs, 100, 10000);
            SettleMs = Clamp(SettleMs, 0, 15000);
            NvBoost = Clamp(NvBoost, 0, 2);
            StretchFix = StretchFix != 0 ? 1 : 0;
            AutoStart = AutoStart != 0 ? 1 : 0;
            StartMinimized = StartMinimized != 0 ? 1 : 0;
            StartGuard = StartGuard != 0 ? 1 : 0;
            string dm = DeviceMode == null ? "" : DeviceMode.Trim().ToLowerInvariant();
            DeviceMode = (dm == "toggle" || dm == "disable") ? dm : "keep";
            string sp = SanitizeProcList(GameProc);
            GameProc = sp.Length > 0 ? sp : DefaultGameProc;
            DeviceInstanceId = string.IsNullOrEmpty(DeviceInstanceId)
                ? ""
                : DeviceInstanceId.Replace("\r", "").Replace("\n", "").Trim();
        }

        static readonly int[,] PrefRes = new int[,] {
            { 1568, 1080 }, { 1440, 1080 }, { 1280, 1024 },
            { 1280, 960 }, { 1152, 864 }, { 1024, 768 }
        };
        static readonly string[] PrefTags = new string[] {
            "常用拉伸 1568×1080", "标准 4:3 拉伸 1440×1080", "常用拉伸 1280×1024",
            "常用 4:3 拉伸 1280×960", "常用 4:3 拉伸 1152×864", "常用 4:3 拉伸 1024×768"
        };

        public static bool PickRecommendedGame(List<Mode> all, Mode desk, out Mode picked, out string reason)
        {
            picked = new Mode { W = 1568, H = 1080, Hz = desk.Hz > 0 ? desk.Hz : 60 };
            reason = "";
            if (all == null || all.Count == 0) return false;

            for (int p = 0; p < PrefRes.GetLength(0); p++)
            {
                int pw = PrefRes[p, 0], ph = PrefRes[p, 1];
                if (pw == desk.W && ph == desk.H) continue;
                int bestIdx = -1;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].W != pw || all[i].H != ph) continue;
                    if (all[i].Hz == desk.Hz) { bestIdx = i; break; }
                    if (bestIdx < 0 || all[i].Hz > all[bestIdx].Hz) bestIdx = i;
                }
                if (bestIdx >= 0) { picked = all[bestIdx]; reason = "已自动匹配 " + PrefTags[p]; return true; }
            }

            int narrowIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].H == desk.H && all[i].W < desk.W && all[i].W >= desk.H)
                {
                    if (narrowIdx < 0
                        || (all[i].Hz == desk.Hz && all[narrowIdx].Hz != desk.Hz)
                        || (all[i].Hz == all[narrowIdx].Hz && all[i].W > all[narrowIdx].W))
                        narrowIdx = i;
                }
            }
            if (narrowIdx >= 0)
            {
                picked = all[narrowIdx];
                reason = "已自动匹配同高拉伸模式 " + picked.W + "×" + picked.H;
                return true;
            }
            return false;
        }

        public static Cfg CreateDefault()
        {
            Cfg c = new Cfg();
            Mode cur;
            if (Disp.Current(out cur)) { c.DeskW = cur.W; c.DeskH = cur.H; c.DeskHz = cur.Hz; }
            else { c.DeskW = 1920; c.DeskH = 1080; c.DeskHz = 60; }

            Mode picked; string reason;
            if (PickRecommendedGame(Disp.All(), new Mode { W = c.DeskW, H = c.DeskH, Hz = c.DeskHz }, out picked, out reason))
            { c.GameW = picked.W; c.GameH = picked.H; c.GameHz = picked.Hz; }
            else
            { c.GameW = c.DeskW; c.GameH = c.DeskH; c.GameHz = c.DeskHz; }
            c.PrepareHz = c.GameHz;
            c.Sanitize();
            return c;
        }

        public static Cfg Load()
        {
            string src = File.Exists(IniPath) ? IniPath : (File.Exists(LegacyIniPath) ? LegacyIniPath : null);
            return src == null ? CreateDefault() : LoadFromFile(src);
        }

        public static Cfg LoadFromFile(string path)
        {
            Cfg c = new Cfg();
            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); } catch { c.Sanitize(); return c; }
            for (int i = 0; i < lines.Length; i++)
            {
                string s = lines[i].Trim().TrimStart('\uFEFF');
                if (s.Length == 0 || s[0] == '#' || s[0] == ';' || s[0] == '[') continue;
                int p = s.IndexOf('=');
                if (p <= 0) continue;
                string k = s.Substring(0, p).Trim().ToLowerInvariant(), v = s.Substring(p + 1).Trim();
                switch (k)
                {
                    case "deskw": c.DeskW = I(v, c.DeskW); break;
                    case "deskh": c.DeskH = I(v, c.DeskH); break;
                    case "deskhz": c.DeskHz = I(v, c.DeskHz); break;
                    case "gamew": c.GameW = I(v, c.GameW); break;
                    case "gameh": c.GameH = I(v, c.GameH); break;
                    case "gamehz": c.GameHz = I(v, c.GameHz); break;
                    case "preparew": c.PrepareW = I(v, c.PrepareW); break;
                    case "prepareh": c.PrepareH = I(v, c.PrepareH); break;
                    case "preparehz": c.PrepareHz = I(v, c.PrepareHz); break;
                    case "preparewaitms": c.PrepareWaitMs = I(v, c.PrepareWaitMs); break;
                    case "gameproc": c.GameProc = v; break;
                    case "pollms": c.PollMs = I(v, c.PollMs); break;
                    case "verifyms": c.VerifyMs = I(v, c.VerifyMs); break;
                    case "retrycount": c.RetryCount = I(v, c.RetryCount); break;
                    case "cooldownsec": c.CooldownSec = I(v, c.CooldownSec); break;
                    case "devicesettlems": c.DeviceSettleMs = I(v, c.DeviceSettleMs); break;
                    case "focusmode": c.FocusMode = I(v, c.FocusMode); break;
                    case "focusdebouncems": c.FocusDebounceMs = I(v, c.FocusDebounceMs); break;
                    case "settlems": c.SettleMs = I(v, c.SettleMs); break;
                    case "devicemode": c.DeviceMode = v.ToLowerInvariant(); break;
                    case "deviceinstanceid": c.DeviceInstanceId = v; break;
                    case "autostart": c.AutoStart = I(v, c.AutoStart); break;
                    case "startminimized": c.StartMinimized = I(v, c.StartMinimized); break;
                    case "startguard": c.StartGuard = I(v, c.StartGuard); break;
                    case "nvboost": c.NvBoost = I(v, c.NvBoost); break;
                    case "stretchfix": c.StretchFix = I(v, c.StretchFix); break;
                }
            }
            c.Sanitize();
            return c;
        }

        public bool Save() { string err; return TrySave(out err); }
        public bool TrySave(out string err) { return TrySaveToFile(IniPath, out err); }

        static readonly object saveLock = new object();

        public bool TrySaveToFile(string path, out string err)
        {
            err = "";
            Sanitize();
            StringBuilder sb = new StringBuilder(640);
            sb.AppendLine("# akathisia-v 配置").AppendLine()
              .AppendLine("[显示]")
              .Append("DeskW=").AppendLine(DeskW.ToString())
              .Append("DeskH=").AppendLine(DeskH.ToString())
              .Append("DeskHz=").AppendLine(DeskHz.ToString())
              .Append("GameW=").AppendLine(GameW.ToString())
              .Append("GameH=").AppendLine(GameH.ToString())
              .Append("GameHz=").AppendLine(GameHz.ToString())
              .Append("PrepareW=").AppendLine(PrepareW.ToString())
              .Append("PrepareH=").AppendLine(PrepareH.ToString())
              .Append("PrepareHz=").AppendLine(PrepareHz.ToString())
              .Append("PrepareWaitMs=").AppendLine(PrepareWaitMs.ToString())
              .Append("StretchFix=").AppendLine(StretchFix.ToString()).AppendLine()
              .AppendLine("[行为]")
              .Append("FocusMode=").AppendLine(FocusMode.ToString())
              .Append("FocusDebounceMs=").AppendLine(FocusDebounceMs.ToString())
              .Append("SettleMs=").AppendLine(SettleMs.ToString())
              .Append("PollMs=").AppendLine(PollMs.ToString())
              .Append("VerifyMs=").AppendLine(VerifyMs.ToString())
              .Append("RetryCount=").AppendLine(RetryCount.ToString())
              .Append("CooldownSec=").AppendLine(CooldownSec.ToString())
              .Append("GameProc=").AppendLine(GameProc).AppendLine()
              .AppendLine("[设备]")
              .Append("DeviceMode=").AppendLine(DeviceMode)
              .Append("DeviceInstanceId=").AppendLine(DeviceInstanceId)
              .Append("DeviceSettleMs=").AppendLine(DeviceSettleMs.ToString()).AppendLine()
              .AppendLine("[启动]")
              .Append("AutoStart=").AppendLine(AutoStart.ToString())
              .Append("StartMinimized=").AppendLine(StartMinimized.ToString())
              .Append("StartGuard=").AppendLine(StartGuard.ToString())
              .Append("NvBoost=").AppendLine(NvBoost.ToString());

            string text = sb.ToString();
            Encoding enc = new UTF8Encoding(true);
            lock (saveLock)
            {
                string tmp = path + "." + Process.GetCurrentProcess().Id + "." + Thread.CurrentThread.ManagedThreadId + ".tmp";
                Exception lastEx = null;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        File.WriteAllText(tmp, text, enc);
                        if (File.Exists(path))
                        {
                            try { File.Replace(tmp, path, null, true); }
                            catch { File.Copy(tmp, path, true); }
                        }
                        else File.Move(tmp, path);
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        return true;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        if (attempt < 3 && (ex is IOException || ex is UnauthorizedAccessException))
                        {
                            Thread.Sleep(15 + attempt * 15);
                            continue;
                        }
                        break;
                    }
                }
                try { File.WriteAllText(path, text, enc); return true; }
                catch (Exception ex) { err = (ex != null ? ex.Message : (lastEx != null ? lastEx.Message : "save failed")); return false; }
            }
        }

        static int I(string s, int def) { int r; return int.TryParse(s, out r) ? r : def; }
        static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }
    }

    // ================= 日志 =================
    public static class Log
    {
        public const long MaxBytes = 512 * 1024;
        static readonly object lk = new object();
        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        static readonly byte[] NewLineBytes = Encoding.UTF8.GetBytes(Environment.NewLine);
        static string trackedPath = null;
        static long trackedBytes = -1;
        public static event Action<string> Line;

        static string FormatTimestamp(DateTime now)
        {
            char[] c = new char[12];
            int h = now.Hour, m = now.Minute, s = now.Second, ms = now.Millisecond;
            c[0] = (char)('0' + (h / 10)); c[1] = (char)('0' + (h % 10)); c[2] = ':';
            c[3] = (char)('0' + (m / 10)); c[4] = (char)('0' + (m % 10)); c[5] = ':';
            c[6] = (char)('0' + (s / 10)); c[7] = (char)('0' + (s % 10)); c[8] = '.';
            c[9] = (char)('0' + (ms / 100)); c[10] = (char)('0' + ((ms / 10) % 10)); c[11] = (char)('0' + (ms % 10));
            return new string(c);
        }

        internal static void WriteToFile(string path, string line, long maxBytes)
        {
            bool sameTracked = string.Equals(path, trackedPath, StringComparison.OrdinalIgnoreCase);
            if (!sameTracked || trackedBytes < 0 || trackedBytes > maxBytes)
            {
                FileInfo fi = new FileInfo(path);
                long len = fi.Exists ? fi.Length : 0;
                if (len > maxBytes)
                {
                    string old = path + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(path, old);
                    len = 0;
                }
                if (sameTracked) trackedBytes = len;
            }
            byte[] data = Utf8NoBom.GetBytes(line);
            using (FileStream fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                long startLen = fs.Length;
                fs.Write(data, 0, data.Length);
                fs.Write(NewLineBytes, 0, NewLineBytes.Length);
                trackedPath = path;
                trackedBytes = startLen + data.Length + NewLineBytes.Length;
            }
        }

        public static void W(string s)
        {
            string line = FormatTimestamp(DateTime.Now) + "  " + s;
            lock (lk) { try { WriteToFile(Cfg.LogPath, line, MaxBytes); } catch { trackedBytes = -1; } }
            Action<string> h = Line;
            if (h != null) { try { h(line); } catch { } }
        }

        // 反向块扫描读取尾部 N 行，避免大日志全量读盘与内存分配
        public static string TailFromFile(string path, int n)
        {
            if (n <= 0 || !File.Exists(path)) return "";
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length;
                    if (len == 0) return "";
                    int bufSize = 4096;
                    byte[] buf = new byte[bufSize];
                    long pos = len;
                    int newlines = 0;
                    bool skipTrailingEol = true;
                    long startPos = 0;

                    while (pos > 0)
                    {
                        int toRead = (int)Math.Min(bufSize, pos);
                        pos -= toRead;
                        fs.Seek(pos, SeekOrigin.Begin);
                        int got = fs.Read(buf, 0, toRead);
                        for (int i = got - 1; i >= 0; i--)
                        {
                            byte b = buf[i];
                            if (skipTrailingEol)
                            {
                                if (b == (byte)'\n' || b == (byte)'\r') continue;
                                skipTrailingEol = false;
                            }
                            if (b == (byte)'\n')
                            {
                                newlines++;
                                if (newlines == n) { startPos = pos + i + 1; goto FOUND; }
                            }
                        }
                    }
                FOUND:
                    int tailLen = (int)(len - startPos);
                    byte[] raw = new byte[tailLen];
                    fs.Seek(startPos, SeekOrigin.Begin);
                    int off = 0;
                    while (off < tailLen)
                    {
                        int r = fs.Read(raw, off, tailLen - off);
                        if (r <= 0) break;
                        off += r;
                    }
                    int bomOff = (startPos == 0 && off >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF) ? 3 : 0;
                    string s = Encoding.UTF8.GetString(raw, bomOff, off - bomOff);
                    if (s.Length > 0 && !s.EndsWith("\n")) s += Environment.NewLine;
                    return s;
                }
            }
            catch { return ""; }
        }

        public static string Tail(int n)
        {
            lock (lk) { return TailFromFile(Cfg.LogPath, n); }
        }
    }

    // ================= 显示 =================
    public struct Mode { public int W, H, Hz; }

    public static class Disp
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        // Blittable 220 字节 DEVMODE，避免每次枚举/查询在托管堆上分配两个 string
        [StructLayout(LayoutKind.Explicit, Size = 220)]
        struct DEVMODE_FAST
        {
            [FieldOffset(68)] public ushort dmSize;
            [FieldOffset(72)] public uint dmFields;
            [FieldOffset(88)] public uint dmDisplayFixedOutput;
            [FieldOffset(168)] public uint dmBitsPerPel;
            [FieldOffset(172)] public uint dmPelsWidth;
            [FieldOffset(176)] public uint dmPelsHeight;
            [FieldOffset(184)] public uint dmDisplayFrequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsExW")]
        static extern bool EnumDisplaySettingsEx(string dev, int mode, ref DEVMODE dm, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsExW")]
        static extern bool EnumDisplaySettingsExFast(string dev, int mode, ref DEVMODE_FAST dm, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW")]
        static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr param);

        [StructLayout(LayoutKind.Sequential)]
        struct LUID { public uint LowPart; public int HighPart; }
        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }
        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }
        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_PATH_TARGET_INFO
        {
            public LUID adapterId; public uint id; public uint modeInfoIdx;
            public uint outputTechnology; public uint rotation; public uint scaling;
            public DISPLAYCONFIG_RATIONAL refreshRate; public uint scanLineOrdering;
            [MarshalAs(UnmanagedType.Bool)] public bool targetAvailable; public uint statusFlags;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_PATH_INFO
        {
            public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
            public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
            public uint flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_MODE_INFO
        {
            public uint infoType; public uint id; public LUID adapterId;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)] public byte[] data;
        }
        [DllImport("user32.dll")]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] DISPLAYCONFIG_PATH_INFO[] paths, ref uint numModes, [Out] DISPLAYCONFIG_MODE_INFO[] modes, IntPtr curTopo);
        [DllImport("user32.dll")]
        static extern int SetDisplayConfig(uint numPaths, [In] DISPLAYCONFIG_PATH_INFO[] paths, uint numModes, [In] DISPLAYCONFIG_MODE_INFO[] modes, uint flags);

        public const uint CDS_UPDATEREGISTRY = 0x00000001;
        public const uint DM_DISPLAYFIXEDOUTPUT = 0x20000000;
        public const uint DMDFO_DEFAULT = 0;
        public const uint DMDFO_STRETCH = 1;
        const uint QDC_ONLY_ACTIVE_PATHS = 2;
        const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x00000020;
        const uint SDC_APPLY = 0x00000080;
        const uint SDC_NO_OPTIMIZATION = 0x00000200;
        public const uint SCALING_STRETCHED = 3;

        static readonly ushort DevModeSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
        static readonly object applyLock = new object();
        static readonly object modeCacheLock = new object();

        // 显示模式表缓存（含 O(1) 整型键索引，避免每次切屏重复枚举数百次驱动模式）
        class ModeCache
        {
            public List<Mode> UniqueSorted;
            public DEVMODE[] Raw32;
            public HashSet<long> ResKeys;
            public HashSet<long> ModeKeys;
            public long ExpiresAtMs;
        }
        static volatile ModeCache cachedTable = null;
        const long ModeCacheTtlMs = 30000;

        static byte[] nativeTargetData = null;
        static int nativeTargetW = 0, nativeTargetH = 0;
        static uint nativeRefreshNum = 0, nativeRefreshDen = 0;

        static long ResKey(int w, int h) { return ((long)(uint)w << 32) | (uint)h; }
        static long ModeKey(int w, int h, int hz) { return ((long)(uint)w << 36) | (((long)(uint)h & 0xFFFFFL) << 16) | (uint)(hz & 0xFFFF); }

        public static void InvalidateCache()
        {
            lock (modeCacheLock) { cachedTable = null; }
        }

        static ModeCache GetModeCache(bool forceRefresh)
        {
            long now = MonoClock.NowMs();
            if (!forceRefresh)
            {
                ModeCache fast = cachedTable;
                if (fast != null && now < fast.ExpiresAtMs) return fast;
            }

            lock (modeCacheLock)
            {
                if (!forceRefresh && cachedTable != null && now < cachedTable.ExpiresAtMs)
                    return cachedTable;

                List<DEVMODE> raw = new List<DEVMODE>(128);
                List<Mode> unique = new List<Mode>(96);
                HashSet<long> resKeys = new HashSet<long>();
                HashSet<long> modeKeys = new HashSet<long>();
                DEVMODE_FAST df = new DEVMODE_FAST();
                for (int i = 0; ; i++)
                {
                    df.dmSize = DevModeSize;
                    if (!EnumDisplaySettingsExFast(null, i, ref df, 0)) break;
                    if (df.dmBitsPerPel != 32) continue;
                    DEVMODE d = new DEVMODE();
                    d.dmSize = DevModeSize;
                    d.dmFields = df.dmFields;
                    d.dmDisplayFixedOutput = df.dmDisplayFixedOutput;
                    d.dmBitsPerPel = df.dmBitsPerPel;
                    d.dmPelsWidth = df.dmPelsWidth;
                    d.dmPelsHeight = df.dmPelsHeight;
                    d.dmDisplayFrequency = df.dmDisplayFrequency;
                    raw.Add(d);
                    int w = (int)df.dmPelsWidth, h = (int)df.dmPelsHeight, hz = (int)df.dmDisplayFrequency;
                    resKeys.Add(ResKey(w, h));
                    if (modeKeys.Add(ModeKey(w, h, hz)))
                        unique.Add(new Mode { W = w, H = h, Hz = hz });
                }
                unique.Sort(delegate(Mode a, Mode b)
                {
                    if (a.W != b.W) return b.W.CompareTo(a.W);
                    if (a.H != b.H) return b.H.CompareTo(a.H);
                    return b.Hz.CompareTo(a.Hz);
                });

                ModeCache mc = new ModeCache
                {
                    UniqueSorted = unique,
                    Raw32 = raw.ToArray(),
                    ResKeys = resKeys,
                    ModeKeys = modeKeys,
                    ExpiresAtMs = MonoClock.NowMs() + ModeCacheTtlMs
                };
                cachedTable = mc;
                return mc;
            }
        }

        public static bool Current(out Mode m)
        {
            DEVMODE_FAST d = new DEVMODE_FAST();
            d.dmSize = DevModeSize;
            if (!EnumDisplaySettingsExFast(null, -1, ref d, 0)) { m = new Mode(); return false; }
            m.W = (int)d.dmPelsWidth; m.H = (int)d.dmPelsHeight; m.Hz = (int)d.dmDisplayFrequency;
            return true;
        }

        public static string CurrentText()
        {
            Mode m;
            return Current(out m) ? (m.W + "x" + m.H + "@" + m.Hz) : "未知";
        }

        public static List<Mode> All() { return All(false); }
        public static List<Mode> All(bool forceRefresh)
        {
            return new List<Mode>(GetModeCache(forceRefresh).UniqueSorted);
        }

        public static bool Exists(int w, int h, int hz)
        {
            if (w <= 0 || h <= 0 || hz <= 0) return false;
            return GetModeCache(false).ModeKeys.Contains(ModeKey(w, h, hz));
        }

        public static bool ExistsResolution(int w, int h)
        {
            if (w <= 0 || h <= 0) return false;
            return GetModeCache(false).ResKeys.Contains(ResKey(w, h));
        }

        public static bool SelectBestMode(DEVMODE[] rawModes, int w, int h, int hz, bool preferStretch, out DEVMODE result, out bool exact)
        {
            result = new DEVMODE();
            exact = false;
            if (rawModes == null || rawModes.Length == 0) return false;
            uint uw = (uint)w, uh = (uint)h, uhz = (uint)hz;
            int exactIdx = -1, fbIdx = -1;
            bool exactHasStretch = false, fbHasStretch = false;
            uint fbHz = 0;
            for (int i = 0; i < rawModes.Length; i++)
            {
                if (rawModes[i].dmBitsPerPel != 32 || rawModes[i].dmPelsWidth != uw || rawModes[i].dmPelsHeight != uh) continue;
                uint fOut = rawModes[i].dmDisplayFixedOutput;
                bool isStretch = (fOut == DMDFO_STRETCH) && ((rawModes[i].dmFields & DM_DISPLAYFIXEDOUTPUT) != 0);
                uint mHz = rawModes[i].dmDisplayFrequency;
                if (mHz == uhz)
                {
                    bool isDefault = (fOut == DMDFO_DEFAULT);
                    if (exactIdx < 0 || (preferStretch && isStretch && !exactHasStretch) || (!preferStretch && isDefault && exactHasStretch))
                    { exactIdx = i; exactHasStretch = isStretch; }
                    if (preferStretch && isStretch) { result = rawModes[exactIdx]; exact = true; return true; }
                    continue;
                }
                if (fbIdx < 0 || mHz > fbHz || (mHz == fbHz && preferStretch && isStretch && !fbHasStretch))
                { fbIdx = i; fbHz = mHz; fbHasStretch = isStretch; }
            }
            if (exactIdx >= 0) { result = rawModes[exactIdx]; exact = true; return true; }
            if (fbIdx >= 0) { result = rawModes[fbIdx]; return true; }
            return false;
        }

        static bool Find(int w, int h, int hz, bool preferStretch, out DEVMODE result, out bool exact)
        {
            if (SelectBestMode(GetModeCache(false).Raw32, w, h, hz, preferStretch, out result, out exact)) return true;
            return SelectBestMode(GetModeCache(true).Raw32, w, h, hz, preferStretch, out result, out exact);
        }

        public static bool Apply(int w, int h, int hz) { Mode m; int rc; return Apply(w, h, hz, false, false, out m, out rc); }
        public static bool Apply(int w, int h, int hz, out Mode applied, out int rc) { return Apply(w, h, hz, false, false, out applied, out rc); }
        public static bool Apply(int w, int h, int hz, bool stretch, out Mode applied, out int rc) { return Apply(w, h, hz, stretch, stretch, out applied, out rc); }

        static int CdsWithFallback(ref DEVMODE d, uint cdsFlags, bool persistRegistry)
        {
            int rc = ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, cdsFlags, IntPtr.Zero);
            if (rc == -3 && persistRegistry)
                rc = ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, 0, IntPtr.Zero);
            return rc;
        }

        public static bool Apply(int w, int h, int hz, bool stretch, bool persistRegistry, out Mode applied, out int rc)
        {
            applied = new Mode { W = w, H = h, Hz = hz };
            rc = -2;
            lock (applyLock)
            {
                DEVMODE d; bool exact;
                if (!Find(w, h, hz, stretch, out d, out exact)) return false;
                applied.W = (int)d.dmPelsWidth;
                applied.H = (int)d.dmPelsHeight;
                applied.Hz = (int)d.dmDisplayFrequency;
                d.dmSize = DevModeSize;
                uint baseFields = 0x40000 | 0x80000 | 0x100000 | 0x400000;
                uint cdsFlags = persistRegistry ? CDS_UPDATEREGISTRY : 0u;
                bool wantFixedOut = stretch && (((d.dmFields & DM_DISPLAYFIXEDOUTPUT) != 0) || d.dmDisplayFixedOutput == DMDFO_STRETCH);
                if (wantFixedOut)
                {
                    d.dmDisplayFixedOutput = DMDFO_STRETCH;
                    d.dmFields = baseFields | DM_DISPLAYFIXEDOUTPUT;
                    rc = CdsWithFallback(ref d, cdsFlags, persistRegistry);
                    if (rc == 0) return true;
                }
                d.dmDisplayFixedOutput = DMDFO_DEFAULT;
                d.dmFields = baseFields;
                rc = CdsWithFallback(ref d, cdsFlags, persistRegistry);
                return rc == 0;
            }
        }

        static bool QueryPrimaryCcd(out uint np, out uint nm, out DISPLAYCONFIG_PATH_INFO[] paths, out DISPLAYCONFIG_MODE_INFO[] modes, out int pi, out string err)
        {
            np = 0; nm = 0; paths = null; modes = null; pi = -1; err = null;
            int r1 = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm);
            if (r1 != 0 || np == 0) { err = "CCD sizeErr=" + r1; return false; }
            paths = new DISPLAYCONFIG_PATH_INFO[np];
            modes = new DISPLAYCONFIG_MODE_INFO[nm];
            int r2 = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero);
            if (r2 != 0 || np == 0) { err = "CCD queryErr=" + r2; return false; }
            pi = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                uint idx = paths[i].sourceInfo.modeInfoIdx;
                if (idx < (uint)modes.Length && modes[idx].infoType == 1 && modes[idx].data != null && modes[idx].data.Length >= 20
                    && BitConverter.ToInt32(modes[idx].data, 12) == 0 && BitConverter.ToInt32(modes[idx].data, 16) == 0)
                { pi = i; break; }
            }
            return true;
        }

        static int ApplyCcdNoAllowChanges(uint np, DISPLAYCONFIG_PATH_INFO[] paths, uint nm, DISPLAYCONFIG_MODE_INFO[] modes)
        {
            // 绝不传 SDC_ALLOW_CHANGES，避免系统把拉伸源分辨率改回原生桌面分辨率
            int rc = SetDisplayConfig(np, paths, nm, modes, SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_NO_OPTIMIZATION);
            if (rc != 0) rc = SetDisplayConfig(np, paths, nm, modes, SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG);
            return rc;
        }

        public static uint GetPrimaryScaling()
        {
            try
            {
                uint np, nm; DISPLAYCONFIG_PATH_INFO[] paths; DISPLAYCONFIG_MODE_INFO[] modes; int pi; string err;
                return QueryPrimaryCcd(out np, out nm, out paths, out modes, out pi, out err) ? paths[pi].targetInfo.scaling : 0;
            }
            catch { return 0; }
        }

        public static string ScalingName(uint s)
        {
            switch (s)
            {
                case 1: return "点对点";
                case 2: return "居中";
                case 3: return "全屏拉伸";
                case 4: return "保持纵横比";
                case 5: return "自定义";
                case 128: return "驱动默认";
                case 0: return "未知";
                default: return "代码 " + s;
            }
        }

        public static void CaptureNativeTarget(int expectedDeskW, int expectedDeskH)
        {
            lock (applyLock)
            {
                try
                {
                    uint np, nm; DISPLAYCONFIG_PATH_INFO[] paths; DISPLAYCONFIG_MODE_INFO[] modes; int pi; string err;
                    if (!QueryPrimaryCcd(out np, out nm, out paths, out modes, out pi, out err)) return;
                    uint tIdx = paths[pi].targetInfo.modeInfoIdx;
                    if (tIdx >= (uint)modes.Length || modes[tIdx].infoType != 2 || modes[tIdx].data == null || modes[tIdx].data.Length < 48) return;
                    int tw = BitConverter.ToInt32(modes[tIdx].data, 24);
                    int th = BitConverter.ToInt32(modes[tIdx].data, 28);
                    if (tw <= 0 || th <= 0) return;
                    if (nativeTargetData == null || (tw == expectedDeskW && th == expectedDeskH) || tw > nativeTargetW)
                    {
                        byte[] copy = new byte[48];
                        Buffer.BlockCopy(modes[tIdx].data, 0, copy, 0, 48);
                        nativeTargetData = copy;
                        nativeTargetW = tw; nativeTargetH = th;
                        nativeRefreshNum = paths[pi].targetInfo.refreshRate.Numerator;
                        nativeRefreshDen = paths[pi].targetInfo.refreshRate.Denominator;
                    }
                }
                catch { }
            }
        }

        public static bool EnsureStretchedScaling(out uint prevScaling, out bool changed)
        {
            string diag;
            return EnsureStretchedScaling(0, 0, out prevScaling, out changed, out diag);
        }

        static void WriteInt32LE(byte[] buf, int off, int val)
        {
            buf[off] = (byte)val;
            buf[off + 1] = (byte)(val >> 8);
            buf[off + 2] = (byte)(val >> 16);
            buf[off + 3] = (byte)(val >> 24);
        }

        public static bool EnsureStretchedScaling(int gameW, int gameH, out uint prevScaling, out bool changed, out string diag)
        {
            prevScaling = 0; changed = false; diag = "CCD=unavailable";
            lock (applyLock)
            {
                try
                {
                    uint np, nm; DISPLAYCONFIG_PATH_INFO[] paths; DISPLAYCONFIG_MODE_INFO[] modes; int pi; string err;
                    if (!QueryPrimaryCcd(out np, out nm, out paths, out modes, out pi, out err)) { diag = err ?? diag; return false; }

                    prevScaling = paths[pi].targetInfo.scaling;
                    uint sIdx = paths[pi].sourceInfo.modeInfoIdx, tIdx = paths[pi].targetInfo.modeInfoIdx;
                    int srcW = 0, srcH = 0, tgtW = 0, tgtH = 0;
                    if (sIdx < (uint)modes.Length && modes[sIdx].infoType == 1 && modes[sIdx].data != null && modes[sIdx].data.Length >= 8)
                    { srcW = BitConverter.ToInt32(modes[sIdx].data, 0); srcH = BitConverter.ToInt32(modes[sIdx].data, 4); }
                    if (tIdx < (uint)modes.Length && modes[tIdx].infoType == 2 && modes[tIdx].data != null && modes[tIdx].data.Length >= 32)
                    { tgtW = BitConverter.ToInt32(modes[tIdx].data, 24); tgtH = BitConverter.ToInt32(modes[tIdx].data, 28); }

                    bool needTargetFix = (nativeTargetData != null && nativeTargetW > 0 && (tgtW != nativeTargetW || tgtH != nativeTargetH)
                        && (gameW <= 0 || nativeTargetW != gameW || nativeTargetH != gameH));
                    bool needScaleFix = (prevScaling != SCALING_STRETCHED);
                    if (!needTargetFix && !needScaleFix)
                    {
                        diag = "CCD SRC=" + srcW + "x" + srcH + " TGT=" + tgtW + "x" + tgtH + " SC=" + ScalingName(prevScaling) + " (OK)";
                        return true;
                    }

                    if (gameW > 0 && gameH > 0 && sIdx < (uint)modes.Length && modes[sIdx].infoType == 1 && modes[sIdx].data != null && modes[sIdx].data.Length >= 8)
                    {
                        WriteInt32LE(modes[sIdx].data, 0, gameW);
                        WriteInt32LE(modes[sIdx].data, 4, gameH);
                    }
                    if (needTargetFix && tIdx < (uint)modes.Length && modes[tIdx].infoType == 2 && modes[tIdx].data != null && modes[tIdx].data.Length >= 48)
                    {
                        Buffer.BlockCopy(nativeTargetData, 0, modes[tIdx].data, 0, 48);
                        if (nativeRefreshDen > 0)
                        { paths[pi].targetInfo.refreshRate.Numerator = nativeRefreshNum; paths[pi].targetInfo.refreshRate.Denominator = nativeRefreshDen; }
                    }
                    paths[pi].targetInfo.scaling = SCALING_STRETCHED;

                    int rc = ApplyCcdNoAllowChanges(np, paths, nm, modes);
                    if (rc == 0)
                    {
                        changed = true;
                        diag = "CCD SRC=" + srcW + "x" + srcH + " TGT=" + tgtW + "x" + tgtH + (needTargetFix ? ("->" + nativeTargetW + "x" + nativeTargetH) : "") + " SC=" + ScalingName(prevScaling) + "->全屏拉伸";
                        return true;
                    }
                    diag = "CCD SRC=" + srcW + "x" + srcH + " TGT=" + tgtW + "x" + tgtH + " SC=" + ScalingName(prevScaling) + " setRc=" + rc;
                    return false;
                }
                catch (Exception ex) { diag = "CCD ex=" + ex.Message; return false; }
            }
        }

        public static bool RestoreScaling(uint targetScaling)
        {
            if (targetScaling == 0) return false;
            lock (applyLock)
            {
                try
                {
                    uint np, nm; DISPLAYCONFIG_PATH_INFO[] paths; DISPLAYCONFIG_MODE_INFO[] modes; int pi; string err;
                    if (!QueryPrimaryCcd(out np, out nm, out paths, out modes, out pi, out err)) return false;
                    if (paths[pi].targetInfo.scaling == targetScaling) return true;
                    paths[pi].targetInfo.scaling = targetScaling;
                    return ApplyCcdNoAllowChanges(np, paths, nm, modes) == 0;
                }
                catch { return false; }
            }
        }

        public static string DescribeErr(int rc)
        {
            switch (rc)
            {
                case 0: return "成功";
                case 1: return "需要重启生效 (1)";
                case -1: return "驱动拒绝/失败 (-1)";
                case -2: return "模式不受支持 (-2)";
                case -3: return "无法写入注册表 (-3)";
                case -4: return "参数无效 (-4)";
                default: return "错误码 " + rc;
            }
        }

        public static bool IsAt(int w, int h, int hz)
        {
            Mode m;
            return Current(out m) && m.W == w && m.H == h && m.Hz == hz;
        }
    }

    // ================= SetupAPI 共享原生封装 =================
    internal static class SetupApi
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        public static readonly uint DevInfoSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetClassDevsW")]
        public static extern IntPtr GetClassDevs(ref Guid g, IntPtr e, IntPtr p, uint f);
        [DllImport("setupapi.dll", SetLastError = true, EntryPoint = "SetupDiEnumDeviceInfo")]
        public static extern bool EnumDeviceInfo(IntPtr s, uint i, ref SP_DEVINFO_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceInstanceIdW")]
        public static extern bool GetDeviceInstanceId(IntPtr s, ref SP_DEVINFO_DATA d, StringBuilder id, int n, out int req);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceRegistryPropertyW")]
        public static extern bool GetDeviceRegistryProperty(IntPtr s, ref SP_DEVINFO_DATA d, uint prop, out uint type, byte[] buf, int size, out int req);
        [DllImport("setupapi.dll", EntryPoint = "SetupDiDestroyDeviceInfoList")]
        public static extern bool DestroyDeviceInfoList(IntPtr s);
    }

    // ================= 设备节点 =================
    public static class Dev
    {
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Locate_DevNodeW")]
        static extern uint CM_Locate_DevNode(out uint dev, string id, uint flags);
        [DllImport("cfgmgr32.dll")]
        static extern uint CM_Disable_DevNode(uint dev, uint flags);
        [DllImport("cfgmgr32.dll")]
        static extern uint CM_Enable_DevNode(uint dev, uint flags);
        [DllImport("cfgmgr32.dll")]
        static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint dev, uint flags);

        static readonly object monCacheLock = new object();
        static string cachedMonitorId = null;
        static long cachedMonitorUntilMs = 0;

        static bool Locate(string id, out uint dev)
        {
            dev = 0;
            return !string.IsNullOrEmpty(id) && CM_Locate_DevNode(out dev, id, 0) == 0;
        }

        public static List<string> AllMonitors()
        {
            List<string> ids = new List<string>();
            Guid g = new Guid("4d36e96e-e325-11ce-bfc1-08002be10318");
            IntPtr set = SetupApi.GetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x2);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return ids;
            try
            {
                StringBuilder sb = new StringBuilder(512);
                SetupApi.SP_DEVINFO_DATA d = new SetupApi.SP_DEVINFO_DATA();
                for (uint i = 0; ; i++)
                {
                    d.cbSize = SetupApi.DevInfoSize;
                    if (!SetupApi.EnumDeviceInfo(set, i, ref d)) break;
                    sb.Length = 0;
                    int need;
                    if (SetupApi.GetDeviceInstanceId(set, ref d, sb, 512, out need) && sb.Length > 0)
                        ids.Add(sb.ToString());
                }
            }
            finally { SetupApi.DestroyDeviceInfoList(set); }
            return ids;
        }

        public static string FindMonitor(string configured) { return FindMonitor(configured, false); }
        public static string FindMonitor(string configured, bool forceRefresh)
        {
            if (configured != null && configured.Trim().Length > 0) return configured.Trim();
            long now = MonoClock.NowMs();
            if (!forceRefresh)
            {
                lock (monCacheLock) { if (now < cachedMonitorUntilMs) return cachedMonitorId; }
            }
            List<string> all = AllMonitors();
            string found = all.Count > 0 ? all[0] : null;
            for (int i = 0; i < all.Count; i++)
                if (Problem(all[i]) == 22) { found = all[i]; break; }
            lock (monCacheLock) { cachedMonitorId = found; cachedMonitorUntilMs = now + 5000; }
            return found;
        }

        public static uint Problem(string id)
        {
            uint dev, st, pb;
            return Locate(id, out dev) && CM_Get_DevNode_Status(out st, out pb, dev, 0) == 0 ? pb : 0;
        }

        public static bool Disable(string id) { uint dev; return Locate(id, out dev) && CM_Disable_DevNode(dev, 0) == 0; }
        public static bool Enable(string id) { uint dev; return Locate(id, out dev) && CM_Enable_DevNode(dev, 0) == 0; }
    }

    // ================= 显卡 =================
    public static class Gpu
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
        static extern bool EnumDisplayDevices(string dev, uint i, ref DISPLAY_DEVICE dd, uint flags);

        static readonly int DisplayDevSize = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
        static readonly object gpuLock = new object();
        static volatile List<string> cards = null;
        static int hasNvCard = -1; // -1 unknown, 0 false, 1 true

        sealed class GpuInfo
        {
            public string Name;
            public bool IsNvidia;
            public bool IsAmd;
            public bool IsIntel;
            public string Vendor;
            public string Describe;
        }
        static volatile GpuInfo cachedInfo = null;

        static GpuInfo GetInfo()
        {
            GpuInfo info = cachedInfo;
            if (info != null) return info;
            lock (gpuLock)
            {
                if (cachedInfo != null) return cachedInfo;
                string name = "未知";
                try
                {
                    string fallback = null;
                    DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                    for (uint i = 0; i < 16; i++)
                    {
                        dd.cb = DisplayDevSize;
                        if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                        if (string.IsNullOrEmpty(dd.DeviceString)) continue;
                        if ((dd.StateFlags & 0x4) != 0) { name = dd.DeviceString; fallback = null; break; }
                        if (fallback == null || ((dd.StateFlags & 0x1) != 0)) fallback = dd.DeviceString;
                    }
                    if (!string.IsNullOrEmpty(fallback)) name = fallback;
                }
                catch { }
                bool isNv = name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isAmd = name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isIntel = name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0;
                string vendor = isNv ? "NVIDIA" : (isAmd ? "AMD" : (isIntel ? "Intel" : "未知"));
                info = new GpuInfo
                {
                    Name = name,
                    IsNvidia = isNv,
                    IsAmd = isAmd,
                    IsIntel = isIntel,
                    Vendor = vendor,
                    Describe = name + " (" + vendor + ")"
                };
                cachedInfo = info;
                return info;
            }
        }

        public static List<string> Cards()
        {
            List<string> c = cards;
            if (c != null) return c;
            lock (gpuLock)
            {
                if (cards != null) return cards;
                List<string> list = new List<string>();
                bool foundNv = false;
                try
                {
                    Guid g = new Guid("4d36e968-e325-11ce-bfc1-08002be10318");
                    IntPtr set = SetupApi.GetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x2);
                    if (set != IntPtr.Zero && set != new IntPtr(-1))
                    {
                        try
                        {
                            byte[] buf = new byte[1024];
                            SetupApi.SP_DEVINFO_DATA d = new SetupApi.SP_DEVINFO_DATA();
                            for (uint i = 0; ; i++)
                            {
                                d.cbSize = SetupApi.DevInfoSize;
                                if (!SetupApi.EnumDeviceInfo(set, i, ref d)) break;
                                uint type; int req;
                                if (SetupApi.GetDeviceRegistryProperty(set, ref d, 0, out type, buf, 1024, out req) && req > 2)
                                {
                                    string s = Encoding.Unicode.GetString(buf, 0, req - 2);
                                    if (s.Length > 0)
                                    {
                                        list.Add(s);
                                        if (!foundNv && s.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) foundNv = true;
                                    }
                                }
                            }
                        }
                        finally { SetupApi.DestroyDeviceInfoList(set); }
                    }
                }
                catch { }
                hasNvCard = foundNv ? 1 : 0;
                cards = list;
                return cards;
            }
        }

        public static bool HasNvidiaCard()
        {
            int h = hasNvCard;
            if (h >= 0) return h == 1;
            Cards();
            return hasNvCard == 1;
        }

        public static string Name() { return GetInfo().Name; }
        public static bool IsNvidia() { return GetInfo().IsNvidia; }
        public static bool IsAmd() { return GetInfo().IsAmd; }
        public static bool IsIntel() { return GetInfo().IsIntel; }
        public static string Vendor() { return GetInfo().Vendor; }

        public static bool Standard(int w, int h)
        {
            switch (w)
            {
                case 1920: return h == 1080 || h == 1200 || h == 1440;
                case 1680: return h == 1050;
                case 1600: return h == 1200 || h == 900;
                case 1440: return h == 1080 || h == 900;
                case 1400: return h == 1050;
                case 1366: case 1360: return h == 768;
                case 1280: return h == 1024 || h == 960 || h == 720;
                case 1152: return h == 864;
                case 1024: return h == 768;
                case 800: return h == 600;
                case 640: return h == 480;
                default: return false;
            }
        }

        public static bool NeedsBoostFor(int w, int h, int nv, bool isNvidia)
        {
            if (nv == 2) return false;
            if (nv == 1) return true;
            return isNvidia && !Standard(w, h);
        }

        public static bool NeedsBoost(int w, int h, int nv) { return NeedsBoostFor(w, h, nv, GetInfo().IsNvidia); }
        public static string BoostModeText(int nv) { return nv == 1 ? "强制强化" : (nv == 2 ? "强制关闭" : "自动"); }
        public static string Describe() { return GetInfo().Describe; }
    }

    // ================= 进程 / 前台 =================
    public static class Proc
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PROCESSENTRY32W
        {
            public uint dwSize, cntUsage, th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")]
        static extern bool Process32FirstRaw(IntPtr s, IntPtr buf);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")]
        static extern bool Process32NextRaw(IntPtr s, IntPtr buf);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        static readonly uint PeSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
        static readonly int PeExeOffset = Marshal.OffsetOf(typeof(PROCESSENTRY32W), "szExeFile").ToInt32();
        static readonly int PePidOffset = Marshal.OffsetOf(typeof(PROCESSENTRY32W), "th32ProcessID").ToInt32();

        sealed class SpecEntry
        {
            public string Raw;
            public string[] Targets;
        }
        static volatile SpecEntry specEntry = new SpecEntry { Raw = "", Targets = new string[0] };

        sealed class FgEntry
        {
            public IntPtr Hwnd;
            public uint Pid;
            public string Name;
            public long UntilMs;
            public string LastSpec;
            public bool LastMatch;
        }
        static volatile FgEntry fgEntry = null;

        sealed class PidEntry
        {
            public string Spec;
            public uint Pid;
            public long UntilMs;
        }
        static volatile PidEntry pidEntry = null;

        // 小型 PID->进程名缓存，避免双窗口来回 Alt+Tab 时反复全量扫描进程快照
        struct PidNameSlot
        {
            public uint Pid;
            public string Name;
            public long UntilMs;
        }
        const int PidNameCacheCap = 16;
        static readonly object pidNameLock = new object();
        static readonly PidNameSlot[] pidNameSlots = new PidNameSlot[PidNameCacheCap];
        static int pidNameNext = 0;

        static string LookupPidNameCache(uint pid, long now)
        {
            lock (pidNameLock)
            {
                for (int i = 0; i < PidNameCacheCap; i++)
                {
                    if (pidNameSlots[i].Pid == pid && now < pidNameSlots[i].UntilMs)
                        return pidNameSlots[i].Name;
                }
            }
            return null;
        }

        static void StorePidNameCache(uint pid, string name, long now)
        {
            lock (pidNameLock)
            {
                long until = now + 2000;
                for (int i = 0; i < PidNameCacheCap; i++)
                {
                    if (pidNameSlots[i].Pid == pid)
                    {
                        pidNameSlots[i].Name = name;
                        pidNameSlots[i].UntilMs = until;
                        return;
                    }
                }
                int idx = pidNameNext;
                pidNameNext = (idx + 1) & (PidNameCacheCap - 1);
                pidNameSlots[idx].Pid = pid;
                pidNameSlots[idx].Name = name;
                pidNameSlots[idx].UntilMs = until;
            }
        }

        static string[] SplitSpec(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return specEntry.Targets.Length == 0 ? specEntry.Targets : new string[0];
            SpecEntry cur = specEntry;
            if (string.Equals(spec, cur.Raw, StringComparison.Ordinal)) return cur.Targets;
            string clean = Cfg.SanitizeProcList(spec);
            string[] arr = clean.Length == 0 ? new string[0] : (clean.IndexOf(',') < 0 ? new string[] { clean } : clean.Split(','));
            specEntry = new SpecEntry { Raw = spec, Targets = arr };
            return arr;
        }

        static bool ExeMatchesTargets(string exeFile, string[] targets)
        {
            if (string.IsNullOrEmpty(exeFile)) return false;
            int len = exeFile.Length;
            if (len > 4 && exeFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) len -= 4;
            for (int i = 0; i < targets.Length; i++)
            {
                string t = targets[i];
                if (t.Length == len && string.Compare(exeFile, 0, t, 0, len, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;
            }
            return false;
        }

        // 在非托管缓冲区上直接比对 UTF-16 进程名，零 string 堆分配
        // 首字符快速拒绝 95%+ 非目标进程，避免逐字符 ReadInt16 开销
        static bool RawExeMatchesTargets(IntPtr buf, string[] targets)
        {
            int first = (ushort)Marshal.ReadInt16(buf, PeExeOffset);
            if (first == 0) return false;
            if (first >= 'A' && first <= 'Z') first += 32;

            bool anyFirst = false;
            for (int i = 0; i < targets.Length; i++)
            {
                string t = targets[i];
                if (t.Length == 0) continue;
                int tf = t[0];
                if (tf >= 'A' && tf <= 'Z') tf += 32;
                if (tf == first) { anyFirst = true; break; }
            }
            if (!anyFirst) return false;

            int len = 0;
            while (len < 259)
            {
                if ((ushort)Marshal.ReadInt16(buf, PeExeOffset + (len << 1)) == 0) break;
                len++;
            }
            if (len > 4)
            {
                int off = PeExeOffset + ((len - 4) << 1);
                if ((ushort)Marshal.ReadInt16(buf, off) == '.'
                    && (((ushort)Marshal.ReadInt16(buf, off + 2) | 0x20) == 'e')
                    && (((ushort)Marshal.ReadInt16(buf, off + 4) | 0x20) == 'x')
                    && (((ushort)Marshal.ReadInt16(buf, off + 6) | 0x20) == 'e'))
                {
                    len -= 4;
                }
            }
            for (int i = 0; i < targets.Length; i++)
            {
                string t = targets[i];
                if (t.Length != len) continue;
                bool eq = true;
                for (int k = 0; k < len; k++)
                {
                    int a = (ushort)Marshal.ReadInt16(buf, PeExeOffset + (k << 1));
                    int b = t[k];
                    if (a == b) continue;
                    if (a >= 'A' && a <= 'Z') a += 32;
                    if (b >= 'A' && b <= 'Z') b += 32;
                    if (a != b) { eq = false; break; }
                }
                if (eq) return true;
            }
            return false;
        }

        static string ReadRawExe(IntPtr buf)
        {
            return Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + PeExeOffset)) ?? "";
        }

        static bool TryFindExeByPid(uint pid, out string exe)
        {
            exe = null;
            if (pid == 0) return false;
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return false;
            IntPtr buf = Marshal.AllocHGlobal((int)PeSize);
            try
            {
                Marshal.WriteInt32(buf, 0, (int)PeSize);
                if (Process32FirstRaw(snap, buf))
                {
                    do
                    {
                        if ((uint)Marshal.ReadInt32(buf, PePidOffset) == pid)
                        {
                            exe = ReadRawExe(buf);
                            return true;
                        }
                    }
                    while (Process32NextRaw(snap, buf));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
                CloseHandle(snap);
            }
            return false;
        }

        public static string StripExeSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
        }

        public static string NameNoExtOfPid(uint pid)
        {
            string exe;
            return TryFindExeByPid(pid, out exe) ? StripExeSuffix(exe) : "";
        }

        public static string NameOfPid(uint pid)
        {
            if (pid == 0) return "(无)";
            string exe;
            return TryFindExeByPid(pid, out exe) ? exe : "?";
        }

        public static uint PidOf(string spec) { return PidOf(spec, false); }

        public static uint PidOf(string spec, bool forceRefresh)
        {
            string[] targets = SplitSpec(spec);
            if (targets.Length == 0) return 0;
            long now = MonoClock.NowMs();
            if (!forceRefresh)
            {
                PidEntry pe = pidEntry;
                if (pe != null && now < pe.UntilMs && string.Equals(spec, pe.Spec, StringComparison.Ordinal))
                    return pe.Pid;
            }
            uint found = 0;
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0);
            if (snap != IntPtr.Zero && snap != new IntPtr(-1))
            {
                IntPtr buf = Marshal.AllocHGlobal((int)PeSize);
                try
                {
                    Marshal.WriteInt32(buf, 0, (int)PeSize);
                    if (Process32FirstRaw(snap, buf))
                    {
                        do
                        {
                            if (RawExeMatchesTargets(buf, targets))
                            {
                                found = (uint)Marshal.ReadInt32(buf, PePidOffset);
                                break;
                            }
                        }
                        while (Process32NextRaw(snap, buf));
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                    CloseHandle(snap);
                }
            }
            pidEntry = new PidEntry { Spec = spec, Pid = found, UntilMs = now + 250 };
            return found;
        }

        public static bool IsForegroundMatch(string spec, out uint fgPid)
        {
            fgPid = 0;
            if (string.IsNullOrEmpty(spec)) return false;
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out fgPid);
            if (fgPid == 0) return false;

            long now = MonoClock.NowMs();
            FgEntry cur = fgEntry;
            if (cur != null && fg == cur.Hwnd && fgPid == cur.Pid && now < cur.UntilMs)
            {
                if (string.Equals(spec, cur.LastSpec, StringComparison.Ordinal))
                    return cur.LastMatch;
                string[] tFast = SplitSpec(spec);
                bool mFast = tFast.Length > 0 && ExeMatchesTargets(cur.Name, tFast);
                fgEntry = new FgEntry { Hwnd = fg, Pid = fgPid, Name = cur.Name, UntilMs = cur.UntilMs, LastSpec = spec, LastMatch = mFast };
                return mFast;
            }

            string[] targets = SplitSpec(spec);
            if (targets.Length == 0) return false;
            string name = LookupPidNameCache(fgPid, now);
            if (name == null)
            {
                name = NameNoExtOfPid(fgPid);
                if (name.Length > 0) StorePidNameCache(fgPid, name, now);
            }
            bool match = ExeMatchesTargets(name, targets);
            fgEntry = new FgEntry { Hwnd = fg, Pid = fgPid, Name = name, UntilMs = now + 6000, LastSpec = spec, LastMatch = match };
            return match;
        }

        public static string ForegroundText()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return "(无前台窗口)";
            uint pid;
            GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return "(无) (pid=0)";
            string exe;
            if (TryFindExeByPid(pid, out exe))
            {
                string n = StripExeSuffix(exe);
                return (n.Length > 0 ? n : exe) + " (pid=" + pid + ")";
            }
            return "? (pid=" + pid + ")";
        }
    }

    // ================= 开机自启 =================
    public static class AutoRun
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "akathisia-v";
        static string ExpectedCommand() { return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --minimized"; }

        public static bool IsOn()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key, false))
                {
                    string v = k == null ? null : k.GetValue(Name) as string;
                    return !string.IsNullOrEmpty(v) && v.IndexOf("akathisia", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static bool SyncPathIfNeeded()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    string v = k == null ? null : k.GetValue(Name) as string;
                    if (string.IsNullOrEmpty(v) || v.IndexOf("akathisia", StringComparison.OrdinalIgnoreCase) < 0) return false;
                    string expected = ExpectedCommand();
                    if (!string.Equals(v.Trim(), expected, StringComparison.OrdinalIgnoreCase)) { k.SetValue(Name, expected); return true; }
                }
            }
            catch { }
            return false;
        }

        public static bool Set(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    if (k == null) return false;
                    k.DeleteValue("akathisia", false);
                    if (on) k.SetValue(Name, ExpectedCommand());
                    else k.DeleteValue(Name, false);
                }
                return true;
            }
            catch { return false; }
        }
    }

    // ================= 引擎环境抽象（零开销默认实现 + 确定性属性测试接缝） =================
    internal interface IEngineEnv
    {
        long NowMs();
        bool CurrentMode(out Mode m);
        string CurrentText();
        bool IsAt(int w, int h, int hz);
        bool ExistsResolution(int w, int h);
        bool ApplyMode(int w, int h, int hz, bool stretch, bool persistRegistry, out Mode applied, out int rc);
        void CaptureNativeTarget(int deskW, int deskH);
        bool EnsureStretchedScaling(int gameW, int gameH, out uint prevSc, out bool changed, out string diag);
        bool RestoreScaling(uint targetScaling);
        uint PidOf(string spec, bool forceRefresh);
        bool IsForegroundMatch(string spec, out uint fgPid);
        string FindMonitor(string configured, bool forceRefresh);
        uint MonitorProblem(string id);
        bool DisableMonitor(string id);
        bool EnableMonitor(string id);
        bool NeedsBoost(int w, int h, int nv);
        bool WaitMs(int ms);
        void LogMsg(string msg);
    }

    // ================= 引擎 =================
    public class Engine
    {
        sealed class RealEnv : IEngineEnv
        {
            readonly Engine owner;
            public RealEnv(Engine o) { owner = o; }
            public long NowMs() { return MonoClock.NowMs(); }
            public bool CurrentMode(out Mode m) { return Disp.Current(out m); }
            public string CurrentText() { return Disp.CurrentText(); }
            public bool IsAt(int w, int h, int hz) { return Disp.IsAt(w, h, hz); }
            public bool ExistsResolution(int w, int h) { return Disp.ExistsResolution(w, h); }
            public bool ApplyMode(int w, int h, int hz, bool stretch, bool persistRegistry, out Mode applied, out int rc) { return Disp.Apply(w, h, hz, stretch, persistRegistry, out applied, out rc); }
            public void CaptureNativeTarget(int deskW, int deskH) { Disp.CaptureNativeTarget(deskW, deskH); }
            public bool EnsureStretchedScaling(int gameW, int gameH, out uint prevSc, out bool changed, out string diag) { return Disp.EnsureStretchedScaling(gameW, gameH, out prevSc, out changed, out diag); }
            public bool RestoreScaling(uint targetScaling) { return Disp.RestoreScaling(targetScaling); }
            public uint PidOf(string spec, bool forceRefresh) { return Proc.PidOf(spec, forceRefresh); }
            public bool IsForegroundMatch(string spec, out uint fgPid) { return Proc.IsForegroundMatch(spec, out fgPid); }
            public string FindMonitor(string configured, bool forceRefresh) { return Dev.FindMonitor(configured, forceRefresh); }
            public uint MonitorProblem(string id) { return Dev.Problem(id); }
            public bool DisableMonitor(string id) { return Dev.Disable(id); }
            public bool EnableMonitor(string id) { return Dev.Enable(id); }
            public bool NeedsBoost(int w, int h, int nv) { return Gpu.NeedsBoost(w, h, nv); }
            public bool WaitMs(int ms) { return owner.WaitMs(ms); }
            public void LogMsg(string msg) { Log.W(msg); }
        }

        internal struct LoopState
        {
            public bool InGame;
            public bool WasGameRunning;
            public int Strikes;
            public int ExtReapplyCount;
            public long WantSinceMs;       // -1 = unset
            public long SettleUntilMs;
            public long CoolUntilMs;
            public long LastProcProbeMs;
            public long PreSwitchGraceUntilMs; // -1 = unset
            public long LastCcdCheckMs;
        }

        public Cfg C;
        readonly IEngineEnv env;
        readonly object lifeLock = new object();
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        Thread th;
        volatile bool stop;
        public volatile bool InGameMode;
        public volatile string LastAction = "";
        public event Action Changed;

        Mode activeGameMode;
        bool hasActiveGameMode;
        uint savedDesktopScaling = 0;
        bool didChangeScaling = false;

        public Engine(Cfg c) { C = c; env = new RealEnv(this); }
        internal Engine(Cfg c, IEngineEnv customEnv) { C = c; env = customEnv; }

        void Fire() { Action h = Changed; if (h != null) { try { h(); } catch { } } }
        internal bool WaitMs(int ms) { return ms <= 0 ? stop : stopEvent.WaitOne(ms); }

        public void Start()
        {
            lock (lifeLock)
            {
                StopLocked();
                StartLocked();
            }
        }

        void StartLocked()
        {
            stop = false;
            stopEvent.Reset();
            th = new Thread(Loop);
            th.IsBackground = true;
            th.Start();
        }

        public void Stop()
        {
            lock (lifeLock)
            {
                StopLocked();
            }
        }

        void StopLocked()
        {
            stop = true;
            stopEvent.Set();
            Thread t = th;
            th = null;
            if (t != null && t != Thread.CurrentThread) { try { t.Join(4000); } catch { } }
            if (InGameMode) { InGameMode = false; Fire(); }
        }

        public void Restart()
        {
            lock (lifeLock)
            {
                StopLocked();
                StartLocked();
            }
        }

        internal LoopState InitState(Cfg cfg)
        {
            long now = env.NowMs();
            return new LoopState
            {
                InGame = false,
                WasGameRunning = env.PidOf(cfg.GameProc, true) != 0,
                Strikes = 0,
                ExtReapplyCount = 0,
                WantSinceMs = -1,
                SettleUntilMs = now,
                CoolUntilMs = now,
                LastProcProbeMs = now,
                PreSwitchGraceUntilMs = -1,
                LastCcdCheckMs = now - 2500
            };
        }

        void Loop()
        {
            Cfg cfg = C;
            env.LogMsg("引擎启动 | 桌面 " + cfg.DeskW + "x" + cfg.DeskH + "@" + cfg.DeskHz + " | 游戏 " + cfg.GameW + "x" + cfg.GameH + "@" + cfg.GameHz);
            env.LogMsg("设备策略 " + cfg.DeviceMode + " | 焦点模式 " + cfg.FocusMode + " | 进程 " + cfg.GameProc);
            env.LogMsg("显卡 " + Gpu.Describe() + " | 游戏模式 " + cfg.GameW + "x" + cfg.GameH + (Gpu.Standard(cfg.GameW, cfg.GameH) ? " · 标准模式" : " · 非标准模式"));
            env.LogMsg("全屏/窗口化防吞拉伸 " + (cfg.StretchFix != 0 ? "已开启（系统级注册表同步 + DMDFO_STRETCH + 启动预切换）" : "已关闭"));
            env.CaptureNativeTarget(cfg.DeskW, cfg.DeskH);
            if (env.NeedsBoost(cfg.GameW, cfg.GameH, cfg.NvBoost))
                env.LogMsg("强化切换已启用（" + (cfg.NvBoost == 1 ? "手动强制" : "N 卡自动") + " · 引导 3000ms + 4 次重试 + 二次校验）");

            LoopState st = InitState(cfg);
            while (!stop)
            {
                cfg = C;
                try { StepOnce(cfg, ref st); }
                catch (Exception ex) { env.LogMsg("循环异常: " + ex.Message); }
                if (stop || env.WaitMs(cfg.PollMs)) break;
            }
            InGameMode = false;
            env.LogMsg("引擎停止");
        }

        internal void StepOnce(Cfg cfg, ref LoopState st)
        {
            long now = env.NowMs();
            bool want;
            if (cfg.FocusMode != 0)
            {
                uint fgPid;
                want = env.IsForegroundMatch(cfg.GameProc, out fgPid);
                if (want)
                {
                    st.WasGameRunning = true;
                    st.PreSwitchGraceUntilMs = -1;
                }
                else if (cfg.StretchFix != 0 && !st.InGame && (now - st.LastProcProbeMs) >= 1500)
                {
                    st.LastProcProbeMs = now;
                    bool aliveNow = env.PidOf(cfg.GameProc, true) != 0;
                    if (!st.WasGameRunning && aliveNow && now >= st.CoolUntilMs)
                    {
                        st.WasGameRunning = true;
                        LastAction = "游戏启动预切换";
                        env.LogMsg("动作: 检测到游戏启动，提前切至拉伸模式");
                        if (EnterGame(cfg))
                        {
                            long after = env.NowMs();
                            st.InGame = true;
                            InGameMode = true;
                            st.Strikes = 0;
                            st.PreSwitchGraceUntilMs = after + 12000;
                            st.SettleUntilMs = after + Math.Max(1500, cfg.SettleMs);
                            Fire();
                            return;
                        }
                    }
                    else if (!aliveNow)
                    {
                        st.WasGameRunning = false;
                    }
                }
                if (!want && st.InGame && st.PreSwitchGraceUntilMs >= 0 && now < st.PreSwitchGraceUntilMs)
                {
                    if ((now - st.LastProcProbeMs) >= 1500)
                    {
                        st.LastProcProbeMs = now;
                        if (env.PidOf(cfg.GameProc, true) == 0)
                        {
                            st.PreSwitchGraceUntilMs = -1;
                            st.WasGameRunning = false;
                        }
                    }
                    if (st.PreSwitchGraceUntilMs >= 0) want = true;
                }
            }
            else
            {
                want = env.PidOf(cfg.GameProc, false) != 0;
            }

            if (want != st.InGame)
            {
                if (st.WantSinceMs < 0) st.WantSinceMs = now;
                if ((now - st.WantSinceMs) >= cfg.FocusDebounceMs && now >= st.SettleUntilMs && now >= st.CoolUntilMs)
                {
                    bool alive = want || env.PidOf(cfg.GameProc, true) != 0;
                    st.WasGameRunning = alive;
                    st.PreSwitchGraceUntilMs = -1;
                    LastAction = want ? (cfg.FocusMode != 0 ? "焦点回到游戏" : "游戏启动") : (alive ? "切出游戏" : "游戏退出");
                    env.LogMsg("动作: " + LastAction);
                    bool ok = want ? EnterGame(cfg) : ExitGame(cfg);
                    if (stop) return;
                    long after = env.NowMs();
                    if (ok) { st.InGame = want; InGameMode = want; st.Strikes = 0; st.ExtReapplyCount = 0; }
                    else
                    {
                        st.Strikes++;
                        env.LogMsg("切换失败 " + st.Strikes + "/" + (cfg.RetryCount + 1));
                        if (st.Strikes > cfg.RetryCount)
                        {
                            st.CoolUntilMs = after + (long)cfg.CooldownSec * 1000L;
                            st.Strikes = 0;
                            env.LogMsg("冷静 " + cfg.CooldownSec + " 秒");
                        }
                    }
                    st.WantSinceMs = -1;
                    st.SettleUntilMs = after + cfg.SettleMs;
                    Fire();
                }
            }
            else
            {
                st.WantSinceMs = -1;
            }

            Mode target = hasActiveGameMode ? activeGameMode : new Mode { W = cfg.GameW, H = cfg.GameH, Hz = cfg.GameHz };
            long curNow = env.NowMs();
            // 仅在仍处于游戏态(want==true)时校验外部改动，避免切出桌面瞬间误重切导致二次闪屏
            if (st.InGame && want && curNow >= st.SettleUntilMs)
            {
                if (!env.IsAt(target.W, target.H, target.Hz))
                {
                    if (curNow >= st.CoolUntilMs)
                    {
                        st.ExtReapplyCount++;
                        if (st.ExtReapplyCount <= 3)
                        {
                            env.LogMsg("模式被外部改动: " + env.CurrentText() + "，快速重新应用 (" + st.ExtReapplyCount + "/3)");
                            ApplyGame(cfg, true);
                            st.SettleUntilMs = env.NowMs() + Math.Max(1000, cfg.SettleMs);
                            Fire();
                        }
                        else
                        {
                            st.CoolUntilMs = curNow + (long)cfg.CooldownSec * 1000L;
                            st.ExtReapplyCount = 0;
                            env.LogMsg("模式反复被游戏重置，暂停重切 " + cfg.CooldownSec + " 秒");
                        }
                    }
                }
                else
                {
                    st.ExtReapplyCount = 0;
                    if (cfg.StretchFix != 0 && (curNow - st.LastCcdCheckMs) >= 2500)
                    {
                        st.LastCcdCheckMs = curNow;
                        if (target.W != cfg.DeskW || target.H != cfg.DeskH)
                        {
                            uint prevSc; bool scChanged; string ccdDiag;
                            if (env.EnsureStretchedScaling(target.W, target.H, out prevSc, out scChanged, out ccdDiag) && scChanged)
                            {
                                if (!didChangeScaling) { savedDesktopScaling = prevSc; didChangeScaling = true; }
                                env.LogMsg("CCD 巡检修正: " + ccdDiag);
                            }
                        }
                    }
                }
            }
        }

        void RestoreScalingIfChanged()
        {
            if (!didChangeScaling) return;
            env.RestoreScaling(savedDesktopScaling);
            didChangeScaling = false;
            savedDesktopScaling = 0;
        }

        void PostApplyStretchFix(Cfg cfg, Mode applied)
        {
            if (stop || cfg.StretchFix == 0 || (applied.W == cfg.DeskW && applied.H == cfg.DeskH)) return;
            uint prevSc; bool scChanged; string ccdDiag;
            if (env.EnsureStretchedScaling(applied.W, applied.H, out prevSc, out scChanged, out ccdDiag) && scChanged)
            {
                if (!didChangeScaling) { savedDesktopScaling = prevSc; didChangeScaling = true; }
                env.LogMsg("CCD 缩放锁定: " + ccdDiag);
            }
        }

        bool ApplyGame(Cfg cfg, bool quickReapply)
        {
            if (stop) return false;
            bool stretch = cfg.StretchFix != 0;
            if (env.IsAt(cfg.GameW, cfg.GameH, cfg.GameHz))
            {
                activeGameMode = new Mode { W = cfg.GameW, H = cfg.GameH, Hz = cfg.GameHz };
                hasActiveGameMode = true;
                env.LogMsg("当前已在目标游戏模式 " + env.CurrentText() + "，跳过重复切换");
                PostApplyStretchFix(cfg, activeGameMode);
                return true;
            }

            bool boost = env.NeedsBoost(cfg.GameW, cfg.GameH, cfg.NvBoost);
            int wait = boost ? Math.Max(cfg.PrepareWaitMs, 3000) : cfg.PrepareWaitMs;
            int verify = boost ? Math.Max(cfg.VerifyMs, 1500) : cfg.VerifyMs;
            int retries = boost ? Math.Max(cfg.RetryCount, 3) : cfg.RetryCount;

            if (!quickReapply && cfg.PrepareW > 0 && cfg.PrepareH > 0 && env.ExistsResolution(cfg.PrepareW, cfg.PrepareH))
            {
                if (stop) return false;
                int prepHz = cfg.PrepareHz > 0 ? cfg.PrepareHz : cfg.GameHz;
                Mode prepApplied; int prepRc;
                if (env.ApplyMode(cfg.PrepareW, cfg.PrepareH, prepHz, stretch, false, out prepApplied, out prepRc))
                {
                    env.LogMsg("引导 -> " + prepApplied.W + "x" + prepApplied.H + "@" + prepApplied.Hz + (boost ? "（N 卡强化 " + wait + "ms）" : ""));
                    if (env.WaitMs(wait)) return false;
                }
            }

            for (int i = 0; i <= retries; i++)
            {
                if (stop) return false;
                Mode applied; int rc;
                if (!env.ApplyMode(cfg.GameW, cfg.GameH, cfg.GameHz, stretch, stretch, out applied, out rc))
                {
                    env.LogMsg("无法应用游戏模式: " + Disp.DescribeErr(rc));
                    return false;
                }
                if (applied.Hz != cfg.GameHz)
                    env.LogMsg("提示: 未找到 " + cfg.GameHz + "Hz，已回退到 " + applied.W + "x" + applied.H + "@" + applied.Hz);

                int checkWait = boost ? verify : Math.Min(verify, 180);
                if (env.WaitMs(checkWait)) return false;
                if (!env.IsAt(applied.W, applied.H, applied.Hz) && !boost && verify > checkWait)
                {
                    if (env.WaitMs(verify - checkWait)) return false;
                }
                if (!env.IsAt(applied.W, applied.H, applied.Hz))
                {
                    env.LogMsg("校验未过 " + env.CurrentText() + "，重试 " + (i + 1));
                }
                else
                {
                    if (boost && !quickReapply)
                    {
                        if (env.WaitMs(1200)) return false;
                        if (!env.IsAt(applied.W, applied.H, applied.Hz))
                        {
                            env.LogMsg("模式被回滚 " + env.CurrentText() + "，重试 " + (i + 1));
                            continue;
                        }
                    }
                    activeGameMode = applied;
                    hasActiveGameMode = true;
                    env.LogMsg("已切到游戏模式 " + env.CurrentText() + (boost ? "（强化校验通过）" : ""));
                    PostApplyStretchFix(cfg, applied);
                    return true;
                }
                if (env.WaitMs(300 + i * 350)) return false;
            }

            if (boost)
                env.LogMsg("N 卡非标准分辨率连续失败 —— 建议在 NVIDIA 控制面板为 " + cfg.GameW + "x" + cfg.GameH + " 创建自定义分辨率，或改用 1440x1080");
            return false;
        }

        bool EnterGame(Cfg cfg)
        {
            Mode cur;
            if (!env.CurrentMode(out cur)) return false;
            bool did = false;
            string id = env.FindMonitor(cfg.DeviceInstanceId, false);
            bool already = env.MonitorProblem(id) == 22;
            if (already && (cfg.DeviceMode == "toggle" || cfg.DeviceMode == "disable"))
                env.LogMsg("监视器本来就是禁用状态，不再重复操作");
            if (!already && (cfg.DeviceMode == "toggle" || cfg.DeviceMode == "disable"))
            {
                if (env.DisableMonitor(id))
                {
                    did = true;
                    env.LogMsg("已禁用监视器设备");
                    if (env.WaitMs(cfg.DeviceSettleMs)) { env.EnableMonitor(id); return false; }
                }
            }
            if (ApplyGame(cfg, false)) return true;
            if (did)
            {
                env.EnableMonitor(id);
                if (!stop) env.WaitMs(Math.Min(cfg.DeviceSettleMs, 800));
            }
            Mode rbApplied; int rbRc;
            env.ApplyMode(cur.W, cur.H, cur.Hz, false, true, out rbApplied, out rbRc);
            return false;
        }

        bool ExitGame(Cfg cfg)
        {
            hasActiveGameMode = false;
            if (cfg.DeviceMode == "toggle")
            {
                string id = env.FindMonitor(cfg.DeviceInstanceId, false);
                if (id != null && env.MonitorProblem(id) == 22 && env.EnableMonitor(id))
                {
                    env.LogMsg("已重新启用监视器设备");
                    if (env.WaitMs(cfg.DeviceSettleMs)) return false;
                }
            }
            Mode applied = new Mode { W = cfg.DeskW, H = cfg.DeskH, Hz = cfg.DeskHz };
            int rc = 0;
            for (int i = 0; i <= cfg.RetryCount; i++)
            {
                if (stop) return false;
                if (env.ApplyMode(cfg.DeskW, cfg.DeskH, cfg.DeskHz, false, true, out applied, out rc)) break;
                if (env.WaitMs(500)) return false;
            }
            RestoreScalingIfChanged();
            env.LogMsg("已恢复桌面 " + env.CurrentText() + (rc != 0 ? " (" + Disp.DescribeErr(rc) + ")" : ""));
            return env.IsAt(applied.W, applied.H, applied.Hz);
        }

        public bool RestoreNow() { return RestoreNow(true); }

        public bool RestoreNow(bool force)
        {
            bool wasInGame = InGameMode;
            hasActiveGameMode = false;
            InGameMode = false;
            Cfg cfg = C;
            if (cfg.DeviceMode == "toggle")
            {
                string id = env.FindMonitor(cfg.DeviceInstanceId, true);
                if (id != null && env.MonitorProblem(id) == 22 && env.EnableMonitor(id))
                    env.LogMsg("已重新启用监视器设备");
            }
            if (env.IsAt(cfg.DeskW, cfg.DeskH, cfg.DeskHz))
            {
                if (force || !wasInGame)
                {
                    RestoreScalingIfChanged();
                    if (force) env.LogMsg("当前已是电脑模式 " + env.CurrentText() + "，无需切换");
                    Fire();
                    return false;
                }
            }
            Mode applied; int rc;
            if (env.ApplyMode(cfg.DeskW, cfg.DeskH, cfg.DeskHz, false, true, out applied, out rc))
            {
                RestoreScalingIfChanged();
                env.LogMsg((force ? "手动恢复 -> " : "已恢复桌面 -> ") + env.CurrentText());
            }
            else
                env.LogMsg((force ? "手动恢复失败: " : "恢复桌面失败: ") + Disp.DescribeErr(rc));
            Fire();
            return rc == 0;
        }
    }
}
