# #620 — closing state: a field or element plus a constant displacement is an address term

> **Executed and closed 2026-12-27** on `the-st` `origin/main` **`2c329aba`** (the merge of PR **#656**,
> commit `c013eea5`; parents `1513fe77` + `c013eea5`). The `the-st-software` half is PR **#34**, merged
> as **`1371f3ce`** (commit `f3e63eb`). Every count below was re-taken on `2c329aba` (sources identical
> to `c013eea5`), host `7aecd6e9d21c`. This file was the brief for #620 and is now the closing state;
> the record is `the-st-620-after-field-plus-constant.md`. **#620 is done.**

**In one paragraph.** `Lowerer.ResolveAddress`'s sum loop accepts a struct field, arrow field or array
element as an address term beside a constant displacement: the term resolves through the same
`ResolveFieldOperand`/`ResolveIndexedOperand` the bare form uses and the constant folds into the
operand through `AddOffset`. So `*(u8*)(entity_array[1].y + 1)` lowers to the flat form's own words
(`1839 0003 C341` read for d4, `13C4 0003 C341` write; `1039`/`13C0` for d0b), `p->b + 1` to
`3(a0)` (`1028 0003`/`1140 0003`), `bytes[1] + 1` to `abs.l`, and `things[1].c - 1` to the same byte
as `things[1].b + 1`. The six body sites in `the-st-software` spell the field and `./verify` is
`equal: true`. No emitter change; the EmuTOS artifact is unmoved and `src/TheST.Machine` untouched.

## Next ticket

**#612 — three spellings that name a declared object in a value or address position.** Its brief is
`the-st-612-data-symbol-operand.md` (written by this sitting). Re-proved on `2c329aba` against the
body project (`the-st-software` `1371f3ce`):

- `map_tiles_ptr = tiles_level_a;` (and `(u32)tiles_level_a`) → `statements.c:1528: array
  'tiles_level_a' needs an index`; the four literal stores stand at statements.c 1528, 1529, 1532,
  1533 (`0x0000EC0A`, `0x0003BB0A`, `0x00010C0A`, `0x0003BC0A`);
- `sr = a1 >= entity_array[9].type;` → compiles and lowers **wrong words**: `expected B3FC 0003 C59A,
  actual B2F9 0003 C59A` (memory compare instead of `cmpa.l #imm`); `sr = a1 >= entity_array[9];` →
  `element type 'struct Entity' is 76 bytes — not a byte, word or long`; the literal spellings stand at
  lines 1290, 1299, 1345, 5026;
- `lea(screen_row + 0x500, screen_row);` → `statements.c:1821: lea needs an address register (a0..a6
  or sp)`; `screen_row` is the bound pointer `u8* screen_row @ a1` of `draw_tilemap`, the statement
  stands as `lea(a1 + 0x0500, a1);` at 1821 (0x3B9B0) and 2922 (0x3D304).

The parallel alternatives are unchanged: the guide track in `the-st-software` — **#566** (interactive
maps, follows #574), then #567, #568, #570, #562, #576, #577 — and **#475** (this repo's `book/`, 5
stale bus sentences, docs-only). **#597** needs the owner's ruling on the typed-literal suffix (its
witness no longer reproduces: all four `the-st-software` projects verify `equal: true`). **#595**
(emitter register-alias locals) and **#616** (a second label in one function cannot carry a store
row) are open without briefs.

## 1. what the tree hands you (re-taken on `2c329aba` / `the-st-software` `1371f3ce`)

