using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MartianGothicHD
{
    sealed class Banner : Panel
    {
        readonly Bitmap art;

        public Banner(string gameDir)
        {
            Height = 150;
            Dock = DockStyle.Top;
            DoubleBuffered = true;
            art = Game.LoadBannerArt(gameDir);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = ClientRectangle;

            using (var bg = new LinearGradientBrush(r, Color.FromArgb(37, 43, 52), Color.FromArgb(43, 20, 22), 15f))
                g.FillRectangle(bg, r);

            // Left diagonal hazard stripe (Red Planet Tactical signature)
            using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Theme.MarsRed, Color.FromArgb(26, 30, 36)))
                g.FillRectangle(hb, 0, 0, 8, r.Height);

            // Bottom 3px Mars-Red accent bar
            using (var line = new SolidBrush(Theme.MarsRed))
                g.FillRectangle(line, 0, r.Height - 3, r.Width, 3);

            // Title text
            TextRenderer.DrawText(g, T.Get("banner_title"), Theme.Display(18f, FontStyle.Bold),
                new Rectangle(26, 26, 510, 36), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, T.Get("banner_sub"), Theme.Display(10.5f, FontStyle.Bold),
                new Rectangle(28, 64, 300, 24), Theme.IceBlue, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, T.Get("banner_ver"), Theme.Mono(8.5f),
                new Rectangle(28, 96, 320, 22), Theme.TextDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            // Right chamfered artwork box (runtime-loaded from data\intro1.gfx)
            var artRect = new Rectangle(r.Width - 332, 12, 308, 122);
            using (var path = Theme.ChamferRect(artRect, 12))
            {
                var st = g.Save();
                g.SetClip(path);
                if (art != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(art, artRect);
                    using (var shade = new LinearGradientBrush(artRect, Color.FromArgb(40, 19, 22, 27), Color.FromArgb(140, 10, 12, 16), LinearGradientMode.Vertical))
                        g.FillRectangle(shade, artRect);
                }
                else
                {
                    using (var fb = new LinearGradientBrush(artRect, Color.FromArgb(90, 28, 22), Color.FromArgb(16, 12, 15), LinearGradientMode.Vertical))
                        g.FillRectangle(fb, artRect);
                }
                g.Restore(st);

                using (var pen = new Pen(Theme.IceBlue, 1.5f))
                    g.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && art != null) art.Dispose();
            base.Dispose(disposing);
        }
    }
}
