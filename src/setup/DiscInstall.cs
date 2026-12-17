using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace MartianGothicHD
{
    /// <summary>
    /// Installs the game itself from the CD (drive, folder or image) the way the original InstallShield setup does a
    /// full install: every file of the "willbecompressed" and "wontbecompressed" groups from the cabinets, plus the
    /// files that lie loose on the disc (game EXE, mglaunch.exe, mg.ico, inventory.gfx, German speech).
    /// Not copied: autorun.inf and the DirectX 7 setup. Every file is checked against the MD5 stored in data1.hdr.
    /// </summary>
    static class DiscInstall
    {
        static readonly string[] CabGroups = { "willbecompressed", "wontbecompressed" };
        static readonly string[] LooseGroups = { "oncdmustmove", "oncdcanmove" };
        static readonly string[] LooseExtra = { "inventory.gfx" };
        const string Marker = @"_HDPatch\disc-install.txt";

        sealed class Item { public IsCab.Entry E; public string Rel; public bool Loose; }

        /// <summary>True if the folder can take a fresh game install: missing, empty, or left over from an interrupted one.</summary>
        public static bool CanInstallInto(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            if (!Directory.Exists(dir)) return true;
            if (File.Exists(Path.Combine(dir, Marker))) return true;
            return !Directory.EnumerateFileSystemEntries(dir).Any();
        }

        /// <summary>Bytes the game needs on disk.</summary>
        public static long RequiredBytes(GameSource src)
        {
            return Plan(new IsCab(src), src).Sum(i => i.E.Size);
        }

        public static void Run(GameSource src, string dir, Action<float> progress, Action<string> log)
        {
            if (!src.IsGameDisc) throw new InvalidOperationException(T.Get("err_nodisc"));
            if (!CanInstallInto(dir)) throw new InvalidOperationException(T.Get("err_notempty"));
            var cab = new IsCab(src);
            var items = Plan(cab, src);
            long total = items.Sum(i => i.E.Size);

            var root = Path.GetPathRoot(Path.GetFullPath(dir));
            try
            {
                var free = new DriveInfo(root).AvailableFreeSpace;
                if (free < total + (64L << 20))
                    throw new InvalidOperationException(T.Format("err_space", (total >> 20) + 64, free >> 20));
            }
            catch (ArgumentException) { }

            Directory.CreateDirectory(Path.Combine(dir, Game.PatchDir));
            File.WriteAllText(Path.Combine(dir, Marker), "Game install from disc in progress: " + src.Display + Environment.NewLine);
            log("Source: " + src.Display);

            long done = 0;
            foreach (var it in items)
            {
                var target = Path.Combine(dir, it.Rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                var tmp = target + ".mgtmp";
                try
                {
                    using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    {
                        if (it.Loose)
                            using (var s = src.Open(it.Rel))
                                CopyChecked(s, o, it.E);
                        else
                            cab.Extract(it.E, o);
                    }
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(tmp, target);
                }
                finally
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                done += it.E.Size;
                progress(total == 0 ? 1f : (float)done / total);
                log("Game: " + it.Rel);
            }

            // Registry as the original full install leaves it (no CD needed afterwards: everything is local)
            using (var k = Registry.CurrentUser.CreateSubKey(Game.RegSubKey))
            {
                var norm = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
                k.SetValue("InstallPath", norm);
                k.SetValue("SourceDir", norm);
                k.SetValue("InstallType", "FULL");
                k.SetValue("Language", "ger");
            }

            File.Delete(Path.Combine(dir, Marker));
            log("Game installed: " + items.Count + " files, " + (total >> 20) + " MB.");
        }

        static List<Item> Plan(IsCab cab, GameSource src)
        {
            var items = new List<Item>();
            foreach (var g in cab.Groups)
            {
                bool inCab = CabGroups.Contains(g.Name, StringComparer.OrdinalIgnoreCase);
                bool loose = LooseGroups.Contains(g.Name, StringComparer.OrdinalIgnoreCase);
                for (int i = g.First; i <= g.Last && i < cab.Files.Count; i++)
                {
                    var e = cab.Files[i];
                    if (!e.Valid) continue;
                    var rel = Rel(e);
                    if (inCab || loose || (g.Name == "oncdnomove" && LooseExtra.Contains(rel, StringComparer.OrdinalIgnoreCase)))
                        items.Add(new Item { E = e, Rel = rel, Loose = !inCab });
                }
            }
            foreach (var it in items.Where(x => x.Loose))
                if (!src.Exists(it.Rel)) throw new InvalidOperationException(T.Format("err_disc_file", it.Rel));
            if (items.Count < 2000) throw new InvalidOperationException(T.Get("err_nodisc"));
            return items;
        }

        static string Rel(IsCab.Entry e)
        {
            var d = e.Dir.Trim('\\');
            return d.Length == 0 ? e.Name : d + "\\" + e.Name;
        }

        static void CopyChecked(Stream s, Stream o, IsCab.Entry e)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var buf = new byte[1 << 16];
                long n = 0;
                int r;
                while ((r = s.Read(buf, 0, buf.Length)) > 0)
                {
                    md5.TransformBlock(buf, 0, r, null, 0);
                    o.Write(buf, 0, r);
                    n += r;
                }
                md5.TransformFinalBlock(buf, 0, 0);
                if (n != e.Size || !md5.Hash.SequenceEqual(e.Md5))
                    throw new InvalidDataException(T.Format("err_disc_file", e.Name));
            }
        }
    }
}
