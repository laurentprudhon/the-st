# `the-st` — `#101` after-record: the receivers, and the boot that did not move

**Written 2026-12-11; graded on `375b98b` against the parent `1d225ca` (stamp `20261211T212241Z`), then merged
with `origin/main`'s `2885734` and re-read on the merge.** Debug from the worktree root, Release built for the
gate. The ticket's first act was a reading and its second a measurement: the wire's timeline (its own commit),
then the census and the receivers, then the edge rule's rows, then the routing re-read against the silicon.
Nine commits off the base, `60a85e6`…`f3df8a9`; the last *code* commit is the last of them and `f687ca6` is
the check's header only.

## What landed, by slice

| commit | slice | what moved |
|---|---|---|
| `60a85e6` | `check-reset`, the pin's timeline | nothing — an instrument: two records, `1@200` and `0@696`, the release at the trailing fetch's own instant, `Pins.RESET` true inside the hold. **Passes on the parent `1d225ca` too** (the same two files copied there print the same instants), which is what makes it a reading of the line rather than of the change |
| `62166bb` | `/RESET`'s fifth wake, and the MFP | `WaitFor`/`WaitForEither` take a fifth event input; `TimersAndEvents` splits `Reset()` into the power-on seed and `ResetRegisters()`, subscribes, and retracts the IRQ line at the edge |
| `9c89e1c` | the PSG | `Sound.ResetPsg()` — the YM2149's registers and generators only — and the subscription; the DMA block, `SAMPMOD`, the FIFO, the sample clock, the Microwire link and the LMC1992 are left standing |
| `808f844` | the Shifter (superseded) | `Video.ResetShifter()` — `$FF8260` = 0 — the first cut, on the package the reference's one function names; §5.1's correction below says why it was the wrong one |
| `417e787` | the receiver rows | `check-reset`'s second section: clear before the edge, survive inside the hold, one clear per two records, and a no-`RESET` control; `validate.sh`'s step text corrected |
| `5fc4247` | the census | `design/emulator-limitations.md`: M3 rewritten and §5.1 added, one row per package |
| `f5efd76` | the bless | `check-mfp-trace`'s boot chain, 130 004 → 130 006 wakes |
| `f3df8a9` | the routing, corrected | `SystemControlUnit.ApplyReset()` clears `SYNCSEL` at the edge — compared against the store's instant, applied at a wake the chip already had — and `Video` loses the receiver, the cursor and the wait's input. `check-reset`'s Shifter row is now the one that **does not** clear. No golden moves: the chain is the same 4 042 403 wakes |

## The witnesses, before and after

