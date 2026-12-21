# The ALU matrix — where to look, and the three things about the landed code

**The table itself lives in `references/datapath-tables.md`** — the row PLA, the eight column lines, the
25 operations, the two mask sets and the column-1 rule, INHCC, the long path's columns, the constants ROM
and the FTU's separate field. That file also carries the per-instruction `row | column` table a family is
wired from, derived from `Decode.AluRowOf` plus `microcode-walk.py --op`. Read it first; this page is only
what the dump cannot tell you.

## The shape the C# took

`M68000.ControlStores.cs`: `AluRow`/`AluColumn`/`AluOp` and `AluCell(row, column)` — one switch, because
ADR 0015 §10 refuses a data table and the ROM's content is the code — then `Alu(row, column, a, b, finish,
inhibitCcr)`, `AluWide(row, source, destination, inhibitCcr)` (a long's two cells), `RunCell(op)`,
`FlagWrite(mask, clearOnlyZ)` and the three bodies `Arith`/`Logic`/`Extend`. The mask is status-word bits,
not an enum of its own: the dump's bit order is `FlagX`/`FlagN`/`FlagZ`/`FlagV`/`FlagC`. `Decode.AluRowOf(op)`
is the row PLA.

## An unwired cell must fail loudly

A cell with no body throws. Transcribe the matrix whole even while only some families call it, and wire one
family per commit with the corpus after each — a silent default would let the corpus "pass" on a cell no
state reaches, which is the one thing it cannot catch.

## The carry out of the top bit needs a sum wider than the operand

`(wide & ~mask)` is right at 8 and 16 bits and silently wrong at 32: the carry leaves the word entirely, so
every 32-bit carry reads as no carry. Sum in a `ulong` and test `(wide >> bits) & 1`, with `bits` = 8/16/32
from the `i=` field; subtraction wraps in the `ulong`, so the same bit is the borrow. Do not "simplify" it
back to the mask test.

## The long pair's three asymmetries, each paid for once

`AluWide(row, source, destination, …)` is two `Alu` calls and the two are **not** the same call:

1. **The destination is halved only when it is a value.** A comparison's second operand is the width mask and
   stays `0xffff` on both passes (`tsrl2`'s `alu_and(high16(d), 0xffff)`); halving it makes the second `and`
   write zero. TST.l read **1 702/2 500** before this was found.
2. **`chain` puts the `_u` form on the first pass too.** The `arx` rows write `sr_xnzvc_u` at *both* passes
   (NEGX.l `nnrl1`/`nnrl2`, ADDX.l `rorl1`/`rorl3`), and MAME spells that `_u` either as the finish bit or as
   the `arx` bit — at column 2 the two mask sets agree, so one flag serves both. NEGX.b/`.w` need it for
   their *single* pass as well (the old 32-bit helper hid this): 2 491/2 500 without.
3. **The high word's column is a property of the row, not of the call**: column 3 for rows 2/5/6/10/12 (the
   add/sub/cmp/addx/subx rows, where column 3 is the carry form — `addc`/`subc`, and on the `arx` rows the
   same op again, because the carry it reads is X), column 1 again for a comparison, column 2 elsewhere.

## A family's row/column table is a hypothesis until its *long* form is walked

`EXT` is the case: `.w` is `alu_ext(r)` at **R8 column 2**, and `.l` is `alu_and(r, 0xffff)` at **R8 column
3** — the extension itself is the adder's `m_at = ext32(...)`, and the ALU only flags the low word. Routed
through the `ext` cell (whose body is `s8(a)`, a *byte* sign extension) the long form flags bit 7 of the low
byte and the word form passes, because its 16 records are 16 of 317 500. Walk both sizes of every cell you
wire.

## The clock column cannot see a flag

Both of the cuts above ran **317 500/317 500 exact clocks — 100.0 %** and were red on state alone. When a
slice moves a flag rule, the corpus's `sr` column is the witness and the clock column is not: a green
clock row says nothing about the change.

## The shifts: a run of column-4 cells, not a whole-count helper

`Shift(...)` computed a whole shift in one call and then wrote X/C from a width rule it had derived. The
die does not: the script repeats the shift state, one place a microcycle, and flags at every turn — so
the last turn's cell *is* the instruction's flags and the run needs no special case. `ShiftCell(op, a)`
in `M68000.ControlStores.cs` is the transcription: one body over the `i=` field's width, `asl` keeping V
from the status word (sticky across the run, which is what the old `overflow` bool was), every other cell
clearing it, and all eight setting X|C from the bit they moved out (`rol`/`ror`'s mask has no X, so a
plain rotate leaves X standing with no second operation). The long form reads its high word from `_alue`
and writes both latches; the method scripts' merge is `Merge16_32(_alue, _aluo)` — the opposite order of
`AluPair`'s multiply accumulator, and swapping them yields a plausible-looking value.

Two traps in that port, both paid for: `ROXL`/`ROXR`'s width pass is `alu_andx` (C takes X, and that is
the whole zero-count rule), and the long form's closing `srrl5` pass flags the high word with a *word*
`alu_and` (`sr_nz_u`) whatever the state's `i=` says.

**A behaviour-preserving port cannot be graded by the corpus.** The eight families and the three BCD
instructions own 67 500 of the 317 500 records and every one of them was green both before and after —
which is what a correct whole-count derivation looks like from the outside. So the witness is the *reading*
against the listing (one cell a microcycle, the operand's width, the mask's bits), and the corpus only
proves the reading is not wrong. Do not report such a slice as "verified by the corpus" and stop: say what
the old shape was, what the listing says instead, and that no record moved. The inverse case is the one to
suspect: a shift/Bcd slice that reds a file is a real difference, and the failure file names it.

## BCD: one cell, `arx`'s clear-only Z, and a FINDINGS row instead of a second call

`Abcd` (R3/2) and `Sbcd` (R9/2) are transcribed from `m68000.h` and asked with `finish: true`, which is
the one knob `Alu` has for a clear-only Z — the dump reaches it through `ALUInfo.arx` on these two ops,
not through the state's `finish` bit. The listing's second decimal cell (`c=3`, `finish`, `a=aluo d=?`)
cannot be transcribed: `m68000gen.py` drops it because `d` is unresolved, so MAME's own model runs one
cell and a second call would be unwitnessed on all 7 500 records. That is a FINDINGS row (94), and it is
also the reminder that a family's *flags* can be the corpus's and not the manual's.
