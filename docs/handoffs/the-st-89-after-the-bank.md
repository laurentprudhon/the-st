# the-st — `#89` after the bank: the register file, the size, and the one piece left

> **Superseded by `the-st-89-after-the-ledger.md`**: the branch was ported onto `main`'s SimTask engine
> (`f3eebe2`) and the `IsScripted` ledger retired into the decode (`ad4a543`). §4's first item is done;
> the numbers in §3 belong to the pre-port tree.

**Repo**: branch `89-decode-golden` at `73d58b5`, rebased on `main` `74e5210`, pushed.
**Next ticket**: still **`#89`**, and one piece of it: the ticket's *Done* is "the dispatch is one
named hierarchy with no opcode-mask arithmetic outside the decode (`IsScriptedX(op)`-style
predicates retire into it)". The bank's three decisions are in (cut 1 `edd24d1` the vector, cut 2
`73d58b5` the register file and the size); what remains is **the `IsScripted*` ledger and
`M68000.Timing.cs`'s table retiring into the decode**, one family at a time, the golden diff at
each step. Then **`#154`**, whose decode half this bank is the first half of (§5).

## 1. The bank is closed: three decisions, named

| output | where | read at |
|---|---|---|
| which vector | `Decode.ExceptionVector` / `Vector(op)` (cut 1, `edd24d1`) | all 22 instruction entry sites; the interrupt's autovector and the group-0 `2`/`3` pair stay in the machine |
| which register file | `Decode.RegisterFile` / `DestinationFile(op)` (cut 2) | the eight ALU-destination sites, through one `AluIntoRegisterAsync(file, …)` |
| which size | `Decode.OperandSize(op)` (cut 2) | the four `MOVEM` size sites; `Make`'s override is the decode's, once |

**The register file.** `RegisterFile` is `internal`, with the bank's five files: `Data`,
`Address`, `Temporary` (`AT`), `Usp`, `MovemList`. `DestinationFile(op)` answers for the
*families whose destination is one of the two ALU tails* — `Add`/`Sub`/`And`/`Or`/`Eor` are
`Data`, `Adda`/`Suba`/`Cmpa` (both sizes) are `Address`, the immediates are `Data` on mode 0 and
`None` elsewhere, the quicks are `Data`/`Address` on mode 0/1 — and `None` for the rest, whose
script writes its destination itself (`MOVE`, the `MOVEM` walk, `MUL`/`DIV`'s latch, the
single-operand block).

**The phase is in the name, and that is the cut's answer to the brief's trap.** The bank is
asked once per operand, so a function `File(op)` that answered both would be the guess `A3`
refused (`OR.l <ea>,Dn` is still `None` there). `DestinationFile` answers the *destination*
slot — the one the eight tails write — and the source slot's file stays with the
effective-address machinery. `Temporary`/`Usp`/`MovemList` are named and **not returned**:
`AT`/`USP` are `_at`/`_usp`, and a `MOVEM` walk's file is its list's line, which
`MovemRegister`/`SetMovemRegister` already names. The walk is not an RX/RY question.

The two methods became one: `AluIntoRegisterAsync(Decode.RegisterFile file, int rx, AluLong kind,
uint source, int clocks)` — the data branch keeps `roml*`/`roal*`, the address branch keeps
`romm*`/`rorm*` (no flags, `set_16l`/`set_16h` on `An`), and each keeps its listing block, the
charges right-aligned at the format's column.

**The size.** `OperandSize(op)` is `A1(op).Size`, i.e. the decoded record's size — with
`Make`'s override now carrying the two families whose encoding field is not the operand's:
`MOVEM`'s bit 6 (`0x0040`, word/long — the raw field reads 2/3 where the operand is 1/2) and a
shift's memory form (3 means word). The four `(op & 0x0040) != 0 ? 2 : 1` spellings are gone
from `MovemStoreAsync`, `MovemPredecrementAsync`'s word/long dispatch, `MovemLoadAsync` and
`MovemPostIncrementAsync`. `Decode.Size(op)` and `FtuSize` stay **the encoding's own field**,
which is what the clocks table and the form tests ask, and the two consumers that meant the
form say so where they read it: `A3`'s shift arm (`Size(opcode) == 3`) and the disassembler's
memory-shift branch.

