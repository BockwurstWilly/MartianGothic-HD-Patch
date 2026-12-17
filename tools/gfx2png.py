"""Converts Martian Gothic .gfx image containers to PNG (no third-party modules).

Format (little endian):
    u32 count, u32 flags, u32 offset[count]
    each image at offset: u16 width, u16 height, width*height u16 pixels (ARGB1555)

Single-image files are written as <name>.png, multi-image files as <name>_<nn>.png plus a
contact sheet <name>_sheet.png (useful for character sets).

Usage: python -I tools\\gfx2png.py <out_dir> <file.gfx> [...]
Game content must not be committed: write the output to a gitignored folder (e.g. Werkzeuge\\).
"""
import os
import struct
import sys
import zlib


def read_gfx(path):
    d = open(path, "rb").read()
    count = struct.unpack_from("<I", d, 0)[0]
    if count == 0 or 8 + 4 * count > len(d):
        raise ValueError("not a gfx container")
    images = []
    for i in range(count):
        off = struct.unpack_from("<I", d, 8 + 4 * i)[0]
        w, h = struct.unpack_from("<HH", d, off)
        px = d[off + 4: off + 4 + w * h * 2]
        if len(px) != w * h * 2:
            raise ValueError("truncated image %d" % i)
        images.append((w, h, px))
    return images


def to_rgb(w, h, px):
    rows = []
    for y in range(h):
        row = bytearray()
        for x in range(w):
            v = px[(y * w + x) * 2] | (px[(y * w + x) * 2 + 1] << 8)
            row += bytes((((v >> 10) & 31) * 255 // 31, ((v >> 5) & 31) * 255 // 31, (v & 31) * 255 // 31))
        rows.append(bytes(row))
    return rows


def write_png(path, w, h, rows):
    def chunk(tag, data):
        c = tag + data
        return struct.pack(">I", len(data)) + c + struct.pack(">I", zlib.crc32(c) & 0xFFFFFFFF)
    raw = b"".join(b"\0" + r for r in rows)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    open(path, "wb").write(png)


def sheet(images, cols=16, pad=2, bg=(40, 40, 48)):
    cw = max(w for w, h, p in images) + pad
    ch = max(h for w, h, p in images) + pad
    nrows = (len(images) + cols - 1) // cols
    W, H = cols * cw, nrows * ch
    canvas = [bytearray(bytes(bg) * W) for _ in range(H)]
    for i, (w, h, px) in enumerate(images):
        ox, oy = (i % cols) * cw, (i // cols) * ch
        for y, r in enumerate(to_rgb(w, h, px)):
            canvas[oy + y][ox * 3: (ox + w) * 3] = r
    return W, H, [bytes(r) for r in canvas]


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for path in sys.argv[2:]:
        name = os.path.splitext(os.path.basename(path))[0]
        images = read_gfx(path)
        if len(images) == 1:
            w, h, px = images[0]
            write_png(os.path.join(out, name + ".png"), w, h, to_rgb(w, h, px))
        else:
            for i, (w, h, px) in enumerate(images):
                if len(images) <= 8:
                    write_png(os.path.join(out, "%s_%02d.png" % (name, i + 1)), w, h, to_rgb(w, h, px))
            if len(images) > 8:
                write_png(os.path.join(out, name + "_sheet.png"), *sheet(images))
        print("%s: %d image(s)" % (os.path.basename(path), len(images)))


if __name__ == "__main__":
    main()
