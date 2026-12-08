#!/usr/bin/env python3
"""make-spect512 — encode a picture as a Spectrum-512-class raster, and say what it must look like.

The technique the pictures of 1987 used, in its plainest form: one forty-plane colour index held for
the whole screen, and `$FF8240–$FF825F` rewritten every four pixels. A low-res pixel is 500 ns and a
colour store is one bus cycle, so a line has 80 places after the first pixel (and 128 bus cycles in
all — `hatari/src/spec512.c:12-18`), which is 80 colours a line against the Shifter's sixteen.

This is the oracle of ticket #185's conformance row: it writes, for one picture,

    bitmap.bin    200 lines × 160 bytes: four interleaved planes, every pixel colour 7
    palette.txt   one line a write — "<line> <pixel> <word>": the palette word to load at that pixel
    expected.ppm  the quantised picture, P6: what the emulator's frame must carry, pixel for pixel

The word is the *inverse* rotation of the colour it shows, because the Shifter rotates a register's
nibble into RGB at the pixel (`design/video.md` §4: the field's weights are `1 8 4 2`, so emitting it
is one left rotation). Writing the inverse here — in a script that has never read `Video.Rotate` — is
what makes `expected.ppm` an oracle rather than a copy.

Usage:
    make-spect512.py --generate DIR             a synthetic source picture, encoded, into DIR
    make-spect512.py SOURCE.ppm DIR             any P6 320×199 picture, encoded, into DIR

The source is never committed: a real Spectrum 512 image belongs to whoever drew it. Generate, name
the tool, and keep the fixture under `runs/`.
"""

import argparse
import math
import os
import sys

WIDTH = 320
HEIGHT = 199

# One low-res pixel is 4 ticks and one bus cycle is 16: a palette write reaches the Shifter every
# four pixels, and a line carries 80 of them after its first pixel.
PIXELS_PER_WRITE = 4


def read_ppm(path):
    """The smallest P6 reader there is: a magic, three numbers and a raster."""
    with open(path, "rb") as handle:
        blob = handle.read()

    if not blob.startswith(b"P6"):
        raise SystemExit(f"{path}: not a P6 PPM")

    fields = []
    at = 2
    while len(fields) < 3:
        while at < len(blob) and blob[at : at + 1].isspace():
            at += 1
        if blob[at : at + 1] == b"#":
            while at < len(blob) and blob[at : at + 1] != b"\n":
                at += 1
            continue
        start = at
        while at < len(blob) and not blob[at : at + 1].isspace():
            at += 1
        fields.append(int(blob[start:at]))

    at += 1  # the single whitespace byte after maxval
    width, height, maxval = fields
    if maxval != 255:
        raise SystemExit(f"{path}: maxval {maxval}, not 255")

    raster = blob[at : at + (width * height * 3)]
    if len(raster) != width * height * 3:
        raise SystemExit(f"{path}: truncated raster")

    return width, height, raster


def write_ppm(path, width, height, raster):
    with open(path, "wb") as handle:
        handle.write(f"P6\n{width} {height}\n255\n".encode("ascii"))
        handle.write(bytes(raster))


def generate(width, height):
    """A synthetic source: a hue that turns once a line and drifts down the frame.

    A photograph would do as well — this is only so the fixture exists without shipping someone
    else's picture. What matters is that the picture is **continuous**: a four-pixel run can hold
    one colour, so a source with a hard edge inside a run (a sawtooth, a thin line) is quantised to
    the run's average and `expected.ppm` then differs from the source by more than the format's
    error — right, but unreadable as a preview. A hue sweep turns 4.5° a run, i.e. about one step
    of a four-bit channel, so the picture is 80 distinct colours a line *and* looks like its source.
    """
    raster = bytearray()
    turn = 2.0 * math.pi

    for y in range(height):
        drift = (y / height) * turn / 3.0

        for x in range(width):
            angle = (x / width) * turn + drift
            raster += bytes((
                int(round(127.5 + 127.5 * math.cos(angle))),
                int(round(127.5 + 127.5 * math.cos(angle - (turn / 3.0)))),
                int(round(127.5 + 127.5 * math.cos(angle - (2.0 * turn / 3.0)))),
            ))

    return raster


