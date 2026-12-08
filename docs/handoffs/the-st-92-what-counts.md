# `the-st` — `#92` closed: the counters are the die's, and the tree says where

**Numbers re-taken 2026-12-08 on `3412924`** (the branch `92-what-counts`, `#92`'s fourth commit), from
the tree root, Debug, with the campaign's own gate: `runs/20261208T223008Z/shape`. **Landed as `81746a3`
on `main`** (2026-12-08); the numbers below are unchanged on it (`git diff 3412924 81746a3 --
src/TheST.Machine/` empty), and G8's re-take on a quiet host is the record's §5a. The ticket is
**done** — its `Done` sentence ("no `for`/`while` in the core counts an emulated loop: each is a script
state with a named condition on a hardware counter") is now true of every family, and the owner's
ruling of 2026-12-08 settled the wording the previous brief had left open: *simulate closely what the
silicon does*.

The record of the session that closed it is `the-st-92-after-what-counts.md`. This file is the closing
state, not a program: what the tree now holds, what is not `#92`'s, and what the next ticket takes.

## 1. What the tree hands you

| mechanism | where it lives | the corpus's reading |
|---|---|---|
| `MUL`'s counter and exit | `MultiplyAsync` — `FtuConstant(15)` + `AuEqualsFtu()` (mulr1's `m_au = ext32(m_ftu)`), `AuMinusOne()` (mulm4), and the branch unit's `m01` (`(_au & 0x3F) == 0 ? 0 : …`, `M68000.Sequencer.cs`) | 2 500 / 2 500, exact-clock |
| `MUL`'s flags | `Alu(AluRow.R7, One/Two/Three, …)` with `finish` for the `_u` states; `AluMulRotate(signed)` for row 7 column 4's `is_mul` width variant (`roxr32mu`/`roxr32ms`) | 2 500 / 2 500, exact-clock |
| `DIV`'s counter and exit | `DivideUnsignedAsync` (`AuEqualsFtu()`, `AuPlusOne()`, `AuMinusOne()`, `Branch(Auz)` at `dvum8`), `DivideSignedAsync` (`AuMinusOne()` at `dvs09`/`dvs0a`/`dvs12`, `Branch(Auz)` at `dvs0c`, `AuEqualsAt()` at `dvs14`) | 2 500 / 2 500 each, exact-clock |
| `DIV`'s flags | `Alu(AluRow.R1, …)`; the shift states and the sign probes are **mask-0 cells** (no `sr_` line in the listing), and the `sr_nzvc_u` that stood on `dvum5`/`dvum6` is deleted | 2 500 / 2 500, exact-clock |
| the shifts' count | `ShiftRunAsync(row, countRegister, fieldConstant)` — `srrw1`'s load (`m_au = ext32(m_ftu)` / `ext32(m_da[rx])`), `srrw2`'s test-and-step, `srrw3`'s repeat, `nbcr3`'s restore from `AT` | 24 files, 60 000 / 60 000, exact-clock |
| `RESET`'s countdown | `M68000.Instructions.cs` `0x4E70`: the `auz` loop steps the adder by −2 and spends its two instants per pass | 2 500 / 2 500, exact-clock |
| `MOVEM`'s walk | `PREN` — `LoadPren`/`StepPren`/`StepPrenReversed`/`PrenEmpty`, `MovemLoadWalkAsync`, `Branch(Enl)` | 2 500 / 2 500 each, exact-clock |
| the bit operations' decode | `_dcr` + `DcrEquals` (the head states' `m_dcr = m_da[rx]`), `Decoder4To16` (the one-hot line), `BranchCondition.D4`/`D4Not` (`m_t = m_dcr & 0x10`); the four register forms branch on `d4` and mask with the line | 4 files, 10 000 / 10 000, exact-clock |

The re-derived census, so a red one means "you broke it": `decode-golden` 65 536/65 536,
`decode-vectors` 60 167/60 167 (5 369 runtime), census **0 / 0**, `--corpus mame` 317 500 / 317 500
state and 317 500 exact-clock over 127 files, `--corpus clk` 863 265 / 1 000 060 over 124 files,
`boot --frames 800` `ab733cbd…` / `4b87d979…` desktop 786, folds `--frames 1400`
`6ab0d3ca…` / `7e1efb50…` desktop 786, mono `bc8a5a3e…` / `914d81a2…` desktop 776.

## 2. What is not `#92`'s, and whose it is

- **`CHK`'s two flag states** are still `AluAnd16`/`SrNzvc` primitives: `CHK` is **row 6**, and the sweep
  that converted `MUL`/`DIV` would have written row 1 into it — same mask, wrong row. Nothing is broken;
  the cell just is not named yet. It belongs to whichever ticket next touches `CHK`'s flags (`#93` walks
  its trap path, `trap1`…`trap9`, not its flag cells).
- **The remaining `for`/`while` loops** in `src/TheST.Machine/` are the host's: `Engine`'s run loop and
  the arbitration waits (`M68000.cs`), the single-step register dump (`M68000.SingleStep.cs:61/110`), the
  typed-boot edge walk. No microcode counts them; they are not `#92`'s.
- **`#93`** — the exception logic — is the campaign's next ticket. It borrows this one's vocabulary:
  `BranchCondition.D4` is the model for "a branch variable that is a decode, not a flag", and
  `AluMulRotate` for "a cell plus the instruction's own width variant".

## 3. Traps the next session inherits

1. **A flag write the corpus cannot see still has to be right.** Two states were writing status bits the
   listing does not ask for, and no record moved; the `sr_` line is the only authority.
2. **The row is the instruction's, never the operation's** (`CHK` row 6 vs `DIV` row 1 hold the same cell).
3. **`_au` is the consumption counter, not the die's `m_pc`.** A loop that counts in it must latch `AT`
   before the load and give it back from the latch; the MAME corpus cannot see the restore, the boot can.
4. **`(_au & 0x3F) == 0` is the ISA's `Dn & 63`** — a count of 64 spends no turn; do not re-add a mask.
5. **`G8`'s absolute is a host reading**, red on both sides in this session's gate while a sibling
   session's typed boot held a core (`#176`, third occurrence) — and **re-taken on a quiet host it read
   parity** (six interleaved pairs, median +0.15 ms whole run / +0.09 on the desktop window; the two
   series' medians +0.31 and 0.00, the sign flipping on an unchanged diff). Quote the series and the
   parent's own spread, and read a red absolute as neither a regression nor a licence to merge.

## 4. The next ticket

**`#93` — the exception logic: `A0`/`A0S`, `SSW`, the frame orders, `INL` and `TPEND`.** Its brief is
`the-st-93-the-exception-logic.md`; its `Done` is that no `EnterExceptionAsync` call site is left outside
the sequencer's two override points, and the two instruments (`EntryStep`, `Interrupt`) read the entry
the manual names. `#92` hands it a core where a fault's *clock* is the corpus's and its *frame* is
`#76`/`#87`'s; what is missing is the sequencer's choice of entry, not the frame's contents.
