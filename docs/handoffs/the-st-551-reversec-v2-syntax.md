# #551 — the reverse C v2 declaration and function syntax: types, structs, arrays, placement, parameters, locals

> **Executed and closed 2026-12-26** (host `7aecd6e9d21c`); the readings below were re-taken on
> `origin/main` `9ba46ff1`. Ticket **#551** (map #549), closed. The design is **ruled** and on
> `main`: `design/analysis-toolchain.md` **§5.5** (headings 5.5.1–5.5.14), revised after the
> owner's validation of 2026-12-26 and his additions; `design/reverse-c-notation.md` §7 points at
> it. No parser, lowerer, compiler or decompiler edit landed in this ticket (#552 is the compiler,
> #553 the emitter/rename/excerpt pass, #554 EmuTOS first, #555 the game projects, #556 the shared
> structures).

## Next ticket

**#552** — the reverse C compiler v2, with its own brief `docs/handoffs/the-st-552-reverse-c-compiler-v2.md`.
It was blocked by #550 (closed) and this ticket (closed); it implements §5.5 in
`src/TheST.Emulator/Analysis/ReverseC/`. The other frontier doors are #561, #563, #565, #569.

## 1. What the tree hands you (taken on `9ba46ff1`)

| mechanism | where | state |
|---|---|---|
| the ruled syntax | `design/analysis-toolchain.md` **§5.5** (line 658) — 5.5.1 types/typed literals/width rule, 5.5.2 enums, 5.5.3 placement and function-scoped register aliases, 5.5.4 `enter_frame`/`leave_frame`/`push`/`pop`, 5.5.5 comparisons/conditions/branches/named labels, 5.5.6 parameters (`out`/`inout` mandatory, `in` optional and omitted), 5.5.7 locals, 5.5.8 structs with typed pointer fields, 5.5.9 arrays `[count]` / `[until S]`, 5.5.10 blob split with views and residue, 5.5.11 comments (listing at end of line, above only for meaning), 5.5.12 inference and errors, 5.5.13 compatibility, 5.5.14 the owner's rulings | landed, ruled |
| the instruction table | `design/reverse-c-notation.md` (1 799 rows — 690 operator, 1 109 intrinsic; 77 families; 15 `OperandKind` modes) | unchanged by §5.5; §7 points at it |
| the compiler today | `src/TheST.Emulator/Analysis/ReverseC/{Parser,Model,Lowerer,Compiler,Decompiler,SugarRegistry,LoweringTable}.cs` | old notation only: no parameters, no register/stack placement, no aliases, no enums, no comparisons/conditions, labels `L_XXXXXXXX`; #552 implements §5.5 |
| the gates | `check-reversec` 102 ok, `check-lowering-table` 17 ok, `check-emutos-reversible` 18 ok, RD body `compile --verify` equal (226 120 image bytes) | green on `9ba46ff1` |

## 2. Residue not this ticket's

None in the design: every construct §5.5 decides is implemented by #552–#556, none started here.

## 3. The bar reproduced (branch off `9ba46ff1`, docs-only diff)

- `check-reversec` **102** ok, 0 FAIL; `check-lowering-table` **17** ok; `check-emutos-reversible`
  **18** ok; RD body `compile --verify` `equal: true` (226 120 image bytes).
- sources hash `37a5ef0d8a4423c69a23f4c6973932092feb199939284ad3c187a9dacd75617e` equal before and
  after the docs; `src/TheST.Machine` untouched.

## 4. Reading list

- Ticket #551 (the validation thread with the owner's additions and his eight answers), #550
  (equivalence table), #549 Notes (the map).
- `design/analysis-toolchain.md` §5.5 (line 658), `design/reverse-c-notation.md` §5 and §7.
- The successor brief: `docs/handoffs/the-st-552-reverse-c-compiler-v2.md`.
