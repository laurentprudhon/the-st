# Loops that count in the address adder (`MUL`/`DIV`/`RESET`)

The die has no multiplier and no divider: those families are microcode loops whose length is a function
of the data, and **the counter is the address adder's register** — `m_au = ext32(m_ftu)` loads a constant
that the constants ROM put in the field register, the branch `auz` tests the adder's *six low bits*, and the
step is `m_au - 1`. Freeing the adder for that is the whole reason a core splits its program counter into a
separate cell: counting in a cell that also holds the PC destroys the next instruction's address.

## The recipe, per family

1. **The constant**: `const → FTU` then `AU ← ext32(FTU)`. A multiply starts at the constant itself; a divide
   starts at `ftu + 1` (sixteen iterations, sixteen quotient bits). Never the literal in the C#.
2. **The exit test**: the six low bits (`(au & 0x3f) == 0`), a named branch variable — six and not sixteen
   because the counter is shaped like a small address.
3. **The step**: a *unit* decrement, distinct from any word-stepping helper (`AuPlus(n)` adds `2n`).
4. **The restore**: the adder must be given back before the instruction closes, and *which* value restores
   it depends on **where that family's trailing fetch sits**:
   - **fetch before the loop** → the PC register still holds the consumed position + 2, so restore from it;
   - **fetch after the loop** → the PC register is the *previous* instruction's, and restoring from it costs
     real records (the divide measured 649 of 2 500). Latch the position before spending the adder
     (`AT ← AU`, the die's `m_at = m_au`) and restore from the latch (`AU ← AT`). The die latches AT and
     copies it into `m_pc` *inside* its loop for exactly this reason.
5. **The witness is the clock column**, not the state column: the loop's states, idles and the count are
   unchanged, so every record of the family must stay exact-clock. A loop that gains or loses an iteration
   shows as clocks, never as a wrong register value.

## Where a family refuses the conversion

A divide whose epilogue decrements the counter once more and then jumps to tails shared with other
instructions has no obvious restore point: the counter is live past the loop, and the restore has to be
placed with the tail in hand. Land the families whose restore you can justify and **name the ones you
reverted, with the number** — a half-converted goto-maze is the shape the campaign's rule exists to prevent.

**`DIVS` is that case worked out, and it has *two* leaving paths.** `dvumz` (the loop's overflow branch,
`dvs08`'s no-borrow) leaves **before any decrement** and restores from the latch itself; `dvs14` is the
first state after the loop's *last* decrement (`dvs12`'s `m_au = m_au - 1` is dead — nothing reads the
counter again), and every tail (`dvuma`, `dvum4`, `leaa2`) is reached from it, so one `AuEqualsAt()` there
covers three exits. Latch with `AtEqualsAu()` where the die does (`dvs02`'s `m_pc = m_au`): the family's
trailing fetch is *after* the loop, so `_pc` is not the consumed position.

## `RESET` is a countdown, not a family — and `CHK` has neither

`RESET` (`0x4E70`) holds the pin for as long as a loop on the adder takes: `rset2` does
`m_au = ext32(m_aluo) - 2` off the constants ROM's zero, `rset3` steps it by −2 and `rset4` branches on
`!(m_au & 0x3f)` — the same `auz` test, a different step. Thirty-one passes take `0xFFFFFFFE` to
`0xFFFFFFC0`, so the hold is `4 + 4 × passes` and the shape table's flat 128 can go. `CHK` is four states
(`chkr1`, `chkr2`, then `chkr3` or `trap1`) with **no counter**: its adder traffic is a net-zero transfer
pair (`chkr1`'s −2 against `chkr2`'s `m_pc = m_au; m_au = m_au + 2` that builds the trap's frame counter),
which the frames already take from `_pc`. Both of CHK's paths are in MAME's records (1 447 vector 6, 1 053
vector 3), so its reading is measured rather than latent.

## The trap: a table-charged family's clocks cannot be split into states

The trap, as first measured: turning `RESET`'s table-charged hold into micro-states split one engine
instant into N, and the identity fold counts batches, empty or not (#39's class), so `run.digest` moved
while `run.stream` stayed byte-identical. **What the tree does now (`#92`, 2026-12-08) is the split
instants, with the waits inside the counter's own loop** — `while (!Branch(Auz)) { AuPlus(MinusTwo);
IdleAsync(); IdleAsync(); }` — which is instant-for-instant the same sequence the hoisted `for (pass <
passes)` emitted, and the blessed pair (`6ab0d3ca…` / `7e1efb50…` at 1400 frames) is unmoved by it.
Do not read the older "the pair-preserving form is one fused wait" as the current shape: it was true of
the table and is not true of the scripted family, whose instants are per state. The two facts that came
with the conversion still hold: `TrailingFetchAsync` writes `_at`, so a restore latch taken with
`AtEqualsAu()` must come **after** the instruction's read; and the read's *placement* inside the hold is
not the die's (`rset5`, after it) — moving it moves **both** folds.

## The shifts count in AU too, and the mod-64 rule falls out of it (`#92`)

The eight shift families' register forms are the same three states as the multiply — `srrw1`/`sriw1` load
the count (`m_au = ext32(m_ftu)` for an immediate, `ext32(m_da[rx])` for a register), `srrw2` tests
`!(m_au & 0x3f)` and steps by one, `srrw3` repeats the test *and* the step *and* one column-4 place,
`nbcr3` restores `m_au = m_pc + 2`. `ShiftRunAsync(row, countRegister, fieldConstant)` is that run, shared
by all sixteen call sites (8 kinds × long and byte/word).

- **`(au & 0x3f) == 0` is the ISA's `Dn & 63`**: a register count of 64 spends no turn, 65 spends one, 63
  spends sixty-three — the old `& 63` in C# was a rule the counter's width already carries. Load the
  register whole; do not mask.
- **A count of zero spends no state**, and the last turn shifts *before* the test that ends the run
  (`srrw3` tests first, shifts anyway, then branches), so the run is exactly `count` places and
  `2 × count` clocks.
- **The restore is the part the corpus cannot see.** On this core `_au` is the consumption counter, not the
  die's `m_pc`; latch `AT ← AU` after the instruction's read (the trailing fetch writes `_at`) and
  `AU ← AT` after the last turn. A wrong restore shows as the next instruction's fetch address — invisible
  to the 317 500 records, fatal to the boot, which exercises the shifts constantly.
- The witness: the 24 shift files 2 500/2 500 exact-clock, and `cpu-tests --clocks` byte-identical before
  and after (`frame_pc`, `pc_counter`, `fetch_ptr` columns included).

## A loop's flag column belongs to the row's cells, and the row is the instruction's (`#92`)

`MUL`'s states print `alu r=7`, the divides' `r=1`; each by-hand `SrNzvc`/`SrNzvcU` is therefore that row's
cell (`Alu(AluRow.R7, One/Two/Three, …, finish)`), with the rotate as `AluMulRotate` because `is_mul`
selects the `32mu`/`32ms` width variant of row 7 column 4. Three rules came out of the conversion:

- **The row is the instruction's, never the operation's.** `CHK` is **row 6** and its `and`/`nzvc` cell is
  bit-identical to `DIV`'s row 1 — a sweep by operation writes the wrong row and no record reddens. Read
  the row off `microcode-walk.py`'s `alu r=` line per family.
- **A state with no `sr_` line writes no flags** (mask 0). Two such writes existed in the divides
  (`dvum5`/`dvum6`'s `sr_nzvc_u`): deleted. The corpus could never see them — the next state branches off
  the ALU's own `N` (`m_isr & SR_N`), not the status word's — so **the listing is the only authority for
  a flag write a later state overwrites.**
- **Clear-only Z is the `finish` pass** (`sr_nzvc_u`), and `FlagWrite(mask, clearOnlyZ: true)` is the same
  expression as `SrNzvcU` — so a converted state's mask and its `_u` both come from `AluCell`.

## Reading the live loop before changing it

`scripts/microcode-walk.py --op <opcode>` prints the family's states in order; the loop's entry state shows the
`m_au = ext32(m_ftu)` load, its branch state the `!(m_au & 0x3f)` test, and — for a divide — a
`set_16l(m_pc, m_at)` inside the body, which is the die telling you the position is kept in AT while the adder
counts.
