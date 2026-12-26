# #553 — the reverse C emitter, rename/retype and excerpt on the v2 notation

> **Brief written 2026-12-26 on `origin/main` `40159221`** (host `7aecd6e9d21c`), after #552
> merged; its §0 block was run end to end in a throwaway worktree off that sha and removed.
> Ticket **#553** (map #549), open, assigned to the session that filed this brief. **#552 is
> closed** (merged `40159221`); the design is ruled in `design/analysis-toolchain.md` **§5.5**
> (5.5.1–5.5.14), and the compiler already accepts every v2 declaration and statement.

## Next ticket

**#553** — the emitter side of the v2 notation: `Decompiler` writes typed, placed declarations,
signatures, locals and v2 operator spellings; the rename/retype pass covers variables,
parameters, struct fields, structs, arrays and tables; `excerpt` and `check-citations` work on
the v2 text. It blocks **#554** (EmuTOS migrated first), then **#555** (the Rick Dangerous
projects) and **#556** (the shared structures and tables). The other frontier doors are #561,
#563, #565, #569.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-553; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 553-reverse-c-emitter-rename-excerpt \
    /opt/data/the-st-wt/553-reverse-c-emitter-rename-excerpt origin/main
cd /opt/data/the-st-wt/553-reverse-c-emitter-rename-excerpt
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-reversec | grep -cE '^ *ok '                                   # 116 ok, 0 FAIL
$H check-lowering-table | grep -cE '^ *ok '                             # 17 ok, 0 FAIL
$H check-citations | grep -cE '^ *ok '                                  # 15 ok, 0 FAIL
$H check-emutos-reversible | grep -c '   ok '                           # 18 ok, 0 FAIL (38 s)
$CLI compile --verify /opt/data/the-st-software/revivals/rick-dangerous/project/body | head -c 160
#   {"ok":true,"verb":"compile","verify":true,"equal":true,"segments":[{"segment":"image","equal":true,
#    "originalBytes":226120,...}
```

Expected on `40159221` (2026-12-26): all green (re-taken in the throwaway run). The compiler
accepts v2; the **decompiler and the project files are still old notation** — that is this
ticket.

## 1. What the tree hands you (taken on `40159221`)

| mechanism | where | state today |
|---|---|---|
| the ruled design | `design/analysis-toolchain.md` **§5.5** (5.5.1–5.5.14) | §5.5.1–5.5.14 landed as a ruling; §5.5.13 compatibility, §5.5.14 owner's rulings |
| the v2 compiler | `src/TheST.Emulator/Analysis/ReverseC/{Parser,Model,Lowerer,Compiler}.cs` | accepts §5.5 and lowers to exact words; old notation stays accepted side by side (`check-reversec` 116 ok = 102 old + 14 v2 rows; sweep 45 815 identical / 19 721 illegal refused) |
| the instruction table | `design/reverse-c-notation.md` — 1 799 rows (690 operator, 1 109 intrinsic), 77 families, 15 `OperandKind` modes; `EquivalenceTable`, `check-lowering-table` 17 ok, generator `scripts/derive-reverse-c-notation.sh` | unchanged by #552; §5.5.13 says the table is the authority for spellings |
| the emitter today | `src/TheST.Emulator/Analysis/ReverseC/Decompiler.cs` (2 125 lines): `Decompile` `:60`, `DecompileRom` `:123`, `BuildProject` `:189`, `RenderStatement` `:1437`, `RenderIntrinsic` `:1464`, `RenderByteArray` `:1389`, `Renderer` `:2046` | old notation only: `void name(void) @ 0xADDR {`, `L_` labels, `d_` `u8` blobs / `u32` fixup initialisers, tier-1 operator text from `EquivalenceTable`, tier-2 intrinsics, tier-3 sugars; end-of-line `  // 0x…` listing; no typed placements, signatures, locals, views, enums, comparisons/conditions/named labels, `[until S]` |
| the rename pass today | `Kit.cs:246` (`SessionVerb`), `src/TheST.Emulator/Analysis/Session/SessionStore.cs`; skills `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`, `.hermes/skills/the-st-game-revival/references/process.md` | **no CLI rename/retype verb**: a manual word-bounded replacement in `decl/declarations.c` + `src/statements.c` after the store names a hex address; functions and whole-extent `d_` blobs only. Store names are `{address (hex only), name, kind, evidence}`, kinds `function label data variable struct constant trap`; `session --lint` checks hex address, name, kind, evidence; variables inside a larger blob stay literals |
| the excerpt / citations | `src/TheST.Emulator/Analysis/Guide/GuideCitations.cs`: `FunctionPattern`/`BlockHeadPattern` `:72-73` (already widened for parameters + `uses(...)` in #552), `ArrayPattern` `:75`, `StructPattern` `:76`; `Excerpt` `:329`; `GuideCli.cs:102`; `CheckCitations.cs` 15 ok | `excerpt` copies the block verbatim (head to closing brace at column 0); vocabulary scans functions, `T[ count] @ addr` arrays, `struct Name x @ addr`; typed scalar declarations, enums, `[until S]` arrays and typed fields are not yet in its patterns |
| the shipped EmuTOS artifact | `roms/emutos-1.4/etos256uk-reversec/project.json` (4 382 721 B, sha256 `2917bb8772ce0123fddd0a471e18eb57c8bf30362534273b8e1c2f2c9e93cf34`; gzip 868 038 B, sha256 `4f363ae35f2b883b355e152b8f4838beaaaa5a80d4887ff35bcf1eeee8bfec63`); `scripts/build-emutos-reversec.sh`; `CheckEmutosReversible.cs` §5 shipping row | old notation and **must stay unchanged until #554**. `check-emutos-reversible` 18 ok asserts: `compile --verify` equal; **regeneration by `decompile` byte-identical to the shipped project**; embedded `EmutosProject` 54 178 statements, bijection; `build-emutos-reversec.sh` proves REBUILD-IDENTICAL |
| the real project | `/opt/data/the-st-software/revivals/rick-dangerous/project/body` — 132 functions, 226 120 bytes, old notation; `./verify` runs `analysis-cli compile --verify "$here"` with `ANALYSIS_CLI=<Release binary>` | old notation; **do not edit it in place** in this ticket (copy to scratch for the rename/retype witness) |
| gates | `check-reversec` 116 ok; `check-lowering-table` 17 ok; `check-citations` 15 ok; `check-emutos-reversible` 18 ok; RD body `compile --verify` `equal: true` 226 120 bytes | green on `40159221` |
| must not move | no `.cs` under `src/TheST.Machine`; no byte of the shipped EmuTOS or RD projects before #554/#555; the gate counts stay green | — |

Worked facts the emitter must reproduce (from §5.5): EmuTOS `_valid_drive` `0x00E35624` (`link
a6,#-4`; `move.w 8(a6),d0`; pushes a2,d2; locals `a6-2`/`a6-1`), `_send_ide_command`
`0x00E07D18` reads/writes `8(a6)` and `10(a6)` (`inout`), `rect_contains_point` `0x0003F572`
(`out bool inside @ c`), `sound_play` `0x000368BA` (`uses(...)`); RD `player_die` `0x0003E3D0`
(`cmpi.w #$0080,$0003C33E` then `bge.s $0003E42A`), `blit_strip_to_both_pages` `0x000367DA`
(`dbf d0,$000367EE`).

## 2. The asks, in order

### A1 — the v2 emitter

Make `Decompiler` write the ruled v2 notation (the default `decompile`, `Decompile` and
`DecompileRom`), while keeping the shipped EmuTOS artifact's old-notation regeneration possible
(see A1.5):

1. **Declarations**: emit typed, placed declarations with generated names for every memory
   access (width and signedness from the instruction: `u8`/`u16`/`u32`/`s8`/`s16`/`s32` name `@
   0xADDR;`), views for unreferenced bytes (`u8 name[count] @ 0xADDR;`), spelled initialisers
   only where the value is the point, packed structs/enums/arrays where the store/analysis knows
   one, residue for the rest. The declarations partition TEXT+DATA exactly once (coverage), keep
   the fixup/relocation slots (`u32 … = symbol/0x…`), and `DataRegions` names every piece. Use
   generated names (`u16 d_0003C33E @ 0x0003C33E;` etc.) until the naming pass names them.
2. **Statements**: emit the canonical v2 spellings of §5.5 and `design/reverse-c-notation.md`:
   typed literals (`0x80w`, `5b`, `0xFFl`, `-1w`), bare registers where a declaration or the
   other side carries the width, `sr = a <op> b;`, `sr = test(a);`, `if (sr.<cc>) goto[.s] L;`,
   `goto[.s] L;`, `dbranch(dn, sr.<cc>, L);`, `byte = sr.<cc>;`, `sr.<flag> = 0|1;`, named
   labels (`name:` function-scoped; top-level `label name @ 0xADDR;` for branch targets not
   followed by a statement), `enter_frame`/`leave_frame`/`push`/`pop`, `movea`/`ada`/`addq`
   word forms inferred from declared widths, signed memory shifts (`asr`), `p->f`/`s.f` where a
   typed pointer/struct is declared. Keep the tier-2 mnemonic intrinsic wherever the table has
   no operator row or the candidate does not reproduce the exact words; check every candidate
   through the compiler's own lowering (`MatchesSequence`/`Lowerer`), one statement per
   instruction, measured length unchanged. The end-of-line listing comment `  // 0xAAAAAAA
   <listing>` stays (design §5.5.11, owner ruling 8 — the ticket body's "comment above each
   statement line" is not the ruling); a comment above is only a semantic note from the
   annotations/store, never a repeat of address or listing.
3. **Function heads and locals**: emit outputs only — `out`/`inout` parameters mandatory,
   `in` omitted (owner ruling 5), result in `d0` as the function result type (`u16`, `u32`, or
   `void`), flag output `out bool name @ c|z|v|n|x` when a flag is set; `uses(...)` when names
   are resolved (a name the compiler accepts, or omit absent); `TBD` where a signature is not
   yet discoverable. Locals go one line before first use in the statement stream (`u16 drive @
   a6 + 8;`, `u8 info[2] @ a6 - 2;`, register aliases where used), no bytes/layout row/census
   line; frame detection for `enter_frame(a6, -N)` / `leave_frame` / stack slots; a signature
   never changes a lowered word.
4. **Views and data**: a placed declaration without `= …` is a view (manifest bytes copied,
   coverage counts it); a spelled `= { … }` is written and verified; struct arrays and `[until
   S]` arrays where the store/analysis knows the structure/terminator; `DataRegions` carries
   both kinds and the round-trip report still names the failing region and line.
5. **The legacy path is required by the bar**: `check-emutos-reversible` 18 asserts that a fresh
   `decompile` of the 262 144-byte ROM is **byte-identical** to the shipped old-notation
   `project.json`, and `scripts/build-emutos-reversec.sh` asserts REBUILD-IDENTICAL; the shipped
   project must not change before #554. Keep old-notation emission available in the decompiler
   (e.g. a `Notation`/`--notation old` switch defaulting to the new v2 output) and route the
   shipped regeneration (`scripts/build-emutos-reversec.sh` and the Shipping row of
   `CheckEmutosReversible.cs`) through it until #554 flips the artifact. Prove both: old mode
   regenerates the shipped project byte-identically (`git diff --exit-code` on
   `roms/emutos-1.4/etos256uk-reversec/`), and default v2 mode round-trips the fixture and the
   totality sweep equal.
6. **Checks**: update `CheckReverseC` fixture rows that assert today's old-notation output to
   the v2 text (statements canonical forms, comments, rename/retype row, sugar lines, census
   counts if any), keep the sweep (65 536 first words -> 45 815 identical / 19 721 illegal), and
   quote the new counts after the last edit. A statement line still contains `  // 0x` so the
   statement-line counters keep working.

### A2 — rename and retype on the v2 notation

Today the rename pass is a manual skill procedure and the session store can name only hex
addresses; functions and whole-extent `d_` blobs are the only renaming objects. Extend it to
all v2 declaration kinds:

- **Store/session model**: allow evidence-anchored names for variables and parameters at
  register/stack placements (`@ d0`, `@ a6 + 8`), struct fields (`struct Name` + field / offset),
  structs, arrays and tables, beside the existing address rows; keep existing
  `the-st/analysis/1` documents parsing and lint-clean (additive fields or a versioned shape,
  update `SessionStore.Lint`/`Merge`/serialisation and every consumer — `GuideCitations` store
  names, `check-citations` — and document the shape). A name still needs a body fact as
  evidence; a duplicate/invalid location is flagged.
- **Rename pass**: a deterministic pass over a project directory (or `project.json`) reading its
  declarations and statements, rewriting the declaration and every use in `decl/declarations.c`
  and `src/statements.c` for functions, labels, data blobs, variables, parameters, struct fields,
  structs, arrays and tables. Scope-aware (function-local parameters/locals, struct fields inside
  their struct, labels in their function, globals unique), word-bounded identifiers, comments and
  end-of-line listings preserved, unknown/ambiguous names refused by name. Record the name and
  evidence in the store (`analysis-cli session --store <dir> --lint` must be clean, exit 0) and
  prove `./verify` / `analysis-cli compile --verify` `equal: true` after each edit. Expose it as
  a deterministic CLI verb/helper with tests and update the tools table in
  `design/analysis-toolchain.md` §7.1 (and the skills' rename pass references) to the extended
  forms; do not edit the shipped RD/EmuTOS projects in place.
- **Retype pass**: declare a named memory region as a struct or a scalar of a given type (e.g.
  `u16 player_x @ 0x0003C33E;` or `struct Entity entities[until 0xFFFFw] @ 0x0003C2EE;`) with
  every use rewritten (`*(u16*)0x3C33E` <-> `player_x`, field accesses where the packed layout
  matches and the offsets/widths are exact; casts only where no declaration stands, §5.5.12).
  Refuse a layout/extent mismatch by name; keep coverage exact; prove `equal: true` after each
  edit.
- **Witness**: a fixture project in v2 with all the kinds, and a real function copied to scratch
  (e.g. RD body `player_die` or EmuTOS `_valid_drive`/`_send_ide_command`): apply a rename and a
  retype, `./verify` `equal: true` after each edit, store `--lint` clean, and the project's bytes
  still the image's bytes.

### A3 — excerpt and citations on v2

`excerpt` copies the block verbatim (head line `result-type name(parameters [uses(names)]) @
0xADDR {` to the closing brace at column 0); #552 widened `FunctionPattern`/`BlockHeadPattern`
already. On a v2-emitted project prove it prints the v2 head, parameter list, `uses(...)`, local
declarations, named labels, end-of-line listings and semantic comments, and refuses unknown /
ambiguous names by name as today. Extend the `GuideCitations` vocabulary reader (`ArrayPattern`,
`StructPattern`, and new patterns for typed scalar declarations, enums and `[until S]` arrays) so
a guide citing v2 names/addresses resolves; update the `CheckCitations` fixture to a v2-shaped
project (typed declarations, struct fields, enums, locals, parameters) and keep `check-citations`
0 unresolved (quote its new count after the last edit; baseline 15 ok).

### A4 — witnesses and scope guard

- `Decompiler` v2 output -> `compile --verify` `equal: true` on the literal fixture PRG and on
  the totality sweep (45 815 instructions identical, 19 721 illegal refused); the shipped
  artifact regenerates byte-identically in legacy mode and still compiles equal.
- rename + retype on a real function -> `./verify` `equal: true` after each edit; store
  `session --lint` clean; `excerpt` v2 output fenced verbatim; `check-citations` clean.
- old gates after the last edit: `check-reversec`, `check-lowering-table` 17,
  `check-citations`, `check-emutos-reversible` 18, RD body `compile --verify` `equal: true`
  (226 120 bytes); `git diff --stat <base> HEAD -- src/TheST.Machine` empty; no shipped project
  byte changes before #554/#555.

## 3. The bar to reproduce

- On `40159221`: `check-reversec` **116** ok, 0 FAIL; `check-lowering-table` **17** ok;
  `check-citations` **15** ok; `check-emutos-reversible` **18** ok; RD body `compile --verify`
  `equal: true`, 226 120 image bytes.
- The sweep line stays `opcodes 65536: swept 45815, identical 45815, illegal refused 19721,
  reader-null 0, spelling-refused 0, different words 0`.
- Your run after the last edit: quote every count and every `FAIL`; build the harness project
  explicitly before quoting it; quote the shipped artifact's sha256/size unchanged
  (`2917bb87…`, 4 382 721 B; gzip `4f363ae3…`, 868 038 B) and the RD body project unchanged.
- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.

## 4. Traps

1. **The ruled text is `design/analysis-toolchain.md` §5.5, not the ticket body.** The listing
   comment stays at the end of the statement line (owner ruling 8, §5.5.11); the ticket's
   "comment above each statement line" is not the ruling. `in` parameters are omitted by the
   emitter; only `out`/`inout` are emitted; a head is one line; labels sit at column 0; a local
   declaration is not a statement and emits no bytes/line/census row.
2. **Do not break the shipped EmuTOS row by switching the default emitter.** The old-notation
   artifact must remain regenerated byte-identically and compile equal until #554; keep a
   `--notation old`/`Notation.Old` path and route `scripts/build-emutos-reversec.sh` and the
   Shipping row of `CheckEmutosReversible.cs` through it. Never regenerate/commit
   `roms/emutos-1.4/etos256uk-reversec/` in #553.
3. **One statement = one instruction; the compiler's own lowering decides.** Emit a v2 spelling
   only when lowering it reproduces the instruction's exact words; otherwise use the tier-2
   intrinsic. `design/reverse-c-notation.md` is the authority for rows; where a spelling and a
   row disagree the row wins (and the generator is fixed in the same commit if a row moves).
4. **Views vs spelled initialisers and fixups.** A view copies the manifest bytes and counts in
   coverage; a spelled initialiser must verify equal; the relocated longwords keep the
   manifest's slot set (never infer relocation from value ranges — #460), and `DataRegions`
   names both so the round-trip report names the line.
5. **Labels and lines.** `name:` is function-scoped and `label name @ 0xADDR;` is global; the
   label readers (`Decompiler.cs` label renderer/`BranchTarget`, `Lowerer.BranchTarget`,
   `CheckReverseC` label/rename rows) move together. Declaration lines shift statement line
   numbers in `RoundTrip` reports but `EmutosProject`'s address<->line bijection is over
   statements only; `EmutosShipped` asserts 54 178 statements on the shipped artifact.
6. **Emitter signatures must not invent words.** The compiler ignores a signature for lowering;
   `TBD` is the placeholder for unknown parameters; do not guess names/evidence; generated names
   must be deterministic and unique; an emitter-local declaration for a stack slot/register
   alias must match the width and placement rules of §5.5.1–§5.5.7.
7. **Rename/retype safety.** Scope-aware, word-bounded replacement in both `decl/declarations.c`
   and `src/statements.c`; preserve comments/listings; never edit `/opt/data/the-st-software`
   shipped projects in place (copy to scratch); `./verify` needs
   `ANALYSIS_CLI=<worktree Release binary>`; store `session --lint` exits 1 while flagged; an
   existing store document without new fields must still parse and lint clean.
8. **Citation vocabulary.** `GuideCitations` reads declarations with `ArrayPattern`/`StructPattern`;
   v2 typed scalars, enums, struct fields and `[until S]` arrays are new names a guide may cite —
   extend the vocabulary and the fixture, and quote the check's count after the last edit. The
   excerpt is verbatim (never re-render it).
9. **Environment.** Run gates in a fresh worktree off `origin/main`; the harness project must be
   built explicitly; `TMPDIR=/opt/data/cache/scratch-553` must exist before `dotnet build` or
   MSBuild fails with MSB4223 (`dotnet build-server shutdown` then rebuild); don't edit the
   shared clone; work in the `553-…` worktree, stage explicit paths, commit messages through
   `-F`.

## 5. Reading list

- Tickets **#553**, **#552** (closed, merged `40159221`), **#551**, **#550**; map **#549**
  Notes and Tickets table (A3).
- `design/analysis-toolchain.md` §5.5 (all of 5.5.1–5.5.14; especially 5.5.6 signatures, 5.5.7
  locals, 5.5.8 structs/pointers, 5.5.10 views/residue/emission, 5.5.11 comments, 5.5.12
  inference/errors, 5.5.13 compatibility, 5.5.14 rulings), §5.1–§5.3, §4.3, §5.6, §7.1 verbs
  table.
- `src/TheST.Emulator/Analysis/ReverseC/{Decompiler,Model,Parser,Lowerer,Compiler,Project,RoundTrip,EmutosProject}.cs`;
  `src/TheST.Emulator/Analysis/Guide/{GuideCitations,GuideCli}.cs`;
  `src/TheST.Emulator/Analysis/Kit.cs`, `src/TheST.Emulator/Analysis/Session/SessionStore.cs`.
- `tools/validation-harness/{CheckReverseC,CheckLoweringTable,CheckCitations,CheckEmutosReversible}.cs`;
  `scripts/build-emutos-reversec.sh`.
- `docs/handoffs/the-st-552-reverse-c-compiler-v2.md` (now the closing state),
  `docs/handoffs/the-st-551-reversec-v2-syntax.md`,
  `docs/handoffs/the-st-550-reversec-equivalence-table.md`.
- `roms/emutos-1.4/etos256uk-reversec/{README.md,project.json}`;
  `/opt/data/the-st-software/revivals/rick-dangerous/project/body/`.
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`,
  `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`,
  `.hermes/skills/the-st-game-revival/references/process.md` (rename/retype pass).
