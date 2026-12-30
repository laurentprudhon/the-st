# EmuTOS source names for the reversible C

The v2 EmuTOS project gets its function and stack-slot names from the tracked EmuTOS source tree,
not from body reading. `scripts/derive-emutos-source.py` reads `roms/emutos-1.4/src/` plus the
image's `.sym`/`.src` and writes `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`
(`Parameters`, `FunctionRenames`, domain `Enums`, `Literals`/`AddressLiterals`). The file is
**generated**; `scripts/validate.sh` reruns the generator and diffs the table, so never hand-edit
it. Change the generator, regenerate, then commit the table.

## What the table carries

- **`Parameters` rows** are entry-relative stack slots: `(function address, entry offset, width,
source name)`. Widths follow the C declaration: 16-bit `int`/WORD is 2 bytes, 32-bit LONG and
pointers are 4 bytes, `char`/`UBYTE` is promoted to a 2-byte stack slot. Register names and C
keywords (`sp`, `sr`, `d0`–`d7`, `a0`–`a6`) are reserved; since #624 the bare flag letters
`x`, `n`, `c`, `v`, `z` are ordinary identifiers (a flag is `sr.<bit>`)
and skipped.
- **`FunctionRenames`** maps a generated name (`sub_XXXXXXXX`) to a source function. Global
symbols come from `.sym`; unnamed static C functions come from the matcher below.
- **Domain enums** are EmuTOS's own (`CookieTag`, `MachineId`, `VideoId`,
  `MemoryValidityMagic`, `Trap2Opcode`, `TosSysvar`, `LineAVar`); hardware enums come from the repo catalogue
  (`MachineVocabulary.cs`), never from a source header.
- **`Literals` / `AddressLiterals`** are applied by `ApplyConstants(env)` only after the emitter
  re-parses the rewritten statement and the compiler's lowering reproduces the exact words.
  `AddressLiterals` exist for address-specific comparisons (the `_MCH`/`_VDO` calls); a bare
  numeric value is not globally substituted because values such as `0x20000` are also memory
  sizes and division constants.

## Read the source signatures

- Parse prototypes from the source tree, not from the `.sym` names: blank `#` lines, balance
  parentheses across lines, follow function-pointer returns
  (`LONG (*lookup_builtin(...))(...)`), resolve the source tree's typedefs (`RECNO`, `CLNO`,
  `AESPD`, function-pointer typedefs), accept variadic `...` (fixed parameters only) and
  implicit `int`. A signature the reader cannot parse simply has no parameter rows; fix the
  reader before accepting `arg_XX` as final for that function.
