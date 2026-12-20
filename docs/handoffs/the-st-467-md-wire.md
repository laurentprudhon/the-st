# #467 — the internal slot's answer on the CPU clock's 4-tick grid — closing state

> Closing state written 2026-12-20 by the session that executed the brief; the numbers were
> re-taken on `d3687918` (the bless commit) rebased onto `dca5b66f`. **The ticket is done** —
> PR #474, after-record `docs/handoffs/the-st-467-after-md-wire.md`. The work: the shared `MD`
> wire read by sequence, the answer on the CPU clock's own 4-tick grid.

## 1. What the tree hands you

- **The answer rule.** `SystemControlUnit.AckStrobe(a) = ((a + CycleTicks + 3) / 4) * 4` — the
  earliest instant on the CPU clock's 4-tick grid at or after `assertion + CycleTicks`. An
  assertion on that grid is answered 16 ticks (4 clocks) later whichever slot of the 16-tick
  window it stood in; the CPU's own cycle has no slot to lose. `check-phases` recomputes the
  formula from `design/system-control-unit.md` §3's words; `check-bus`'s S5 row reads eight halves.
- **The readers of `MD` are by sequence.** `M68000.EndCycle` takes the read word from
  `ReadAnswerWord()` (`_mdLog.IndexBefore(_answerSeq)`), as do
  `tools/validation-harness/BusDriver.cs`'s `WorkloadDriver` and the
  `tools/disk-fdc-audit/Probe` `RawBus`; a faulted answer writes no `MD` and reads 0, and a record
  dropped from the 256-ring reads 0. The Shifter and `FetchTimeline` were already by sequence.
  An instant read of `MD` is now wrong by construction: `Wires.Md` has two writers (the answer
  word and the video's four-word group delivery, at phase-0 instants).
- **The design reading.** `design/system-control-unit.md` §3's answer bullet and §5's CPU row;
  the `AckStrobe` doc comment; a dated correction blockquote at the head of ADR 0011; a dated
  note in `research/gstmcu-silicon-implementation.md` §5.4 saying the CPU's slot-lost case is
  retired (a slot's 250 ns wait stays for a contended slot or a granted master).
- **Rows and fixtures the rule moved.** `PhaseChecks.TheAcknowledge` (assertions 0, 1, 4, 7, 16,
  23, 100, 4 093, 79 928 — `measured − assertion >= 16` and `measured % 4 == 0`);
  `check-palette` `BusDelay = 20_274` + `BusNops = 1`; `check-assets` `Delay(16_440)` (dbra
  48 → 40 ticks; the same instants, re-measured). `check-video-oracles` is unchanged (its chained
  reads are still 16 ticks apart).
- **The instrument goldens** (session re-blessed on the same tree): `boot-scu-wakes` 7 134 899
  wakes (`404ac1b1…`), `boot-mfp-wakes` 218 858 (`166b6399…`); scripted `scu-scripted.trace.gz`
  29 804 lines (`1a9f8e70…`), `mfp-scripted.trace.gz` 5 225 lines (`4a096172…`).
- **The folds and budget** (owner's word 2026-12-20: *"ok, bless the folds, add +0.5 to the G8
  budget"*): colour `90dd15a9… / d9c67e7d…`, desktop 1121, 68 221.3 pops a frame; mono
  `f51dbedf… / fd8dcfd0…`, desktop 891, 66 575.3 pops; `G8_BUDGET = 11.50` ms (`BootCommand.cs`
  `BudgetMs = 11.5`, `design/validation.md`'s G8 row).

## 2. The residue this ticket does not own

- **The second blit's 164 vs 160 clocks is not a defect.** Measured with the trace: `BR` goes up
  4 clocks after the control write (`design/blitter.md` §5) and the grant is given at the end of
  the CPU's current bus cycle (§6). Blit 2's request lands on a cycle end (0 wait), blit 1's
  lands 4 clocks before one; start→release 172 vs 168 = 4 + wait + 4 + 160 accesses. No ticket.
- **Book Part 3–4 still state the old answering rule** ("next external slot boundary") — five
  sites, filed as **#475**; the design doc, ADR 0011 and the study §5.4 note were corrected by
  this ticket.
- **#450 / #451** — the S5 sound residues (DMA sound per-frame capture; PSG register/envelope
  anchors), machine-side, open, untouched.

## Next

The newest brief on `origin/main` is **`docs/handoffs/the-st-472-machine-debugging-workbench.md`**
(#472) — filed by a sibling while this ticket ran. #450 / #451 remain the machine-side
alternatives; #461 is closed (`5a2214a0`).
