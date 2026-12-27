# #622 — EmuTOS fourth pass: the residue left after the continuations were named

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; numbers re-taken on
> branch `622-emutos-residue` (see the after-record `the-st-622-after-emutos-residue.md` for the
> graded table). Ticket **#622** is **half-landed**: door A and the unread signature are on the
> branch; the rest is #623, #624 and #625.

## 1. the state and what is left

**Landed (door A, part of door B, doors C/D recorded, door E classified)**

- 143 of the 145 `run_` heads carry their owner's name: `<owner>_cont` (a second continuation of
  one function `<owner>_cont_2`), computed by the emitter from its own branch/jmp edges; 2 remain
  `run_` — `run_00E0BEFE` (`_vt52_init_cont`, `sub_00E0BE9E`) and `run_00E1B476` (`_cur_replace`,
  `_linea_hide_mouse`, `_vdi_v_hide_c`, `_vdi_v_locator`), shared tails with more than one owner.
  Witness: `scripts/check-emutos-continuations.py` (143 continuations ok, 2 shared tails).
- `find_signature` follows the closing `)` of a function-pointer declarator, which read the last
  unread C signature (`LONG (*lookup_builtin(WORD argc, char **argv))(WORD, char **)`,
  `cli/cmdint.c:168`) and named `_lookup_builtin`'s `argc`/`argv` (generator: 915 functions,
  1 579 parameter rows; 1 361 named + 548 positional body slots).
- Guide ch12 records why the 17 sub-word views, the 28 flag-named slots and the low-memory sysvars
  stay positional/annotated, and classifies the unknown bytes.

**Left**

| ticket | what | why it is not here |
|---|---|---|
| **#623** | the 244 `sub_` heads (364 body `arg_XX` slots): extend the source matcher (macro aliases, call order, distinctive constants, object-order anchors, `.S` local labels) | matching needs evidence from the project, not only signatures — a study-sized matcher |
| **#624** | the notation: 17 sub-word views + 28 flag-named parameters (`x`, `n`, `c`, `v`, `z`) | needs a notation ruling (a byte-view spelling or a binding rule) |
| **#625** | low-memory sysvars as declarations that add no image byte | needs a declaration form decision |

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch -q origin
git worktree add -b 623-emutos-sub-names /opt/data/the-st-wt/623-emutos-sub-names origin/main
cd /opt/data/the-st-wt/623-emutos-sub-names
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 14 ok
$H check-citations 2>&1 | tail -1             # PASS — 15 ok
python3 scripts/check-emutos-continuations.py # PASS — 143 continuations, 2 run_ shared tails
scripts/check-layers.sh                       # PASS — Host -> Emulator -> Machine, no edge up
```

## 3. what the tree hands you

Artifact: `project.json` **3 955 941 B** sha256
`4ce27757522e0f1ccf74c82e5533aca5a87092b0814e6d6821488ef1f77d39e7`; `project.json.gz` **829 431 B**
sha256 `e90994e3a8c9493f958f6400876eb7a931bf76e54e54d3b6effd66c6281cbd11`; `compile --verify`
`equal: true`. Census unchanged from #618: **54 521** instructions (tier 1 25 594 / tier 2 28 442
/ tier 3 485), **54 171** statements, **1 283** functions, 1 428 heads, 84 226 data bytes
(82 962 unknown), 19 enums / 311 enumerators.

| door | on the branch | where |
|---|---|---|
| A. `run_` heads | **2** left (was 145), both shared tails; **143** `<owner>_cont` heads | `Decompiler.V2.cs` run ownership (after the runs loop, ~line 940) |
| B. `sub_` heads | **244** heads, **364** body `arg_XX` slots; 25 static C functions matched (`STATIC_C_FUNCTIONS`); 62 slots in `.S` functions; no unread C signature left | `scripts/derive-emutos-source.py`, `EmutosSourceNames.cs` |
| C. byte views / flag names | **17** sub-word body slots, **28** flag-named slots (`x`, `n`, `c`, `v`, `z`), 57 positional head parameters (of 153) | `Decompiler.V2.cs` `IsSafeSlotName`, `sourceSlotRanges`; guide ch12 |
| D. low-memory vars | annotations only (`_p_cookies` `$5A0`, `_savptr` `$4A2`, `_frclock` `$466`, `_vblsem` `$452` …) | `tosvars.ld`, guide ch12 |
| E. unknown / labels | **82 962** unknown bytes (439 ranges, 126 object files, top twelve 58 %), **5 298** `L_` labels, none at a `.sym` address | guide ch12, schema 20 |

Green: `check-reversec` 147 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **14**, `check-lowering-table` 17, `check-citations` 15 (14 guide
files, 221 address tokens, 26 mentions, 0 unresolved), `check-st-calls` 48, four Rick Dangerous
`./verify` `equal: true`, `check-layers.sh` PASS, `check-emutos-continuations.py` PASS,
`src/TheST.Machine` diff empty.

## 4. the work, in order, with its witness

### #623 — the 244 `sub_` heads (do this first)

Extend `scripts/derive-emutos-source.py` beyond signature + exact named-call set:
- normalise macro aliases in source bodies (`bzero` → `bzero_nobuiltin`; drop `KDEBUG` etc.) and
  compare call order, not only set; use distinctive constants/string literals;
- anchor static functions in `.c` files by source neighbourhood / object order (the `.sym`
  object markers sit above the functions they hold);
- map `.S` local labels (startup, vectors, keyboard) by their source order between global symbols
  and instruction shape;
- accept a name only when it is unique across the tree and the source signature agrees with the
  observed entry-offset slots and the body calls (keep the curated `STATIC_C_FUNCTIONS` evidence
  style); never map by address order.
Witness: generator output (`functions`, `parameter rows`), `sub_` heads (244 → lower, stated),
`check-machine-vocabulary` rows, `compile --verify` `equal: true`, `REBUILD-IDENTICAL`.

### #624 / #625 — the notation rulings (ask the owner before writing code)

#624 (byte views and flag-named slots) and #625 (low-memory sysvars) each need a decision the
source does not settle. Read both tickets, put the question and the cost in the PR/issue, take
the smallest reversible slice only after the ruling; until then the guide's ch12 reasons stand.

## 5. the bar to reproduce

Tooling-only ticket: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end to end (say so in the record). Run and quote:

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| `check-reversec` | 147 ok (plus any new fixtures) |
| `check-emutos-reversible` | 18 ok, pins moved together if the artifact moves |
| `check-emutos-step` | 18 ok |
| `check-machine-vocabulary` | 14 ok (plus the new pass's rows) |
| `check-lowering-table` | 17 ok |
| `check-citations` | 15 ok (14 files, 221 address tokens, 26 mentions, 0 unresolved before new prose) |
| `check-st-calls` | 48 ok |
| `python3 scripts/check-emutos-continuations.py` | PASS — 143 continuations, 2 shared tails |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<unpacked|body|rickprg|rickdat> && ./verify` | `"equal":true` (needs the worktree CLI on `ANALYSIS_CLI`) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `compile --verify project.json` | `equal: true` |

