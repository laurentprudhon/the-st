# The game-revival process — the commands that answered

Measured in sitting 1 (`#477` S1) on the target image and `RICK.DAT`; the record with the full
numbers is `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md` and
`docs/handoffs/the-st-477-after-s1-the-unpack.md`.

## 0. Where things live

- Repository: `design/game-revival.md` (pipeline, campaign map, missing-tooling register), this
  skill, `docs/handoffs/` (records and briefs).
- Project (never in the-st): `/opt/data/the-st-analysis/rick-dangerous/`
  - `disks/` — the owner's image copy;
  - `analysis/` — `report.md` (#431), `s1-unpack.md`, the CLI answers (`verify-*.json`, …), the
    session store document;
  - `project/` — the #431 `RICK.PRG` reversible-C project;
  - `work/` — S1: `files/` (extracted), `depack-rick.py`, `rick-unpacked.prg`,
    `unpacked-project/` (the unpacked bootstrap project), `rickdat-project/` (packed `RICK.DAT`
    round trip), `probe/` (1 MiB RAM dumps), `loader/` (the loader decompile JSON).
- Analysis CLI: `tools/analysis-cli/bin/Release/net11.0/analysis-cli` (build it; the harness checks
  are `tools/validation-harness/...` and need an explicit
  `dotnet build tools/validation-harness/validation-harness.csproj -c Debug`).

## 1. Intake and survey

```sh
$CLI survey /opt/data/the-st/store/05a43357dff2f9ab.st
$CLI files  /opt/data/the-st/store/05a43357dff2f9ab.st
$CLI extract /opt/data/the-st/store/05a43357dff2f9ab.st --file all --out work/files
```

`survey` answers the container/geometry/BPB/FAT/root/boot checksum/entropy/diagnostics in one JSON
object. Copy the image into the project's `disks/`; never commit it. The spool's name and handle:
`/opt/data/the-st/store/spool.json` (handle = first 16 hex of the sha256).

For a `.stx`, also read the track descriptors (the reader does; a Python parse of the same 16-byte
header layout answered the S1 disposition): per track record size, fuzzy count, sector count,
flags, `MFMSize`, track number; per sector descriptor data offset, bit position, read time, the 6
ID bytes, FDC flags. Compare the descriptor payloads with what `survey` reports for the boot sector
and the root — if they agree byte-for-byte, the reader is not the defect. For `.stx` boot
disposition see `formats.md` §2.

## 2. Layout — the phase map is a hint, not a base

```sh
$CLI run <image> --rom roms/emutos-1.4/etos256uk.img --frames 1600 --dump 0x0f8000:32000
```

`run` answers one phase row per issuing PC and contiguous DMA range (`dma`, bytes, sector reads,
tracks, instants). **Read a DMA destination as a file offset before calling it a base**: the
`RICK.DAT` DMA row `$015BD4..$02DBD4` is `base + 0x400`, not `base` (phase 1 buffered
`[0:0x200]` at `$0106CC`, phase 3 `[0x200:0x400]` at `$0159D4`); the true base is the file-offset
delta measured in RAM (§3).

## 3. The unpack — probe, dump, reverse, re-implement, compare

```sh
$CLI probe --rom roms/emutos-1.4/etos256uk.img \
  --floppy /opt/data/the-st/store/05a43357dff2f9ab.st \
  --frames 2600 --ram-at 800,1200,1600,1800,2000,2400,2600 --no-digest \
  --dir /opt/data/the-st-analysis/rick-dangerous/work/probe
```

- The probe dumps a full 1 MiB RAM image at the end of each frame named in `--ram-at`; its stdout is
  one JSON object (`frames`, `pc`, `instructions`, `machineTime`). ~17 s for 2 600 frames.
- Find the loaded file: search the dumps for long slices of the known file at successive file
  offsets and build the offset→address delta histogram (S1: one delta `0x0157D4` for
  `RICK.DAT`). That delta is the **load base**; confirm `header area` zeroed and `text = file[28:]`
  at `base+28`, and the base page's `p_tbase = base+28` (base page = `p_tbase - 0x100` for this
  loader).
- Find where the unpack writes: diff consecutive dumps by byte range; identify the loader's
  variables (in `RICK.DAT`'s case `0x15A30..0x15A52` right after the code hold `p_dbase`, `p_tbase`,
  `p_tbase+0x300`, `outlen`, `p_tbase`, palette, `a1+outlen`, screen base). Those variables tell
  you the unpacked output range without decompiling anything.
