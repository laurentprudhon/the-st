# #624 — Reverse C: byte views of a parameter, and the flag spelling `sr.<bit>`

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`. Numbers re-taken on
> `origin/main` **`e5dce9c0`** (#608's merge; the EmuTOS analysis files are unchanged since
> `57a855d6`). Ticket **#624**, assigned.

## 1. the ticket and the two rulings

The two notation gaps the #622 pass could not close alone; the owner ruled both on 2026-12-27.

1. **The 17 sub-word slots — option (b), a derived declaration name.** A byte inside a word or
   pointer parameter gets a declaration named after the parameter it views (e.g. `<param>_b<k>` at
   the byte's offset inside the parameter), accepted inside a parameter's byte range, with a
   `check-reversec` fixture proving the name lowers back to the exact words. The parameter itself is
   then declared at its own width when its bytes are viewed — today `_set_dma_addr()` shows **no**
   parameter at all, only three `arg_` locals.
2. **The 28 flag-named parameters — change the flag spelling to `sr.<bit>`.** The five
   condition-code bits are spelled `sr.c`, `sr.v`, `sr.z`, `sr.n`, `sr.x` wherever they are named
   (they already are in a flag write and in a condition); the bare letters `x`, `n`, `c`, `v`, `z`
   stop being reserved words, so the 28 slots take their **source names** with no suffix.

**Consequence for the C already written:** the old `@ c` placement exists in the Rick Dangerous
`body` project (in `/opt/data/the-st-software`) and in a harness fixture; both move to `@ sr.c` in
the same pass (§4 step C). Any shipped project that carries a bare flag letter breaks with the
change — the sweep is part of the ticket, not an afterthought.

## 2. §0 — the one thing first

```sh
cd /opt/data/the-st
git fetch -q origin
git worktree add -b 624-byte-views-flag-names /opt/data/the-st-wt/624-byte-views-flag-names origin/main
cd /opt/data/the-st-wt/624-byte-views-flag-names
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug 2>&1 | tail -3
dotnet build tools/validation-harness/validation-harness.csproj -c Debug 2>&1 | tail -2   # the harness's own build
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec 2>&1 | tail -1             # PASS — 147 ok
$H check-machine-vocabulary 2>&1 | tail -1   # PASS — 15 ok
$H check-citations 2>&1 | tail -1            # PASS — 15 ok
scripts/check-layers.sh                      # PASS — Host -> Emulator -> Machine, no edge up
```

Tooling-only ticket: `src/TheST.Machine` does not move, no `scripts/validate.sh` end to end.

## 3. what the tree hands you

Artifact on `d83ae00b` (after #623's landing moved it): `project.json` **3 954 509 B** sha256
`4d977b4b7d51bd09bae857f92e15940eb72695a0e0dc7936d38cab7943aff796`; `project.json.gz` **830 084 B**
sha256 `fc05467da2a78fb0707f0d68a9f940cf56dbc384a796c77bebd9d79c0d04e6b7`; `compile --verify`
`equal: true`. Census: 54 521 instructions / 54 171 statements / 1 283 functions, 1 428 heads,
84 226 data bytes (82 962 unknown), 19 enums / 311 enumerators.

Body slot locals: 1 909 = **1 524 named + 385 positional**; the 385 split 196 `sub_` / 62 assembly /
53 continuation / **28 flag-named** / **17 sub-word** / 13 beyond-parameter / 16 other. Head
parameters: 154 `out`/`inout` in 93 heads, **52** positional of the 154.

| class | on `e5dce9c0` | examples | where |
|---|---|---|---|
| sub-word slots (17) | a byte inside a word/pointer parameter | `_set_dma_addr` (`sp + 5/6/7`, source `void set_dma_addr(UBYTE *addr)` `bios/dma.c:13`, body reads `b[3] b[2] b[1]`); `_bconout5` (`sp + 7`, `LONG bconout5(WORD dev, WORD ch)` `chardev.c:98`); `_ikbd_writeb` (`sp + 5`, `void ikbd_writeb(UBYTE b)` `ikbd.c:957`) | emitted `u8 arg_XX @ sp + k;` |
| flag-named slots (28) | source parameter called `x`, `n`, `c`, `v`, `z` | `_move_cursor` (`x` at `sp + 4` stays `arg_04`, beside `y @ sp + 6`, `conout.c:416`); `_toupper` `c` (`string.c:170`); `_memcmp` `n` (`string.c:122`); `_decr_curdir_usage` `n` (`fsdir.c:1195`); `_inside` `x` (`rectfunc.c:20`) | generator `RESERVED_NAMES`, emitter `IsSafeSlotName` |

The notation as it stands (the facts the change rests on):

- a flag write is already `sr.c = 1;` / `sr.c = 0;` — `Lowerer.LowerFlagAssign` (~2735) lowers it to
  `ori.b #1,ccr` / `andi.b #$FE,ccr`, and `check-reversec` has `sr.x = 1;` in a fixture; a condition
  is `sr.ne`, `sr.cs`, `sr.lt` …; `sr.x` is read as the flag (`'sr.x' has no branch condition`).
