# #690 — the EmuTOS names residue after the fifth sitting: the handoff for the remainder

> **Brief for the next sitting.** Re-taken 2026-12-29 after the fifth sitting (8 continuation
> slots and 3 inline-header definitions named). On `main` at the merge of PR #725 (`1941ec73`;
> the fifth-sitting commits are `b6424e1a` code, `957b3ac8` docs). The worktree
> `/opt/data/the-st-wt/690-emutos-names-residue` **exists — do not create one**;
> `git fetch origin && git merge --ff-only origin/main` first. Ticket **#690**, open. The landed
> slices and the measurements are in `docs/handoffs/the-st-690-after-residue-fifth-sitting.md`
> (fifth sitting), `the-st-690-after-residue-fourth-sitting.md` (fourth),
> `the-st-690-after-residue-third-sitting.md` (third), `the-st-690-after-emutos-names-residue.md`
> (the first two) and `the-st-714-after-rodata-seed.md` (#714). A finding beside the ticket is
> **#724** (the emitter's linear stack-delta simulation, open).

## 1. the ticket and the small alternative

The pass reads #623's residue of the shipped EmuTOS reversible C. Five sittings named **161** of
the 165 `sub_` heads (45 + 61 + 55), #714/#690 stopped six `T` rows on data seeding code, and the
fifth sitting named 8 continuation slots and 3 header-inline rows. The shipped tree now carries
**0 `sub_` heads + 2 shared `run_` tails**, **127 body `arg_XX` slots** (1 782 named of 1 909),
156 `out`/`inout` parameters in 94 heads (116 named at their own width), 25 read-only `in`
parameters in 23 heads with 27 byte views, 551 raw `(sp + 0x…)` accesses and **428 `d_` views
(73 533 B)**.

What is left, in the order it costs:

1. **The 127 `arg_XX` slots** (Step 1): 62 in `.S`/assembly entries (45 with a `.S` location and
   17 libgcc/libc entries without one — no C prototype, leave them), 46 in continuation bodies
   (the owners' own frame locals at negative owner offsets — not source parameters; naming them
   is a source-local reading, not the `Parameters` table's), 19 beyond/other (5 printf wrappers'
   `va_list` area, `_wind_set`'s four varargs, `_fun_alert_merge`'s vararg, `_fm_keybd`'s
   `arg_16` held by #724, and 8 in runtime entries with no `.src` location: `_run_calibration`,
   `_coma_start`, `_find_pos` `sp + 4`, `_psetup`, `_normal_blit`). No `arg_XX` sits in an
   unnamed `sub_` head.
2. **The `d_` views** (Step 2): 428 views over 73 533 B — 81 printable (3 980 B), 52 zero (107 B),
   295 other (69 446 B), no in-image pointer table. Untouched so far.
3. **The 551 raw `(sp + 0x…)` accesses** (Step 3): untouched; name a slot only where the stack
   motion is statically known.
4. **#724, the emitter's stack-delta simulation** (its own ticket, open): the linear walk across a
   run is wrong after an `rts` inside the run — 6 882 statements, 29 positional slots in 14
   functions get an offset that is not their entry offset (`_fm_keybd`'s `arg_16` `sp + 22` is
   `pnew_obj` at entry offset 14). Fixing it moves the artifact and the `CONTINUATION_PARAMETERS`
   offsets; #690 depends on it for `_fm_keybd` and the 29 slots, and the `CONTINUATION_PARAMETERS`
   comment says the offsets are the emitter's own.

The small alternative: take **one slice** — the `d_` views' printable (81) and zero (52) classes,
or one owner's frame locals in a continuation (a source-local reading), or one of the 8 no-location
runtime entries — land it with its witness, and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st-wt/690-emutos-names-residue
git fetch origin && git merge --ff-only origin/main     # a sibling may have landed
git log --oneline -3                                     # 1941ec73 merge of #725
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build TheST.sln -c Release 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 26 ok (row `sub 0, run 2`)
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
127 `arg_XX`, 428 `d_` views) the matcher reads; never run a matcher against the worktree's project
after a regeneration has landed (trap 1).

## 3. what the tree hands you

