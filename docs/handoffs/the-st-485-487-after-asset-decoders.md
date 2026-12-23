# #485–#487 after-record — the plane-byte-rows tiles, the longword-row sprites, the tracker decode and the relocatable SNDH player

> **Landing.** Branch `485-487-asset-decoders` cut from `origin/main` **`ec4ea3c4`** (the #524
> merge); commits `89a0dc29` (docs: the repo skill copies reconciled with the profile's later
> corrections), `a414d974` (#485), `a083e5e0` (#486), `84794479` (#487), `c0f891e2` (this record),
> `33841261` (docs(skills): the bare-machine traps), and **`4a4a1226`** — the merge of `origin/main`
> **`ab74ccf8`** (which had taken #516 sound-record, #517 check-citations, #518 assets map and the
> #492 fix while the branch was cut) into the branch. The merge conflicted in two places, resolved
> by union: the option whitelist in `AssetsCli.cs` (`tileset … rows-out` beside `player`, `song`,
> `frames`) and the "Sprites and tiles" / "Sound" bullets of `design/analysis-toolchain.md` §6. One
> further docs-only merge followed (`5b5894c7`, the #492 fifth-sitting brief) before the push to
> `main`. Analysis only: `git diff --stat origin/main HEAD -- src/TheST.Machine` is empty, no new
> package, `net11.0`, the CLI references `TheST.Emulator` only; on the merged tree `TheST.sln`
> Debug and Release, the harness project and `analysis-cli` all `0 Warning(s), 0 Error(s)`;
> `scripts/check-layers.sh` PASS; `check-assets` PASS with **92 `ok`** (82 + `main`'s 10 from the map
> and sound-record sections). Machine readings unmoved — **no bless owed**.
>
> **Gate.** `scripts/validate.sh` on the clean committed tree `84794479`, stamp
> `runs/20261223T060900Z` (log `/opt/data/cache/scratch-485/validate-485-487.log`):
> **3 669 `ok`, one red — G8**, `FAIL  G8: 13.01 ms a frame of 20.03 (budget 11.50, 11.63 on the
> desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68221.3 pops a frame (2.36 a bus
> cycle)`. It was read while **five sibling `validate.sh` sessions** were running on the host
> (`479-depack`, `490-input-inject`, `450-451-sound-records`, `492-braindamage-after-3d`,
> `516-518-output-instruments`) at loadavg 4.5–6.4. The tree at the branch's own base `ec4ea3c4`,
> built alone in the same worktree pair and booted beside the branch, reads **14.77 and 14.65 ms**
> (branch beside it 17.61 and 15.41); the branch alone at load 3.7–4.3 reads **12.69 / 12.82 ms**
> with the desktop 11.71 / 11.77 — this host's quiet reading on 2026-12-22 was 11.11
> (`docs/handoffs/the-st-492-after-the-frame-base.md`). Every other row is green, `check-assets
> PASS` and `assets: 82 assertions` among them. **The owner was told the G8 row and said to ignore
> it — the merge is on his word with the reading quoted, not a green G8.**
>
> Witnesses on the owner's image are recorded below and not committed: the body is
> `/opt/data/the-st-analysis/rick-dangerous/work/body-015C5A.bin` (sha256 `e4afba321531abe0…`),
> the driver slice was cut to `/opt/data/cache/scratch-485/driver.bin`; every fixture in
> `tools/validation-harness/CheckAssets.cs` is a literal built in C#.

## Commits by slice, and what moved

| commit | slice | what moved | `check-assets` |
|---|---|---|---|
| `a414d974` | #485 | `PlanarLayout.PlaneByteRows` (token `plane-byte-rows`), `PlanarScreen`/`Tiles` row-of-plane-bytes decode/encode, sheet PNG with the `sheet=tiles,8,8,256,plane-byte-rows` `tEXt` rule, `--png`/`--png-roundtrip` on `assets tile`/`assets screen`, section 3b and a CLI row | 54 → 63 |
| `a083e5e0` | #486 | `SpriteLayout`/`SpriteLayouts`, `LongwordSprite`/`LongwordSpriteSet`/`LongwordSprites` (32-px rows of four big-endian plane longs, all planes zero transparent), frame-sheet PNG with `sheet=sprites,32,21,256,longword-row`, `--layout longword-row` on `assets sprite`, section 3c and a CLI row | 63 → 71 |
| `84794479` | #487 | `SoundTracker.cs` (`TrackerLayout`, `SoundTrackerDriver.Read`/`DecodeSong`, `TrackerEngine.Play`/`Tick`/`RenderSong`), `SoundTrackerPlayer.cs` (`FindRelocations`/`Wrap`/shim), `assets sndh --player` and `assets sndh decode`, section 3d (9 rows) and two CLI rows | 71 → 82 |

Each slice's docs edit landed in its own commit (design/analysis-toolchain.md, design/game-revival.md,
the analysis-toolchain skill's assets-and-inputs.md and the game-revival skill's formats.md and
tooling-gaps.md).

## The witnesses, before/after

| witness | reading |
|---|---|
| **#485** `assets tile <body> --width 8 --height 8 --planes 4 --count 256 --layout plane-byte-rows --offset 0x106/0x2106/0x4106 --palette <16 words> --png <f> --png-roundtrip` | font: 256 tiles, 32 B a tile, 8 192 B, `roundTrip: true`, PNG 128 × 128 indexed-8 with 16 palette entries, `sheet=tiles,8,8,256,plane-byte-rows`, `png.identical: true`, 3 921 B sha256 `883286242bb2dc60…`; `tiles_level_a` 4 740 B `53a01fb012a44a6c…`; `tiles_level_b` 4 460 B `b9c52dddee994e4c…`; the raw slices at `0x106`/`0x2106`/`0x4106` equal the S3 raw files (`ebb31686…`/`5ff39e6c…`/`a1ef09f1…`) |
| **#485** legibility | the font sheet reads as glyphs and `tiles_level_a` as coherent 8 × 8 tile art (viewed) |
| **#486** `assets sprite <body> --width 32 --height 21 --count 256 --layout longword-row --offset 0x110D6 --png <f> --png-roundtrip` | 256 frames, 86 016 B, `roundTrip: true`, `firstWord 0000`, PNG 512 × 336 indexed-8, `sheet=sprites,32,21,256,longword-row`, `png.identical: true`, 19 421 B sha256 `1215a4c1bc51aa06…` |
| **#486** legibility | frame 26 (the brief's `0x38892`/`0x1FDFA`) is a solid 32 × 21 figure — head, arms, legs, shading — legible in its index dump |
| **#487** `assets sndh <driver slice> --player --title "Rick Dangerous" --write <f>` | `identical: true`, image 8 400 B (header 48 B + 8 352 B code) sha256 `3f1b8a98506e189c…`, `init 8266` (the 43-word shim at `0x204A`), `exit 0`, `play 508`, 44 relocations (`0x94 … 0x474`, the `$134 ← $00036C0E` immediate at `0x3F8`), subtune bookings `[0,1,2,3,5,6,7,4,27]` |
| **#487** `assets sndh decode <driver slice> --frames 24` | 9 songs, bookings `[0,1,2,3,5,6,7,4,27]`, 24 ticks each, **268 register writes per song**; tables 29 channels / 84 periods / 9 instruments / 20 effects / 51 note offsets / 6 envelopes / 1 032-byte note-stream blob; `driverSha256 a2fec3450d6197f9…` |
| **#487 sharpest proof** — the player on the machine vs the port | the wrapped image's init and play run on the bare machine (`Machine`, `PsgRecorder` over `Wires.Bus`, 24 play calls a song): for **songs 0..8 the machine capture equals `TrackerEngine.RenderSong`'s 268 writes, register and value in order** — all nine `same True` |
| `check-assets` | **82 `ok`**, PASS (54 at the branch's base; 63 after #485, 71 after #486, 82 after #487) |
| the other §0 readings | unchanged: `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-rebuild 39`, `check-probe 42`, `check-trace-diff 18` `ok` |
| mutated expected byte | the five-tick script's `(1, 0x04)` → `(1, 0x05)` reddened the render row alone (`check-assets FAIL — 1 failing`), restored → 82 `ok` PASS |
| `scripts/validate.sh` | 3 669 `ok`, **one red — G8 only** (13.01 ms under five sibling gates; the base tree reads 14.65–14.77 in the same window): the ambient host, not the branch |

## What was measured that corrected the documents

- **The note-offset lookup has no bound** (`sound_step_channel 0x36E90`: `move.w 0(a0,d0.w),d0`
  over `0x386EC`): selectors 51..54 read the words that follow the 51-word table — envelope row 0's
  `03DE 03E8 03F1 03F6`, all inside the 1 032-byte blob — and the title's song 3 uses selectors
  51..54 (`0x33..0x36`). Selector 55 reads envelope row 1's `9262` and names no stream; the decoder
  accepts the first four and refuses 55 by name. `formats.md` §5.5 now states the rule.
- **The opcode map, verified from the readers and the machine**: the pattern stream and the note
  stream are two different streams. Pattern stream: `<0x80` selector; `0x80..0xBF` tick count (low
  five bits); `0xC0..0xFD` + byte scratch write; `0xFE` + signed byte transpose; `0xFF` channel end.
  Note stream: `<0x80` note / `0x7E` hi lo raw period / `0x7F` rest each + duration byte;
  `0x80..0x88` scratch-slot instrument (one byte, no parameter); `0x89..0xBF` flag nibble =
  envelope row (`a4+0x20 = 0xC0 | nibble`); `0xC0..0xFD` effect (`0xC2` alone, the rest skip 3
  bytes); `0xFF` phrase end.
- **The tick's flow** (`sound_tick 0x369F8`): the mix update (`0x3715A`) runs before the channel
  step on every call, including the first; the mode cell `0x36BEE` is 0 stopped / 1 music /
  2 timer effect / `$FF` muted.
- **The player's relocation set**: 44 absolute-long sites in the four linear-decodable code spans
  (43 absolute-long operands plus the timer-vector install's immediate); the shim computes the
  load delta from its own PC (`lea 0(pc)` − `subi.l #self`), subtracts `0x367FC` for the driver's
  base, and adds the delta to each listed longword.

## Traps that turned out real

1. **`--png` parsed globally and ignored by tile/sprite** (brief trap 2): both `AssetTile` and
   `AssetSprite` now write the sheet PNG through one `WriteSheetPng`, and `--png-roundtrip` throws
   when the rebuilt bytes differ.
2. **The PNG metadata is the proof** (trap 3): `Tiles.FromSheet` / `LongwordSprites.FromSheet`
   rebuild the bytes from the `sheet=` rule alone; `binary → PNG → binary` is asserted for 17-tile
   and 17-frame sheets and witnessed on the title's 256 × 32 B font and 256 frames.
3. **A test program at `$100` collides with the vector table.** The driver's
   `sound_timer_install` writes the Timer A vector at `$134`; a bare-machine program loaded at
   `$100` had its third `jsr` overwritten by the relocated vector (`0x8438`) and the run died in
   zero words. The witness program sits at `$1000`. (Probe bug, not a machine finding.)
4. **`dbf` counts from `n-1`, and `subq.w #1` is opcode `0x5342`** (`0x5142` decodes as `subq #8`):
   the rebase loop was off by one entry until both were read back through the tree's own
   disassembler.
5. **A hand-computed render script is worth its cost**: the first version had the volume decay one
   tick early and an extra tick row; the row's mismatch message named the exact index, and the
   engine's code (attack at tick 2, then `0x6C→0x6A→0x68→0x66`) settled which side was wrong.
6. **The sound engine's `flags` nibble is the envelope row index**, not a boolean: `0x89` (nibble 9)
   indexes `Envelopes + (0xC9 << 3) & 0xFF` and runs past the 8 070-byte region — the fixture uses
   `0x95` (nibble 5), which lands on row 5.

## Not absorbed

**#518** (`assets map`) and **#516** (audio WAV + per-frame sound-state log) stay open and are not
this batch's: the decode answers tables, streams and register writes; the map renderer and the WAV
capture are dependent/instrument tickets of their own.

## The bar as it stands

`check-assets` **82 `ok`** PASS; `scripts/check-layers.sh` PASS (16 `ok`); `TheST.sln` Debug and
Release `0 Warning(s), 0 Error(s)`; harness project `0 Error(s)`; `src/TheST.Machine` untouched
since `ec4ea3c4`; merged tree `4a4a1226`: builds 0/0, `check-layers.sh` PASS, `check-assets` **92
`ok`**; `scripts/validate.sh` **3 669 `ok`, one red — G8** (13.01 ms against the 11.50 budget, five
sibling gates on the host; the base tree at `ec4ea3c4` measured 14.65–14.77 ms in the same window),
merged on the owner's instruction to ignore G8. No bless owed.
