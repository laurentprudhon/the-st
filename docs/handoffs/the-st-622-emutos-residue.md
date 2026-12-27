# #622 — EmuTOS fourth pass: the residue after #618

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`. Numbers re-taken on
> `origin/main` **`7d13969d`** (#560's merge; sources unchanged above `38530e7f`, #618's merge —
> #560 and the docs commits touch no `roms/emutos-1.4/` or `src/TheST.Emulator/Analysis/` file).
> Ticket **#622**, assigned.

## 1. the ticket and the small alternative

**#622** is the fourth pass over the shipped EmuTOS reversible C
(`roms/emutos-1.4/etos256uk-reversec/`): name or merge the remaining generated code, explain or
eliminate the last positional slots, and decide the two notation gaps (byte views, low-memory
variables). The small alternative, if the owner wants one slice, is **door A alone**: give every
`run_` head its owner (merge or `<owner>_cont`) and stop there; the owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch -q origin
git worktree add -b 622-emutos-residue /opt/data/the-st-wt/622-emutos-residue origin/main
cd /opt/data/the-st-wt/622-emutos-residue
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 13 ok
$H check-citations 2>&1 | tail -1             # PASS — 15 ok
scripts/check-layers.sh                       # PASS — Host -> Emulator -> Machine, no edge up
```

The ROM image and `roms/emutos-1.4/src/` are **tracked** in a fresh worktree; nothing needs
copying. `scripts/fetch-m68000-microcode.sh` is only needed if a machine check is run — this
ticket's bar is tooling-only (see §5). Build `-c Release` before `scripts/validate.sh` if the
owner asks for the full gate.

## 3. what the tree hands you

Artifact on `7d13969d`: `project.json` **3 953 900 B** sha256
`e55a3852377d5f78b51a2b0abb763f1a1d7e10fb730f4429ac4b8ff1f1c74d46`; `project.json.gz` **829 469 B**
sha256 `963f80b043b474363d4766a809d480c30803dbc5cb21198174cc168e14c455cc`; `compile --verify`
`equal: true`. Census: **54 521** instructions (tier 1 25 594 / tier 2 28 442 / tier 3 485),
**54 171** statements, **1 283** functions, 1 428 heads, 84 226 data bytes (82 962 unknown),
19 enums / 311 enumerators.

| door | on `7d13969d` | where |
|---|---|---|
| A. `run_` heads | **145** heads, **53** body `arg_XX` slots; a run head is a reachable run whose start is not a function entry (split at a non-contiguous gap), named `run_XXXX`; `_main` branches to `run_00E0004E` | `Decompiler.V2.cs` runs loop ~909–1010, `run_` name ~998 |
| B. `sub_` heads | **244** heads, **364** body `arg_XX` slots; 25 static C functions already matched (`STATIC_C_FUNCTIONS`), 4 C signatures still unread (`_lookup_builtin` function-pointer return, …), 62 slots in `.S` functions | `scripts/derive-emutos-source.py`, `EmutosSourceNames.cs` |
| C. byte views / flag names | **17** sub-word body slots, **57** positional head parameters (of 153), **28** flag-named slots (`x`, `n`, `c`, `v`, `z`) | `Decompiler.V2.cs` `IsSafeSlotName`, `sourceSlotRanges` |
| D. low-memory vars | annotations only (`_p_cookies` `$5A0`, `_savptr` `$4A2`, `_frclock` `$466`, `_vblsem` `$452` …); not image bytes, so not declarations | `tosvars.ld`, the listing comments, guide ch11/12 |
| E. unknown / labels | **82 962** unknown data bytes (`cfg.UnknownRanges`), **5 298** `L_` labels | `analysis-cli cfg`, guide ch12 |

