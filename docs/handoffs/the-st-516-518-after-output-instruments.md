# the-st — #516/#518 after: the output instruments — the PSG to a WAV, a tilemap to a PNG

> **Closing state written 2026-12-23; merged as `ed4bab4e` on `main`** (PR #532; branch
> `516-518-output-instruments`: `6494db0a` #516, `188711dc` #518, `255087f6` the merge of
> `origin/main` `e99e731f` (#517's landing), `99c8996b` this record and the brief; PR #532's merge
> commit is `ed4bab4e`). The graded numbers were taken on `255087f6` (clean committed tree;
> `scripts/validate.sh` stamp `runs/20261223T075520Z`). **Merged-tree proof**: the source tree
> (`src`, `tools`, `tests`, `*.sln`) hashes `425999fb990c3f70cb9ad3e2` on `255087f6`, on `99c8996b`
> and on the merged tip `ed4bab4e` alike, and `src/TheST.Machine` + `src/TheST.Host` +
> `src/TheST.Emulator/Host` hash `660105d6d8fd0995` on both sides of the merge. Tickets
> **#516** and **#518** are closed by the merge. `date -u` = 2026-12-23T08:45Z. **Session**:
> analysis toolchain only — `src/TheST.Machine`, `src/TheST.Host` and `src/TheST.Emulator/Host`
> unchanged against `origin/main` (diff empty, tree hash `660105d6d8fd0995` both sides), no new
> package, both builds `0 Warning(s), 0 Error(s)`, harness project 0/0 in both configurations,
> `scripts/check-layers.sh` PASS (16 ok), **no bless owed**.

## 1. What landed, by slice

| slice | commit | files | what it is |
|---|---|---|---|
| **#516** `sound-record` | `6494db0a` | `src/TheST.Emulator/Analysis/Sound/{Wav,SoundRecord,SoundRecordCommand}.cs`, `Analysis/Cli.cs`; `tools/validation-harness/{CheckSoundRecord.cs,Program.cs}`; `scripts/validate.sh`; `design/analysis-toolchain.md` §6/§7.1/§9, `design/game-revival.md` §5; `.hermes/skills/the-st-analysis-toolchain/references/assets-and-inputs.md`, `.hermes/skills/the-st-game-revival/references/tooling-gaps.md` | the verb, the RIFF/WAVE writer and reader, the run; new Debug-only `check-sound-record` (33 `  ok  `) and its `validate.sh` row; docs |
| **#518** `assets map` | `188711dc` | `src/TheST.Emulator/Analysis/Assets/AssetsCli.cs` (`AssetMap`, `IntOrHexOption`, `HexOrDecimalOption`); `tools/validation-harness/CheckAssets.cs` (`TileMap`, +10 rows 54 → 64); `design/analysis-toolchain.md` §6/§7.1/§9, `design/game-revival.md` §5; the two skill references | the sixth `assets` kind; the map witness; docs |
| **merge #517** | `255087f6` | `Cli.cs` (usage list and switch), `design/game-revival.md`, `tooling-gaps.md` | merge of `origin/main` `e99e731f`: conflicts resolved keeping both sides (the verb list carries `sound-record`, `check-citations` and `excerpt`; the two registers keep #517's and #516/#518's landed rows); `check-citations` 15 `  ok  ` after the merge |
| docs | `99c8996b` | `docs/handoffs/the-st-516-518-after-output-instruments.md` (this file), `docs/handoffs/the-st-516-518-output-instruments.md` (closing state) | after-record, closing brief |

### #516 — `analysis-cli sound-record`

`analysis-cli sound-record --rom <file> [--floppy <file>] [--frames N] [--from-frame F] [--rate Hz]
--wav out.wav [--log out.json] [--peek FRAME:ADDR:LEN]…`

- `SoundRecord.Run` boots the machine as `probe`/`run` boot it (`Machine`, `LoadRom`, drive A,
  `Start`, `new MachineDebugger(machine.Engine, machine.View)`), steps frames with
  `MachineDebugger.RunTo(frame × Ticks.Frame)`, and after each recorded frame pushes the latest
  committed block **only when `Sound.BlockCompletions` advanced** (`Sound.BlockFirstTick`,
  `Sound.BlockCount` entries, the whole `Sound.Block` span) through `BlockResampler(rate)`, draining
  `Take` to zero. `Wav.Write` writes PCM 16-bit at `--rate` (default 44 100) with **two channels**.
- **The channel rule — stereo, the block's own pair.** `Sound.Block` is 16-bit signed stereo
  interleaved; the WAV carries both channels as they stand (`channels: 2`, `channelRule: "stereo"`
  in the payload; the check asserts both channels carry the tone, 0 differing pairs, and the
  interleaved length). Nothing is summed, halved or decimated (every other entry would be the left
  channel alone at half power).
- `--log` writes a JSON array of one object per recorded frame `{frame, blocks, samples, peeks}`:
  `blocks` is `Sound.BlockCount` of the block pushed that frame (0 when no completion), `samples`
  the output samples produced, `peeks` the `--peek` answers as `{address, bytes}` hex.
- `--out` stays the CLI's payload file (the generic pre-parse consumes it; the stdout envelope is
  `{ok, verb, outBytes}`); the recording path is `--wav`, the log `--log`.
