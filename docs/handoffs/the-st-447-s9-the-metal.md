# #447 — S9: EmuTOS in reversible C — the closing state

**Executed and closed 2026-12-20.** The brief this file was written from has been carried out and
closed by the merge of branch `447-s9-the-metal`; the after-record is
`docs/handoffs/the-st-447-after-emutos-reversible.md`. Readings below were re-taken on the merged
tree `ceea8248` (inbound #452) with `design/` and `docs/` stashed; the branch's own commits touch
no line of `src/TheST.Machine`. The owner's licence word is recorded: **the reversible C of
EmuTOS stays under GPL v2** ("the reversible C version should stay under GPL v2"). The owner also
named the artefact for EmuTOS rather than the slice's metaphor — every identifier, projection and
witness is EmuTOS-named (`EmutosProject`, `debug-emutos`, `check-emutos-step`).

**Next ticket:** no briefed ticket is scheduled; **#461** (catalogue gaps and packed-Pea call
shapes) landed 2026-12-20 — see `docs/handoffs/the-st-461-after-catalogue-gaps-packed-pea.md`
(the closing brief's old `#461` residue is closed). `#441` (reversible assembly) stays a deferred
candidate; #450/#451 (sound) are machine-side and open.

## §1 — what the tree hands you

| mechanism | the tree now |
|---|---|
| **The ROM CFG at scale** | `analysis-cli cfg roms/emutos-1.4/etos256uk.img --base 0x00e00000 --entry 0x00e00000 --symbols etos256uk.sym`: 1 287 functions, 14 907 blocks, 20 732 edges, 0 jump tables; 177 948 code / 1 262 data / 82 934 unknown bytes. `unknownRanges` lists all 439 unknown runs with address and reason (the stub's `movec` at `0x00E00070` is "not a 68000 instruction"). The CFG discovers vector handlers from decoded `move.l #handler,vector` instructions (`0xE00074`, `0xE00088`, neither in the `.sym`). |
| **The ROM manifest and decompiler path** | `Manifest.Kind = "rom"` carries the whole image as TEXT (no header/DATA/symbols/relocations; `ImageStart = LoadBase`); the gate compares one `image` segment (262 144 bytes) and reports `rebuilt.romSha256`. `Decompiler.DecompileRom(image, loadBase, symbols, emitSugars)` seeds from the `.sym`'s `T` rows inside the image (RAM sysvars never seed/name), names recovered function entries and data pieces from symbols, skips non-C-identifier names, and places one function per recovered entry. `decompile <rom> --base <addr> --symbols <sym> [--src <src>]`; `init <dir> --rom <file> --base <addr> [--symbols] [--src]`. |
| **The verified project** | ROM sha256 `3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0` (262 144 B); plain and symbol-named `compile --verify` exit 0, `equal: true`, rebuilt sha256 equal (0.75 s; decompile 6.5 s); two decompiles byte-identical. Census after #461: 54 528 instructions (tier 1 25 690, tier 2 28 353, tier 3 485 = 90 OS-call statements/440 instructions — the three GEMDOS Super sites now sugars — + 45 idioms), 54 178 statements, 1 287 functions, 84 198 data bytes, 177 946 code bytes, 1 019 of 1 199 image symbols resolved, 82 934 unknown CFG bytes. |
| **The shipped artifact** | `roms/emutos-1.4/etos256uk-reversec/`: `project.json` 4 382 721 B (sha256 `2917bb8772ce0123fddd0a471e18eb57c8bf30362534273b8e1c2f2c9e93cf34`), `project.json.gz` 868 038 B (sha256 `4f363ae35f2b883b355e152b8f4838beaaaa5a80d4887ff35bcf1eeee8bfec63`) embedded in `TheST.Emulator` as `TheST.Emulator.emutos-1.4-reversec.json.gz`, `LICENSE.txt` (GPL-2, 17 987 B), `README.md` (the short doc), `verify`. `scripts/build-emutos-reversec.sh` regenerates it byte-identically and gates it (`compile --verify`). |
| **Stepping into EmuTOS** | Seam projection `debug-emutos [addr]` over `EmutosProject`: function name, entry, statement line in `src/statements.c`, address, statement text; `emutos: null` off-project or when the booted image's sha256 does not match; no host path. Address ↔ line is a bijection over 54 178 statements. The Host loads the embedded project and re-picks it with `boot-image` behind the image-hash guard. A boot-sector `trap #13` step lands on `_biostrap` `0x00E00BB2`. |
| **The witnesses** | `check-emutos-reversible` 18 `   ok ` (row in `scripts/validate.sh`, 36.0 s), `check-emutos-step` 18 `   ok ` (row in `scripts/validate.sh`, 41.6 s); `check-reversec` 84 → 102 `  ok  ` (sections 10–11; #456/#461); `check-layers` 16; `check-disasm` 50; `check-volume` 64 (60 before #456); `check-st-calls` 48 (45 before #461); `check-seam-debug` 39; `check-seam` 23; `check-boot-image` 21; `check-input-post` 38. `src/TheST.Machine` unchanged by this branch (only #452's inbound `SystemControlUnit.Phases.cs` differs against `ffaf43b3`). |

## §2 — the residue that is not this ticket's

- **#456 — landed 2026-12-20** (closed): `cfg`'s relocated-pointer seeds now read the same
  code/data gate as the decompiler (`ControlFlow.RelocatedPointerTargets`), so a data pointer is
  never a function; witness `check-volume` section 10 (`check-volume` 60 → 64 `  ok  `). The
  after-record is `docs/handoffs/the-st-456-after-cfg-pointer-gate.md`.
- **#461 — landed 2026-12-20** (closed): Cconos/Cprnos/Cauxos/Super rows, the `_selpack`/`_pack`
  packed-Pea BIOS/XBIOS sugars, and the EmuTOS artifact regenerated around the three Super
  sugars; witness `check-reversec` section 11 (94 → 102 `  ok  `), `check-st-calls` 45 → 48
  `  ok  `; after-record `docs/handoffs/the-st-461-after-catalogue-gaps-packed-pea.md`. GEMDOS
  0x16 / XBIOS 11 / XBIOS 255 have no contract in the vendored EmuTOS 1.4 and stay unrowed named
  refusals.
- **#441** — the reversible assembly project (a mnemonic front-end over the S4 compiler and gate),
  a deferred candidate; not scheduled.
- **The licence question is settled** — GPL v2 (owner's ruling, 2026-12-20); the artifact's
  `LICENSE.txt` and `README.md` carry it; nothing is held for a licence word.