**The surface did not grow**: `RegisterFile` is `internal` (CS0050 for a private enum behind an
internal return type, as with `AluLong`); `cpu-surface` reads 0 divergences.

## 2. The size audit the brief asked for, and its result

The search was `Size(`, `SizeMask`, `SizeBytes`, `(op >> 6) & 3` and `0x0040` in
`M68000.Scripts.cs` and `M68000.Timing.cs`. After this cut:

- **every `(op >> 6) & 3` left in the scripts is a form or ledger test, not the operand's size**:
  the eight `IsScripted*` predicates that key on it (`IsScriptedImmediateLong` 2,
  `IsScriptedQuickLong` 2, `IsScriptedImmediateWord` 1, `IsScriptedQuickWord` 1,
  `IsScriptedDecrementBranch` 3, `IsScriptedCmpm` ≠3, `IsScriptedSingleOperand`'s per-size test,
  `IsScriptedExchangeLong` 2), `MOVEP`'s `form` (bits 7-6 are the mode: memory→register
  word/long, register→memory word/long), and the bit operations' `operation` (bits 7-6 are the
  *operation*, not a size). They stay, and they are what the ledger retirement will move into
  the decode as a whole, not one at a time.
- **`SizeMask`/`SizeBytes` sites are the operand's size**, and the `size` they take comes from
  `FtuSize` — the FTU latch, which `SetFtu` fills with the encoding's own byte. For those
  families the field *is* the operand's size, so the latch is the answer; the two families where
  it is not ask `OperandSize` (and `MOVEM` cannot read `FtuSize` anyway: the walk overwrites
  `m_ftu` with the register list, `m_ftu = m_dbin`).
- **`M68000.Timing.cs`'s `int size = (op >> 6) & 0x3` stays**: `InstructionOwnClocks` charges a
  *shape* (family, size field, EA mode), not an operand, and the shapes it keys on are the
  encoding's. Folding `OperandSize` in would key a MOVEM charge on 1/2 where the table's rows are
  written for the word/long bit.

## 3. The bar

**This slice's measurements** (commit `73d58b5`; stamps `runs/20261203T224654Z/shape` and
`runs/20261204T000933Z/shape` — two A/Bs, the host loaded for both):

| row | measured | status |
|---|---|---|
| `decode-golden` | 65 536 / 65 536 words, byte-identical (four columns) | PASS |
| corpus MAME | 317 500 / 317 500 state, 317 500 exact-clock, 127 files, 0 failures (11.5 s) | PASS |
| CLK full (`--dir tests/680x0/full`) | 863 265 / 1 000 060, exact-clock 819 372, 124 files | the documented set |
| folds | `c637ed7a… / bfff33b1…`, desktop executed 1123 (`_frclock` 1114, sampled 1126), **40 486.2 pops a frame** | PASS — main's blessed pair, unmoved |
| G8 (pair 1) | parent 11.52 / 11.23 / 11.76 vs child 11.77 / 11.46 / 11.96 ms at n 799; deltas +0.20 / +0.23 / +0.25, median **+0.23 ms** | inside `parent + 0.3`; the absolute median (11.77) over 11.0 on the **parent** too (11.52) |
| G8 (pair 2, three sessions stopped) | parent 15.15 / 12.69 / 11.77 vs child 13.04 / 12.15 / 11.32 ms; deltas −2.11 / −0.54 / −0.45, median **−0.54 ms** | inside the bar and the child the faster side; the absolute row (12.15) still over 11.0 — the host, not the commit |
| interface | `cpu-surface` PASS (frozen, 0 divergences); `gen.py` Sync+Folded; the two variants build in Release | PASS |

