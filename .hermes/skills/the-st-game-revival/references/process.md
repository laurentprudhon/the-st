# The game-revival process — the commands that answered

Measured in sitting 1 (`#477` S1) on the target image and `RICK.DAT`; sitting 2 (`#480` S2) added
the game body's project at scale and the naming pass. The records with the full numbers are
`/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md` and
`.../analysis/s2-reversible-c.md`, and `docs/handoffs/the-st-477-after-s1-the-unpack.md` /
`docs/handoffs/the-st-480-after-s2-reversible-c.md`.

## 0. Where things live

- Repository: `design/game-revival.md` (pipeline, campaign map, missing-tooling register), this
  skill, `docs/handoffs/` (records and briefs).
- Project (never in the-st): `/opt/data/the-st-analysis/rick-dangerous/` — the session store
  (`store/analyses/05a43357dff2f9ab.json`) and the ledgers stay here; the projects and the guide
  live in `the-st-software` (`revivals/rick-dangerous/project/{body,unpacked,rickdat,rickprg}` and
  `revivals/rick-dangerous/guide/`, S8). The analysis workspace keeps its historic working dirs:
  - `project/disks/`, `work/*/disks/` — the owner's image copy, inside each `init`'d project
    (`project/disks/05a43357dff2f9ab.st`); there is no top-level `disks/` (S7);
  - `analysis/` — `report.md` (#431), `s1-unpack.md`, `s2-reversible-c.md`, `s3-assets.md`,
    `s4-inputs.md`, `s5-rebuild.md`, `s6-*.json`, the CLI answers (`verify-*.json`, `s2-*.json`,
    `s3-*.json`, `session-*.json`, `s5-*`), `s8-guide-citations.txt`;
  - `work/` — S1: `files/` (extracted), `depack-rick.py`, `rick-unpacked.prg`,
    `unpacked-project/` (the unpacked bootstrap project), `rickdat-project/` (packed `RICK.DAT`
    round trip), `probe/` (1 MiB RAM dumps), `loader/` (the loader decompile JSON),
    `sound-record/` (the emulator's own WAV capture); S2: `body-015C5A.bin` (the 226 120-byte block
    at file offset 0x486 of `rick-unpacked.prg`), `body-seeds3.sym` (31 `T` seeds), `body-project/`
    (the body's reversible-C project, moved to the-st-software); S3: the raw slices with their
    sha256s.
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
object. Copy the image into a project's own `disks/` (`project/disks/05a43357dff2f9ab.st` — there
is no top-level `disks/`, S7); never commit it. The spool's name and handle:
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
  `table[(type-1)]`; S6: the table is 74 longword entries — types 24–73 share `0x3ED48`, 74 is
  `level_script_step 0x3D442`, no `0xFFFF` sentinel; the 25 are the unique targets); four
  callbacks loaded with `lea a2, ...` and
  called `jsr (a2)` (`0x3DA68`, `0x3DAA2`, `0x3EC20`, `0x3EC32` — not pointer-table values, so
  find them in the statements as `lea a2, ...` + `jsr (a2)`); and `0x3C850`, an unreferenced
  routine whose trial decode is a `movem` prologue ending in `rts`.
- **The counts** (`/opt/data/the-st-analysis/rick-dangerous/analysis/s2-reversible-c.md`): with
  these 31 seeds the body decompiles to 4 565 instructions / 4 563 statements in 129 recovered
  functions (132 placed functions in `./verify`), code 17 640 B, data 208 480 B, tiers 1/2/3 =
  1 516 / 3 034 / 15, 31/31 symbols resolved; `compile --verify` `equal: true` on the whole
  226 120 B image, rebuilt sha256 = `e4afba32…`.

## 4.2 The assets (S3)

Everything is addressed in the body (`work/body-015C5A.bin`, base `0x00CB04`; CLI offset = address
− `0xCB04`). The full asset map and the raw-slice sha256s are in `analysis/s3-assets.md`; the
shapes are in `formats.md` §5.

**What the `assets` verbs round-tripped (each `identical: true`)**:

