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
rebuild` and `check-rebuild` — the rebuilt image is byte-identical to the owner's); sitting 6
(S6, 2026-12-21, docs-only above `7ba0288c`) took the guide — the mechanics document cited into
the reversible C, written outside `the-st` under
`/opt/data/the-st-analysis/rick-dangerous/guide/` (11 markdown files + its HTML edition; its scratch citation checker
`work/guide-citations.py` prints 0 unresolved), with its fresh measurement of the P-pause death
request `0x3DB1A` and the store revisions; sitting 7 (S7, 2026-12-22, docs-only above `73dc7ebd`,
the S6 landing) took the campaign screen — re-read this document, the skill and its references
against what S1–S6 actually landed, corrected every stale sentence, count, path and pointer in
place (no addenda), recorded the screen (`docs/handoffs/the-st-498-after-s7-campaign-screen.md`)
and **closed #477**. The skill `.hermes/skills/the-st-game-revival/` carries the same process
as operating instructions (commands, traps, formats, witnesses); the sitting records live beside this
file under `docs/handoffs/` (`the-st-477-after-s1-the-unpack.md`,
`the-st-480-after-s2-reversible-c.md`, `the-st-483-after-s3-assets.md`,
`the-st-488-after-s4-inputs.md`, `the-st-478-after-s5-the-rebuild.md`,
`the-st-496-after-s6-the-guide.md`, `the-st-498-after-s7-campaign-screen.md`,
`the-st-485-487-after-asset-decoders.md`). The campaign is
closed; **#485/#486/#487** (the asset decoders) landed 2026-12-23
(`the-st-485-487-after-asset-decoders.md`), **#479** (`depack`) landed with
`MedwayPack.Depack`, `analysis-cli depack`, `check-depack` (`the-st-479-after-depack.md`); **#490**
(raw IKBD injection on a floppy boot, with its residue #519) landed 2026-12-25 (`c38b550b`:
`keys --floppy` with `--scancode` / `--stick`, `check-input-inject` 23 `ok`). **Map #549**
(2026-12-26 → 28) then took the guide from a markdown tree and a scratch HTML recipe to the book
the tree's own tools build, check and cite (§4.9); it closed on 2026-12-28, and the one gap the
book admitted (chapter 15's three static-only screens) was measured in a live run afterwards
(§4.9, the last paragraph).

## 1. The rules the campaign runs on

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched in every sitting
  (`git diff --stat <base> HEAD -- src/TheST.Machine` empty) unless a ticket owns analysis-layer code;
  a machine defect found on the way is its own ticket, never fixed here.
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/`: each project's own `disks/` — the
  copy is `project/disks/05a43357dff2f9ab.st` — holds the image, its `work/` the unpacked image
  and probes). `the-st` carries the tooling, the process, the records and the briefs.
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
| 1 | **intake** | copy the owner's image from `/opt/data/the-st/store/` into a project's `disks/` (each `init`'d project carries its own: `project/disks/05a43357dff2f9ab.st`, S7); never commit it; name it by the spool handle (first 16 hex of sha256) | the image's sha256, size and spool name recorded in the project's `analysis/` | the store's handle convention (`design/host-layer.md` §9) |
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
| 13 | **the guide** | write the mechanics document outside `the-st` (`/opt/data/the-st-analysis/rick-dangerous/guide/`; S6 #496 wrote 11 markdown files, rewritten for a human reader per §4.8 — 17 markdown files, 2 387 lines, `img/`, `audio/`, the HTML edition `rick-dangerous-guide.html` built per `process.md` §4.6), cited into the reversible C; re-check it with the scratch citation checker `work/guide-citations.py` | every claim names its function/declaration/data-vocabulary name with its address or a bare address, marked *(static)* or *(measured)*; the checker prints **0 unresolved** over its own counts (201 address tokens, 0 name+address pairs, 289 symbol mentions, 17 files — §4.8; S6's 11-file document: 1 659 / 517 / 83) | the guide's citation rule (`the-st-game-revival` SKILL.md; `references/witnesses.md`) |

## 3. The campaign map (slices S1–S7, #477's body)

| slice | the ask | witness | state |
|---|---|---|---|
| **S1** | the unpack and the process kernel: A1–A4 | unpacked image (base, range, sha256) + `compile --verify` equal on it; `design/game-revival.md` + `.hermes/skills/the-st-game-revival/` seeded; missing-tooling tickets filed | **landed 2026-12-21** (`docs/handoffs/the-st-477-after-s1-the-unpack.md`) |
| **S2** | the game's reversible-C project(s): the decompiled title named with evidence (session store `session --lint` clean at scale), every function equal under `compile --verify`; the naming workflow written down | project(s) at scale: functions/statements verified equal, lint clean, the naming rules in the skill | **landed 2026-12-21** (`docs/handoffs/the-st-480-after-s2-reversible-c.md`) |
| S3 | the assets: screens, sprites/tiles, palettes, sounds/music extracted and round-tripped; the format documented | each asset PNG/SND round trip identical; the decode documented with its addresses | **landed 2026-12-21** (`docs/handoffs/the-st-483-after-s3-assets.md`; missing decoders **#485/#486/#487**) |
| S4 | the inputs: the key map resolved against the live machine and the game's own read sites | `keys` on the rebuilt title; each control attributed to its reading PC | **landed 2026-12-21** (`docs/handoffs/the-st-488-after-s4-inputs.md`; the in-tree injection instrument filed **#490**; the witness ran on the scratch driver `work/s4-injector/`) |
| S5 | the rebuild: FAT12 volume writer, `.st` encoder, `rebuild` verb, `check-rebuild` rows, `validate.sh` row; rebuilt PRG bytes equal original files and rebuilt image sha256 equal `05a43357…f580` | the image hash equals the original's; the rebuilt disk boots the title with the same boot/probe witness | **landed 2026-12-21** (`docs/handoffs/the-st-478-after-s5-the-rebuild.md`; `VolumeWriter`, `StWriter`, `analysis-cli rebuild`, `check-rebuild` 39 `ok`) |
| S6 | the guide: mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer, controls, cited into the reversible C | the document reviewed against the code: every claim names its function or address | **landed 2026-12-21** (`docs/handoffs/the-st-496-after-s6-the-guide.md`; the guide at `/opt/data/the-st-analysis/rick-dangerous/guide/` — 11 markdown files + its HTML edition, citation checker 0 unresolved; docs-only, sources identical, `validate.sh` not owed) |
| S7 | the campaign screen: re-read the skill/design against what the sessions actually did; close #477 | the process doc and skill match the landed tooling and its evidence | **landed 2026-12-22** (`docs/handoffs/the-st-498-after-s7-campaign-screen.md`; docs-only above `73dc7ebd`, sources identical `70a38d3d…`; #477 closed) |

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
  `formats.md`; in-tree decoder `MedwayPack.Depack` / `analysis-cli depack` (#479, landed) and the
  S1 reference `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py` (file-only). Its
  output, `rick-unpacked.prg` (227 278 B, sha256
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
  `table[(type-1)]`; the table itself has **74 longword entries**, S6: types 24–73 all point at
  the generic object handler `fn_03ed48 0x3ED48`, type 74 is `level_script_step 0x3D442`, and
  there is no `0xFFFF` sentinel — the 25 unique pointers are what the seeds measured); the four
  callbacks built with `lea a2, ...`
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
  `player_type_word` `0x3C33A` (renamed in S6 from the S2 misnomer `level_complete_flag`),
  `bonus_timer_*` `0x3DA04..08`.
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
  `draw_tilemap 0x3B978` → `draw_tile 0x3BA74`). **Decoded since #485**: the layout is
  `plane-byte-rows` (`assets tile --layout plane-byte-rows --png … --png-roundtrip` writes the
  tile-sheet PNG; all three slices round-trip `identical: true`).
- **Macro tiles and maps**: `macro_tile_table` `0x14BDA..0x15BDA` = 256 × 16 B (4×4 blocks of 8×8
  tile indices, index `byte<<4`; renamed from S2's misleading `tile_gfx_8x8`); `level_maps`
  `0x12C0A..0x14BDA` = 8 144 B = **47 sub-screen maps** (8 bytes wide × 9..73 rows of macro-tile
  indices) reached from the level records at `0x3D10E` (**five** × 20 B, S6: four levels plus the
  epilogue record at `0x3D15E` — `LONDON, MUCH MUCH LATER`, text `0x3D900`; S3 measured 4
  because only the four levels are loaded by the level counter) through the 47 14-byte sub-screen
  records `0x3920C..0x3949E` (word selector, long map, long exit table, long spawn list); levels
  0..3 hold 9/11/18/9 sub-screens; `render_map_buffer 0x3BA14` builds the 44×32 B buffer `0x3BD6A`
  (1 408 B), `tile_collision_test 0x3E95C` uses the 256 B mask tables `0x3BB0A`/`0x3BC0A`.
- **Entity sprite frames** — `0x1DBDA..0x32BDA` = 86 016 B = **256 frames × 336 B** (32 px × 21
  rows; 16 B/row = four big-endian longword planes, no mask field: transparent where all planes
  are 0, mask `~(p0|p1|p2|p3)` computed by `entity_dispatch_draw 0x3CC1E`); frames are named by 40
  animation lists in `0x38782..0x38C7E` (longword pointers, `0xFFFFFFFF` end) hung off the 71
  non-empty 16-byte type records `0x39920..0x39DD0` (`init_object_from_type 0x3B32E`). **Decoded
  since #486**: the layout is `longword-row` (`assets sprite --layout longword-row --png …
  --png-roundtrip` writes the frame-sheet PNG; 256 frames, 86 016 B, `identical: true`).
- **Sound and music** — the engine + data is one contiguous `lea(pc+…)`-relative region
  `0x367FC..0x38782` (8 070 B; code `0x367FC..0x3730C` = 17 routines, data `0x3730C..0x38782`).
  Extracted and wrapped by `assets sndh --init 190 --exit 0 --play 508 --title "Rick Dangerous"`
  → `identical: true`, 8 118 B. **Decoded and playable since #487**: `assets sndh <driver> --player`
  wraps it relocatable (44 absolute-long sites rebased by an init shim — the
  `sound_timer_install 0x36BF2` vector write `$134 ← $00036C0E` among them — subtune 0..8 →
  channel-table booking, play `sound_tick`, exit `psg_reset`) and `assets sndh decode <driver>`
  answers the tables, the decoded streams and the per-tick YM2149 register writes; songs 0..8's
  24 ticks render the same 268 writes as the machine's own PSG capture. **Every booking rendered
  since #561**: `TrackerEngine.TimerInterrupt` is `sound_timer_isr`, the timer lanes' streams are
  read through the body window (they sit at `0x3FB72`/`0x418DE`/`0x42994`, outside the driver
  region), the analysis layer's YM2149 synth (`PsgSynth` + the measured `YmLevels` table) renders
  each booking to mono 44.1 kHz, and `assets sndh render` writes the clips and their facts —
  29 clips (9 songs, 17 effects, 3 timer lanes at 4 915.2 Hz: TACR 6 / TADR 5) with
  `guide/audio/catalogue.json`, regenerated by `guide/audio/render.py`. Tables measured: channel table `0x36AF4` 29 × 8 B (0 music / 1 effect / 2 timer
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
- **The instrument the slice needed was filed as #490 and landed 2026-12-25** (`c38b550b`, PR
  #533): `keys <rom> --floppy <image> --scancode MAKE:DOWN:UP` / `--stick PORT:LEVELS:DOWN:UP`,
  with the run conditions and peeks of #519 (`--expect`, `--stop-when`, `--peek`); the code is
  `Analysis/Inputs/InputSchedule.cs` and `KeysCli.cs`, the check `check-input-inject` 23 `ok`, the
  record `the-st-490-after-input-inject.md`. S4 had measured on a scratch driver outside the-st
  (`work/s4-injector/`): the tree's own `Machine` + `Controllers.Press/Release` (scancodes) and
  `Controllers.Stick` (stick records) at frame boundaries, with `MachineDebugger`/`InputView` for
  the ACIA ledger — the `keys` verb is that driver in the tree.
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
- **Settled after the map (2026-12-28)**: the branches S6 left static-only — `enter_high_score`'s
  name entry, the level-select screen (`level_intro_screen`) and the epilogue — were reached in a
  live run with the #490 instrument (the state each starts from set in memory: `current_level` and
  the player to the end-of-level edge for the epilogue, the GAME OVER path, then the cheat name
  typed with the joystick; the screens, the inputs and the outcomes are the game's). What the run
  settled and corrected is in the guide's chapter 15 and chapter 11: the entry's grid cursor
  starts on the `END` cell and its field marker on the first cell, the `←` cell steps the entry
  pointer back one cell (the letter is replaced by the next pick), `POOKY` + `END` sets the flag
  and writes 700 000 with the name at the top of the table; the winning award is 100 000 per life
  left **and one more** (700 000 with the six lives a game starts with); the level select draws
  `unlock+1` names and fire loads the marked mission; the epilogue is the fifth level record's
  briefing. S6 settled the other two earlier: Esc during a fall did not restart (runs
  10/11) because the "fall" was the death animation (`0x3DB04` set, `game_main` 0x3F816 skips the
  Esc test at 0x03F968 while it is set); after the second P the player "moved without input"
  because a pending death request `0x3DB1A` was waiting during the pause (§4.7).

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

### 4.7 the guide (S6, 2026-12-21, docs-only above `7ba0288c`)

> **Superseded in shape by §4.8** (2026-12-22, #505): the mechanics document below was rewritten
> for a human reader — 17 markdown files, 2 387 lines, `img/`, `audio/`, the rebuilt HTML edition.
> The S6 counts in this section are the document it started from.

The product is the guide, **outside `the-st`**: `/opt/data/the-st-analysis/rick-dangerous/guide/`
— `README.md` + `01-boot-and-memory-map.md`, `02-main-loop-and-screen-flow.md`,
`03-level-and-map-formats.md`, `04-entities.md`, `05-scoring-timer-lives-highscores.md`,
`06-input-and-cheats.md`, `07-sound-and-music.md`, `08-graphics.md`, `09-copy-protection.md`,
`10-open-questions.md` (11 markdown files, 1 451 lines) plus its self-contained HTML edition
`rick-dangerous-guide.html` (one self-contained file: the whole guide, the title's graphics decoded
from the body image and embedded as previews — see the HTML bullet below). Every claim is marked
*(static)* (read from the
reversible C and the tables) or *(measured)* (S4/S6 scratch-driver runs under EmuTOS 1.4), and
cited: a function + address (`src/statements.c`), a declaration + address
(`decl/declarations.c`), a data-vocabulary name + address (the session store), or a bare
address. Body addresses at base `0x00CB04`; loader addresses (`RICK.DAT`, base `0x0157D4`) named
as such.

- **The citation witness**: `work/guide-citations.py` (scratch, no ticket;
  `analysis/s6-guide-citations.txt`) — **address tokens 1 659, name+address pairs 517, symbol
  mentions 83, unresolved 0**. Addresses resolve against `statements.c` literals and
  `declarations.c` blob ranges (body project), plus the unpacked loader / `RICK.PRG` projects
  and the S4/S6 ledger reading PCs (`analysis/s4-keys-title.json`, `work/s4-injector/results/*.json`);
  `name 0x…` pairs against the address the project/store places the name at; backticked symbols
  against the C/store vocabulary (the one retracted name quoted, `level_complete_flag`, is
  allow-listed as a retraction).
- **S6's own measurement** (`work/s4-injector/scripts/s6-pause.json` → `results/s6-pause.json`
  + `results/s6-pause.json.frames.csv`, the S4 scratch driver, EmuTOS 1.4; the `.frames.csv` name
  is the result's own name plus `.frames.csv`, S7): frames 2240–2281 — at 2241
  `0x3DB1A = 0x00FF` (a pending **death request**) with `0x3DB04 = 0x00`; x frozen at `0x22`
  through the pause loop 0x03F98C; at 2281 `0x3DB04 = 0xFF`; frames 2282–2334 `0x3C33C = 3`,
  x +3/call `0x22 → 0x70`, y `0x8B → 0x80 → 0xDF` (the death animation); Esc make at 2320
  (`0x3AE18 = 0x01` at 2322) does not leave the play loop. The entity pass of the pause frame
  raised `0x3DB1A` (hazard handlers; tested first in `player_update_handler` at 0x03DC56), the
  pause was entered before the next player update could take it, and the resume took it:
  `player_die 0x3E3D0` → `game_over_flag 0x3DB04 = 0xFF` → the death branch at 0x03DC4A /
  0x03E432. `game_main 0x3F816` branch at 0x03F932 skips the Esc test (0x03F968) while
  `0x3DB04` is set, and the test also sits after the `0 < x < 0xE8` bounds check — S4's
  "Esc during a fall" and "movement after the second P" are one mechanism.
- **Store revisions** (`/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`, now
  **181 names**, `--lint` clean, `./verify` `equal: true`, `analysis/s6-verify.json`,
  `analysis/s6-session-lint.json`): `level_complete_flag` at `0x3C33A` revised to
  `player_type_word` (word 0 of the player entity record, slot 1 of `0x3C2EE`); `score_state`'s
  "name lengths" evidence corrected — `0x3CF16` bullets / `0x3CF18` dynamite sticks / `0x3CF1A`
  lives are drawn as runs of glyphs `0x0A`/`0x0B`/`0x0C` and are the three trainer patch sites;
  `spawn_records` `0x39DD0` added (523 × 6 B).
- **Format corrections the guide read from the C** (brought into the skill's `formats.md` and
  §6 below): the level list has a **fifth record** at `0x3D15E` (the `LONDON` epilogue, text
  `0x3D900`, script `0x38954`, first sub-screen `0x3920C`, loaded by `level_load 0x3D174` after
  level 3; `check_level_exit 0x3B60C` awards `0x00100000` per life before it when the select path
  was not used); the dispatch table `0x3C6CC` is **74 longword entries** (24–73 → `0x3ED48`, 74 →
  `level_script_step 0x3D442`, no `0xFFFF` sentinel); `POOKY999` in the name-entry field
  (`0x3ABAC`, longs `0x504F4F4B`/`0x59393939`) sets the level-select enable `0x3B4B0 = 0xFF`
  at 0x03AD9C, and `level_intro_screen 0x3B4B2` returns at 0x03B4C0 unless `0x3B4B0` **and**
  `0x3B4AE` are non-zero.
- **The sitting's bar** (docs-only): sources identical to `7ba0288c`
  (`git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` = `70a38d3d…` on both
  sides) → `scripts/validate.sh` **not owed / not run**; the eight quick readings re-taken on the
  fresh worktree (`volume 64`, `disasm 50`, `reversec 102`, `st-calls 48`, `assets 54`, `probe
  42`, `trace-diff 18`, `rebuild 39`); four projects' `./verify` `equal: true`; the store lint
  clean; the citation checker 0 unresolved; `src/TheST.Machine` untouched; no bless owed.
- **The HTML edition** (`guide/rick-dangerous-guide.html`, 605 KB, built after S6 landed — S7):
  one self-contained page, no external request, the markdown converted chapter by chapter and the
  title's graphics decoded from `work/body-015C5A.bin` and embedded as base64 PNG previews (the
  title screen and the three banners compared pixel-for-pixel with S3's round trips; the glyph/tile
  sheets, entity frames, sub-screen maps, HUD icons). Build recipe, the traps (a wrapped markdown
  line starting `#<digits>` parsed as an H1; palette channels scaled `n * 0x22`; no
  `loading="lazy"` on data URIs; the Download button's snapshot) and the verification: `process.md`
  §4.6. The citation checker reads the 11 markdown files (not the HTML); the guide's own `README.md`
  was corrected in S7 (the store count 180 → 181, the revision S6 recorded).
- Record: `docs/handoffs/the-st-496-after-s6-the-guide.md`; brief rewritten as
  `docs/handoffs/the-st-496-rick-dangerous-s6.md`; S7 filed as **#498** and landed as
  `docs/handoffs/the-st-498-after-s7-campaign-screen.md` (the campaign screen; #477 closed).

### 4.8 the guide rewritten for a human reader (2026-12-22, #505)

The owner's verdict on the S6/S7 guide: accepted in substance (the revival section in
`the-st-software` too — reverse engineering is fine, copying is not encouraged), but **"a story for
a human who is not expert in the the-st machine rather than for you"**. Six rules:

1. outside the memory map, no memory addresses — the routines and variables the analysis devised;
2. a vocabulary for an average reader, every Atari ST mechanism introduced before it is used;
3. explain more, give context — the compact clever style is hard to follow;
4. add the sound and the music as artefacts, not only the images;
5. quote real excerpts of the reversible C as fenced code sections for the critical algorithms;
6. since every map, trap and enemy was reversed, add a full solution for the players beside the
   technical guide.

The rules, the book's shape and the recipe are the skill's `references/guide-writing.md`.

**The book** (`/opt/data/the-st-analysis/rick-dangerous/guide/`, **17 markdown files, 2 387
lines**): `README.md` (About: rules, two parts), **`00-manual.md`** — the one-page manual for the
player (the story, the goal, the controls to start and to play, how to make progress without
spoilers; added on the owner's request, 2026-12-22) — **Part I — Playing**: `01-the-game.md`,
`02-how-to-play.md`, `03-walkthrough.md` — **Part II — Inside the machine**:
`04-the-disk-and-the-machine.md`, `05-memory-map.md` (the one chapter of addresses),
`06-boot-and-screens.md`, `07-graphics.md`, `08-the-levels.md`, `09-the-cast.md`,
`10-the-player.md`, `11-score-lives-highscores.md`, `12-input.md`, `13-sound.md`,
`14-copy-protection.md`, `15-open-questions.md`. `img/` (65 files, the 47 sub-screen maps
included), `audio/` (`title-tune.mp3` 59.3 s, `level-1-tune.mp3` 16.3 s, `sound-effects.mp3`
8.0 s, and `rick_dangerous.sndh`), `rick-dangerous-guide.html` **2 602 212 bytes** (everything
embedded: images, audio and the SNDH as data URIs; palette swatches; sidebar TOC + filter).

**What was measured for the rewrite** (scratch tools, outside `the-st`): the audio — a dotnet
console on `Machine.Sound` / `Sound.BlockFirstTick` / `BlockCount` / `Block` /
`BlockResampler` recording the emulator's own PSG output at 44.1 kHz, with the sound state per
frame (`*0x36BF1` id, `0x36BEE` state): the title tune is **song 4** (id 5, replay 1) and is
2 963 frames / 59.3 s long and loops; the South America tune is **song 0** (id 0, replay 0) and
is 814 frames / 16.3 s and stops; **effects are silent while a song plays** (`sound_play`'s
effect branch returns when the state byte is 1), so the first sixteen seconds of a mission have
no shot sounds. The code confirms each of the three (read again 2026-12-22): `game_main` calls
`sound_play` with `d0` = 5 (id 5, table row 5, song 4) and the replay flag 1; `level_briefing`
calls it with the level number and flag 0; the effect branch returns on a state byte of 1 or
negative; `sound_tick`'s end-of-song path calls `psg_reset` when the replay flag is 0 and
re-plays the same id with flag 1 when it is not. The `song 5` of the frame trace was the id. The channel table `0x36AF4` read out: ids 0–3, 4, 5, 6, 7, 27 = songs 0–3, 7, 4,
5, 6, 8 (music); 8, 10, 19 = timer-effect streams (shot, explosion, death); the rest = the 20
effects. The screens: the walkthrough's 47 sub-screen lists were generated from the records (map
rows, exit tables, spawn census), never typed.

**What was measured after the first pass**: the exit table of screen 0 (South America) names its
left edge (y = 192) as *the end of the level*. A scratch injection run (`t-left-exit5.json` →
`analysis/s8-left-exit.json`; the 06 script's three triggers 1700/2000/2100 are what reach play —
the earlier `t-left-exit…4` runs lacked the frame-2000 trigger) shows Rick's x goes 8 → 4 and
stops: a wall four pixels from the edge, `current_level` stays 0. The guide's walkthrough and
chapter 15 state it as measured.

**The audio clips were decoded by the browser's own decoder**: WebAudio `decodeAudioData` on the
embedded data URIs gives 59.33 s / 16.30 s / 8.05 s at 44 100 Hz mono (matching `ffprobe`;
`analysis/s8-audio-check.json`). **What is not verified**: the `<audio>` element's own loading —
in the headless browser it stays at `readyState 0` / `networkState 2` for `data:`, `blob:` and
`http:` sources alike, so the player UI was not exercised.

**The witnesses re-taken** (docs-only landing, sources unmoved): the citation checker
`work/guide-citations.py` → **address tokens 201, name+address pairs 0, symbol mentions 289,
unresolved 0** over the 17 markdown files (`analysis/s8-guide-citations.txt`); the guide's HTML
rebuilt (`build_html.py` in scratch) and rendered on localhost (17 sections, 58 images loaded,
3 audio players, 2 × 16 swatches, 13 code blocks); the four `./verify` `equal: true` unchanged; the store lint
181/181 clean; `the-st-software` commit `09086bc` carries the new guide under
`revivals/rick-dangerous/guide/` (99 files changed).

### 4.9 The book and its tooling — map #549 (2026-12-26 → 28, closed)

Map **#549** carried the guide from a markdown tree with a scratch page recipe to a book built and
checked by `analysis-cli`, with its data extracted by the title's own scripts and its citations
resolved against the projects and the store. Every ticket closed; the book lives in
`the-st-software` `revivals/rick-dangerous/guide/` (18 markdown files, 4 122 lines; `img/`,
`img/external/`, `maps/` 20 files, `audio/`, `tools/` beside it).

| ticket | what landed | command / artefact |
|---|---|---|
| #550–#553, #555–#560 | the v2 notation ruled, compiled, emitted; the four projects migrated, the shared tables declared, the four naming passes landed | `design/reverse-c-notation.md`, `design/analysis-toolchain.md` §5.5; `./verify` `equal: true` on the four projects |
| #517 | the guide's citation checker: `check-citations` and `excerpt` | `analysis-cli check-citations <guide-dir> --project … --store <id>.json [--ledger …]` (the store is the **file**); `excerpt <project> <function> [--book] [--lines a..b]` |
| #561 | every sound rendered: the 29 bookings of the channel table to MP3 and a catalogue | `analysis-cli assets sndh render <driver> --body <project> --wavs <dir> --catalogue <file>`; `guide/audio/` (29 clips + `catalogue.json` + `render.py` + `rick_dangerous.sndh`) |
| #562 | the book's sound: a player at every mention, chapter 13 rewritten | `::audio{src=audio/x.mp3}` directives, 57 players on the page |
| #563 | the level scene data: 47 screens, 106 exits, 476 spawns, the two 256-byte collision-mask tables, 49 animation lists, 5 level records, 3 palettes, the 1 018 macro map rows, the 256 × 16 macro tile table | `python3 tools/extract_scenes.py` (every count asserted, the census checked against chapter 3) → `tools/levels.json` |
| #564 | the four stitched level maps: aligned screens, borders, exit/entry markers, connectors, a layout JSON | `analysis-cli guide maps <levels.json> --images <dir> --out <dir>` → `level_{0..3}.{png,svg,json}` (bounds 2304×2848, 2816×2208, 4608×2176, 2304×1024; 0/0/10/0 connectors) |
| #565 | the self-contained book builder and its check | `analysis-cli guide build <guide-dir> [--out page.html]`, `guide check <guide-dir\|page.html>`; the builder is `Analysis/Guide/` (`GuideMarkdown`, `GuideManifest`, `GuideBuilder`, `GuideCheck`, `GuideTemplate`) |
| #566 | interactive maps: `::map{level src width height caption}` → a one-screen-wide figure opening a 1:1 scrollable pane (Esc/Close, arrows/PgUp/PgDn/Space/Home/End) | `GuideMarkdown`/`GuideTemplate`; 9 figures on the page |
| #567 | the map overlays: the objects layer (family groups by the census names, one 8×8 symbol per spawn, a legend) and the collision-mask layer (per-type hidden groups, merged rects), `::map{objects= masks=}` stacking the layer as an inline `<svg class="guide-map-layer">` with one checkbox per mask type | `guide maps` writes `level_<N>.objects.svg` / `level_<N>.masks.svg` (`ObjectFamilies`, `MaskLayers` in `LevelMaps.cs`); `check-guide` 63 |
| #568 | the GIF writer and the twelve animations | `analysis-cli assets gif <frames-file> --width --height --frames a,b,… --palette … --delay … [--scale N] --write out.gif` (round trip through `Gif.Read`), `python3 tools/anim_gifs.py [--check]` |
| #569 | the book standalone: no trace of the project, the sessions or a dated stamp, with `banned-tokens.txt` (22 rules) | `guide check` `banned-token`; the banned list is graded against the page's visible text |
| #570 | seven external pictures (box, manual, leaflet, ad, review) with `SOURCES.md`, and the credits appendix (`16-credits.md`) | `revivals/rick-dangerous/guide/img/external/` |
| #571 | the figure kit: diagrams and timing graphs from declarative `::figure{…}` blocks rendered inline | `Analysis/Guide/` figure renderer; 16 figures on the page, `check-guide-figures` 31 |
| #572–#575 | chapters 4–5/15, 6–7, 8–9, 10–12 rewritten for progression with their figures | the book |
| #576 | the book's C excerpts in the v2 notation: 14 fences (10 whole functions, 4 fragments) in the book form | `excerpt --book` (the trailing `  // 0x…  <listing>` comment dropped, everything else byte-identical), `--lines a..b` for the slices; `check-citations` grades the fences (14 blocks, 4 fragments) |
| #577 | the closing sweep: skills reconciled, docs brought up to the landings, the next-book checklist, the READMEs re-quoted, the map closed | `revivals/NEXT-BOOK.md` in `the-st-software`; this document |

**The book's final readings** (2026-12-28, on the closed map's tip): guide **18 markdown files,
4 122 lines**; page `rick-dangerous-guide.html` **10 310 605 B**, sha256 `4cd422c2…`, rebuilt equal
to the committed file; `guide check` clean — **134** hrefs (133 anchors + one SNDH download), **209**
ids, **111** data URIs (one per distinct file: 77 images, 7 external, 12 GIFs, 29 clips, 4 maps, the
SNDH), 0 external, 0 banned tokens of 22 rules, **25** inline svgs (16 figures + 9 map layers),
2 palettes of 32 chips; `guide build` counts: 17 titled files / 18 chapters, 77 images, 57 audio
players, 111 assets, 66 directives, 16 figures, 9 map figures; `check-citations`: **203** address
tokens, 0 pairs, **479** mentions, **0** unresolved over the 18 files (chapter 5 holds the
addresses); `anim_gifs.py --check` 12/12.

**After the close — the book's last gap.** Chapter 15's three static-only screens — the epilogue,
the name entry, the level select — were measured in a live run on 2026-12-28 with the #490
instrument and a scratch driver outside the-st (`work/last-gap/`: the `keys` loop plus a poke at a
frame boundary and a decoded-screen save): the epilogue's briefing, the GAME OVER screen, the name
entry (typed `POOKY` → `END` with the joystick: flag `0x3B4B0` = `0xFF`, table row 0 =
`700000 POOKY`), the hall of fame, the level select (row 2 → EGYPT). Five measured screenshots
are in the guide. The run also corrected two lines of the book: the winning award is 100 000 for
every life left **and one more** (7 × 100 000 with the six lives a game starts with), and the
name entry's `←` cell steps the entry pointer back (the letter is replaced on the next pick)
rather than erasing it at once. Guide after the change: 18 markdown files, 4 194 lines; page
10 330 012 B, sha256 `5e705b17…`; `guide check` clean (134 hrefs, 209 ids, 115 srcs / 116 data
URIs, 86 image slots, 0 external, 0 banned tokens, 25 svgs); `check-citations` 203 address tokens,
0 pairs, 480 mentions, 0 unresolved, 14 blocks.

## 5. The missing-tooling register

| tool | state today (measured on `0d98cd1e` S1 / `dfe5d75a` S2 / `0a04619e` S3 / `179ffb67` S4 / `b169eac5` S5 / above `7ba0288c` S6 / above `73dc7ebd` S7) | what it blocks | ticket |
|---|---|---|---|
| FAT12 volume writer (`Volume` was read-only) | **landed S5** — `VolumeWriter.ReplaceFile` (`Analysis/VolumeWriter.cs`) with `Volume.LogicalImage`/`ClusterBytes`/`ClusterOffset`; same-size in place on the file's chain | putting a rebuilt file's bytes back on its cluster chain | #478 (closed) |
| `.st` raw encoder (`StReader` had no writer) | **landed S5** — `StWriter.Encode`/`Write` (`Media/StWriter.cs`), length validated against `LookupSize` | writing a rebuilt `.st` container | #478 (closed) |
| `analysis-cli rebuild` verb | **landed S5** — `rebuild <project> --image <image> [--write <out.st>] [--path <p>]`, `ok`/`equal`, exit 1 on `equal:false` | the S5 round trip | #478 (closed) |
| `check-rebuild` harness row + `validate.sh` row | **landed S5** — 39 `  ok  ` rows over literal fixtures | a graded witness for the rebuild | #478 (closed) |
| `analysis-cli depack` (the Medway packer decoder) + `check-depack` | **landed #479** — `MedwayPack.Depack` (`Analysis/MedwayPack.cs`), `analysis-cli depack <file> [--out <prg>]` and `check-depack` (22 `  ok  ` rows over literal fixtures; external witness `RICK.DAT` → sha256 `3401459f…`) | re-unpacking a packed title from the tree alone | #479 (closed) |
| 8-px row-interleaved plane-byte bitmap tiles (font `0xCC0A`, tilesets `0xEC0A`/`0x10C0A`): `assets tile` has word-interleaved (width % 16) and contiguous-planes only | **landed #485** — `PlanarLayout.PlaneByteRows` + `assets tile --layout plane-byte-rows --png` sheet (grid of ≤ 16 columns, `sheet=` rule in the `tEXt` metadata) | PNG round trip of the font and both tilesets (`identical: true` on the owner's body) | #485 (closed) |
| unmasked 4-plane longword-row sprites (entity frames `0x1DBDA`, 256 × 336 B): `assets sprite` expects five-field masked 16-px groups | **landed #486** — `assets sprite --layout longword-row` + `--png` frame sheet (grid of ≤ 16 columns, `sheet=sprites,…` in the `tEXt` metadata) | PNG round trip of the 256 entity frames (`identical: true` on the owner's body) | #486 (closed) |
| PSG tracker decode + a real SNDH player (driver `0x367FC..0x38782` wraps and round-trips; the timer vector is absolute, `sound_play` takes a channel index and a replay flag, tempo is MFP Timer A) | **landed #487** — `SoundTrackerDriver`/`TrackerEngine` (decode + per-tick register writes), `SoundTrackerPlayer.Wrap` (relocatable player, subtune 0..8 → booking), `assets sndh --player` / `assets sndh decode`; songs 0..8's 24 ticks equal the machine's `PsgCapture` (268 writes) | a playable SNDH and a decoded song compared with the PSG capture | #487 (closed) |
| raw input injection on a floppy boot with ACIA reading-PC attribution | **landed #490** (with the run conditions and peeks of #519) — `keys <rom> --floppy <image> --scancode MAKE:DOWN:UP` / `--stick PORT:LEVELS:DOWN:UP` with `--expect`/`--stop-when`/`--peek` (`Analysis/Inputs/InputSchedule.cs`, `KeysCli.cs`, `check-input-inject` 23 `  ok  `; record `the-st-490-after-input-inject.md`) | attributing the title's stick/key read sites (`0x3AE17`/`0x3AE18`) to injected bytes from the tree alone; the live run of `enter_high_score`, the level-select screen and the epilogue (the guide's chapter 15, measured 2026-12-28) | **#490**, #519 (closed) |
| the guide's citation checker (every citation resolves) | **landed #517**, extended by #576 — `analysis-cli check-citations <guide-dir> --project … --store <analysis>.json --ledger …` (the store is the **file**; the four projects are `body`, `rickdat`, `rickprg`, `unpacked`) and `excerpt <project> <function> [--book] [--lines a..b]` (`Analysis/Guide/`, `check-citations` 22 `  ok  ` after the book-form rows); on the closed map's guide: 18 files, 203 address tokens, 0 pairs, 479 mentions, **0 unresolved**, 14 fenced blocks / 4 fragments graded | re-checking a guide's citations after an edit | #517 (closed) |
| **the book's sound**: a player at every mention, chapter 13 rewritten | **landed #562** — `::audio{src=audio/x.mp3}` directives inlined as data URIs, 57 players on the page, each sound's clip beside its mention | the book's sound chapter | #562 (closed) |
| **the level scene data** (screens, exits, spawns, collision masks, animation lists, level records, palettes, the macro rows and the macro tile table) | **landed #563** — `python3 tools/extract_scenes.py` (stdlib only; every count asserted, the per-screen census checked against chapter 3) → `tools/levels.json` (47 screens, 106 exits, 476 spawns in 523 slots, 2 × 256-byte mask tables, 49 animation lists, 5 level records, 3 palettes, 1 018 macro rows, the 256 × 16 macro tile table) | what maps, overlays and GIFs read | #563 (closed) |
| **stitched level maps** | **landed #564** — `analysis-cli guide maps <levels.json> --images <dir> --out <dir>` (`Analysis/Guide/LevelMaps.cs`): per level a stitched PNG, a self-contained SVG (the PNG as a data URI, labels, connectors) and a layout JSON (`the-st/<game>/level-layout/1`); bounds 2304×2848 / 2816×2208 / 4608×2176 / 2304×1024 (castle 10 connectors) | the book's four maps | #564 (closed) |
| **the map viewer in the book** (`::map{level src width height caption}` → a one-screen-wide figure opening a 1:1 scrollable pane) | **landed #566** — `GuideMarkdown`/`GuideTemplate`/`GuideCheck`: one `<img>` data URI per map (`data-asset` on a repeat), a full-viewport pane, Esc/Close, arrows/Page/Space/Home/End; the `<image>` stays inside the `<img>` so `svg-external` is not tripped | a map read at natural size | #566 (closed) |
| **the map overlays** (objects and collision masks, one checkbox a type) | **landed #567** — `guide maps` writes `level_<N>.objects.svg` (`ObjectFamilies`: guards, pickups, 500-point items, bonus tokens, the catch-all objects; one 8×8 symbol per spawn, a legend) and `level_<N>.masks.svg` (`MaskLayers`: deadly 0x04, land 0x02, climbable 0x20, support 0x80, blocked 0xD0; merged per-tile rects); `::map{objects= masks=}` inlines a layer as `<svg class="guide-map-layer">` in a stack over the `<img>` (ids suffixed per placement), one checkbox per mask group; `check-guide` 54 → **63** `  ok  ` | the book's maps explaining terrain and enemies | #567 (closed) |
| **the GIF writer** (animation frames → an animated GIF) | **landed #568** — `Analysis/Assets/Gif.cs` (writer + reader), `analysis-cli assets gif <frames-file> --width --height --frames a,b,… --palette … --delay … [--scale N] --write out.gif` (round trip reported, a failed round trip refused); `tools/anim_gifs.py [--check]` in the-st-software cuts the twelve GIFs from `entity_frames.bin` and `font_8x8.bin`; `check-assets` 120 `  ok  ` | the book's animations | #568 (closed) |
| **the book standalone** (no trace of the project, the sessions or a dated stamp) | **landed #569** — `guide/banned-tokens.txt` (22 rules), `guide check` `banned-token` over the page's visible text, `bannedRules` in the envelope | a book the owner can show | #569 (closed) |
| **external illustrations** with credits | **landed #570** — seven pictures in `guide/img/external/` with `SOURCES.md` (address, credit, sha256, size, crop) and the credits appendix `16-credits.md`; addresses printed as text, 0 external requests | the box, the manual, a period ad, a review | #570 (closed) |
| **the figure kit** (diagrams and timing graphs from declarative blocks) | **landed #571** — the inline-`<svg>` figure renderer in `Analysis/Guide/`, graded by `check-guide-figures` (31 `  ok  `); 16 figures on the page, `svg-external` keeps them internal | the book's diagrams | #571 (closed) |
| the guide's self-contained HTML builder and its check (every link in the page, no external request) | **landed #565**, grown by #566–#571 and #576 — `analysis-cli guide build <guide-dir> [--out <page.html>]` and `guide check <guide-dir\|page.html>` (`Analysis/Guide/`: the markdown subset renderer, `GuideManifest`, `GuideBuilder`, `GuideCheck`, `GuideTemplate`, `LevelMaps`, the figures and the overlay layers; `check-guide` 34 → **63** `  ok  `, and `scripts/guide-check.sh` for the real guide, which lives in the-st-software); the closed map's page is `rick-dangerous-guide.html` **10 310 605 bytes**, sha256 `4cd422c2…`, rebuilt equal to the committed file, **0** `.md` hrefs, 134 hrefs all in-page or the one download, 209 ids, 111 data URIs decoded, 2 palettes of 32 chips, 25 inline svgs, clean against `banned-tokens.txt` (22 rules, 0 tokens); one manual browser open confirmed the images decoded, the players, the chips and no request but the favicon | #565 |
| PSG **audio capture** (the machine's sound block → a WAV, with a per-frame sound-state log) | **landed #516** — `analysis-cli sound-record --rom <file> [--floppy <image>] [--frames N] [--from-frame F] [--rate Hz] --wav out.wav [--log out.json] [--peek F:ADDR:LEN]…` (`Analysis/Sound/SoundRecord.cs`, `Wav.cs`), stereo 16-bit PCM at `--rate`, the log `{frame, blocks, samples, peeks}`; `check-sound-record` 33 `  ok  ` rows | the audio of a title from the tree alone (S8: the guide's clips) | #516 (closed) |
| **every sound rendered to a clip** (the 29 bookings of the channel table — 9 songs, 17 effects, 3 timer lanes — with `sound_timer_isr` ported and a PSG synth in the analysis layer) | **landed #561** — `PsgSynth`/`YmLevels` (`Analysis/Sound/`), `TrackerEngine.TimerInterrupt` + the body window, `TrackerBookings.RenderBooking`/`Synthesize`, `analysis-cli assets sndh render <driver> --body <project> [--wavs <dir>] [--catalogue <file>]`; `check-sound-render` 24 `  ok  `; the title tune 59.26 s (2 963 frames, the engine's own loop) against the machine's 59.33 s, mission 1 16.30 s against 16.30 s (RMS-envelope correlation 0.81 / 0.93); `the-st-software` `guide/audio/` holds the 29 MP3s, `catalogue.json` and `render.py` | placing a player at every sound the book names (#562) | #561 (closed) |
| **tilemap renderer** (a tileset + a cell grid → PNG, and rows as text) | **landed #518** — `analysis-cli assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>] --map <offset> --cols <n> --rows <n> [--cell 2] [--index-mask M] [--scale 1] --png map.png [--png-roundtrip] [--rows-out rows.txt]` (`AssetMap`), tiles through `Tiles.Decode`, the composed `PlanarImage` through `Png`/`PictureAsset`; `check-assets` 64 `  ok  ` rows; 8×8 `plane-byte-rows` tilesets once #485 lands | a title's screen previews and generated listings from the tree (S8: the guide's maps) | #518 (closed) |
| **inject run conditions** (expect/stop-when, peek-diff, a reached-play report) | **landed #519** — `keys --expect/--stop-when/--stop-when-pc/--peek/--peek-diff` and the `stop` report (`Analysis/Inputs/RunConditions.cs`; `check-input-inject` 44 `  ok  `); the S4 start schedule rerun: `--expect 03C33E:FFFF:000A` stopped at frame 2201 (`stop.kind` expect; `reached` 1 410 893 824) | a run that proves it was in the game before it measures | #519 (closed) |
| unpacked-image project kind (`init`/`decompile` take `prg` or `rom` only) | **not needed** — the unpacked image carries its own GEMDOS PRG header (S1 settled) | — | none |
| explicit entry seed for a raw image (`decompile`/`init --rom` record `entry = loadBase`; no `--entry`) | **not needed for S2** — `init --rom body.bin --base 0x00cb04 --symbols seeds.sym` seeds the real entry `0x00CC04` and the handler entries as `T` rows; the manifest's `entry` field reads the image base (`0x00CB04`) | a project whose real entry is not `loadBase` and has no symbol table | none filed (recorded deviation) |
| the process (was one record, `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md`) | landed in S1: this document + the skill | — | #477 (closed) |

## 6. Formats pinned so far

Short index; the full tables are in `.hermes/skills/the-st-game-revival/references/formats.md`
and, claim by claim, in the guide `/opt/data/the-st-analysis/rick-dangerous/guide/` (S6; its HTML
edition `rick-dangerous-guide.html` carries the same text and the decoded previews).

- **The guide's shapes and corrections** (S6, read from the reversible C and the tables): the
  level records at `0x3D10E` are **five** × 20 B (four levels + the `LONDON` epilogue at
  `0x3D15E`, text `0x3D900`, script `0x38954`); the entity dispatch table `0x3C6CC` is **74
  longwords** indexed `(type-1)*4` at `0x3CC5E` (types 24–73 share the generic object handler
  `fn_03ed48 0x3ED48`; type 74 is `level_script_step 0x3D442`; no `0xFFFF` sentinel); the HUD
  counters are `0x3CF16` bullets, `0x3CF18` dynamite sticks, `0x3CF1A` lives (drawn as runs of
  glyphs `0x0A`/`0x0B`/`0x0C`; the three trainer patch sites); the name-entry cheat `POOKY999`
  sets the level-select enable `0x3B4B0`; the P pause leaves the pending death request `0x3DB1A`
  for the first resumed player update. The guide's citation rule and checker are in the skill
  (`SKILL.md`, `references/witnesses.md`).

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
- **The book's overlays and GIFs** (map #549, `Analysis/Guide/README.md` is the authority): the
  objects layer is an SVG of `<g id="family-…" data-label data-count>` groups (symbols at
  `screen.x + x_px`, `screen.y + y_px`) plus a `<g id="legend">`; the mask layer is one hidden
  `<g id="mask-…" data-bit data-label data-count data-rects>` per type holding merged `<rect>`s of
  the per-tile mask (a screen row is eight macro-tile indices; a macro tile is 4 × 4 tiles of 8
  px through the 256 × 16 table; the mask byte is read from the 256-byte table of the screen's
  tileset — selector 0 = A, else B). A GIF (`assets gif`) is one global palette (the ST's 3-bit
  components doubled into both nibbles), per-frame delay in centiseconds, a loop count, an
  optional nearest-neighbour scale, read back through the tree's `Gif.Read`.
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
  `the-st-478-after-s5-the-rebuild.md`, `the-st-496-after-s6-the-guide.md`,
  `the-st-498-after-s7-campaign-screen.md`), the successor briefs
  (`the-st-480-rick-dangerous-s2.md`, `the-st-483-rick-dangerous-s3.md`,
  `the-st-488-rick-dangerous-s4.md`, `the-st-478-rick-dangerous-s5.md`,
  `the-st-496-rick-dangerous-s6.md`, `the-st-498-rick-dangerous-s7.md`).
- **The guide** (S6's product, outside `the-st`; rewritten for a human reader, §4.8: 17 markdown
  files, 2 387 lines, `img/`, `audio/`): `/opt/data/the-st-analysis/rick-dangerous/guide/`
  (S6: 11 markdown files + its self-contained HTML edition `rick-dangerous-guide.html`, cited into the
  reversible C); its citation witness `work/guide-citations.py` and
  summary `analysis/s6-guide-citations.txt`; the S6 witnesses `analysis/s6-verify.json`,
  `analysis/s6-session-lint.json`, `work/s4-injector/scripts/s6-pause.json` +
  `results/s6-pause.json` and `results/s6-pause.json.frames.csv`.
- `design/analysis-toolchain.md` §4.3 (session store), §5 (the reversible C),
  §6 (assets and inputs), §7 (the kit and the process), §9 (checks), §10–§11 (what is open).
- `design/disk-loader.md` (containers, BPB, root), `design/machine-debugging.md` §4 (the probe and
  its dumps), `design/host-layer.md` §9 (the content-addressed store).
- Skills: `.hermes/skills/the-st-game-revival/`, `the-st-disk-analysis`, `the-st-analysis-toolchain`,
  `the-st-machine-debugging`.
