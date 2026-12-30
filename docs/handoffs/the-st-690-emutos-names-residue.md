# #690 — the EmuTOS names residue after #724: the handoff for the remainder

> **Brief for the next sitting.** Re-taken 2026-12-30 after #729 (the stack-pointer offset across
> a run's boundary) and #690's sixth sitting (three assembly entries with a C prototype and the
> folded clone `_find_pos`). On `main` at the merge of PR #732 (`66138867`) and the sixth sitting's
> commit (`822996ea`); the fifth sitting's own notes were `21c4f350`;
> the #724 commits are `a4dc5457` code and its docs commit). The worktree
> `/opt/data/the-st-wt/690-emutos-names-residue` **exists — do not create one**;
> `git fetch origin && git merge --ff-only origin/main` first. Ticket **#690**, open. The landed
> slices and the measurements are in `docs/handoffs/the-st-724-after-stack-delta.md` (#724),
> `the-st-690-after-residue-fifth-sitting.md` (fifth sitting),
> `the-st-690-after-residue-fourth-sitting.md` (fourth),
> `the-st-690-after-residue-third-sitting.md` (third), `the-st-690-after-emutos-names-residue.md`
> (the first two) and `the-st-714-after-rodata-seed.md` (#714). A finding beside the ticket is
> **#729** (the deltas stop at a run boundary: blocks entered from another run stay raw, open).

## 1. the ticket and the small alternative

The pass reads #623's residue of the shipped EmuTOS reversible C. Five sittings named **161** of
the 165 `sub_` heads (45 + 61 + 55), #714/#690 stopped six `T` rows on data seeding code, the
fifth sitting named 8 continuation slots and 3 header-inline rows, #724 landed the stack-delta
pass (the emitter and the compiler carry the offset along a run's own CFG edges), #729 carried it
across a run's boundary (777 statements known, 10 raw accesses named, `_ide_rw`'s
`count`/`need_byteswap`, `_gsx_xline`'s `ptscount`, `_ata_identify`'s `dev`, `_ide_rw_cont`'s three
head parameters) and the sixth sitting named the three assembly entries with a C prototype
(`_run_calibration` `loopcount`, `_psetup` `p`/`codevalue`, `_normal_blit` `vars`/`src`/`dst`) and
the folded clone `_find_pos`'s `pos` (7 slots, `EXTRA_PARAMETERS` in the generator). The shipped tree
now carries **0 `sub_` heads + 2 shared `run_` tails**, **115 body `arg_XX` slots** (1 788 named
of 1 903), 140 `out`/`inout` parameters in 94 heads (123 named at their own width), 25 read-only
`in` parameters in 23 heads with 27 byte views, 557 raw `(sp + 0x…)` accesses and **428 `d_` views
(73 533 B)**.

What is left, in the order it costs:

1. **The 115 `arg_XX` slots** (Step 1): 59 in `.S`/assembly entries (42 with a `.S` location and
   17 libgcc/libc entries without one — no C prototype anywhere, leave them; the three assembly
   entries that had one took their names in the sixth sitting), 44 in continuation bodies
   (the owners' own frame locals at negative owner offsets — not source parameters; naming them
   is a source-local reading, not the `Parameters` table's), 12 beyond/other (5 printf wrappers'
   `va_list` area, `_wind_set`'s four varargs, `_fun_alert_merge`'s vararg, and 10 in entries
   without a `.src` location: `_run_calibration`, `_coma_start`, `_find_pos` `sp + 4`, `_psetup`,
   `_normal_blit`, `_gsx_xline`). No `arg_XX` sits in an unnamed `sub_` head.
2. **The `d_` views** (Step 2): 428 views over 73 533 B — 81 printable (3 980 B), 52 zero (107 B),
   295 other (69 446 B), no in-image pointer table. Untouched so far.
3. **The 557 raw `(sp + 0x…)` accesses** (Step 3): untouched; name a slot only where the stack
   motion is statically known — 16 of them are #729's (a block entered only from another run).
4. **#729, the deltas across a run boundary** (its own ticket, open): a function-group CFG (owner
   run + its `runOwner` continuations, per-run base subtracted) would recover `_ide_rw`'s `count`
   and `need_byteswap`, `_gsx_xline`'s `ptscount` and 19 positional head parameters, and the raw
   accesses in `L_00E079A2`/`L_00E21960` (#724 lost them: those blocks are entered from another
   run). #690 reads them only if #729 lands first.

The small alternative: take **one slice** — the `d_` views' printable (81) and zero (52) classes,
or one owner's frame locals in a continuation (a source-local reading) — land it with its witness,
and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st-wt/690-emutos-names-residue
git fetch origin && git merge --ff-only origin/main     # a sibling may have landed
git log --oneline -3                                     # 21c4f350 merge of #730
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build TheST.sln -c Release 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 27 ok (row `sub 0, run 2`)
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok (artifact pins)
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok (re-run alone on a loaded host)
$H check-reversec 2>&1 | tail -1              # PASS — 186 ok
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
115 `arg_XX`, 428 `d_` views) the matcher reads; never run a matcher against the worktree's project
after a regeneration has landed (trap 1).

