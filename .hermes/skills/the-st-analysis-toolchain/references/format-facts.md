# the-st analysis format facts

## GEMDOS PRG header

28 bytes, big-endian:

| offset | size | field |
|---|---|---|
| 0 | 2 | magic `$601A` |
| 2 | 4 | `tlen` text length |
| 6 | 4 | `dlen` data length |
| 10 | 4 | `blen` BSS length |
| 14 | 4 | `slen` symbol-table length |
| 18 | 4 | reserved |
| 22 | 4 | `flags` (unsigned long) |
| 26 | 2 | `absflag` (word; non-zero means absolute, no relocation) |

Entry address is `loadBase + 28`. The PRG body is `TEXT` (`tlen`), `DATA` (`dlen`), the DRI symbol
table (`slen`), then the relocation stream. The absolute flag is at offset 26, not 24: offset 24 is
the high half of the flags long.

## Medway Boys / Zippy packed PRG

A GEMDOS PRG whose TEXT is a loader followed by a packed stream read **backwards** from the end of
TEXT (`MedwayPack.Depack`, `analysis-cli depack`):

- Anchor on the header, not the file length: `text_end = 28 + tlen`; `outlen` (u32 BE) at
  `text_end - 4`, a dead second seed word at `text_end - 8`, seed 0 at `text_end - 12`, and every
  further 32-bit BE word at `a0 -= 4` down to TEXT's start. A file's 4-byte trailer after TEXT is
  the empty relocation stream — a file-length-based reference tool reads the same words only while
  that trailer is present (a fixture keeps it).
- Bit machine: LSB-first shifts of `d0`; when `d0 == 0` after the shift, refill sets
  `d0 = 0x80000000 | (w >> 1)` and the consumed bit is `w & 1`. Seed 0 contributes data bits only
  up to its highest set bit (that bit is discarded, not data — put `0x80000000` in a fixture's
  seed 0 for 31 bits); each refill word contributes all 32 bits LSB-first. Multi-bit fields
  assemble MSB-first.
- Output is built backwards from `a2 = outlen`; a copy step is `a2 -= 1; out[a2] = out[a2 + offset]`
  byte-by-byte (overlap legal), and the loop ends at `a2 == 0`.
- Tokens: `0 0` literal (3-bit n, n+1 bytes); `0 1` copy 2 bytes (8-bit offset); `1 0` copy 3
  (9-bit offset); `1 1` copy 4 (10-bit offset); `1 2` copy m+1 (8-bit m, 12-bit offset); `1 3`
  literal (8-bit v, v+9 bytes). Offsets are >= 1 and must land inside the already-written output.
- The decoded output is a standard GEMDOS PRG (`$601A`, sizes fitting the output; absflag 0 carries
  the 4-byte `00000000` stream); the dead seed's XOR accumulator is never read.

## DRI symbol entry (14 bytes)

| offset | size | meaning |
|---|---|---|
| 0 | 8 | NUL-padded name |
| 8 | 2 | big-endian type bitfield |
| 10 | 4 | value |

Type bits: `$0100` BSS, `$0200` TEXT, `$0400` DATA, `$0800` external, `$1000` register, `$2000`
global, `$4000` equated, `$8000` defined. Section bits can combine; keep duplicate names at one
address (EmuTOS's `_memvalid`/`memvalid` at `$420`).

## Relocation stream

- First 4 bytes: first relocation offset (big-endian).
- Then a byte stream: `0` ends; `1` advances the offset by 254 and fixes nothing; any other even
  byte adds that delta to the offset and fixes the 4-byte longword there; odd bytes other than `1`
  are malformed.
- Offsets are relative to the load base; `absflag != 0` means there is no relocation stream.
- Never treat a `1` byte as a 254-byte fixup; it fixes nothing and only advances the next offset.

## FAT12 volume facts

- BPB fields come from `DiskImageLoader.DecodeBpb`; do not parse the boot sector twice.
- FAT entry: 12-bit little-endian pair; `$FF8..$FFF` end of chain, `$FF7` bad cluster, `$000`/`$001`
  or above the computed max cluster broken.
- Directory entry: 32 bytes; name 8+3, attribute at 0x0B, start cluster at 0x1A, size at 0x1C.
  `$E5` deleted, `$00` end of directory, `$08` volume label, `$0F` VFAT/LFN, `$10` directory.
- First FAT copy is walked; the second is compared and differences reported as diagnostics.
- Boot checksum: sum 256 big-endian words of the boot sector, low 16 bits must equal `$1234`.
- Extraction stops at the directory entry's size; a short chain is a truncated file, not a loop.

## Annotation selector shapes

| service | opcode site | selector |
|---|---|---|
| GEMDOS | `trap #1` | pushed word before the trap |
| AES/VDI | `trap #2` | opcode in `d0.w` before the trap |
| BIOS | `trap #13` | inline word after the trap, or pushed word before it (EmuTOS's bindings) |
| XBIOS | `trap #14` | inline word after the trap, or pushed word before it (EmuTOS's bindings) |

Hardware anchors normalise with `address & 0xFFFFFF`: palette `$FFFF8240`, PSG data `$FFFF8802`,
sysvar `_v_bas_ad` at `$44E`.

## Reversible-C lowerings

- One statement per instruction; no constant folding, dead-code removal, loop normalisation or
  expression merging in either direction.
- A sugar is emitted only when the bytes are exactly its lowering.
- The compiler uses the same `InstructionEncoder` as the disassembler; a supported form extends the
  family/size/EA vocabulary and an unsupported form is a named refusal.
- Layout is two passes: place `@` declarations and function/label offsets first, then lower
  statements and collect absolute references into a position-ordered relocation list.
- Round-trip equality covers TEXT, DATA, relocation stream and header fields, and renames/types or
  comments must not change bytes.
