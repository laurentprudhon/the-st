# #477 — Rick Dangerous: the first full title — the campaign, closed (S1–S7, 2026-12-21/22)

> **Closing state.** The campaign is **closed**: S1–S6 landed on 2026-12-21 and S7 (the campaign
> screen, #498) on 2026-12-22, docs-only above `73dc7ebd` (the S6 landing). The numbers below were
> re-taken on the fresh `498-rick-dangerous-s7` worktree of `73dc7ebd`: sources identical to
> `7ba0288c` (`git ls-tree -r origin/main -- src tools tests '*.sln' | sha256sum` =
> `70a38d3dad668e3722aa389c8e51ff3622b1ee668123bf7f34343798ebb2014b`, both sides), so
> `scripts/validate.sh` was not owed; the eight quick readings `check-volume 64`, `check-disasm
> 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`,
> `check-trace-diff 18`, `check-rebuild 39` `ok`; four projects' `./verify` `equal: true`; the
> store 181 names, `--lint` clean; the guide's citation checker 0 unresolved (1 659 / 517 / 83).
> The screen's record is `docs/handoffs/the-st-498-after-s7-campaign-screen.md`. **Do not
> re-execute any sitting**: they landed (table below).
>
> The campaign's residue is five open tickets, each owning a piece of tooling S1–S6 named and the
> tree does not yet have: **#479** (`depack` + `check-depack`), **#485** (8-px row-interleaved
> tile layout), **#486** (unmasked longword sprite frames), **#487** (PSG tracker decode + real
> SNDH player), **#490** (raw IKBD injection on a floppy boot + `keys`-shaped ledger) — the
> "Residue" section below says what each closes and why S7 did not absorb it.

## What the campaign landed, per slice

