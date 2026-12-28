# #690 — the EmuTOS names residue after #623: the handoff for the residue

> **Brief for the next sitting.** Written 2026-12-28 after the #690 pass (45 heads named in two
> sittings) on branch **`690-emutos-names-residue`** (`f3cf4740` harness, `7571f022` code,
> `bd78c5d3` docs), base `faadfc2f`; the first landing merged as `00ad9ee0` (#694), the second as
> `0ca042a4` (#713). The worktree
> `/opt/data/the-st-wt/690-emutos-names-residue` **exists — do not create one**; the branch is
> behind `main` (it sits on `12a2908a`): `git fetch origin && git merge --ff-only origin/main`
> first. Ticket **#690**, open, assigned. The landed slices and the measurements are in
> `docs/handoffs/the-st-690-after-emutos-names-residue.md`.

## 1. the ticket and the small alternative

The pass reads #623's residue of the shipped EmuTOS reversible C. Two sittings named **45** of
the 165 `sub_` heads: 29 on a deeper evidence matcher and 16 on the owner's ruling on
object-scoped candidates (accepted). The shipped tree now carries **120 `sub_` heads + 2 shared
`run_` tails**, **285 body `arg_XX` slots** (1 624 named of 1 909), 155 `out`/`inout` parameters
in 94 heads, 551 raw `(sp + 0x…)` accesses and 432 `d_` views (73 467 B).

What is left, in the order it costs:

1. **The 27 assembly `.S` entries** (Step 2): map a local label by source order between the
   surrounding global symbols and the instruction shape from the `.S` sources, never by address
   order alone.
2. **The remaining 93 C objects**: 63 with no source candidate under the strict matcher, 28
   ambiguous or twinned (including the `ide_device_type`, `rs_sglobe`, `gemwmlib` and `gem_if0`
   twins and `0xE040D0`'s false `byteswap` lead), 2 with no evidence. Resolve the no-evidence
   heads through a matched caller's callees; revisit the no-candidate heads for inlined helpers,
   constant-propagation clones and hand-written assembler.
3. **The slots, the views and the raw sp accesses** — 285 `arg_XX`, 432 `d_` views, 551 raw
   `(sp + 0x…)` accesses, untouched by the 45 names (the slots only inside the newly named
   bodies moved with their names).

The small alternative: take **one slice** — the 27 `.S` entries, or the `d_` views' printable
and zero classes, or the no-evidence heads — land it with its witness, and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st-wt/690-emutos-names-residue
git fetch origin && git merge --ff-only origin/main     # the branch sits on 12a2908a; main may be ahead
git log --oneline -3                                     # 7571f022 / f3cf4740 are the pass; the merge above
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build TheST.sln -c Release 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 22 ok
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok (70.6 s of 120 s; a load-9.6 host reads 134 s — re-run)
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
`scripts/validate.sh` end to end). The last line copies the **current** project (120 `sub_`
heads) the matcher reads; never run a matcher against the worktree's project after a regeneration
has landed (trap 1). A fresh worktree needs only the corpus symlinks `tests/680x0/mame` and
`tests/680x0/full` and `scripts/fetch-m68000-microcode.sh`; `roms/` is tracked.

## 3. what the tree hands you

Artifact at `f3cf4740`: `project.json` **4 039 864 B** sha256
`2aa832f583c3f4da2bd0ca31de3025485cfaccb73e2e32c20fd40704c75be259`; `project.json.gz` **846 739 B**
sha256 `8e988d60f6133277f46cbc6cac2d3320e0a7606eb8fd40e1c4373a63ab05d729`; `compile --verify`
`equal: true`. Census: 54 519 instructions (tier 1 25 794 / tier 2 28 240 / tier 3 485), 54 169
statements, 1 282 functions, 177 914 code / 84 230 data / 82 966 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | on `f3cf4740` | where |
|---|---|---|
| `sub_` heads | **120 `sub_` + 2 `run_`** (45 named by #690: 29 deeper matcher + 16 owner ruling) | shipped `project.json`; `check-machine-vocabulary` row `sub 120, run 2` |
| body stack slots | **1 909 = 1 624 named + 285 `arg_XX`**: 154 in the 120 unnamed heads, 69 in `.S` functions, 48 in continuation bodies, 14 beyond the parameters/other; 2 064 stack-slot declarations in all | `project.json`; README |
| head parameters | 94 heads carry **155 `out`/`inout`** parameters; 18 heads carry 20 read-only `in` parameters (22 `<param>_b<k>` byte views) | same |
| raw sp accesses | **551** raw `(sp + 0x…)` accesses (unchanged) | same |
| placed data | 485 pieces = **53 named (10 763 B) + 432 `d_` views (73 467 B)**; views: other 297 / 69 450 B, printable 82 / 3 908 B, zero 53 / 109 B, pointer table 0 (unchanged) | `scripts/census-emutos-unknown.py` |
| the generator | `EmutosSourceNames.cs`: **1 039 functions, 1 815 parameter rows**, 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` **149** rows, `FunctionRenames` **150**; idempotent | `scripts/derive-emutos-source.py` |
| the continuation checker | 143 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 185 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **22**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`
(`/opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg>`,
`ANALYSIS_CLI` pointed at the worktree CLI), `src/TheST.Machine` diff empty.

The **standing rule on object-scoped candidates** (the owner's ruling, 2026-12-28): a candidate
unique inside its object's `.c` source at the evidence depth — entry slots, the named functions
the body calls through macros and same-file static inlines, the data symbols it reads, string
literals — is enough evidence even when another translation unit has a same-signature function.
Twins inside one object still disqualify each other (a candidate matching two heads at the same
depth is neither's), and a candidate with no required names matches any head with the same slots
(read the body).

## 4. the work, in order, with its witness

### Step 1 — the remaining C objects (read-only evidence first)

Read the branch project snapshot and the source tree. The first sitting's scratch matcher (not
in the tree — rewrite from `references/emutos-source-names.md` in the `the-st-analysis-toolchain`
skill, "The deeper matcher (#690)") scored: entry-relative slots (`char`/`UBYTE` at offset + 1 of
the word slot), the named functions the body calls (transitively through same-file static
inlines and the source macros), referenced data symbols (annotations and tosvars enum names),
string literals, the OS-call sugars mapped back to their source macros (`bios_bconin` → `Bconin`,
from `TrapTable.cs`), and distinctive constants as a **score** (a filter reds nearly everything:
the compiler turns `%10`/`/10` into `mulu #0xCCCD`). Match **both ways**: the observed names must
be in the candidate's closure AND the candidate's required names must appear in the observed
`uses(...)`; a candidate with no required names matches any head with the same slots (`byteswap`
at 0xE040D0 was a false match until the body was read).

Residue to attack, re-measured on `f3cf4740`:

- **27 assembly `.S` entries** — `startup.o` 5 heads inside `_realmain` with no local label (vector
  install fragments), `memory.o` 3, `processor.o` 2, `vectors.o` 6, `vdi_blit.o` 5, `vdi_tblit.o` 1,
  `rwa.o` 1, `natfeat.o` 1, `vdi_asm.o` 1, `gemdosif.o` 1, plus `icons.o` `0xe3ac28` with no `.S`
  source. Map a local label only by its **source order between the surrounding global symbols and
  the instruction shape** from `roms/emutos-1.4/src`, never by address order alone; accept only a
  unique, shape-agreeing candidate.
- **28 ambiguous/twinned** — four candidates match two heads each (`0xE06A4E`/`0xE06C7E` →
  `ide_device_type`; `0xE26A26`/`0xE26AB8` → `rs_sglobe`; `0xE28664`/`0xE2887C` → a gemwmlib
  function; `0xE2CFD0`/`0xE2D010` → `gem_if0`), plus 19 strict ambiguities and `0xE040D0`'s false
  `byteswap` lead. For each twin pair read both bodies and the source to see which is which (the
  compiler's constant-propagation clones and twin wrappers are the usual cause); if both still
  fit, leave both `sub_` and record both names.
- **63 no source candidate** — inlined helpers, hand-written assembler, or functions whose
  signature/evidence does not fit any source function: revisit the ones whose object source has
  inlined or macro-expanded helpers; record why the rest stay `sub_`.
- **2 no evidence** — no slots/calls/data/strings: resolve through a matched caller's callees
  (the route that named `_conout`, `_fs_pspec`, `_cnx_put` in #623), keeping the reason when the
  caller is itself unnamed.

Witness: the matcher's own printed table (address, `file:line`, signature, slots, calls, the
tie-break evidence) and the lowered `sub_` count after landing.

### Step 2 — the slots and the views (separable slices; land only what the evidence carries)

- **`arg_XX` body slots and positional head parameters**: 285 left (154 in 120 unnamed heads, 69
  in `.S` functions, 48 in continuation bodies, 14 beyond the parameters/other). Every accepted
  head names the slots its source signature fixes; continuation bodies follow their owner's names.
  Witness: `check-machine-vocabulary` row `named stack slots`, `arg_ slots` and `rows` moved
  together.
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

### Step 3 — land the names

Add each accepted match to `STATIC_C_FUNCTIONS` in `scripts/derive-emutos-source.py` (address,
source file, function name; the evidence in the row comment, same style as the 149 existing
rows), run the generator, rebuild the artifact, and move every pin in one pass:
`CheckEmutosReversible.cs` (sizes, shas, bytes, statements/tiers/functions),
`CheckMachineVocabulary.cs` (the `sub_` / `run_` / slot / pieces counts, the new pass rows),
`roms/emutos-1.4/etos256uk-reversec/README.md`, `src/TheST.Emulator/TheST.Emulator.csproj`
comment, `design/analysis-toolchain.md` §5.5, `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md`,
`07-the-trap-interface.md` and `schemas/19-stack-slots.svg`, `20-residue-census.svg`,
`21-rom-partition.svg`, `22-source-pipeline.svg`.

Witnesses: the generator's own line (`functions`, `parameter rows`), the `sub_` head count over
the shipped `project.json` (120 → lower, stated), `arg_XX` (285 → lower), `d_` views (432 →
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
| `check-emutos-step` | 18 ok (a red budget row on a busy host is the host — re-run) |
| `check-machine-vocabulary` | 22 ok (plus this pass's rows) |
| `check-lowering-table` | 17 ok |
| `check-citations` | 22 ok (0 unresolved) |
| `check-st-calls` | 48 ok |
| `python3 scripts/check-emutos-continuations.py` | `continuations PASS` |
| `python3 scripts/census-emutos-unknown.py` | `residue census PASS` |
| `scripts/check-layers.sh` | `PASS — Host → Emulator → Machine, no edge up` |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg> && ./verify` | `"equal":true` (`ANALYSIS_CLI` = the worktree CLI) |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `analysis-cli compile --verify project.json` | `equal: true` |

## 6. traps

1. **Regenerating the artifact mid-session changes the project the matcher reads.** Copy the base
   `project.json` to `/opt/data/cache/scratch-690/` before matching (or read it from `git show`).
2. **Count heads, not `sub_`-prefixed names.** Names starting `sub_` include the continuation
   heads `<sub_owner>_cont`. The `check-machine-vocabulary` row (`sub 120, run 2`) is the
   authority.
3. **The owner's ruling is settled for object-scoped candidates** (see §3): unique inside the
   object's `.c` source at the evidence depth is enough; twins inside one object still disqualify
   each other, and a candidate with no required names matches any head with the same slots — read
   the body (`byteswap` at 0xE040D0 is the standing false lead).
4. **A header static inline is emitted as a copy in many objects.** `include/string.h:38`
   `static __inline__ strcpy` produced 14 `sub_` heads; a body-shape test for a copy loop alone
   also catches `find_executable` — require empty observed evidence before calling a head a
   `strcpy` copy.
5. **Macro expansion needs both kinds of identifier.** Plain `.sym` identifiers (`phystop`) and
   nested call names (`conout` → `Bconout` → `jmp_bios`) must both be kept; the macro table is
   global across headers (`kprint.h`, `dma.h`, `biosbind.h`), and each macro can have several
   definitions under `#if` — union them (`KINFO` is `kprintf args` in one and `NULL_FUNCTION()`
   in the other).
6. **Object order is not source order.** In `floppy.o` all static functions are emitted before the
   first global symbol (`flopcmd`, `floppy.c:1532`, at `0xE05952`, before `flop_hd_init`, line
   306); the `.sym` marker scopes the translation unit, not the neighbourhood.
7. **A `char`/`UBYTE` parameter is observed at the low byte of its word slot** (`u8 arg_05 @ sp + 5`
   for a source parameter at entry offset 4); map offset + 1 for width 1. A named parameter in
   the head sits at the slot offset itself, and its `<param>_b<k>` bytes are views — exclude
   `_b<k>` names from the slot set.
8. **The generator is the only writer of `EmutosSourceNames.cs`.** Run
   `scripts/derive-emutos-source.py` twice and diff (idempotent); never hand-edit the table; never
   let the generator read the project it feeds. `validate.sh` reruns it and diffs the file.
9. **A harness build can be stale while it prints new counts.** Rebuild
   `tools/validation-harness/validation-harness.csproj` with `--no-incremental` after editing it
   before quoting an `ok` count.
10. **Guide citations:** backticked `sub_` (a lowercase identifier with `_`) is a symbol mention and
    fails when the project has no such symbol; write `sub_` unbackticked in prose, and backtick
    the project spelling of a renamed symbol (`_get_fdc_reg`, not `get_fdc_reg`). SVG files are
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
15. **A statement parser that splits at column-0 lines loses every body past its first `L_…:`
    label.** The first matcher read half-bodies until this was fixed; read a function head
    `@ 0xADDR {` to the closing `}` at column 0 (monstersetdt only resolves with its full body).
16. **The constants check is a score, not a filter**: the compiler rewrites arithmetic into magic
    multipliers (`mulu #0xCCCD`) and shifts, so requiring observed ⊆ source constants reds nearly
    everything; a constant match can point at an inlined callee (`extract_date` for a body that is
    `_monstersetdt`). Read the body.
17. **Compile-time constant-propagation clones have no param slot**: a static function called with
    one constant (`get_fdc_reg(FDC_CS)`, `fdc_start_dma_read(1)`) is emitted as a parameter-less
    copy named after the source function.
18. **A red `check-emutos-step` budget row on a busy host is the host**: a load-9.6 box read
    134 s (the 17 other rows passed); the same tree at load 7.4 passed 18 ok in 70.6 s. Re-run
    alone before reading it as a regression.

## 7. reading list

- Issue **#690**; **`docs/handoffs/the-st-690-after-emutos-names-residue.md`** (the 45 names,
  the ruling, the residue re-measured, the false leads) and
  **`docs/handoffs/the-st-623-after-emutos-sub-names.md`** (the residue's classification).
- `docs/handoffs/the-st-624-byte-views-and-flag-names.md` (§3 residue accounting),
  `the-st-622-after-emutos-residue.md` and `the-st-622-after-unknown-data.md`.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `AddressLiterals`); `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`
  (`Parameters`, `FunctionRenames`, `TryParameterView`); `scripts/check-emutos-continuations.py`;
  `scripts/census-emutos-unknown.py`; `src/TheST.Emulator/Analysis/Annotations/TrapTable.cs`
  (the OS-call sugar names).
- `roms/emutos-1.4/etos256uk.sym` (object markers, symbol types), `roms/emutos-1.4/src/` (the C and
  `.S` sources), `roms/emutos-1.4/etos256uk.src`, `bios/dma.h` (the DMA struct behind the floppy
  register evidence).
- `design/analysis-toolchain.md` §5.5 (the #614/#618/#622/#623/#624/#625/#636/#654/#690
  paragraphs); `roms/emutos-1.4/etos256uk-reversec/README.md`;
  `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Skill `the-st-analysis-toolchain`, `references/emutos-source-names.md` → "The deeper matcher
  (#690)".