Green now: `check-reversec` 147 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` 13, `check-lowering-table` 17, `check-citations` 15 (14 guide files,
221 address tokens, 25 mentions, 0 unresolved), `check-st-calls` 48, four Rick Dangerous
`./verify` `equal: true`, `check-layers.sh` PASS, `src/TheST.Machine` diff empty. Guide:
14 chapters + **22** SVGs in `guide/schemas/`.

## 4. the doors, in order, with their witnesses

### A. `run_` ownership first (145 heads, 53 body arg slots)

Determine what each `run_` is: a run whose start is a branch/goto target beyond a gap (an inline
table or unknown span) and whose owner is the function that branches to it, or an unreferenced
reachable run. For each:
- find the owner from the project itself (a `goto`/`bra`/`jmp` operand naming the run, or the
  CFG's block→function map) — record the calling site as evidence;
- either **merge** the run's statements into the owner function body across the gap (then the
  function count moves and every pinned figure must move with it), or name it
  `<owner>_cont` (`TryFunctionName`/a new source table; no owner → leave `run_` and say why).
- Witness: a script over the project that prints `run_` count and unreachable/unowned runs
  (expect 145 → 0 if merged/named, or a stated residue); `compile --verify` `equal: true`;
  `REBUILD-IDENTICAL`; statements stay 54 171; guide ch12 and `schemas/20-residue-census.svg`
  updated.

### B. the 244 `sub_` heads (364 body arg slots + remaining head params)

Extend the source matcher in `scripts/derive-emutos-source.py` beyond signature + exact named-call
set:
- normalise macro aliases in source bodies (`bzero` → `bzero_nobuiltin`; drop `KDEBUG` etc.) and
  compare call order, not only set; use distinctive constants/string literals;
- anchor static functions in `.c` files by source neighbourhood / object order;
- map `.S` local labels (startup, vectors, keyboard) by their source order between global symbols
  and instruction shape;
- parse the 4 C signatures still unread (fix `find_signature` for the function-pointer return
  `LONG (*lookup_builtin(...))(...)`).

Accept a name only when it is unique and the source signature agrees with observed slots and the
body calls (keep the curated `STATIC_C_FUNCTIONS` evidence style). Then add its `Parameters` rows
and `FunctionRenames`. Witness: generator output (`functions`, `parameter rows`), number of
`sub_` heads (244 → lower, stated), 25 → more `TryFunctionName` checks in
`CheckMachineVocabulary`, `compile --verify` `equal: true`, regenerated artifact.

### C. byte views and flag-named slots (17 sub-word + 57 head positional + 28 flag)

A byte inside a word/pointer parameter (`_set_dma_addr`'s three bytes of `addr`, `_bconout5`'s
low byte of `ch`, `_ikbd_writeb`'s promoted `b`) is a different stack slot than the parameter.
#620 (field plus constant in an address term) and #612 (data symbol as operand value) are the
neighbouring notation work; #595 (register-alias locals) is unrelated here. Options:
- if the notation gains a byte-view spelling (e.g. the low byte of a `@ sp` slot), extend
  parser/lowerer with a `check-reversec` fixture, then rename the 17 views; or
- if not, record the reason in guide ch12 and keep them `arg_XX` (no guessing).
Flag-named source parameters (`x`, `n`, `c`, `v`, `z`) are rejected by
`MachineObjects.TryParseRegister` (`IsSafeSlotName`) and `RESERVED_NAMES`; naming them needs a
notation ruling (suffix `_`, or allow binding shadowing), not a generator edit alone.

### D. low-memory variables (not image bytes)

They live in `tosvars.ld` and the listing annotations, not in the ROM. Decide:
- a declaration form for absolute RAM sysvars that adds no image bytes (`compile --verify`
  must stay `equal: true`), or
- a documented address enum (like the machine block but for `_savptr`, `_frclock`, `_p_cookies`
  …), or
- record why the annotations stay the only home. Witness: statements or declarations show the
  names; `compile --verify` equal; guide ch11 memory map and `schemas/01-memory-map.svg`.

### E. unknown bytes and `L_` labels

For the 82 962 unknown bytes: classify the largest `unknownRanges` against source strings/tables
(alignment, inline jump tables, resource data, padding); name no byte without a fact. For the
5 298 `L_` labels: leave generated unless a label is a source-named loop/branch target; if none,
say so in ch12 and add a sentence to the census schema.

## 5. the bar to reproduce

Tooling-only ticket: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end-to-end (its machine rows are not re-executed; say so in the
record). Run and quote:

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| `check-reversec` | 147 ok (plus any new fixtures) |
| `check-emutos-reversible` | 18 ok, pins moved together if census/artifact moves |
| `check-emutos-step` | 18 ok |
| `check-machine-vocabulary` | 13 ok (plus the new pass's rows) |
| `check-lowering-table` | 17 ok |
| `check-citations` | 15 ok (14 files, 221 address tokens, 25 mentions, 0 unresolved before new prose) |
| `check-st-calls` | 48 ok |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<unpacked|body|rickprg|rickdat> && ./verify` | `"equal":true` (needs the worktree CLI on `PATH`) |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `compile --verify project.json` | `equal: true` |

