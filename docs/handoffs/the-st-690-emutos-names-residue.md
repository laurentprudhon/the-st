# #690 — EmuTOS names: the residue after #623 — the remainder after the first sitting

> **Brief for the next sitting.** Rewritten 2026-12-28 after the first sitting on branch
> **`690-emutos-names-residue`** (code `1ab073b7`, harness `ab7e4f33`, base `faadfc2f`), worktree
> `/opt/data/the-st-wt/690-emutos-names-residue` — **the branch exists: do not create a
> worktree**. Ticket **#690**, assigned. The landed slice and the measurements are in
> `docs/handoffs/the-st-690-after-emutos-names-residue.md`.

## 1. the ticket and the small alternative

The pass reads #623's residue of the shipped EmuTOS reversible C. The first sitting named **29**
more `sub_` heads (a deeper matcher: complete bodies, macro-expanded calls and data, OS-call
sugars, distinctive constants, instruction shape); the tree now carries **136 `sub_` heads + 2
shared `run_` tails**, **297 body `arg_XX` slots** (1 611 named of 1 908), 155 `out`/`inout`
parameters in 94 heads, 551 raw `(sp + 0x…)` accesses and 432 `d_` views (73 467 B).

What is left, in the order it costs:

1. **The owner's ruling on the 16 object-scoped candidates** — put to the owner with the evidence
   table and **unanswered**; silence is not accepted, so all 16 stay `sub_`. Ask again first.
2. **The remaining 136 `sub_` heads**: 27 assembly entries, the 16 above, and ~93 others (69 with
   no candidate under the strict rule, 22 ambiguous, 2 with no evidence — re-measured on the
   branch; the classes are the matcher's, not #623's).
3. **The slots, the views and the raw sp accesses** — 297 `arg_XX`, 432 `d_` views, 551 raw
   `(sp + 0x…)` accesses, untouched by the first sitting.

The small alternative: take **one slice** — the ruling alone (16 rows → `sub_` **136 → 120** if
accepted), or the slots/views slice — land it with its witness, and stop. The owner picks.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st-wt/690-emutos-names-residue
git log --oneline -1                                  # ab7e4f33 harness(#690) … ; the branch exists — do not create a worktree
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug --no-incremental 2>&1 | tail -2
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 22 ok
$H check-citations 2>&1 | tail -1             # PASS — 22 ok
$H check-emutos-reversible 2>&1 | tail -1     # PASS — 18 ok
$H check-emutos-step 2>&1 | tail -1           # PASS — 18 ok (70.6 s of 120 s; a load-9.6 host reads 134 s — re-run, do not debug)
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
the **current** project (136 `sub_` heads) the matcher reads; never run a matcher against the
worktree's project once a regeneration has landed (trap 1). For a fresh worktree (a resumed
sitting on the shared clone): the corpus symlinks `tests/680x0/mame` and `tests/680x0/full` and
`scripts/fetch-m68000-microcode.sh` are the only setup steps; `roms/` is tracked.

## 3. what the tree hands you

Artifact at `ab7e4f33`: `project.json` **4 039 815 B** sha256
`bec18626e0e231c18ae8c37faaed5bc5e3e7318d5c3461c25f2ec9e9d98297c0`; `project.json.gz` **846 673 B**
sha256 `f2e5b35fc27dccce47777869250602784a16aa9e34a945e46c41964916429e05`; `compile --verify`
`equal: true`. Census: 54 519 instructions (tier 1 25 794 / tier 2 28 240 / tier 3 485), 54 169
statements, 1 282 functions, 177 914 code / 84 230 data / 82 966 unknown bytes, 1 019 of 1 199
symbols resolved.

