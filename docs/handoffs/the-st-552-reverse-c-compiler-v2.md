# #552 — the reverse C compiler v2: typed declarations, stack and register placement, function parameters, operator spellings

> **Brief written 2026-12-26 on `origin/main` `9ba46ff1`** (host `7aecd6e9d21c`), after #551 closed;
> its §0 block was run end to end in a throwaway worktree off that sha. Ticket **#552** (map #549),
> open, assigned to the session that filed this brief. **The design it implements is ruled**:
> `design/analysis-toolchain.md` **§5.5** (5.5.1–5.5.14). #550 and #551 are closed; the gates are
> green on `9ba46ff1`.

## Next ticket

**#552** — the compiler side of the v2 notation: `Parser`, `Model`, `Lowerer`, `Compiler` accept the
ruled syntax and lower it to the exact original words. It blocks #553 (the emitter, rename/retype
and excerpt pass), then #554 EmuTOS first, #555 the Rick Dangerous projects, #556 the shared
structures and tables. The other frontier doors are #561, #563, #565, #569.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-552; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 552-reverse-c-compiler-v2 \
    /opt/data/the-st-wt/552-reverse-c-compiler-v2 origin/main
cd /opt/data/the-st-wt/552-reverse-c-compiler-v2
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$H check-reversec | grep -cE '^ *ok '                                   # 102 ok, 0 FAIL
$H check-lowering-table | grep -cE '^ *ok '                             # 17 ok, 0 FAIL
$H check-emutos-reversible | grep -c '   ok '                           # 18 ok, 0 FAIL (38 s)
$CLI compile --verify /opt/data/the-st-software/revivals/rick-dangerous/project/body | head -c 160
#   {"ok":true,"verb":"compile","verify":true,"equal":true,"segments":[{"segment":"image","equal":true,
#    "originalBytes":226120,...
```

Expected on `9ba46ff1` (2026-12-26): all green (re-taken in the throwaway run). The tree still
holds the old notation only — the compiler does not accept §5.5 yet.

## 1. What the tree hands you (taken on `9ba46ff1`)

| fact | value |
|---|---|
| the ruled syntax | `design/analysis-toolchain.md` §5.5 (line 658): types, typed literals (`5b`/`5w`/`5l`) and the width rule; enums; placement `@ 0xADDR`/`@ dN`/`@ aN`/`@ aN ± k`/`@ sp ± k` and function-scoped register aliases (a re-declaration replaces the alias for the following lines); `enter_frame`/`leave_frame`/`push`/`pop`; `sr = a <op> b;` / `sr = test(a);` / `if (sr.<cc>) goto[.s] L;` / `goto[.s] L;` / `dbranch(dn, sr.<cc>, L);` / `byte = sr.<cc>;` / `sr.<flag> = 0\|1;` / named labels; parameters (`out`, `inout` mandatory, `in` optional and omitted by the emitter), result in `d0`, `uses(...)`, `TBD`; locals in the statement stream; packed structs with typed pointer fields and `p->f`/`s.f`; arrays `[count]` and `[until S]`; placed declarations as views (no initialiser = manifest bytes) or spelled initialisers; coverage with residue; comments (listing stays end-of-line, above only for meaning); inference, errors, compatibility |
| the table | `design/reverse-c-notation.md` — 1 799 rows (690 operator, 1 109 intrinsic) over 77 decodable families and 15 `OperandKind` modes; `EquivalenceTable`, `check-lowering-table` 17 ok; generator `scripts/derive-reverse-c-notation.sh` |
| the compiler | `src/TheST.Emulator/Analysis/ReverseC/{Parser,Model,Lowerer,Compiler,Decompiler,SugarRegistry,LoweringTable}.cs`; `Parser.cs` accepts today `void f(void) @ addr`, `u8 name[n] @ addr = { … };`, `if (cc) goto L`, labels `L_XXXXXXXX:`, `struct`; `Model.cs` has `RTranslationUnit`, `RDataDecl`, `RStruct`, `RConst`, `RFunction`, `MachineObjects`, `Conditions`; `Compiler.cs` two-pass layout, `Place`, byte coverage, measured-length assertion; `Lowerer.cs` tier-1 operators, tier-2 intrinsics, tier-3 sugars (incl. branch sugars `if (cc) goto L`, `while`, `for`, `dbf` intrinsic) |
| what is missing today | parameters (no model), register/stack placement, register aliases, enums, comparisons/conditions (`sr` is a non-lvalue in the Lowerer), named labels, `enter_frame`/`leave_frame`/`push`/`pop`, `[until S]`, view declarations, locals in the statement stream, `uses(...)`, `TBD`, typed pointer fields (`p->f`, `s.f`) |
| worked facts the examples rest on | EmuTOS `_valid_drive` `0x00E35624` (`link a6,#-4`; `move.w 8(a6),d0`; pushes a2,d2; locals at `a6-2`/`a6-1`); `_send_ide_command` `0x00E07D18` reads and writes back `8(a6)` and `10(a6)` (`inout`); RD `player_die` `0x0003E3D0` (`cmpi.w #$0080,$0003C33E` then `bge.s $0003E42A`); `blit_strip_to_both_pages` `0x000367DA` (`dbf d0,$000367EE`) |
| the gates | `check-reversec` 102 ok; `check-lowering-table` 17 ok; `check-emutos-reversible` 18 ok; RD body `compile --verify` equal (226 120 bytes); the shipped EmuTOS project and the four RD projects are old notation and unchanged |
| must not move | no `.cs` under `src/TheST.Machine`; no byte of the shipped EmuTOS or RD projects before #554/#555; the three gate counts stay green |

