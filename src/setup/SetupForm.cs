using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MartianGothicHD
{
    sealed class SetupForm : Form
    {
        readonly TextBox txtDir = new TextBox();
        readonly RetroToggle tglDesktop = new RetroToggle { Checked = true };
        readonly RetroToggle tglStartMenu = new RetroToggle { Checked = true };
        readonly TextBox txtLog = new TextBox();
        readonly RetroButton btnInstall = new RetroButton { Primary = true };
        readonly RetroButton btnUninstall = new RetroButton();

        public SetupForm(string initialDir)
        {
            Text = T.Get("su_title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(640, 440);
            BackColor = Theme.BgMain;
            ForeColor = Theme.TextMain;

            var hdr = new Label
            {
                Text = "MARTIAN GOTHIC: UNIFICATION – HD PATCH v" + Version.Text,
                ForeColor = Theme.IceBlue,
                Font = Theme.Display(12f, FontStyle.Bold),
                Location = new Point(20, 16),
                Size = new Size(600, 28),
            };
            var rule = new Panel { BackColor = Theme.MarsRed, Location = new Point(20, 48), Size = new Size(600, 2) };

            var lblDir = new Label
            {
                Text = T.Get("su_dir"),
                ForeColor = Theme.TextMain,
                Font = Theme.Display(9.5f, FontStyle.Regular),
                Location = new Point(20, 66),
                Size = new Size(120, 26),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            txtDir.Text = initialDir ?? "";
            txtDir.BackColor = Theme.BgControl;
            txtDir.ForeColor = Theme.IceBlue;
            txtDir.BorderStyle = BorderStyle.FixedSingle;
            txtDir.Font = Theme.Mono(9f);
            txtDir.Location = new Point(140, 68);
            txtDir.Size = new Size(364, 24);
            txtDir.TextChanged += (o, e) => RefreshButtons();

            var btnBrowse = new RetroButton
            {
                Text = T.Get("su_browse"),
                Location = new Point(512, 65),
                Size = new Size(108, 28),
            };
            btnBrowse.Click += (o, e) =>
            {
                using (var dlg = new FolderBrowserDialog { SelectedPath = txtDir.Text })
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        txtDir.Text = dlg.SelectedPath;
            };

            var lblDesk = new Label { Text = T.Get("su_desktop"), ForeColor = Theme.TextMain, Font = Theme.Display(9.5f, FontStyle.Regular), Location = new Point(20, 108), Size = new Size(200, 24), TextAlign = ContentAlignment.MiddleLeft };
            tglDesktop.Location = new Point(230, 108);

            var lblStart = new Label { Text = T.Get("su_startmenu"), ForeColor = Theme.TextMain, Font = Theme.Display(9.5f, FontStyle.Regular), Location = new Point(20, 142), Size = new Size(200, 24), TextAlign = ContentAlignment.MiddleLeft };
            tglStartMenu.Location = new Point(230, 142);

            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Theme.BgControl;
            txtLog.ForeColor = Theme.TextDim;
            txtLog.BorderStyle = BorderStyle.FixedSingle;
            txtLog.Font = Theme.Mono(8.5f);
            txtLog.Location = new Point(20, 182);
            txtLog.Size = new Size(600, 184);

            var lblCredits = new Label
            {
                Text = T.Get("credits"),
                ForeColor = Theme.TextDim,
                Font = Theme.Display(8f, FontStyle.Regular),
                Location = new Point(20, 392),
                Size = new Size(260, 20),
            };

            btnUninstall.Text = T.Get("su_uninstall");
            btnUninstall.Location = new Point(356, 384);
            btnUninstall.Size = new Size(124, 34);
            btnUninstall.Click += (o, e) => RunUninstall();

            btnInstall.Text = T.Get("su_install");
            btnInstall.Location = new Point(488, 384);
            btnInstall.Size = new Size(132, 34);
            btnInstall.Click += (o, e) => RunInstall();

            Controls.AddRange(new Control[] { hdr, rule, lblDir, txtDir, btnBrowse, lblDesk, tglDesktop, lblStart, tglStartMenu, txtLog, lblCredits, btnUninstall, btnInstall });
            RefreshButtons();
            Theme.ScaleToDpi(this);
            // do not start with the folder field focused (whole path selected and scrolled to its end)
            Shown += (o, e) => { ActiveControl = null; txtDir.Select(0, 0); };
        }

        /// <summary>For the /snapshot= test switch: client area only, at the current DPI.</summary>
        public void SaveSnapshot(string file)
        {
            Refresh();
            Application.DoEvents();
            using (var full = new Bitmap(Width, Height))
            {
                DrawToBitmap(full, new Rectangle(0, 0, Width, Height));
                var origin = PointToScreen(Point.Empty);
                using (var client = full.Clone(new Rectangle(origin.X - Left, origin.Y - Top, ClientSize.Width, ClientSize.Height), full.PixelFormat))
                    client.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        void RefreshButtons()
        {
            bool inst = Installer.IsInstalled(txtDir.Text.Trim());
            btnInstall.Text = inst ? T.Get("su_update") : T.Get("su_install");
            btnUninstall.Visible = inst;
        }

        void AppendLog(string line)
        {
            txtLog.AppendText(line + "\r\n");
        }

        void RunInstall()
        {
            txtLog.Clear();
            try
            {
                var inst = new Installer(AppendLog);
                inst.Install(txtDir.Text.Trim(), new InstallOptions
                {
                    DesktopShortcut = tglDesktop.Checked,
                    StartMenuShortcut = tglStartMenu.Checked,
                });
                RefreshButtons();
                MessageBox.Show(this, T.Get("su_success"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog("!! " + ex.Message);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void RunUninstall()
        {
            if (MessageBox.Show(this, T.Get("su_uninstall_confirm"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            txtLog.Clear();
            try
            {
                new Installer(AppendLog).Uninstall(txtDir.Text.Trim());
                RefreshButtons();
                MessageBox.Show(this, T.Get("su_removed"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppendLog("!! " + ex.Message);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