- A source parameter owns a slot by **offset and width**. When one entry offset appears with two
  widths — a tail call writing a callee's argument frame over the function's own parameters, as
  in `_disk_rw` — name the width that matches the source parameter and leave the other access
  raw. An access strictly inside a named parameter's byte range is not a second parameter; it
  stays a raw `(sp + …)` access, or — when the parameter is not itself accessed at its own width
  — becomes a byte view `<param>_b<k>` with the parameter declared in the head (#624, below).

## Match an unnamed static C function

Do not map unnamed entries to source functions by address order: compiler output is not source
order within a translation unit (in `floppy.o` every static sits before the first global, whatever
its source line), and `.sym` object markers can share a function's address. The marker is still
the translation-unit scope: a head's candidates are the static functions of the object's `.c`
source, plus the static inline functions of the headers it uses.

Read the **base artifact** (`project.json` as committed before the pass — keep a snapshot outside
the worktree, or read it with `git show origin/main:…`), never the regenerated worktree copy:
after the first regeneration the matched heads are renamed and the `sub_` set has shrunk, so a
matcher run on it silently matches against its own output.

The evidence, strongest first, all from the base project and the tracked source:

1. **Stack slots** — entry-relative offset and width of every `arg_XX @ sp|a6 + k` local and
   `out`/`inout` parameter (`a6` offset minus 4). A promoted `char`/`UBYTE` parameter at source
   offset `O` is observed as a `u8` slot at `O + 1` (the low byte of its word slot), not `O`; a
   word slot matches width 2, long/pointer width 4. Require every observed slot to match a source
   parameter; unused source parameters are allowed (the compiler emits no declaration for them).
2. **Calls** — the `uses(...)` names plus the direct `jsr`/`jmp` target addresses in the statement
   comments (normalise the comment addresses through the `.sym`/renames, not through the current
   pass's own names). Expand through same-file static functions the compiler inlined and through
   function-like macros (`bzero` -> `bzero_nobuiltin`; `conout` -> `Bconout` -> `jmp_bios`). From
   macro bodies keep all **called** names (nesting needs them) but only the plain identifiers that
   are `.sym` names: generic macro locals match every function and make every candidate ambiguous.
3. **Data symbols** — absolute low-RAM addresses in the body resolved through the `.sym`; the
   source may reach them through a macro (`IS_STRAM_POINTER` names `phystop`).
4. **Strings** — `d_XXXXXXXX` references read from the manifest image and matched against the
   source function's literals; only printable strings count (a data label may point to a table).
5. **Distinctive constants** — a tie-breaker only: the source uses enums/macros while the project
   shows raw immediates and structure offsets, so do not require subset equality on them.

Rank candidates by the minimum inline depth at which all observed names are covered (0 direct,
1 through one inlined static/macro, ...; cap ~4). The candidate pool is the object's `.c` source
(the `.sym` marker is the translation-unit scope); accept a candidate unique in that pool at its
evidence depth — **the owner's ruling accepts translation-unit scope** even when another
translation unit has a same-signature function, so tree-wide uniqueness is not required. Two
heads matching the same candidate at the same depth still disqualify each other (leave both
`sub_`, record both names), and a candidate with no required names matches any head with the
same slots — read the body before accepting it. Record each accepted row in `STATIC_C_FUNCTIONS`
in the generator (address, source file, function, evidence in a trailing comment) so the
generator fails loudly if the source signature later disappears. Never rename on name similarity
or address order alone.

**Header static-inline copies are real candidates.** `include/string.h`'s
`static __inline__ char *strcpy` (two pointer slots `(4,4),(8,4)`, the byte-copy loop with
post-increment loads/stores) is emitted as a separate `sub_` head in many objects, so match its
body shape to the header definition and add one row per address with the header path
(`('include/string.h', 'strcpy')`); the emitter's address-order suffix names them `_strcpy`,
`_strcpy_2`, .... Require empty observed evidence (no calls, data symbols, strings or static
calls) before calling a head a copy — a function that merely contains a copy loop is not the
inline, and a body-shape test that skipped this caught a real function.

6. Assembly `.S` functions have no C prototype: their stack slots stay `arg_XX` unless the
   source labels and stack layout give an unambiguous name — do not invent one from the calling
   convention. Source order does not map them either.
7. `run_XXXXXXXX` heads are reachable runs whose head is not a function entry (a run split at a
   non-contiguous gap or table target) — they are not static C candidates. Resolve ownership of
   a `run_` separately (owner branch or merge); renaming `run_` to `sub_` is wrong.

## What stays positional, and why

The residual `arg_XX` slots fall into classes that must be counted apart, never quoted as one
number: unnamed `sub_` bodies (no matched source function), assembly `.S` functions, `run_`
bodies, accesses beyond the C prototype's parameters, and compiler helpers with no C signature.
Count head parameters and body slot locals separately (see the skill's pitfall on the two
streams) and quote both with their denominators.

- A byte inside a word/pointer parameter is named after the parameter since #624: `<param>_b<k>`
  at its own offset and width (k the byte index inside the parameter), the parameter declared in
  the head at its own offset and width (`TryParameterView` in the generated table; a 1-byte
  parameter's slot is 2 bytes, so `u8 b @ sp + 4` views its high byte as `b_b1 @ sp + 5`). An
  access strictly inside a parameter named at its own width stays raw (the mixed-width rule).
- A flag-named source parameter (`x`, `n`, `c`, `v`, `z`) takes that name since #624: the bare
  letters are ordinary identifiers and the flag is spelled `sr.<bit>`.

## Emitter rules and data declarations

- The v2 emitter accepts a source slot name only when `TryParameter` matches offset and width,
  the name is not a global or register name (a flag-named source parameter such as `x` or `c` is
  accepted: a flag is `sr.<bit>`) and is not repeated in the function. That repetition check is about
  the *slot* name; a parameter that only byte views name is declared **once** in the head, so keep the
  viewed-parameter names in their own set beside the slot-name set — the second view (`addr_b2` after
  `addr_b1`) returns false from the slot set and would skip the parameter's declaration. The compiler
  validates a view both ways: a `<param>_b<k>` name outside the parameter's bytes or at the wrong index
  is refused, while a differently named slot inside a parameter's bytes is left to the mixed-width /
  tail-call rule above.
- Source-named ROM data lives in `EmutosRomData` (typed views, arrays such as the vector tables,
  `struct KeyTbl _keytbl_uk` and its tables); `EmutosRomData.Structs` feeds the lowering env. A
  data symbol the old emitter decoded as a function (the font heads, offset tables, `_version`)
  becomes a typed declaration, not a renamed function.

## Low-memory names: constants from a linker script, spelled in address positions only

- **Sysvar names are constants, never placed declarations.** The compiler refuses a declaration
  outside TEXT+DATA (`declaration '_x' at 0x00000426 is outside TEXT+DATA (0x00E00000..0x00E40000)`),
  so a RAM variable's name lives as an enum enumerator in `VocabularyText` (the compiled project's
  declarations) **and** is registered by `ApplyConstants` (the emitter's verification env) — both,
  or the emitter cannot lower the candidate or `compile --verify` cannot parse it.
- **Read the script**: `parse_tosvars()` strips comments from `tosvars.ld`, takes every
  `name = 0x…;` line (alias lines `memvalid = _memvalid;` do not match), names the address by the
  symbol without its leading underscores, upper-cased (`_memvalid` → `MEMVALID`). **An address two
  symbols share stays out of the table** (the owner's ambiguity rule: `0x400` = `sysvars_start` +
  `_etv_timer` keeps its raw number; the first cut that picked one was re-done). Names are refused if
  they collide with the other enums or the `HW_`/`VEC_` prefixes — raise in the generator and add a
  check row that reads the source file back.
- **The rewrite is syntactic, not numeric.** `Decompiler.TryRewriteSysvarAddresses` (called from
  `TryRewriteLiterals`, EmuTOS `romData` only) matches a hex address **in an address position**: a
  cast dereference `*(u32*)0x042A` → `*(u32*)RESVECTOR`, `abs_l(0x…)`, `pea(0x…)`, `lea(0x…, aN)`,
  `jsr`/`jmp`. A hex number equal to a sysvar address in a value position — a movem mask `0x040C`, a
  comparison constant `0x0466` — stays a number; a general `0x…` regex would rewrite them (they fall
  in the same `0x380–0x800` range by chance). The candidate is re-parsed (`ParseSingleStatement`) and
  kept only when `LowerMatchesV2` reproduces the instruction's exact words, so a form that flips
  abs.w/abs.l is refused with no special case: `abs_l(NAME)` lowers to the long form (`2839 0000
  04C6`), a bare `NAME` under `0x8000` lowers to the 4-byte abs.w (`2838 04C6`) and fails the word
  comparison.
- **Count a name's uses in the statement CODE, not in `statementsText`.** The annotation comment
  carries the source prototype (`; _freeit (bdos/iumem.c:145 void freeit(MD *m, MPB *mp) {)`), whose
  identifiers match table names (`MD` is a sysvar): split each line at `  // ` before matching, or a
  check row reports one name more than the statements spell.

## A second table from a block base (the Line-A block)

`bios/lineavars.S` has no `name = 0x…;` lines: labels sit on `.ds.b/.w/.l <count>` rows (size
1/2/4 × count) with unnamed gaps (`.ds.b 52`, `.ds.w 720`) and a block base. The rule that derives its
addresses:

- **Accumulate from a base label** (`_v_planes` = `line_a_vars` = `0x20C6` in the 256K UK build):
  forward for the positive block, backward for the negative one. Read the base from the `.sym`'s own
  `_v_planes` B row and check `line_a_vars` against it; a hand-copied `0x20C6` hides a misread base
  behind a check that compares the file only with itself. **A `label:` on its own line takes the
  address of the next data row**: when that row is unnamed (`.ds.w 45` under `_INQ_TAB:`) the label
  owns the data and the size advances by it; only when the next row is another *labelled* `.ds`
  (`_m_pos_hx: .ds.w 1` under `_mouse_cdb:`) is the standalone label a size-0 marker/alias at that
  address. Treating every standalone label as a marker leaves the unnamed gaps unadvanced and shifts
  every later address. Two fatal cross-checks: the source's own `// -N` offset comments must meet
  the accumulated address (69 rows in this file), and every `.sym` B row in the block's range must be
  the file's label at the accumulated address (`etos256uk.sym`: 116 symbols over 112 addresses —
  `.globl` labels only, so a block's local labels such as `_TEXTBG` or `_save_addr` are in the file
  and never in an annotation). Fail loudly (`SystemExit`) on either mismatch.
- **Gate on the built block.** `#if EXTENDED_PALETTE` labels (to `0x272C`) are absent from this
  build's `.sym`; a blind walk of the file invents addresses nothing references.
- **Two-label addresses are ambiguous** exactly as in `tosvars.ld` (a field beside its block
  marker: `_v_planes`/`line_a_vars`, `_CONTRL`/`_local_pb`, `_m_pos_hx`/`_mouse_cdb`, …; the file
  carries five — those four the project uses and the unused `_mouse_cursor_save`/`_save_len` pair).
  Apply the same rule (raw stays) unless the owner rules the field label wins; measure how many
  statements touch them before asking so the price of the ruling is one number. **The table is the
  source's vocabulary, not a usage list:** every single-label address of the built block becomes a
  row (117 labelled addresses / 122 labels → 112 rows, the way the tosvars table carries all 82 names
  over 69 used), and a brief's "N enumerators" can be the count of names the shipped project
  *spells* — land the whole table and write the delta (rows / used / enumerators) in the record.
- **No new emitter path is needed** when every reference is `abs_l(0x…)` (the Line-A block's 720
  references are): extend the generated lookup (`TrySysvar` or a sibling), keep the proof.

## Regenerate and grade in one pass

- **Sibling landings move the generated file and the artifact together.** `EmutosSourceNames.cs`
  and `project.json` conflict textually in the merge and cannot be resolved by picking a side: take
  the merged `scripts/derive-emutos-source.py`, rerun the generator, rebuild the CLI, rerun
  `scripts/build-emutos-reversec.sh`, then re-take every pin and count from the merged tree —
  `CheckEmutosReversible.cs` (bytes + both sha256), `CheckMachineVocabulary.cs` (row 2's enum and
  enumerator totals, the named-slot / parameter / `sub_` counts a sibling moved), README, csproj
  comment, `design/analysis-toolchain.md`, guide ch11/ch12, schemas 21/22 and both skill copies.
  A docs-only inbound merge needs none of this: merge it with `--no-ff` and prove the source tree
  with `git ls-tree -r <tip> -- src tools tests '*.sln' | sha256sum` on both sides.
- Run the generator, then rebuild with `scripts/build-emutos-reversec.sh` twice and compare
  `sha256sum` of `project.json` and `project.json.gz` (`REBUILD-IDENTICAL`), and run
  `compile --verify` for `equal: true`. **Then rebuild `TheST.sln` Debug and Release before
  quoting checks:** `TheST.Emulator` embeds `project.json.gz` as an `EmbeddedResource` at build
  time, so a binary built before the regeneration still passes `check-emutos-reversible`'s
  embedded-census row against the old bytes while the file on disk is new; the same is true for
  `CheckEmutosStep` reading the embedded project.
  When counts or names move, update every pin together:
`CheckEmutosReversible.cs`, `CheckEmutosStep.cs`, `CheckMachineVocabulary.cs`'s expected strings
(it reads source files itself), the project README, `design/analysis-toolchain.md`, the guide
chapters/schemas that quote the counts, and the csproj comment naming the embedded artifact.

## The deeper matcher (#690) — what made the second pass work, and what lied

- **Read a function from its head `@ 0xADDR {` to the closing `}` at column 0.** Splitting the
  statements text at every column-0 line drops everything after the first `L_…:` label; half the
  bodies read as empty or short, and a function like `monstersetdt` (inlined `extract_date` and
  `write_ds1307`) only resolves with its full body.
- **Match both ways.** Observed ⊆ source closure is not enough: a candidate with no required
  names (calls nothing, reads no data — `convert_drive_and_side`) matches any head with the same
  slots. Require also that the candidate's required names (its own non-inlined calls and
  referenced symbols, after macro/static-inline expansion) appear in the observed `uses(...)`,
  or the candidate is a clone/inlined function whose refs appear instead. Unresolved `sub_XXXX`
  calls in the observed body cannot discharge a missing required name — a candidate accepted on a
  subset check (`byteswap` at 0xE040D0) was a range check, not the swap loop.
- **OS-call sugars are evidence.** `bios_bconin`/`xbios_supexec`/`gemdos_fopen` come from
  `TrapTable.cs` (`family.ToLower() + "_" + name.ToLower()`); map each back to its source macro
  name (`Bconin`, `Supexec`, `Fopen`) and add it to the observed names. Without them `get_key`
  and every trap-heavy function looks evidence-free.
- **The macro table is global across headers and can carry several definitions** (`#if`
  branches): union them (`KINFO` is `kprintf args` in one and `NULL_FUNCTION()` in the other); keep
  only identifiers that are known functions / `.sym` data names, or `__extension__`/`volatile`
  flood the closure.
- **Constants are a score, not a filter** (see above): requiring observed ⊆ source reds almost
  everything because the compiler rewrites `%10`/`/10` into `mulu #0xCCCD` and shifts; scoring
  found `extract_time` and `vdi2ste`, and falsely favoured `extract_date` for a body that is
  `monstersetdt` (its 9/15/31 came from the inlined `extract_date`). Read the body before
  accepting a scoring win.
- **Compile-time constant-propagation clones** have no parameter slot (`get_fdc_reg(FDC_CS)`,
  `fdc_start_dma_read(1)`): they are emitted copies named after the source function. A function
  with one call and one constant is expected to appear once, parameter-less.
- **Duplicate candidates disqualify each other:** when one source candidate matches two heads at
  the same depth, neither is accepted; leave both `sub_` and record both names.
- **Count heads, not `sub_`-prefixed names** — continuations `<sub_owner>_cont` share the prefix.
- **The object-scoped candidates were a ruling, now a standing rule.** Put the question with the
  evidence table when a candidate is unique only in its object's source, and keep those heads
  `sub_` until the owner answers — an unanswered form is not a bless. The owner accepted
  translation-unit scope: a candidate unique inside the object's `.c` source at the evidence
  depth is enough evidence, even where another translation unit has a same-signature function.
  With that rule, the remaining residue is the assembly `.S` entries, the no-candidate heads,
  the twins (one candidate matching two heads, e.g. the constant-propagation clones), and the
  no-evidence heads — list the twin names beside each `sub_` head in the record.
- **The harness's step check reds its 120 s budget row on a busy host** (load 9.6 read 134 s;
  17 other rows passed; the same tree passed 18 ok in 70.6 s at load 7.4). Re-run alone before
  reading it as a regression.
