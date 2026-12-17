using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MartianGothicHD
{
    /// <summary>Red Planet Tactical (2000s Skin-Era): dark titanium, Mars alarm red, ice-blue LCD, 45° chamfers.</summary>
    static class Theme
    {
        public static readonly Color BgMain      = Color.FromArgb(19, 22, 27);   // #13161b
        public static readonly Color BgNav       = Color.FromArgb(24, 28, 35);   // #181c23
        public static readonly Color BgRow       = Color.FromArgb(26, 31, 39);   // #1a1f27
        public static readonly Color BgRowFocus  = Color.FromArgb(60, 23, 24);   // #3c1718
        public static readonly Color BgControl   = Color.FromArgb(16, 19, 24);   // #101318
        public static readonly Color Border      = Color.FromArgb(52, 61, 74);   // #343d4a
        public static readonly Color BorderDim   = Color.FromArgb(38, 46, 58);   // #262e3a
        public static readonly Color MarsRed     = Color.FromArgb(200, 50, 40);  // #c83228
        public static readonly Color MarsRedHi   = Color.FromArgb(255, 89, 79);  // #ff594f
        public static readonly Color MarsRedDark = Color.FromArgb(143, 29, 22);  // #8f1d16
        public static readonly Color IceBlue     = Color.FromArgb(100, 200, 232);// #64c8e8
        public static readonly Color TextMain    = Color.FromArgb(220, 228, 238);// #dce4ee
        public static readonly Color TextDim     = Color.FromArgb(148, 164, 184);

        // Shared, cached fonts: they are used in OnPaint handlers, so creating a new Font per call
        // would leak GDI handles until the finalizer runs. Never dispose a font returned from here.
        static readonly System.Collections.Generic.Dictionary<string, Font> fontCache =
            new System.Collections.Generic.Dictionary<string, Font>();

        static Font Cached(string family, float size, FontStyle style)
        {
            var key = family + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (fontCache)
            {
                Font f;
                if (!fontCache.TryGetValue(key, out f))
                    fontCache[key] = f = new Font(family, size, style, GraphicsUnit.Point);
                return f;
            }
        }

        public static Font Display(float size, FontStyle style = FontStyle.Bold)
        {
            return Cached("Segoe UI", size, style);
        }

        public static Font Mono(float size, FontStyle style = FontStyle.Regular)
        {
            return Cached("Consolas", size, style);
        }

        public static GraphicsPath ChamferRect(Rectangle r, int cut)
        {
            var p = new GraphicsPath();
            int x1 = r.Left, y1 = r.Top, x2 = r.Right - 1, y2 = r.Bottom - 1;
            p.AddPolygon(new[]
            {
                new Point(x1, y1),
                new Point(x2 - cut, y1),
                new Point(x2, y1 + cut),
                new Point(x2, y2),
                new Point(x1, y2),
            });
            return p;
        }

        public static void ScaleToDpi(Control root)
        {
            float scale;
            using (var g = root.CreateGraphics())
                scale = g.DpiX / 96f;
            if (Math.Abs(scale - 1f) < 0.01f)
                return;
            root.Scale(new SizeF(scale, scale));
        }
    }

    sealed class RowPanel : Panel
    {
        bool focused;
        public bool Highlighted
        {
            get { return focused; }
            set { if (focused != value) { focused = value; Invalidate(); } }
        }

        public RowPanel()
        {
            DoubleBuffered = true;
            Size = new Size(672, 38);
            BackColor = Theme.BgRow;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            if (focused)
            {
                using (var br = new LinearGradientBrush(r, Theme.BgRowFocus, Theme.BgRow, LinearGradientMode.Horizontal))
                    g.FillRectangle(br, r);
                using (var bar = new SolidBrush(Theme.MarsRedHi))
                    g.FillRectangle(bar, 0, 0, 4, r.Height);
                using (var pen = new Pen(Theme.MarsRed))
                    g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
            }
            else
            {
                using (var br = new SolidBrush(Theme.BgRow))
                    g.FillRectangle(br, r);
                using (var pen = new Pen(Theme.BorderDim))
                    g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
            }
        }
    }

    sealed class RetroToggle : Control
    {
        bool isOn;
        public bool Checked
        {
            get { return isOn; }
            set { if (isOn != value) { isOn = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }
        public event EventHandler CheckedChanged;

        public RetroToggle()
        {
            Size = new Size(82, 24);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            using (var bg = new SolidBrush(Theme.BgControl))
                g.FillRectangle(bg, r);
            using (var pen = new Pen(isOn ? Theme.IceBlue : Theme.Border))
                g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);

            // proportions follow the control height (24 px at 100 %), so the switch also fits at 150 / 200 %
            float k = r.Height / 24f;
            int m = Math.Max(2, (int)Math.Round(3 * k)), kw = (int)Math.Round(25 * k);
            var knob = isOn ? new Rectangle(r.Width - m - kw, m, kw, r.Height - 2 * m) : new Rectangle(m, m, kw, r.Height - 2 * m);
            using (var kb = new SolidBrush(isOn ? Theme.IceBlue : Color.FromArgb(74, 86, 104)))
                g.FillRectangle(kb, knob);

            var txt = isOn ? T.Get("on") : T.Get("off");
            var txtRect = isOn ? new Rectangle(m, 0, r.Width - kw - 3 * m, r.Height) : new Rectangle(kw + 2 * m, 0, r.Width - kw - 3 * m, r.Height);
            TextRenderer.DrawText(g, txt, Theme.Display(8.5f, FontStyle.Bold), txtRect,
                isOn ? Theme.IceBlue : Theme.TextDim, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    sealed class RetroCombo : Control
    {
        string[] items = new string[0];
        int selectedIndex;

        public string[] Items
        {
            get { return items; }
            set { items = value ?? new string[0]; if (selectedIndex >= items.Length) selectedIndex = 0; Invalidate(); }
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                if (items.Length == 0) return;
                int v = ((value % items.Length) + items.Length) % items.Length;
                if (selectedIndex != v)
                {
                    selectedIndex = v;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public event EventHandler SelectedIndexChanged;

        public RetroCombo()
        {
            Size = new Size(280, 26);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnClick(EventArgs e)
        {
            SelectedIndex = selectedIndex + 1;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            using (var bg = new SolidBrush(Theme.BgControl))
                g.FillRectangle(bg, r);
            using (var pen = new Pen(Theme.Border))
                g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);

            var txt = (selectedIndex >= 0 && selectedIndex < items.Length) ? items[selectedIndex] : "";
            TextRenderer.DrawText(g, txt, Theme.Display(9f, FontStyle.Regular),
                new Rectangle(8, 0, r.Width - 28, r.Height), Theme.IceBlue,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "▾", Theme.Display(9f),
                new Rectangle(r.Width - 22, 0, 18, r.Height), Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    sealed class RetroSlider : Control
    {
        int min = 0, max = 100, val = 50;
        bool dragging;

        public int Minimum { get { return min; } set { min = value; Invalidate(); } }
        public int Maximum { get { return max; } set { max = value; Invalidate(); } }
        public int Value
        {
            get { return val; }
            set
            {
                int c = Math.Max(min, Math.Min(max, value));
                if (val != c)
                {
                    val = c;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }
        public event EventHandler ValueChanged;

        public RetroSlider()
        {
            Size = new Size(260, 22);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        void SetFromX(int x)
        {
            float frac = Math.Max(0f, Math.Min(1f, (x - 7f) / Math.Max(1f, Width - 14f)));
            Value = min + (int)Math.Round(frac * (max - min));
        }

        protected override void OnMouseDown(MouseEventArgs e) { dragging = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int cy = Height / 2;
            var track = new Rectangle(0, cy - 4, Width, 8);
            using (var bg = new SolidBrush(Theme.BgControl))
                g.FillRectangle(bg, track);
            using (var pen = new Pen(Theme.Border))
                g.DrawRectangle(pen, track.X, track.Y, track.Width - 1, track.Height - 1);

            float frac = max > min ? (float)(val - min) / (max - min) : 0f;
            int fillW = (int)Math.Round(frac * (Width - 2));
            if (fillW > 0)
                using (var fb = new SolidBrush(Theme.IceBlue))
                    g.FillRectangle(fb, 1, cy - 3, fillW, 6);

            int tx = Math.Max(0, Math.Min(Width - 12, (int)Math.Round(frac * (Width - 12))));
            var thumb = new Rectangle(tx, cy - 9, 12, 18);
            using (var tb = new SolidBrush(Color.White))
                g.FillRectangle(tb, thumb);
            using (var tp = new Pen(Theme.IceBlue))
                g.DrawRectangle(tp, thumb.X, thumb.Y, thumb.Width - 1, thumb.Height - 1);
        }
    }

    sealed class RetroButton : Control
    {
        public bool Primary { get; set; }
        public bool ActiveNav { get; set; }
        public bool Chamfered { get; set; }
        bool hovered;
        bool focusGlow;
        public bool FocusGlow { get { return focusGlow; } set { if (focusGlow != value) { focusGlow = value; Invalidate(); } } }
        public void PerformClick() { OnClick(EventArgs.Empty); }

        public RetroButton()
        {
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = ClientRectangle;

            Color cTop, cBot, border, fg;
            if (Primary)
            {
                cTop = hovered ? Theme.MarsRedHi : Theme.MarsRed;
                cBot = Theme.MarsRedDark;
                border = focusGlow ? Color.White : Theme.MarsRedHi;
                fg = Color.White;
            }
            else if (ActiveNav)
            {
                cTop = Theme.MarsRedDark;
                cBot = Color.FromArgb(110, 24, 18);
                border = Theme.MarsRedHi;
                fg = Color.White;
            }
            else
            {
                cTop = hovered ? Color.FromArgb(46, 55, 68) : Color.FromArgb(35, 42, 53);
                cBot = Color.FromArgb(26, 31, 40);
                border = focusGlow ? Theme.IceBlue : Theme.Border;
                fg = ActiveNav ? Color.White : Theme.TextMain;
            }

            if (Chamfered)
            {
                using (var path = Theme.ChamferRect(r, 10))
                using (var br = new LinearGradientBrush(r, cTop, cBot, LinearGradientMode.Vertical))
                using (var pen = new Pen(border, focusGlow ? 2f : 1f))
                {
                    g.FillPath(br, path);
                    g.DrawPath(pen, path);
                }
            }
            else
            {
                using (var br = new LinearGradientBrush(r, cTop, cBot, LinearGradientMode.Vertical))
                    g.FillRectangle(br, r);
                using (var pen = new Pen(border, focusGlow ? 2f : 1f))
                    g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
            }

            var flags = Chamfered
                ? TextFormatFlags.VerticalCenter | TextFormatFlags.Left
                : TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;
            var tr = Chamfered ? new Rectangle(14, 0, r.Width - 18, r.Height) : r;
            TextRenderer.DrawText(g, Text, Font ?? Theme.Display(9.5f, FontStyle.Bold), tr, fg, flags);
        }
    }
}