def rotate(nibble):
    """The Shifter's own rotation: weight 1 becomes 8, and the low bit drops in above it."""
    return ((nibble << 1) & 0x0F) | ((nibble >> 3) & 0x01)


def unrotate(nibble):
    """The inverse, so a word's *shown* colour is the RGB the encoder chose."""
    return ((nibble >> 1) & 0x07) | ((nibble & 0x01) << 3)


def word_for(red, green, blue):
    """A 0RGB triple (four bits a channel) as the palette word that shows it."""
    r = unrotate(red & 0x0F)
    g = unrotate(green & 0x0F)
    b = unrotate(blue & 0x0F)
    return (r << 8) | (g << 4) | b


def quantise(raster, width, height):
    """One colour a four-pixel run: the average of its pixels, to four bits a channel."""
    colours = []       # per line, one (r, g, b) triple a run
    expected = bytearray()

    for y in range(height):
        line = []

        for x in range(0, width, PIXELS_PER_WRITE):
            run = range(x, min(x + PIXELS_PER_WRITE, width))
            red = sum(raster[((y * width) + i) * 3] for i in run) // len(run)
            green = sum(raster[(((y * width) + i) * 3) + 1] for i in run) // len(run)
            blue = sum(raster[(((y * width) + i) * 3) + 2] for i in run) // len(run)

            # the machine's palette is nine bits a channel: quantise, then render the quantised value
            r4 = (red * 15 + 127) // 255
            g4 = (green * 15 + 127) // 255
            b4 = (blue * 15 + 127) // 255
            line.append((r4, g4, b4))

            for _ in run:
                expected += bytes((r4 * 17, g4 * 17, b4 * 17))

        colours.append(line)

    return colours, expected


def encode(source, outdir):
    width, height, raster = read_ppm(source)

    if (width, height) != (WIDTH, HEIGHT):
        raise SystemExit(f"{source}: {width}×{height}; a Spectrum 512 picture is {WIDTH}×{HEIGHT}")

    colours, expected = quantise(raster, width, height)

    os.makedirs(outdir, exist_ok=True)

    # the bitmap: 200 lines of four planes, every pixel colour 7 — three planes set, the top clear
    bitmap = bytearray()
    for _ in range(200):
        for _ in range(20):                     # twenty groups a line, eight bytes each
            bitmap += bytes((0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00))

    with open(os.path.join(outdir, "bitmap.bin"), "wb") as handle:
        handle.write(bitmap)

    with open(os.path.join(outdir, "palette.txt"), "w", encoding="utf-8") as handle:
        handle.write("# line pixel word: one palette write every four pixels, 80 a line, 199 lines\n")
        for y, line in enumerate(colours):
            for run, (r4, g4, b4) in enumerate(line):
                handle.write(f"{y} {run * PIXELS_PER_WRITE} {word_for(r4, g4, b4):03X}\n")

    write_ppm(os.path.join(outdir, "expected.ppm"), width, height, expected)
    write_ppm(os.path.join(outdir, "source.ppm"), width, height, raster)

    writes = sum(len(line) for line in colours)
    distinct = len({word_for(r, g, b) for line in colours for (r, g, b) in line})
    print(f"{outdir}: {width}×{height}, {writes} writes ({writes // height} a line), "
          f"{distinct} distinct colours — against the Shifter's 16")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--generate", metavar="DIR", help="make a synthetic source and encode it")
    parser.add_argument("source", nargs="?", help="a P6 320×199 source picture")
    parser.add_argument("outdir", nargs="?", help="where the fixture goes")
    args = parser.parse_args()

    if args.generate:
        os.makedirs(args.generate, exist_ok=True)
        source = os.path.join(args.generate, "source.ppm")
        width, height, _ = WIDTH, HEIGHT, None
        write_ppm(source, width, height, generate(width, height))
        encode(source, args.generate)
        return

    if not args.source or not args.outdir:
        parser.print_help()
        sys.exit(2)

    encode(args.source, args.outdir)


if __name__ == "__main__":
    main()
