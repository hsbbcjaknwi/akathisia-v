using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace akathisia
{
    public static class Native
    {
        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);
        public static void Drag(Form f)
        {
            try { ReleaseCapture(); SendMessage(f.Handle, 0xA1, 0x2, 0); } catch { }
        }
    }

    public static class T
    {
        public static readonly Color Bg = Color.FromArgb(11, 13, 19);
        public static readonly Color Card = Color.FromArgb(19, 23, 32);
        public static readonly Color CardHi = Color.FromArgb(24, 29, 40);
        public static readonly Color Inset = Color.FromArgb(13, 16, 23);
        public static readonly Color Line = Color.FromArgb(34, 40, 56);
        public static readonly Color LineHi = Color.FromArgb(58, 68, 94);
        public static readonly Color Text = Color.FromArgb(236, 239, 246);
        public static readonly Color Sub = Color.FromArgb(148, 158, 180);
        public static readonly Color Dim = Color.FromArgb(96, 106, 128);
        public static readonly Color Accent = Color.FromArgb(79, 140, 255);
        public static readonly Color Accent2 = Color.FromArgb(126, 96, 255);
        public static readonly Color Ok = Color.FromArgb(52, 211, 153);
        public static readonly Color Warn = Color.FromArgb(250, 190, 70);
        public static readonly Color Err = Color.FromArgb(248, 113, 113);

        static readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>();
        static Font GetFont(string fam, float size, FontStyle st)
        {
            string key = fam + "|" + size.ToString("0.00") + "|" + (int)st;
            Font f;
            if (!fontCache.TryGetValue(key, out f))
            {
                f = new Font(fam, size, st, GraphicsUnit.Point);
                fontCache[key] = f;
            }
            return f;
        }

        public static Font F(float s) { return GetFont("Microsoft YaHei UI", s, FontStyle.Regular); }
        public static Font FB(float s) { return GetFont("Microsoft YaHei UI", s, FontStyle.Bold); }
        public static Font Mono(float s) { return GetFont("Consolas", s, FontStyle.Regular); }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) return p;
            int maxR = Math.Min(r.Width, r.Height) / 2;
            if (radius > maxR) radius = maxR;
            if (radius <= 1) { p.AddRectangle(r); return p; }
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Rectangle r, int radius, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(c))
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(b, p);
                g.SmoothingMode = old;
            }
        }

        public static void Stroke(Graphics g, Rectangle r, int radius, Color c, float w)
        {
            if (r.Width <= 1 || r.Height <= 1) return;
            using (GraphicsPath p = Round(r, radius))
            using (Pen pen = new Pen(c, w))
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawPath(pen, p);
                g.SmoothingMode = old;
            }
        }

        public static void Grad(Graphics g, Rectangle r, int radius, Color a, Color b, float angle)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, radius))
            using (LinearGradientBrush br = new LinearGradientBrush(r, a, b, angle))
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(br, p);
                g.SmoothingMode = old;
            }
        }

        public static void FillAccentBar(Graphics g, Rectangle cardRect, int radius, Color tone)
        {
            if (tone == Color.Empty || cardRect.Height <= 20) return;
            using (GraphicsPath clipPath = Round(cardRect, radius))
            {
                GraphicsState st = g.Save();
                g.SetClip(clipPath);
                using (SolidBrush b = new SolidBrush(tone))
                    g.FillRectangle(b, cardRect.X, cardRect.Y + 10, 3, cardRect.Height - 20);
                g.Restore(st);
            }
        }

        public static void Draw(Graphics g, string s, Font f, Color c, Rectangle r, ContentAlignment a)
        {
            TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPadding | Flags(a));
        }

        public static TextFormatFlags Flags(ContentAlignment a)
        {
            if (a == ContentAlignment.MiddleLeft) return TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (a == ContentAlignment.MiddleRight) return TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (a == ContentAlignment.MiddleCenter) return TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            return TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis;
        }

        public static Color BgOf(Control c)
        {
            if (c == null) return Bg;
            if (c is Sub) return Inset;
            if (c is Card2) return Card;
            if (c is Row2) return Card;
            if (c is LogBox) return Inset;
            if (c is TabBar) return Bg;
            if (c.BackColor == Color.Transparent) return BgOf(c.Parent);
            return c.BackColor;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0; if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static void FillGradIcon(Graphics g, Rectangle r)
        {
            Grad(g, r, 6, Color.FromArgb(24, 32, 52), Color.FromArgb(14, 18, 30), 45f);
            Stroke(g, r, 6, Color.FromArgb(140, 68, 88, 134), 1f);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            PointF[] right = new PointF[] {
                new PointF(x + w * 0.64f, y + h * 0.25f),
                new PointF(x + w * 0.79f, y + h * 0.25f),
                new PointF(x + w * 0.56f, y + h * 0.76f),
                new PointF(x + w * 0.44f, y + h * 0.76f)
            };
            PointF[] left = new PointF[] {
                new PointF(x + w * 0.21f, y + h * 0.25f),
                new PointF(x + w * 0.36f, y + h * 0.25f),
                new PointF(x + w * 0.56f, y + h * 0.76f),
                new PointF(x + w * 0.44f, y + h * 0.76f)
            };
            using (LinearGradientBrush brR = new LinearGradientBrush(r, Color.FromArgb(92, 96, 245), Color.FromArgb(162, 110, 255), 45f))
                g.FillPolygon(brR, right);
            using (LinearGradientBrush brL = new LinearGradientBrush(r, Color.FromArgb(96, 210, 255), Accent, 45f))
                g.FillPolygon(brL, left);
            g.SmoothingMode = old;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static bool RoundWindow(IntPtr h)
        {
            try
            {
                int v = 2;
                return DwmSetWindowAttribute(h, 33, ref v, 4) == 0;
            }
            catch { return false; }
        }
    }

    // ============ 圆角卡片 ============
    public class Card2 : Panel
    {
        public string Title = "";
        public int Radius = 12;
        public Card2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = T.Bg;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, Radius, T.Card);
            T.Stroke(g, r, Radius, T.Line, 1f);
            if (Title.Length > 0)
                T.Draw(g, Title, T.FB(9.8f), T.Text, new Rectangle(18, 12, Width - 36, 20), ContentAlignment.MiddleLeft);
        }
    }

    // ============ 内嵌小卡 ============
    public class Sub : Panel
    {
        public string Caption = "";
        public Color Tone = Color.Empty;
        public Color FillColor = T.Inset;
        public int Radius = 10;

        public Sub()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = T.Card;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, Radius, FillColor);
            T.FillAccentBar(g, r, Radius, Tone);
            T.Stroke(g, r, Radius, T.Line, 1f);
            if (Caption.Length > 0)
                T.Draw(g, Caption, T.FB(9f), T.Text, new Rectangle(14, 10, Width - 28, 18), ContentAlignment.MiddleLeft);
        }
    }

    // ============ 开关（带动画） ============
    public class Toggle2 : Control
    {
        bool on;
        float pos;
        Timer an;
        public event EventHandler Changed;

        public bool On
        {
            get { return on; }
            set { if (on != value) { on = value; StartAnim(); Ev(); } }
        }

        public void SetSilent(bool value)
        {
            on = value;
            pos = value ? 1f : 0f;
            if (an.Enabled) an.Stop();
            Invalidate();
        }

        void Ev() { EventHandler h = Changed; if (h != null) h(this, EventArgs.Empty); }

        public Toggle2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            an = new Timer();
            an.Interval = 15;
            an.Tick += delegate
            {
                float target = on ? 1f : 0f;
                pos += (target - pos) * 0.35f;
                if (Math.Abs(target - pos) < 0.02f) { pos = target; an.Stop(); }
                Invalidate();
            };
        }

        void StartAnim() { an.Start(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); On = !On; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 2, Width - 1, Height - 5);
            Color off = Color.FromArgb(44, 50, 68);
            using (GraphicsPath p = T.Round(r, (Height - 5) / 2))
            {
                if (pos > 0.01f)
                {
                    using (LinearGradientBrush br = new LinearGradientBrush(r, T.Mix(off, T.Accent, pos), T.Mix(off, T.Accent2, pos), 0f))
                        g.FillPath(br, p);
                }
                else using (SolidBrush b = new SolidBrush(off)) g.FillPath(b, p);
            }
            int d = Height - 11;
            if (d < 8) d = 8;
            int x = 5 + (int)((Width - d - 10) * pos);
            int y = (Height - d) / 2;
            using (SolidBrush b = new SolidBrush(T.Mix(Color.FromArgb(145, 154, 175), Color.White, pos)))
                g.FillEllipse(b, x, y, d, d);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && an != null) { an.Stop(); an.Dispose(); an = null; }
            base.Dispose(disposing);
        }
    }

    // ============ 按钮 ============
    public class Btn2 : Button
    {
        public int Style; // 0 主 1 次 2 危险 3 幽灵 4 迷你
        public bool DangerHover = false;
        bool hot, down;

        public Btn2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            Font = T.F(9f); Cursor = Cursors.Hand; Height = 34;
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (Style == 0)
            {
                Color a = down ? Color.FromArgb(62, 112, 214) : (hot ? Color.FromArgb(94, 156, 255) : T.Accent);
                Color b = down ? Color.FromArgb(102, 74, 216) : (hot ? Color.FromArgb(138, 110, 255) : T.Accent2);
                T.Grad(g, r, 8, a, b, 0f);
                T.Draw(g, Text, Font, Color.White, r, ContentAlignment.MiddleCenter);
            }
            else if (Style == 2)
            {
                T.Fill(g, r, 8, hot ? Color.FromArgb(62, 32, 36) : Color.FromArgb(42, 24, 28));
                T.Stroke(g, r, 8, Color.FromArgb(115, 58, 64), 1f);
                T.Draw(g, Text, Font, T.Err, r, ContentAlignment.MiddleCenter);
            }
            else if (Style == 3)
            {
                if (hot) T.Fill(g, r, 8, DangerHover ? Color.FromArgb(72, 32, 38) : Color.FromArgb(28, 33, 44));
                Color fg = hot ? (DangerHover ? T.Err : T.Text) : T.Sub;
                T.Draw(g, Text, Font, fg, r, ContentAlignment.MiddleCenter);
            }
            else if (Style == 4)
            {
                T.Fill(g, r, 7, hot ? Color.FromArgb(38, 45, 62) : Color.FromArgb(26, 31, 44));
                T.Stroke(g, r, 7, hot ? T.LineHi : T.Line, 1f);
                T.Draw(g, Text, Font, hot ? T.Text : Color.FromArgb(202, 210, 226), r, ContentAlignment.MiddleCenter);
            }
            else
            {
                T.Fill(g, r, 8, hot ? T.Line : Color.FromArgb(25, 30, 41));
                T.Stroke(g, r, 8, hot ? T.LineHi : T.Line, 1f);
                T.Draw(g, Text, Font, T.Text, r, ContentAlignment.MiddleCenter);
            }
        }
    }

    // ============ 下拉（全自绘） ============
    public class Combo2 : Control
    {
        public string[] Items = new string[0];
        int sel = -1;
        bool hot, open;
        ToolStripDropDown dd;
        ListBox lb;

        public event EventHandler Changed;
        public int SelectedIndex
        {
            get { return sel; }
            set { if (sel != value) { sel = value; Invalidate(); Ev(); } }
        }
        public void SetSilentIndex(int value)
        {
            sel = value;
            Invalidate();
        }
        public string SelectedText { get { return (sel >= 0 && sel < Items.Length) ? Items[sel] : "—"; } }
        void Ev() { EventHandler h = Changed; if (h != null) h(this, EventArgs.Empty); }

        public Combo2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Height = 36; Cursor = Cursors.Hand; Font = T.F(9.2f); BackColor = Color.Transparent;
            dd = new ToolStripDropDown();
            dd.Padding = Padding.Empty;
            dd.AutoClose = true;
            dd.BackColor = T.Card;
            lb = new ListBox();
            lb.BorderStyle = BorderStyle.None;
            lb.DrawMode = DrawMode.OwnerDrawFixed;
            lb.ItemHeight = 28;
            lb.BackColor = Color.FromArgb(22, 26, 36);
            lb.ForeColor = T.Text;
            lb.Font = T.F(9.2f);
            lb.DrawItem += LbDraw;
            lb.Click += delegate { if (lb.SelectedIndex >= 0) { SelectedIndex = lb.SelectedIndex; dd.Close(); } };
            lb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && lb.SelectedIndex >= 0) { SelectedIndex = lb.SelectedIndex; dd.Close(); }
                else if (e.KeyCode == Keys.Escape) dd.Close();
            };
            dd.Renderer = new FlatRenderer();
            ToolStripControlHost host = new ToolStripControlHost(lb);
            host.Padding = Padding.Empty; host.Margin = Padding.Empty; host.AutoSize = false;
            dd.Items.Add(host);
            dd.Opened += delegate
            {
                try
                {
                    using (GraphicsPath gp = T.Round(new Rectangle(0, 0, dd.Width, dd.Height), 9))
                        dd.Region = new Region(gp);
                }
                catch { }
            };
            dd.Closed += delegate { open = false; Invalidate(); };
        }

        void LbDraw(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selItem = (e.Index == sel);
            bool hov = ((e.State & DrawItemState.Selected) == DrawItemState.Selected);
            using (SolidBrush b = new SolidBrush(hov ? Color.FromArgb(38, 45, 62) : Color.FromArgb(22, 26, 36)))
                e.Graphics.FillRectangle(b, e.Bounds);
            if (selItem)
            {
                using (SolidBrush b = new SolidBrush(T.Accent))
                    e.Graphics.FillRectangle(b, e.Bounds.X, e.Bounds.Y + 6, 3, e.Bounds.Height - 12);
            }
            TextRenderer.DrawText(e.Graphics, (string)lb.Items[e.Index], lb.Font,
                new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 18, e.Bounds.Height),
                selItem ? T.Text : T.Sub, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        public void Open()
        {
            lb.Items.Clear();
            for (int i = 0; i < Items.Length; i++) lb.Items.Add(Items[i]);
            if (sel >= 0 && sel < lb.Items.Count) lb.SelectedIndex = sel;
            int h = Math.Min(230, Math.Max(28, Items.Length * 28 + 6));
            ToolStripControlHost host = (ToolStripControlHost)dd.Items[0];
            host.Size = new Size(Width, h);
            Point scr = PointToScreen(new Point(0, Height + 4));
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            if (scr.Y + h > wa.Bottom && scr.Y - Height - 8 - h >= wa.Top)
                dd.Show(this, new Point(0, -h - 4));
            else
                dd.Show(this, new Point(0, Height + 4));
            open = true; Invalidate();
            try { lb.Focus(); } catch { }
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Open(); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 8, hot || open ? Color.FromArgb(24, 29, 41) : T.Inset);
            T.Stroke(g, r, 8, open ? T.Accent : (hot ? T.LineHi : T.Line), 1f);
            T.Draw(g, SelectedText, Font, T.Text, new Rectangle(12, 0, Width - 38, Height), ContentAlignment.MiddleLeft);
            int cx = Width - 16, cy = Height / 2;
            using (Pen p = new Pen(hot || open ? T.Text : T.Dim, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLines(p, new Point[] { new Point(cx - 4, cy - 2), new Point(cx, cy + 2), new Point(cx + 4, cy - 2) });
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (dd != null) { dd.Dispose(); dd = null; }
                if (lb != null) { lb.Dispose(); lb = null; }
            }
            base.Dispose(disposing);
        }
    }

    public class FlatRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(22, 26, 36)))
                e.Graphics.FillRectangle(b, new Rectangle(Point.Empty, e.ToolStrip.Size));
        }
    }

    // ============ 输入框 ============
    public class Num2 : Panel
    {
        public TextBox Box;
        bool hot;
        public Num2(string val, int w)
        {
            BackColor = T.Card; Width = w; Height = 36;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = T.Inset;
            Box.ForeColor = T.Text;
            Box.Font = T.Mono(9.5f);
            Box.SetBounds(11, 9, w - 22, 18);
            Box.Text = val;
            Box.GotFocus += delegate { hot = true; Box.BackColor = Color.FromArgb(24, 29, 41); Invalidate(); };
            Box.LostFocus += delegate { hot = false; Box.BackColor = T.Inset; Invalidate(); };
            Controls.Add(Box);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 8, hot ? Color.FromArgb(24, 29, 41) : T.Inset);
            T.Stroke(g, r, 8, hot ? T.Accent : T.Line, 1f);
        }
    }

    // ============ 开关行 ============
    public class Row2 : Panel
    {
        public Label Cap, Desc;
        public Toggle2 Sw;
        public Row2(string cap, string desc, bool on, int width)
        {
            BackColor = T.Card; Width = width; Height = 48;
            Cap = new Label();
            Cap.Text = cap; Cap.ForeColor = T.Text; Cap.Font = T.F(9.5f);
            Cap.SetBounds(0, 4, width - 58, 20); Cap.BackColor = Color.Transparent;
            Controls.Add(Cap);

            Desc = new Label();
            Desc.Text = desc; Desc.ForeColor = T.Dim; Desc.Font = T.F(8.2f);
            Desc.SetBounds(0, 24, width - 58, 18); Desc.BackColor = Color.Transparent;
            Controls.Add(Desc);

            Sw = new Toggle2();
            Sw.SetSilent(on);
            Sw.Left = width - 46; Sw.Top = 12;
            Controls.Add(Sw);
        }
    }

    // ============ 状态胶囊 ============
    public class Pill : Control
    {
        public string Cap = "";
        public string Val = "—";
        public Color ValColor = T.Text;
        public bool Dot = false;
        public int RightPad = 0;
        public bool Breathing = false;
        bool active = true;
        float phase = 0f;
        Timer tm;

        public Pill(string cap, int w)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Cap = cap; Width = w; Height = 50; BackColor = Color.Transparent;
            tm = new Timer(); tm.Interval = 50;
            tm.Tick += delegate
            {
                if (Breathing && active) { phase += 0.11f; if (phase > 6.2832f) phase -= 6.2832f; Invalidate(); }
            };
        }
        public void SetActive(bool on)
        {
            if (active == on) return;
            active = on;
            if (!active)
            {
                if (tm != null && tm.Enabled) tm.Stop();
            }
            else if (Breathing && tm != null && !tm.Enabled)
            {
                tm.Start();
            }
        }
        public void Set(string val, Color c, bool breathing)
        {
            if (Val == val && ValColor == c && Breathing == breathing) return;
            Val = val; ValColor = c; Breathing = breathing;
            if (breathing && active && !tm.Enabled) tm.Start();
            if ((!breathing || !active) && tm.Enabled) tm.Stop();
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 10, T.Card);
            T.Stroke(g, r, 10, T.Line, 1f);

            int tx = 12;
            if (Dot)
            {
                float s = 0.5f + 0.5f * (float)Math.Sin(phase);
                float a = Breathing ? (0.45f + 0.55f * s) : 1f;
                int alpha = Math.Max(0, Math.Min(255, (int)(65 * a)));
                int d = 8;
                int cx = 14, cy = 14;
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(alpha, ValColor)))
                    g.FillEllipse(halo, cx - 4, cy - 4, d + 8, d + 8);
                using (SolidBrush b = new SolidBrush(ValColor)) g.FillEllipse(b, cx, cy, d, d);
                g.SmoothingMode = old;
                tx = 29;
            }
            int tw = Width - tx - 8 - RightPad;
            T.Draw(g, Cap, T.F(8f), T.Dim, new Rectangle(tx, 7, tw, 15), ContentAlignment.MiddleLeft);
            T.Draw(g, Val, T.FB(9.6f), ValColor, new Rectangle(tx, 23, tw, 20), ContentAlignment.MiddleLeft);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && tm != null) { tm.Stop(); tm.Dispose(); tm = null; }
            base.Dispose(disposing);
        }
    }

    // ============ 顶部切换条 ============
    public class TabBar : Control
    {
        public string[] Items = new string[0];
        int sel = 0;
        int hot = -1;
        public event EventHandler Changed;
        public int SelectedIndex
        {
            get { return sel; }
            set { if (sel != value && value >= 0 && value < Items.Length) { sel = value; Invalidate(); Ev(); } }
        }
        void Ev() { EventHandler h = Changed; if (h != null) h(this, EventArgs.Empty); }

        public TabBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Height = 34; BackColor = Color.Transparent; Font = T.F(9.2f); Cursor = Cursors.Hand;
        }

        int TabW(int i) { return TextRenderer.MeasureText(Items[i], Font).Width + 30; }

        int Hit(Point p)
        {
            int x = 0;
            for (int i = 0; i < Items.Length; i++)
            {
                int w = TabW(i);
                if (p.X >= x && p.X < x + w) return i;
                x += w + 6;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); int h = Hit(PointToClient(Cursor.Position)); if (h >= 0) SelectedIndex = h; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            int x = 0;
            for (int i = 0; i < Items.Length; i++)
            {
                int w = TabW(i);
                Rectangle r = new Rectangle(x, 0, w, Height - 1);
                bool cur = (i == sel);
                if (cur) T.Fill(g, r, 8, Color.FromArgb(26, 31, 44));
                else if (i == hot) T.Fill(g, r, 8, Color.FromArgb(20, 24, 34));
                T.Draw(g, Items[i], cur ? T.FB(9.2f) : Font, cur ? T.Text : (i == hot ? T.Sub : T.Dim), r, ContentAlignment.MiddleCenter);
                if (cur)
                {
                    using (Pen p = new Pen(T.Accent, 2f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, x + 12, Height - 2, x + w - 12, Height - 2);
                    }
                }
                x += w + 6;
            }
        }
    }

    // ============ 浮动提示 ============
    public class Toast : Control
    {
        float a = 0f;
        int hold = 0;
        Timer tm;
        public Toast()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Visible = false; BackColor = Color.Transparent; Font = T.F(8.8f);
            tm = new Timer(); tm.Interval = 30;
            tm.Tick += delegate
            {
                if (hold > 0) { hold -= 30; return; }
                a -= 0.09f;
                if (a <= 0f) { a = 0f; Visible = false; tm.Stop(); }
                Invalidate();
            };
        }
        public void Pop(string s)
        {
            Text = s; a = 1f; hold = 1400; Visible = true;
            BringToFront(); tm.Start(); Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (a <= 0.01f) return;
            Graphics g = e.Graphics;
            Color baseBg = T.BgOf(Parent);
            g.Clear(baseBg);
            Color bg = T.Mix(baseBg, Color.FromArgb(38, 45, 64), a);
            Color fg = T.Mix(baseBg, Color.White, a);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 15, bg);
            T.Stroke(g, r, 15, T.Mix(baseBg, Color.FromArgb(74, 86, 114), a), 1f);
            T.Draw(g, Text, Font, fg, r, ContentAlignment.MiddleCenter);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && tm != null) { tm.Stop(); tm.Dispose(); tm = null; }
            base.Dispose(disposing);
        }
    }

    // ============ 日志控制台 ============
    public class LogBox : Panel
    {
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        const int EM_GETFIRSTVISIBLELINE = 0x00CE;
        const int EM_LINESCROLL = 0x00B6;

        public RichTextBox Box;
        bool dragging = false;
        bool batching = false;

        public void BeginBatch() { batching = true; }
        public void EndBatch()
        {
            batching = false;
            try
            {
                Box.SelectionStart = Box.TextLength;
                Box.ScrollToCaret();
            }
            catch { }
            Invalidate();
        }

        bool IsNearBottom()
        {
            int total, vis, first;
            ScrollMetrics(out total, out vis, out first);
            return first + vis >= total - 2;
        }

        public LogBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = T.Card;
            Box = new RichTextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = T.Inset;
            Box.ForeColor = T.Sub;
            Box.Font = T.Mono(8.8f);
            Box.ReadOnly = true;
            Box.DetectUrls = false;
            Box.WordWrap = true;
            Box.ScrollBars = RichTextBoxScrollBars.None;
            Box.SetBounds(12, 10, 100, 100);
            Box.VScroll += delegate { Invalidate(); };
            Box.MouseWheel += delegate { Invalidate(); };
            Box.KeyUp += delegate { Invalidate(); };
            Controls.Add(Box);
        }

        void ScrollMetrics(out int total, out int vis, out int first)
        {
            total = Math.Max(1, Box.GetLineFromCharIndex(Box.TextLength) + 1);
            int lh = Math.Max(12, Box.Font.Height + 1);
            vis = Math.Max(1, Box.Height / lh);
            first = Box.IsHandleCreated ? (int)SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero) : 0;
            if (first < 0) first = 0;
        }

        void ScrollToY(int y)
        {
            int total, vis, first;
            ScrollMetrics(out total, out vis, out first);
            int maxFirst = total - vis;
            if (maxFirst <= 0) return;
            int trackH = Math.Max(1, Height - 16);
            int target = (int)Math.Round((double)(y - 8) / trackH * maxFirst);
            if (target < 0) target = 0;
            if (target > maxFirst) target = maxFirst;
            int delta = target - first;
            if (delta != 0 && Box.IsHandleCreated)
            {
                SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.X >= Width - 16) { dragging = true; ScrollToY(e.Y); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) ScrollToY(e.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 10, T.Inset);
            T.Stroke(g, r, 10, T.Line, 1f);

            int total, vis, first;
            ScrollMetrics(out total, out vis, out first);
            int maxFirst = total - vis;
            if (maxFirst > 0)
            {
                int trackH = Math.Max(20, Height - 16);
                int thumbH = Math.Max(26, (int)((float)vis / total * trackH));
                if (thumbH > trackH) thumbH = trackH;
                int thumbY = 8 + (int)((float)Math.Min(first, maxFirst) / maxFirst * (trackH - thumbH));
                T.Fill(g, new Rectangle(Width - 9, thumbY, 4, thumbH), 2, Color.FromArgb(66, 76, 102));
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box != null) Box.SetBounds(12, 10, Width - 26, Height - 20);
        }

        public void Append(string time, string msg, Color c)
        {
            bool follow = batching || IsNearBottom();
            int prevFirst = 0;
            if (!follow && Box.IsHandleCreated)
                prevFirst = (int)SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);

            if (Box.TextLength > 180000)
            {
                Box.Select(0, 90000);
                Box.ReadOnly = false;
                Box.SelectedText = "";
                Box.ReadOnly = true;
            }
            Box.SelectionStart = Box.TextLength;
            Box.SelectionLength = 0;
            Box.SelectionColor = T.Dim;
            Box.AppendText(time + "  ");
            Box.SelectionColor = c;
            Box.AppendText(msg + Environment.NewLine);
            if (!batching)
            {
                if (follow)
                {
                    Box.SelectionStart = Box.TextLength;
                    Box.ScrollToCaret();
                }
                else if (Box.IsHandleCreated)
                {
                    int curFirst = (int)SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                    int delta = prevFirst - curFirst;
                    if (delta != 0) SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);
                }
                Invalidate();
            }
        }

        public void Clear() { Box.Clear(); Invalidate(); }
    }
}