| slice | what landed | record | witness |
|---|---|---|---|
| **S1** | the unpack and the process kernel | `the-st-477-after-s1-the-unpack.md` | `RICK.DAT` at base `0x0157D4` (text `0x0157F0`; #431's `0x015BD4` was `$400` high); the Medway Boys / Zippy packer reversed and re-implemented file-only (`work/depack-rick.py`); decoded text == RAM at frames 1200 and 1600, **0 diffs**; the `.stx` original's garbage volume recorded as the copylock protection, not a reader defect |
| **S2** (#480) | the game body's reversible-C project at scale + the naming pass | `the-st-480-after-s2-reversible-c.md` | the 226 120 B block at `0x015C5A` (base `0x00CB04`): `init --rom … --symbols work/body-seeds3.sym` (31 `T` rows) → 129 recovered / 132 placed functions, 4 565 instructions, `./verify` `equal: true`; store 157 names added (163), lint clean; the naming rules written into the skill |
| **S3** (#483) | the assets: screens, palettes, font/tilesets, maps, frames, sound | `the-st-483-after-s3-assets.md`; `analysis/s3-assets.md` | four `assets screen` PNG round trips + `assets sndh` container round trip `identical: true`; the 8-px tile, macro-tile/map, entity-frame and sound-table shapes documented (`formats.md` §5); #485/#486/#487 filed for the three shapes the verbs cannot express |
| **S4** (#488) | the inputs: the key map on the live title | `the-st-488-after-s4-inputs.md`; `analysis/s4-inputs.md`, `analysis/s4-keys-title.json` | the ACIA ledger on the live title (4 reading PCs, 48 bytes, 24 vector installs, scratch driver `work/s4-injector/`); every control attributed to its read site byte/bit; the title blocks at the cracktro (`Crawcin`, pc `e13ca2`) with no input; #490 filed for the in-tree instrument |
| **S5** (#478) | **code**: the FAT12 volume writer (`VolumeWriter.ReplaceFile`), the `.st` encoder (`StWriter`), `analysis-cli rebuild`, `check-rebuild` (39 `  ok  `) + `validate.sh` row | `the-st-478-after-s5-the-rebuild.md`; `analysis/s5-rebuild.md` | two chained `rebuild` runs (`work/rickdat-project` then `project/`) reproduce the owner's image byte-identically — `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B, `RUN.S` preserved; the rebuilt image boots the title with the original's probe/boot counters |
| **S6** (#496) | the guide: the mechanics document cited into the reversible C | `the-st-496-after-s6-the-guide.md` | `/opt/data/the-st-analysis/rick-dangerous/guide/` — 11 markdown files, 1 451 lines; every claim cited and marked *(static)* or *(measured)*; `work/guide-citations.py` **0 unresolved** over 1 659 address tokens / 517 name+address pairs / 83 symbol mentions; the P-pause `0x3DB1A` measurement; store 181 names, lint clean; the corrected formats (5th level record `0x3D15E`, 74-entry handler table, HUD counters `0x3CF16`/`0x3CF18`/`0x3CF1A`, `POOKY999` → `0x3B4B0`) |
| **S7** (#498) | the campaign screen: `design/game-revival.md`, the skill (both copies), the README row re-read against S1–S6, corrected in place; #477 closed with the graded table | `the-st-498-after-s7-campaign-screen.md` | the screen's `row | checked | verdict` table; sources identical (`70a38d3d…`); eight readings; four `./verify`; store 181; checker 0 unresolved; the two skill copies `diff -rq` clean |

The guide also has a **self-contained HTML edition** — `guide/rick-dangerous-guide.html`
(606 140 B, 17 decoded previews, 11 `<h1>` = hero + 10 chapters), built after S6 landed per
`process.md` §4.6; corrected and rebuilt in S7 (two store counts 180 → 181).

## What the tree hands you (the campaign's products)

| product | where | state |
|---|---|---|
| the process | `design/game-revival.md` §1–§7 | 13-step pipeline (command, witness, format pinned per row), the campaign map (S1–S7 landed), the measurements of S1–S6 (§4.1–§4.7), the missing-tooling register (§5), the pinned formats (§6), the reading list (§7) — ready to be a new title's sitting-1 program |
| the skill | `.hermes/skills/the-st-game-revival/` (`SKILL.md` + `references/{process,formats,tooling-gaps,witnesses}.md`) and its profile copy `/opt/data/skills/the-st-game-revival/` | the rules, the 30 trap rows, the per-step commands (process.md §4.1–§4.6), the formats (formats.md §5–§6), the register, the witnesses; both copies `diff -rq` clean |
| the project (never in `the-st`) | `/opt/data/the-st-analysis/rick-dangerous/` | `project/` (the `RICK.PRG` project), `project/disks/05a43357dff2f9ab.st` (the image copy), `work/` (`body-project/` 132 functions, `unpacked-project/`, `rickdat-project/`, `depack-rick.py`, `body-seeds3.sym`, `s4-injector/`, `rebuild/step1.st`/`step2.st`, probes), `analysis/` (`s1-unpack.md` … `s5-rebuild.md`, `s6-*.json`, `s7-*.json`/`.txt`), `guide/` (11 markdown + the HTML) |
| the store | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` | 181 names, `--lint` clean (S7) |
| the tooling the campaign landed in the tree | `src/TheST.Emulator/Analysis/VolumeWriter.cs`, `src/TheST.Emulator/Media/StWriter.cs`, `src/TheST.Emulator/Analysis/Rebuild.cs`, `tools/validation-harness/CheckRebuild.cs`, the `validate.sh` row | only S5 (#478) landed code; `src/TheST.Machine` was never touched by the campaign |

### The S1 measurements, as the tree still hands them (on `0d98cd1e`)

| item | state |
|---|---|
| the two images | **target** `05a43357dff2f9ab.st` — sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B, 80×1×9×512, boot checksum `$6EB0` (not bootable; TOS mounts and runs `AUTO/RICK.PRG`), 0 diagnostics; 4 files: `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B, `RICK.DAT` 99 762 B, `RUN.S` 463 B. **`79c2d1d15e908ed2.stx`** — the original, bootable (`$1234`, Rob Northen copylock); **its garbage volume is the protection, not a `Volume`/STX defect** (measured: descriptor payloads returned as stored, boot sector = track 0 sector 1 payload, root garbage = payload at logical 5632; boot sector is a `Getbpb`/`Rwabs` loader reading track 48 sectors 3..10; no FAT12 signature anywhere). No ticket; disposition in `design/game-revival.md` §4.1 and the skill's `references/formats.md` §2 |
| the unpack | `RICK.DAT` loads at **`0x0157D4`** (text `0x0157F0`; #431's `0x015BD4` was `$400` high). Its Medway Boys / Zippy packer is reversed and documented (skill `references/formats.md` §1) and re-implemented file-only in `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`. Output **`rick-unpacked.prg`** — 227 278 B, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`, a standard GEMDOS PRG (`601A`, tlen 227 246, empty reloc stream). Proof: its text equals RAM at `0x0157F0` at frames 1200 and 1600, **0 diffs** |
| the unpacked project | `init`/`decompile` at `--base 0x157d4` directly (`init ... --prg rick-unpacked.prg --base 0x157d4`; `ANALYSIS_CLI=<worktree Release CLI> ./verify`): 1 function `sub_000157F0`, 19 instructions, 16 statements (tier 1/2/3 = 3/11/5), 72 code bytes of 227 246, unknown 227 174 (`0x015838..0x04CF9E`); `compile --verify` `equal: true` (`/opt/data/the-st-analysis/rick-dangerous/work/unpacked-project`) |
| the game body (S2's target) | the entry (`0x0157F0`) = `Cconws` of the cracktro text at `0x015864` (TOS console text, not a bitmap) → `Crawcin` (`'t'` = `0x74` → trainer flag `d7`) → copies a 100-byte stub `0x015838` → `0x00077F00` → `jmp $00077F00`. The stub copies `0xDCD2` longwords (226 120 B) from **`0x015C5A`** to **`0x0000CB04`** (trainer patches `0x6606` at `0x03E204`, `0x03E130`, `0x03E3D8`), `jmp $0000CC04`. Block bytes `00 00 CB 04 00 07 80 00 00 00 CC 04 …` (pointer table; entry = block + `0x100`) |
| packed `RICK.DAT` round trip | its own project at `--base 0x157d4`: 177 instructions, 4 functions, 552 code bytes, 99 178 payload bytes as data; `compile --verify` `equal: true`, rebuilt sha256 = `f5d3676b…` (the file's) — a byte-identical rebuild needs no packer |
| the machine's readings | corpus `317 500 / 317 500`; folds (Debug `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… / fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858); `G8_BUDGET` 11.50, `G8_SLACK` 0.6 — no bless owed (analysis only) |

## Residue — the five follow-on tickets (open, owned, none absorbed by S7)

| residue | ticket | what the tree has today | why S7 leaves it |
|---|---|---|---|
| `analysis-cli depack` (the Medway packer) + `check-depack` + a `validate.sh` row | **#479** (open, assigned) | the format in `formats.md` §1 and a re-implementation outside the repo (`work/depack-rick.py`, proved against RAM) | a new verb and harness check are analysis-layer code |
| `assets tile`: 8-px row-interleaved plane-byte layout (PNG round trip of `font_8x8` 256 × 32 B `0xCC0A`, `tiles_level_a/b` `0xEC0A`/`0x10C0A`) | **#485** (open, assigned) | the layout in `formats.md` §5.2 and raw slices in `work/body-project/assets/raw/`; S3's decode is scratch-verified only | code |
| `assets sprite`: unmasked 4-plane longword-row frames (256 × 336 B, `0x1DBDA..0x32BDA`) | **#486** (open, assigned) | the shape in `formats.md` §5.4 and a raw slice | code |
| the PSG tracker decode and a real SNDH player (tables compared with a PSG capture) | **#487** (open, assigned) | `assets sndh` wraps the 8 070-byte engine and round-trips `identical: true`; the tables are in `formats.md` §5.5; the timer vector is absolute and tempo is Timer A | the player and decode are code; a container round trip is not playability |
| raw IKBD injection on a floppy boot + a `keys`-shaped ACIA ledger with reading-PC attribution + a check row; the live run of `enter_high_score`, the level-select screen and the epilogue | **#490** (open, unassigned; filed by S4) | S4/S6 measured on the scratch driver outside the-st (`work/s4-injector/`); `keys` boots a ROM only, `probe` has no injection, `boot --type` is gated on the desktop | the verb and the check are analysis-layer code |

Recorded outside tickets (limits, not residue): `rebuild` writes `.st` only and replaces
same-size only (S5 record); the `.stx` original's protection is documented, never bypassed
(`design/game-revival.md` §4.1); the guide's `10-open-questions.md` §10.3 holds the live items
owed by #490; the sound engine is static-only until #487.

## What a next campaign on another title starts from

1. **The pipeline**: `design/game-revival.md` §2 (13 steps: intake → survey → layout → unpack →
   decompile → project/init → naming → assets → inputs → rebuild PRG → rewrite the disk → verify
   the image → the guide), each row with its command, its witness and the format it pins.
2. **The skill**: `.hermes/skills/the-st-game-revival/` — the rules that run the campaign, the
   trap index (30 measured traps), `references/process.md` for each step's exact commands,
   `references/formats.md` for the formats met so far (the Medway packer, the title's assets and
   inputs, the rebuild's shapes).
3. **The campaign shape that worked**: one sitting per deliverable — S1 unpack + process kernel,
   S2 reversible C at scale + naming, S3 assets, S4 inputs, S5 rebuild, S6 guide, S7 screen;
   each sitting lands docs (or its ticket's code) in the same session, writes its record, and
   files the missing tooling it hit; the owner's images and derived game code never enter
   `the-st`; copy protection is recorded, never defeated; a machine defect is its own ticket.
4. **The bar**: docs-only landings prove the source tree unmoved (`ls-tree | sha256sum` equal on
   both sides, `scripts/validate.sh` not owed), and analysis-only tickets leave the corpus, the
   folds and the wake chains where `scripts/cpu-shape-check.sh` has them (no bless owed).

## Sources of record

- The sittings' records: `docs/handoffs/the-st-477-after-s1-the-unpack.md`,
  `the-st-480-after-s2-reversible-c.md`, `the-st-483-after-s3-assets.md`,
  `the-st-488-after-s4-inputs.md`, `the-st-478-after-s5-the-rebuild.md`,
  `the-st-496-after-s6-the-guide.md`, `the-st-498-after-s7-campaign-screen.md`.
- The measurements: `/opt/data/the-st-analysis/rick-dangerous/analysis/` (`s1-unpack.md`,
  `s2-reversible-c.md`, `s3-assets.md`, `s4-inputs.md`, `s4-keys-title.json`, `s5-rebuild.md`,
  `s6-*.json`, `s6-guide-citations.txt`, `s7-verify.json`, `s7-session-lint.json`,
  `s7-guide-citations.txt`); the guide `/opt/data/the-st-analysis/rick-dangerous/guide/`
  (`README.md`, `01`–`10`, `rick-dangerous-guide.html`).
- `design/game-revival.md` §1–§7; `.hermes/skills/the-st-game-revival/` (four references) and its
  profile copy; `.hermes/skills/README.md` (the game-revival row);
  `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (#431, with the `$400` base
  correction in `s1-unpack.md` and the correction block in the #431 record).
