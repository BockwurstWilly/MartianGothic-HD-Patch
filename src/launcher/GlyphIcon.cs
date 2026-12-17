using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MartianGothicHD
{
    /// <summary>Draws crisp Xbox / PlayStation button glyphs directly in GDI+ (no third-party artwork needed).</summary>
    static class GlyphIcon
    {
        public static int Draw(Graphics g, int x, int y, string key, PadKind kind)
        {
            bool ps = kind == PadKind.PlayStation;
            string label = key;
            Color bg = Color.FromArgb(56, 66, 80);
            Color fg = Color.White;
            bool pill = true;

            switch (key)
            {
                case "a":
                    label = ps ? "✕" : "A";
                    bg = ps ? Color.FromArgb(56, 118, 200) : Color.FromArgb(46, 160, 67);
                    pill = false;
                    break;
                case "b":
                    label = ps ? "○" : "B";
                    bg = ps ? Color.FromArgb(204, 68, 75) : Color.FromArgb(200, 50, 40);
                    pill = false;
                    break;
                case "x":
                    label = ps ? "□" : "X";
                    bg = ps ? Color.FromArgb(186, 104, 178) : Color.FromArgb(44, 120, 204);
                    pill = false;
                    break;
                case "y":
                    label = ps ? "△" : "Y";
                    bg = ps ? Color.FromArgb(52, 168, 132) : Color.FromArgb(212, 160, 23);
                    fg = ps ? Color.White : Color.FromArgb(20, 20, 20);
                    pill = false;
                    break;
                case "lb": label = ps ? "L1" : "LB"; break;
                case "rb": label = ps ? "R1" : "RB"; break;
                case "start": label = ps ? "Opt" : "Start"; break;
            }

            int h = 18;
            int w = pill ? Math.Max(24, label.Length * 7 + 10) : 18;
            var rect = new Rectangle(x, y, w, h);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(Color.FromArgb(140, 255, 255, 255), 1f))
            {
                if (!pill)
                {
                    g.FillEllipse(br, rect);
                    g.DrawEllipse(pen, rect);
                }
                else
                {
                    g.FillRectangle(br, rect);
                    g.DrawRectangle(pen, rect);
                }
            }
            using (var f = new Font("Segoe UI", 7.5f, FontStyle.Bold, GraphicsUnit.Point))
                System.Windows.Forms.TextRenderer.DrawText(g, label, f, rect, fg,
                    System.Windows.Forms.TextFormatFlags.HorizontalCenter | System.Windows.Forms.TextFormatFlags.VerticalCenter);

            return w;
        }
    }
}