- `Wav.cs` is the writer and a validating reader (RIFF size, `fmt ` 16 PCM 16-bit, block align, byte
  rate, `data`); `Wav.Read` refuses a mutated RIFF size (asserted in the check).

### #518 — `analysis-cli assets map`

`analysis-cli assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>]
[--tile-width N --tile-height N] [--planes 4] --map <offset> --cols <n> --rows <n> [--cell 2]
[--index-mask M] [--scale 1] [--palette <16 words>] [--png <path>] [--png-roundtrip]
[--rows-out <path>]`

- Tiles read through `Tiles.Decode` (no second decoder) in the layout the geometry names. The tile
  shape is derived from `--tile-bytes` and the layout — 8 px wide for `plane-byte-rows` (one byte a
  plane a row), 16 for `word-interleaved`/`contiguous-planes`; height = `tile-bytes ÷ (width ×
  planes ÷ 8)`; `--tile-width`/`--tile-height` override; the geometry must equal `--tile-bytes`.
  Tiles available = `(file.Length − tilesetOffset) ÷ tileBytes`.
- Cells are big-endian `--cell` bytes (1..4, default 2); the tile index is `value & --index-mask`
  (default the cell's full width). A cell naming a tile past the tileset is refused with its
  `(col,row)` and index.
- The `cols × rows` grid composes into a `PlanarImage` at `--scale` (pixels replicated), written
  through `PictureAsset`/`Png` (`--png-roundtrip` re-reads the PNG's `tEXt` metadata and pixels and
  refuses a mismatch). `--rows-out` writes one text line per cell row, the masked tile indices as
  `2 × --cell`-digit uppercase hex, space-separated.
- **The ask names `--rows` twice** (`--cols <n> --rows <n>` and `[--rows rows.txt]`): the count is
  `--rows <n>`, the text file is **`--rows-out <path>`** (design doc §7.1, the skill, commit message).
- The usage line and the unknown-kind error name `map`; `--tileset`/`--map`/`--tile-width`/
  `--tile-height`/`--index-mask` accept `0x…`/`$…` hex (the other numbers are decimal).

## 2. Witnesses, before and after

| witness | before | after |
|---|---|---|
| `check-sound-record` (new, Debug harness) | — (did not exist) | **33 `  ok  `**, `check-sound-record PASS`, ~8 s |
| `check-assets` | 54 `  ok  ` | **64 `  ok  `** (+10 rows, `TileMap`) |
| `check-volume` / `check-disasm` / `check-reversec` / `check-st-calls` | 64 / 50 / 102 / 48 | 64 / 50 / 102 / 48 (unchanged) |
| `check-rebuild` / `check-probe` / `check-trace-diff` | 39 / 42 / 18 | 39 / 42 / 18 (unchanged; `check-probe` 37.8 s under load, not a change) |
| `check-citations` (from #517, merged in `255087f6`) | — | 15 `  ok  ` |
| `scripts/check-layers.sh` | PASS (16 ok) | PASS — Host → Emulator → Machine, no edge up, no web stack below the Host |
| `TheST.sln` Debug & Release | 0/0 | 0/0 |
| harness project Debug & Release | 0/0 | 0/0 |
| `scripts/validate.sh` | — | **PASS**, stamp `runs/20261223T075520Z` on `255087f6` |

The sharpest proof: `check-sound-record`'s `blocks` row is two-sided — each log row's `blocks` is
compared against a plain `Machine` run's own `Sound.BlockCount` at the same frame boundary
(`5008,5008,…`), so the log cannot be a hard-coded number; and `check-assets`'s `TileMap` composes
the expected 3 × 2 picture from its own two tiles and compares sha256, then reads the PNG back
through `Png.Read` index for index.

**Mutated expectations, observed red and restored:**
- #518: expected rows text mutated to `"0000 0002 0000\n0001 0001 0000\n"` → `check-assets` exit 1,
  **1 FAIL** (`assets map --rows-out writes one text line per cell row…`), restored → 64 `  ok  `.
- #516: `RasterEntries = 5_000` (the trap's wrong number) → `check-sound-record` exit 1, **4 FAIL**
  (`blocks` row, chip-reading row, `--from-frame` rows, 4 × 5 008 row), restored → 33 `  ok  `.

**Fixture numbers quoted from the checks' runs:**
- `check-sound-record`: tone fixture 8 frames at 44 100 Hz → WAV 28 316 B, 7 068 sample frames
  (`N × rate / 50 = 7 056`, within one block's 882), non-zero L and R (3 521 each, peak 15 458),
  0 differing pairs; 8 log rows, `blocks` 5 008 each, the frame-5 peek `000500` → `67FF`; silent
  control 7 068 sample frames all zero; `--from-frame 5` over 8 frames → 4 rows, 3 534 sample
  frames; `drops 0`; two runs byte-identical (28 316 B WAV, envelope
  `{"ok":true,"verb":"sound-record","outBytes":200}`).
- `check-assets` `TileMap`: 48 × 32 × 4 word-interleaved, composed `indicesSha256`
  `f2eeb6a9…c8db4138`, PNG 351 B sha256 `aacbf869…dd55dc4a` (`identical: true`), rows text
  `0000 0001 0000\n0001 0001 0000\n`, `--scale 2` → 96 × 64 PNG 408 B, `--index-mask 1` →
  `$8001`/`$8000` read as tiles 1/0, refusals (cell past the tileset, missing `--tileset`,
  `--cell 5`, unknown kind naming `map`).

### The gate, as it stands

`TMPDIR=/opt/data/cache/scratch-516 bash scripts/validate.sh` on `255087f6` (clean committed tree),
stamp `runs/20261223T075520Z`, **PASS** (the closing block names G1/G2 green on the synthetic trace
and on EmuTOS's own boot, G3 silent, G4, G5, G6, G8, G7, the stores, the witness and the host rows;
TOS 1.62 skipped as user-supplied). Rows: `assets: 64 assertions`, `sound-record: 33 assertions`,
`citations: 15 assertions`; the other counts as §0. G8: `10.99 ms a frame of 20.03 (budget 11.50,
9.98 on the desktop) — n 1399, 68221.3 pops a frame (2.36 a bus cycle)`. G1 on the boot:
`8 407 824 digest words, identical`; G2 identical to G1's stream; G9's two typed runs byte-identical;
L1 `15 021 467 instructions retired`.

**A red G8 before it, and why it was the host's (kept, not dropped):** the first gate run on the
pre-merge tree (`188711dc`, stamp `runs/20261223T070333Z`) had every row green except
`G8: 12.25 ms a frame (budget 11.50, 11.10 on the desktop) — n 1399, 68221.3 pops a frame`. Four
other sessions were running gates on the box at the same time (two of them two `validate.sh` each:
`/opt/data/the-st-wt/490-input-inject` and `/opt/data/the-st-wt/492-braindamage-after-3d`), and the
untouched parent alone (`e99e731f` in a scratch worktree, the same command, `pops a frame
68221.3`) read **11.89 ms** — over the budget with no child in the comparison; the other sessions'
own gates read 13.01 (`485-487`), 12.91 (`490`) and 16.24 (`450-451`) the same hour. The box went
quiet for the second run, which read 10.99 ms. The machine source is byte-identical to the parent,
so the absolute row is the host's reading in both directions.

## 3. Traps that were real (for the next session)

1. **The block's stereo, and `Push` wants `entries × 2` shorts.** `Sound.Block` is the published
   buffer of `BlockEntries × 2` shorts; `BlockResampler.Push(firstTick, Sound.Block, entries)` reads
   `entries` interleaved pairs out of the span. `Sound.Block[..Sound.BlockCount]` (the brief's
   shorthand) would slice half a block — pass the whole span (or `[..entries * 2]`) with
   `entries = Sound.BlockCount`.
2. **The reset field is 60 Hz (534 416 ticks), shorter than `Ticks.Frame` (641 024).** A bare
   fixture that does not select the 50 Hz field (`$FF820A = 0x02`; host `SyncLatchWrite(0x02, 0)`)
   gets the block turned over mid-harness-frame and `Sound.BlockCount` reads partial counts (526
   entries in the first try) — TOS sets 50 Hz early in a real boot.
3. **A guest that writes only the PSG records silence on this machine.** The LMC1992 gates the PSG
   (`LmcPsgPasses` needs the selector `INPUT1`) and powers up at −80 dB: the fixture programs the
   LMC through the Microwire (`$FF8924` mask `$0FFE`, then `((command << 1) | 1)` to `$FF8922`,
   selector 1, volume 40, faders 20, tone 6; 32 `dbra` iterations spaced past the 512-tick shift).
4. **`--out` is the CLI's payload file for every verb but `extract`.** `sound-record --out out.wav`
   writes the JSON payload there; the recording path is `--wav` (the brief's own parenthesis says
   so; ticket #516's example line read `--out out.wav`).
5. **`--rows` is named twice in #518's ask.** The grid count is `--rows <n>`; the text rows file is
   `--rows-out <path>`; a dictionary keyed by option name cannot hold both.
6. **Tile geometry is not an option the ask names.** Derived from `--tile-bytes` + layout
   (plane-byte-rows ⇒ 8 px wide; word-interleaved/contiguous ⇒ 16), overridable by
   `--tile-width`/`--tile-height`; the geometry's `DataBytes` must equal `--tile-bytes`.
7. **`sound-record` costs ~0.13 s/frame on a shared box** (`MachineDebugger.RunTo` observes the
   bus/FDC/ACIA ledgers): 1 400 frames took 3m08 and 201 recorded frames = 4.03 s of audio. Budget a
   tune's recording in minutes; the scratch console paid the same cost.
8. **`check-sound-record`'s prefix is `^  ok  ` (two spaces)**; `validate.sh`'s sound row uses
   `'   ok '` (three spaces) — a copied row with the wrong pattern prints `0 assertions` beside a
   green PASS.
9. **G8 on a shared box reads the box.** With sibling Debug boots running, the same commit read
   12.25 ms against the 11.50 budget and the untouched parent 11.89 ms; quiet, 10.99 ms. The
   `pops a frame` (68 221.3) is unmoved in every reading — quote it beside the ms and name what
   else was running before calling a red row a regression.

## 4. What the session found beside the tickets, with disposition

- **#517 landed while this branch was open** (`e99e731f`, the sibling brief's A1): merged into the
  branch as `255087f6`, conflicts in `Cli.cs`'s verb list and in the two registers' adjacent rows
  resolved keeping both; `check-citations` 15 `  ok  ` holds on the merged tree. Fixed in `255087f6`.
- **#485–#487 at closing time**: not yet on `main`; a sibling session holds their commits
  (`a414d974` #485, `a083e5e0` #486, `84794479` #487) in `/opt/data/the-st-wt/485-487-asset-decoders`.
  `assets map` reads tiles only through `Tiles.Decode`, so `--layout plane-byte-rows` becomes
  available with #485's landing and needs no change here; verified by cherry-picking `a414d974` in a
  scratch worktree: the CLI builds 0/0 and the map of §5 renders. No ticket filed — #485's own brief
  carries its landing.
- **#519 / #490** (the injection instrument and the run conditions): the remaining frontier on this
  register row; not this ticket's (`sound-record` has no injection option by its ask).

## 5. External acceptance (not committed)

### #516 — the owner's image

- `05a43357dff2f9ab.st` under `roms/emutos-1.4/etos256uk.img`, `sound-record --frames 1400
  --from-frame 1200 --rate 44100 --wav boot-1200-1400.wav --log boot-1200-1400.json --peek
  1300:36BEE:1 --peek 1350:36BEE:1 --peek 1400:36BEE:1`. 201 recorded frames, `blocks` 5 008 each,
  177 566 sample frames (4.026 s, 710 308 B), all samples zero; `ffprobe`: `pcm_s16le`, 44 100 Hz,
  2 channels, 16-bit, duration 4.026440 s; the sound state byte `$36BEE` reads `00` at frames 1300,
  1350 and 1400 — the cracktro waits for the title's `t` key and emits nothing. Kept at
  `/opt/data/the-st-analysis/rick-dangerous/work/sound-record/`.
- **The tunes cannot be started by the verb alone**: the title body begins on the `t` scancode at
  frame 1300 (S4) and `sound-record` has no injection option — the injection schedule is #490's
  instrument, which the brief names as the later combination. The two tune clips therefore remain
  S8's injected scratch recordings (the same `BlockResampler` path): title tune 2 963 frames =
  59.33 s (`ffprobe` 59.331633 s), level-1 tune 814 frames = 16.30 s (`ffprobe` 16.301474 s).

### #518 — sub-screen 0 of the body image

- Source `/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin` (base `0x00CB04`). The
  sub-screen 0 record at `0x3920C` has selector word 0 (`tiles_level_a`, body offset
  `0xEC0A−0xCB04 = 8454`), map pointer `0x12C0A` (15 rows of 8 macro-tile indices, the next map at
  `0x12C82`), exit table `0x39214`, spawn list `0x3921A`. The title's macro-tile table (`0x14BDA`,
  16 B = 4 × 4 tile indices per macro) was expanded in a scratch step
  (`/opt/data/cache/scratch-516/expand_subscreen.py`) to the 32 × 60 tile grid `render_map_buffer`
  builds; the file `subscreen0.bin` = the body + that 1 920-byte grid at offset 226 120.
- `analysis-cli assets map subscreen0.bin --tileset 8454 --tile-bytes 32 --layout plane-byte-rows
  --map 226120 --cols 32 --rows 60 --cell 1 --palette 0000,0600,0533,0743,0111,0025,0036,0120,0231,
  0210,0420,0630,0222,0333,0444,0555 --png subscreen-00.png --png-roundtrip --rows-out
  subscreen-00-rows.txt` (run on the landing tree plus #485's `a414d974`): 256 × 480 × 4
  plane-byte-rows, `tileCount` 6 862 available, `maxTile` 243, PNG 7 032 B `identical: true`,
  `indicesSha256 e5366d559beb41f22a5fdaa14a1b9bc9eb5e8f7d26611b803610b379c3c7b4c7`, 60 rows of
  32 cells. Kept at `/opt/data/the-st-analysis/rick-dangerous/work/output-instruments/` (PNG, 2×
  PNG, rows, README).
- Compared with the guide's `guide/img/map_00.png` (256 × 480): the index grid is identical (the 7
  used colours map 1:1 between our PNG's palette indices and the guide's RGB pixels), and the two
  images were compared by eye — same cave walls, platforms, ladders and floor. The RGB values
  differ only because the guide's preview used the ST 3-bit expansion while `Png.Write` paints the
  STE 12-bit word.

## 6. The bar as it stands

- `src/TheST.Machine`, `src/TheST.Host`, `src/TheST.Emulator/Host` unchanged against `origin/main`:
  `git diff --stat` empty, `git ls-tree -r` tree hash `660105d6d8fd0995` on both sides. No new
  package; net11.0; CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS (16 ok).
- Debug and Release `TheST.sln` `0 Warning(s), 0 Error(s)`; harness project 0/0 in both.
- `scripts/validate.sh` **PASS**, stamp `runs/20261223T075520Z`, `TMPDIR=/opt/data/cache/scratch-516`,
  on the clean committed tree `255087f6`; whole source tree (`src`, `tools`, `tests`, `*.sln`) hash
  equal between `255087f6` and the docs commit that adds this record; **no bless owed**.
- External acceptance above; the image, the guide and the WAVs stay under
  `/opt/data/the-st-analysis/`.
