using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using akathisia;

namespace akathisia.Tests
{
    // 确定性伪随机生成器 (SplitMix64)，确保任何失败反例可 100% 复现
    sealed class Rng
    {
        ulong s;
        public Rng(ulong seed) { s = seed; }
        public ulong NextU64()
        {
            ulong z = (s += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        public int Int(int min, int maxInclusive)
        {
            if (maxInclusive <= min) return min;
            ulong range = (ulong)((long)maxInclusive - (long)min + 1L);
            return (int)((long)min + (long)(NextU64() % range));
        }
        public bool Bool() { return (NextU64() & 1UL) != 0; }
        public double Double() { return (NextU64() >> 11) * (1.0 / (1UL << 53)); }
        public float Float(float lo, float hi) { return lo + (float)Double() * (hi - lo); }
        public T Pick<T>(T[] arr) { return arr[Int(0, arr.Length - 1)]; }
        public string Str(string alphabet, int minLen, int maxLen)
        {
            int n = Int(minLen, maxLen);
            char[] c = new char[n];
            for (int i = 0; i < n; i++) c[i] = alphabet[Int(0, alphabet.Length - 1)];
            return new string(c);
        }
    }

    // 确定性内存模拟器，用于对 Engine 状态机进行千次级随机属性测试（零触碰真实显示器）
    sealed class SimEnv : IEngineEnv
    {
        public long ClockMs = 10000;
        public Mode CurMode = new Mode { W = 1920, H = 1080, Hz = 220 };
        public bool GameRunning = false;
        public bool GameForeground = false;
        public uint MonitorProb = 0;
        public string MonitorId = @"DISPLAY\SIM0001\4&1234";
        public bool IsNvidia = false;
        public bool ApplyFail = false;
        public bool RevertAfterFirstCheck = false;
        public bool RevertImmediately = false;
        public uint CurrentScaling = 1; // 点对点
        public bool HasPrepareRes = true;
        public bool StopRequested = false;

        public int ApplyCount = 0;
        public int StretchApplyCount = 0;
        public int NonPersistApplyCount = 0;
        public int DisableMonCount = 0;
        public int EnableMonCount = 0;
        public int EnsureCcdCount = 0;
        public int RestoreCcdCount = 0;
        public int WaitTotalMs = 0;
        public List<string> Logs = new List<string>();
        int revertChecksRemaining = 0;

        public long NowMs() { return ClockMs; }
        public bool CurrentMode(out Mode m) { m = CurMode; return true; }
        public string CurrentText() { return CurMode.W + "x" + CurMode.H + "@" + CurMode.Hz; }
        public bool IsAt(int w, int h, int hz) { return CurMode.W == w && CurMode.H == h && CurMode.Hz == hz; }
        public bool ExistsResolution(int w, int h) { return HasPrepareRes; }

        public bool ApplyMode(int w, int h, int hz, bool stretch, bool persistRegistry, out Mode applied, out int rc)
        {
            ApplyCount++;
            if (stretch) StretchApplyCount++;
            if (!persistRegistry) NonPersistApplyCount++;
            applied = new Mode { W = w, H = h, Hz = hz };
            if (ApplyFail) { rc = -1; return false; }
            rc = 0;
            if (!RevertImmediately) CurMode = applied;
            if (RevertAfterFirstCheck && w == 1568) { revertChecksRemaining = 1; RevertAfterFirstCheck = false; }
            return true;
        }

        public void CaptureNativeTarget(int deskW, int deskH) { }
        public bool EnsureStretchedScaling(int gameW, int gameH, out uint prevSc, out bool changed, out string diag)
        {
            EnsureCcdCount++;
            prevSc = CurrentScaling;
            if (CurrentScaling != Disp.SCALING_STRETCHED)
            {
                CurrentScaling = Disp.SCALING_STRETCHED;
                changed = true;
                diag = "SIM->STRETCHED";
                return true;
            }
            changed = false;
            diag = "SIM(OK)";
            return true;
        }
        public bool RestoreScaling(uint targetScaling)
        {
            RestoreCcdCount++;
            CurrentScaling = targetScaling;
            return true;
        }
        public uint PidOf(string spec, bool forceRefresh) { return GameRunning ? 4242u : 0u; }
        public bool IsForegroundMatch(string spec, out uint fgPid)
        {
            fgPid = GameForeground ? 4242u : 0u;
            return GameForeground && GameRunning;
        }
        public string FindMonitor(string configured, bool forceRefresh) { return string.IsNullOrEmpty(configured) ? MonitorId : configured; }
        public uint MonitorProblem(string id) { return MonitorProb; }
        public bool DisableMonitor(string id) { DisableMonCount++; MonitorProb = 22; return true; }
        public bool EnableMonitor(string id) { EnableMonCount++; MonitorProb = 0; return true; }
        public bool NeedsBoost(int w, int h, int nv) { return Gpu.NeedsBoostFor(w, h, nv, IsNvidia); }
        public bool WaitMs(int ms)
        {
            if (StopRequested) return true;
            ClockMs += ms;
            WaitTotalMs += ms;
            if (revertChecksRemaining > 0 && ms >= 1000)
            {
                revertChecksRemaining--;
                CurMode = new Mode { W = 1920, H = 1080, Hz = 220 };
            }
            return StopRequested;
        }
        public void LogMsg(string msg) { Logs.Add(msg); }
    }

    static class PropertyRunner
    {
        static int passedProps = 0;
        static int failedProps = 0;
        static int totalTrials = 0;

        static void Check(string id, string desc, int trials, ulong seed, Action<Rng, int> prop)
        {
            Rng rng = new Rng(seed);
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                for (int i = 0; i < trials; i++)
                {
                    prop(rng, i);
                    totalTrials++;
                }
                sw.Stop();
                passedProps++;
                Console.WriteLine(string.Format("[PASS] {0,-8} ({1,4} trials, {2,4}ms)  {3}", id, trials, sw.ElapsedMilliseconds, desc));
            }
            catch (Exception ex)
            {
                sw.Stop();
                failedProps++;
                Console.WriteLine(string.Format("[FAIL] {0,-8} ({1,4}ms)  {2}", id, sw.ElapsedMilliseconds, desc));
                Console.WriteLine("       Counterexample: " + ex.Message);
            }
        }

        static void Assert(bool cond, string msg) { if (!cond) throw new Exception(msg); }

        static string RepoRoot;

        [STAThread]
        static int Main(string[] args)
        {
            RepoRoot = (args.Length > 0 && Directory.Exists(args[0])) ? args[0] : Directory.GetCurrentDirectory();
            Console.WriteLine("=== akathisia-v Automated Property-Based Bug Regression Suite ===");
            Console.WriteLine("RepoRoot: " + RepoRoot);

            // PROP-01: BUG-01 (v1.1) Combo2 越界与静默设置
            Check("PROP-01", "BUG-01(v1.1) Combo2 索引越界与 SetSilentIndex 零误触", 400, 101, delegate(Rng r, int i)
            {
                using (Combo2 cb = new Combo2())
                {
                    int fired = 0;
                    cb.Changed += delegate { fired++; };
                    int n = r.Int(0, 20);
                    string[] items = new string[n];
                    for (int k = 0; k < n; k++) items[k] = "M" + k;
                    cb.Items = items;
                    int idx = r.Int(-10, n + 10);
                    cb.SetSilentIndex(idx);
                    Assert(fired == 0, "SetSilentIndex fired Changed for idx=" + idx);
                    string txt = cb.SelectedText;
                    if (idx >= 0 && idx < n) Assert(txt == items[idx], "SelectedText mismatch");
                    else Assert(txt == "—", "Out-of-range SelectedText must be —, got " + txt);
                }
            });

            // PROP-02: BUG-02 (v1.2/v1.4) 监视器设备策略 (keep永不触碰 / toggle必然恢复) + fix-monitor.ps1 无硬编码
            Check("PROP-02", "BUG-02(v1.2/1.4) DeviceMode keep/toggle 监视器不变式与脚本无硬编码", 300, 102, delegate(Rng r, int i)
            {
                if (i == 0)
                {
                    string ps1 = File.ReadAllText(Path.Combine(RepoRoot, "fix-monitor.ps1"), Encoding.UTF8);
                    Assert(!ps1.Contains("SAC2453"), "fix-monitor.ps1 contains hardcoded device ID!");
                }
                // keep 策略：无论任何随机焦点/失败，绝不触碰设备
                SimEnv envKeep = new SimEnv { ApplyFail = r.Bool() };
                Cfg ck = new Cfg { DeviceMode = "keep", FocusDebounceMs = 100, SettleMs = 0, PrepareW = 0, StretchFix = r.Int(0, 1) };
                Engine ek = new Engine(ck, envKeep);
                Engine.LoopState stk = ek.InitState(ck);
                for (int step = 0; step < 12; step++)
                {
                    envKeep.GameRunning = r.Bool();
                    envKeep.GameForeground = envKeep.GameRunning && r.Bool();
                    envKeep.ClockMs += r.Int(200, 2000);
                    ek.StepOnce(ck, ref stk);
                }
                ek.RestoreNow(false);
                Assert(envKeep.DisableMonCount == 0 && envKeep.EnableMonCount == 0, "keep mode touched monitor!");

                // toggle 策略：进游戏禁用后，失败回滚或正常退出必然重新启用
                SimEnv envTog = new SimEnv { ApplyFail = r.Bool(), MonitorProb = 0 };
                Cfg ct = new Cfg { DeviceMode = "toggle", FocusDebounceMs = 100, SettleMs = 0, PrepareW = 0, DeviceSettleMs = 0, StretchFix = 0 };
                Engine et = new Engine(ct, envTog);
                Engine.LoopState stt = et.InitState(ct);
                envTog.GameRunning = true; envTog.GameForeground = true;
                et.StepOnce(ct, ref stt);
                envTog.ClockMs += 200;
                et.StepOnce(ct, ref stt);
                if (envTog.ApplyFail)
                {
                    Assert(envTog.MonitorProb == 0, "toggle failed EnterGame did not re-enable monitor!");
                }
                else
                {
                    Assert(envTog.MonitorProb == 22, "toggle EnterGame did not disable monitor!");
                    envTog.GameForeground = false;
                    et.StepOnce(ct, ref stt);
                    envTog.ClockMs += 200;
                    et.StepOnce(ct, ref stt);
                    Assert(envTog.MonitorProb == 0, "toggle ExitGame did not re-enable monitor!");
                }
            });

            // PROP-03: BUG-03 (v1.3) N 卡非标准分辨率强化真值表
            Check("PROP-03", "BUG-03(v1.3) Gpu.NeedsBoostFor 真值表与 1440x1080 白名单", 1000, 103, delegate(Rng r, int i)
            {
                int[] ws = { 640, 800, 1024, 1152, 1280, 1360, 1366, 1400, 1440, 1568, 1600, 1680, 1920, 2560, r.Int(320, 4096) };
                int[] hs = { 480, 600, 720, 768, 864, 900, 960, 1024, 1050, 1080, 1200, 1440, r.Int(240, 2160) };
                int w = r.Pick(ws), h = r.Pick(hs), nv = r.Int(0, 2);
                bool isNv = r.Bool();
                bool expected = (nv == 1) || (nv == 0 && isNv && !Gpu.Standard(w, h));
                Assert(Gpu.NeedsBoostFor(w, h, nv, isNv) == expected, string.Format("Mismatch for {0}x{1} nv={2} isNv={3}", w, h, nv, isNv));
                Assert(Gpu.Standard(1440, 1080), "1440x1080 must be standard");
                Assert(!Gpu.Standard(1568, 1080), "1568x1080 must be non-standard");
            });

            // PROP-04: BUG-04 (v1.4) Pill 呼吸透明度永不越界（含 NaN/Inf）+ 验证旧公式反例
            Check("PROP-04", "BUG-04(v1.4) Pill.CalcHaloAlpha 全浮点域 [0,255] + 旧公式反例证实", 2000, 104, delegate(Rng r, int i)
            {
                if (i == 0)
                {
                    int oldBad = (int)(65 * (0.45f + 0.55f * (float)Math.Sin(4.712389f)));
                    Assert(oldBad < 0, "Expected old v1.4 formula to go negative");
                }
                float p = (i == 1) ? float.NaN : (i == 2 ? float.PositiveInfinity : (i == 3 ? float.NegativeInfinity : r.Float(-1e6f, 1e6f)));
                bool br = r.Bool();
                int alpha = Pill.CalcHaloAlpha(p, br);
                Assert(alpha >= 0 && alpha <= 255, "alpha out of [0,255]: " + alpha + " for phase=" + p);
                Color c = Color.FromArgb(alpha, T.Ok);
                Assert(c.A == alpha, "Color alpha mismatch");
            });

            // PROP-05: BUG-05 (v1.4/v1.6) MainForm & SetupForm 全页面零重叠与渲染通过
            Check("PROP-05", "BUG-05(v1.4/1.6) MainForm & SetupForm 全页面控件零重叠与零崩溃渲染", 1, 105, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { StartGuard = 0, StretchFix = 1, GameW = 1568, GameH = 1080 };
                using (MainForm mf = new MainForm(c, false))
                {
                    mf.CreateControl();
                    AssertNoOverlap(mf.Pages, "MainForm");
                    using (Bitmap bmp = new Bitmap(mf.Width, mf.Height)) mf.DrawToBitmap(bmp, new Rectangle(0, 0, mf.Width, mf.Height));
                }
                using (SetupForm sf = new SetupForm(c, false))
                {
                    sf.CreateControl();
                    AssertNoOverlap(sf.Pages, "SetupForm");
                    using (Bitmap bmp = new Bitmap(sf.Width, sf.Height)) sf.DrawToBitmap(bmp, new Rectangle(0, 0, sf.Width, sf.Height));
                }
            });

            // PROP-06: BUG-06 (v1.4) Cfg.Sanitize 幂等性 + 全字段闭区间钳位 + INI 往返一致
            Check("PROP-06", "BUG-06(v1.4) Cfg.Sanitize 幂等/边界钳位与 INI 读写往返不变式", 400, 106, delegate(Rng r, int i)
            {
                Cfg c = new Cfg
                {
                    DeskW = r.Int(-5000, 50000), DeskH = r.Int(-5000, 50000), DeskHz = r.Int(-100, 3000),
                    GameW = r.Int(-5000, 50000), GameH = r.Int(-5000, 50000), GameHz = r.Int(-100, 3000),
                    PrepareW = r.Int(-500, 20000), PrepareH = r.Int(-500, 20000), PrepareHz = r.Int(-50, 2000),
                    PrepareWaitMs = r.Int(-1000, 30000), PollMs = r.Int(-100, 20000), VerifyMs = r.Int(-100, 20000),
                    RetryCount = r.Int(-5, 50), CooldownSec = r.Int(-10, 2000), DeviceSettleMs = r.Int(-100, 20000),
                    FocusMode = r.Int(-3, 5), FocusDebounceMs = r.Int(-100, 20000), SettleMs = r.Int(-100, 30000),
                    NvBoost = r.Int(-5, 10), StretchFix = r.Int(-3, 5), AutoStart = r.Int(-3, 5),
                    StartMinimized = r.Int(-3, 5), StartGuard = r.Int(-3, 5),
                    DeviceMode = r.Pick(new string[] { "keep", "toggle", "disable", "evil", "", "KEEP" }),
                    GameProc = r.Pick(new string[] { "", " , ; .exe ", "VALORANT.exe, cs2.EXE; apex", "gameA|gamea.exe" }),
                    DeviceInstanceId = r.Pick(new string[] { "", "  DISPLAY\\ABC\\1  ", "DEV\r\nINJECT=1" })
                };
                c.Sanitize();
                Assert(c.DeskW >= 320 && c.DeskW <= 16384 && c.DeskHz >= 24 && c.DeskHz <= 1000, "Desk out of range");
                Assert(c.GameW >= 320 && c.GameW <= 16384 && c.GameHz >= 24 && c.GameHz <= 1000, "Game out of range");
                Assert(c.DeviceMode == "keep" || c.DeviceMode == "toggle" || c.DeviceMode == "disable", "Bad DeviceMode: " + c.DeviceMode);
                Assert(!string.IsNullOrEmpty(c.GameProc), "Sanitize left empty GameProc!");
                Assert(!c.DeviceInstanceId.Contains("\n") && !c.DeviceInstanceId.Contains("\r"), "Newline in DeviceInstanceId!");

                if (i < 40) // 40 次真实临时文件 INI 序列化/反序列化往返校验
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "akathisia_prop_cfg_" + i + ".ini");
                    try
                    {
                        string err;
                        Assert(c.TrySaveToFile(tmp, out err), "TrySaveToFile failed: " + err);
                        Cfg loaded = Cfg.LoadFromFile(tmp);
                        Assert(loaded.DeskW == c.DeskW && loaded.DeskH == c.DeskH && loaded.DeskHz == c.DeskHz, "Desk roundtrip mismatch");
                        Assert(loaded.GameW == c.GameW && loaded.GameH == c.GameH && loaded.GameHz == c.GameHz, "Game roundtrip mismatch");
                        Assert(loaded.GameProc == c.GameProc && loaded.DeviceMode == c.DeviceMode && loaded.DeviceInstanceId == c.DeviceInstanceId, "String roundtrip mismatch");
                        Assert(loaded.StretchFix == c.StretchFix && loaded.NvBoost == c.NvBoost && loaded.FocusDebounceMs == c.FocusDebounceMs, "Flag roundtrip mismatch");
                    }
                    finally { try { File.Delete(tmp); } catch { } }
                }
            });