| witness | parent `1d225ca` | `f5efd76` | verdict |
|---|---|---|---|
| `check-reset` (new) | — (the file does not exist) | 10 `ok`, `reset PASS`; `1@200`, `0@696`, fetch asserted @696, answered @728 | the timeline |
| `boot --frames 800` | `89804647…` / `18dfb5fc…`, desktop 786, 38 071.4 pops | **identical**, `cmp` on both files | unmoved |
| folds `--frames 1400` colour | `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops | **identical** | unmoved |
| folds `--frames 1400` mono | `b60344df…` / `b475e68b…`, desktop 776, 40 301.3 pops | **identical** | unmoved |
| `check-mfp-trace` boot chain | 130 004 wakes, `b488fcfd…` | 130 006 wakes, `d96cd971…`; scripted leg unmoved (4 740 lines, `7b0e3ae2…`) | moved, by two — this ticket's re-bless |
| `check-scu-trace` | PASS | PASS — chain 4 042 403 wakes, `97f24a82…`, scripted leg unmoved (15 116 lines, `cb644345…`) | unmoved: U400's clear rides a wake it already had |
| `cpu-tests --corpus mame` | 317 500 / 317 500, exact 100.0 %, 127 files | same | unmoved |
| `cpu-tests --corpus clk --dir tests/680x0/full` | 864 218 / 1 000 060, exact-clock 819 372 (81.9 %), 135 842 red records | same, and `--failures` diffs **empty** against the parent's | unmoved, record for record |
| `decode-golden` | 65 536 / 65 536 | same | unchanged |
| `comment-states.py --check src/TheST.Machine/Cpu/*.cs` | 0 in 14 files | 0 in 14 files | no CPU file added |
| the merge with `2885734` | — | `boot --frames 800` byte-identical to `2885734` alone, desktop 786 | the inbound range is docs |

**The sharpest proof is the pair of rows that disagree.** A pair that stays byte-identical is also what a
subscriber that never fired would produce, so the unmoved `boot` is *not* the proof that the receivers ran.
`check-mfp-trace`'s chain is: exactly two wakes more, one per edge, over a boot whose record stream is
identical — the MFP was awake at the assert and at the release, cleared on the first and not the second, and
no bus record changed. The scripted leg staying at 4 740 lines is the same claim from the other side: a
workload that never executes `RESET` never wakes the part.

## What the session found beside the ticket

1. **The PSG's counters live on a grid, and the first draft broke it.** `ResetPsg` re-based `_clock` to the
   edge's arbitrary instant (1416, not a multiple of 128) and the block's fill stopped twelve steps short of
   the frame boundary: `next == BlockEnd == Clock`, every wait completed on the stack and the boot livelocked
   at frame 1 at 100 % CPU. Fixed by `AdvanceTo(record.Instant)` before the clear and by leaving `_clock`
   where it stood — the pin clears registers, not the oscillator's phase. No check could see it; only the
   boot could, which is why Phase 3's measurement ran before the rows were written.
2. **Hatari's `Video_Reset_Glue` writes two packages' registers, and only one of them has a pin.** `$FF820A`
   is the GSTMCU's (`SYNCSEL`) on this board and `$FF8260` the Shifter's — and the Shifter has **no reset
   pin at all**, so the reference's second write has nothing behind it here. The first cut cleared
   `$FF8260`; `f3df8a9` moved the clear to U400's register and turned the Shifter's row into the one that
   proves the routing by *not* moving. §5.1 carries the correction.
3. **The hottest wait in the machine cannot afford a new wire, and the gate said so.** U400 wakes ~38 002
   times a frame; giving it `/RESET` as a sixth input subscribed it once per wake (`subscriptions` 60 954.4 →
   96 892.5 a frame) and cost **1.32 ms a frame** on the desktop window — `8.48 / 8.77 / 8.27` against the
   parent's `7.56 / 6.98 / 6.84`, median `8.48 ms` over the 7.00 ms budget. The wire came out and the
   register is applied at a wake the chip already had: one comparison per wake, no subscription, and the
   answer identical at every instant a program can observe (a read is itself a wake, and the drain runs
   before the cycle is answered). The measured rejection is the row, not a footnote — it is why the
   mechanism is what it is.
4. **The keyboard ACIA (U201) has no reset pin** — the 24-pin package's own pin table — so its only reset is
   the control register's master-reset bits, already modelled and asserted by `check-acia`. That census row
   is closed rather than deferred.
5. **The blitter's pad ring carries `XRESET` and the reference does not reset it.** Board and oracle disagree,
   so the row stays `read` in §5.1; implementing either reading would have been a guess dressed as a model.
6. **The MFP had to retract its IRQ line at the edge.** A part cleared while asserting `IRQ` would leave the
   System Control Unit holding an interrupt nothing could retire; `UpdateIrq(record.Instant)` after the clear
   publishes the deassert. On this boot the line was idle, so `check-scu-trace` did not move — which is the
   evidence that the retraction is conditional and not a record per reset.

## The traps that turned out real

1. **The release record does fire a wake.** The subscription wakes on both edges; a receiver that acted on
   the record rather than the level would clear twice. `check-reset`'s "written inside the hold survives the
   release" rows and `Resets == 1` against two records are that trap made executable.
2. **The engine's cursors are not the chip's to clear.** `Reset()` clears the register file and the four
   deadlines; `_selectSeq`, `_deSeq`, `_sintSeq`, `_fdintSeq` and `_resetSeq` are untouched, so no record is
   re-read and none is lost.
3. **A chip with a staggered clock cannot have its clock moved by a reset** — finding 1, the only defect this
   ticket produced, and the one no row could see.
4. **The four-input wait was a full census, and it got a fifth — twice.** `WaitFor`'s own note said four was
   where the shape "starts being a census"; `/RESET` is the MFP's fifth input and then U400's, and the
   vocabulary grew by one overload rather than by a coroutine.
5. **A chip has exactly one live wake, and a second coroutine dies silently.** The first cut of the routing
   put `ResetInput()` beside `Run()` in `SystemControlUnit`; the resume of either stales the other's
   subscription (`Chip.Disarm`, ADR 0008 §2), so the receiver never fired and nothing said so — the row
   simply failed. That is *why* the fifth wire exists, and it is worth knowing before the next chip wants a
   second loop.
6. **A host write that releases the ROM overlay before the vectors are fetched kills the program.** The
   bench's first cut wrote `$FF820A` at tick "8" with the machine still at 0: the overlay went, the CPU
   fetched its SSP and PC out of zeroed RAM, and no instruction ran — so the reset never happened and the
   row failed for a reason that had nothing to do with the receiver. A bench that reaches into a chip before
   `Start()` has moved is measuring its own premise; `Run(8)` first, or let the guest write the register.

## The bar, as it stands

Stamp `20261211T212241Z`, child `375b98b`, parent `1d225ca`, **working tree clean** at the run's start:

- corpus mame — 317 500 / 317 500 state, 317 500 exact-clock, 127 files;
- folds — `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops a frame; mono `b60344df…` / `b475e68b…`,
  desktop 776, 40 301.3 pops;
- G8 — parent 7.02 / 6.62 / 6.50 vs child 6.83 / 6.76 / 6.67 ms over the run; deltas +0.19 / +0.20 / +0.31,
  median +0.20 ms on the desktop; frames median 6.76 ms, on the desktop 6.25 / 6.20 / 6.04 vs 6.44 / 6.40 /
  6.35 (390 vs 390 frames a side); `pops a frame` 37 646.5 both sides — same window, same workload, so the
  delta decides. The run before this one (`20261211T211043Z`) is the one that refused U400's sixth wire, at
  +1.32 ms and a 8.48 ms median: both stamps are in `runs/`;
- interface — `cpu-surface` PASS (frozen), `comment-states` 0 findings, `gen.py` Sync+Folded, Release build.

## What is left of the ticket's question

The census is the register now — `design/emulator-limitations.md` §5.1, nine rows — and three of its rows are
work with a name:

- **the FDC (U301) and the DMA controller (U300)** — `FDC_Reset(false)`'s content is `documented` (CR 0,
  STR 0, SR 1, step direction 1, the command state null, the interrupt cleared, the index pulses lost, DMA
  status 1 and mode 0; TR/DR kept on a warm reset); the model has no entry point for either, so it is a new
  mechanism with its own ticket, **#213**;
- **the IKBD (6301)** — `IKBD_Reset(false)`: the SCI cleared, the boot ROM entered, the clock RAM kept;
  `Controllers` has no entry point — **#214**;
- **the blitter's `XRESET`** — a `read`: the pad takes it, the reference does not reset the part, and a crop
  of the reset network settles which reading the board has.

The next sitting is `#208` B2, whose brief is `docs/handoffs/the-st-208-b2-the-two-half-adders.md`.
