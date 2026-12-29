# #690 — the EmuTOS names residue after the third sitting: the handoff for the remainder

> **Brief for the next sitting.** Re-taken 2026-12-28 after #714 (the data-seed fix): on `main` at
> the #714 landing (`cfdb75f7`, PR #722; code `bb2d3ebc`, harness `3b8b7761`). The third sitting (61
> heads named: 26 `.S` local labels, 35 static C functions) ran on branch `690-emutos-names-residue`
> and merged as `5d4d1eb1` (#715). The worktree `/opt/data/the-st-wt/690-emutos-names-residue` **exists — do not
> create one**; `git fetch origin && git merge --ff-only origin/main` first (a sibling may have
> landed; #714's merge is not in that worktree yet). Ticket **#690**, open, assigned. The landed
> slices and the measurements are in `docs/handoffs/the-st-690-after-residue-third-sitting.md`
> (the third sitting), `docs/handoffs/the-st-690-after-emutos-names-residue.md` (the first two) and
> `docs/handoffs/the-st-714-after-rodata-seed.md` (#714).

## 1. the ticket and the small alternative

The pass reads #623's residue of the shipped EmuTOS reversible C. Three sittings named **106** of
the 165 `sub_` heads (45 + 61), and #714 stopped three `T` rows on data seeding code. The shipped
tree now carries **56 `sub_` heads + 2 shared `run_` tails**, **233 body `arg_XX` slots** (1 676
named of 1 909), 156 `out`/`inout` parameters in 94 heads, 551 raw `(sp + 0x…)` accesses and 430
`d_` views (73 467 B).

What is left, in the order it costs:

1. **The 56 remaining `sub_` heads** (Step 1): all C-object heads — the big clusters are
   `desk/deskdir.c` 6, `bios/ide.c` 5, `desk/desksupp.c` 5, `bdos/fsdir.c` 2, `bios/serport.c` 3,
   and pairs/singles in `vdi_fill`, `vdi_mouse`, `gemgsxif`, `console`, `disk` (incl. the standing
   false `byteswap` lead at 0xE040D0), `ikbd`, `deskins`, `fsio`, `kpgmld`, `osmem`, `clock`,
   `screen`, `vdi_col`, `vdi_esc`, `vdi_gdp`, `vdi_input`, `vdi_raster`, `vdi_text`,
   `vdi_textblit`, `gemfslib`, `geminit`, `gemobed`, `gemshlib`, `deskact`, `deskapp`, `deskmain`,
   `doprintf`, `string`, `cmdedit`, `cmdmain`, `cmdparse`, `cmdutil`. The three `T` markers on
   rodata (`0xE08C98`, `0xE0A580`, `0xE3AC28`) stopped seeding code in #714 (and so did the
   GEM_MUPB record at `0x00E3EC2C` and the zero tail at `0x00E3EC38`); they are no longer heads.
2. **The 233 `arg_XX` slots** (Step 2): 97 in the 56 unnamed heads, 62 in `.S` functions (a local
   label has no C prototype — only a source label + stack layout could name them, leave them),
   51 in continuation bodies, 23 beyond the parameters or in named functions.
3. **The `d_` views and the raw sp accesses** — 430 `d_` views (73 467 B), 551 raw `(sp + 0x…)`
   accesses, untouched so far.

The small alternative: take **one slice** — the `d_` views' printable (82) and zero (53) classes,
or the `deskdir`/`desksupp` cluster, or the no-candidate heads of one file — land it with its
witness, and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st-wt/690-emutos-names-residue
git fetch origin && git merge --ff-only origin/main     # a sibling may have landed
git log --oneline -3                                     # 5b1d6d44 code, ca3126bb harness
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build TheST.sln -c Release 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 24 ok (row `sub 56, run 2`)
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok (artifact pins)
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok (71 s of 120 s on a loaded host — re-run alone)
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
`scripts/validate.sh` end to end). The last line copies the **current** project (56 `sub_` heads)
the matcher reads; never run a matcher against the worktree's project after a regeneration has
landed (trap 1).

## 3. what the tree hands you

Artifact after #714 (`bb2d3ebc`): `project.json` **3 981 231 B** sha256
`d707456daed8ff05a7f7965cee983839eb16fc504fbbd9e68fce83a9d42377ac`; `project.json.gz` **843 107 B**
sha256 `7fb86553e64c3cc1170160a52e426a32cbd725cb0539cb5de6c4aeab5de6dedc`; `compile --verify`
`equal: true`. Census: 53 248 instructions (tier 1 24 525 / tier 2 28 238 / tier 3 485), 52 898
statements, 1 277 functions, 172 838 code / 89 306 data / 88 035 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | after #714 | where |
|---|---|---|
| `sub_` heads | **56 `sub_` + 2 `run_`** (106 named by #690 across three sittings) | shipped `project.json`; `check-machine-vocabulary` row `sub 56, run 2` |
| body stack slots | **1 909 = 1 676 named + 233 `arg_XX`**: 97 in the 56 unnamed heads, 62 in `.S` functions, 51 in continuation bodies, 23 beyond/other | `project.json`; README |
| head parameters | 94 heads carry **156 `out`/`inout`** parameters; 19 heads carry 21 read-only `in` parameters (23 `<param>_b<k>` byte views) | same |
| raw sp accesses | **551** raw `(sp + 0x…)` accesses (unchanged) | same |
| placed data | 485 pieces = **55 named (15 839 B) + 430 `d_` views (73 467 B)**; views: other 295 / 69 446 B, printable 82 / 3 912 B, zero 53 / 109 B, pointer table 0 | `scripts/census-emutos-unknown.py` |
| the generator | `EmutosSourceNames.cs`: **1 074 functions, 1 877 parameter rows**, 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` **184** rows, `ASM_LABELS` **26** rows (`.S` local labels, no parameter rows), `FunctionRenames` **211**; idempotent | `scripts/derive-emutos-source.py` |
| the continuation checker | 143 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 185 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **24**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`
(`/opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg>`,
`ANALYSIS_CLI` pointed at the worktree CLI), `src/TheST.Machine` diff empty.

Two rules the third sitting settled (both in `references/emutos-source-names.md`, "The residue
after #690"):

- **An `.S` local label is named by source order between the surrounding globals + the instruction
  shape at the head**, never by address order; the generator's `ASM_LABELS` carries them. A
  `movec`/`pmove` word cuts the run and a `move.l #handler,vector` install seeds its target, so
  the head sits at the label the source's prose does not mention (`vbr_ok`, `cache_done`,
  `not_falcon`, `resetvec`… dump the bytes when a label looks a word off).
- **Twins resolve on the body**: two heads with the same slots and the same candidate list are
  usually two different functions (`ide_device_type`/`get_disk_size`, `get_ciconblkptr`/`rs_sglobe`,
  `w_getxptr`/`w_adjust`, `gem_if0`/`gem_if`); read the struct stride, the constant compared, the
  call made. The owner's ruling on object-scoped candidates still stands.

## 4. the work, in order, with its witness

### Step 1 — the remaining 56 heads (read-only evidence first)

Read the branch project snapshot and the source tree. The first and second sittings' matchers are
in `/opt/data/cache/scratch-690/` (`match690.py`, `parse_src.py`, `parse_proj.py`, `deep2.py`,
`list_residue.py`; `base-project.json` is the snapshot to copy per §0); re-derive from
`references/emutos-source-names.md` ("The deeper matcher (#690)" and "The residue after #690").
The head classes left, re-measured on `ca3126bb`:

- **The 56 C-object heads**: most have no source candidate under the strict matcher — inline helpers
  whose caller was named, hand-written assembler inside a `.c` object, functions whose signature
  is built from macros the matcher does not expand, or twin candidates by signature. Read the
  body against the object's **unclaimed** static functions (`deskdir.c`'s 6 and `desksupp.c`'s 5
  are the largest clusters; `ide.c` has 5: `0xE069D0`, `0xE06C26`, `0xE06CA6`, `0xE06DDE`,
  `0xE07232`). `0xE040D0`'s `byteswap` lead stays rejected.
- The three `T` markers on rodata were #714, closed: they no longer seed code (`EmutosRomData`
  `DataOnlyAddresses`), do not reintroduce them.
