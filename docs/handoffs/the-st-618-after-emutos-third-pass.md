# #618 — after: EmuTOS third pass — compare with the C source, explain the residue, add diagrams

**Verdict: met.** The third pass compares the shipped EmuTOS reversible C with the tracked
EmuTOS 1.4 source and settles what the residue is. The signature reader now reads 914 C
functions (854 symbol-named + 25 static matches, 1 577 parameter rows) instead of 854/1 377 —
brace-on-next-line, typedef'd types, variadic parameters, implicit `int` and function-pointer
returns — and the emitter names a source parameter's width when two widths share one slot
(`_disk_rw`'s `rw`/`count`, tail-call stores raw) without declaring an access inside a named
parameter's byte range. 25 unnamed static C functions were matched to their source by stack
signature and named calls (`_flopcmd`, `_vkprintf`, `_gr_stilldn`, `_update_fcb`, `_init_wk`,
`_draw_arrow`, `_ct_msgup`, `_just_draw`, `_menu_select`, `_expand_cicondata`, `_do_walk`,
`_win_blt`, `_execute`, …), and 17 more `_MCH`/`_VDO` comparison sites got their `MachineId`/
`VideoId` names (20 references). EmuTOS now has **93 heads / 153 head parameters**, **1 909 body
slot locals = 1 359 named + 550 `arg_XX`** (split 364 `sub_` / 62 assembly / 53 `run_` / 28
flag-named / 17 sub-word / 13 beyond-parameter / 13 other), **244 `sub_` + 145 `run_` generated
names** left (25 static + `_aestrap` named), 552 raw sp accesses; census unchanged (54 521
instructions, 54 171 statements, 1 283 functions, tiers 25 594 / 28 442 / 485, 84 226 data bytes,
82 962 unknown), 19 enums / 311 enumerators. Artifact `project.json` 3 953 900 B sha256
`e55a3852377d5f78b51a2b0abb763f1a1d7e10fb730f4429ac4b8ff1f1c74d46`, gzip 829 469 B sha256
`963f80b043b474363d4766a809d480c30803dbc5cb21198174cc168e14c455cc`, `compile --verify`
`equal: true`, rebuild `REBUILD-IDENTICAL`. **22 SVG schemas** in `guide/schemas/`, embedded in
the chapters and indexed in the guide README (memory map, chips, trap frame, dispatch, tables,
FontHead, KeyTbl, cookie jar, PD/MD, AESPB/VDIPB, bitplanes, FAT12, VBL chain, `_mfpint`,
`_disk_rw` stack overlap, file read, VDI/AES call, stack slots, residue census, image partition,
names pipeline). All gates green: `check-reversec` **147**, `check-emutos-reversible` 18,
`check-emutos-step` 18, `check-machine-vocabulary` **13**, `check-lowering-table` 17,
`check-citations` 15 (14 guide files, 221 address tokens, 0 unresolved), `check-st-calls` 48,
four Rick Dangerous `./verify` equal, `check-layers.sh` PASS, Release build succeeded,
`src/TheST.Machine` diff empty (machine gates not run: tooling only).

Host `7aecd6e9d21c`, 2026-12-27. Base `3a03696f` (main after #559); branch
`618-emutos-third-pass`, worktree `/opt/data/the-st-wt/618-emutos-third-pass`.
**Landed as MERGE_SHA** (PR PR_NUMBER); branch commit BRANCH_SHA.

## What landed

**1. The signature reader (`scripts/derive-emutos-source.py`).** `strip_comments` blanks `#`
lines; `find_signature` finds a definition by balanced parentheses from the name (return type
may be on the previous line, brace on the next), skips function-pointer return parameter groups
and `__attribute__`; `parse_parameters` stops at `...` (variadic fixed parameters kept); a
typedef map built from the source tree resolves `RECNO`, `CLNO`, `AESPD`, `EVSPEC`, `BCB`, `FH`,
function-pointer typedefs (`PFVOID`, `FCODE`, `EVERYOBJ_CALLBACK` → 4 bytes) and `va_list`/
`size_t`. Result: 889 symbol-named + 25 static = 914 functions, 1 577 rows. `RESERVED_NAMES`
loses the flag letters `n z v c x` from the generator (the emitter's `IsSafeSlotName` still
refuses them through `MachineObjects.TryParseRegister`, so those slots stay positional: 28
slots). `STATIC_C_FUNCTIONS` lists 25 addresses matched by signature + the named functions the
body calls; the generator adds their `Parameters` rows and `FunctionRenames` entries. 17 more
`AddressLiterals` name `MCH_STE/MSTE/TT/FALCON` and `VDO_FALCON/TT` at the exact comparison
addresses in `bios/bios.c`, `bios/machine.c`, `bios/serport.c`, `bios/sound.c`, `bios/memory2.c`,
`bios/floppy.c`, `cli/cmdmain.c`.

**2. The emitter (`Decompiler.V2.cs`).** When one slot offset sees several widths, a source
parameter still owns the width it declares (`TryParameter` per candidate width, safe name,
unique in function); the other-width access stays raw. The loop tracks `sourceSlotRanges` of
named source parameters and skips any access strictly inside them, so a tail call reusing the
incoming argument area does not create a second parameter (`_disk_rw`: `unit`, `rw`, `count` in
the head; `sector`, `buf` as locals; the outgoing words/longs raw). `IsSafeSlotName` no longer
calls `MachineObjects.IsFlag` (flags are already registers to `TryParseRegister`).

**3. The artifact.** 3 953 900 B (`e55a3852…`) / gzip 829 469 B (`963f80b0…`); statements
54 171, functions 1 283, instructions 54 521, tiers 25 594 / 28 442 / 485, data 84 226,
unknown 82 962; 19 enums / 311 enumerators; 189 `HW_*` / 41 `VEC_*` refs; 93 heads / 153 head
parameters (`out`/`inout`); 1 909 body slot locals = 1 359 named + 550 `arg_XX`; 244 `sub_` +
145 `run_` heads; 20 `MCH_`/`VDO_` refs; 552 raw sp accesses.

**4. The guide.** `guide/schemas/` holds 22 SVG diagrams (listed in `guide/README.md`), embedded
in chapters 00/01/02/03/04/05/06/07/08/09/10/11/12 with numbered figure captions. Chapters 7 and
12 carry the measured residue explanation; the guide README indexes the schemas. Citations:
14 files, 221 address tokens, 25 mentions, 0 unresolved.

**5. The witnesses.** `CheckMachineVocabulary` gains the #618 row (244 sub_ / 145 run_ /
20 MCH-VDO / 153 out-inout; `_just_draw`, `_menu_select`, `_execute`, `_disk_rw` head; static
`TryFunctionName`/`TryParameter` probes; `Parameters.Length >= 1570`) and its source-agreement
row reads `bios/floppy.c` (`flopcmd`) and `aes/gemoblib.c` (`just_draw`) too. `CheckEmutosReversible`
pins moved to the new sizes/shas. `CheckReverseC` untouched. `scripts/validate.sh` already
re-runs the generator and diffs the table.

**6. Docs.** `roms/emutos-1.4/etos256uk-reversec/README.md` (artifact table, the #618 stack
paragraph, schema note), `design/analysis-toolchain.md` (#618 paragraph, census and gate rows),
skill `the-st-analysis-toolchain` (#618 rules).

## Still open / next

- 244 unnamed `sub_` functions remain (static C functions that did not match uniquely, assembly
  local entries, vector handlers); 145 `run_` continuations are code split at a branch target
  and could be merged into their owner by a CFG change (statements unchanged, function count
  would drop).
- 550 body `arg_XX` remain: 364 in unnamed sub_, 62 assembly, 53 run_, 28 flag-named, 17
  sub-word views, 13 beyond-parameter, 13 other (7 libgcc, 3 header inlines, 2 unparsed C
  signatures such as `_lookup_builtin`'s function-pointer return, 1 width mismatch `_scan`).
- KeyTbl field accesses through `_get_keytbl`'s returned pointer stay raw offsets; low-memory
  variables remain annotation-named only; 82 962 unknown bytes and 5 298 generated labels
  unchanged.

## Files

- `scripts/derive-emutos-source.py`, `scripts/validate.sh` (existing generator-sync row);
  `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs` (regenerated),
  `Decompiler.V2.cs`, `TheST.Emulator.csproj` comment.
- `tools/validation-harness/{CheckEmutosReversible.cs, CheckMachineVocabulary.cs}`.
- `roms/emutos-1.4/etos256uk-reversec/{project.json, project.json.gz, README.md,
  guide/{00,01,02,03,04,05,06,07,08,09,10,11,12,README}.md, guide/schemas/*.svg (22)}`.
- `design/analysis-toolchain.md`, `docs/handoffs/the-st-618-*`.
