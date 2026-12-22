# Witnesses — what a sitting reproduces and what its landing must prove

All numbers on `the-st` `0d98cd1e` (the tip the S1 sitting cut from; the brief for S1 named
`c2602eb1`, and `origin/main` moved with #467 in between — re-take on the tip you name). S2's
numbers were re-taken on `dfe5d75a` (sources identical to `c3c413a7`: compiled-source tree sha256
`b67dd0fb…`). S3's numbers were re-taken on `0a04619e` (sources identical to `dfe5d75a`, same
compiled-source tree sha256; the #483 branch cuts from it). S4's numbers were re-taken on
`179ffb67` (the S3 landing; sources identical to `0a04619e`, same compiled-source tree sha256).
S5's numbers were re-taken on the fresh `478-rick-dangerous-s5` worktree of `c068f707` (the S4
landing), and the S5 code is `b169eac5`. S6's numbers were re-taken on the fresh
`496-rick-dangerous-s6` worktree of `7ba0288c` (the S5 landing). S7's numbers were re-taken on
the fresh `498-rick-dangerous-s7` worktree of `73dc7ebd` (the S6 landing; sources identical to
`7ba0288c`).

## The quick readings (fast; re-take on your worktree's fresh build)

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export TMPDIR=/opt/data/cache/scratch-<ticket>; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-volume check-disasm check-reversec check-st-calls check-assets check-probe check-trace-diff check-rebuild; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -c '^  ok  ')"
done
```

Expected: `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`,
`check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39`. (`check-input-map`
boots EmuTOS and is not a quick reading; `check-probe` ~25 s.) If a count differs, the binary is
stale or the tree has a new file — re-build (`dotnet build-server shutdown` first if a concurrent
build bit).

## The machine's readings (analysis-only tickets must leave them unmoved; no bless owed)

- corpus: `$H cpu-tests --corpus mame --dir tests/680x0/mame --quiet --out <f> --failures <f>` →
  `317,500 / 317,500 passed, 0 failed`, 127 opcode files, 1 389 374 bus cycles.
- folds (Debug, `boot --frames 1400`): colour `digest 90dd15a9… / stream d9c67e7d…`, desktop 1121,
  68 221.3 pops/frame, 58 631 007 batches; mono (`--monitor mono`): `f51dbedf… / fd8dcfd0…`,
  desktop 891, 66 575.3 pops/frame, 53 357 076 batches. (A Debug mono boot exits 1 with G5/G6 red
  against the colour catalogue and G8 not measured in Debug — inherited, not your change.)
- wake chains (`check-scu-trace`, `check-mfp-trace`): SCU 7 134 899 wakes over 100 frames, sha256
  `404ac1b1…`; MFP 218 858 wakes, sha256 `166b6399…`. The constants live in
  `scripts/cpu-shape-check.sh` (`EXPECT_DIGEST`, `EXPECT_STREAM`, `EXPECT_DESKTOP`,
  `EXPECT_MONO_*`, `G8_BUDGET=11.50`, `G8_SLACK=0.6`); read them on the tip, never quote an older
  brief's numbers.

## The S1 unpack witnesses (the sitting's own — #477 S1)

| witness | reading |
|---|---|
| probe (2 600 frames) | `pc e13ca2`, 12 731 312 instructions, 17 s; screen at `0x0F8000` 1 080 → 7 180 non-zero bytes by frame 1200, stable to 2600 |
| load base | `0x0157D4` (file offset delta in RAM at frame 800; text at `0x0157F0`) |
| depacker re-implementation | `depack-rick.py RICK.DAT` → 227 278 B, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7` |
| byte-for-byte proof | decoded text (227 246 B) == RAM at `0x0157F0` at frames 1200 and 1600, **0 diffs** |
| decompile census (unpacked bootstrap) | 1 function, 19 instructions, 16 statements (tier 1/2/3 = 3/11/5), 72 code bytes of 227 246, unknown 227 174 (`0x015838..0x04CF9E`) |
| `compile --verify` | `equal: true` (header 28/28, text 227 246/227 246, data 0/0, reloc 4/4), rebuilt prg sha = `3401459f…` |
| packed `RICK.DAT` round trip | 177 instructions, 4 functions, 552 code bytes, 99 178 payload as data, `equal: true`, rebuilt sha = `f5d3676b…` |
| `.stx` boot (800 frames) | never reaches desktop; pc `$E13CA2`, 30 disk commands, 28 interrupts, 0 dropouts, fdc track 54 |

