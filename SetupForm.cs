using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace akathisia
{
    public class SetupForm : Form
    {
        Cfg C;
        bool isReconfigure, dwmRounded = false;
        int page = 0, slideStep = 0;
        int refreshingModes = 0;
        Icon appIcon;
        ToolTip tip;
        Panel stepBar;
        Panel[] pages, stepDot;
        Label[] stepCap;
        Btn2 bPrev, bNext, bSkip, bRefresh;
        Combo2 cbDesk, cbGame;
        Label lblModeStatus;
        List<Mode> cachedModes = new List<Mode>();
        string autoRecommendTip = "";
        Toggle2 tgFocus, tgAuto, tgMin, tgStartGuard;
        Num2 nDeb, nSet, nProc;
        System.Windows.Forms.Timer slide;

        const int W = 660, H = 480, Pad = 28;
        internal Panel[] Pages { get { return pages; } }

        public SetupForm(Cfg c) : this(c, false) { }

        public SetupForm(Cfg c, bool reconfigure)
        {
            C = c;
            isReconfigure = reconfigure;
            Text = AppMeta.Name + (reconfigure ? " 重新配置向导" : " 初始设置向导");
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            ClientSize = new Size(W, H);
            BackColor = T.Bg;
            Font = T.F(9f);
            DoubleBuffered = true;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (appIcon != null) Icon = appIcon; } catch { }

            tip = new ToolTip { InitialDelay = 350, ReshowDelay = 120, AutoPopDelay = 6000, ShowAlways = true };

            T.AddTitleBar(this, W, Pad, AppMeta.Name + (reconfigure ? " · 重新配置" : " · 初始设置"), 12f, null, delegate { DialogResult = DialogResult.Cancel; Close(); });
            BuildSteps();
            BuildPages();
            BuildBottom();

            Load += delegate { dwmRounded = T.RoundWindow(Handle); T.ApplyFormRegion(this, dwmRounded); ShowPage(0); };
            Resize += delegate { T.ApplyFormRegion(this, dwmRounded); };
            FormClosing += delegate { Cleanup(); };
        }

        void Cleanup()
        {
            if (slide != null) { try { slide.Stop(); slide.Dispose(); } catch { } slide = null; }
            if (tip != null) { try { tip.Dispose(); } catch { } tip = null; }
            if (appIcon != null) { try { appIcon.Dispose(); } catch { } appIcon = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Cleanup();
            base.Dispose(disposing);
        }

        void SafeInvoke(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch { }
        }

        void SetTip(Control ctrl, string text)
        {
            if (tip != null && ctrl != null) tip.SetToolTip(ctrl, text);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (page > 0) ShowPage(page - 1);
                else { DialogResult = DialogResult.Cancel; Close(); }
                return true;
            }
            if (keyData == Keys.Enter)
            {
                Control ac = ActiveControl;
                if (ac is Combo2 || ac is Toggle2 || (ac is Btn2 && ac != bNext))
                    return base.ProcessCmdKey(ref msg, keyData);
                if (page < 3) ShowPage(page + 1);
                else Finish();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(T.Line, 1f)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        void BuildSteps()
        {
            int left = 84, right = W - 84, seg = (right - left) / 3;
            stepBar = new Panel { BackColor = T.Bg };
            stepBar.SetBounds(0, 46, W, 54);
            stepBar.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                for (int i = 0; i < 3; i++)
                {
                    using (Pen p = new Pen(i < page ? T.Accent : T.Line, 2f))
                    { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLine(p, left + seg * i + 12, 17, left + seg * (i + 1) - 12, 17); }
                }
            };
            Controls.Add(stepBar);

            stepDot = new Panel[4];
            stepCap = new Label[4];
            string[] names = { "欢迎", "分辨率", "行为", "启动" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i, cx = left + seg * i;
                Panel d = new Panel { BackColor = T.Bg, Cursor = Cursors.Hand };
                d.SetBounds(cx - 11, 6, 22, 22);
                d.Paint += delegate(object s, PaintEventArgs e)
                {
                    Graphics g = e.Graphics;
                    g.Clear(T.Bg);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    bool done = idx < page, cur = idx == page;
                    using (SolidBrush b = new SolidBrush((done || cur) ? T.Accent : Color.FromArgb(26, 31, 42))) g.FillEllipse(b, 1, 1, 20, 20);
                    if (cur) using (Pen p = new Pen(Color.FromArgb(90, T.Accent), 2f)) g.DrawEllipse(p, 0, 0, 21, 21);
                    if (!done && !cur) using (Pen p = new Pen(T.Line, 1.5f)) g.DrawEllipse(p, 1, 1, 19, 19);
                    T.Draw(g, (idx + 1).ToString(), T.FB(8.8f), (done || cur) ? Color.White : T.Dim, new Rectangle(1, 1, 20, 20), ContentAlignment.MiddleCenter);
                };
                d.Click += delegate { if (idx != page) ShowPage(idx); };
                stepBar.Controls.Add(d);
                stepDot[i] = d;
                SetTip(d, "跳转到步骤 " + (idx + 1) + "：" + names[idx]);

                Label cap = T.AddLabel(stepBar, names[i], T.F(8.3f), T.Dim, cx - 44, 30, 88, 18, ContentAlignment.MiddleCenter);
                cap.Cursor = Cursors.Hand;
                cap.Click += delegate { if (idx != page) ShowPage(idx); };
                stepCap[i] = cap;
                SetTip(cap, "跳转到步骤 " + (idx + 1) + "：" + names[idx]);
            }
        }

        void BuildPages()
        {
            pages = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                Panel p = new Panel { BackColor = T.Bg, Visible = false };
                p.SetBounds(Pad, 106, W - Pad * 2, H - 164);
                Controls.Add(p);
                pages[i] = p;
            }
            Page1(pages[0]); Page2(pages[1]); Page3(pages[2]); Page4(pages[3]);
        }

        void Title(Control p, string t, string sub)
        {
            T.AddLabel(p, t, T.FB(15f), T.Text, 0, 2, W - Pad * 2, 28, ContentAlignment.TopLeft);
            T.AddLabel(p, sub, T.F(8.8f), T.Sub, 0, 32, W - Pad * 2, 20, ContentAlignment.TopLeft);
        }

        void Hint(Control p, int x, int y, int w, int h, string head, string body, Color tone)
        {
            Panel box = new Panel { BackColor = T.Bg };
            box.SetBounds(x, y, w, h);
            box.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                Rectangle r = new Rectangle(0, 0, box.Width - 1, box.Height - 1);
                T.Fill(g, r, 10, T.Card);
                T.FillAccentBar(g, r, 10, tone);
                T.Stroke(g, r, 10, T.Line, 1f);
                T.Draw(g, head, T.FB(9.2f), T.Text, new Rectangle(16, 10, box.Width - 28, 20), ContentAlignment.MiddleLeft);
                TextRenderer.DrawText(g, body, T.F(8.3f), new Rectangle(16, 32, box.Width - 28, box.Height - 40), T.Sub,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            };
            p.Controls.Add(box);
        }

        void Page1(Panel p)
        {
            int cw = W - Pad * 2, half = (cw - 12) / 2;
            Title(p, "欢迎使用 " + AppMeta.Name, "只在游戏前台时切换分辨率，切出或退出立刻还原。");
            Hint(p, 0, 62, half, 94, "它是怎么判断的",
                "仅读取「前台窗口属于哪个进程」，不打开游戏进程、不注入、不改游戏文件。默认进程 VALORANT-Win64-Shipping。", T.Accent);
            Hint(p, half + 12, 62, half, 94, "它不会做什么",
                "不读内存、不写游戏目录、不挂键鼠钩子、完全离线不联网。全部操作走 Windows 原生显示接口。", T.Ok);

            Mode cur;
            string curText = Disp.Current(out cur) ? (cur.W + "×" + cur.H + " @ " + cur.Hz + " Hz") : "未检测到";
            string monId = Dev.FindMonitor(C.DeviceInstanceId, true);
            uint monPb = monId == null ? 0 : Dev.Problem(monId);
            string monText = monId == null ? "未找到" : (monPb == 22 ? "已禁用(22，进主界面可一键修复)" : (monPb == 0 ? "正常" : "异常(" + monPb + ")"));
            Hint(p, 0, 168, cw, 102, "当前环境快速检测",
                "当前桌面：" + curText + "   ·   输出显卡：" + Gpu.Name() + "\n显示器设备：" + monText + "   ·   全屏 / 窗口化全屏均已自动适配拉伸（建议纵横比选「填充」）",
                monPb != 0 ? T.Warn : T.Accent2);
        }

        void Page2(Panel p)
        {
            int cw = W - Pad * 2, half = (cw - 12) / 2;
            Title(p, "选择分辨率", "已自动读取当前桌面分辨率，并优先匹配常见拉伸分辨率。");

            Sub s1 = new Sub { Caption = "①  电脑 · 平时使用", Tone = T.Accent, FillColor = T.Card };
            s1.SetBounds(0, 66, half, 104); p.Controls.Add(s1);
            cbDesk = new Combo2(); cbDesk.SetBounds(14, 38, half - 28, 36);
            cbDesk.Changed += delegate { UpdateModeStatus(); }; s1.Controls.Add(cbDesk);

            Sub s2 = new Sub { Caption = "②  游戏 · 进游戏切换", Tone = T.Accent2, FillColor = T.Card };
            s2.SetBounds(half + 12, 66, half, 104); p.Controls.Add(s2);
            cbGame = new Combo2(); cbGame.SetBounds(14, 38, half - 28, 36);
            cbGame.Changed += delegate { UpdateModeStatus(); }; s2.Controls.Add(cbGame);

            bRefresh = T.AddBtn(p, 1, "重新读取列表", 0, 182, 116, 32, delegate { FillModesAsync(); });
            SetTip(bRefresh, "后台重新向显卡驱动枚举可用显示模式");
            lblModeStatus = T.AddLabel(p, "", T.F(8.3f), T.Sub, 128, 182, cw - 128, 36, ContentAlignment.TopLeft);
            T.AddLabel(p, "建议：左侧保持原生桌面分辨率（如 1920×1080），右侧选拉伸分辨率（如 1568×1080 或 1440×1080）。\n若列表缺少目标拉伸分辨率，请先在显卡控制面板创建自定义分辨率，再点上方「重新读取列表」。",
                T.F(8.2f), T.Dim, 0, 228, cw, 44, ContentAlignment.TopLeft);
            ApplyModes(Disp.All(false));
        }

        void Page3(Panel p)
        {
            int cw = W - Pad * 2;
            Title(p, "行为设置", "决定何时切换及目标进程。默认值适用于绝大多数情况。");
            Row2 r = new Row2("切出游戏就恢复", "关闭后只在游戏进程退出时才恢复电脑分辨率", C.FocusMode != 0, cw) { Left = 0, Top = 66 };
            p.Controls.Add(r); tgFocus = r.Sw;

            T.AddCap(p, "判定延迟 (ms)", 0, 128, 150);
            nDeb = new Num2(C.FocusDebounceMs.ToString(), 150) { Left = 0, Top = 146 }; p.Controls.Add(nDeb);

            T.AddCap(p, "稳定期 (ms)", 164, 128, 150);
            nSet = new Num2(C.SettleMs.ToString(), 150) { Left = 164, Top = 146 }; p.Controls.Add(nSet);

            T.AddCap(p, "游戏进程名（不含 .exe，多个用逗号分隔）", 0, 198, cw);
            nProc = new Num2(C.GameProc, 360) { Left = 0, Top = 216 };
            nProc.Box.Font = T.F(9f); p.Controls.Add(nProc);

            T.AddLabel(p, "任务管理器 → 详细信息 里可查看进程名。VALORANT 国服是 VALORANT-Win64-Shipping。",
                T.F(8.2f), T.Dim, 0, 260, cw, 20, ContentAlignment.TopLeft);
        }

        void Page4(Panel p)
        {
            int cw = W - Pad * 2;
            Title(p, "启动选项", "最后一步，决定自启与初始守护行为。");
            Row2 r1 = new Row2("开机自动启动", "登录 Windows 后在托盘静默运行，不弹界面", isReconfigure ? AutoRun.IsOn() : (C.AutoStart != 0), cw) { Left = 0, Top = 64 };
            p.Controls.Add(r1); tgAuto = r1.Sw;
            Row2 r2 = new Row2("启动时最小化", "启动后直接收进右下角托盘图标", C.StartMinimized != 0, cw) { Left = 0, Top = 118 };
            p.Controls.Add(r2); tgMin = r2.Sw;
            Row2 r3 = new Row2("启动后自动开启守护", "关闭后程序只在托盘待命，需要手动点开关才开始工作", C.StartGuard != 0, cw) { Left = 0, Top = 172 };
            p.Controls.Add(r3); tgStartGuard = r3.Sw;
            Hint(p, 0, 230, cw, 64, "配置保存在程序同目录",
                "akathisia-v.ini 保存设置，akathisia-v.log 记录运行日志。以后想改，双击托盘图标即可。", T.Accent);
        }

        void BuildBottom()
        {
            Panel foot = new Panel { BackColor = T.Bg };
            foot.SetBounds(0, H - 58, W, 58);
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.Clear(T.Bg);
                using (Pen p = new Pen(T.Line, 1f)) e.Graphics.DrawLine(p, Pad, 0, W - Pad, 0);
            };
            Controls.Add(foot);
            foot.BringToFront();

            T.AddLabel(foot, AppMeta.Author + " · v" + AppMeta.Ver + " · " + AppMeta.BuildDate, T.F(8f), T.Dim, Pad, 21, 230, 18, ContentAlignment.TopLeft);
            bPrev = T.AddBtn(foot, 1, "上一步", Pad, 13, 88, 34, delegate { if (page > 0) ShowPage(page - 1); });
            SetTip(bPrev, "返回上一步（快捷键 Esc）");
            bSkip = T.AddBtn(foot, 3, isReconfigure ? "取消" : "跳过，用默认值", 0, 13, isReconfigure ? 72 : 128, 34, delegate
            {
                if (isReconfigure) { DialogResult = DialogResult.Cancel; Close(); }
                else FinishDefaults();
            });
            bNext = T.AddBtn(foot, 0, "下一步", 0, 13, 108, 34, delegate { if (page < 3) ShowPage(page + 1); else Finish(); });
            SetTip(bNext, "继续或完成设置（快捷键 Enter）");
        }

        void ShowPage(int n)
        {
            if (n < 0 || n > 3) return;
            page = n;
            for (int i = 0; i < 4; i++)
            {
                pages[i].Visible = (i == n);
                stepCap[i].ForeColor = (i == n) ? T.Text : (i < n ? T.Sub : T.Dim);
                stepDot[i].Invalidate();
            }
            if (stepBar != null) stepBar.Invalidate();
            bPrev.Visible = (n > 0);
            bNext.Text = (n == 3) ? (isReconfigure ? "保存设置" : "开始使用") : "下一步";
            bNext.Width = (n == 3) ? 116 : 100;
            bNext.Left = W - Pad - bNext.Width;
            bSkip.Text = isReconfigure ? "取消" : ((n == 3) ? "跳过" : "跳过，用默认值");
            bSkip.Width = isReconfigure ? 72 : ((n == 3) ? 72 : 124);
            bSkip.Left = bNext.Left - 10 - bSkip.Width;
            foreach (Control c in bPrev.Parent.Controls)
                if (c is Label) c.Left = bPrev.Visible ? (bPrev.Right + 14) : Pad;

            try
            {
                Panel cur = pages[n];
                cur.Top = 116; cur.Visible = true;
                if (slide != null) { slide.Stop(); slide.Dispose(); slide = null; }
                slideStep = 0;
                slide = new System.Windows.Forms.Timer { Interval = 12 };
                slide.Tick += delegate
                {
                    if (IsDisposed || cur.IsDisposed || slide == null) return;
                    slideStep++;
                    int y = 116 - (int)(10 * (slideStep / 5.0));
                    if (y <= 106) { y = 106; slide.Stop(); slide.Dispose(); slide = null; }
                    cur.Top = y;
                };
                slide.Start();
            }
            catch { }
            Validate();
        }

        void FillModesAsync()
        {
            if (Interlocked.CompareExchange(ref refreshingModes, 1, 0) != 0) return;
            if (bRefresh != null) { bRefresh.Enabled = false; bRefresh.Text = "读取中…"; }
            if (lblModeStatus != null) { lblModeStatus.Text = "正在向显卡驱动读取可用显示模式…"; lblModeStatus.ForeColor = T.Sub; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Mode> fresh = null;
                try { fresh = Disp.All(true); }
                catch { fresh = new List<Mode>(); }
                finally { Interlocked.Exchange(ref refreshingModes, 0); }
                SafeInvoke(delegate
                {
                    if (bRefresh != null) { bRefresh.Enabled = true; bRefresh.Text = "重新读取列表"; }
                    ApplyModes(fresh);
                });
            });
        }

        void ApplyModes(List<Mode> list)
        {
            cachedModes = list ?? new List<Mode>();
            string[] items = T.FormatModes(cachedModes);

            int a = T.FindMode(cachedModes, C.DeskW, C.DeskH, C.DeskHz);
            if (a < 0) a = T.FindMode(cachedModes, C.DeskW, C.DeskH, 0);
            if (a < 0) { Mode cur; if (Disp.Current(out cur)) a = T.FindMode(cachedModes, cur.W, cur.H, cur.Hz); }
            if (a < 0 && cachedModes.Count > 0) a = 0;

            int b = T.FindMode(cachedModes, C.GameW, C.GameH, C.GameHz);
            if (b < 0) b = T.FindMode(cachedModes, C.GameW, C.GameH, 0);
            autoRecommendTip = "";
            if (!isReconfigure && a >= 0 && a < cachedModes.Count)
            {
                Mode picked; string reason;
                if (Cfg.PickRecommendedGame(cachedModes, cachedModes[a], out picked, out reason))
                {
                    if (b < 0 || (cachedModes[b].W == cachedModes[a].W && cachedModes[b].H == cachedModes[a].H))
                    { int rb = T.FindMode(cachedModes, picked.W, picked.H, picked.Hz); if (rb >= 0) { b = rb; autoRecommendTip = reason; } }
                    else if (cachedModes[b].W == picked.W && cachedModes[b].H == picked.H)
                        autoRecommendTip = reason;
                }
            }
            if (b < 0 && cachedModes.Count > 0) b = a >= 0 ? a : 0;

            SuspendLayout();
            try
            {
                cbDesk.Items = items; cbGame.Items = items;
                cbDesk.SetSilentIndex(a); cbGame.SetSilentIndex(b);
            }
            finally { ResumeLayout(false); }
            UpdateModeStatus();
        }

        void UpdateModeStatus()
        {
            if (lblModeStatus == null) return;
            int a = cbDesk.SelectedIndex, b = cbGame.SelectedIndex;
            if (a < 0 || a >= cachedModes.Count || b < 0 || b >= cachedModes.Count)
            { lblModeStatus.Text = "未读取到有效显示模式，请检查显卡驱动。"; lblModeStatus.ForeColor = T.Err; return; }
            Mode md = cachedModes[a], mg = cachedModes[b];
            if (md.W == mg.W && md.H == mg.H && md.Hz == mg.Hz)
            { lblModeStatus.Text = "提示：电脑与游戏模式完全相同，进游戏将不会切换画面（右侧请选拉伸分辨率）。"; lblModeStatus.ForeColor = T.Warn; return; }
            bool std = Gpu.Standard(mg.W, mg.H), boost = Gpu.NeedsBoost(mg.W, mg.H, C.NvBoost);
            string head = autoRecommendTip.Length > 0 ? (autoRecommendTip + " · ") : "";
            lblModeStatus.Text = head + (std ? "标准显示模式，驱动原生稳定支持。" : (boost ? "非标准拉伸模式，已自动开启 N 卡强化切换与二次校验。" : "非标准拉伸模式，将按标准流程切换。"));
            lblModeStatus.ForeColor = std ? T.Ok : (boost ? T.Warn : T.Sub);
        }

        void FinishDefaults()
        {
            try
            {
                Cfg def = Cfg.CreateDefault();
                string err;
                if (!def.TrySave(out err)) { MessageBox.Show("保存配置失败（请勿放在只读目录）：" + err, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                AutoRun.Set(def.AutoStart != 0);
                Log.W("跳过向导，已写入智能默认配置 | 电脑 " + def.DeskW + "x" + def.DeskH + "@" + def.DeskHz + " | 游戏 " + def.GameW + "x" + def.GameH + "@" + def.GameHz);
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex) { MessageBox.Show("保存配置失败：" + ex.Message, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void Finish()
        {
            try
            {
                int a = cbDesk.SelectedIndex, b = cbGame.SelectedIndex;
                if (a >= 0 && a < cachedModes.Count && b >= 0 && b < cachedModes.Count)
                {
                    Mode md = cachedModes[a], mg = cachedModes[b];
                    if (md.W == mg.W && md.H == mg.H && md.Hz == mg.Hz)
                    {
                        if (MessageBox.Show("电脑与游戏分辨率完全相同（" + md.W + "×" + md.H + "@" + md.Hz + "），进游戏将不会切换画面。\n\n确定仍要保存吗？",
                            AppMeta.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        {
                            ShowPage(1);
                            return;
                        }
                    }
                    C.DeskW = md.W; C.DeskH = md.H; C.DeskHz = md.Hz;
                    C.GameW = mg.W; C.GameH = mg.H; C.GameHz = mg.Hz; C.PrepareHz = mg.Hz;
                }

                int debVal, setVal;
                if (!int.TryParse(nDeb.Box.Text.Trim(), out debVal))
                {
                    MessageBox.Show("「判定延迟」请输入有效的整数毫秒值。", AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    ShowPage(2); nDeb.Box.Focus(); return;
                }
                if (!int.TryParse(nSet.Box.Text.Trim(), out setVal))
                {
                    MessageBox.Show("「稳定期」请输入有效的整数毫秒值。", AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    ShowPage(2); nSet.Box.Focus(); return;
                }
                string pr = Cfg.SanitizeProcList(nProc.Box.Text);
                if (pr.Length == 0)
                {
                    MessageBox.Show("请至少填写一个有效的游戏进程名（不含 .exe）。", AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    ShowPage(2); nProc.Box.Focus(); return;
                }

                C.FocusMode = tgFocus.On ? 1 : 0;
                C.FocusDebounceMs = debVal;
                C.SettleMs = setVal;
                C.GameProc = pr;
                C.AutoStart = tgAuto.On ? 1 : 0;
                C.StartMinimized = tgMin.On ? 1 : 0;
                C.StartGuard = tgStartGuard.On ? 1 : 0;

                string err;
                if (!C.TrySave(out err)) { MessageBox.Show("保存配置失败（请确认程序目录有写入权限）：" + err, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                AutoRun.Set(tgAuto.On);
                Log.W("配置完成 | 电脑 " + C.DeskW + "x" + C.DeskH + "@" + C.DeskHz + " | 游戏 " + C.GameW + "x" + C.GameH + "@" + C.GameHz + " | 自启 " + C.AutoStart);
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex) { MessageBox.Show("保存配置失败：" + ex.Message, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }
}
