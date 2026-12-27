# #602 — after: the EmuTOS reversible C quality, the machine vocabulary, and the book

**Verdict: met.** The machine's hardware names are now declarations of the notation itself — 14
enums, 272 enumerators generated from the S7 catalogue into `MachineObjects.Header()`, emitting
into every project's `declarations.c` and `init`'s `decl/machine.h`, every register row declared
whether or not EmuTOS touches it — the EmuTOS project is regenerated with 189 named hardware
operands and 41 named vector slots, the four `T`-spelled data symbols are typed views
(`struct FontHead`, two `u16[258]` tables, `_version`), and the EmuTOS book is shipped at
`roms/emutos-1.4/etos256uk-reversec/guide/` (13 files, 207 address tokens, 0 unresolved
citations). All gates are green: `check-machine-vocabulary` 10 ok (new), `check-emutos-reversible`
18, `check-emutos-step` 18, `check-reversec` 138, `check-lowering-table` 17, `check-citations` 15,
`check-st-calls` 48, the four Rick Dangerous projects `./verify` equal, `scripts/check-layers.sh`
PASS, `src/TheST.Machine` diff empty (analysis-only: `scripts/validate.sh` was not run).

Host `7aecd6e9d21c`, 2026-12-26. Base `cf2bf547` (#556's closing docs tip); worktree
`/opt/data/the-st-wt/602-emutos-quality`, branch `602-emutos-quality`. **Landed as `908386be`**
(PR #605, merged on `cf2bf547`); the branch commit is `51543b84`.

## What landed

**1. The machine vocabulary (`MachineVocabulary.cs`, new).** `MachineObjects.Header()` appends the
generated block; `check-machine-vocabulary` grades it against the catalogue:

| enum | enumerators | what it is |
|---|---:|---|
| `MachineRegister : u32` | 121 | the 89 `HardwareRegisters` rows at `0xFF000000 \| low word`, the 16 `HW_SHIFTER_PALETTE_n` and 16 `HW_BLITTER_HALFTONE_n` words |
| `MachineVector : u16` | 52 | every `LowMemoryMap` vector row at its slot (`VEC_*`) |
| `MachinePsgRegister` | 16 | the YM2149 register numbers (`PSG_R0_CHANNEL_A_TONE_PERIOD_FINE` …) |
| `MachineMfpSource` | 16 | the MFP 68901 interrupt sources |
| `MachineMfpRegister` | 24 | the MFP register offsets |
| `MachineShifterMode`, `MachineVideoSync`, `MachineMfpTimer`, `MachineDmaRate`, `MachineAciaControl`, `MachineMfpGpip`, `MachineBlitterControl`, `MachineMfpVr`, `MachineTrapNumber` | 51 | the documented value sets |

14 enum types, 272 unique enumerator names, no collisions. The catalogue is the vocabulary: every
register row is declared even if no decompiled program touches it, because the ask is a reference
of names for programs that write directly to the machine. The palette and halftone cell names win
the address index over their range rows (`BuildRegisterIndex` second pass), so an operand at
`$FF8240` spells `HW_SHIFTER_PALETTE_0`.

**2. The v2 emitter names the machine's operands.** `NameTable.HardwareNames` is set only for v2;
`Decompiler.AddrExpr` renders an abs.w operand whose address is a register as its enumerator;
`Decompiler.V2` `vector_install` sugar match renders the slot as `VEC_*`; each is checked through
the compiler's own lowering with `MachineVocabulary.ApplyConstants(env)` (a name is emitted only
when its value reproduces the instruction's words). 189 `HW_*` and 41 `VEC_*` operands in the
shipped statements; `--notation old` untouched (its census and round trip stay frozen; one
`check-reversec` expectation moved from `vector_install(0x70, …)` to
`vector_install(VEC_VBL_INTERRUPT_VECTOR, …)`).

**3. The EmuTOS quality audit, and what it changed.**

| feature | before #602 | after #602 | grounded |
|---|---|---|---|
| census: instructions / statements / functions | 54 528 / 54 178 / 1 287 | 54 521 / 54 171 / 1 283 | the four `T` data symbols stop decoding as functions |
| hardware operands in statements | 0 named (raw `0xFFFFxxxx`) | 189 named (`HW_*`) | verified by lowering |
| vector-install slots in statements | 0 named (raw) | 41 named (`VEC_*`) | verified by lowering |
| declarations | 420 placed `u8` blobs; 0 struct; 0 enum | + `struct FontHead` ×3 (`_fnt_st_6x6`/`8x8`/`8x16`), `u16 _off_6x6_table[258]`/`_off_8x8_table[258]`, `u8 _version[4]`; 14 enum types | image-signature matched (`EmutosRomData`) / catalogue |
| shared records | none | `FontHead` 90-byte packed struct | EmuTOS sources name the records; bytes verified |
| stack management | 131 `enter_frame`, 128 `leave_frame`, 4 577 `push`, 260 `pop` | unchanged; audited: raw `link` 131 = `unlk` 128 + 3 non-returning functions (`_biosmain` loop, `_dopanic` halts, `_kbd_int`) | yes |
| parameters (`out`/`inout`, stack slots) | 1 `void` | 0 named | **left** — v2 names argument slots only of `LINK`-framed functions; EmuTOS 1.4 is frameless (131 of 1 428 heads `link`), so arguments stay raw `sp + k`; follow-up **#604** |
| names | 415 `sub_`/`run_` functions, 5 298 `L_` labels | unchanged | **left** — a reading pass, not mechanical |

`EmutosRomData.cs` (new) keys the four data objects on the image base, length and the objects'
own bytes so other ROMs are unaffected, and applies only under `Notation.V2`; the data partition
is clamped at the object boundaries, the declaration lines carry the typed view and the comment,
and the verification env gains `StructSizes`/`Structs` entries.

**4. The book.** `roms/emutos-1.4/etos256uk-reversec/guide/`: `README.md` + 12 chapters —
Part I: 01 the machine and its memory, 02 the 68000 and its traps, 03 clocks/the bus/video,
04 interrupts and timers, 05 input/sound/storage; Part II: 06 boot, 07 the trap interface,
08 BIOS and XBIOS, 09 GEMDOS and the filesystem, 10 VDI, AES and the desktop, 11 the memory map,
12 open questions. Excerpts are verbatim from the project (obtained with `analysis-cli excerpt`,
including the listing comments); the guide is cited clean and graded in `check-machine-vocabulary`.

## Witness table

| witness | before | after |
|---|---|---|
| `check-machine-vocabulary` | — (new) | 10 ok |
| `check-emutos-reversible` | 18 ok | 18 ok (pins moved: artifact 3 932 114 B / 818 056 B, statements 54 171) |
| `check-emutos-step` | 18 ok | 18 ok |
| `check-reversec` | 137 ok | 138 ok (one v2 sugar expectation moved to the vector name) |
| `check-lowering-table` / `check-citations` / `check-st-calls` | 17 / 15 / 48 | 17 / 15 / 48 |
| four RD `./verify` (via the built CLI) | equal | equal |
| shipped artifact | 3 907 561 B / 811 222 B, sha `b9d35e1b…` / `72088e9e…` | 3 932 114 B sha `427dc04d…`, 818 056 B sha `ada76bed…`, regenerated byte-identically |
| `scripts/check-layers.sh` | PASS | PASS |
| `src/TheST.Machine` diff | — | empty |
| Debug / Release `dotnet build TheST.sln` | — | succeeded |

## Traps that were real

1. **A check's own fixture text is not the emitter's output.** The first `check-reversec` update
   replaced the expected emitted statements *and* the compiler sample's input literals (the same
   quoted line shape), so the sample failed with "vector_install needs a constant here". Only the
   emitted-text expectations moved; the compiler sample stays numeric.
2. **The palette range row shares its first cell with `HW_SHIFTER_PALETTE_0`.** A one-pass index
   kept the range row's name, so `$FF8240` would have spelled the range name; the index now takes
   the cell names in a second pass.
3. **The `131`/`128` frame count is a fact about the ROM, not a bug**: the raw mnemonics are 131
   `link`, 128 `unlk` — three functions never return through `unlk`.
4. **Generated enum names must match the compiler's identifier class**: the vectors' underlying
   type is `u16` (slot constants are words, and `vector_install` takes a 2-byte selector), the
   registers' `u32` (the sign-extended `$FFFFxxxx` value an abs.w operand produces).

## Left, and filed

- **#604** — v2 emitter: name parameters of frameless (`sp`-relative) functions (the audit's only
  ungrounded ask).
- Unnamed functions/labels and the 82 962 CFG-unknown bytes stay the reading passes' work
  (#557–#560 and successors); chapter 12 of the guide lists them as open questions.

## Next

#604 (frameless parameter naming) is the natural follow-up the audit found; #595 (register-alias
locals) and the naming passes (#557–#560) remain open as before. The EmuTOS guide's chapter 12
lists what a later sitting can extend (printer, serial, RTC, SCC, MIDI).
