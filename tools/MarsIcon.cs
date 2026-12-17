// Draws the HD launcher icon after the game's own icon and CD artwork: "MARTIAN GOTHIC" in light classical capitals
// over a thin rule and a widely spaced "UNIFICATION", a Mars with a canyon band below, plus a small superscript "HD".
// Everything is drawn here (procedural planet, system font), no game artwork is used.
// Small sizes (below TextFrom) show the planet alone, as lettering would only be noise there.
// Output: PNG previews and a multi-size .ico (32-bit BMP entries, 256 px as PNG).
// Build: csc /r:System.Drawing.dll tools\MarsIcon.cs   Run: MarsIcon.exe <outDir>
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MarsIcon
{
    const int N = 1024, SS = 3, TextFrom = 96;
    const string LogoFont = "Palatino Linotype";

    static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : ".";
        Directory.CreateDirectory(outDir);
        using (var planet = Render(0.50, 0.50, 0.46))        // planet alone, centred
        using (var lowPlanet = Render(0.50, 0.655, 0.455))   // big planet under the lettering, cut by the bottom edge like the CD artwork
        using (var logo = WithLogo(lowPlanet))
        {
            planet.Save(Path.Combine(outDir, "planet-1024.png"), ImageFormat.Png);
            logo.Save(Path.Combine(outDir, "logo-1024.png"), ImageFormat.Png);
            int[] sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };
            var bmps = new Bitmap[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                bmps[i] = Scale(sizes[i] >= TextFrom ? logo : planet, sizes[i]);
                bmps[i].Save(Path.Combine(outDir, "icon-" + sizes[i] + ".png"), ImageFormat.Png);
            }
            WriteIco(Path.Combine(outDir, "mg-hd.ico"), bmps);
            foreach (var b in bmps) b.Dispose();
        }
        return 0;
    }

    // ------------------------------------------------------------------ planet

    static Bitmap Render(double cxF, double cyF, double rF)
    {
        var bmp = new Bitmap(N, N, PixelFormat.Format32bppArgb);
        var data = new byte[N * N * 4];
        double cx = N * cxF, cy = N * cyF, R = N * rF;
        var L = Norm(-0.32, -0.82, 0.50);          // light from the top (slightly left), like the original
        for (int py = 0; py < N; py++)
            for (int px = 0; px < N; px++)
            {
                double r = 0, g = 0, b = 0, a = 0;
                for (int sy = 0; sy < SS; sy++)
                    for (int sx = 0; sx < SS; sx++)
                    {
                        double x = (px + (sx + 0.5) / SS - cx) / R, y = (py + (sy + 0.5) / SS - cy) / R;
                        double d2 = x * x + y * y;
                        if (d2 > 1.0)
                        {
                            double d = Math.Sqrt(d2);
                            if (d < 1.06)
                            {
                                double lit = Math.Max(0, -(x * L[0] + y * L[1]) / d);
                                double h = Math.Pow(1 - (d - 1) / 0.06, 2.6) * (0.05 + 0.95 * lit) * 0.30;
                                r += 230 * h; g += 110 * h; b += 60 * h; a += h;
                            }
                            continue;
                        }
                        var c = Shade(x, y, Math.Sqrt(1 - d2), L);
                        r += c[0]; g += c[1]; b += c[2]; a += 1;
                    }
                double A = a / (SS * SS);
                if (A <= 0) continue;
                int o = (py * N + px) * 4;
                data[o + 0] = Clamp(b / a);
                data[o + 1] = Clamp(g / a);
                data[o + 2] = Clamp(r / a);
                data[o + 3] = Clamp(255 * Math.Min(1, A));
            }
        var bd = bmp.LockBits(new Rectangle(0, 0, N, N), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(data, 0, bd.Scan0, data.Length);
        bmp.UnlockBits(bd);
        return bmp;
    }

    static double[] Shade(double x, double y, double z, double[] L)
    {
        double ang = 0.55, ca = Math.Cos(ang), sa = Math.Sin(ang);
        double qx = x * ca - z * sa, qz = x * sa + z * ca, qy = y;
        double tilt = 0.25, ct = Math.Cos(tilt), st = Math.Sin(tilt);
        double ry = qy * ct - qz * st, rz = qy * st + qz * ct;

        double big = Fbm(qx * 1.6 + 3.1, ry * 1.6 + 1.7, rz * 1.6 + 5.3, 5);
        double fine = Fbm(qx * 6.0 + 11, ry * 6.0 + 7, rz * 6.0 + 2, 4);
        double dark = Smooth(0.52, 0.66, big + 0.10 * fine);
        double light = Smooth(0.42, 0.30, big) * 0.8;
        double[] baseC = { 196, 92, 46 }, lightC = { 236, 152, 92 }, darkC = { 96, 38, 24 };
        var col = new double[3];
        for (int i = 0; i < 3; i++)
        {
            col[i] = baseC[i] + (lightC[i] - baseC[i]) * light;
            col[i] = col[i] + (darkC[i] - col[i]) * dark;
            col[i] *= 0.86 + 0.28 * fine;
        }

        // canyon band across the middle (like the Valles Marineris in the original picture), on the visible face
        double wob = 0.06 * (Fbm(x * 3 + 21, 0.5, 4.2, 3) - 0.5) + 0.04 * Math.Sin(x * 5.0);
        double band = y - (0.18 + 0.10 * x + wob);
        double width = 0.060 * (1 - Math.Abs(x) * 0.55) * (0.6 + 0.8 * Fbm(x * 9 + 3, y * 9, 1.3, 3));
        double fadeX = Smooth(0.95, 0.55, Math.Abs(x));
        double canyon = Math.Exp(-Math.Pow(band / Math.Max(0.008, width), 2)) * fadeX;
        double rimLit = Math.Exp(-Math.Pow((band + width * 1.6) / Math.Max(0.008, width * 0.8), 2)) * 0.25 * fadeX;
        double scar = Smooth(0.55, 0.75, Fbm(x * 7 + 5, (y - 0.18) * 14, 2.7, 4)) * Math.Exp(-Math.Pow(band / 0.16, 2)) * fadeX * 0.35;   // broken side valleys
        for (int i = 0; i < 3; i++) col[i] = col[i] * (1 - 0.70 * canyon - scar) * (1 + rimLit);

        double cap = Smooth(-0.93, -0.985, y) * (0.55 + 0.25 * fine);
        for (int i = 0; i < 3; i++) col[i] += (new[] { 250.0, 236, 222 }[i] - col[i]) * cap;

        double ndl = x * L[0] + y * L[1] + z * L[2];
        double diff = Smooth(-0.18, 0.55, ndl);
        double limb = 0.55 + 0.45 * Math.Pow(z, 0.45);
        double amb = 0.05;
        var o = new double[3];
        double[] night = { 70, 18, 10 };
        for (int i = 0; i < 3; i++)
            o[i] = col[i] * (amb + (1 - amb) * diff) * limb + night[i] * 0.10 * (1 - diff);
        double sheen = Math.Pow(Math.Max(0, ndl), 6) * 0.10;
        o[0] += 255 * sheen; o[1] += 170 * sheen; o[2] += 110 * sheen;
        return o;
    }

    // ------------------------------------------------------------------ lettering

    static Bitmap WithLogo(Bitmap planet)
    {
        var bmp = new Bitmap(N, N, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImageUnscaled(planet, 0, 0);
            using (var fam = new FontFamily(LogoFont))
            {
                float margin = N * 0.035f, usable = N - 2 * margin;
                // "MARTIAN GOTHIC" plus superscript HD fill the width like the original title line
                using (var title = Line(fam, "MARTIAN GOTHIC", 100f, 4f, false))
                using (var hd = Line(fam, "HD", 100f, 2f, true))
                {
                    var bt = title.GetBounds(); var bh = hd.GetBounds();
                    float hdScale = 0.42f, hdGap = 0.06f * bt.Height;
                    float total = bt.Width + hdGap + bh.Width * hdScale;
                    float k = usable / total;
                    Fit(title, k, margin - bt.X * k, N * 0.045f - bt.Y * k);
                    bt = title.GetBounds();
                    Fit(hd, k * hdScale, 0, 0);
                    bh = hd.GetBounds();
                    Fit(hd, 1, bt.Right + hdGap * k - bh.X, bt.Top - bh.Y - bt.Height * 0.02f);

                    // thin rule under the title, full width
                    float ruleY = bt.Bottom + bt.Height * 0.20f, ruleH = Math.Max(2f, bt.Height * 0.05f);
                    var rule = new RectangleF(margin, ruleY, usable, ruleH);

                    // "UNIFICATION", small capitals spread across the rule
                    using (var sub = Spread(fam, "UNIFICATION", bt.Height * 0.42f, margin + usable * 0.01f, usable * 0.98f, ruleY + ruleH + bt.Height * 0.20f))
                    using (var rp = new GraphicsPath())
                    {
                        rp.AddRectangle(rule);
                        Shadow(g, title); Shadow(g, sub); Shadow(g, hd); Shadow(g, rp);
                        Shine(g, rp); Shine(g, title); Shine(g, sub);
                        ShineHd(g, hd);
                    }
                }
            }
        }
        return bmp;
    }

    /// <summary>A text line at a nominal em size; the caller scales it with Fit.</summary>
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

    /// <summary>Letters evenly spread from x0 over width (like the widely spaced subtitle).</summary>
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

    static void Shadow(Graphics g, GraphicsPath p)
    {
        // soft dark drop shadow (as on the game's own title cards) so the white letters also stand on the planet
        using (var sp = (GraphicsPath)p.Clone())
        {
            using (var m = new Matrix(1, 0, 0, 1, N * 0.004f, N * 0.006f)) sp.Transform(m);
            for (int i = 5; i >= 1; i--)
                using (var pen = new Pen(Color.FromArgb(34, 0, 0, 0), N * 0.007f * i) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, sp);
            using (var br = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillPath(br, sp);
        }
    }

    static void Shine(Graphics g, GraphicsPath p)
    {
        // white like the original, with a faint polished gradient (warm glint at the top, silver at the bottom)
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

    // ------------------------------------------------------------------ noise

    static double Fbm(double x, double y, double z, int oct)
    {
        double s = 0, amp = 0.5, f = 1, norm = 0;
        for (int i = 0; i < oct; i++)
        {
            s += amp * Noise(x * f, y * f, z * f);
            norm += amp;
            amp *= 0.5; f *= 2.03;
        }
        return s / norm;
    }

    static double Noise(double x, double y, double z)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
        double xf = x - xi, yf = y - yi, zf = z - zi;
        double u = Fade(xf), v = Fade(yf), w = Fade(zf);
        double r = 0;
        for (int dz = 0; dz < 2; dz++)
            for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                {
                    double wgt = (dx == 1 ? u : 1 - u) * (dy == 1 ? v : 1 - v) * (dz == 1 ? w : 1 - w);
                    r += wgt * Hash(xi + dx, yi + dy, zi + dz);
                }
        return r;
    }

    static double Hash(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0xFFFFFF;
        }
    }

    static double Fade(double t) { return t * t * t * (t * (t * 6 - 15) + 10); }
    static double Smooth(double e0, double e1, double v) { double t = Math.Max(0, Math.Min(1, (v - e0) / (e1 - e0))); return t * t * (3 - 2 * t); }
    static double[] Norm(double x, double y, double z) { double l = Math.Sqrt(x * x + y * y + z * z); return new[] { x / l, y / l, z / l }; }
    static byte Clamp(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }

    // ------------------------------------------------------------------ output

    static Bitmap Scale(Bitmap src, int size)
    {
        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
        }
        return dst;
    }

    static void WriteIco(string path, Bitmap[] imgs)
    {
        var blobs = new byte[imgs.Length][];
        for (int i = 0; i < imgs.Length; i++)
            blobs[i] = imgs[i].Width >= 256 ? Png(imgs[i]) : Dib(imgs[i]);
        using (var fs = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(fs))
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