Artifact after the fifth sitting (`1941ec73`): `project.json` **3 978 449 B** sha256
`f4884b6e74a238968a63863e68a50247316b103cddcb6c85600d551e7f6b0f89`; `project.json.gz` **842 710 B**
sha256 `41a8a0b6a7c2b1cf8330c2cd425eeceb6a2e2380d7cac680158a5827984ba243`; `compile --verify`
`equal: true`. Census: 53 218 instructions (tier 1 24 515 / tier 2 28 218 / tier 3 485), 52 868
statements, 1 276 functions, 172 772 code / 89 372 data / 88 030 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | after the fifth sitting | where |
|---|---|---|
| `sub_` heads | **0 `sub_` + 2 `run_`** (every EmuTOS head source-named) | shipped `project.json`; `check-machine-vocabulary` row `sub 0, run 2` |
| body stack slots | **1 909 = 1 782 named + 127 `arg_XX`**: 62 `.S`/assembly, 46 continuation, 19 beyond/other, 0 in `sub_` heads | `project.json`; README |
| head parameters | 94 heads carry **156 `out`/`inout`** (116 named at their own width, 40 positional); 23 heads carry 25 read-only `in` parameters (27 `<param>_b<k>` byte views) | same |
| raw sp accesses | **551** raw `(sp + 0x…)` accesses (unchanged) | same |
| placed data | 483 pieces = **55 named (15 839 B) + 428 `d_` views (73 533 B)**; views: other 295 / 69 446 B, printable 81 / 3 980 B, zero 52 / 107 B, pointer table 0 | `scripts/census-emutos-unknown.py` |
| the generator | `EmutosSourceNames.cs`: **1 132 functions, 1 989 `Parameters` rows** (1 981 C signature rows + 8 continuation rows), 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` **239** rows, `ASM_LABELS` **26** rows, `CONTINUATION_PARAMETERS` **8** rows, `LOCATION_FIXES` **3** rows, `FunctionRenames` **266**; idempotent | `scripts/derive-emutos-source.py` |
| the continuation checker | 142 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 185 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **26**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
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
- **The emitter's linear stack-delta walk is wrong after an `rts` inside a run** (#724): 6 882
  statements, 29 positional slots in 14 functions; never add a row at the offset the emitter
  declares without the path check.

The fourth sitting's rules still stand: a jump-table switch leaves no call edges in `uses()`; an
earlier name can be wrong in the first slot (check the body); header static-inline copies are rows
with the header path; a `T` marker on string literals goes to `DataOnlyAddresses`; duplicate source
names take the emitter's address-order suffix; adding signatures with `in` parameters grows the
byte-view counts. The third sitting's: an `.S` label is named by source order between the
surrounding globals + instruction shape; twins resolve on the body; the owner's ruling accepts
object-scoped candidates unique in the object's `.c` source at the evidence depth.

## 4. the work, in order, with its witness

### Step 1 — the 127 `arg_XX` slots

Read the branch project snapshot and the source tree. Scratch matchers from the earlier sittings
live in `/opt/data/cache/scratch-690/` (`match690.py`, `parse_proj.py`, `body1.py`, `residue.json`,
`deltacont.py` + `pathdelta.py` — the branch-delta / path-delta dataflow this sitting used;
`base-project.json` is the snapshot to copy per §0).

- **46 slots in continuation bodies**: the owners' frame locals at negative owner offsets
  (`_gettime_cont` 12, `_fs_input_cont` 10, `_ide_rw_cont` 6, `_output_text_cont` 3,
  `_flopfmt_cont` 3, `_do_format_cont_2` 3, `_errmsg_cont_3` 2, `_numconv_cont` 2 and one each in
  `_handle_atapi_device_cont_2`, `_doprintf_cont`, `_hwblit_raster_cont`, `_gr_mouse_cont_2`,
  `_wm_set_cont_2`, `_app_start_cont`, `_app_save_cont_2`, `_inf_conf_cont_2`). These are not
  source parameters; naming one needs the C source's own local (the function's body), and a
  continuation row at its address still has to pass the path-delta check.
- **19 slots beyond/other**: the printf wrappers' `&va_list` area (`_cprintf`, `_kprintf`,
  `_kcprintf`, `_dopanic`, `_sprintf`), `_wind_set`'s four varargs (`sp + 8…14`),
  `_fun_alert_merge`'s vararg (`sp + 8`), `_fm_keybd`'s `arg_16` (**held by #724** — its `sp + 22`
  is `pnew_obj` at entry offset 14), and 8 slots in runtime entries with no `.src` location
  (`_run_calibration`, `_coma_start`, `_find_pos` `sp + 4`, `_psetup` 2, `_normal_blit` 3 — read
  their bodies before believing a signature).
- **62 slots in `.S`/assembly entries**: leave them (45 with a `.S` location, 17 libgcc/libc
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

### Step 3 — the 551 raw `(sp + 0x…)` accesses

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

Witnesses: the generator's own line (`functions`, `parameter rows`), `arg_XX` (127 → lower),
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
| `check-machine-vocabulary` | 26 ok (plus this pass's rows) |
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
27. **The emitter's linear stack-delta walk is wrong after an `rts` in a run** (#724, 6 882
    statements, 29 slots in 14 functions): never add a row at the offset the emitter declares
    without the path check; `_fm_keybd`'s `arg_16` (`sp + 22`) is `pnew_obj` at offset 14.

## 7. reading list

- Issue **#690**, **#724** (the stack-delta simulation), #714 (closed: the data seeds);
  **`docs/handoffs/the-st-690-after-residue-fifth-sitting.md`** (this sitting: the 8 continuation
  slots, the 3 location fixes, the witnesses), `the-st-690-after-residue-fourth-sitting.md`,
  `the-st-690-after-residue-third-sitting.md`, `the-st-690-after-emutos-names-residue.md` and
  `the-st-623-after-emutos-sub-names.md`.
- `docs/handoffs/the-st-624-byte-views-and-flag-names.md` (§3 residue accounting),
  `the-st-622-after-emutos-residue.md` and `the-st-622-after-unknown-data.md`.
- `scripts/derive-emutos-source.py` (`find_signature`, `parse_parameters`, `load_typedefs`,
  `STATIC_C_FUNCTIONS`, `ASM_LABELS`, `CONTINUATION_PARAMETERS`, `LOCATION_FIXES`, `AddressLiterals`);
  `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs` (`Parameters`, `FunctionRenames`,
  `TryParameterView`); `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs` (the linear
  `spDeltaBefore[]` simulation, #724); `scripts/check-emutos-continuations.py`;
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