- the bare letters are reserved in **three** places:
  1. `Parser.ParsePlacement` (~884–949) takes any identifier that is not a register or a constant
     after `@` as a flag name — the flag-parameter form `out bool inside @ c` (parser and lowerer
     both validate c/v/z/n/x; `Lowerer` ~282: *"the flags are c, v, z, n, x"*).
  2. `MachineObjects.TryParseRegister` (`Model.cs` ~352) accepts `n`/`z`/`v`/`c`/`x` as
     pseudo-registers (register `−1`) — the branch that `Decompiler.V2.IsSafeSlotName` (~1536) and
     the generator's `RESERVED_NAMES` both lean on.
  3. the lowerer's `IsFlag` refusals (`'x' is a flag, not an operand` / `not an assignment target`).
- **no statement in the shipped 54 171 uses a bare `x`/`n`/`c`/`v`/`z`** (0 occurrences of each):
  the letters are free to take names, and nothing in the EmuTOS project needs rewriting for the
  flags themselves.
- the reversible C already written that carries the old spelling:
  - `/opt/data/the-st-software/revivals/rick-dangerous/project/body/src/statements.c:4024`
    `out bool blocked @ c` (and 20 `sr.<flag> =` writes, which stay valid); line 1095
    `u16 x @ d0` — a binding named `x` that compiles today **only because the body never reads
    it**: a read would hit *"'x' is a flag, not an operand"*. The other three Rick Dangerous
    projects (`unpacked`, `rickprg`, `rickdat`) carry no flag placement.
  - `tools/validation-harness/CheckReverseC.cs:2044` — the fixture
    `void v2_flag(out bool inside @ c) … { sr.c = 1; … }`.
  - `design/analysis-toolchain.md:1080, 1107, 1140`; `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md:97`;
    `.hermes/skills/the-st-analysis-toolchain/references/naming-passes.md:266`.
- the generator's `RESERVED_NAMES` (`scripts/derive-emutos-source.py` ~250) holds
  `sp/sr/ccr/d0..d7/a0..a6/if/for/while/do/else/goto/struct/const/void/return` and **not** the five
  flag letters: the rows already exist in `Parameters`
  (`new(0x00E03A90, 4, 2, "x")` for `_move_cursor` beside `"y"`), and the emitter's
  `IsSafeSlotName` refuses them because `TryParseRegister` accepts the letters. Dropping that
  branch is the whole generator-side change.

## 4. the work, in order, with witnesses

### A. The flag spelling `sr.<bit>` (do this first — it unblocks the 28 names)

1. **Parser** (`Parser.cs` `ParsePlacement`): after `@`, accept `sr` `.` `<bit>` and build the same
   `RPlacementKind.Flag` with the bit name; the bare identifier is no longer a placement. Update
   the comment on `RPlacementKind.Flag` (`Model.cs:216`: `@ c|v|z|n|x` → `@ sr.c|sr.v|sr.z|sr.n|sr.x`).
2. **`Model.cs`**: drop the `name is "n" or "z" or "v" or "c" or "x"` branch from
   `TryParseRegister`; keep `IsFlag` (the parser still uses it for the `sr.<bit>` field name).
