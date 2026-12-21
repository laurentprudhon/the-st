---
name: the-st-game-revival
description: "Use when reviving an ST game from the owner's disk image: unpack, decompile, rebuild."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, game-revival, packer, unpack, decompile, rebuild, analysis]
    related_skills: [the-st-disk-analysis, the-st-analysis-toolchain, the-st-machine-debugging, the-st-handoffs]
---

# Game revival — the owner's disk image to reversible C, a rebuilt disk and a player's guide

Ticket **#477** is the campaign; `design/game-revival.md` is the repository-side process and this
skill is its operating instructions. Sitting 1 (S1) measured the unpack and the process kernel;
slices S2–S7 are in the ticket and each sitting takes one, files the next ticket and brief, and
writes down what it measured.

## When to Use

- Executing a Rick Dangerous / #477 sitting (or any revived title) from a brief
  `docs/handoffs/the-st-<n>-*.md`.
- A packed GEMDOS PRG on an ST disk image has to be unpacked from the machine's own RAM or the
  loader's depacker reversed.
- A rebuilt PRG or a rebuilt `.st` disk image has to be proven byte-identical to the owner's image.

## The rules that run the campaign

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched
  (`git diff --stat <base> HEAD -- src/TheST.Machine` empty); a machine defect found on the way is
  its own ticket. Analysis-layer code (Emulator/CLI/harness) is only landed by a ticket that owns it.
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/`: `disks/`, `work/`, `project/`,
  `analysis/`). `the-st` carries the tooling, the process, the records and the briefs.
- **No circumvention.** Copy protection is recorded as a fact, never defeated. Running the title's
  own depacker (the loader the packer put in the file) is the title's own code path — allowed and
  required.
- **The process is the deliverable.** Update `design/game-revival.md` and this skill with what the
  sitting measured; file the missing tooling the sitting hit; write the sitting's record and the
  next ticket + brief.
- **The load base is a RAM reading, not a constant.** Settle it from the dump (`file offset delta
  = base`), not from the phase map's first DMA destination: a base off by `$400` decompiles
  plausibly and moves every absolute address (`RICK.DAT`: true base `0x0157D4`; #431's `0x015BD4`
  was `$400` high).
- **A packer's re-implementation is proved against the machine's RAM, byte for byte.** Write the
  depacker in a scratch script, decode the file alone, and compare the output text with a RAM dump
  at the text's address (two frames, with 0 diffs). A `compile --verify` `equal: true` alone does
  not prove the decode (a wrong stream can round-trip).

## The pipeline (each step: command → witness; depth in `references/process.md`)

1. **intake** — copy the image from `/opt/data/the-st/store/` into the project's `disks/`, never
   commit it; record sha256, size and spool name.
2. **survey** — `analysis-cli survey|files|extract <image>` → container, geometry, BPB, FAT copies,
   root, boot checksum, diagnostics; files' sha256.
3. **layout** — `analysis-cli run <image> --rom <rom> --frames N` → the loading phase map (DMA
   ranges, bytes, sector reads, tracks); read the DMA destinations as file offsets before trusting
   a base.
4. **unpack** — `analysis-cli probe --rom <rom> --floppy <image> --frames F --ram-at F --no-digest
   --dir <dir>`; search the 1 MiB dump; reverse the loader; re-implement the depacker; compare the
   output text with RAM byte-for-byte; write the format down.
5. **decompile** — `analysis-cli prg|disasm|cfg|decompile [--base <addr>]` → census (functions,
   instructions, tiers, codeBytes, unknownBytes and their reasons).
6. **project/init** — `analysis-cli init <dir> --prg <file> --base <addr> [--disks <image>]`;
   `ANALYSIS_CLI=<cli> ./verify` → `equal: true`.
7. **naming with evidence** — `session <image> --store <dir>`, `--lint`; edit
   `decl/declarations.c` + `src/statements.c`; `./verify` after every edit.
8. **assets** — `analysis-cli assets screen|sprite|tile|sndh|rsc … --png … --png-roundtrip` → each
   asset round-trips identical.
9. **inputs** — `analysis-cli keys <rom> …` and the game's own read sites → each control attributed
   to its reading PC.
10. **rebuild PRG** — the `rebuild` verb (missing: #478) → rebuilt bytes equal the original files.
11. **rewrite the disk image** — FAT12 volume writer + `.st` encoder (missing: #478) → rebuilt
    image sha256 equals the original's (`05a43357…f580`).
12. **verify the image** — boot the rebuilt image in the machine → same boot/probe witness.
13. **the guide** — mechanics document, cited into the reversible C → every claim names its
    function or address.

## Traps index (all measured; the mechanism is in the reference)

| trap | what bites | where |
|---|---|---|
| base `$400` high | `RICK.DAT` loads at `0x0157D4` (text `0x0157F0`); #431's `0x015BD4` decompiles plausibly and shifts every absolute address by `$400` | `formats.md` |
| stub address off by a digit | the 49-byte stub runs at `0x0FFF00` (`Physbase()+0x7F00`, last 256 B of 1 MiB), not `$0FFFF00`; its copy source is `0x01593E`, not `0x015D3E` | `formats.md` |
| the unpacked image is already a PRG | it carries its own GEMDOS header (`601A`, tlen 227 246, empty reloc stream) — no synthetic wrapper and no project kind needed | `formats.md` |
| an absolute `jmp` stops the decompile closure | the entry ends `jmp $00077F00`; 227 174 bytes are unknown (`decodes but is not reached from the entry or a seed`); the body is reached through `0x00CB04` | `process.md` |
| the cracktro screen is console text | the "picture" is the TOS console rendering of the `Cconws` string at `0x015864`; it is not a bitmap asset | `formats.md` |
| dead XOR accumulator | the loader's `d5` XOR is never read; a depacker that ignores it matches the RAM byte-for-byte | `formats.md` |
| `.stx` garbage volume is protection | the copylock disk boots by its own `Getbpb`/`Rwabs` loader; its FAT/root bytes are scrambled data, not a reader flattening | `formats.md` |
| `compile --verify` is not a decode witness | a wrong decode can round-trip; compare the decoded text with the RAM dump (0 diffs) | `witnesses.md` |
| the check counts and the tree move | quote the check's own run (`grep -c '^  ok  '`), never arithmetic; the brief's bar constants may be stale after a landed CPU ticket — re-take on the tip | `witnesses.md` |
| `verify` needs `ANALYSIS_CLI` | the project's `./verify` execs `analysis-cli` from `PATH` or `ANALYSIS_CLI`; set it to the worktree's Release binary | `process.md` |

## References

- `references/process.md` — each pipeline step with its exact commands, the probe/RAM method, the
  decompile/init/verify details, and the per-sitting deliverables.
- `references/formats.md` — the Medway Boys / Zippy packer format measured on `RICK.DAT`, the
  addresses and sizes of the unpacked image, the `.stx` track map and the `.st` volume.
- `references/tooling-gaps.md` — the missing-tooling register (#478, #479) and the workarounds
  available today.
- `references/witnesses.md` — the readings a sitting must reproduce, the bar commands, and what a
  docs-only landing must prove.
- `design/game-revival.md` (the repository-side pipeline and campaign map),
  `design/analysis-toolchain.md` §5–§7, and the skills `the-st-disk-analysis`,
  `the-st-analysis-toolchain`, `the-st-machine-debugging`, `the-st-handoffs`.
