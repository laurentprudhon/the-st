# EmuTOS 1.4 (UK, 256 KB) — reversible C project

The shipped reversible C of the operating system the emulator boots: `src/statements.c`'s
statements and `decl/declarations.c`'s placed data are carried together in `project.json` (the
project document: manifest, declarations, statements, census) and its gzip `project.json.gz` (the
copy embedded in `TheST.Emulator` for the debugger's `debug-emutos` projection).

| file | what it is | bytes |
|---|---|---:|
| `project.json` | the project document in the v2 notation (manifest + declarations + statements + census), sha256 `f50464629832be81a93b1caa1d66933e03bda4d8dae94abefb082e02acc5b84d` | 3 953 940 |
| `project.json.gz` | deterministic gzip of `project.json` (mtime 0), sha256 `145e27221775fbcc2bc98416c4086c0cc4d0c3d2b3a96f1765dc115a66864bc2`, embedded as `TheST.Emulator.emutos-1.4-reversec.json.gz` | 822 222 |
| `LICENSE.txt` | EmuTOS's own GPL-2 text, verbatim (`roms/emutos-1.4/LICENSE.txt`) | 17 987 |
| `verify` | one command: `analysis-cli compile --verify project.json` | 285 |
| `guide/` | the EmuTOS book — the machine's silicon, then what the EmuTOS functions do (`guide/README.md`) | — |

## Provenance and the verified facts

- Image: `roms/emutos-1.4/etos256uk.img`, 262 144 bytes, sha256
  `3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0`, based at `0x00E00000`
  (its own `.sym` puts `__text` and `startup.o` at `0x00E00000`, `_main` at `0x00E00030`; its first
  word `602E` is `bra.s` to `_main`). The image is not a PRG: it has no 28-byte GEMDOS header, no
  DATA segment, no symbols appended and no relocation stream. Its first 28 bytes are its own
  start-up code and vector words, decompiled like every other byte; the manifest carries the whole
  image and `compile --verify` compares the rebuilt 262 144 bytes as one `image` segment.
- Names: `roms/emutos-1.4/etos256uk.sym` (1 695 rows; 1 199 in the image range, the rest RAM
  sysvars below `0x00E00000`) — a `T` row inside the image seeds code, a symbol at a recovered
  function entry names the function, a `D` row names the data piece at its address; RAM sysvars
  seed and name nothing in the image. 1 019 of the 1 199 image rows resolved to a recovered
  function entry or data piece; names that are not C identifiers (object-name markers such as
  `startup.o`) are skipped, and the start-up stub's installed handlers (`0xE00074`, `0xE00088`) are
  recovered from its `move.l #handler,vector` instructions although no symbol names them.
- The machine's vocabulary: the declarations open with the generated machine block — the
  registers (`d0l`…, `sp`, `sr`), then 14 enums (272 enumerators) generated from the S7 catalogue
  (`src/TheST.Emulator/Analysis/Annotations/HardwareRegisters.cs`, `VectorTable.cs`): every
  `HardwareRegisters` row and its 68000 address (`HW_*`), the 16 palette words and 16 blitter
  halftone words, every interrupt vector slot (`VEC_*`), the PSG register numbers, the 16 MFP
  sources, the MFP register offsets, and the documented value sets (shifter mode, video sync,
  MFP timer prescaler, DMA sample rate/mono, ACIA control, GPIP bits, blitter control, MFP VR,
  trap numbers). The catalogue is the vocabulary — every register row is declared whether or not
  EmuTOS touches it, so any reversible-C program can write the machine's names.
- Typed data the ROM carries: `struct FontHead` (EmuTOS's own font header, 90 bytes packed) with
  the three placed font headers `_fnt_st_6x6`, `_fnt_st_8x8`, `_fnt_st_8x16`; the two
  `u16[258]` character-offset tables `_off_6x6_table` and `_off_8x8_table`; and
  `u8 _version[4]` (`"1.4\0"`). Those four symbols are spelled `T` in the `.sym` (the whole ROM is
  one text section) and were previously decoded as bogus one- or two-instruction functions; the v2
  emitter knows their addresses from `EmutosRomData` and declares them as views.
- Census: 54 521 instructions (tier 1 25 594, tier 2 28 442, tier 3 485: 90 OS-call sugars over
  440 instructions and 45 machine idioms over 45) in 54 171 statements and 1 283 recovered function
  entries; data 84 226 bytes (the complement of the 177 918 code bytes); 82 962 CFG bytes unknown
  (neither decoded code nor referenced data), listed with address and reason by
  `analysis-cli cfg roms/emutos-1.4/etos256uk.img --base 0x00e00000 --symbols
  roms/emutos-1.4/etos256uk.sym` (the stub's `movec` at `0xE00070` is not a 68000 instruction).
  189 hardware-register operands and 41 vector-install slots are named by the vocabulary
  (`HW_*`, `VEC_*`).
- Frameless functions (#604): 72 function heads carry 125 `out`/`inout` parameters at their
  entry-relative `sp` slots (`_mfpint(inout u16 arg_04 @ sp + 4)`), and 1 638 read-only argument
  slots are named as `@ sp + k` locals at first use (`_xmalloc`'s `u32 arg_04 @ sp + 4;`). The
  emitter tracks the running stack-pointer offset across `push`/`pop`/`addq`/`lea`/`pea`/`link`/
  `movem`, so an argument read as `14(sp)` after two pushes is `arg_06`. 559 raw `(sp + 0x..)`
  accesses remain where the stack pointer's motion is not statically known (a computed
  adjustment, an `unlk`, or a trap frame word below `sp + 4`), down from 1 863.
- Round trip: `analysis-cli compile --verify project.json` exits 0, `equal: true`, the rebuilt
  image's sha256 is `3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0` (the
  image's). Two decompiles are byte-identical; a statement changed in the project is reported at
  its address with the expected and actual words.

## Rebuilding

`scripts/build-emutos-reversec.sh` regenerates `project.json`, `project.json.gz` and `LICENSE.txt`
from the ROM and its `.sym`/`.src` (`analysis-cli` built, python3): rebuilds are byte-identical
(`git diff --exit-code`). The decompile runs on the default v2 emitter (`decompile` since #553); the
`--notation old` emitter stays in the CLI for the acceptance window (`design/analysis-toolchain.md`
§5.5.13; both shipped projects are v2 since #555), not for this artifact. `README.md`, `verify` and
`guide/` are documentation and the gate, not generated.

The debugger resolves a PC through this project with the seam's `debug-emutos` projection
(`design/analysis-toolchain.md` §8): `{"function":…, "line":…, "address":…, "statement":…}` — one address per statement and one line per statement, the line in
`project.json`'s `statements` (i.e. `src/statements.c` when the project is unpacked with `init`).

## Licence

EmuTOS 1.4 is **GNU GPL v2** (`LICENSE.txt`, from the EmuTOS source archive); this project derived
from its image inherits GPL-2 and stays under it (the owner's ruling, 2026-12-20: *the reversible
C version should stay under GPL v2*). The 18 PAL images and their `.sym`/`.src` are GPL-2 as well
(`roms/README.md`); the `original.image` hex in the manifest is the image itself.
