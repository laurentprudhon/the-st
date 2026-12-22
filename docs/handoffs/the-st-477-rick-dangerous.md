# #477 — Rick Dangerous: the first full title — the campaign after sitting 6 (S6)

> **Closing state through sitting 6 (S6).** S1–S6 all landed on 2026-12-21: the unpack
> (`docs/handoffs/the-st-477-after-s1-the-unpack.md`), the body's reversible-C project
> (`docs/handoffs/the-st-480-after-s2-reversible-c.md`), the assets
> (`docs/handoffs/the-st-483-after-s3-assets.md`; measurements in
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md`), the inputs
> (`docs/handoffs/the-st-488-after-s4-inputs.md`; `analysis/s4-inputs.md`,
> `analysis/s4-keys-title.json`, scratch driver `work/s4-injector/`), the rebuild
> (`docs/handoffs/the-st-478-after-s5-the-rebuild.md`; `analysis/s5-rebuild.md`, written images
> `work/rebuild/step1.st`, `step2.st`) and the guide
> (`docs/handoffs/the-st-496-after-s6-the-guide.md`; the guide itself is outside `the-st`:
> `/opt/data/the-st-analysis/rick-dangerous/guide/` — 11 files, 1 451 lines, cited into the
> reversible C, its scratch checker `work/guide-citations.py` 0 unresolved over 1 659 address
> tokens / 517 name+address pairs / 83 symbol mentions). S6 landed docs-only above `7ba0288c`
> (the S5 landing): sources identical (`git ls-tree … | sha256sum` = `70a38d3d…` both sides),
> so `scripts/validate.sh` was not owed. The tree's numbers were re-taken on the fresh
> `496-rick-dangerous-s6` worktree of `7ba0288c`: `check-volume 64`, `check-disasm 50`,
> `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`,
> `check-trace-diff 18`, `check-rebuild 39` `ok`; all four projects' `./verify` `equal: true`;
> the store 181 names, `--lint` clean. Ticket #477 stays open for the last slice, **S7**;
> **the next sitting is #498 (S7, the campaign screen)** — its brief is
> `docs/handoffs/the-st-498-rick-dangerous-s7.md`. Do not re-execute S1–S6: they landed
> (below). The follow-on tickets stay open and owned: **#490** (raw IKBD injection on a floppy
> boot + the `keys`-shaped ledger; also the live run of `enter_high_score`, the level-select
> screen and the epilogue), **#479** (`depack`), **#485** (8-px plane-byte tile layout),
> **#486** (unmasked longword sprite frames) and **#487** (PSG tracker decode + real SNDH
> player).

## What the tree hands you (S1 landed, on `0d98cd1e`)

| item | state on `0d98cd1e` |
|---|---|
| the two images | **target** `05a43357dff2f9ab.st` — sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B, 80×1×9×512, boot checksum `$6EB0` (not bootable; TOS mounts and runs `AUTO/RICK.PRG`), 0 diagnostics; 4 files: `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B, `RICK.DAT` 99 762 B, `RUN.S` 463 B. **`79c2d1d15e908ed2.stx`** — the original, bootable (`$1234`, Rob Northen copylock); **its garbage volume is the protection, not a `Volume`/STX defect** (measured: descriptor payloads returned as stored, boot sector = track 0 sector 1 payload, root garbage = payload at logical 5632; boot sector is a `Getbpb`/`Rwabs` loader reading track 48 sectors 3..10; no FAT12 signature anywhere). No ticket; disposition in `design/game-revival.md` §4.1 and the skill's `references/formats.md` §2 |
| the unpack | `RICK.DAT` loads at **`0x0157D4`** (text `0x0157F0`; #431's `0x015BD4` was `$400` high). Its Medway Boys / Zippy packer is reversed and documented (skill `references/formats.md` §1) and re-implemented file-only in `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`. Output **`rick-unpacked.prg`** — 227 278 B, sha256 `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`, a standard GEMDOS PRG (`601A`, tlen 227 246, empty reloc stream). Proof: its text equals RAM at `0x0157F0` at frames 1200 and 1600, **0 diffs** |
| the unpacked project | `init`/`decompile` at `--base 0x157d4` directly (`init ... --prg rick-unpacked.prg --base 0x157d4`; `ANALYSIS_CLI=<worktree Release CLI> ./verify`): 1 function `sub_000157F0`, 19 instructions, 16 statements (tier 1/2/3 = 3/11/5), 72 code bytes of 227 246, unknown 227 174 (`0x015838..0x04CF9E`); `compile --verify` `equal: true` (`/opt/data/the-st-analysis/rick-dangerous/work/unpacked-project`) |
| the game body (S2's target) | the entry (`0x0157F0`) = `Cconws` of the cracktro text at `0x015864` (TOS console text, not a bitmap) → `Crawcin` (`'t'` = `0x74` → trainer flag `d7`) → copies a 100-byte stub `0x015838` → `0x00077F00` → `jmp $00077F00`. The stub copies `0xDCD2` longwords (226 120 B) from **`0x015C5A`** to **`0x0000CB04`** (trainer patches `0x6606` at `0x03E204`, `0x03E130`, `0x03E3D8`), `jmp $0000CC04`. Block bytes `00 00 CB 04 00 07 80 00 00 00 CC 04 …` (pointer table; entry = block + `0x100`) |
| packed `RICK.DAT` round trip | its own project at `--base 0x157d4`: 177 instructions, 4 functions, 552 code bytes, 99 178 payload bytes as data; `compile --verify` `equal: true`, rebuilt sha256 = `f5d3676b…` (the file's) — a byte-identical rebuild needs no packer |
| the process kernel | `design/game-revival.md` (pipeline, what S1 measured, missing-tooling register, campaign map); `.hermes/skills/the-st-game-revival/` (`SKILL.md` + `references/{process,formats,tooling-gaps,witnesses}.md`) and its profile copy `/opt/data/skills/the-st-game-revival/`; README row. Every `the-st-*` skill mirrored into `.hermes/skills/` |
| the quick readings (`0d98cd1e`) | `check-volume 64`, `check-disasm 50`, `check-reversec 102`, `check-st-calls 48`, `check-assets 54`, `check-probe 42`, `check-trace-diff 18` |
| the machine's readings (`0d98cd1e`) | corpus `317 500 / 317 500`; folds (Debug `boot --frames 1400`) colour `90dd15a9… / d9c67e7d…` desktop 1121, mono `f51dbedf… / fd8dcfd0…` desktop 891; wake chains `404ac1b1…` (7 134 899) / `166b6399…` (218 858); `G8_BUDGET` 11.50 — no bless owed (analysis only) |

## Residue after S5 (whose ticket)

| residue | ticket |
|---|---|
| **S2** — the game's reversible-C project(s) at scale, named with evidence; the naming workflow written down | **landed** — `docs/handoffs/the-st-480-after-s2-reversible-c.md` |
| **S3** — the assets: screens, sprites/tiles, palettes, sounds/music extracted, round-tripped and documented | **landed** — `docs/handoffs/the-st-483-after-s3-assets.md` |
| **S4** — the inputs: the key map resolved against the live machine and the game's own read sites | **landed** — `docs/handoffs/the-st-488-after-s4-inputs.md` |
| **S5** — the rebuild: FAT12 volume writer, `.st` raw encoder, `rebuild` verb, `check-rebuild`, `validate.sh` row | **landed** — `docs/handoffs/the-st-478-after-s5-the-rebuild.md` |
| **S6** — the guide: mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer, controls, cited into the reversible C | **landed** — `docs/handoffs/the-st-496-after-s6-the-guide.md`; the guide at `/opt/data/the-st-analysis/rick-dangerous/guide/` |
| **S7** — the campaign screen: re-read design/skill against what the sessions actually did; close #477 | **#498** — brief `docs/handoffs/the-st-498-rick-dangerous-s7.md` (assigned) |
| raw IKBD injection on a floppy boot + the `keys`-shaped ledger + a check row; the live run of `enter_high_score`, the level-select screen and the epilogue (S6 static-only) | **#490** (filed by S4) |
| `analysis-cli depack` (the Medway packer decoder in the tree) + `check-depack` + `validate.sh` row | **#479** (assigned) |
| 8-px row-interleaved plane-byte tiles (font/tilesets); unmasked longword sprite frames; PSG tracker + real SNDH player | **#485**, **#486**, **#487** (filed by S3, assigned) |
| `rebuild` is `.st`-only and same-size-only | recorded in the S5 record |
| **not needed** — the unpacked-image project kind | none: the unpacked image carries its own GEMDOS PRG header (`601A`), `init`/`decompile` take it directly |
| the `.stx` (protection) | none: documented, not the target, not a reader defect |

## The next ticket

**#498 — the campaign screen: re-read `design/game-revival.md` and the skill against what
S1–S6 actually did, correct in place, record, and close #477 (Rick Dangerous S7)** — execute
`docs/handoffs/the-st-498-rick-dangerous-s7.md` (one brief per ticket, no second slug). Parallel
alternatives that move no machine code: **#490** (the input instrument), **#479** (`depack`) and
the three asset-decoder tickets **#485/#486/#487**, if a second session runs.

## Sources of record

- `docs/handoffs/the-st-477-after-s1-the-unpack.md` — the S1 after-record (witnesses, what was filed,
  the traps that were real).
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md` — the S1 measurements with their
  commands (A1 disposition, A2 unpack, A3/A4).
- `docs/handoffs/the-st-480-after-s2-reversible-c.md` and
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s2-reversible-c.md` — S2 (the body project,
  seeds, naming).
- `docs/handoffs/the-st-483-after-s3-assets.md` and
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s3-assets.md` — S3 (the assets, the shapes,
  the corrected S2 measurements, the missing decoders #485/#486/#487).
- `docs/handoffs/the-st-488-after-s4-inputs.md` and
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s4-inputs.md` — S4 (the inputs, the ledger,
  the scratch driver, the unresolved live behaviours).
- `docs/handoffs/the-st-478-after-s5-the-rebuild.md` and
  `/opt/data/the-st-analysis/rick-dangerous/analysis/s5-rebuild.md` — S5 (the volume writer, the
  `.st` encoder, the `rebuild` verb, `check-rebuild`, the rebuilt image's sha256 and boot witness).
- `docs/handoffs/the-st-496-after-s6-the-guide.md` and `/opt/data/the-st-analysis/rick-dangerous/guide/`
  (+ `analysis/s6-*.json`, `analysis/s6-guide-citations.txt`, `work/guide-citations.py`,
  `work/s4-injector/scripts/s6-pause.json`) — S6 (the guide, the citation checker, the pending
  death request `0x3DB1A` behind the P pause, the store corrections, the corrected formats).
- `design/game-revival.md`, `.hermes/skills/the-st-game-revival/`,
  `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (#431, with the `$400` base
  correction in `s1-unpack.md` and the correction block in the #431 record).