- **Landing a row can hoist a body slot into the head parameter**, so the body-slot total can
  move by a few (one less, one more) with no name lost or gained — re-take the counts from the
  regenerated project; never carry the previous total forward by arithmetic.
- **Scope numeric pin sweeps to the pinned rows.** A global replace of a count (e.g. `1024` or
  `1611`) also rewrites identifiers and literal data inside the harness's source-agreement
  strings (`fnt_st_8x8_dat_table[1024]` is a 1024-word font table, not the function count):
  replace the full sentence or a word-bounded anchored phrase, then grep the old and new value in
  every touched file and re-run the checks. **A short numeral also sits inside SHA-256 digests**
  (a `241` → `233` replace silently rewrote the image sha256 while grep on the new value passed
  everywhere): patch digests **whole** — the 64-character string or its `…`-truncated prefix,
  never the bare digits — grep the full digest back into every touched file, and read the diff
  of the docs sweep for changed hex runs before the checks. **A C escape in a replacement string
  writes a raw byte**: `"NF_NAME\0…"` inside a plain Python literal lands a NUL in the markdown
  (grep then calls the file binary and the check reads a broken doc) — use a raw string or double
  the backslash, and scan the touched docs for NUL bytes after a pin sweep.

## The residue after #690: the `.S` local labels and the bodies read one by one (third sitting)