`comment-states.py --check src/TheST.Machine/Cpu/M68000.Scripts.cs`: **0 findings** (the merged
method's address block had to shift its charges four columns left — a block nested one `if`
deeper no longer ends at column 104).

`scripts/validate.sh` (`runs/20261203T225028Z`): **every row green except G8's absolute 11.50 of
11.00 ms** — the boot, the layers, the FDC, the drive, the write path, the witness goldens, G1/G2/G3,
golden and `cpu-surface` all pass; the budget row is the host-bound one the brief warns about, and it
is **not** re-blessed.

## 4. Next, in order

1. **`#89`'s last piece: retire the `IsScripted*` ledger into the decode.** The ticket's *Done*
   says "no opcode-mask arithmetic outside the decode"; today the eleven predicates are a second
   table beside `A1`, and `FamilyOf`+the golden are what keep them agreeing. Move them family by
   family, the golden diff at each step; a family whose script is the decode's path should be
   asked for its handler, not re-recognised by a mask.
2. **`#154`, the user of the bank.** Its decode half is the legal EA class and size per
   operation — the 9 796 words of FINDINGS row 92. This cut wrote the *destination file* and the
   *operand size*; the class list per (operation, address) is what `A3`'s `None` waits for, and
   the machine half (a vector-4 entry before the family's first state, and the "exception
   actually taken" instrument) is `#154`'s own. **Do not land a behaviour change under `#89`.**
3. `Instruments.Instruction`/`Family` keep composing **on read** from `IRD` and the decode; a
   string in the Release loop is a G8 cost with no owner.

## 5. Traps this cut adds

1. **A size is two questions.** `Decode.Size`/`FtuSize` is the *encoding's* field (a form test, a
   clocks shape); `OperandSize` is the *operand's*. A family that overrides one must not leave a
   consumer reading the other believing it is the size: `A3`'s shift arm and the disassembler's
   memory-shift branch were exactly that, and both now say so in a comment.
2. **The slot is the state's, not the mnemonic's.** In `EOR.l Dn,<ea>` the destination is RY and
   in `OR.l <ea>,Dn` it is RX (`roal2`'s `set_16l(m_da[ry])` against `roml2`'s `m_da[rx]`); the
   script passes the register number it writes and the decode names the file. Never re-derive the
   file from "the destination operand of the mnemonic".
3. **`MOVEM`'s size bit is not the size code, and its `FtuSize` is the mask.** `OperandSize` is
   the only readable size inside a `MOVEM` script; the walk has overwritten `_ftu` with the list.
4. **A merged block's state comments move.** `comment-states.py` wants the charge at column 104;
   nesting a listing block one `if` deeper shifts every line four right and the checker reports
   "line is 108 wide" — shift the padding, not the text.
5. **The corpus is the witness for both answers; the golden is not.** No column carries a
   register number or a size, so a wrong file is a corpus failure and a byte-identical golden
   says only that the dispatch did not move. `DestinationFile`'s answer is total but unwitnessed
   beyond the eight sites — grow it only where a script reads it.
6. **Rebase and re-measure.** The branch has been rebased three times; a fold pair quoted from a
   pre-rebase tree is another machine's.

## 6. Reading list

`#89` and its seven comments; `docs/handoffs/the-st-89-register-file.md` (this cut's brief, stamped);
`docs/handoffs/the-st-89-the-ird-bank.md` (cut 1, stamped); `docs/handoffs/the-st-89-after-a2a3.md`
(A2/A3 and the phase caveat); `research/m68000-silicon-implementation.md` §9 (the bank's five files
and the 70→200 expansion) and §12 (what is not published); `design/cpu-silicon-todo.md` §9's rows
(now four aligned / one difference); `design/cpu-silicon.md` §4 and §6; `design/cpu-scripts.md`'s
comment format; the skill `the-st-68000-core` §2, §7 and `references/decode-golden.md`;
`tests/680x0/FINDINGS.md` row 92.