| what | on `ab7e4f33` | where |
|---|---|---|
| `sub_` heads | **136 `sub_` + 2 `run_`** (the 29 named in `1ab073b7`; heads with `sub_`-prefixed names include the `<sub_owner>_cont` continuations — count heads) | shipped `project.json`; `check-machine-vocabulary` row `sub 136, run 2` |
| body stack slots | **1 908 = 1 611 named + 297 `arg_XX`**: 167 in the 136 unnamed heads, 69 in `.S` functions, 47 in continuation bodies, 14 beyond the parameters/other; 2 063 stack-slot declarations in all | `project.json`; README |
| head parameters | 94 heads carry **155 `out`/`inout`** parameters (106 of 155 named at their own width); 18 heads carry a read-only `in` parameter (20 `in` parameters, 22 `<param>_b<k>` byte views) | same |
| raw sp accesses | **551** raw `(sp + 0x…)` accesses (unchanged) | same |
| placed data | 485 pieces = **53 named (10 763 B) + 432 `d_` views (73 467 B)**; views by class: other 297 / 69 450 B, printable 82 / 3 908 B, zero 53 / 109 B, pointer table 0 (unchanged) | `scripts/census-emutos-unknown.py` |
| the generator | `EmutosSourceNames.cs`: 1 023 functions, 1 795 parameter rows, 19 cookie tags, 82 sysvars, 112 lineavars; `STATIC_C_FUNCTIONS` 133 rows, `FunctionRenames` 134; idempotent | `scripts/derive-emutos-source.py`; run to read its line |
| the continuation checker | 143 `<owner>_cont` / `<owner>_cont_2` heads, 2 shared `run_` tails (`run_00E0BEFE`, `run_00E1B476`) | `scripts/check-emutos-continuations.py` |

Green now: `check-reversec` 185 ok, `check-emutos-reversible` 18, `check-emutos-step` 18,
`check-machine-vocabulary` **22**, `check-lowering-table` 17, `check-citations` 22 (0 unresolved),
`check-st-calls` 48, `check-emutos-continuations.py` PASS, `scripts/census-emutos-unknown.py`
PASS, `scripts/check-layers.sh` PASS, four Rick Dangerous `./verify` `equal: true`
(`/opt/data/the-st-software/revivals/rick-dangerous/project/<body|unpacked|rickdat|rickprg>`,
`ANALYSIS_CLI` pointed at the worktree CLI), `src/TheST.Machine` diff empty.

The 16 object-scoped candidates (all still `sub_`; the ruling is Step 0) — the table the first
sitting put to the owner, with the address corrected for `fdc_start_dma_write`:

| head | source function | file:line | observed evidence (slots / calls / data) |
|---|---|---|---|
| 0xE05916 | `fdc_start_dma_write` | bios/floppy.c:1626 | (4,2) / — / cookie_mch |
| 0xE07144 | `ata_request_sense` | bios/ide.c:1994 | (4,2) / — / — |
| 0xE0F0B4 | `create_chain` | bdos/fsbuf.c:29 | (4,4)(8,4) / bzero / — |
| 0xE13064 | `find_mpb` | bdos/umem.c:99 | (4,4) / — / has_alt_ram |
| 0xE16D8C | `build_vwk_chain` | vdi/vdi_control.c:390 | — / — / phys_work |
| 0xE1B600 | `hwblit_raster` | vdi/vdi_raster.c:366 | (4,4)(68,4) / flush_data_cache / — |
| 0xE1BDA6 | `setup_width_height` | vdi/vdi_text.c:668 | (4,4) / — / PTSOUT, flip_y |
| 0xE1C41A | `make_header` | vdi/vdi_text.c:770 | (4,4) / memcpy / — |
| 0xE20D6C | `path_changed` | aes/gemfslib.c:572 | (4,4) / strncmp / — |
| 0xE20DD0 | `select_drive` | aes/gemfslib.c:540 | (4,4)(8,2)(10,2) / ob_draw / — |
| 0xE218F4 | `gsx_xline` | aes/gemgraf.c:140 | — / gsx_1code, v_pline / ptsin |
| 0xE228CE | `gr_setup` | aes/gemgrlib.c:76 | — / gsx_attr, gsx_sclip / gl_rscreen |
| 0xE248F4 | `menu_fixup` | aes/gemmnlib.c:89 | — / ob_add / gl_dafirst, gl_hchar, gl_mntree |
| 0xE30B44 | `fl_free` | desk/deskfpd.c:45 | (4,4) / dos_free / — |
| 0xE30F8A | `build_selected_path` | desk/deskfun.c:903 | (4,4)(8,4) / add_fname, strcpy / — |
| 0xE34FF2 | `get_key` | desk/desksupp.c:509 | — / — / MOUSE_BT |