## The S2 body-project witnesses (#480 S2; re-taken on `dfe5d75a`)

| witness | reading |
|---|---|
| body block (`work/body-015C5A.bin`) | 226 120 B, sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`; `rick-unpacked.prg` file offset 0x486, source address `0x015C5A` |
| targeting | `init work/body-project --rom work/body-015C5A.bin --base 0x00cb04 --symbols work/body-seeds3.sym`; manifest kind `rom`, image 226 120 B, loadBase `0x00CB04`; 31/31 symbols resolved |
| seed list (`work/body-seeds3.sym`, 31 `T`) | entry `0x00CC04`; the 25 unique pointers of the `0x3C6CC` entity handler table; the 4 `lea a2`/`jsr (a2)` callbacks (`0x3DA68`, `0x3DAA2`, `0x3EC20`, `0x3EC32`); `0x3C850` |
| decompile census | 4 565 instructions, 4 563 statements, 129 recovered functions (132 placed in `./verify`), code 17 640 B, data 208 480 B (CFG unknown 208 443 B), tiers 1/2/3 = 1 516 / 3 034 / 15; sugars: 1 OsCall over 3 instructions (GEMDOS Super at 0x3F816) + 12 MachineIdiom statements |
| `./verify` (`compile --verify`) | `equal: true`, image 226 120 / 226 120, `firstDifference: -1`; rebuilt sha256 `e4afba321531abe07e9d2f6b51349ff903bf955ad0f73744e6c2e8804661ae6b`; 132 functions, all equal |
| session store naming | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json`: 163 names (94 function, 35 data, 29 variable + the loader's 3 trap / 1 struct / 1 label), 163 accepted, `clean: true`, 0 flagged; S2 added 157 names (93 function, 35 data, 29 variable) |
| project renames | 93 functions and 11 `d_` blobs renamed in `decl/declarations.c` + `src/statements.c`; `./verify` re-run: `equal: true` |
| stack | `src/TheST.Machine` untouched, `git diff --stat dfe5d75a HEAD -- src/TheST.Machine` empty; compiled-source tree sha256 `b67dd0fb…`; quick readings `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18`; `scripts/validate.sh` not run (docs-only landing) |

**The sharpest proof for S2** is the round trip of the whole 226 120-byte block: `compile --verify`
rebuilt the image byte-identically with all 132 placed functions equal after the renames (a wrong
name, type or seed would move a statement's bytes and fail at its address).

## The S3 asset witnesses (#483 S3; re-taken on `0a04619e`)

| witness | reading |
|---|---|
| quick readings (fresh `483-rick-dangerous-s3` worktree, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok` — same as the brief expected |
| `assets screen` ×4 (`--png-roundtrip`) | title screen `0x15BDA` 320×200: PNG 5 605 B sha256 `b90c58a0…`, `identical: true`; HALL OF FAME `0x33FDA` 320×32: PNG 660 B `e4b5666a…`; CONGRATULATIONS! `0x32BDA`: PNG 823 B `2573832e…`; SELECT LEVEL `0x353DA`: PNG 701 B `a9f4a957…` — all `identical: true`, `paletteEntries: 16`, palette `0000 0600 0533 0743 0111 0025 0036 0120 0231 0210 0420 0630 0222 0333 0444 0555` |
| `assets sndh` | driver `0x367FC..0x38782` 8 070 B sha256 `a2fec345…`; SNDH 8 118 B sha256 `bd5c93dd…`, `init 190 / exit 0 / play 508`, `codeOffset 48`, `identical: true` (container round trip; a real player is #487) |
| project `./verify` | `equal: true`, image 226 120 / 226 120, 132 functions all equal (unchanged) |
| session store | 180 names, 180 accepted, `clean: true`, 0 flagged (S2's 163 + 17 asset names; 15 evidences corrected in place, 1 renamed `tile_gfx_8x8` -> `macro_tile_table`) |
| raw slices (`assets/raw/`) | `font_8x8.bin` 8 192 B `ebb31686…`; `tiles_level_a.bin`/`b.bin` 8 192 B `5ff39e6c…`/`a1ef09f1…`; `level_maps.bin` 8 144 B `881ed7a3…`; `macro_tiles.bin` 4 096 B `4af8421f…`; `title_screen.bin` 32 000 B `64ad179c…`; `entity_frames.bin` 86 016 B `b1f03c5b…`; banners 5 120 B each |
| filed the same turn | **#485** 8-px row-interleaved plane-byte tiles (font/tilesets), **#486** unmasked 4-plane longword sprites (entity frames), **#487** PSG tracker decode + real SNDH player; next sitting **#488** (S4 inputs) filed and claimed |
| source tree | `git diff --stat 0a04619e HEAD -- src/TheST.Machine` empty; compiled-source tree sha256 equals `b67dd0fb…`; `scripts/validate.sh` not owed (docs-only) |

**The S3 witnessing split**: the four PNG round trips and the SNDH container round trip are tooling
witnesses; the font/tileset/sprite-frame decodes are **documented only** (a scratch script checked
the layout is right; the shapes are #485/#486). The sharpest tooling proof is the four `assets
screen` round trips (`binary -> PNG -> binary` byte-identical, the PNGs visually the title screen
and the three banners) plus `assets sndh` preserving all 8 070 driver bytes.

## The S4 input witnesses (#488 S4; re-taken on `179ffb67`)

Measurements: `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md`; the keys-shaped
ledger: `analysis/s4-keys-title.json`; the scratch driver: `work/s4-injector/`.

| witness | reading |
|---|---|
| quick readings (fresh `488-rick-dangerous-s4` worktree, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok` — same as the brief expected |
| `probe --floppy 05a43357…st --frames 1400` (no input) | pc `e13ca2` (`_stop_until_interrupt`) from frame 2; `0x3AE16..0x3AE18` = `00` at frames 200/600/1100/1200/1300/1399 — the cracktro's `Crawcin` waits, the body never starts |
| `boot --floppy 05a43357…st --frames 1300 --type t --type-frame 1250` | `frames_to_desktop=never`, `type_frame=never`, `type_bytes=0`, `g9=red` — the instrument's own state: nothing injected |
| the title's ACIA ledger (`scripts/10-witness.json`, 2 380 frames) | 48 bytes, 4 reading PCs, 24 vector installs: `0xE082CA` ×1 (`F1`), `0xE00DC0` ×23 (EmuTOS `_int_acia`; includes `14`/`94`), `0x03AE68` ×16 (`39 B9 FF×8 19 99 19 99 01 81`), `0x03AEBE` ×8 (`80 00 80 00 80 00 08 00`); run `07-port0` adds `0x03AEA2` ×2 (`08 00`) and `0x3AE16 = 08` |
| vector installs in the ledger | `$70` ← `0x3AEE6` (pc `0x03AEE6`), `$118` ← `0x3AE4E` (pc `0x03AE36`) — the game's own `vbl_install`/`ikbd_init` |
| scancode `0x14`/`0x94` at the cracktro (1300/1302) | trainer patches `0x3E204 = 0x6606`, `0x3E130 = 0x6606`, `0x3E3D8 = 0x6606` (peek at 1500); the body starts |
| Space `0x39`/`0xB9` (1600/1601) | `0x3FA42 = 0x00FF`; `0x3FACE` = `0000 0222 0444 0555 0000 0222 0333 0111 0333 0111 0222 0333 0222 0333 0444 0555` (peek at 1620) |
| stick port 1 trigger `0x80` (1700–1703) | `0x3AE17 = 0x80`; the title loop leaves → briefing: `0x3D172 = 0`, `0x3C33E = 8`, `0x3C340 = 0x8B`, `0x3C33A = 1` → cleared to 0 by `level_briefing`'s `entities_clear` |
| stick port 1 trigger `0x80` (2100–2103) | the briefing's `0x3D360` → play: `0x3C33A = 1` at 2113 |
| stick port 1 right `0x08` (2200–2225) | `0x3C33E` 0x08 → 0x0A → 0x0C → … → 0x22 (+2 per call); stops at 0x22 on release |
| P `0x19`/`0x99` (2240, 2280) | `0x3AE18 = 0x19` → `0x3C33E` frozen at 0x22 (frames 2241–2280) → second P resumes |
| Esc `0x01`/`0x81` (run `06`, 2300, standing) | `0x3AE18 = 0x01` → `palette_fade_out` 8 frames → the attract screen (`clear_screen_page`/`blit_strip_to_both_pages`/`draw_glyph` at 2309–2312) |
| `./verify` (unchanged) | `equal: true`, 132 functions — the body is the project's bytes |
| filed the same turn | **#490** — the raw-IKBD injection instrument on a floppy boot (verb/option + `keys`-shaped ledger + a check row), with the witness row; next sitting **#478** (S5, the rebuild) claimed, brief `docs/handoffs/the-st-478-rick-dangerous-s5.md` |
| source tree | `git diff --stat 179ffb67 HEAD -- src/TheST.Machine` empty; compiled-source tree sha256 equals `b67dd0fb…`; `scripts/validate.sh` not owed (docs-only) |

**The S4 witnessing split**: the ACIA ledger's reading PCs and the state words at frame boundaries
are the witnesses; they were taken on a **scratch driver outside the-st** (`work/s4-injector/`), not
on a landed instrument — the in-tree verb is #490. The sharpest proof is the ledger: the game's own
`ikbd_isr` reads at `0x03AE68`/`0x03AEBE`/`0x03AEA2` with the exact bytes injected, and the state
words move (trainer `0x6606`, palette `0x00FF`, `0x3C33E` 0x08→0x22) only while those bytes sit in
`0x3AE16..0x3AE18`.

## The S5 rebuild witnesses (#478 S5; re-taken on `c068f707`, code `b169eac5`)

Measurements: `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md`; envelopes
`analysis/s5-rebuild-{rickdat,rickprg}.json`; written images `work/rebuild/step1.st`, `step2.st`.

| witness | reading |
|---|---|
| quick readings (fresh `478-rick-dangerous-s5` worktree of `c068f707`, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` `ok`; the new `check-rebuild` **39 `  ok  `** |
| `check-rebuild` behaviour | PASS; mutating the expected cluster count (`2` → `3`) fails that row and the check (`FAIL`), restored → `PASS` |
| `./verify` on `work/rickdat-project/` and `project/` | `equal: true` on both (unchanged) |
| `rebuild work/rickdat-project --image 05a43357…st --write work/rebuild/step1.st` | `ok:true, equal:true`; replaced `RICK.DAT` 99 762 B, 98 clusters, `originalSha256` = `compiledSha256` = `rebuiltSha256` = `f5d3676b…`; preserved `AUTO/RICK.PRG`, `RICK.PRG` (198 B, `ab932481…`), `RUN.S` (463 B, `74e632a2…`) all equal; image `originalSha256` = `rebuiltSha256` = `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, `equal:true` |
| `rebuild project --image work/rebuild/step1.st --write work/rebuild/step2.st` | `ok:true, equal:true`; replaced both `AUTO/RICK.PRG` and `RICK.PRG` (198 B, 1 cluster each); preserved `RICK.DAT`, `RUN.S`; image sha256 still `05a43357…f580`, `equal:true` |
| `sha256sum step1.st step2.st` | both `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B each |
| `probe --rom roms/emutos-1.4/etos256uk.img --floppy <image> --frames 1400 --no-digest --peek 1399:3AE16:4` | original and rebuilt: `pc e13ca2`, instructions 12 410 921, machineTime 897 433 584; `peek@1399 03ae16: 00000000` |
| `boot --floppy <image> --frames 1300` | original and rebuilt: `pc=e13ca2`, `machine_time=833331184`, `instructions=12384375`, `interrupts=6503`, `exceptions=8900`, `bus_cycles=26940717`, `disk_commands=272`, `disk_fdc_track=23`, `frames_to_desktop=never`, `face_desktop=6072`, `type_frame=never`, `type_bytes=0`, exit 2 (timing lines differ only) |
| bar | `scripts/validate.sh` stamp `runs/20261221T221943Z`: 3 069 `   ok` rows, G1–G7/G5/G6/G9 and every check green, **1 FAIL G8 13.04 ms** (budget 11.50, desktop 10.94, pops 68 221.3 — a host reading: the parent `c068f707` alone 12.33 ms, the branch's re-reads 12.28 / 12.17, same pops; the owner said the bar need not be re-run); `check-layers.sh` PASS 16 `   ok`; Debug + Release builds 0/0 and the harness project build 0/0 |
| source tree | `git diff --stat c068f707 HEAD -- src/TheST.Machine` empty; no bless owed |
| filed the same turn | **#496** (S6, the guide) assigned, brief `docs/handoffs/the-st-496-rick-dangerous-s6.md` |

**The S5 witnessing split**: the sharpest proof is the chained image sha256 — two `rebuild` runs
(`RICK.DAT`, then `RICK.PRG` + `AUTO/RICK.PRG`) through `VolumeWriter` + `StWriter` reproduce the
owner's image byte-identically with `RUN.S` preserved; `check-rebuild` grades the writer and verb on
literal fixtures (a fragmented chain, the untouched regions, the refusals).

## The S6 guide witnesses (#496 S6; docs-only above `7ba0288c`)

Measurements: `/opt/data/the-st-analysis/rick-dangerous/analysis/s6-guide-citations.txt`,
`s6-verify.json`, `s6-session-lint.json`; the guide outside `the-st` under
`/opt/data/the-st-analysis/rick-dangerous/guide/` (11 markdown files, 1 451 lines, plus its
self-contained `rick-dangerous-guide.html`, built per `process.md` §4.6); checker
`work/guide-citations.py`; driver run `work/s4-injector/scripts/s6-pause.json` →
`results/s6-pause.json` + `results/s6-pause.json.frames.csv`.

| witness | reading |
|---|---|
| the guide | `README.md` + `01-boot-and-memory-map.md` … `10-open-questions.md` (11 files); every claim cited and marked *(static)* or *(measured)* |
| citation checker (`work/guide-citations.py`, scratch) | **address tokens 1 659, name+address pairs 517, symbol mentions 83, unresolved 0** — addresses resolve in `statements.c` literals / `declarations.c` blob ranges / the unpacked loader and `RICK.PRG` projects / the S4-S6 ledger PCs (`analysis/s4-keys-title.json`, `work/s4-injector/results/*.json`); `name 0x…` pairs against the project/store address; backticked symbols against the C/store vocabulary (the retracted `level_complete_flag` allow-listed as a quotation) |
| quick readings (fresh `496-rick-dangerous-s6` worktree of `7ba0288c`, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39` `ok` |
| docs-only proof | `git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum` = `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on `7ba0288c` and on the docs commit; `scripts/validate.sh` **not owed / not run**; `src/TheST.Machine` diff empty; no bless owed |
| four projects' `./verify` | `project/` (1 function), `work/rickdat-project/` (2), `work/unpacked-project/` (1), `work/body-project/` (132 functions, 226 120 B) — all `equal: true` |
| store (`analysis/s6-session-lint.json`, `s6-verify.json`) | **181 names, 181 accepted, `clean: true`, flagged []**; `./verify` `equal: true` — `level_complete_flag` → `player_type_word` (`0x3C33A`), `score_state` evidence corrected (the HUD counters), `spawn_records` `0x39DD0` added |
| S6 frame peeks (`s6-pause.json`, 2 340 frames, events 1300 `'t'` sc 20, 1600 Space, 1700 trigger, 2100 trigger, 2200 right stick, 2240 P, 2280 P, 2320 Esc) | frame 2241: `0x3DB1A = 0x00FF`, `0x3DB04 = 0x00`, `0x3EBF6 = 0x01`; x frozen 0x22 through the pause loop `0x03F98C`; frame 2281: `0x3DB04 = 0xFF`; frames 2282–2334: `0x3C33C = 3`, x 0x22→0x70 (+3/call), y 0x8B→0x80→0xDF; Esc make at 2320 (`0x3AE18 = 0x01` at 2322) does not leave the loop |
| filed the same turn | **#498** (S7, the campaign screen) assigned, brief `docs/handoffs/the-st-498-rick-dangerous-s7.md` (its §0 block executed in a throwaway worktree: eight counts matched) |

**The S6 witnessing split**: the product is the cited document; its proof is the citation checker
(0 unresolved) plus the frame peeks that turned S4's two anomalous runs into one mechanism (the
pending death request `0x3DB1A` taken on the first resumed player update; the Esc test skipped
while `0x3DB04` is set). Docs-only: the source tree is byte-identical and `validate.sh` was not
owed.

## The S7 campaign-screen witnesses (#498 S7; docs-only above `73dc7ebd`)

The screen has nothing to build: it re-reads `design/game-revival.md`, this skill and the
`.hermes/skills/README.md` row against what S1–S6 landed, corrects in place and proves the tree
did not move. Its readings (all re-taken in the fresh `498-rick-dangerous-s7` worktree of
`73dc7ebd`):

| witness | reading |
|---|---|
| quick readings (fresh `498-rick-dangerous-s7` worktree of `73dc7ebd`, Debug harness) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18`, `check-rebuild 39` `ok` |
| docs-only proof | `git ls-tree -r origin/main -- src tools tests '*.sln' \| sha256sum` = `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b` on `73dc7ebd` and on the docs commit; `scripts/validate.sh` **not owed / not run**; `src/TheST.Machine` diff empty; no bless owed |
| four projects' `./verify` (`analysis/s7-verify.json`) | `project/` (1 function), `work/rickdat-project/` (2), `work/unpacked-project/` (1), `work/body-project/` (132 functions, 226 120 B) — all `equal: true` |
| the store (`analysis/s7-session-lint.json`) | **181 names, 181 accepted, `clean: true`, flagged []** |
| the citation checker (`analysis/s7-guide-citations.txt`) | **address tokens 1 659, name+address pairs 517, symbol mentions 83, unresolved 0** over the 11 markdown files |
| the guide's files | 11 markdown files (1 451 lines) + `rick-dangerous-guide.html` (606 140 B, 17 embedded previews, 11 `<h1>` = hero + 10 chapters) |
| the two skill copies | `diff -rq .hermes/skills/the-st-game-revival/ /opt/data/skills/the-st-game-revival/` clean after the mirroring |
| the screen's own table | the S7 record's `row \| checked \| verdict` table (design §2/§3/§5/§6/§7, the four skill references, the profile copy, the README row) |

**The S7 witnessing split**: the screen is a verification pass, not a build; its witness is the
source tree's identity (`ls-tree` hash equal on both sides), the eight re-taken counts, and the
row table — plus what the pass found stale and corrected (the `disks/` path, the
`results/s6-pause.json.frames.csv` name, the 4-vs-5 level records in `formats.md` §5.3, the
`0xFFFF` sentinel sentence in `process.md` §4.1, the `§1.4` pointer, `formats.md` §5.6→§5.7, the
guide's 180→181 names, the §4.6 HTML section the profile copy held but the repo did not).


## The S8 guide-for-humans witnesses (#505, 2026-12-22; docs-only above `f147dc4a`)

Measurements: `/opt/data/the-st-analysis/rick-dangerous/analysis/s8-guide-citations.txt`,
`s8-verify.json`; the guide outside `the-st` under `/opt/data/the-st-analysis/rick-dangerous/guide/`;
stored in `the-st-software` commit `09086bc` (`revivals/rick-dangerous/guide/`, 99 files changed).

| witness | reading |
|---|---|
| the one-page manual | `00-manual.md` (100 lines): story from the original manual (archive.org, `rick-dangerous-en-de-it`) and the reviews (MobyGames, Wikipedia, DOS Days), the game's briefing texts; controls per chapter 2 (no jump; the manual's jab = the flat shot); no screen's solution |
| the guide's files | 17 markdown files, 2 387 lines; `img/` 65 files; `audio/` `title-tune.mp3` (59.3 s), `level-1-tune.mp3` (16.3 s), `sound-effects.mp3` (8.0 s), `rick_dangerous.sndh` (8 118 B); `rick-dangerous-guide.html` 2 602 212 B (sha256 `63d6e250…`) |
| citation checker (`work/guide-citations.py`) | **address tokens 201, name+address pairs 0, symbol mentions 289, unresolved 0** over the 17 markdown files |
| the four `./verify` | `equal: true` — body 132, unpacked 1, rickdat 2, rickprg 1 |
| the HTML edition | 17 sections, 58 images loaded, 3 audio players, 2 palette grids × 16 swatches, 13 `pre.codeblock`; sidebar TOC 17 items (`about`, `manual`, 15 chapters) and 90 `h2` |
| the sound claims in code | `game_main` starts the title with `sound_play(d0=5, d1=1)` — id 5, table row 5, song 4 (a trace printing "song 5" prints the id); `level_briefing` calls it with the level number and `d1=0`; the effect branch returns when the state byte is 1 or negative; `sound_tick` calls `psg_reset` when the replay flag is 0, else re-plays the id with `d1=1` |
| the audio clips | `ffprobe` durations 59.33 / 16.30 / 8.05 s, 44.1 kHz mono; the same three embed data URIs decode in the browser's decoder (WebAudio `decodeAudioData` → 59.33 / 16.30 / 8.05 s, `analysis/s8-audio-check.json`) |
| the entrance-screen left exit | `t-left-exit5.json` → `analysis/s8-left-exit.json`: holding left from the start, x 8 → 4 and stops (a wall), `current_level` 0 — the screen-0 left-edge *end of the level* entry cannot be walked into; the guide says so (ch. 3, ch. 15) |
| what is not verified | the `<audio>` element's own loading — in the headless browser it stays `readyState 0` / `networkState 2` for `data:`, `blob:` and `http:` alike (the clips themselves decode; `play()` is also refused without a user gesture) |

## What a landing must prove

- **Docs-only (no source change)**: `git diff --stat <base> HEAD -- src/TheST.Machine` empty and
  `git ls-tree -r <base> -- src tools tests '*.sln' | sha256sum` == the same on `HEAD`; the quick
  readings and the machine readings above re-taken on the committed tree (or its unchanged source
  tree); `scripts/validate.sh` not owed/not run — say so plainly in the record. The record quotes
  the base sha and which readings were re-taken on the tip.
- **Code lands (analysis layer)**: both builds 0/0 and the harness project's own build 0/0;
  `scripts/check-layers.sh` PASS (16 `ok`); affected checks green with the run's own counts; new
  check registered in `tools/validation-harness/Program.cs` and `scripts/validate.sh` with its own
  `ok` prefix; `scripts/validate.sh` PASS with a stamp on the clean committed tree (`TMPDIR` own,
  no sibling harness running; G8 is the box's reading — quote the series and the parent alone).
- **No bless is owed** by an analysis-only ticket: the folds, both wake chains and the corpus stay
  where `cpu-shape-check.sh` has them.
- Records and commits: one docs commit for the record; commit messages through `-F <file>` (never
  `-m` with backticks); commit stat verified with `git show --stat HEAD`.