- **A `sub_` head in an object compiled from an `.S` source sits on a local label the `.sym` never
  carries.** Match it by the label's **source order between the surrounding global symbols** (the
  `.sym`'s `T` rows with their `.src` `file:line`) **and the instruction shape** at the head — never
  by address order. The label is the name; the project spells it like the `.sym` globals (leading
  underscore; a label already written `_detect_cpu` keeps its one underscore). `ASM_LABELS` in
  `scripts/derive-emutos-source.py` lists them and appends them to `FunctionRenames` with no
  `Parameters` rows — a local label has no C prototype and its `arg_XX` slots stay positional.
- **Where the head really sits.** A `movec`/`pmove` word the 68000 decoder refuses cuts the run, and a
  `move.l #handler,vector` install makes its target a function entry: the startup heads sit at
  `vbr_ok`, `cache_done` (the words right after the `movec`s, which are 4 bytes), at the installed
  handlers `not_falcon`, `not_68030`, `resetvec` (which also carries `mmu_done` at its address) and
  at handlers like `fail_natfeat` and the `movep_*` routines. Dump the bytes at the boundary when a
  label looks a word off.
- **A `T`-typed object-name marker can sit on rodata.** `initinfo.o` at 0xE08C98 is the two-byte
  string `" "`, `natfeats.o` at 0xE0A580 the `"NF_NAME\0…"` table, `icons.o` at 0xE3AC28 a word
  ahead of `_icon_rs_iconblk`: the seed loop reads every `T` row, so each becomes a two-byte fake
  function head (`move.l d0,d0`, `trap #6; subq.w #7,a6`, `ori.b #$E3,d0`). They are not nameable;
  the fix is a seed filter and it moves the census.
