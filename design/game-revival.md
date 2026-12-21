# Game revival — from the owner's disk image to reversible C, a rebuilt disk and a player's guide

Ticket **#477** (the campaign; wayfinder map and deliverables in its body). This is the repeatable
process measured so far: sitting 1 (S1, 2026-12-21, tree `0d98cd1e`) took the unpack and the process
kernel; sitting 2 (S2, 2026-12-21, tree `dfe5d75a` — sources identical to `c3c413a7`) took the game
body's reversible-C project at scale and the naming pass; sitting 3 (S3, 2026-12-21, tree `0a04619e`
— sources identical to `dfe5d75a`) took the assets (screens, palettes, font/tilesets, maps, sprite
frames, sound and music); sitting 4 (S4, 2026-12-21, tree `179ffb67` — the S3 landing, sources
identical to `0a04619e`) took the inputs (the IKBD handler, the stick/scancode storage and every
control's read site, measured on the live title); sitting 5 (S5, 2026-12-21, tree `c068f707` + the
S5 code `b169eac5`) took the rebuild (the FAT12 volume writer, the `.st` encoder, `analysis-cli
rebuild` and `check-rebuild` — the rebuilt image is byte-identical to the owner's). The skill
`.hermes/skills/the-st-game-revival/` carries the same process
as operating instructions (commands, traps, formats, witnesses); the sitting records live beside this
file under `docs/handoffs/` (`the-st-477-after-s1-the-unpack.md`,
`the-st-480-after-s2-reversible-c.md`, `the-st-483-after-s3-assets.md`,
`the-st-488-after-s4-inputs.md`, `the-st-478-after-s5-the-rebuild.md`).

## 1. The rules the campaign runs on

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched in every sitting
  (`git diff --stat <base> HEAD -- src/TheST.Machine` empty) unless a ticket owns analysis-layer code;
  a machine defect found on the way is its own ticket, never fixed here.
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/`: its `disks/` holds the copied image,
  its `work/` the unpacked image and probes). `the-st` carries the tooling, the process, the records
  and the briefs.
- **No circumvention.** Copy protection is recorded as a fact, never defeated. Running the title's
  own depacker (the loader the packer put in the file) is the title's own code path — allowed, and
  required.
- **The process is the deliverable.** Every sitting updates this document and the skill with what it
  measured, and files the missing tooling it hit.
- **The witness column of the slice table (§3) does not move**, though the order S2–S6 may shift as
  the tree dictates.

## 2. The pipeline — each step with its command, its witness and the format it pins

| # | step | command | witness | formats pinned |
|---|---|---|---|---|
| 1 | **intake** | copy the owner's image from `/opt/data/the-st/store/` into the project's `disks/`; never commit it; name it by the spool handle (first 16 hex of sha256) | the image's sha256, size and spool name recorded in the project's `analysis/` | the store's handle convention (`design/host-layer.md` §9) |
| 2 | **survey** | `analysis-cli survey <image>`, `files`, `extract --file all --out <dir>` | container, geometry, BPB, FAT copies, root, boot checksum, diagnostics, entropy; the files' sha256 | disk containers (`design/disk-loader.md`); `.stx` track map measured in S1 (`formats.md`) |
| 3 | **layout** | `analysis-cli run <image> --rom <rom> --frames N [--dump addr:len]` | the 7-row loading phase map: issuing PC, contiguous DMA range, bytes, sector reads, tracks; the files' load addresses | the TOS loading phases (`design/analysis-toolchain.md` §7.4 step 2) |
| 4 | **unpack** | `analysis-cli probe --rom <rom> --floppy <image> --frames F --ram-at F --no-digest --dir <dir>`; then search the RAM dump and reverse the loader; re-implement the depacker in a scratch script and compare | the unpacked file's load base, range and sha256; the depacker output equals the RAM text byte-for-byte; the format written down | `RICK.DAT`'s packed format (S1: `formats.md`) |
| 5 | **decompile** | `analysis-cli prg <file>`; `disasm`/`cfg`/`decompile [--base <addr>]` | the census (functions, instructions, tiers, codeBytes, unknownBytes and their reasons); `compile --verify` equal on the result | the reversible C (`design/analysis-toolchain.md` §5) |
| 6 | **project/init** | `analysis-cli init <dir> --prg <file> --base <addr> [--disks <image>]`; `./verify` (`ANALYSIS_CLI`) | the project shape (`decl/ src/ assets/ analysis/ skills/ project.json verify`) and `equal: true` at once | the project shape (`design/analysis-toolchain.md` §7.3) |
| 7 | **naming with evidence** | `session <image> --store <dir>`; `--lint`; edit `decl/declarations.c` + `src/statements.c`; `./verify` after every edit | names with a body fact (trap, operand, string, caller); `session --lint` clean | the evidence rule (`the-st-disk-analysis` → `references/naming-with-evidence.md`; `design/analysis-toolchain.md` §4.3) |
| 8 | **assets** | `analysis-cli assets screen\|sprite\|tile\|sndh\|rsc <file> … --png <out> --png-roundtrip` | each asset PNG/SND round trip identical | the asset formats (`design/analysis-toolchain.md` §6; `the-st-analysis-toolchain` → `references/assets-and-inputs.md`) |
| 9 | **inputs** | `analysis-cli keys <rom> …`; the game's own read sites | the key map resolved against the live machine and the game's read sites: each control attributed to its reading PC | the input ledger (`design/analysis-toolchain.md` §6) |
| 10 | **rebuild PRG** | `analysis-cli rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]` (landed S5, #478) | the rebuilt file's sha256 equals the original file's (`compile --verify` equal first, then `replaced[]` `originalSha256` = `compiledSha256` = `rebuiltSha256`, read back through a fresh volume) | the PRG container (`formats.md`) |
| 11 | **rewrite the disk image** | `VolumeWriter.ReplaceFile` + `StWriter.Encode` (the `rebuild` verb's `--write`; landed S5, #478) | the rebuilt image's sha256 equals the original's (`05a43357…f580` after `work/rickdat-project` then `project/`; preserved files reported equal) | FAT12 volume + `.st` (`formats.md` §6) |
| 12 | **verify the image** | `analysis-cli probe --rom roms/emutos-1.4/etos256uk.img --floppy <rebuilt> --frames 1400`; `boot --floppy <rebuilt> --frames 1300` | the same boot/probe witness as the original: pc `e13ca2`, 12 410 921 instructions, the boot machine counters identical, `frames_to_desktop=never` (the cracktro waits for a key, S4) | the witness agreement (`the-st-machine-debugging`) |
| 13 | **the guide** | write the mechanics document, cited into the reversible C | every claim names its function or address (reviewed against the code) | — |

## 3. The campaign map (slices S1–S7, #477's body)

| slice | the ask | witness | state |
|---|---|---|---|
| **S1** | the unpack and the process kernel: A1–A4 | unpacked image (base, range, sha256) + `compile --verify` equal on it; `design/game-revival.md` + `.hermes/skills/the-st-game-revival/` seeded; missing-tooling tickets filed | **landed 2026-12-21** (`docs/handoffs/the-st-477-after-s1-the-unpack.md`) |
| **S2** | the game's reversible-C project(s): the decompiled title named with evidence (session store `session --lint` clean at scale), every function equal under `compile --verify`; the naming workflow written down | project(s) at scale: functions/statements verified equal, lint clean, the naming rules in the skill | **landed 2026-12-21** (`docs/handoffs/the-st-480-after-s2-reversible-c.md`) |
| S3 | the assets: screens, sprites/tiles, palettes, sounds/music extracted and round-tripped; the format documented | each asset PNG/SND round trip identical; the decode documented with its addresses | **landed 2026-12-21** (`docs/handoffs/the-st-483-after-s3-assets.md`; missing decoders **#485/#486/#487**) |
| S4 | the inputs: the key map resolved against the live machine and the game's own read sites | `keys` on the rebuilt title; each control attributed to its reading PC | **landed 2026-12-21** (`docs/handoffs/the-st-488-after-s4-inputs.md`; the in-tree injection instrument filed **#490**; the witness ran on the scratch driver `work/s4-injector/`) |
| S5 | the rebuild: FAT12 volume writer, `.st` encoder, `rebuild` verb, `check-rebuild` rows, `validate.sh` row; rebuilt PRG bytes equal original files and rebuilt image sha256 equal `05a43357…f580` | the image hash equals the original's; the rebuilt disk boots the title with the same boot/probe witness | **landed 2026-12-21** (`docs/handoffs/the-st-478-after-s5-the-rebuild.md`; `VolumeWriter`, `StWriter`, `analysis-cli rebuild`, `check-rebuild` 39 `ok`) |
| S6 | the guide: mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer, controls, cited into the reversible C | the document reviewed against the code: every claim names its function or address | **filed #496** — brief `docs/handoffs/the-st-496-rick-dangerous-s6.md` |
| S7 | the campaign screen: re-read the skill/design against what the sessions actually did; close #477 | the process doc and skill match the landed tooling and its evidence | named in #477 |

## 4. What sitting 1 measured (2026-12-21 on `0d98cd1e`)

### 4.1 the two images

- **Target**: `05a43357dff2f9ab.st` — "Rick Dangerous (1989)(Core Design - Firebird)[cr Medway Boys][t].st",
  sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B, 80×1×9×512,
  BPB agrees, boot checksum `$6EB0` (not bootable; TOS mounts and runs `AUTO/RICK.PRG`), 0 diagnostics,
  0 flags, 4 files: `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B (same bytes, sha256 `ab932481…`),
  `RICK.DAT` 99 762 B, `RUN.S` 463 B.
