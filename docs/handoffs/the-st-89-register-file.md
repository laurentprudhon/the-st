# the-st — `#89`'s bank, cut 2: which register file, then which size

> **EXECUTED — cut 2, the register file and the size** (2026-12-03). `73d58b5` on
> `89-decode-golden` (rebased onto `main` `74e5210`) + the docs commit beside it:
> `Decode.RegisterFile`/`DestinationFile(op)` read at the eight ALU-destination sites through one
> `AluIntoRegisterAsync`, and `Decode.OperandSize(op)` with `Make`'s `MOVEM`-bit-6 and
> memory-shift overrides. Golden **byte-identical** (65 536 / 65 536); MAME **317 500 / 317 500**
> state and exact-clock (127 files, 0 failures); CLK full **863 265 / 1 000 060** (exact-clock
> 819 372, the documented set); folds **`c637ed7a… / bfff33b1…`, desktop 1123, 40 486.2 pops** —
> main's pair, unmoved; `runs/20261203T224654Z/shape` — corpus/folds/interface PASS, G8 delta
> median **+0.23 ms** (inside `parent + 0.3`) with the absolute row red on the **parent** too
> (the host was carrying three sessions; the brief's own note says quote the median, never
> re-bless). `scripts/validate.sh`: every row green except G8's absolute **11.50 of 11.00 ms**
> (`runs/20261203T225028Z`). **The bank is closed**; the state of play and the one piece left of
> `#89` are `docs/handoffs/the-st-89-after-the-bank.md`.

**Repo**: branch `89-decode-golden` (rebased on `main` `74e5210`; the vector cut is `edd24d1`), pushed.
**Next ticket**: still **`#89`** — *the decode: A1/A2/A3 as named C#, the IRD PLA bank, and a
65 536-opcode golden*. **The vector cut is in** (`edd24d1`): `Decode.Vector(op)` and
`ExceptionVector` are named, every instruction entry site reads them, and the golden, the corpus
and the folds are unmoved (`docs/handoffs/the-st-89-the-ird-bank.md` is stamped). What is left of
the bank is **which register file** (§2) and **which size** (§3) — in that order — and then
**`#154`** (§4).

## 1. The state of play

- `Decode.Vector(op)` → `ExceptionVector` (`Illegal`, `DivideByZero`, `Check`, `Trapv`,
  `Privilege`, `Trace`, `LineA`, `LineF`, `Trap`, `None`), `internal`, next to `Ioc`/`Priv`.
  `Trap` is the base 32 and the number is the opcode's field; `Trace` is the boundary's, read
  directly as `Decode.ExceptionVector.Trace`.
- The 22 instruction entry sites read it instead of a literal; the interrupt's autovector and the
  group-0 `2`/`3` pair stay where they are (the acknowledge's, and the fault's class for `#93`).
- The families whose scripts raise 4 themselves carry their legal-class lists in the decode:
  `ControlTransferEaEncoded` (`JMP`/`JSR`), `MovemEaEncoded` (the two directions), and
  `DataAlterableEncoded` (`TAS`, `NBCD`). That is the first piece of `#154`'s decode half and it
  must not be duplicated there.
- The golden is **byte-identical** (65 536 / 65 536, four columns). The trap column is still
  `Ioc`/`Priv`; `Vector` is not in it and must not be: the column says whether the encoding traps,
  the function says where the machine goes.
- The bar this slice measured: shape `runs/20261203T003329Z/shape` — corpus 317 500 / 317 500 both
  columns, folds `c637ed7a… / bfff33b1…` at desktop 1123 and 40 486.2 pops, interface PASS, G8
  delta median +0.18 ms (parent 11.93 / 11.27 / 11.44 vs child 11.99 / 12.22 / 11.62 at n 799;
  the absolute row is red on the parent too). `validate.sh` at `runs/20261203T003908Z`: every row
  green except G8 11.03 of 11.00 ms.

## 2. Which register file (the next cut)

The ALU's destination file is the call site's choice today: two methods,
`AluIntoDataRegisterAsync` and `AluIntoAddressRegisterAsync` (`M68000.Scripts.cs:636`, `:682`),
and eight call sites:

| site | operand | file today |
|---|---|---|
| `AluLongShapeAsync:341` | `opmode 2`, `<ea>,Dn` | data |
| `AluLongShapeAsync:354` | `opmode 6`, `Dn,<ea>` with mode 0 | data |
| `AluLongShapeAsync:380` | `opmode 7`, `ADDA`/`SUBA.l` | address |
| `ImmediateLongAsync:1228` | the `ImmediateFeed.DataRegister` branch of `Decode.A2` | data |
| `QuickLongAsync:1267` | `mode 1`, `An` | address |
| `QuickLongAsync:1273` | `mode 0`, `Dn` | data |
| `AluWordAsync:1845` | `opmode 3`, `<ea>,An` | address |
| `QuickWordAsync:1936` | `mode 1`, `An` | address |

The word forms of the immediate and quick blocks write `Set16H`/`Set16L` directly — the same
decision spelled as a section write. `FtuMode`/`FtuRegister` are the EA field, not the file, and
`Set16H`/`Set16L` are the register file's section accessors, not the bank's answer.

**What the bank says.** `m68000-silicon-implementation.md` §9 (Galibert, ijor): the IRD PLA bank is
what tells the nanocode *"if RX and RY are address or data registers … or if RX is actually the
temporary register, the USP, or actually from a MOVEM register list."* So the named answer is a
`RegisterFile` per operand slot (`Data`, `Address`, `Temporary`/`AT`, `Usp`, `MovemList`), keyed on
`IRD`, and one ALU-destination method takes it instead of the two.

