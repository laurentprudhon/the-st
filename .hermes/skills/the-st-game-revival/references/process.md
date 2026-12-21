# The game-revival process — the commands that answered

Measured in sitting 1 (`#477` S1) on the target image and `RICK.DAT`; sitting 2 (`#480` S2) added
the game body's project at scale and the naming pass. The records with the full numbers are
`/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md` and
`.../analysis/s2-reversible-c.md`, and `docs/handoffs/the-st-477-after-s1-the-unpack.md` /
`docs/handoffs/the-st-480-after-s2-reversible-c.md`.

## 0. Where things live

- Repository: `design/game-revival.md` (pipeline, campaign map, missing-tooling register), this
  skill, `docs/handoffs/` (records and briefs).
- Project (never in the-st): `/opt/data/the-st-analysis/rick-dangerous/`
  - `disks/` — the owner's image copy;
  - `analysis/` — `report.md` (#431), `s1-unpack.md`, `s2-reversible-c.md`, the CLI answers
    (`verify-*.json`, `s2-*.json`, `session-*.json`), the session store document;
  - `project/` — the #431 `RICK.PRG` reversible-C project;
  - `work/` — S1: `files/` (extracted), `depack-rick.py`, `rick-unpacked.prg`,
    `unpacked-project/` (the unpacked bootstrap project), `rickdat-project/` (packed `RICK.DAT`
    round trip), `probe/` (1 MiB RAM dumps), `loader/` (the loader decompile JSON); S2:
    `body-015C5A.bin` (the 226 120-byte block at file offset 0x486 of `rick-unpacked.prg`),
    `body-seeds3.sym` (31 `T` seeds), `body-project/` (the body's reversible-C project).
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
a seed`). The next sitting's decompile target is the body the stub copies to `0x00CB04` — settled
in S2 as follows.

### 4.1 Targeting the game body (S2)

The stub at `0x015838` copies `0xDCD2` longwords from `0x015C5A` to `0x00CB04` and jumps to
`0x00CC04` (block + `0x100`); the block's first `0x100` bytes are a header/pointer table
(`0x00CB04` self, `0x00078000` screen, `0x0000CC04` entry, `0x00038238`, `0x00044E3C`), not code.
The 226 120-byte block is a flat memory image, so the `rom` manifest shape fits it without a
GEMDOS wrapper:

```sh
python3 - <<'EOF'
data=open('/opt/data/the-st-analysis/rick-dangerous/work/rick-unpacked.prg','rb').read()
base=0x157d4; off=0x015C5A-base; open('/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin','wb').write(data[off:off+226120])
EOF
$CLI init work/body-project --rom work/body-015C5A.bin --base 0x00cb04 \
  --symbols work/body-seeds3.sym --disks /opt/data/the-st/store/05a43357dff2f9ab.st
(cd work/body-project && ANALYSIS_CLI=$CLI ./verify)
```

- **The entry is a symbol seed, not `loadBase`.** The CLI's `rom` manifest records
  `entry = loadBase = 0x00CB04` (the image base) — a recorded deviation; the real entry `0x00CC04`
  is a `T` row in the seed file and becomes the placed function `game_entry` (a `jmp $0003F816`).
  Do not let the decompiler walk the pointer table: it is data, not code.
- **Seed discovery** (`work/body-seeds3.sym`, 31 `T` rows): scan the image's longwords (and
  24-bit values) for pointers into the code range `0x367DA..0x3FB72`; discard a candidate whose
  storage site is inside a decoded instruction (an operand immediate, not a table entry); gate the
  survivors by a bounded trial decode to a terminator with no other candidate strictly inside an
  instruction (the `ControlFlow.GatePointerSeeds` rule). S2's set: the entry `0x00CC04`; the 25
  unique handler pointers of the entity dispatch table `0x3C6CC` (loaded at `0x3CC5E` as
  `table[(type-1)]`, `0xFFFF` sentinel at the head); four callbacks loaded with `lea a2, ...` and
  called `jsr (a2)` (`0x3DA68`, `0x3DAA2`, `0x3EC20`, `0x3EC32` — not pointer-table values, so
  find them in the statements as `lea a2, ...` + `jsr (a2)`); and `0x3C850`, an unreferenced
  routine whose trial decode is a `movem` prologue ending in `rts`.
- **The counts** (`/opt/data/the-st-analysis/rick-dangerous/analysis/s2-reversible-c.md`): with
  these 31 seeds the body decompiles to 4 565 instructions / 4 563 statements in 129 recovered
  functions (132 placed functions in `./verify`), code 17 640 B, data 208 480 B, tiers 1/2/3 =
  1 516 / 3 034 / 15, 31/31 symbols resolved; `compile --verify` `equal: true` on the whole
  226 120 B image, rebuilt sha256 = `e4afba32…`.

## 5. Naming with evidence, assets, inputs, rebuild, guide

- Names: `session <image> --store <dir>`; `--lint`; evidence = the body fact (trap selector,
  string, operand, caller, the disk's own source file — `RUN.S` anchored #431's names). Edit
  `decl/declarations.c` + `src/statements.c`, `./verify` after every edit.
- **Naming at scale (S2).** Proposal document = the session store's `names` array in
  `<store>/analyses/<image-id>.json` (`the-st/analysis/1`: `address`, `name`, `kind` in the closed
  set function/label/data/variable/struct/constant/trap, `evidence` a sentence naming the body
  fact and address). Merge proposals with `session <image> --store <store> --merge <doc>` (same
  image id required) or edit the store document directly, then `--lint`: it flags a missing or `-`
  evidence, a kind outside the set, a non-hex address, a duplicate address/name and an address
  already named differently; it exits 1 while anything is flagged. S2 added 157 names (93
  functions, 35 data, 29 variables) for 163 total, `clean: true`.
- **Applying names to the project.** The decompiler's function names (`sub_XXXXXXXX` / `fn_…` /
  `L_…`) and its `d_XXXXXXXX` data declarations are C identifiers: rename them in both
  `decl/declarations.c` and `src/statements.c` (word-bounded replacement, every use), then
  `./verify` — names and types are free, the bytes decide. Rename a `d_` blob only when its extent
  is the named object (S2 renamed 11: `game_header_block`, `sound_channel_table`,
  `sound_engine_state`, `highscore_text`, `gameplay_state`, `level_names`,
  `tile_collision_masks`, `score_state`, `mission_text`, `saved_player_state`, `palettes`); a
  named variable inside a larger blob keeps its numeric literal in the C (the store keeps the name
  and why) until a retype pass splits the blob. S2 renamed 93 functions and re-ran `./verify`:
  `equal: true`. Evidence comes from the statements: hardware registers (`$FFxxxx`), trap
  annotations, string content, callers/callees, table indexes; a guessed name stays unimplemented
  until a body fact supports it.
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
