# The datapath's tables, and where the tree keeps them

`research/vendor/m68000/m68000gen.py` is the gate's own decode of the microcode dump (SHA-pinned in
`research/vendor/m68000/SHA256SUMS`): the transcription source for the datapath, and the arbiter when a
brief, a research note or a comment disagrees. Name things after the arrays below; verify by running
`python3 research/vendor/m68000/m68000gen.py sdf research/vendor/m68000/m68000.lst /tmp/gen.cpp` and
reading the emitted C++ for the state in question.

## The ALU matrix

`alu_ops`, `alu_masks`, `alu_opnames` and the `alu_row` block (search `alu_row = 0`).

- **The row** is a two-level PLA over the *instruction word* (16 values, 0–15): row 0 is "no row" —
  LEA/PEA/JMP/MOVEM/Bcc use the ALU as a bus pass; 1 DIV; 7 MUL; 8/11 the `rox`/`not` rows; 12 ADDX/SUBX;
  13 EOR plus BTST/BCHG/BCLR; 14 OR; 15 TST/TAS/Scc — the row whose column 2 writes a **zero mask**.
  `CLR`, `NEG` and `NOT` are *not* on row 15: they ride their own rows (4, 5, 11) at column 2, each with
  its own mask (`and`/NZVC, `sub`/XNZVC, `not`/NZVC), and it is that mask idiom — not their row — that the
  zero-mask row repeats for `TAS`/`Scc`. Verify per opcode with `AluRowOf` and the listing before trusting a
  brief's shorthand.
  The C# model keys it on the **instruction word the handler was entered for** (`AluRowOf(op)`), never on
  a script's own local — and never by reading the instruction register at flag time: the states load
  `m_ird = m_ir` (the *next* word) before their ALU tail, so a runtime read picks up the following
  instruction. MAME can bake the cell into each handler because the word is known per handler; the C#
  equivalent is one PLA call at the handler's entry, not a lookup at the flag write.
- **The column** is three nanocode bits: `(nanox(nano,4)<<2) | (nanox(nano,3)<<1) | nanox(nano,2)` —
  **eight** column lines. Line 1 is the `A & B` width pass, 2 the row's operation, 3 the same with the
  carry/X in, 4 the row's shift (the divide's "4+1" quotient bit is a second entry beside it), 5 `ext`,
  and 6–7 repeat the row's operation for the ADDX/EOR/OR rows. No line driven (0) = the ALU's latch is
  not updated.
- **The cell** is `alu_ops[row*8 + column]`, one of the 25 names in `alu_opnames` (none, and, sub, subx,
  add, ext, sbcd, not, or, eor, subc, addc, addx, asl, asr, lsl, lsr, rol, ror, roxl, roxr, sla0, sla1,
  abcd, over).
- **The flags** are `alu_masks[finish][row*8 + column]`, bits X `0x10` N `0x08` Z `0x04` V `0x02` C `0x01`.
  Index 0 is the first pass and 1 the initiate/finish variant; `aluname()` appends `_u` when the state is a
  `finish` or `arx` pass, and `_u` means **Z can only be cleared** — the multi-precision rule.
- **The info bits** that change the operation: `is_byte`, `is_long`, `is_mul`, `is_div`, `is_rox_and`
  (column 1 on the shift rows), `init`/`finish` (`nanox(nano,5,2)`: 2 = init, 1 = finish), `mul_signed`,
  `arx` (rows 10 and 12 under opcodes `0x4`/`0x9`/`0xD`).
- **15 × 5 or 16 × 8?** The patent's array is 15 rows × 5 columns with column 1 doubled by the
  initiate/finish bit and a 4+1 quotient column; the dump indexes 16 rows (row 0 = none) × 8 column lines
  with two mask sets. Same array, two groupings: transcribe the dump's numbering because it is checkable
  against `alu_ops`, and keep the patent's function-set names for the arms.

### The mask's rules — four values, three exceptions

The masks take only four values: `0`, Z `0x04`, NZVC `0x0f`, XNZVC `0x1f`. They are a property of the
**cell**, not of the operation, and that is the part a hand-written flag routine cannot express:

- the same `sub` carries XNZVC in the SUB row (5) and NZVC in the CMP row (6) — which is how a comparison
  leaves X standing with **no second operation** and no `extend: false` parameter; `add` appears with all
  three of `0`, `0x0f`, `0x1f` depending on its row;
