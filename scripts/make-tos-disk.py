#!/usr/bin/env python3
"""make-tos-disk.py - a TOS-formatted 720 KB floppy image, written from the BPB's own numbers.

#127's boot disk. Nothing in the project's cache is DOS-formatted (the real images are game
disks), so this is the "written from the primary source's numbers" route the ticket allows:
a 9-sector, double-sided, 80-track FAT12 volume whose boot sector carries a BPB that TOS's
own `blkdev_getbpb` accepts (`roms/emutos-1.4/src/bios/blkdev.c`: bytes/sector, cluster size,
FAT count, root entries, sectors/FAT, total sectors). The image is the model's own, and the
record must say so.

What it deliberately is NOT:

- **Not a boot-sector program.** The Atari boot checksum (the 256 big-endian words summing to
  $1234) is left invalid, so TOS skips the code and goes on to mount the volume. A checksum-valid
  sector would be jumped into, and this image has no loader.
- **Not copyrighted.** Every byte is a field of the FAT12 layout or a zero, so the file can be
  regenerated and compared; it is a fixture, not a disk.

Usage:  scripts/make-tos-disk.py OUT.st [--tracks 80] [--sides 2] [--sectors 9]
"""

import argparse
import struct
import sys

SECTOR = 512


def build(tracks: int, sides: int, spt: int) -> bytearray:
    total = tracks * sides * spt
    image = bytearray(total * SECTOR)

    # ---- the boot sector's BPB (DOS offsets; `DiskImageLoader.DecodeBpb` reads the same ones) ----
    b = image
    b[0:2] = b"\x60\x1C"                    # BRA.S past the BPB, as DOS writes it
    b[2:10] = b"MSDOS5.0"                   # the OEM field TOS reads only as text
    struct.pack_into("<H", b, 0x0B, SECTOR)  # bytes per sector
    b[0x0D] = 2                              # sectors per cluster: 1 024-byte clusters
    struct.pack_into("<H", b, 0x0E, 1)       # reserved sectors (the boot sector)
    b[0x10] = 2                              # FATs
    struct.pack_into("<H", b, 0x11, 112)     # root directory entries
    struct.pack_into("<H", b, 0x13, total)   # total sectors, 16-bit
    b[0x15] = 0xF9                           # media descriptor: 3.5", 720 KB, two sides
    struct.pack_into("<H", b, 0x16, 3)       # sectors per FAT
    struct.pack_into("<H", b, 0x18, spt)     # sectors per track
    struct.pack_into("<H", b, 0x1A, sides)   # heads
    struct.pack_into("<I", b, 0x1C, 0)       # hidden sectors
    b[0x24] = 0x00                           # drive number: floppy A
    b[0x26] = 0x29                           # extended boot signature
    struct.pack_into("<I", b, 0x27, 0x20261202)  # volume id: build date, cosmetic
    b[0x2B:0x36] = b"THE ST     "            # volume label, 11 bytes
    b[0x36:0x3E] = b"FAT12   "               # filesystem type, 8 bytes
    b[510] = 0x55                            # the DOS signature; TOS does not require it
    b[511] = 0xAA

    # ---- the two FATs: the media's first three descriptor bytes, then all clusters free ----
    fat = bytearray(3 * SECTOR)
    fat[0:3] = bytes([0xF9, 0xFF, 0xFF])
    image[1 * SECTOR:4 * SECTOR] = fat
    image[4 * SECTOR:7 * SECTOR] = fat

    # ---- the root: one volume-label entry, then the end marker ----
    root = 7 * SECTOR
    label = bytearray(32)
    label[0:11] = b"THE ST     "
    label[11] = 0x08                         # volume-label attribute
    label[22:24] = struct.pack("<H", 0)      # time
    label[24:26] = struct.pack("<H", 0x5A21)  # date: 2026-01-01, cosmetic
    image[root:root + 32] = label
    # byte 32 of the root is zero: the end of the directory, every entry after it unused

    return image


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="write a TOS-formatted 720 KB .st image")
    parser.add_argument("out")
    parser.add_argument("--tracks", type=int, default=80)
    parser.add_argument("--sides", type=int, default=2)
    parser.add_argument("--sectors", type=int, default=9)
    parser.add_argument("--bootable", action="store_true",
                        help="a checksum-valid boot sector whose code is a bare RTS (TOS accepts and runs it)")
    args = parser.parse_args(argv)

    if not (1 <= args.tracks <= 82 and 1 <= args.sides <= 2 and 1 <= args.sectors <= 11):
        parser.error("a geometry outside the drive's own (1-82 tracks, 1-2 sides, 1-11 sectors)")

    image = build(args.tracks, args.sides, args.sectors)
    if args.bootable:
        # The entry: BRA.S to the code (byte 0 is where TOS jumps), then RTS. A boot sector that
        # returns hands the boot back to TOS, which goes on to the desktop — so the run proves both
        # "TOS accepted this disk as bootable" and "the desktop still arrives".
        image[0:2] = b"\x60\x1E"          # BRA.S +0x1E
        image[0x20:0x22] = b"\x4E\x75"    # RTS
        boot = image[:SECTOR]
        fix = 0x1234 - (sum(struct.unpack(">255H", boot[:510])) & 0xFFFF)
        image[510:512] = struct.pack(">H", fix & 0xFFFF)
    with open(args.out, "wb") as handle:
        handle.write(image)

    boot = image[:SECTOR]
    checksum = sum(struct.unpack(">256H", boot))
    print(f"wrote {args.out} — {len(image):,} bytes, {args.tracks} tracks x {args.sides} side(s) "
          f"x {args.sectors} sectors x {SECTOR} bytes")
    print(f"  BPB: {struct.unpack_from('<H', boot, 0x0B)[0]} B/sector, "
          f"{boot[0x0D]} sectors/cluster, {struct.unpack_from('<H', boot, 0x0E)[0]} reserved, "
          f"{boot[0x10]} FATs x {struct.unpack_from('<H', boot, 0x16)[0]} sectors, "
          f"{struct.unpack_from('<H', boot, 0x11)[0]} root entries, "
          f"{struct.unpack_from('<H', boot, 0x13)[0]} sectors, media ${boot[0x15]:02X}")
    print(f"  boot checksum ${checksum & 0xFFFF:04X} (not $1234: TOS skips the boot code and mounts the volume)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