```sh
PAL=0000,0600,0533,0743,0111,0025,0036,0120,0231,0210,0420,0630,0222,0333,0444,0555
$CLI assets screen $BIN --width 320 --height 200 --planes 4 --layout word-interleaved \
  --offset 0x90D6 --palette $PAL --png assets/screens/title_screen.png --png-roundtrip
$CLI assets screen $BIN --width 320 --height 32 --planes 4 --layout word-interleaved \
  --offset 0x274D6 --palette $PAL --png assets/screens/attract_banner.png --png-roundtrip
#   also 0x260D6 (CONGRATULATIONS! / name entry) and 0x288D6 (SELECT LEVEL / level intro)
python3 - <<'EOF'   # the sound engine region 0x367FC..0x38782 (8 070 B)
d=open('/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin','rb').read()
open('/opt/data/the-st-analysis/rick-dangerous/work/body-project/assets/sound/sound_engine.bin','wb').write(d[0x367FC-0xCB04:0x38782-0xCB04])
EOF
$CLI assets sndh assets/sound/sound_engine.bin --init 190 --exit 0 --play 508 \
  --title "Rick Dangerous" --write assets/sound/rick_dangerous.sndh
```

`assets screen`: 320×200 and 320×32 low-res word-interleaved, 16-colour palette. `assets sndh`:
`init` = 0xBE (`sound_play 0x368BA`), `exit` = 0 (`psg_reset 0x367FC`), `play` = 0x1FC (`sound_tick
0x369F8`); `imageBytes 8118`, `identical: true`. **The container round trip is the witness, not
playability**: `sound_timer_install 0x36BF2` writes the absolute vector `0x36C0E`, `sound_play`
takes a channel-table index in d0 and a replay flag in d1, and the tempo is MFP Timer A — a real
SNDH player + the tracker decode is **#487**.

**What the verbs cannot express (raw slices + documented decode, filed the same turn)**:

- `font_8x8` `0xCC0A..0xEC0A` (256 glyphs × 32 B) and `tiles_level_a`/`b` `0xEC0A`/`0x10C0A`
  (256 × 32 B each): **8 rows × 4 plane bytes**, index `byte<<5`; `draw_glyph 0x3B0CE` /
  `draw_tile 0x3BA74` expand to the high bytes of a 16-px group. `assets tile` refuses width 8
  (word-interleaved) and contiguous-planes is plane-major → **#485**.
- `entity_sprite_frames` `0x1DBDA..0x32BDA` (256 frames × 336 B, 32 px × 21 rows, 16 B/row = four
  big-endian plane longs, no mask field: transparent = all planes 0, mask `~(p0|p1|p2|p3)` in
  `entity_dispatch_draw 0x3CC1E`); frames named by the animation lists `0x38782..0x38C7E` off the
  71 non-empty type records `0x39920`. `assets sprite` is five-field masked groups → **#486**.

**Data (documented by its readers, not pictures)**: `macro_tile_table` `0x14BDA` (256 × 16 B =
4×4 blocks of tile indices, `byte<<4`; renamed from S2's `tile_gfx_8x8`), the 47 sub-screen maps
`0x12C0A..0x14BDA` (8 bytes × 9..73 rows) via the 47 sub-screen records `0x3920C` chained from
`level_defs 0x3D10E`, collision masks `0x3BB0A`/`0x3BC0A` (256 B each), spawn records `0x39DD0`
(523 × 6 B), high-score table `0x3AA12` (8 × 0x1E B), strings/credits, and the sound tables
(`sound_song_table 0x3851E` 9 × 6 B, `0x3730C` note periods 84 words, `0x373B8` 3 × 1 024 B
timer-A PSG table, `0x37FB8` 9 × 10 B instruments, `0x38012` 20 × 13 B effects, `0x38554` 408 B
song streams, `0x386EC` 51-word offsets, `0x38752` 6 × 8 B envelopes, the three timer-effect
streams `0x3FB72`/`0x418DE`/`0x42994`). The cracktro at `0x015864` is TOS console text (`Cconws`),
not a bitmap.

**Re-measured over S2 (revise, never append)**: the font is 8 192 B (256 glyphs), not 4 KB;
`0x14BDA` is a macro-tile index table, not tile graphics; `draw_title_logo` copies 32 768 B
(32 000 + 768 zero pad), not 4 096; the song table is 6-byte records (9 songs), not 12-byte;
`0x3FA8E` and `0x3FACE` hold the same words at reset and `0x3FAAE` is the alternate palette. The
store's evidences were corrected in place (15 fixed, 1 renamed, 17 asset names added → 180 names,
`session --lint` clean); `design/game-revival.md` §4.3/§4.4 and these references carry the same
corrections.

## 4.3 The inputs (S4)

The key map on the live title: `analysis/s4-inputs.md` (measurements), `analysis/s4-keys-title.json`
(the `keys`-shaped ledger), `work/s4-injector/` (the scratch driver + scripts/results). All
addresses are body addresses at base `0x00CB04`; the run is the owner's `05a43357…st` under
`roms/emutos-1.4/etos256uk.img`.

**First: what the tree's instruments do on this disk** (measure it, don't assume it):

