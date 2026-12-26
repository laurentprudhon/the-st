#!/usr/bin/env python3
"""Decode one STE low-res screen bank out of a 1 MiB RAM dump (the-st / Hatari).

Usage: decode-bank.py <ram.bin> <baseHex> <palette> <out.png> [--rows N] [--stride N]

The bank layout is GROUP-INTERLEAVED, not plane-major: each row is 20 groups of 4 plane
words (word 4*g + p = plane p for pixels 16g..16g+15, big-endian).  The row stride is the
line width the demo programmed: 256 bytes by default (the braindamage late-3D corridor,
$FF820F = $30), --stride 160 for the 320-px screens its terrain and cloth sections draw
($FF820F = 0).
Decoding plane-major (plane*20 + w) turns the renderer's spans into vertical bars that look
the same on both machines - always sanity-check that wireframe spans come out as thin
diagonals before reading anything into a tile.

Palette: <palette> is either a hex offset of 16 big-endian words in the dump (braindamage
late 3D: $20026 = 8 x 0x009 dark blue, then 0x99a 0x223 0xaab 0x334 0xbbc 0x445 0xccd 0x556;
wall pixels are index 10 -> ~15 500 px in a drawn bank, ~100 wireframe-only) or the sixteen
words inline: 009,009,...,556.
"""
import struct
import sys

from PIL import Image


def palette(ram, spec):
    if "," in spec:
        words = [int(w, 16) for w in spec.split(",")]
        if len(words) != 16:
            raise SystemExit("the inline palette needs 16 hex words")
        return [(((w >> 8) & 0xF) * 17, ((w >> 4) & 0xF) * 17, (w & 0xF) * 17) for w in words]
    off = int(spec, 16)
    out = []
    for i in range(16):
        w = struct.unpack_from(">H", ram, off + 2 * i)[0]
        out.append((((w >> 8) & 0xF) * 17, ((w >> 4) & 0xF) * 17, (w & 0xF) * 17))
    return out


def decode(ram, base, pal_spec, rows=200, stride=256, groups=20):
    pal = palette(ram, pal_spec)
    img = Image.new("RGB", (groups * 16, rows))
    px = img.load()
    for y in range(rows):
        ws = struct.unpack_from(">%dH" % (groups * 4), ram, base + y * stride)
        for g in range(groups):
            pw = ws[4 * g:4 * g + 4]
            for bit in range(16):
                i = 0
                for p in range(4):
                    i |= ((pw[p] >> (15 - bit)) & 1) << p
                px[g * 16 + bit, y] = pal[i]
    return img


def main():
    args = sys.argv[1:]
    rows = 200
    stride = 256
    positional = []
    i = 0
    while i < len(args):
        if args[i] == "--rows":
            rows = int(args[i + 1]); i += 2
        elif args[i] == "--stride":
            stride = int(args[i + 1]); i += 2
        else:
            positional.append(args[i]); i += 1
    if len(positional) < 4:
        raise SystemExit(__doc__.strip())
    ram = open(positional[0], "rb").read()
    base = int(positional[1], 16)
    out = positional[3]
    if len(positional) > 4:
        rows = int(positional[4])
    decode(ram, base, positional[2], rows, stride).save(out)
    print("wrote", out)


if __name__ == "__main__":
    main()
