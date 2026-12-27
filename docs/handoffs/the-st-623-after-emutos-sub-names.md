# #623 — after: EmuTOS sub_ names — 79 more heads named, 165 left with their reasons

**Verdict: met.** The source matcher landed **79** of the 244 `sub_` heads: 62 static C functions
matched uniquely across the whole 1.4 tree on the project's observed stack slots, their call sets
(through inlined statics and the source macros), referenced data symbols and string literals; 3
resolved through the callees of a function already matched to them (`_conout`, `_fs_pspec`,
`_cnx_put`); and 14 emitted copies of `include/string.h:38`'s `static __inline__ strcpy` (two
pointer slots, byte-copy loop). `sub_` heads fell **244 → 165** (`_sub_` + 2 `run_` generated names
left: 167, down from 246); body slot locals moved 1 361 named / 548 positional → **1 524 named /
385 positional**; head parameters 153 → **154** across 93 heads (102 named / 52 positional).
`compile --verify` stays `equal: true`, two rebuilds of the artifact are byte-identical, the
census is unchanged, and `src/TheST.Machine` is untouched. The 165 residue is classified below;
16 of it are candidates unique in their translation unit but not across the tree, left `sub_`
under the ticket's acceptance rule.

Base `c63945c9` (the #623 brief's merge); branch `623-emutos-sub-names`, worktree
`/opt/data/the-st-wt/623-emutos-sub-names`. `origin/main` moved to `d83ae00b` while the session
worked (the #624/#625 briefs and sibling landings), merged into the branch at `da638532`.

## Commits

1. **`96cd100b` — `reversec: EmuTOS fifth pass — the matcher names 79 more sub_ heads (#623)`**:
   `scripts/derive-emutos-source.py` (`STATIC_C_FUNCTIONS` 25 → 104 rows, evidence in the row
   comments; the `_strcpy` why-string), the regenerated `EmutosSourceNames.cs`, the regenerated
   `project.json` / `project.json.gz`.
2. **`f6c79b87` — `harness(#623): pin the fifth-pass artifact and grade the matcher`**:
   `CheckEmutosReversible.cs` (sizes/shas), `CheckMachineVocabulary.cs` (counts, the new #623 row
   — 15 `ok`).
3. **`da638532` — merge of `origin/main` (`d83ae00b`)** — no code conflict; rebuilt and re-ran the
   bar on the merged tree (readings below are from it).
4. **The record's own docs commit** — README, csproj comment, `design/analysis-toolchain.md`, guide
   ch07/ch12 and schemas 19/20, this record, the #623 brief rewritten as the closing state, and the
   #624/#625 briefs' moved pins (artifact sizes/shas, counts, 15 `ok`).

## The matcher and its evidence

The generator stays a pure function of the source tree, `.sym` and `.src` (run twice, identical
bytes); the accepted rows are curated into `STATIC_C_FUNCTIONS`, each comment naming its evidence.
For a `sub_` head the matcher reads the base `project.json` (the pre-pass artifact) and compares:

- **stack slots** — entry-relative offset and width of every `arg_XX @ sp|a6 + k` local and
  `out`/`inout` parameter; a promoted `char`/`UBYTE` parameter is observed as a `u8` slot at the
  low byte of its 2-byte slot (`src offset + 1`), `a6` offsets minus 4;
- **calls** — the `uses(...)` names and the direct `jsr`/`jmp` target addresses in the statement
  comments (normalised through the `.sym` symbols and the current renames), expanded transitively
  through same-file static functions the compiler inlined and through the function-like macros
  (`bzero` → `bzero_nobuiltin`; `conout` → `Bconout` → `jmp_bios`; `IS_STRAM_POINTER` names
  `phystop`);
- **data symbols** — absolute low-RAM addresses in the body resolved through the `.sym`;
- **strings** — `d_XXXXXXXX` references resolved into the manifest image and matched against the
  source function's literals;
- **the translation unit** — the `.sym` `.o` marker scopes the candidate pool to the object's
  `.c` source (and the header inlines); source order was *not* used (it does not hold: `flopcmd`,
  `floppy.c:1532`, sits at `0xE05952` before `flop_hd_init`, line 306, at `0xE05E0C`).

A candidate was accepted only if it was the unique survivor across the **whole** 1.4 tree at its
minimum evidence depth. `STATIC_C_FUNCTIONS` now has 104 rows; `FunctionRenames` has 105 entries
(with `_aestrap`); the generator reads **994** C function signatures and **1 757** parameter rows
(was 915 / 1 579). The 14 `strcpy` copies take `_strcpy`, `_strcpy_2` … by the emitter's usual
address-order suffix.

## The residue — 165 `sub_` heads, each with its reason

| class | heads | reason the matcher left it |
|---|---:|---|
| assembly object (`.S` local label) | 26 | no C prototype; no source order or signature to match (`startup.o`, `memory.o`, `processor.o`, `vectors.o`, `vdi_blit.o`, `vdi_tblit.o`, `rwa.o`, `natfeat.o`, `vdi_asm.o`, `gemdosif.o`) |
| no evidence | 13 | 0 slots, 0 calls, 0 data symbols, 0 strings — nothing to match on |
| no source candidate | 31 | slot layout/calls/data do not fit any function in the object's source (hand-written/inlined assembler, generated resource code, helper frames) |
| ambiguous (2+ candidates) | 79 | several source functions pass the evidence at the same depth |
| object-scoped unique only | 16 | one candidate fits the evidence **inside the object's source file** but another file has a function with the same signature; the ticket's tree-wide uniqueness rule excludes them |
| **total** | **165** | |

The 16 object-scoped-only candidates are named in the matcher output for a future ruling
(`fdc_start_dma_write`, `ata_request_sense`, `create_chain`, `find_mpb`, `build_vwk_chain`,
`hwblit_raster`, `setup_width_height`, `make_header`, `path_changed`, `select_drive`,
`gsx_xline`, `gr_setup`, `menu_fixup`, `fl_free`, `build_selected_path`, `get_key`); whether the
object marker's translation-unit scope is enough evidence is a decision, not a guess, and is
recorded here for the next sitting. The 28 flag-named and 17 sub-word slots remain **#624's**;
the low-memory names remain **#625's** (both briefs are on `main`, re-taken with the moved pins).

## Witnesses, before → after

| witness | before (`57a855d6` base artifact) | after (code `da638532` + docs) |
|---|---|---|
| `sub_` heads in `project.json` | 244 (`sub_` 244 + `run_` 2) | **165** (`sub_` 165 + `run_` 2) |
| body slot locals | 1 909 = 1 361 named + 548 `arg_XX` | 1 909 = **1 524 named + 385 `arg_XX`** |
| head `out`/`inout` parameters | 153 in 93 heads (96 named / 57 positional) | **154** in 93 heads (102 named / 52 positional) |
| generator output | 915 functions, 1 579 parameter rows | **994 functions, 1 757 parameter rows** |
| `STATIC_C_FUNCTIONS` / `FunctionRenames` | 25 / 26 | **104 / 105** |
| artifact `project.json` | 3 955 941 B, sha256 `4ce27757…77d39e7` | **3 954 509 B**, sha256 `4d977b4b…43aff796` |
| artifact `project.json.gz` | 829 431 B, sha256 `e90994e3…281cbd11` | **830 084 B**, sha256 `fc05467d…c0d04e6b7` |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `scripts/build-emutos-reversec.sh` twice | byte-identical | **byte-identical** (hashed both files before/after) |
| `check-reversec` | 147 ok | 147 ok |
| `check-emutos-reversible` | 18 ok | **18 ok** (42.1 s of 120 s) |
| `check-emutos-step` | 18 ok | 18 ok |
| `check-machine-vocabulary` | 14 ok | **15 ok** (the new #623 row) |
| `check-lowering-table` | 17 ok | 17 ok |
| `check-citations` | 15 ok | 15 ok (14 guide files, 221 address tokens, 26 mentions, 0 unresolved) |
| `check-st-calls` | 48 ok | 48 ok |
| `scripts/check-emutos-continuations.py` | PASS | PASS (143 continuations, 2 shared tails) |
| `scripts/check-layers.sh` | PASS | PASS |
| four Rick Dangerous `./verify` | `"equal":true` | **`"equal":true`** (worktree Debug CLI on `ANALYSIS_CLI`) |
| `scripts/validate.sh` | — | **not run end to end** — tooling-only ticket, `src/TheST.Machine` diff empty |

The sharpest proof is the new `check-machine-vocabulary` row: `_flopio` at `0x00E05C44` with
`userbuf @ sp + 4`, `_strcpy` at `0x00E27368` with `dest @ sp + 4`, `_conout` at `0x00E0EACE` with
`h @ sp + 4`, `_OK_id` at `0x00E04200`, the source agreement for `flopio`/`iorec`/`strcpy`, and
`sub 165` / `run 2` — all read from the shipped `project.json` and the source files.

## Traps that were real

1. **Regenerating the artifact mid-session changes the project the matcher reads.** The matcher
   parses `project.json` for `sub_` heads; once the first regeneration landed, the worktree
   project had 165 `sub_` heads, and re-running the matcher there collapsed the tree-unique set
   from 60 to 2 before the base project was restored from `origin/main`. Keep the base artifact
   as a scratch copy (or read it from `git show`) before matching.
2. **A header static inline is emitted as a copy in many objects.** 14 `sub_` heads are the
   byte-copy loop of `include/string.h:38` `static __inline__ strcpy`; a body-shape test that
   looked only for a copy loop and `(4,4),(8,4)` also caught `find_executable` (which contains a
   copy loop) — require empty observed evidence (no calls/data/strings/static) before classifying
   a head as a `strcpy` copy.
3. **Macro expansion needs both kinds of identifier.** A macro body's plain symbol references
   (`IS_STRAM_POINTER` → `phystop`) and its nested call names (`conout` → `Bconout` →
   `jmp_bios`) must both be kept, or `flopio`/`change_res` miss their evidence; keeping all
   generic macro locals floods every function and turns unique matches ambiguous. Keep called
   names plus only identifiers that are `.sym` names.
4. **Object order is not source order.** In `floppy.o` all static functions are emitted before
   the first global symbol (`flopcmd`, `floppy.c:1532`, at `0xE05952`, before `flop_hd_init`,
   line 306, at `0xE05E0C`); the `.sym` marker scopes the translation unit, not the neighbourhood.
5. **A `char`/`UBYTE` parameter is observed at the low byte of its word slot** (`u8 arg_05 @ sp + 5`
   for a source parameter at entry offset 4); the matcher must map `src offset + 1` for width 1
   or `bcd2int`/`extract_time` never match.
6. **A harness build can be stale while it prints new counts.** After editing
   `CheckMachineVocabulary.cs`, an incremental `dotnet build` left the previous binary in place
   (the measured counts came from the new project, the assertion text was the old one); rebuild
   with `--no-incremental` before quoting a count.
7. **Guide citations:** backticked `sub_` (lowercase identifier with `_`) is a symbol mention and
   fails when the project has no such symbol; write sub_ unbackticked in prose.

## Bar, as it now stands

Code commit `da638532` (merged tree) on host `7aecd6e9d21c`, `dotnet build TheST.sln -c Debug` and
`-c Release` both `Build succeeded`, harness built Debug and Release with `--no-incremental`:
`check-reversec` 147 ok, `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok,
`check-machine-vocabulary` 15 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
`check-st-calls` 48 ok, `check-emutos-continuations.py` PASS, `check-layers.sh` PASS, four Rick
Dangerous `./verify` `equal:true`, `scripts/build-emutos-reversec.sh` twice byte-identical,
`compile --verify` `equal: true`; `scripts/validate.sh` was **not** run end to end (tooling-only
ticket; `src/TheST.Machine` diff empty).
