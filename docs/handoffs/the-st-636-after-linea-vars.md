# #636 — after: the EmuTOS Line-A block takes its names from `bios/lineavars.S`

**Verdict: met.** The mechanism of #625 applied to the second table: `enum LineAVar` carries
**112** names of the `bios/lineavars.S` block — accumulated from the base `_v_planes` `0x20C6`
because the source fixes no address — **642 statements** spell **104** of them (**647**
references, all `abs_l(…)`), the **4** used addresses two labels share keep their raw number in
**73** statements, the census is unmoved and `compile --verify` stays `equal: true`.

Branch `636-linea-vars`, worktree `/opt/data/the-st-wt/636-linea-vars`, base `68b71671` (the merge
of the brief). Commits: `998bc8c4` (the generator, the table, the emitter, the regenerated
artifact, README, csproj comment), `9b324ddc` (the checks and the `validate.sh` comment),
`b461fe32` (the design, the guide, the schemas, the skill), `c0daa0af` (merge of `origin/main`
`6ce45bf7`, the #571 brief, docs-only), then this docs commit. `origin/main` moved once while
this session worked (docs-only; sources unchanged above `68b71671`). PR #643, merged on `main`
as **`d4bb002f08ec6bd07cc6f35c1ecfa69456217dbd`**.

## Commits

1. **`998bc8c4` — `reversec: the Line-A block takes its names from bios/lineavars.S, accumulated
   from the block base (#636)`**: `scripts/derive-emutos-source.py` (`parse_lineavars`, the
   112-row `EmutosSourceNames.LineAVars`, the `LineAVar` enum in `VocabularyText`,
   `ApplyConstants`, `TryLineAVar`), `Decompiler.V2.cs` (`SysvarName` consults `TryLineAVar`
   beside `TrySysvar`), the regenerated `EmutosSourceNames.cs` and artifact, README, csproj
   comment.
2. **`9b324ddc` — `checks(#636): the Line-A table against bios/lineavars.S and its spelling,
   graded`**: `CheckMachineVocabulary.cs` (+2 rows; row 2 moved to 21 enums / 505 enumerators),
   `CheckReverseC.cs` (section 13 +1 row), `CheckEmutosReversible.cs` (pins), `validate.sh`
   comment.
3. **`b461fe32` — `docs(#636): the Line-A block named in the design, the guide, the schemas and
   the skill`**: `design/analysis-toolchain.md` (#636 paragraph; the check-table rows; the
   artifact line), guide ch11/ch12, schemas 21/22, the repo skill copy.
4. **`c0daa0af` — merge of `origin/main` (`6ce45bf7`, the #571 figure-kit brief, docs-only)**.
5. **this record's docs commit** — this file and the closing brief.

## The ruling, as implemented

- **The table.** `parse_lineavars()` reads `roms/emutos-1.4/src/bios/lineavars.S` (357 lines,
  `#if EXTENDED_PALETTE` blocks skipped): a label is attached to its `.ds.b/.w/.l <n>` row
  (1/2/4 × n bytes), a label standing alone attaches to the next `.ds` row when that row has no
  label of its own (`_INQ_TAB`, `_DEV_TAB`) and is a size-0 marker/alias when the next row is
  labelled (`line_a_vars`, `_local_pb`, `_mouse_cdb`, `_mdata`, `_mouse_cursor_save`); unnamed
  `.ds` gaps occupy space. The base is the `.sym`'s own `_v_planes` B row (`0x20C6`, `line_a_vars`
  the same); the negative block accumulates backwards from it, the positive block forwards.
  Two fatal cross-checks: the source's **69** `// ±N` offset comments must meet the accumulated
  address, and the **116** B symbols of `etos256uk.sym` over the block's **112** addresses must be
  the file's label at the accumulated address. **117** labelled addresses / **122** labels; an
  address two labels share — **5** here: `0x1D6E` `_mouse_cdb`/`_m_pos_hx`, `0x1E6C`
  `_mdata`/`_GCURX`, `0x1F7C` `_mouse_cursor_save`/`_save_len`, `0x20C6` `line_a_vars`/`_v_planes`,
  `0x20CA` `_local_pb`/`_CONTRL` — is ambiguous and keeps its raw number in the statements (the
  owner's #625 ruling): **112 rows** in `EmutosSourceNames.LineAVars` and in `enum LineAVar`
  (constants, not placed objects — the compiler refuses a declaration outside TEXT+DATA),
  collision-free with the other six enums and the `HW_`/`VEC_` prefixes.
- **The spelling.** `Decompiler.SysvarName` asks `TrySysvar` then `TryLineAVar`, so the same
  `TryRewriteSysvarAddresses` patterns (a cast dereference, `abs_l(0x…)`, `pea(0x…)`, `lea(0x…,
  aN)`, `jsr`/`jmp`) and the same re-parse + `LowerMatchesV2` proof apply; all 720 references are
  `abs_l(0x…)`, which its first pattern already matches. `abs_l(NAME)` lowers to the 6-byte
  `3839 0000 20BA` form; a bare name would lower to abs.w and be refused. The one both-table
  statement (`move.l $0000044E,$000020A4`) spells `V_BAS_AD` and `V_CUR_AD` without moving either
  half.
- **The counts.** 642 statements changed (715 carry a `lineavars` annotation; 73 touching
  `0x20C6` 34 refs, `0x20CA` 31, `0x1E6C` 6, `0x1D6E` 2 keep raw), 104 of the 112 names, 647
  references; census 54 521 instructions / 54 171 statements / 1 283 functions, tiers
  25 594 / 28 442 / 485; declarations **21 enums / 505 enumerators**. Artifact `project.json`
  **3 967 055 B** sha256
  `0eb003f267f6df4515b66a6d921412ba0a0570e761c85ae7d6a479c0bb95616c`, `project.json.gz`
  **835 158 B** sha256
  `f74034e6b19a00e261dc8c22c62240a2e4bfdf5405bb5b558ea87a558f5c960d`.
- **The ruling question, open and recorded.** The brief asked the owner whether a block/marker
  label should yield to the field label at the 4 used ambiguous addresses (which would name all
  108). The default landed is #625's rule (raw stays); the alternative is one predicate in the
  generator (`prefer the non-marker label`), not a rewrite. Asked in PR #643.

## Witnesses, before and after

| witness | `origin/main` `68b71671` | branch `c0daa0af` |
|---|---|---|
| statements spelling a Line-A address | 0 | **642** (104 names, 647 references) |
| statements keeping a raw Line-A address | 715 (720 references) | 73 (73 references, the 4 ambiguous) |
| declarations | 20 enums / 393 enumerators | **21 enums / 505 enumerators** (`LineAVar` 112) |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `build-emutos-reversec.sh` twice | — | **REBUILD-IDENTICAL** (both files) |
| census | 54 521 / 54 171 / 1 283, tiers 25 594 / 28 442 / 485 | unmoved |
| artifact | 3 959 375 B / 832 464 B | 3 967 055 B / 835 158 B (above) |
| `check-reversec` | 154 ok | **155 ok** (section 13, 6 rows) |
| `check-machine-vocabulary` | 18 ok | **20 ok** (2 rows; row 2 21 enums / 505) |
| `check-emutos-reversible` | 18 ok | **18 ok** (pins moved) |
| `check-emutos-step` | 18 ok | 18 ok |
| `check-citations` | 15 ok | 15 ok (14 files, 0 unresolved) |
| `check-lowering-table`, `check-st-calls` | 17, 48 ok | 17, 48 ok |
| four Rick Dangerous `./verify` | — | `"equal":true` each |
| `scripts/check-layers.sh` | PASS | PASS |
| `git diff --stat 68b71671 -- src/TheST.Machine` | — | empty |

Tooling-only: `scripts/validate.sh` was **not** run end to end (`src/TheST.Machine` untouched);
the affected `check-*` rows, the two builds, `check-layers.sh` and the four Rick Dangerous
`./verify` are the bar.

**The sharpest proof** is the `.sym` cross-check in `parse_lineavars`: the build's own 116 B
symbols over 112 addresses must equal the accumulated address of their labels, and the source's
69 offset comments must meet it too — a size misread in the `.ds` walk shifts every later address
and the generator stops instead of shipping a wrong table; the `LowerMatchesV2` row in
`check-reversec` section 13 (`3839 0000 20BA`) then says the spelled statement is the
instruction's exact words.

## Found beside the ticket, and its disposition

- **`design/analysis-toolchain.md`'s artifact line** still read 3 959 375 B / 832 464 B (the
  #625 artifact's numbers, stale after #625's own pin move was recorded elsewhere) — **fixed in
  `b461fe32`** (now 3 967 055 B / 835 158 B).
- **Schema 22's artifact size** read 3 954 456 B / 829 195 B (stale since #624) — **fixed in
  `b461fe32`** together with the 7 enums / 21 enums / 505 enumerators counts and the
  "112 lineavars" line.
- **The #625 paragraph's "126 labels"** (`design/analysis-toolchain.md`) was the #625 filing-day
  regex artefact; the block measures **117 labelled addresses / 122 labels** — the sentence is
  replaced by the #636 paragraph in `b461fe32`.
- **The brief's "104 enumerators"** was the count of names the shipped project *uses*; a
  source-only table cannot know usage (#625's `TosSysvar`: 82 names, 69 used) and carries the
  whole block's single-label addresses, **112**; enumerators 393 → **505**, not 497. Recorded in
  PR #643 and here.

## Traps that were real

1. **A standalone label is not always a size-0 marker.** `_INQ_TAB:` and `_DEV_TAB:` stand alone
   on the line before an unnamed `.ds.w 45` — they own that data; the five markers (`line_a_vars`,
   `_local_pb`, `_mouse_cdb`, `_mdata`, `_mouse_cursor_save`) stand before a *labelled* `.ds` row
   and sit at its address with size 0. Treating every standalone label as a marker leaves the
   `.ds.w 45` blocks unlabelled and shifts the negative block's whole address map; the `.sym`
   cross-check is the one that catches it (the `.sym` is what refuses a shifted table).
2. **The table is the source's vocabulary, not a usage list.** The brief's 104 is the used-name
   count; 8 unique-label addresses are unreferenced (5 local labels the `.sym` cannot quote:
   `_m_planes`, `_save_addr`, `_save_stat`, `_save_area`, `_TEXTBG`; 3 `.globl` labels no
   instruction touches: `_sav_cur_x` 0x1F74, `_sav_cur_y` 0x1F76, `retsav` 0x1F78). They are rows
   of the enum, as `TosSysvar`'s 13 unused names are.
3. **`#if EXTENDED_PALETTE` appears three times** in `lineavars.S` (two `.globl` groups inside
   the negative block, the data block after `_SEEDABORT`): skip by a nesting `#if`/`#endif`
   counter, not by "everything after `_SEEDABORT`" — a naive size walk would include the 6 KB
   extended block and invent addresses nothing uses (trap 6 of the brief).
4. **The base is a reading, not a constant.** `0x20C6` comes from the `.sym`'s `_v_planes` B row
   (and `line_a_vars` is checked against it); hand-copying the number would hide a misread base
   behind a check that only compares the file against itself.
5. **`roms/` is tracked in this tree** — no `cp -a` from the shared clone (the brief's §0 note
   held: the worktree cut from `origin/main` carried the ROMs and the artifact).