- **Twins resolve on the body, not on the signature.** Two heads with the same slots and candidate
  list are usually two functions: `ide_device_type`/`get_disk_size`,
  `get_ciconblkptr`/`rs_sglobe`, `w_getxptr`/`w_adjust`, `gem_if0`/`gem_if`. Read the struct stride
  (`D.w_win` 132, `OBJECT` 24, `W_ACTIVE` 24, `IFINFO`/`UNIT` 18), the constant compared
  (`cmd == 0x20` READ SECTOR is `ide_read`) or the call (`rc_copy(pt, w_getxptr())` is `w_setsize`,
  not `w_getsize`).
- **Constant-propagation clones have no parameter slot**: `gsx_setmb(far_bcha, far_mcha, &drwaddr)`
  and `set_default_desktop(&sh)` are emitted parameter-less — match them on the constants written.
- A head's `uses()` list follows its renames (`_ata_identify() uses(_ide_device_type, _ide_read)`):
  grep the harness for the old `sub_` names when renaming. A duplicate source name in two objects
  (`bios_conws` in `vdi_esc.c` and `desksupp.c`) puts two renames with the same base name in the
  table; the emitter suffixes the later head in address order (`_bios_conws_2`), while
  `EmutosSourceNames.TryFunctionName` returns the raw base name for both.

## The last C-object heads (fourth sitting, #690 closes the `sub_` set)

- **Read the body for the switch, not the CFG's `uses()`.** A jump-table switch (`do_viewmenu`) has
  no call edges in the summary; decode the table from the raw ROM words at the table address
  (signed word offsets) and read each case body against the source. `analysis-cli disasm` decodes
  a single linear instruction, not a data table.
