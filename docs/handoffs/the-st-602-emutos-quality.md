# #602 — EmuTOS reversible C quality, the machine's register/vector vocabulary, and the EmuTOS book (closed)

> **Closed 2026-12-26 on host `7aecd6e9d21c`**: the machine vocabulary, the audit, the regenerated
> EmuTOS project and the book landed in `the-st`; the record is
> `docs/handoffs/the-st-602-after-emutos-quality.md`. Base `cf2bf547`. Worktree
> `/opt/data/the-st-wt/602-emutos-quality`, branch `602-emutos-quality`. Landed as **`908386be`**
> (PR #605); the follow-up is **#604** (frameless parameter naming).

## What the ticket asked

Three linked asks on the EmuTOS work: (1) audit the shipped EmuTOS v2 project and make it use the
new notation where the tree can ground it; (2) turn the machine's hardware registers, interrupt
vectors and value sets into declarations reusable by any reversible-C program — even the
registers EmuTOS itself never touches; (3) write a book about EmuTOS, in the-st this time, in the
style of the Rick Dangerous guide: Part I the machine's silicon, Part II what the EmuTOS functions
do, cited against the project.

## 1. The quality audit (before #602 → after #602)

| feature | before (#554/#555 shipped v2) | what #602 did | grounded? |
|---|---|---|---|
| notation | v2 | v2 | yes |
| instructions / statements / functions (census) | 54 528 / 54 178 / 1 287 | 54 521 / 54 171 / 1 283 | yes: the four `T`-spelled data symbols no longer decode as bogus functions |
| hardware register operands in statements | 0 named, raw `0xFFFFxxxx` | 189 named (`HW_*`) | yes: every candidate verified by the compiler's lowering |
| vector-install slots in statements | 0 named, raw numbers | 41 named (`VEC_*`) | yes |
| declarations | 420 placed, all `u8` blobs, 0 struct, 0 enum | 420 placed + `struct FontHead` ×3, two `u16[258]` tables, `u8 _version[4]`, **14 enums / 272 enumerators** | yes: the fonts/tables/version matched on the image's own bytes; the enums generated from the S7 catalogue |
| shared records / value sets | none | `FontHead` (90-byte packed struct), 14 enum types | yes |
| stack management | 131 `enter_frame`, 128 `leave_frame`, 4 577 `push`, 260 `pop` | unchanged counts; audited: the 131/128 gap is `link` 131 vs `unlk` 128 in the raw mnemonics — three functions never return through `unlk` (`_biosmain` main loop, `_dopanic` halts, `_kbd_int`), not an emitter bug | audited |
| parameters (`out`/`inout`, named stack slots) | 1 function with params (`void`) | unchanged: **0 named parameters** | left, with reason (below) |
| names | 415 `sub_`/`run_` functions, 5 298 `L_` labels | unchanged | left, with reason |

**Left, with its reason.** v2's parameter/stack-slot inference (Decompiler.V2.cs `slotRead`, the
`link`-frame analysis) only names argument slots of a function that builds a frame with `LINK`.
EmuTOS 1.4 was compiled frameless: only 131 of 1 428 heads contain `link`, so the rest read their
arguments as `sp + k` and the emitter cannot tell a caller-pushed argument from a saved register
without stack-pointer tracking. Naming them is a new emitter feature (frameless stack tracking),
not a syntax pass; it is filed as #604. The trap entries are a special case: they
read the selector and arguments straight from the stack by design (chapter 7 of the book). The
unnamed functions and generated labels likewise wait for a reading pass, not a mechanical one.

## 2. The machine vocabulary

`MachineVocabulary.cs` (new) generates the notation's hardware block from the S7 catalogue and
`MachineObjects.Header()` appends it to every project's `declarations.c` (and `init`'s
`decl/machine.h`):

- `MachineRegister : u32` — every one of the 89 `HardwareRegisters` rows at its 68000 address
  (`0xFF000000 | low word`), plus the 16 palette words `HW_SHIFTER_PALETTE_0..15` and the 16
  blitter halftone words `HW_BLITTER_HALFTONE_0..15` (121 registers);
- `MachineVector : u16` — every one of the 52 `LowMemoryMap` vector rows at its slot (`VEC_*`);
- `MachinePsgRegister`, `MachineMfpSource`, `MachineMfpRegister` — the PSG's 16 register numbers,
  the 16 MFP interrupt sources, the 24 MFP register offsets;
- value sets: `MachineShifterMode`, `MachineVideoSync`, `MachineMfpTimer`, `MachineDmaRate`,
  `MachineAciaControl`, `MachineMfpGpip`, `MachineBlitterControl`, `MachineMfpVr`,
  `MachineTrapNumber`.

Every register row is declared whether or not EmuTOS touches it — the vocabulary is a name
reference for any program writing to the machine directly (the owner's clarification). The v2
emitter spells an abs.w operand that names a register as its enumerator, a `vector_install` slot
as its vector, and checks each candidate against the compiler's own lowering with
`MachineVocabulary.ApplyConstants(env)` bound as typed constants; a register the enum cannot
reproduce stays raw. `--notation old` is untouched.

## 3. The EmuTOS typed ROM data

`EmutosRomData.cs` (new) knows the four data objects EmuTOS's linker spells `T` (the whole ROM is
one text section): `struct FontHead _fnt_st_6x6` / `_fnt_st_8x8` / `_fnt_st_8x16`,
`u16 _off_6x6_table[258]` / `_off_8x8_table[258]`, `u8 _version[4]` (`"1.4\0"`), matched on
base/length/bytes (signature-checked so other ROMs are unaffected) and only under `Notation.V2`.
They no longer seed code, the bogus functions disappear, the data partition is clamped at the
object boundaries, and the typed views are declared and registered in the verification env.

## 4. The book

`roms/emutos-1.4/etos256uk-reversec/guide/` — README + 12 chapters: Part I the machine (memory map,
68000 and traps, clocks/bus/video, interrupts/timers, input/sound/storage), Part II the functions
(boot, the trap interface, BIOS/XBIOS, GEMDOS and the filesystem, VDI and AES, the memory map,
open questions). Excerpts are quoted verbatim from the project via `analysis-cli excerpt`; the 13
files carry 207 address tokens and 4 symbol mentions, 0 unresolved (`check-citations` clean, and
graded in `check-machine-vocabulary`).

## 5. Witnesses

- `check-machine-vocabulary` (new): 10 `ok` — every catalogue row, every vector, the PSG/MFP
  tables, the value sets, unique names, the header block, the shipped project's use, the guide.
- `check-emutos-reversible`: 18 `ok`; `check-emutos-step`: 18; `check-reversec`: 138;
  `check-lowering-table`: 17; `check-citations`: 15; `check-st-calls`: 48.
- Four Rick Dangerous projects `./verify`: `equal: true` (unchanged).
- `scripts/check-layers.sh`: PASS. `src/TheST.Machine` diff empty.
- Shipped artifact: `project.json` 3 932 114 B sha256 `427dc04d…`, `project.json.gz` 818 056 B
  sha256 `ada76bed…`, regenerated byte-identically by `scripts/build-emutos-reversec.sh`;
  `compile --verify` `equal: true`.
- `scripts/validate.sh` not run (analysis-only: no `src/TheST.Machine` change).
