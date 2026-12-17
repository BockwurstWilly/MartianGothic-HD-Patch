using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace MartianGothicHD
{
    /// <summary>
    /// Minimal reader for the InstallShield 6 cabinets on the Martian Gothic CD (data1.hdr + data1.cab, data2.cab).
    /// Layout as documented by the open source project "unshield"; only what this CD needs:
    /// v6 file descriptors, files split across volumes, chunked raw-deflate data, MD5 check per file.
    /// </summary>
    sealed class IsCab
    {
        public sealed class Entry
        {
            public int Index;
            public string Name;          // file name
            public string Dir;           // directory as stored in the header (may be empty)
            public int Flags;
            public long Size, Compressed, Offset;
            public byte[] Md5;
            public int Volume;
            public int LinkPrevious, LinkFlags;
            public bool Valid { get { return (Flags & FlagInvalid) == 0 && Name.Length > 0; } }
            public bool Compressed_ { get { return (Flags & FlagCompressed) != 0; } }
        }

        public sealed class Group
        {
            public string Name;
            public int First, Last;      // file index range
        }

        const uint Signature = 0x28635349;   // "ISc("
        const int FlagSplit = 1, FlagObfuscated = 2, FlagCompressed = 4, FlagInvalid = 8;
        const int LinkPrev = 1;

        readonly GameSource src;
        readonly byte[] hdr;
        readonly int descOff;
        public readonly List<string> Dirs = new List<string>();
        public readonly List<Entry> Files = new List<Entry>();
        public readonly List<Group> Groups = new List<Group>();

        /// <summary>Reads data1.hdr from the disc root; the volumes are data1.cab, data2.cab, …</summary>
        public IsCab(GameSource src)
        {
            this.src = src;
            using (var s = src.Open("data1.hdr"))
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                hdr = ms.ToArray();
            }
            if (U32(hdr, 0) != Signature) throw new InvalidDataException("Not an InstallShield header: data1.hdr");
            uint version = U32(hdr, 4);
            int major = (version >> 24) == 1 ? (int)((version >> 12) & 0xf) : (int)(version >> 24);
            if (major < 6) throw new InvalidDataException("Unsupported InstallShield version " + major);
            descOff = (int)U32(hdr, 0x0c);

            int p = descOff + 0x0c;
            int fileTableOff = (int)U32(hdr, p);
            int dirCount = (int)U32(hdr, p + 0x10);
            int fileCount = (int)U32(hdr, p + 0x1c);
            int fileTableOff2 = (int)U32(hdr, p + 0x20);
            int tableBase = descOff + fileTableOff;

            for (int i = 0; i < dirCount; i++)
                Dirs.Add(Str(hdr, tableBase + (int)U32(hdr, tableBase + i * 4)));

            for (int i = 0; i < fileCount; i++)
            {
                int q = tableBase + fileTableOff2 + i * 0x57;
                var e = new Entry { Index = i };
                e.Flags = U16(hdr, q);
                e.Size = (long)U64(hdr, q + 2);
                e.Compressed = (long)U64(hdr, q + 10);
                e.Offset = (long)U64(hdr, q + 18);
                e.Md5 = new byte[16];
                Array.Copy(hdr, q + 26, e.Md5, 0, 16);
                int nameOff = (int)U32(hdr, q + 58);
                int dirIdx = U16(hdr, q + 62);
                e.LinkPrevious = (int)U32(hdr, q + 76);
                e.LinkFlags = hdr[q + 84];
                e.Volume = U16(hdr, q + 85);
                e.Name = nameOff > 0 ? Str(hdr, tableBase + nameOff) : "";
                e.Dir = dirIdx < Dirs.Count ? Dirs[dirIdx] : "";
                Files.Add(e);
            }

            // file groups: 71 offset slots at descriptor + 0x3e, each a chain of OffsetList records
            for (int i = 0; i < 71; i++)
            {
                uint off = U32(hdr, descOff + 0x3e + i * 4);
                while (off != 0)
                {
                    int list = descOff + (int)off;
                    uint nameOff = U32(hdr, list);
                    uint descriptor = U32(hdr, list + 4);
                    uint next = U32(hdr, list + 8);
                    int g = descOff + (int)descriptor;
                    Groups.Add(new Group
                    {
                        Name = Str(hdr, descOff + (int)U32(hdr, g)),
                        First = (int)U32(hdr, g + 4 + 0x12),
                        Last = (int)U32(hdr, g + 4 + 0x12 + 4),
                    });
                    off = next;
                }
            }
        }

        /// <summary>Extracts one file and checks its MD5. Throws on any mismatch.</summary>
        public void Extract(Entry e, Stream output)
        {
            var link = e;
            if ((e.LinkFlags & LinkPrev) != 0 && e.LinkPrevious != e.Index) link = Files[e.LinkPrevious];
            using (var md5 = MD5.Create())
            using (var hashing = new CryptoStream(output, md5, CryptoStreamMode.Write))
            using (var src = new VolumeReader(this, link))
            {
                long left = link.Size;
                if (link.Compressed_)
                {
                    var lenBuf = new byte[2];
                    while (left > 0)
                    {
                        src.ReadExactly(lenBuf, 2);
                        int n = lenBuf[0] | (lenBuf[1] << 8);
                        var chunk = new byte[n];
                        src.ReadExactly(chunk, n);
                        using (var ms = new MemoryStream(chunk))
                        using (var inf = new DeflateStream(ms, CompressionMode.Decompress))
                        {
                            var buf = new byte[65536];
                            int r;
                            while ((r = inf.Read(buf, 0, buf.Length)) > 0)
                            {
                                hashing.Write(buf, 0, (int)Math.Min(r, left));
                                left -= r;
                            }
                        }
                    }
                }
                else
                {
                    var buf = new byte[65536];
                    while (left > 0)
                    {
                        int n = (int)Math.Min(buf.Length, left);
                        src.ReadExactly(buf, n);
                        hashing.Write(buf, 0, n);
                        left -= n;
                    }
                }
                hashing.FlushFinalBlock();
                if (!Same(md5.Hash, link.Md5))
                    throw new InvalidDataException("MD5 mismatch: " + e.Name);
            }
        }

        static bool Same(byte[] a, byte[] b)
        {
            bool zero = true;
            foreach (var x in b) if (x != 0) { zero = false; break; }
            if (zero) return true;   // no checksum stored
            for (int i = 0; i < 16; i++) if (a[i] != b[i]) return false;
            return true;
        }

        string VolumeName(int v) { return "data" + v + ".cab"; }

        /// <summary>Reads the raw (possibly compressed) bytes of a file, following it into the next volume when split.</summary>
        sealed class VolumeReader : IDisposable
        {
            readonly IsCab cab;
            readonly IsCab.Entry e;
            Stream fs;
            int volume;
            long volLeft;
            int obfSeed;
            readonly bool obfuscated;

            public VolumeReader(IsCab cab, IsCab.Entry e)
            {
                this.cab = cab;
                this.e = e;
                obfuscated = (e.Flags & FlagObfuscated) != 0;
                Open(e.Volume, true);
            }

            void Open(int v, bool first)
            {
                if (fs != null) fs.Dispose();
                volume = v;
                var path = cab.VolumeName(v);
                if (!cab.src.Exists(path)) throw new FileNotFoundException("Missing volume", path);
                fs = cab.src.Open(path);
                var h = new byte[0x14 + 0x40];
                ReadAll(fs, h, h.Length);
                if (U32(h, 0) != Signature) throw new InvalidDataException("Not an InstallShield cabinet: " + path);
                int vp = 0x14;
                uint firstIdx = U32(h, vp + 8), lastIdx = U32(h, vp + 12);
                bool comp = e.Compressed_;
                long firstOff = (long)U64(h, vp + 16), firstComp = (long)U64(h, vp + (comp ? 32 : 24));
                long lastOff = (long)U64(h, vp + 40), lastComp = (long)U64(h, vp + (comp ? 56 : 48));
                long size = e.Compressed_ ? e.Compressed : e.Size;
                if (first)
                {
                    fs.Position = e.Offset;
                    volLeft = size;
                    if ((e.Flags & FlagSplit) != 0 && e.Index == lastIdx) { fs.Position = lastOff; volLeft = lastComp; }
                    else if ((e.Flags & FlagSplit) != 0 && e.Index == firstIdx) { fs.Position = firstOff; volLeft = firstComp; }
                    remaining = size;
                }
                else
                {
                    if (e.Index != firstIdx) throw new InvalidDataException("Split file not continued in " + path);
                    fs.Position = firstOff;
                    volLeft = firstComp;
                }
            }

            long remaining;

            public void ReadExactly(byte[] buf, int n)
            {
                int got = 0;
                while (got < n)
                {
                    if (volLeft == 0)
                    {
                        if (remaining <= 0) throw new EndOfStreamException("Unexpected end of " + e.Name);
                        Open(volume + 1, false);
                    }
                    int want = (int)Math.Min(n - got, volLeft);
                    int r = fs.Read(buf, got, want);
                    if (r <= 0) throw new EndOfStreamException("Unexpected end of volume " + volume);
                    got += r;
                    volLeft -= r;
                    remaining -= r;
                }
                if (obfuscated)
                    for (int i = 0; i < n; i++, obfSeed++)
                    {
                        int b = buf[i] ^ 0xd5;
                        b = ((b >> 2) | (b << 6)) & 0xff;
                        buf[i] = (byte)(b - (obfSeed % 0x47));
                    }
            }

            public void Dispose() { if (fs != null) fs.Dispose(); }
        }

        static void ReadAll(Stream s, byte[] b, int n)
        {
            int got = 0;
            while (got < n)
            {
                int r = s.Read(b, got, n - got);
                if (r <= 0) throw new EndOfStreamException();
                got += r;
            }
        }

        static uint U32(byte[] b, int o) { return BitConverter.ToUInt32(b, o); }
        static ulong U64(byte[] b, int o) { return BitConverter.ToUInt64(b, o); }
        static int U16(byte[] b, int o) { return BitConverter.ToUInt16(b, o); }

        static string Str(byte[] b, int o)
        {
            int e = o;
            while (e < b.Length && b[e] != 0) e++;
            return Encoding.GetEncoding(1252).GetString(b, o, e - o);
        }
    }
}
