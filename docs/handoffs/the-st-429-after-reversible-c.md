# #429 — after-record: the reversible C: the language, the decompiler, the compiler and the round-trip gate

Written 2026-12-20 on the owner's host (WSL), off `origin/main` at `e3e80ce4` (the merge of #428).
Branch `429-reversible-c`; code commit **`1f242176`**; this record and the two new tickets' docs are the
docs commit `e9c4a47c`; merged as **`11c6255a`** (PR #444). S4 of #425; S1 #426, S2 #427 and S3 #428 had landed.

## What landed

- **`1f242176` — #429 S4**, `TheST.Emulator.Analysis.ReverseC`:
  - `Model.cs` (the types `u8/u16/u32/s8/s16/s32/bool`, pointers, packed structs, the machine objects,
    the statement AST, the condition names), `Parser.cs` (own lexer/parser: structs, `const`/`#define`,
    placed declarations, functions, labels, operators, intrinsics, sugars; `struct Name {` vs
    `struct Name var @` disambiguated by lookahead), `LoweringTable.cs` (78 rows, one per
    `M68000.Family`, in the decoder's enum order: tier, sizes, operator forms, intrinsic spelling, sugar
    forms), `Lowerer.cs` (tier-1 operator statements, tier-2 intrinsics over S3's encoder, tier-3
    sugars; blocks and sugar bodies advance addresses; relocation candidates computed from the encoded
    word slots), `Decompiler.cs` (bytes -> C: contiguous decoded runs as placed functions `sub_XXXXXXXX`,
    recovered entries and branch targets as labels, data complement split at fixup longs as `u8` arrays
    and `u32` longs, the operator-first choice whose oracle is the lowering itself, the tier census,
    `RenderStatement` for one instruction), `Compiler.cs` (layout pass 1 with label placeholders, data
    serialization, pass 2 with the relocation stream derived from absolute references inside
    `[base+28, base+28+len)`, coverage/overlap checks, the rebuilt header + segments + symbols + stream),
    `Project.cs` (manifest with `original` hex, project JSON, the DRI relocation-stream encoder with the
    `1`-byte skip), `RoundTrip.cs` (`RoundTripReport`: four segments, per-function verdicts, first
    mismatch with address/line/function/statement/expected/actual).
  - CLI `decompile <prg> [--base <addr>]` (payload = the project document) and
    `compile --verify <project> [--out]` (the JSON document, or a directory holding `project.json`,
    `declarations.c`, `statements.c`); compile mismatch exits 1 with `ok:false`; errors `file:line: msg`.
  - **S3 gaps the sweep found, fixed in the same commit**: `Adda`/`Suba`/`Cmpa`/`Cmpm` had no reader
    case (fell to `dc.w`) and no encoder case — added; MOVEM's direction bit is **bit 10** (`0x0400`),
    not `0x0800` (the encoder always wrote regs->mem), and the pre-decrement destination stores its
    list **reversed** (bit 0 = A7): `Instruction.RegisterMask` now carries the logical mask, reversed at
    the encoder and normalized at the reader; Addq/Subq to `An` keeps the decoded size (word or long;
    the reader had forced `.l` and the encoder always wrote long); `Addx`/`Subx` accept the long size
    field the decoder answers (its predicate tests bit 8 and bits 5-4 only); the PC-relative base is the
    extension word's own address (`reader.NextWordAddress`). The decoder itself was not touched.
  - Witness: `tools/validation-harness/CheckReverseC.cs` (`check-reversec`, **40 `ok` rows**), dispatch
    case in `Program.cs`, `scripts/validate.sh` row after the #428 disasm row.

## The witness can fail

Mutating the check's own expectation (`Actual: "D042"` -> `"D043"` in the wrong-statement row) printed
**1 `FAIL`** and exited 1 (`check-reversec: the report names the statement ... expected D041, actual
D042`); restored, rebuilt, **PASS**. The check's mutation rows are themselves gate proofs: a wrong
statement (`d0w += d1w;` -> `d0w += d2w;`) is a **compilable** project whose round trip differs and is
reported at `0x00010028` line 11 as `D041` vs `D042`.

## Witnesses

| witness | reading on `e3e80ce4` (base) | on `1f242176` (clean tree) |
|---|---|---|
| `dotnet build TheST.sln -c Debug` | 0 warnings, 0 errors | **0 warnings, 0 errors** |
| `dotnet build TheST.sln -c Release` | 0 warnings, 0 errors | **0 warnings, 0 errors** |
| `check-reversec` | did not exist | **PASS, 40 `  ok  ` rows** |
| `check-disasm` | 50 `  ok  ` | **50 `  ok  `** (the MOVEM/Addq reader changes keep its sample green) |
| `check-volume` | 60 `  ok  ` | **60 `  ok  `** |
| `check-loader` | 120 `   ok ` | **120 `   ok `** |
| `check-debugger` | 36 `  ok  ` | **36 `  ok  `** |
| `check-machine-api` | 33 `  ok  ` | **33 `  ok  `** |
| `scripts/check-layers.sh` | 16 `   ok ` | **16 `   ok `** |
| sweep of the 65 536 first words | — | **45 815 decoded: 45 815 identical; 19 721 `Illegal` refused by name; reader-null 0, spelling-refused 0, different 0** |
| fixture PRG (literal, 462 bytes) | — | 376 TEXT + 20 DATA + 28 symbols + 10-byte stream (5 fixups `66,96,114,394,408`, the skip `[1, 26]`); 56 instructions in two placed bodies; tier 1 **26**, tier 2 **30**, tier 3 **0**, **36 families**; rebuilt PRG **byte-identical** (`rebuilt 462 bytes, fixture 462 bytes`) |
| mutation rows | — | statement `D041/D042` at `0x00010028` line 11; data `BEEF/BEEE` at `0x000101A7` line 35; type contradiction `statements.c:11`; unknown intrinsic `statements.c:11`; parse error `statements.c:11` |
| **`scripts/validate.sh`** | not run | **not run — the owner's word of 2026-12-20** ("you didn't modify the runtime code of the machine, so you don't need to run the full gate?") |
| **`scripts/cpu-shape-check.sh`** | not run | **not run — same ruling** |

**No runtime code of the machine moved** (the proof the ruling rests on):
`git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` = `git ls-tree -r origin/main -- src/TheST.Machine
| sha256sum` = `1f34998f736ef1ed39e9b593fcff96f9dacd68546e5981d550c087db73b7a7f1`;
`git diff --stat origin/main HEAD -- src/TheST.Machine` empty; `git diff origin/main HEAD --
src/TheST.Emulator ':!src/TheST.Emulator/Analysis'` **0 lines** (the boot path is untouched; only
`Analysis/` and the harness dispatch changed). The full gate's boot/fold/G8 rows grade a tree that
cannot have moved, so they are skipped by the owner's ruling; the checks that use the changed
reader/encoder (`check-disasm`, `check-volume`, `check-reversec`) were run and are green.

## Questions settled (the issue's four)

The owner's answers of 2026-12-20: **"1. yes; full sweep. 2. no sugars. 3. yes, byte arrays. 4. ok with
your lean."**

1. **Totality over the 65 536 first words** — `check-reversec` sweeps every first word: decoded →
   `Decompiler.RenderStatement` → parse → `Lowerer.LowerStatementText` → compare words; `Illegal`
   (19 721 words) refused by name. It found 6 real S3 defects (above) and now prints identical 45 815 /
   45 815.
2. **No sugars from the decompiler** — one statement per instruction, tier 1 when its lowering is the
   exact bytes, else tier 2; tier-3 sugars (`if`/`else`, `while`, `do`, `for`, `goto`, all with
   word-form branches, 4 bytes each) live in the compiler for the agent and are witnessed by their own
   row (24 + 32 bytes of fixed patterns).
3. **Data as byte arrays** — every non-code byte is emitted as `u8 d_XXXXXXXX[N] @ addr = { ... };`,
   split at fixup longs which become `u32`; the rename/retype row replaces the DATA payload with a
   packed `struct Payload { u16 magic; u16 tag; u32 next; u8 raw[8]; u32 tail; }` whose pointer field is
   the `read_loop` symbol and recompiles to the identical bytes.
4. **§5.2 operator tier** — typed moves (register/memory/immediate incl. the moveq rule and movea),
   `+= -= &= |= ^=`, `<<= >>=` (unsigned aliases → lsl/lsr; a signed memory cast → asr/asl),
   `++`/`--`, typed memory lvalues `(An)`, `d16(An)` (zero rendered `a0 + 0`), `(An)+`, `-(An)`,
   indexed `a0 + d1l`, absolute (with `abs_l(...)` when the long form must be pinned). The fixture
   census: 26 tier 1 / 30 tier 2.

## Findings beside the ticket

- **The sweep was the instrument the ticket needed**: it was written first, in five seconds a run, and
  every reader/encoder disagreement it reported was a real S3 defect (Adda/Suba/Cmpa/Cmpm, MOVEM's
  direction bit, MOVEM's reversed pre-decrement list, Addq/Subq-An size, Addx/Subx long, the PC-relative
  base). All in `1f242176`; no new ticket needed for them.
- **The listing's MOVEM text changed** (`movem.l d0/d1,-(sp)` ascending logical registers) as a
  consequence of keeping the logical mask on the `Instruction`; `check-disasm` has no MOVEM row and
  stays 50.
- **Tickets filed at the owner's ask of 2026-12-20** (and the map updated: #425 body, design doc §2/§10/§11):
  - **#441** — *candidate, deferred*: the reversible assembly project (a mnemonic front-end over S4's
    compiler and gate). Not a slice until the owner schedules it.
  - **#442** — **S7**: The TOS standard library, part 1 — the call catalogue (GEMDOS/BIOS/XBIOS/AES/VDI
    calls with register semantics, conventions and the vector/interrupt table) as data in `Annotations`.
  - **#443** — **S8**: The TOS standard library, part 2 — tier-3 OS-call sugars in the reversible C
    (one fixed lowering per call; blocked by #442 and #429).
- No machine path moved; no bless is owed (the folds were not re-measured under the owner's ruling; the
  machine tree hash proves the sources are byte-identical to `e3e80ce4`).

## Traps that were real

1. **MOVEM's bit 10 and the reversed pre-decrement list.** The direction bit is `0x0400` and the
   pre-decrement destination stores its mask reversed (bit 0 = A7); keep the logical mask on
   `Instruction.RegisterMask` and reverse only in the encoder.
2. **Addq/Subq to `An` keeps the decoded size.** The decoder answers both word (`01`) and long (`10`)
   fields for `An`; the reader's `.l` override and the encoder's `mode == 1 ? 2 : size` were a
   round-trip mismatch on every `ADDQ.W #n,An`.
3. **The decoder's family table, not the manual, is the truth for odd encodings**: byte
   memory-destination `Add/Sub/And/Or` and the long size field on `Addx/Subx` decode as those families;
   the lowering must follow the decoder or the sweep refuses them.
4. **The PC-relative base is the extension word's own address**, not `instruction.Address + 2`
   (`CMPI #imm,(d16,pc)`, `BTST #n,(d16,pc)`, `MOVEM` mask word ahead).
5. **A zero displacement is still the displacement mode**: render `a0 + 0`, never `a0` (that is
   `(An)`). Same class: `x++` on a memory lvalue needs parentheses `(...)++` so the parser attaches the
   postfix to the deref, not to the register inside.
6. **Data initializers may name labels**: labels are only bound by layout pass 1, so data
   serialization runs after pass 1 (before pass 1 a label is an unknown symbol).
7. **`struct Name {` is a definition, `struct Name var @ …` a placed declaration**: decide with
   lookahead, or the parser eats the variable declaration as a struct definition.
8. **Sugar bodies arrive as `RBlock`**: the lowerer must lower them statement by statement with the
   address advancing; a `for` header's init/step have no trailing semicolon.

## The bar as it now stands

- Debug and Release builds: **0 warnings, 0 errors**.
- `check-reversec` **PASS, 40 `ok`**; existing rows unchanged: disasm 50, volume 60, loader 120,
  debugger 36, machine-api 33, layers 16.
- The sweep: 45 815 identical / 45 815, 19 721 `Illegal` refused.
- The full `validate.sh` / `cpu-shape-check.sh` were not run: the owner's word (no runtime code of the
  machine moved; machine-tree hash identical on HEAD and `e3e80ce4`).

## Next

**S5 #430 — Assets and inputs** (the successor brief is `docs/handoffs/the-st-430-assets-and-inputs.md`,
written here; no sibling had filed one at landing time). **S6 #431** follows S5. **#442 (S7)** is
unblocked and parallel; **#443 (S8)** waits on #442. **#441** is deferred by the owner.
