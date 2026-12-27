# #622 — after: EmuTOS fourth pass — the continuations take their owner's name

**Verdict: partly met.** Door A is landed: 143 of the 145 `run_` heads now carry their owner's
name (`<owner>_cont`, a second continuation of one function `<owner>_cont_2`), derived from the
emitter's own branch edges and proven from the project by `scripts/check-emutos-continuations.py`;
2 remain `run_` because they are shared tails reached from more than one function
(`run_00E0BEFE`, `run_00E1B476`). Door B's signature reader follows the closing `)` of a
function-pointer declarator, which read the last unread C signature
(`LONG (*lookup_builtin(WORD argc, char **argv))(WORD, char **)`, `cli/cmdint.c:168`) and named
its two arguments; the remaining 244 `sub_` entries are filed as **#623**. Doors C and D need a
notation ruling and are filed as **#624** (17 sub-word views + 28 flag-named parameters) and
**#625** (low-memory sysvars); the reasons are recorded in guide ch12. Door E is classified in
ch12 (439 unknown ranges grouped by `.sym` object marker and by content; no byte named) and the
5 298 `L_` labels all miss a `.sym` address, so they stay generated.

Base `f1bd9ad0` (`origin/main`, the #622 brief itself); branch `622-emutos-residue`, worktree
`/opt/data/the-st-wt/622-emutos-residue`.

## What landed

**1. Continuation naming (`Decompiler.V2.cs`, `BuildProjectV2`).** After the runs are built the
emitter walks their instructions: every `bcc`/`bra`/`bsr`/`dbcc` (`instruction.Target`) and every
`jmp` to an absolute address whose destination lies in another run (`RunContaining` over the run
heads) adds that run to the destination's referrer list. A non-entry run is then walked
backwards; if every path ends at one function entry (directly or through other continuations) it
is named `<owner>_cont`. Function entries are named first so a continuation can read its owner's
final name; a second continuation of the same owner takes the existing `DeclareName` suffix
(`<owner>_cont_2`). No entry run, no shared tail is renamed; `run_` is not renamed to `sub_`.

Result over the shipped project: 1 428 heads = 1 283 function entries + 143 continuations + 2
shared `run_` tails. Census unmoved: 54 521 instructions (tier 1 25 594 / tier 2 28 442 / tier 3
485), 54 171 statements, 1 283 functions, 84 226 data bytes, 82 962 unknown.

**2. The unread signature (`scripts/derive-emutos-source.py`).** `find_signature` now skips the
closing `)` of a function-pointer declarator (`LONG (*name(params))(params)`), but only when the
name is preceded by `(*` — the same skip on a plain call inside `if (f(x))` read the call as a
definition and swallowed `_disk_rw`'s rows (checked: the first attempt dropped 5 rows for that
reason). Generator: 915 functions, 1 579 parameter rows (+2).

**3. The witness script (`scripts/check-emutos-continuations.py`).** Reads `project.json`,
resolves every `goto` (name, `L_…`, `run_…` or bare address) to the run that contains the target,
and checks each `_cont` head's callers: the owner alone, directly or through another `_cont` of
the same owner. Lists the remaining `run_` heads with their callers; exit 1 on an unowned
continuation. Output: 143 continuations ok, `run_00E0BEFE` (from `_vt52_init_cont`,
`sub_00E0BE9E`), `run_00E1B476` (from `_cur_replace`, `_linea_hide_mouse`, `_vdi_v_hide_c`,
`_vdi_v_locator`).

**4. Pins and docs moved in one pass.** `CheckEmutosReversible.cs` (project.json 3 955 941 B
sha256 `4ce27757522e0f1ccf74c82e5533aca5a87092b0814e6d6821488ef1f77d39e7`, gzip 829 431 B sha256
`e90994e3a8c9493f958f6400876eb7a931bf76e54e54d3b6effd66c6281cbd11`),
`CheckMachineVocabulary.cs` (run heads 145 -> 2, named 1 361 / arg 548, rows >= 1 579, a new
#622 row — 14 ok for that check), `CheckEmutosStep.cs` (`goto _main_cont`), README,
`design/analysis-toolchain.md`, guide ch07/ch12, schemas 19 and 20, the csproj comment and the
repo skill copy (synced to `/opt/data/skills/`).

## The bar, as it stands

| witness | result |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | `Build succeeded`, 0 errors |
| `check-reversec` | 147 ok, PASS |
| `check-emutos-reversible` | 18 ok, PASS (44 s of a 120 s budget) |
| `check-emutos-step` | 18 ok, PASS |
| `check-machine-vocabulary` | 14 ok, PASS (13 + the #622 row) |
| `check-lowering-table` | 17 ok, PASS |
| `check-citations` | 15 ok, PASS (14 guide files, 221 address tokens, 26 mentions, 0 unresolved) |
| `check-st-calls` | 48 ok, PASS |
| four Rick Dangerous `./verify` | `"equal":true` each (worktree CLI) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` on both files |
| `compile --verify project.json` | `equal: true` |
| `git diff --stat origin/main -- src/TheST.Machine` | empty |

Tooling-only ticket: `scripts/validate.sh` was not run end to end (its machine rows were not
re-executed — the machine was not touched).

## Still open / next

- **#623** — the 244 `sub_` heads (364 body arg slots): extend the source matcher (macro
  aliases, call order, distinctive constants, object-order anchors, `.S` local labels).
- **#624** — the notation: 17 sub-word views and 28 flag-named parameters.
- **#625** — low-memory sysvars as declarations that add no image byte.
- **#622 stays open** for #623/#624/#625; the brief is rewritten as the program for the rest.

## Traps that were real

1. The `)` skip in `find_signature` must be guarded on the declarator form `(*name(`: unguarded,
   the first call inside `if (f(x)) {` reads as a definition and silently drops a function's
   rows (`_disk_rw` lost 5 rows, the generator's row count fell 1 577 -> 1 574).
2. The reference graph has cycles (a continuation branching into another of the same owner), so
   ownership is reachability from function entries backwards, not a recursive "owner of owner".
3. A branch into a continuation may target a label *inside* it (`L_00E135A6` in `run_00E135A4`),
   not its head: resolve the target to the run that contains it.
4. After the rename, branch targets in the statements are spelled with the continuation's name
   (`goto _main_cont`), so a naive `goto (L_|run_)?[0-9A-F]{8}` scan sees no referrers at all
   (96 false FAILs in the first run of the witness script).