- **An earlier name can be wrong in the first slot.** `0xE07144` carried `ata_request_sense`
  because both functions take `WORD dev`; its body is the `ide_device_type(dev) == DEVTYPE_ATA`
  branch over `ide_read(0xEC, …)`, so it is `ata_identify`, and the real `ata_request_sense`
  (bzero + `ifinfo[ifnum].dev[ifdev].sense` + `INVALID_*`) is `0xE06CA6`. Check the body before
  trusting a reused signature.
- **Header static-inline copies are table rows like any other.** When a translation unit kept an
  out-of-line copy of an `include/*.h` `static __inline__` (`strcpy`, `dos_sdta` at `0xE2FC30`),
  add the row with the header path (`'include/gemdos.h'`); `find_signature` parses it exactly as
  it parses `string.h`.
- **A `T` marker on string literals is recognisable from the bytes.** `cmdparse.o` at
  `0x00E3E540` sits on `"more than one redirection\0no filename for redirection\0error in quoted
  field\0"` (`cli/cmdparse.c`); adding the address to `DataOnlyAddresses` drops the fake head and
  its continuation, and the merged view may start before the marker (`u8 d_00E3E53E[78]`).
- **A signature with `in` parameters grows the byte-view count.** Adding 55 rows moved `in`
  parameters 21 → 25 and `<param>_b<k>` views 23 → 27; re-measure every pinned count from the
  regenerated project rather than assuming the head count only moves `arg_XX`.

- **A slice of an open ticket lands with no closing keyword.** The PR body and merge message say
  `<ticket> stays open for the remainder` (and name the ticket filed for what is left), never
  `closes`/`fixes`/`resolves #N` — GitHub auto-closes on merge and the ticket is then silently
  shut over a half-landed pass. After merging, read the issue back (`gh api
  repos/<owner>/<repo>/issues/<n> --jq .state`) before posting the graded table as a comment.

## Continuation slots and inline-header locations (fifth sitting, #690)

- **A continuation slot needs a `Parameters` row at the continuation's address.** The emitter looks
  the table up by the run head, so the owner's row at the owner's address never reaches
  `<owner>_cont`. The continuation is entered by a branch from the owner at a fixed stack delta D,
  so its slot at offset N is the owner's entry offset N + D — only where the emitter's linear delta
  equals the branch path's delta at every access of that slot (a slot after an `rts` in the same run
  can be off). `CONTINUATION_PARAMETERS` in the generator carries those rows (no `FunctionRenames`
  entry: the emitter names the run `<owner>_cont`).
- **An `out` slot written just before a tail jump is an outgoing argument, not a parameter.**
  `_convert_drive_and_side_cont`'s `out u16 arg_04 @ sp + 4` stores the caller's `n` and branches
  into `set_psg_porta` (`0xE05820`) — the offset collides with the owner's `dev` parameter, so the
  branch target (not the slot offset) decides.
- **The compiler's line info can point at an inlined header line.** `_set_all_files` (`.src`:
  `include/string.h:40`, the inlined `strcpy` body) is `util/miscutil.c:52`; `_set_ctrl`/`_get_ctrl`
  (`.src`: `include/rectfunc.h:25`, the inlined `rc_copy` body) are `aes/geminput.c:189/200`. A
  `LOCATION_FIXES` row gives the definition file and function; the `.sym` name and renames stay the
  symbol table's own.
- **The emitter's linear stack-delta simulation was wrong after an `rts` inside a run** (6 882
  statements, 29 positional slots in 14 functions): `_fm_keybd`'s `arg_16` (`sp + 22`) is the
  owner's `pnew_obj` at entry offset 14. Fixed by the CFG delta table in the next section — never
  add a row at the offset the emitter declares without the path check.

## The stack-pointer offset along the run's own CFG (#724)

- The #604 delta walked the listing linearly, so a block reached by a branch after an `rts` in the
  same run carried the delta the walk saw (the pops and the `rts` behind it). `SpDeltaFlow.Compute`
  carries the delta along the run's own edges — a branch target inside the run and the fall-through
  — from the run head; a join of two different deltas, an instruction whose sp effect is not
  statically known, and a block entered only from another run leave the offset unknown (its
  accesses stay raw `(sp + 0x…)`).
- **The compiler must carry the same table.** Pass 1 measures with a neutral delta (a slot
  displacement changes no instruction length); with every label bound one more lowering per
  statement gives its instructions (forward branch targets are placeholders in pass 1); the table
  is computed over the function; the final lowering sets `LowerEnv.StackDelta` from it instead of
  calling `AdvanceStackDelta`. Without that, `compile --verify` fails at the first named slot whose
  linear delta is not the path delta (`_disk_inquire`'s `stringlen`, `move.w d2,34(sp)` lowered as
  `18(sp)`).
