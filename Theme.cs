using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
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
            if (f == null || f.IsDisposed) return;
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

        // ---- 零分配结构化缓存键（线程本地，规避 GDI+ 跨线程竞争） ----
        struct FontKey : IEquatable<FontKey>
        {
            public readonly int FamId;
            public readonly int SizeH; // 0.01pt 量化
            public readonly int Style;
            public FontKey(int famId, int sizeH, int style)
            {
                FamId = famId;
                SizeH = sizeH;
                Style = style;
            }
            public bool Equals(FontKey other)
            {
                return FamId == other.FamId && SizeH == other.SizeH && Style == other.Style;
            }
            public override bool Equals(object obj)
            {
                return obj is FontKey && Equals((FontKey)obj);
            }
            public override int GetHashCode()
            {
                unchecked { return (FamId * 397 ^ SizeH) * 397 ^ Style; }
            }
        }

        struct PenKey : IEquatable<PenKey>
        {
            public readonly int Argb;
            public readonly int WidthBits;
            public readonly bool RoundCap;
            public PenKey(int argb, float width, bool roundCap)
            {
                Argb = argb;
                WidthBits = (int)Math.Round(width * 100f);
                RoundCap = roundCap;
            }
            public bool Equals(PenKey other)
            {
                return Argb == other.Argb && WidthBits == other.WidthBits && RoundCap == other.RoundCap;
            }
            public override bool Equals(object obj)
            {
                return obj is PenKey && Equals((PenKey)obj);
            }
            public override int GetHashCode()
            {
                unchecked { return (Argb * 397 ^ WidthBits) * 397 ^ (RoundCap ? 1 : 0); }
            }
        }

        const int MaxBrushCache = 512;
        const int MaxPenCache = 256;

        [ThreadStatic] static Dictionary<FontKey, Font> fontCache;
        [ThreadStatic] static Dictionary<int, SolidBrush> brushCache;
        [ThreadStatic] static Dictionary<PenKey, Pen> penCache;
        [ThreadStatic] static GraphicsPath scratchPath;
        [ThreadStatic] static PointF[] scratchQuad;
        [ThreadStatic] static StringBuilder scratchSb;

        static Font GetFont(int famId, string fam, float size, FontStyle st)
        {
            if (fontCache == null) fontCache = new Dictionary<FontKey, Font>(16);
            int sizeH = (int)Math.Round(size * 100f);
            FontKey key = new FontKey(famId, sizeH, (int)st);
            Font f;
            if (!fontCache.TryGetValue(key, out f))
            {
                f = new Font(fam, size, st, GraphicsUnit.Point);
                fontCache[key] = f;
            }
            return f;
        }

        public static Font F(float s) { return GetFont(0, "Microsoft YaHei UI", s, FontStyle.Regular); }
        public static Font FB(float s) { return GetFont(0, "Microsoft YaHei UI", s, FontStyle.Bold); }
        public static Font Mono(float s) { return GetFont(1, "Consolas", s, FontStyle.Regular); }

        internal static SolidBrush BrushOf(Color c)
        {
            if (brushCache == null) brushCache = new Dictionary<int, SolidBrush>(32);
            int argb = c.ToArgb();
            SolidBrush b;
            if (brushCache.TryGetValue(argb, out b)) return b;
            if (brushCache.Count >= MaxBrushCache) return null;
            b = new SolidBrush(c);
            brushCache[argb] = b;
            return b;
        }

        internal static Pen PenOf(Color c, float w, bool roundCap)
        {
            if (penCache == null) penCache = new Dictionary<PenKey, Pen>(16);
            PenKey key = new PenKey(c.ToArgb(), w, roundCap);
            Pen p;
            if (penCache.TryGetValue(key, out p)) return p;
            if (penCache.Count >= MaxPenCache) return null;
            p = new Pen(c, w);
            if (roundCap) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; }
            penCache[key] = p;
            return p;
        }

        static void PopulateRound(GraphicsPath p, Rectangle r, int radius)
        {
            p.Reset();
            if (r.Width <= 0 || r.Height <= 0) return;
            int maxR = Math.Min(r.Width, r.Height) / 2;
            if (radius > maxR) radius = maxR;
            if (radius <= 1) { p.AddRectangle(r); return; }
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
        }

        static GraphicsPath GetScratchRound(Rectangle r, int radius)
        {
            if (scratchPath == null) scratchPath = new GraphicsPath();
            PopulateRound(scratchPath, r, radius);
            return scratchPath;
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            PopulateRound(p, r, radius);
            return p;
        }

        public static void Fill(Graphics g, Rectangle r, int radius, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0 || c.A == 0) return;
            SolidBrush cached = BrushOf(c);
            if (radius <= 1)
            {
                if (cached != null) g.FillRectangle(cached, r);
                else using (SolidBrush tmp = new SolidBrush(c)) g.FillRectangle(tmp, r);
                return;
            }
            GraphicsPath p = GetScratchRound(r, radius);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (cached != null) g.FillPath(cached, p);
            else using (SolidBrush tmp = new SolidBrush(c)) g.FillPath(tmp, p);
            g.SmoothingMode = old;
        }

        public static void Stroke(Graphics g, Rectangle r, int radius, Color c, float w)
        {
            if (r.Width <= 1 || r.Height <= 1 || c.A == 0 || w <= 0f) return;
            Pen cached = PenOf(c, w, false);
            if (radius <= 1)
            {
                if (cached != null) g.DrawRectangle(cached, r);
                else using (Pen tmp = new Pen(c, w)) g.DrawRectangle(tmp, r);
                return;
            }
            GraphicsPath p = GetScratchRound(r, radius);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (cached != null) g.DrawPath(cached, p);
            else using (Pen tmp = new Pen(c, w)) g.DrawPath(tmp, p);
            g.SmoothingMode = old;
        }

        public static void Grad(Graphics g, Rectangle r, int radius, Color a, Color b, float angle)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (LinearGradientBrush br = new LinearGradientBrush(r, a, b, angle))
            {
                if (radius <= 1)
                {
                    g.FillRectangle(br, r);
                    return;
                }
                GraphicsPath p = GetScratchRound(r, radius);
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(br, p);
                g.SmoothingMode = old;
            }
        }

        public static void FillAccentBar(Graphics g, Rectangle cardRect, int radius, Color tone)
        {
            if (tone == Color.Empty || tone.A == 0 || cardRect.Width <= 3 || cardRect.Height <= 20) return;
            SolidBrush cached = BrushOf(tone);
            if (radius <= 1)
            {
                if (cached != null) g.FillRectangle(cached, cardRect.X, cardRect.Y + 10, 3, cardRect.Height - 20);
                else using (SolidBrush tmp = new SolidBrush(tone)) g.FillRectangle(tmp, cardRect.X, cardRect.Y + 10, 3, cardRect.Height - 20);
                return;
            }
            GraphicsPath clipPath = GetScratchRound(cardRect, radius);
            GraphicsState st = g.Save();
            g.SetClip(clipPath);
            if (cached != null) g.FillRectangle(cached, cardRect.X, cardRect.Y + 10, 3, cardRect.Height - 20);
            else using (SolidBrush tmp = new SolidBrush(tone)) g.FillRectangle(tmp, cardRect.X, cardRect.Y + 10, 3, cardRect.Height - 20);
            g.Restore(st);
        }

        internal static void DrawLineCached(Graphics g, Color c, float w, bool roundCap, int x1, int y1, int x2, int y2)
        {
            Pen cached = PenOf(c, w, roundCap);
            if (cached != null) g.DrawLine(cached, x1, y1, x2, y2);
            else using (Pen tmp = new Pen(c, w))
            {
                if (roundCap) { tmp.StartCap = LineCap.Round; tmp.EndCap = LineCap.Round; }
                g.DrawLine(tmp, x1, y1, x2, y2);
            }
        }

        internal static void FillEllipseCached(Graphics g, Color c, int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0 || c.A == 0) return;
            SolidBrush cached = BrushOf(c);
            if (cached != null) g.FillEllipse(cached, x, y, w, h);
            else using (SolidBrush tmp = new SolidBrush(c)) g.FillEllipse(tmp, x, y, w, h);
        }

        internal static void FillRectCached(Graphics g, Color c, Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0 || c.A == 0) return;
            SolidBrush cached = BrushOf(c);
            if (cached != null) g.FillRectangle(cached, r);
            else using (SolidBrush tmp = new SolidBrush(c)) g.FillRectangle(tmp, r);
        }

        internal static void FillRectCached(Graphics g, Color c, int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0 || c.A == 0) return;
            SolidBrush cached = BrushOf(c);
            if (cached != null) g.FillRectangle(cached, x, y, w, h);
            else using (SolidBrush tmp = new SolidBrush(c)) g.FillRectangle(tmp, x, y, w, h);
        }

        public static void Draw(Graphics g, string s, Font f, Color c, Rectangle r, ContentAlignment a)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0 || r.Height <= 0) return;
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
            if (c is Sub || c is LogBox) return Inset;
            if (c is Card2 || c is Row2) return Card;
            if (c is TabBar) return Bg;
            return c.BackColor == Color.Transparent ? BgOf(c.Parent) : c.BackColor;
        }

        // 修复 NaN / ±Infinity 绕过边界钳位导致 Color.FromArgb 异常的问题
        public static Color Mix(Color a, Color b, float t)
        {
            if (float.IsNaN(t) || t <= 0f) return a;
            if (t >= 1f) return b;
            int r = (int)(a.R + (b.R - a.R) * t);
            int g = (int)(a.G + (b.G - a.G) * t);
            int bl = (int)(a.B + (b.B - a.B) * t);
            if (r < 0) r = 0; else if (r > 255) r = 255;
            if (g < 0) g = 0; else if (g > 255) g = 255;
            if (bl < 0) bl = 0; else if (bl > 255) bl = 255;
            return Color.FromArgb(r, g, bl);
        }

        public static void FillGradIcon(Graphics g, Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Grad(g, r, 6, Color.FromArgb(24, 32, 52), Color.FromArgb(14, 18, 30), 45f);
            Stroke(g, r, 6, Color.FromArgb(140, 68, 88, 134), 1f);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            if (scratchQuad == null) scratchQuad = new PointF[4];
            PointF[] q = scratchQuad;

            q[0] = new PointF(x + w * 0.64f, y + h * 0.25f);
            q[1] = new PointF(x + w * 0.79f, y + h * 0.25f);
            q[2] = new PointF(x + w * 0.56f, y + h * 0.76f);
            q[3] = new PointF(x + w * 0.44f, y + h * 0.76f);
            using (LinearGradientBrush brR = new LinearGradientBrush(r, Color.FromArgb(92, 96, 245), Color.FromArgb(162, 110, 255), 45f))
                g.FillPolygon(brR, q);

            q[0] = new PointF(x + w * 0.21f, y + h * 0.25f);
            q[1] = new PointF(x + w * 0.36f, y + h * 0.25f);
            q[2] = new PointF(x + w * 0.56f, y + h * 0.76f);
            q[3] = new PointF(x + w * 0.44f, y + h * 0.76f);
            using (LinearGradientBrush brL = new LinearGradientBrush(r, Color.FromArgb(96, 210, 255), Accent, 45f))
                g.FillPolygon(brL, q);

            g.SmoothingMode = old;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static bool RoundWindow(IntPtr h)
        {
            try { int v = 2; return DwmSetWindowAttribute(h, 33, ref v, 4) == 0; }
            catch { return false; }
        }

        static void SetRegionSafe(Control c, Region newReg)
        {
            Region old = c.Region;
            c.Region = newReg;
            if (old != null) old.Dispose();
        }

        public static void ApplyFormRegion(Form f, bool dwmRounded)
        {
            if (f == null || f.IsDisposed) return;
            if (dwmRounded || f.WindowState != FormWindowState.Normal || f.Width <= 0 || f.Height <= 0)
            {
                if (f.Region != null) SetRegionSafe(f, null);
                return;
            }
            try
            {
                GraphicsPath p = GetScratchRound(new Rectangle(0, 0, f.Width, f.Height), 12);
                SetRegionSafe(f, new Region(p));
            }
            catch { }
        }

        public static Label AddLabel(Control p, string text, Font font, Color color, int x, int y, int w, int h, ContentAlignment align)
        {
            Label l = new Label { Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, TextAlign = align };
            l.SetBounds(x, y, w, h);
            p.Controls.Add(l);
            return l;
        }

        public static Label AddCap(Control p, string text, int x, int y, int w)
        {
            return AddLabel(p, text, F(8.1f), Dim, x, y, w, 16, ContentAlignment.TopLeft);
        }

        public static Btn2 AddBtn(Control p, int style, string text, int x, int y, int w, int h, EventHandler click)
        {
            Btn2 b = new Btn2 { Style = style, Text = text };
            b.SetBounds(x, y, w, h);
            if (click != null) b.Click += click;
            p.Controls.Add(b);
            return b;
        }

        public static Panel AddTitleBar(Form f, int w, int pad, string title, float fontSize, string badge, Action onClose)
        {
            Panel bar = new Panel { BackColor = Bg };
            bar.SetBounds(0, 0, w, 44);
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Bg);
                FillGradIcon(g, new Rectangle(pad, 11, 22, 22));
                Draw(g, title, FB(fontSize), Text, new Rectangle(pad + 30, 9, badge != null ? 120 : 260, 26), ContentAlignment.MiddleLeft);
                if (badge != null)
                {
                    Rectangle br = new Rectangle(pad + 142, 14, 38, 17);
                    Fill(g, br, 5, Color.FromArgb(26, 32, 46));
                    Draw(g, badge, F(7.6f), Sub, br, ContentAlignment.MiddleCenter);
                }
                DrawLineCached(g, Line, 1f, false, 0, 43, w, 43);
            };
            bar.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.Drag(f); };
            f.Controls.Add(bar);

            Btn2 x = AddBtn(bar, 3, "✕", w - pad - 34, 8, 34, 28, delegate { onClose(); });
            x.DangerHover = true;
            return bar;
        }

        public static string[] FormatModes(List<Mode> modes)
        {
            if (modes == null || modes.Count == 0) return new string[0];
            int n = modes.Count;
            string[] items = new string[n];
            if (scratchSb == null) scratchSb = new StringBuilder(32);
            StringBuilder sb = scratchSb;
            for (int i = 0; i < n; i++)
            {
                Mode m = modes[i];
                sb.Length = 0;
                sb.Append(m.W).Append(" × ").Append(m.H).Append("  ·  ").Append(m.Hz).Append(" Hz");
                items[i] = sb.ToString();
            }
            return items;
        }

        public static int FindMode(List<Mode> all, int w, int h, int hz)
        {
            if (all == null) return -1;
            int n = all.Count;
            for (int i = 0; i < n; i++)
            {
                Mode m = all[i];
                if (m.W == w && m.H == h && (hz == 0 || m.Hz == hz)) return i;
            }
            return -1;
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
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, Radius, T.Card);
            T.Stroke(g, r, Radius, T.Line, 1f);
            if (!string.IsNullOrEmpty(Title))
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
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, Radius, FillColor);
            T.FillAccentBar(g, r, Radius, Tone);
            T.Stroke(g, r, Radius, T.Line, 1f);
            if (!string.IsNullOrEmpty(Caption))
                T.Draw(g, Caption, T.FB(9f), T.Text, new Rectangle(14, 10, Width - 28, 18), ContentAlignment.MiddleLeft);
        }
    }

    // ============ 开关（带动画 + 键盘无障碍） ============
    public class Toggle2 : Control
    {
        bool on, hot;
        float pos;
        Timer an;
        public event EventHandler Changed;

        public bool On
        {
            get { return on; }
            set
            {
                if (on != value)
                {
                    on = value;
                    if (Visible && IsHandleCreated && an != null) an.Start();
                    else { pos = on ? 1f : 0f; if (an != null && an.Enabled) an.Stop(); Invalidate(); }
                    EventHandler h = Changed;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }
        public void SetSilent(bool value)
        {
            float target = value ? 1f : 0f;
            bool changed = (on != value || Math.Abs(pos - target) > 0.001f);
            on = value;
            pos = target;
            if (an != null && an.Enabled) an.Stop();
            if (changed) Invalidate();
        }

        public Toggle2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Size = new Size(44, 24); Cursor = Cursors.Hand; BackColor = Color.Transparent;
            an = new Timer { Interval = 15 };
            an.Tick += delegate
            {
                float target = on ? 1f : 0f;
                if (!Visible) { pos = target; an.Stop(); return; }
                pos += (target - pos) * 0.35f;
                if (Math.Abs(target - pos) < 0.02f) { pos = target; an.Stop(); }
                Invalidate();
            };
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && an != null && an.Enabled)
            {
                an.Stop();
                pos = on ? 1f : 0f;
            }
        }
        protected override void OnMouseEnter(EventArgs e) { if (!hot) { hot = true; Invalidate(); } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hot) { hot = false; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                On = !On;
                return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (Enabled) On = !On; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 4 || Height <= 6) return;
            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 2, Width - 3, Height - 5);
            int rad = Math.Max(2, r.Height / 2);
            Color off = hot ? Color.FromArgb(56, 64, 86) : Color.FromArgb(44, 50, 68);
            if (pos > 0.01f)
            {
                Color c1 = T.Mix(off, hot ? Color.FromArgb(94, 156, 255) : T.Accent, pos);
                Color c2 = T.Mix(off, hot ? Color.FromArgb(142, 114, 255) : T.Accent2, pos);
                T.Grad(g, r, rad, c1, c2, 0f);
            }
            else
            {
                T.Fill(g, r, rad, off);
            }
            if (Focused)
                T.Stroke(g, new Rectangle(0, 1, Width - 1, Height - 3), rad + 1, T.Accent, 1f);
            int d = Math.Max(8, Height - 11);
            int x = 5 + (int)((Width - d - 10) * pos), y = (Height - d) / 2;
            Color knob = Enabled ? T.Mix(Color.FromArgb(145, 154, 175), Color.White, pos) : T.Dim;
            T.FillEllipseCached(g, knob, x, y, d, d);
            g.SmoothingMode = old;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && an != null) { an.Stop(); an.Dispose(); an = null; }
            base.Dispose(disposing);
        }
    }

    // ============ 按钮（焦点环 / 禁用态 / 键盘反馈） ============
    public class Btn2 : Button
    {
        public int Style; // 0 主 1 次 2 危险 3 幽灵 4 迷你
        public bool DangerHover = false;
        bool hot, down;

        public Btn2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent; Font = T.F(9f); Cursor = Cursors.Hand; Height = 34;
        }
        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled) { hot = false; down = false; }
            Invalidate();
            base.OnEnabledChanged(e);
        }
        protected override void OnMouseEnter(EventArgs e) { if (!hot) { hot = true; Invalidate(); } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hot || down) { hot = false; down = false; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left && !down) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (down) { down = false; Invalidate(); } base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { down = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !down) { down = true; Invalidate(); }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (down && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { down = false; Invalidate(); }
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            bool dis = !Enabled;
            if (Style == 0)
            {
                if (dis)
                {
                    T.Fill(g, r, 8, Color.FromArgb(32, 38, 52));
                    T.Stroke(g, r, 8, T.Line, 1f);
                    T.Draw(g, Text, Font, T.Dim, r, ContentAlignment.MiddleCenter);
                }
                else
                {
                    Color a = down ? Color.FromArgb(62, 112, 214) : (hot ? Color.FromArgb(94, 156, 255) : T.Accent);
                    Color b = down ? Color.FromArgb(102, 74, 216) : (hot ? Color.FromArgb(138, 110, 255) : T.Accent2);
                    T.Grad(g, r, 8, a, b, 0f);
                    if (Focused) T.Stroke(g, r, 8, Color.FromArgb(180, 255, 255, 255), 1f);
                    T.Draw(g, Text, Font, Color.White, r, ContentAlignment.MiddleCenter);
                }
            }
            else if (Style == 2)
            {
                T.Fill(g, r, 8, dis ? Color.FromArgb(28, 22, 26) : (down ? Color.FromArgb(74, 34, 40) : (hot ? Color.FromArgb(62, 32, 36) : Color.FromArgb(42, 24, 28))));
                T.Stroke(g, r, 8, dis ? T.Line : (Focused ? T.Err : Color.FromArgb(115, 58, 64)), 1f);
                T.Draw(g, Text, Font, dis ? T.Dim : T.Err, r, ContentAlignment.MiddleCenter);
            }
            else if (Style == 3)
            {
                if (!dis && (hot || down)) T.Fill(g, r, 8, DangerHover ? Color.FromArgb(down ? 92 : 72, 32, 38) : Color.FromArgb(down ? 36 : 28, 33, 44));
                if (!dis && Focused) T.Stroke(g, r, 8, T.LineHi, 1f);
                T.Draw(g, Text, Font, dis ? T.Dim : (hot ? (DangerHover ? T.Err : T.Text) : T.Sub), r, ContentAlignment.MiddleCenter);
            }
            else if (Style == 4)
            {
                T.Fill(g, r, 7, dis ? Color.FromArgb(22, 26, 36) : (down ? Color.FromArgb(46, 54, 74) : (hot ? Color.FromArgb(38, 45, 62) : Color.FromArgb(26, 31, 44))));
                T.Stroke(g, r, 7, dis ? T.Line : (Focused ? T.Accent : (hot ? T.LineHi : T.Line)), 1f);
                T.Draw(g, Text, Font, dis ? T.Dim : (hot ? T.Text : Color.FromArgb(202, 210, 226)), r, ContentAlignment.MiddleCenter);
            }
            else
            {
                T.Fill(g, r, 8, dis ? Color.FromArgb(22, 26, 36) : (down ? Color.FromArgb(42, 49, 68) : (hot ? T.Line : Color.FromArgb(25, 30, 41))));
                T.Stroke(g, r, 8, dis ? T.Line : (Focused ? T.Accent : (hot ? T.LineHi : T.Line)), 1f);
                T.Draw(g, Text, Font, dis ? T.Dim : T.Text, r, ContentAlignment.MiddleCenter);
            }
        }
    }

    // ============ 下拉（全自绘 + 键盘/滚轮/屏幕边界钳位） ============
    public class Combo2 : Control
    {
        public string[] Items = new string[0];
        int sel = -1, hovIdx = -1;
        bool hot, open;
        ToolStripDropDown dd;
        ListBox lb;
        public event EventHandler Changed;

        public int SelectedIndex
        {
            get { return sel; }
            set { if (sel != value) { sel = value; Invalidate(); EventHandler h = Changed; if (h != null) h(this, EventArgs.Empty); } }
        }
        public void SetSilentIndex(int value)
        {
            if (sel != value) { sel = value; Invalidate(); }
        }
        public string SelectedText
        {
            get { return (Items != null && sel >= 0 && sel < Items.Length) ? Items[sel] : "—"; }
        }

        public Combo2()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Height = 36; Cursor = Cursors.Hand; Font = T.F(9.2f); BackColor = Color.Transparent;
            dd = new ToolStripDropDown { Padding = Padding.Empty, AutoClose = true, BackColor = T.Card, Renderer = new FlatRenderer() };
            lb = new ListBox
            {
                BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28,
                BackColor = Color.FromArgb(22, 26, 36), ForeColor = T.Text, Font = T.F(9.2f)
            };
            lb.DrawItem += LbDraw;
            lb.MouseMove += delegate(object s, MouseEventArgs e)
            {
                int idx = lb.IndexFromPoint(e.Location);
                if (idx != hovIdx)
                {
                    int prev = hovIdx;
                    hovIdx = idx;
                    if (prev >= 0 && prev < lb.Items.Count) lb.Invalidate(lb.GetItemRectangle(prev));
                    if (hovIdx >= 0 && hovIdx < lb.Items.Count) lb.Invalidate(lb.GetItemRectangle(hovIdx));
                }
            };
            lb.MouseLeave += delegate
            {
                if (hovIdx >= 0 && hovIdx < lb.Items.Count)
                {
                    int prev = hovIdx;
                    hovIdx = -1;
                    lb.Invalidate(lb.GetItemRectangle(prev));
                }
                else hovIdx = -1;
            };
            lb.Click += delegate { if (lb.SelectedIndex >= 0) { SelectedIndex = lb.SelectedIndex; dd.Close(); } };
            lb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && lb.SelectedIndex >= 0) { SelectedIndex = lb.SelectedIndex; dd.Close(); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape) { dd.Close(); e.Handled = true; Focus(); }
            };
            ToolStripControlHost host = new ToolStripControlHost(lb) { Padding = Padding.Empty, Margin = Padding.Empty, AutoSize = false };
            dd.Items.Add(host);
            dd.Opened += delegate
            {
                try
                {
                    if (dd.Width > 0 && dd.Height > 0)
                    {
                        Region old = dd.Region;
                        using (GraphicsPath gp = T.Round(new Rectangle(0, 0, dd.Width, dd.Height), 9))
                            dd.Region = new Region(gp);
                        if (old != null) old.Dispose();
                    }
                }
                catch { }
            };
            dd.Closed += delegate { open = false; hovIdx = -1; Invalidate(); };
        }

        void LbDraw(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lb.Items.Count) return;
            bool selItem = (e.Index == sel);
            bool hov = (e.Index == hovIdx) || ((e.State & DrawItemState.Selected) == DrawItemState.Selected);
            T.FillRectCached(e.Graphics, hov ? Color.FromArgb(38, 45, 62) : Color.FromArgb(22, 26, 36), e.Bounds);
            if (selItem)
                T.FillRectCached(e.Graphics, T.Accent, e.Bounds.X, e.Bounds.Y + 6, 3, e.Bounds.Height - 12);
            TextRenderer.DrawText(e.Graphics, (string)lb.Items[e.Index], lb.Font,
                new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 18), e.Bounds.Height),
                selItem ? T.Text : (hov ? T.Text : T.Sub),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        public void Open()
        {
            if (!Enabled || Items == null || Items.Length == 0 || dd == null || lb == null) return;
            hovIdx = -1;
            lb.BeginUpdate();
            try
            {
                lb.Items.Clear();
                lb.Items.AddRange(Items);
                if (sel >= 0 && sel < lb.Items.Count) lb.SelectedIndex = sel;
            }
            finally
            {
                lb.EndUpdate();
            }

            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int popW = Math.Max(80, Math.Min(Width, wa.Width - 16));
            int rawH = Math.Min(230, Math.Max(28, Items.Length * 28 + 6));
            Point topLeftScr = PointToScreen(new Point(0, 0));
            int spaceBelow = wa.Bottom - (topLeftScr.Y + Height + 4);
            int spaceAbove = (topLeftScr.Y - 4) - wa.Top;
            bool showAbove = (spaceBelow < rawH && spaceAbove > spaceBelow);
            int maxAvail = Math.Max(28, showAbove ? spaceAbove : spaceBelow);
            int h = Math.Min(rawH, maxAvail);

            int relX = 0;
            int scrX = topLeftScr.X;
            if (scrX + popW > wa.Right) relX = wa.Right - popW - scrX;
            if (scrX + relX < wa.Left) relX = wa.Left - scrX;
            int relY = showAbove ? (-h - 4) : (Height + 4);

            ((ToolStripControlHost)dd.Items[0]).Size = new Size(popW, h);
            dd.Show(this, new Point(relX, relY));
            open = true; Invalidate();
            try { lb.Focus(); } catch { }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled) { hot = false; if (open && dd != null) dd.Close(); }
            Invalidate();
            base.OnEnabledChanged(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Enabled && !open && Items != null && Items.Length > 0 && e.Delta != 0)
            {
                int dir = e.Delta > 0 ? -1 : 1;
                int next = sel + dir;
                if (sel < 0) next = 0;
                if (next < 0) next = 0;
                if (next >= Items.Length) next = Items.Length - 1;
                if (next != sel) SelectedIndex = next;
            }
            base.OnMouseWheel(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled) { base.OnKeyDown(e); return; }
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.F4)
            {
                Open();
                e.Handled = true;
                return;
            }
            if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) && Items != null && Items.Length > 0)
            {
                int dir = (e.KeyCode == Keys.Down) ? 1 : -1;
                int next = (sel < 0) ? 0 : Math.Max(0, Math.Min(Items.Length - 1, sel + dir));
                if (next != sel) SelectedIndex = next;
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }
        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (Enabled) { Focus(); Open(); } }
        protected override void OnMouseEnter(EventArgs e) { if (!hot) { hot = true; Invalidate(); } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hot) { hot = false; Invalidate(); } base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            bool dis = !Enabled;
            T.Fill(g, r, 8, dis ? Color.FromArgb(18, 21, 29) : (hot || open ? Color.FromArgb(24, 29, 41) : T.Inset));
            T.Stroke(g, r, 8, dis ? T.Line : ((open || Focused) ? T.Accent : (hot ? T.LineHi : T.Line)), 1f);
            T.Draw(g, SelectedText, Font, dis ? T.Dim : T.Text, new Rectangle(12, 0, Math.Max(0, Width - 38), Height), ContentAlignment.MiddleLeft);
            int cx = Width - 16, cy = Height / 2;
            Color arrowCol = dis ? T.Dim : (hot || open ? T.Text : T.Dim);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            T.DrawLineCached(g, arrowCol, 1.6f, true, cx - 4, cy - 2, cx, cy + 2);
            T.DrawLineCached(g, arrowCol, 1.6f, true, cx, cy + 2, cx + 4, cy - 2);
            g.SmoothingMode = old;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (dd != null)
                {
                    Region old = dd.Region;
                    dd.Region = null;
                    if (old != null) old.Dispose();
                    dd.Dispose();
                    dd = null;
                }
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
            T.FillRectCached(e.Graphics, Color.FromArgb(22, 26, 36), new Rectangle(Point.Empty, e.ToolStrip.Size));
        }
    }

    // ============ 输入框（焦点/悬停高亮 + 数值滚轮微调） ============
    public class Num2 : Panel
    {
        public TextBox Box;
        bool focused, hovered;
        public Num2(string val, int w)
        {
            BackColor = T.Card; Width = w; Height = 36;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = T.Inset, ForeColor = T.Text, Font = T.Mono(9.5f), Text = val };
            Box.SetBounds(11, 9, Math.Max(10, w - 22), 18);
            Box.GotFocus += delegate { focused = true; Box.BackColor = Color.FromArgb(24, 29, 41); Invalidate(); };
            Box.LostFocus += delegate { focused = false; Box.BackColor = hovered ? Color.FromArgb(20, 24, 34) : T.Inset; Invalidate(); };
            Box.MouseEnter += delegate { if (!hovered) { hovered = true; if (!focused) { Box.BackColor = Color.FromArgb(20, 24, 34); Invalidate(); } } };
            Box.MouseLeave += delegate { if (hovered) { hovered = false; if (!focused) { Box.BackColor = T.Inset; Invalidate(); } } };
            Box.MouseWheel += HandleWheel;
            Controls.Add(Box);
        }
        void HandleWheel(object sender, MouseEventArgs e)
        {
            if (Box.ReadOnly || !Box.Enabled || e.Delta == 0) return;
            int v;
            if (!int.TryParse(Box.Text.Trim(), out v)) return;
            int step = (ModifierKeys == Keys.Shift) ? 50 : (ModifierKeys == Keys.Control ? 1 : 10);
            int nv = v + (e.Delta > 0 ? step : -step);
            if (nv < 0) nv = 0;
            if (nv != v) { Box.Text = nv.ToString(); Box.SelectionStart = Box.TextLength; }
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (Box != null && Box.CanFocus) Box.Focus(); }
        protected override void OnMouseEnter(EventArgs e) { if (!hovered) { hovered = true; if (!focused) { Box.BackColor = Color.FromArgb(20, 24, 34); Invalidate(); } } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hovered) { hovered = false; if (!focused) { Box.BackColor = T.Inset; Invalidate(); } } base.OnMouseLeave(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { HandleWheel(this, e); base.OnMouseWheel(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 8, focused ? Color.FromArgb(24, 29, 41) : (hovered ? Color.FromArgb(20, 24, 34) : T.Inset));
            T.Stroke(g, r, 8, focused ? T.Accent : (hovered ? T.LineHi : T.Line), 1f);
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
            Cap = T.AddLabel(this, cap, T.F(9.5f), T.Text, 0, 4, Math.Max(10, width - 58), 20, ContentAlignment.TopLeft);
            Desc = T.AddLabel(this, desc, T.F(8.2f), T.Dim, 0, 24, Math.Max(10, width - 58), 18, ContentAlignment.TopLeft);
            Sw = new Toggle2();
            Sw.SetSilent(on);
            Sw.Left = Math.Max(0, width - 46); Sw.Top = 12;
            Controls.Add(Sw);
        }
    }

    // ============ 状态胶囊 ============
    public class Pill : Control
    {
        public string Cap = "", Val = "—";
        public Color ValColor = T.Text;
        public bool Dot = false, Breathing = false;
        public int RightPad = 0;
        bool active = true;
        float phase = 0f;
        Timer tm;

        public static int CalcHaloAlpha(float p, bool breathing)
        {
            if (float.IsNaN(p) || float.IsInfinity(p)) p = 0f;
            float s = 0.5f + 0.5f * (float)Math.Sin(p);
            float a = breathing ? (0.45f + 0.55f * s) : 1f;
            int alpha = (int)(65 * a);
            return alpha < 0 ? 0 : (alpha > 255 ? 255 : alpha);
        }

        public bool TimerEnabled { get { return tm != null && tm.Enabled; } }

        public Pill(string cap, int w)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Cap = cap; Width = w; Height = 50; BackColor = Color.Transparent;
            tm = new Timer { Interval = 50 };
            tm.Tick += delegate
            {
                if (Breathing && active && Visible)
                {
                    phase += 0.11f;
                    if (phase > 6.2832f) phase -= 6.2832f;
                    Invalidate();
                }
                else if (tm != null && tm.Enabled)
                {
                    tm.Stop();
                }
            };
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && tm != null && tm.Enabled) tm.Stop();
            else if (Visible && active && Breathing && tm != null && !tm.Enabled) tm.Start();
        }
        public void SetActive(bool on)
        {
            if (active == on) return;
            active = on;
            if (!active) { if (tm != null && tm.Enabled) tm.Stop(); }
            else if (Breathing && Visible && tm != null && !tm.Enabled) tm.Start();
        }
        public void Set(string val, Color c, bool breathing)
        {
            if (Val == val && ValColor == c && Breathing == breathing) return;
            Val = val; ValColor = c; Breathing = breathing;
            if (tm != null)
            {
                if (breathing && active && Visible && !tm.Enabled) tm.Start();
                if ((!breathing || !active || !Visible) && tm.Enabled) tm.Stop();
            }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 10, T.Card);
            T.Stroke(g, r, 10, T.Line, 1f);

            int tx = 12;
            if (Dot)
            {
                int alpha = CalcHaloAlpha(phase, Breathing);
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                T.FillEllipseCached(g, Color.FromArgb(alpha, ValColor), 10, 10, 16, 16);
                T.FillEllipseCached(g, ValColor, 14, 14, 8, 8);
                g.SmoothingMode = old;
                tx = 29;
            }
            int tw = Math.Max(0, Width - tx - 8 - RightPad);
            T.Draw(g, Cap, T.F(8f), T.Dim, new Rectangle(tx, 7, tw, 15), ContentAlignment.MiddleLeft);
            T.Draw(g, Val, T.FB(9.6f), ValColor, new Rectangle(tx, 23, tw, 20), ContentAlignment.MiddleLeft);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && tm != null) { tm.Stop(); tm.Dispose(); tm = null; }
            base.Dispose(disposing);
        }
    }

    // ============ 顶部切换条（宽度缓存 + 键盘左右切换） ============
    public class TabBar : Control
    {
        public string[] Items = new string[0];
        int sel = 0, hot = -1;
        int[] cachedWidths;
        Font cachedFont;
        string[] cachedItems;
        public event EventHandler Changed;

        public int SelectedIndex
        {
            get { return sel; }
            set
            {
                if (Items != null && sel != value && value >= 0 && value < Items.Length)
                {
                    sel = value;
                    Invalidate();
                    EventHandler h = Changed;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }
        public TabBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Height = 34; BackColor = Color.Transparent; Font = T.F(9.2f); Cursor = Cursors.Hand;
        }
        void EnsureWidths()
        {
            if (Items == null || Items.Length == 0) { cachedWidths = new int[0]; cachedItems = Items; cachedFont = Font; return; }
            bool same = (cachedWidths != null && cachedItems == Items && cachedWidths.Length == Items.Length && ReferenceEquals(cachedFont, Font));
            if (same) return;
            cachedWidths = new int[Items.Length];
            for (int i = 0; i < Items.Length; i++)
                cachedWidths[i] = TextRenderer.MeasureText(Items[i] ?? "", Font).Width + 30;
            cachedItems = Items;
            cachedFont = Font;
        }
        int Hit(Point p)
        {
            EnsureWidths();
            int x = 0;
            for (int i = 0; i < cachedWidths.Length; i++)
            {
                int w = cachedWidths[i];
                if (p.X >= x && p.X < x + w) return i;
                x += w + 6;
            }
            return -1;
        }
        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Home || keyData == Keys.End) return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Items != null && Items.Length > 0)
            {
                if (e.KeyCode == Keys.Right) { SelectedIndex = Math.Min(Items.Length - 1, sel + 1); e.Handled = true; return; }
                if (e.KeyCode == Keys.Left) { SelectedIndex = Math.Max(0, sel - 1); e.Handled = true; return; }
                if (e.KeyCode == Keys.Home) { SelectedIndex = 0; e.Handled = true; return; }
                if (e.KeyCode == Keys.End) { SelectedIndex = Items.Length - 1; e.Handled = true; return; }
            }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { if (hot != -1) { hot = -1; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); int h = Hit(PointToClient(Cursor.Position)); if (h >= 0) SelectedIndex = h; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            EnsureWidths();
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            int x = 0;
            Font boldFont = T.FB(9.2f);
            for (int i = 0; i < cachedWidths.Length; i++)
            {
                int w = cachedWidths[i];
                Rectangle r = new Rectangle(x, 0, w, Height - 1);
                bool cur = (i == sel);
                if (cur) T.Fill(g, r, 8, Color.FromArgb(26, 31, 44));
                else if (i == hot) T.Fill(g, r, 8, Color.FromArgb(20, 24, 34));
                if (cur && Focused) T.Stroke(g, r, 8, T.LineHi, 1f);
                T.Draw(g, Items[i], cur ? boldFont : Font, cur ? T.Text : (i == hot ? T.Sub : T.Dim), r, ContentAlignment.MiddleCenter);
                if (cur)
                    T.DrawLineCached(g, T.Accent, 2f, true, x + 12, Height - 2, x + w - 12, Height - 2);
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
            tm = new Timer { Interval = 30 };
            tm.Tick += delegate
            {
                if (!Visible) { a = 0f; tm.Stop(); return; }
                if (hold > 0) { hold -= 30; return; }
                a -= 0.09f;
                if (a <= 0f) { a = 0f; Visible = false; tm.Stop(); }
                Invalidate();
            };
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && tm != null && tm.Enabled) { tm.Stop(); a = 0f; }
        }
        public void Pop(string s)
        {
            if (IsDisposed || tm == null) return;
            Text = s; a = 1f; hold = 1400; Visible = true; BringToFront(); tm.Start(); Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (a <= 0.01f || Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            Color baseBg = T.BgOf(Parent);
            g.Clear(baseBg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 15, T.Mix(baseBg, Color.FromArgb(38, 45, 64), a));
            T.Stroke(g, r, 15, T.Mix(baseBg, Color.FromArgb(74, 86, 114), a), 1f);
            T.Draw(g, Text, Font, T.Mix(baseBg, Color.White, a), r, ContentAlignment.MiddleCenter);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && tm != null) { tm.Stop(); tm.Dispose(); tm = null; }
            base.Dispose(disposing);
        }
    }

    // ============ 日志控制台（零闪烁批处理 + 行边界裁剪 + 精确滚动条） ============
    public class LogBox : Panel
    {
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        const int EM_GETFIRSTVISIBLELINE = 0x00CE;
        const int EM_LINESCROLL = 0x00B6;
        const int WM_SETREDRAW = 0x000B;

        const int MaxLines = 2000;
        const int TrimLines = 500;
        const int MaxChars = 180000;

        public RichTextBox Box;
        bool dragging = false, batching = false, thumbHot = false;
        int dragOffsetY = 0;
        int lastFirst = -1, lastTotal = -1;
        int lineCount = 0;

        void SetRedraw(bool enable)
        {
            if (Box != null && Box.IsHandleCreated)
                SendMessage(Box.Handle, WM_SETREDRAW, (IntPtr)(enable ? 1 : 0), IntPtr.Zero);
        }

        public void BeginBatch()
        {
            if (batching) return;
            batching = true;
            SetRedraw(false);
        }
        public void EndBatch()
        {
            if (!batching) return;
            batching = false;
            try
            {
                if (Box != null && !Box.IsDisposed)
                {
                    Box.SelectionStart = Box.TextLength;
                    Box.ScrollToCaret();
                }
            }
            catch { }
            finally
            {
                SetRedraw(true);
                if (Box != null && !Box.IsDisposed) Box.Invalidate();
            }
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
            Box = new RichTextBox
            {
                BorderStyle = BorderStyle.None, BackColor = T.Inset, ForeColor = T.Sub, Font = T.Mono(8.8f),
                ReadOnly = true, DetectUrls = false, WordWrap = true, ShortcutsEnabled = true,
                ScrollBars = RichTextBoxScrollBars.None
            };
            Box.SetBounds(12, 10, 100, 100);
            Box.VScroll += delegate { InvalidateIfScrollChanged(); };
            Box.MouseWheel += delegate { InvalidateIfScrollChanged(); };
            Box.KeyUp += delegate { InvalidateIfScrollChanged(); };
            Box.KeyDown += BoxKeyDown;
            Controls.Add(Box);
        }

        void BoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.C && Box != null && Box.SelectionLength == 0)
            {
                try
                {
                    if (Box.TextLength > 0) Clipboard.SetText(Box.Text);
                }
                catch { }
                e.SuppressKeyPress = true;
                e.Handled = true;
            }
        }

        void InvalidateIfScrollChanged()
        {
            int total, vis, first;
            ScrollMetrics(out total, out vis, out first);
            if (first != lastFirst || total != lastTotal)
            {
                lastFirst = first;
                lastTotal = total;
                Invalidate();
            }
        }

        void ScrollMetrics(out int total, out int vis, out int first)
        {
            total = Math.Max(1, Box.GetLineFromCharIndex(Box.TextLength) + 1);
            vis = Math.Max(1, Box.Height / Math.Max(12, Box.Font.Height + 1));
            first = Box.IsHandleCreated ? Math.Max(0, (int)SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero)) : 0;
        }

        bool GetThumbRect(out int thumbY, out int thumbH, out int trackH, out int maxFirst, out int first)
        {
            int total, vis;
            ScrollMetrics(out total, out vis, out first);
            maxFirst = total - vis;
            trackH = Math.Max(20, Height - 16);
            if (maxFirst <= 0) { thumbY = 8; thumbH = trackH; return false; }
            thumbH = Math.Min(trackH, Math.Max(26, (int)((float)vis / total * trackH)));
            thumbY = 8 + (int)((float)Math.Min(first, maxFirst) / maxFirst * (trackH - thumbH));
            return true;
        }

        void ScrollToThumbTop(int topY)
        {
            int thumbY, thumbH, trackH, maxFirst, first;
            if (!GetThumbRect(out thumbY, out thumbH, out trackH, out maxFirst, out first)) return;
            int avail = Math.Max(1, trackH - thumbH);
            double ratio = (double)(topY - 8) / avail;
            if (ratio < 0.0) ratio = 0.0;
            else if (ratio > 1.0) ratio = 1.0;
            int target = (int)Math.Round(ratio * maxFirst);
            int delta = target - first;
            if (delta != 0 && Box.IsHandleCreated)
            {
                SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);
                lastFirst = target;
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.C && Box != null)
            {
                try
                {
                    string txt = Box.SelectedText.Length > 0 ? Box.SelectedText : Box.Text;
                    if (!string.IsNullOrEmpty(txt)) Clipboard.SetText(txt);
                }
                catch { }
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || e.X < Width - 16) return;
            int thumbY, thumbH, trackH, maxFirst, first;
            if (!GetThumbRect(out thumbY, out thumbH, out trackH, out maxFirst, out first)) return;
            dragging = true;
            Capture = true;
            if (e.Y >= thumbY && e.Y <= thumbY + thumbH)
            {
                dragOffsetY = e.Y - thumbY;
            }
            else
            {
                dragOffsetY = thumbH / 2;
                ScrollToThumbTop(e.Y - dragOffsetY);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                ScrollToThumbTop(e.Y - dragOffsetY);
                return;
            }
            bool hot = (e.X >= Width - 16 && e.Y >= 4 && e.Y <= Height - 4);
            if (hot != thumbHot) { thumbHot = hot; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!dragging && thumbHot) { thumbHot = false; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; Capture = false; Invalidate(); }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragging && !Capture) { dragging = false; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Box != null && Box.IsHandleCreated && e.Delta != 0)
            {
                int lines = e.Delta > 0 ? -3 : 3;
                SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)lines);
                InvalidateIfScrollChanged();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            Graphics g = e.Graphics;
            g.Clear(T.BgOf(Parent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            T.Fill(g, r, 10, T.Inset);
            T.Stroke(g, r, 10, T.Line, 1f);

            int thumbY, thumbH, trackH, maxFirst, first;
            if (GetThumbRect(out thumbY, out thumbH, out trackH, out maxFirst, out first))
            {
                Color thumbCol = dragging ? T.Accent : (thumbHot ? Color.FromArgb(92, 106, 140) : Color.FromArgb(66, 76, 102));
                int tw = (thumbHot || dragging) ? 5 : 4;
                int tx = Width - 9 - (tw - 4);
                T.Fill(g, new Rectangle(tx, thumbY, tw, thumbH), 2, thumbCol);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box != null) Box.SetBounds(12, 10, Math.Max(1, Width - 26), Math.Max(1, Height - 20));
        }

        void TrimIfNeeded()
        {
            if (lineCount <= MaxLines && Box.TextLength <= MaxChars) return;
            string text = Box.Text;
            int len = text.Length;
            if (len == 0) { lineCount = 0; return; }

            int cutIndex = 0;
            int removedLines = 0;
            if (lineCount > MaxLines)
            {
                int targetLines = Math.Min(TrimLines, Math.Max(1, lineCount - 1));
                int pos = 0;
                while (removedLines < targetLines && pos < len)
                {
                    int nl = text.IndexOf('\n', pos);
                    if (nl < 0) break;
                    removedLines++;
                    pos = nl + 1;
                }
                cutIndex = pos;
            }
            else
            {
                int half = len / 2;
                int nl = text.IndexOf('\n', half);
                cutIndex = (nl >= 0 && nl + 1 < len) ? (nl + 1) : half;
                for (int i = 0; i < cutIndex; i++)
                    if (text[i] == '\n') removedLines++;
            }

            if (cutIndex <= 0 || cutIndex >= len) return;

            bool restoreRedraw = !batching;
            if (restoreRedraw) SetRedraw(false);
            try
            {
                Box.Select(0, cutIndex);
                Box.ReadOnly = false;
                Box.SelectedText = "";
                Box.ReadOnly = true;
                lineCount = Math.Max(0, lineCount - removedLines);
            }
            finally
            {
                if (restoreRedraw) SetRedraw(true);
            }
        }

        public void Append(string time, string msg, Color c)
        {
            bool follow = batching || IsNearBottom();
            int prevFirst = (!follow && Box.IsHandleCreated) ? (int)SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero) : 0;
            TrimIfNeeded();
            Box.SelectionStart = Box.TextLength;
            Box.SelectionLength = 0;
            Box.SelectionColor = T.Dim; Box.AppendText(time + "  ");
            Box.SelectionColor = c; Box.AppendText((msg ?? "") + Environment.NewLine);
            int added = 1;
            if (msg != null)
                for (int i = 0; i < msg.Length; i++)
                    if (msg[i] == '\n') added++;
            lineCount += added;
            if (!batching)
            {
                if (follow) { Box.SelectionStart = Box.TextLength; Box.ScrollToCaret(); }
                else if (Box.IsHandleCreated)
                {
                    int delta = prevFirst - (int)SendMessage(Box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                    if (delta != 0) SendMessage(Box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);
                }
                InvalidateIfScrollChanged();
            }
        }

        public void Clear()
        {
            Box.Clear();
            lineCount = 0;
            lastFirst = -1;
            lastTotal = -1;
            Invalidate();
        }
    }
}
