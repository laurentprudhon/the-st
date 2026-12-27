# #623 — EmuTOS sub_ names: the 244 unnamed entries

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`. Numbers re-taken on
> `origin/main` **`57a855d6`** (#622's merge). Ticket **#623**, assigned.

## 1. the ticket and the small alternative

**#623** is door B of the #622 pass, now on its own: the shipped EmuTOS reversible C still has
**244 `sub_` heads** — recovered function entries with no symbol in `.sym` — carrying **364 body
`arg_XX` slots** and **19 `arg_XX` head parameters**. They are static C functions (no `.sym` row)
and assembly-local entries; 25 static C functions are already matched by hand (`STATIC_C_FUNCTIONS`
in the generator). The work is a **source matcher** that proposes the rest with evidence.

The small alternative: take **one object file** (e.g. `floppy.o`, 13 heads) or **the `.S` entries
alone** (25 heads in assembly objects: `startup.o`, `memory.o`, `processor.o`, `vectors.o` …), land
that slice with its evidence, and stop — the owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch -q origin
git worktree add -b 623-emutos-sub-names /opt/data/the-st-wt/623-emutos-sub-names origin/main
cd /opt/data/the-st-wt/623-emutos-sub-names
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug 2>&1 | tail -2   # the harness's own build, not the sln summary
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 14 ok
$H check-citations 2>&1 | tail -1             # PASS — 15 ok
python3 scripts/check-emutos-continuations.py | tail -1   # PASS — 143 continuations, 2 shared tails
scripts/check-layers.sh                       # PASS — Host -> Emulator -> Machine, no edge up
```

Tooling-only ticket: the machine does not move (`src/TheST.Machine` diff empty, no
`scripts/validate.sh` end to end). Build `-c Release` too before quoting it.

## 3. what the tree hands you

Artifact on `57a855d6`: `project.json` **3 955 941 B** sha256
`4ce27757522e0f1ccf74c82e5533aca5a87092b0814e6d6821488ef1f77d39e7`; `project.json.gz` **829 431 B**
sha256 `e90994e3a8c9493f958f6400876eb7a931bf76e54e54d3b6effd66c6281cbd11`; `compile --verify`
`equal: true`. Census: 54 521 instructions (tier 1 25 594 / tier 2 28 442 / tier 3 485), 54 171
statements, 1 283 functions, 1 428 heads (1 283 entries + 143 `<owner>_cont` + 2 `run_`),
84 226 data bytes (82 962 unknown), 19 enums / 311 enumerators.

| what | on `57a855d6` | where |
|---|---|---|
| `sub_` heads | **244**, **364** body `arg_XX` slots, **19** `arg_XX` head parameters (383 `arg_` tokens in all) | `project.json` statements |
| slot evidence | 65 heads carry no body slot, 70 one, 59 two, 26 three, 10 four, 10 five, 1 six, 3 seven or more | same |
| call evidence | **129 of 244** bodies `jsr`/`jmp` at least one named function | same |
| object order | the 244 sit in **85 object files** (nearest `.sym` `.o` marker): `ide.o` 14, `floppy.o` 13, `gemwmlib.o` 10, `deskdir.o` 8, `desksupp.o` 8, `clock.o` 7, `initinfo.o` 7, `fsdir.o` 7, `gemfslib.o` 7, `deskinf.o` 7, `vectors.o` 6, `vdi_text.o` 6 … | `.sym` |
| `.S` entries | **25** of the 244 heads sit in assembly objects (`startup.o`, `memory.o`, `processor.o`, `vectors.o` …), carrying the 62 assembly body slots the guide counts | `.sym` object + `.src` |
| the table | `EmutosSourceNames.Parameters`: 915 functions, **1 579 rows**; `FunctionRenames`: `_aestrap` + 25 `STATIC_C_FUNCTIONS`; 1 361 named + 548 positional body slots | `scripts/derive-emutos-source.py`, `EmutosSourceNames.cs` |
| the signature reader | reads function-pointer returns (`LONG (*lookup_builtin(WORD argc, char **argv))(WORD, char **)`, `cli/cmdint.c:168`), typedefs, variadic and implicit `int`; no unread C signature is left among the symbol-named functions | `find_signature` |