- Decompile the loader from the *file* at the true base: `$CLI decompile RICK.DAT --base 0x157d4`
  — read the startup, the depacker subroutine and the post-depack relocation/stub placement. Do
  not trust the loader's in-place disassembly for its copied stub: it is copied to the screen top
  (`Physbase()+0x7F00` = `0x0FFF00` on this 1 MiB machine) and jumped to.
- Re-implement the depacker in a scratch Python script from the instruction semantics (not from the
  reversible C's comments alone: verify the instruction directions, e.g. `eor.l d0,d5` is
  `d5 ^= d0`, and the LDL's `--a0` is a 4-byte predecrement; `lsr`/`roxl` set X).
- **Prove the decode against the machine**: the decoded text must equal the RAM dump at the text's
  address (`0x0157F0`) on two frames (0 diffs). S1's proof: 227 246 bytes, 0 diffs at frames 1200
  and 1600. A `compile --verify` equal is a separate witness, not this one.
- Search the unpacked image for the strings the screen shows (`THE MEDWAY`, `ZIPPY`, `Press 'T'`)
  and record their addresses; record the base, range, sha256 of the unpacked file.

## 4. Decompile and project

The unpacked image carries a GEMDOS PRG header, so `prg`/`decompile`/`init` take it directly at the
base it runs at:

```sh
$CLI prg work/rick-unpacked.prg
$CLI decompile work/rick-unpacked.prg --base 0x157d4 --out work/rick-unpacked.decompiled.json
$CLI cfg work/rick-unpacked.prg --base 0x157d4 --out work/unpacked.cfg.json
$CLI init work/unpacked-project --prg work/rick-unpacked.prg --base 0x157d4 --disks /opt/data/the-st/store/05a43357dff2f9ab.st
(cd work/unpacked-project && ANALYSIS_CLI=$CLI ./verify)
```

The generated `verify` script execs `${ANALYSIS_CLI:-analysis-cli}`: set `ANALYSIS_CLI` to the
worktree's `analysis-cli` binary (the `PATH` does not carry it). `init` prints the same census as
`decompile` (instructions, tiers, statements, functions, codeBytes, unknownBytes, dataBytes,
families); `verify` prints `equal: true` with per-segment equality (header/text/data/
relocations), the rebuilt PRG sha256 and the functions' statement counts.

When the entry ends in an absolute `jmp` (the unpacked game entry does: `jmp $00077F00`) the
closure stops there and the rest is `unknownRanges` (`decodes but is not reached from the entry or
a seed`). The next sitting's decompile target is the body the stub copies to `0x00CB04` — settle
the shape (a project at that base via a synthetic wrapper, a RAM dump after the key press, or a
seed option) and record it as a deviation.

## 5. Naming with evidence, assets, inputs, rebuild, guide

- Names: `session <image> --store <dir>`; `--lint`; evidence = the body fact (trap selector,
  string, operand, caller, the disk's own source file — `RUN.S` anchored #431's names). Edit
  `decl/declarations.c` + `src/statements.c`, `./verify` after every edit.
- Assets: the cracktro "screen" is **TOS console text** (the entry's `Cconws` string at `0x015864`);
  it is not a bitmap asset. Real assets (level/tile/sprite data, sounds) come from the game body at
  `0x00CB04` (S3).
- Inputs: `keys` maps the reading PCs; the game's own read sites (S4).
- Rebuild: `#478` lands the FAT12 volume writer, the `.st` encoder and `rebuild`; until then the
  project-side byte proofs are `verify` on each project (the packed `RICK.DAT` project at base
  `0x0157D4` round-trips with its 99 178 payload bytes as data, so the rebuild needs no packer for
  byte-identical files).
- Guide: S6 writes the mechanics document cited into the reversible C.

## 6. Each sitting's deliverables

- the witness rows of its slice (see `witnesses.md`);
- the process doc (`design/game-revival.md`) and skill updated with what it measured;
- the sitting's after-record `docs/handoffs/the-st-<ticket>-after-<slug>.md` (one docs commit);
- the next sitting's ticket **filed and claimed** (`gh issue edit <n> --add-assignee @me`) and its
  brief `docs/handoffs/the-st-<next>-<slug>.md` committed beside it — one file per ticket, no
  second slug;
- missing tooling filed (see `tooling-gaps.md`).
