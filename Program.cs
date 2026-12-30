using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace akathisia
{
    static class Program
    {
        [DllImport("kernel32.dll")]
        static extern bool AttachConsole(int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

        public static int ActivateMsgId = 0;

        static bool Has(string[] a, string k)
        {
            if (a == null) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != null && string.Equals(a[i], k, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void Say(string s)
        {
            Log.W(s);
            try { Console.WriteLine(s); } catch { }
        }

        static void PrintLine(string s)
        {
            try { Console.WriteLine(s); } catch { }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args == null) args = new string[0];
            ActivateMsgId = RegisterWindowMessage("akathisia_v_activate_v1");
            bool argMin = Has(args, "--minimized");
            bool hasTabArg = false;
            for (int ai = 0; ai < args.Length; ai++)
            {
                if (args[ai] != null && args[ai].StartsWith("--tab=", StringComparison.OrdinalIgnoreCase))
                {
                    int tn;
                    if (int.TryParse(args[ai].Substring(6), out tn) && tn >= 0 && tn < 4)
                    {
                        MainForm.StartTab = tn;
                        hasTabArg = true;
                    }
                }
            }

            if (Has(args, "--help") || Has(args, "-h"))
            {
                try { AttachConsole(-1); } catch { }
                PrintLine(AppMeta.Name + " " + AppMeta.Ver + " (" + AppMeta.BuildDate + ")");
                PrintLine("用法: akathisia-v.exe [选项]");
                PrintLine("  --minimized   启动后直接收进托盘");
                PrintLine("  --tab=<0-3>   打开指定页面 (0控制台 1分辨率 2行为 3启动)");
                PrintLine("  --status      查看当前分辨率、进程与监视器状态");
                PrintLine("  --fg          查看当前前台窗口与判定结果");
                PrintLine("  --set-desk    立即切回配置的电脑分辨率");
                PrintLine("  --set-game    立即切到配置的游戏分辨率");
                PrintLine("  --autosetup   仅生成默认配置文件并退出");
                PrintLine("  --version     显示版本号");
                return 0;
            }

            if (Has(args, "--version") || Has(args, "-v"))
            {
                try { AttachConsole(-1); } catch { }
                PrintLine(AppMeta.Name + " " + AppMeta.Ver + " (" + AppMeta.BuildDate + ")");
                return 0;
            }

            if (Has(args, "--set-desk") || Has(args, "--set-game") || Has(args, "--status") || Has(args, "--fg") || Has(args, "--autosetup"))
            {
                try { AttachConsole(-1); } catch { }
                Cfg cr = Cfg.Load();
                if (Has(args, "--autosetup"))
                {
                    string err;
                    bool saved = cr.TrySave(out err);
                    Say(saved
                        ? "配置已写入 " + Cfg.IniPath + " (电脑 " + cr.DeskW + "x" + cr.DeskH + "@" + cr.DeskHz + " | 游戏 " + cr.GameW + "x" + cr.GameH + "@" + cr.GameHz + ")"
                        : "配置写入失败: " + err);
                    return saved ? 0 : 1;
                }
                if (Has(args, "--set-desk"))
                {
                    Mode m; int rc;
                    bool ok = Disp.Apply(cr.DeskW, cr.DeskH, cr.DeskHz, false, true, out m, out rc);
                    Say(ok ? "已切到电脑 " + Disp.CurrentText() : "切换失败: " + Disp.DescribeErr(rc));
                    return ok ? 0 : 1;
                }
                if (Has(args, "--set-game"))
                {
                    Mode m; int rc;
                    if (cr.StretchFix != 0) Disp.CaptureNativeTarget(cr.DeskW, cr.DeskH);
                    bool ok = Disp.Apply(cr.GameW, cr.GameH, cr.GameHz, cr.StretchFix != 0, out m, out rc);
                    if (ok && cr.StretchFix != 0 && (m.W != cr.DeskW || m.H != cr.DeskH))
                    {
                        uint prevSc; bool scChanged; string diag;
                        if (Disp.EnsureStretchedScaling(m.W, m.H, out prevSc, out scChanged, out diag) && scChanged)
                            Say("CCD 缩放锁定: " + diag);
                    }
                    Say(ok ? "已切到游戏 " + Disp.CurrentText() : "切换失败: " + Disp.DescribeErr(rc));
                    return ok ? 0 : 1;
                }
                if (Has(args, "--status"))
                {
                    uint pid0 = Proc.PidOf(cr.GameProc);
                    string id0 = Dev.FindMonitor(cr.DeviceInstanceId);
                    Say("版本     : " + AppMeta.Name + " " + AppMeta.Ver);
                    Say("当前模式 : " + Disp.CurrentText());
                    Say("CCD 缩放 : " + Disp.ScalingName(Disp.GetPrimaryScaling()));
                    Say("电脑目标 : " + cr.DeskW + "x" + cr.DeskH + "@" + cr.DeskHz);
                    Say("游戏目标 : " + cr.GameW + "x" + cr.GameH + "@" + cr.GameHz);
                    Say("防吞拉伸 : " + (cr.StretchFix != 0 ? "开启" : "关闭"));
                    Say("游戏进程 : " + (pid0 == 0 ? "未运行" : cr.GameProc + " pid=" + pid0));
                    Say("监视器   : " + (id0 == null ? "未找到" : id0));
                    Say("设备状态 : problem=" + (id0 == null ? 0 : (int)Dev.Problem(id0)));
                    Say("设备策略 : " + cr.DeviceMode);
                    return 0;
                }
                if (Has(args, "--fg"))
                {
                    uint fgPid;
                    bool match = Proc.IsForegroundMatch(cr.GameProc, out fgPid);
                    uint pid0 = Proc.PidOf(cr.GameProc);
                    Say("前台窗口 : " + Proc.ForegroundText());
                    Say("游戏进程 : " + (pid0 == 0 ? "未运行" : cr.GameProc + " pid=" + pid0));
                    Say("判定     : " + (match ? "游戏态" : "电脑态"));
                    return 0;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                Log.W("[界面异常] " + e.Exception.Message + " | " + e.Exception.StackTrace);
                MessageBox.Show("出错了：" + e.Exception.Message, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                Log.W("[致命异常] " + (ex == null ? "unknown" : ex.Message + " | " + ex.StackTrace));
            };

            bool created = false;
            Mutex mtx = null;
            try
            {
                try { mtx = new Mutex(true, "Global\\akathisia_v_single_v1", out created); }
                catch (UnauthorizedAccessException) { mtx = new Mutex(true, "Local\\akathisia_v_single_v1", out created); }
                catch (AbandonedMutexException) { created = true; }

                if (!created)
                {
                    if (!argMin && ActivateMsgId != 0)
                        PostMessage(new IntPtr(0xFFFF), ActivateMsgId, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                bool first = !Cfg.Exists();
                Cfg c = Cfg.Load();
                bool startMin;

                if (first)
                {
                    using (SetupForm s = new SetupForm(c, false))
                    {
                        if (s.ShowDialog() != DialogResult.OK) return 0;
                    }
                    c = Cfg.Load();
                    startMin = false;
                }
                else
                {
                    startMin = argMin || (!hasTabArg && c.StartMinimized != 0);
                }

                Application.Run(new MainForm(c, startMin));
                return 0;
            }
            finally
            {
                if (mtx != null)
                {
                    if (created) { try { mtx.ReleaseMutex(); } catch { } }
                    mtx.Dispose();
                }
            }
        }
    }
}