```sh
$CLI probe --rom roms/emutos-1.4/etos256uk.img --floppy 05a43357dff2f9ab.st \
  --frames 1400 --no-digest --frames-csv --dir probe0 --peek 1399:3AE16:4
# pc e13ca2 (_stop_until_interrupt, EmuTOS) from frame 2 — the cracktro's Crawcin (TOS console read);
# 0x3AE16..0x3AE18 = 00 at 1399: no input, the game body never starts.
$H boot --floppy 05a43357dff2f9ab.st --frames 1300 --type t --type-frame 1250 --out boot-type
grep -E 'type_frame|type_bytes|frames_to_desktop' boot-type/run.state
# frames_to_desktop=never, type_frame=never, type_bytes=0 — --type is gated on the desktop.
```

**The instrument (landed #490, with #519's conditions)**: S4 measured with a scratch driver outside
the-st (`work/s4-injector/s4inject.csproj` + `Program.cs`, referencing the worktree's
`TheST.Emulator`); the tree now carries the same schedule:

```sh
$CLI keys roms/emutos-1.4/etos256uk.img --floppy 05a43357…st --frames 2400 \
  --scancode 14:1300:1302 --stick 1:80:1700:1701 --peek 1399:3AE16:4 --expect 3C33A:FF:1 --stop-when 3C33C:FF:3
```

`--scancode MAKE:DOWN:UP` and `--stick PORT:LEVELS:DOWN:UP` post the raw schedule on the frame
clock; `--expect`/`--stop-when ADDR:MASK:VALUE`, `--stop-when-pc LO:HI`, `--peek FRAME:ADDR:LEN`
and `--peek-diff <file>` watch the frame boundary. The scratch driver's recipe, kept for the record:

- `Machine(TheST.Machine.Monitor.Colour)` + `LoadRom(emutos)` + `Disk.Drive(0).Insert(DiskImageLoader.Open(st).Media, 0)` + `Start()`;
- `MachineDebugger(machine.Engine, machine.View)` and `RunTo(frame * Ticks.Frame)` one harness
  frame at a time — the ACIA ledger and the vector installs are `debugger.Input.Ledger` →
  `InputKeyMap.FromLedger`, the same views the `keys` verb reads;
- injections at frame boundaries with the instant `machine.Engine.MachineTime`:
  - scancode: `machine.Controllers.Press((byte)make, now)` / `Release(make, now)` — the matrix-cell
    path `KeyInjection.Scancode` uses;
  - stick: `machine.Controllers.Stick(port, up, down, left, right, trigger, now)` — the seam's pad
    path (port 0 reports only while the mouse is off, i.e. after `ikbd_init`'s `$12`);
- the script is a JSON schedule (`scripts/*.json`: `frames`, `events[{frame,kind,make|port+levels,until}]`,
  `peeks[{frame,addr,len}]`) and the output is the `keys`-shaped JSON + a per-frame CSV
  (`pc, machineTime, 0x3AE16..0x3AE18, 0x3C33A, 0x3C33C, 0x3C33E, 0x3C340, 0x3B4AC, 0x3FA42`).
  `dotnet bin/Release/net11.0/s4inject.dll scripts/10-witness.json results/10-witness.json`.

**The measured chain on the title** (`scripts/10-witness.json`, 2 380 frames):

1. scancode `0x14` make at 1300, break `0x94` at 1302 → TOS's handler reads both (`0xE00DC0`) →
   `Crawcin` returns `0x74` → `d7 = -1` → the stub patches `0x6606` at `0x3E204`/`0x3E130`/`0x3E3D8`
   (peek at 1500) → the body runs (`$70` ← `0x3AEE6`, `$118` ← `0x3AE4E` in the ledger).
2. scancode `0x39`/`0xB9` at 1600/1601 → the game's `ikbd_isr` reads them at `0x03AE68` →
   `0x3AE18 = 0x39` → `palette_cheat_toggle` → `0x3FA42 = 0x00FF`, `0x3FACE` = the alternate palette.
3. stick port 1 `0x80` at 1700–1703 → ledger `FF` at `0x03AE68`, `80` at `0x03AEBE` →
   `0x3AE17 = 0x80` → the title loop's `btst #7` (`0x3FB06`) → `game_main` → `level_complete`
   (`0x3C33A = 1`) → `level_start` → `level_load` (`0x3C33E = 8`, `0x3C340 = 0x8B`, `0x3D172 = 0`)
   → **`level_briefing`** (the SELECT LEVEL screen is skipped while `*(u16*)0x3B4AE == 0`).
4. stick port 1 `0x80` at 2100–2103 → the briefing's `0x3D360` → `level_complete` → play.
5. stick port 1 `0x08` at 2200–2225 → `player_update_handler`'s read at `0x3DC80` → `0x3C33E`
   0x08 → 0x0A → … → 0x22 (+2 per call, one call every 2 frames).
6. scancode `0x19` at 2240 → `0x3F978` → zero `0x3AE18` → the wait at `0x3F98C` → `0x3C33E` frozen;
   `0x19` at 2280 → resume.
7. scancode `0x01` at 2320 → `0x3F968`; in run `06` (Esc at 2300, player standing) the attract
   screen drew 9 frames later; in run `10` (player falling) it did not — recorded unresolved.

**Facts to keep straight** (also `formats.md` §5.6): the ledger's `readingPc` is the CPU's prefetch
address at the read boundary (`0x3AE68` for the read at `0x3AE60`, `0x3AEA2` for `0x3AE9A`,
`0x3AEBE` for `0x3AEB6`); `0x3AE16` = port-0 record, `0x3AE17` = port-1 record, `0x3AE18` =
scancode; the Space cheat is level-triggered; `0x3C33A` is the player entity's type word (slot 1 of
`0x3C2EE`, `0x3C33E`/`0x3C340` = its +4/+6), set to 1 by `level_complete` and cleared by
`entities_clear` (which `level_briefing` calls at `0x3D2A0`).

**The scratch driver's `StopWhen` probe is not a witness**: the engine offers the condition only at
some boundaries, so a hit list is phase-dependent (a site the game executes every frame can read 0
hits), and a fired condition leaves the engine paused — the frame loop must
`while (machine.Engine.Paused) { machine.Engine.Resume(); debugger.RunTo(end); }` or the next
`RunTo` throws — while the same boundary re-fires on every resume unless the hit is deduped per
(frame, pc). Use the ledger's reading PCs and the state words at frame boundaries. Keep the script
and the result in separate directories (`scripts/`, `results/`): passing the script's own path as
the output overwrites it, and the run that then prints results is running a file it already rewrote.

## 4.4 The rebuild (S5)

Landed in S5 (#478): `StWriter` (`src/TheST.Emulator/Media/StWriter.cs`, `StReader`'s inverse — a
`.st` is the logical dump verbatim, its length naming a geometry row),
`VolumeWriter.ReplaceFile` (`Analysis/VolumeWriter.cs`, a same-size in-place replace on the file's
own chain, the rest of the volume byte-for-byte, refusals validated before a byte moves), and
`analysis-cli rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]`
(`Analysis/Rebuild.cs`; the harness witness is `check-rebuild`, 39 `  ok  ` rows).

- **Which files a project maps to**: every volume entry whose 8.3 name equals the project's source
  name from its `project.json` (`prg.name` / `rom.name`, case-insensitive, any directory) — the
  `RICK.PRG` project replaces `RICK.PRG` **and** `AUTO/RICK.PRG` — or exactly one entry with
  `--path <volume path>`. Untouched files are read back through a fresh volume and reported
  `preserved[]`; `replaced[]` reports `originalSha256` / `compiledSha256` / `rebuiltSha256` and
  `equal`.
- **The envelope**: one JSON object (`ok`, `verb`, `equal`, `kind`, `sourceName`, `compiled`,
  `geometry`, `image{bytes,originalSha256,rebuiltSha256,equal}`, `replaced[]`, `preserved[]`), no
  host paths; `ok:true` when the rebuild ran, `equal` when the bytes and the image equal the
  originals; exit 1 when `equal:false` (like `compile --verify`); `--write` is the image
  destination (`--out` stays the CLI payload); a refusal throws and is `ok:false` (exit 1) before
  anything is written.
- **The witness on the owner's image** (`$CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli`,
  `IMG=/opt/data/the-st/store/05a43357dff2f9ab.st`, `R=/opt/data/the-st-analysis/rick-dangerous`):

