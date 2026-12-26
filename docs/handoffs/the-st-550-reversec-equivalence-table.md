# #550 — the reverse C instruction equivalence table: every instruction family and addressing mode, for the owner's validation

> **Brief written 2026-12-26 on `origin/main` `445e52e8`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 block was run end to end; the readings it printed are quoted below and were taken
> on that sha. Ticket **#550** (map #549), open, unassigned. **One sitting, one artefact: a table the
> owner validates** — no parser, lowerer or compiler edit lands in this ticket (that is #552).
>
> This is the first gate of the reversible C v2: the owner's ruling of 2026-12-26 is *"confirm, but
> create an equivalence table for all the instruction families and addressing modes first, and ask me
> to validate before moving on"*. Its sibling design door is #551 (declaration and function syntax);
> the other four frontier doors are #561, #563, #565, #569.

## Next ticket

**#550** — the equivalence table. It blocks #552 (compiler v2) together with #551; the owner validates
the posted table before either implementation starts. A session on this ticket writes the table, the
generator or checker that keeps it honest, and posts it for validation — it does **not** start the
compiler even if the table feels settled.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-550; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 550-reversec-equivalence-table \
    /opt/data/the-st-wt/550-reversec-equivalence-table origin/main
cd /opt/data/the-st-wt/550-reversec-equivalence-table
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-reversec | grep -cE '^ *ok '                                   # 102 ok, 0 FAIL
$H check-reversec | grep -E 'rows [0-9]+, families|opcodes 65536'       # rows 78, families 78; swept 45815, identical 45815, illegal refused 19721
$H check-reversec | grep -E 'census: .*instructions'                    # fixture: 56 instructions — tier 1: 26, tier 2: 30, tier 3: 0; families 36
```

Expected on `445e52e8` (2026-12-26): `check-reversec` **102** ok, 0 FAIL; the table prints
`rows 78, families 78` and the sweep `swept 45815, identical 45815, illegal refused 19721,
reader-null 0, spelling-refused 0, different words 0`.

## 1. What the tree hands you (taken on `445e52e8`)

| fact | value |
|---|---|
| the table as data | `src/TheST.Emulator/Analysis/ReverseC/LoweringTable.cs`: `LoweringRow(Family, Mnemonic, Tier, Sizes, OperatorForms, IntrinsicForm, SugarForms)`, one row per `M68000.Family` in the decoder's enum order, **78 rows = 78 families** (`M68000.Decode.cs:47` `enum Family`) |
| tier census of the table | `Operator` **21** families (`move movea moveq andi ori eori add adda addi addq sub suba subi subq and or eor asl asr lsl lsr`), `Intrinsic` **54**, `Sugar` **2** (`Bcc`/`Bra`), `Refused` **1** (`Illegal`) |
| the parser/lowerer side | `ReverseC/Parser.cs` (~1 050 lines), `Lowerer.cs` (~2 460), `Compiler.cs` (~600), `SugarRegistry.cs` (617 — 856 catalogue entries), `Disassembly/InstructionEncoder.cs`, `Disassembly/Instruction.cs` (`OperandKind` enum line 7) |
| what the check already grades | `tools/validation-harness/CheckReverseC.cs`: the fixture round trip (`56 instructions — tier 1: 26, tier 2: 30, tier 3: 0; families 36`), **totality over the 65 536 first words** (every decoded word → statement text → parse → same words), one row per family in enum order, the tier census, tier-3 sugar patterns, the catalogue sugars |
| the rule the ticket implements | owner ruling 2026-12-26 (quoted in #550 and the map #549 Notes): *"confirm, but create an equivalence table for all the instruction families and addressing modes first, and ask me to validate before moving on"* |
| the notation today | `.hermes/skills/the-st-disk-analysis/references/reversible-c.md` (the three tiers, the lowering contract, the small-constant rule: `d0w = 5` → `moveq`, so `move.w #5,d0` is spelled `move_w(5, d0w)`); `design/analysis-toolchain.md` §5 (starts at line 487) |
| what the table lacks | an addressing-mode dimension: `LoweringRow` has `Sizes` and free-text `OperatorForms`/`IntrinsicForm` only; the modes live in the decoded instruction (`Decoded.Mode/Register/SourceMode/SourceRegister`, `OperandKind`) and in `Lowerer.Resolved` |
| not this ticket | #441 (the reversible **assembly** front-end, a mnemonic parser over the same compiler) is a deferred candidate — do not build an assembler here |

## 2. The asks, in order

### A1 — the table: one row per instruction family × operand size × addressing mode

Extend the representation so the table carries the **addressing modes** the owner asked for — derive
the mode vocabulary from the tree's own model (`OperandKind`, `Decoded.Mode`/`SourceMode`, the
effective-address classes the `Lowerer` resolves), never a fresh taxonomy. One row per
`(family, size, mode(s))` giving:

1. the **C spelling** — the operator/assignment form where one exists (`dst = src`, `dNl = c`,
   `dst += c` with c in 1..8 → `addq`, `aN += src` → `adda`, …), or the named intrinsic otherwise;
2. the **lowered instruction** (mnemonic, size, operand forms) and a **bytes witness** as at least one
   encoded example word/stream (generated, not typed);
3. the **intrinsic fallback** where no C spelling fits (`movem`, `movep`, `lea`, `pea`, `exg`,
   `swap`, `link`, `unlk`, `move sr/ccr/usp`, `cmp`, `negs`, `ext`, `mulu/muls/divu/divs`, bcd ops,
   `btst/bchg/bclr/bset`, `bcc/bra/bsr/dbcc/scc/jmp/jsr/rts/rtr/rte`, `trap`, `trapv`, `chk`,
   `nop`, `stop`, `reset`).

