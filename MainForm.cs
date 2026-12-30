using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace akathisia
{
    public class MainForm : Form
    {
        public static int StartTab = 0;
        const int WM_DISPLAYCHANGE = 0x007E;

        Cfg C;
        Engine E;
        NotifyIcon tray;
        ContextMenuStrip trayMenu;
        Icon appIcon;
        ToolTip tip;
        bool realExit = false, dwmRounded = false, hideOnStart = false, shownBalloon = false;
        volatile bool paused = false, cleanedUp = false;
        readonly object engineOpLock = new object();
        int busyFlag = 0; // 0 = idle, 1 = async action in flight
        int refreshingModes = 0; // 0 = idle, 1 = mode enumeration in flight
        bool modesDirty = false, behavDirty = false;
        bool suppressDirty = false;
        List<Mode> cachedModes = new List<Mode>();

        // Dirty-check caches to eliminate redundant steady-state UI/Win32 mutations
        string lastModeVal = null, lastDevVal = null, lastGameVal = null, lastRunVal = null;
        Color lastModeColor = Color.Empty, lastDevColor = Color.Empty, lastGameColor = Color.Empty, lastRunColor = Color.Empty;
        bool lastRunBreath = false;
        string lastTrayText = null;
        string lastRunTip = null;

        Pill pRun, pMode, pDev, pGame;
        Toggle2 tgGuard, tgFocus, tgAuto, tgMin, tgStartGuard, tgStretch;
        LogBox logBox;
        TabBar tabs;
        Panel[] pages;
        Combo2 cbDesk, cbGame, cbDev;
        Label lblGameHint;
        Num2 nDeb, nSet, fProcBox;
        Btn2 btnBoost, btnUse1440, btnSaveRes, btnRestoreDesk, btnRefreshModes, btnSaveBehav;
        Panel gpuBox;
        System.Windows.Forms.Timer tm;
        Toast toast;
        ToolStripMenuItem mPause, mAuto, mDesk, mGame;

        const int W = 740, Pad = 20;
        int H = 490;
        int PW { get { return W - Pad * 2; } }
        int PH { get { return pages[0].Height; } }

        public static bool ShouldHideOnClose(bool isRealExit, CloseReason reason)
        {
            return !isRealExit && reason == CloseReason.UserClosing;
        }

        internal bool PollTimerEnabled { get { return tm != null && tm.Enabled; } }
        internal bool RunPillTimerEnabled { get { return pRun != null && pRun.TimerEnabled; } }
        internal Panel[] Pages { get { return pages; } }
        internal void TestHideToTray() { HideToTray(true); }
        internal void TestShowMain() { ShowMain(); }

        public MainForm(Cfg c, bool startMin)
        {
            C = c;
            hideOnStart = startMin;
            Text = AppMeta.Name;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            int wa = Screen.PrimaryScreen.WorkingArea.Height;
            if (wa - 36 < H) H = Math.Max(450, wa - 36);
            ClientSize = new Size(W, H);
            BackColor = T.Bg;
            Font = T.F(9f);
            DoubleBuffered = true;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }

            tip = new ToolTip { InitialDelay = 380, ReshowDelay = 120, AutoPopDelay = 7000, ShowAlways = true };

            T.AddTitleBar(this, W, Pad, AppMeta.Name, 12.5f, "v" + AppMeta.Ver, delegate { HideToTray(false); });
            BuildStatus();
            BuildTabs();
            BuildPages();
            BuildFooter();
            BuildTray();
            ApplyModesToUi(Disp.All(false), true);

            Log.Line += OnLog;
            Seed();
            if (StartTab > 0 && StartTab < 4) { tabs.SelectedIndex = StartTab; ShowPage(StartTab); }
            if (AutoRun.SyncPathIfNeeded()) Log.W("检测到程序路径变更，已自动修正开机自启路径");

            E = new Engine(C);
            E.Changed += OnEngineChanged;
            paused = (C.StartGuard == 0);
            tgGuard.SetSilent(!paused);
            UpdateTrayText(BuildTrayTooltip(paused, false));
            if (!paused) E.Start();

            tm = new System.Windows.Forms.Timer { Interval = 700 };
            tm.Tick += delegate { if (Visible) Refresh2(); };
            if (startMin) { ShowInTaskbar = false; pRun.SetActive(false); }
            else tm.Start();

            Load += delegate
            {
                dwmRounded = T.RoundWindow(Handle);
                T.ApplyFormRegion(this, dwmRounded);
                if (Visible) Refresh2();
                WarnDeviceAsync();
            };
            FormClosing += OnClosing;
            Resize += delegate { T.ApplyFormRegion(this, dwmRounded); };
        }

        void OnEngineChanged()
        {
            SafeInvoke(delegate
            {
                if (Visible) Refresh2();
                else UpdateTrayText(BuildTrayTooltip(paused, E != null && E.InGameMode));
            });
        }

        void SafeInvoke(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch { }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.D1) || keyData == (Keys.Control | Keys.NumPad1)) { tabs.SelectedIndex = 0; return true; }
            if (keyData == (Keys.Control | Keys.D2) || keyData == (Keys.Control | Keys.NumPad2)) { tabs.SelectedIndex = 1; return true; }
            if (keyData == (Keys.Control | Keys.D3) || keyData == (Keys.Control | Keys.NumPad3)) { tabs.SelectedIndex = 2; return true; }
            if (keyData == (Keys.Control | Keys.D4) || keyData == (Keys.Control | Keys.NumPad4)) { tabs.SelectedIndex = 3; return true; }
            if (keyData == (Keys.Control | Keys.S))
            {
                if (tabs.SelectedIndex == 1) SaveModes();
                else if (tabs.SelectedIndex == 2) ApplyBehavior();
                else ShowToast("当前页设置实时生效，无需手动保存");
                return true;
            }
            if (keyData == Keys.F5)
            {
                RefreshAllAsync(true);
                return true;
            }
            if (keyData == Keys.Escape)
            {
                HideToTray(false);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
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
            if (Program.ActivateMsgId != 0 && m.Msg == Program.ActivateMsgId) { ShowMain(); return; }
            if (m.Msg == WM_DISPLAYCHANGE)
            {
                Disp.InvalidateCache();
                if (Visible && !IsDisposed && IsHandleCreated)
                {
                    ResetRefreshCache();
                    RefreshAllAsync(false);
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(T.Line, 1f)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        void BuildStatus()
        {
            Panel st = new Panel { BackColor = T.Bg };
            st.SetBounds(0, 50, W, 52);
            Controls.Add(st);

            int gap = 8, pw = (PW - gap * 3) / 4;
            pRun = new Pill("守护状态", pw) { Dot = true, RightPad = 48, Left = Pad, Top = 1 };
            st.Controls.Add(pRun);

            tgGuard = new Toggle2();
            tgGuard.SetBounds(pw - 50, 14, 42, 22);
            tgGuard.Changed += delegate { SetGuardAsync(tgGuard.On); };
            pRun.Controls.Add(tgGuard);
            SetTip(tgGuard, "开启或关闭后台守护（关闭时自动恢复电脑分辨率）");

            pMode = new Pill("当前分辨率", pw) { Left = Pad + (pw + gap), Top = 1 };
            st.Controls.Add(pMode);
            SetTip(pMode, "当前主显示器分辨率与刷新率 · 按 F5 刷新");

            pDev = new Pill("显示器设备", pw) { Left = Pad + (pw + gap) * 2, Top = 1, Cursor = Cursors.Hand };
            pDev.Click += delegate { FixDeviceAsync(); };
            st.Controls.Add(pDev);
            SetTip(pDev, "显示监视器 PnP 状态 · 点击可检查并启动一键修复");

            pGame = new Pill("游戏进程", pw) { Left = Pad + (pw + gap) * 3, Top = 1 };
            st.Controls.Add(pGame);
            SetTip(pGame, "检测目标游戏进程是否在前台/后台运行");
        }

        void SetTip(Control ctrl, string text)
        {
            if (tip != null && ctrl != null) tip.SetToolTip(ctrl, text);
        }

        void BuildTabs()
        {
            tabs = new TabBar { Items = new string[] { "控制台", "分辨率", "行为", "启动" } };
            tabs.SetBounds(Pad, 110, PW, 34);
            tabs.Changed += delegate { ShowPage(tabs.SelectedIndex); };
            Controls.Add(tabs);
            SetTip(tabs, "快捷键：Ctrl+1..4 切换标签 · Ctrl+S 保存 · F5 刷新 · Esc 收进托盘");
        }

        void BuildPages()
        {
            int top = 152, h = Math.Max(270, H - top - 44);
            pages = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                Panel p = new Panel { BackColor = T.Bg, Visible = false };
                p.SetBounds(Pad, top, PW, h);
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
            T.AddLabel(p, "每次切换都会记录 · Ctrl+1..4 切页 · F5 刷新 · Esc 收进托盘", T.F(8.2f), T.Dim, 0, 4, 480, 20, ContentAlignment.TopLeft);
            Btn2 btnCopy = T.AddBtn(p, 4, "复制全部", PW - 146, 0, 78, 26, delegate
            {
                try
                {
                    string txt = logBox.Box.Text;
                    if (string.IsNullOrEmpty(txt)) { ShowToast("控制台暂无日志"); return; }
                    Clipboard.SetText(txt);
                    ShowToast("已复制到剪贴板");
                }
                catch { ShowToast("复制失败"); }
            });
            SetTip(btnCopy, "复制控制台中的所有日志到剪贴板");
            Btn2 btnClear = T.AddBtn(p, 4, "清空", PW - 60, 0, 60, 26, delegate { logBox.Clear(); ShowToast("已清空"); });
            SetTip(btnClear, "清空当前控制台显示（不影响日志文件）");
            logBox = new LogBox();
            logBox.SetBounds(0, 32, PW, PH - 32);
            p.Controls.Add(logBox);
        }

        void PageRes(Panel p)
        {
            Card2 c = new Card2 { Title = "显示模式切换" };
            c.SetBounds(0, 0, PW, PH);
            p.Controls.Add(c);

            int half = (PW - 52) / 2;
            Sub s1 = new Sub { Caption = "①  电脑 · 平时使用", Tone = T.Accent };
            s1.SetBounds(20, 42, half, 114);
            c.Controls.Add(s1);
            cbDesk = new Combo2();
            cbDesk.SetBounds(14, 34, half - 28, 36);
            cbDesk.Changed += delegate
            {
                if (!suppressDirty) SetModesDirty(true);
                UpdateGameModeHint(cachedModes);
            };
            s1.Controls.Add(cbDesk);
            T.AddLabel(s1, "平时桌面及切出游戏时恢复到此模式", T.F(8f), T.Dim, 14, 79, half - 28, 18, ContentAlignment.TopLeft);

            Sub s2 = new Sub { Caption = "②  游戏 · 进游戏切换", Tone = T.Accent2 };
            s2.SetBounds(20 + half + 12, 42, half, 114);
            c.Controls.Add(s2);
            cbGame = new Combo2();
            cbGame.SetBounds(14, 34, half - 28, 36);
            cbGame.Changed += delegate
            {
                if (!suppressDirty) SetModesDirty(true);
                UpdateGameModeHint(cachedModes);
            };
            s2.Controls.Add(cbGame);
            lblGameHint = T.AddLabel(s2, "", T.F(8f), T.Sub, 14, 79, half - 28, 18, ContentAlignment.TopLeft);

            btnSaveRes = T.AddBtn(c, 0, "应用并保存", 20, 172, 126, 36, delegate { SaveModes(); });
            SetTip(btnSaveRes, "保存电脑与游戏目标分辨率（快捷键 Ctrl+S）");

            btnRestoreDesk = T.AddBtn(c, 1, "立即切回电脑", 156, 172, 122, 36, delegate { RestoreDeskAsync(true); });
            SetTip(btnRestoreDesk, "后台异步执行，立即恢复到配置的电脑桌面分辨率");

            btnRefreshModes = T.AddBtn(c, 4, "刷新列表", 288, 172, 86, 36, delegate { RefreshAllAsync(true); });
            SetTip(btnRefreshModes, "重新向显卡驱动枚举 32 位显示模式（快捷键 F5）");

            T.AddLabel(c, "全屏/窗口化防吞拉伸", T.F(8.6f), T.Sub, PW - 220, 180, 148, 20, ContentAlignment.MiddleRight);
            tgStretch = new Toggle2();
            tgStretch.SetSilent(C.StretchFix != 0);
            tgStretch.Left = PW - 64; tgStretch.Top = 178;
            tgStretch.Changed += delegate
            {
                C.StretchFix = tgStretch.On ? 1 : 0;
                if (!SaveCfg()) return;
                E.C = C;
                RestartEngineIfRunningAsync();
                Log.W("全屏/窗口化防吞拉伸 -> " + (C.StretchFix != 0 ? "已开启" : "已关闭"));
                ShowToast(C.StretchFix != 0 ? "已开启全屏/窗口化防吞拉伸" : "已关闭防吞拉伸（仅切分辨率）");
            };
            c.Controls.Add(tgStretch);
            SetTip(tgStretch, "开启后同步切换注册表缩放 + DMDFO_STRETCH + 游戏启动预切换");

            T.AddLabel(c, "支持游戏内「全屏」与「窗口化全屏」双模式正确拉伸：内置注册表同步切换 + DMDFO_STRETCH + 启动预切换。\n建议游戏内纵横比选「填充」；列表来自显示器当前 EDID/驱动上报的 32 位色模式。",
                T.F(8.2f), T.Dim, 20, 224, PW - 40, 44, ContentAlignment.TopLeft);
        }

        void SetModesDirty(bool dirty)
        {
            modesDirty = dirty;
            if (btnSaveRes != null) btnSaveRes.Text = dirty ? "应用并保存 *" : "应用并保存";
        }

        void SetBehavDirty(bool dirty)
        {
            behavDirty = dirty;
            if (btnSaveBehav != null) btnSaveBehav.Text = dirty ? "保存行为 *" : "保存行为";
        }

        void PageBehav(Panel p)
        {
            Card2 c = new Card2 { Title = "判定与设备策略" };
            c.SetBounds(0, 0, PW, PH);
            p.Controls.Add(c);

            Row2 r1 = new Row2("切出游戏就恢复", "关闭后只在游戏进程退出时才恢复电脑分辨率", C.FocusMode != 0, PW - 40) { Left = 20, Top = 38 };
            c.Controls.Add(r1);
            tgFocus = r1.Sw;
            tgFocus.Changed += delegate
            {
                C.FocusMode = tgFocus.On ? 1 : 0;
                if (!SaveCfg()) return;
                RestartEngineIfRunningAsync();
                Log.W("焦点模式 -> " + (C.FocusMode != 0 ? "切出即恢复" : "仅退出恢复"));
                ShowToast(C.FocusMode != 0 ? "已设为切出游戏即恢复" : "已设为仅进程退出恢复");
            };

            T.AddCap(c, "判定延迟 (ms)", 20, 94, 118);
            nDeb = new Num2(C.FocusDebounceMs.ToString(), 118) { Left = 20, Top = 112 }; c.Controls.Add(nDeb);
            nDeb.Box.TextChanged += delegate { if (!suppressDirty) SetBehavDirty(true); };
            SetTip(nDeb.Box, "焦点切换后的防抖延迟，避免 Alt+Tab 误切闪屏");

            T.AddCap(c, "稳定期 (ms)", 150, 94, 118);
            nSet = new Num2(C.SettleMs.ToString(), 118) { Left = 150, Top = 112 }; c.Controls.Add(nSet);
            nSet.Box.TextChanged += delegate { if (!suppressDirty) SetBehavDirty(true); };
            SetTip(nSet.Box, "切换完成后的保护时间，期间忽略驱动临时抖动");

            T.AddCap(c, "游戏进程名 (多个用逗号分隔，不含 .exe)", 280, 94, 400);
            fProcBox = new Num2(C.GameProc, 400) { Left = 280, Top = 112 };
            fProcBox.Box.Font = T.F(9f); c.Controls.Add(fProcBox);
            fProcBox.Box.TextChanged += delegate { if (!suppressDirty) SetBehavDirty(true); };
            SetTip(fProcBox.Box, "不含 .exe 后缀，多个进程用逗号分隔");

            T.AddCap(c, "监视器设备策略", 20, 156, 260);
            cbDev = new Combo2 { Items = new string[] { "keep · 只切分辨率", "toggle · 进游戏禁用/退出启用", "disable · 禁用且不恢复" } };
            cbDev.SetBounds(20, 174, 260, 36);
            cbDev.SetSilentIndex(C.DeviceMode == "toggle" ? 1 : (C.DeviceMode == "disable" ? 2 : 0));
            cbDev.Changed += delegate { if (!suppressDirty) SetBehavDirty(true); };
            c.Controls.Add(cbDev);

            btnSaveBehav = T.AddBtn(c, 0, "保存行为", 292, 174, 108, 36, delegate { ApplyBehavior(); });
            SetTip(btnSaveBehav, "保存判定延迟、稳定期、游戏进程与设备策略（Ctrl+S）");
            T.AddLabel(c, "默认 keep 最安全，不动监视器节点", T.F(8.1f), T.Dim, 412, 183, 268, 18, ContentAlignment.TopLeft);
            BuildGpuRow(c);
        }

        void BuildGpuRow(Card2 c)
        {
            int gpuTop = Math.Max(216, PH - 66);
            int gpuH = Math.Min(52, Math.Max(46, PH - gpuTop - 10));
            gpuBox = new Panel { BackColor = T.Card };
            gpuBox.SetBounds(20, gpuTop, PW - 40, gpuH);
            gpuBox.Paint += delegate(object s, PaintEventArgs e) { PaintGpu(e.Graphics); };
            c.Controls.Add(gpuBox);

            int btnY = (gpuH - 28) / 2;
            btnUse1440 = T.AddBtn(gpuBox, 1, "改用 1440×1080", gpuBox.Width - 132, btnY, 122, 28, delegate { SwitchToStable(); });
            btnUse1440.Visible = !Gpu.Standard(C.GameW, C.GameH);
            SetTip(btnUse1440, "一键切换为标准 4:3 游戏分辨率 1440×1080（兼容性最好）");

            btnBoost = T.AddBtn(gpuBox, 4, Gpu.BoostModeText(C.NvBoost), 0, btnY, 86, 28, delegate
            {
                C.NvBoost = (C.NvBoost + 1) % 3;
                if (!SaveCfg()) return;
                btnBoost.Text = Gpu.BoostModeText(C.NvBoost);
                RestartEngineIfRunningAsync();
                gpuBox.Invalidate();
                UpdateGameModeHint(cachedModes);
                Log.W("显卡强化模式 -> " + Gpu.BoostModeText(C.NvBoost) + (Gpu.NeedsBoost(C.GameW, C.GameH, C.NvBoost) ? "（已生效）" : "（未生效）"));
                ShowToast("显卡强化模式：" + Gpu.BoostModeText(C.NvBoost));
            });
            SetTip(btnBoost, "循环切换 N 卡非标准分辨率强化模式：自动 / 开启 / 关闭");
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
            bool boost = Gpu.NeedsBoost(C.GameW, C.GameH, C.NvBoost), std = Gpu.Standard(C.GameW, C.GameH);
            g.Clear(T.Card);
            Rectangle r = new Rectangle(0, 0, gpuBox.Width - 1, gpuBox.Height - 1);
            T.Fill(g, r, 9, boost ? Color.FromArgb(34, 28, 18) : T.Inset);
            T.Stroke(g, r, 9, boost ? Color.FromArgb(98, 78, 34) : T.Line, 1f);
            int textW = btnBoost != null ? btnBoost.Left - 22 : gpuBox.Width - 28;
            T.Draw(g, "输出显卡: " + Gpu.Name(), T.FB(8.8f), T.Text, new Rectangle(12, 6, textW, 18), ContentAlignment.MiddleLeft);
            string extra = (!Gpu.IsNvidia() && Gpu.HasNvidiaCard()) ? " · 另有 NVIDIA 独显" : "";
            string st = (boost ? "强化切换已开启" : (std ? "标准分辨率" : "非标准分辨率")) + extra;
            T.Draw(g, st, T.F(8.1f), boost ? T.Warn : (std ? T.Ok : T.Sub), new Rectangle(12, 25, textW, 17), ContentAlignment.MiddleLeft);
        }

        void SwitchToStable()
        {
            List<Mode> all = cachedModes.Count > 0 ? cachedModes : Disp.All(false);
            int best = 0;
            for (int i = 0; i < all.Count; i++)
                if (all[i].W == 1440 && all[i].H == 1080 && all[i].Hz > best) best = all[i].Hz;
            if (best == 0) { ShowToast("显示器不支持 1440×1080"); Log.W("1440x1080 不在可用模式列表，无法自动切换"); return; }
            C.GameW = 1440; C.GameH = 1080; C.GameHz = best; C.PrepareHz = best;
            if (!SaveCfg()) return;
            E.C = C;
            RestartEngineIfRunningAsync();
            ApplyModesToUi(all, true);
            LayoutGpuButtons();
            gpuBox.Invalidate();
            Log.W("已改用标准 4:3 游戏分辨率 1440x1080@" + best);
            ShowToast("已改成 1440×1080@" + best + "，下一局生效");
        }

        void PageStart(Panel p)
        {
            Card2 c = new Card2 { Title = "启动与维护" };
            c.SetBounds(0, 0, PW, PH);
            p.Controls.Add(c);

            Row2 r2 = new Row2("开机自动启动", "登录 Windows 后自动在托盘静默运行", AutoRun.IsOn(), PW - 40) { Left = 20, Top = 40 };
            c.Controls.Add(r2); tgAuto = r2.Sw;
            tgAuto.Changed += delegate
            {
                C.AutoStart = tgAuto.On ? 1 : 0; AutoRun.Set(tgAuto.On);
                if (!SaveCfg()) return;
                Log.W(tgAuto.On ? "已开启开机自启" : "已关闭开机自启");
                ShowToast(tgAuto.On ? "已开启开机自启" : "已关闭开机自启");
            };

            Row2 r3 = new Row2("启动时最小化", "启动后直接收进右下角托盘图标，不弹主界面", C.StartMinimized != 0, PW - 40) { Left = 20, Top = 96 };
            c.Controls.Add(r3); tgMin = r3.Sw;
            tgMin.Changed += delegate
            {
                C.StartMinimized = tgMin.On ? 1 : 0;
                if (!SaveCfg()) return;
                ShowToast(tgMin.On ? "启动时将收进托盘" : "启动时将显示界面");
            };

            Row2 r4 = new Row2("启动后自动开启守护", "关闭后程序只在托盘待命，需手动开启守护", C.StartGuard != 0, PW - 40) { Left = 20, Top = 152 };
            c.Controls.Add(r4); tgStartGuard = r4.Sw;
            tgStartGuard.Changed += delegate
            {
                C.StartGuard = tgStartGuard.On ? 1 : 0;
                if (!SaveCfg()) return;
                Log.W(tgStartGuard.On ? "已设置：启动后自动守护" : "已设置：启动后不自动守护");
                ShowToast(tgStartGuard.On ? "启动后会自动守护" : "启动后不自动守护");
            };

            T.AddLabel(c, "配置保存在 akathisia-v.ini（兼容旧 akathisia.ini），日志写在 akathisia-v.log（超 512KB 自动轮转）。",
                T.F(8.1f), T.Dim, 20, 212, PW - 40, 18, ContentAlignment.TopLeft);
            Btn2 btnDir = T.AddBtn(c, 1, "打开配置目录", 20, 240, 122, 34, delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + Application.ExecutablePath + "\""); }
                catch { ShowToast("打开失败"); }
            });
            SetTip(btnDir, "在资源管理器中定位程序与配置文件");
            Btn2 btnWiz = T.AddBtn(c, 4, "重新运行向导", 154, 240, 122, 34, delegate { RunWizardAgain(); });
            SetTip(btnWiz, "重新打开 4 步初始化向导修改全部配置");
        }

        void RunWizardAgain()
        {
            using (SetupForm s = new SetupForm(C, true))
                if (s.ShowDialog(this) != DialogResult.OK) return;
            C = Cfg.Load();
            E.C = C;
            suppressDirty = true;
            try
            {
                ApplyModesToUi(Disp.All(false), true);
                tgFocus.SetSilent(C.FocusMode != 0);
                nDeb.Box.Text = C.FocusDebounceMs.ToString();
                nSet.Box.Text = C.SettleMs.ToString();
                fProcBox.Box.Text = C.GameProc;
                cbDev.SetSilentIndex(C.DeviceMode == "toggle" ? 1 : (C.DeviceMode == "disable" ? 2 : 0));
                tgAuto.SetSilent(AutoRun.IsOn());
                tgMin.SetSilent(C.StartMinimized != 0);
                tgStartGuard.SetSilent(C.StartGuard != 0);
                if (tgStretch != null) tgStretch.SetSilent(C.StretchFix != 0);
                SetBehavDirty(false);
                SetModesDirty(false);
            }
            finally { suppressDirty = false; }
            LayoutGpuButtons();
            gpuBox.Invalidate();
            ResetRefreshCache();
            RestartEngineIfRunningAsync();
            Refresh2();
            ShowToast("已应用向导配置");
        }

        void ShowPage(int n) { for (int i = 0; i < pages.Length; i++) pages[i].Visible = (i == n); }

        void BuildFooter()
        {
            Panel foot = new Panel { BackColor = T.Bg };
            foot.SetBounds(0, H - 34, W, 34);
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                using (Pen p = new Pen(T.Line, 1f)) g.DrawLine(p, Pad, 0, W - Pad, 0);
                T.Draw(g, AppMeta.Name + " " + AppMeta.Ver + "  ·  " + AppMeta.Author, T.F(8.1f), T.Dim, new Rectangle(Pad, 8, 280, 18), ContentAlignment.MiddleLeft);
                T.Draw(g, AppMeta.BuildDate, T.F(8.1f), T.Dim, new Rectangle(W - Pad - 130, 8, 130, 18), ContentAlignment.MiddleRight);
            };
            Controls.Add(foot);

            toast = new Toast();
            toast.SetBounds(W / 2 - 140, H - 78, 280, 32);
            Controls.Add(toast);
            toast.BringToFront();
        }

        void ShowToast(string s) { try { if (toast != null && !IsDisposed) toast.Pop(s); } catch { } }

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
                    if (lines[i].Trim().Length > 0) AppendLine(lines[i]);
            }
            finally { logBox.EndBatch(); }
        }

        void OnLog(string line)
        {
            SafeInvoke(delegate { AppendLine(line); });
        }

        void AppendLine(string line)
        {
            if (logBox == null || logBox.IsDisposed) return;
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

        void WarnDeviceAsync()
        {
            string configuredId = C.DeviceInstanceId;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string id = Dev.FindMonitor(configuredId);
                    if (id == null) return;
                    uint pb = Dev.Problem(id);
                    if (pb == 22) Log.W("警告: 监视器设备被禁用 (problem=22)，可能造成黑屏或休眠唤醒失败 —— 点顶部「显示器设备」可一键修复");
                    else if (pb != 0) Log.W("警告: 监视器设备状态异常 problem=" + pb);
                }
                catch { }
            });
        }

        void RestartEngineIfRunningAsync()
        {
            if (paused || cleanedUp || E == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (engineOpLock)
                {
                    if (paused || cleanedUp || IsDisposed || E == null) return;
                    try { E.Restart(); } catch { }
                }
            });
        }

        void SetActionBusy(bool busy)
        {
            if (btnRestoreDesk != null) btnRestoreDesk.Enabled = !busy;
            if (btnRefreshModes != null) btnRefreshModes.Enabled = !busy;
            if (mDesk != null) mDesk.Enabled = !busy;
            if (mGame != null) mGame.Enabled = !busy;
        }

        void SetGuardAsync(bool on)
        {
            if (Interlocked.CompareExchange(ref busyFlag, 1, 0) != 0)
            {
                tgGuard.SetSilent(!paused);
                ShowToast("正在执行上一个切换操作，请稍候");
                return;
            }
            paused = !on;
            SetActionBusy(true);
            tgGuard.SetSilent(on);
            if (mPause != null) mPause.Text = paused ? "开启守护" : "关闭守护";
            UpdateTrayText(BuildTrayTooltip(paused, false));
            ShowToast(on ? "正在开启守护…" : "正在停止守护并还原分辨率…");

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool restored = false;
                try
                {
                    lock (engineOpLock)
                    {
                        if (cleanedUp || E == null) return;
                        if (on)
                        {
                            if (!paused) { E.Start(); Log.W("守护已开启"); }
                        }
                        else
                        {
                            E.Stop();
                            restored = E.RestoreNow(false);
                            Log.W("守护已关闭");
                        }
                    }
                }
                catch (Exception ex) { Log.W("切换守护状态异常: " + ex.Message); }
                finally
                {
                    Interlocked.Exchange(ref busyFlag, 0);
                    SafeInvoke(delegate
                    {
                        SetActionBusy(false);
                        ResetRefreshCache();
                        Refresh2();
                        if (on) ShowToast("守护已开启");
                        else ShowToast(restored ? "守护已关闭，分辨率已还原" : "守护已关闭");
                    });
                }
            });
        }

        void RestoreDeskAsync(bool force)
        {
            if (Interlocked.CompareExchange(ref busyFlag, 1, 0) != 0)
            {
                ShowToast("正在切换分辨率，请稍候");
                return;
            }
            SetActionBusy(true);
            ShowToast("正在切回电脑分辨率…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool changed = false;
                try
                {
                    lock (engineOpLock)
                    {
                        if (cleanedUp || E == null) return;
                        changed = E.RestoreNow(force);
                    }
                }
                catch (Exception ex) { Log.W("恢复电脑分辨率异常: " + ex.Message); }
                finally
                {
                    Interlocked.Exchange(ref busyFlag, 0);
                    SafeInvoke(delegate
                    {
                        SetActionBusy(false);
                        ResetRefreshCache();
                        Refresh2();
                        ShowToast(changed ? "已切回电脑分辨率" : "当前已是电脑分辨率");
                    });
                }
            });
        }

        void ApplyGameNowAsync()
        {
            if (Interlocked.CompareExchange(ref busyFlag, 1, 0) != 0)
            {
                ShowToast("正在切换分辨率，请稍候");
                return;
            }
            Cfg snap = C;
            SetActionBusy(true);
            ShowToast("正在切到游戏分辨率…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                string msg = "";
                int appliedW = snap.GameW, appliedH = snap.GameH, appliedHz = snap.GameHz;
                try
                {
                    Mode m; int rc;
                    ok = Disp.Apply(snap.GameW, snap.GameH, snap.GameHz, snap.StretchFix != 0, out m, out rc);
                    if (ok)
                    {
                        appliedW = m.W; appliedH = m.H; appliedHz = m.Hz;
                        if (snap.StretchFix != 0 && (m.W != snap.DeskW || m.H != snap.DeskH))
                        {
                            uint prevSc; bool scChanged;
                            Disp.EnsureStretchedScaling(out prevSc, out scChanged);
                        }
                    }
                    msg = ok ? ("已切到游戏 " + m.W + "×" + m.H + "@" + m.Hz) : ("切换失败: " + Disp.DescribeErr(rc));
                    Log.W(msg);
                }
                catch (Exception ex)
                {
                    msg = "切换异常: " + ex.Message;
                    Log.W(msg);
                }
                finally
                {
                    Interlocked.Exchange(ref busyFlag, 0);
                    SafeInvoke(delegate
                    {
                        SetActionBusy(false);
                        ResetRefreshCache();
                        Refresh2();
                        ShowToast(ok ? ("已切到 " + appliedW + "×" + appliedH + "@" + appliedHz) : msg);
                    });
                }
            });
        }

        void RefreshAllAsync(bool showFeedback)
        {
            if (Interlocked.CompareExchange(ref refreshingModes, 1, 0) != 0)
            {
                if (showFeedback) ShowToast("正在刷新显示模式，请稍候");
                return;
            }
            if (showFeedback) ShowToast("正在刷新显示模式…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Mode> fresh = null;
                try { fresh = Disp.All(showFeedback); }
                catch { fresh = new List<Mode>(); }
                finally { Interlocked.Exchange(ref refreshingModes, 0); }
                SafeInvoke(delegate
                {
                    if (!modesDirty)
                    {
                        ApplyModesToUi(fresh, true);
                    }
                    else
                    {
                        int a = cbDesk != null ? cbDesk.SelectedIndex : -1;
                        int b = cbGame != null ? cbGame.SelectedIndex : -1;
                        int dw = (a >= 0 && a < cachedModes.Count) ? cachedModes[a].W : C.DeskW;
                        int dh = (a >= 0 && a < cachedModes.Count) ? cachedModes[a].H : C.DeskH;
                        int dhz = (a >= 0 && a < cachedModes.Count) ? cachedModes[a].Hz : C.DeskHz;
                        int gw = (b >= 0 && b < cachedModes.Count) ? cachedModes[b].W : C.GameW;
                        int gh = (b >= 0 && b < cachedModes.Count) ? cachedModes[b].H : C.GameH;
                        int ghz = (b >= 0 && b < cachedModes.Count) ? cachedModes[b].Hz : C.GameHz;
                        RebindModesPreservingSelection(fresh, dw, dh, dhz, gw, gh, ghz);
                    }
                    ResetRefreshCache();
                    Refresh2();
                    if (showFeedback) ShowToast("已刷新系统显示模式（共 " + fresh.Count + " 项）");
                });
            });
        }

        void RebindModesPreservingSelection(List<Mode> list, int dw, int dh, int dhz, int gw, int gh, int ghz)
        {
            cachedModes = list ?? new List<Mode>();
            string[] items = T.FormatModes(cachedModes);
            int a = T.FindMode(cachedModes, dw, dh, dhz);
            int b = T.FindMode(cachedModes, gw, gh, ghz);
            if (a < 0) a = T.FindMode(cachedModes, dw, dh, 0);
            if (b < 0) b = T.FindMode(cachedModes, gw, gh, 0);
            if (a < 0 && cachedModes.Count > 0) a = 0;
            if (b < 0 && cachedModes.Count > 0) b = 0;

            suppressDirty = true;
            SuspendLayout();
            try
            {
                cbDesk.Items = items; cbGame.Items = items;
                cbDesk.SetSilentIndex(a);
                cbGame.SetSilentIndex(b);
            }
            finally
            {
                ResumeLayout(false);
                suppressDirty = false;
            }
            UpdateGameModeHint(cachedModes);
        }

        void FixDeviceAsync()
        {
            string configuredId = C.DeviceInstanceId;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string id = null;
                uint pb = 0;
                try
                {
                    id = Dev.FindMonitor(configuredId, true);
                    pb = id == null ? 0 : Dev.Problem(id);
                }
                catch { }
                SafeInvoke(delegate
                {
                    if (id != null && pb == 0) { ShowToast("显示器设备正常，无需修复"); return; }
                    string ps1 = System.IO.Path.Combine(Application.StartupPath, "fix-monitor.ps1");
                    if (!System.IO.File.Exists(ps1)) { ShowToast("缺少 fix-monitor.ps1"); return; }
                    try
                    {
                        string args = "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\"" + (!string.IsNullOrEmpty(id) ? " -InstanceId \"" + id + "\"" : "");
                        System.Diagnostics.Process.Start("powershell.exe", args);
                        Log.W("已启动设备修复工具（需要管理员确认）");
                        ShowToast("请在弹出的 UAC 窗口点「是」");
                    }
                    catch { ShowToast("启动失败，请手动运行 修复黑屏.bat"); }
                });
            });
        }

        void ResetRefreshCache()
        {
            lastModeVal = null;
            lastDevVal = null;
            lastGameVal = null;
            lastRunVal = null;
            lastRunTip = null;
        }

        string BuildTrayTooltip(bool isPaused, bool inGame)
        {
            string state = isPaused ? "已停止" : (inGame ? "游戏中 " + C.GameW + "×" + C.GameH : "守护中 " + C.DeskW + "×" + C.DeskH);
            string s = AppMeta.Name + " · " + state;
            if (s.Length > 63) s = s.Substring(0, 63);
            return s;
        }

        void UpdateTrayText(string text)
        {
            if (tray == null) return;
            if (text == null) text = AppMeta.Name;
            if (text.Length > 63) text = text.Substring(0, 63);
            if (text == lastTrayText) return;
            lastTrayText = text;
            try { tray.Text = text; } catch { }
        }

        void Refresh2()
        {
            bool inGame = (E != null && E.InGameMode);
            UpdateTrayText(BuildTrayTooltip(paused, inGame));
            if (!Visible) return;
            try
            {
                Mode cur;
                string modeVal = Disp.Current(out cur) ? (cur.W + "×" + cur.H + "·" + cur.Hz) : "未知";
                if (modeVal != lastModeVal || lastModeColor != T.Text)
                {
                    lastModeVal = modeVal;
                    lastModeColor = T.Text;
                    pMode.Set(modeVal, T.Text, false);
                }

                string id = Dev.FindMonitor(C.DeviceInstanceId);
                string devVal;
                Color devColor;
                if (id == null) { devVal = "未找到"; devColor = T.Err; }
                else
                {
                    uint pb = Dev.Problem(id);
                    devVal = pb == 22 ? "已禁用(22)" : (pb == 0 ? "正常" : "故障 " + pb);
                    devColor = pb == 22 ? T.Warn : (pb == 0 ? T.Ok : T.Err);
                }
                if (devVal != lastDevVal || devColor != lastDevColor)
                {
                    lastDevVal = devVal;
                    lastDevColor = devColor;
                    pDev.Set(devVal, devColor, false);
                }

                uint fgPid;
                string gameVal;
                Color gameColor;
                if (Proc.IsForegroundMatch(C.GameProc, out fgPid)) { gameVal = "前台运行"; gameColor = T.Ok; }
                else
                {
                    bool running = Proc.PidOf(C.GameProc) != 0;
                    gameVal = running ? "后台运行" : "未运行";
                    gameColor = running ? T.Accent : T.Sub;
                }
                if (gameVal != lastGameVal || gameColor != lastGameColor)
                {
                    lastGameVal = gameVal;
                    lastGameColor = gameColor;
                    pGame.Set(gameVal, gameColor, false);
                }

                string runVal;
                Color runColor;
                bool runBreath;
                string runTip;
                if (paused) { runVal = "已关闭"; runColor = T.Warn; runBreath = false; runTip = "守护已暂停，不自动切换分辨率"; }
                else if (inGame) { runVal = "游戏模式"; runColor = Color.FromArgb(120, 170, 255); runBreath = true; runTip = "当前处于游戏目标模式：" + C.GameW + "×" + C.GameH + "@" + C.GameHz; }
                else { runVal = "守护中"; runColor = T.Ok; runBreath = true; runTip = "后台守护中，目标游戏：" + C.GameProc; }

                if (runVal != lastRunVal || runColor != lastRunColor || runBreath != lastRunBreath)
                {
                    lastRunVal = runVal;
                    lastRunColor = runColor;
                    lastRunBreath = runBreath;
                    pRun.Set(runVal, runColor, runBreath);
                }
                if (runTip != lastRunTip)
                {
                    lastRunTip = runTip;
                    SetTip(pRun, runTip);
                }
            }
            catch { }
        }

        void ApplyModesToUi(List<Mode> list, bool clearDirty)
        {
            cachedModes = list ?? new List<Mode>();
            string[] items = T.FormatModes(cachedModes);
            int a = T.FindMode(cachedModes, C.DeskW, C.DeskH, C.DeskHz);
            int b = T.FindMode(cachedModes, C.GameW, C.GameH, C.GameHz);
            if (a < 0) a = T.FindMode(cachedModes, C.DeskW, C.DeskH, 0);
            if (b < 0) b = T.FindMode(cachedModes, C.GameW, C.GameH, 0);
            if (a < 0 && cachedModes.Count > 0) a = 0;
            if (b < 0 && cachedModes.Count > 0) b = 0;

            suppressDirty = true;
            SuspendLayout();
            try
            {
                cbDesk.Items = items; cbGame.Items = items;
                cbDesk.SetSilentIndex(a);
                cbGame.SetSilentIndex(b);
                if (clearDirty) SetModesDirty(false);
            }
            finally
            {
                ResumeLayout(false);
                suppressDirty = false;
            }
            UpdateGameModeHint(cachedModes);
        }

        void UpdateGameModeHint(List<Mode> all)
        {
            if (lblGameHint == null) return;
            if (all == null || all.Count == 0) all = cachedModes;
            int di = cbDesk != null ? cbDesk.SelectedIndex : -1, gi = cbGame != null ? cbGame.SelectedIndex : -1;
            int dw = C.DeskW, dh = C.DeskH, dhz = C.DeskHz, gw = C.GameW, gh = C.GameH, ghz = C.GameHz;
            if (di >= 0 && di < all.Count) { dw = all[di].W; dh = all[di].H; dhz = all[di].Hz; }
            if (gi >= 0 && gi < all.Count) { gw = all[gi].W; gh = all[gi].H; ghz = all[gi].Hz; }
            if (dw == gw && dh == gh && dhz == ghz)
            { lblGameHint.Text = "与电脑模式相同 · 进游戏不会切换画面"; lblGameHint.ForeColor = T.Warn; return; }
            bool std = Gpu.Standard(gw, gh), boost = Gpu.NeedsBoost(gw, gh, C.NvBoost);
            lblGameHint.Text = std ? "标准模式 · 驱动原生稳定支持" : (boost ? "非标准模式 · 将启用强化切换" : "非标准模式 · 使用普通切换");
            lblGameHint.ForeColor = std ? T.Ok : (boost ? T.Warn : T.Sub);
        }

        void SaveModes()
        {
            int a = cbDesk.SelectedIndex, b = cbGame.SelectedIndex;
            if (a >= 0 && a < cachedModes.Count) { C.DeskW = cachedModes[a].W; C.DeskH = cachedModes[a].H; C.DeskHz = cachedModes[a].Hz; }
            if (b >= 0 && b < cachedModes.Count) { C.GameW = cachedModes[b].W; C.GameH = cachedModes[b].H; C.GameHz = cachedModes[b].Hz; C.PrepareHz = C.GameHz; }
            if (!SaveCfg()) return;
            E.C = C;
            SetModesDirty(false);
            LayoutGpuButtons();
            if (gpuBox != null) gpuBox.Invalidate();
            UpdateGameModeHint(cachedModes);
            RestartEngineIfRunningAsync();
            Log.W("分辨率已保存 | 电脑 " + C.DeskW + "x" + C.DeskH + "@" + C.DeskHz + " | 游戏 " + C.GameW + "x" + C.GameH + "@" + C.GameHz);
            ShowToast("分辨率设置已保存");
            ResetRefreshCache();
            Refresh2();
        }

        void ApplyBehavior()
        {
            C.FocusMode = tgFocus.On ? 1 : 0;
            int v;
            if (int.TryParse(nDeb.Box.Text.Trim(), out v)) C.FocusDebounceMs = v;
            if (int.TryParse(nSet.Box.Text.Trim(), out v)) C.SettleMs = v;
            string p = Cfg.SanitizeProcList(fProcBox.Box.Text);
            if (p.Length > 0) C.GameProc = p;
            C.DeviceMode = cbDev.SelectedIndex == 1 ? "toggle" : (cbDev.SelectedIndex == 2 ? "disable" : "keep");
            if (!SaveCfg()) return;
            suppressDirty = true;
            try
            {
                nDeb.Box.Text = C.FocusDebounceMs.ToString();
                nSet.Box.Text = C.SettleMs.ToString();
                fProcBox.Box.Text = C.GameProc;
                SetBehavDirty(false);
            }
            finally { suppressDirty = false; }
            E.C = C;
            RestartEngineIfRunningAsync();
            Log.W("行为已更新 | 焦点模式 " + C.FocusMode + " | 判定 " + C.FocusDebounceMs + "ms | 稳定 " + C.SettleMs + "ms | 进程 " + C.GameProc + " | 策略 " + C.DeviceMode);
            ShowToast("行为设置已保存");
            ResetRefreshCache();
            Refresh2();
        }

        void BuildTray()
        {
            tray = new NotifyIcon { Icon = appIcon ?? SystemIcons.Application, Text = AppMeta.Name + " " + AppMeta.Ver, Visible = true };
            trayMenu = new ContextMenuStrip { Renderer = new DarkMenu() };
            ToolStripMenuItem mShow = MenuItem("显示主界面", delegate { ShowMain(); });
            mShow.Font = T.FB(9f);
            trayMenu.Items.Add(mShow);
            trayMenu.Items.Add(new ToolStripSeparator());
            mDesk = MenuItem("立即切回电脑分辨率", delegate { RestoreDeskAsync(true); });
            trayMenu.Items.Add(mDesk);
            mGame = MenuItem("立即切到游戏分辨率", delegate { ApplyGameNowAsync(); });
            trayMenu.Items.Add(mGame);
            mPause = MenuItem(paused ? "开启守护" : "关闭守护", delegate { SetGuardAsync(paused); });
            trayMenu.Items.Add(mPause);
            mAuto = MenuItem("开机自启", delegate { });
            mAuto.CheckOnClick = true; mAuto.Checked = AutoRun.IsOn();
            mAuto.Click += delegate
            {
                bool on = mAuto.Checked;
                bool prevAuto = AutoRun.IsOn();
                int prevCfg = C.AutoStart;
                C.AutoStart = on ? 1 : 0;
                if (SaveCfg())
                {
                    AutoRun.Set(on);
                    if (tgAuto != null) tgAuto.SetSilent(on);
                    Log.W(on ? "已开启开机自启" : "已关闭开机自启");
                }
                else
                {
                    C.AutoStart = prevCfg;
                    mAuto.Checked = prevAuto;
                }
            };
            trayMenu.Items.Add(mAuto);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(MenuItem("退出", delegate { realExit = true; Close(); }));
            trayMenu.Opening += delegate
            {
                if (mPause != null) mPause.Text = paused ? "开启守护" : "关闭守护";
                if (mAuto != null) mAuto.Checked = AutoRun.IsOn();
                bool isBusy = (Thread.VolatileRead(ref busyFlag) != 0);
                if (mDesk != null) mDesk.Enabled = !isBusy;
                if (mGame != null) mGame.Enabled = !isBusy;
            };
            tray.ContextMenuStrip = trayMenu;
            tray.DoubleClick += delegate { ShowMain(); };
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowMain();
            };
        }

        ToolStripMenuItem MenuItem(string t, EventHandler h)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(t) { ForeColor = T.Text };
            i.Click += h;
            return i;
        }

        void ShowMain()
        {
            hideOnStart = false;
            Show();
            if (!dwmRounded) { dwmRounded = T.RoundWindow(Handle); T.ApplyFormRegion(this, dwmRounded); }
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
            Focus();
            if (pRun != null) pRun.SetActive(true);
            if (tm != null && !tm.Enabled) tm.Start();
            ResetRefreshCache();
            Refresh2();
        }

        void HideToTray(bool silent)
        {
            if (tm != null && tm.Enabled) tm.Stop();
            if (pRun != null) pRun.SetActive(false);
            Hide();
            ShowInTaskbar = false;
            if (tray != null && !tray.Visible) tray.Visible = true;
            if (!silent && !shownBalloon)
            {
                shownBalloon = true;
                try { tray.ShowBalloonTip(1200, AppMeta.Name, "已收进托盘，后台零打扰待命", ToolTipIcon.Info); } catch { }
            }
        }

        void Cleanup()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            try { Log.Line -= OnLog; } catch { }
            try { if (E != null) E.Changed -= OnEngineChanged; } catch { }
            try { if (tm != null) { tm.Stop(); tm.Dispose(); tm = null; } } catch { }
            lock (engineOpLock)
            {
                try { if (E != null) E.Stop(); } catch { }
                try { if (E != null) E.RestoreNow(false); } catch { }
            }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } } catch { }
            try { if (trayMenu != null) { trayMenu.Dispose(); trayMenu = null; } } catch { }
            try { if (tip != null) { tip.Dispose(); tip = null; } } catch { }
            try { if (appIcon != null) { appIcon.Dispose(); appIcon = null; } } catch { }
        }

        void OnClosing(object s, FormClosingEventArgs e)
        {
            if (ShouldHideOnClose(realExit, e.CloseReason)) { e.Cancel = true; HideToTray(false); return; }
            Cleanup();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Cleanup();
            base.Dispose(disposing);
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
            T.Fill(e.Graphics, new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2), 6, Color.FromArgb(36, 43, 60));
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(38, 45, 62))) e.Graphics.DrawLine(p, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        static readonly Color Bg = Color.FromArgb(19, 23, 32), Sel = Color.FromArgb(36, 43, 60), Bd = Color.FromArgb(38, 45, 62);
        public override Color MenuItemSelected { get { return Sel; } }
        public override Color MenuBorder { get { return Bd; } }
        public override Color ToolStripDropDownBackground { get { return Bg; } }
        public override Color ImageMarginGradientBegin { get { return Bg; } }
        public override Color ImageMarginGradientMiddle { get { return Bg; } }
        public override Color ImageMarginGradientEnd { get { return Bg; } }
        public override Color MenuItemBorder { get { return Bd; } }
    }
}