3. **`Lowerer.cs`**: the `IsFlag` refusals in `ResolveOperand` (~2277) and `ClassifyTarget`
   (~2466) — keep the message for a bare letter that is not a binding, but now an unbound `x`
   should read as an unknown identifier, not a flag; and `~421`'s name check
   (`TryParseRegister(...) || IsFlag(name)`) drops the pseudo-register part with the branch.
4. **Tests**: `CheckReverseC.cs:2044` fixture `@ c` → `@ sr.c`; add the refusal row for a bare flag
   used as a placement or an operand (name the new message); re-run `check-reversec`.
5. **Then the 28 names fall out**: `IsSafeSlotName` no longer rejects `x`/`n`/`c`/`v`/`z`, the
   generator's `Parameters` rows already carry them, so `_move_cursor` shows
   `u16 x @ sp + 4;` beside `u16 y @ sp + 6;` — regenerate the artifact, re-pin.

Witness: a `check-reversec` fixture with `out bool inside @ sr.c` and `sr.c = 1;` lowering to the
same words; the 28 slots named in the project (`grep ' x @ sp'` finds `_move_cursor`); `compile
--verify` `equal: true`; `REBUILD-IDENTICAL`.

### B. The derived declaration name for the 17 sub-word slots

1. **Notation**: a declaration whose offset lies strictly inside a parameter's byte range is
   accepted and named after the parameter (`<param>_b<k>`, k = the byte index inside the
   parameter: `addr_b1` at `sp + 5`, `addr_b2` at `sp + 6`, `addr_b3` at `sp + 7` for `addr @ sp + 4`
   width 4; `ch_b1` at `sp + 7` for `ch @ sp + 6` width 2; `b_b1` at `sp + 5` for the promoted
   `b @ sp + 4` width 1). Write the rule in `design/analysis-toolchain.md` §5.5 and add a row to
   `design/reverse-c-notation.md` if the spelling table carries declarations; the parser/lowerer
   must bind the derived name to the byte slot at its own offset and width.
2. **Emitter** (`Decompiler.V2.cs`, slot analysis ~1595–1710, `sourceSlotRanges`, `IsSafeSlotName`):
   when an access lies inside a source parameter's range and the parameter itself is not accessed
   at its own width, declare the parameter (its type at its entry offset) and name the byte slot
   `<param>_b<k>`; `IsSafeSlotName` accepts the derived name; the mixed-width tail-call rule of
   #614/#618 (an access that is NOT inside a parameter range stays raw) is unchanged.
3. Regenerate; the 17 slots rename (`_set_dma_addr`, `_bconout5`, `_bconout4`, `_bconout3`,
   `_ikbd_writeb`, `_giaccess`, `_scan`, `_dos_label`, `_ev_button` ×2, …); `_set_dma_addr()`
   becomes `void _set_dma_addr(u32 addr @ sp + 4)` with `u8 addr_b1 @ sp + 5;` …

Witness: a `check-reversec` fixture lowering `addr_b1` to the byte access words, and a refusal
row for a derived name outside a parameter's range; the 17 slots named; `compile --verify`
`equal: true`; `REBUILD-IDENTICAL`.

### C. Sweep the C already written (do not skip)

- `/opt/data/the-st-software/revivals/rick-dangerous/project/body/src/statements.c:4024`:
  `out bool blocked @ c` → `@ sr.c`; a commit in the `the-st-software` repo; re-run the four
  `./verify` with `ANALYSIS_CLI` set to this worktree's `analysis-cli` — all four `"equal":true`.
- `tools/validation-harness/CheckReverseC.cs` fixture; `design/analysis-toolchain.md:1080-1140`;
  the two skill references and the repo's `.hermes` copies (then copy the edited skills to
  `/opt/data/skills/`).
- `grep -rnE '@ (c|v|z|n|x)\b' --include=*.c --include=*.md .` and over `/opt/data/the-st-software`
  must come back empty; likewise a slot declared `x`/`n`/`c`/`v`/`z` that is now legal.

Witness: the four RD `./verify` `"equal":true`; the grep empty; the RD body's `u16 x @ d0` still
compiles (now as a real variable — check whether it should stay `x` or be renamed by its own
store).

## 5. the bar to reproduce

