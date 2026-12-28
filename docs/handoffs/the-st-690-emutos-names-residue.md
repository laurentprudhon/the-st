# #690 — EmuTOS names: the residue after #623

> **Brief for the next sitting.** Written 2026-12-28 on host `7aecd6e9d21c`. Numbers re-taken on
> `origin/main` **`7aee8325`** (docs-only above `bb719785`, where the checks ran). Ticket
> **#690**, assigned — the residue pass after **#623** (`the-st-623-after-emutos-sub-names.md`).

## 1. the ticket and the small alternative

**#690** is the pass that reads #623's residue: the shipped EmuTOS reversible C (v2, post-#669)
still carries **165 `sub_` heads + 2 shared `run_` tails**, classified by #623 as **26** assembly
`.S` local labels, **13** heads with no evidence (0 slots, 0 calls, 0 data symbols, 0 strings),
**31** with no source candidate, **79** ambiguous (2+ candidates at the same depth) and **16**
unique only inside their translation unit (left `sub_` by #623's tree-wide uniqueness rule). Around
them the project carries **332 body `arg_XX` slots**, **155 `out`/`inout` head parameters** (102 of
154 named at their own width), **551 raw `(sp + 0x…)` accesses** and **432 `d_` views** (73 467 B).

The work is evidence, not guesswork: the owner's **ruling** on the 16 object-scoped candidates, a
deeper matcher for the 79 ambiguous heads, the `.S` entries mapped from their source order and
instruction shape, the 13 no-evidence heads resolved through their callers' callees, and the slots
and views named only where the evidence carries a name.

The small alternative: take **one slice** — the 16-candidate ruling alone (if accepted, add the 16
to `STATIC_C_FUNCTIONS` and stop), or the 13 no-evidence heads via matched callers — land it with
its witness, and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch -q origin
git worktree add -b 690-emutos-names-residue /opt/data/the-st-wt/690-emutos-names-residue origin/main
cd /opt/data/the-st-wt/690-emutos-names-residue
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug 2>&1 | tail -2   # the harness's own build, not the sln summary
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 21 ok
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok
$H check-reversec 2>&1 | tail -1              # PASS — 185 ok
$H check-lowering-table 2>&1 | tail -1        # PASS — 17 ok
$H check-st-calls 2>&1 | tail -1              # PASS — 48 ok
python3 scripts/check-emutos-continuations.py | tail -1   # continuations PASS
python3 scripts/census-emutos-unknown.py | tail -1        # residue census PASS
scripts/check-layers.sh | tail -1                         # PASS — Host → Emulator → Machine, no edge up
mkdir -p /opt/data/cache/scratch-690
cp roms/emutos-1.4/etos256uk-reversec/project.json /opt/data/cache/scratch-690/base-project.json
```

Tooling-only ticket: the machine does not move (`src/TheST.Machine` diff empty, no
`scripts/validate.sh` end to end). Build `-c Release` too before quoting it. The last line copies
the **base** project the matcher reads; never run the matcher against the worktree's project once
the first regeneration has landed (traps 1).

## 3. what the tree hands you

Artifact on `7aee8325`: `project.json` **4 040 055 B** sha256
`847167cf73849226bcec42c00e17d3b862cec6847c079626c4a75765d20dfd39`; `project.json.gz` **846 653 B**
sha256 `4ee94d80d4996605493a120681d4291aa7353f7760a3763eee11198ed61075b1`; `compile --verify`
`equal: true`. Census: 54 519 instructions (tier 1 25 794 / tier 2 28 240 / tier 3 485), 54 169
statements, 1 282 functions, 177 914 code / 84 230 data / 82 966 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | on `7aee8325` | where |
|---|---|---|
| `sub_` heads | **165 `sub_` + 2 `run_`** = 167 generated names (24 of the 143 continuations are named `<sub_owner>_cont`, so `sub_`-prefixed names count 189 — count heads) | shipped `project.json`; `check-machine-vocabulary` row `sub 165, run 2` |
| #623's classification | 26 assembly `.S` entries, 13 no evidence, 31 no source candidate, 79 ambiguous, 16 object-scoped unique only; the 16 candidates are listed in the record (`fdc_start_dma_write` … `get_key`) | `docs/handoffs/the-st-623-after-emutos-sub-names.md` |
| body stack slots | **1 909 = 1 577 named + 332 `arg_XX`**: 196 in the 165 unnamed heads, 62 in `.S` functions, 53 in continuation bodies, 13 beyond the parameters, 8 runtime/header/mismatch; 2 063 stack-slot declarations in all | `project.json`; README |
| head parameters | 94 heads carry **155 `out`/`inout`** parameters, 17 carry a read-only `in` byte view (21 `<param>_b<k>` slots); 102 of the 154 head parameters named at their own width (50 positional out/inout left, #624) | same |
| raw sp accesses | **551** raw `(sp + 0x…)` accesses where the stack motion is not statically known (down from 1 863) | same |
| placed data | 485 pieces = **53 named (10 763 B) + 432 `d_` views (73 467 B)**; views by class: other 297 / 69 450 B, printable 82 / 3 908 B, zero 53 / 109 B, pointer table 0 | `scripts/census-emutos-unknown.py`; `check-machine-vocabulary` row `pieces 485 · named 53 / 10 763 B · d_ views 432 / 73 467 B` |
| the generator | `EmutosSourceNames.cs`: 994 functions, 1 757 parameter rows, 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` 104 rows, `FunctionRenames` 105; idempotent | `scripts/derive-emutos-source.py`; run to read its line |
| the continuation checker | 143 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 185 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **21**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`
(`/opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg>`,
`ANALYSIS_CLI` pointed at the worktree CLI), `src/TheST.Machine` diff empty.

## 4. the work, in order, with its witness

### Step 0 — the 16 object-scoped candidates: the owner's ruling first

Put the question to the owner before touching `STATIC_C_FUNCTIONS`: **is the `.sym` object
marker's translation-unit scope enough evidence** when the candidate fits the observed slots and
calls and is unique inside the object's source? Do not accept or discard them on your own reading.
If accepted, add all 16 rows (address, source file, function; the evidence in the row comment) to
`STATIC_C_FUNCTIONS` and regenerate; if refused, keep them `sub_` with the record's reason and move
on. Witness: generator output (functions / parameter rows), `sub_` heads **165 → 149** if accepted,
and the `check-machine-vocabulary` row moved with it.

### Step 1 — a deeper matcher for the 79 ambiguous heads (read-only evidence first)

Write the candidate finder (scratch, read-only — no table edit): for each of the 79 `sub_` heads
read the **base** project (`/opt/data/cache/scratch-690/base-project.json`) and the source tree.
Score at a deeper evidence depth than #623's: **call order**, **macro-expanded call sets** (a
macro body's plain `.sym` identifiers and its nested call names both kept — #623 trap 3),
distinctive constants and string literals, low-RAM data symbols, and the observed entry-relative
stack slots (a `char`/`UBYTE` parameter shows at offset + 1 of its 2-byte slot). Accept only a
candidate that is **unique at that depth** and whose source signature agrees; if two remain, leave
it `sub_` and record both names. Witness: the matcher's own printed table (address, `file:line`,
signature, slots, calls, the tie-break evidence) and the lowered `sub_` count after landing.

### Step 2 — the 26 `.S` entries

Assembly objects (`startup.o`, `memory.o`, `processor.o`, `vectors.o`, `vdi_blit.o`,
`vdi_tblit.o`, `rwa.o`, `natfeat.o`, `vdi_asm.o`, `gemdosif.o`) have no C prototype. Map a local
label only by its **source order between the surrounding global symbols and the instruction
shape** from the `.S` sources in `roms/emutos-1.4/src`, never by address order alone; accept only a
unique, shape-agreeing candidate. Anything else stays `sub_` with the reason. Witness: the accepted
names in `FunctionRenames` / `STATIC_C_FUNCTIONS` and the unchanged reasons for the refused ones.

### Step 3 — the 13 no-evidence heads and the 31 no-candidate heads

The 13 have 0 slots, 0 calls, 0 data symbols, 0 strings: resolve them through a **matched caller's
callees** (the route that named `_conout`, `_fs_pspec`, `_cnx_put` in #623), keeping the reason
when the caller is itself unnamed. The 31 no-candidate heads are inlined helpers or hand-written
assembler whose bodies do not fit any source function: revisit the ones whose object source has
inlined or macro-expanded helpers and record why the rest stay `sub_`. Witness: the named entries
and the per-head reason table in the record.

### Step 4 — the slots and the views (separable slices; land only what the evidence carries)

- **`arg_XX` body slots and positional head parameters**: every accepted head names the slots
  its source signature fixes; the 53 continuation bodies follow their owner's names. Witness:
  `check-machine-vocabulary` row `named stack slots`, `arg_ slots` and `rows` moved together.
- **`d_` views**: 432 pieces, 73 467 B. Start with the **82 printable** views (runs matched against
  source strings) and the **53 zero** views (fixed-size tables), then the **297 other** where a
  caller's evidence fixes the type; declare each with a name and size over the same extent (view
  bytes are the manifest's, so `compile --verify` stays the gate). A new struct type must be added
  to **both** dictionaries — `STRUCT_SIZES` in `scripts/census-emutos-unknown.py` and `dataSizes`
  in `tools/validation-harness/CheckMachineVocabulary.cs` — or both silently skip the declaration.
  Witness: census `named / d_ views` counts and the `check-machine-vocabulary` pieces row.
- **551 raw `(sp + 0x…)` accesses**: only where the stack motion becomes statically known; leave
  the rest as the record's reason (a computed adjustment, an `unlk`, a trap frame word below
  `sp + 4`).

### Step 5 — land the names

Add each accepted match to `STATIC_C_FUNCTIONS` in `scripts/derive-emutos-source.py` (address,
source file, function name; the evidence in the row comment, same style as the 104 existing rows),
run the generator, rebuild the artifact, and move every pin in one pass: `CheckEmutosReversible.cs`
(sizes, shas, bytes, statements/tiers/functions), `CheckMachineVocabulary.cs` (the `sub_` / `run_`
/ slot / pieces counts, the new pass rows), `roms/emutos-1.4/etos256uk-reversec/README.md`,
`src/TheST.Emulator/TheST.Emulator.csproj` comment, `design/analysis-toolchain.md` §5.5,
`roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and `schemas/19-stack-slots.svg`,
`20-residue-census.svg`, `22-source-pipeline.svg`.

Witnesses: the generator's own line (`functions`, `parameter rows`), the `sub_` head count over
the shipped `project.json` (165 → lower, stated), `arg_XX` (332 → lower), `d_` views (432 →
lower) via `scripts/census-emutos-unknown.py`, `REBUILD-IDENTICAL` over two
`scripts/build-emutos-reversec.sh` runs, `compile --verify` `equal: true`, and every document
count above in one commit.

## 5. the bar to reproduce

Tooling-only ticket: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end to end (say so in the record).

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| harness project built Debug and Release (`--no-incremental` before quoting) | both succeed |
| `check-reversec` | 185 ok (plus any new fixtures) |
| `check-emutos-reversible` | 18 ok, pins moved together if the artifact moves |
| `check-emutos-step` | 18 ok |
| `check-machine-vocabulary` | 21 ok (plus this pass's rows) |
| `check-lowering-table` | 17 ok |
| `check-citations` | 22 ok (0 unresolved) |
| `check-st-calls` | 48 ok |
| `python3 scripts/check-emutos-continuations.py` | `continuations PASS` |
| `python3 scripts/census-emutos-unknown.py` | `residue census PASS` |
| `scripts/check-layers.sh` | `PASS — Host → Emulator → Machine, no edge up` |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<body\|unpacked\|rickdat\|rickprg> && ./verify` | `"equal":true` (`ANALYSIS_CLI` = the worktree CLI) |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `analysis-cli compile --verify project.json` | `equal: true` |

## 6. traps

1. **Regenerating the artifact mid-session changes the project the matcher reads.** Copy the base
   `project.json` to `/opt/data/cache/scratch-690/` before matching (or read it from `git show`);
   #623's matcher collapsed from 60 candidates to 2 when run on the regenerated project.
2. **Count heads, not `sub_`-prefixed names.** 189 head names start `sub_`: the 165 unnamed heads
   plus 24 continuation heads named `<sub_owner>_cont`. The `check-machine-vocabulary` row
   (`sub 165, run 2`) is the authority.
3. **The 16 object-scoped candidates are a ruling, not a guess.** Ask the owner before adding them;
   the ticket's tree-wide uniqueness rule is what left them `sub_`, and accepting
   translation-unit scope changes the rule for every future pass.
4. **A header static inline is emitted as a copy in many objects.** `include/string.h:38`
   `static __inline__ strcpy` produced 14 `sub_` heads; a body-shape test for a copy loop alone
   also catches `find_executable` — require empty observed evidence (no calls, data, strings or
   static names) before calling a head a `strcpy` copy.
5. **Macro expansion needs both kinds of identifier.** Plain `.sym` identifiers (`phystop`) and
   nested call names (`conout` → `Bconout` → `jmp_bios`) must both be kept; keeping generic macro
   locals floods every function and turns unique matches ambiguous.
6. **Object order is not source order.** In `floppy.o` all static functions are emitted before the
   first global symbol (`flopcmd`, `floppy.c:1532`, at `0xE05952`, before `flop_hd_init`, line 306);
   the `.sym` marker scopes the translation unit, not the neighbourhood.
7. **A `char`/`UBYTE` parameter is observed at the low byte of its word slot** (`u8 arg_05 @ sp + 5`
   for a source parameter at entry offset 4); map offset + 1 for width 1.
8. **The generator is the only writer of `EmutosSourceNames.cs`.** Run
   `scripts/derive-emutos-source.py` twice and diff (idempotent); never hand-edit the table; never
   let the generator read the project it feeds (a bootstrap loop). `validate.sh` reruns it and
   diffs the file.
9. **A harness build can be stale while it prints new counts.** Rebuild
   `tools/validation-harness/validation-harness.csproj` with `--no-incremental` after editing it
   before quoting an `ok` count.
10. **Guide citations:** backticked `sub_` (a lowercase identifier with `_`) is a symbol mention and
    fails when the project has no such symbol; write `sub_` unbackticked in prose. SVG files are
    not scanned; figure captions are.
11. **A new named data piece moves the census counts only when the two dictionaries agree.** Add a
    struct type to `STRUCT_SIZES` in `scripts/census-emutos-unknown.py` **and** `dataSizes` in
    `CheckMachineVocabulary.cs`; without it both silently skip the declaration (485 → 484 pieces
    in #654).
12. **`run_` heads are not static C candidates.** The 143 continuations are named `<owner>_cont`,
    the 2 `run_` are shared tails; leave them to `scripts/check-emutos-continuations.py`.
13. **Never map unnamed entries by address order**, and accept a name only when the signature
    agrees with the observed entry-offset slots and the calls agree with the body.
14. **Tooling-only ticket:** do not touch `src/TheST.Machine`; no `scripts/validate.sh` end to end.

## 7. reading list

- Issue **#690**; **`docs/handoffs/the-st-623-after-emutos-sub-names.md`** (the residue's own
  classification, the matcher's evidence depth, the traps that were real) and the closing brief
  **`the-st-623-emutos-sub-names.md`**.
- `docs/handoffs/the-st-624-byte-views-and-flag-names.md` (§3 residue accounting),
  `the-st-622-after-emutos-residue.md` and `the-st-622-after-unknown-data.md`.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `AddressLiterals`); `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`
  (`Parameters`, `FunctionRenames`, `TryParameterView`); `scripts/check-emutos-continuations.py`;
  `scripts/census-emutos-unknown.py`.
- `roms/emutos-1.4/etos256uk.sym` (object markers), `roms/emutos-1.4/src/` (the C and `.S` sources),
  `roms/emutos-1.4/etos256uk.src`.
- `design/analysis-toolchain.md` §5.5 (the #614/#618/#622/#623/#624/#625/#636/#654 paragraphs);
  `roms/emutos-1.4/etos256uk-reversec/README.md`;
  `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
