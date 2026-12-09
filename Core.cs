using System;
using System.Collections.Generic;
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
        public const string Ver = "1.6";
        public const string FileVer = "1.6.0.0";
        public const string Author = "hsbbcjaknwi";
        public const string BuildDate = "2026-12-09";
    }

    // ================= 配置 =================
    public class Cfg
    {
        public int DeskW = 1920, DeskH = 1080, DeskHz = 220;
        public int GameW = 1568, GameH = 1080, GameHz = 220;
        public int PrepareW = 1280, PrepareH = 882, PrepareHz = 220, PrepareWaitMs = 2200;
        public string GameProc = "VALORANT-Win64-Shipping";
        public int PollMs = 500, VerifyMs = 1500, RetryCount = 2, CooldownSec = 90, DeviceSettleMs = 1200;
        public int FocusMode = 1, FocusDebounceMs = 600, SettleMs = 1000;
        public string DeviceMode = "keep";
        public string DeviceInstanceId = "";
        public int AutoStart = 0;
        public int StartMinimized = 1;
        public int StartGuard = 1;
        public int NvBoost = 0; // 0=自动 1=强制强化 2=强制关闭
        public int StretchFix = 1; // 1=开启全屏/窗口化通用强制拉伸与防吞画面对齐 0=仅切分辨率

        public static string Dir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string IniPath { get { return Path.Combine(Dir, "akathisia-v.ini"); } }
        public static string LegacyIniPath { get { return Path.Combine(Dir, "akathisia.ini"); } }
        public static string LogPath { get { return Path.Combine(Dir, "akathisia-v.log"); } }
        public static bool Exists() { return File.Exists(IniPath) || File.Exists(LegacyIniPath); }

        public static string SanitizeProcList(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string[] parts = raw.Split(new char[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> clean = new List<string>();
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
            return string.Join(",", clean.ToArray());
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
            if (DeviceMode != "toggle" && DeviceMode != "disable") DeviceMode = "keep";
            string sp = SanitizeProcList(GameProc);
            if (sp.Length > 0) GameProc = sp;
            if (DeviceInstanceId == null) DeviceInstanceId = "";
        }

        public static bool PickRecommendedGame(List<Mode> all, Mode desk, out Mode picked, out string reason)
        {
            picked = new Mode { W = 1568, H = 1080, Hz = desk.Hz > 0 ? desk.Hz : 60 };
            reason = "";
            if (all == null || all.Count == 0) return false;

            int[,] prefs = new int[,] {
                { 1568, 1080 },
                { 1440, 1080 },
                { 1280, 1024 },
                { 1280, 960 },
                { 1152, 864 },
                { 1024, 768 }
            };
            string[] tags = new string[] {
                "常用拉伸 1568×1080",
                "标准 4:3 拉伸 1440×1080",
                "常用拉伸 1280×1024",
                "常用 4:3 拉伸 1280×960",
                "常用 4:3 拉伸 1152×864",
                "常用 4:3 拉伸 1024×768"
            };

            for (int p = 0; p < prefs.GetLength(0); p++)
            {
                int pw = prefs[p, 0], ph = prefs[p, 1];
                if (pw == desk.W && ph == desk.H) continue;
                int bestIdx = -1;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].W != pw || all[i].H != ph) continue;
                    if (all[i].Hz == desk.Hz) { bestIdx = i; break; }
                    if (bestIdx < 0 || all[i].Hz > all[bestIdx].Hz) bestIdx = i;
                }
                if (bestIdx >= 0)
                {
                    picked = all[bestIdx];
                    reason = "已自动匹配 " + tags[p];
                    return true;
                }
            }

            // 查找与桌面同高但宽度更窄的拉伸模式（例如 2K 屏的 1920×1440 / 2048×1440）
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
            if (Disp.Current(out cur))
            {
                c.DeskW = cur.W;
                c.DeskH = cur.H;
                c.DeskHz = cur.Hz;
            }
            else
            {
                c.DeskW = 1920; c.DeskH = 1080; c.DeskHz = 60;
            }

            List<Mode> all = Disp.All();
            Mode picked;
            string reason;
            if (PickRecommendedGame(all, new Mode { W = c.DeskW, H = c.DeskH, Hz = c.DeskHz }, out picked, out reason))
            {
                c.GameW = picked.W;
                c.GameH = picked.H;
                c.GameHz = picked.Hz;
            }
            else
            {
                c.GameW = c.DeskW;
                c.GameH = c.DeskH;
                c.GameHz = c.DeskHz;
            }
            c.PrepareHz = c.GameHz;
            c.Sanitize();
            return c;
        }

        public static Cfg Load()
        {
            string src = File.Exists(IniPath) ? IniPath : (File.Exists(LegacyIniPath) ? LegacyIniPath : null);
            if (src == null) return CreateDefault();
            Cfg c = new Cfg();
            string[] lines;
            try { lines = File.ReadAllLines(src, Encoding.UTF8); } catch { c.Sanitize(); return c; }
            for (int i = 0; i < lines.Length; i++)
            {
                string s = lines[i].Trim().TrimStart('\uFEFF');
                if (s.Length == 0 || s[0] == '#' || s[0] == ';' || s[0] == '[') continue;
                int p = s.IndexOf('=');
                if (p <= 0) continue;
                string k = s.Substring(0, p).Trim(), v = s.Substring(p + 1).Trim();
                switch (k)
                {
                    case "DeskW": c.DeskW = I(v, c.DeskW); break;
                    case "DeskH": c.DeskH = I(v, c.DeskH); break;
                    case "DeskHz": c.DeskHz = I(v, c.DeskHz); break;
                    case "GameW": c.GameW = I(v, c.GameW); break;
                    case "GameH": c.GameH = I(v, c.GameH); break;
                    case "GameHz": c.GameHz = I(v, c.GameHz); break;
                    case "PrepareW": c.PrepareW = I(v, c.PrepareW); break;
                    case "PrepareH": c.PrepareH = I(v, c.PrepareH); break;
                    case "PrepareHz": c.PrepareHz = I(v, c.PrepareHz); break;
                    case "PrepareWaitMs": c.PrepareWaitMs = I(v, c.PrepareWaitMs); break;
                    case "GameProc": c.GameProc = v; break;
                    case "PollMs": c.PollMs = I(v, c.PollMs); break;
                    case "VerifyMs": c.VerifyMs = I(v, c.VerifyMs); break;
                    case "RetryCount": c.RetryCount = I(v, c.RetryCount); break;
                    case "CooldownSec": c.CooldownSec = I(v, c.CooldownSec); break;
                    case "DeviceSettleMs": c.DeviceSettleMs = I(v, c.DeviceSettleMs); break;
                    case "FocusMode": c.FocusMode = I(v, c.FocusMode); break;
                    case "FocusDebounceMs": c.FocusDebounceMs = I(v, c.FocusDebounceMs); break;
                    case "SettleMs": c.SettleMs = I(v, c.SettleMs); break;
                    case "DeviceMode": c.DeviceMode = v.ToLower(); break;
                    case "DeviceInstanceId": c.DeviceInstanceId = v; break;
                    case "AutoStart": c.AutoStart = I(v, c.AutoStart); break;
                    case "StartMinimized": c.StartMinimized = I(v, c.StartMinimized); break;
                    case "StartGuard": c.StartGuard = I(v, c.StartGuard); break;
                    case "NvBoost": c.NvBoost = I(v, c.NvBoost); break;
                    case "StretchFix": c.StretchFix = I(v, c.StretchFix); break;
                }
            }
            c.Sanitize();
            return c;
        }

        public bool Save()
        {
            string err;
            return TrySave(out err);
        }

        public bool TrySave(out string err)
        {
            err = "";
            Sanitize();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# akathisia-v 配置");
            sb.AppendLine();
            sb.AppendLine("[显示]");
            sb.AppendLine("DeskW=" + DeskW);
            sb.AppendLine("DeskH=" + DeskH);
            sb.AppendLine("DeskHz=" + DeskHz);
            sb.AppendLine("GameW=" + GameW);
            sb.AppendLine("GameH=" + GameH);
            sb.AppendLine("GameHz=" + GameHz);
            sb.AppendLine("PrepareW=" + PrepareW);
            sb.AppendLine("PrepareH=" + PrepareH);
            sb.AppendLine("PrepareHz=" + PrepareHz);
            sb.AppendLine("PrepareWaitMs=" + PrepareWaitMs);
            sb.AppendLine("StretchFix=" + StretchFix);
            sb.AppendLine();
            sb.AppendLine("[行为]");
            sb.AppendLine("FocusMode=" + FocusMode);
            sb.AppendLine("FocusDebounceMs=" + FocusDebounceMs);
            sb.AppendLine("SettleMs=" + SettleMs);
            sb.AppendLine("PollMs=" + PollMs);
            sb.AppendLine("VerifyMs=" + VerifyMs);
            sb.AppendLine("RetryCount=" + RetryCount);
            sb.AppendLine("CooldownSec=" + CooldownSec);
            sb.AppendLine("GameProc=" + GameProc);
            sb.AppendLine();
            sb.AppendLine("[设备]");
            sb.AppendLine("DeviceMode=" + DeviceMode);
            sb.AppendLine("DeviceInstanceId=" + DeviceInstanceId);
            sb.AppendLine("DeviceSettleMs=" + DeviceSettleMs);
            sb.AppendLine();
            sb.AppendLine("[启动]");
            sb.AppendLine("AutoStart=" + AutoStart);
            sb.AppendLine("StartMinimized=" + StartMinimized);
            sb.AppendLine("StartGuard=" + StartGuard);
            sb.AppendLine("NvBoost=" + NvBoost);

            string text = sb.ToString();
            Encoding enc = new UTF8Encoding(true);
            string tmp = IniPath + ".tmp";
            try
            {
                File.WriteAllText(tmp, text, enc);
                if (File.Exists(IniPath)) File.Copy(tmp, IniPath, true);
                else File.Move(tmp, IniPath);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return true;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                try
                {
                    File.WriteAllText(IniPath, text, enc);
                    return true;
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                    return false;
                }
            }
        }

        static int I(string s, int def)
        {
            int r;
            return int.TryParse(s, out r) ? r : def;
        }

        static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }

    // ================= 日志 =================
    public static class Log
    {
        const long MaxBytes = 512 * 1024;
        static readonly object lk = new object();
        public static event Action<string> Line;

        public static void W(string s)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s;
            lock (lk)
            {
                try
                {
                    FileInfo fi = new FileInfo(Cfg.LogPath);
                    if (fi.Exists && fi.Length > MaxBytes)
                    {
                        string old = Cfg.LogPath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(Cfg.LogPath, old);
                    }
                    File.AppendAllText(Cfg.LogPath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
            Action<string> h = Line;
            if (h != null) { try { h(line); } catch { } }
        }

        public static string Tail(int n)
        {
            lock (lk)
            {
                try
                {
                    if (!File.Exists(Cfg.LogPath)) return "";
                    string[] all = File.ReadAllLines(Cfg.LogPath, Encoding.UTF8);
                    int start = Math.Max(0, all.Length - n);
                    StringBuilder sb = new StringBuilder();
                    for (int i = start; i < all.Length; i++) sb.AppendLine(all[i]);
                    return sb.ToString();
                }
                catch { return ""; }
            }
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

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsExW")]
        static extern bool EnumDisplaySettingsEx(string dev, int mode, ref DEVMODE dm, uint flags);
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

        const uint CDS_UPDATEREGISTRY = 0x00000001;
        const uint DM_DISPLAYFIXEDOUTPUT = 0x20000000;
        const uint DMDFO_DEFAULT = 0;
        const uint DMDFO_STRETCH = 1;
        const uint QDC_ONLY_ACTIVE_PATHS = 2;
        const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x00000020;
        const uint SDC_APPLY = 0x00000080;
        const uint SDC_NO_OPTIMIZATION = 0x00000200;
        const uint SDC_ALLOW_CHANGES = 0x00000400;
        public const uint SCALING_STRETCHED = 3;

        static readonly object applyLock = new object();
        static byte[] nativeTargetData = null;
        static int nativeTargetW = 0, nativeTargetH = 0;
        static uint nativeRefreshNum = 0, nativeRefreshDen = 0;

        public static bool Current(out Mode m)
        {
            m = new Mode();
            DEVMODE d = new DEVMODE();
            d.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettingsEx(null, -1, ref d, 0)) return false;
            m.W = (int)d.dmPelsWidth; m.H = (int)d.dmPelsHeight; m.Hz = (int)d.dmDisplayFrequency;
            return true;
        }

        public static string CurrentText()
        {
            Mode m;
            if (!Current(out m)) return "未知";
            return m.W + "x" + m.H + "@" + m.Hz;
        }

        public static List<Mode> All()
        {
            List<Mode> list = new List<Mode>();
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; ; i++)
            {
                DEVMODE d = new DEVMODE();
                d.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettingsEx(null, i, ref d, 0)) break;
                if (d.dmBitsPerPel != 32) continue;
                string key = d.dmPelsWidth + "x" + d.dmPelsHeight + "@" + d.dmDisplayFrequency;
                if (!seen.Add(key)) continue;
                Mode m; m.W = (int)d.dmPelsWidth; m.H = (int)d.dmPelsHeight; m.Hz = (int)d.dmDisplayFrequency;
                list.Add(m);
            }
            list.Sort(delegate(Mode a, Mode b)
            {
                if (a.W != b.W) return b.W.CompareTo(a.W);
                if (a.H != b.H) return b.H.CompareTo(a.H);
                return b.Hz.CompareTo(a.Hz);
            });
            return list;
        }

        public static bool Exists(int w, int h, int hz)
        {
            List<Mode> all = All();
            for (int i = 0; i < all.Count; i++)
                if (all[i].W == w && all[i].H == h && all[i].Hz == hz) return true;
            return false;
        }

        public static bool ExistsResolution(int w, int h)
        {
            if (w <= 0 || h <= 0) return false;
            for (int i = 0; ; i++)
            {
                DEVMODE d = new DEVMODE();
                d.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettingsEx(null, i, ref d, 0)) break;
                if (d.dmBitsPerPel != 32) continue;
                if ((int)d.dmPelsWidth == w && (int)d.dmPelsHeight == h) return true;
            }
            return false;
        }

        static bool Find(int w, int h, int hz, bool preferStretch, out DEVMODE result, out bool exact)
        {
            result = new DEVMODE();
            DEVMODE exactMatch = new DEVMODE();
            bool hasExact = false;
            bool exactHasStretch = false;
            DEVMODE fb = new DEVMODE();
            bool hasFb = false;
            bool fbHasStretch = false;
            exact = false;
            for (int i = 0; ; i++)
            {
                DEVMODE d = new DEVMODE();
                d.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettingsEx(null, i, ref d, 0)) break;
                if (d.dmBitsPerPel != 32) continue;
                if ((int)d.dmPelsWidth != w || (int)d.dmPelsHeight != h) continue;
                bool isStretch = (d.dmDisplayFixedOutput == DMDFO_STRETCH) && ((d.dmFields & DM_DISPLAYFIXEDOUTPUT) != 0);
                bool isDefault = (d.dmDisplayFixedOutput == DMDFO_DEFAULT);

                if ((int)d.dmDisplayFrequency == hz)
                {
                    if (!hasExact || (preferStretch && isStretch && !exactHasStretch) || (!preferStretch && isDefault && exactHasStretch))
                    {
                        exactMatch = d;
                        hasExact = true;
                        exactHasStretch = isStretch;
                    }
                    if (preferStretch && isStretch) { result = exactMatch; exact = true; return true; }
                    continue;
                }

                if (!hasFb
                    || (int)d.dmDisplayFrequency > (int)fb.dmDisplayFrequency
                    || ((int)d.dmDisplayFrequency == (int)fb.dmDisplayFrequency && preferStretch && isStretch && !fbHasStretch))
                {
                    fb = d;
                    hasFb = true;
                    fbHasStretch = isStretch;
                }
            }
            if (hasExact) { result = exactMatch; exact = true; return true; }
            if (hasFb) { result = fb; return true; }
            return false;
        }

        public static bool Apply(int w, int h, int hz)
        {
            Mode applied;
            int rc;
            return Apply(w, h, hz, false, out applied, out rc);
        }

        public static bool Apply(int w, int h, int hz, out Mode applied, out int rc)
        {
            return Apply(w, h, hz, false, out applied, out rc);
        }

        public static bool Apply(int w, int h, int hz, bool stretch, out Mode applied, out int rc)
        {
            return Apply(w, h, hz, stretch, stretch, out applied, out rc);
        }

        public static bool Apply(int w, int h, int hz, bool stretch, bool persistRegistry, out Mode applied, out int rc)
        {
            applied = new Mode { W = w, H = h, Hz = hz };
            rc = -2;
            lock (applyLock)
            {
                DEVMODE d;
                bool exact;
                if (!Find(w, h, hz, stretch, out d, out exact)) return false;
                applied.W = (int)d.dmPelsWidth;
                applied.H = (int)d.dmPelsHeight;
                applied.Hz = (int)d.dmDisplayFrequency;
                d.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                uint baseFields = 0x40000 | 0x80000 | 0x100000 | 0x400000;
                uint cdsFlags = persistRegistry ? CDS_UPDATEREGISTRY : 0u;
                bool wantFixedOut = stretch && (((d.dmFields & DM_DISPLAYFIXEDOUTPUT) != 0) || d.dmDisplayFixedOutput == DMDFO_STRETCH);
                if (wantFixedOut)
                {
                    d.dmDisplayFixedOutput = DMDFO_STRETCH;
                    d.dmFields = baseFields | DM_DISPLAYFIXEDOUTPUT;
                    rc = ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, cdsFlags, IntPtr.Zero);
                    if (rc == 0) return true;
                    if (persistRegistry && rc == -3)
                    {
                        rc = ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, 0, IntPtr.Zero);
                        if (rc == 0) return true;
                    }
                }
                d.dmDisplayFixedOutput = DMDFO_DEFAULT;
                d.dmFields = baseFields;
                rc = ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, cdsFlags, IntPtr.Zero);
                if (rc == 0) return true;
                if (persistRegistry && rc == -3)
                    rc = ChangeDisplaySettingsEx(null, ref d, IntPtr.Zero, 0, IntPtr.Zero);
                return rc == 0;
            }
        }

        static int FindPrimaryPathIndex(DISPLAYCONFIG_PATH_INFO[] paths, DISPLAYCONFIG_MODE_INFO[] modes)
        {
            if (paths == null || paths.Length == 0) return -1;
            if (modes != null)
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    uint idx = paths[i].sourceInfo.modeInfoIdx;
                    if (idx < (uint)modes.Length && modes[idx].infoType == 1 && modes[idx].data != null && modes[idx].data.Length >= 20)
                    {
                        int px = BitConverter.ToInt32(modes[idx].data, 12);
                        int py = BitConverter.ToInt32(modes[idx].data, 16);
                        if (px == 0 && py == 0) return i;
                    }
                }
            }
            return 0;
        }

        public static uint GetPrimaryScaling()
        {
            try
            {
                uint np, nm;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0 || np == 0) return 0;
                DISPLAYCONFIG_PATH_INFO[] paths = new DISPLAYCONFIG_PATH_INFO[np];
                DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[nm];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0 || np == 0) return 0;
                int pi = FindPrimaryPathIndex(paths, modes);
                return pi >= 0 ? paths[pi].targetInfo.scaling : 0;
            }
            catch { return 0; }
        }

        public static string ScalingName(uint s)
        {
            if (s == 1) return "点对点";
            if (s == 2) return "居中";
            if (s == 3) return "全屏拉伸";
            if (s == 4) return "保持纵横比";
            if (s == 5) return "自定义";
            if (s == 128) return "驱动默认";
            return s == 0 ? "未知" : ("代码 " + s);
        }

        public static void CaptureNativeTarget(int expectedDeskW, int expectedDeskH)
        {
            lock (applyLock)
            {
                try
                {
                    uint np, nm;
                    if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0 || np == 0) return;
                    DISPLAYCONFIG_PATH_INFO[] paths = new DISPLAYCONFIG_PATH_INFO[np];
                    DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[nm];
                    if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0 || np == 0) return;
                    int pi = FindPrimaryPathIndex(paths, modes);
                    if (pi < 0) return;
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
                        nativeTargetW = tw;
                        nativeTargetH = th;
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

        public static bool EnsureStretchedScaling(int gameW, int gameH, out uint prevScaling, out bool changed, out string diag)
        {
            prevScaling = 0;
            changed = false;
            diag = "CCD=unavailable";
            lock (applyLock)
            {
                try
                {
                    uint np, nm;
                    int r1 = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm);
                    if (r1 != 0 || np == 0) { diag = "CCD sizeErr=" + r1; return false; }
                    DISPLAYCONFIG_PATH_INFO[] paths = new DISPLAYCONFIG_PATH_INFO[np];
                    DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[nm];
                    int r2 = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero);
                    if (r2 != 0 || np == 0) { diag = "CCD queryErr=" + r2; return false; }
                    int pi = FindPrimaryPathIndex(paths, modes);
                    if (pi < 0) { diag = "CCD noPrimary"; return false; }

                    prevScaling = paths[pi].targetInfo.scaling;
                    uint sIdx = paths[pi].sourceInfo.modeInfoIdx;
                    uint tIdx = paths[pi].targetInfo.modeInfoIdx;
                    int srcW = 0, srcH = 0, tgtW = 0, tgtH = 0;
                    if (sIdx < (uint)modes.Length && modes[sIdx].infoType == 1 && modes[sIdx].data != null && modes[sIdx].data.Length >= 8)
                    {
                        srcW = BitConverter.ToInt32(modes[sIdx].data, 0);
                        srcH = BitConverter.ToInt32(modes[sIdx].data, 4);
                    }
                    if (tIdx < (uint)modes.Length && modes[tIdx].infoType == 2 && modes[tIdx].data != null && modes[tIdx].data.Length >= 32)
                    {
                        tgtW = BitConverter.ToInt32(modes[tIdx].data, 24);
                        tgtH = BitConverter.ToInt32(modes[tIdx].data, 28);
                    }

                    bool needTargetFix = (nativeTargetData != null && nativeTargetW > 0 && (tgtW != nativeTargetW || tgtH != nativeTargetH) && (gameW <= 0 || nativeTargetW != gameW || nativeTargetH != gameH));
                    bool needScaleFix = (prevScaling != SCALING_STRETCHED);
                    if (!needTargetFix && !needScaleFix)
                    {
                        diag = "CCD SRC=" + srcW + "x" + srcH + " TGT=" + tgtW + "x" + tgtH + " SC=" + ScalingName(prevScaling) + " (OK)";
                        return true;
                    }

                    if (gameW > 0 && gameH > 0 && sIdx < (uint)modes.Length && modes[sIdx].infoType == 1 && modes[sIdx].data != null && modes[sIdx].data.Length >= 8)
                    {
                        Buffer.BlockCopy(BitConverter.GetBytes(gameW), 0, modes[sIdx].data, 0, 4);
                        Buffer.BlockCopy(BitConverter.GetBytes(gameH), 0, modes[sIdx].data, 4, 4);
                    }
                    if (needTargetFix && tIdx < (uint)modes.Length && modes[tIdx].infoType == 2 && modes[tIdx].data != null && modes[tIdx].data.Length >= 48)
                    {
                        Buffer.BlockCopy(nativeTargetData, 0, modes[tIdx].data, 0, 48);
                        if (nativeRefreshDen > 0)
                        {
                            paths[pi].targetInfo.refreshRate.Numerator = nativeRefreshNum;
                            paths[pi].targetInfo.refreshRate.Denominator = nativeRefreshDen;
                        }
                    }
                    paths[pi].targetInfo.scaling = SCALING_STRETCHED;

                    // 优先不用 SDC_ALLOW_CHANGES，避免系统把 1568x1080 源分辨率擅自改回 1920x1080
                    int rc = SetDisplayConfig(np, paths, nm, modes, SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_NO_OPTIMIZATION);
                    if (rc != 0)
                        rc = SetDisplayConfig(np, paths, nm, modes, SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG);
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
                    uint np, nm;
                    if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0 || np == 0) return false;
                    DISPLAYCONFIG_PATH_INFO[] paths = new DISPLAYCONFIG_PATH_INFO[np];
                    DISPLAYCONFIG_MODE_INFO[] modes = new DISPLAYCONFIG_MODE_INFO[nm];
                    if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0 || np == 0) return false;
                    int pi = FindPrimaryPathIndex(paths, modes);
                    if (pi < 0) return false;
                    if (paths[pi].targetInfo.scaling == targetScaling) return true;
                    paths[pi].targetInfo.scaling = targetScaling;
                    int rc = SetDisplayConfig(np, paths, nm, modes, SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_NO_OPTIMIZATION);
                    if (rc != 0)
                        rc = SetDisplayConfig(np, paths, nm, modes, SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG);
                    return rc == 0;
                }
                catch { return false; }
            }
        }

        public static string DescribeErr(int rc)
        {
            if (rc == 0) return "成功";
            if (rc == 1) return "需要重启生效 (1)";
            if (rc == -1) return "驱动拒绝/失败 (-1)";
            if (rc == -2) return "模式不受支持 (-2)";
            if (rc == -3) return "无法写入注册表 (-3)";
            if (rc == -4) return "参数无效 (-4)";
            return "错误码 " + rc;
        }

        public static bool IsAt(int w, int h, int hz)
        {
            Mode m;
            if (!Current(out m)) return false;
            return m.W == w && m.H == h && m.Hz == hz;
        }
    }

    // ================= SetupAPI 共享原生封装 =================
    internal static class SetupApi
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved;
        }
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

        public static List<string> AllMonitors()
        {
            List<string> ids = new List<string>();
            Guid g = new Guid("4d36e96e-e325-11ce-bfc1-08002be10318");
            IntPtr set = SetupApi.GetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x2);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return ids;
            try
            {
                uint i = 0;
                while (true)
                {
                    SetupApi.SP_DEVINFO_DATA d = new SetupApi.SP_DEVINFO_DATA();
                    d.cbSize = (uint)Marshal.SizeOf(typeof(SetupApi.SP_DEVINFO_DATA));
                    if (!SetupApi.EnumDeviceInfo(set, i, ref d)) break;
                    StringBuilder sb = new StringBuilder(512);
                    int need;
                    if (SetupApi.GetDeviceInstanceId(set, ref d, sb, 512, out need) && sb.Length > 0)
                        ids.Add(sb.ToString());
                    i++;
                }
            }
            finally { SetupApi.DestroyDeviceInfoList(set); }
            return ids;
        }

        static readonly object monCacheLock = new object();
        static string cachedMonitorId = null;
        static DateTime cachedMonitorUntil = DateTime.MinValue;

        public static string FindMonitor(string configured)
        {
            return FindMonitor(configured, false);
        }

        public static string FindMonitor(string configured, bool forceRefresh)
        {
            if (configured != null && configured.Trim().Length > 0) return configured.Trim();
            DateTime now = DateTime.UtcNow;
            if (!forceRefresh)
            {
                lock (monCacheLock)
                {
                    if (now < cachedMonitorUntil) return cachedMonitorId;
                }
            }
            List<string> all = AllMonitors();
            string found = null;
            if (all.Count > 0)
            {
                found = all[0];
                for (int i = 0; i < all.Count; i++)
                    if (Problem(all[i]) == 22) { found = all[i]; break; }
            }
            lock (monCacheLock)
            {
                cachedMonitorId = found;
                cachedMonitorUntil = now.AddSeconds(5);
            }
            return found;
        }

        public static uint Problem(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            uint dev;
            if (CM_Locate_DevNode(out dev, id, 0) != 0) return 0;
            uint st, pb;
            if (CM_Get_DevNode_Status(out st, out pb, dev, 0) != 0) return 0;
            return pb;
        }

        public static bool Disable(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            uint dev;
            if (CM_Locate_DevNode(out dev, id, 0) != 0) return false;
            return CM_Disable_DevNode(dev, 0) == 0;
        }

        public static bool Enable(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            uint dev;
            if (CM_Locate_DevNode(out dev, id, 0) != 0) return false;
            return CM_Enable_DevNode(dev, 0) == 0;
        }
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

        static List<string> cards = null;
        static string cached = null;

        // 枚举 PnP 里所有显示适配器（含没接显示器的独显）
        public static List<string> Cards()
        {
            if (cards != null) return cards;
            List<string> list = new List<string>();
            try
            {
                Guid g = new Guid("4d36e968-e325-11ce-bfc1-08002be10318");
                IntPtr set = SetupApi.GetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x2);
                if (set == IntPtr.Zero || set == new IntPtr(-1)) { cards = list; return cards; }
                try
                {
                    uint i = 0;
                    while (true)
                    {
                        SetupApi.SP_DEVINFO_DATA d = new SetupApi.SP_DEVINFO_DATA();
                        d.cbSize = (uint)Marshal.SizeOf(typeof(SetupApi.SP_DEVINFO_DATA));
                        if (!SetupApi.EnumDeviceInfo(set, i, ref d)) break;
                        byte[] buf = new byte[1024];
                        uint type; int req;
                        if (SetupApi.GetDeviceRegistryProperty(set, ref d, 0, out type, buf, 1024, out req) && req > 2)
                        {
                            string s = Encoding.Unicode.GetString(buf, 0, req - 2);
                            if (s.Length > 0) list.Add(s);
                        }
                        i++;
                    }
                }
                finally { SetupApi.DestroyDeviceInfoList(set); }
            }
            catch { }
            cards = list;
            return cards;
        }

        public static bool HasNvidiaCard()
        {
            List<string> cs = Cards();
            for (int i = 0; i < cs.Count; i++)
                if (cs[i].IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static string Name()
        {
            if (cached != null) return cached;
            try
            {
                string fallback = null;
                for (uint i = 0; i < 16; i++)
                {
                    DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                    dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                    if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                    if (string.IsNullOrEmpty(dd.DeviceString)) continue;
                    // DISPLAY_DEVICE_PRIMARY_DEVICE (0x4) 优先识别真实主显示器输出显卡
                    if ((dd.StateFlags & 0x4) != 0)
                    {
                        cached = dd.DeviceString;
                        return cached;
                    }
                    // 其次优先已附加到桌面的活动显示设备 (0x1)
                    if (fallback == null || ((dd.StateFlags & 0x1) != 0))
                        fallback = dd.DeviceString;
                }
                if (!string.IsNullOrEmpty(fallback))
                {
                    cached = fallback;
                    return cached;
                }
            }
            catch { }
            cached = "未知";
            return cached;
        }

        public static bool IsNvidia() { return Name().IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0; }
        public static bool IsAmd()
        {
            string s = Name();
            return s.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        public static bool IsIntel() { return Name().IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0; }
        public static string Vendor()
        {
            if (IsNvidia()) return "NVIDIA";
            if (IsAmd()) return "AMD";
            if (IsIntel()) return "Intel";
            return "未知";
        }

        public static bool Standard(int w, int h)
        {
            if (w == 1920 && (h == 1080 || h == 1200 || h == 1440)) return true;
            if (w == 1680 && h == 1050) return true;
            if (w == 1600 && (h == 1200 || h == 900)) return true;
            if (w == 1440 && (h == 1080 || h == 900)) return true;
            if (w == 1400 && h == 1050) return true;
            if ((w == 1366 || w == 1360) && h == 768) return true;
            if (w == 1280 && (h == 1024 || h == 960 || h == 720)) return true;
            if (w == 1152 && h == 864) return true;
            if (w == 1024 && h == 768) return true;
            if (w == 800 && h == 600) return true;
            if (w == 640 && h == 480) return true;
            return false;
        }

        public static bool NeedsBoost(int w, int h, int nv)
        {
            if (nv == 2) return false;
            if (nv == 1) return true;
            return IsNvidia() && !Standard(w, h);
        }

        public static string BoostModeText(int nv)
        {
            if (nv == 1) return "强制强化";
            if (nv == 2) return "强制关闭";
            return "自动";
        }

        public static string Describe() { return Name() + " (" + Vendor() + ")"; }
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
        static extern bool Process32First(IntPtr s, ref PROCESSENTRY32W p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")]
        static extern bool Process32Next(IntPtr s, ref PROCESSENTRY32W p);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        static readonly object fgCacheLock = new object();
        static IntPtr cachedFgHwnd = IntPtr.Zero;
        static uint cachedFgPid = 0;
        static string cachedFgName = "";
        static DateTime cachedFgUntil = DateTime.MinValue;

        static readonly object specCacheLock = new object();
        static string cachedSpecRaw = null;
        static string[] cachedSpecArr = new string[0];

        static string[] SplitSpec(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return new string[0];
            lock (specCacheLock)
            {
                if (string.Equals(spec, cachedSpecRaw, StringComparison.Ordinal))
                    return cachedSpecArr;
            }
            string[] raw = spec.Split(new char[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> list = new List<string>();
            for (int i = 0; i < raw.Length; i++)
            {
                string s = raw[i].Trim();
                if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4).Trim();
                if (s.Length > 0) list.Add(s);
            }
            string[] arr = list.ToArray();
            lock (specCacheLock)
            {
                cachedSpecRaw = spec;
                cachedSpecArr = arr;
            }
            return arr;
        }

        static bool Matches(string exeNoExt, string[] targets)
        {
            if (string.IsNullOrEmpty(exeNoExt)) return false;
            for (int i = 0; i < targets.Length; i++)
                if (string.Equals(exeNoExt, targets[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string NameNoExtOfPid(uint pid)
        {
            if (pid == 0) return "";
            string full = NameOfPid(pid);
            if (full == "?" || full == "(无)") return "";
            return full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? full.Substring(0, full.Length - 4) : full;
        }

        static string CachedNameNoExtOfForeground(IntPtr hwnd, uint pid)
        {
            if (pid == 0) return "";
            DateTime now = DateTime.UtcNow;
            lock (fgCacheLock)
            {
                if (pid == cachedFgPid && hwnd == cachedFgHwnd && now < cachedFgUntil)
                    return cachedFgName;
            }
            string name = NameNoExtOfPid(pid);
            lock (fgCacheLock)
            {
                cachedFgHwnd = hwnd;
                cachedFgPid = pid;
                cachedFgName = name;
                cachedFgUntil = now.AddSeconds(6);
            }
            return name;
        }

        public static uint PidOf(string spec)
        {
            string[] targets = SplitSpec(spec);
            if (targets.Length == 0) return 0;
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return 0;
            try
            {
                PROCESSENTRY32W pe = new PROCESSENTRY32W();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
                if (!Process32First(snap, ref pe)) return 0;
                do
                {
                    string n = pe.szExeFile;
                    if (n == null) continue;
                    if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                    if (Matches(n, targets)) return pe.th32ProcessID;
                }
                while (Process32Next(snap, ref pe));
            }
            finally { CloseHandle(snap); }
            return 0;
        }

        public static bool IsForeground(uint pid)
        {
            if (pid == 0) return false;
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            uint fp;
            GetWindowThreadProcessId(fg, out fp);
            return fp == pid;
        }

        public static bool IsForegroundMatch(string spec, out uint fgPid)
        {
            fgPid = 0;
            string[] targets = SplitSpec(spec);
            if (targets.Length == 0) return false;
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out fgPid);
            if (fgPid == 0) return false;
            string name = CachedNameNoExtOfForeground(fg, fgPid);
            return Matches(name, targets);
        }

        public static string NameOfPid(uint pid)
        {
            if (pid == 0) return "(无)";
            IntPtr snap = CreateToolhelp32Snapshot(0x2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return "?";
            try
            {
                PROCESSENTRY32W pe = new PROCESSENTRY32W();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
                if (Process32First(snap, ref pe))
                {
                    do { if (pe.th32ProcessID == pid) return pe.szExeFile; }
                    while (Process32Next(snap, ref pe));
                }
            }
            finally { CloseHandle(snap); }
            return "?";
        }

        public static string ForegroundText()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return "(无前台窗口)";
            uint pid;
            GetWindowThreadProcessId(fg, out pid);
            string n = NameNoExtOfPid(pid);
            return (n.Length > 0 ? n : NameOfPid(pid)) + " (pid=" + pid + ")";
        }
    }

    // ================= 开机自启 =================
    public static class AutoRun
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "akathisia-v";

        static string ExpectedCommand()
        {
            return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --minimized";
        }

        public static bool IsOn()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key, false))
                {
                    if (k == null) return false;
                    string v = k.GetValue(Name) as string;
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
                    if (k == null) return false;
                    string v = k.GetValue(Name) as string;
                    if (string.IsNullOrEmpty(v) || v.IndexOf("akathisia", StringComparison.OrdinalIgnoreCase) < 0)
                        return false;
                    string expected = ExpectedCommand();
                    if (!string.Equals(v.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                    {
                        k.SetValue(Name, expected);
                        return true;
                    }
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
                    if (on)
                        k.SetValue(Name, ExpectedCommand());
                    else
                        k.DeleteValue(Name, false);
                }
                return true;
            }
            catch { return false; }
        }
    }

    // ================= 引擎 =================
    public class Engine
    {
        public Cfg C;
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

        public Engine(Cfg c) { C = c; }

        void Fire() { Action h = Changed; if (h != null) { try { h(); } catch { } } }

        bool WaitMs(int ms)
        {
            if (ms <= 0) return stop;
            return stopEvent.WaitOne(ms);
        }

        public void Start()
        {
            Stop();
            stop = false;
            stopEvent.Reset();
            th = new Thread(Loop);
            th.IsBackground = true;
            th.Start();
        }

        public void Stop()
        {
            stop = true;
            stopEvent.Set();
            Thread t = th;
            th = null;
            if (t != null)
            {
                try { t.Join(4000); } catch { }
            }
            if (InGameMode)
            {
                InGameMode = false;
                Fire();
            }
        }

        public void Restart()
        {
            Stop();
            Start();
        }

        void Loop()
        {
            Cfg cfg = C;
            Log.W("引擎启动 | 桌面 " + cfg.DeskW + "x" + cfg.DeskH + "@" + cfg.DeskHz + " | 游戏 " + cfg.GameW + "x" + cfg.GameH + "@" + cfg.GameHz);
            Log.W("设备策略 " + cfg.DeviceMode + " | 焦点模式 " + cfg.FocusMode + " | 进程 " + cfg.GameProc);
            Log.W("显卡 " + Gpu.Describe() + " | 游戏模式 " + cfg.GameW + "x" + cfg.GameH + (Gpu.Standard(cfg.GameW, cfg.GameH) ? " · 标准模式" : " · 非标准模式"));
            Log.W("全屏/窗口化防吞拉伸 " + (cfg.StretchFix != 0 ? "已开启（系统级注册表同步 + DMDFO_STRETCH + 启动预切换）" : "已关闭"));
            Disp.CaptureNativeTarget(cfg.DeskW, cfg.DeskH);
            if (Gpu.NeedsBoost(cfg.GameW, cfg.GameH, cfg.NvBoost))
                Log.W("强化切换已启用（" + (cfg.NvBoost == 1 ? "手动强制" : "N 卡自动") + " · 引导 3000ms + 4 次重试 + 二次校验）");

            bool inGame = false;
            bool wasGameRunning = Proc.PidOf(cfg.GameProc) != 0;
            int strikes = 0;
            int extReapplyCount = 0;
            DateTime wantSince = DateTime.MinValue;
            DateTime settle = DateTime.MinValue, cool = DateTime.MinValue;
            DateTime lastProcProbe = DateTime.UtcNow;
            DateTime preSwitchGraceUntil = DateTime.MinValue;
            DateTime lastCcdCheck = DateTime.MinValue;

            while (!stop)
            {
                cfg = C;
                try
                {
                    DateTime now = DateTime.UtcNow;
                    bool want;
                    if (cfg.FocusMode != 0)
                    {
                        uint fgPid;
                        want = Proc.IsForegroundMatch(cfg.GameProc, out fgPid);
                        if (want)
                        {
                            wasGameRunning = true;
                            preSwitchGraceUntil = DateTime.MinValue;
                        }
                        else if (cfg.StretchFix != 0 && !inGame && (now - lastProcProbe).TotalMilliseconds >= 1500)
                        {
                            lastProcProbe = now;
                            bool aliveNow = Proc.PidOf(cfg.GameProc) != 0;
                            if (!wasGameRunning && aliveNow && now >= cool)
                            {
                                wasGameRunning = true;
                                LastAction = "游戏启动预切换";
                                Log.W("动作: 检测到游戏启动，提前切至拉伸模式");
                                if (EnterGame(cfg))
                                {
                                    inGame = true;
                                    InGameMode = true;
                                    strikes = 0;
                                    preSwitchGraceUntil = DateTime.UtcNow.AddSeconds(12);
                                    settle = DateTime.UtcNow.AddMilliseconds(Math.Max(1500, cfg.SettleMs));
                                    Fire();
                                    if (WaitMs(cfg.PollMs)) break;
                                    continue;
                                }
                            }
                            else if (!aliveNow)
                            {
                                wasGameRunning = false;
                            }
                        }
                        if (!want && inGame && preSwitchGraceUntil != DateTime.MinValue && now < preSwitchGraceUntil)
                        {
                            // 若启动期间进程提前退出，立即结束宽限期并还原桌面
                            if ((now - lastProcProbe).TotalMilliseconds >= 1500)
                            {
                                lastProcProbe = now;
                                if (Proc.PidOf(cfg.GameProc) == 0)
                                {
                                    preSwitchGraceUntil = DateTime.MinValue;
                                    wasGameRunning = false;
                                }
                            }
                            if (preSwitchGraceUntil != DateTime.MinValue) want = true;
                        }
                    }
                    else
                    {
                        want = Proc.PidOf(cfg.GameProc) != 0;
                    }

                    if (want != inGame)
                    {
                        if (wantSince == DateTime.MinValue) wantSince = now;
                        double elapsedMs = (now - wantSince).TotalMilliseconds;
                        if (elapsedMs >= cfg.FocusDebounceMs && now >= settle && now >= cool)
                        {
                            bool alive = want || Proc.PidOf(cfg.GameProc) != 0;
                            wasGameRunning = alive;
                            preSwitchGraceUntil = DateTime.MinValue;
                            LastAction = want ? (cfg.FocusMode != 0 ? "焦点回到游戏" : "游戏启动") : (alive ? "切出游戏" : "游戏退出");
                            Log.W("动作: " + LastAction);
                            bool ok = want ? EnterGame(cfg) : ExitGame(cfg);
                            if (stop) break;
                            if (ok) { inGame = want; InGameMode = want; strikes = 0; extReapplyCount = 0; }
                            else
                            {
                                strikes++;
                                Log.W("切换失败 " + strikes + "/" + (cfg.RetryCount + 1));
                                if (strikes > cfg.RetryCount)
                                {
                                    cool = DateTime.UtcNow.AddSeconds(cfg.CooldownSec);
                                    strikes = 0;
                                    Log.W("冷静 " + cfg.CooldownSec + " 秒");
                                }
                            }
                            wantSince = DateTime.MinValue;
                            settle = DateTime.UtcNow.AddMilliseconds(cfg.SettleMs);
                            Fire();
                        }
                    }
                    else
                    {
                        wantSince = DateTime.MinValue;
                    }

                    Mode target = hasActiveGameMode ? activeGameMode : new Mode { W = cfg.GameW, H = cfg.GameH, Hz = cfg.GameHz };
                    // 仅在仍处于游戏态(want==true)时校验外部改动，避免切出桌面瞬间误重切导致二次闪屏
                    if (inGame && want && DateTime.UtcNow >= settle)
                    {
                        if (!Disp.IsAt(target.W, target.H, target.Hz))
                        {
                            if (DateTime.UtcNow >= cool)
                            {
                                extReapplyCount++;
                                if (extReapplyCount <= 3)
                                {
                                    Log.W("模式被外部改动: " + Disp.CurrentText() + "，快速重新应用 (" + extReapplyCount + "/3)");
                                    ApplyGame(cfg, true);
                                    settle = DateTime.UtcNow.AddMilliseconds(Math.Max(1000, cfg.SettleMs));
                                    Fire();
                                }
                                else
                                {
                                    cool = DateTime.UtcNow.AddSeconds(cfg.CooldownSec);
                                    extReapplyCount = 0;
                                    Log.W("模式反复被游戏重置，暂停重切 " + cfg.CooldownSec + " 秒");
                                }
                            }
                        }
                        else
                        {
                            extReapplyCount = 0;
                            if (cfg.StretchFix != 0 && (DateTime.UtcNow - lastCcdCheck).TotalMilliseconds >= 2500)
                            {
                                lastCcdCheck = DateTime.UtcNow;
                                if (target.W != cfg.DeskW || target.H != cfg.DeskH)
                                {
                                    uint prevSc; bool scChanged; string ccdDiag;
                                    if (Disp.EnsureStretchedScaling(target.W, target.H, out prevSc, out scChanged, out ccdDiag) && scChanged)
                                    {
                                        if (!didChangeScaling) { savedDesktopScaling = prevSc; didChangeScaling = true; }
                                        Log.W("CCD 巡检修正: " + ccdDiag);
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) { Log.W("循环异常: " + ex.Message); }
                if (WaitMs(cfg.PollMs)) break;
            }
            InGameMode = false;
            Log.W("引擎停止");
        }

        void PostApplyStretchFix(Cfg cfg, Mode applied)
        {
            if (stop || cfg.StretchFix == 0) return;
            if (applied.W != cfg.DeskW || applied.H != cfg.DeskH)
            {
                uint prevSc; bool scChanged; string ccdDiag;
                if (Disp.EnsureStretchedScaling(applied.W, applied.H, out prevSc, out scChanged, out ccdDiag) && scChanged)
                {
                    if (!didChangeScaling) { savedDesktopScaling = prevSc; didChangeScaling = true; }
                    Log.W("CCD 缩放锁定: " + ccdDiag);
                }
            }
        }

        bool ApplyGame(Cfg cfg)
        {
            return ApplyGame(cfg, false);
        }

        bool ApplyGame(Cfg cfg, bool quickReapply)
        {
            if (stop) return false;
            bool stretch = cfg.StretchFix != 0;
            if (Disp.IsAt(cfg.GameW, cfg.GameH, cfg.GameHz))
            {
                activeGameMode = new Mode { W = cfg.GameW, H = cfg.GameH, Hz = cfg.GameHz };
                hasActiveGameMode = true;
                Log.W("当前已在目标游戏模式 " + Disp.CurrentText() + "，跳过重复切换");
                PostApplyStretchFix(cfg, activeGameMode);
                return true;
            }

            bool boost = Gpu.NeedsBoost(cfg.GameW, cfg.GameH, cfg.NvBoost);
            int wait = cfg.PrepareWaitMs;
            int verify = cfg.VerifyMs;
            int retries = cfg.RetryCount;
            if (boost)
            {
                if (wait < 3000) wait = 3000;
                if (verify < 1500) verify = 1500;
                if (retries < 3) retries = 3;
            }

            // 引导：先切一个驱动认得的模式，逼显示器重新锁信号（快速重切时跳过以减少黑屏闪动）
            if (!quickReapply && cfg.PrepareW > 0 && cfg.PrepareH > 0 && Disp.ExistsResolution(cfg.PrepareW, cfg.PrepareH))
            {
                if (stop) return false;
                int prepHz = cfg.PrepareHz > 0 ? cfg.PrepareHz : cfg.GameHz;
                Mode prepApplied; int prepRc;
                if (Disp.Apply(cfg.PrepareW, cfg.PrepareH, prepHz, stretch, false, out prepApplied, out prepRc))
                {
                    Log.W("引导 -> " + prepApplied.W + "x" + prepApplied.H + "@" + prepApplied.Hz + (boost ? "（N 卡强化 " + wait + "ms）" : ""));
                    if (WaitMs(wait)) return false;
                }
            }

            for (int i = 0; i <= retries; i++)
            {
                if (stop) return false;
                Mode applied;
                int rc;
                if (!Disp.Apply(cfg.GameW, cfg.GameH, cfg.GameHz, stretch, out applied, out rc))
                {
                    Log.W("无法应用游戏模式: " + Disp.DescribeErr(rc));
                    return false;
                }
                if (applied.Hz != cfg.GameHz)
                    Log.W("提示: 未找到 " + cfg.GameHz + "Hz，已回退到 " + applied.W + "x" + applied.H + "@" + applied.Hz);

                int checkWait = boost ? verify : Math.Min(verify, 180);
                if (WaitMs(checkWait)) return false;
                if (!Disp.IsAt(applied.W, applied.H, applied.Hz))
                {
                    if (!boost && verify > checkWait)
                    {
                        if (WaitMs(verify - checkWait)) return false;
                    }
                }
                if (!Disp.IsAt(applied.W, applied.H, applied.Hz))
                {
                    Log.W("校验未过 " + Disp.CurrentText() + "，重试 " + (i + 1));
                }
                else
                {
                    if (boost && !quickReapply)
                    {
                        if (WaitMs(1200)) return false;
                        if (!Disp.IsAt(applied.W, applied.H, applied.Hz))
                        {
                            Log.W("模式被回滚 " + Disp.CurrentText() + "，重试 " + (i + 1));
                            continue;
                        }
                    }
                    activeGameMode = applied;
                    hasActiveGameMode = true;
                    Log.W("已切到游戏模式 " + Disp.CurrentText() + (boost ? "（强化校验通过）" : ""));
                    PostApplyStretchFix(cfg, applied);
                    return true;
                }
                if (WaitMs(300 + i * 350)) return false;
            }

            if (boost)
                Log.W("N 卡非标准分辨率连续失败 —— 建议在 NVIDIA 控制面板为 " + cfg.GameW + "x" + cfg.GameH + " 创建自定义分辨率，或改用 1440x1080");
            return false;
        }

        bool EnterGame(Cfg cfg)
        {
            Mode cur;
            if (!Disp.Current(out cur)) return false;
            bool did = false;
            string id = Dev.FindMonitor(cfg.DeviceInstanceId);
            bool already = Dev.Problem(id) == 22;
            if (already && (cfg.DeviceMode == "toggle" || cfg.DeviceMode == "disable"))
                Log.W("监视器本来就是禁用状态，不再重复操作");
            if (!already && (cfg.DeviceMode == "toggle" || cfg.DeviceMode == "disable"))
            {
                if (Dev.Disable(id))
                {
                    did = true;
                    Log.W("已禁用监视器设备");
                    if (WaitMs(cfg.DeviceSettleMs))
                    {
                        Dev.Enable(id);
                        return false;
                    }
                }
            }
            if (ApplyGame(cfg)) return true;
            if (did)
            {
                Dev.Enable(id);
                Thread.Sleep(Math.Min(cfg.DeviceSettleMs, 800));
            }
            Mode rbApplied; int rbRc;
            Disp.Apply(cur.W, cur.H, cur.Hz, false, true, out rbApplied, out rbRc);
            return false;
        }

        bool ExitGame(Cfg cfg)
        {
            hasActiveGameMode = false;
            if (cfg.DeviceMode == "toggle")
            {
                string id = Dev.FindMonitor(cfg.DeviceInstanceId);
                if (id != null && Dev.Problem(id) == 22 && Dev.Enable(id))
                {
                    Log.W("已重新启用监视器设备");
                    if (WaitMs(cfg.DeviceSettleMs)) return false;
                }
            }
            Mode applied = new Mode { W = cfg.DeskW, H = cfg.DeskH, Hz = cfg.DeskHz };
            int rc = 0;
            for (int i = 0; i <= cfg.RetryCount; i++)
            {
                if (stop) return false;
                if (Disp.Apply(cfg.DeskW, cfg.DeskH, cfg.DeskHz, false, true, out applied, out rc)) break;
                if (WaitMs(500)) return false;
            }
            if (didChangeScaling)
            {
                Disp.RestoreScaling(savedDesktopScaling);
                didChangeScaling = false;
                savedDesktopScaling = 0;
            }
            Log.W("已恢复桌面 " + Disp.CurrentText() + (rc != 0 ? " (" + Disp.DescribeErr(rc) + ")" : ""));
            return Disp.IsAt(applied.W, applied.H, applied.Hz);
        }

        public bool RestoreNow()
        {
            return RestoreNow(true);
        }

        public bool RestoreNow(bool force)
        {
            bool wasInGame = InGameMode;
            hasActiveGameMode = false;
            InGameMode = false;
            Cfg cfg = C;
            if (cfg.DeviceMode == "toggle")
            {
                string id = Dev.FindMonitor(cfg.DeviceInstanceId, true);
                if (id != null && Dev.Problem(id) == 22 && Dev.Enable(id))
                    Log.W("已重新启用监视器设备");
            }
            if (!force && !wasInGame && Disp.IsAt(cfg.DeskW, cfg.DeskH, cfg.DeskHz))
            {
                if (didChangeScaling)
                {
                    Disp.RestoreScaling(savedDesktopScaling);
                    didChangeScaling = false;
                    savedDesktopScaling = 0;
                }
                Fire();
                return false;
            }
            if (force && Disp.IsAt(cfg.DeskW, cfg.DeskH, cfg.DeskHz))
            {
                if (didChangeScaling)
                {
                    Disp.RestoreScaling(savedDesktopScaling);
                    didChangeScaling = false;
                    savedDesktopScaling = 0;
                }
                Log.W("当前已是电脑模式 " + Disp.CurrentText() + "，无需切换");
                Fire();
                return false;
            }
            Mode applied;
            int rc;
            if (Disp.Apply(cfg.DeskW, cfg.DeskH, cfg.DeskHz, false, true, out applied, out rc))
            {
                if (didChangeScaling)
                {
                    Disp.RestoreScaling(savedDesktopScaling);
                    didChangeScaling = false;
                    savedDesktopScaling = 0;
                }
                Log.W((force ? "手动恢复 -> " : "已恢复桌面 -> ") + Disp.CurrentText());
            }
            else
                Log.W((force ? "手动恢复失败: " : "恢复桌面失败: ") + Disp.DescribeErr(rc));
            Fire();
            return rc == 0;
        }
    }
}
