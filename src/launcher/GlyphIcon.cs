using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MartianGothicHD
{
    /// <summary>
    /// Draws Xbox / PlayStation button glyphs directly in GDI+ (no third-party artwork, no licence needed):
    /// round glossy face buttons, rounded pills for bumpers and Start. Returns the width used.
    /// </summary>
    static class GlyphIcon
    {
        public static int Draw(Graphics g, int x, int y, string key, PadKind kind)
        {
            bool ps = kind == PadKind.PlayStation;
            string label = key.ToUpperInvariant();
            Color bg = Color.FromArgb(93, 100, 108);
            Color fg = Color.White;
            bool round = false;

            switch (key)
            {
                case "a": round = true; label = ps ? "✕" : "A"; bg = ps ? Color.FromArgb(43, 47, 54) : Color.FromArgb(79, 176, 43); fg = ps ? Color.FromArgb(124, 178, 232) : Color.White; break;
                case "b": round = true; label = ps ? "○" : "B"; bg = ps ? Color.FromArgb(43, 47, 54) : Color.FromArgb(216, 49, 42); fg = ps ? Color.FromArgb(255, 102, 102) : Color.White; break;
                case "x": round = true; label = ps ? "□" : "X"; bg = ps ? Color.FromArgb(43, 47, 54) : Color.FromArgb(42, 111, 216); fg = ps ? Color.FromArgb(214, 145, 207) : Color.White; break;
                case "y": round = true; label = ps ? "△" : "Y"; bg = ps ? Color.FromArgb(43, 47, 54) : Color.FromArgb(232, 180, 23); fg = ps ? Color.FromArgb(64, 226, 160) : Color.White; break;
                case "lb": label = ps ? "L1" : "LB"; break;
                case "rb": label = ps ? "R1" : "RB"; break;
                case "start": label = ps ? "OPTIONS" : "START"; break;
            }

            const int h = 20;
            var font = Theme.Display(round ? 8.25f : 7.25f, FontStyle.Bold);
            int w = round ? h : (int)Math.Ceiling(g.MeasureString(label, font).Width) + 8;
            w = Math.Max(w, round ? h : 28);
            var rect = new RectangleF(x, y, w, h);

            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            {
                if (round) path.AddEllipse(rect);
                else
                {
                    float d = h - 2;
                    path.AddArc(rect.Left, rect.Top, d, h, 90, 180);
                    path.AddArc(rect.Right - d, rect.Top, d, h, 270, 180);
                    path.CloseFigure();
                }
                // drop shadow, body, lower shade, upper gloss, rim
                using (var sh = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                {
                    var st = g.Save();
                    g.TranslateTransform(0, 1);
                    g.FillPath(sh, path);
                    g.Restore(st);
                }
                using (var body = new LinearGradientBrush(new PointF(0, rect.Top), new PointF(0, rect.Bottom), Light(bg, 0.18f), Dark(bg, 0.28f)))
                    g.FillPath(body, path);
                var gloss = new RectangleF(rect.Left + 3, rect.Top + 1.5f, rect.Width - 6, rect.Height * 0.45f);
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(gloss);
                    using (var gb = new LinearGradientBrush(new PointF(0, gloss.Top), new PointF(0, gloss.Bottom + 1), Color.FromArgb(140, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                        g.FillPath(gb, gp);
                }
                using (var rim = new Pen(Color.FromArgb(90, 0, 0, 0), 1f)) g.DrawPath(rim, path);
            }
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                var tr = new RectangleF(rect.X, rect.Y + 0.5f, rect.Width, rect.Height);
                using (var shade = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                    g.DrawString(label, font, shade, new RectangleF(tr.X, tr.Y + 1, tr.Width, tr.Height), fmt);
                using (var b = new SolidBrush(fg)) g.DrawString(label, font, b, tr, fmt);
            }
            g.SmoothingMode = oldMode;
            return w;
        }

        static Color Light(Color c, float f) { return Color.FromArgb(c.A, c.R + (int)((255 - c.R) * f), c.G + (int)((255 - c.G) * f), c.B + (int)((255 - c.B) * f)); }
        static Color Dark(Color c, float f) { return Color.FromArgb(c.A, (int)(c.R * (1 - f)), (int)(c.G * (1 - f)), (int)(c.B * (1 - f))); }
    }
}