## 2. The asks, in order

### A1 — model and parser: the ruled declarations and statements

Accept and model, from `design/analysis-toolchain.md` §5.5:
- types and typed literals (`5b`/`5w`/`5l`, width only; the width rule; untyped constant adopts the
  other side; `moveq` only on a width-4 target; `x = 0` is a move, never `clr`), enums
  (`enum Name : T { … };`, enumerators as typed constants);
- placement: memory, data register, address register, stack slot (`@ a6 + 8`, `@ sp + 4`);
  function-scoped register aliases (the latest declaration holds for the following lines; no
  nested blocks); parameters (`out`/`inout` mandatory, `in` optional; result = output in `d0`;
  `uses(...)` resolved; `TBD`); locals in the statement stream (no bytes, no layout row, no data
  region); packed structs with typed pointer fields and `p->f` / `s.f`; arrays `[count]` and
  `[until S]`; placed declarations as views (no initialiser = the manifest's image bytes) or
  spelled initialisers; split coverage with residue (overlap and gap errors naming owners and the
  address);
- statements: `sr = a <op> b;`, `sr = test(a);`, `if (sr.<cc>) goto[.s] label;`, `goto[.s] label;`,
  `dbranch(dn, sr.<cc>, label);`, `byte = sr.<cc>;`, `sr.<flag> = 0|1;`, named labels (`name:` and
  top-level `label name @ 0xADDR;`), `enter_frame`/`leave_frame`/`push`/`pop`;
- every old form stays accepted unchanged (§5.5.13) and each new spelling lowers to its one row
  (`cmp`/`cmpi`/`cmpa`/`tst`, `bcc`/`bra`/`dbcc`/`scc`, `ori`/`andi` ccr, `link`/`unlk`,
  `move`/`movea` `-(An)`/`(An)+`).

### A2 — lowerer and compiler: exact words and the new checks

- one statement = one instruction (or the one fixed sugar pattern); the existing measured-length
  assertion stays;
- the named errors of §5.5.12 at the statement's line in the existing
  `compileError {file, line, error}` shape;
- signature checks (one binding per location, sizes agree, stack slots inside the frame, flags
  exist), no caller dataflow; `uses(...)` names resolved;
- the view branch in the data path: extent from type/count/until, bytes from the manifest original;
  `DataRegions` carries views as well as spelled pieces; coverage counts both;
- line numbering / census / excerpt rules of §5.5.7 and §5.5.11 (a declaration emits no bytes and
  no census line; the end-of-line `  // 0x` marker stays).

### A3 — witnesses

- fixtures for every §5.5 construct and every spelling row, each round-tripping equal; negative
  fixtures for: width mismatch, field outside struct, constant on the left of a comparison,
  unknown condition, `sr.x`, overlap, gap, `[until S]` not found, two bindings of one location,
  alias re-declaration scope;
- the totality sweep of the 65 536 first words through the compiler stays identical (`45 815`
  instructions, `19 721` illegal refused);
- old notation unchanged: `check-reversec` 102 ok, `check-lowering-table` 17, `check-emutos-reversible`
  18, RD body `compile --verify` equal (226 120 bytes) — quote the runs taken after the last edit
  to the checks;
- no project is migrated in this ticket; the shipped EmuTOS `project.json` and the four RD
  projects compile to the same bytes.

## 3. The bar to reproduce

- On `9ba46ff1`: `check-reversec` **102** ok, 0 FAIL; `check-lowering-table` **17** ok;
  `check-emutos-reversible` **18** ok; RD body `compile --verify` `equal: true`, 226 120 image
  bytes.
- Your run after the last edit: quote the counts and every `FAIL`; the sweep line stays
  `opcodes 65536: swept 45815, identical 45815, illegal refused 19721, reader-null 0,
  spelling-refused 0, different words 0`.
- `src/TheST.Machine` untouched: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.

## 4. Traps

1. **The ruled text is `design/analysis-toolchain.md` §5.5**, not the ticket body: where #552's
   body and §5.5 disagree (scope is the function; `out`/`inout` emitted, `in` omitted; the listing
   comment stays at the end of the line; `[until S]`), §5.5 wins.
2. **One spelling, one lowering.** The comparison relation lowers to nothing (`cmp`/`cmpi`/`cmpa`/
   `tst` are the instruction); `if (sr.cc) goto` is `bcc.w`, `goto.s` is `bra.s`, `dbranch` is Dbcc,
   `byte = sr.<cc>` is Scc, `sr.<flag> = 0|1` is ANDI/ORI to CCR. Check every spelling against
   `design/reverse-c-notation.md` §5 before implementing it.
3. **Structs are packed** (no padding, offsets in declaration order); a pointer field is 4 bytes
   like `u32`; `p->f` picks `(An)` / `(d16,An)` / abs and its width; a wrong offset is caught at
   the first access, a wrong extent by coverage.
4. **Views vs spelled initialisers** — no initialiser = manifest bytes (copy + coverage); an
   initialiser is written and verified; `DataRegions` names both so the round-trip report can name
   the line.
5. **`[until S]` scans at element stride** and ends immediately after the matching `|S|`-byte
   field; a padded terminator (spawn lists `00 FF 00 00 00 00`) is the explicit-count case; no match
   before the image end is an error naming the address.
6. **Function-scoped aliases** — the latest declaration holds for the following lines; a `{ … }`
   block is not a scope.
7. **Old notation stays green**: the shipped EmuTOS project (1 287 functions, 54 528 instructions)
   and the four RD projects are old notation and must compile to the same bytes.
8. **Do not edit the shared clone**; work in the `552-…` worktree, stage explicit paths, commit
   messages through `-F`.

## 5. Reading list

- Ticket **#552**, the map **#549** Notes; closed **#550** (`design/reverse-c-notation.md`) and
  **#551** (`design/analysis-toolchain.md` §5.5 line 658; §5.5.14 the rulings).
- `src/TheST.Emulator/Analysis/ReverseC/{Parser,Model,Lowerer,Compiler,Decompiler,SugarRegistry,LoweringTable}.cs`.
- `tools/validation-harness/CheckReverseC.cs` (fixture, sweep, row assertions),
  `CheckLoweringTable.cs`.
- `docs/handoffs/the-st-550-reversec-equivalence-table.md` (the gate this builds on).
- `roms/emutos-1.4/etos256uk-reversec/{README.md,project.json}` and
  `/opt/data/the-st-software/revivals/rick-dangerous/project/body/`.
