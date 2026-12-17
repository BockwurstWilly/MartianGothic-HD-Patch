// Draws the HD launcher icon: a procedural Mars in the style of the game's own icon (lit from the top left, dark
// lower half), at 1024 px with 3x3 supersampling, and writes PNG previews plus a multi-size .ico
// (16/24/32/48/64 as 32-bit BMP, 256 as PNG).
// Build: csc /r:System.Drawing.dll tools\MarsIcon.cs   Run: MarsIcon.exe <outDir>
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MarsIcon
{
    const int N = 1024, SS = 3, TextFrom = 48;

    static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : ".";
        Directory.CreateDirectory(outDir);
        using (var big = Render())
        using (var logo = WithLogo(big))
        {
            big.Save(Path.Combine(outDir, "mars-1024.png"), ImageFormat.Png);
            logo.Save(Path.Combine(outDir, "logo-1024.png"), ImageFormat.Png);
            // small sizes: the planet alone (lettering would only be noise); from 48 px on: planet with lettering
            int[] sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };
            var bmps = new Bitmap[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                bmps[i] = Scale(sizes[i] >= TextFrom ? logo : big, sizes[i]);
                bmps[i].Save(Path.Combine(outDir, "icon-" + sizes[i] + ".png"), ImageFormat.Png);
            }
            WriteIco(Path.Combine(outDir, "mg-hd.ico"), bmps);
            foreach (var b in bmps) b.Dispose();
        }
        return 0;
    }

    // ------------------------------------------------------------------ rendering

    static Bitmap Render()
    {
        var bmp = new Bitmap(N, N, PixelFormat.Format32bppArgb);
        var data = new byte[N * N * 4];
        double cx = N / 2.0, cy = N / 2.0, R = N * 0.46;
        var L = Norm(-0.32, -0.82, 0.50);          // light from the top (slightly left), like the original icon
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
                            // thin dusty atmosphere halo on the lit side
                            double d = Math.Sqrt(d2);
                            if (d < 1.06)
                            {
                                double lit = Math.Max(0, -(x * L[0] + y * L[1]) / d);
                                double h = Math.Pow(1 - (d - 1) / 0.06, 2.6) * (0.05 + 0.95 * lit) * 0.30;
                                r += 230 * h; g += 110 * h; b += 60 * h; a += h;
                            }
                            continue;
                        }
                        double z = Math.Sqrt(1 - d2);
                        var c = Shade(x, y, z, L);
                        r += c[0]; g += c[1]; b += c[2]; a += 1;
                    }
                int n = SS * SS;
                double A = a / n;
                int o = (py * N + px) * 4;
                if (A <= 0) continue;
                // colours were summed with weight 1 per covered sample (halo with its own weight): average by coverage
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
        // rotate the globe a little so the dark regions sit like on the original (big dark band lower right)
        double ang = 0.55, ca = Math.Cos(ang), sa = Math.Sin(ang);
        double qx = x * ca - z * sa, qz = x * sa + z * ca, qy = y;
        double tilt = 0.25, ct = Math.Cos(tilt), st = Math.Sin(tilt);
        double ry = qy * ct - qz * st, rz = qy * st + qz * ct;

        // surface albedo: ochre base, light deserts, dark maria, fine dust detail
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

        // small polar cap at the top
        double cap = Smooth(-0.93, -0.985, y) * (0.55 + 0.25 * fine);
        for (int i = 0; i < 3; i++) col[i] += (new[] { 250.0, 236, 222 }[i] - col[i]) * cap;

        // lighting: soft terminator, limb darkening, warm ambient on the night side
        double ndl = x * L[0] + y * L[1] + z * L[2];
        double diff = Smooth(-0.18, 0.55, ndl);
        double limb = 0.55 + 0.45 * Math.Pow(z, 0.45);
        double amb = 0.05;
        var o = new double[3];
        double[] night = { 70, 18, 10 };
        for (int i = 0; i < 3; i++)
            o[i] = col[i] * (amb + (1 - amb) * diff) * limb + night[i] * 0.10 * (1 - diff);
        // slight warm specular-ish sheen near the lit limb
        double sheen = Math.Pow(Math.Max(0, ndl), 6) * 0.10;
        o[0] += 255 * sheen; o[1] += 170 * sheen; o[2] += 110 * sheen;
        return o;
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

    // ------------------------------------------------------------------ lettering

    /// <summary>
    /// "MARTIAN / GOTHIC" across the lower half of the planet like the original icon's logo band, in the launcher's
    /// style (Trebuchet, letter-spaced, light with a red glow), plus a small superscript "HD" in the launcher's blue.
    /// </summary>
    static Bitmap WithLogo(Bitmap planet)
    {
        var bmp = new Bitmap(planet);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var fam = new FontFamily("Trebuchet MS");
            float em1 = N * 0.170f, em2 = N * 0.170f, emHd = N * 0.105f;
            using (var p1 = Line(fam, "MARTIAN", em1, N * 0.020f))
            using (var p2 = Line(fam, "GOTHIC", em2, N * 0.020f))
            using (var ph = Line(fam, "HD", emHd, N * 0.004f))
            {
                var b1 = p1.GetBounds(); var b2 = p2.GetBounds(); var bh = ph.GetBounds();
                float gap = N * 0.030f, hdGap = N * 0.018f;
                float y1 = N * 0.505f;
                float y2 = y1 + b1.Height + gap;
                float w2 = b2.Width + hdGap + bh.Width;
                Place(p1, (N - b1.Width) / 2f - b1.X, y1 - b1.Y);
                Place(p2, (N - w2) / 2f - b2.X, y2 - b2.Y);
                b2 = p2.GetBounds();
                Place(ph, b2.Right + hdGap - bh.X, b2.Y - bh.Height * 0.30f - bh.Y);

                foreach (var path in new[] { p1, p2 }) DrawLetters(g, path, Color.FromArgb(255, 255, 250, 244), Color.FromArgb(255, 255, 196, 170), Color.FromArgb(255, 120, 20, 12));
                DrawLetters(g, ph, Color.FromArgb(255, 226, 246, 255), Color.FromArgb(255, 120, 200, 236), Color.FromArgb(255, 10, 40, 70));
            }
            fam.Dispose();
        }
        return bmp;
    }

    static GraphicsPath Line(FontFamily fam, string text, float em, float spacing)
    {
        // letter-spaced like the launcher header: one glyph at a time
        var path = new GraphicsPath();
        float x = 0;
        using (var fmt = StringFormat.GenericTypographic)
            foreach (char ch in text)
            {
                using (var gp = new GraphicsPath())
                {
                    gp.AddString(ch.ToString(), fam, (int)FontStyle.Bold, em, new PointF(x, 0), fmt);
                    var b = gp.GetBounds();
                    path.AddPath(gp, false);
                    x = (b.Width > 0 ? b.Right : x + em * 0.3f) + spacing;
                }
            }
        return path;
    }

    static void Place(GraphicsPath p, float dx, float dy)
    {
        using (var m = new Matrix()) { m.Translate(dx, dy); p.Transform(m); }
    }

    static void DrawLetters(Graphics g, GraphicsPath path, Color top, Color bottom, Color glowCol)
    {
        var r = path.GetBounds();
        // soft glow, then a dark outline for contrast on the planet, then a vertical "polished" gradient
        for (int i = 6; i >= 1; i--)
            using (var pen = new Pen(Color.FromArgb(22, glowCol), N * 0.010f * i) { LineJoin = LineJoin.Round })
                g.DrawPath(pen, path);
        using (var pen = new Pen(Color.FromArgb(200, 30, 6, 4), N * 0.014f) { LineJoin = LineJoin.Round })
            g.DrawPath(pen, path);
        using (var br = new LinearGradientBrush(new PointF(0, r.Top), new PointF(0, r.Bottom + 1), top, bottom))
        {
            var blend = new ColorBlend
            {
                Positions = new[] { 0f, 0.48f, 0.52f, 1f },
                Colors = new[] { top, Color.FromArgb(255, Mix(top, bottom, 0.35f)), bottom, Color.FromArgb(255, Mix(bottom, top, 0.25f)) },
            };
            br.InterpolationColors = blend;
            g.FillPath(br, path);
        }
    }

    static Color Mix(Color a, Color b, float t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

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

    /// <summary>ICO with 32-bit BMP entries (and PNG for 256 px, as Windows expects).</summary>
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