## 3. what the tree hands you

Artifact after #729 and the sixth sitting (`822996ea`): `project.json` **3 977 948 B** sha256
`cc86567fdf7e6c905bee033431039b6133b5597e6c7e16fad07a136133debe32`; `project.json.gz` **842 495 B**
sha256 `04b071e56301e86a9689caed00f5acfb3caa199c0ec0151d20343c963c787746`; `compile --verify`
`equal: true`. Census: 53 218 instructions (tier 1 24 515 / tier 2 28 218 / tier 3 485), 52 868
statements, 1 276 functions, 172 772 code / 89 372 data / 88 030 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | after #724 | where |
|---|---|---|
| `sub_` heads | **0 `sub_` + 2 `run_`** (every EmuTOS head source-named) | shipped `project.json`; `check-machine-vocabulary` row `sub 0, run 2` |
| body stack slots | **1 903 = 1 788 named + 115 `arg_XX`**: 59 `.S`/assembly, 44 continuation, 12 beyond/other, 0 in `sub_` heads | `project.json`; README |
| head parameters | 94 heads carry **140 `out`/`inout`** (123 named at their own width, 17 positional); 23 heads carry 25 read-only `in` parameters (27 `<param>_b<k>` byte views) | same |
| raw sp accesses | **557** raw `(sp + 0x…)` accesses (567 after #724) | same |
| placed data | 483 pieces = **55 named (15 839 B) + 428 `d_` views (73 533 B)**; views: other 295 / 69 446 B, printable 81 / 3 980 B, zero 52 / 107 B, pointer table 0 | `scripts/census-emutos-unknown.py` |
| the generator | `EmutosSourceNames.cs`: **1 132 functions, 1 989 `Parameters` rows** (1 981 C signature rows + 8 continuation rows), 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` **239** rows, `ASM_LABELS` **26** rows, `CONTINUATION_PARAMETERS` **8** rows, `LOCATION_FIXES` **3** rows, `FunctionRenames` **266**; idempotent | `scripts/derive-emutos-source.py` |
| the continuation checker | 142 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 186 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **27**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`
(`/opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg>`,
`ANALYSIS_CLI` pointed at the worktree CLI), `src/TheST.Machine` diff empty.

Rules the fifth sitting settled (in `references/emutos-source-names.md`, "Continuation slots and
inline-header locations"):

- **A continuation slot's `Parameters` row sits at the continuation's address**, with the
  continuation's own offset N (the emitter looks the table up by the run head): the owner's entry
  offset is N + D where D is the branch's stack delta, accepted only where the emitter's linear
  delta equals the branch path's delta at every access statement (CFG dataflow, not the linear
  walk). `CONTINUATION_PARAMETERS` carries those rows; no `FunctionRenames` entry.
- **An offset equal to the owner's parameter can still be an outgoing argument**: read the branch
  target (`_convert_drive_and_side_cont` `sp + 4` → `set_psg_porta` `0xE05820`).
- **The compiler's `.src` line info can name the inlined header**, not the function's own `.c`
  file: `LOCATION_FIXES` reads the definition file/function instead; the `.sym` name and renames
  stay the symbol table's own (`_set_all_files` → `util/miscutil.c:52`, `_set_ctrl`/`_get_ctrl` →
  `aes/geminput.c:189/200`).
- **Naming one head parameter moves two counts**: the body-slot count only for read-only slots,
  the "named at their own width" head count for an `out`/`inout` one (`_ide_rw_cont`'s `count`,
  115 → 116).
