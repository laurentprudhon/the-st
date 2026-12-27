# 12 — Open questions

A reading of an operating system's code is never finished. This chapter is the list of what is
settled, what is not, and where a reader can check either.

## What is settled

- **The bytes.** The reversible C compiles back to the 262 144-byte image, `equal: true`, its
  SHA-256 the image's own. Every statement in this book is a statement of that project.
- **The names of the hardware.** All 89 catalogue register rows, the sixteen palette and sixteen
  blitter halftone words, the vector slots, the PSG and MFP tables and the value sets are declared
  in the machine block, whether or not EmuTOS touches them; the statements spell 189 hardware
  operands and 41 vector slots through those names.
- **The ROM's typed data.** `struct FontHead` and the three placed system fonts, the two 258-word
  offset tables and the version string are declared as views at their addresses, not decoded as
  code.
- **The shape of the code.** 1 283 functions, 54 171 statements, 54 521 instructions; the trap
  entries, the two dispatch tables, the boot sequence and the VBL path are recovered and quoted.
- **The stack arguments.** EmuTOS 1.4 is compiled without frame pointers, and since #604 the
  emitter tracks the stack pointer's offset through each function and names the argument slots
  it recognises at their entry-relative positions: 72 function heads carry 125 `out`/`inout`
  parameters (`_mfpint(inout u16 arg_04 @ sp + 4)`) and 1 638 read-only argument slots are
  declared as `@ sp + k` locals at first use (`_xmalloc`'s `u32 arg_04 @ sp + 4;`).
- **The book's citations.** Every name and address quoted here exists in the project: the guide is
  checked by `analysis-cli check-citations`, zero unresolved rows.

## What is not settled

- **The unknown bytes.** 82 962 bytes of the image are neither decoded as code nor referenced as
  data — the CFG's `unknownRanges` list them one by one. Some are padding between routines, some
  are tables reachable only through computed pointers (the VDI's device tables, the AES's resource
  data, the keyboard tables), some may be real code the symbol table does not seed. Each is a
  candidate for a seed, a declaration or a reasoned note.
- **Unnamed functions.** 415 of the recovered function entries have generated names (`sub_…` or
  `run_…`) rather than a symbol: they are code the CFG reached through an address in a data table
  or a jump, not through the `.sym`. They work, but we do not yet know what to call them.
- **Generated labels.** 5 298 branch targets keep the emitter's `L_…` names. Naming them is a
  reading of the surrounding code, not a machine fact; none of them is claimed here.
- **Stack slots the machine code does not settle.** 559 raw `(sp + 0x…)` accesses remain in the
  statements: a slot addressed after a stack pointer change the analysis cannot know statically
  (an `unlk`, a computed adjustment), or a word of the trap frame below `sp + 4` (the return
  address and the selector the processor pushed, not C arguments). They stay raw rather than
  guessed; a later pass can name the ones whose function's prologue it can follow.
- **The names of the arguments.** The named slots are positions, not meanings: `arg_04` is the
  first argument, `arg_06` the next. Reading each function's body (or EmuTOS's own source)
  suggests what they are — the handler in `_mfpint`, the byte count in `_xmalloc` — and renaming
  them is a hand pass, not a machine fact.
- **The low memory variables.** They have names in the code's annotations (`_frclock`, `_vblsem`,
  `_savptr`, `_colorptr` …) and appear as raw addresses in the statements; they are not declared
  objects of the project, because they are not part of the image. A program that wants the names
  must take them from the annotations or from the machine's own headers.
- **The guide's coverage.** Part II walks the main paths — boot, trap dispatch, BIOS, XBIOS,
  GEMDOS, the filesystem, VDI and AES — through the functions that carry the system's weight; the
  ROM also holds the printer, serial, RTC, SCC, MIDI and network-adjacent code (the Atari
  portfolio of interfaces EmuTOS reimplements) whose routines are named in the project but not
  narrated here.

## Where to look

- `roms/emutos-1.4/etos256uk-reversec/project.json` — the declarations and statements themselves;
  `README.md` beside it records the measured census, the hashes and the rebuild recipe.
- `roms/emutos-1.4/etos256uk.sym` and `.src` — EmuTOS's own symbol table and source-line map.
- `roms/emutos-1.4/src/` — the upstream EmuTOS 1.4 source tree (GPL-2).
- `analysis-cli` — `decompile`, `compile --verify`, `excerpt`, `check-citations`, `cfg`.

## What would close the gaps

The next sitting's work is in the order of value: seed the computed-pointer tables so the unknown
bytes become declarations and the unnamed functions get callers; name the recovered helpers where
the code's own strings and error messages identify them (`_desk_busy_on`, the printer and serial
routines); and extend this guide one chapter per chip the machine still has unread.
