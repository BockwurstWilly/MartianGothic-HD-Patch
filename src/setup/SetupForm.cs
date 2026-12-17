using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MartianGothicHD
{
    /// <summary>
    /// Setup in the launcher's "blades" look: one Mars-red blade (install / update / done) and a quiet "log" blade.
    /// The work itself is unchanged (Installer); it runs on its own STA thread and reports progress.
    /// </summary>
    sealed class SetupForm : Form
    {
        const int W = 768, H = 432, S = 36, C = 9, TB = 10, TabTop = 62, TabBot = 300, HeadH = 64, FootH = 62;
        const int RowsTop = 82, RowH = 40, RowGap = 6, RowsW = 380, SideX = 400;

        enum Mode { Ready, Busy, Done, Removed, Failed }

        readonly BladeCanvas canvas = new BladeCanvas
        {
            W = W, H = H, S = S, C = C, TB = TB, TabTop = TabTop, TabBot = TabBot, HeadH = HeadH, FootH = FootH,
            TitleY = 14, Logo1Y = 9, Logo2Y = 38, LabelOffset = 70, LabelTop = 12,
            MottoFromBottom = 45, HintsFromBottom = 45, CreditsFromBottom = 21,
            Logo2b = "HD PATCH  ·  v" + Version.Text,
            LogoClassic = true, ClassicVersion = "v" + Version.Text,   // like the launcher: logo as on the CD artwork
        };
        readonly Pads pads = new Pads();
        readonly MenuSounds sounds = new MenuSounds();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };
        readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        readonly List<string> logLines = new List<string>();
        // dark game-menu colours like the launcher (2026-12-17)
        static readonly Color[] Red = { Color.FromArgb(0x4a, 0x1a, 0x12), Color.FromArgb(0x24, 0x0b, 0x08), Color.FromArgb(0x0e, 0x05, 0x04) };
        static readonly Color[] Slate = { Color.FromArgb(0x5d, 0x52, 0x57), Color.FromArgb(0x35, 0x30, 0x35), Color.FromArgb(0x1d, 0x1a, 0x1e) };

        string dir;
        GameSource source;
        bool desktop = true, startMenu = true;
        Mode mode = Mode.Ready;
        bool lastWasUpdate, removing;
        string stepKey = "su_step_check", errorText;
        float progress;
        int cur, focus;
        readonly float[] edgeX = new float[2];
        float scale = 1f;
        Bitmap backBuffer;
        PadKind activePadKind = PadKind.None;
        ushort prevButtons;
        int prevAxisY;
        DateTime nextRepeat = DateTime.MinValue;

        sealed class Hit { public RectangleF R; public Action OnClick; public string Tip; }
        sealed class RowSpec { public string Label, Value; public RowKind Kind; public bool On; }
        readonly List<Hit> hits = new List<Hit>();
        string shownTip;

        public SetupForm(string initialDir, string sourceArg = null)
        {
            dir = initialDir ?? "";
            if (!Game.IsGameDir(dir))
            {
                source = sourceArg != null ? GameSource.TryOpen(sourceArg) : GameSource.FindDrive();
                if (string.IsNullOrEmpty(dir)) dir = DefaultGameDir();   // no game found: offer a fresh install there
            }
            Text = T.Get("su_title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = BladeCanvas.BgSilver;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            scale = BladeDpi.WindowDpi(this) / 96f;
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
            var appIcon = BladeDpi.AppIcon();
            if (appIcon != null) Icon = appIcon;
            for (int i = 0; i < 2; i++) edgeX[i] = TargetEdge(i);
            padTimer.Tick += OnPadTick;
            padTimer.Start();
            animTimer.Tick += OnAnimTick;
        }

        // ------------------------------------------------------------------ state

        bool Valid { get { return !string.IsNullOrEmpty(dir) && Game.IsGameDir(dir); } }
        bool Installed { get { return Valid && Installer.IsInstalled(dir); } }
        /// <summary>The chosen folder holds no game yet: offer to install it from the CD / disc image.</summary>
        bool DiscMode { get { return !Valid && !string.IsNullOrEmpty(dir); } }
        bool CanRun { get { return Valid || (DiscMode && source != null && DiscInstall.CanInstallInto(dir)); } }

        static string DefaultGameDir()
        {
            var drive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            return Path.Combine(drive, "Games", "Martian Gothic");
        }

        /// <summary>Row actions in display order (the disc row only when the folder holds no game).</summary>
        List<KeyValuePair<string, Action>> RowActions()
        {
            var r = new List<KeyValuePair<string, Action>> { new KeyValuePair<string, Action>("dir", Browse) };
            if (DiscMode) r.Add(new KeyValuePair<string, Action>("src", BrowseSource));
            r.Add(new KeyValuePair<string, Action>("desk", () => { desktop = !desktop; sounds.Play("toggle"); }));
            r.Add(new KeyValuePair<string, Action>("start", () => { startMenu = !startMenu; sounds.Play("toggle"); }));
            return r;
        }

        int BigIndex { get { return RowActions().Count; } }

        string Title()
        {
            switch (mode)
            {
                case Mode.Done: return T.Get("su_title_done");
                case Mode.Removed: return T.Get("su_title_removed");
                case Mode.Failed: return T.Get("su_title_failed");
                case Mode.Busy: return removing ? T.Get("su_uninstall") : lastWasUpdate ? T.Get("su_update") : T.Get("su_install");
                default: return Installed ? T.Get("su_update") : T.Get("su_install");
            }
        }

        /// <summary>Focusable things on the setup blade, in order: rows, big button, small button.</summary>
        List<Action> Targets()
        {
            var t = new List<Action>();
            if (mode == Mode.Ready)
            {
                foreach (var a in RowActions()) t.Add(a.Value);
                t.Add(RunInstall);
                if (Installed) t.Add(RunUninstall);
            }
            else if (mode == Mode.Done) { t.Add(OpenLauncher); t.Add(CloseWithSound); }
            else if (mode == Mode.Removed) t.Add(CloseWithSound);
            else if (mode == Mode.Failed) t.Add(() => { mode = Mode.Ready; focus = BigIndex; Invalidate(); });
            return t;
        }

        // ------------------------------------------------------------------ painting

        float TargetEdge(int i) { return i == cur ? cur * S - 3 : i > cur ? W - (2 - i) * S : (i + 1) * S; }

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            BladeDpi.Paint(e, this, scale, ref backBuffer, Render);
        }

        void Render(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var bg = new SolidBrush(BladeCanvas.BgSilver)) g.FillRectangle(bg, 0, 0, W, H);

            float edge = edgeX[cur];
            using (var shape = canvas.RightShape(edge))
            {
                var saved = g.Save();
                g.SetClip(shape);
                var col = cur == 0 ? Red : Slate;
                canvas.FillBlade(g, edge, col[0], col[1], col[2], 300, 520, 330);
                float cl = edge + 3 + TB + 24;
                float cw = (W - (1 - cur) * S - TB - 22) - (cur * S + TB + 24);
                var hints = new List<BladeHint>
                {
                    new BladeHint { Glyphs = new[] { "lb", "rb" }, Text = T.Get("pad_page"), Act = () => SelectPage(1 - cur) },
                    new BladeHint { Glyphs = new[] { "b" }, Text = T.Get("pad_close"), Act = CloseWithSound },
                    new BladeHint { Glyphs = new[] { "a" }, Text = T.Get("pad_select"), Act = ActivateFocus },
                };
                canvas.DrawHeadAndFoot(g, edge, cl, cw, cur == 0 ? Title() : T.Get("su_log"), T.Get("motto"), false, hints, GlyphKind(),
                    (r, act) => hits.Add(new Hit { R = r, OnClick = act }));
                if (cur == 0) DrawSetup(g, cl, cw); else DrawLog(g, cl, cw);
                g.Restore(saved);
            }
            if (cur == 0) Strip(g, 1, false, edgeX[1]); else Strip(g, 0, true, S);
        }

        void Strip(Graphics g, int i, bool left, float edge)
        {
            var r = canvas.DrawStrip(g, i == 0 ? T.Get("su_page") : T.Get("su_log"), left, edge, i);
            int idx = i;
            hits.Add(new Hit { R = r, OnClick = () => SelectPage(idx) });
        }

        void DrawSetup(Graphics g, float cl, float cw)
        {
            var side = new RectangleF(cl + SideX, RowsTop, cw - SideX, 52);
            var small = new RectangleF(side.X, side.Bottom + 10, side.Width, 34);
            var k = GlyphKind();
            var targets = Targets();
            if (focus >= targets.Count) focus = Math.Max(0, targets.Count - 1);

            if (mode == Mode.Ready || mode == Mode.Busy)
            {
                bool busy = mode == Mode.Busy;
                var rows = new List<RowSpec> { new RowSpec { Label = T.Get("su_dir"), Value = T.Get("su_change"), Kind = RowKind.Action } };
                if (DiscMode) rows.Add(new RowSpec { Label = T.Get("su_source"), Value = T.Get("su_choose"), Kind = RowKind.Action });
                rows.Add(new RowSpec { Label = T.Get("su_desktop"), Value = desktop ? T.Get("on") : T.Get("off"), Kind = RowKind.Toggle, On = desktop });
                rows.Add(new RowSpec { Label = T.Get("su_startmenu"), Value = startMenu ? T.Get("on") : T.Get("off"), Kind = RowKind.Toggle, On = startMenu });
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = new RectangleF(cl, RowsTop + i * (RowH + RowGap), RowsW, RowH);
                    BladeCanvas.DrawRow(g, r, rows[i].Label, rows[i].Value, rows[i].Kind, rows[i].On, !busy && focus == i);
                    if (!busy)
                    {
                        int idx = i;
                        hits.Add(new Hit { R = r, OnClick = () => { SetFocus(idx); targets[idx](); Invalidate(); } });
                    }
                }

                if (busy)
                {
                    BladeCanvas.DrawGlass(g, side, 26);
                    var pf = Theme.Display(13f, FontStyle.Regular);
                    string pct = (int)Math.Round(progress * 100) + " %";
                    var sz = g.MeasureString(pct, pf);
                    BladeCanvas.DrawShadowText(g, pct, pf, Color.White, side.X + (side.Width - sz.Width) / 2, side.Y + (side.Height - sz.Height) / 2);
                    DrawProgress(g, cl, cw);
                }
                else
                {
                    string big = (Installed ? T.Get("su_update") : T.Get("su_install")).ToUpperInvariant();
                    if (CanRun) DrawBig(g, side, "a", big, k, BigIndex);
                    else
                    {
                        BladeCanvas.DrawGlass(g, side, 26);
                        DrawCentered(g, side, big, Theme.Display(13f, FontStyle.Regular), Color.FromArgb(120, 255, 255, 255));
                    }
                    if (Installed) DrawSmall(g, small, T.Get("btn_uninstall"), BigIndex + 1);
                    DrawStatus(g, cl, cw);
                }
            }
            else
            {
                // result: short text on the left, actions on the right
                string text;
                if (mode == Mode.Done)
                    text = T.Format(lastWasUpdate ? "su_done_update" : "su_done_install", Version.Text) + "\n" + T.Get("su_done_play");
                else if (mode == Mode.Removed) text = T.Get("su_removed");
                else text = errorText ?? "";
                using (var b = new SolidBrush(mode == Mode.Failed ? Color.FromArgb(255, 255, 210, 200) : Color.White))
                using (var sh = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                {
                    var f = Theme.Display(11f, FontStyle.Regular);
                    var tr = new RectangleF(cl, RowsTop + 6, RowsW, H - FootH - RowsTop - 20);
                    g.DrawString(text, f, sh, new RectangleF(tr.X, tr.Y + 1, tr.Width, tr.Height));
                    g.DrawString(text, f, b, tr);
                }
                if (mode == Mode.Done)
                {
                    DrawBig(g, side, "start", T.Get("su_open_launcher"), k, 0);
                    DrawSmall(g, small, T.Get("btn_close"), 1);
                }
                else if (mode == Mode.Removed) DrawSmall(g, new RectangleF(side.X, side.Y, side.Width, 40), T.Get("btn_close"), 0);
                else DrawBig(g, side, "a", T.Get("su_back"), k, 0);
            }
        }

        void DrawBig(Graphics g, RectangleF r, string glyph, string text, PadKind k, int target)
        {
            if (focus == target) using (var ring = new Pen(Color.FromArgb(150, 255, 255, 255), 2.5f)) BladeCanvas.DrawRound(g, ring, RectangleF.Inflate(r, 3, 3), 29);
            BladeCanvas.DrawBigButton(g, r, glyph, text, k);
            hits.Add(new Hit { R = r, OnClick = () => { SetFocus(target); ActivateFocus(); } });
        }

        void DrawSmall(Graphics g, RectangleF r, string text, int target)
        {
            BladeCanvas.DrawGlass(g, r, r.Height / 2);
            if (focus == target) using (var ring = new Pen(Color.FromArgb(200, 255, 255, 255), 2f)) BladeCanvas.DrawRound(g, ring, r, r.Height / 2);
            DrawCentered(g, r, text, Theme.Display(10f, FontStyle.Regular), Color.White);
            hits.Add(new Hit { R = r, OnClick = () => { SetFocus(target); ActivateFocus(); } });
        }

        static void DrawCentered(Graphics g, RectangleF r, string text, Font f, Color c)
        {
            var sz = g.MeasureString(text, f);
            BladeCanvas.DrawShadowText(g, text, f, c, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
        }

        /// <summary>Quiet status line above the footer: folder (middle-shortened, tooltip) and what will happen.</summary>
        void DrawStatus(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f, FontStyle.Regular);
            float y = H - 72 - 16;
            var dim = Color.FromArgb(168, 255, 255, 255);
            var ok = Color.FromArgb(204, 140, 210, 110);
            var bad = Color.FromArgb(230, 255, 120, 100);
            string second = null;
            if (DiscMode)
            {
                second = source == null ? T.Get("su_st_nodisc")
                    : !DiscInstall.CanInstallInto(dir) ? T.Get("su_st_notempty")
                    : T.Format("su_st_disc", File.Exists(source.Display) ? Path.GetFileName(source.Display) : source.Display);
            }
            if (Valid)
            {
                var iv = Installer.InstalledVersion(dir);
                if (iv != null) second = iv == Version.Text ? T.Format("su_st_same", iv) : T.Format("su_st_update", iv, Version.Text);
                else second = T.Get("su_st_patch2");
            }
            float x = cl;
            string first = string.IsNullOrEmpty(dir) ? T.Get("su_st_nogame") : Valid ? T.Get("st_found") : DiscInstall.CanInstallInto(dir) ? T.Get("su_st_newgame") : T.Get("su_st_invalid");
            BladeCanvas.DrawDot(g, x, y, CanRun ? ok : bad);
            using (var b = new SolidBrush(dim)) g.DrawString(first, f, b, x + 13, y);
            x += 13 + g.MeasureString(first + " ", f).Width;
            float wSecond = second != null ? 13 + g.MeasureString(second, f).Width + 20 : 0;
            if (!string.IsNullOrEmpty(dir))
            {
                var rect = new RectangleF(x, y, Math.Max(20, cl + cw - wSecond - x), 18);
                using (var pb = new SolidBrush(Color.FromArgb(115, 255, 255, 255)))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
                {
                    var used = g.MeasureString(dir, f, new SizeF(rect.Width, 18), fmt);
                    rect.Width = Math.Min(rect.Width, used.Width + 2);
                    g.DrawString(dir, f, pb, rect, fmt);
                }
                hits.Add(new Hit { R = rect, Tip = T.Get("st_folder") + " " + dir });
                x = rect.Right + 20;
            }
            if (second != null)
            {
                BladeCanvas.DrawDot(g, x, y, Color.FromArgb(220, BladeCanvas.Accent));
                var sr = new RectangleF(x + 13, y, Math.Max(20, cl + cw - x - 13), 18);
                using (var b = new SolidBrush(dim))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath })
                    g.DrawString(second, f, b, sr, fmt);
                if (DiscMode && source != null) hits.Add(new Hit { R = sr, Tip = source.Display });
            }
        }

        void DrawProgress(Graphics g, float cl, float cw)
        {
            var f = Theme.Display(9f, FontStyle.Regular);
            float y = H - 72 - 22;
            using (var b = new SolidBrush(Color.FromArgb(204, 255, 255, 255))) g.DrawString(T.Get(stepKey), f, b, cl, y);
            var track = new RectangleF(cl, y + 19, cw, 6);
            using (var tb = new SolidBrush(Color.FromArgb(64, 0, 0, 0))) BladeCanvas.FillRound(g, tb, track, 3);
            if (progress > 0)
            {
                var fill = new RectangleF(track.X, track.Y, Math.Max(6, track.Width * progress), track.Height);
                using (var fb = new LinearGradientBrush(new PointF(0, fill.Top), new PointF(0, fill.Bottom), Color.FromArgb(191, 233, 247), BladeCanvas.Accent))
                    BladeCanvas.FillRound(g, fb, fill, 3);
            }
        }

        void DrawLog(Graphics g, float cl, float cw)
        {
            var r = new RectangleF(cl, RowsTop, cw, H - FootH - RowsTop - 12);
            using (var bg = new SolidBrush(Color.FromArgb(56, 0, 0, 0))) BladeCanvas.FillRound(g, bg, r, 8);
            using (var pen = new Pen(Color.FromArgb(46, 255, 255, 255))) BladeCanvas.DrawRound(g, pen, r, 8);
            var f = Theme.Mono(8.5f);
            float lh = g.MeasureString("Ag", f).Height;
            int fit = Math.Max(1, (int)((r.Height - 16) / lh));
            List<string> lines;
            lock (logLines) lines = logLines.Count == 0 ? new List<string> { T.Get("su_log_empty") } : new List<string>(logLines);
            int start = Math.Max(0, lines.Count - fit);   // newest lines stay visible
            using (var b = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                for (int i = start; i < lines.Count; i++)
                    g.DrawString(lines[i], f, b, new RectangleF(r.X + 12, r.Y + 8 + (i - start) * lh, r.Width - 24, lh), fmt);
        }

        // ------------------------------------------------------------------ actions

        void SetFocus(int i) { if (focus != i) { focus = i; sounds.Play("move"); } }

        void ActivateFocus()
        {
            if (cur != 0 || mode == Mode.Busy) return;
            var t = Targets();
            if (focus < t.Count) t[focus]();
            Invalidate();
        }

        void Browse()
        {
            sounds.Play("select");
            using (var dlg = new FolderBrowserDialog { SelectedPath = dir })
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    dir = dlg.SelectedPath;
            Invalidate();
        }

        void BrowseSource()
        {
            sounds.Play("select");
            using (var dlg = new OpenFileDialog { Filter = T.Get("su_source_filter"), Title = T.Get("su_source"), CheckFileExists = true })
            {
                if (source != null && File.Exists(source.Display)) dlg.FileName = source.Display;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var s = GameSource.TryOpen(dlg.FileName);
                if (s == null)
                {
                    sounds.Play("back");
                    MessageBox.Show(this, T.Get("err_nodisc"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (source != null) source.Dispose();
                source = s;
            }
            Invalidate();
        }

        void RunInstall()
        {
            if (!CanRun) { sounds.Play("back"); return; }
            lastWasUpdate = Installer.IsInstalled(dir);
            removing = false;
            var opts = new InstallOptions { DesktopShortcut = desktop, StartMenuShortcut = startMenu };
            var target = dir;
            if (Valid) Run(inst => inst.Install(target, opts), Mode.Done);
            else
            {
                var src = source;
                Run(inst => inst.InstallFromDisc(src, target, opts), Mode.Done);
            }
        }

        void RunUninstall()
        {
            sounds.Play("select");
            if (MessageBox.Show(this, T.Get("su_uninstall_confirm"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            var target = dir;
            Run(inst => inst.Uninstall(target), Mode.Removed);
        }

        /// <summary>Runs the installer on an STA thread (shortcuts use COM) and reports progress to the blade.</summary>
        void Run(Action<Installer> work, Mode whenDone)
        {
            mode = Mode.Busy;
            progress = 0;
            stepKey = "su_step_check";
            lock (logLines) logLines.Clear();
            Invalidate();
            var inst = new Installer(line => { lock (logLines) logLines.Add(line); RunOnUi(Invalidate); });
            inst.Progress = (key, f) => RunOnUi(() => { stepKey = key; progress = f; Invalidate(); });
            var th = new Thread(() =>
            {
                try
                {
                    work(inst);
                    RunOnUi(() => { mode = whenDone; focus = 0; sounds.Play("apply"); Invalidate(); });
                }
                catch (Exception ex)
                {
                    lock (logLines) logLines.Add("!! " + ex.Message);
                    RunOnUi(() => { mode = Mode.Failed; errorText = ex.Message; focus = 0; sounds.Play("back"); Invalidate(); });
                }
            });
            th.SetApartmentState(ApartmentState.STA);
            th.IsBackground = true;
            th.Start();
        }

        void RunOnUi(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        void OpenLauncher()
        {
            var launcher = Path.Combine(dir, Game.LauncherExe);
            if (File.Exists(launcher))
            {
                sounds.Play("play");
                Thread.Sleep(300);
                Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = dir, UseShellExecute = false });
            }
            Close();
        }

        void CloseWithSound()
        {
            if (mode == Mode.Busy) return;   // never close in the middle of an install
            sounds.Play("back");
            Thread.Sleep(120);
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (mode == Mode.Busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ navigation

        void SelectPage(int idx)
        {
            idx = Math.Max(0, Math.Min(1, idx));
            if (idx == cur) return;
            int old = cur;
            cur = idx;
            for (int i = 0; i < 2; i++)
                if (i < cur || (i == cur && old > cur)) edgeX[i] = TargetEdge(i);
            sounds.Play("page");
            animTimer.Start();
            Invalidate();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            bool moving = false;
            for (int i = 0; i < 2; i++)
            {
                float d = TargetEdge(i) - edgeX[i];
                if (Math.Abs(d) < 0.6f) edgeX[i] = TargetEdge(i);
                else { edgeX[i] += d * 0.3f; moving = true; }
            }
            if (!moving) animTimer.Stop();
            Invalidate();
        }

        void MoveFocus(int d)
        {
            if (cur != 0 || mode == Mode.Busy) return;
            int n = Targets().Count;
            int nf = Math.Max(0, Math.Min(n - 1, focus + d));
            if (nf != focus) { focus = nf; sounds.Play("move"); Invalidate(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up: MoveFocus(-1); return true;
                case Keys.Down: MoveFocus(+1); return true;
                case Keys.Left:
                case Keys.Right:
                    if (mode == Mode.Ready && focus < BigIndex && RowActions()[focus].Key.Length > 3) { ActivateFocus(); }
                    return true;
                case Keys.Enter:
                case Keys.Space: ActivateFocus(); return true;
                case Keys.PageUp:
                case Keys.Q: SelectPage(0); return true;
                case Keys.PageDown:
                case Keys.E: SelectPage(1); return true;
                case Keys.Escape: CloseWithSound(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Hit HitAt(Point pt)
        {
            var p = new PointF(pt.X / scale, pt.Y / scale);
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].R.Contains(p)) return hits[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);
            if (h != null && h.OnClick != null) h.OnClick();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            Cursor = h != null && h.OnClick != null ? Cursors.Hand : Cursors.Default;
            string t = h != null ? h.Tip : null;
            if (t != shownTip)
            {
                shownTip = t;
                if (t == null) tip.Hide(this); else tip.Show(t, this, e.X + 12, e.Y + 22, 6000);
            }
        }

        /// <summary>The handle already exists (DPI query), so centre again now that the final size is known.</summary>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterToScreen();
        }

        protected override void WndProc(ref Message m)
        {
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

        void OnPadTick(object sender, EventArgs e)
        {
            var s = pads.Poll();
            if (pads.Kind != activePadKind) { activePadKind = pads.Kind; Invalidate(); }
            if (Form.ActiveForm != this) { prevButtons = s.Buttons; return; }
            ushort pressed = (ushort)(s.Buttons & ~prevButtons);
            prevButtons = s.Buttons;
            int ay = s.Has(Pads.DPadUp) || s.LY > 16000 ? -1 : (s.Has(Pads.DPadDown) || s.LY < -16000 ? 1 : 0);
            bool moveY = (ay != 0 && ay != prevAxisY) || (ay != 0 && DateTime.UtcNow >= nextRepeat);
            if (ay != prevAxisY) nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY) nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            if ((pressed & Pads.LB) != 0) SelectPage(0);
            if ((pressed & Pads.RB) != 0) SelectPage(1);
            if ((pressed & Pads.B) != 0) { CloseWithSound(); return; }
            if (moveY) MoveFocus(ay);
            if ((pressed & Pads.A) != 0) ActivateFocus();
        }

        PadKind GlyphKind() { return activePadKind != PadKind.None ? activePadKind : PadKind.Xbox; }

        // ------------------------------------------------------------------ /snapshot

        /// <summary>Test switch: renders every state (both pages) as PNG at the given scale without showing the window.</summary>
        public void SaveSnapshots(string folder, float s)
        {
            Directory.CreateDirectory(folder);
            sounds.Enabled = false;
            activePadKind = PadKind.Xbox;
            Action<string> shot = name =>
            {
                for (int i = 0; i < 2; i++) edgeX[i] = TargetEdge(i);
                using (var bmp = new Bitmap((int)Math.Round(W * s), (int)Math.Round(H * s), PixelFormat.Format32bppArgb))
                {
                    bmp.SetResolution(96, 96);
                    using (var g = Graphics.FromImage(bmp)) { hits.Clear(); g.ScaleTransform(s, s); Render(g); }
                    bmp.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
                }
            };
            mode = Mode.Ready; focus = 0; shot("ready");
            focus = BigIndex; shot("ready-button");
            mode = Mode.Busy; lastWasUpdate = Installed; progress = 0.45f; stepKey = "su_step_files"; shot("busy");
            mode = Mode.Done; focus = 0; shot("done");
            mode = Mode.Removed; shot("removed");
            mode = Mode.Failed; errorText = T.Get("err_running"); shot("failed");
            lock (logLines) { logLines.Clear(); logLines.AddRange(new[] { "Updating existing installation...", "Patch 2.0: already present, skipped.", "Installed: MartianGothicHD_Launcher.exe", "Installed: d3drm.dll", "Done." }); }
            cur = 1; mode = Mode.Done; shot("log");
            cur = 0;
            var keep = dir; var keepSrc = source;
            dir = @"C:\Program Files (x86)\GOG Galaxy\Games\Martian Gothic Unification"; source = null; mode = Mode.Ready; focus = 0; shot("ready-invalid");
            dir = @"D:\Spiele\Martian Gothic"; source = keepSrc; focus = 1; shot("ready-disc");
            dir = keep; source = keepSrc;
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
                if (backBuffer != null) backBuffer.Dispose();
                if (source != null) source.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
