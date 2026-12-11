# `the-st` — `#101` the peripherals' reset input: the closing state

**Re-taken 2026-12-11, on the merge of this branch with `origin/main`'s `2885734`.** `#101` is **closed**
(nine commits, `60a85e6`…`375b98b`, gate stamp `20261211T212241Z` on `375b98b`; the after-record is
`the-st-101-after-the-reset-input.md`). What follows is what the tree now holds and the residue that belongs
to other tickets — there is no work left in this file.

**Since this ticket landed, `#205` re-cut both folds** (`b1f8530`, the owner's word): the tree's blessed pairs
are now **`719611a3…` / `17fb76c0…`** (colour, desktop 786) and **`d24dd09b…` / `01d7c9de…`** (mono, 776), and
`boot --frames 800` on `0bd14fe` reads `363fad88…` / `bc6bc2cc…` at desktop 786. The numbers quoted below are
`#101`'s own tree — an unmoved pair there is the ticket's evidence, not the current bar.

**Next sittings: `#213` and `#214`** — the two rows this ticket left without a receiver, and the two briefs that
exist for them: `docs/handoffs/the-st-213-the-fdcs-reset-input.md` (a build: `FDC_Reset(false)`'s content and the
entry point the tree lacks) and `docs/handoffs/the-st-214-the-ikbds-reset-input.md` (a decision: what
`IKBD_Reset(false)` means on a firmware transcription).

## 1. What the tree hands you

| mechanism | the tree today |
|---|---|
| the wire | `Wires.Reset`, one writer (`DriveReset` in `M68000.ControlStores.cs`), `Pins.RESET` reads the level. One instruction is two records — `1@200` and `0@696` on a `RESET`; `STOP` program, **496 ticks = 124 clocks** — and the release shares the trailing fetch's instant |
| the instrument | `check-reset` (its own `validate.sh` step, `#if DEBUG`): the timeline, the release before the fetch, the level inside the hold, and the receivers' edge rule — clear before the edge, survive inside the hold, **one clear per two records**, and a no-`RESET` control. 13 rows |
| the vocabulary | `WaitFor(instant, wire1, seq1, …, wire5, seq5)` — a fifth event input, so the MFP's own wait carries `/RESET` rather than a second coroutine. A subscriber reads `ValueAt(Wires.Reset, Clock)` and re-arms from the record's `Seq`; the engine's clock, date and armed wakes are never touched |
| the MFP (U203) | `TimersAndEvents.ResetRegisters()` — the register file, `DDR` = 0, pending/enabled/masked/in-service, the four deadlines, the delayed `TAI`, the IRQ retracted through `UpdateIrq`. `Reset()` stays the power-on seed and also seeds the pins' rest levels. `Resets` counts the asserting edges |
| the PSG (U202) | `Sound.ResetPsg()` — R0–R15 and the select, the three tone counters, the noise LFSR, the envelope, on the counters' 250 kHz grid. `Sound.Reset(long)` stays the power-on path and clears the whole chip; the DMA block, `SAMPMOD`, the FIFO, the sample clock, the Microwire link and the LMC1992 are **not** behind the pin. `Resets` |
| the System Control Unit (U400) | `SystemControlUnit.ApplyReset()` — `SYNCSEL` (`$FF820A`) 0 at the asserting edge, compared against the store's own instant so a write made inside the hold stands. Applied at a wake the chip already has, never as a sixth wire on its wait (that cost 1.32 ms a frame and the gate rejected it). `Reset()` stays the power-on entry. The overlay latch at address zero is untouched (whether the pin re-arms it is `read`) |
| the Shifter (U401) | **nothing, and that is the row**: the part has no reset pin (`research/gst-shifter-implementation.md` §8), so `$FF8260` keeps what the guest wrote across the edge — `check-reset` asserts it |
| the census | `design/emulator-limitations.md` **§5.1** — nine rows, one per package: the tree's entry point, the reference's content (Hatari's `customreset`, `src/cpu/hatari-glue.c:48`), what this tree does at the edge, and the row's state. M3 points at it |
| the boot | unmoved by all three receivers: `boot --frames 800` `89804647…` / `18dfb5fc…`, desktop **786**, 38 071.4 pops; folds `4c060260…` / `59ceddae…` (786) and `b60344df…` / `b475e68b…` (776) |
| the one moved golden | `check-mfp-trace`'s boot chain, 130 004 → **130 006** wakes (one per edge), scripted leg untouched. U400's chain does not move at all. The pair is what says the machine did not move; the chain is what says the receiver ran |

## 2. The residue, and whose ticket each piece is

- **U301 FDC and U300 DMA controller** — `FDC_Reset(false)`'s content is `documented` (CR 0, STR 0, SR 1,
  step direction 1, the command state null, the interrupt cleared, the index pulses lost, DMA status 1 and
  mode 0; TR/DR kept on a warm reset), and the tree has no entry point for either, so giving them one is a
  **new mechanism**: its own ticket, **#213**. §5.1's FDC and DMA rows carry the content.
- **The IKBD (6301, behind U201)** — `IKBD_Reset(false)` clears the SCI and enters the boot ROM with the clock
  RAM kept; `Controllers` keeps its command buffer and its matrix across the instruction today. Its own
  ticket, **#214**; §5.1's last row.
- **The blitter's `XRESET`** — a `read`: the pad ring carries it, the reference emulator does not reset the
  part, and a crop of the reset network settles which is the board's. Not code.
- **The PSG's cleared latches (P6)** and **the LMC's warm reset (P9)** — still `open`/declared in §6; nothing
  in this ticket could close either from this side.