**The phase caveat is the trap.** A family with two effective addresses asks the bank once per
operand, and the phase is the script's own state: `A3` already answers `None` for `OR.l <ea>,Dn`
for this reason (`docs/handoffs/the-st-89-after-a2a3.md` §2.2). A function that answers one file
per word is a guess unless the slot is a parameter — take the slot the nano word selects (`RX` or
`RY`), not the mnemonic.

**The MOVEM walk is not RX/RY.** Its file is the list's line (`MovemRegister`, `D0–D7`/`A0–A7`),
so the bank's answer there is a list entry, and the walk's `SetMovemRegister` already names it.
Do not force MOVEM into the two-file switch.

**Witness**: the corpus is the whole witness (a wrong file writes the wrong register; 317 500 on
both columns is the bar). The golden cannot see it — no column carries a register number — so a
`RegisterFile` change must show the corpus green and the folds unmoved, and the golden
byte-identical is the proof the dispatch did not move.

## 3. Which size (after the register file)

`Decoded.Size` is the operand size for the families whose `Make` passes `withSize` (`MOVEQ`,
`EXT`, `DIVU`/`DIVS`, `ADDA`/`SUBA`/`CMPA`), and the encoding's raw field for the rest. That is
the trap: **`MOVEM`'s bit 6 is word/long, not the size code**, so `Decoded.Size` reads 0/1 where
the operand is 1/2, and the scripts spell `(op & 0x0040) != 0 ? 2 : 1` twice
(`MovemStoreAsync`, `MovemLoadAsync`). The shift block's memory form has the same shape (size 3
means word). Give those families `withSize` in `Make` first, then delete the re-derivations — in
that order, or the scripts read a different number than they write.

The rest of the cut is a search for `Size(`, `SizeMask`, `SizeBytes`, `(op >> 6) & 3` and
`0x0040` in `M68000.Scripts.cs` and `M68000.Timing.cs`: each is either the operand size (use
`Decoded.Size`) or the encoding's own field (keep it, and say why). `M68000.Timing.cs`'s
`InstructionOwnClocks` keys on the encoding and is not the operand's size — do not fold it in.

## 4. `#154`, the user of the bank

`#154`'s decode half is the legal EA class and size per operation — the 9 796 words of FINDINGS
row 92. The vector cut wrote the classes for the families whose scripts already raise 4
(`JMP`/`JSR`, `MOVEM`, `TAS`, `NBCD`); the rest of the per-operation term list belongs with `A3`
and this bank. Write it once, here, or it gets written twice. The machine half (a vector-4 entry
before the family's first state) and the "exception actually taken" instrument are `#154`'s; do
not land a behaviour change under `#89`.

## 5. The bar (every cut)

`decode-golden` **byte-identical** (65 536 / 65 536, four columns) unless the dispatch moves, in
which case the handler column is a re-bless the owner words, with the diff in hand. MAME
**317 500 / 317 500** state *and* exact-clock; CLK full **863 265 / 1 000 060** (exact-clock
819 372), red set identical; folds **`c637ed7a… / bfff33b1…`, desktop executed 1123, 40 486.2
pops**; `cpu-surface` 0 divergences; `gen.py` Sync+Folded Release builds; `scripts/validate.sh`
PASS. G8: `parent + 0.3 ms` at equal `frame_n`, never above 11.0; the absolute row is host-bound
on this box, so quote the median of three interleaved pairs and the spread, and never re-bless or
tune for it.

## 6. Traps

1. **Do not grow the surface.** `RegisterFile`, like `ExceptionVector`, is `internal` (CS0050 for a
   private enum behind an internal return type); `cpu-surface` stays frozen.
2. **A file is not a size.** `Set16H`/`Set16L` are the section accessors (the register file's
   high/low halves), and `FtuMode`/`FtuRegister` are the EA field — none of them is the bank's
   "which register file".
3. **The phase is the script's.** A two-address family's answer needs the slot; a single answer per
   word is the shape `A3` refused and the reason `OR.l <ea>,Dn` is still `None`.
4. **MOVEM's list line is its own class.** `MovemRegister`/`SetMovemRegister` already name
   `m_da[m_movems]`; the bank says "list entry", not Data or Address.
5. **`Decoded.Size` is the encoding's field until `Make` overrides it.** MOVEM (bit 6) and a
   shift's memory form (size 3) are the two that read differently from the operand.
6. **The corpus is the witness; the golden is not.** No column carries a register number or a size,
   so a wrong file is a corpus failure, and a byte-identical golden says only that the dispatch
   did not move.
7. **Rebase and re-measure.** The branch has been rebased twice; a fold pair quoted from a
   pre-rebase tree is another machine's.

## 7. Reading list

`#89` and its six comments; `docs/handoffs/the-st-89-the-ird-bank.md` (the vector cut, stamped);
`docs/handoffs/the-st-89-after-a2a3.md` (A2/A3 and the phase caveat);
`docs/handoffs/the-st-89-after-a1.md` (the terms); `research/m68000-silicon-implementation.md` §9
(the bank's three names, the 70→200 expansion) and §12 (what is not published);
`design/cpu-silicon-todo.md` §9's rows; `design/cpu-silicon.md` §4 and §6; the skill
`the-st-68000-core` §2, §7 and `references/decode-golden.md`; FINDINGS row 92.
