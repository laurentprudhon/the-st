---
name: the-st-disk-analysis
description: "Use when reverse-engineering an ST disk image into reversible C with analysis-cli."
version: 1.1.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, analysis, disk, decompilation, agent-kit, reversible-c]
    related_skills: [the-st-analysis-toolchain, the-st-game-revival, the-st-68000-core, the-st-handoffs]
---

# Reverse-engineering an Atari ST disk image (the agent-driven process)

This is the offline process of `design/analysis-toolchain.md` §7.4: a disk image becomes a
decompiled C project that compiles back to the original bytes. You drive the-st's `analysis-cli`
(on `PATH`, or named by `ANALYSIS_CLI`) and you may search the web for what the software was.

The notation is **v2** (`decompile`/`init` emit it and `compile` takes it; the legacy emitter and
`--notation old` were deleted by the #669 contraction). The body of Rick Dangerous (`the-st-software`
`revivals/rick-dangerous/`) is a v2 project with typed structs (#556) and the N1–N4 naming
passes (#557–#560) behind it. For the whole "revive a game from the owner's disk image"
campaign — the guide, the rebuild, the sound — load `the-st-game-revival`; for a naming pass at
scale (passes, order, traps) load `the-st-analysis-toolchain` and its
`references/naming-passes.md`.

## When to Use

- An ST disk image (`.st`, `.stx`, `.msa`, `.dim`, `.stt`) has to be understood: survey, loading
  phases, a program's C, its assets, its key map.
- Working in a decompiled project: renaming, retyping, verifying (`verify`), proposing names with
  evidence, reading a session store.
- Naming or typing a project at scale: the pass workflow in `the-st-analysis-toolchain`'s
  `references/naming-passes.md` and the scratch-edit tool `scripts/apply-v2-edits.py`.

## The one rule that runs the whole process

**compile(decompile(bytes)) == bytes, after every edit.** The C is a notation — one statement per
instruction, names and types free, the code is the encoding. `verify` is the gate every change
passes; a failure names the segment, the address, the statement's line and the expected and actual
words. Read it as a compiler error. Never edit the machine-code bytes to make it pass.

## The process — the steps, each with its command

1. **Survey** — `analysis-cli survey <image>`: container, geometry, BPB, volume label, root
   directory, FAT, boot-sector checksum (`$1234` = bootable) and per-track entropy. Then
   `analysis-cli files <image>` and `analysis-cli extract <image> --file <path|all> --out <dir>`.
2. **Loading phases** — `analysis-cli run <image> --rom <rom> --frames N [--break <descriptor>] [--dump <addr>:<len>]`
   boots EmuTOS with the disk in drive 0, runs an observer over the sector ledger and answers the
   phase map (one row per issuing PC and contiguous DMA range), the sector-read count, the video
   base, mode and palette, and the requested dumps at the stop. Read a DMA destination as a file
   offset before calling it a base (`game-revival` `references/process.md` §2).
3. **The program** — `analysis-cli prg <file>` (header, segments, fixups, DRI symbols, verdict:
   packed or not), `depack <packed> --out <file>` (the tree's own depackers, #479), `disasm <prg>
   [--base <addr>] [--text]`, `cfg <prg>`, `decompile <prg|rom> [--base <addr>] [--symbols <sym>]
   [--src <src>] [--no-sugars]`.
4. **Names and types** — propose `address → name + kind + evidence`, never a name without the
   body fact (`references/naming-with-evidence.md`). The session store: `session <image> --store
   <dir>` (show/resolve through the derived rows), `session --store <dir> --lint` (evidence check;
   exits 1 when anything is flagged), `session <image> --store <dir> --merge <file>`, and
   `--derive <file>…` to record which analysis document a derived project's store resolves to.
   The project's names live in its C declarations; the store keeps why. The deterministic passes
   `rename <project> <old> <new> [--scope <struct-name|function>] [--store <dir> --evidence <text>]`
   and `retype <project> --address <addr> --name <name> [--type … | --struct <Name>] [--count N]
   [--until <typed literal>] [--store … --evidence …]` write the C and the store row together.
5. **The C** — `analysis-cli init <dir> --prg <file> [--base <addr>] [--disks <image>]` or
   `init <dir> --rom <file> --base <addr> [--symbols <sym>] [--src <src>] [--no-sugars]` creates
   the v2 project (`disks/`, `project.json`, `decl/declarations.c`, `src/statements.c`, `assets/`,
   `analysis/`, `skills/`, `verify`) and decompiles the program into it. Edit
   `decl/declarations.c` and `src/statements.c` (or the scratch tool for a function-scoped set),
   run `./verify` after every edit.
6. **Assets** — dump the screen at the run's `video.screenBase` (32 000 bytes in low res), decode
   and round-trip: `analysis-cli assets screen <file> --width 320 --height 200 --planes 4 --palette
   <run's video.palette> --png out.png --png-roundtrip`; `assets sprite|tile <file> …`; `assets
   sndh <file>` and `assets sndh decode <driver> [--song n] [--frames n]`; `assets rsc <file>`;
   `assets map <file>` (#518). The S3/S4 layouts (screens, tiles, sprites, sound, the level maps)
   are `the-st-analysis-toolchain/references/assets-and-inputs.md`.
7. **Inputs** — `analysis-cli keys <rom> [--floppy <image>] [--frames N] [--type <text> --type-frame F
   --layouts <file> --layout <id>|--image <name>] [--scancode MAKE:DOWN:UP]… [--stick PORT:LEVELS:DOWN:UP]…
   [--expect ADDR:MASK:VALUE]… [--stop-when ADDR:MASK:VALUE]… [--stop-when-pc LO:HI]… [--peek FRAME:ADDR:LEN]…
   [--peek-diff <file>]` boots the ROM, types through the image's own key table or injects raw IKBD
   scancodes and stick records on the frame clock (#490/#519), and answers the keyboard ACIA ledger:
   which handler PC read which byte, and the installed vectors.
8. **The write-up and the guide** — `analysis/` holds the phase map, the findings and why each
   name is its name; the session store keeps the evidence; a guide's citations are graded with
   `check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]…`,
   a function block quoted verbatim with `excerpt <project> <function>` (#517). The guide builder is
   not in the tree yet (#565).
9. **Witnesses that do not rest on a reading** — `probe <rom> [--floppy <image>] --frames N [--peek
   frame:addr:len]…`, `sound-record --rom <rom> [--floppy <image>] --frames N [--from-frame F] --rate Hz
   --wav out.wav [--log f.json]`, `trace-diff`/`trace-spans`/`ram-diff` against a replay, and
   `rebuild <project> --image <image> --write <out.st>` (writes the project's program back into a
   copy of the owner's image, #478). All four `./verify` equal at the end.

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
- **A rename or retype lands in the C and the store in one step, and the guide cites the store.**
  Drop or rename a store row and the guide's mentions become unresolved citations — sweep the
  guide in the same pass (`check-citations`). A store row that the C no longer spells is a lint
  flag; a C name that the store does not hold is drift.
- **`./verify` needs `ANALYSIS_CLI` set.** The generated script execs `${ANALYSIS_CLI:-analysis-cli}`;
  the worktree's binary is not on `PATH`, so a bare `./verify` exits 127 (`exec: analysis-cli: not
  found`). Run `ANALYSIS_CLI=<worktree>/tools/analysis-cli/bin/Release/net11.0/analysis-cli ./verify`
  (or put that binary on `PATH`).
- **Never commit the owner's images.** `disks/` belongs to the decompiled project and never to the
  `the-st` repository; name an image by its hash or file name. Fixtures in checks are literals.
- **Report a protection scheme as a finding, never circumvent it.**
- **A compatibility patch to a self-decrypting boot sector is derived in plaintext, then re-encrypted.** A protected loader's stored bytes can be an XOR chain over its own output (`P[i] = C[i] ^ P[i-46]`), and its body can be reused for several passes with operands patched at run time (a `lea` displacement, the sector immediate, the tail `jmp` written by a loaded layer): discriminate the pass from the loader's own patched immediate, keep a tail hook in shared code the layer does not rewrite, re-encrypt the stored sector and re-sum its `$1234` checksum; record the plaintext delta and the stored delta separately, and leave whether it enters the store to the owner's ruling (`design/os-incompatibilities.md` §6/§7).
- **A media compatibility patch to a self-decrypting boot sector is derived in three parts: plaintext delta, re-encrypted stored delta, and checksum.** Such a loader XOR-decrypts its own body in place as an overlapping chain (`P[i] = C[i] ^ P[i-46]` when the source sits 46 bytes behind the destination): design the change on the decrypted plaintext, re-encrypt the stored sector with the same recurrence, and rewrite the sector's `$1234` checksum word (the sum of its 256 big-endian words). Its loader body is often reused for a second pass, with operands and even its tail (`jmp`) rewritten at runtime by an earlier decrypted layer — hook code the layer does not overwrite and tell the passes apart from the loader's own patched immediate (e.g. the sector number), never from the overwritten tail. An `.stx` holds the boot sector twice (the track image and the descriptor payload); patch both copies. Record the plaintext delta and the stored-sector delta separately, prove the patched copy in scratch under both OSes, and leave the store write to the owner's ruling on the incompatibility register — no machine or OS ROM change.

## References

- `references/reversible-c.md` — the v2 language (the default notation): declarations, types,
  typed literals, structs, `[until S]` arrays, function heads, parameters and locals, the intrinsics,
  the three tiers and the sugars, the lowering contract, the emitter's output, the code seeds.
- `references/naming-with-evidence.md` — the anchors, the evidence rule, the store's document shape,
  resolution through derived rows, the rename/retype passes, the place key.
- `references/pitfalls.md` — the traps: relocation `1` bytes, desync-augmented censuses, decimal
  XBIOS selectors, `_dskbuf`, the v2 spelling/width traps, the store's traps.
- `references/recipes.md` — the per-step command recipes and the reading order.
- `design/analysis-toolchain.md` — §4.3 the session store, §5 the reversible C (§5.5 the ruled v2
  syntax), §6 assets, §7 the kit, §8 the seam. Before trusting a v2 ticket body, read §5.5 and
  §5.5.14: the ticket bodies predate the owner's rulings (comment placement, function scope,
  `out`/`inout`, `[until S]`) and §5.5 wins.
- `the-st-analysis-toolchain/references/naming-passes.md` — the naming pass workflow at scale
  (N1–N4: read the pass, pick the function set, probe the spellings, land edits by function,
  retire/correct store rows, sweep the guide, re-take the gates).
- `the-st-game-revival/` — the whole pipeline from the owner's disk image to the cited book, with
  `references/process.md` (commands), `formats.md` (the binary layouts), `tooling-gaps.md` (what the
  tree does not have yet) and `witnesses.md` (what a landing must prove).
