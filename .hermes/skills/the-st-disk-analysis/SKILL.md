---
name: the-st-disk-analysis
description: "Use when reverse-engineering an ST disk image into reversible C with analysis-cli."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, analysis, disk, decompilation, agent-kit, reversible-c]
    related_skills: [the-st-analysis-toolchain, the-st-68000-core, the-st-handoffs]
---

# Reverse-engineering an Atari ST disk image (the agent-driven process)

This is the offline process of `design/analysis-toolchain.md` §7.4: a disk image becomes a
decompiled C project that compiles back to the original bytes. You drive the-st's `analysis-cli`
(on `PATH`, or named by `ANALYSIS_CLI`) and you may search the web for what the software was.

## When to Use

- An ST disk image (`.st`, `.stx`, `.msa`, `.dim`, `.stt`) has to be understood: survey, loading
  phases, a program's C, its assets, its key map.
- Working in a decompiled project: renaming, retyping, verifying (`verify`), proposing names with
  evidence, reading a session store.

## The one rule that runs the whole process

**compile(decompile(bytes)) == bytes, after every edit.** The C is a notation — one statement per
instruction, names and types free, the code is the encoding. `verify` is the gate every change
passes; a failure names the segment, the address, the statement's line and the expected and actual
words. Read it as a compiler error. Never edit the machine-code bytes to make it pass.

## The process — eight steps, each with its command

1. **Survey** — `analysis-cli survey <image>`: container, geometry, BPB, volume label, root
   directory, FAT, boot-sector checksum (`$1234` = bootable) and per-track entropy. Then
   `analysis-cli files <image>` and `analysis-cli extract <image> --file <path|all> --out <dir>`.
2. **Loading phases** — `analysis-cli run <image> --rom <rom> --frames N [--break <descriptor>] [--dump <addr>:<len>]`
   boots EmuTOS with the disk in drive 0, runs an observer over the sector ledger and answers the
   phase map (one row per issuing PC and contiguous DMA range), the sector-read count, the video
   base, mode and palette, and the requested dumps at the stop.
3. **The program** — `analysis-cli prg <file>` (header, segments, fixups, DRI symbols, verdict:
   packed or not), `disasm <prg> [--base <addr>] [--text]`, `cfg <prg>`, `decompile <prg> [--base <addr>]`.
4. **Names** — propose `address → name + kind + evidence`, never a name without the body fact
   (`references/naming-with-evidence.md`). The session store: `session <image> --store <dir>`
   (show), `--lint` (evidence check; exits 1 when anything is flagged), `--merge <file>`.
   The project's names live in its C declarations; the store keeps why.
5. **The C** — `analysis-cli init <dir> --prg <file> --base <addr> [--disks <image>]` creates the
   project (`disks/`, `project.json`, `decl/`, `src/`, `assets/`, `analysis/`, `skills/`, `verify`)
   and decompiles the PRG into it. Edit `decl/declarations.c` and `src/statements.c`, run
   `./verify` after every edit.
6. **Assets** — dump the screen at the run's `video.screenBase` (32 000 bytes in low res), decode
   and round-trip: `analysis-cli assets screen <file> --width 320 --height 200 --planes 4 --palette <run's video.palette> --png out.png --png-roundtrip`;
   `assets sprite|tile <file> ...`; `assets sndh <file>`; `assets rsc <file>`.
7. **Inputs** — `analysis-cli keys <rom> [--frames N] [--type <text> --type-frame F --layout <id>]`
   boots the ROM, types through the image's own key table and answers the keyboard ACIA ledger:
   which handler PC read which byte, and the installed vectors.
8. **The write-up** — `analysis/` holds the phase map, the findings and why each name is its name;
   the session store keeps the evidence; `verify` passes at the end.

## Rules that keep the work honest

- **Believe the oracle, not the listing.** `compile --verify` equal is the verdict; a mismatch at an
  address is a wrong statement or the wrong `--base`, never a wrong byte.
- **A relocation offset counts from the start of TEXT** (GEMDOS's rule), and the relocated longword
  holds `target − textBase`. `--base` is the address of the PRG's first byte (the `$601A` magic):
  the entry is `base + 28`, and a code address is `base + file offset`. A base 28 low shifts every
  relocated operand and the recompile names the first wrong word.
- **Only code is decompiled.** An instruction whose canonical re-encoding is not the file's words
  (the ignored high byte of a byte immediate) is data; a relocated pointer is a code address only
  when a bounded trial decode from it ends at a terminator (`rts`/`rte`/`rtr`/`jmp`/`bra`), otherwise
  the run that falls into it ends before it and the bytes are a data array.
- **No optimisation in either direction.** One statement per instruction. The operator tier only
  when its lowering is the exact bytes, otherwise the mnemonic intrinsic. Rename and retype freely;
  never rewrite code.
- **A name needs its body fact.** The trap, the operand, the string, the caller that supports it —
  the lint flags a name without evidence.
- **Read the disk's own files before naming.** An image often carries the program's source or symbol
  files (`.S`, `.MAP`, `.SYM`) beside the binaries, and they are the strongest anchor: extract all
  files, read them, and cite their label names as the evidence.
- **`./verify` needs `ANALYSIS_CLI` set.** The generated script execs `${ANALYSIS_CLI:-analysis-cli}`;
  the worktree's Release binary is not on `PATH`, so a bare `./verify` exits 127 (`exec: analysis-cli:
  not found`). Run `ANALYSIS_CLI=<worktree>/tools/analysis-cli/bin/Release/net11.0/analysis-cli ./verify`
  (or put that binary on `PATH`).
- **Never commit the owner's images.** `disks/` belongs to the decompiled project and never to the
  `the-st` repository; name an image by its hash or file name. Fixtures in checks are literals.
- **Report a protection scheme as a finding, never circumvent it.**

## References

- `references/reversible-c.md` — the language, the placement extension, the three tiers, the lowering contract (the OLD notation as shipped; the ruled v2 declaration/function syntax is `design/analysis-toolchain.md` §5.5, landed but not yet implemented by the compiler).
- `references/naming-with-evidence.md` — the anchors, the evidence rule, the store's document shape, the rename pass.
- `references/pitfalls.md` — the traps: relocation `1` bytes, desync-augmented censuses, decimal XBIOS selectors, `_dskbuf`.
- `references/recipes.md` — the per-step command recipes and the reading order.
- `design/analysis-toolchain.md` — §4.3 the session store, §5 the reversible C (§5.5 the ruled v2 syntax: types/typed literals/width rule, enums, placement and function scope, `enter_frame`/`leave_frame`/`push`/`pop`, comparisons/conditions/branches/named labels, parameters, locals, structs, `[until S]` arrays, blob split, comment rule), §6 assets, §7 the kit, §8 the seam.
- Before trusting a v2 migration or compiler ticket body, read §5.5 and §5.5.14: the ticket bodies predate the owner's rulings (comment placement, function scope, `out`/`inout`, `[until S]`) and §5.5 wins.