Green now: `check-reversec` 147 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **14**, `check-lowering-table` 17, `check-citations` 15 (14 guide
files, 221 address tokens, 26 mentions, 0 unresolved), `check-st-calls` 48, four Rick Dangerous
`./verify` `equal: true`, `check-layers.sh` PASS, `scripts/check-emutos-continuations.py` PASS,
`src/TheST.Machine` diff empty. Guide: 14 chapters + 22 SVGs in `guide/schemas/`.

## 4. the work, in order, with its witness

### Step 1 — a candidate finder (read-only evidence, no table edit)

Write the matcher over the two halves of the evidence:

- **from the project** (`roms/emutos-1.4/etos256uk-reversec/project.json`): for each `sub_XXXXXX`
  head, its **entry-relative stack signature** (the `arg_XX @ sp + k` locals and `out`/`inout`
  parameters and their widths — the same layout `Parameters` rows carry, `a6` offsets minus 4
  for linked frames) and its **call set** (the `uses(...)` clause, or the `jsr`/`jmp` operands in
  the statement comments — prefer the **addresses** in the `// 0x…` comments over the names, so
  the match does not depend on this pass's own renames);
- **from the source tree** (`roms/emutos-1.4/src`): every C function the `.sym` does not name —
  its signature parsed by the existing `find_signature`/`parse_parameters` and its body's
  **call set and call order** (normalise macro aliases: `bzero` → `bzero_nobuiltin`, drop
  `KDEBUG` etc.; distinctive constants and string literals break ties).

A candidate is accepted only when it is **unique** across the tree **and** the source signature
agrees with the observed slots **and** the body calls agree. Print for each proposed row: the
`sub_` address, `file:line`, the source signature, the slot list, the calls (and the calls the
source has that the body does not, if any).

### Step 2 — anchor by object order where the signature is silent

The `.sym` object markers order each translation unit: for a `sub_` head between two named
symbols of `floppy.o`, the candidates are the static functions of `bios/floppy.c` that sit between
the corresponding source positions. Use object order only to **narrow** the candidate set; the
signature + calls still decide, and a candidate with no signature evidence (0 slots, 0 calls —
the 65 + 19 heads) stays `sub_` with the reason recorded.

`.S` local labels (the 25 heads in `startup.o`, `memory.o`, `processor.o`, `vectors.o` …) have no C
prototype: map them by their source order between global symbols and instruction shape only, or
leave them `sub_` and say so.

### Step 3 — land the names

Add each accepted match to `STATIC_C_FUNCTIONS` in `scripts/derive-emutos-source.py` (address,
source file, function name; the evidence is the matcher's output — keep the comment style of the
25 existing rows), run the generator, rebuild the artifact, move every pin in one pass:
`CheckEmutosReversible.cs` (sizes, shas, bytes, statements/tiers/functions),
`CheckMachineVocabulary.cs` (the `sub_` head count, `Parameters.Length`, a few new
`TryFunctionName` / source-agreement rows), `README.md`, `src/TheST.Emulator/TheST.Emulator.csproj`
comment, `design/analysis-toolchain.md`, guide ch12 + `schemas/19-stack-slots.svg` and
`20-residue-census.svg`.

Witnesses: the generator's own line (`functions`, `parameter rows`), the `sub_` head count over
the shipped `project.json` (244 → lower, stated), the new `check-machine-vocabulary` rows,
`compile --verify` `equal: true`, `REBUILD-IDENTICAL` over two `scripts/build-emutos-reversec.sh`
runs, and the counts in every document above.

## 5. the bar to reproduce

Tooling-only ticket: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end to end (say so in the record).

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
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<unpacked|body|rickprg|rickdat> && ./verify` | `"equal":true` (set `ANALYSIS_CLI` to the worktree CLI) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `compile --verify project.json` | `equal: true` |

## 6. traps

1. **Do not map unnamed entries by address order.** The compiler does not keep source order
   within a translation unit and `.sym` object markers can share a function's address. Match on
   the stack signature **and** the call set/order; object order narrows, it does not decide.
2. **Accept only a unique candidate across the whole tree**, and record every accepted match in
   `STATIC_C_FUNCTIONS` so the generator fails loudly (`SystemExit`) if its source signature
   disappears. `EmutosSourceNames.cs` is generated — never hand-edit it; `validate.sh` reruns the
   generator and diffs it.
3. **Do not make `EmutosSourceNames.cs` depend on the project it feeds.** Reading
   `project.json` inside the generator is a bootstrap loop (the project is regenerated from the
   table): the table would have to be identical before and after the rebuild. If the evidence
   comes from `project.json`, compare **addresses** (the `// 0x…` comments), never the emitted
   names, and prove the generator idempotent (`derive-emutos-source.py` twice, `git diff` empty).
4. **A slot strictly inside a named source parameter is deliberately raw** (`sourceSlotRanges`);
   a mixed-width offset names only the width that matches `TryParameter`. Do not add a second
   name at the same offset.
5. **`run_` heads are not static C candidates** — the 143 continuations are named `<owner>_cont`
   and the 2 `run_` are shared tails; leave them alone (`scripts/check-emutos-continuations.py`
   fails if a continuation loses its owner).
6. **A parameter's width follows the C declaration**: 16-bit `int`/`WORD` is 2 bytes, `LONG` and
   pointers 4, `char`/`UBYTE` is promoted to a 2-byte slot; the generator skips names in
   `RESERVED_NAMES` (registers and flags `n/z/v/c/x`). The 28 flag-named slots are #624's, not
   this ticket's.
7. **A zero-slot, zero-call head has no evidence**: leave it `sub_` and say why (the 65 heads with
   no body slot, the 25 assembly heads).
8. **`check-machine-vocabulary` reads source files itself** (`mfp.c`, `umem.c`, `gemsuper.c`,
   `cookie.h`, `ikbd.h`, `floppy.c`, `gemoblib.c`); changing counts means patching its expected
   strings and its `ok` count in the same commit.
9. **Guide citations:** backticked lowercase identifiers containing `_` are mentions and must
   resolve in the project's text; bare backticked `sub_` / `run_` fail. SVG files are not
   scanned; figure captions are.
10. **Build the harness project too**, and export `DOTNET_ROOT`/`PATH` inside the same command
    string as every run (`validation-harness` can fail with `error CS` while the solution
    summary prints).
11. **Hash-prove the rebuild:** run `scripts/build-emutos-reversec.sh` twice and compare
    `sha256sum` of both files (`git diff --exit-code` after the first run compares against
    `HEAD` and reads as a failed rebuild).
12. **Do not touch `src/TheST.Machine`:** tooling-only ticket, the machine gates are not re-run.

## 7. reading list

- Issue **#623**; **`docs/handoffs/the-st-622-after-emutos-residue.md`** (the #622 after-record:
  the continuations, the signature reader, the four traps that were real) and the #622 brief
  `the-st-622-emutos-residue.md` (rewritten as the program for #623/#624/#625).
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `AddressLiterals`); `EmutosSourceNames.cs` (`Parameters`,
  `FunctionRenames`); `scripts/check-emutos-continuations.py`.
- `roms/emutos-1.4/etos256uk.sym` object markers; `roms/emutos-1.4/src/` (the C sources);
  `design/analysis-toolchain.md` §5.5, the #614/#618/#622 paragraphs.
- `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Neighbouring tickets: **#624** (byte views / flag names), **#625** (low-memory sysvars),
  **#595**, **#612**, **#620**, **#616**.
