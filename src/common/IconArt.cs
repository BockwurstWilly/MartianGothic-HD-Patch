using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace MartianGothicHD
{
    /// <summary>
    /// The HD icon, laid out like the game's CD artwork: "MARTIAN GOTHIC" in light classical capitals over a thin rule
    /// and a widely spaced "UNIFICATION", a small superscript "HD", and the Mars below, cut by the bottom edge.
    /// The setup builds it at install time from the player's own game (data\intro1.gfx, the same Mars photo as the
    /// CD artwork, 640 × 480), so no game artwork is part of this project. The lettering is drawn here.
    /// Below <see cref="TextFrom"/> px the icon shows the planet alone (lettering would only be noise there).
    /// </summary>
    static class IconArt
    {
        public const int TextFrom = 96;
        public const string IconFile = "mg-hd.ico";
        const string LogoFont = "Palatino Linotype";
        static readonly int[] Sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };

        // planet in intro1.gfx (640 × 480): centre and radius in pixels
        const float PlanetX = 328f, PlanetY = 297f, PlanetR = 236f;

        /// <summary>Writes _HDPatch\mg-hd.ico from the game's intro picture. False if the picture is missing.</summary>
        public static bool CreateFromGame(string gameDir, string icoPath)
        {
            if (!File.Exists(Path.Combine(gameDir, @"data\intro1.gfx"))) return false;
            using (var intro = Game.LoadBannerArt(gameDir))
            {
                if (intro == null || intro.Width != 640 || intro.Height != 480) return false;
                const int n = 768;
                using (var logo = Compose(intro, n, true))
                using (var planet = Compose(intro, n, false))
                {
                    var frames = new Bitmap[Sizes.Length];
                    try
                    {
                        for (int i = 0; i < Sizes.Length; i++)
                            frames[i] = Scale(Sizes[i] >= TextFrom ? logo : planet, Sizes[i]);
                        Directory.CreateDirectory(Path.GetDirectoryName(icoPath));
                        WriteIco(icoPath, frames);
                    }
                    finally
                    {
                        foreach (var f in frames) if (f != null) f.Dispose();
                    }
                }
            }
            return true;
        }

        /// <summary>Square n × n picture: with text like the CD artwork, without text the whole planet centred.</summary>
        public static Bitmap Compose(Bitmap intro, int n, bool withText)
        {
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Black);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // planet: with text it fills the width and is cut by the bottom edge (top at ~24 %), alone it is centred
                float diameter = withText ? n * 0.96f : n * 0.98f;
                float s = diameter / (2 * PlanetR);
                float top = withText ? n * 0.235f : (n - diameter) / 2f;
                float ox = n / 2f - PlanetX * s, oy = top - (PlanetY - PlanetR) * s;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(intro, new Rectangle((int)Math.Round(ox), (int)Math.Round(oy), (int)Math.Round(640 * s), (int)Math.Round(480 * s)),
                        0, 0, 640, 480, GraphicsUnit.Pixel, ia);
                }
                if (withText) DrawLogo(g, n);
            }
            return bmp;
        }

        /// <summary>The lettering over the top of an n × n square.</summary>
        public static void DrawLogo(Graphics g, int n)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            FontFamily fam;
            try { fam = new FontFamily(LogoFont); }
            catch (ArgumentException) { fam = new FontFamily(System.Drawing.Text.GenericFontFamilies.Serif); }
            using (fam)
            using (var title = Line(fam, "MARTIAN GOTHIC", 100f, 4f, false))
            using (var hd = Line(fam, "HD", 100f, 2f, true))
            {
                float margin = n * 0.03f, usable = n - 2 * margin;
                var bt = title.GetBounds(); var bh = hd.GetBounds();
                float hdScale = 0.42f, hdGap = 0.06f * bt.Height;
                float k = usable / (bt.Width + hdGap + bh.Width * hdScale);
                Fit(title, k, margin - bt.X * k, n * 0.045f - bt.Y * k);
                bt = title.GetBounds();
                Fit(hd, k * hdScale, 0, 0);
                bh = hd.GetBounds();
                Fit(hd, 1, bt.Right + hdGap * k - bh.X, bt.Top - bh.Y - bt.Height * 0.02f);

                float ruleY = bt.Bottom + bt.Height * 0.20f, ruleH = Math.Max(1.5f, bt.Height * 0.05f);
                using (var sub = Spread(fam, "UNIFICATION", bt.Height * 0.42f, margin + usable * 0.01f, usable * 0.98f, ruleY + ruleH + bt.Height * 0.20f))
                using (var rule = new GraphicsPath())
                {
                    rule.AddRectangle(new RectangleF(margin, ruleY, usable, ruleH));
                    foreach (var p in new[] { title, sub, hd, rule }) Shadow(g, p, n);
                    Shine(g, rule); Shine(g, title); Shine(g, sub);
                    ShineHd(g, hd);
                }
            }
        }

        static GraphicsPath Line(FontFamily fam, string text, float em, float tracking, bool bold)
        {
            var path = new GraphicsPath();
            float x = 0;
            using (var fmt = StringFormat.GenericTypographic)
                foreach (char ch in text)
                {
                    if (ch == ' ') { x += em * 0.30f; continue; }
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddString(ch.ToString(), fam, (int)(bold ? FontStyle.Bold : FontStyle.Regular), em, new PointF(0, 0), fmt);
                        var b = gp.GetBounds();
                        using (var m = new Matrix(1, 0, 0, 1, x - b.X, 0)) gp.Transform(m);
                        path.AddPath(gp, false);
                        x += b.Width + tracking;
                    }
                }
            return path;
        }

        static GraphicsPath Spread(FontFamily fam, string text, float capHeight, float x0, float width, float top)
        {
            var path = new GraphicsPath();
            var glyphs = new GraphicsPath[text.Length];
            float sumW = 0, cap = 0;
            using (var fmt = StringFormat.GenericTypographic)
                for (int i = 0; i < text.Length; i++)
                {
                    glyphs[i] = new GraphicsPath();
                    glyphs[i].AddString(text[i].ToString(), fam, (int)FontStyle.Regular, 100f, new PointF(0, 0), fmt);
                    cap = Math.Max(cap, glyphs[i].GetBounds().Height);
                }
            float k = capHeight / cap;
            for (int i = 0; i < text.Length; i++) { Fit(glyphs[i], k, 0, 0); sumW += glyphs[i].GetBounds().Width; }
            float gap = (width - sumW) / (text.Length - 1), x = x0;
            for (int i = 0; i < text.Length; i++)
            {
                var b = glyphs[i].GetBounds();
                Fit(glyphs[i], 1, x - b.X, top - b.Y);
                path.AddPath(glyphs[i], false);
                x += b.Width + gap;
                glyphs[i].Dispose();
            }
            return path;
        }

        static void Fit(GraphicsPath p, float k, float dx, float dy)
        {
            using (var m = new Matrix(k, 0, 0, k, dx, dy)) p.Transform(m);
        }

        static void Shadow(Graphics g, GraphicsPath p, int n)
        {
            using (var sp = (GraphicsPath)p.Clone())
            {
                using (var m = new Matrix(1, 0, 0, 1, n * 0.004f, n * 0.006f)) sp.Transform(m);
                for (int i = 5; i >= 1; i--)
                    using (var pen = new Pen(Color.FromArgb(34, 0, 0, 0), n * 0.007f * i) { LineJoin = LineJoin.Round })
                        g.DrawPath(pen, sp);
                using (var br = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillPath(br, sp);
            }
        }

        static void Shine(Graphics g, GraphicsPath p)
        {
            var r = p.GetBounds();
            using (var br = new LinearGradientBrush(new PointF(0, r.Top - 1), new PointF(0, r.Bottom + 1), Color.White, Color.White))
            {
                br.InterpolationColors = new ColorBlend
                {
                    Positions = new[] { 0f, 0.45f, 0.55f, 1f },
                    Colors = new[] { Color.FromArgb(255, 252, 246), Color.FromArgb(255, 255, 255), Color.FromArgb(224, 226, 232), Color.FromArgb(244, 244, 248) },
                };
                g.FillPath(br, p);
            }
        }

        static void ShineHd(Graphics g, GraphicsPath p)
        {
            var r = p.GetBounds();
            using (var br = new LinearGradientBrush(new PointF(0, r.Top - 1), new PointF(0, r.Bottom + 1), Color.FromArgb(232, 248, 255), Color.FromArgb(120, 200, 236)))
                g.FillPath(br, p);
        }

        public static Bitmap Scale(Bitmap src, int size)
        {
            var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return dst;
        }

        /// <summary>ICO with 32-bit BMP entries, 256 px as PNG (as Windows expects).</summary>
        public static void WriteIco(string path, Bitmap[] imgs)
        {
            var blobs = new byte[imgs.Length][];
            for (int i = 0; i < imgs.Length; i++)
                blobs[i] = imgs[i].Width >= 256 ? Png(imgs[i]) : Dib(imgs[i]);
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, true))
                {
                    w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)imgs.Length);
                    int off = 6 + 16 * imgs.Length;
                    for (int i = 0; i < imgs.Length; i++)
                    {
                        int s = imgs[i].Width;
                        w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                        w.Write((byte)0); w.Write((byte)0);
                        w.Write((ushort)1); w.Write((ushort)32);
                        w.Write(blobs[i].Length); w.Write(off);
                        off += blobs[i].Length;
                    }
                    foreach (var b in blobs) w.Write(b);
                }
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        static byte[] Png(Bitmap b) { using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); } }

        static byte[] Dib(Bitmap b)
        {
            int s = b.Width;
            int maskRow = ((s + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(0); w.Write(s * s * 4 + maskRow * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = s - 1; y >= 0; y--)
                    for (int x = 0; x < s; x++)
                    {
                        var c = b.GetPixel(x, y);
                        w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                    }
                for (int y = s - 1; y >= 0; y--)
                {
                    var row = new byte[maskRow];
                    for (int x = 0; x < s; x++)
                        if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                    w.Write(row);
                }
                return ms.ToArray();
            }
        }
    }
}