## 4. the work, in order, with its witness

### Step 0 — the 16 object-scoped candidates: the owner's ruling first

Put the question again (it timed out unanswered): **is the `.sym` object marker's
translation-unit scope enough evidence** when the candidate fits the observed slots, calls and
data and is unique inside the object's source? Do not accept or discard them on your own reading.
If accepted, add all 16 rows (address, source file, function; the evidence in the row comment) to
`STATIC_C_FUNCTIONS` and regenerate; if refused, keep them `sub_` with the record's reason and
move on. Witness: generator output (functions / parameter rows), `sub_` heads **136 → 120** if
accepted, and the `check-machine-vocabulary` row moved with it.

### Step 1 — the remaining `sub_` heads (read-only evidence first)

For each remaining head read the branch project (`/opt/data/cache/scratch-690/base-project.json`,
136 `sub_` heads) and the source tree. The first sitting's matcher (not in the tree — rewrite from
the record) scored: entry-relative slots (`char`/`UBYTE` at offset + 1 of the word slot), the
named functions the body calls (transitively through same-file static inlines and the source
macros), referenced data symbols (annotations and tosvars enum names), string literals, the
OS-call sugars mapped back to their source macros (`bios_bconin` → `Bconin`, from
`TrapTable.cs`), and distinctive constants as a **score** (a filter reds nearly everything: the
compiler turns `%10`/`/10` into `mulu #0xCCCD`). The **two-sided rule** matters: the observed
names must be in the candidate's closure AND the candidate's required names must appear in the
observed `uses(...)` (excusing nothing; a candidate with no required names matches any head with
the same slots — `byteswap` was a false match until the body was read). Accept only a candidate
unique at that depth whose signature agrees; if two remain, leave it `sub_` and record both
names. Witness: the matcher's own printed table (address, `file:line`, signature, slots, calls,
the tie-break evidence) and the lowered `sub_` count after landing.

Heads worth trying next (the first sitting's residue): the `ide.o` group (`0xe06a4e`, `0xe06c7e`,
`0xe06c26`, `0xe06ca6`, `0xe06d82`, …), the `gemwmlib.o` group (`0xe28664`, `0xe2874a`, `0xe2887c`),
`gemrslib.o` (`0xe26a26`, `0xe26ab8`), `gembind.o` (`0xe2cfd0`, `0xe2d010`), `initinfo.o` and
`desk*.o` helpers; several are the compiler's constant-propagation clones or functions whose
names are in the source but not yet matched. Hardware-register addresses (the `DMA` macro
`0xFFFF8600` + struct field offsets in `bios/dma.h`) and call order are the two evidence channels
the first matcher did not use.

### Step 2 — the 27 `.S` entries

Assembly objects (`startup.o` 5 heads inside `_realmain` with no local label — they are vector
install fragments; `memory.o` 3; `processor.o` 2; `vectors.o` 6; `vdi_blit.o` 5; `vdi_tblit.o` 1;
`rwa.o` 1; `natfeat.o` 1; `vdi_asm.o` 1; `gemdosif.o` 1; plus `icons.o` `0xe3ac28` with no `.S`
source). Map a local label only by its **source order between the surrounding global symbols and
the instruction shape** from the `.S` sources in `roms/emutos-1.4/src`, never by address order
alone; accept only a unique, shape-agreeing candidate. Anything else stays `sub_` with the
reason. Witness: the accepted names in `FunctionRenames` / `STATIC_C_FUNCTIONS` and the unchanged
reasons for the refused ones.

### Step 3 — the no-evidence and no-candidate heads