```sh
$CLI rebuild $R/work/rickdat-project --image $IMG --write $R/work/rebuild/step1.st
$CLI rebuild $R/project --image $R/work/rebuild/step1.st --write $R/work/rebuild/step2.st
```

  Step 1 replaces `RICK.DAT` (99 762 B, 98 clusters, `f5d3676b…`) and preserves `AUTO/RICK.PRG`,
  `RICK.PRG` (198 B, `ab932481…`) and `RUN.S` (463 B, `74e632a2…`); step 2 replaces both
  `AUTO/RICK.PRG` and `RICK.PRG` and preserves `RICK.DAT` and `RUN.S`. Both envelopes report
  `equal: true` and the image sha256
  `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580` on both sides
  (`sha256sum step1.st step2.st` = the owner's hash, 368 640 B each).
- **The machine witness**:

```sh
$CLI probe --rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames 1400 --no-digest \
  --dir probe --peek 1399:3AE16:4
$H boot --floppy <image> --frames 1300 --out boot
```

  Original and rebuilt: `pc e13ca2`, 12 410 921 instructions, machineTime 897 433 584;
  `peek@1399 03ae16: 00000000`; boot `machine_time=833331184`, `instructions=12384375`,
  `interrupts=6503`, `exceptions=8900`, `bus_cycles=26940717`, `disk_commands=272`,
  `disk_fdc_track=23`, `frames_to_desktop=never`, `face_desktop=6072`, `type_frame=never`,
  `type_bytes=0`, exit 2 on both (the cracktro waits for a key, §4.3).
- **Recorded limits**: `rebuild` writes `.st` only (`.msa`/`.stx` writes are `MsaWriter`/`StxWriter`
  but the verb does not dispatch on the container) and replaces same-size only (a size change is
  refused by name; it would need cluster allocation and a FAT/directory rewrite).

**Two traps measured in S5**: walking every entry of the tree to collect `preserved` files must
skip directories (`Volume.ReadFile` refuses one: the first run said `'AUTO' is a directory`); and
`rebuild`'s `--out` is the CLI payload, not the image (use `--write`).

## 4.5 The guide (S6, #496)

Written outside `the-st` under `/opt/data/the-st-analysis/rick-dangerous/guide/` (`README.md` +
`01-boot-and-memory-map.md` … `10-open-questions.md`; 11 markdown files, 1 451 lines; plus its
self-contained HTML edition, §4.6). The recipe:

- **`README.md` first** sets the citation rules: body addresses at base `0x00CB04` (file offset
  in `work/body-015C5A.bin` = address − `0xCB04`), loader addresses (`RICK.DAT`, base
  `0x0157D4`) named as such and never mixed with body addresses; a citation is a function + its
  address (`statements.c`), a declaration + its address (`decl/declarations.c`), a
  data-vocabulary name + its address (the store), or a bare address; each paragraph is marked
  *(static)* or *(measured)* with the run named.
- **Write from the C and the tables, not from memory**: read the condensed `statements.c` in
  slices; pull every data table straight from `work/body-015C5A.bin` at `addr − 0xCB04` with a
  scratch Python (`struct.unpack` big-endian words/longs; decode a table's rows before
  describing them). Record the fields the code actually reads and say so.
- **When a citation's address is a measured PC** (S4's ledger reading PCs `0x03AE68` /
  `0x03AEA2` / `0x03AEBE`, the install pc `0x03AE36`, EmuTOS `0xE00DC0` / `0xE082CA`): cite it
  as the ledger's reading PC and resolve the instruction from `statements.c` — the prefetch PC
  is not an instruction address.
