# `the-st` — `#101` the peripherals' reset input: the closing state

**Re-taken 2026-12-11, on the merge of this branch with `origin/main`'s `2885734`.** `#101` is **closed**
(eight commits, `60a85e6`…`f687ca6`, gate stamp `20261211T064418Z` on `f5efd76`; the after-record is
`the-st-101-after-the-reset-input.md`). What follows is what the tree now holds and the residue that belongs
to other tickets — there is no work left in this file.

**Next sitting: `#208` B2**, whose brief is `docs/handoffs/the-st-208-b2-the-two-half-adders.md`.

## 1. What the tree hands you

| mechanism | the tree today |
|---|---|
| the wire | `Wires.Reset`, one writer (`DriveReset` in `M68000.ControlStores.cs`), `Pins.RESET` reads the level. One instruction is two records — `1@200` and `0@696` on a `RESET`; `STOP` program, **496 ticks = 124 clocks** — and the release shares the trailing fetch's instant |
| the instrument | `check-reset` (its own `validate.sh` step, `#if DEBUG`): the timeline, the release before the fetch, the level inside the hold, and the receivers' edge rule — clear before the edge, survive inside the hold, **one clear per two records**, and a no-`RESET` control. 10 rows |
| the vocabulary | `WaitFor(instant, wire1, seq1, …, wire5, seq5)` — a fifth event input, so the MFP's own wait carries `/RESET` rather than a second coroutine. A subscriber reads `ValueAt(Wires.Reset, Clock)` and re-arms from the record's `Seq`; the engine's clock, date and armed wakes are never touched |
| the MFP (U203) | `TimersAndEvents.ResetRegisters()` — the register file, `DDR` = 0, pending/enabled/masked/in-service, the four deadlines, the delayed `TAI`, the IRQ retracted through `UpdateIrq`. `Reset()` stays the power-on seed and also seeds the pins' rest levels. `Resets` counts the asserting edges |
| the PSG (U202) | `Sound.ResetPsg()` — R0–R15 and the select, the three tone counters, the noise LFSR, the envelope, on the counters' 250 kHz grid. `Sound.Reset(long)` stays the power-on path and clears the whole chip; the DMA block, `SAMPMOD`, the FIFO, the sample clock, the Microwire link and the LMC1992 are **not** behind the pin. `Resets` |
| the Shifter (U401) | `Video.ResetShifter()` — `$FF8260` = 0 (low resolution) only: `$FF820A` is the GSTMCU's register on this board |
| the census | `design/emulator-limitations.md` **§5.1** — nine rows, one per package: the tree's entry point, the reference's content (Hatari's `customreset`, `src/cpu/hatari-glue.c:48`), what this tree does at the edge, and the row's state. M3 points at it |
| the boot | unmoved by all three subscribers: `boot --frames 800` `89804647…` / `18dfb5fc…`, desktop **786**, 38 071.4 pops; folds `4c060260…` / `59ceddae…` (786) and `b60344df…` / `b475e68b…` (776) |
| the one moved golden | `check-mfp-trace`'s boot chain: 130 004 → **130 006** wakes (one per edge), the scripted leg untouched. The pair is what says the machine did not move; the chain is what says the receiver ran |

## 2. The residue, and whose ticket each piece is

- **U301 FDC and U300 DMA controller** — `FDC_Reset(false)`'s content is `documented` (CR 0, STR 0, SR 1,
  step direction 1, the command state null, the interrupt cleared, the index pulses lost, DMA status 1 and
  mode 0; TR/DR kept on a warm reset), and the tree has no entry point for either, so giving them one is a
  **new mechanism**: its own ticket. §5.1's FDC and DMA rows carry the content.
- **The IKBD (6301, behind U201)** — `IKBD_Reset(false)` clears the SCI and enters the boot ROM with the clock
  RAM kept; `Controllers` keeps its command buffer and its matrix across the instruction today. Its own
  ticket; §5.1's last row.
- **The blitter's `XRESET`** — a `read`: the pad ring carries it, the reference emulator does not reset the
  part, and a crop of the reset network settles which is the board's. Not code.
- **The PSG's cleared latches (P6)** and **the LMC's warm reset (P9)** — still `open`/declared in §6; nothing
  in this ticket could close either from this side.