Tooling-only: **the machine does not move** — `git diff --stat origin/main -- src/TheST.Machine`
empty, no `scripts/validate.sh` end to end (say so in the record).

| witness | expected on the branch |
|---|---|
| `dotnet build TheST.sln -c Debug` and `-c Release` | `Build succeeded` |
| `check-reversec` | 147 ok + the new fixtures/refusals |
| `check-emutos-reversible` | 18 ok, pins moved together |
| `check-emutos-step` | 18 ok |
| `check-machine-vocabulary` | 15 ok (+ the new pass's rows if counts move) |
| `check-lowering-table` | 17 ok (plus a row if the spelling table grows) |
| `check-citations` | 15 ok (14 files, 221 address tokens, 26 mentions, 0 unresolved before new prose) |
| `check-st-calls` | 48 ok |
| four `cd /opt/data/the-st-software/revivals/rick-dangerous/project/<…> && ANALYSIS_CLI=… ./verify` | `"equal":true` |
| `scripts/check-layers.sh` | PASS |
| `scripts/build-emutos-reversec.sh` twice | `REBUILD-IDENTICAL` |
| `compile --verify project.json` | `equal: true` |

Move every pin in one pass when the artifact moves: `CheckEmutosReversible.cs`, README, csproj
comment, `design/analysis-toolchain.md`, guide ch07/ch12 and schemas 19/20.

## 6. traps

1. **The unused-`x` trap**: `u16 x @ d0` in the RD `body` project compiles today only because the
   body never reads it. Do not leave a repo half-migrated: the notation change, the fixture, the
   RD file and the skills move together.
2. **`IsSafeSlotName` reads `TryParseRegister`** — dropping the five-letter branch there and
   `Lowerer.cs:421`'s check are what free the names; the generator's `RESERVED_NAMES` does not
   carry the letters (verify), so a generator edit is not needed for the flags.
3. **A flag write stays `sr.c = 1`** — already the spelling; only the `@ <flag>` placement and the
   bare-token reservation change.
4. **The sub-word name is a byte slot, not a second parameter**: one name at the byte's own
   offset and width; the mixed-width rule (`_disk_rw`: the width matching the parameter is named,
   the other stays raw) and `sourceSlotRanges` semantics are kept.
5. **After the notation change the parser may now read a bare `x` as a binding** — check every
   `IsFlag` refusal row in `CheckReverseC.cs` and the "unknown condition"/"flag" messages.
6. **Guide citations**: backticked lowercase identifiers with `_` must resolve; the ch12 paragraph
   that explains the 28 flag-named slots and the 17 sub-word views must be rewritten (they are
   named after this ticket).
7. **`validate.sh` reruns the generator and diffs `EmutosSourceNames.cs`** — never hand-edit it;
   regenerate it and commit the table with the artifact.
8. **`ANALYSIS_CLI`** must point at this worktree's `analysis-cli` for the four RD `./verify`
   (otherwise they run the shared tree's older binary).
9. **Do not touch `src/TheST.Machine`.**

## 7. reading list

- Issue **#624** (the two rulings as comments, 2026-12-27); **`design/analysis-toolchain.md`**
  §5.5.12 (the flag placement, lines ~1080–1140) and the #622/#618 paragraphs;
  `design/reverse-c-notation.md` (the generated spelling table).
- `src/TheST.Emulator/Analysis/ReverseC/{Parser.cs (ParsePlacement), Model.cs (TryParseRegister,
  IsFlag), Lowerer.cs (LowerFlagAssign, the IsFlag refusals), Decompiler.V2.cs (IsSafeSlotName,
  sourceSlotRanges, slot analysis)}`.
- `scripts/derive-emutos-source.py` (`RESERVED_NAMES`, `parse_parameters`).
- `tools/validation-harness/CheckReverseC.cs` (the `@ c` fixture at ~2044, the refusal rows,
  section 11); `CheckMachineVocabulary.cs`.
- `/opt/data/the-st-software/revivals/rick-dangerous/project/body/src/statements.c:4024` and
  `:1095`; the four `verify` scripts.
- The guide's ch12 (the paragraph on the 28 flag-named and the 17 sub-word slots) and ch07.