- **The checker**: `work/guide-citations.py` (scratch, no ticket) reads the guide and prints
  `address tokens / name+address pairs / symbol mentions / unresolved` (S6: 1 659 / 517 / 83 /
  0). It must separate: small constants (not addresses), the measured PCs (resolve in
  `analysis/s4-keys-title.json` + `work/s4-injector/results/*.json`), and C addresses
  (literals/instructions in `statements.c`; blob ranges in `declarations.c`; the loader
  projects). A `name 0x…` pair is checked against the project/store address; a name that is
  both a function and a variable (`bonus_timer_tick` `0x3DA14` / `0x3DA06`) must be cited by
  address with the store name in prose; a blob's exclusive end or an out-of-image header value
  is a value (`…h`), never `0x…`. The one retracted name quoted (`level_complete_flag`) is
  allow-listed as a retraction.
- **Settling an open live question** (S4's "movement after the second P"): add a script to the
  S4 scratch driver (`work/s4-injector/scripts/s6-pause.json`, same event timeline as
  `10-witness.json` plus frame `peeks` of the candidate words) and run
  `dotnet bin/Debug/net11.0/s4inject.dll scripts/<s>.json results/<s>.json` (~5 min for 2 340
  frames in Debug, not 30 s). The peek series (`0x3DB1A` 0x00FF at 2241, `0x3DB04` 0xFF at 2281,
  x +3/call) plus the C settled it: the death request waits behind the P pause.
- **Store edits** (a name revision, an evidence correction, a missing data name): edit the
  analyses JSON, then `session … --lint` (clean, note the count) and `./verify` on the project
  (`equal: true`); no source byte moves. S6: 180 → 181 names (`spawn_records` added,
  `level_complete_flag` → `player_type_word`, `score_state` evidence).
- **What the S6 sitting changed in the old picture** (put them in `formats.md` §5.7): five
  level records (epilogue at `0x3D15E`), the 74-entry handler table, the three HUD counters
  `0x3CF16`/`0x3CF18`/`0x3CF1A`, the `POOKY999` → `0x3B4B0` select cheat, the pending `0x3DB1A`.
- Docs-only landing: sources identical (`ls-tree | sha256sum` on both sides),
  `scripts/validate.sh` not owed/not run, `src/TheST.Machine` untouched, four projects'
  `./verify` `equal: true`, the quick readings re-taken on the fresh worktree.

### 4.6 The self-contained HTML edition of the guide

Built after S6 landed (the 12th file of the guide): one self-contained HTML file next to the
markdown (`guide/rick-dangerous-guide.html`, 605 KB, no external requests) with the markdown
converted and the title's graphics decoded from `work/body-015C5A.bin` as embedded previews. The
scratch scripts live in `/opt/data/cache/scratch-html/` (`make_images.py` → `img/`, then
`build_html.py` → the HTML) — scratch is pruned, so rebuild them from this recipe if gone; write
scripts to a file and run `python3 <path>` (heredoc edits get approval-blocked).

- **Markdown → HTML**: python `markdown` with `tables`, `fenced_code`, `attr_list`, `sane_lists`,
  one pass per chapter; post-process to assign deterministic ids (`h1` → `ch-NN`, `h2` →
  `ch-NN-sK`, `h3` → `ch-NN-sK-M`) because the guide's own headings are not unique across files;
  wrap every `<table>` in a horizontal-scroll div; classify `<code>` spans (pure `0x…` → address
  colour, anything with `0x…` → citation colour). Build the TOC server-side so the DOM is final
  before any JS runs.
- **A wrapped markdown line starting with `#<digits>` is parsed as an H1** (e.g. `#487; the …` at
  the start of a line) — it steals a chapter id, splits a paragraph and inflates every heading
  count. `grep -n '^#[0-9]' guide/*.md` before building; reword so the issue number does not start
  a line (e.g. `issue #487; …`). After building, assert `<h1>` count = chapter count + hero and
  that no id repeats (11 `<h1>` for hero + 10 chapters).
- **Decoding previews from the body image** (base `0x00CB04`):
  - palette: 16 big-endian words `$0RGB`; convert with **`n * 0x22` per 3-bit channel** — that is
    the S3 PNG round-trip's scaling (`255//7` rounds differently and fails the pixel compare).
    Titles/banners use the default palette `0x03FA8E`; assert the decoded title equals the S3
    `assets/screens/title_screen.png` pixel data before embedding.
  - screen (word-interleaved, 320×200 = 32 000 B, banners 320×32 = 5 120 B): each row is 8-byte
    groups; group `g` holds plane p at bytes `g*8 + p*2` (high byte = left 8 pixels, low byte =
    right 8), pixel bit `7 - (x % 8)`, colour = plane bits 0..3.
  - glyph/tile (32 B): 8 rows × 4 plane bytes, bit 7 leftmost, colour = plane bits; glyph 0 `0x0A`
    bullet, `0x0B` dynamite, `0x0C` life (the HUD counters).
  - entity frame (336 B): 21 rows × four big-endian 32-bit planes (16 B/row), bit 31 leftmost,
    colour 0 = transparent (paint the panel colour).
  - sub-screen map: 47 records at `0x3920C` (word tileset selector, long map ptr, long exit ptr,
    long spawn ptr); rows = `(next map ptr − ptr) / 8`, the last map ending at `0x14BDA`; each
    byte indexes `macro_tile_table` `0x14BDA` (16 bytes = 4×4 tile indices) and the tile pixels
    come from `tiles_level_a` `0x0EC0A` / `tiles_level_b` `0x10C0A` (index `byte << 5`). Maps
    0–8 level 0, 9–19 level 1, 20–37 level 2, 38–46 level 3 (the epilogue record reuses sub 0).
- **Embedding**: base64 `data:image/png;base64,…` URIs in `<img>`; do **not** put
  `loading="lazy"` on data-URI images — a JS completeness check reports them `complete=false /
  naturalWidth 0` until scrolled, and print/PDF capture can miss them. Verify all images:
  `Array.from(document.images).filter(i => !i.complete || !i.naturalWidth).length === 0`.
- **A working Download button in a file:// page**: capture
  `'<!DOCTYPE html>\n' + document.documentElement.outerHTML` in a script at the end of `<body>`
  into a `const SRC` *before* any scroll-spy/DOM mutation, then on click save it as
  `new Blob([SRC], {type:'text/html'})` via a temporary `<a download>`. Escape the closing
  `</script>` inside the template string.
- **Verify locally in the browser**: serve the guide's directory on localhost
  (`python3 -m http.server 8765 --bind 127.0.0.1`, `background=true`) and open
  `http://127.0.0.1:8765/rick-dangerous-guide.html` — a `file://` URL can hit the harness's policy
  block. Set a desktop viewport with
  `cdp('Emulation.setDeviceMetricsOverride', width=1400, height=950, deviceScaleFactor=1, mobile=False)`
  (use `time.sleep`, not `sleep`), screenshot the hero and each gallery, and check image
  completeness, unique ids and table count. Kill the server when done.
- **When the build surfaces stale guide text, fix the markdown and keep the quoted counts true**
  (the record quotes file and line counts; edit within the same line count or update the record).
  S7 did this once: the guide's `README.md` carried the pre-S6 "180 names, 180 accepted" line
  against the store's 181 — corrected to 181 in the markdown, then the HTML rebuilt so both say
  the same thing; the citation checker still printed 0 unresolved.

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
  `L_…`) and its `d_XXXXXXXX` data declarations are C identifiers: use the deterministic CLI verbs
  (`rename <project> <old> <new> [--scope <function|struct>] [--store <dir> --evidence <text>]`, and
  `retype <project> --address <addr> --name <name> --type <T>|--struct <Name> [--count N]
  [--until <literal>]`), each of which rewrites the declaration and every use, keeps comments and
  listings, and proves `compile --verify` `equal: true` before writing — or make the same edit by
  hand in both `decl/declarations.c` and `src/statements.c` and run `./verify` after it; names and
  types are free, the bytes decide. Rename a `d_` blob only when its extent is the named object (S2
  renamed 11: `game_header_block`, `sound_channel_table`, `sound_engine_state`, `highscore_text`,
  `gameplay_state`, `level_names`, `tile_collision_masks`, `score_state`, `mission_text`,
  `saved_player_state`, `palettes`); a named variable inside a larger blob keeps its numeric literal
  until `retype` splits the view around it. S2 renamed 93 functions and re-ran `./verify`:
  `equal: true`. Evidence comes from the statements: hardware registers (`$FFxxxx`), trap annotations,
  string content, callers/callees, table indexes; a guessed name stays unimplemented until a body
  fact supports it.
