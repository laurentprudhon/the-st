# #690 — the EmuTOS names residue after the fourth sitting: the handoff for the remainder

> **Brief for the next sitting.** Re-taken 2026-12-29 after the fourth sitting (the last 55
> C-object heads named; the `cmdparse.o` marker seed-filtered). On `main` at the #714 landing
> (`bde1fd1f` was the branch base; the fourth-sitting commits are `04f7b913` code, `7c02d453`
> harness). The worktree `/opt/data/the-st-wt/690-emutos-names-residue` **exists — do not create
> one**; `git fetch origin && git merge --ff-only origin/main` first. Ticket **#690**, open,
> assigned. The landed slices and the measurements are in
> `docs/handoffs/the-st-690-after-residue-fourth-sitting.md` (fourth sitting),
> `the-st-690-after-residue-third-sitting.md` (third), `the-st-690-after-emutos-names-residue.md`
> (the first two) and `the-st-714-after-rodata-seed.md` (#714).

## 1. the ticket and the small alternative

The pass reads #623's residue of the shipped EmuTOS reversible C. Four sittings named **161** of
the 165 `sub_` heads (45 + 61 + 55), and #714/#690 stopped six `T` rows on data seeding code. The
shipped tree now carries **0 `sub_` heads + 2 shared `run_` tails**, **137 body `arg_XX` slots**
(1 772 named of 1 909), 156 `out`/`inout` parameters in 94 heads, 25 read-only `in` parameters in
23 heads with 27 byte views, 551 raw `(sp + 0x…)` accesses and **428 `d_` views (73 533 B)**.

What is left, in the order it costs:

1. **The 137 `arg_XX` slots** (Step 1): 62 in `.S` functions (a local label has no C prototype —
   only a source label + stack layout could name them, leave them), 53 in continuation bodies
   (follow the owner's source signature through the branch that starts the run), 22 beyond the
   parameters or in named helpers (variadics, outgoing args, header macros). No `arg_XX` sits in
   an unnamed `sub_` head any more.
2. **The `d_` views** (Step 2): 428 views over 73 533 B — 81 printable (3 980 B), 52 zero (107 B),
   295 other (69 446 B), no in-image pointer table. Untouched so far.
3. **The 551 raw `(sp + 0x…)` accesses** (Step 3): untouched; name a slot only where the stack
   motion is statically known.

The small alternative: take **one slice** — the `d_` views' printable (81) and zero (52) classes,
or the 53 continuation `arg_XX` slots of one owner, or the 22 beyond/other slots — land it with
its witness, and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st-wt/690-emutos-names-residue
git fetch origin && git merge --ff-only origin/main     # a sibling may have landed
git log --oneline -3                                     # 04f7b913 code, 7c02d453 harness
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build TheST.sln -c Release 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 25 ok (row `sub 0, run 2`)
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok (artifact pins)
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok (re-run alone on a loaded host)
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
`scripts/validate.sh` end to end). The last line copies the **current** project (0 `sub_` heads,
428 `d_` views) the matcher reads; never run a matcher against the worktree's project after a
regeneration has landed (trap 1).

## 3. what the tree hands you

Artifact after the fourth sitting (`04f7b913`): `project.json` **3 978 487 B** sha256
`843cbd7e160a2d291fa28fff509f46087d63ab975a1fe66caeb7d4d593bede05`; `project.json.gz` **842 707 B**
sha256 `0c4b298039185b753e3b00858d89b13c27da48f5b021611fbad545adfb5beafa`; `compile --verify`
`equal: true`. Census: 53 218 instructions (tier 1 24 515 / tier 2 28 218 / tier 3 485), 52 868
statements, 1 276 functions, 172 772 code / 89 372 data / 88 030 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | after the fourth sitting | where |
|---|---|---|
| `sub_` heads | **0 `sub_` + 2 `run_`** (every EmuTOS head source-named) | shipped `project.json`; `check-machine-vocabulary` row `sub 0, run 2` |
| body stack slots | **1 909 = 1 772 named + 137 `arg_XX`**: 62 in `.S` functions, 53 in continuation bodies, 22 beyond/other, 0 in `sub_` heads | `project.json`; README |
| head parameters | 94 heads carry **156 `out`/`inout`** parameters; 23 heads carry 25 read-only `in` parameters (27 `<param>_b<k>` byte views) | same |
| raw sp accesses | **551** raw `(sp + 0x…)` accesses (unchanged) | same |
| placed data | 483 pieces = **55 named (15 839 B) + 428 `d_` views (73 533 B)**; views: other 295 / 69 446 B, printable 81 / 3 980 B, zero 52 / 107 B, pointer table 0 | `scripts/census-emutos-unknown.py` |
| the generator | `EmutosSourceNames.cs`: **1 129 functions, 1 978 parameter rows**, 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` **239** rows, `ASM_LABELS` **26** rows (`.S` local labels, no parameter rows), `FunctionRenames` **266**; idempotent | `scripts/derive-emutos-source.py` |
| the continuation checker | 142 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 185 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **25**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`
(`/opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg>`,
`ANALYSIS_CLI` pointed at the worktree CLI), `src/TheST.Machine` diff empty.

Rules the fourth sitting settled (in `references/emutos-source-names.md`, "The last C-object
heads"):

- **A jump-table switch leaves no call edges in `uses()`** (`do_viewmenu`): decode the signed-word
  table from the raw ROM bytes and read each case against the source.
- **An earlier name can be wrong in the first slot** (`0xE07144` was `ata_identify`, not
  `ata_request_sense`): check the body before reusing a signature.
- **Header static-inline copies** (`include/gemdos.h` `dos_sdta`) are rows with the header path.
- **A `T` marker on string literals** (`cmdparse.o`) is recognised from the bytes; add the address
  to `DataOnlyAddresses`, and the merged view may start before it (`d_00E3E53E[78]`).
- **Duplicate source names in two objects** take the emitter's address-order suffix
  (`_bios_conws` / `_bios_conws_2`); `TryFunctionName` returns the raw base name for both.
- **Adding signatures with `in` parameters grows the byte-view counts** — re-measure every pinned
  count from the regenerated project.

The third sitting's rules still stand: an `.S` label is named by source order between the
surrounding globals + instruction shape; twins resolve on the body; the owner's ruling accepts
object-scoped candidates unique in the object's `.c` source at the evidence depth.

## 4. the work, in order, with its witness

### Step 1 — the 137 `arg_XX` slots (read-only evidence first)

Read the branch project snapshot and the source tree. Scratch matchers from the earlier sittings
live in `/opt/data/cache/scratch-690/` (`match690.py`, `parse_proj.py`, `body1.py`, `residue.json`;
`base-project.json` is the snapshot to copy per §0).

- **53 slots in continuation bodies**: a continuation `<owner>_cont` starts at the branch into it;
  the owner's source parameter slots (once named in the head or its entry body) carry into the
  continuation. Read the owner's signature and the branch site (`scripts/check-emutos-continuations.py`
  lists the owners), add the `Parameters` rows the owner's source fixes, regenerate and confirm
  the continuation's slots were named. Do not name a slot the continuation only reaches after a
  stack adjustment that changes the offset.
- **22 slots beyond/other**: variadic functions (`printf`-style `sp + 8`, …), outgoing call
  arguments, and header-inline helpers. Match the call site's source signature and argument order;
  a slot that is an outgoing argument after pushes is not a parameter.
- **62 slots in `.S` functions**: leave them (no C prototype; only a `.S` source label + explicit
  stack layout could name them, and that is a reading not yet done).
- **No `arg_XX` naming from `.S` labels**, and never map unnamed slots by address order.

Witness: the lowered `arg_XX` count in `check-machine-vocabulary` row `named stack slots` /
`arg_ slots` / `rows` moved together; the per-owner table in the record.

### Step 2 — the `d_` views (separable slices; land only what the evidence carries)

- 428 views over 73 533 B. Start with the **81 printable** views (runs matched against source
  strings) and the **52 zero** views (fixed-size tables), then the **295 other** where a caller's
  evidence fixes the type; declare each with a name and size over the same extent (view bytes are
  the manifest's, so `compile --verify` stays the gate).
- A new struct type must be added to **both** dictionaries — `STRUCT_SIZES` in
  `scripts/census-emutos-unknown.py` and `dataSizes` in
  `tools/validation-harness/CheckMachineVocabulary.cs` — or both silently skip the declaration.
- A `T` row on data stays an `EmutosRomData` entry, never a function name; a new one goes to
  `DataOnlyAddresses` or `Objects`.
- Witness: census `named / d_ views` counts and the `check-machine-vocabulary` pieces row.

### Step 3 — the 551 raw `(sp + 0x…)` accesses

Only where the stack motion becomes statically known; leave the rest as the record's reason (a
computed adjustment, an `unlk`, a trap frame word below `sp + 4`).

### Step 4 — land the names

Add each accepted C row to `STATIC_C_FUNCTIONS` in `scripts/derive-emutos-source.py` (address,
source file, function name; evidence in the row comment); an `.S` label goes to `ASM_LABELS`.
Run the generator, rebuild the artifact, and move every pin in one pass:
`CheckEmutosReversible.cs` (sizes, shas, bytes, statements/tiers/functions),
`CheckMachineVocabulary.cs` (the `sub_` / `run_` / slot / pieces counts, the new pass rows),
`roms/emutos-1.4/etos256uk-reversec/README.md`, `src/TheST.Emulator/TheST.Emulator.csproj`
comment, `design/analysis-toolchain.md` §5.5, `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md`,
`07-the-trap-interface.md` and `schemas/19-stack-slots.svg`, `20-residue-census.svg`,
`21-rom-partition.svg`, `22-source-pipeline.svg`, and the skill copy
`.hermes/skills/the-st-analysis-toolchain/references/emutos-source-names.md` (+ the profile copy).

**Regenerate the artifact, then rebuild `TheST.sln` (Debug and Release) before quoting checks**:
`TheST.Emulator` embeds `project.json.gz` at build time, so a stale binary passes the embedded
census row against the old bytes.

Witnesses: the generator's own line (`functions`, `parameter rows`), `arg_XX` (137 → lower),
`d_` views (428 → lower) via `scripts/census-emutos-unknown.py`, `REBUILD-IDENTICAL` over two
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
| `check-machine-vocabulary` | 25 ok (plus this pass's rows) |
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
   The `check-machine-vocabulary` row (`sub 0, run 2`) is the authority.
3. **The owner's ruling is settled for object-scoped candidates**: unique inside the object's `.c`
   source at the evidence depth is enough; twins inside one object still disqualify each other, and
   a candidate with no required names matches any head with the same slots — read the body
   (`byteswap` at 0xE040D0 stayed the false lead; its body is `VALID_PARTITION`).
4. **A header static inline is emitted as a copy in many objects.** `include/string.h:38`
   `static __inline__ strcpy` produced 14 `sub_` heads; a body-shape test for a copy loop alone
   also catches `find_executable` — require empty observed evidence before calling a head a
   `strcpy` copy. `include/gemdos.h` `dos_sdta` kept one copy at `0xE2FC30`.
5. **Macro expansion needs both kinds of identifier.** Plain `.sym` identifiers (`phystop`) and
   nested call names (`conout` → `Bconout` → `jmp_bios`) must both be kept; the macro table is
   global across headers (`kprint.h`, `dma.h`, `biosbind.h`), and each macro can have several
   definitions under `#if` — union them (`KINFO` is `kprintf args` in one and `NULL_FUNCTION()`
   in the other).
6. **Object order is not source order.** In `floppy.o` all static functions are emitted before the
   first global symbol (`flopcmd`, `floppy.c:1532`, at `0xE05952`, before `flop_hd_init`, line
   306); the `.sym` marker scopes the translation unit, not the neighbourhood.
7. **A `char`/`UBYTE` parameter is observed at the low byte of its word slot** (`u8 arg_05 @ sp + 5`
   for a source parameter at entry offset 4); map offset + 1 for width 1. A named parameter in the
   head sits at the slot offset itself, and its `<param>_b<k>` bytes are views — exclude
   `_b<k>` names from the slot set.
8. **The generator is the only writer of `EmutosSourceNames.cs`.** Run
   `scripts/derive-emutos-source.py` twice and diff (idempotent); never hand-edit the table; never
   let the generator read the project it feeds. `validate.sh` reruns it and diffs the file.
9. **A harness build can be stale while it prints new counts.** Rebuild
   `tools/validation-harness/validation-harness.csproj` with `--no-incremental` after editing it
   before quoting an `ok` count.
10. **Guide citations:** backticked lowercase identifiers with `_` are symbol mentions and fail when
    the project has no such symbol; write `sub_` / `run_` / `d_` unbackticked in prose, backtick
    the project spelling of a renamed symbol (`_get_fdc_reg`, not `get_fdc_reg`), do **not**
    backtick a file name like `vdi_gdp` or `cli/cmdparse.c` unless it is in the vocabulary, and do
    not backtick an interior data address (`0xE3E540` fails; an address token must resolve to a
    declaration, object, token or range base). SVG files are not scanned; captions are.
11. **A new named data piece moves the census counts only when the two dictionaries agree.** Add a
    struct type to `STRUCT_SIZES` in `scripts/census-emutos-unknown.py` **and** `dataSizes` in
    `CheckMachineVocabulary.cs`; without it both silently skip the declaration.
12. **`run_` heads are not static C candidates.** The 142 continuations are named `<owner>_cont`,
    the 2 `run_` are shared tails; leave them to `scripts/check-emutos-continuations.py`.
13. **Never map unnamed entries by address order**, and accept a name only when the signature
    agrees with the observed entry-offset slots and the calls agree with the body.
14. **Tooling-only ticket:** do not touch `src/TheST.Machine`; no `scripts/validate.sh` end to end.
15. **A statement parser that splits at column-0 lines loses every body past its first `L_…:`**
    label. Read a function head `@ 0xADDR {` to the closing `}` at column 0.
16. **The constants check is a score, not a filter**: the compiler rewrites arithmetic into magic
    multipliers (`mulu #0xCCCD`) and shifts; a constant match can point at an inlined callee. Read
    the body.
17. **Compile-time constant-propagation clones have no param slot**: a static function called with
    constants (`get_fdc_reg(FDC_CS)`, `gsx_setmb(far_bcha, far_mcha, &drwaddr)`, `find_pos`
    folding `str` to `D.g_tmpstr`, `set_mouse_form` folding `dst` to `&mouse_cdb`, `sh_draw`'s
    `clear` flag) is emitted parameter-less — match it on the constants it writes.
18. **A red `check-emutos-step` budget row on a busy host is the host** (re-run alone before
    reading it as a regression).
19. **A `T` row on data seeds no function — since #714 it is an `EmutosRomData` entry, not a
    name.** A new one goes to `DataOnlyAddresses` (a string literal, a name table, a resource word,
    the cmdparse message literals, the zero tail — its bytes stay a view) or to `Objects` (a named
    source record, e.g. the GEM_MUPB struct); do not filter by name or by a terminator trial: 7 of
    the 16 markers whose run does not reach a terminator seed real code (`_detect_cpu` at
    `processor.o`).
20. **A renamed head rewrites `uses()` in its callers** — grep `tools/` for the old `sub_` names
    when renaming; duplicate source names take an address-order suffix in the project
    (`_bios_conws_2`) while `TryFunctionName` returns the raw base name.
21. **Never blanket-replace a count across documents or hashes**: a `241` → `233` replace corrupts
    the image sha256 `3bfdc561…2aca241015…`; patch hashes whole.
22. **The embedded project is read at build time.** After regenerating `project.json.gz`, rebuild
    `TheST.sln` Debug and Release before quoting `check-emutos-reversible`'s embedded row.
23. **A guide edit can un-resolve a mention when a head is renamed** (the old `sub_00E0BE9E` in
    guide ch 12 was `_cursor_off`); re-run `check-machine-vocabulary`'s guide row after any guide
    edit and write generic `sub_` / `run_` / `d_` unbackticked.

## 7. reading list

- Issue **#690** (and #714, closed: the data seeds);
  **`docs/handoffs/the-st-690-after-residue-fourth-sitting.md`** (this sitting: the 55 names, the
  cmdparse marker, the witnesses), `the-st-690-after-residue-third-sitting.md`,
  `the-st-690-after-emutos-names-residue.md` and `the-st-623-after-emutos-sub-names.md`.
- `docs/handoffs/the-st-624-byte-views-and-flag-names.md` (§3 residue accounting),
  `the-st-622-after-emutos-residue.md` and `the-st-622-after-unknown-data.md`.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `ASM_LABELS`, `AddressLiterals`);
  `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs` (`Parameters`, `FunctionRenames`,
  `TryParameterView`); `scripts/check-emutos-continuations.py`; `scripts/census-emutos-unknown.py`;
  `src/TheST.Emulator/Analysis/Annotations/TrapTable.cs` (the OS-call sugar names);
  `src/TheST.Emulator/Analysis/ReverseC/EmutosRomData.cs` (`DataOnlyAddresses`, `Objects`).
- `roms/emutos-1.4/etos256uk.sym` (object markers, symbol types), `roms/emutos-1.4/src/` (the C and
  `.S` sources), `roms/emutos-1.4/etos256uk.src`.
- `design/analysis-toolchain.md` §5.5 (the #614/#618/#622/#623/#624/#625/#636/#654/#690
  paragraphs); `roms/emutos-1.4/etos256uk-reversec/README.md`;
  `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Skill `the-st-analysis-toolchain`, `references/emutos-source-names.md` → "The deeper matcher
  (#690)", "The residue after #690" and "The last C-object heads".
