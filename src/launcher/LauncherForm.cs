using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MartianGothicHD
{
    enum RowKind { Toggle, Choice, Number, Action, Info }

    /// <summary>One settings line. Values live in HdSettings, so the Start page and the detail pages share them.</summary>
    sealed class Row
    {
        public string Label;
        public RowKind Kind;
        public Func<string> Value;
        public Func<bool> IsOn;
        public Action<int> Change;
        public Action Activate;
    }

    sealed class Page
    {
        public string Title;
        public Color C0, C1, C2;               // blade colour: centre, middle, rim
        public readonly List<Row> Rows = new List<Row>();
        public string Side;                    // "start" | "info" | null
        public Func<string> Note;              // small text above the footer
        public Func<Color> NoteColor;
        public int Scroll;
    }

    /// <summary>
    /// HD launcher in the "blades" style: every page is a curved blade, the others are stacked as silver strips
    /// with a tab at the window edges, LB/RB slide them. Everything is drawn here (no child controls), so the
    /// curves, the sliding and the scaling stay exact. Colours: one family from the game, one shade per page.
    /// </summary>
    sealed class LauncherForm : Form
    {
        // Layout (unscaled, 16:9)
        const int W = 1024, H = 576, S = 36, C = 11, TB = 11, TabTop = 80, TabBot = 400;
        const int HeadH = 72, FootH = 74, RowsTop = 92, RowH = 40, RowGap = 6, SideGap = 20, SideRows = 420;
        const int EdgePts = 145;

        readonly string gameDir;
        readonly HdSettings settings;
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<Page> pages = new List<Page>();
        readonly string uninstSetup;
        Image labsLogo;
        float scale = 1f;          // window DPI / 96
        float renderScale = 1f;    // scale of the surface currently drawn on (window or /snapshot bitmap)

        int cur, focus;
        float[] edgeX;                         // animated left-edge x of the active / right-hand blades
        PadKind activePadKind = PadKind.None;
        bool snapshotMode;
        string statusMessage;
        DateTime statusUntil = DateTime.MinValue;
        ushort prevButtons;
        int prevAxisY, prevAxisX;
        DateTime nextRepeat = DateTime.MinValue;

        UpdateInfo pendingUpdate;
        string updateText;
        bool updateBusy, updateChecked;

        sealed class Hit { public RectangleF R; public Action OnClick; public Action<MouseEventArgs> OnPoint; public string Tip; public bool Hand = true; }
        readonly List<Hit> hits = new List<Hit>();
        string shownTip;

        static readonly Color BgSilver = Color.FromArgb(139, 143, 148);
        // page titles: Segoe UI Semibold (ships with Windows 7+), falls back to Segoe UI Bold
        static readonly Font TitleFont = MakeTitleFont();
        static Font MakeTitleFont()
        {
            var f = new Font("Segoe UI Semibold", 18f, FontStyle.Regular, GraphicsUnit.Point);
            if (f.Name != "Segoe UI Semibold") { f.Dispose(); f = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Point); }
            return f;
        }
        static readonly Color Accent = Color.FromArgb(100, 200, 232);

        public LauncherForm(string gameDir)
        {
            this.gameDir = gameDir;
            settings = HdSettings.Load(gameDir);
            sounds.Enabled = settings.Sounds;
            uninstSetup = Path.Combine(gameDir, Game.PatchDir, "MartianGothicHD_Setup.exe");
            updateText = settings.UpdateCheck ? T.Get("i_upd_checking") : T.Get("btn_check_upd");

            Text = T.Get("title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            scale = WindowDpi() / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));

            var icoPath = Path.Combine(gameDir, "mg.ico");
            if (File.Exists(icoPath))
            {
                try { Icon = new Icon(icoPath); } catch (Exception) { }
            }
            try
            {
                var s = typeof(LauncherForm).Assembly.GetManifestResourceStream("labs.png");
                if (s != null) labsLogo = Image.FromStream(s);
            }
            catch (Exception) { }

            BuildPages();
            edgeX = new float[pages.Count];
            for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i);

            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
            Shown += (o, e) => MaybeAutoCheckUpdate();
        }

        // ------------------------------------------------------------------ DPI

        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);

        /// <summary>DPI of the monitor the window is on (per-monitor aware), else the system DPI.</summary>
        float WindowDpi()
        {
            try
            {
                uint d = GetDpiForWindow(Handle);
                if (d > 0) return d;
            }
            catch (EntryPointNotFoundException) { }
            using (var g = CreateGraphics()) return g.DpiX;
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED)
            {
                // moved to a monitor with another scale: redraw sharp at the new size Windows suggests
                scale = (m.WParam.ToInt64() & 0xFFFF) / 96f;
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                Bounds = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
                Invalidate();
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // ------------------------------------------------------------------ pages

        Row Toggle(string key, Func<bool> get, Action<bool> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Toggle, IsOn = get,
                Value = () => get() ? T.Get("on") : T.Get("off"),
                Change = d => set(!get()),
            };
        }

        Row Choice(string key, string[] items, Func<int> get, Action<int> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Choice,
                Value = () => items[Math.Max(0, Math.Min(items.Length - 1, get()))],
                Change = d => set(((get() + d) % items.Length + items.Length) % items.Length),
            };
        }

        Row Number(string key, int min, int max, int step, Func<int> get, Action<int> set)
        {
            return new Row
            {
                Label = T.Get(key), Kind = RowKind.Number,
                Value = () => get() + " %",
                Change = d => set(Math.Max(min, Math.Min(max, get() + d * step))),
            };
        }

        Row Act(string key, Func<string> value, Action act)
        {
            return new Row { Label = T.Get(key), Kind = RowKind.Action, Value = value, Activate = act };
        }

        Row Info(string key, Func<string> value)
        {
            return new Row { Label = T.Get(key), Kind = RowKind.Info, Value = value };
        }

        Page NewPage(string key, int r0, int g0, int b0, int r1, int g1, int b1, int r2, int g2, int b2)
        {
            var p = new Page { Title = T.Get(key), C0 = Color.FromArgb(r0, g0, b0), C1 = Color.FromArgb(r1, g1, b1), C2 = Color.FromArgb(r2, g2, b2) };
            pages.Add(p);
            return p;
        }

        void BuildPages()
        {
            var s = settings;
            string[] modes = { T.Get("g_mode_borderless"), T.Get("g_mode_fullscreen"), T.Get("g_mode_windowed") };
            Func<int> getMode = () => s.DisplayMode == "fullscreen" ? 1 : s.DisplayMode == "windowed" ? 2 : 0;
            Action<int> setMode = v => s.DisplayMode = v == 1 ? "fullscreen" : v == 2 ? "windowed" : "borderless";

            // Mars family: one shade per page, Info the calmest
            var start = NewPage("nav_start", 0xc3, 0x41, 0x2f, 0x7a, 0x1c, 0x14, 0x4a, 0x0f, 0x0b);
            start.Side = "start";
            start.Rows.Add(Choice("g_mode", modes, getMode, setMode));
            start.Rows.Add(Toggle("c_modern_pad", () => s.ModernPad, v => s.ModernPad = v));
            start.Rows.Add(Toggle("c_modern_kb", () => s.ModernKeyboard, v => s.ModernKeyboard = v));
            start.Rows.Add(Toggle("s_quicksave", () => s.QuickSave, v => s.QuickSave = v));
            start.Rows.Add(Toggle("s_freesave", () => s.FreeSaveMenu, v => s.FreeSaveMenu = v));
            start.Rows.Add(Toggle("s_subtitles", () => s.Subtitles, v => s.Subtitles = v));

            var gfx = NewPage("nav_graphics", 0xc8, 0x62, 0x2a, 0x7e, 0x34, 0x12, 0x48, 0x1c, 0x09);
            gfx.Rows.Add(Choice("g_mode", modes, getMode, setMode));
            gfx.Rows.Add(Choice("g_aspect", new[] { T.Get("g_aspect_43"), T.Get("g_aspect_stretch") },
                () => s.AspectRatio == "stretch" ? 1 : 0, v => s.AspectRatio = v == 1 ? "stretch" : "4:3"));
            gfx.Rows.Add(Choice("g_3d_scale", new[] { T.Get("g_scale_1x"), T.Get("g_scale_2x"), T.Get("g_scale_3x"), T.Get("g_scale_4x") },
                () => s.Scale3D - 1, v => s.Scale3D = v + 1));
            gfx.Rows.Add(Toggle("g_vsync", () => s.VSync, v => s.VSync = v));
            gfx.Rows.Add(Number("g_gamma", 50, 150, 5, () => s.Gamma, v => s.Gamma = v));
            // Monitor row only when more than one screen is attached. Entry 0 = primary display (dgVoodoo "default"),
            // entry n = dgVoodoo FullScreenOutput n, in Windows display-number order (\\.\DISPLAY1, 2, ...).
            var screens = Screen.AllScreens;
            if (screens.Length > 1)
            {
                Array.Sort(screens, (a, b) => DisplayNumber(a).CompareTo(DisplayNumber(b)));
                var names = new string[screens.Length + 1];
                var prim = Screen.PrimaryScreen.Bounds;
                names[0] = T.Format("g_monitor_primary", prim.Width, prim.Height);
                for (int i = 0; i < screens.Length; i++)
                    names[i + 1] = string.Format("#{0} ({1} × {2})", i + 1, screens[i].Bounds.Width, screens[i].Bounds.Height);
                gfx.Rows.Add(Choice("g_monitor", names, () => Math.Min(s.Monitor, names.Length - 1), v => s.Monitor = v));
            }

            var ctl = NewPage("nav_controller", 0xb5, 0x87, 0x4a, 0x6c, 0x4a, 0x22, 0x3b, 0x27, 0x10);
            ctl.Rows.Add(Toggle("c_enable", () => s.ControllerEnabled, v => s.ControllerEnabled = v));
            ctl.Rows.Add(Number("c_deadzone", 5, 50, 1, () => s.Deadzone, v => s.Deadzone = v));
            ctl.Rows.Add(Toggle("c_modern_pad", () => s.ModernPad, v => s.ModernPad = v));
            ctl.Rows.Add(Toggle("c_modern_kb", () => s.ModernKeyboard, v => s.ModernKeyboard = v));
            ctl.Rows.Add(Toggle("c_hold_aim", () => s.HoldToAim, v => s.HoldToAim = v));
            ctl.Rows.Add(Toggle("c_auto_aim", () => s.AutoAim, v => s.AutoAim = v));
            ctl.Rows.Add(Choice("c_charswap", new[] { T.Get("c_charswap_lr"), T.Get("c_charswap_select") },
                () => s.CharSwap == "select" ? 1 : 0, v => s.CharSwap = v == 1 ? "select" : "lbrb"));
            ctl.Rows.Add(Choice("c_glyphs", new[] { T.Get("c_glyphs_auto"), T.Get("c_glyphs_xbox"), T.Get("c_glyphs_ps") },
                () => s.GlyphStyle == "xbox" ? 1 : s.GlyphStyle == "ps" ? 2 : 0, v => s.GlyphStyle = v == 1 ? "xbox" : v == 2 ? "ps" : "auto"));

            var bind = NewPage("nav_bindings", 0x8e, 0x3b, 0x2c, 0x55, 0x20, 0x16, 0x2e, 0x10, 0x0b);
            foreach (var k in new[] { "b_use", "b_run", "b_aim", "b_fire", "b_inv", "b_swap", "b_menu" })
            {
                var key = k;
                bool swapAffected = key == "b_inv" || key == "b_swap";
                bind.Rows.Add(Info(key, () => T.Get(key + (swapAffected && s.CharSwap == "select" ? "_btn_sel" : "_btn"))));
            }

            var game = NewPage("nav_game", 0xa5, 0x20, 0x2a, 0x5e, 0x0f, 0x15, 0x33, 0x07, 0x0b);
            game.Rows.Add(Choice("s_saves", new[] { T.Get("s_saves_orig"), T.Get("s_saves_unlim") },
                () => s.UnlimitedSaves ? 1 : 0, v => s.UnlimitedSaves = v == 1));
            game.Rows.Add(Toggle("s_freesave", () => s.FreeSaveMenu, v => s.FreeSaveMenu = v));
            game.Rows.Add(Toggle("s_subtitles", () => s.Subtitles, v => s.Subtitles = v));
            game.Rows.Add(Toggle("s_quicksave", () => s.QuickSave, v => s.QuickSave = v));
            game.Rows.Add(Toggle("s_skip_intro", () => s.SkipIntro, v => s.SkipIntro = v));
            game.Rows.Add(Toggle("s_nocd", () => s.NoCd, v => s.NoCd = v));
            game.Rows.Add(Toggle("s_adpcm", () => s.AdpcmFix, v => s.AdpcmFix = v));
            game.Rows.Add(Choice("s_lang", new[] { T.Get("s_lang_auto"), "Deutsch", "English" },
                () => s.UiLanguage == "de" ? 1 : s.UiLanguage == "en" ? 2 : 0, v => s.UiLanguage = v == 1 ? "de" : v == 2 ? "en" : "auto"));

            var cheats = NewPage("nav_cheats", 0x8a, 0x2a, 0x4a, 0x4f, 0x15, 0x29, 0x2b, 0x0a, 0x16);
            cheats.Rows.Add(Toggle("ch_god", () => s.CheatGodMode, v => s.CheatGodMode = v));
            cheats.Rows.Add(Toggle("ch_poison", () => s.CheatNoPoison, v => s.CheatNoPoison = v));
            cheats.Rows.Add(Toggle("ch_items", () => s.CheatInfiniteItems, v => s.CheatInfiniteItems = v));
            bool cheatsOk = Game.HasCheats(gameDir);
            cheats.Note = () => (cheatsOk ? "" : T.Get("ch_unsupported") + "\n") + T.Get("ch_info");
            cheats.NoteColor = () => cheatsOk ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(255, 255, 196, 186);

            var info = NewPage("nav_info", 0x5d, 0x52, 0x57, 0x35, 0x30, 0x35, 0x1d, 0x1a, 0x1e);
            info.Side = "info";
            info.Rows.Add(Toggle("i_upd_auto", () => s.UpdateCheck, v => s.UpdateCheck = v));
            info.Rows.Add(Act("i_upd_row", () => updateText, OnUpdateAction));
            info.Rows.Add(Toggle("s_sounds", () => s.Sounds, v => { s.Sounds = v; sounds.Enabled = v; }));
            info.Rows.Add(Act("btn_open_dir", () => T.Get("act_open"), () =>
            {
                try { Process.Start(new ProcessStartInfo(gameDir) { UseShellExecute = true }); } catch (Exception) { }
            }));
            if (File.Exists(uninstSetup))
                info.Rows.Add(Act("btn_uninstall_row", () => T.Get("act_uninstall"), () =>
                {
                    Process.Start(new ProcessStartInfo(uninstSetup, "/uninstall") { WorkingDirectory = gameDir, UseShellExecute = false });
                    Close();
                }));
            info.Note = () => T.Get("i_patch") + "  ·  " + T.Get("i_license") + "\n" + T.Get("i_thirdparty");
            info.NoteColor = () => Color.FromArgb(200, 255, 255, 255);
        }

        static int DisplayNumber(Screen sc)
        {
            int n;
            var digits = new string(sc.DeviceName.Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out n) ? n : int.MaxValue;
        }

        // ------------------------------------------------------------------ blade geometry

        static float Smooth(float y, float a, float b)
        {
            float t = Math.Min(1f, Math.Max(0f, (y - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }
        static float Bend(float y) { float u = (y - H / 2f) / (H / 2f); return 1 - u * u; }
        static float TabAt(float y) { return Smooth(y, TabTop - 16, TabTop) * (1 - Smooth(y, TabBot, TabBot + 54)); }

        /// <summary>Curved edge, top at x = top; every edge bows like "(" and the tab sticks out by TB in dir.</summary>
        static PointF[] Edge(float top, int dir, float dx)
        {
            var p = new PointF[EdgePts];
            for (int k = 0; k < EdgePts; k++)
            {
                float y = k * H / (float)(EdgePts - 1);
                p[k] = new PointF(top + C - C * Bend(y) + dir * TB * TabAt(y) - C + dx, y);
            }
            return p;
        }

        float TargetEdge(int i)
        {
            int n = pages.Count;
            return i == cur ? cur * S - 3 : i > cur ? W - (n - i) * S : (i + 1) * S;
        }

        GraphicsPath RightShape(float edge)
        {
            var e = Edge(edge, -1, 0);
            var path = new GraphicsPath();
            path.AddLines(e);
            path.AddLine(e[e.Length - 1], new PointF(W + 2, H));
            path.AddLine(new PointF(W + 2, H), new PointF(W + 2, 0));
            path.CloseFigure();
            return path;
        }

        static GraphicsPath LeftShape(float edge)
        {
            var e = Edge(edge, +1, 0);
            var path = new GraphicsPath();
            path.AddLine(new PointF(-2, 0), e[0]);
            path.AddLines(e);
            path.AddLine(e[e.Length - 1], new PointF(-2, H));
            path.CloseFigure();
            return path;
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            // Draw into a 96-dpi back buffer at the real pixel size: point-sized fonts then keep their 100 % size
            // and only the one ScaleTransform enlarges everything (the window's own Graphics reports 144 / 192 dpi
            // and would scale the fonts a second time).
            int bw = Math.Max(1, ClientSize.Width), bh = Math.Max(1, ClientSize.Height);
            if (backBuffer == null || backBuffer.Width != bw || backBuffer.Height != bh)
            {
                if (backBuffer != null) backBuffer.Dispose();
                backBuffer = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                backBuffer.SetResolution(96, 96);
            }
            renderScale = scale;
            using (var g = Graphics.FromImage(backBuffer))
            {
                g.ScaleTransform(scale, scale);
                Render(g);
            }
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(backBuffer, new Rectangle(0, 0, bw, bh), new Rectangle(0, 0, bw, bh), GraphicsUnit.Pixel);
        }

        Bitmap backBuffer;

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            DrawActive(g);
            for (int i = cur - 1; i >= 0; i--) DrawStrip(g, i, true);
            for (int i = cur + 1; i < pages.Count; i++) DrawStrip(g, i, false);
        }

        void DrawStrip(Graphics g, int i, bool left)
        {
            float edge = left ? (i + 1) * S : edgeX[i];
            using (var path = left ? LeftShape(edge) : RightShape(edge))
            {
                float a, b;
                Color[] cols; float[] pos;
                if (left)
                {
                    a = edge - S - 40; b = edge + TB;
                    cols = new[] { Rgb(0xa2a6aa), Rgb(0xaeb2b6), Rgb(0xbcbfc3), Rgb(0xa9adb1), Rgb(0x8a8e93) };
                    pos = new[] { a, edge - S, edge - 16, edge + TB - 5, b };
                }
                else
                {
                    a = edge - TB; b = edge + S + 40;
                    cols = new[] { Rgb(0x8a8e93), Rgb(0xa9adb1), Rgb(0xbcbfc3), Rgb(0xaeb2b6), Rgb(0xa2a6aa) };
                    pos = new[] { a, edge - TB + 5, edge + 16, edge + S, b };
                }
                using (var br = new LinearGradientBrush(new PointF(a, 0), new PointF(b, 0), cols[0], cols[4]))
                {
                    var blend = new ColorBlend { Colors = cols, Positions = pos.Select(x => Math.Max(0f, Math.Min(1f, (x - a) / (b - a)))).ToArray() };
                    blend.Positions[0] = 0; blend.Positions[4] = 1;
                    br.InterpolationColors = blend;
                    g.FillPath(br, path);
                }
                // edge: dark line on the edge, light line just inside
                int inside = left ? -1 : 1;
                using (var dark = new Pen(Color.FromArgb(230, 55, 59, 64), 1.8f))
                using (var light = new Pen(Color.FromArgb(204, 255, 255, 255), 1.1f))
                {
                    g.DrawLines(dark, Edge(edge, left ? 1 : -1, inside * 1f));
                    g.DrawLines(light, Edge(edge, left ? 1 : -1, inside * 3.2f));
                }
                int idx = i;
                hits.Add(new Hit { R = left ? new RectangleF(idx * S, 0, S + TB, H) : new RectangleF(edge - TB, 0, S + TB, H), OnClick = () => SelectPage(idx) });
            }

            // label, vertical, centred in the tab
            float yL = TabTop + 80;
            float cx = left ? edge - S / 2f - C * Bend(yL) + TB : edge - C * Bend(yL) - TB + S / 2f;
            var label = pages[i].Title.ToLowerInvariant();
            var f = Theme.Display(12f, FontStyle.Regular);
            var st = g.Save();
            g.TranslateTransform(cx, TabTop + 14);
            g.RotateTransform(90);
            var sz = g.MeasureString(label, f);
            using (var shade = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
            using (var ink = new SolidBrush(Rgb(0x4b5056)))
            {
                g.DrawString(label, f, shade, 0, -sz.Height / 2 + 1);
                g.DrawString(label, f, ink, 0, -sz.Height / 2);
            }
            g.Restore(st);
        }

        void DrawActive(Graphics g)
        {
            var p = pages[cur];
            float edge = edgeX[cur];
            using (var shape = RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);

                // radial blade colour + soft rings
                float cx = edge + 340, cy = H * 0.46f, rx = 620, ry = 420;
                using (var rim = new SolidBrush(p.C2)) g.FillRectangle(rim, edge - C - TB, 0, W, H);
                using (var ell = new GraphicsPath())
                {
                    ell.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                    using (var pg = new PathGradientBrush(ell))
                    {
                        pg.CenterPoint = new PointF(cx, cy);
                        pg.InterpolationColors = new ColorBlend { Colors = new[] { p.C2, p.C1, p.C0 }, Positions = new[] { 0f, 0.45f, 1f } };
                        g.FillPath(pg, ell);
                    }
                }
                using (var ring = new SolidBrush(Color.FromArgb(5, 255, 255, 255)))
                {
                    for (float r = 0; r < 900; r += 68)
                    {
                        using (var rp = new GraphicsPath(FillMode.Alternate))
                        {
                            float k = ry / rx;
                            rp.AddEllipse(cx - r - 34, cy - (r + 34) * k, (r + 34) * 2, (r + 34) * 2 * k);
                            if (r > 0) rp.AddEllipse(cx - r, cy - r * k, r * 2, r * 2 * k);
                            g.FillPath(ring, rp);
                        }
                    }
                }

                float cl = edge + 3 + TB + 28;
                float cw = (W - (pages.Count - 1 - cur) * S - TB - 26) - (cur * S + TB + 28);
                DrawHeadAndFoot(g, p, edge, cl, cw);
                DrawRows(g, p, cl, cw);
                if (p.Side == "start") DrawStartSide(g, cl + SideRows + SideGap, cl + cw);
                if (p.Side == "info") DrawInfoSide(g, cl + SideRows + SideGap, cl + cw);
                g.Restore(saved);
            }
        }

        void DrawHeadAndFoot(Graphics g, Page p, float edge, float cl, float cw)
        {
            float x0 = edge - C - TB;
            using (var hb = new LinearGradientBrush(new PointF(0, 0), new PointF(0, HeadH), Color.FromArgb(46, 0, 0, 0), Color.FromArgb(13, 0, 0, 0)))
                g.FillRectangle(hb, x0, 0, W - x0, HeadH);
            using (var fb = new LinearGradientBrush(new PointF(0, H - FootH), new PointF(0, H), Color.FromArgb(15, 0, 0, 0), Color.FromArgb(66, 0, 0, 0)))
                g.FillRectangle(fb, x0, H - FootH, W - x0, FootH);
            using (var line = new Pen(Color.FromArgb(56, 255, 255, 255)))
            {
                g.DrawLine(line, x0, HeadH, W, HeadH);
                g.DrawLine(line, x0, H - FootH, W, H - FootH);
            }

            // page title
            DrawShadowText(g, p.Title, TitleFont, Color.White, cl, 18);

            // game logo, letter-spaced, right-aligned above the line
            float right = cl + cw;
            var f1 = new Font("Trebuchet MS", 15.75f, FontStyle.Regular, GraphicsUnit.Point);
            var f2 = Theme.Display(7.5f, FontStyle.Regular);
            float w1 = SpacedWidth(g, "MARTIAN GOTHIC", f1, 6);
            using (var glow = new SolidBrush(Color.FromArgb(60, 255, 80, 60)))
            {
                foreach (var d in new[] { new PointF(-1, 0), new PointF(1, 0), new PointF(0, -1), new PointF(0, 1) })
                    DrawSpaced(g, "MARTIAN GOTHIC", f1, glow, right - w1 + d.X, 12 + d.Y, 6);
            }
            using (var b1 = new SolidBrush(Rgb(0xffd9c9))) DrawSpaced(g, "MARTIAN GOTHIC", f1, b1, right - w1, 12, 6);
            f1.Dispose();
            string part1 = "UNIFICATION  ·  ", part2 = "HD EDITION  ·  v" + Version.Text;
            float wa = SpacedWidth(g, part1, f2, 4), wb = SpacedWidth(g, part2, f2, 4);
            using (var b2 = new SolidBrush(Rgb(0xffb39e))) DrawSpaced(g, part1, f2, b2, right - wa - wb, 44, 4);
            using (var b3 = new SolidBrush(Rgb(0x9fd8ee))) DrawSpaced(g, part2, f2, b3, right - wb, 44, 4);

            // footer: quote (or a status message), button hints, credits
            float fy = H - 36 - 18;
            bool status = !string.IsNullOrEmpty(statusMessage);
            using (var q = new Font("Georgia", 10f, FontStyle.Italic, GraphicsUnit.Point))
                DrawShadowText(g, status ? statusMessage : T.Get("motto"), status ? Theme.Display(10f, FontStyle.Bold) : q,
                    status ? Accent : Color.FromArgb(184, 255, 255, 255), cl, fy);

            var k = GlyphKind();
            var hf = Theme.Display(10.5f, FontStyle.Regular);
            var items = new[]
            {
                new { Glyphs = new[] { "lb", "rb" }, Text = T.Get("pad_page"), Act = (Action)(() => SelectPage(cur < pages.Count - 1 ? cur + 1 : 0)) },
                new { Glyphs = new[] { "y" }, Text = T.Get("pad_apply"), Act = (Action)SaveAndApply },
                new { Glyphs = new[] { "b" }, Text = T.Get("pad_close"), Act = (Action)CloseWithSound },
                new { Glyphs = new[] { "a" }, Text = T.Get("pad_select"), Act = (Action)(() => ActivateFocused()) },
            };
            float total = 0;
            var widths = new List<float>();
            foreach (var it in items)
            {
                float w = 0;
                foreach (var gl in it.Glyphs) w += GlyphWidth(gl, k) + 4;
                w += 2 + g.MeasureString(it.Text, hf).Width;
                widths.Add(w);
                total += w;
            }
            total += 18 * (items.Length - 1);
            float hx = right - total, hy = H - 34 - 20;
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                float x = hx;
                foreach (var gl in it.Glyphs) x += GlyphIcon.Draw(g, (int)x, (int)hy, gl, k) + 4;
                DrawShadowText(g, it.Text, hf, Color.White, x + 2, hy - 1);
                hits.Add(new Hit { R = new RectangleF(hx - 3, hy - 4, widths[i] + 6, 26), OnClick = it.Act });
                hx += widths[i] + 18;
            }
            var cf = Theme.Display(8.5f, FontStyle.Regular);
            var credits = T.Get("credits");
            float cwid = g.MeasureString(credits, cf).Width;
            using (var cb = new SolidBrush(Color.FromArgb(191, 255, 255, 255)))
                g.DrawString(credits, cf, cb, right - cwid + 2, H - 9 - 16);
        }

        void DrawRows(Graphics g, Page p, float cl, float cw)
        {
            float listW = p.Side != null ? SideRows : cw;
            // bottom limit: above the start status / note / footer
            float limit = H - FootH - 12;
            if (p.Side == "start") limit = H - 84 - 16 - 12;
            float noteTop = NoteTop(g, p, cw);
            if (noteTop > 0) limit = Math.Min(limit, noteTop - 12);
            float avail = limit - RowsTop;
            int n = p.Rows.Count;
            float total = n * (RowH + RowGap) - RowGap;
            bool scroll = total > avail;
            if (!scroll) p.Scroll = 0;
            float rowW = scroll ? listW - 12 : listW;

            wheelPage = null;
            if (!scroll)
            {
                for (int i = 0; i < n; i++)
                {
                    var r = new RectangleF(cl, RowsTop + i * (RowH + RowGap), rowW, RowH);
                    var pill = DrawRow(g, p, i, r);
                    AddRowHits(p, i, r, pill);
                }
            }
            else
            {
                // keep the focused row out of the fade zone
                const int M = 26;
                float fTop = focus * (RowH + RowGap), fBot = fTop + RowH;
                if (fTop - M < p.Scroll) p.Scroll = (int)Math.Max(0, fTop - M);
                if (fBot + M > p.Scroll + avail) p.Scroll = (int)(fBot + M - avail);
                p.Scroll = (int)Math.Max(0, Math.Min(total - avail, p.Scroll));

                int pad = 4;
                var pills = new RectangleF[n];
                // the list is drawn into a bitmap at the real screen resolution (stays sharp at 150 / 200 %)
                float rs = renderScale;
                float bw = rowW + pad * 2, bh = avail + pad * 2;
                using (var bmp = new Bitmap((int)Math.Ceiling(bw * rs), (int)Math.Ceiling(bh * rs), PixelFormat.Format32bppPArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var bg = Graphics.FromImage(bmp))
                    {
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        bg.ScaleTransform(rs, rs);
                        bg.TranslateTransform(pad, pad - p.Scroll);
                        for (int i = 0; i < n; i++)
                            pills[i] = DrawRow(bg, p, i, new RectangleF(0, i * (RowH + RowGap), rowW, RowH));
                    }
                    FadeEdges(bmp, rs, pad, p.Scroll > 1, p.Scroll + avail < total - 1);
                    g.DrawImage(bmp, new RectangleF(cl - pad, RowsTop - pad, bw, bh));
                }
                // hit areas for the visible part of each row (list coordinates -> window)
                for (int i = 0; i < n; i++)
                {
                    float y = RowsTop + i * (RowH + RowGap) - p.Scroll;
                    float top = Math.Max(RowsTop, y), bot = Math.Min(y + RowH, RowsTop + avail);
                    if (bot - top < 4) continue;
                    var pill = pills[i];
                    pill.Offset(cl, RowsTop - p.Scroll);
                    AddRowHits(p, i, new RectangleF(cl, top, rowW, bot - top), pill);
                }
                // scrollbar
                float tx = cl + listW - 6;
                using (var track = new SolidBrush(Color.FromArgb(46, 0, 0, 0)))
                using (var thumb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
                {
                    FillRound(g, track, new RectangleF(tx, RowsTop, 6, avail), 3);
                    float th = Math.Max(30, avail * avail / total);
                    float ty = RowsTop + (avail - th) * p.Scroll / (total - avail);
                    FillRound(g, thumb, new RectangleF(tx, ty, 6, th), 3);
                }
                wheelPage = p;
            }

            // note (Info / Cheats)
            if (noteTop > 0)
            {
                using (var line = new Pen(Color.FromArgb(41, 255, 255, 255)))
                    g.DrawLine(line, cl, noteTop, cl + cw, noteTop);
                var nf = Theme.Display(9f, FontStyle.Regular);
                using (var nb = new SolidBrush(p.NoteColor()))
                    g.DrawString(p.Note(), nf, nb, new RectangleF(cl, noteTop + 7, cw, H - FootH - noteTop));
            }

            if (p.Side == "start") DrawStatusLine(g, cl, cw);
        }

        Page wheelPage;

        float NoteTop(Graphics g, Page p, float cw)
        {
            if (p.Note == null) return 0;
            var text = p.Note();
            if (string.IsNullOrEmpty(text)) return 0;
            var sz = g.MeasureString(text, Theme.Display(9f, FontStyle.Regular), (int)cw);
            return H - FootH - 14 - sz.Height - 8;
        }

        /// <summary>Draws one row and returns the value pill's rectangle (same coordinates as r).</summary>
        RectangleF DrawRow(Graphics g, Page p, int i, RectangleF r)
        {
            var row = p.Rows[i];
            bool foc = i == focus;
            if (foc)
            {
                using (var glow = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                    FillRound(g, glow, RectangleF.Inflate(r, 2, 2), 10);
                using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Color.White, Rgb(0xf3f4f6)))
                {
                    br.InterpolationColors = new ColorBlend { Colors = new[] { Color.White, Rgb(0xeef0f2), Rgb(0xdde0e4), Rgb(0xf3f4f6) }, Positions = new[] { 0f, 0.5f, 0.51f, 1f } };
                    FillRound(g, br, r, 8);
                }
            }
            else
            {
                using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Color.White, Color.White))
                {
                    br.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { Color.FromArgb(66, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), Color.FromArgb(15, 0, 0, 0), Color.FromArgb(15, 255, 255, 255) },
                        Positions = new[] { 0f, 0.5f, 0.51f, 1f },
                    };
                    FillRound(g, br, r, 8);
                }
                using (var pen = new Pen(Color.FromArgb(97, 255, 255, 255)))
                    DrawRound(g, pen, r, 8);
            }

            var lf = Theme.Display(11f, FontStyle.Regular);
            var labelColor = foc ? Rgb(0x1d2329) : Color.White;

            // value pill
            string val = row.Value != null ? row.Value() : "";
            if (row.Kind == RowKind.Choice || row.Kind == RowKind.Number) val = "‹  " + val + "  ›";
            var vf = Theme.Display(9.75f, FontStyle.Regular);
            float vw = Math.Max(34, g.MeasureString(val, vf).Width + 18);
            var pill = new RectangleF(r.Right - 12 - vw, r.Top + (RowH - 24) / 2f, vw, 24);
            bool on = row.Kind == RowKind.Toggle && row.IsOn();
            Color pc = foc ? (on ? Rgb(0x1f7fa8) : Rgb(0x2d343c)) : (on ? Color.FromArgb(89, 140, 220, 255) : Color.FromArgb(71, 0, 0, 0));
            if (row.Kind == RowKind.Info) pc = foc ? Rgb(0x2d343c) : Color.FromArgb(50, 0, 0, 0);
            using (var pb = new SolidBrush(pc)) FillRound(g, pb, pill, 11);
            using (var tb = new SolidBrush(Color.White))
            {
                var vs = g.MeasureString(val, vf);
                g.DrawString(val, vf, tb, pill.Left + (pill.Width - vs.Width) / 2, pill.Top + (pill.Height - vs.Height) / 2);
            }

            // label, cut with "…" if it would run into the pill
            var lr = new RectangleF(r.Left + 14, r.Top, pill.Left - r.Left - 24, r.Height);
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (!foc)
                    using (var sh = new SolidBrush(Color.FromArgb(89, 0, 0, 0)))
                        g.DrawString(row.Label, lf, sh, new RectangleF(lr.X, lr.Y + 1, lr.Width, lr.Height), fmt);
                using (var lb = new SolidBrush(labelColor)) g.DrawString(row.Label, lf, lb, lr, fmt);
            }
            return pill;
        }

        /// <summary>Click on a row: focus it and act; on the left half of a value pill step back instead.</summary>
        void AddRowHits(Page p, int i, RectangleF r, RectangleF pill)
        {
            int idx = i;
            var row = p.Rows[idx];
            hits.Add(new Hit
            {
                R = r,
                Hand = row.Kind != RowKind.Info,
                OnPoint = ev =>
                {
                    if (focus != idx) { focus = idx; sounds.Play("move"); }
                    float px = ev.X / scale, py = ev.Y / scale;
                    bool stepper = row.Kind == RowKind.Choice || row.Kind == RowKind.Number;
                    if (stepper && pill.Contains(px, py) && px < pill.Left + pill.Width / 2) ChangeFocused(-1);
                    else if (row.Kind != RowKind.Info) ActivateFocused();
                    Invalidate();
                },
            });
        }

        void DrawStatusLine(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f, FontStyle.Regular);
            float y = H - 84 - 16;
            var dim = Color.FromArgb(168, 255, 255, 255);
            var dot = Color.FromArgb(204, 140, 210, 110);
            var off = Color.FromArgb(120, 255, 255, 255);

            string pad = activePadKind == PadKind.Xbox ? T.Get("c_xbox") : activePadKind == PadKind.PlayStation ? T.Get("c_ps") : T.Get("c_none");
            pad = pad.TrimEnd('.');
            string ver = pendingUpdate != null ? T.Format("i_upd_avail", pendingUpdate.Version)
                : updateChecked ? T.Get("st_latest") : T.Get("i_upd_idle");
            string found = T.Get("st_found");

            float wFound = g.MeasureString(found + " ", f).Width;
            float wPad = 13 + g.MeasureString(pad, f).Width;
            float wVer = 13 + g.MeasureString(ver, f).Width;
            float gap = 22;
            float pathW = cw - (13 + wFound) - wPad - wVer - gap * 2;

            float x = cl;
            DrawDot(g, x, y, dot);
            using (var b = new SolidBrush(dim)) g.DrawString(found, f, b, x + 13, y);
            x += 13 + wFound;
            // game folder: shortened in the middle (drive\first\…\last), full path as tooltip
            var flags = TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            var pathSize = TextRenderer.MeasureText(g, gameDir, f, new Size(4000, 30), flags);
            float pw = Math.Min(pathW, pathSize.Width / (g.DpiX / 96f) + 2);
            var rect = new RectangleF(x, y, Math.Max(20, pw), 18);
            using (var pb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
                g.DrawString(gameDir, f, pb, rect, fmt);
            hits.Add(new Hit { R = rect, Hand = false, Tip = T.Get("st_folder") + " " + gameDir });
            x += rect.Width + gap;

            DrawDot(g, x, y, activePadKind == PadKind.None ? off : dot);
            using (var b = new SolidBrush(dim)) g.DrawString(pad, f, b, x + 13, y);
            x += wPad + gap;
            DrawDot(g, x, y, pendingUpdate != null ? Color.FromArgb(220, Accent) : dot);
            using (var b = new SolidBrush(dim)) g.DrawString(ver, f, b, x + 13, y);
            if (pendingUpdate != null)
                hits.Add(new Hit { R = new RectangleF(x, y - 2, wVer, 20), OnClick = () => SelectPage(pages.Count - 1) });
        }

        static void DrawDot(Graphics g, float x, float y, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y + 5.5f, 6, 6);
        }

        void DrawStartSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 52);
            using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Color.White, Rgb(0xf1f2f4)))
            {
                br.InterpolationColors = new ColorBlend { Colors = new[] { Color.White, Rgb(0xeef0f2), Rgb(0xd8dce1), Rgb(0xf1f2f4) }, Positions = new[] { 0f, 0.5f, 0.51f, 1f } };
                FillRound(g, br, r, 26);
            }
            using (var pen = new Pen(Color.White)) DrawRound(g, pen, r, 26);
            var f = Theme.Display(13f, FontStyle.Regular);
            string play = T.Get("btn_play");
            float tw = SpacedWidth(g, play, f, 2);
            int gw = GlyphWidth("start", GlyphKind());
            float total = gw + 10 + tw;
            float sx = r.Left + (r.Width - total) / 2;
            GlyphIcon.Draw(g, (int)sx, (int)(r.Top + 16), "start", GlyphKind());
            using (var b = new SolidBrush(Rgb(0x22282e))) DrawSpaced(g, play, f, b, sx + gw + 10, r.Top + 14, 2);
            hits.Add(new Hit { R = r, OnClick = PlayNow });
        }

        void DrawInfoSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 66);
            using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom), Color.White, Color.White))
            {
                br.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(51, 255, 255, 255), Color.FromArgb(20, 255, 255, 255), Color.FromArgb(15, 0, 0, 0), Color.FromArgb(13, 255, 255, 255) },
                    Positions = new[] { 0f, 0.5f, 0.51f, 1f },
                };
                FillRound(g, br, r, 10);
            }
            using (var pen = new Pen(Color.FromArgb(89, 255, 255, 255))) DrawRound(g, pen, r, 10);
            var logo = new RectangleF(r.Left + 9, r.Top + 9, 48, 48);
            if (labsLogo != null)
            {
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(logo);
                    var st = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(labsLogo, logo);
                    g.Restore(st);
                }
            }
            var tr = new RectangleF(logo.Right + 8, r.Top + 13, r.Right - logo.Right - 16, 20);
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                using (var b = new SolidBrush(Color.White)) g.DrawString("BockwurstWilly Labs", Theme.Display(10.5f, FontStyle.Regular), b, tr, fmt);
                using (var b = new SolidBrush(Rgb(0xcfe6f2))) g.DrawString("bockwurstwilly.github.io", Theme.Display(9f, FontStyle.Regular), b,
                    new RectangleF(tr.X, tr.Y + 21, tr.Width, 18), fmt);
            }
            hits.Add(new Hit { R = r, OnClick = () => Updater.OpenPage("https://bockwurstwilly.github.io/"), Tip = "https://bockwurstwilly.github.io/" });
        }

        // ------------------------------------------------------------------ drawing helpers

        static Color Rgb(int v) { return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255); }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        static void FillRound(Graphics g, Brush b, RectangleF r, float rad) { using (var p = Round(r, rad)) g.FillPath(b, p); }
        static void DrawRound(Graphics g, Pen pen, RectangleF r, float rad) { using (var p = Round(r, rad)) g.DrawPath(pen, p); }

        static void DrawShadowText(Graphics g, string text, Font f, Color c, float x, float y)
        {
            using (var sh = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.DrawString(text, f, sh, x, y + 1);
            using (var b = new SolidBrush(c)) g.DrawString(text, f, b, x, y);
        }

        static float SpacedWidth(Graphics g, string text, Font f, float spacing)
        {
            float w = 0;
            foreach (var ch in text) w += CharWidth(g, ch, f) + spacing;
            return w - spacing;
        }

        static void DrawSpaced(Graphics g, string text, Font f, Brush b, float x, float y, float spacing)
        {
            foreach (var ch in text)
            {
                g.DrawString(ch.ToString(), f, b, x, y, StringFormat.GenericTypographic);
                x += CharWidth(g, ch, f) + spacing;
            }
        }

        static float CharWidth(Graphics g, char ch, Font f)
        {
            if (ch == ' ') return g.MeasureString("a a", f, 100, StringFormat.GenericTypographic).Width - g.MeasureString("aa", f, 100, StringFormat.GenericTypographic).Width;
            return g.MeasureString(ch.ToString(), f, 100, StringFormat.GenericTypographic).Width;
        }

        static int GlyphWidth(string key, PadKind k)
        {
            using (var bmp = new Bitmap(1, 1))
            {
                bmp.SetResolution(96, 96);
                using (var g = Graphics.FromImage(bmp))
                    return GlyphIcon.Draw(g, -100, -100, key, k);
            }
        }

        /// <summary>Soft fade at the top / bottom of a scrolled list, so rows slide in and out.</summary>
        static void FadeEdges(Bitmap bmp, float rs, int padUnscaled, bool top, bool bottom)
        {
            if (!top && !bottom) return;
            int Z = (int)Math.Round(22 * rs);
            int pad = (int)Math.Round(padUnscaled * rs);
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new byte[data.Stride];
                for (int y = 0; y < bmp.Height; y++)
                {
                    float a = 1f;
                    int yy = y - pad;
                    if (top && yy < Z) a = Math.Max(0, yy) / (float)Z;
                    if (bottom && yy > bmp.Height - 2 * pad - Z) a = Math.Min(a, Math.Max(0, bmp.Height - 2 * pad - yy) / (float)Z);
                    if (top && y < pad) a = 0;
                    if (bottom && y >= bmp.Height - pad) a = 0;
                    if (a >= 1f) continue;
                    var ptr = data.Scan0 + y * data.Stride;
                    Marshal.Copy(ptr, row, 0, data.Stride);
                    for (int i = 0; i < bmp.Width * 4; i++) row[i] = (byte)(row[i] * a);   // premultiplied: scale all channels
                    Marshal.Copy(row, 0, ptr, data.Stride);
                }
            }
            finally { bmp.UnlockBits(data); }
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(pages.Count - 1, idx));
            if (idx == cur) return;
            int old = cur;
            cur = idx;
            focus = 0;
            // blades that change sides jump, the one sliding in or out animates
            for (int i = 0; i < pages.Count; i++)
            {
                if (i < cur) edgeX[i] = TargetEdge(i);
                else if (i == cur && old > cur) edgeX[i] = TargetEdge(i);
            }
            sounds.Play("page");
            if (snapshotMode) { for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i); }
            else animTimer.Start();
            Invalidate();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            for (int i = 0; i < pages.Count; i++)
            {
                float t = TargetEdge(i);
                float d = t - edgeX[i];
                if (Math.Abs(d) < 0.6f) edgeX[i] = t;
                else { edgeX[i] += d * 0.3f; moving = true; }
            }
            if (!moving) animTimer.Stop();
            Invalidate();
        }

        void MoveFocus(int d)
        {
            int n = pages[cur].Rows.Count;
            if (n == 0) return;
            int nf = Math.Max(0, Math.Min(n - 1, focus + d));
            if (nf != focus) { focus = nf; sounds.Play("move"); Invalidate(); }
        }

        void ChangeFocused(int d)
        {
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Change == null) return;
            row.Change(d);
            sounds.Play(row.Kind == RowKind.Toggle ? "toggle" : "value");
            Invalidate();
        }

        void ActivateFocused()
        {
            var rows = pages[cur].Rows;
            if (focus >= rows.Count) return;
            var row = rows[focus];
            if (row.Activate != null) { sounds.Play("select"); row.Activate(); }
            else ChangeFocused(+1);
            Invalidate();
        }

        void CloseWithSound()
        {
            sounds.Play("back");
            Thread.Sleep(120);
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up: MoveFocus(-1); return true;
                case Keys.Down: MoveFocus(+1); return true;
                case Keys.Left: ChangeFocused(-1); return true;
                case Keys.Right: ChangeFocused(+1); return true;
                case Keys.Enter:
                case Keys.Space: ActivateFocused(); return true;
                case Keys.PageUp:
                case Keys.Q: SelectPage(cur - 1); return true;
                case Keys.PageDown:
                case Keys.E: SelectPage(cur + 1); return true;
                case Keys.Escape: CloseWithSound(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Hit HitAt(Point pt)
        {
            var p = new PointF(pt.X / scale, pt.Y / scale);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p) && (hits[i].OnClick != null || hits[i].OnPoint != null || hits[i].Tip != null))
                    return hits[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h == null) return;
            if (h.OnPoint != null) h.OnPoint(e);
            else if (h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            Cursor = h != null && h.Hand && (h.OnClick != null || h.OnPoint != null) ? Cursors.Hand : Cursors.Default;
            string t = h != null ? h.Tip : null;
            if (t != shownTip)
            {
                shownTip = t;
                if (t == null) tip.Hide(this);
                else tip.Show(t, this, e.X + 12, e.Y + 22, 6000);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (wheelPage == null || wheelPage != pages[cur]) return;
            // the wheel moves the focus, so the list follows it exactly like with the controller
            MoveFocus(e.Delta > 0 ? -1 : 1);
        }

        // ------------------------------------------------------------------ controller

        void OnPadTick(object sender, EventArgs e)
        {
            if (statusMessage != null && DateTime.UtcNow >= statusUntil)
            {
                statusMessage = null;
                Invalidate();
            }

            var s = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
                Invalidate();
            }
            if (Form.ActiveForm != this)
            {
                prevButtons = s.Buttons;
                return;
            }

            ushort pressed = (ushort)(s.Buttons & ~prevButtons);
            prevButtons = s.Buttons;

            int ay = s.Has(Pads.DPadUp) || s.LY > 16000 ? -1 : (s.Has(Pads.DPadDown) || s.LY < -16000 ? 1 : 0);
            int ax = s.Has(Pads.DPadLeft) || s.LX < -16000 ? -1 : (s.Has(Pads.DPadRight) || s.LX > 16000 ? 1 : 0);
            bool moveY = (ay != 0 && ay != prevAxisY) || (ay != 0 && DateTime.UtcNow >= nextRepeat);
            bool moveX = (ax != 0 && ax != prevAxisX) || (ax != 0 && DateTime.UtcNow >= nextRepeat);
            if (ay != prevAxisY || ax != prevAxisX) nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY || moveX) nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            prevAxisX = ax;

            if ((pressed & Pads.LB) != 0) SelectPage(cur - 1);
            if ((pressed & Pads.RB) != 0) SelectPage(cur + 1);
            if ((pressed & Pads.Y) != 0) SaveAndApply();
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if ((pressed & Pads.Start) != 0) { PlayNow(); return; }
            if (moveY) MoveFocus(ay);
            if (moveX) ChangeFocused(ax);
            if ((pressed & Pads.A) != 0) ActivateFocused();
        }

        PadKind GlyphKind()
        {
            if (settings.GlyphStyle == "xbox") return PadKind.Xbox;
            if (settings.GlyphStyle == "ps") return PadKind.PlayStation;
            return activePadKind != PadKind.None ? activePadKind : PadKind.Xbox;
        }

        // ------------------------------------------------------------------ actions

        void ShowStatus(string msg)
        {
            statusMessage = msg;
            statusUntil = DateTime.UtcNow.AddSeconds(4);
            Invalidate();
        }

        void SaveAndApply()
        {
            settings.Save(gameDir);
            settings.Apply(gameDir);
            sounds.Play("apply");
            ShowStatus(T.Get("status_saved"));
        }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int dwProcessId);

        public void PlayNow()
        {
            try
            {
                settings.Save(gameDir);
                settings.Apply(gameDir);
                if (Opacity > 0) { sounds.Play("play"); Thread.Sleep(350); }
                var exe = Path.Combine(gameDir, Game.ExeName);
                Hide();
                var proc = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = gameDir, UseShellExecute = false });
                if (proc != null)
                {
                    AllowSetForegroundWindow(proc.Id);
                    try { proc.WaitForInputIdle(3000); } catch (Exception) { }
                }
                Close();
            }
            catch (Exception ex)
            {
                Show();
                MessageBox.Show(T.Format("err_launch", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>Update rule: look for updates each time the launcher starts (if enabled), never in /play or /snapshot.</summary>
        void MaybeAutoCheckUpdate()
        {
            if (!settings.UpdateCheck || snapshotMode || Opacity == 0) return;
            CheckUpdatesAsync(true);
        }

        void OnUpdateAction()
        {
            if (updateBusy) return;
            if (pendingUpdate != null)
            {
                if (!Updater.CanInstall(gameDir))
                {
                    Updater.OpenPage(pendingUpdate.PageUrl);
                    return;
                }
                if (MessageBox.Show(this, T.Format("upd_confirm", pendingUpdate.Version), Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var info = pendingUpdate;
                updateBusy = true;
                updateText = T.Get("i_upd_downloading");
                Invalidate();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        var setup = Updater.Download(info);
                        RunOnUi(() =>
                        {
                            Updater.StartSetup(setup, gameDir, settings.UiLanguage);
                            Close();
                        });
                    }
                    catch (Exception ex)
                    {
                        RunOnUi(() =>
                        {
                            updateBusy = false;
                            updateText = T.Get("i_upd_err");
                            Invalidate();
                            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                });
                return;
            }
            CheckUpdatesAsync(false);
        }

        void RunOnUi(Action a)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(a);
            }
            catch (InvalidOperationException) { }
        }

        void CheckUpdatesAsync(bool silent)
        {
            updateBusy = true;
            updateText = T.Get("i_upd_checking");
            Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = Updater.Check();
                    RunOnUi(() =>
                    {
                        updateBusy = false;
                        updateChecked = true;
                        pendingUpdate = info;
                        if (info != null)
                        {
                            updateText = Updater.CanInstall(gameDir) ? T.Format("btn_install_upd", info.Version) : T.Get("btn_open_rel");
                            ShowStatus(T.Format("i_upd_avail", info.Version));
                        }
                        else updateText = T.Get("i_upd_latest");
                        Invalidate();
                    });
                }
                catch (Exception)
                {
                    RunOnUi(() =>
                    {
                        updateBusy = false;
                        updateText = silent ? T.Get("btn_check_upd") : T.Get("i_upd_err");
                        Invalidate();
                    });
                }
            });
        }

        // ------------------------------------------------------------------ /snapshot

        /// <summary>Scale for /snapshot (1 = 100 %, 2 = 200 %); set by /scale=.</summary>
        public float SnapshotScale = 1f;

        /// <summary>Renders every page as PNG (window content only, no Windows frame) in controller view.</summary>
        public void Snapshot(string folder)
        {
            renderScale = SnapshotScale;
            Directory.CreateDirectory(folder);
            snapshotMode = true;
            sounds.Enabled = false;
            activePadKind = PadKind.Xbox;
            updateChecked = true;
            updateText = T.Get("i_upd_latest");
            string[] names = { "start", "graphics", "controller", "bindings", "game", "cheats", "info" };
            for (int i = 0; i < pages.Count; i++)
            {
                cur = i;
                for (int k = 0; k < pages.Count; k++) edgeX[k] = TargetEdge(k);
                focus = pages[i].Rows.Count > 1 ? 1 : 0;
                using (var bmp = new Bitmap((int)Math.Round(W * renderScale), (int)Math.Round(H * renderScale), PixelFormat.Format32bppArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        hits.Clear();
                        g.ScaleTransform(renderScale, renderScale);
                        Render(g);
                    }
                    bmp.Save(Path.Combine(folder, (i < names.Length ? names[i] : "page" + i) + ".png"), ImageFormat.Png);
                }
            }
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                padTimer.Stop(); padTimer.Dispose();
                animTimer.Stop(); animTimer.Dispose();
                pads.Dispose();
                sounds.Dispose();
                tip.Dispose();
                if (labsLogo != null) labsLogo.Dispose();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