- **No `arg_XX` naming from `.S` labels**: a local label has no C prototype (`_fix_trap` keeps its
  `arg_XX` slots).

Witness: the head read table (address, `file:line`, signature, slots, calls, the shape) and the
lowered `sub_` count after landing.

### Step 2 — the slots and the views (separable slices; land only what the evidence carries)

- **`arg_XX` body slots and positional head parameters**: 233 left (97 in the 59 unnamed heads,
  62 in `.S` functions, 51 in continuation bodies, 23 beyond/other). Every accepted head names the
  slots its source signature fixes; continuation bodies follow their owner's names.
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

Add each accepted C match to `STATIC_C_FUNCTIONS` in `scripts/derive-emutos-source.py` (address,
source file, function name; the evidence in the row comment, same style as the 184 existing rows);
an `.S` label goes to `ASM_LABELS` (address, file, line, label, evidence). Run the generator,
rebuild the artifact, and move every pin in one pass:
`CheckEmutosReversible.cs` (sizes, shas, bytes, statements/tiers/functions),
`CheckMachineVocabulary.cs` (the `sub_` / `run_` / slot / pieces counts, the new pass rows),
`roms/emutos-1.4/etos256uk-reversec/README.md`, `src/TheST.Emulator/TheST.Emulator.csproj`
comment, `design/analysis-toolchain.md` §5.5, `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md`,
`07-the-trap-interface.md` and `schemas/19-stack-slots.svg`, `20-residue-census.svg`,
`21-rom-partition.svg`, `22-source-pipeline.svg`, and the skill copy
`.hermes/skills/the-st-analysis-toolchain/references/emutos-source-names.md` (+ the profile copy).

