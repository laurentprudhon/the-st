# #477 — Rick Dangerous: the first full title — the campaign after sitting 1 (S1)

> **Closing state of sitting 1 (S1).** S1 was executed 2026-12-21 from this file's brief and its
> record is `docs/handoffs/the-st-477-after-s1-the-unpack.md` (measurements:
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md`). The tree's numbers were re-taken
> on `origin/main` **`0d98cd1e`** (the #467 after-record; the S1 docs commit above it touches
> `docs/`, `design/` and `.hermes/skills/` only, compiled sources byte-identical). Ticket #477 stays
> open for the remaining slices; **the next sitting is #480 (S2)** — its brief is
> `docs/handoffs/the-st-480-rick-dangerous-s2.md`. Do not re-execute S1: it landed (below).

## What the tree hands you (S1, landed)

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

## Residue not S1's (whose ticket)

| residue | ticket |
|---|---|
| **S2** — the game's reversible-C project(s) at scale, named with evidence; the naming workflow written down | **#480** — brief `docs/handoffs/the-st-480-rick-dangerous-s2.md` (assigned) |
| `analysis-cli depack` (the Medway packer decoder in the tree) + `check-depack` + `validate.sh` row | **#479** (assigned) |
| **S5** — the rebuild: FAT12 volume writer, `.st` raw encoder, `rebuild` verb, `check-rebuild`, `validate.sh` row | **#478** (assigned) |
| S3 assets, S4 inputs, S6 guide, S7 campaign screen | named in #477; each sitting's ticket is filed when scheduled (the map's order S2–S6 may shift; the witness column does not) |
| **not needed** — the unpacked-image project kind | none: the unpacked image carries its own GEMDOS PRG header (`601A`), `init`/`decompile` take it directly |
| the `.stx` (protection) | none: documented, not the target, not a reader defect |

## The next ticket

**#480 — Rick Dangerous sitting 2 (S2): the game's reversible-C project at scale** — execute
`docs/handoffs/the-st-480-rick-dangerous-s2.md` (one brief per ticket, no second slug). Parallel
alternatives that move no machine code: **#478** (the rebuild) and **#479** (`depack`), if a second
session runs.

## Sources of record

- `docs/handoffs/the-st-477-after-s1-the-unpack.md` — the S1 after-record (witnesses, what was filed,
  the traps that were real).
- `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md` — the S1 measurements with their
  commands (A1 disposition, A2 unpack, A3/A4).
- `design/game-revival.md`, `.hermes/skills/the-st-game-revival/`,
  `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (#431, with the `$400` base
  correction in `s1-unpack.md` and the correction block in the #431 record).
