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
    const int N = 1024, SS = 3;

    static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : ".";
        Directory.CreateDirectory(outDir);
        using (var big = Render())
        {
            big.Save(Path.Combine(outDir, "mars-1024.png"), ImageFormat.Png);
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            var bmps = new Bitmap[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                bmps[i] = Scale(big, sizes[i]);
                bmps[i].Save(Path.Combine(outDir, "mars-" + sizes[i] + ".png"), ImageFormat.Png);
            }
            WriteIco(Path.Combine(outDir, "mg-hd.ico"), new[] { bmps[0], bmps[1], bmps[2], bmps[3], bmps[4], bmps[6] });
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