Witnesses: the generator's own line (`functions`, `parameter rows`), the `sub_` head count over
the shipped `project.json` (56 → lower, stated), `arg_XX` (233 → lower), `d_` views (430 → lower)
via `scripts/census-emutos-unknown.py`, `REBUILD-IDENTICAL` over two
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
| `check-machine-vocabulary` | 24 ok (plus this pass's rows) |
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
2. **Count heads, not `sub_`-prefixed names.** Continuation heads `<owner>_cont` share the prefix.
   The `check-machine-vocabulary` row (`sub 56, run 2`) is the authority.
3. **The owner's ruling is settled for object-scoped candidates**: unique inside the object's `.c`
   source at the evidence depth is enough; twins inside one object still disqualify each other, and
   a candidate with no required names matches any head with the same slots — read the body
   (`byteswap` at 0xE040D0 is the standing false lead).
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
    fails when the project has no such symbol; write `sub_` unbackticked in prose, backtick the
    project spelling of a renamed symbol (`_get_fdc_reg`, not `get_fdc_reg`), and do **not**
    backtick a file name like `vdi_gdp` (it reads as a symbol mention and is unresolved) — write
    it plain. SVG files are not scanned; figure captions are.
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
    label.** Read a function head `@ 0xADDR {` to the closing `}` at column 0.
16. **The constants check is a score, not a filter**: the compiler rewrites arithmetic into magic
    multipliers (`mulu #0xCCCD`) and shifts; a constant match can point at an inlined callee. Read
    the body.
17. **Compile-time constant-propagation clones have no param slot**: a static function called with
    constants (`get_fdc_reg(FDC_CS)`, `gsx_setmb(far_bcha, far_mcha, &drwaddr)`,
    `set_default_desktop(&sh)`) is emitted parameter-less — match it on the constants it writes.
18. **A red `check-emutos-step` budget row on a busy host is the host** (71 s at load ~5 with four
    sibling gates, 134 s at load 9.6; budget 120 s). Re-run alone before reading it as a regression.
19. **A `T` row on data seeds no function — since #714 it is an `EmutosRomData` entry, not a
    name.** A new one goes to `DataOnlyAddresses` (a string literal, a name table, a resource word,
    the zero tail — its bytes stay a view) or to `Objects` (a named source record, e.g. the GEM_MUPB
    struct); do not filter by name or by a terminator trial: 7 of the 16 markers whose run does not
    reach a terminator seed real code (`_detect_cpu` at `processor.o`).
20. **A renamed head rewrites `uses()` in its callers** (`_ata_request_sense() uses(_ide_device_type,
    _ide_read)`) — grep `tools/` for the old `sub_` names when renaming.
21. **Never blanket-replace a count across documents or hashes**: a `241` → `233` replace corrupts
    the image sha256 `3bfdc561…2aca241015…`; patch hashes whole.

## 7. reading list

- Issue **#690** (and #714, closed: the data seeds); **`docs/handoffs/the-st-690-after-residue-third-sitting.md`**
  (this sitting: the 61 names, the twins table, the witnesses), **`the-st-690-after-emutos-names-residue.md`**
  (the 45 names, the ruling) and **`the-st-623-after-emutos-sub-names.md`** (the residue's classification).
- `docs/handoffs/the-st-624-byte-views-and-flag-names.md` (§3 residue accounting),
  `the-st-622-after-emutos-residue.md` and `the-st-622-after-unknown-data.md`.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `ASM_LABELS`, `AddressLiterals`);
  `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs` (`Parameters`, `FunctionRenames`,
  `TryParameterView`); `scripts/check-emutos-continuations.py`; `scripts/census-emutos-unknown.py`;
  `src/TheST.Emulator/Analysis/Annotations/TrapTable.cs` (the OS-call sugar names).
- `roms/emutos-1.4/etos256uk.sym` (object markers, symbol types), `roms/emutos-1.4/src/` (the C and
  `.S` sources), `roms/emutos-1.4/etos256uk.src`.
- `design/analysis-toolchain.md` §5.5 (the #614/#618/#622/#623/#624/#625/#636/#654/#690
  paragraphs); `roms/emutos-1.4/etos256uk-reversec/README.md`;
  `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Skill `the-st-analysis-toolchain`, `references/emutos-source-names.md` → "The deeper matcher
  (#690)" and "The residue after #690".