State the rule once, in the document, with its worked edge cases: **one spelling, one lowering**;
the declaration's type and location choose the size and the addressing mode; the small-constant
rules (`0` → `clr`? `1..8` → `moveq`/`addq`/`subq`; `move.w #5,d0` stays the intrinsic because the
spelling `d0w = 5` lowers to `moveq`) — resolve every place where today's `OperatorForms` text is
vague (`"typed lvalues … the alias or cast pins the size"`, `"with c outside 1..8 (or on memory…)"`)
into an explicit row or an explicit intrinsic.

### A2 — the document and the generator/checker

- The deliverable document: a new `design/reverse-c-notation.md` (or a dated section of
  `design/analysis-toolchain.md` §5 — say which in the PR and keep one home) carrying the table and
  the rules, **generated** from the tree's own `LoweringTable` plus a per-family mode list so the
  document and the code cannot drift; commit the generator (a `scripts/` Python or a harness check
  row) and have it fail on: a decodable family with no row, a row whose spelling re-encodes to
  different words, a row whose witness does not match `InstructionEncoder`.
- A coverage row in `check-reversec` (or a new `check-lowering-table` with a `validate.sh` row):
  every family the decoder produces has ≥1 row; every operator row lowers to the exact words; the
  totality sweep of A0's spellings over the 65 536 first words (bytes → spelling → parse → bytes
  equal, or refused by name). A negative proof quoted in the record: break one row, show the check
  red, restore.
- Keep the existing `check-reversec` 102 rows green (or record the new count after the last edit to
  the check file and quote that run everywhere).

### A3 — post it for the owner's validation and stop

Post the table (or the PR link plus the section) as a comment on #550, with the three or four
contested spellings as numbered questions in the body list (one line each: decision, recommendation,
cost). Do not launch #552 work until he validates. If he asks for changes, PATCH the same comment
(one current plan) and revise the document in place.

## 3. The bar to reproduce

- `check-reversec` **102** ok, 0 FAIL (on `445e52e8`, before the change); the new/changed count
  quoted from a run taken **after** the last edit to the check file.
- The sweep line: `opcodes 65536: swept 45815, identical 45815, illegal refused 19721,
  reader-null 0, spelling-refused 0, different words 0`.
- No `.cs` under `src/TheST.Machine` moves: `git diff --stat <base> HEAD -- src/TheST.Machine` empty.
- `check-emutos-reversible` **18** ok, 0 FAIL (38.7 s on `445e52e8`) stays green — the table change
  must not move any project's compiled bytes; no project is converted in this ticket.
- For a documentation/table change with no compiled-source move, prove it the tree's way: the
  content-address hash `git ls-tree -r <tree-ish> -- src tools tests '*.sln' | sha256sum` equal
  before and after a docs-only commit, or quote the harness rows re-taken on the branch.

## 4. Traps

1. **`LoweringTable` is one row per family in enum order and `check-reversec` asserts it** (`rows 78,
   families 78`; "one row per family in the decoder's own enum order"). A design that adds rows per
   (family, mode) either extends the row type and that assertion, or keeps the one-row-per-family
   table and puts the mode breakdown in a companion table keyed by family — say which and update the
   check in the same commit.
2. **The small-constant rule is the contract, not an optimisation.** `d0w = 5` lowers to `moveq`;
   therefore the original `move.w #5,d0` is spelled `move_w(5, d0w)`. Any "tidy" table that says
   `d0w = 5` is both `moveq` and `move.w` breaks the round trip: those are two rows or the intrinsic
   wins.
3. **Mode and size come from the decoded word, not from a guess**: read `Decoded` (`Size`, `Mode`,
   `SourceMode`) and `Lowerer.Resolved` (`ReverseC/Lowerer.cs:278`) to define the mode names; the
   effective-address classes (`abs.w`, `abs.l` 24/28/32-bit, `d16(aN)`, `(d8,aN,Xn)`, `(aN)+`,
   `-(aN)`, `(d16,PC)`, immediate) are in `Instruction.cs`/`Lowerer.cs`.
4. **The `abs_l(0xFFFF8800)` forms are not `lea`**: the machine's fixed addresses and the 24/28/32-bit
   absolute encodings are part of the mode dimension; the corpus's 21 operator families already
   include `d0l`/`aN` casts — check the `Lowerer`'s absolute-address rules before writing the row.
5. **Do not edit the shared clone.** `/opt/data/the-st` is typed in by sibling sessions; work in the
   `550-…` worktree, stage paths explicitly (never `git add -A`), and commit messages through `-F`.
6. **A check's `ok` count is the check file's property.** Run the check after the last edit to the
   check file and quote that run — never an earlier number copied into the doc and the PR.
7. **`git push` loses races** (other sessions push): test `git push` directly (not through a pipe),
   fetch and rebase on rejection, retry.

## 5. Reading list

- Ticket **#550** (this one) and the map **#549** Notes (owner rulings 2026-12-26).
- `design/analysis-toolchain.md` §5 (line 487) — the reversible C, the three tiers, the lowering contract.
- `.hermes/skills/the-st-disk-analysis/references/reversible-c.md` — the notation as written today.
- `src/TheST.Emulator/Analysis/ReverseC/LoweringTable.cs` (78 rows), `Lowerer.cs`, `Compiler.cs`, `Parser.cs`, `Model.cs` (`MachineObjects`), `SugarRegistry.cs`.
- `src/TheST.Emulator/Analysis/Disassembly/Instruction.cs` (`OperandKind`), `InstructionEncoder.cs`.
- `tools/validation-harness/CheckReverseC.cs` — the fixture, the sweep, the rows that already grade the table.
- `src/TheST.Machine/Cpu/M68000.Decode.cs:47` — the 78-family enum.