- **The stack-pointer offset is carried along the run's own CFG edges** (#724, landed):
  `SpDeltaFlow.Compute` in the emitter and the same table in the compiler (pass 1 neutral, one
  label-bound lowering pass for the instructions, the final lowering sets `LowerEnv.StackDelta`);
  a join of two different deltas, an unknown sp change and a block entered only from another run
  stay unknown (raw). `_fm_keybd`'s `pnew_obj @ sp + 14` is the worked case; the cross-run blocks
  are #729. Any change to the offset convention lands in `Compiler.cs` in the same commit.

The fourth sitting's rules still stand: a jump-table switch leaves no call edges in `uses()`; an
earlier name can be wrong in the first slot (check the body); header static-inline copies are rows
with the header path; a `T` marker on string literals goes to `DataOnlyAddresses`; duplicate source
names take the emitter's address-order suffix; adding signatures with `in` parameters grows the
byte-view counts. The third sitting's: an `.S` label is named by source order between the
surrounding globals + instruction shape; twins resolve on the body; the owner's ruling accepts
object-scoped candidates unique in the object's `.c` source at the evidence depth.

## 4. the work, in order, with its witness

### Step 1 — the 115 `arg_XX` slots

Read the branch project snapshot and the source tree. Scratch matchers from the earlier sittings
live in `/opt/data/cache/scratch-690/` (`match690.py`, `parse_proj.py`, `body1.py`, `residue.json`,
`deltacont.py` + `pathdelta.py` — the branch-delta / path-delta dataflow this sitting used;
`base-project.json` is the snapshot to copy per §0).

- **44 slots in continuation bodies**: the owners' frame locals at negative owner offsets
  (`_gettime_cont` 12, `_fs_input_cont` 10, `_flopfmt_cont` 3, `_do_format_cont_2` 3,
  `_ide_rw_cont` 2, `_numconv_cont` 2, `_output_text_cont` 2, `_errmsg_cont_3` 2 and one each
  in `_handle_atapi_device_cont_2`, `_doprintf_cont`, `_hwblit_raster_cont`, `_gr_mouse_cont_2`,
  `_wm_set_cont_2`, `_app_start_cont`, `_app_save_cont_2`, `_inf_conf_cont_2`). These are not
  source parameters; naming one needs the C source's own local (the function's body), and a
  continuation row at its address still has to pass the path-delta check.
- **12 slots beyond/other**: the printf wrappers' `&va_list` area (`_cprintf`, `_kprintf`,
  `_kcprintf`, `_dopanic`, `_sprintf`), `_wind_set`'s four varargs (`sp + 8…14`),
  `_fun_alert_merge`'s vararg (`sp + 8`), and `_coma_start`'s 1 slot. The 10 in entries that had no
  `.src` location are gone: `_gsx_xline`'s `ptscount` by #729, and `_run_calibration`,
  `_psetup`, `_normal_blit`, `_find_pos` by the sixth sitting (`EXTRA_PARAMETERS`).
- **59 slots in `.S`/assembly entries**: leave them (42 with a `.S` location, 17 libgcc/libc
  entries without one: `_memcpy` 3, `_bzero_nobuiltin` 2, `_setjmp` 1, `_scasb` 2, `_strlencpy` 2,
  `___mulsi3` 4, `___udivsi3` 3).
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

### Step 3 — the 557 raw `(sp + 0x…)` accesses

Only where the stack motion becomes statically known; leave the rest as the record's reason (a
computed adjustment, an `unlk`, a trap frame word below `sp + 4`).

### Step 4 — land the names

A C row goes to `STATIC_C_FUNCTIONS` in `scripts/derive-emutos-source.py` (address, source file,
function name; evidence in the row comment), a signature whose `.src` location is an inlined
header line to `LOCATION_FIXES`, a continuation slot to `CONTINUATION_PARAMETERS`, and an `.S`
label to `ASM_LABELS`. Run the generator, rebuild the artifact, and move every pin in one pass:
`CheckEmutosReversible.cs` (sizes, shas, bytes, statements/tiers/functions),
`CheckMachineVocabulary.cs` (the `sub_` / `run_` / slot / pieces counts, the new pass rows),
`roms/emutos-1.4/etos256uk-reversec/README.md`, `src/TheST.Emulator/TheST.Emulator.csproj`
comment, `design/analysis-toolchain.md` §5.5, `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md`,
`07-the-trap-interface.md` and `schemas/19-stack-slots.svg`, `20-residue-census.svg`,
`21-rom-partition.svg`, `22-source-pipeline.svg`, and the skill copy
`.hermes/skills/the-st-analysis-toolchain/references/emutos-source-names.md` (+ the profile copy —
diff the two first: the profile copy can be ahead).

