using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace MartianGothicHD
{
    /// <summary>
    /// Applies the bundled official TalonSoft Patch 2.0 (mgpatch2.dat) safely:
    ///  1. Every target file is checked against patch2-manifest.txt (SHA-256 before / after).
    ///     If any file is unknown (other language edition, modded, damaged), NOTHING is written.
    ///  2. Each patched file is built in memory, its result hash is verified, then written atomically.
    ///  3. New files and created folders are recorded before they are written, so an interrupted
    ///     install can be resumed and uninstalled byte-exactly.
    /// </summary>
    static class Patch2
    {
        const string DatEntry = "_patch2/mgpatch2.dat";
        const string ManifestResource = "patch2-manifest.txt";

        sealed class Entry
        {
            public string Rel;
            public List<KeyValuePair<int, byte[]>> Chunks = new List<KeyValuePair<int, byte[]>>();
        }

        sealed class Hashes
        {
            public string Before; // null = file is new in Patch 2.0
            public string After;
        }

        enum Step { Patch, Create, Skip }

        public static bool TryApply(string dir, string backup, HashSet<string> addedFiles, HashSet<string> createdDirs,
                                    Action persistLists, Action<string> log)
        {
            var entries = ReadDat();
            var manifest = ReadManifest();
            if (entries == null || manifest == null)
            {
                log("Patch 2.0: data not bundled, skipped.");
                return false;
            }
            if (entries.Count != manifest.Count || entries.Any(e => !manifest.ContainsKey(e.Rel)))
                throw new InvalidDataException("Patch 2.0 manifest does not match mgpatch2.dat (build error).");

            // The executable decides whether this is a Retail 1.0 install at all.
            Hashes exeHashes;
            if (!manifest.TryGetValue(Game.ExeName, out exeHashes))
                throw new InvalidDataException("Patch 2.0 manifest has no entry for " + Game.ExeName);
            var exeHash = HashFile(Path.Combine(dir, Game.ExeName));
            if (exeHash == exeHashes.After)
            {
                log("Patch 2.0: already present, skipped.");
                return false;
            }
            if (exeHash != exeHashes.Before)
            {
                log("Patch 2.0: " + Game.ExeName + " is not the known Retail 1.0 build, skipped (HD patch still works).");
                return false;
            }

            // Pass 1: validate everything without writing.
            var plan = new Dictionary<string, Step>(StringComparer.OrdinalIgnoreCase);
            var problems = new List<string>();
            foreach (var e in entries)
            {
                var h = manifest[e.Rel];
                var target = Path.Combine(dir, e.Rel);
                var cur = File.Exists(target) ? HashFile(target) : null;
                Step act;
                if (h.Before == null)
                {
                    if (cur == null) act = Step.Create;
                    else if (cur == h.After) act = Step.Skip;          // resumed install, or added earlier by the user
                    else { problems.Add(e.Rel); continue; }
                }
                else
                {
                    if (cur == h.Before) act = Step.Patch;
                    else if (cur == h.After) act = Step.Skip;          // resumed install
                    else { problems.Add(e.Rel + (cur == null ? " (missing)" : "")); continue; }
                }
                if (act != Step.Skip && Sha256(Build(e, act == Step.Patch ? File.ReadAllBytes(target) : null)) != h.After)
                    throw new InvalidDataException("Patch 2.0 result hash mismatch for " + e.Rel + " (build error).");
                plan[e.Rel] = act;
            }
            if (problems.Count > 0)
            {
                log("Patch 2.0: " + problems.Count + " file(s) differ from Retail 1.0, skipped (nothing changed):");
                foreach (var p in problems.Take(10)) log("  " + p);
                if (problems.Count > 10) log("  ...");
                return false;
            }

            // Pass 2: record new files / folders first, back up originals, then write (executable last).
            log("Applying official TalonSoft Patch 2.0 (" + entries.Count + " files)...");
            foreach (var e in entries.Where(x => plan[x.Rel] == Step.Create))
            {
                addedFiles.Add(e.Rel);
                RecordMissingDirs(dir, Path.GetDirectoryName(e.Rel), createdDirs);
            }
            persistLists();
            foreach (var e in entries.Where(x => plan[x.Rel] == Step.Patch))
                Installer.BackUp(dir, backup, e.Rel);

            foreach (var e in entries.OrderBy(x => string.Equals(x.Rel, Game.ExeName, StringComparison.OrdinalIgnoreCase) ? 1 : 0))
            {
                var act = plan[e.Rel];
                if (act == Step.Skip) continue;
                var target = Path.Combine(dir, e.Rel);
                var data = Build(e, act == Step.Patch ? File.ReadAllBytes(target) : null);
                if (Sha256(data) != manifest[e.Rel].After)
                    throw new InvalidDataException("Patch 2.0 result hash mismatch for " + e.Rel);
                FileUtil.WriteAtomic(target, data);
            }
            log("Official Patch 2.0 applied and verified (originals backed up).");
            return true;
        }

        /// <summary>Same semantics as the original patcher: a single chunk at offset 0 replaces the file,
        /// otherwise chunks are written over the original (growing it if a chunk ends past the end).</summary>
        static byte[] Build(Entry e, byte[] original)
        {
            if (original == null || (e.Chunks.Count == 1 && e.Chunks[0].Key == 0))
            {
                if (e.Chunks.Count != 1 || e.Chunks[0].Key != 0)
                    throw new InvalidDataException("Unexpected chunk layout for new file " + e.Rel);
                return e.Chunks[0].Value;
            }
            using (var ms = new MemoryStream())
            {
                ms.Write(original, 0, original.Length);
                foreach (var c in e.Chunks)
                {
                    ms.Position = c.Key;
                    ms.Write(c.Value, 0, c.Value.Length);
                }
                return ms.ToArray();
            }
        }

        static void RecordMissingDirs(string dir, string relDir, HashSet<string> createdDirs)
        {
            while (!string.IsNullOrEmpty(relDir) && !Directory.Exists(Path.Combine(dir, relDir)))
            {
                createdDirs.Add(relDir);
                relDir = Path.GetDirectoryName(relDir);
            }
        }

        static List<Entry> ReadDat()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
            {
                var ze = zip.Entries.FirstOrDefault(x =>
                    x.FullName.Replace('\\', '/').Equals(DatEntry, StringComparison.OrdinalIgnoreCase));
                if (ze == null) return null;
                var enc = Encoding.GetEncoding(1252);
                var list = new List<Entry>();
                using (var es = ze.Open())
                using (var br = new BinaryReader(es, enc))
                {
                    int count = br.ReadInt32();
                    for (int i = 0; i < count; i++)
                    {
                        var e = new Entry { Rel = enc.GetString(br.ReadBytes(br.ReadInt32())).Replace('/', '\\') };
                        int nchunks = br.ReadInt32();
                        for (int c = 0; c < nchunks; c++)
                        {
                            int off = br.ReadInt32();
                            e.Chunks.Add(new KeyValuePair<int, byte[]>(off, br.ReadBytes(br.ReadInt32())));
                        }
                        list.Add(e);
                    }
                }
                return list;
            }
        }

        static Dictionary<string, Hashes> ReadManifest()
        {
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ManifestResource);
            if (s == null) return null;
            var map = new Dictionary<string, Hashes>(StringComparer.OrdinalIgnoreCase);
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Trim().Length == 0) continue;
                    var parts = line.Split(new[] { '|' }, 3);
                    if (parts.Length != 3) throw new InvalidDataException("Bad manifest line: " + line);
                    map[parts[2]] = new Hashes { Before = parts[0] == "-" ? null : parts[0], After = parts[1] };
                }
            }
            return map;
        }

        static string HashFile(string path)
        {
            if (!File.Exists(path)) return null;
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return Hex(sha.ComputeHash(f));
        }

        static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
                return Hex(sha.ComputeHash(data));
        }

        static string Hex(byte[] b)
        {
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }
    }
}