Regenerate the artifact and move every pin in one pass when it moves: `CheckEmutosReversible.cs`
(sizes, shas, bytes, statements/tiers/functions), `roms/emutos-1.4/etos256uk-reversec/README.md`,
`src/TheST.Emulator/TheST.Emulator.csproj` comment, `design/analysis-toolchain.md`, guide ch11/12
and the schemas' numbers.

## 6. traps

1. **`run_` is not a jump-table target by construction.** `functionEntries` = `cfg.Functions` +
   jump-table targets; `run_` heads are runs whose head is not in that set (a run split at a
   non-contiguous gap). Do not rename `run_` → `sub_`; merging runs into owners changes the
   `Functions` census (`1 283`) and every pin quoting it.
2. **A slot strictly inside a named source parameter is deliberately raw.** `sourceSlotRanges`
   suppresses sub-word/second declarations; a mixed-width offset names only the width that
   matches `TryParameter`. Do not add a second name at the same offset.
3. **Flag names are registers to the notation.** `MachineObjects.TryParseRegister` accepts
   `n/z/v/c/x`; `IsSafeSlotName` and the generator's `RESERVED_NAMES` reject the 28 slots that
   would take them. Naming those needs a notation ruling first.
4. **The generator is authoritative.** `scripts/validate.sh` reruns
   `scripts/derive-emutos-source.py` and diffs `EmutosSourceNames.cs`; `EmutosSourceNames.cs` is
   generated, never hand-edited. `STATIC_C_FUNCTIONS` entries must be unique by signature + body
   evidence; the generator raises `SystemExit` if a listed source signature is missing.
5. **`check-machine-vocabulary` reads source files itself** (`mfp.c`, `umem.c`, `gemsuper.c`,
   `cookie.h`, `ikbd.h`, `floppy.c`, `gemoblib.c`). Changing counts means patching its expected
   strings and the printed `ok` count in the same commit.
6. **Guide citations:** bare backticked `sub_` / `run_` fail as unresolved symbols; use full
   names or no backticks. Address tokens are `0x` + five or more hex digits and must exist in
   `project.json` (or a declared range). SVG files are not scanned; figure captions are.
7. **Build the harness project too.** `dotnet build TheST.sln` can print a summary while
   `validation-harness` has `error CS`; build `tools/validation-harness/validation-harness.csproj`
   explicitly before quoting counts. Export `DOTNET_ROOT`/`PATH` inside the same command string as
   every run — a background or fresh shell does not inherit an earlier `export` and prints
   "Your must install .NET".
8. **Hash-prove the rebuild.** `git diff --exit-code` after the first regeneration compares
   against `HEAD` and reads as a failed rebuild; run `scripts/build-emutos-reversec.sh` twice and
   compare `sha256sum` of `project.json` and `project.json.gz`.
9. **Do not touch `src/TheST.Machine`.** If that changes, the tooling-only carve-out is void and
   the full `scripts/validate.sh` gate (Release build, machine rows) is owed.

## 7. reading list

- Issue **#622**; after-record **`docs/handoffs/the-st-618-after-emutos-third-pass.md`** and brief
  `the-st-618-emutos-third-pass.md`; `design/analysis-toolchain.md` §5.5 and the #618 paragraph.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `AddressLiterals`); `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`
  (`Parameters`, `FunctionRenames`).
- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs` (runs loop ~909–1010, slot analysis
  ~1595–1710); `EmutosRomData.cs`.
- `tools/validation-harness/CheckMachineVocabulary.cs`, `CheckEmutosReversible.cs`;
  `roms/emutos-1.4/etos256uk-reversec/guide/{07-the-trap-interface.md,12-open-questions.md}` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Neighbouring open notation tickets: **#595** (register-alias locals), **#612** (data symbol as
  operand value), **#620** (field + constant in an address term), **#616** (store label rows).