            // PROP-07: BUG-07 (v1.4) Engine.Stop 秒级可中断等待
            Check("PROP-07", "BUG-07(v1.4) Engine.Stop 中断长 PollMs 等待 (<200ms)", 5, 107, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { PollMs = r.Int(3000, 5000), FocusMode = 1, StretchFix = 0 };
                Engine e = new Engine(c);
                e.Start();
                Thread.Sleep(40);
                Stopwatch sw = Stopwatch.StartNew();
                e.Stop();
                sw.Stop();
                Assert(sw.ElapsedMilliseconds < 250, "Engine.Stop took too long: " + sw.ElapsedMilliseconds + "ms");
                Assert(!e.InGameMode, "InGameMode remained true after Stop");
            });

            // PROP-08: BUG-08 (v1.4) + BUG-21 (新发现) 多进程清洗幂等/去重/无.exe/空串回退
            Check("PROP-08", "BUG-08(v1.4)+BUG-21 SanitizeProcList 幂等去重与空串默认回退", 1000, 108, delegate(Rng r, int i)
            {
                string[] pool = { "VALORANT-Win64-Shipping", "valorant-win64-shipping.exe", "cs2.EXE", "CS2", "apex", "  ", ".exe", ",,", ";|" };
                int cnt = r.Int(0, 8);
                StringBuilder sb = new StringBuilder();
                string[] seps = { ",", ";", "|", " , ", " ; " };
                for (int k = 0; k < cnt; k++) { if (k > 0) sb.Append(r.Pick(seps)); sb.Append(r.Pick(pool)); }
                string raw = sb.ToString();
                string s1 = Cfg.SanitizeProcList(raw);
                string s2 = Cfg.SanitizeProcList(s1);
                Assert(s1 == s2, "Not idempotent: " + s1 + " vs " + s2);
                if (s1.Length > 0)
                {
                    string[] parts = s1.Split(',');
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int k = 0; k < parts.Length; k++)
                    {
                        Assert(!parts[k].EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "Still has .exe: " + parts[k]);
                        Assert(seen.Add(parts[k]), "Duplicate survived: " + parts[k]);
                    }
                }
                Cfg cfg = new Cfg { GameProc = raw };
                cfg.Sanitize();
                Assert(cfg.GameProc.Length > 0, "Cfg.Sanitize left empty GameProc for raw=[" + raw + "]");
                if (s1.Length == 0) Assert(cfg.GameProc == Cfg.DefaultGameProc, "Must fallback to DefaultGameProc");
            });

            // PROP-09: BUG-09 (v1.4) 日志轮转 + 反向块读取 Tail 与全量 ReadAllLines 逐行等价
            Check("PROP-09", "BUG-09(v1.4) 日志轮转与 Log.TailFromFile 反向块读等价性", 80, 109, delegate(Rng r, int i)
            {
                string p = Path.Combine(Path.GetTempPath(), "akathisia_prop_log_" + i + ".log");
                string old = p + ".old";
                try
                {
                    int lines = r.Int(0, 260);
                    StringBuilder sb = new StringBuilder();
                    bool crlf = r.Bool();
                    string eol = crlf ? "\r\n" : "\n";
                    for (int k = 0; k < lines; k++)
                        sb.Append("12:00:00.000  行").Append(k).Append(" ").Append(r.Str("abc123拉伸测试XYZ", 0, 50)).Append(eol);
                    File.WriteAllText(p, sb.ToString(), new UTF8Encoding(r.Bool()));

                    int n = r.Int(0, 120);
                    string actual = Log.TailFromFile(p, n);
                    string[] all = File.ReadAllLines(p, Encoding.UTF8);
                    int start = Math.Max(0, all.Length - n);
                    StringBuilder exp = new StringBuilder();
                    if (n > 0) for (int k = start; k < all.Length; k++) exp.AppendLine(all[k]);

                    string aNorm = actual.Replace("\r\n", "\n");
                    string eNorm = exp.ToString().Replace("\r\n", "\n");
                    Assert(aNorm == eNorm, string.Format("Tail mismatch (lines={0}, n={1}): actLen={2} expLen={3}", lines, n, aNorm.Length, eNorm.Length));

                    // 轮转测试
                    if (i < 15)
                    {
                        Log.WriteToFile(p, "ROTATE_TRIGGER_LINE", 64);
                        if (new FileInfo(p).Length > 64)
                        {
                            Log.WriteToFile(p, "AFTER_ROTATE_LINE", 64);
                            Assert(File.Exists(old), "Rotation did not create .old");
                            Assert(File.ReadAllText(p, Encoding.UTF8).Contains("AFTER_ROTATE_LINE"), "New file missing latest line");
                        }
                    }
                }
                finally { try { File.Delete(p); File.Delete(old); } catch { } }
            });

            // PROP-10 & PROP-16: BUG-10(v1.4) + BUG-16(v1.6) 反作弊安全红线与零 WinFit 审计
            Check("PROP-10", "BUG-10(v1.4)+BUG-16(v1.6) 源码+二进制 0 OpenProcess/SetWindowPos/钩子/网络", 1, 110, delegate(Rng r, int i)
            {
                string[] prodFiles = { "AssemblyInfo.cs", "Core.cs", "Theme.cs", "SetupForm.cs", "MainForm.cs", "Program.cs" };
                Regex forbidden = new Regex(@"\b(OpenProcess|ReadProcessMemory|WriteProcessMemory|VirtualAllocEx|CreateRemoteThread|SetWindowsHookEx|SendInput|keybd_event|mouse_event|HttpClient|WebClient|Socket|SetWindowPos|SetWindowLong|MoveWindow|ShowWindow|QueryFullProcessImageName|GetExitCodeProcess)\b");
                foreach (string f in prodFiles)
                {
                    string src = File.ReadAllText(Path.Combine(RepoRoot, f), Encoding.UTF8);
                    Match m = forbidden.Match(src);
                    Assert(!m.Success, "Forbidden API [" + m.Value + "] found in " + f);
                }
                string exe = Path.Combine(RepoRoot, "akathisia-v.exe");
                if (File.Exists(exe))
                {
                    Assembly asm = Assembly.LoadFrom(exe);
                    foreach (AssemblyName an in asm.GetReferencedAssemblies())
                    {
                        Assert(an.Name != "System.Net" && an.Name != "System.Net.Http" && an.Name != "System.Web", "Forbidden network assembly: " + an.Name);
                    }
                    foreach (Type t in asm.GetTypes())
                    {
                        foreach (MethodInfo mi in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
                        {
                            if ((mi.Attributes & MethodAttributes.PinvokeImpl) != 0)
                                Assert(!forbidden.IsMatch(mi.Name), "Forbidden P/Invoke in binary: " + mi.Name);
                        }
                    }
                }
            });

            // PROP-11 & PROP-13: BUG-11(v1.5) + BUG-13(v1.5) 启动最小化零闪窗 + 托盘隐藏零 UI 轮询与呼吸动画停转
            Check("PROP-11", "BUG-11+13(v1.5) 启动最小化零闪窗 & 托盘隐藏停转 UI/呼吸定时器", 1, 111, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { StartGuard = 0, StartMinimized = 1 };
                using (MainForm mf = new MainForm(c, true))
                {
                    mf.Show();
                    Assert(!mf.Visible, "startMin=true flashed Visible=true!");
                    Assert(!mf.ShowInTaskbar, "startMin=true showed in taskbar!");
                    Assert(!mf.PollTimerEnabled, "Poll timer running while hidden!");
                    Assert(!mf.RunPillTimerEnabled, "Pill breathing timer running while hidden!");
                    mf.TestShowMain();
                    Assert(mf.Visible && mf.PollTimerEnabled, "ShowMain did not start UI timer!");
                    mf.TestHideToTray();
                    Assert(!mf.Visible && !mf.PollTimerEnabled && !mf.RunPillTimerEnabled, "HideToTray left timers active!");
                }
            });

            // PROP-12: BUG-12 (v1.5) 智能推荐游戏分辨率不变式（不选桌面同分辨率、优先同刷新率）
            Check("PROP-12", "BUG-12(v1.5) Cfg.PickRecommendedGame 永不选桌面同分辨率且优先匹配刷新率", 1000, 112, delegate(Rng r, int i)
            {
                int[] ws = { 1024, 1152, 1280, 1440, 1568, 1920, 2048, 2560 };
                int[] hs = { 768, 864, 960, 1024, 1080, 1440 };
                int[] hzs = { 60, 120, 144, 165, 180, 220, 240 };
                Mode desk = new Mode { W = r.Pick(ws), H = r.Pick(hs), Hz = r.Pick(hzs) };
                int count = r.Int(0, 25);
                List<Mode> all = new List<Mode>();
                for (int k = 0; k < count; k++) all.Add(new Mode { W = r.Pick(ws), H = r.Pick(hs), Hz = r.Pick(hzs) });
                Mode picked; string reason;
                if (Cfg.PickRecommendedGame(all, desk, out picked, out reason))
                {
                    Assert(!(picked.W == desk.W && picked.H == desk.H), "Picked same resolution as desktop!");
                    bool inList = false;
                    bool sameResHasDeskHz = false;
                    for (int k = 0; k < all.Count; k++)
                    {
                        if (all[k].W == picked.W && all[k].H == picked.H && all[k].Hz == picked.Hz) inList = true;
                        if (all[k].W == picked.W && all[k].H == picked.H && all[k].Hz == desk.Hz) sameResHasDeskHz = true;
                    }
                    Assert(inList, "Picked mode not in input list!");
                    if (sameResHasDeskHz) Assert(picked.Hz == desk.Hz, "Failed to prefer matching desktop Hz!");
                }
            });

            // PROP-14: BUG-14(v1.5) + BUG-22(新发现) 精确时间防抖 + 单调时钟
            Check("PROP-14", "BUG-14(v1.5)+BUG-22 精确时间防抖与单调时钟不变式", 500, 114, delegate(Rng r, int i)
            {
                int deb = r.Int(100, 3000);
                Cfg c = new Cfg { FocusMode = 1, FocusDebounceMs = deb, SettleMs = 0, StretchFix = 0, PrepareW = 0 };
                SimEnv env = new SimEnv { GameRunning = true, GameForeground = false };
                Engine e = new Engine(c, env);
                Engine.LoopState st = e.InitState(c);

                env.GameForeground = true;
                e.StepOnce(c, ref st); // t=0: WantSinceMs recorded
                Assert(!st.InGame, "Switched prematurely at dt=0!");

                int partial = r.Int(1, deb - 1);
                env.ClockMs += partial;
                e.StepOnce(c, ref st);
                Assert(!st.InGame, "Switched prematurely at dt=" + partial + " < deb=" + deb);

                env.ClockMs += (deb - partial);
                e.StepOnce(c, ref st);
                Assert(st.InGame, "Failed to switch at exact dt=deb=" + deb);
            });

            // PROP-15: BUG-15 (v1.5) Disp.SelectBestMode 非 220Hz 刷新率回退与拉伸条目优先
            Check("PROP-15", "BUG-15(v1.5) Disp.SelectBestMode 精确刷新率/最高刷新率回退与拉伸优先", 1000, 115, delegate(Rng r, int i)
            {
                int n = r.Int(1, 20);
                Disp.DEVMODE[] raw = new Disp.DEVMODE[n];
                int[] hzs = { 60, 100, 120, 144, 165, 240 };
                for (int k = 0; k < n; k++)
                {
                    bool stFlag = r.Bool();
                    raw[k] = new Disp.DEVMODE
                    {
                        dmBitsPerPel = r.Bool() ? 32u : 16u,
                        dmPelsWidth = (uint)(r.Bool() ? 1568 : 1920),
                        dmPelsHeight = 1080u,
                        dmDisplayFrequency = (uint)r.Pick(hzs),
                        dmFields = stFlag ? Disp.DM_DISPLAYFIXEDOUTPUT : 0u,
                        dmDisplayFixedOutput = stFlag ? Disp.DMDFO_STRETCH : Disp.DMDFO_DEFAULT
                    };
                }
                int wantHz = r.Pick(new int[] { 60, 144, 220, 240 });
                bool prefStretch = r.Bool();
                Disp.DEVMODE chosen; bool exact;
                bool found = Disp.SelectBestMode(raw, 1568, 1080, wantHz, prefStretch, out chosen, out exact);
                bool any32 = false, anyExact = false, anyExactStretch = false;
                uint maxHz = 0;
                for (int k = 0; k < n; k++)
                {
                    if (raw[k].dmBitsPerPel == 32 && raw[k].dmPelsWidth == 1568 && raw[k].dmPelsHeight == 1080)
                    {
                        any32 = true;
                        if (raw[k].dmDisplayFrequency > maxHz) maxHz = raw[k].dmDisplayFrequency;
                        if ((int)raw[k].dmDisplayFrequency == wantHz)
                        {
                            anyExact = true;
                            if (raw[k].dmDisplayFixedOutput == Disp.DMDFO_STRETCH && (raw[k].dmFields & Disp.DM_DISPLAYFIXEDOUTPUT) != 0)
                                anyExactStretch = true;
                        }
                    }
                }
                Assert(found == any32, "found != any32");
                if (found)
                {
                    Assert(exact == anyExact, "exact flag wrong");
                    if (anyExact)
                    {
                        Assert((int)chosen.dmDisplayFrequency == wantHz, "Did not pick exact Hz");
                        if (prefStretch && anyExactStretch)
                            Assert(chosen.dmDisplayFixedOutput == Disp.DMDFO_STRETCH, "Did not prefer DMDFO_STRETCH");
                    }
                    else
                    {
                        Assert(chosen.dmDisplayFrequency == maxHz, "Fallback did not pick highest Hz");
                    }
                }
            });

            // PROP-17: BUG-17 (v1.6) CCD 结构体大小 + 零 SDC_ALLOW_CHANGES + 游戏启动预切换与进程早退还原
            Check("PROP-17", "BUG-17(v1.6) CCD ABI 字节精确 + 禁 SDC_ALLOW_CHANGES + 启动预切换/早退还原", 300, 117, delegate(Rng r, int i)
            {
                if (i == 0)
                {
                    Assert(Marshal.SizeOf(typeof(Disp).GetNestedType("DISPLAYCONFIG_PATH_INFO", BindingFlags.NonPublic)) == 72, "PATH_INFO != 72");
                    Assert(Marshal.SizeOf(typeof(Disp).GetNestedType("DISPLAYCONFIG_MODE_INFO", BindingFlags.NonPublic)) == 64, "MODE_INFO != 64");
                    Assert(Marshal.SizeOf(typeof(Disp.DEVMODE)) == 220, "DEVMODE != 220");
                    string coreSrc = File.ReadAllText(Path.Combine(RepoRoot, "Core.cs"), Encoding.UTF8);
                    Assert(!Regex.IsMatch(coreSrc, @"SetDisplayConfig\([^;]*SDC_ALLOW_CHANGES"), "SetDisplayConfig must NOT use SDC_ALLOW_CHANGES!");
                }
                Cfg c = new Cfg { FocusMode = 1, StretchFix = 1, FocusDebounceMs = 200, SettleMs = 500, PrepareW = 0 };
                SimEnv env = new SimEnv { GameRunning = false, GameForeground = false };
                Engine e = new Engine(c, env);
                Engine.LoopState st = e.InitState(c);

                // 游戏刚启动（尚未获得前台焦点）-> 1500ms 探测后必须预切换
                env.GameRunning = true;
                env.ClockMs += 1500;
                e.StepOnce(c, ref st);
                Assert(st.InGame && env.CurMode.W == c.GameW, "Launch pre-switch did not trigger!");
                Assert(env.StretchApplyCount >= 1, "Pre-switch did not apply stretch!");

                // 宽限期内进程依然存活但未前台 -> 必须保持游戏态
                int holdMs = r.Int(500, 5000);
                env.ClockMs += holdMs;
                e.StepOnce(c, ref st);
                Assert(st.InGame, "Lost game mode during splash grace while process alive!");

                // 进程提前退出 -> 1500ms 探测后必须立刻结束宽限期并还原桌面
                env.GameRunning = false;
                env.ClockMs += 1600;
                e.StepOnce(c, ref st); // ends grace, starts debounce
                env.ClockMs += c.FocusDebounceMs + c.SettleMs;
                e.StepOnce(c, ref st);
                Assert(!st.InGame && env.CurMode.W == c.DeskW, "Did not restore desktop on early process exit!");
            });

            // PROP-18: BUG-18 (v1.6) Alt+Tab 切出游戏瞬间绝不触发外部改动重切（零二次闪屏）
            Check("PROP-18", "BUG-18(v1.6) Alt+Tab 切出防抖期间绝不触发外部改动重切（零二次闪屏）", 1000, 118, delegate(Rng r, int i)
            {
                int deb = r.Int(200, 1200);
                Cfg c = new Cfg { FocusMode = 1, StretchFix = r.Int(0, 1), FocusDebounceMs = deb, SettleMs = 100, PrepareW = 0 };
                SimEnv env = new SimEnv { GameRunning = true, GameForeground = true };
                Engine e = new Engine(c, env);
                Engine.LoopState st = e.InitState(c);

                // 进入游戏态并过稳定期
                e.StepOnce(c, ref st);
                env.ClockMs += deb + 10;
                e.StepOnce(c, ref st);
                Assert(st.InGame, "Did not enter game");
                env.ClockMs += c.SettleMs + 200;
                int appliesBeforeAltTab = env.ApplyCount;

                // 玩家 Alt+Tab 切出，同时 D3D11 全屏游戏先把分辨率还回 1920x1080
                env.GameForeground = false;
                env.CurMode = new Mode { W = c.DeskW, H = c.DeskH, Hz = c.DeskHz };

                // 在防抖期内多次轮询，绝不能因为 CurMode!=GameMode 而重新切回 1568x1080！
                int elapsed = 0;
                while (elapsed < deb - 20)
                {
                    int dt = Math.Min(r.Int(10, 100), deb - 20 - elapsed);
                    env.ClockMs += dt;
                    elapsed += dt;
                    e.StepOnce(c, ref st);
                    Assert(env.ApplyCount == appliesBeforeAltTab,
                        "DOUBLE-FLASH BUG! Re-applied game mode during Alt+Tab debounce at elapsed=" + elapsed);
                }
            });

            // PROP-19: BUG-19 (v1.6) 关机/注销/任务管理器关闭绝不被托盘拦截
            Check("PROP-19", "BUG-19(v1.6) MainForm.ShouldHideOnClose 穷举全部 CloseReason 不拦截关机", 1, 119, delegate(Rng r, int i)
            {
                foreach (CloseReason reason in Enum.GetValues(typeof(CloseReason)))
                {
                    bool hideNotReal = MainForm.ShouldHideOnClose(false, reason);
                    bool hideReal = MainForm.ShouldHideOnClose(true, reason);
                    Assert(!hideReal, "realExit=true must never hide for " + reason);
                    if (reason == CloseReason.UserClosing) Assert(hideNotReal, "UserClosing must hide to tray");
                    else Assert(!hideNotReal, "Non-UserClosing (" + reason + ") must NOT be blocked by tray!");
                }
            });

            // PROP-20: BUG-20 (新发现) T.Mix 全浮点域（含 NaN/±Inf）安全不变式
            Check("PROP-20", "BUG-20(新发现) T.Mix 对 NaN/±Infinity/任意实数永不崩溃且满足端点条件", 2000, 120, delegate(Rng r, int i)
            {
                Color a = Color.FromArgb(r.Int(0, 255), r.Int(0, 255), r.Int(0, 255));
                Color b = Color.FromArgb(r.Int(0, 255), r.Int(0, 255), r.Int(0, 255));
                float t = (i == 0) ? float.NaN : (i == 1 ? float.NegativeInfinity : (i == 2 ? float.PositiveInfinity : r.Float(-50f, 50f)));
                Color m = T.Mix(a, b, t);
                if (float.IsNaN(t) || t <= 0f) Assert(m.ToArgb() == a.ToArgb(), "Expected a for t=" + t);
                else if (t >= 1f) Assert(m.ToArgb() == b.ToArgb(), "Expected b for t=" + t);
            });

            // PROP-21: BUG-23 (新发现) Proc.StripExeSuffix 无魔法串冲突
            Check("PROP-21", "BUG-23(新发现) Proc.StripExeSuffix 精确剥离 .exe 不误伤 (无).exe 等合法名", 500, 121, delegate(Rng r, int i)
            {
                Assert(Proc.StripExeSuffix("(无).exe") == "(无)", "(无).exe stripped incorrectly");
                Assert(Proc.StripExeSuffix("VALORANT-Win64-Shipping.EXE") == "VALORANT-Win64-Shipping", "Upper .EXE failed");
                string stem = r.Str("abcXYZ012_-()无测试", 1, 24);
                string ext = r.Pick(new string[] { ".exe", ".EXE", ".ExE", "" });
                string stripped = Proc.StripExeSuffix(stem + ext);
                if (!stem.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    Assert(stripped == stem, "Mismatch for " + stem + ext + " -> " + stripped);
            });

            // PROP-22: 外部改动反复重置熔断（最多 3 次即进冷静期，绝不无限闪屏）
            Check("PROP-22", "Engine 外部改动反复重置熔断（<=3 次后进入 CooldownSec 冷静期）", 200, 122, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { FocusMode = 1, FocusDebounceMs = 100, SettleMs = 200, CooldownSec = 60, PrepareW = 0, StretchFix = 0 };
                SimEnv env = new SimEnv { GameRunning = true, GameForeground = true };
                Engine e = new Engine(c, env);
                Engine.LoopState st = e.InitState(c);
                e.StepOnce(c, ref st);
                env.ClockMs += 150;
                e.StepOnce(c, ref st);
                Assert(st.InGame, "Failed initial enter");
                int baseApplies = env.ApplyCount;

                // 模拟游戏连续 10 次强行改回桌面分辨率
                for (int k = 0; k < 10; k++)
                {
                    env.CurMode = new Mode { W = c.DeskW, H = c.DeskH, Hz = c.DeskHz };
                    env.ClockMs += 1200;
                    e.StepOnce(c, ref st);
                }
                int reApplies = env.ApplyCount - baseApplies;
                Assert(reApplies == 3, "Expected exactly 3 external re-applies before cooldown, got " + reApplies);
            });

            // PROP-23: N 卡强化二次校验检测回滚 + Stop 后 RestoreNow 还原 CCD 缩放
            Check("PROP-23", "N 卡强化 1200ms 二次校验抓回滚 + 退出后 RestoreNow 还原 CCD 缩放", 100, 123, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { FocusMode = 1, FocusDebounceMs = 100, SettleMs = 0, PrepareW = 1280, PrepareH = 882, StretchFix = 1, NvBoost = 0 };
                SimEnv env = new SimEnv { IsNvidia = true, GameRunning = true, GameForeground = true, RevertAfterFirstCheck = true, CurrentScaling = 1 };
                Engine e = new Engine(c, env);
                Engine.LoopState st = e.InitState(c);
                e.StepOnce(c, ref st);
                env.ClockMs += 150;
                e.StepOnce(c, ref st);
                Assert(st.InGame && env.CurMode.W == c.GameW, "Boost retry did not recover from silent driver rollback!");
                Assert(env.CurrentScaling == Disp.SCALING_STRETCHED, "CCD scaling not set to STRETCHED");
                Assert(env.NonPersistApplyCount >= 1, "Prepare mode should use persistRegistry=false");

                // 模拟退出：先 Stop()（清 InGameMode），再 RestoreNow(false) -> 必须还原桌面与 CCD 缩放
                e.Stop();
                e.RestoreNow(false);
                Assert(env.CurMode.W == c.DeskW && env.CurMode.H == c.DeskH, "RestoreNow(false) did not restore desktop!");
                Assert(env.CurrentScaling == 1, "RestoreNow(false) did not restore saved desktop CCD scaling!");
            });

            // PROP-24: Core 原子 INI 保存并发/覆盖安全 + Log 轮转/并发读 + DeviceMode 大小写规范化
            Check("PROP-24", "Core 原子 INI 覆盖/并发保存 + Log 追踪轮转/FileShare.ReadWrite + DeviceMode", 12, 124, delegate(Rng r, int i)
            {
                // DeviceMode mixed-case normalization
                Cfg dmCfg = new Cfg { DeviceMode = "  TOGGLE  " };
                dmCfg.Sanitize();
                Assert(dmCfg.DeviceMode == "toggle", "Expected TOGGLE -> toggle, got " + dmCfg.DeviceMode);
                dmCfg.DeviceMode = "DiSaBlE";
                dmCfg.Sanitize();
                Assert(dmCfg.DeviceMode == "disable", "Expected DiSaBlE -> disable, got " + dmCfg.DeviceMode);

                // Atomic INI overwrite + concurrent saves
                string dir = Path.Combine(Path.GetTempPath(), "akathisia_prop24_" + i);
                string ini = Path.Combine(dir, "sub", "cfg.ini");
                try
                {
                    // Sequential atomic overwrites must always succeed
                    for (int k = 0; k < 5; k++)
                    {
                        Cfg seq = new Cfg { DeskW = 1920, DeskH = 1080, DeskHz = 60 + k * 30, GameW = 1440, GameH = 1080, GameHz = 60 + k * 30 };
                        string err;
                        Assert(seq.TrySaveToFile(ini, out err), "Sequential TrySaveToFile failed: " + err);
                    }
                    // Concurrent saves to the EXACT SAME INI path must all succeed under saveLock + retry
                    int threads = 4;
                    int errors = 0;
                    ManualResetEvent go = new ManualResetEvent(false);
                    Thread[] ts = new Thread[threads];
                    for (int t = 0; t < threads; t++)
                    {
                        int tid = t;
                        ts[t] = new Thread((ThreadStart)delegate
                        {
                            go.WaitOne();
                            for (int k = 0; k < 20; k++)
                            {
                                Cfg c = new Cfg
                                {
                                    DeskW = 1920, DeskH = 1080, DeskHz = 120 + tid * 10 + (k % 10),
                                    GameW = 1440, GameH = 1080, GameHz = 120 + tid * 10 + (k % 10)
                                };
                                string err;
                                if (!c.TrySaveToFile(ini, out err)) Interlocked.Increment(ref errors);
                            }
                        });
                        ts[t].Start();
                    }
                    go.Set();
                    for (int t = 0; t < threads; t++) ts[t].Join();
                    Assert(errors == 0, "Same-path concurrent TrySaveToFile errors=" + errors);
                    Assert(File.Exists(ini), "INI file missing after concurrent saves");
                    Cfg loaded = Cfg.LoadFromFile(ini);
                    Assert(loaded.DeskW == 1920 && loaded.GameW == 1440, "Corrupted INI after concurrent same-path saves");

                    // Unicode >= U+8000 raw exe matching (MUST-FIX-2)
                    if (i == 0)
                    {
                        MethodInfo rawMatch = typeof(Proc).GetMethod("RawExeMatchesTargets", BindingFlags.Static | BindingFlags.NonPublic);
                        FieldInfo peSizeF = typeof(Proc).GetField("PeSize", BindingFlags.Static | BindingFlags.NonPublic);
                        FieldInfo peExeOffF = typeof(Proc).GetField("PeExeOffset", BindingFlags.Static | BindingFlags.NonPublic);
                        Assert(rawMatch != null && peSizeF != null && peExeOffF != null, "Proc raw match internals not found");
                        int peSize = (int)(uint)peSizeF.GetValue(null);
                        int peExeOff = (int)peExeOffF.GetValue(null);
                        IntPtr buf = Marshal.AllocHGlobal(peSize);
                        try
                        {
                            string[] names = { "英雄.exe", "无畏契约.exe", "VALORANT-Win64-Shipping.EXE", "英熊.exe" };
                            string[][] targets = { new string[] { "英雄" }, new string[] { "无畏契约" }, new string[] { "valorant-win64-shipping" }, new string[] { "英雄" } };
                            bool[] expected = { true, true, true, false };
                            for (int nc = 0; nc < names.Length; nc++)
                            {
                                byte[] z = new byte[peSize];
                                Marshal.Copy(z, 0, buf, peSize);
                                byte[] uni = Encoding.Unicode.GetBytes(names[nc] + "\0");
                                Marshal.Copy(uni, 0, new IntPtr(buf.ToInt64() + peExeOff), uni.Length);
                                bool got = (bool)rawMatch.Invoke(null, new object[] { buf, targets[nc] });
                                Assert(got == expected[nc], "RawExeMatchesTargets failed for " + names[nc] + " got=" + got);
                            }
                        }
                        finally { Marshal.FreeHGlobal(buf); }
                    }

                    // Log tracked-size rotation + concurrent FileShare.ReadWrite tailing
                    string logPath = Path.Combine(dir, "test.log");
                    string oldPath = logPath + ".old";
                    for (int k = 0; k < 40; k++)
                    {
                        Log.WriteToFile(logPath, "12:00:00.000  line=" + k + " payload_0123456789abcdef", 256);
                        if ((k & 3) == 0)
                        {
                            string tail = Log.TailFromFile(logPath, 5);
                            Assert(tail.Length > 0, "TailFromFile empty during active writes");
                        }
                    }
                    Assert(File.Exists(oldPath), "Log rotation did not produce .old file");
                    Assert(File.Exists(logPath), "Active log missing after rotation");
                }
                finally
                {
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                }
            });

            // PROP-25: Core Engine 快速 Start/Stop/Restart 生命周期安全 + Gpu/Disp/Proc 缓存一致性
            Check("PROP-25", "Core Engine 并发 Start/Stop/Restart 安全 + Gpu/Disp/Proc 缓存不变式", 20, 125, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { PollMs = 500, FocusMode = 1, StretchFix = 0 };
                Engine e = new Engine(c);
                if (i == 0)
                {
                    int lifeErrs = 0;
                    ManualResetEvent goLife = new ManualResetEvent(false);
                    Thread[] lt = new Thread[4];
                    for (int t = 0; t < lt.Length; t++)
                    {
                        int tid = t;
                        lt[t] = new Thread((ThreadStart)delegate
                        {
                            goLife.WaitOne();
                            try
                            {
                                for (int k = 0; k < 6; k++)
                                {
                                    if ((tid + k) % 3 == 0) e.Start();
                                    else if ((tid + k) % 3 == 1) e.Restart();
                                    else e.Stop();
                                }
                            }
                            catch { Interlocked.Increment(ref lifeErrs); }
                        });
                        lt[t].Start();
                    }
                    goLife.Set();
                    for (int t = 0; t < lt.Length; t++) lt[t].Join();
                    Assert(lifeErrs == 0, "Concurrent Engine lifecycle threw exceptions: " + lifeErrs);
                    e.Stop();
                }
                else
                {
                    for (int k = 0; k < 3; k++)
                    {
                        e.Start();
                        if (k % 2 == 0) e.Restart();
                        e.Stop();
                    }
                }
                Assert(!e.InGameMode, "InGameMode remained true after rapid Restart/Stop");

                // Gpu cached consistency
                bool isNv = Gpu.IsNvidia();
                string vendor = Gpu.Vendor();
                if (isNv) Assert(vendor == "NVIDIA", "Vendor mismatch for NVIDIA GPU: " + vendor);
                Assert(Gpu.NeedsBoost(1568, 1080, 1), "Force boost must return true");
                Assert(!Gpu.NeedsBoost(1568, 1080, 2), "Force off must return false");
                Assert(Gpu.NeedsBoost(1568, 1080, 0) == (isNv && !Gpu.Standard(1568, 1080)), "Auto boost mismatch");

                // Disp Current / IsAt consistency
                Mode cur;
                if (Disp.Current(out cur))
                {
                    Assert(Disp.IsAt(cur.W, cur.H, cur.Hz), "Disp.IsAt disagrees with Disp.Current");
                    Assert(!Disp.IsAt(cur.W + 1, cur.H, cur.Hz), "Disp.IsAt matched wrong width");
                }

                // Proc cache + empty spec safety
                Assert(Proc.PidOf("") == 0, "Empty spec must return pid 0");
                uint fp;
                Assert(!Proc.IsForegroundMatch("", out fp), "Empty spec must not match foreground");
            });

            // PROP-26: Theme T.Round 零/负/极小矩形安全 + T.Mix RGB 钳位 + Combo2 空/null 项与键盘导航
            Check("PROP-26", "Theme T.Round 退化矩形安全 + T.Mix RGB 钳位 + Combo2 空/null 与键盘导航", 200, 126, delegate(Rng r, int i)
            {
                int rw = r.Int(-10, 40), rh = r.Int(-10, 40), rad = r.Int(-5, 30);
                using (System.Drawing.Drawing2D.GraphicsPath gp = T.Round(new Rectangle(0, 0, rw, rh), rad))
                {
                    Assert(gp != null, "T.Round returned null");
                }

                Color ca = Color.FromArgb(r.Int(0, 255), r.Int(0, 255), r.Int(0, 255));
                Color cb = Color.FromArgb(r.Int(0, 255), r.Int(0, 255), r.Int(0, 255));
                Color mx = T.Mix(ca, cb, r.Float(-1f, 2f));
                Assert(mx.R >= 0 && mx.R <= 255 && mx.G >= 0 && mx.G <= 255 && mx.B >= 0 && mx.B <= 255, "T.Mix out of RGB range");

                if (i < 10)
                {
                    using (Combo2 cb2 = new Combo2())
                    {
                        cb2.Items = null;
                        Assert(cb2.SelectedText == "—", "Null items should show —");
                        cb2.Items = new string[0];
                        Assert(cb2.SelectedText == "—", "Empty items should show —");

                        MethodInfo onKeyDown = typeof(Combo2).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
                        Assert(onKeyDown != null, "Combo2.OnKeyDown not found");
                        // Must not throw on empty items
                        onKeyDown.Invoke(cb2, new object[] { new KeyEventArgs(Keys.Down) });
                        onKeyDown.Invoke(cb2, new object[] { new KeyEventArgs(Keys.Up) });
                        onKeyDown.Invoke(cb2, new object[] { new KeyEventArgs(Keys.Enter) });
                        onKeyDown.Invoke(cb2, new object[] { new KeyEventArgs(Keys.Escape) });

                        cb2.Items = new string[] { "A", "B", "C" };
                        cb2.SetSilentIndex(0);
                        onKeyDown.Invoke(cb2, new object[] { new KeyEventArgs(Keys.Down) });
                        Assert(cb2.SelectedIndex == 1, "Combo2 Down did not advance index");
                        onKeyDown.Invoke(cb2, new object[] { new KeyEventArgs(Keys.Up) });
                        Assert(cb2.SelectedIndex == 0, "Combo2 Up did not decrement index");
                    }
                }
            });

            // PROP-27: Theme LogBox MaxLines=2000 裁剪 + Toggle2/Pill/Toast 隐藏时停转定时器
            Check("PROP-27", "Theme LogBox MaxLines 裁剪一致性 + Toggle2/Pill/Toast 隐藏停转定时器", 1, 127, delegate(Rng r, int i)
            {
                using (LogBox lb = new LogBox())
                {
                    lb.Size = new Size(220, 200);
                    lb.CreateControl();
                    lb.BeginBatch();
                    for (int k = 0; k < 2005; k++)
                        lb.Append("12:00:00", "Line #" + k.ToString("0000") + " 这是一段很长会换行的中文日志内容", T.Text);
                    lb.EndBatch();
                    FieldInfo lcF = typeof(LogBox).GetField("lineCount", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(lcF != null, "LogBox.lineCount field not found");
                    int tracked = (int)lcF.GetValue(lb);
                    string full = lb.Box.Text;
                    int actualLogical = 0;
                    for (int ci = 0; ci < full.Length; ci++) if (full[ci] == '\n') actualLogical++;
                    Assert(tracked == 1505, "Expected tracked lineCount=1505 after trim, got " + tracked);
                    Assert(actualLogical == 1505, "Expected actual logical lines=1505 after trim, got " + actualLogical);
                    Assert(full.StartsWith("12:00:00  Line #0500"), "LogBox trim cut mid-line! start=[" + full.Substring(0, Math.Min(40, full.Length)) + "]");
                    Assert(full.Contains("Line #2004"), "LogBox trim lost newest line!");
                }

                // Pill breathing timer stops when hidden
                using (Form host = new Form())
                using (Pill pill = new Pill("状态", 120))
                {
                    host.ShowInTaskbar = false;
                    host.Opacity = 0;
                    host.Controls.Add(pill);
                    host.Show();
                    pill.Set("运行中", T.Ok, true);
                    pill.SetActive(true);
                    Assert(pill.TimerEnabled, "Pill breathing timer should run when visible+active");
                    pill.Visible = false;
                    Assert(!pill.TimerEnabled, "Pill breathing timer stayed on when hidden!");
                }

                // Toggle2 animation timer stops when hidden
                using (Toggle2 tg = new Toggle2())
                {
                    tg.CreateControl();
                    tg.Visible = false;
                    tg.On = true;
                    FieldInfo anField = typeof(Toggle2).GetField("an", BindingFlags.Instance | BindingFlags.NonPublic);
                    System.Windows.Forms.Timer anTimer = (System.Windows.Forms.Timer)anField.GetValue(tg);
                    Assert(anTimer == null || !anTimer.Enabled, "Toggle2 timer ran while hidden!");
                }

                // Toast timer stops when hidden
                using (Toast toast = new Toast())
                {
                    toast.CreateControl();
                    toast.Pop("hello");
                    FieldInfo tmField = typeof(Toast).GetField("tm", BindingFlags.Instance | BindingFlags.NonPublic);
                    System.Windows.Forms.Timer tmTimer = (System.Windows.Forms.Timer)tmField.GetValue(toast);
                    toast.Visible = false;
                    Assert(tmTimer == null || !tmTimer.Enabled, "Toast timer ran after Visible=false!");
                }
            });

            // PROP-28: Forms MainForm & SetupForm Clean Dispose 真实退订 + 托盘提示 <=63 字符上限
            Check("PROP-28", "Forms MainForm/SetupForm Dispose 真实退订与资源释放 + 托盘提示 <=63 字符", 1, 128, delegate(Rng r, int i)
            {
                FieldInfo logLineField = typeof(Log).GetField("Line", BindingFlags.Static | BindingFlags.NonPublic);
                Delegate beforeLog = logLineField == null ? null : (Delegate)logLineField.GetValue(null);
                int beforeCount = beforeLog == null ? 0 : beforeLog.GetInvocationList().Length;

                Cfg c = new Cfg { StartGuard = 0, DeskW = 1920, DeskH = 1080, GameW = 1568, GameH = 1080 };
                MainForm mf = new MainForm(c, true);
                FieldInfo ef = typeof(MainForm).GetField("E", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo trayF = typeof(MainForm).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo engChangedF = typeof(Engine).GetField("Changed", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(ef != null && trayF != null && engChangedF != null, "Expected MainForm/Engine fields missing");
                Engine eng = null;
                try
                {
                    mf.CreateControl();
                    eng = (Engine)ef.GetValue(mf);
                    Delegate midLog = logLineField == null ? null : (Delegate)logLineField.GetValue(null);
                    int midCount = midLog == null ? 0 : midLog.GetInvocationList().Length;
                    Assert(midCount == beforeCount + 1, "MainForm did not subscribe to Log.Line (mid=" + midCount + " before=" + beforeCount + ")");

                    MethodInfo buildTip = typeof(MainForm).GetMethod("BuildTrayTooltip", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(buildTip != null, "MainForm.BuildTrayTooltip not found");
                    Cfg big = new Cfg { DeskW = 16384, DeskH = 16384, GameW = 16384, GameH = 16384 };
                    FieldInfo cf = typeof(MainForm).GetField("C", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(cf != null, "MainForm.C field not found");
                    cf.SetValue(mf, big);
                    string t1 = (string)buildTip.Invoke(mf, new object[] { false, true });
                    string t2 = (string)buildTip.Invoke(mf, new object[] { false, false });
                    string t3 = (string)buildTip.Invoke(mf, new object[] { true, false });
                    Assert(t1.Length <= 63 && t2.Length <= 63 && t3.Length <= 63, "Tray tooltip exceeded 63 chars!");
                    Assert(t1.Contains("16384") && t3.Contains("已停止"), "Tray tooltip content mismatch");
                }
                finally
                {
                    mf.Dispose();
                }

                Delegate afterLog = logLineField == null ? null : (Delegate)logLineField.GetValue(null);
                int afterCount = afterLog == null ? 0 : afterLog.GetInvocationList().Length;
                Assert(afterCount == beforeCount, "Log.Line leaked subscriber after MainForm.Dispose()! after=" + afterCount + " before=" + beforeCount);

                if (eng != null)
                {
                    Delegate afterEng = (Delegate)engChangedF.GetValue(eng);
                    int afterEngCount = afterEng == null ? 0 : afterEng.GetInvocationList().Length;
                    Assert(afterEngCount == 0, "Engine.Changed leaked subscriber after MainForm.Dispose()! count=" + afterEngCount);
                }
                NotifyIcon trayAfter = (NotifyIcon)trayF.GetValue(mf);
                Assert(trayAfter == null || !trayAfter.Visible, "Tray icon remained visible after MainForm.Dispose()!");
                Assert(!mf.PollTimerEnabled, "Poll timer remained enabled after MainForm.Dispose()!");

                // SetupForm clean Dispose()
                SetupForm sf = new SetupForm(c, false);
                sf.CreateControl();
                FieldInfo slideF = typeof(SetupForm).GetField("slide", BindingFlags.Instance | BindingFlags.NonPublic);
                sf.Dispose();
                if (slideF != null)
                {
                    System.Windows.Forms.Timer st = slideF.GetValue(sf) as System.Windows.Forms.Timer;
                    Assert(st == null || !st.Enabled, "SetupForm slide timer stayed enabled after Dispose()!");
                }
            });

            // PROP-29: Forms 键盘快捷键 (MainForm Ctrl+1..4 / SetupForm Esc)
            Check("PROP-29", "Forms MainForm Ctrl+1..4 切页与 SetupForm Esc 快捷键", 1, 129, delegate(Rng r, int i)
            {
                Cfg c = new Cfg { StartGuard = 0 };
                using (MainForm mf = new MainForm(c, false))
                {
                    mf.CreateControl();
                    MethodInfo pck = typeof(MainForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(pck != null, "MainForm.ProcessCmdKey not found");
                    FieldInfo tabsF = typeof(MainForm).GetField("tabs", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(tabsF != null, "MainForm.tabs field not found");
                    TabBar tb = (TabBar)tabsF.GetValue(mf);
                    Message msg = new Message();
                    object[] argsArr = new object[] { msg, Keys.Control | Keys.D2 };
                    Assert((bool)pck.Invoke(mf, argsArr) && tb.SelectedIndex == 1, "MainForm Ctrl+2 did not switch to page 1");
                    argsArr = new object[] { msg, Keys.Control | Keys.D4 };
                    Assert((bool)pck.Invoke(mf, argsArr) && tb.SelectedIndex == 3, "MainForm Ctrl+4 did not switch to page 3");
                    argsArr = new object[] { msg, Keys.Control | Keys.D1 };
                    Assert((bool)pck.Invoke(mf, argsArr) && tb.SelectedIndex == 0, "MainForm Ctrl+1 did not switch to page 0");
                }
                using (SetupForm sf = new SetupForm(c, false))
                {
                    sf.CreateControl();
                    MethodInfo pck = typeof(SetupForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert(pck != null, "SetupForm.ProcessCmdKey not found");
                    Message msg = new Message();
                    object[] argsArr = new object[] { msg, Keys.Escape };
                    Assert((bool)pck.Invoke(sf, argsArr), "SetupForm did not handle Escape");
                }
            });

            Console.WriteLine(string.Format("=== SUMMARY: {0} passed, {1} failed, {2} total property trials ===", passedProps, failedProps, totalTrials));
            return failedProps == 0 ? 0 : 1;
        }

        static void AssertNoOverlap(Panel[] pages, string formName)
        {
            for (int pi = 0; pi < pages.Length; pi++)
                CheckContainerOverlap(pages[pi], formName + ".Page" + pi);
        }

        static void CheckContainerOverlap(Control parent, string path)
        {
            List<Control> children = new List<Control>();
            foreach (Control c in parent.Controls)
            {
                if (!c.Visible || c.Width <= 0 || c.Height <= 0) continue;
                children.Add(c);
                CheckContainerOverlap(c, path + "/" + c.GetType().Name);
            }
            for (int i = 0; i < children.Count; i++)
            {
                Rectangle a = children[i].Bounds;
                for (int j = i + 1; j < children.Count; j++)
                {
                    Rectangle b = children[j].Bounds;
                    Rectangle inter = Rectangle.Intersect(a, b);
                    if (inter.Width > 0 && inter.Height > 0)
                        throw new Exception(string.Format("Overlap in {0}: {1}({2}) vs {3}({4}) inter={5}",
                            path, children[i].GetType().Name, a, children[j].GetType().Name, b, inter));
                }
            }
        }
    }
}