- **A block entered only from another run stays raw** (owner ↔ continuation, a branch from another
  function's run): `_ide_rw`'s `count`/`need_byteswap` are entered from `_ide_rw_cont`'s
  `bne.w $00E079A2`, `_gsx_xline`'s `L_00E21960` from three other runs — function-group deltas are
  their own ticket. 19 positional `out`/`inout` head parameters went with the same blocks.
- **A slot's width set comes from its accesses**: when an access goes raw, a slot can change type
  (u16 → u32) and lose its source name (`_gsx_xline`'s `ptscount` became `arg_04`).
- **The same bug produced *double declarations***: `_disk_inquire` had its five output slots
  declared twice (`out arg_14..arg_22 @ sp + 20..34` beside the read locals at 4..18) and `_abutton`
  had an extra `out arg_0c/arg_10` pair — the path delta consolidates them into `inout` head
  parameters at the true offsets.
- **A refusal fixture with a 0-length manifest now fails on `Place` first**: pass 1 no longer
  decides deltas, so the delta refusal moves to the final pass; give the fixture a manifest that
  covers its statements.
- A fixture for the fix itself: contiguous code with two pops and an `rts`, then the block the
  `beq.s` jumps to — the emitter names the slot at the branch's delta (4) and the ROM round-trips
  equal; the linear walk would say 12.

## The cross-run stack-pointer offset (#729) — the fixpoint and its traps

Landed: `SpDeltaFlow.ComputeAcross` in the emitter (`BuildProjectV2`, the unframed runs' table
before the statement loop) and the same table in `Compiler.cs` (every function's pass-2a
instructions collected first, then one fixpoint). `Compute` stays the in-run table.

- **One whole-image fixpoint over the unframed runs.** Every run head that is not a continuation
  is seeded 0 (a function head and a shared `run_` tail are their own frame); the edges are the
  in-run ones plus every cross-run `Bcc`/`Bra`/`Dbcc`/absolute-`Jmp` into another run's interior
  (a shared tail) or to a **continuation's** head, carrying the source's value plus the source's
  own change; a `bsr` and a jump to a function head (a tail call) carry nothing. A join of two
  different *known* values is a conflict (unknown), an unknown source carries nothing across the
  edge. Exclude framed runs (`LINK a6` carries no sp delta — the code is `a6`-relative, and
  including them invents conflicts at the frame boundary) and their continuations on both sides.
- **Store the head-relative offset, never the absolute value.** The table is `value − base` per
  statement, a head run's base being 0 and a continuation's base the value at its head:
  `CONTINUATION_PARAMETERS` rows, `TryParameter` and the compiler's `LowerEnv.StackDelta` all read
  head-relative offsets. Writing the raw value shifts every continuation offset by its base.
- **Fall back to the in-run table; never turn a known statement unknown.** A continuation whose
  head has no known incoming value (a jump-table switch, an unknown source) leaves its base
  unresolved; an unknown source carries nothing. Both leave the #724 in-run result in place — a
  naive fixpoint that propagates unknown *loses* known statements by the hundreds (`_do_format`,
  `_fs_input` and their continuations).
- **A shared tail's jump carries the caller's delta in the callee's coordinates** (both heads are
  base 0, so the value is the caller's own delta): `_gsx_pline` 0xE21B22 (δ 0) → `_gsx_xline`
  `L_00E21960`. A `goto` to a **function head** (tail call) or a `bsr` carries nothing; only a
  `goto` to a continuation head sets its base.
- **The compiler groups by name**: a function named `<owner>_cont` / `<owner>_cont_N` is a
  continuation, every other function is a head, a `LINK` in the function's instructions is framed.
  It needs every function's pass-2a instructions before lowering — they were measured one function
  at a time before #729.
- **Re-implementing the delta rules in Python: `clr.l -(sp)` is −4, not −2.** A replica that used
  `clr.w`'s −2 for every size manufactured a conflict (`_fs_input` `L_00E218AC`, −252 vs −250);
  take the final numbers from the C# `SpDeltaFlow`/`Lowerer.StackDeltaChange`, not a replica (the
  replica's recovery count is a target, not a pin: it said 776, the C# landed 777).
- **Locating a function in `statementsText` needs the head's own line.** A bare `\b<name>\b`
  matches a caller's `uses(...)` annotation first; match `^<type>? <name>(… @ 0xADDR {` (each
  statement also carries its `// 0x…` comment) or a body read quotes another function's slots.
- **What it recovered on the shipped artifact**: 777 statements whose delta was unknown in-run
  become known; raw `(sp + 0x…)` accesses 567 → 557; five runs change text — `_ide_rw`'s
  `count @ sp + 10` and `need_byteswap @ sp + 18` (`0x00E079A2`, `0x00E079EE`), `_gsx_xline`'s
  `ptscount @ sp + 4` (restored as u16, so the long access at the same slot stays raw),
  `_ata_identify`'s `dev @ sp + 4`, `_termuser`'s `arg_08 @ sp + 8`, and `_ide_rw_cont`'s head
  parameters `arg_32`/`arg_3e`/`arg_42` (`inout`/`out` at `sp + 50/62/66`). Body slots 1 901 → 1 903
  = 1 781 named + 122 `arg_XX`; 94 heads carry 140 `out`/`inout` parameters (123 named); artifact
  3 977 968 B (sha256 `3d219e57…`), gzip 842 479 B (sha256 `6b787f51…`).
- **Fixtures** (`CheckReverseC` section 11, both round-tripping equal): a shared tail (`tail_a`
  pushes at −4 and branches into `tail_b`'s block after its `rts` → `u16 arg_04 @ sp + 4`) and a
  continuation (`cont_a_cont`'s head sets base −4; an interior block reached from the owner at −8
  is named head-relative `arg_06 @ sp + 6`, not `sp + 2`); `check-reversec` 186 → 188.
- **Two fixture traps.** The CFG does not decode code after an `rts`, so a block meant to sit
  inside another run must be *reached by a branch* and *contiguous in address* with that run's
  decoded instructions — otherwise it becomes a separate `_cont_2` run of its own (and a head-only
  continuation gets its own base). A non-canonical word (`103C AA01`) is the cheap gap that splits
  two runs at a chosen address.
- **`Lowerer.StackDeltaChange` treats a read of sp as unknown** (`move.l sp,d3`,
  `move.l sp,124(a6)` — any `AddressRegister` a7 operand, source or destination) **and
  `lea d(sp),aN` counts as a 4-byte slot access** of the slot it addresses. Widening the first
  (only a *written* a7 operand moves sp) recovers 60 more statements (837) and ~12 names
  (`_gr_rubwind`'s `pwend`/`phend`, `_gr_dragbox`'s `pdx`/`pdy`, `_menu_sr`'s `imenu`/`tree`/`saveit`,
  `_dir_op`'s `pdst_path`, `_ins_shortcut`'s `my`/`mx`, `_fs_input`'s `pisel`, `_findit`'s
  `arg_08`, `_any_vec`, `_check_read_byte`), but a newly-known `lea 50(sp),a0` then collides widths
  at the slot it addresses (`_enter`'s `arg_06` disappears: `cmpi.w 6(sp)` width 2 beside the lea's
  width 4). The two rules must move together — filed as its own ticket, do not land the widening
  alone.
- **`git checkout -- <file>` throws away uncommitted work**: commit the code commit before a
  mutation experiment (proving a new fixture can go red reverted a whole rewrite here).

## The sixth residue sitting (#690): assembly entries with a C prototype, and the folded clone

- **An `.S` entry whose C prototype lives elsewhere in the tree is nameable from the prototype.**
  Three of them: `_run_calibration` (`bios/delay.c:44` `ULONG run_calibration(ULONG loopcount)`;
  `bios/delayasm.S:61` `move.l 4(a7),d0 //loopcount`), `_psetup` (`aes/gemasm.h:17`
  `void psetup(AESPD *p, PFVOID codevalue)`; `aes/gemasm.S:58-59` `movea.l 4(sp),a0 // AESPD *`
  and `move.l 8(sp),d0 // New process entry point`) and `_normal_blit`
  (`vdi/vdi_textblit.c:106` `void normal_blit(LOCALVARS *vars, UBYTE *src, UBYTE *dst)`;
  `vdi/vdi_tblit.S:245-247` `move.l 44+4/8/12(sp)` behind the 44-byte `movem`). The proof is the
  prototype's parameter order meeting the `.S` body's own sp offsets — take the prototype's names
  in order and check each offset the body reads; a `.S` entry with no prototype anywhere stays
  `arg_XX`.
- **A constant-propagation clone keeps its surviving parameter at offset 4.** `_find_pos`
  (`aes/gemobed.c:158` `static WORD find_pos(char *str, WORD pos)`) was emitted with `str` folded
  to its constant (`D.g_tmpstr`), so `pos` alone sits at entry offset 4 at width 2 and is read as
  `12(sp)` behind the two pushes; the table already has `(4, 4, "str")` and `(8, 2, "pos")` for the
  signature, and the extra row is `(4, 2, "pos")` — `TryParameter` keys on offset **and** width, so
  the two do not collide.
- **Rows go in the generator's `EXTRA_PARAMETERS`** (address, offset, width, name, evidence), emitted
  after `CONTINUATION_PARAMETERS`; the same rows cannot come from `find_signature` because there is no
  C definition to parse.
- **`scripts/build-emutos-reversec.sh` honours `ANALYSIS_CLI`.** An exported `ANALYSIS_CLI` from a
  sibling worktree (left over from a `./verify` run) makes the script regenerate with *that* tree's
  CLI: the artifact comes back byte-identical to the previous one, the shas do not move, and the
  generator's new rows look ignored (`unset ANALYSIS_CLI` before the script; check the CLI binary's
  mtime and compare a direct `decompile --out` of the same image).
