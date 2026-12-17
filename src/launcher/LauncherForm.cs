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
        readonly BladeCanvas canvas = new BladeCanvas
        {
            W = W, H = H, S = S, C = C, TB = TB, TabTop = TabTop, TabBot = TabBot, HeadH = HeadH, FootH = FootH,
            Logo2b = "HD EDITION  ·  v" + Version.Text,
        };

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
            BackColor = BladeCanvas.BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            scale = BladeDpi.WindowDpi(this) / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));

            var appIcon = BladeDpi.AppIcon(Path.Combine(gameDir, Game.PatchDir, IconArt.IconFile));
            if (appIcon != null) Icon = appIcon;
            try
            {
                var s = typeof(LauncherForm).Assembly.GetManifestResourceStream("labs.png");
                if (s != null) labsLogo = Image.FromStream(s);
            }
            catch (Exception) { }

            BuildPages();
            ApplyLook();
            edgeX = new float[pages.Count];
            for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i);

            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
            Shown += (o, e) => MaybeAutoCheckUpdate();
        }

        // ------------------------------------------------------------------ look (chosen by the user, 2026-12-17)

        // Close to the game's own menu: dark colours, the menu's Mars picture pale behind the blades (read from the
        // player's game at run time), logo like the CD artwork (classical capitals, rule, UNIFICATION, small HD).
        Bitmap menuArt, menuArtPrepared;

        void ApplyLook()
        {
            canvas.LogoClassic = true;
            canvas.ClassicVersion = "v" + Version.Text;
            // near-black with deep rust, one shade per page, Info the calmest
            int[][] dark =
            {
                new[] { 0x4a, 0x1a, 0x12, 0x24, 0x0b, 0x08, 0x0e, 0x05, 0x04 },
                new[] { 0x4e, 0x24, 0x12, 0x26, 0x10, 0x08, 0x0f, 0x07, 0x04 },
                new[] { 0x46, 0x30, 0x1a, 0x22, 0x16, 0x0c, 0x0e, 0x09, 0x05 },
                new[] { 0x3e, 0x18, 0x14, 0x1e, 0x0b, 0x09, 0x0c, 0x05, 0x04 },
                new[] { 0x48, 0x12, 0x14, 0x22, 0x08, 0x0a, 0x0e, 0x04, 0x05 },
                new[] { 0x3a, 0x16, 0x24, 0x1c, 0x0a, 0x12, 0x0b, 0x04, 0x08 },
                new[] { 0x2c, 0x28, 0x2a, 0x18, 0x16, 0x18, 0x0b, 0x0a, 0x0c },
            };
            for (int i = 0; i < pages.Count && i < dark.Length; i++)
            {
                var d = dark[i];
                pages[i].C0 = Color.FromArgb(d[0], d[1], d[2]);
                pages[i].C1 = Color.FromArgb(d[3], d[4], d[5]);
                pages[i].C2 = Color.FromArgb(d[6], d[7], d[8]);
            }
            menuArt = Game.LoadMenuArt(gameDir);
        }

        /// <summary>The game menu's Mars, mirrored to the upper right, pale behind the blade content; prepared once per size.</summary>
        void DrawMenuArt(Graphics g)
        {
            if (menuArt == null) return;
            int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
            if (menuArtPrepared == null || menuArtPrepared.Width != pw || menuArtPrepared.Height != ph)
            {
                if (menuArtPrepared != null) menuArtPrepared.Dispose();
                menuArtPrepared = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                menuArtPrepared.SetResolution(96, 96);
                using (var mg = Graphics.FromImage(menuArtPrepared))
                using (var ia = new ImageAttributes())
                {
                    mg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var cm = new ColorMatrix { Matrix33 = 0.42f };
                    ia.SetColorMatrix(cm);
                    // 640 x 480 picture, Mars in its upper left: mirror it so the planet sits behind the logo and PLAY
                    float s = ph / 480f;
                    int dw = (int)Math.Round(640 * s);
                    mg.DrawImage(menuArt, new Rectangle(pw, 0, -dw, ph), 0, 0, 640, 480, GraphicsUnit.Pixel, ia);
                }
                // soft left edge: fade the picture out over its left 45 % so no seam shows on the blade
                int x0 = pw - (int)Math.Round(640 * (ph / 480f)), fadeW = (int)Math.Round((pw - x0) * 0.45f);
                var bd = menuArtPrepared.LockBits(new Rectangle(0, 0, pw, ph), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                var px = new byte[bd.Stride * ph];
                Marshal.Copy(bd.Scan0, px, 0, px.Length);
                for (int x = Math.Max(0, x0); x < Math.Min(pw, x0 + fadeW); x++)
                {
                    float t = (x - x0) / (float)fadeW;
                    float k = t * t * (3 - 2 * t);
                    for (int y = 0; y < ph; y++)
                    {
                        int o = y * bd.Stride + x * 4;
                        for (int ch = 0; ch < 4; ch++) px[o + ch] = (byte)(px[o + ch] * k);   // premultiplied: scale all channels
                    }
                }
                Marshal.Copy(px, 0, bd.Scan0, px.Length);
                menuArtPrepared.UnlockBits(bd);
            }
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(menuArtPrepared, new RectangleF(0, 0, W, H), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
        }

        // ------------------------------------------------------------------ DPI

        /// <summary>
        /// The handle already exists (DPI query in the constructor), so CenterScreen was applied at the initial size;
        /// centre again now that the final size is known.
        /// </summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterToScreen();
        }

        protected override void WndProc(ref Message m)
        {
            // moved to a monitor with another scale: redraw sharp at the new size Windows suggests
            float s = BladeDpi.HandleDpiChanged(this, ref m);
            if (s > 0)
            {
                scale = s;
                ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
                Invalidate();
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

            // placeholder shades; ApplyLook sets the dark game-menu colours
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
            ctl.Rows.Add(Choice("c_charswap", new[] { T.Get("c_charswap_lr"), T.Get("c_charswap_select") },
                () => s.CharSwap == "select" ? 1 : 0, v => s.CharSwap = v == 1 ? "select" : "lbrb"));
            ctl.Rows.Add(Choice("c_glyphs", new[] { T.Get("c_glyphs_auto"), T.Get("c_glyphs_xbox"), T.Get("c_glyphs_ps") },
                () => s.GlyphStyle == "xbox" ? 1 : s.GlyphStyle == "ps" ? 2 : 0, v => s.GlyphStyle = v == 1 ? "xbox" : v == 2 ? "ps" : "auto"));

            var bind = NewPage("nav_bindings", 0x8e, 0x3b, 0x2c, 0x55, 0x20, 0x16, 0x2e, 0x10, 0x0b);
            foreach (var k in new[] { "b_use", "b_kick", "b_aim", "b_fire", "b_rstick", "b_inv", "b_swap", "b_menu" })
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

        // ------------------------------------------------------------------ blade layout

        float TargetEdge(int i)
        {
            int n = pages.Count;
            return i == cur ? cur * S - 3 : i > cur ? W - (n - i) * S : (i + 1) * S;
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            renderScale = scale;
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        Bitmap backBuffer;

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BladeCanvas.BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            DrawActive(g);
            for (int i = cur - 1; i >= 0; i--) DrawStrip(g, i, true);
            for (int i = cur + 1; i < pages.Count; i++) DrawStrip(g, i, false);
        }

        void DrawStrip(Graphics g, int i, bool left)
        {
            float edge = left ? (i + 1) * S : edgeX[i];
            int idx = i;
            RectangleF r;
            if (sliding && !snapshotMode && !slideCacheOff) r = DrawStripCached(g, i, left, edge);
            else r = canvas.DrawStrip(g, pages[i].Title, left, edge, i);
            hits.Add(new Hit { R = r, OnClick = () => SelectPage(idx) });
        }

        // While sliding the strips are drawn from prepared pictures too: a strip only shifts sideways with its edge, so one
        // picture of its visible band per strip and side is enough (gradients and rotated text cost ~7 ms per frame at 200 %).
        readonly Dictionary<int, Bitmap> stripCache = new Dictionary<int, Bitmap>();
        float stripScale;

        /// <summary>Quiet time: prepare one missing strip picture (all strips, both sides), so no slide starts with a hitch.</summary>
        void PrepareOneStrip()
        {
            for (int i = 0; i < pages.Count; i++)
                foreach (var left in new[] { true, false })
                    if (!stripCache.ContainsKey(i * 2 + (left ? 1 : 0))) { StripPicture(i, left); return; }
        }

        RectangleF DrawStripCached(Graphics g, int i, bool left, float edge)
        {
            float m = C + TB + 6;
            float e0 = left ? S + m : m;   // the edge inside the picture; the band starts at 0
            var bmp = StripPicture(i, left);
            int pw = bmp.Width, ph = bmp.Height;
            // whole device pixels, so the strip stays sharp while it moves
            float x = (float)Math.Round((edge - e0) * renderScale) / renderScale;
            var st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(bmp, new RectangleF(x, 0, pw / renderScale, H), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            g.Restore(st);
            return left ? new RectangleF(i * S, 0, S + TB, H) : new RectangleF(edge - TB, 0, S + TB, H);
        }

        Bitmap StripPicture(int i, bool left)
        {
            float m = C + TB + 6, bandW = S + 2 * m;
            float e0 = left ? S + m : m;
            int pw = (int)Math.Ceiling(bandW * renderScale), ph = (int)Math.Round(H * renderScale);
            if (stripScale != renderScale)
            {
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                stripScale = renderScale;
            }
            int key = i * 2 + (left ? 1 : 0);
            Bitmap bmp;
            if (!stripCache.TryGetValue(key, out bmp))
            {
                bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                bmp.SetResolution(96, 96);
                using (var sg = Graphics.FromImage(bmp))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    sg.ScaleTransform(renderScale, renderScale);
                    canvas.DrawStrip(sg, pages[i].Title, left, e0, i);
                }
                stripCache[key] = bmp;
            }
            return bmp;
        }

        // While a blade slides its content does not change, it only moves: it is drawn once into a bitmap (at its final
        // place, real pixel size) and then just shifted. A full render at 200 % takes ~80-160 ms - far more than the 15 ms
        // animation step, which made the sliding stutter. After the slide the blade is drawn normally again.
        // The neighbours' pictures are prepared ahead in quiet time, so the first frame of a slide has no hitch either.
        bool sliding;
        bool slideCacheOff;   // /bench only: measure the old full render per frame
        readonly Dictionary<int, Bitmap> slideCache = new Dictionary<int, Bitmap>();
        float slideScale;
        DateTime lastChange = DateTime.UtcNow;

        /// <summary>Something on the pages changed (value, focus, status, controller, update): prepared pictures are outdated.</summary>
        void DropSlideCache()
        {
            lastChange = DateTime.UtcNow;
            foreach (var b in slideCache.Values) b.Dispose();
            slideCache.Clear();
        }

        /// <summary>Draws page i (focus on its first row, as after LB/RB) at its final place into a bitmap at real pixel size.</summary>
        Bitmap BuildSlideCache(int i)
        {
            int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
            int keepCur = cur, keepFocus = focus;
            var keepHits = new List<Hit>(hits);
            // a new bitmap carries the screen DPI: set 96 and always draw it with explicit rectangles
            var bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96, 96);
            try
            {
                cur = i;
                if (i != keepCur) focus = 0;
                using (var cg = Graphics.FromImage(bmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    cg.ScaleTransform(renderScale, renderScale);
                    DrawActiveAt(cg, TargetEdge(i));
                }
            }
            finally
            {
                cur = keepCur;
                focus = keepFocus;
                hits.Clear();
                hits.AddRange(keepHits);
            }
            return bmp;
        }

        /// <summary>Quiet time (0.4 s without changes): prepare the picture of a page next to the current one.</summary>
        void PrepareNeighbours()
        {
            if (sliding || snapshotMode || IsDisposed || !Visible || Opacity == 0 || Form.ActiveForm != this) return;
            if ((DateTime.UtcNow - lastChange).TotalMilliseconds < 400) return;
            if (slideScale != scale) { DropSlideCache(); slideScale = scale; }
            float keep = renderScale;
            renderScale = scale;
            foreach (var i in new[] { cur + 1, cur - 1 })
            {
                if (i < 0 || i >= pages.Count || slideCache.ContainsKey(i)) continue;
                slideCache[i] = BuildSlideCache(i);
                renderScale = keep;
                return;   // one per call, the window stays responsive
            }
            PrepareOneStrip();
            renderScale = keep;
        }

        void DrawActive(Graphics g)
        {
            float target = TargetEdge(cur);
            if (sliding && !snapshotMode && !slideCacheOff && edgeX[cur] >= target)
            {
                int pw = (int)Math.Round(W * renderScale), ph = (int)Math.Round(H * renderScale);
                if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                Bitmap cache;
                if (!slideCache.TryGetValue(cur, out cache) || cache.Width != pw || cache.Height != ph)
                    slideCache[cur] = cache = BuildSlideCache(cur);
                // whole device pixels, so the picture stays sharp while it moves. No clip path needed: the picture already
                // has the blade's shape (transparent outside), shifted by dx it matches the shape at the current edge.
                float dx = (float)Math.Round((edgeX[cur] - target) * renderScale) / renderScale;
                var st = g.Save();
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                // only the blade's part of the picture (left of it everything is transparent)
                int sx = Math.Max(0, (int)Math.Floor((target - C - TB - 2) * renderScale));
                float lx = sx / renderScale;
                g.DrawImage(cache, new RectangleF(lx + dx, 0, W - lx, H), new RectangleF(sx, 0, pw - sx, ph), GraphicsUnit.Pixel);
                g.Restore(st);
                return;
            }
            DrawActiveAt(g, edgeX[cur]);
        }

        void DrawActiveAt(Graphics g, float edge)
        {
            var p = pages[cur];
            using (var shape = canvas.RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);
                canvas.FillBlade(g, edge, p.C0, p.C1, p.C2, 340, 620, 420);
                DrawMenuArt(g);

                float cl = edge + 3 + TB + 28;
                float cw = (W - (pages.Count - 1 - cur) * S - TB - 26) - (cur * S + TB + 28);
                bool status = !string.IsNullOrEmpty(statusMessage);
                var hints = new List<BladeHint>
                {
                    new BladeHint { Glyphs = new[] { "lb", "rb" }, Text = T.Get("pad_page"), Act = () => SelectPage(cur < pages.Count - 1 ? cur + 1 : 0) },
                    new BladeHint { Glyphs = new[] { "y" }, Text = T.Get("pad_apply"), Act = SaveAndApply },
                    new BladeHint { Glyphs = new[] { "b" }, Text = T.Get("pad_close"), Act = CloseWithSound },
                    new BladeHint { Glyphs = new[] { "a" }, Text = T.Get("pad_select"), Act = () => ActivateFocused() },
                };
                canvas.DrawHeadAndFoot(g, edge, cl, cw, p.Title, status ? statusMessage : T.Get("motto"), status, hints, GlyphKind(),
                    (r, act) => hits.Add(new Hit { R = r, OnClick = act }));
                DrawRows(g, p, cl, cw);
                if (p.Side == "start") DrawStartSide(g, cl + SideRows + SideGap, cl + cw);
                if (p.Side == "info") DrawInfoSide(g, cl + SideRows + SideGap, cl + cw);
                g.Restore(saved);
            }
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
                    BladeCanvas.FadeEdges(bmp, rs, pad, p.Scroll > 1, p.Scroll + avail < total - 1);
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
                    BladeCanvas.FillRound(g, track, new RectangleF(tx, RowsTop, 6, avail), 3);
                    float th = Math.Max(30, avail * avail / total);
                    float ty = RowsTop + (avail - th) * p.Scroll / (total - avail);
                    BladeCanvas.FillRound(g, thumb, new RectangleF(tx, ty, 6, th), 3);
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
            return BladeCanvas.DrawRow(g, r, row.Label, row.Value != null ? row.Value() : "", row.Kind,
                row.Kind == RowKind.Toggle && row.IsOn(), i == focus);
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
            BladeCanvas.DrawDot(g, x, y, dot);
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

            BladeCanvas.DrawDot(g, x, y, activePadKind == PadKind.None ? off : dot);
            using (var b = new SolidBrush(dim)) g.DrawString(pad, f, b, x + 13, y);
            x += wPad + gap;
            BladeCanvas.DrawDot(g, x, y, pendingUpdate != null ? Color.FromArgb(220, BladeCanvas.Accent) : dot);
            using (var b = new SolidBrush(dim)) g.DrawString(ver, f, b, x + 13, y);
            if (pendingUpdate != null)
                hits.Add(new Hit { R = new RectangleF(x, y - 2, wVer, 20), OnClick = () => SelectPage(pages.Count - 1) });
        }

        void DrawStartSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 52);
            BladeCanvas.DrawBigButton(g, r, "start", T.Get("btn_play"), GlyphKind());
            hits.Add(new Hit { R = r, OnClick = PlayNow });
        }
        void DrawInfoSide(Graphics g, float x, float right)
        {
            var r = new RectangleF(x, RowsTop, right - x, 66);
            BladeCanvas.DrawGlass(g, r, 10);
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
                using (var b = new SolidBrush(BladeCanvas.Rgb(0xcfe6f2))) g.DrawString("bockwurstwilly.github.io", Theme.Display(9f, FontStyle.Regular), b,
                    new RectangleF(tr.X, tr.Y + 21, tr.Width, 18), fmt);
            }
            hits.Add(new Hit { R = r, OnClick = () => Updater.OpenPage("https://bockwurstwilly.github.io/"), Tip = "https://bockwurstwilly.github.io/" });
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(pages.Count - 1, idx));
            if (idx == cur) return;
            int old = cur;
            Bitmap leaving;
            if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }   // its focus row is reset
            cur = idx;
            focus = 0;
            // blades that change sides jump, the one sliding in or out animates
            for (int i = 0; i < pages.Count; i++)
            {
                if (i < cur) edgeX[i] = TargetEdge(i);
                else if (i == cur && old > cur) edgeX[i] = TargetEdge(i);
            }
            sounds.Play("page");
            lastChange = DateTime.UtcNow;
            if (snapshotMode) { for (int i = 0; i < pages.Count; i++) edgeX[i] = TargetEdge(i); }
            else { sliding = true; animTimer.Start(); }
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
            if (!moving) { animTimer.Stop(); sliding = false; }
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
            DropSlideCache();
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
            DropSlideCache();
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
            lastChange = DateTime.UtcNow;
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
                DropSlideCache();
                Invalidate();
            }

            var s = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
                DropSlideCache();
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
            if (pressed != 0 || moveX || moveY) lastChange = DateTime.UtcNow;
            PrepareNeighbours();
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
            DropSlideCache();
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
                DropSlideCache();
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
                            DropSlideCache();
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
            DropSlideCache();
            updateText = T.Get("i_upd_checking");
            Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = Updater.Check();
                    RunOnUi(() =>
                    {
                        DropSlideCache();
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
                        DropSlideCache();
                        updateBusy = false;
                        updateText = silent ? T.Get("btn_check_upd") : T.Get("i_upd_err");
                        Invalidate();
                    });
                }
            });
        }

        // ------------------------------------------------------------------ /bench

        /// <summary>
        /// Test switch: slides through every page like LB/RB and back, renders each animation frame off screen at the
        /// given scale (as the window would) and returns the time per frame. The window timer steps every 15 ms.
        /// cached = false measures the old way (full render per frame) for comparison.
        /// </summary>
        public string Bench(float s, bool cached)
        {
            renderScale = s;
            sounds.Enabled = false;
            padTimer.Stop();
            slideCacheOff = !cached;
            DropSlideCache();
            var times = new List<double>();
            var sw = new Stopwatch();
            int start = cur;
            using (var bmp = new Bitmap((int)Math.Round(W * s), (int)Math.Round(H * s), PixelFormat.Format32bppPArgb))
            {
                bmp.SetResolution(96, 96);
                var order = Enumerable.Range(1, pages.Count - 1).Concat(Enumerable.Range(0, pages.Count - 1).Reverse()).ToList();
                foreach (var target in order)
                {
                    int old = cur;
                    if (cached)
                    {
                        // what the quiet-time handler does while the user looks at a page (not timed)
                        if (slideScale != renderScale) { DropSlideCache(); slideScale = renderScale; }
                        foreach (var i in new[] { old + 1, old - 1 })
                            if (i >= 0 && i < pages.Count && !slideCache.ContainsKey(i)) slideCache[i] = BuildSlideCache(i);
                        for (int k = 0; k < pages.Count * 2; k++) PrepareOneStrip();
                    }
                    Bitmap leaving;
                    if (slideCache.TryGetValue(old, out leaving)) { leaving.Dispose(); slideCache.Remove(old); }
                    cur = target;
                    focus = 0;
                    for (int i = 0; i < pages.Count; i++)
                        if (i < cur || (i == cur && old > cur)) edgeX[i] = TargetEdge(i);
                    sliding = true;
                    for (int frame = 0; frame < 60; frame++)
                    {
                        bool moving = false;
                        for (int i = 0; i < pages.Count; i++)
                        {
                            float d = TargetEdge(i) - edgeX[i];
                            if (Math.Abs(d) < 0.6f) edgeX[i] = TargetEdge(i); else { edgeX[i] += d * 0.3f; moving = true; }
                        }
                        sw.Restart();
                        using (var g = Graphics.FromImage(bmp))
                        {
                            hits.Clear();
                            g.ScaleTransform(s, s);
                            Render(g);
                        }
                        sw.Stop();
                        times.Add(sw.Elapsed.TotalMilliseconds);
                        if (!moving) { sliding = false; break; }
                    }
                }
            }
            slideCacheOff = false;
            DropSlideCache();
            cur = start;
            times.Sort();
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "scale {0}, {1}: {2} frames, median {3:0.0} ms, 90 % {4:0.0} ms, max {5:0.0} ms (timer 15 ms)",
                s, cached ? "prepared pictures" : "full render", times.Count, times[times.Count / 2], times[times.Count * 9 / 10], times[times.Count - 1]);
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
                DropSlideCache();
                foreach (var b in stripCache.Values) b.Dispose();
                stripCache.Clear();
                if (backBuffer != null) backBuffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
