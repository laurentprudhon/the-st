# Timers and events chip — MC68901 (MFP) dossier

Read this before auditing or changing `TimersAndEvents`. The CPU-facing witness is
`check-timers-interrupts` in `tools/validation-harness/TimersInterruptsChecks.cs`; the field report with
oracle citations is `research/timers-interrupts-oracle-comparison.md`. A dated correction block in
`docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md` and `design/timers-and-events.md` is authoritative
over older prose in those files.

## Clock, prescalers, sources, vectors

- Machine time is 32 MHz ticks. The MFP runs at 2 457 600 Hz: one MFP clock = 625/48 ticks ≈ 13.02 ticks.
- Prescaler values for the 3-bit fields: `0` stopped, `4, 10, 16, 50, 64, 100, 200`.
  Timeout in ticks = `data × divider × 625 / 48` (data `0` means 256).
- Source numbers: 4 Timer D, 5 Timer C, 6 GPIP4/ACIA, 7 FDC, 8 Timer B, 13 Timer A, 14 RI, 15 MONO.
  GPIP bits map to channels `{0,1,2,3,6,7,14,15}` for GPIP0..7. `IPR`/`ISR`/`IMR`/`IER` high bytes are
  sources 8..15, low bytes sources 0..7.
- Vector byte = `(VR & 0xF0) + source`; the 68000 long vector entry is at `vector << 2`.
  The guest harness's `SetVector` writes the long at `vectorNumber * 4`; inspecting its low word is
  offset `+2` (the high word at `+0` is zero for handler addresses below 64K — that is not a zero vector).

## Register semantics (datasheet + oracles)

- **TACR/TBCR**: bits 7..4 read zero; only low nibble stored (`& 0x0F`). Bit 4 is `RESET TAO/TBO`
  output-reset pulse, not a mode bit. **TCDCR**: bits 7 and 3 read zero; valid fields C (bits 6..4) and
  D (bits 2..0), mask `0x77`. **Data registers**: one byte; `0` means 256; stopped write loads both data
  register and counter at once; a write while running is armed until the counter rolls over.
- **Control values**: `0` stop, `1..7` delay with prescaler, `8` event count, `9..15` are pulse-width
  controls. Both oracles fold `9..15` into delay using the low 3 bits; the model must not treat bit 3
  alone as "event count". True pulse-width measurement is a separate declared not-modelled mode.
- **Timer data read**: datasheet §6.2.1 says the DS edge captures the live main counter. Compute from
  the timer's live deadline and divider in delay mode (Hatari `MFP_ReadTimer_AB/CD` + `MFP_CYCLE_TO_REG`;
  Steem `CalcTimerCounter`). Event-count timers change only on counted edges; stopped timers read the
  preserved count.
- **Stop/restart**: datasheet §6.2.2 — stopping inhibits counting but does not alter the main counter
  (prescaler residual is lost). Capture the remaining count into the counter on stop; a restart with no
  data write continues from it. Hatari calls `MFP_ReadTimer*(..., true)` on stop; Steem calls
  `CalcTimerCounter` and reuses `mfp_timer_counter` in `SetTimerReg`.
- **Control writes are per timer**: compare the changed field; same value is a no-op; changing TACR
  touches only A, TBCR only B, TCDCR high nibble only C, low nibble only D. Both oracles gate on the
  changed field (`mfp.c:3176`, `mfp.c:3238-3330`; `mfp.cpp:153`). EmuTOS's `setup_timer` does a
  read-modify-write on TCDCR (`tcdcr &= 0x0F; tcdr = data; tcdcr |= control`): the read must return the
  masked `0x77` shape, the stop→data→start sequence lands on the loaded data, and a changed delay field
  while running keeps the clean-restart-from-data choice while a start from stopped uses the preserved
  main counter. Entering event mode clears any in-flight TAI edge for Timer A.
