# #552 — the reverse C compiler v2: typed declarations, stack and register placement, function parameters, operator spellings

> **Executed and closed 2026-12-26** (host `7aecd6e9d21c`), merged `40159221`
> (`fb490b4e` feature commit, `85e71a94` merge of `origin/main` `d7b1246f`). The readings below
> were re-taken on `40159221` in a throwaway worktree. Ticket **#552** (map #549), closed;
> #550 and #551 closed. The design is **ruled**: `design/analysis-toolchain.md` **§5.5**
> (5.5.1–5.5.14).

## Next ticket

**#553** — the emitter, rename/retype and excerpt pass on the v2 notation, with its brief
`docs/handoffs/the-st-553-reverse-c-emitter-rename-excerpt.md`. #552's compiler now accepts
every §5.5 construct and spelling that #553 emits. Then **#554** EmuTOS first (blocked by
#552 and #553), **#555** the Rick Dangerous projects, **#556** the shared structures and
tables. The other frontier doors are #561, #563, #565, #569.

## 1. What the tree hands you (taken on `40159221`)

| mechanism | where | state |
|---|---|---|
| the ruled syntax | `design/analysis-toolchain.md` §5.5 (5.5.1–5.5.14) | landed, ruled; unchanged by this ticket |
| the v2 compiler | `src/TheST.Emulator/Analysis/ReverseC/{Parser,Model,Lowerer,Compiler}.cs` | accepts types/typed literals and the width rule, enums, placement (memory/registers/stack/frames), function-scoped register aliases, parameters (`out`/`inout`/`in`, result, `uses`, `TBD`), locals in the statement stream, packed structs and typed pointer fields (`p->f`, `s.f`), arrays `[count]`/`[until S]`, views and spelled initialisers, split coverage/residue, comparisons/conditions/branches/labels, `enter_frame`/`leave_frame`/`push`/`pop`, `dbranch`, `scc`, ccr flag ops, signed memory shifts; old notation stays accepted side by side (§5.5.13) |
| the instruction table | `design/reverse-c-notation.md` — 1 799 rows (690 operator, 1 109 intrinsic); `EquivalenceTable`, `check-lowering-table` 17 ok, generator `scripts/derive-reverse-c-notation.sh` | unchanged; the v2 word forms (movea/ada/addq) are inferred from declared widths, so the shipped table rows keep their tiers |
| the emitter | `Decompiler.cs` | still old notation (`void name(void)`, `L_` labels, `d_` blobs, tier-1/2/3 spellings); #553 switches it to v2 and keeps an old-notation path for the shipped EmuTOS artifact until #554 |
| rename/retype and excerpt | `SessionStore.cs` / `Kit.cs` (`session` store, `--lint`), `GuideCitations.Excerpt`; skills `naming-with-evidence.md`, `process.md` | store names hex addresses for functions/whole blobs only; rename pass is manual; `excerpt` copies verbatim and the head pattern accepts parameters and `uses(...)` (#552 widened `FunctionPattern`/`BlockHeadPattern` and the citation fixture) |
| the shipped projects | `roms/emutos-1.4/etos256uk-reversec/` (4 382 721 B, sha256 `2917bb87…`; gzip 868 038 B, `4f363ae3…`), `/opt/data/the-st-software/revivals/rick-dangerous/project/body` (132 functions, 226 120 bytes) | old notation, unchanged; the shipped projects compile to the same bytes |
| gates | `check-reversec` 116 ok (102 old rows + 14 v2 rows), `check-lowering-table` 17 ok, `check-citations` 15 ok, `check-emutos-reversible` 18 ok; sweep `45815 identical / 19721 illegal refused`; RD body `compile --verify` `equal: true` 226 120 bytes | green on `40159221` |

## 2. Residue not this ticket's

- The emitter, rename/retype pass and excerpt on v2 — **#553** (its brief is above).
- EmuTOS migrated first — **#554**. The Rick Dangerous projects — **#555**. The shared
  structures and tables (Entity, SubScreen, Exit, LevelDef, anim lists, spawn records) —
  **#556**.
- The post-contraction shrink (old spellings accepted until both projects are migrated, then
  §5.5.13's "one spelling, one lowering") belongs to #554/#555's wake, not to this ticket.

## 3. The bar reproduced (throwaway worktree off `40159221`)

- `check-reversec` **116** ok, 0 FAIL (sweep `opcodes 65536: swept 45815, identical 45815,
  illegal refused 19721, reader-null 0, spelling-refused 0, different words 0`);
  `check-lowering-table` **17** ok; `check-citations` **15** ok; `check-emutos-reversible`
  **18** ok; RD body `compile --verify` `equal: true` (226 120 image bytes).
- `src/TheST.Machine` untouched by this ticket: `git diff --stat fb490b4e^ fb490b4e --
  src/TheST.Machine` empty, and `git diff --stat 85e71a94 40159221` empty (the merge of
  `origin/main` `d7b1246f` brought #583/#584/#585's machine work above the ticket's base; those
  files are not this ticket's).

## 4. Reading list

- Ticket #552, the map #549 Notes; closed #550 (`design/reverse-c-notation.md`) and #551
  (`design/analysis-toolchain.md` §5.5, §5.5.14 the rulings).
- The successor brief: `docs/handoffs/the-st-553-reverse-c-emitter-rename-excerpt.md`.
- `src/TheST.Emulator/Analysis/ReverseC/{Parser,Model,Lowerer,Compiler,Decompiler}.cs`;
  `tools/validation-harness/{CheckReverseC,CheckLoweringTable,CheckCitations}.cs`.