- **The original** `79c2d1d15e908ed2.stx` (Firebird UK/FR) — 943 464 B, `.stx` 83×1×10, track length
  6 233, boot checksum `$1234`, "Protection (C)1989 Rob Northen Computing", 80 diagnostics, boot
  800 frames never reaches the desktop (pc `$E13CA2` in the ROM FDC wait, 30 disk commands, fdc
  track 54, 28 interrupts, 0 dropouts). **Its garbage volume is the protection, not a reader
  defect**: every descriptor payload is returned as the file stores it (the survey's boot bytes =
  track 0 sector 1's descriptor payload byte-for-byte; the root garbage = the descriptor payload at
  logical offset 5632), the file carries no FAT12 signature, and its boot sector is the copylock's
  first loader stage (BIOS `Getbpb`/`Rwabs` reads logical sectors 482/484/486/488 = track 48
  sectors 3..10 two at a time to `_membot`, whose first word is `60 00 00 88`). Protection
  documented, not bypassed; `.stx` not the target.

### 4.2 the unpack (`RICK.DAT` → the game)

- `RICK.DAT` (sha256 `f5d3676b5a8ce71d76745446f7ed73082241d91ee315245de2fac39793c080da`, magic `601A`,
  absflag `$FFFF`, text 99 730 B, 0 fixups) is loaded at **base `0x0157D4`** (text at `0x0157F0`,
  `p_tbase = 0x0157F0`, `p_dbase = 0x02DD82`). #431's `0x015BD4` / entry `0x015BF0` was `$400` high
  (every absolute address in that decompile is `$400` too high); the base is a RAM reading, not a
  constant.