- Assets: the cracktro "screen" is **TOS console text** (the loader entry's `Cconws` string at
  `0x015864`); it is not a bitmap asset. The real assets come from the game body at `0x00CB04` —
  S3 measured them (`§4.2`, `formats.md` §5): four screen PNG round trips, the sound engine
  wrapped in SNDH, and the font/tilesets/macro tiles/maps/entity frames/sound tables documented
  (the three shapes the `assets` verbs cannot express are #485/#486/#487). The store's
  asset-name corrections and additions (S3: 180 names) stay in the store; the C's `d_0000CC0A`
  blob keeps its numeric name because the 170 960-byte extent is not one object.
- Inputs: `keys` maps the reading PCs; the game's own read sites (S4).
- Rebuild (landed S5, #478): `analysis-cli rebuild <project> --image <image.st> [--write <out.st>]
  [--path <volume path>]` — the commands and readings are in §4.4; the packed `RICK.DAT` project at
  base `0x0157D4` and `project/` (`RICK.PRG`, base `0x0001C000`) chain to the owner's image
  sha256, so the rebuild needs no packer for byte-identical files. Run `./verify` on a project
  first (`equal: true`) — the rebuild compiles the same C.
- Guide: S6 wrote the mechanics document cited into the reversible C — see §4.5 for its shape,
  citation rule, checker, the driver-with-peeks recipe and the store revisions it made; it lives
  in `the-st-software` `revivals/rick-dangerous/guide/` (17 markdown files, `img/`, `audio/`), its
  citations are graded by the tree's `analysis-cli check-citations`, and its self-contained HTML
  edition (`guide/rick-dangerous-guide.html`) is the 2026-12-22 build per §4.6 (no builder in the
  tree yet, #565). The guide was rewritten for a human reader (#505) — §4.9.


## 5.1 The v2 migration and the naming passes (#554–#560)

After the store and the guide checks landed, the two shipped projects were migrated to the ruled
v2 notation (#554 EmuTOS, #555 the four Rick Dangerous projects, #556 the body's shared structs and
tables) and the body was swept by four naming passes (N1 #557 boot/screens/input/sound, N2 #558
levels/exits/collision/scroll, N3 #559 the cast, N4 #560 the player/score/lives/high scores). The
body is now 132 functions, 4 563 statements, its 678-name store, all four `./verify` equal, no
`field_` placeholder.

- **The migration order**: `decompile` (v2 only; the legacy emitter and `--notation old` were
  deleted by the #669 contraction), `compile --verify` on the project, then `rename`/`retype` in
  slices; every shipped project is v2. The full v2 syntax is
  `the-st-disk-analysis/references/reversible-c.md` and `design/analysis-toolchain.md` §5.5.
- **A naming pass** is `the-st-analysis-toolchain/references/naming-passes.md` — read it before a
  pass: the function set, the name table with its evidence, the CLI driver log, the scratch probe
  (`scripts/apply-v2-edits.py`), the store rows corrected in place, the guide sweep and the drift
  check. The traps index below and that file carry the measured spellings.
- **The store is a second oracle**: `session --store store --lint` (a copy holding only the
  analysis documents), 678 names `5a25d38d…` on the #560 tip; `--derive` rows tie a project's body
  or PRG bytes to the spool's document.
- **The readings move with every pass**: quote the run's own counts (`check-reversec` 147,
  `check-citations` 15, `check-lowering-table` 17, `check-assets` 113, `check-sound-record` 33,
  `check-sound-render` 24, `check-probe` 49, `check-trace-diff` 34 on the #561 tip, 2026-12-27 — re-build
  `tools/validation-harness` explicitly before quoting them).

## 4.9 The guide for a human reader (#505, 2026-12-22)

The owner's six rules and the recipe are `guide-writing.md`; the book's front door is
`00-manual.md`, the one-page manual for the player (`guide-writing.md` "The one-page manual"). The measurement landed in
`design/game-revival.md` §4.8: the book is 17 markdown files, 2 387 lines (`README.md` +
`01-the-game.md` … `15-open-questions.md`), `img/` (65 files), `audio/` (three clips + the SNDH)
and `rick-dangerous-guide.html` (2 602 212 B). The clauses that bite twice:

- **The walkthrough is generated, never typed** — read the sub-screen records (map pointer →
  rows, exit table → side/row/next, spawn list → census by type) and write the file.
- **The excerpts are verbatim** — `excerpt.py <function>` from `statements.c`; add only comments
  and `/* ... */` elisions.
- **The audio is the emulator's own output** — a scratch dotnet console on `Machine.Sound`,
  `Sound.BlockFirstTick/BlockCount/Block`, `BlockResampler`; a per-frame log of `*0x36BF1` (the
  sound id) and `0x36BEE` (the state byte) gives the clip boundaries; cut with numpy, encode with
  ffmpeg `libmp3lame` mono 64 kb/s. **Measured**: the title tune is song 4 (id 5, replay 1),
  2 963 frames / 59.3 s, loops; the South America tune is song 0 (id 0, replay 0), 814 frames /
  16.3 s, stops; **effects are ignored while a song plays** (`sound_play`'s effect branch returns
  when the state byte is 1). The channel table `0x36AF4` (29 × 8 B: command, parameter, stream):
  ids 0–3, 4, 5, 6, 7, 27 = songs 0–3, 7, 4, 5, 6, 8; 8, 10, 19 = timer-effect streams; the rest =
  the 20 effects.
- **The HTML builder** is `build_html.py` in scratch (see `guide-writing.md` for its pieces);
  the checker reads 17 files and prints **201 / 0 / 289 / 0** (`analysis/s8-guide-citations.txt`).

## 6. Each sitting's deliverables

- the witness rows of its slice (see `witnesses.md`), the CLI artefacts saved under the project's
  `analysis/` and its `work/body-project/assets/` when the sitting is S3 (screens PNGs, sound
  extracts, raw slices);
- the process doc (`design/game-revival.md`) and skill updated with what it measured;
- the sitting's after-record `docs/handoffs/the-st-<ticket>-after-<slug>.md` (one docs commit);
- the next sitting's ticket **filed and claimed** (`gh issue edit <n> --add-assignee @me`) and its
  brief `docs/handoffs/the-st-<next>-<slug>.md` committed beside it — one file per ticket, no
  second slug; the campaign's last sitting files none (it closes the campaign ticket with the
  graded table and recites the follow-on tickets);
- missing tooling filed (see `tooling-gaps.md`); the batch route is a JSON payload per issue —
  `{"title":"…","body":"…\n…"}` in a scratch file, `gh api --method POST
  repos/<owner>/<repo>/issues --input <file> --jq '.number'`, then `gh api --method PATCH
  repos/<owner>/<repo>/issues/<n> -f 'assignees[]=<login>'` — never a heredoc body (the command
  guard refuses it mid-turn).
