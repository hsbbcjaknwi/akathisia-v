using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace akathisia
{
    public class MainForm : Form
    {
        public static int StartTab = 0;

        Cfg C;
        Engine E;
        NotifyIcon tray;
        Icon appIcon;
        bool realExit = false;
        bool paused = false;
        bool dwmRounded = false;
        bool hideOnStart = false;
        bool shownBalloon = false;
        List<Mode> cachedModes = new List<Mode>();

        Pill pRun, pMode, pDev, pGame;
        Toggle2 tgGuard;
        LogBox logBox;
        TabBar tabs;
        Panel[] pages;
        Combo2 cbDesk, cbGame, cbDev;
        Label lblGameHint;
        Toggle2 tgFocus, tgAuto, tgMin, tgStartGuard, tgStretch;
        Num2 nDeb, nSet, fProcBox;
        Btn2 btnBoost, btnUse1440;
        Panel gpuBox;
        Timer tm;
        Toast toast;
        ToolStripMenuItem mPause, mAuto;

        const int W = 740;
        int H = 490;
        const int Pad = 20;
        int PW { get { return W - Pad * 2; } }
        int PH { get { return pages[0].Height; } }

        public MainForm(Cfg c, bool startMin)
        {
            C = c;
            hideOnStart = startMin;
            Text = AppMeta.Name;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            int wa = Screen.PrimaryScreen.WorkingArea.Height;
            if (wa - 36 < H) H = Math.Max(450, wa - 36);
            ClientSize = new Size(W, H);
            BackColor = T.Bg;
            Font = T.F(9f);
            DoubleBuffered = true;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }

            BuildTitle();
            BuildStatus();
            BuildTabs();
            BuildPages();
            BuildFooter();
            BuildTray();
            FillModes();

            Log.Line += OnLog;
            Seed();
            if (StartTab > 0 && StartTab < 4) { tabs.SelectedIndex = StartTab; ShowPage(StartTab); }
            if (AutoRun.SyncPathIfNeeded())
                Log.W("检测到程序路径变更，已自动修正开机自启路径");
            WarnDevice();

            E = new Engine(C);
            E.Changed += delegate { try { if (IsHandleCreated && !IsDisposed && Visible) BeginInvoke((Action)Refresh2); } catch { } };
            paused = (C.StartGuard == 0);
            tgGuard.SetSilent(!paused);
            if (tray != null) tray.Text = AppMeta.Name + " " + AppMeta.Ver + (paused ? " · 已停止" : "");
            if (!paused) E.Start();

            tm = new Timer();
            tm.Interval = 700;
            tm.Tick += delegate { if (Visible) Refresh2(); };

            if (startMin)
            {
                ShowInTaskbar = false;
                pRun.SetActive(false);
            }
            else
            {
                tm.Start();
            }
            Load += delegate
            {
                dwmRounded = T.RoundWindow(Handle);
                RoundMe();
                if (Visible) Refresh2();
            };
            FormClosing += OnClosing;
            Resize += delegate { RoundMe(); };
        }

        protected override void SetVisibleCore(bool value)
        {
            if (hideOnStart && value)
            {
                hideOnStart = false;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void WndProc(ref Message m)
        {
            if (Program.ActivateMsgId != 0 && m.Msg == Program.ActivateMsgId)
            {
                ShowMain();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(T.Line, 1f))
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        void RoundMe()
        {
            if (dwmRounded) { Region = null; return; }
            try
            {
                if (WindowState != FormWindowState.Normal) { Region = null; return; }
                using (GraphicsPath p = T.Round(new Rectangle(0, 0, Width, Height), 12))
                    Region = new Region(p);
            }
            catch { }
        }

        void BuildTitle()
        {
            Panel bar = new Panel();
            bar.SetBounds(0, 0, W, 44);
            bar.BackColor = T.Bg;
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                T.FillGradIcon(g, new Rectangle(Pad, 11, 22, 22));
                T.Draw(g, AppMeta.Name, T.FB(12.5f), T.Text, new Rectangle(Pad + 30, 9, 120, 26), ContentAlignment.MiddleLeft);
                Rectangle badge = new Rectangle(Pad + 142, 14, 38, 17);
                T.Fill(g, badge, 5, Color.FromArgb(26, 32, 46));
                T.Draw(g, "v" + AppMeta.Ver, T.F(7.6f), T.Sub, badge, ContentAlignment.MiddleCenter);
                using (Pen p = new Pen(T.Line, 1f)) g.DrawLine(p, 0, 43, W, 43);
            };
            bar.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.Drag(this); };
            Controls.Add(bar);

            Btn2 x = new Btn2(); x.Style = 3; x.DangerHover = true; x.Text = "✕"; x.Width = 34; x.Height = 28;
            x.Left = W - Pad - 34; x.Top = 8;
            x.Click += delegate { HideToTray(); };
            bar.Controls.Add(x);
        }

        void BuildStatus()
        {
            Panel st = new Panel();
            st.SetBounds(0, 50, W, 52);
            st.BackColor = T.Bg;
            Controls.Add(st);

            int gap = 8;
            int pw = (PW - gap * 3) / 4;
            pRun = new Pill("守护状态", pw); pRun.Dot = true; pRun.RightPad = 48; pRun.Left = Pad; pRun.Top = 1; st.Controls.Add(pRun);

            tgGuard = new Toggle2();
            tgGuard.SetBounds(pw - 50, 14, 42, 22);
            tgGuard.Changed += delegate { SetGuard(tgGuard.On); };
            pRun.Controls.Add(tgGuard);

            pMode = new Pill("当前分辨率", pw); pMode.Left = Pad + (pw + gap); pMode.Top = 1; st.Controls.Add(pMode);

            pDev = new Pill("显示器设备", pw); pDev.Left = Pad + (pw + gap) * 2; pDev.Top = 1; st.Controls.Add(pDev);
            pDev.Cursor = Cursors.Hand;
            pDev.Click += delegate { FixDevice(); };

            pGame = new Pill("游戏进程", pw); pGame.Left = Pad + (pw + gap) * 3; pGame.Top = 1; st.Controls.Add(pGame);
        }

        void BuildTabs()
        {
            tabs = new TabBar();
            tabs.Items = new string[] { "控制台", "分辨率", "行为", "启动" };
            tabs.SetBounds(Pad, 110, PW, 34);
            tabs.Changed += delegate { ShowPage(tabs.SelectedIndex); };
            Controls.Add(tabs);
        }

        void BuildPages()
        {
            int top = 152;
            int h = H - top - 34 - 10;
            if (h < 270) h = 270;
            pages = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                Panel p = new Panel();
                p.SetBounds(Pad, top, PW, h);
                p.BackColor = T.Bg;
                p.Visible = false;
                Controls.Add(p);
                pages[i] = p;
            }
            PageConsole(pages[0]);
            PageRes(pages[1]);
            PageBehav(pages[2]);
            PageStart(pages[3]);
            ShowPage(0);
        }

        void PageConsole(Panel p)
        {
            Label tip = new Label();
            tip.Text = "每次切换都会记录，滚轮可回看，右键可复制";
            tip.Font = T.F(8.2f); tip.ForeColor = T.Dim;
            tip.SetBounds(0, 4, 420, 20); tip.BackColor = Color.Transparent;
            p.Controls.Add(tip);

            Btn2 copy = new Btn2(); copy.Style = 4; copy.Text = "复制全部"; copy.Width = 78; copy.Height = 26;
            copy.Left = PW - 146; copy.Top = 0;
            copy.Click += delegate
            {
                try
                {
                    string txt = logBox.Box.Text;
                    if (string.IsNullOrEmpty(txt)) { ShowToast("控制台暂无日志"); return; }
                    Clipboard.SetText(txt);
                    ShowToast("已复制到剪贴板");
                }
                catch { ShowToast("复制失败"); }
            };
            p.Controls.Add(copy);

            Btn2 clr = new Btn2(); clr.Style = 4; clr.Text = "清空"; clr.Width = 60; clr.Height = 26;
            clr.Left = PW - 60; clr.Top = 0;
            clr.Click += delegate { logBox.Clear(); ShowToast("已清空"); };
            p.Controls.Add(clr);

            logBox = new LogBox();
            logBox.SetBounds(0, 32, PW, PH - 32);
            p.Controls.Add(logBox);
        }

        void PageRes(Panel p)
        {
            Card2 c = new Card2();
            c.Title = "显示模式切换";
            c.SetBounds(0, 0, PW, PH);
            p.Controls.Add(c);

            int half = (PW - 52) / 2;

            Sub s1 = new Sub();
            s1.Caption = "①  电脑 · 平时使用";
            s1.Tone = T.Accent;
            s1.SetBounds(20, 42, half, 114);
            c.Controls.Add(s1);

            cbDesk = new Combo2();
            cbDesk.SetBounds(14, 34, half - 28, 36);
            cbDesk.Changed += delegate { UpdateGameModeHint(); };
            s1.Controls.Add(cbDesk);

            Label l1 = new Label();
            l1.Text = "平时桌面及切出游戏时恢复到此模式";
            l1.Font = T.F(8f); l1.ForeColor = T.Dim;
            l1.SetBounds(14, 79, half - 28, 18); l1.BackColor = Color.Transparent;
            s1.Controls.Add(l1);

            Sub s2 = new Sub();
            s2.Caption = "②  游戏 · 进游戏切换";
            s2.Tone = T.Accent2;
            s2.SetBounds(20 + half + 12, 42, half, 114);
            c.Controls.Add(s2);

            cbGame = new Combo2();
            cbGame.SetBounds(14, 34, half - 28, 36);
            cbGame.Changed += delegate { UpdateGameModeHint(); };
            s2.Controls.Add(cbGame);

            lblGameHint = new Label();
            lblGameHint.Font = T.F(8f); lblGameHint.ForeColor = T.Sub;
            lblGameHint.SetBounds(14, 79, half - 28, 18); lblGameHint.BackColor = Color.Transparent;
            s2.Controls.Add(lblGameHint);

            Btn2 save = new Btn2(); save.Style = 0; save.Text = "应用并保存"; save.Width = 122; save.Height = 36;
            save.Left = 20; save.Top = 172;
            save.Click += delegate { SaveModes(); };
            c.Controls.Add(save);

            Btn2 back = new Btn2(); back.Style = 1; back.Text = "立即切回电脑"; back.Width = 122; back.Height = 36;
            back.Left = 152; back.Top = 172;
            back.Click += delegate
            {
                bool changed = E.RestoreNow(true);
                Refresh2();
                ShowToast(changed ? "已切回电脑分辨率" : "当前已是电脑分辨率");
            };
            c.Controls.Add(back);

            Btn2 refBtn = new Btn2(); refBtn.Style = 4; refBtn.Text = "刷新列表"; refBtn.Width = 86; refBtn.Height = 36;
            refBtn.Left = 284; refBtn.Top = 172;
            refBtn.Click += delegate { FillModes(); ShowToast("已刷新系统显示模式"); };
            c.Controls.Add(refBtn);

            Label lblStretch = new Label();
            lblStretch.Text = "全屏/窗口化防吞拉伸";
            lblStretch.Font = T.F(8.6f); lblStretch.ForeColor = T.Sub;
            lblStretch.TextAlign = ContentAlignment.MiddleRight;
            lblStretch.SetBounds(PW - 20 - 44 - 156, 180, 148, 20);
            lblStretch.BackColor = Color.Transparent;
            c.Controls.Add(lblStretch);

            tgStretch = new Toggle2();
            tgStretch.SetSilent(C.StretchFix != 0);
            tgStretch.Left = PW - 20 - 44; tgStretch.Top = 178;
            tgStretch.Changed += delegate
            {
                C.StretchFix = tgStretch.On ? 1 : 0;
                if (!SaveCfg()) return;
                E.C = C;
                if (!paused) E.Restart();
                Log.W("全屏/窗口化防吞拉伸 -> " + (C.StretchFix != 0 ? "已开启" : "已关闭"));
                ShowToast(C.StretchFix != 0 ? "已开启全屏/窗口化防吞拉伸" : "已关闭防吞拉伸（仅切分辨率）");
            };
            c.Controls.Add(tgStretch);

            Label tip = new Label();
            tip.Text = "支持游戏内「全屏」与「窗口化全屏」双模式正确拉伸：内置注册表同步切换 + DMDFO_STRETCH + 启动预切换。\n建议游戏内纵横比选「填充」；列表来自显示器当前 EDID/驱动上报的 32 位色模式。";
            tip.Font = T.F(8.2f); tip.ForeColor = T.Dim;
            tip.SetBounds(20, 224, PW - 40, 44); tip.BackColor = Color.Transparent;
            c.Controls.Add(tip);
        }

        void PageBehav(Panel p)
        {
            Card2 c = new Card2();
            c.Title = "判定与设备策略";
            c.SetBounds(0, 0, PW, PH);
            p.Controls.Add(c);

            Row2 r1 = new Row2("切出游戏就恢复", "关闭后只在游戏进程退出时才恢复电脑分辨率", C.FocusMode != 0, PW - 40);
            r1.Left = 20; r1.Top = 38;
            c.Controls.Add(r1);
            tgFocus = r1.Sw;
            tgFocus.Changed += delegate
            {
                C.FocusMode = tgFocus.On ? 1 : 0;
                if (!SaveCfg()) return;
                if (!paused) E.Restart();
                Log.W("焦点模式 -> " + (C.FocusMode != 0 ? "切出即恢复" : "仅退出恢复"));
                ShowToast(C.FocusMode != 0 ? "已设为切出游戏即恢复" : "已设为仅进程退出恢复");
            };

            AddCap(c, "判定延迟 (ms)", 20, 94, 118);
            nDeb = new Num2(C.FocusDebounceMs.ToString(), 118);
            nDeb.Left = 20; nDeb.Top = 112; c.Controls.Add(nDeb);

            AddCap(c, "稳定期 (ms)", 150, 94, 118);
            nSet = new Num2(C.SettleMs.ToString(), 118);
            nSet.Left = 150; nSet.Top = 112; c.Controls.Add(nSet);

            AddCap(c, "游戏进程名 (多个用逗号分隔，不含 .exe)", 280, 94, 400);
            fProcBox = new Num2(C.GameProc, 400);
            fProcBox.Left = 280; fProcBox.Top = 112; fProcBox.Box.Font = T.F(9f); c.Controls.Add(fProcBox);

            AddCap(c, "监视器设备策略", 20, 156, 260);
            cbDev = new Combo2();
            cbDev.SetBounds(20, 174, 260, 36);
            cbDev.Items = new string[] { "keep · 只切分辨率", "toggle · 进游戏禁用/退出启用", "disable · 禁用且不恢复" };
            cbDev.SetSilentIndex(C.DeviceMode == "toggle" ? 1 : (C.DeviceMode == "disable" ? 2 : 0));
            c.Controls.Add(cbDev);

            Btn2 sb = new Btn2(); sb.Style = 0; sb.Text = "保存行为"; sb.Width = 104; sb.Height = 36;
            sb.Left = 292; sb.Top = 174;
            sb.Click += delegate { ApplyBehavior(); };
            c.Controls.Add(sb);

            Label tip = new Label();
            tip.Text = "默认 keep 最安全，不动监视器节点";
            tip.Font = T.F(8.1f); tip.ForeColor = T.Dim;
            tip.SetBounds(408, 183, 270, 18); tip.BackColor = Color.Transparent;
            c.Controls.Add(tip);

            BuildGpuRow(c);
        }

        void BuildGpuRow(Card2 c)
        {
            gpuBox = new Panel();
            gpuBox.SetBounds(20, PH - 66, PW - 40, 52);
            gpuBox.BackColor = T.Card;
            gpuBox.Paint += delegate(object s, PaintEventArgs e) { PaintGpu(e.Graphics); };
            c.Controls.Add(gpuBox);

            btnUse1440 = new Btn2();
            btnUse1440.Style = 1;
            btnUse1440.Text = "改用 1440×1080";
            btnUse1440.Width = 122; btnUse1440.Height = 28;
            btnUse1440.Left = gpuBox.Width - 132; btnUse1440.Top = 12;
            btnUse1440.Visible = !Gpu.Standard(C.GameW, C.GameH);
            btnUse1440.Click += delegate { SwitchToStable(); };
            gpuBox.Controls.Add(btnUse1440);

            btnBoost = new Btn2();
            btnBoost.Style = 4;
            btnBoost.Text = Gpu.BoostModeText(C.NvBoost);
            btnBoost.Width = 86; btnBoost.Height = 28;
            btnBoost.Top = 12;
            btnBoost.Click += delegate
            {
                C.NvBoost = (C.NvBoost + 1) % 3;
                if (!SaveCfg()) return;
                btnBoost.Text = Gpu.BoostModeText(C.NvBoost);
                if (!paused) E.Restart();
                gpuBox.Invalidate();
                UpdateGameModeHint();
                Log.W("显卡强化模式 -> " + Gpu.BoostModeText(C.NvBoost) + (Gpu.NeedsBoost(C.GameW, C.GameH, C.NvBoost) ? "（已生效）" : "（未生效）"));
            };
            gpuBox.Controls.Add(btnBoost);
            LayoutGpuButtons();
        }

        void LayoutGpuButtons()
        {
            if (btnUse1440 != null) btnUse1440.Visible = !Gpu.Standard(C.GameW, C.GameH);
            if (btnBoost != null)
                btnBoost.Left = (btnUse1440 != null && btnUse1440.Visible) ? (gpuBox.Width - 226) : (gpuBox.Width - 96);
        }

        void PaintGpu(Graphics g)
        {
            bool boost = Gpu.NeedsBoost(C.GameW, C.GameH, C.NvBoost);
            bool std = Gpu.Standard(C.GameW, C.GameH);
            g.Clear(T.Card);
            Rectangle r = new Rectangle(0, 0, gpuBox.Width - 1, gpuBox.Height - 1);
            T.Fill(g, r, 9, boost ? Color.FromArgb(34, 28, 18) : T.Inset);
            T.Stroke(g, r, 9, boost ? Color.FromArgb(98, 78, 34) : T.Line, 1f);

            int textW = (btnBoost != null ? btnBoost.Left - 22 : gpuBox.Width - 28);
            T.Draw(g, "输出显卡: " + Gpu.Name(), T.FB(8.8f), T.Text, new Rectangle(12, 7, textW, 18), ContentAlignment.MiddleLeft);

            string extra = (!Gpu.IsNvidia() && Gpu.HasNvidiaCard()) ? " · 另有 NVIDIA 独显" : "";
            string st = (boost ? "强化切换已开启" : (std ? "标准分辨率" : "非标准分辨率")) + extra;
            Color sc = boost ? T.Warn : (std ? T.Ok : T.Sub);
            T.Draw(g, st, T.F(8.1f), sc, new Rectangle(12, 27, textW, 17), ContentAlignment.MiddleLeft);
        }

        void SwitchToStable()
        {
            List<Mode> all = Disp.All();
            int best = 0;
            for (int i = 0; i < all.Count; i++)
                if (all[i].W == 1440 && all[i].H == 1080 && all[i].Hz > best) best = all[i].Hz;
            if (best == 0)
            {
                ShowToast("显示器不支持 1440×1080");
                Log.W("1440x1080 不在可用模式列表，无法自动切换");
                return;
            }
            C.GameW = 1440; C.GameH = 1080; C.GameHz = best; C.PrepareHz = best;
            if (!SaveCfg()) return;
            E.C = C;
            if (!paused) E.Restart();
            FillModes();
            LayoutGpuButtons();
            gpuBox.Invalidate();
            Log.W("已改用标准 4:3 游戏分辨率 1440x1080@" + best);
            ShowToast("已改成 1440×1080，下一局生效");
        }

        void PageStart(Panel p)
        {
            Card2 c = new Card2();
            c.Title = "启动与维护";
            c.SetBounds(0, 0, PW, PH);
            p.Controls.Add(c);

            Row2 r2 = new Row2("开机自动启动", "登录 Windows 后自动在托盘静默运行", AutoRun.IsOn(), PW - 40);
            r2.Left = 20; r2.Top = 40; c.Controls.Add(r2);
            tgAuto = r2.Sw;
            tgAuto.Changed += delegate
            {
                C.AutoStart = tgAuto.On ? 1 : 0; AutoRun.Set(tgAuto.On);
                if (!SaveCfg()) return;
                Log.W(tgAuto.On ? "已开启开机自启" : "已关闭开机自启");
                ShowToast(tgAuto.On ? "已开启开机自启" : "已关闭开机自启");
            };

            Row2 r3 = new Row2("启动时最小化", "启动后直接收进右下角托盘图标，不弹主界面", C.StartMinimized != 0, PW - 40);
            r3.Left = 20; r3.Top = 96; c.Controls.Add(r3);
            tgMin = r3.Sw;
            tgMin.Changed += delegate
            {
                C.StartMinimized = tgMin.On ? 1 : 0;
                if (!SaveCfg()) return;
                ShowToast(tgMin.On ? "启动时将收进托盘" : "启动时将显示界面");
            };

            Row2 r4 = new Row2("启动后自动开启守护", "关闭后程序只在托盘待命，需手动开启守护", C.StartGuard != 0, PW - 40);
            r4.Left = 20; r4.Top = 152; c.Controls.Add(r4);
            tgStartGuard = r4.Sw;
            tgStartGuard.Changed += delegate
            {
                C.StartGuard = tgStartGuard.On ? 1 : 0;
                if (!SaveCfg()) return;
                Log.W(tgStartGuard.On ? "已设置：启动后自动守护" : "已设置：启动后不自动守护");
                ShowToast(tgStartGuard.On ? "启动后会自动守护" : "启动后不自动守护");
            };

            Label tip = new Label();
            tip.Text = "配置保存在 akathisia-v.ini（兼容旧 akathisia.ini），日志写在 akathisia-v.log（超 512KB 自动轮转）。";
            tip.Font = T.F(8.1f); tip.ForeColor = T.Dim;
            tip.SetBounds(20, 212, PW - 40, 18); tip.BackColor = Color.Transparent;
            c.Controls.Add(tip);

            Btn2 ex = new Btn2(); ex.Style = 1; ex.Text = "打开配置目录"; ex.Width = 122; ex.Height = 34;
            ex.Left = 20; ex.Top = 240;
            ex.Click += delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + Application.ExecutablePath + "\""); }
                catch { ShowToast("打开失败"); }
            };
            c.Controls.Add(ex);

            Btn2 wz = new Btn2(); wz.Style = 4; wz.Text = "重新运行向导"; wz.Width = 122; wz.Height = 34;
            wz.Left = 154; wz.Top = 240;
            wz.Click += delegate { RunWizardAgain(); };
            c.Controls.Add(wz);
        }

        void RunWizardAgain()
        {
            using (SetupForm s = new SetupForm(C, true))
            {
                if (s.ShowDialog(this) != DialogResult.OK) return;
            }
            C = Cfg.Load();
            E.C = C;
            FillModes();
            tgFocus.SetSilent(C.FocusMode != 0);
            nDeb.Box.Text = C.FocusDebounceMs.ToString();
            nSet.Box.Text = C.SettleMs.ToString();
            fProcBox.Box.Text = C.GameProc;
            cbDev.SetSilentIndex(C.DeviceMode == "toggle" ? 1 : (C.DeviceMode == "disable" ? 2 : 0));
            tgAuto.SetSilent(AutoRun.IsOn());
            tgMin.SetSilent(C.StartMinimized != 0);
            tgStartGuard.SetSilent(C.StartGuard != 0);
            if (tgStretch != null) tgStretch.SetSilent(C.StretchFix != 0);
            LayoutGpuButtons();
            gpuBox.Invalidate();
            if (!paused) E.Restart();
            Refresh2();
            ShowToast("已应用向导配置");
        }

        void AddCap(Control p, string t, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = t; l.Font = T.F(8.1f); l.ForeColor = T.Dim;
            l.SetBounds(x, y, w, 16); l.BackColor = Color.Transparent;
            p.Controls.Add(l);
        }

        void ShowPage(int n)
        {
            for (int i = 0; i < pages.Length; i++) pages[i].Visible = (i == n);
        }

        void BuildFooter()
        {
            Panel foot = new Panel();
            foot.SetBounds(0, H - 34, W, 34);
            foot.BackColor = T.Bg;
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                using (Pen p = new Pen(T.Line, 1f)) g.DrawLine(p, Pad, 0, W - Pad, 0);
                T.Draw(g, AppMeta.Name + " " + AppMeta.Ver + "  ·  " + AppMeta.Author, T.F(8.1f), T.Dim,
                    new Rectangle(Pad, 8, 280, 18), ContentAlignment.MiddleLeft);
                T.Draw(g, AppMeta.BuildDate, T.F(8.1f), T.Dim,
                    new Rectangle(W - Pad - 130, 8, 130, 18), ContentAlignment.MiddleRight);
            };
            Controls.Add(foot);

            toast = new Toast();
            toast.SetBounds(W / 2 - 120, H - 78, 240, 32);
            Controls.Add(toast);
            toast.BringToFront();
        }

        void ShowToast(string s) { try { toast.Pop(s); } catch { } }

        bool SaveCfg()
        {
            string err;
            if (C.TrySave(out err)) return true;
            Log.W("保存配置失败: " + err);
            ShowToast("保存失败，请检查目录写入权限");
            return false;
        }

        void Seed()
        {
            string tail = Log.Tail(60);
            if (tail.Length == 0) return;
            string[] lines = tail.Replace("\r", "").Split('\n');
            logBox.BeginBatch();
            try
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].Trim().Length == 0) continue;
                    AppendLine(lines[i]);
                }
            }
            finally { logBox.EndBatch(); }
        }

        void OnLog(string line)
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke((Action)delegate { AppendLine(line); });
            }
            catch { }
        }

        void AppendLine(string line)
        {
            string t = "", m = line;
            int sp = line.IndexOf("  ");
            if (sp > 0) { t = line.Substring(0, sp); m = line.Substring(sp + 2); }
            Color c = T.Sub;
            if (m.Contains("已切到") || m.Contains("已恢复") || m.Contains("校验通过") || m.Contains("已启用") || m.Contains("已重新启用")) c = T.Ok;
            else if (m.Contains("动作:")) c = Color.FromArgb(120, 170, 255);
            else if (m.Contains("失败") || m.Contains("异常") || m.Contains("无法") || m.Contains("冷静")) c = T.Err;
            else if (m.Contains("警告") || m.Contains("提示") || m.Contains("建议") || m.Contains("引擎") || m.Contains("配置") || m.Contains("已开启") || m.Contains("已关闭")) c = T.Warn;
            logBox.Append(t, m, c);
        }

        void WarnDevice()
        {
            try
            {
                string id = Dev.FindMonitor(C.DeviceInstanceId);
                if (id == null) return;
                uint pb = Dev.Problem(id);
                if (pb == 22)
                    Log.W("警告: 监视器设备被禁用 (problem=22)，可能造成黑屏或休眠唤醒失败 —— 点顶部「显示器设备」可一键修复");
                else if (pb != 0)
                    Log.W("警告: 监视器设备状态异常 problem=" + pb);
            }
            catch { }
        }

        void SetGuard(bool on)
        {
            try
            {
                paused = !on;
                if (on) { E.Start(); Log.W("守护已开启"); ShowToast("守护已开启"); }
                else
                {
                    E.Stop();
                    bool restored = E.RestoreNow(false);
                    Log.W("守护已关闭");
                    ShowToast(restored ? "守护已关闭，分辨率已还原" : "守护已关闭");
                }
                tray.Text = AppMeta.Name + " " + AppMeta.Ver + (paused ? " · 已停止" : "");
                if (mPause != null) mPause.Text = paused ? "开启守护" : "关闭守护";
                Refresh2();
            }
            catch { }
        }

        void FixDevice()
        {
            string id = Dev.FindMonitor(C.DeviceInstanceId, true);
            if (id != null && Dev.Problem(id) == 0) { ShowToast("显示器设备正常，无需修复"); return; }
            string ps1 = System.IO.Path.Combine(Application.StartupPath, "fix-monitor.ps1");
            if (!System.IO.File.Exists(ps1)) { ShowToast("缺少 fix-monitor.ps1"); return; }
            try
            {
                string args = "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\"";
                if (!string.IsNullOrEmpty(id)) args += " -InstanceId \"" + id + "\"";
                System.Diagnostics.Process.Start("powershell.exe", args);
                Log.W("已启动设备修复工具（需要管理员确认）");
                ShowToast("请在弹出的 UAC 窗口点「是」");
            }
            catch { ShowToast("启动失败，请手动运行 修复黑屏.bat"); }
        }

        void Refresh2()
        {
            if (!Visible) return;
            try
            {
                Mode cur;
                pMode.Set(Disp.Current(out cur) ? (cur.W + "×" + cur.H + "·" + cur.Hz) : "未知", T.Text, false);

                string id = Dev.FindMonitor(C.DeviceInstanceId);
                if (id == null) pDev.Set("未找到", T.Err, false);
                else
                {
                    uint pb = Dev.Problem(id);
                    if (pb == 22) pDev.Set("已禁用(22)", T.Warn, false);
                    else if (pb == 0) pDev.Set("正常", T.Ok, false);
                    else pDev.Set("故障 " + pb, T.Err, false);
                }

                uint fgPid;
                if (Proc.IsForegroundMatch(C.GameProc, out fgPid))
                    pGame.Set("前台运行", T.Ok, false);
                else
                {
                    uint pid = Proc.PidOf(C.GameProc);
                    if (pid == 0) pGame.Set("未运行", T.Sub, false);
                    else pGame.Set("后台运行", T.Accent, false);
                }

                if (paused) pRun.Set("已关闭", T.Warn, false);
                else if (E.InGameMode) pRun.Set("游戏模式", Color.FromArgb(120, 170, 255), true);
                else pRun.Set("守护中", T.Ok, true);
            }
            catch { }
        }

        void FillModes()
        {
            cachedModes = Disp.All();
            string[] items = new string[cachedModes.Count];
            for (int i = 0; i < cachedModes.Count; i++)
                items[i] = cachedModes[i].W + " × " + cachedModes[i].H + "  ·  " + cachedModes[i].Hz + " Hz";
            cbDesk.Items = items; cbGame.Items = items;
            int a = Find(cachedModes, C.DeskW, C.DeskH, C.DeskHz);
            int b = Find(cachedModes, C.GameW, C.GameH, C.GameHz);
            if (a < 0) a = Find(cachedModes, C.DeskW, C.DeskH, 0);
            if (b < 0) b = Find(cachedModes, C.GameW, C.GameH, 0);
            if (a < 0 && cachedModes.Count > 0) a = 0;
            if (b < 0 && cachedModes.Count > 0) b = 0;
            cbDesk.SetSilentIndex(a);
            cbGame.SetSilentIndex(b);
            UpdateGameModeHint(cachedModes);
        }

        void UpdateGameModeHint()
        {
            UpdateGameModeHint(cachedModes);
        }

        void UpdateGameModeHint(List<Mode> all)
        {
            if (lblGameHint == null) return;
            if (all == null || all.Count == 0) all = cachedModes;
            int di = cbDesk != null ? cbDesk.SelectedIndex : -1;
            int gi = cbGame != null ? cbGame.SelectedIndex : -1;
            int dw = C.DeskW, dh = C.DeskH, dhz = C.DeskHz;
            int gw = C.GameW, gh = C.GameH, ghz = C.GameHz;
            if (di >= 0 && di < all.Count) { dw = all[di].W; dh = all[di].H; dhz = all[di].Hz; }
            if (gi >= 0 && gi < all.Count) { gw = all[gi].W; gh = all[gi].H; ghz = all[gi].Hz; }
            if (dw == gw && dh == gh && dhz == ghz)
            {
                lblGameHint.Text = "与电脑模式相同 · 进游戏不会切换画面";
                lblGameHint.ForeColor = T.Warn;
                return;
            }
            bool std = Gpu.Standard(gw, gh);
            bool boost = Gpu.NeedsBoost(gw, gh, C.NvBoost);
            lblGameHint.Text = std ? "标准模式 · 驱动原生稳定支持" : (boost ? "非标准模式 · 将启用强化切换" : "非标准模式 · 使用普通切换");
            lblGameHint.ForeColor = std ? T.Ok : (boost ? T.Warn : T.Sub);
        }

        int Find(List<Mode> all, int w, int h, int hz)
        {
            for (int i = 0; i < all.Count; i++)
                if (all[i].W == w && all[i].H == h && (hz == 0 || all[i].Hz == hz)) return i;
            return -1;
        }

        void SaveModes()
        {
            int a = cbDesk.SelectedIndex, b = cbGame.SelectedIndex;
            if (a >= 0 && a < cachedModes.Count)
            { C.DeskW = cachedModes[a].W; C.DeskH = cachedModes[a].H; C.DeskHz = cachedModes[a].Hz; }
            if (b >= 0 && b < cachedModes.Count)
            { C.GameW = cachedModes[b].W; C.GameH = cachedModes[b].H; C.GameHz = cachedModes[b].Hz; C.PrepareHz = C.GameHz; }
            if (!SaveCfg()) return;
            E.C = C;
            if (!paused) E.Restart();
            LayoutGpuButtons();
            if (gpuBox != null) gpuBox.Invalidate();
            UpdateGameModeHint(cachedModes);
            Log.W("分辨率已保存 | 电脑 " + C.DeskW + "x" + C.DeskH + "@" + C.DeskHz + " | 游戏 " + C.GameW + "x" + C.GameH + "@" + C.GameHz);
            ShowToast("分辨率设置已保存");
            Refresh2();
        }

        void ApplyBehavior()
        {
            C.FocusMode = tgFocus.On ? 1 : 0;
            int v;
            if (int.TryParse(nDeb.Box.Text.Trim(), out v)) C.FocusDebounceMs = v;
            if (int.TryParse(nSet.Box.Text.Trim(), out v)) C.SettleMs = v;
            string p = Cfg.SanitizeProcList(fProcBox.Box.Text);
            if (p.Length > 0) { C.GameProc = p; fProcBox.Box.Text = p; }
            C.DeviceMode = cbDev.SelectedIndex == 1 ? "toggle" : (cbDev.SelectedIndex == 2 ? "disable" : "keep");
            if (!SaveCfg()) return;
            nDeb.Box.Text = C.FocusDebounceMs.ToString();
            nSet.Box.Text = C.SettleMs.ToString();
            E.C = C;
            if (!paused) E.Restart();
            Log.W("行为已更新 | 焦点模式 " + C.FocusMode + " | 判定 " + C.FocusDebounceMs + "ms | 稳定 " + C.SettleMs + "ms | 进程 " + C.GameProc + " | 策略 " + C.DeviceMode);
            ShowToast("行为设置已保存");
            Refresh2();
        }

        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.Icon = appIcon != null ? appIcon : SystemIcons.Application;
            tray.Text = AppMeta.Name + " " + AppMeta.Ver;
            tray.Visible = true;

            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenu();
            m.Items.Add(MenuItem("显示主界面", delegate { ShowMain(); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MenuItem("立即切回电脑分辨率", delegate { E.RestoreNow(true); Refresh2(); }));
            mPause = MenuItem(paused ? "开启守护" : "关闭守护", delegate { tgGuard.On = !tgGuard.On; });
            m.Items.Add(mPause);
            mAuto = MenuItem("开机自启", delegate { });
            mAuto.CheckOnClick = true;
            mAuto.Checked = AutoRun.IsOn();
            mAuto.Click += delegate
            {
                bool on = mAuto.Checked;
                AutoRun.Set(on);
                C.AutoStart = on ? 1 : 0;
                C.Save();
                tgAuto.SetSilent(on);
                Log.W(on ? "已开启开机自启" : "已关闭开机自启");
            };
            m.Items.Add(mAuto);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MenuItem("退出", delegate { realExit = true; Close(); }));
            m.Opening += delegate
            {
                if (mPause != null) mPause.Text = paused ? "开启守护" : "关闭守护";
                if (mAuto != null) mAuto.Checked = AutoRun.IsOn();
            };
            tray.ContextMenuStrip = m;
            tray.DoubleClick += delegate { ShowMain(); };
        }

        ToolStripMenuItem MenuItem(string t, EventHandler h)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(t);
            i.ForeColor = T.Text;
            i.Click += h;
            return i;
        }

        void ShowMain()
        {
            hideOnStart = false;
            Show();
            if (!dwmRounded)
            {
                dwmRounded = T.RoundWindow(Handle);
                RoundMe();
            }
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
            if (pRun != null) pRun.SetActive(true);
            if (tm != null && !tm.Enabled) tm.Start();
            Refresh2();
        }

        void HideToTray()
        {
            HideToTray(false);
        }

        void HideToTray(bool silent)
        {
            if (tm != null && tm.Enabled) tm.Stop();
            if (pRun != null) pRun.SetActive(false);
            Hide();
            ShowInTaskbar = false;
            if (tray != null && tray.Visible == false) tray.Visible = true;
            if (!silent && !shownBalloon)
            {
                shownBalloon = true;
                try { tray.ShowBalloonTip(1200, AppMeta.Name, "已收进托盘，后台零打扰待命", ToolTipIcon.Info); } catch { }
            }
        }

        void OnClosing(object s, FormClosingEventArgs e)
        {
            if (!realExit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(false); return; }
            try { Log.Line -= OnLog; } catch { }
            try { tm.Stop(); tm.Dispose(); } catch { }
            try { E.Stop(); } catch { }
            try { E.RestoreNow(false); } catch { }
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { if (appIcon != null) { appIcon.Dispose(); appIcon = null; } } catch { }
        }
    }

    class DarkMenu : ToolStripProfessionalRenderer
    {
        public DarkMenu() : base(new DarkColors()) { }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Rectangle r = new Rectangle(Point.Empty, e.ToolStrip.Size);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(19, 23, 32))) e.Graphics.FillRectangle(b, r);
            using (Pen p = new Pen(Color.FromArgb(38, 45, 62))) e.Graphics.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected) return;
            Rectangle r = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
            T.Fill(e.Graphics, r, 6, Color.FromArgb(36, 43, 60));
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(38, 45, 62))) e.Graphics.DrawLine(p, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Color.FromArgb(36, 43, 60); } }
        public override Color MenuBorder { get { return Color.FromArgb(38, 45, 62); } }
        public override Color ToolStripDropDownBackground { get { return Color.FromArgb(19, 23, 32); } }
        public override Color ImageMarginGradientBegin { get { return Color.FromArgb(19, 23, 32); } }
        public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(19, 23, 32); } }
        public override Color ImageMarginGradientEnd { get { return Color.FromArgb(19, 23, 32); } }
        public override Color MenuItemBorder { get { return Color.FromArgb(38, 45, 62); } }
    }
}