- **Timer B event edge**: datasheet §6.1.3 — AER bit 3 selects DE's active edge for TBI: bit3=1 counts
  the asserting/start-of-line edge, bit3=0 counts the releasing/end-of-line edge. Both oracles do this
  (Hatari `MFP_ActiveEdge_WriteByte`/`Video_AddInterruptTimerB`; Steem `ComputeNextTimerB`).
- **Timer A edge**: TAI is the 128-tick delayed copy of SINT; the active TAI edge also sets channel 6
  (documented cross-talk, `ApplyTaiTransition`).
- **Confirmed Timer D ruling**: while the USART is a stub, Timer D is arithmetic only — no deadline,
  no expiry, no pending source 4, no CPU interrupt; `TDDR` reads back the programmed value. This is a
  deliberate owner-confirmed scope ruling (ADR 0013 §4, design corrections), not a bug: the suite asserts
  it and prints `note`s for the datasheet/oracle difference. Do not "fix" Timer D without a new ruling.

## Pending, enable, encoder, EOI

- **Disabled channel is inactive**: datasheet §4.3.1/§4.3.2 — pending is set only on an enabled channel.
  Hatari `MFP_InputOnChannel` (`mfp.c:1099-1101`) and Steem `GetInterrupt` (`mfp.cpp:877-881`) gate on IER.
  A timer expiry or GPIP edge while disabled must not latch a pending bit that later fires on enable.
- **IER write**: datasheet §4.3.1 — writing zero to an IER bit clears that pending bit; both oracles do
  `IPR &= IER` (`mfp.c:2880/2912`, `iow.cpp:1618`). A same-value IER write must leave already-enabled
  pending bits set. Derive IPRA/IPRB/ISRA/ISRB reads from `_pending`/`_inService` (and write IPR/ISR as
  `old & written` on those words) rather than maintaining `_r` shadow bytes — a shadow array that is not
  refreshed on every pending/clear/IER site reads stale while state is zero; that shadow-vs-state split is
  the recurring chip bug family. One `SetPending` checks `_enabled` for timer expiry, GPIP edge, TAI
  cross-talk and Timer B DE counts; `TryVector` clears pending and sets in-service from the same words.
- **IPR/ISR writes**: `old & written` (write 0 clears, write 1 leaves). **IMR** masks service, not the
  pending latch.
- **IACK**: clears the selected pending bit and returns the vector; ISR bits are set at acknowledge only
  when `VR` bit 3 = 1 (software EOI). Clearing `VR`'s S bit clears all in-service bits and re-evaluates
  IRQ (datasheet §4.3.4; Hatari `MFP_VectorReg_WriteByte`, Steem `iow.cpp:1660-1672`) — the former
  `modelled-not` deferral was withdrawn. Stale acknowledge with no selected source times out to BERR and
  spurious vector 24 (Steem/NeoST model it; Hatari leaves a TODO).
- **Reset**: Hatari `MFP_Reset` clears IPRA/IPRB/ISRA/ISRB/IERA/IERB/IMRA/IMRB/VR and sets `IRQ = 0`,
  `IRQ_CPU = 0`; Steem reloads the same registers at hardware reset. The chip's reset path must therefore
  publish the IRQ release to the SCU — clearing the model's own asserted latch before `UpdateIrq` makes
  `UpdateIrq` early-return and leaves the SCU driving a stale IPL level, which produces the next stale
  acknowledge. On the 68000 a stale acknowledge that ends in BERR is spurious vector 24 (a recoverable
  exception), not HALT.
- **Priority**: datasheet §4.1.1 is fixed highest-source priority; Steem `UpdateNextIrq` scans 15→0 and
  matches the model. Hatari/NeoST add oldest-pending-first tie-break (instruction-granularity artefact).
  Do not copy their chronological election into this model.
- **Stale `_r` shadow vs computed state** is a recurring chip bug family: register answers must come from
  one source of truth, especially after IER clears or VR flips.

## Oracle line map (vendored trees)

- Hatari `hatari/src/mfp.c`: `MFP_InputOnChannel` 1090-1135; timer reads 1552/1596; `MFP_StartTimer_AB`
  1352-1371 (pulse-width fold); control writes 3150-3330; IER writes 2856/2890; `MFP_VectorReg_WriteByte`
  3106-3145; `MFP_ActiveEdge_WriteByte` 2738; `MFP_InterruptRequest` 993-1010; Timer D handler 1832.