Resolve a head with no slots/calls/data/strings through a **matched caller's callees** (the route
that named `_conout`, `_fs_pspec`, `_cnx_put` in #623), keeping the reason when the caller is
itself unnamed. The no-candidate heads are inlined helpers, hand-written assembler or
constant-propagation clones whose bodies do not fit any source function: revisit the ones whose
object source has inlined or macro-expanded helpers and record why the rest stay `sub_`. Witness:
the named entries and the per-head reason table in the record.

### Step 4 — the slots and the views (separable slices; land only what the evidence carries)

- **`arg_XX` body slots and positional head parameters**: 297 left (167 in 136 unnamed heads, 69
  in `.S` functions, 47 in continuation bodies, 14 beyond the parameters/other). Every accepted
  head names the slots its source signature fixes; the continuation bodies follow their owner's
  names. Witness: `check-machine-vocabulary` row `named stack slots`, `arg_ slots` and `rows`
  moved together.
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
source file, function name; the evidence in the row comment, same style as the 133 existing
rows), run the generator, rebuild the artifact, and move every pin in one pass:
`CheckEmutosReversible.cs` (sizes, shas, bytes, statements/tiers/functions),
`CheckMachineVocabulary.cs` (the `sub_` / `run_` / slot / pieces counts, the new pass rows),
`roms/emutos-1.4/etos256uk-reversec/README.md`, `src/TheST.Emulator/TheST.Emulator.csproj`
comment, `design/analysis-toolchain.md` §5.5, `roms/emutos-1.4/etos256uk-reversec/guide/12-open-questions.md`,
`07-the-trap-interface.md` and `schemas/19-stack-slots.svg`, `20-residue-census.svg`,
`21-rom-partition.svg`, `22-source-pipeline.svg`.

Witnesses: the generator's own line (`functions`, `parameter rows`), the `sub_` head count over
the shipped `project.json` (136 → lower, stated), `arg_XX` (297 → lower), `d_` views (432 →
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
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<body\|unpacked\|rickdat\|rickprg> && ./verify` | `"equal":true` (`ANALYSIS_CLI` = the worktree CLI) |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` (hash both files before/after) |
| `analysis-cli compile --verify project.json` | `equal: true` |

## 6. traps

1. **Regenerating the artifact mid-session changes the project the matcher reads.** Copy the base
   `project.json` to `/opt/data/cache/scratch-690/` before matching (or read it from `git show`).
2. **Count heads, not `sub_`-prefixed names.** Names starting `sub_` include the continuation
   heads `<sub_owner>_cont`. The `check-machine-vocabulary` row (`sub 136, run 2`) is the
   authority.
3. **The 16 object-scoped candidates are a ruling, not a guess.** Ask the owner before adding them;
   the first sitting's form timed out — silence is not an answer, and `fdc_start_dma_write`
   (0xE05916) was recognised on body reading and put back for it.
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
   let the generator read the project it feeds (a bootstrap loop). `validate.sh` reruns it and
   diffs the file.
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
    label.** The first sitting's scratch matcher read half-bodies until this was fixed; read a
    function head `@ 0xADDR {` to the closing `}` at column 0. A candidate with no required names
    (calls nothing, reads no data) matches any head with the same slots — read the body before
    accepting (this rejected `byteswap`).
16. **The constants check is a score, not a filter**: the compiler rewrites arithmetic into magic
    multipliers (`mulu #0xCCCD`) and shifts, so requiring observed ⊆ source constants reds nearly
    everything; and a constant match can point at an inlined callee (`extract_date` for
    0xE02EEA, whose body is `monstersetdt`). Read the body.
17. **Compile-time constant-propagation clones have no param slot**: a static function called with
    one constant (`get_fdc_reg(FDC_CS)`, `fdc_start_dma_read(1)`) is emitted as a parameter-less
    copy named after the source function.
18. **A red `check-emutos-step` budget row on a busy host is the host**: a load-9.6 box read
    134 s (the 17 other rows passed); the same tree at load 7.4 passed 18 ok in 70.6 s. Re-run
    alone before reading it as a regression.

## 7. reading list

- Issue **#690**; **`docs/handoffs/the-st-690-after-emutos-names-residue.md`** (the landed 29,
  the 16 table, the false leads, the residue re-measured) and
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