Regenerate the artifact and move every pin in one pass when it moves: `CheckEmutosReversible.cs`
(sizes, shas, bytes, statements/tiers/functions), `roms/emutos-1.4/etos256uk-reversec/README.md`,
`src/TheST.Emulator/TheST.Emulator.csproj` comment, `design/analysis-toolchain.md`, guide ch07/ch12
and the schemas' numbers (19, 20).

## 6. traps

1. **Ownership is reachability, not recursion.** Continuations of one owner can branch into each
   other (a cycle); the emitter walks backwards from a run to the set of function entries that
   reach it and names it only when there is exactly one.
2. **A branch may target a label inside a continuation**, not its head (`L_00E135A6` in
   `run_00E135A4`): resolve the target to the run that contains the address.
3. **After the rename the statements name the continuation** (`goto _main_cont`), not an address:
   a referrer scan matching only `goto (L_|run_)?[0-9A-F]{8}` sees nothing (96 false FAILs).
4. **The `)` skip in `find_signature` must be guarded on the declarator form `(*name(`.** A plain
   call inside `if (f(x)) {` then reads as a definition and silently drops the function's rows.
5. **`STATIC_C_FUNCTIONS` entries must be unique by signature + body evidence**; the generator
   raises `SystemExit` if a listed source signature is missing, and `EmutosSourceNames.cs` is
   generated — never hand-edit it.
6. **A slot strictly inside a named source parameter is deliberately raw.** `sourceSlotRanges`
   suppresses sub-word/second declarations; do not add a second name at the same offset.
7. **Flag names are registers to the notation** (`n/z/v/c/x`): naming the 28 slots needs a ruling.
8. **`check-machine-vocabulary` reads source files itself** (`mfp.c`, `umem.c`, `gemsuper.c`,
   `cookie.h`, `ikbd.h`, `floppy.c`, `gemoblib.c`); changing counts means patching its expected
   strings and its `ok` count in the same commit.
9. **Guide citations:** backticked lowercase identifiers containing `_` are mentions and must
   resolve in the project's text; bare backticked `sub_` / `run_` fail. SVG files are not scanned;
   figure captions are.
10. **Build the harness project too** and export `DOTNET_ROOT`/`PATH` inside the same command
    string as every run (`validation-harness` can fail with `error CS` while the solution summary
    prints).
11. **Hash-prove the rebuild:** run `scripts/build-emutos-reversec.sh` twice and compare
    `sha256sum` of both files.
12. **Do not touch `src/TheST.Machine`:** tooling-only ticket, the machine gates are not re-run.

## 7. reading list

- Issues **#622**, **#623**, **#624**, **#625**; after-record
  **`docs/handoffs/the-st-622-after-emutos-residue.md`**; `design/analysis-toolchain.md` §5.5 and
  the #622 paragraph.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `AddressLiterals`); `EmutosSourceNames.cs` (`Parameters`,
  `FunctionRenames`); `scripts/check-emutos-continuations.py`.
- `Decompiler.V2.cs` (run ownership after the runs loop, slot analysis; `BuildProjectV2`);
  `EmutosRomData.cs`.
- `tools/validation-harness/CheckMachineVocabulary.cs`, `CheckEmutosReversible.cs`,
  `CheckEmutosStep.cs`; `roms/emutos-1.4/etos256uk-reversec/guide/{07-the-trap-interface.md,12-open-questions.md}`
  and `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Neighbouring open notation tickets: **#595** (register-alias locals), **#612** (data symbol as
  operand value), **#620** (field + constant in an address term), **#616** (store label rows).
