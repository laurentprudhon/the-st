# EmuTOS 1.4 (UK, 256 KB) — reversible C project

The shipped reversible C of the operating system the emulator boots: `src/statements.c`'s
statements and `decl/declarations.c`'s placed data are carried together in `project.json` (the
project document: manifest, declarations, statements, census) and its gzip `project.json.gz` (the
copy embedded in `TheST.Emulator` for the debugger's `debug-emutos` projection).

| file | what it is | bytes |
|---|---|---:|
| `project.json` | the project document (manifest + declarations + statements + census), sha256 `e1edc860416352b83eb56cbe1a422cca387ff7e0769996c1e1d27adc582f34df` | 4 382 576 |
| `project.json.gz` | deterministic gzip of `project.json` (mtime 0), sha256 `6ca88d1a6d6573cf410c59e501baaac4d8457b288670b850ee80d8fc2cbd607a`, embedded as `TheST.Emulator.emutos-1.4-reversec.json.gz` | 867 992 |
| `LICENSE.txt` | EmuTOS's own GPL-2 text, verbatim (`roms/emutos-1.4/LICENSE.txt`) | 17 987 |
| `verify` | one command: `analysis-cli compile --verify project.json` | 285 |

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
- Census: 54 528 instructions (tier 1 25 696, tier 2 28 359, tier 3 473: 87 OS-call sugars over
  428 instructions and 45 machine idioms over 45) in 54 187 statements and 1 287 recovered function
  entries; data 84 198 bytes (the complement of the 177 946 code bytes); 82 934 CFG bytes unknown
  (neither decoded code nor referenced data), listed with address and reason by
  `analysis-cli cfg roms/emutos-1.4/etos256uk.img --base 0x00e00000 --symbols
  roms/emutos-1.4/etos256uk.sym` (439 ranges; the stub's `movec` at `0xE00070` is not a 68000
  instruction).
- Round trip: `analysis-cli compile --verify project.json` exits 0, `equal: true`, the rebuilt
  image's sha256 is `3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0` (the
  image's). Two decompiles are byte-identical; a statement changed in the project is reported at
  its address with the expected and actual words.

## Rebuilding

`scripts/build-emutos-reversec.sh` regenerates `project.json`, `project.json.gz` and `LICENSE.txt`
from the ROM and its `.sym`/`.src` (`analysis-cli` built, python3): rebuilds are byte-identical
(`git diff --exit-code`). `README.md` and `verify` are documentation and the gate, not generated.

The debugger resolves a PC through this project with the seam's `debug-emutos` projection
(`design/analysis-toolchain.md` §8): `{"function":…, "line":…, "address":…, "statement":…}` — one address per statement and one line per statement, the line in
`project.json`'s `statements` (i.e. `src/statements.c` when the project is unpacked with `init`).

## Licence

EmuTOS 1.4 is **GNU GPL v2** (`LICENSE.txt`, from the EmuTOS source archive); this project derived
from its image inherits GPL-2 and stays under it (the owner's ruling, 2026-12-20: *the reversible
C version should stay under GPL v2*). The 18 PAL images and their `.sym`/`.src` are GPL-2 as well
(`roms/README.md`); the `original.image` hex in the manifest is the image itself.
