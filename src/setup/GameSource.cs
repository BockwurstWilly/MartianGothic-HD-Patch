using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MartianGothicHD
{
    /// <summary>
    /// Where the original game comes from: a CD drive, a folder with the CD contents, or a disc image that is read
    /// directly (ISO with 2048-byte sectors, BIN/CUE with raw 2352-byte sectors) without mounting it.
    /// Paths are relative to the disc root, case-insensitive ("speech\ger_inc.atf").
    /// </summary>
    abstract class GameSource : IDisposable
    {
        public string Display;
        public abstract bool Exists(string rel);
        public abstract long Length(string rel);
        public abstract Stream Open(string rel);
        public abstract IEnumerable<string> Files(string relDir);
        public virtual void Dispose() { }

        /// <summary>True if this looks like the Martian Gothic CD (installer cabinets and the game EXE).</summary>
        public bool IsGameDisc
        {
            get { return Exists("data1.hdr") && Exists("data2.cab") && Exists(Game.ExeName) && Exists("mglaunch.exe"); }
        }

        /// <summary>Opens a drive, folder or image file. Returns null if it is not the Martian Gothic CD.</summary>
        public static GameSource TryOpen(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            GameSource s = null;
            try
            {
                if (Directory.Exists(path)) s = new FolderSource(path);
                else if (File.Exists(path))
                {
                    var ext = Path.GetExtension(path).ToLowerInvariant();
                    if (ext == ".hdr" || ext == ".cab" || ext == ".exe") s = new FolderSource(Path.GetDirectoryName(path));
                    else if (ext == ".cue") s = ImageSource.FromCue(path);
                    else s = new ImageSource(path);
                }
                if (s != null && s.IsGameDisc) return s;
            }
            catch (Exception) { }
            if (s != null) s.Dispose();
            return null;
        }

        /// <summary>The first CD/DVD drive (or mounted image) that holds the game, or null.</summary>
        public static GameSource FindDrive()
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.CDRom || !d.IsReady) continue;
                    var s = TryOpen(d.RootDirectory.FullName);
                    if (s != null) return s;
                }
                catch (Exception) { }
            }
            return null;
        }
    }

    sealed class FolderSource : GameSource
    {
        readonly string root;
        public FolderSource(string root) { this.root = Path.GetFullPath(root); Display = this.root; }
        string P(string rel) { return Path.Combine(root, rel); }
        public override bool Exists(string rel) { return File.Exists(P(rel)); }
        public override long Length(string rel) { return new FileInfo(P(rel)).Length; }
        public override Stream Open(string rel) { return new FileStream(P(rel), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16); }
        public override IEnumerable<string> Files(string relDir)
        {
            var d = P(relDir);
            if (!Directory.Exists(d)) return Enumerable.Empty<string>();
            return Directory.GetFiles(d).Select(f => Path.Combine(relDir, Path.GetFileName(f)));
        }
    }

    /// <summary>ISO 9660 reader for .iso (2048-byte sectors) and raw .bin (2352-byte sectors, MODE1 or MODE2/XA form 1).</summary>
    sealed class ImageSource : GameSource
    {
        sealed class Rec { public long Lba, Size; public bool IsDir; }

        readonly FileStream fs;
        readonly int sectorSize, dataOffset;
        readonly Dictionary<string, Rec> files = new Dictionary<string, Rec>(StringComparer.OrdinalIgnoreCase);
        readonly object gate = new object();
        bool unicode;

        public static ImageSource FromCue(string cue)
        {
            foreach (var line in File.ReadAllLines(cue))
            {
                var t = line.Trim();
                if (!t.StartsWith("FILE", StringComparison.OrdinalIgnoreCase)) continue;
                int a = t.IndexOf('"'), b = t.LastIndexOf('"');
                var name = a >= 0 && b > a ? t.Substring(a + 1, b - a - 1) : t.Split(' ')[1];
                return new ImageSource(Path.Combine(Path.GetDirectoryName(cue), name));
            }
            throw new InvalidDataException("No FILE line in " + cue);
        }

        public ImageSource(string path)
        {
            Display = path;
            fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            var head = new byte[16];
            fs.Read(head, 0, 16);
            bool raw = head[0] == 0 && head.Skip(1).Take(10).All(x => x == 0xFF) && head[11] == 0;
            sectorSize = raw ? 2352 : 2048;
            dataOffset = raw ? (head[15] == 2 ? 24 : 16) : 0;

            // Primary volume descriptor (8.3 names) and, if present, the Joliet one (long names, UCS-2)
            byte[] pvd = null, joliet = null;
            for (long lba = 16; lba < 64; lba++)
            {
                var vd = Sector(lba);
                if (Encoding.ASCII.GetString(vd, 1, 5) != "CD001") break;
                if (vd[0] == 1 && pvd == null) pvd = vd;
                else if (vd[0] == 2 && vd[88] == 0x25 && vd[89] == 0x2F && (vd[90] == 0x40 || vd[90] == 0x43 || vd[90] == 0x45)) joliet = vd;
                else if (vd[0] == 255) break;
            }
            if (pvd == null) throw new InvalidDataException("Not an ISO 9660 image: " + path);
            unicode = joliet != null;
            Walk(Record(joliet ?? pvd, 156), "", 0);
        }

        byte[] Sector(long lba)
        {
            var b = new byte[2048];
            lock (gate)
            {
                fs.Position = lba * sectorSize + dataOffset;
                int got = 0;
                while (got < 2048)
                {
                    int r = fs.Read(b, got, 2048 - got);
                    if (r <= 0) throw new EndOfStreamException();
                    got += r;
                }
            }
            return b;
        }

        static Rec Record(byte[] b, int o)
        {
            return new Rec { Lba = BitConverter.ToUInt32(b, o + 2), Size = BitConverter.ToUInt32(b, o + 10), IsDir = (b[o + 25] & 2) != 0 };
        }

        void Walk(Rec dir, string prefix, int depth)
        {
            if (depth > 16) return;
            long sectors = (dir.Size + 2047) / 2048;
            for (long s = 0; s < sectors; s++)
            {
                var b = Sector(dir.Lba + s);
                int o = 0;
                while (o < 2048)
                {
                    int len = b[o];
                    if (len == 0) break;   // rest of this sector is padding
                    int nameLen = b[o + 32];
                    var r = Record(b, o);
                    if (!(nameLen == 1 && (b[o + 33] == 0 || b[o + 33] == 1)))
                    {
                        var name = unicode ? Encoding.BigEndianUnicode.GetString(b, o + 33, nameLen) : Encoding.ASCII.GetString(b, o + 33, nameLen);
                        int semi = name.IndexOf(';');
                        if (semi >= 0) name = name.Substring(0, semi);
                        if (name.EndsWith(".")) name = name.Substring(0, name.Length - 1);
                        var rel = prefix.Length == 0 ? name : prefix + "\\" + name;
                        if (r.IsDir) Walk(r, rel, depth + 1);
                        else files[rel] = r;
                    }
                    o += len;
                }
            }
        }

        public override bool Exists(string rel) { return files.ContainsKey(rel); }
        public override long Length(string rel) { return files[rel].Size; }
        public override Stream Open(string rel) { return new ExtentStream(this, files[rel]); }

        public override IEnumerable<string> Files(string relDir)
        {
            var pre = relDir.Length == 0 ? "" : relDir.TrimEnd('\\') + "\\";
            return files.Keys.Where(k => k.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && k.IndexOf('\\', pre.Length) < 0).ToList();
        }

        public override void Dispose() { fs.Dispose(); }

        /// <summary>Read-only, seekable view of one file extent (files on ISO 9660 are contiguous).</summary>
        sealed class ExtentStream : Stream
        {
            readonly ImageSource img;
            readonly Rec rec;
            long pos;
            long cachedLba = -1;
            byte[] cached;

            public ExtentStream(ImageSource img, Rec rec) { this.img = img; this.rec = rec; }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return true; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return rec.Size; } }
            public override long Position { get { return pos; } set { pos = value; } }
            public override void Flush() { }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }

            public override long Seek(long offset, SeekOrigin origin)
            {
                pos = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? pos + offset : rec.Size + offset;
                return pos;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int done = 0;
                while (done < count && pos < rec.Size)
                {
                    long lba = rec.Lba + pos / 2048;
                    if (lba != cachedLba) { cached = img.Sector(lba); cachedLba = lba; }
                    int inSector = (int)(pos % 2048);
                    int n = (int)Math.Min(Math.Min(2048 - inSector, count - done), rec.Size - pos);
                    Buffer.BlockCopy(cached, inSector, buffer, offset + done, n);
                    done += n;
                    pos += n;
                }
                return done;
            }
        }
    }
}