- rows 13 and 14 write Z alone in column 1 — the bit-test pass (`BTST`/`BCHG`/`BCLR` move only Z);
- row 15's column 2 writes **nothing** (`or` with mask 0): CLR/NEG/NOT/Scc take the operation and leave the
  condition codes. That row is INHCC's own;
- **the second mask set differs from the first in column 1 alone, every row but 7** (MUL, whose column-1
  `and` *is* the product's flag write). So one transcribed table plus one rule — "column 1's finish pass
  writes N and Z" — reproduces both sets exactly. Prove it with a three-line script over `alu_masks`
  before writing the rule into a comment; the exception is the whole reason the claim is worth checking.

### INHCC belongs to the state, not to the cell

`no_ccr_en` (`gen.py`, near `inhibit_ccr`) names the instructions whose destination is an address register,
and the generator zeroes the mask in three cases: `if ftu_to_ccr or no_ccr_en or not (alu_info & (ALUInfo.init
| ALUInfo.finish)): alu_mask = 0`. So ADDA/SUBA/MOVEA — and any state that is neither an initiate nor a
finish pass — write **no** flags while their cell still holds a mask. A matrix entry that always writes has
to be told not to: put an `inhibitCcr` on the call, never a second cell for the same operation.

### Six arithmetic cells, one rule; the width is the `i=` field

`add`/`addc`/`addx`/`sub`/`subc`/`subx` differ only in sign and in where the carry comes from: `addc`/`subc`
read `m_isr`'s C, `addx`/`subx` read `PSW`'s X. One body — `b ± a ± carry`, then Z and N from the masked
result, C and X from the carry out of the mask, V from the operands' and result's sign bit — covers all six.
The width is the nanocode's `i=` field, so the same body serves `.b`/`.w`/`.l` with `SizeMask`/`SignBit`
(a byte's N is bit 7), and the six `alu_*`/`alu_*8` C++ functions collapse into it. Logic is one body too
(N and Z from the result, V and C cleared, X carried); `ext` is `s8(a)` with Z and N only.
`_u` transcribes MAME's `sr_nzvc_u` exactly: `sr = (sr & ~(mask & ~Z) & (isr | ~Z)) | (isr & (mask & ~Z))`.

### The long path is column 2, then column 3 in the arithmetic rows

A 32-bit operation is two cells: column 2 on the low word, then a second pass on the high one carrying
`finish`. **The high word rides column 3** — every long form in the dump says so (`nnrl2` for CLR.l,
`rorl3` for AND.l/OR.l, `rorl3` for ADDX.l) — and on the logical rows column 3 holds the *same operation*
with the same mask, because there is no carry to carry. So column 3 is both the faithful transcription and
the safe one; a transcription that reads the operand order off the C++ function name (`alu_and`, not
`alu_andc`) and therefore takes column 2 computes the right value for `or`/`and`/`eor` by luck, and picks
the wrong cell on any row whose column 3 differs.

The pair reproduces a 32-bit result's flags — the low word's XNZVC, then the high word's N|Z with Z
clear-only — without a 32-bit flag routine at all. A long compare is the same pair in row 6, whose mask
has no X.

### Transcribing it: parse the arrays, never type them

`alu_ops` and `alu_masks` are two literal Python arrays. Ten lines of regex parse that emit the C# `(op,
flags)` arms make the 128 cells a mechanical artifact, and the same parse proves the claims above (the
column-1 rule, the four mask values, the per-row repetition) *before* they are written into a comment.
Transcribe the matrix whole even while only some families call it — the table is the ROM's content — and
let an unwired cell fail loudly: a `default` that throws is better than a silent zero, because the corpus
never exercises a cell no state reaches and so would never catch the difference. Wire by family and run the
corpus after each: the word tails first (three functions compute-or-flag pairs), then the long path, then
the `arx` rows, then MUL/DIV, then the shifts and BCD.

### Which cell a family takes — derive it, then write it into the brief

For each instruction, get the **row** from the PLA and the **column, mask and `_u`** from the listing, and
put the four-column table in the brief before writing code:

- row: `Decode.AluRowOf(op)`, or a ten-line Python port of the `alu_row` block (the `if`s are ordered, the
  **last match wins**, so a straight port is exact);
- column and flags: `python3 scripts/microcode-walk.py --op <hex>`, then read its `alu_*` and `sr_*` lines —
  `sr_nzvc` = NZVC, `sr_xnzvc` = XNZVC, `sr_xnzvc_u` = XNZVC with Z clear-only (a finish pass), `sr_nz_u` =
  N and Z clear-only, and **no `sr_` line at all = mask 0**, the state writes no flags.

| instruction | listing | row | column |
|---|---|---|---|
| CLR | `alu_and8(r, 0)` · `sr_nzvc` | R4 | 2 |
| NEG | `alu_sub8(r, 0)` · `sr_xnzvc` | R5 | 2 |
| NOT | `alu_not8(r)` · `sr_nzvc` | R11 | 2 |
| NEGX | `alu_subx8(r, 0)` · `sr_xnzvc_u` | R10 | 2 (finish) |
| TST | `alu_and8(r, 0xffff)` · `sr_nzvc` | R15 | **1** |
| TAS | `alu_or8(ftu, r)`, then `alu_and8(alub, 0xffff)` · `sr_nzvc` | R15 | 2, then **1** |
| Scc | `alu_and8(0,0)` · `alu_or8(aluo, 0xff)` | R15 | 2 (mask 0) |
| SWAP | `alu_and(high, 0xffff)` · `sr_nzvc`, then `alu_and(alub, 0xffff)` · `sr_nz_u` | R9 | 1, then 1 (finish) |
| EXT.W | `alu_ext(r)` · `sr_nzvc` | R8 | 2 |
| EXT.L | `alu_and(r, 0xffff)` · `sr_nzvc` | R8 | **3** |
| MOVE.w | `alu_and(r, 0xffff)` · `sr_nzvc` | R2 | **1** |
| ADDX / SUBX | `alu_addx8` / `alu_subx8` · `sr_xnzvc_u` | R12 / R10 | 2 (finish) |

Two things a row-only reading gets wrong: the **column**, not the row, is what moves the flags (TST and
MOVE ride column 1, the width pass, while their siblings ride column 2), and the operand **order flips per
instruction** — `NOT` reads `a`, while `AND`/`OR`/`SUB` take `b − a` with `b` the register. Write one small
`(row, column, a, b)` mapping per instruction rather than five special cases at a call site.

The pair form of the long path is a **design decision, not a perf question**: running both cells was
measured against one 32-bit pass and the difference sits under the frame timer's floor (the same commit read
+0.33, −0.09 and +0.05 ms on four runs; nine pairs pooled to +0.05, the bar being parent + 0.3). The owner
keeps the two cells. Do not "recover" a one-pass form to green a shape-check row, and do not grade such a
delta from a single run.

### The eight shifts are column 4, one place a microcycle; BCD is one cell, not two

| instruction | listing | row | column |
|---|---|---|---|
| ASL / ASR | `alu_asl` / `alu_asr` · `sr_xnzvc` | R3 / R2 | 4 |
| LSL / LSR | `alu_lsl` / `alu_lsr` · `sr_xnzvc` | R4 / R5 | 4 |
| ROL / ROR | `alu_rol` / `alu_ror` · `sr_nzvc` (no X) | R9 / R10 | 4 |
| ROXL / ROXR | `alu_roxl` / `alu_roxr` · `sr_xnzvc` | R11 / R8 | 4 |
| ABCD | `alu_abcd8(a=source, b=destination)` · `sr_xnzvc_u` | R3 | 2 |
| SBCD | `alu_sbcd8(a=source, b=destination)` · `sr_xnzvc_u` | R9 | 2 |
| NBCD | `alu_sbcd8(a=operand, b=0)` · `sr_xnzvc_u` | R9 | 2 |

- **A shift state repeats.** The register forms are `srrw2` (column 1, the width pass into the latch) then
  `srrw3` again and again, one place a turn, with `sr_*` at every turn — so the *last* turn's cell is the
  instruction's flags. There is no whole-count rule to implement: a run past the width saturates in the
  latch (ASR keeps propagating the sign, so C/X come out set; LSL zeroes out and they come out clear).
  A count of zero runs no turn at all, and the flags are the width pass's — which is why `ROXL`/`ROXR`'s
  width pass is `alu_andx` (C takes X) and the other six are `alu_and` (C cleared).
- **The long form is the pair, not a 32-bit register.** `alu_asr32(m_aluo)` reads the high word from
  `m_alue` and writes both latches (`m_aluo = r; m_alue = r >> 16`), so the run's state is two 16-bit
  cells; `srrl4` merges them (`merge_16_32(m_alue, m_aluo)` — `alue` high, `aluo` low, the opposite order
  of `AluPair`'s multiply accumulator) and `srrl5` flags the high word with `sr_nz_u`.
- **`alu_andx` is a 26th operation name**, selected by the *generator* and not by `alu_ops`:
  `ALUInfo.is_rox_and` = column 1 of rows 8 and 11 (`m68000gen.py`:1195), which is `and` with C taken
  from X. Only the `ROX` families use it, and only through their width pass.
- **BCD's flags are the corpus's, and MAME runs one cell.** The listing prints a second cell per
  instruction (`asbb6`/`nbcr2`: `c=3`, `m=xnzvc`, `finish`, `a=aluo d=?`) whose `d` operand is
  unresolved, so `m68000gen.py` emits no call for it; the `_u` in `sr_xnzvc_u` comes from
  `alu_info |= ALUInfo.arx` for `abcd`/`sbcd`, which is what makes Z clear-only at an *initiate* pass.
  A core that invents the second call is unwitnessed on all 7 500 records — file it as a FINDINGS row.
- **The `i=` field's long variant exists for the eight shifts only.** `aluname()` appends `32` when
  `is_long` and the op is one of the eight (`m68000gen.py`:2054); every other function named on a long
  state is the *word* form. `srrl5`'s `alu_and(m_alub, 0xffff)` prints `i=.l....f` and is still
  `alu_and` — a 16-bit `and` whose N is bit 15 of the high word, not bit 31 of anything. Reading the
  `i=` field as "this call is 32-bit" gives N = 0 on every long shift.



## The bit-number decoder (`DCR`), its one-hot line, and the branch's `d4`

`DCR` is a 4→16 PLA over the bit number, not an ALU row: the head states latch the number
(`m_dcr = m_da[rx]`, or the extension word's low byte), the decoder turns bits 3–0 into one of sixteen
lines, and the states mask the operand with that line — the listing's `1 << (m_dcr & 15)` *is* the
decoder's output, not a rule to re-implement as a C# shift.

- **`d4` is bit 4 of the latch, not line 4 of the decode** (`m_t = m_dcr & 0x10`): it picks which word of
a data register's long operand the operation touches, and it is row 80's charge — the register forms of
`BCHG`/`BCLR`/`BSET` spend one more state (2 clocks) when it is set, `BTST` never does, and the static
form pays it twice over.
- **The byte forms decode three bits, not four** (`m_dcr & 7`), so masking the 4→16 output is *not* the
same thing for a number ≥ 8: `1 << (n & 7)` wraps, `Decoder4To16(n) & 0xFF` reads zero.
- The tree's names are `_dcr` (the latch), `DcrEquals`, `Decoder4To16` and `BranchCondition.D4`/`D4Not`;
the line is derived, so a script reads it as a call and a state cannot hold it as a field. Wiring it moves
no record — `cpu-tests --corpus mame --clocks` is the witness, and it is byte-identical when only the
expression changed.

## The adder's constants ROM

`au_cntrl = nanox(nano, 49, 3)` — the adder's input constant, eight answers, **byte** deltas:

| value | the adder takes |
|---|---|
| 0 | nothing (the operand itself) |
| 1 | +2 |
| 2 | −4 |
| 3 | −2 |
| 4 | +1, or +2 for a word, or half a word for a byte on the stack pointer |
| 5 | +4 |
| 6 | `db + ab` — the offset register, a transfer, not a constant |
| 7 | −1, or −2 for a word, or −half for a byte on the stack pointer |

A step past one word is `+2` rather than `+1` because the ROM holds bytes; a helper named in words hides
a ×2 in its name and is the bug. The instruction size is the same field's answers 4/7 with the operand
width choosing the step, so the size-selected step (a post-increment) belongs to this ROM entry too.

## The FTU's constant is a different field

`const_to_ftu = nanox(nano, 39, 4) == 1` — the mid-state field, emitted as `set_ftu_const()`, whose MAME
body is `m_ftu = 0x0f`. The microcode loads two values: 15 (the multiply's and the divides' trip count) and
0 (the reset's countdown start). It is **not** the adder's `au` field and 15 is not one of the ROM's
entries; no vendored file sets the 15, which is why it is brute-forced against the corpus's clocks. Do not
fold it into the constants enum.

## Reading a 16-bit latch into a wider value

`m_aluo`, `m_alue` and `m_alub` are sixteen-bit latches held in wider cells, and the meaningful bits are the
**low** sixteen. The multiply's accumulator is `merge_16_32(m_aluo, m_alue)` — ALUO the high half, ALUE the
low — so it reads `((_aluo & 0xFFFF) << 16) | (_alue & 0xFFFF)`. Extracting it with a `High16(_aluo)` shift
yields zero and takes every multiply record red; the whole-coverage corpus earning its keep on a rename is
the argument for running it after each mechanical batch rather than at the end.