**Regenerate the artifact, then rebuild `TheST.sln` (Debug and Release) before quoting checks**:
`TheST.Emulator` embeds `project.json.gz` at build time, so a stale binary passes the embedded
census row against the old bytes.

Witnesses: the generator's own line (`functions`, `parameter rows`), `arg_XX` (123 → lower),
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
| `check-reversec` | 186 ok (plus any new fixtures) |
| `check-emutos-reversible` | 18 ok, pins moved together if the artifact moves |
| `check-emutos-step` | 18 ok (a red budget row on a busy host is the host — re-run) |
| `check-machine-vocabulary` | 27 ok (plus this pass's rows) |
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
24. **A continuation slot's `Parameters` row is keyed by the continuation's address with the
    continuation's offset N** (the emitter looks the table up by the run head); the owner's entry
    offset is N + D — accept only where the emitter's linear delta equals the branch path's delta
    at every access statement (`deltacont.py` + `pathdelta.py` in scratch).
25. **An offset equal to the owner's parameter can still be an outgoing argument**: check the
    branch/jump target (`_convert_drive_and_side_cont` `sp + 4` → `set_psg_porta` `0xE05820`).
26. **The compiler's `.src` line info can name the inlined header, not the function's `.c` file**
    (`_set_all_files` → `include/string.h:40`; `_set_ctrl`/`_get_ctrl` → `include/rectfunc.h:25`):
    a signature that does not parse there is the wrong file — add a `LOCATION_FIXES` row.
27. **A block entered only from another run has no delta** (#729, after #724 landed): its
    accesses stay raw (`(sp + 0x…)`) and a slot's width set can lose an access (so a slot can
    change type and lose its name, `_gsx_xline`'s `ptscount` → `arg_04`); do not add a row at a
    guessed offset — the function-group CFG is #729's. Any change to the offset convention lands
    in `Compiler.cs` (`SpDeltaFlow`) in the same commit.

## 7. reading list

- Issue **#690**, **#729** (the deltas across a run boundary), #724 (closed: the run's own CFG
  deltas), #714 (closed: the data seeds);
  **`docs/handoffs/the-st-724-after-stack-delta.md`** (#724: the movement, the witnesses),
  `the-st-690-after-residue-fifth-sitting.md` (the 8 continuation slots, the 3 location fixes),
  `the-st-690-after-residue-fourth-sitting.md`,
  `the-st-690-after-residue-third-sitting.md`, `the-st-690-after-emutos-names-residue.md` and
  `the-st-623-after-emutos-sub-names.md`.
- `docs/handoffs/the-st-624-byte-views-and-flag-names.md` (§3 residue accounting),
  `the-st-622-after-emutos-residue.md` and `the-st-622-after-unknown-data.md`.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `ASM_LABELS`, `CONTINUATION_PARAMETERS`, `LOCATION_FIXES`, `AddressLiterals`);
  `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs` (`Parameters`, `FunctionRenames`,
  `TryParameterView`); `src/TheST.Emulator/Analysis/ReverseC/SpDeltaFlow.cs` (the CFG delta
  table, #724) and `Compiler.cs` (the same table's lowering passes); `scripts/check-emutos-continuations.py`;
  `scripts/census-emutos-unknown.py`; `src/TheST.Emulator/Analysis/Annotations/TrapTable.cs` (the
  OS-call sugar names); `src/TheST.Emulator/Analysis/ReverseC/EmutosRomData.cs`
  (`DataOnlyAddresses`, `Objects`).
- `roms/emutos-1.4/etos256uk.sym` (object markers, symbol types), `roms/emutos-1.4/src/` (the C and
  `.S` sources), `roms/emutos-1.4/etos256uk.src`.
- `design/analysis-toolchain.md` §5.5 (the #614/#618/#622/#623/#624/#625/#636/#654/#690
  paragraphs); `roms/emutos-1.4/etos256uk-reversec/README.md`;
  `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md` and
  `guide/schemas/{19-stack-slots.svg,20-residue-census.svg,22-source-pipeline.svg}`.
- Skill `the-st-analysis-toolchain`, `references/emutos-source-names.md` → "The deeper matcher
  (#690)", "The residue after #690", "The last C-object heads" and "Continuation slots and
  inline-header locations".