- Steem `steemsse-V4.2.0_R10/steem/mfp.cpp`: `SetTimerReg` 142-300; `CalcTimerCounter` 364-412;
  `GetInterrupt` 877; `ComputeNextTimerB` 754-795; `UpdateNextIrq` 710-752; `Iack` 424.
  `steem/iow.cpp`: register masks/IER/ISR/VR writes 1560-1672. `steem/cpu.cpp` IACK caller 1800-1820.
- Datasheet: MC68HC901 User's Manual §4.1.1, §4.3.1, §4.3.2, §4.3.4, §6.1.1, §6.1.3, §6.2.1, §6.2.2
  (references `[38]` in `research/standard-parts-implementation.md`; fetched copy in the report).

## Harness traps specific to the MFP suite

- **A fast periodic timer re-expires inside a handler and re-sets pending.** A `data=4 ÷4` timer has a
  16-MFP-clock ≈ 209-tick period; a handler reading IPRB can see a new pending bit. Stop the timer with
  the control register (`Tcdcr=0x00` / `Tacr=0`) before observing a cleared pending bit, or use a long
  period and verify the read happens before the next expiry. Stage all `Write`/`Read` steps before `Run`
  — adding steps after a run mutates the driver enumerator and kills the async scene silently.
- **IER writes clear pending first.** In existing checks that assert a GPIP edge sets pending, set the IER
  bit before the edge; for a no-op check (AER/DDR write that changes nothing) enable the channel first or
  the "nothing pending" assertion is vacuous under the correct gate. Existing checks that predate the audit
  may assert pending with no IER write or a constant timer count over a `Step` (≈ 9.8 counts at ÷64);
  rewrite them with independent arithmetic when the model is corrected.
- **Use real 68000 programs for CPU-visible rules** (handler, vector table, SR mask, RTE and real IACK)
  rather than only calling `TryVector`/register methods; the suite has `Guest` patterns for mask 6,
  priority order, Timer B vector 0x48, Timer D vector 0x44, EOI, and VR S-bit flip.
- **Grep every check for the old law, not just the checks a handoff names.** A gating fix turns rows red
  in other `check-*` files too: `check-io-polls` asserted MFP pending bits with no IER enable, and
  `check-drive-sound`'s disk-less boot frame budget ended before the later motor-off drop. Run
  `grep -rn 'Iprb\|Ipra\|Pending' tools/validation-harness` (and audit boot-window frame constants) before
  the gate; fix those rows in a follow-up test commit and re-bless the instrument goldens after the rebase.
- **A live-read fix exposes scenario arithmetic errors in old harness rows.** `TheStopAndRestart` measured
  half a period from the data-write step while the timer was started one step later; the live read answered
  ~107 instead of ~100. Re-derive expectations from the control-write instant the scenario actually uses,
  and for `TheLatch` expect the count to follow elapsed `Step`s rather than a constant latch.
- **Pending/per-timer control semantics can move the firmware boot.** EmuTOS's disk-less boot desktop
  shifted from 864 to 938 frames when per-timer control/stop semantics landed (one extra ~1.5 s wait),
  while the mono desktop stayed at 929; the boot-pair digest/stream and both trace chains moved with
  identical counts. Bisect by commit to locate the move, quote both boots (parent and branch), and ask the
  owner's bless rather than calling the shift a regression; widen a boot-sound frame window when the
  motor-off drop lands beyond it.
- **Check expectations from the datasheet/oracles, never from a helper in the model.** For timing rows
  compute expected counts from `data × divider × 625/48` independently; allow ±4 count rounding where
  oracle ceiling/floor differ; print the measured value and expected in the detail string.
- When a row is a confirmed ruling (Timer D), assert the ruled behaviour and emit `note` with the oracle
  difference; report counts separately as `ok / FAIL / note`. Do not leave a deliberate ruling red.
