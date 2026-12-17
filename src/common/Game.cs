using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MartianGothicHD
{
    static class Game
    {
        public const string ExeName = "martian gothic.exe";
        public const string LauncherExe = "MartianGothicHD_Launcher.exe";
        public const string PatchDir = "_HDPatch";
        public const string BackupDir = @"_HDPatch\backup";
        public const string RegSubKey = @"Software\Martian Gothic";

        /// <summary>
        /// True if the HD launcher from this folder is still running after waiting up to waitMs (it closes itself when
        /// it starts the uninstaller or an update). A running launcher EXE cannot be replaced or deleted.
        /// </summary>
        public static bool IsLauncherRunning(string dir, int waitMs)
        {
            var until = DateTime.UtcNow.AddMilliseconds(waitMs);
            while (true)
            {
                bool running = false;
                try
                {
                    var name = Path.GetFileNameWithoutExtension(LauncherExe);
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        try
                        {
                            var path = p.MainModule != null ? p.MainModule.FileName : null;
                            if (string.IsNullOrEmpty(path) || path.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                                running = true;
                        }
                        catch (Exception) { running = true; }
                    }
                }
                catch (Exception) { }
                if (!running || DateTime.UtcNow >= until) return running;
                System.Threading.Thread.Sleep(250);
            }
        }

        public static bool IsRunning(string dir)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("martian gothic"))
                {
                    try
                    {
                        var path = p.MainModule != null ? p.MainModule.FileName : null;
                        if (string.IsNullOrEmpty(path) || path.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    catch (Exception) { return true; }
                }
            }
            catch (Exception) { }
            return false;
        }

        public static List<string> Check(string dir)
        {
            var problems = new List<string>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                problems.Add("Folder does not exist.");
                return problems;
            }
            if (!File.Exists(Path.Combine(dir, ExeName)))
                problems.Add("Missing: " + ExeName);
            if (!Directory.Exists(Path.Combine(dir, "data")))
                problems.Add("Missing folder: data\\");
            return problems;
        }

        /// <summary>True if the installed executable contains the cheat code of the official Patch 2.0.</summary>
        public static bool HasCheats(string dir)
        {
            try
            {
                var exe = File.ReadAllBytes(Path.Combine(dir, ExeName));
                var needle = System.Text.Encoding.ASCII.GetBytes("YOULOOKINATME");
                for (int i = 0; i + needle.Length <= exe.Length; i++)
                {
                    int j = 0;
                    while (j < needle.Length && exe[i + j] == needle[j]) j++;
                    if (j == needle.Length) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        public static bool IsGameDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return false;
            return File.Exists(Path.Combine(dir, ExeName));
        }

        public static string FindInstallDir(string explicitDir = null)
        {
            if (IsGameDir(explicitDir))
                return Path.GetFullPath(explicitDir);

            var selfDir = AppDomain.CurrentDomain.BaseDirectory;
            if (IsGameDir(selfDir))
                return Path.GetFullPath(selfDir);

            // Check sibling testgame/ when running from out/ during development
            var devTest = Path.GetFullPath(Path.Combine(selfDir, "..", "testgame"));
            if (IsGameDir(devTest))
                return devTest;

            // HKCU\Software\Martian Gothic -> InstallPath
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RegSubKey))
                {
                    if (k != null)
                    {
                        var p = k.GetValue("InstallPath") as string;
                        if (IsGameDir(p))
                            return Path.GetFullPath(p);
                    }
                }
            }
            catch (Exception) { }

            string[] common = {
                @"C:\Martian Gothic",
                @"C:\Program Files (x86)\TalonSoft\Martian Gothic",
                @"C:\Program Files\TalonSoft\Martian Gothic",
                @"C:\Games\Martian Gothic",
            };
            foreach (var c in common)
                if (IsGameDir(c))
                    return c;

            return null;
        }

        /// <summary>
        /// The game's own menu background (data\metal.gfx, first picture: Mars coming in from the corner on black),
        /// decoded at run time so no game artwork ships with the patch. Container: u32 count, u32 flags, u32 offset[count];
        /// each picture u16 width, u16 height, ARGB1555 pixels.
        /// </summary>
        public static Bitmap LoadMenuArt(string gameDir)
        {
            try
            {
                var path = Path.Combine(gameDir ?? "", @"data\metal.gfx");
                if (!File.Exists(path)) return null;
                var d = File.ReadAllBytes(path);
                int count = BitConverter.ToInt32(d, 0);
                if (count < 1) return null;
                int off = BitConverter.ToInt32(d, 8);
                int w = BitConverter.ToUInt16(d, off), h = BitConverter.ToUInt16(d, off + 2);
                if (w <= 0 || h <= 0 || off + 4 + w * h * 2 > d.Length) return null;
                var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                var dst = new byte[w * h * 4];
                for (int i = 0, si = off + 4; i < w * h; i++, si += 2)
                {
                    int px = d[si] | (d[si + 1] << 8);
                    dst[i * 4] = (byte)((px & 0x1F) * 255 / 31);
                    dst[i * 4 + 1] = (byte)(((px >> 5) & 0x1F) * 255 / 31);
                    dst[i * 4 + 2] = (byte)(((px >> 10) & 0x1F) * 255 / 31);
                    dst[i * 4 + 3] = 255;
                }
                Marshal.Copy(dst, 0, bd.Scan0, dst.Length);
                bmp.UnlockBits(bd);
                bmp.SetResolution(96, 96);
                return bmp;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Decodes data\intro1.gfx (16-byte header + 640x480 ARGB1555 pixels) directly from the installed game
        /// so the launcher ships zero copyrighted artwork.
        /// </summary>
        public static Bitmap LoadBannerArt(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir))
                return null;
            string[] candidates = {
                Path.Combine(gameDir, @"data\intro1.gfx"),
                Path.Combine(gameDir, @"data\intro3.gfx"),
            };
            foreach (var path in candidates)
            {
                if (!File.Exists(path))
                    continue;
                try
                {
                    var raw = File.ReadAllBytes(path);
                    if (raw.Length < 16)
                        continue;
                    int w = BitConverter.ToUInt16(raw, 12);
                    int h = BitConverter.ToUInt16(raw, 14);
                    if (w <= 0 || h <= 0 || raw.Length < 16 + w * h * 2)
                        continue;
                    var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                    var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                    var dst = new byte[w * h * 4];
                    int si = 16;
                    int di = 0;
                    for (int i = 0; i < w * h; i++)
                    {
                        ushort px = (ushort)(raw[si] | (raw[si + 1] << 8));
                        si += 2;
                        int r = ((px >> 10) & 0x1F) * 255 / 31;
                        int g = ((px >> 5) & 0x1F) * 255 / 31;
                        int b = (px & 0x1F) * 255 / 31;
                        dst[di++] = (byte)b;
                        dst[di++] = (byte)g;
                        dst[di++] = (byte)r;
                        dst[di++] = 255;
                    }
                    Marshal.Copy(dst, 0, bd.Scan0, dst.Length);
                    bmp.UnlockBits(bd);
                    return bmp;
                }
                catch (Exception) { }
            }
            return null;
        }
    }
}