| bullet | the tree today |
|---|---|
| the grammar | `Lowerer.ResolveAddress`'s sum loop accepts `RMember`/`RArrow`/`RIndex` terms; resolves them through `ResolveFieldOperand` / `ResolveIndexedOperand` and folds the rest of the sum's constant via `AddOffset`: `abs.l` for a placed struct array, `d16(An)` for a pointer in an address register, `d8(An,Xn)` for an indexed element; negative displacement is the same arithmetic; the constant is a byte offset whatever the literal's width suffix |
| the named refusals | a second field/element term or a minus sign on it → `an address expression takes one field or element term, with a plus sign`; a base register, index or `pc` beside it → `a field or element address term takes only a constant displacement (no base register, index or pc)`; register modes keep `the displacement N is outside -32768..32767` / `the indexed displacement N is outside -128..127`; a field on a non-struct value → `a field access needs a struct, found 'u16'`; `struct Empty { }` → parse refusal `struct 'Empty' has no fields` |
| the six sites | `the-st-software/revivals/rick-dangerous/project/body/src/statements.c` lines 3296, 3299, 3336, 3339, 3346, 3349 all spell `*(u8*)(entity_array[1].y + 1)`; `./verify` `equal: true` (0x3C2EE + 0x4C + 6 + 1 = 0x3C341) |
| the witness | `check-reversec` 156 `ok` (was 155): section 12's `fieldOffsetReport` fixture — abs.l read/write over `things[1].b + 1` and `things[1].c - 1`, `p->b + 1` as `1028 0003` / `1140 0003`, `bytes[1] + 1` as abs.l; six refusal rows. Red: reverting `Lowerer.cs` gives 154 `ok` and the row FAILs with `unsupported term in an address expression` |
| the rest of the bar | `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; Debug and Release 0 errors; EmuTOS artifact unmoved (`project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`); `src/TheST.Machine` untouched; `scripts/validate.sh` not run end to end (tooling-only) |
| `the-st-software` body | manifest `kind: rom`, `loadBase` 0x0000CB04 (51 972), `original.image` only — no relocation slots, so a symbol's address as an immediate stores absolute; `Entity` 76-byte stride, `entity_array[until 0xFFFFw] @ 0x0003C2EE` (`entity_array[9]` = 0x3C59A, `[12]` = 0x3C67E) |

**What #620 settles for the next sittings.** The field/element resolvers already fold a placed object's
address plus its field/element offset and a constant — #612's immediate spellings should reuse them
(a symbol's address as a value is the same resolution without memory access), not write a second
offset arithmetic. A new address spelling is proved through `LowerMatchesV2`/`RoundTrip.Verify`'s exact
words, never an emitter-only switch, and the displacement is always bytes.

## 2. residue (not #620's)

- **#612** — a data symbol as an operand value (pointer store value, `cmpa` bound, `lea` destination);
  the brief is `the-st-612-data-symbol-operand.md`.
- **#595** — the v2 emitter does not emit register-alias locals (`@ dN`) for single-width registers.
- **#616** — a second label in one function cannot carry a store row (place key `address|location|scope`).
- **#597** — a hex literal ending in a lowercase `b` is read as a typed byte literal; its witness no
  longer reproduces (all four `the-st-software` projects verify `equal: true`); the suffix spelling is
  the owner's ruling.
- **#475** — this repo's `book/`: 5 stale bus sentences (docs-only).
- The guide track in `the-st-software`: **#566**, #567, #568, #570, #562, #576, #577.
- The residue #622 item 5 named and no source names: the generated `.rsc` blocks, the unreached code,
  the 196 unmatched printable runs, and the 1 751 in-image longwords in unknown ranges.

## 3. reading list

- Ticket **#620** and PR **#656**; `the-st-620-after-field-plus-constant.md` (the record).
- Ticket **#612** (its body carries the measurement; re-taken in the next brief).
- `src/TheST.Emulator/Analysis/ReverseC/Lowerer.cs`: `ResolveAddress` (the sum loop at 2122),
  `ResolveFieldOperand`, `ResolveIndexedOperand`, `AddOffset`, `ResolveOperand`, `TryEvalValue`,
  `AddressRegisterArgument` (3902).
- `tools/validation-harness/CheckReverseC.cs` section 12 (the v2 fixtures and the refusal list).
- `the-st-software/revivals/rick-dangerous/project/body`: `decl/declarations.c` (lines 226–227, 423–424,
  432–433, 439), `src/statements.c` (1283–1299, 1345, 1528–1533, 1798–1821, 2922, 5026).
