using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace akathisia
{
    public class SetupForm : Form
    {
        Cfg C;
        int page = 0;
        bool dwmRounded = false;
        Panel[] pages;
        Label[] stepCap;
        Panel[] stepDot;
        Btn2 bPrev, bNext, bSkip;
        Combo2 cbDesk, cbGame;
        Toggle2 tgFocus, tgAuto, tgMin, tgStartGuard;
        Num2 nDeb, nSet, nProc;
        Timer slide;
        int slideStep = 0;

        const int W = 660, H = 470, Pad = 28;

        public SetupForm(Cfg c)
        {
            C = c;
            Text = AppMeta.Name + " 设置向导";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(W, H);
            BackColor = T.Bg;
            Font = T.F(9f);
            DoubleBuffered = true;

            BuildTop();
            BuildSteps();
            BuildPages();
            BuildBottom();

            Load += delegate
            {
                dwmRounded = T.RoundWindow(Handle);
                RoundMe();
                ShowPage(0);
            };
            Resize += delegate { RoundMe(); };
            FormClosing += delegate
            {
                if (slide != null) { slide.Stop(); slide.Dispose(); slide = null; }
            };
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
                using (GraphicsPath p = T.Round(new Rectangle(0, 0, Width, Height), 12))
                    Region = new Region(p);
            }
            catch { }
        }

        void BuildTop()
        {
            Panel bar = new Panel();
            bar.SetBounds(0, 0, W, 44);
            bar.BackColor = T.Bg;
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                T.FillGradIcon(g, new Rectangle(Pad, 11, 22, 22));
                T.Draw(g, AppMeta.Name + " · 初始设置", T.FB(12f), T.Text, new Rectangle(Pad + 30, 9, 260, 26), ContentAlignment.MiddleLeft);
                using (Pen p = new Pen(T.Line, 1f)) g.DrawLine(p, 0, 43, W, 43);
            };
            bar.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.Drag(this); };
            Controls.Add(bar);

            Btn2 x = new Btn2(); x.Style = 3; x.DangerHover = true; x.Text = "✕"; x.Width = 34; x.Height = 28;
            x.Left = W - Pad - 34; x.Top = 8;
            x.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            bar.Controls.Add(x);
        }

        void BuildSteps()
        {
            int left = 84, right = W - 84;
            int seg = (right - left) / 3;

            Panel sp = new Panel();
            sp.SetBounds(0, 46, W, 54);
            sp.BackColor = T.Bg;
            sp.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                for (int i = 0; i < 3; i++)
                {
                    int x1 = left + seg * i + 12, x2 = left + seg * (i + 1) - 12;
                    using (Pen p = new Pen(i < page ? T.Accent : T.Line, 2f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, x1, 17, x2, 17);
                    }
                }
            };
            Controls.Add(sp);

            stepDot = new Panel[4];
            stepCap = new Label[4];
            string[] names = { "欢迎", "分辨率", "行为", "启动" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                int cx = left + seg * i;
                Panel d = new Panel();
                d.SetBounds(cx - 11, 6, 22, 22);
                d.BackColor = T.Bg;
                d.Paint += delegate(object s, PaintEventArgs e)
                {
                    Graphics g = e.Graphics;
                    g.Clear(T.Bg);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    bool done = idx < page;
                    bool cur = idx == page;
                    Color fill = (done || cur) ? T.Accent : Color.FromArgb(26, 31, 42);
                    using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, 1, 1, 20, 20);
                    if (cur)
                        using (Pen p = new Pen(Color.FromArgb(90, T.Accent), 2f)) g.DrawEllipse(p, 0, 0, 21, 21);
                    if (!done && !cur)
                        using (Pen p = new Pen(T.Line, 1.5f)) g.DrawEllipse(p, 1, 1, 19, 19);
                    T.Draw(g, (idx + 1).ToString(), T.FB(8.8f), (done || cur) ? Color.White : T.Dim,
                        new Rectangle(1, 1, 20, 20), ContentAlignment.MiddleCenter);
                };
                sp.Controls.Add(d);
                stepDot[i] = d;

                Label l = new Label();
                l.Text = names[i];
                l.Font = T.F(8.3f);
                l.TextAlign = ContentAlignment.MiddleCenter;
                l.SetBounds(cx - 44, 30, 88, 18);
                l.BackColor = Color.Transparent;
                l.ForeColor = T.Dim;
                sp.Controls.Add(l);
                stepCap[i] = l;
            }
        }

        void BuildPages()
        {
            pages = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                Panel p = new Panel();
                p.SetBounds(Pad, 106, W - Pad * 2, H - 106 - 58);
                p.BackColor = T.Bg;
                p.Visible = false;
                Controls.Add(p);
                pages[i] = p;
            }
            Page1(pages[0]);
            Page2(pages[1]);
            Page3(pages[2]);
            Page4(pages[3]);
        }

        void Title(Control p, string t, string sub)
        {
            Label a = new Label();
            a.Text = t; a.Font = T.FB(15f); a.ForeColor = T.Text;
            a.SetBounds(0, 2, W - Pad * 2, 28); a.BackColor = Color.Transparent;
            p.Controls.Add(a);

            Label b = new Label();
            b.Text = sub; b.Font = T.F(8.8f); b.ForeColor = T.Sub;
            b.SetBounds(0, 32, W - Pad * 2, 20); b.BackColor = Color.Transparent;
            p.Controls.Add(b);
        }

        void Hint(Control p, int x, int y, int w, int h, string head, string body, Color tone)
        {
            Panel box = new Panel();
            box.SetBounds(x, y, w, h);
            box.BackColor = T.Bg;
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
            int cw = W - Pad * 2;
            int half = (cw - 12) / 2;
            Title(p, "欢迎使用 " + AppMeta.Name, "只在游戏前台时切换分辨率，切出或退出立刻还原。");

            Hint(p, 0, 66, half, 102, "它是怎么判断的",
                "仅读取「前台窗口属于哪个进程」，不打开游戏进程、不注入、不改游戏文件。默认进程为 VALORANT-Win64-Shipping。", T.Accent);

            Hint(p, half + 12, 66, half, 102, "它不会做什么",
                "不读内存、不写游戏目录、不挂钩子、不联网。全部动作走 Windows 自带显示模式切换。", T.Ok);

            Hint(p, 0, 180, cw, 82, "开始之前请确认",
                "① 桌面与游戏两个分辨率在系统里都已存在（显卡控制面板可建自定义分辨率）\n② 游戏内保持「窗口化全屏」+ 纵横比「填充」，由本工具负责分辨率切换", T.Warn);
        }

        void Page2(Panel p)
        {
            int cw = W - Pad * 2;
            int half = (cw - 12) / 2;
            Title(p, "选择分辨率", "列表来自系统当前支持的 32 位显示模式。");

            Sub s1 = new Sub();
            s1.Caption = "①  电脑 · 平时使用";
            s1.Tone = T.Accent;
            s1.FillColor = T.Card;
            s1.SetBounds(0, 68, half, 108);
            p.Controls.Add(s1);
            cbDesk = new Combo2();
            cbDesk.SetBounds(14, 40, half - 28, 36);
            s1.Controls.Add(cbDesk);

            Sub s2 = new Sub();
            s2.Caption = "②  游戏 · 进游戏切换";
            s2.Tone = T.Accent2;
            s2.FillColor = T.Card;
            s2.SetBounds(half + 12, 68, half, 108);
            p.Controls.Add(s2);
            cbGame = new Combo2();
            cbGame.SetBounds(14, 40, half - 28, 36);
            s2.Controls.Add(cbGame);

            Btn2 rf = new Btn2(); rf.Style = 1; rf.Text = "重新读取列表"; rf.Width = 116; rf.Height = 32;
            rf.Left = 0; rf.Top = 190;
            rf.Click += delegate { FillModes(); };
            p.Controls.Add(rf);

            Label tip = new Label();
            tip.Text = "建议：电脑用原生分辨率（如 1920×1080），游戏用你习惯的拉伸分辨率（如 1568×1080）。";
            tip.Font = T.F(8.3f); tip.ForeColor = T.Dim;
            tip.SetBounds(0, 234, cw, 34); tip.BackColor = Color.Transparent;
            p.Controls.Add(tip);

            FillModes();
        }

        void Page3(Panel p)
        {
            int cw = W - Pad * 2;
            Title(p, "行为设置", "决定何时切换及目标进程。默认值适用于绝大多数情况。");

            Row2 r = new Row2("切出游戏就恢复", "关闭后只在游戏进程退出时才恢复电脑分辨率", C.FocusMode != 0, cw);
            r.Left = 0; r.Top = 66;
            p.Controls.Add(r);
            tgFocus = r.Sw;

            Cap(p, "判定延迟 (ms)", 0, 128, 150);
            nDeb = new Num2(C.FocusDebounceMs.ToString(), 150);
            nDeb.Left = 0; nDeb.Top = 146; p.Controls.Add(nDeb);

            Cap(p, "稳定期 (ms)", 164, 128, 150);
            nSet = new Num2(C.SettleMs.ToString(), 150);
            nSet.Left = 164; nSet.Top = 146; p.Controls.Add(nSet);

            Cap(p, "游戏进程名（不含 .exe，多个用逗号分隔）", 0, 198, cw);
            nProc = new Num2(C.GameProc, 360);
            nProc.Left = 0; nProc.Top = 216; nProc.Box.Font = T.F(9f); p.Controls.Add(nProc);

            Label tip = new Label();
            tip.Text = "任务管理器 → 详细信息 里可查看进程名。VALORANT 国服是 VALORANT-Win64-Shipping。";
            tip.Font = T.F(8.2f); tip.ForeColor = T.Dim;
            tip.SetBounds(0, 260, cw, 20); tip.BackColor = Color.Transparent;
            p.Controls.Add(tip);
        }

        void Page4(Panel p)
        {
            int cw = W - Pad * 2;
            Title(p, "启动选项", "最后一步，决定自启与初始守护行为。");

            Row2 r1 = new Row2("开机自动启动", "登录 Windows 后在托盘静默运行，不弹界面", C.AutoStart != 0, cw);
            r1.Left = 0; r1.Top = 64;
            p.Controls.Add(r1);
            tgAuto = r1.Sw;

            Row2 r2 = new Row2("启动时最小化", "启动后直接收进右下角托盘图标", C.StartMinimized != 0, cw);
            r2.Left = 0; r2.Top = 118;
            p.Controls.Add(r2);
            tgMin = r2.Sw;

            Row2 r3 = new Row2("启动后自动开启守护", "关闭后程序只在托盘待命，需要手动点开关才开始工作", C.StartGuard != 0, cw);
            r3.Left = 0; r3.Top = 172;
            p.Controls.Add(r3);
            tgStartGuard = r3.Sw;

            Hint(p, 0, 230, cw, 64, "配置保存在程序同目录",
                "akathisia-v.ini 保存设置，akathisia-v.log 记录运行日志。以后想改，双击托盘图标即可。", T.Accent);
        }

        void Cap(Control p, string t, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = t; l.Font = T.F(8.1f); l.ForeColor = T.Dim;
            l.SetBounds(x, y, w, 16); l.BackColor = Color.Transparent;
            p.Controls.Add(l);
        }

        void BuildBottom()
        {
            Panel foot = new Panel();
            foot.SetBounds(0, H - 58, W, 58);
            foot.BackColor = T.Bg;
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(T.Bg);
                using (Pen p = new Pen(T.Line, 1f)) g.DrawLine(p, Pad, 0, W - Pad, 0);
            };
            Controls.Add(foot);
            foot.BringToFront();

            Label ver = new Label();
            ver.Text = AppMeta.Author + " · v" + AppMeta.Ver + " · " + AppMeta.BuildDate;
            ver.Font = T.F(8f); ver.ForeColor = T.Dim;
            ver.SetBounds(Pad, 21, 230, 18); ver.BackColor = Color.Transparent;
            foot.Controls.Add(ver);

            bPrev = new Btn2(); bPrev.Style = 1; bPrev.Text = "上一步"; bPrev.Width = 88; bPrev.Height = 34;
            bPrev.Left = Pad; bPrev.Top = 13;
            bPrev.Click += delegate { if (page > 0) ShowPage(page - 1); };
            foot.Controls.Add(bPrev);

            bSkip = new Btn2(); bSkip.Style = 3; bSkip.Text = "跳过，用默认值"; bSkip.Width = 128; bSkip.Height = 34;
            bSkip.Top = 13;
            bSkip.Click += delegate { FinishDefaults(); };
            foot.Controls.Add(bSkip);

            bNext = new Btn2(); bNext.Style = 0; bNext.Text = "下一步"; bNext.Width = 108; bNext.Height = 34;
            bNext.Top = 13;
            bNext.Click += delegate
            {
                if (page < 3) { ShowPage(page + 1); return; }
                Finish();
            };
            foot.Controls.Add(bNext);
        }

        void ShowPage(int n)
        {
            page = n;
            for (int i = 0; i < 4; i++)
            {
                pages[i].Visible = (i == n);
                stepCap[i].ForeColor = (i == n) ? T.Text : (i < n ? T.Sub : T.Dim);
                stepDot[i].Invalidate();
            }
            bPrev.Visible = (n > 0);
            bNext.Text = (n == 3) ? "开始使用" : "下一步";
            bNext.Width = (n == 3) ? 116 : 100;
            bNext.Left = W - Pad - bNext.Width;
            bSkip.Text = (n == 3) ? "跳过" : "跳过，用默认值";
            bSkip.Width = (n == 3) ? 72 : 124;
            bSkip.Left = bNext.Left - 10 - bSkip.Width;

            foreach (Control c in bPrev.Parent.Controls)
            {
                if (c is Label) c.Left = bPrev.Visible ? (bPrev.Right + 14) : Pad;
            }

            try
            {
                Panel cur = pages[n];
                cur.Top = 106 + 10;
                cur.Visible = true;
                if (slide != null) { slide.Stop(); slide.Dispose(); slide = null; }
                slideStep = 0;
                slide = new Timer(); slide.Interval = 12;
                slide.Tick += delegate
                {
                    slideStep++;
                    int y = 106 + 10 - (int)(10 * (slideStep / 5.0));
                    if (y <= 106) { y = 106; slide.Stop(); slide.Dispose(); slide = null; }
                    cur.Top = y;
                };
                slide.Start();
            }
            catch { }
            Validate();
        }

        void FillModes()
        {
            List<Mode> all = Disp.All();
            string[] items = new string[all.Count];
            for (int i = 0; i < all.Count; i++)
                items[i] = all[i].W + " × " + all[i].H + "  ·  " + all[i].Hz + " Hz";
            cbDesk.Items = items;
            cbGame.Items = items;
            int a = Find(all, C.DeskW, C.DeskH, C.DeskHz);
            int b = Find(all, C.GameW, C.GameH, C.GameHz);
            if (a < 0) a = Find(all, C.DeskW, C.DeskH, 0);
            if (b < 0) b = Find(all, C.GameW, C.GameH, 0);
            if (a < 0 && all.Count > 0) a = 0;
            if (b < 0 && all.Count > 0) b = all.Count > 1 ? 1 : 0;
            cbDesk.SetSilentIndex(a);
            cbGame.SetSilentIndex(b);
        }

        int Find(List<Mode> all, int w, int h, int hz)
        {
            for (int i = 0; i < all.Count; i++)
                if (all[i].W == w && all[i].H == h && (hz == 0 || all[i].Hz == hz)) return i;
            return -1;
        }

        void FinishDefaults()
        {
            try
            {
                Cfg def = new Cfg();
                Mode cur;
                if (Disp.Current(out cur))
                {
                    def.DeskW = cur.W; def.DeskH = cur.H; def.DeskHz = cur.Hz;
                }
                def.Save();
                AutoRun.Set(def.AutoStart != 0);
                Log.W("跳过向导，已写入默认配置 | 电脑 " + def.DeskW + "x" + def.DeskH + "@" + def.DeskHz + " | 游戏 " + def.GameW + "x" + def.GameH + "@" + def.GameHz);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存配置失败：" + ex.Message, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void Finish()
        {
            try
            {
                List<Mode> all = Disp.All();
                int a = cbDesk.SelectedIndex, b = cbGame.SelectedIndex;
                if (a >= 0 && a < all.Count) { C.DeskW = all[a].W; C.DeskH = all[a].H; C.DeskHz = all[a].Hz; }
                if (b >= 0 && b < all.Count) { C.GameW = all[b].W; C.GameH = all[b].H; C.GameHz = all[b].Hz; }

                C.FocusMode = tgFocus.On ? 1 : 0;
                int v;
                if (int.TryParse(nDeb.Box.Text.Trim(), out v)) C.FocusDebounceMs = v;
                if (int.TryParse(nSet.Box.Text.Trim(), out v)) C.SettleMs = v;
                string pr = Cfg.SanitizeProcList(nProc.Box.Text);
                if (pr.Length > 0) C.GameProc = pr;

                C.AutoStart = tgAuto.On ? 1 : 0;
                C.StartMinimized = tgMin.On ? 1 : 0;
                C.StartGuard = tgStartGuard.On ? 1 : 0;

                C.Save();
                AutoRun.Set(tgAuto.On);
                Log.W("配置完成 | 电脑 " + C.DeskW + "x" + C.DeskH + "@" + C.DeskHz + " | 游戏 " + C.GameW + "x" + C.GameH + "@" + C.GameHz + " | 自启 " + C.AutoStart);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存配置失败：" + ex.Message, AppMeta.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