- The loader (552 code bytes, 4 functions, 177 instructions) unpacks in place to
  `0x015AF0..0x0004D2BE` via a 49-byte stub copied from `0x01593E` to `0x0FFF00` (`Physbase() +
  0x7F00`, the last 256 bytes of a 1 MiB machine; the brief's `$0FFFF00` has an extra F); the stub
  slides the unpacked text down over the loader (to `0x0157F0`) and jumps there.
- The depacker reads its bit stream **backwards** from the end of TEXT (`outlen` u32 at
  `text_end-4`, two seed words below; 32-bit big-endian words; refill XOR/ROXR sentinel; tokens:
  short literal run, 2-byte copy, 3/4-byte copies, long copy, long literal run). Format in
  `formats.md`; re-implementation `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`
  (file-only). Its output, `rick-unpacked.prg` (227 278 B, sha256
  `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`), is a **standard GEMDOS PRG**:
  magic `601A`, tlen 227 246, dlen/blen/slen 0, flags 0, absflag 0, empty relocation stream — no
  synthetic wrapper or project kind needed. **Proof**: its text (227 246 B) equals RAM at `0x0157F0`
  at frames 1200 and 1600 byte-for-byte.
- The unpacked entry (`0x0157F0`, 72 code bytes, 1 function, 19 instructions, 16 statements)
  prints the cracktro via `Cconws(0x015864)` — the "screen" is the TOS console's rendering of that
  text, not a bitmap — waits in `Crawcin` (`'t'`/0x74 sets the trainer flag), copies a 100-byte stub
  from `0x015838` to `0x00077F00`, and `jmp $00077F00`. The stub copies 0xDCD2 longwords
  (226 120 B) from `0x015C5A` to **`0x0000CB04`** (with three `move.w #$6606` trainer patches at
  `0x03E204`, `0x03E130`, `0x03E3D8` when the trainer is on) and jumps to `0x00CC04` — the game
  body's working base is `0x00CB04`, which is S2's decompile target. `compile --verify` on the
  unpacked bootstrap project: `equal: true` (header 28/28, text 227 246/227 246, reloc 4/4);
  `cfg`'s unknown ranges are `0x0157D4..0x0157F0` (28 B) and `0x015838..0x04CFA2` (227 178 B).
- The packed `RICK.DAT` itself also round-trips as a PRG at base `0x0157D4` (177 instructions,
  4 functions, 552 code bytes, 99 178 payload bytes as data, `compile --verify` `equal: true`,
  rebuilt sha256 = the file's) — so a byte-identical `RICK.DAT` rebuild needs no packer.

### 4.3 the game body's reversible-C project at scale (S2, 2026-12-21 on `dfe5d75a`)

- **What the body is.** The 226 120-byte block at `0x015C5A..0x04CFA2` (sha256
  `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`) is what the 100-byte stub at
  `0x015838` copies `0xDCD2` longwords to `0x00CB04` and then jumps to `0x00CC04` (block + `0x100`);
  its first `0x100` bytes at `0x00CB04` are a header/pointer table (`0x0000CB04` self, `0x00078000`
  screen, `0x0000CC04` entry, `0x00038238`, `0x00044E3C`). The 226 120-byte block file
  `work/body-015C5A.bin` is the decompile input.
- **How it was targeted.** `analysis-cli init work/body-project --rom work/body-015C5A.bin --base
  0x00cb04 --symbols work/body-seeds3.sym` — the block is a flat memory image, not a GEMDOS PRG;
  the `rom` manifest shape (whole image as TEXT, one `image` segment) fits it without a wrapper.
  The pointer table is not code: the real entry `0x00CC04` is a `T` symbol seed, and the CLI's
  `rom` manifest records `entry = loadBase = 0x00CB04` (the image base) — a recorded deviation;
  the project's first function is `game_entry` at `0x00CC04`.
- **The seed list** (`work/body-seeds3.sym`, 31 `T` rows): the game entry `0x00CC04`; the 25
  unique handler pointers of the entity dispatch table at `0x3C6CC` (loaded at `0x3CC5E` as
  `table[(type-1)]`, `0xFFFF` sentinel at the head); the four callbacks built with `lea a2, ...`
  and called `jsr (a2)` (`0x3DA68`, `0x3DAA2`, `0x3EC20`, `0x3EC32`); and `0x3C850`, a routine
  with no code reference whose trial decode is a `movem` prologue ending in `rts`. Seeds were
  found by scanning the image's longwords (and 24-bit values) for pointers into the code range
  `0x367DA..0x3FB72`, discarding candidates whose storage site is inside a decoded instruction
  (operand immediates) and gating each survivor by a bounded trial decode to a terminator — the
  same gate `ControlFlow.GatePointerSeeds` applies to relocated pointers.
- **The census and the gate.** `decompile`: 4 565 instructions, 4 563 statements in 129 recovered
  functions (132 placed functions in the project's verify report: the jump-table entries become
  placed functions too), code 17 640 B, data 208 480 B (the CFG lists 208 443 unknown bytes, almost
  all of it graphics/level/sound data), tiers 1/2/3 = 1 516 / 3 034 / 15 (one OS-call sugar over 3
  instructions — GEMDOS Super at `0x3F816` — and 12 machine-idiom statements), 31/31 symbols
  resolved. `./verify` (`compile --verify`): `equal: true` on the whole 226 120 B image, rebuilt
  sha256 = the block's, 132 functions all equal.
- **The naming pass (157 names added, 163 total with #431's six).** Names were proposed only
  with the body fact that supports them, recorded in the session store
  `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` (`the-st/analysis/1`: names with
  address, name, kind and an evidence sentence; `kind` from function/label/data/variable/struct/
  constant/trap). S2 added 93 function names, 35 data names and 29 variable names; `session <image>
  --store /opt/data/the-st-analysis/store --lint` → 163 names, 163 accepted, `clean: true`, 0
  flagged. The named subsystems: the PSG/MFP sound engine (channel table `0x36AF4`, three
  0x22-byte channel structs `0x36C84/0x36CA6/0x36CC8`, song table `0x3851E`, ISRs and timer
  install), IKBD/VBL interrupts and the ACIA handlers, screen page flip / palette fade / clear
  / 8x8 font text, the tilemap and scroll renderer, the entity array `0x3C2EE` (0x4C-byte records,
  `0xFFFF` sentinel), spawn pools and handler table `0x3C6CC`, high-score table / name entry, the
  bonus countdown timer (BCD), and the title/attract loop. Named data/variables include
  `game_header_block` `0x00CB04`, `font_8x8` `0x00CC0A`, `macro_tile_table` `0x14BDA` (renamed in
  S3 from `tile_gfx_8x8` — a table of 4×4 tile-index blocks, not graphics), `title_logo_gfx`
  `0x15BDA`, `level_names` `0x3B444`, `mission_text` `0x3D4EA`, `palettes` `0x3FA8E`,
  `screen_base` `0x3AED6`, `vblank_counter` `0x3AF20`, `key_code` `0x3AE18`,
  `scroll_x` `0x3B1B6`, `lives_left` `0x3CF1A`, `game_over_flag` `0x3DB04`,
  `level_complete_flag` `0x3C33A`, `bonus_timer_*` `0x3DA04..08`.
- **The C keeps what, the store keeps why.** The project's declarations were renamed for the 93
  named functions and the 11 `d_` blobs whose extent equals the named object (`game_header_block`,
  `sound_channel_table`, `sound_engine_state`, `highscore_text`, `gameplay_state`, `level_names`,
  `tile_collision_masks`, `score_state`, `mission_text`, `saved_player_state`, `palettes`), every
  use updated, and `./verify` was re-run: `equal: true`. Addresses inside a larger data blob
  (the named variables and strings) stay numeric literals until a retype pass splits the blob; the
  store still carries their names and evidence. The commands, seed list and counts are in
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s2-reversible-c.md`; the record is
  `docs/handoffs/the-st-480-after-s2-reversible-c.md`.

### 4.4 the assets: screens, tiles, frames, sound and music (S3, 2026-12-21 on `0a04619e`)

Full tables, commands and raw-slice hashes: `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md`.
All addresses are body addresses at base `0x00CB04`; the project's assets live in
`work/body-project/assets/` (`screens/`, `sound/`, `raw/`).

- **Screens (4 PNG round trips identical)** — low-res 320×200 / 320×32, 4 planes, word-interleaved,
  with the default palette (`0x3FA8E` = `0x3FACE`, 16 ST `$0RGB` words `0000 0600 0533 0743 0111
  0025 0036 0120 0231 0210 0420 0630 0222 0333 0444 0555`):
  `title_screen.png` from `0x15BDA` (32 000 B; `draw_title_logo 0x3FB46` copies `0x400`×8 longs =
  32 768 B = the screen + 768 zero pad to `0x1DBDA`), and three 5 120 B (320×32) banners copied to
  both pages by `blit_strip_to_both_pages 0x367DA`: `0x33FDA` "HALL OF FAME"
  (`draw_attract_screen 0x3AB06`), `0x32BDA` "CONGRATULATIONS!" (`enter_high_score 0x3AC36`),
  `0x353DA` "SELECT LEVEL" (`level_intro_screen 0x3B4DC`). `assets screen --png-roundtrip` reported
  `identical: true` on each (PNG sha256s in the record).
- **Palettes**: `0x3FA8E` (default) and `0x3FAAE` (alternate) are the two 16-word constants
  `palette_cheat_toggle 0x3FA44` copies over the working target `0x3FACE` (key Space `0x39`, flag
  `0x3FA42`); `0x3FACE` is byte-identical to `0x3FA8E` at reset, is uploaded to `$FF8240` by
  `video_init 0x3FA2C` → `palette_upload 0x3AF68`, and is what `palette_fade_in/out` ramp toward.
- **Font and tilesets** — every 8×8 4-plane tile is **32 B = 8 rows of 4 plane bytes** (bit 7 =
  leftmost pixel; index `byte<<5`); `draw_glyph 0x3B0CE` / `draw_tile 0x3BA74` expand one to the
  high bytes of a 16-px group's four plane words (offsets `0/2/4/6`, stride `0xA0`).
  `font_8x8` `0xCC0A..0xEC0A` = **256 glyphs × 32 B = 8 192 B** (corrected from S2's "4 KB");
  `tiles_level_a` `0xEC0A..0x10C0A` and `tiles_level_b` `0x10C0A..0x12C0A` = 256 tiles × 32 B each
  (`level_setup 0x3B5AE` puts one in `0x3B1BC` by the sub-screen selector word: 20 vs 27 of 47;
  `draw_tilemap 0x3B978` → `draw_tile 0x3BA74`). **`assets tile` cannot express the shape**
  (`word-interleaved` refuses width 8; `contiguous-planes` is plane-major) → **#485**; raw slices
  only for now.
- **Macro tiles and maps**: `macro_tile_table` `0x14BDA..0x15BDA` = 256 × 16 B (4×4 blocks of 8×8
  tile indices, index `byte<<4`; renamed from S2's misleading `tile_gfx_8x8`); `level_maps`
  `0x12C0A..0x14BDA` = 8 144 B = **47 sub-screen maps** (8 bytes wide × 9..73 rows of macro-tile
  indices) reached from the 4 level defs `0x3D10E` (4 × 20 B) through the 47 14-byte sub-screen
  records `0x3920C..0x3949E` (word selector, long map, long exit table, long spawn list); levels
  0..3 hold 9/11/18/9 sub-screens; `render_map_buffer 0x3BA14` builds the 44×32 B buffer `0x3BD6A`
  (1 408 B), `tile_collision_test 0x3E95C` uses the 256 B mask tables `0x3BB0A`/`0x3BC0A`.
- **Entity sprite frames** — `0x1DBDA..0x32BDA` = 86 016 B = **256 frames × 336 B** (32 px × 21
  rows; 16 B/row = four big-endian longword planes, no mask field: transparent where all planes
  are 0, mask `~(p0|p1|p2|p3)` computed by `entity_dispatch_draw 0x3CC1E`); frames are named by 40
  animation lists in `0x38782..0x38C7E` (longword pointers, `0xFFFFFFFF` end) hung off the 71
  non-empty 16-byte type records `0x39920..0x39DD0` (`init_object_from_type 0x3B32E`). **The
  masked five-field `assets sprite` cannot express it** → **#486**.
- **Sound and music** — the engine + data is one contiguous `lea(pc+…)`-relative region
  `0x367FC..0x38782` (8 070 B; code `0x367FC..0x3730C` = 17 routines, data `0x3730C..0x38782`).
  Extracted and wrapped by `assets sndh --init 190 --exit 0 --play 508 --title "Rick Dangerous"`
  → `identical: true`, 8 118 B (container round trip only: `sound_timer_install 0x36BF2` writes
  the absolute vector `0x36C0E`, `sound_play 0x368BA` takes a channel-table index in d0 and a
  replay flag in d1, and the tempo is MFP Timer A — a real SNDH player and a tracker decode are
  **#487**). Tables measured: channel table `0x36AF4` 29 × 8 B (0 music / 1 effect / 2 timer
  effect; music bookings 0..7 and 27 → songs 0..8), note periods `0x3730C` 84 words, timer-A PSG
  table `0x373B8` 3 × 1 024 B, instruments `0x37FB8` 9 × 10 B, effects `0x38012` 20 × 13 B,
  per-note streams `0x38116` 1 032 B, **song table `0x3851E` 9 × 6 B** (corrected from S2's
  "12-byte records"), song streams `0x38554` 408 B, note offsets `0x386EC` 51 words, volume
  envelopes `0x38752` 6 × 8 B; three timer-effect streams at `0x3FB72`/`0x418DE`/`0x42994`.
- **Not a bitmap**: the cracktro at `0x015864` (unpacked image) is TOS console text from `Cconws`
  (S1). **Stays undecoded**: the tracker/effect byte streams (documented by their readers), the
  game-data tables (spawn/exit/high-score), and the pictures behind #485/#486.
- **Store corrections applied in place** (no addendum): 15 evidences fixed, `tile_gfx_8x8` renamed
  `macro_tile_table`, 17 asset names added (180 names, `session --lint` `clean: true`); project
  `./verify` still `equal: true` (132 functions).

### 4.5 the inputs: the key map on the live title (S4, 2026-12-21 on `179ffb67`)

Full tables, the ledger and the commands: `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md`;
the keys-shaped ledger: `analysis/s4-keys-title.json`; the scratch driver and its scripts/results:
`work/s4-injector/`.

- **The title blocks before the game starts.** On the owner's `05a43357…st` under
  `roms/emutos-1.4/etos256uk.img`, `analysis-cli probe` sits at pc `e13ca2` (`_stop_until_interrupt`)
  from frame 2 — the cracktro's `Crawcin` (TOS console read) — and `0x3AE16..0x3AE18` stay `00`
  through frame 1399: no input, no body. `boot --floppy … --type t` reports `frames_to_desktop=never`,
  `type_frame=never`, `type_bytes=0` (the `--type` frame is derived only once the desktop is up).
- **The instrument the slice needed is missing** (filed **#490**): `keys` boots a ROM only, `probe`
  has no injection, `boot --type` is gated on the desktop. S4 measured on a scratch driver outside
  the-st (`work/s4-injector/`): the tree's own `Machine` + `Controllers.Press/Release` (scancodes)
  and `Controllers.Stick` (stick records) at frame boundaries, with `MachineDebugger`/`InputView`
  (the `keys` verb's own views) for the ACIA ledger — emitting the `keys`-shaped JSON.
- **The ledger on the title** (2 380 frames, 48 bytes, 4 reading PCs, 24 vector installs):
  `0xE082CA` (EmuTOS boot `$F1`), `0xE00DC0` ×23 (EmuTOS `_int_acia`: the boot bytes and the
  cracktro's `'t'`), **`0x03AE68` ×16** (the game's `ikbd_isr`, the `move.b $FFFFFC02,d0` at
  `0x3AE60`), **`0x03AEBE` ×8** (the `move.b $FFFFFC02,$0003AE17` at `0x3AEB6`); run `07-port0`
  adds **`0x03AEA2`** (the `0x3AE9A` read → `0x3AE16`). The ledger's `readingPc` is the CPU's
  prefetch address at the read boundary (`0x3AE68` for the read at `0x3AE60`, `0x3AEA2` for
  `0x3AE9A`, `0x3AEBE` for `0x3AEB6`) — resolve the instruction from the project's statements,
  never by subtracting a constant. Vector installs from the same ledger: `$70` ← `0x3AEE6`
  (`vbl_install 0x3AEDA`) and `$118` ← `0x3AE4E` (`ikbd_init 0x3AE2A`).
- **Every control, its byte/bit and its effect (measured live where marked; the sites from
  `statements.c`, `./verify` equal to the body)**:
  - scancode `0x14`/`0x94` at the cracktro (`Crawcin` returns `0x74` at `0x15804`) → `d7 = -1` →
    the stub patches **`0x6606` at `0x3E204`/`0x3E130`/`0x3E3D8`** (measured: the three words
    become `0x6606` by frame 1500); the trainer flag is input-driven after all (trap 3 of the
    brief said the stub applied it, not input — the stub applies it *because* `'t'` was read).
  - stick port 1 record `0x3AE17` = `(stick & 0x0F) | (trigger ? 0x80 : 0)`: **trigger** (`0x80`)
    at the title loop (`btst #7` at `0x3F86C`/`0x3FB06`/`0x3FB34`, `level_briefing 0x3D360`,
    game-over countdown `0x3F9F0`) starts the game; **right** (`0x08`) at `player_update_handler
    0x3DC80` → `0x3C33E` +2 per call (measured 0x08 → 0x0A → … → 0x22 over frames 2200–2225);
    bits 2/3 left/right, 0/1 up/down, bit 7 trigger/jump; `level_intro_screen 0x3B52A/0x3B53E/
    0x3B560` (bit 7 confirm, bit 0 up, bit 1 down, bound `0x3B4AE`) and `enter_high_score 0x3ACAC`
    (bits 7/2/3/0/1) are the same bit map.
  - scancode `0x3AE18`: **Space `0x39`** at `palette_cheat_toggle 0x3FA44` (level-triggered: a
    1-frame make toggles once) → `0x3FA42 = 0x00FF`, `0x3FACE` = the alternate palette (measured);
    **P `0x19`** at `game_main 0x3F978` → zero `0x3AE18` → wait at `0x3F98C` (measured: the player
    froze at 0x22 for frames 2241–2280); **Esc `0x01`** at `0x3F968` → `0x3F87C` (`sound_play(5,1)`)
    → `title_screen_loop` (measured in run 06: the attract screen drew 9 frames after the make).
- **The level select is skipped on a fresh boot**: `level_intro_screen 0x3B4B2` tests
  `*(u16*)0x3B4AE` at `0x3B4C0`; `game_main` clears it at `0x3F826` and `check_level_exit 0x3B698`
  raises it (0..3) — with 0 the screen is skipped and the up/down bits clamp (measured: down at
  1950–1956 left `0x3B4AC` 0). The flow is title → **mission briefing** (`level_briefing 0x3D1E0`,
  trigger at `0x3D360`) → play (`level_complete` sets the player entity's type word `0x3C33A = 1`).
- **Unresolved (recorded)**: `enter_high_score` and the level-list branches are static-only; Esc
  during a fall did not restart (run 10/11) while standing it did (run 06); after the second P the
  player moved without input; the scratch driver's `StopWhen` site probe is not a witness.

### 4.6 the rebuild (S5, 2026-12-21 on `c068f707` + the S5 code `b169eac5`)

Full measurements and envelopes: `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md`
(`analysis/s5-rebuild-rickdat.json`, `s5-rebuild-rickprg.json`, `s5-probe-{orig,rebuilt}.json`,
`work/rebuild/step1.st`, `step2.st`).

- **What landed** (#478): `StWriter` (`src/TheST.Emulator/Media/StWriter.cs`) — `StReader`'s inverse,
  a `.st` is the logical sector dump verbatim, its length validated against
  `DiskImageLoader.LookupSize`'s geometry table; `Volume`'s three read-only accessors (`LogicalImage`
  the same backing array, `ClusterBytes`, `ClusterOffset`); `VolumeWriter.ReplaceFile`
  (`Analysis/VolumeWriter.cs`) — a **same-size** replacement written in place on the file's own
  cluster chain, in chain order, only the directory entry's declared Size bytes, the last partial
  cluster's tail / both FAT copies / boot sector / root directory / every other file's clusters left
  byte-for-byte, refusals (size change, missing path, directory) validated before a byte moves;
  `Rebuilder` + `analysis-cli rebuild <project> --image <image.st> [--write <out.st>]
  [--path <volume path>]`; `check-rebuild` (`tools/validation-harness/CheckRebuild.cs`, 39 `  ok  `
  rows, `validate.sh` row after `input-map`).
- **The mapping rule**: every volume entry whose 8.3 name equals the project's source name from its
  `project.json` (`prg.name`/`rom.name`, case-insensitive, any directory) — so the `RICK.PRG`
  project replaces **both** `RICK.PRG` and `AUTO/RICK.PRG` — or exactly one entry with `--path`.
  Untouched files are read back and reported `preserved`. `--write` is the image destination
  (`--out` stays the CLI payload); `ok:true` means the rebuild ran, `equal` says the bytes and the
  image equal the originals, exit 1 on `equal:false` (like `compile --verify`).
- **The witness on the owner's image**:
  1. `rebuild work/rickdat-project --image 05a43357…st --write work/rebuild/step1.st` — replaced
     `RICK.DAT` (99 762 B, 98 clusters, `f5d3676b…` = original = compiled = read-back), preserved
     `AUTO/RICK.PRG`, `RICK.PRG` (198 B, `ab932481…`) and `RUN.S` (463 B, `74e632a2…`) all equal;
     image `originalSha256` = `rebuiltSha256` = `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`.
  2. `rebuild project --image work/rebuild/step1.st --write work/rebuild/step2.st` — replaced both
     `AUTO/RICK.PRG` and `RICK.PRG` (198 B, 1 cluster each), preserved `RICK.DAT` and `RUN.S`;
     image sha256 still `05a43357…f580`. `sha256sum` of `step1.st` and `step2.st` = the owner's
     hash, each 368 640 B.
  3. The rebuilt image in the machine: `probe --rom roms/emutos-1.4/etos256uk.img --floppy <image>
     --frames 1400 --no-digest --peek 1399:3AE16:4` — original and rebuilt `pc e13ca2`, 12 410 921
     instructions, machineTime 897 433 584, `peek@1399 03ae16: 00000000`; `boot --floppy <image>
     --frames 1300` — machine counters identical (`machine_time 833 331 184`, `instructions
     12 384 375`, `interrupts 6 503`, `exceptions 8 900`, `bus_cycles 26 940 717`, `disk_commands
     272`, `disk_fdc_track 23`), `frames_to_desktop=never`, `face_desktop=6072`, `type_frame=never`,
     `type_bytes=0`, exit 2 on both (the title waits at the cracktro, S4).
- **The bar**: `scripts/validate.sh` on the clean committed tree `b169eac5` (own `TMPDIR`, no
  sibling harness) — stamp `runs/20261221T221943Z`, 3 069 `   ok` rows with G1–G7, G5/G6 on the
  boot, G9 and all the checks green (`volume 64`, `disasm 50`, `st-calls 48`, `probe 42`,
  `trace-diff 18`, `reversec 102`, `assets 54`, `input-map 26`, `rebuild 39`, the wake-chain
  goldens); **one FAIL, G8 13.04 ms a frame** (budget 11.50, desktop 10.94, `pops_per_frame
  68 221.3`) — a host reading: the parent `c068f707` alone reads 12.33 ms (desktop 11.27) and the
  branch's re-reads 12.28 / 12.17 (desktop 10.88 / 11.40) with `pops_per_frame` 68 221.3 on every
  run; the owner said no machine change was made and the bar need not be re-run. `check-layers.sh`
  PASS 16 `   ok`; both builds 0/0; `src/TheST.Machine` untouched; no bless owed.
- **Recorded limits**: `rebuild` writes `.st` only (no `.msa`/`.stx` dispatch) and replaces
  same-size only (a size change is refused by name); both are in the S5 record, no ticket.

## 5. The missing-tooling register

| tool | state today (measured on `0d98cd1e` S1 / `dfe5d75a` S2 / `0a04619e` S3 / `179ffb67` S4 / `b169eac5` S5) | what it blocks | ticket |
|---|---|---|---|
| FAT12 volume writer (`Volume` was read-only) | **landed S5** — `VolumeWriter.ReplaceFile` (`Analysis/VolumeWriter.cs`) with `Volume.LogicalImage`/`ClusterBytes`/`ClusterOffset`; same-size in place on the file's chain | putting a rebuilt file's bytes back on its cluster chain | #478 (closed) |
| `.st` raw encoder (`StReader` had no writer) | **landed S5** — `StWriter.Encode`/`Write` (`Media/StWriter.cs`), length validated against `LookupSize` | writing a rebuilt `.st` container | #478 (closed) |
| `analysis-cli rebuild` verb | **landed S5** — `rebuild <project> --image <image> [--write <out.st>] [--path <p>]`, `ok`/`equal`, exit 1 on `equal:false` | the S5 round trip | #478 (closed) |
| `check-rebuild` harness row + `validate.sh` row | **landed S5** — 39 `  ok  ` rows over literal fixtures | a graded witness for the rebuild | #478 (closed) |
| `analysis-cli depack` (the Medway packer decoder) + `check-depack` | format written (`formats.md`), re-implemented in the project's `work/depack-rick.py`; no in-tree decoder/verb | re-unpacking a packed title from the tree alone | **#479** |
| 8-px row-interleaved plane-byte bitmap tiles (font `0xCC0A`, tilesets `0xEC0A`/`0x10C0A`): `assets tile` has word-interleaved (width % 16) and contiguous-planes only | missing; S3's decode is scratch-verified only, raw slices in the project | PNG round trip of the font and both tilesets | **#485** |
| unmasked 4-plane longword-row sprites (entity frames `0x1DBDA`, 256 × 336 B): `assets sprite` expects five-field masked 16-px groups | missing; raw slice extracted | PNG round trip of the 256 entity frames | **#486** |
| PSG tracker decode + a real SNDH player (driver `0x367FC..0x38782` wraps and round-trips; the timer vector is absolute, `sound_play` takes a channel index and a replay flag, tempo is MFP Timer A) | missing; tables documented, container round trip `identical: true` | a playable SNDH and a decoded song compared with the PSG capture | **#487** |
| raw input injection on a floppy boot with ACIA reading-PC attribution (`keys` boots a ROM image only; `probe` boots a floppy but has no injection; `boot --type` is gated on the desktop — on the title `type_frame=never`, `type_bytes=0` because the cracktro's `Crawcin` blocks before the desktop) | missing; S4 measured on a scratch driver outside the-st (`work/s4-injector/`: `Controllers.Press/Release`, `Controllers.Stick`, `MachineDebugger`) | attributing the title's stick/key read sites (`0x3AE17`/`0x3AE18`) to injected bytes from the tree alone | **#490** (filed by S4) |
| unpacked-image project kind (`init`/`decompile` take `prg` or `rom` only) | **not needed** — the unpacked image carries its own GEMDOS PRG header (S1 settled) | — | none |
| explicit entry seed for a raw image (`decompile`/`init --rom` record `entry = loadBase`; no `--entry`) | **not needed for S2** — `init --rom body.bin --base 0x00cb04 --symbols seeds.sym` seeds the real entry `0x00CC04` and the handler entries as `T` rows; the manifest's `entry` field reads the image base (`0x00CB04`) | a project whose real entry is not `loadBase` and has no symbol table | none filed (recorded deviation) |
| the process (was one record, `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md`) | landed in S1: this document + the skill | — | #477 |

## 6. Formats pinned so far

Short index; the full tables are in `.hermes/skills/the-st-game-revival/references/formats.md`.

- **The rebuild's shapes** (S5, measured on `c068f707` + `b169eac5`): the volume writer is a
  same-size in-place replace on the file's own cluster chain (chain order; the last partial
  cluster's tail, both FAT copies, boot sector, root directory and every other file's clusters
  kept byte-for-byte; size change refused by name); a `.st` is the logical sector dump verbatim
  with no header — its length names its geometry row (`DiskImageLoader.LookupSize`); `rebuild` maps
  a project to every volume entry whose 8.3 name equals its `project.json` source name
  (`RICK.PRG` → `RICK.PRG` + `AUTO/RICK.PRG`) or one `--path`; the two chained rebuilds reproduce
  the owner's image hash `05a43357…f580`.

- **The Medway Boys / Zippy packer** (measured on `RICK.DAT`): backwards bit stream from TEXT's end,
  big-endian 32-bit words, `outlen` at `text_end-4`, dead XOR accumulator, ROXR sentinel refill,
  the token table; the loader's placement (`p_tbase+0x300`, slide-down via a stub at `Physbase()+
  0x7F00`) and the two-stage body copy to `0x00CB04`.
- **`.stx` track map** (measured on `79c2…stx`): 83 image+sector tracks (flags `0x0061`), 10
  descriptors × 512 B per track, bit positions 4 832 bits apart (604-byte fields), image size =
  `MFMSize`, three image-only extra tracks (80–82), and the copylock boot chain (boot → track 48
  sectors 3..10 → stage 2).
- **FAT12 `.st` volume** (target): 80×1×9×512 = 368 640 B; boot checksum `$6EB0`; 2 FAT copies
  agree; 4 files; cluster-chained data.
- **The game body block** (S2, measured on `dfe5d75a`): 226 120 B at `0x015C5A` copied to
  `0x00CB04`, 0x100-byte header/pointer table (`0xCB04`, `0x78000`, `0xCC04`, `0x38238`, `0x44E3C`),
  entry `0x00CC04` (`jmp $0003F816`); `init --rom` at base `0x00CB04` with 31 `T` seeds gives 129
  recovered / 132 placed functions, 4 563 statements, code 17 640 B, verify `equal: true`; seed
  list `work/body-seeds3.sym` (entry + 25 `0x3C6CC` handler pointers + 4 `lea a2` callbacks +
  `0x3C850`).
- **The title's assets** (S3, measured on `0a04619e`): low-res word-interleaved screens/banners
  (`0x15BDA` 320×200; `0x32BDA`/`0x33FDA`/`0x353DA` 320×32) with the 16-word ST `$0RGB` palettes
  (`0x3FA8E` = `0x3FACE` default, `0x3FAAE` alternate); 8×8 4-plane tiles as **32 B = 8 rows × 4
  plane bytes** (`font_8x8` `0xCC0A` 256 glyphs = 8 192 B; `tiles_level_a/b` `0xEC0A`/`0x10C0A`
  256 tiles each; index `byte<<5`); `macro_tile_table` `0x14BDA` 256 × 16 B (4×4 tile-index blocks,
  `byte<<4`); `level_maps` `0x12C0A` 47 sub-screen maps (8 × 9..73 bytes) via the 47 sub-screen
  records `0x3920C` chained from `level_defs` `0x3D10E`; entity frames `0x1DBDA` 256 × 336 B
  (32×21 px, 16 B/row = four big-endian plane longs, mask implied), animation lists `0x38782`;
  sound driver `0x367FC..0x38782` (8 070 B) with 29×8 channel table `0x36AF4`, 84-word note
  periods `0x3730C`, 3×1 024 B timer-A PSG table `0x373B8`, 9×10 B instruments `0x37FB8`,
  20×13 B effects `0x38012`, **9×6 B song table `0x3851E`**, 408 B song streams `0x38554`,
  51-word note offsets `0x386EC`, 6×8 B envelopes `0x38752`. Full tables in
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` and the skill's `formats.md`.

- **The input storage and read sites** (S4, measured on `179ffb67`): `ikbd_init 0x3AE1A` sends `$12`
  (mouse off) + `$14` (joystick event reporting) and installs `$118` → `0x3AE4E`; `ikbd_isr
  0x3AE4E` reads `$FFFC02` at `0x3AE60` (`$FE` → flag `0x3AED2`, `$FF` → `0x3AED4`, else scancode →
  `0x3AE18`), at `0x3AE9A` (port-0 record → `0x3AE16`) and `0x3AEB6` (port-1 record → `0x3AE17`);
  record = `(stick & 0x0F) | (trigger ? 0x80 : 0)`, bits 0/1 down/up, 2/3 left/right. Readers:
  `player_update_handler 0x3DC80` (bits 2/3/0/1/7), `level_intro_screen 0x3B52A` (bit 7 confirm),
  `0x3B53E` (bit 0 up), `0x3B560` (bit 1 down, bound `0x3B4AE`), `level_briefing 0x3D360` (bit 7),
  `enter_high_score 0x3ACAC` (bits 7/2/3/0/1), `game_main 0x3F86C`/`0x3F9F0` and `title_screen_loop
  0x3FB06`/`0x3FB34` (bit 7), `game_main 0x3F968` (Esc `0x3AE18 == 1`), `0x3F978`/`0x3F98C` (P
  `0x3AE18 == 0x19`, zeroed), `palette_cheat_toggle 0x3FA44` (Space `0x3AE18 == 0x39`, toggles
  `0x3FA42`). The ledger's `readingPc` is the prefetch PC (`0x3AE68`/`0x3AEA2`/`0x3AEBE` for the
  three reads); the full table is in the skill's `formats.md` §5.6.

## 7. Reading list

- #477 body (the campaign), the sitting records under `docs/handoffs/` (`the-st-431-after-agent-kit.md`,
  `the-st-477-after-s1-the-unpack.md`, `the-st-480-after-s2-reversible-c.md`,
  `the-st-483-after-s3-assets.md`, `the-st-488-after-s4-inputs.md`,
  `the-st-478-after-s5-the-rebuild.md`), the successor briefs
  (`the-st-480-rick-dangerous-s2.md`, `the-st-488-rick-dangerous-s4.md`,
  `the-st-478-rick-dangerous-s5.md`, `the-st-496-rick-dangerous-s6.md`).
- `design/analysis-toolchain.md` §1.4 (address classes), §4.3 (session store), §5 (the reversible C),
  §6 (assets and inputs), §7 (the kit and the process), §9 (checks), §10–§11 (what is open).
- `design/disk-loader.md` (containers, BPB, root), `design/machine-debugging.md` §4 (the probe and
  its dumps), `design/host-layer.md` §9 (the content-addressed store).
- Skills: `.hermes/skills/the-st-game-revival/`, `the-st-disk-analysis`, `the-st-analysis-toolchain`,
  `the-st-machine-debugging`.
