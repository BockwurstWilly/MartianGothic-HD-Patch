using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MartianGothicHD
{
    sealed class LauncherForm : Form
    {
        readonly string gameDir;
        readonly HdSettings settings;
        readonly Pads pads = new Pads();
        readonly System.Windows.Forms.Timer padTimer = new System.Windows.Forms.Timer { Interval = 50 };

        readonly Panel contentHost = new Panel();
        const int PageCount = 7;
        readonly Panel[] pages = new Panel[PageCount];
        readonly RetroButton[] navBtns = new RetroButton[PageCount];
        readonly List<RowPanel>[] pageRows = new List<RowPanel>[PageCount];
        readonly Dictionary<RowPanel, Control> rowCtrl = new Dictionary<RowPanel, Control>();

        readonly Panel footerBar = new Panel();
        readonly RetroButton btnClose = new RetroButton();
        readonly RetroButton btnApply = new RetroButton();
        readonly RetroButton btnPlay = new RetroButton { Primary = true };

        Label lblPadStatus;
        Label lblUpdateStatus;
        RetroButton btnUpdateAction;
        UpdateInfo pendingUpdate;

        int currentPage;
        int focusIdx;
        PadKind activePadKind = PadKind.None;
        bool forcePadBar;
        string statusMessage;
        DateTime statusUntil = DateTime.MinValue;

        ushort prevButtons;
        int prevAxisY, prevAxisX;
        DateTime nextRepeat = DateTime.MinValue;

        // Bound controls
        RetroCombo cmbMode, cmbAspect, cmbScale3D, cmbMonitor;
        RetroToggle tglVsync;
        RetroSlider sldGamma;
        Label lblGammaVal;

        RetroToggle tglController, tglHoldAim, tglAutoAim;
        RetroSlider sldDeadzone;
        Label lblDeadzoneVal;
        RetroCombo cmbCharSwap, cmbGlyphs;
        RetroToggle tglModernPad, tglModernKb;

        RetroCombo cmbSaves, cmbLang;
        RetroToggle tglFreeSave, tglSkipIntro, tglNoCd, tglAdpcm, tglAutoUpdate, tglQuickSave, tglSubtitles;
        RetroToggle tglCheatGod, tglCheatPoison, tglCheatItems;

        public LauncherForm(string gameDir)
        {
            this.gameDir = gameDir;
            this.settings = HdSettings.Load(gameDir);

            Text = T.Get("title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(880, 680);
            BackColor = Theme.BgMain;
            ForeColor = Theme.TextMain;
            DoubleBuffered = true;

            var icoPath = Path.Combine(gameDir, "mg.ico");
            if (File.Exists(icoPath))
            {
                try { Icon = new Icon(icoPath); } catch (Exception) { }
            }

            BuildLayout();
            SelectPage(0, 1);

            Theme.ScaleToDpi(this);

            padTimer.Tick += OnPadTick;
            padTimer.Start();

            Shown += (o, e) => MaybeAutoCheckUpdate();
        }

        void BuildLayout()
        {
            // 1. Banner (150px top)
            var banner = new Banner(gameDir);

            // 2. Footer (58px bottom)
            footerBar.Height = 58;
            footerBar.Dock = DockStyle.Bottom;
            footerBar.BackColor = Theme.BgNav;
            footerBar.Paint += PaintFooter;

            btnClose.Text = T.Get("btn_close");
            btnClose.Size = new Size(106, 34);
            btnClose.Location = new Point(520, 12);
            btnClose.Click += (o, e) => Close();

            btnApply.Text = T.Get("btn_apply");
            btnApply.Size = new Size(112, 34);
            btnApply.Location = new Point(634, 12);
            btnApply.Click += (o, e) => SaveAndApply();

            btnPlay.Text = T.Get("btn_play");
            btnPlay.Size = new Size(112, 34);
            btnPlay.Location = new Point(754, 12);
            btnPlay.Click += (o, e) => PlayNow();

            footerBar.Controls.Add(btnClose);
            footerBar.Controls.Add(btnApply);
            footerBar.Controls.Add(btnPlay);

            // 3. Left Navigation (180px)
            var navPanel = new Panel
            {
                Width = 180,
                Dock = DockStyle.Left,
                BackColor = Theme.BgNav,
            };
            navPanel.Paint += (o, e) =>
            {
                using (var pen = new Pen(Theme.BorderDim))
                    e.Graphics.DrawLine(pen, navPanel.Width - 1, 0, navPanel.Width - 1, navPanel.Height);
            };

            string[] navKeys = { "nav_start", "nav_graphics", "nav_controller", "nav_bindings", "nav_game", "nav_cheats", "nav_info" };
            for (int i = 0; i < PageCount; i++)
            {
                int idx = i;
                var b = new RetroButton
                {
                    Text = T.Get(navKeys[i]).ToUpperInvariant(),
                    Chamfered = true,
                    Size = new Size(156, 40),
                    Location = new Point(12, 16 + i * 46),
                    Font = Theme.Display(9f, FontStyle.Bold),
                };
                b.Click += (o, e) => SelectPage(idx, 0);
                navBtns[i] = b;
                navPanel.Controls.Add(b);
            }

            var motto = new Label
            {
                Text = T.Get("motto"),
                ForeColor = Theme.TextDim,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Italic),
                Location = new Point(14, 424),
                Size = new Size(152, 36),
            };
            navPanel.Controls.Add(motto);

            // 4. Right Content Area (700px)
            contentHost.Dock = DockStyle.Fill;
            contentHost.BackColor = Theme.BgMain;

            for (int i = 0; i < PageCount; i++)
            {
                pageRows[i] = new List<RowPanel>();
                pages[i] = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgMain, Visible = false };
                contentHost.Controls.Add(pages[i]);
            }

            BuildGraphicsPage(1);
            BuildControllerPage(2);
            BuildBindingsPage(3);
            BuildGamePage(4);
            BuildCheatsPage(5);
            BuildInfoPage(6);
            BuildStartPage(0);   // last: its switches are linked to the ones on the detail pages

            Controls.Add(contentHost);
            Controls.Add(navPanel);
            Controls.Add(footerBar);
            Controls.Add(banner);
        }

        void AddPageHeader(int pageIdx, string title)
        {
            var hdr = new Label
            {
                Text = title.ToUpperInvariant(),
                ForeColor = Theme.IceBlue,
                BackColor = Color.Transparent,
                Font = Theme.Display(13.5f, FontStyle.Bold),
                Location = new Point(14, 16),
                Size = new Size(672, 28),
            };
            var rule = new Panel
            {
                BackColor = Theme.BorderDim,
                Location = new Point(14, 46),
                Size = new Size(672, 1),
            };
            pages[pageIdx].Controls.Add(hdr);
            pages[pageIdx].Controls.Add(rule);
        }

        RowPanel AddRow(int pageIdx, string label, Control ctrl, Control extra = null)
        {
            int idx = pageRows[pageIdx].Count;
            var row = new RowPanel
            {
                Location = new Point(14, 58 + idx * 40),
            };
            var lbl = new Label
            {
                Text = label,
                UseMnemonic = false,   // "&" in labels is text, not a keyboard accelerator
                ForeColor = Theme.TextMain,
                BackColor = Color.Transparent,
                Font = Theme.Display(9.5f, FontStyle.Regular),
                Location = new Point(14, 0),
                Size = new Size(280, 38),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            lbl.Click += (o, e) => SetFocus(idx);
            row.Click += (o, e) => SetFocus(idx);
            row.Controls.Add(lbl);

            if (ctrl != null)
            {
                ctrl.Location = new Point(300, (38 - ctrl.Height) / 2);
                row.Controls.Add(ctrl);
                rowCtrl[row] = ctrl;
            }
            if (extra != null)
            {
                int ex = ctrl != null ? ctrl.Right + 12 : 300;
                extra.Location = new Point(ex, (38 - extra.Height) / 2);
                row.Controls.Add(extra);
            }

            pageRows[pageIdx].Add(row);
            pages[pageIdx].Controls.Add(row);
            return row;
        }

        /// <summary>
        /// First page: the HD patch's most important switches at a glance (each one is a linked copy of the
        /// switch on its detail page), so nobody has to dig through every tab.
        /// </summary>
        void BuildStartPage(int p)
        {
            AddPageHeader(p, T.Get("o_title"));

            var mode = new RetroCombo { Items = cmbMode.Items, SelectedIndex = cmbMode.SelectedIndex };
            Link(mode, cmbMode);
            AddRow(p, T.Get("g_mode"), mode);

            AddLinkedToggle(p, "c_modern_pad", tglModernPad);
            AddLinkedToggle(p, "c_modern_kb", tglModernKb);
            AddLinkedToggle(p, "s_quicksave", tglQuickSave);
            AddLinkedToggle(p, "s_freesave", tglFreeSave);
            AddLinkedToggle(p, "s_subtitles", tglSubtitles);

            var info = new Label
            {
                Text = T.Get("o_modern_hint"),
                UseMnemonic = false,
                ForeColor = Theme.TextDim,
                BackColor = Color.Transparent,
                Font = Theme.Display(8.5f, FontStyle.Regular),
                Location = new Point(14, 58 + pageRows[p].Count * 40 + 8),
                Size = new Size(672, 190),
            };
            pages[p].Controls.Add(info);
        }

        void AddLinkedToggle(int p, string labelKey, RetroToggle detail)
        {
            var copy = new RetroToggle { Checked = detail.Checked };
            Link(copy, detail);
            AddRow(p, T.Get(labelKey), copy);
        }

        // Two-way link; terminates because Checked / SelectedIndex only raise their event on a real change.
        static void Link(RetroToggle a, RetroToggle b)
        {
            a.CheckedChanged += (o, e) => b.Checked = a.Checked;
            b.CheckedChanged += (o, e) => a.Checked = b.Checked;
        }

        static void Link(RetroCombo a, RetroCombo b)
        {
            a.SelectedIndexChanged += (o, e) => b.SelectedIndex = a.SelectedIndex;
            b.SelectedIndexChanged += (o, e) => a.SelectedIndex = b.SelectedIndex;
        }

        void BuildGraphicsPage(int p)
        {
            AddPageHeader(p, T.Get("nav_graphics"));

            cmbMode = new RetroCombo
            {
                Items = new[] { T.Get("g_mode_borderless"), T.Get("g_mode_fullscreen"), T.Get("g_mode_windowed") },
                SelectedIndex = settings.DisplayMode == "fullscreen" ? 1 : settings.DisplayMode == "windowed" ? 2 : 0,
            };
            AddRow(p, T.Get("g_mode"), cmbMode);

            cmbAspect = new RetroCombo
            {
                Items = new[] { T.Get("g_aspect_43"), T.Get("g_aspect_stretch") },
                SelectedIndex = settings.AspectRatio == "stretch" ? 1 : 0,
            };
            AddRow(p, T.Get("g_aspect"), cmbAspect);

            cmbScale3D = new RetroCombo
            {
                Items = new[] { T.Get("g_scale_1x"), T.Get("g_scale_2x"), T.Get("g_scale_3x"), T.Get("g_scale_4x") },
                SelectedIndex = Math.Max(0, Math.Min(3, settings.Scale3D - 1)),
            };
            AddRow(p, T.Get("g_3d_scale"), cmbScale3D);

            tglVsync = new RetroToggle { Checked = settings.VSync };
            AddRow(p, T.Get("g_vsync"), tglVsync);

            // Same scale as the in-game gamma option: 50..150 %, 100 % = original brightness
            sldGamma = new RetroSlider { Minimum = 50, Maximum = 150, Value = settings.Gamma };
            lblGammaVal = new Label
            {
                Text = settings.Gamma + " %",
                ForeColor = Theme.IceBlue,
                BackColor = Color.Transparent,
                Font = Theme.Mono(9f),
                Size = new Size(56, 22),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            sldGamma.ValueChanged += (o, e) => lblGammaVal.Text = sldGamma.Value + " %";
            AddRow(p, T.Get("g_gamma"), sldGamma, lblGammaVal);

            // Monitor row only when more than one screen is attached.
            // Entry 0 = primary display (dgVoodoo "default"), entry n = dgVoodoo FullScreenOutput n.
            // Screens are listed in Windows display-number order (\\.\DISPLAY1, 2, ...), which matches
            // the output order dgVoodoo enumerates on single-GPU systems.
            var screens = Screen.AllScreens;
            if (screens.Length > 1)
            {
                Array.Sort(screens, (a, b) => DisplayNumber(a).CompareTo(DisplayNumber(b)));
                var names = new string[screens.Length + 1];
                var prim = Screen.PrimaryScreen.Bounds;
                names[0] = T.Format("g_monitor_primary", prim.Width, prim.Height);
                for (int i = 0; i < screens.Length; i++)
                {
                    var b = screens[i].Bounds;
                    names[i + 1] = string.Format("#{0} ({1} × {2})", i + 1, b.Width, b.Height);
                }
                cmbMonitor = new RetroCombo
                {
                    Items = names,
                    SelectedIndex = Math.Min(settings.Monitor, names.Length - 1),
                };
                AddRow(p, T.Get("g_monitor"), cmbMonitor);
            }
        }

        static int DisplayNumber(Screen s)
        {
            int n;
            var digits = new string(s.DeviceName.Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out n) ? n : int.MaxValue;
        }

        void BuildControllerPage(int p)
        {
            AddPageHeader(p, T.Get("nav_controller"));

            tglController = new RetroToggle { Checked = settings.ControllerEnabled };
            lblPadStatus = new Label
            {
                Text = T.Get("c_none"),
                ForeColor = Theme.TextDim,
                BackColor = Color.Transparent,
                Font = Theme.Display(9f, FontStyle.Regular),
                Size = new Size(260, 24),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            AddRow(p, T.Get("c_enable"), tglController, lblPadStatus);

            sldDeadzone = new RetroSlider { Minimum = 5, Maximum = 50, Value = settings.Deadzone };
            lblDeadzoneVal = new Label
            {
                Text = settings.Deadzone + " %",
                ForeColor = Theme.IceBlue,
                BackColor = Color.Transparent,
                Font = Theme.Mono(9f),
                Size = new Size(56, 22),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            sldDeadzone.ValueChanged += (o, e) => lblDeadzoneVal.Text = sldDeadzone.Value + " %";
            AddRow(p, T.Get("c_deadzone"), sldDeadzone, lblDeadzoneVal);

            tglModernPad = new RetroToggle { Checked = settings.ModernPad };
            AddRow(p, T.Get("c_modern_pad"), tglModernPad);

            tglModernKb = new RetroToggle { Checked = settings.ModernKeyboard };
            AddRow(p, T.Get("c_modern_kb"), tglModernKb);

            tglHoldAim = new RetroToggle { Checked = settings.HoldToAim };
            AddRow(p, T.Get("c_hold_aim"), tglHoldAim);

            tglAutoAim = new RetroToggle { Checked = settings.AutoAim };
            AddRow(p, T.Get("c_auto_aim"), tglAutoAim);

            cmbCharSwap = new RetroCombo
            {
                Items = new[] { T.Get("c_charswap_lr"), T.Get("c_charswap_select") },
                SelectedIndex = settings.CharSwap == "select" ? 1 : 0,
            };
            AddRow(p, T.Get("c_charswap"), cmbCharSwap);

            cmbGlyphs = new RetroCombo
            {
                Items = new[] { T.Get("c_glyphs_auto"), T.Get("c_glyphs_xbox"), T.Get("c_glyphs_ps") },
                SelectedIndex = settings.GlyphStyle == "xbox" ? 1 : settings.GlyphStyle == "ps" ? 2 : 0,
            };
            cmbGlyphs.SelectedIndexChanged += (o, e) => footerBar.Invalidate();
            AddRow(p, T.Get("c_glyphs"), cmbGlyphs);
        }

        void BuildBindingsPage(int p)
        {
            AddPageHeader(p, T.Get("nav_bindings"));
            string[] keys = { "b_use", "b_run", "b_aim", "b_fire", "b_inv", "b_swap", "b_menu" };
            var combos = new RetroCombo[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                combos[i] = new RetroCombo { Items = new[] { "" }, SelectedIndex = 0 };
                AddRow(p, T.Get(keys[i]), combos[i]);
            }
            EventHandler refresh = (o, e) =>
            {
                bool selectSwap = cmbCharSwap.SelectedIndex == 1;
                for (int i = 0; i < keys.Length; i++)
                {
                    bool swapAffected = keys[i] == "b_inv" || keys[i] == "b_swap";
                    combos[i].Items = new[] { T.Get(keys[i] + (selectSwap && swapAffected ? "_btn_sel" : "_btn")) };
                }
            };
            cmbCharSwap.SelectedIndexChanged += refresh;
            refresh(null, EventArgs.Empty);
        }

        void BuildGamePage(int p)
        {
            AddPageHeader(p, T.Get("nav_game"));

            cmbSaves = new RetroCombo
            {
                Items = new[] { T.Get("s_saves_orig"), T.Get("s_saves_unlim") },
                SelectedIndex = settings.UnlimitedSaves ? 1 : 0,
            };
            AddRow(p, T.Get("s_saves"), cmbSaves);

            tglFreeSave = new RetroToggle { Checked = settings.FreeSaveMenu };
            AddRow(p, T.Get("s_freesave"), tglFreeSave);

            tglSubtitles = new RetroToggle { Checked = settings.Subtitles };
            AddRow(p, T.Get("s_subtitles"), tglSubtitles);

            tglQuickSave = new RetroToggle { Checked = settings.QuickSave };
            AddRow(p, T.Get("s_quicksave"), tglQuickSave);

            tglSkipIntro = new RetroToggle { Checked = settings.SkipIntro };
            AddRow(p, T.Get("s_skip_intro"), tglSkipIntro);

            tglNoCd = new RetroToggle { Checked = settings.NoCd };
            AddRow(p, T.Get("s_nocd"), tglNoCd);

            tglAdpcm = new RetroToggle { Checked = settings.AdpcmFix };
            AddRow(p, T.Get("s_adpcm"), tglAdpcm);

            cmbLang = new RetroCombo
            {
                Items = new[] { T.Get("s_lang_auto"), "Deutsch", "English" },
                SelectedIndex = settings.UiLanguage == "de" ? 1 : settings.UiLanguage == "en" ? 2 : 0,
            };
            AddRow(p, T.Get("s_lang"), cmbLang);
        }

        void BuildCheatsPage(int p)
        {
            AddPageHeader(p, T.Get("nav_cheats"));
            bool supported = Game.HasCheats(gameDir);

            tglCheatGod = new RetroToggle { Checked = settings.CheatGodMode };
            AddRow(p, T.Get("ch_god"), tglCheatGod);
            tglCheatPoison = new RetroToggle { Checked = settings.CheatNoPoison };
            AddRow(p, T.Get("ch_poison"), tglCheatPoison);
            tglCheatItems = new RetroToggle { Checked = settings.CheatInfiniteItems };
            AddRow(p, T.Get("ch_items"), tglCheatItems);

            var lblNote = new Label
            {
                Text = (supported ? "" : T.Get("ch_unsupported") + "\n\n") + T.Get("ch_info"),
                UseMnemonic = false,
                ForeColor = supported ? Theme.TextDim : Theme.MarsRedHi,
                BackColor = Color.Transparent,
                Font = Theme.Display(8.5f, FontStyle.Regular),
                Location = new Point(14, 58 + 3 * 40 + 12),
                Size = new Size(672, 200),
            };
            pages[p].Controls.Add(lblNote);
        }

        void BuildInfoPage(int p)
        {
            AddPageHeader(p, T.Get("nav_info"));

            var lblPatch = new Label
            {
                Text = T.Get("i_patch"),
                UseMnemonic = false,
                ForeColor = Theme.TextMain,
                BackColor = Color.Transparent,
                Font = Theme.Display(9f, FontStyle.Regular),
                Location = new Point(14, 58),
                Size = new Size(672, 24),
            };
            var lblThird = new Label
            {
                Text = T.Get("i_thirdparty"),
                ForeColor = Theme.TextDim,
                BackColor = Color.Transparent,
                Font = Theme.Display(8.5f, FontStyle.Regular),
                Location = new Point(14, 84),
                Size = new Size(672, 22),
            };
            pages[p].Controls.Add(lblPatch);
            pages[p].Controls.Add(lblThird);

            // Shift rows below info summary
            tglAutoUpdate = new RetroToggle { Checked = settings.UpdateCheck };
            var rAuto = AddRow(p, T.Get("i_upd_auto"), tglAutoUpdate);
            rAuto.Location = new Point(14, 122);

            btnUpdateAction = new RetroButton
            {
                Text = T.Get("btn_check_upd"),
                Size = new Size(150, 26),
            };
            btnUpdateAction.Click += (o, e) => OnUpdateButtonClick();
            lblUpdateStatus = new Label
            {
                Text = T.Get("i_upd_idle"),
                ForeColor = Theme.IceBlue,
                BackColor = Color.Transparent,
                Font = Theme.Mono(8.5f),
                Size = new Size(200, 26),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            var rUpd = AddRow(p, T.Get("i_upd_row"), btnUpdateAction, lblUpdateStatus);
            rUpd.Location = new Point(14, 162);

            var btnOpen = new RetroButton
            {
                Text = T.Get("btn_open_dir"),
                Size = new Size(176, 32),
                Location = new Point(14, 222),
            };
            btnOpen.Click += (o, e) =>
            {
                try { Process.Start(new ProcessStartInfo(gameDir) { UseShellExecute = true }); } catch (Exception) { }
            };
            pages[p].Controls.Add(btnOpen);

            var uninstSetup = Path.Combine(gameDir, Game.PatchDir, "MartianGothicHD_Setup.exe");
            if (File.Exists(uninstSetup))
            {
                var btnUninst = new RetroButton
                {
                    Text = T.Get("btn_uninstall"),
                    Size = new Size(190, 32),
                    Location = new Point(202, 222),
                };
                btnUninst.Click += (o, e) =>
                {
                    Process.Start(new ProcessStartInfo(uninstSetup, "/uninstall") { WorkingDirectory = gameDir, UseShellExecute = false });
                    Close();
                };
                pages[p].Controls.Add(btnUninst);
            }

            var lblMeta = new Label
            {
                Text = "v" + Version.Text + " · " + gameDir,
                ForeColor = Theme.TextDim,
                BackColor = Color.Transparent,
                Font = Theme.Mono(8f),
                Location = new Point(14, 424),
                Size = new Size(672, 22),
            };
            pages[p].Controls.Add(lblMeta);
        }

        void SelectPage(int idx, int rowFocus)
        {
            currentPage = ((idx % PageCount) + PageCount) % PageCount;
            for (int i = 0; i < PageCount; i++)
            {
                pages[i].Visible = (i == currentPage);
                navBtns[i].ActiveNav = (i == currentPage);
                navBtns[i].Invalidate();
            }
            SetFocus(rowFocus);
        }

        void SetFocus(int idx)
        {
            var rows = pageRows[currentPage];
            int total = rows.Count + 3; // rows + Close, Apply, Play
            focusIdx = ((idx % total) + total) % total;

            for (int i = 0; i < rows.Count; i++)
                rows[i].Highlighted = (i == focusIdx);

            btnClose.FocusGlow = (focusIdx == rows.Count);
            btnApply.FocusGlow = (focusIdx == rows.Count + 1);
            btnPlay.FocusGlow  = (focusIdx == rows.Count + 2);
        }

        void ReadUiIntoSettings()
        {
            settings.DisplayMode = cmbMode.SelectedIndex == 1 ? "fullscreen" : cmbMode.SelectedIndex == 2 ? "windowed" : "borderless";
            settings.AspectRatio = cmbAspect.SelectedIndex == 1 ? "stretch" : "4:3";
            settings.Scale3D = cmbScale3D.SelectedIndex + 1;
            settings.VSync = tglVsync.Checked;
            settings.Gamma = sldGamma.Value;
            if (cmbMonitor != null) settings.Monitor = cmbMonitor.SelectedIndex;

            settings.ControllerEnabled = tglController.Checked;
            settings.Deadzone = sldDeadzone.Value;
            settings.ModernPad = tglModernPad.Checked;
            settings.ModernKeyboard = tglModernKb.Checked;
            settings.HoldToAim = tglHoldAim.Checked;
            settings.AutoAim = tglAutoAim.Checked;
            settings.CharSwap = cmbCharSwap.SelectedIndex == 1 ? "select" : "lbrb";
            settings.GlyphStyle = cmbGlyphs.SelectedIndex == 1 ? "xbox" : cmbGlyphs.SelectedIndex == 2 ? "ps" : "auto";

            settings.UnlimitedSaves = cmbSaves.SelectedIndex == 1;
            settings.FreeSaveMenu = tglFreeSave.Checked;
            settings.SkipIntro = tglSkipIntro.Checked;
            settings.QuickSave = tglQuickSave.Checked;
            settings.Subtitles = tglSubtitles.Checked;
            settings.CheatGodMode = tglCheatGod.Checked;
            settings.CheatNoPoison = tglCheatPoison.Checked;
            settings.CheatInfiniteItems = tglCheatItems.Checked;
            settings.NoCd = tglNoCd.Checked;
            settings.AdpcmFix = tglAdpcm.Checked;
            settings.UiLanguage = cmbLang.SelectedIndex == 1 ? "de" : cmbLang.SelectedIndex == 2 ? "en" : "auto";
            settings.UpdateCheck = tglAutoUpdate.Checked;
        }

        void ShowStatus(string msg)
        {
            statusMessage = msg;
            statusUntil = DateTime.UtcNow.AddSeconds(4);
            footerBar.Invalidate();
        }

        void SaveAndApply()
        {
            ReadUiIntoSettings();
            settings.Save(gameDir);
            settings.Apply(gameDir);
            ShowStatus(T.Get("status_saved"));
        }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int dwProcessId);

        public void PlayNow()
        {
            try
            {
                ReadUiIntoSettings();
                settings.Save(gameDir);
                settings.Apply(gameDir);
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

        void OnPadTick(object sender, EventArgs e)
        {
            if (statusMessage != null && DateTime.UtcNow >= statusUntil)
            {
                statusMessage = null;
                footerBar.Invalidate();
            }

            var s = pads.Poll();
            if (pads.Kind != activePadKind)
            {
                activePadKind = pads.Kind;
                if (lblPadStatus != null)
                {
                    lblPadStatus.Text = activePadKind == PadKind.Xbox ? T.Get("c_xbox")
                        : activePadKind == PadKind.PlayStation ? T.Get("c_ps") : T.Get("c_none");
                    lblPadStatus.ForeColor = activePadKind == PadKind.None ? Theme.TextDim : Theme.IceBlue;
                }
                footerBar.Invalidate();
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
            if (ay != prevAxisY || ax != prevAxisX)
                nextRepeat = DateTime.UtcNow.AddMilliseconds(400);
            else if (moveY || moveX)
                nextRepeat = DateTime.UtcNow.AddMilliseconds(110);
            prevAxisY = ay;
            prevAxisX = ax;

            if ((pressed & Pads.LB) != 0) SelectPage(currentPage - 1, 0);
            if ((pressed & Pads.RB) != 0) SelectPage(currentPage + 1, 0);
            if ((pressed & Pads.Y) != 0) SaveAndApply();
            if ((pressed & Pads.Start) != 0) PlayNow();

            if (moveY) SetFocus(focusIdx + ay);
            if (moveX) AdjustFocused(ax);
            if ((pressed & Pads.A) != 0) ActivateFocused();
        }

        void AdjustFocused(int delta)
        {
            var rows = pageRows[currentPage];
            if (focusIdx >= rows.Count)
            {
                SetFocus(focusIdx + delta);
                return;
            }
            Control c;
            if (!rowCtrl.TryGetValue(rows[focusIdx], out c)) return;
            var combo = c as RetroCombo;
            if (combo != null) { combo.SelectedIndex += delta; return; }
            var toggle = c as RetroToggle;
            if (toggle != null) { toggle.Checked = !toggle.Checked; return; }
            var slider = c as RetroSlider;
            if (slider != null)
            {
                int step = Math.Max(1, (slider.Maximum - slider.Minimum) / 30);
                slider.Value += delta * step;
            }
        }

        void ActivateFocused()
        {
            var rows = pageRows[currentPage];
            if (focusIdx == rows.Count) { Close(); return; }
            if (focusIdx == rows.Count + 1) { SaveAndApply(); return; }
            if (focusIdx == rows.Count + 2) { PlayNow(); return; }
            Control c;
            if (!rowCtrl.TryGetValue(rows[focusIdx], out c)) return;
            var toggle = c as RetroToggle;
            if (toggle != null) { toggle.Checked = !toggle.Checked; return; }
            var combo = c as RetroCombo;
            if (combo != null) { combo.SelectedIndex++; return; }
            var btn = c as RetroButton;
            if (btn != null) { btn.PerformClick(); }
        }

        void PaintFooter(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, 0, footerBar.Width, 0);

            if (!string.IsNullOrEmpty(statusMessage))
            {
                TextRenderer.DrawText(g, statusMessage, Theme.Display(9f, FontStyle.Bold),
                    new Rectangle(16, 10, 480, 22), Theme.IceBlue, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
            else if (activePadKind != PadKind.None || forcePadBar)
            {
                var k = GlyphKind();
                int x = 16, y = 10;
                x += GlyphIcon.Draw(g, x, y, "lb", k) + 3;
                x += GlyphIcon.Draw(g, x, y, "rb", k) + 5;
                x += DrawBarWord(g, x, y, T.Get("pad_page") + "  ·  ");
                x += GlyphIcon.Draw(g, x, y, "a", k) + 5;
                x += DrawBarWord(g, x, y, T.Get("pad_select") + "  ·  ");
                x += GlyphIcon.Draw(g, x, y, "y", k) + 5;
                x += DrawBarWord(g, x, y, T.Get("pad_apply") + "  ·  ");
                x += GlyphIcon.Draw(g, x, y, "start", k) + 5;
                DrawBarWord(g, x, y, T.Get("pad_play"));
            }

            TextRenderer.DrawText(g, T.Get("credits"), Theme.Display(8f, FontStyle.Regular),
                new Rectangle(16, 34, 480, 18), Theme.TextDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        /// <summary>Button prompt style: forced by the "Button prompts" setting, otherwise the connected pad.</summary>
        PadKind GlyphKind()
        {
            if (cmbGlyphs != null && cmbGlyphs.SelectedIndex == 1) return PadKind.Xbox;
            if (cmbGlyphs != null && cmbGlyphs.SelectedIndex == 2) return PadKind.PlayStation;
            return activePadKind != PadKind.None ? activePadKind : PadKind.Xbox;
        }

        static int DrawBarWord(Graphics g, int x, int y, string text)
        {
            var f = Theme.Display(8.5f, FontStyle.Bold);
            var sz = TextRenderer.MeasureText(g, text, f, new Size(400, 20), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, text, f, new Rectangle(x, y, sz.Width + 4, 18), Theme.TextMain,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return sz.Width;
        }

        void MaybeAutoCheckUpdate()
        {
            if (!settings.UpdateCheck || forcePadBar) return;
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            if (settings.UpdateLast == today) return;
            settings.UpdateLast = today;
            settings.Save(gameDir);
            CheckUpdatesAsync(true);
        }

        void OnUpdateButtonClick()
        {
            if (pendingUpdate != null)
            {
                if (!Updater.CanInstall(gameDir))
                {
                    Updater.OpenPage(pendingUpdate.PageUrl);
                    return;
                }
                if (MessageBox.Show(T.Format("upd_confirm", pendingUpdate.Version), Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var info = pendingUpdate;
                btnUpdateAction.Enabled = false;
                lblUpdateStatus.Text = T.Get("i_upd_downloading");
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
                            btnUpdateAction.Enabled = true;
                            lblUpdateStatus.Text = T.Get("i_upd_err");
                            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        });
                    }
                });
                return;
            }
            CheckUpdatesAsync(false);
        }

        /// <summary>Marshals to the UI thread; silently drops the call if the launcher is already closing.</summary>
        void RunOnUi(Action a)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke(a);
            }
            catch (InvalidOperationException) { }
        }

        void CheckUpdatesAsync(bool silent)
        {
            lblUpdateStatus.Text = T.Get("i_upd_checking");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var info = Updater.Check();
                    RunOnUi(() =>
                    {
                        pendingUpdate = info;
                        if (info != null)
                        {
                            lblUpdateStatus.Text = T.Format("i_upd_avail", info.Version);
                            btnUpdateAction.Text = Updater.CanInstall(gameDir)
                                ? T.Format("btn_install_upd", info.Version)
                                : T.Get("btn_open_rel");
                            ShowStatus(T.Format("i_upd_avail", info.Version));
                        }
                        else
                        {
                            lblUpdateStatus.Text = T.Get("i_upd_latest");
                        }
                    });
                }
                catch (Exception)
                {
                    RunOnUi(() => lblUpdateStatus.Text = silent ? T.Get("i_upd_idle") : T.Get("i_upd_err"));
                }
            });
        }

        /// <summary>Renders every launcher page (client area only, no Windows title bar/frame) in controller view.</summary>
        public void Snapshot(string folder)
        {
            Directory.CreateDirectory(folder);
            forcePadBar = true;
            if (lblPadStatus != null)
            {
                lblPadStatus.Text = T.Get("c_xbox");
                lblPadStatus.ForeColor = Theme.IceBlue;
            }
            string[] names = { "start", "graphics", "controller", "bindings", "game", "cheats", "info" };
            for (int i = 0; i < PageCount; i++)
            {
                SelectPage(i, pageRows[i].Count > 1 ? 1 : 0);
                Refresh();
                Application.DoEvents();
                var bmp = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppArgb);
                DrawToBitmap(bmp, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
                // Crop out the non-client Windows border/title bar so only the 880x680 client content is saved
                var origin = PointToScreen(Point.Empty);
                int left = origin.X - Left;
                int top = origin.Y - Top;
                if (left > 0 || top > 0)
                {
                    using (var full = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
                    {
                        DrawToBitmap(full, new Rectangle(0, 0, Width, Height));
                        using (var cropped = full.Clone(new Rectangle(left, top, ClientSize.Width, ClientSize.Height), PixelFormat.Format32bppArgb))
                            cropped.Save(Path.Combine(folder, names[i] + ".png"), ImageFormat.Png);
                    }
                    bmp.Dispose();
                }
                else
                {
                    bmp.Save(Path.Combine(folder, names[i] + ".png"), ImageFormat.Png);
                    bmp.Dispose();
                }
            }
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                padTimer.Stop();
                padTimer.Dispose();
                pads.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
