# #625 — after: the TOS low-memory sysvars take their names from `tosvars.ld`

**Verdict: met.** The owner's ruling of 2026-12-27 — option (a), named constants derived from
`roms/emutos-1.4/src/tosvars.ld`, spelled in the statements, kept only where the compiler's own
lowering reproduces the instruction's exact words, no image byte added — is in the tree. `enum
TosSysvar` carries **82** names (the `tosvars.ld` symbol without its leading underscore and
upper-cased; `0x400` has two symbols and keeps its raw number), **267 statements** spell them
(**69** names, **268** references: 207 `abs_l(…)`, 59 casts, 2 `pea(…)`), the census is unmoved and
`compile --verify` stays `equal: true`. The Line-A block (`bios/lineavars.S`, 715 statements) is
**not** this ticket's by the brief's §4 step 4 and is filed as **#636**.

Branch `625-lowmem-sysvars`, worktree `/opt/data/the-st-wt/625-lowmem-sysvars`, base `d83ae00b`.
`origin/main` moved twice while this session worked: `#623` (the fifth pass) landed at
`a956edd1`'s ancestor and `#624` (byte views, `sr.<bit>`) at `a956edd1`; both were merged into the
branch and the generator, table and artifact regenerated on the merged trees. The pinned numbers
below are taken on the last code commit, `23875aa4`; the docs-only merge `b499ae62` above it moves
no source (see the header of the closing brief). Merged on `main` as
**`de42e444a66bac04da2ce5eabca1d6ac8e444d24`** (PR #637); the merged tip's `src tools tests '*.sln'`
tree hash is `f90a1d4d…`, the graded `23875aa4`'s.

## Commits

1. **`00bb282c` — `reversec: the TOS low-memory sysvars take their names from tosvars.ld (#625)`**:
   `scripts/derive-emutos-source.py` (`parse_tosvars`, the 82-row `EmutosSourceNames.Sysvars`
   table, the `TosSysvar` enum in `VocabularyText`, `ApplyConstants`, `TrySysvar`),
   `Decompiler.V2.cs` (`TryRewriteSysvarAddresses` called from `TryRewriteLiterals`), the
   regenerated `EmutosSourceNames.cs` and artifact, README and csproj comment.
2. **`c9222968` — `checks(#625): the sysvar table against tosvars.ld and the address spelling,
   graded`**: `CheckMachineVocabulary.cs` (two rows; row 2 moved to 6 EmuTOS enums / 393
   enumerators), `CheckReverseC.cs` (section 13, five rows), `CheckEmutosReversible.cs` (pins),
   `validate.sh` comment.
3. **`7a8de249` — `docs(#625): the low-memory sysvars named in the design, the guide and the
   skill`**: `design/analysis-toolchain.md`, guide ch02/04/06/07/08/11/12 (the 13 quoted statements
   re-taken), schemas 21/22, the repo skill copy.
4. **`867dc94a` — merge of `origin/main` (`#623` fifth pass)** — the generator/table/artifact
   conflicts resolved by regenerating on the merged generator; pins re-taken.
5. **`23875aa4` — merge of `origin/main` (`#624` byte views and `sr.<bit>`)** — same regeneration;
   `CheckEmutosReversible` pins, README/design/guide numbers, schema 21's named-slot count moved
   with the merge.
6. **this record's docs commit** — this file, the closing brief, and the counts it re-takes.

## The ruling, as implemented

- **The table.** `parse_tosvars()` strips comments from `tosvars.ld`, reads `name = 0x…;`
  (84 symbols over 83 addresses; the `= _memvalid;` aliases do not match), names each address by
  the symbol stripped of `_` and upper-cased, and **drops an address two symbols share**
  (`0x400` = `sysvars_start` + `_etv_timer`: the owner's ruling is that an ambiguous address keeps
  its raw number). Names are refused if they collide with the other EmuTOS enums or the `HW_`/`VEC_`
  prefixes. 82 rows in `EmutosSourceNames.Sysvars` and in the `TosSysvar` enum — constants, not
  objects: the compiler refuses a placed declaration outside TEXT+DATA (`declaration '_x' at
  0x00000426 is outside TEXT+DATA (0x00E00000..0x00E40000)`), measured before the design.
- **The spelling.** `Decompiler.TryRewriteSysvarAddresses` rewrites a hex address **only in the
  address positions the notation has**: a cast dereference (`*(u32*)0x042A` → `*(u32*)RESVECTOR`),
  `abs_l(0x…)`, `pea(0x…)`, `lea(0x…, aN)`, `jsr(0x…)`/`jmp(0x…)`. A hex number equal to a sysvar
  address in a value position — a movem mask `0x040C`, a comparison constant `0x0466` — is left a
  number. The candidate is re-parsed with `Parser.ParseSingleStatement` and kept only when
  `LowerMatchesV2` with `ApplyConstants` reproduces the instruction's exact words; only the
  EmuTOS ROM reaches this path (`romData`).
- **The counts.** 267 statements changed (272 statements carry a `tosvars.ld` annotation; the 5
  that touch `0x0400` keep their raw number), 69 of the 82 names, 268 references; census 54 521
  instructions / 54 171 statements / 1 283 functions, tiers 25 594 / 28 442 / 485; declarations
  20 enums / 393 enumerators. Artifact `project.json` **3 959 375 B** sha256
  `3b6e7943d2390757e6fee1def8fafe47270cee868cb2a26158570a90fc17bf7b`, `project.json.gz`
  **832 464 B** sha256
  `a8c3b35ea7c9c2f27b04953b3e2be99816075dc9609d44cb5a644911bfa14353`.

## Witnesses, before and after

| witness | `origin/main` `a956edd1` (after #624) | branch `23875aa4` |
|---|---|---|
| statements spelling a sysvar address | 0 | 267 (69 names, 268 refs) |
| declarations | 19 enums / 311 enumerators | **20 enums / 393 enumerators** (`TosSysvar` 82) |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `build-emutos-reversec.sh` twice | — | **REBUILD-IDENTICAL** (both files) |
| census | 54 521 / 54 171 / 1 283, tiers 25 594 / 28 442 / 485 | unmoved |
| artifact | 3 954 524 B / 830 272 B | 3 959 375 B / 832 464 B (above) |
| `check-reversec` | 149 ok | **154 ok** (section 13, 5 rows) |
| `check-machine-vocabulary` | 16 ok | **18 ok** (2 rows; row 2 6 enums / 393) |
| `check-emutos-reversible` | 18 ok | **18 ok** (pins moved) |
| `check-emutos-step` | 18 ok | 18 ok |
| `check-citations` | 15 ok | 15 ok (14 files, 221 address tokens, 28 mentions, 0 unresolved) |
| `check-lowering-table`, `check-st-calls` | 17, 48 ok | 17, 48 ok |
| four Rick Dangerous `./verify` | — | `"equal":true` each (`the-st-software` `a065ae4`) |
| `scripts/check-layers.sh` | PASS | PASS |
| `git diff --stat origin/main -- src/TheST.Machine` | — | empty |

Tooling-only: `scripts/validate.sh` was **not** run end to end (`src/TheST.Machine` untouched);
the affected `check-*` rows, the two builds, `check-layers.sh` and the four Rick Dangerous
`./verify` are the bar.

**The sharpest proof** is the width-refusal row (check-reversec section 13): a bare
`d4 = *(u32*)DSKBUFP;` lowers to the 4-byte abs.w `2838 04C6` while the original instruction is
the 6-byte abs.l `2839 000004C6`, so the word comparison rejects the wrong spelling through the
compiler's own lowering — `abs_l(DSKBUFP)` is the form that reproduces the words. The table and
statement rows alone could pass on a substitution; this row is what says the proof does the work.

## Found beside the ticket, and its disposition

- **Guide ch11's table put `_memvalid` at `$400`** — it is `$420` (`$400` is `_etv_timer`, and the
  table is about `tosvars.ld`). Fixed in **`7a8de249`**.
- **Schema 22's generator counts were stale** (914 functions, 1 577 rows, 5 enums, 25 renames —
  the generator read 994 / 1 757 / 6 / 105 after #623/#624/#625) and **schema 21's source-named
  slot count** (1 359 → 1 361 → 1 524 → 1 577 through #604/#618/#623/#624). Fixed in
  **`7a8de249`** and **`23875aa4`**.
- **The Line-A block** (715 statements, 126 labels of `bios/lineavars.S`, offsets from the block
  base `_v_planes` `0x20C6`) — the brief's step 4 leaves it, the ticket's 986-statement target set
  includes it; **filed as #636** with the base rule and the witness.
- **EmutosSourceNames.Sysvars has to be registered in `ApplyConstants`** (the emitter's
  verification env) *and* emitted as an enum in `VocabularyText` (the compiled project's
  declarations): the emitter resolves names through `LowerEnv.Consts`, `compile --verify` through
  the parsed enum. Both are in `00bb282c`.

## Traps that were real

1. **`#623` and `#624` landed mid-session and moved every shared file.** The generated
   `EmutosSourceNames.cs` and `project.json` are conflicts in the merge text and cannot be resolved
   by picking a side: take the merged `scripts/derive-emutos-source.py`, rerun the generator, rebuild
   the CLI, rerun `build-emutos-reversec.sh`, and re-take every pin and every count in the
   README/design/guide from the merged tree. Both merges (`867dc94a`, `23875aa4`) were done this
   way; the #624 merge also re-applied the doc edits onto #624's baseline.
2. **`0x400` is ambiguous — the ruling says keep the raw number, the brief allowed either.** The
   first cut picked `ETV_TIMER`; the ticket's ruling ("a name that would be ambiguous at one
   address (two tosvars symbols share it) keeps the raw address") was then applied and the
   generator, table, artifact, checks and docs re-taken. `TrySysvar(0x400)` is `false` in the
   checks now.
3. **A sysvar name can appear in an annotation comment.** The name-count row first counted over
   the whole statements text and saw `MD` inside `void freeit(MD *m, MPB *mp) {` in the `_freeit`
   annotation (70 counted, 69 real); the row now strips the `  // ` comment before counting.
4. **`abs_l(0x…)` is not a cast.** `TryRewriteSysvarAddresses` has to match the `abs_l(…)`,
   `pea(…)`, `lea(…)` and `jsr`/`jmp` address positions as well as `*(uN*)0x…`, or 209 of the 268
   references stay raw; a value regex over every `0x…` would rewrite the movem masks (they fall in
   the same `0x380–0x800` range by chance) — the context patterns are what keep them out.
5. **The `the-st-software` `body` project's `./verify` fails on this tree until #624 is merged**:
   the sibling committed `@ sr.c` (`a065ae4`) while this branch still carried the pre-#624 parser
  . After merging #624 all four projects verify `equal: true`.
