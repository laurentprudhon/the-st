# #636 — EmuTOS Line-A block: named from `bios/lineavars.S`, accumulated from the block base (closing state)

> **Executed and closed 2026-12-27 on host `7aecd6e9d21c`.** Branch `636-linea-vars`, worktree
> `/opt/data/the-st-wt/636-linea-vars`, base `68b71671`; commits `998bc8c4` (the generator, the
> table, the emitter, the regenerated artifact, README, csproj comment), `9b324ddc` (the check
> rows), `b461fe32` (the design, the guide, the schemas, the skill), `c0daa0af` (merge of
> `origin/main` `6ce45bf7`, the #571 brief, docs-only), then this docs commit. Numbers re-taken
> on `c0daa0af` (sources identical to `b461fe32` above it). Artifact `project.json`
> **3 967 055 B** sha256
> `0eb003f267f6df4515b66a6d921412ba0a0570e761c85ae7d6a479c0bb95616c`; `project.json.gz`
> **835 158 B** sha256
> `f74034e6b19a00e261dc8c22c62240a2e4bfdf5405bb5b558ea87a558f5c960d`; `compile --verify`
> `equal: true`; census 54 521 instructions / 54 171 statements / 1 283 functions, declarations
> **21 enums / 505 enumerators**. Record: `docs/handoffs/the-st-636-after-linea-vars.md`.
> Ticket closed; PR #643, merged on `main` as **`d4bb002f08ec6bd07cc6f35c1ecfa69456217dbd`**.

## Next ticket

**#634 — `PointerScale`'s Y is the 840 × 284 raster's: a picture line is 2.42 face rows (colour)
and 1.108 (mono), not 2 and 1** — its brief is already on `main`
(`docs/handoffs/the-st-634-pointer-scale.md`), a program, ticket open. Small alternative: the
open Reverse-C tickets without briefs (**#620**, **#616**, **#612**, **#597**, **#595**) or the
book chain — **#571** is blocked by **#565** (in flight, assigned), then **#572–#575**. The owner
picks. No successor brief is owed from this sitting: the frontier is already briefed.

## 1. what the tree hands you

| mechanism | where it lives now (on `c0daa0af`) | witness |
|---|---|---|
| the Line-A table from `lineavars.S` | `scripts/derive-emutos-source.py` `parse_lineavars()` → `EmutosSourceNames.LineAVars` (112 rows: address, name) and `enum LineAVar` in `VocabularyText`; labels attached to `.ds` rows, standalone labels attached to the next row or a size-0 marker, sizes accumulated from the base `_v_planes` (`0x20C6`, the `.sym`'s own B row) backwards and forwards, `#if EXTENDED_PALETTE` skipped; two fatal cross-checks (69 offset comments, 116 `.sym` B symbols over 112 addresses); the 5 two-label addresses left out so they keep their raw number | `check-machine-vocabulary` reads `lineavars.S` + `.sym` back: 117 labelled addresses / 122 labels → 112 names, 0 collisions, `TryLineAVar` refuses `0x20C6`/`0x20CA`/`0x1E6C`/`0x1D6E`/`0x1F7C` |
| the address spelling | `Decompiler.SysvarName` consults `TrySysvar` then `TryLineAVar` (generated); the same `TryRewriteSysvarAddresses` patterns (cast, `abs_l(…)`, `pea(…)`, `lea(…)`, `jsr`/`jmp`) and the same `Parser.ParseSingleStatement` + `LowerMatchesV2` proof; `ApplyConstants` registers the names at width 4 | `check-reversec` section 13, 6 rows; `d4 = *(u16*)abs_l(V_REZ_HZ)` lowers to `3839 0000 20BA`, the both-table statement's `V_BAS_AD` untouched and `abs_l(0x20A4)` → `abs_l(V_CUR_AD)` |
| the declarations | `LineAVar` appended after `TosSysvar`; the names are constants, never placed objects | `check-machine-vocabulary`: 21 enums / 505 enumerators; statements show `d4 = *(u16*)abs_l(V_REZ_HZ);`, `a1 = *(u32*)abs_l(INTIN);`, `a0 = *(u32*)abs_l(SEEDABORT);`, `move_l(*(u32*)abs_l(V_BAS_AD), *(u32*)abs_l(V_CUR_AD));` |
| the counts | 642 statements changed, 104 of the 112 names, 647 references (all `abs_l`); 73 references at the 4 used ambiguous addresses stay raw; census unmoved | `compile --verify` `equal: true`, `build-emutos-reversec.sh` twice `REBUILD-IDENTICAL` |
| the docs | design §"The Line-A block from the block base (#636)"; guide ch11 low memory + the enums paragraph, ch12 the two bullets; schemas 21/22 counts and the artifact size | `check-citations` 15 ok, 0 unresolved |

## 2. residue that is not this ticket's

- **The 4 ambiguous addresses** (`0x20C6` 34 refs, `0x20CA` 31, `0x1E6C` 6, `0x1D6E` 2 — 73
  statements) keep their raw number by the owner's #625 rule. The alternative (a marker/block
  label yields to the field label, naming all 108 used addresses) is one predicate in
  `parse_lineavars` (`prefer the non-marker label`), not a rewrite; asked in PR #643.
- **The 8 unique-label addresses no instruction touches** are rows of `LineAVar` (112 names, 104
  used): the 5 local labels the `.sym` cannot quote (`_m_planes` `0x1D72`, `_save_addr` `0x1F7E`,
  `_save_stat` `0x1F82`, `_save_area` `0x1F84`, `_TEXTBG` `0x2138`) and 3 `.globl` labels
  (`_sav_cur_x` `0x1F74`, `_sav_cur_y` `0x1F76`, `retsav` `0x1F78`). The enum is the source's
  vocabulary, not a usage list (`TosSysvar`: 82 names, 69 used).
- **The `#if EXTENDED_PALETTE` block** (`0x2140`–`0x272C`, `_req_col2`, `_COLBIT4`…`7`, `_ext_*`)
  is not in the 256 KB UK build and is skipped; a Videl/TT image would re-derive it — that is a
  new reading, not a residue of this ticket.
- The #623 (`sub_` heads), #624 (positional head parameters) and #625 (`0x400`) residues are
  untouched here.

## 3. reading list

- Issue **#636** (closed); `docs/handoffs/the-st-636-after-linea-vars.md` (this mechanism's
  record and traps); PR #643.
- `roms/emutos-1.4/src/bios/lineavars.S` (labels, `.ds` sizes, the offset comments, the base);
  `roms/emutos-1.4/etos256uk.sym` (B rows `0x1D3C`–`0x213C`: 112 addresses / 116 symbols).
- `scripts/derive-emutos-source.py` (`parse_lineavars`, `LineAVars`, `TryLineAVar`,
  `VocabularyText`, `ApplyConstants`); `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`;
  `Decompiler.V2.cs` (`TryRewriteSysvarAddresses`, `SysvarName`, `LowerMatchesV2`).
- `tools/validation-harness/CheckMachineVocabulary.cs` (the two #636 rows after the #625 rows),
  `CheckReverseC.cs` section 13 (the #636 row), `CheckEmutosReversible.cs` (the pins).
- `design/analysis-toolchain.md` §"The Line-A block from the block base (#636)"; guide
  `11-memory-map.md`, `12-open-questions.md`; schemas 21/22.
