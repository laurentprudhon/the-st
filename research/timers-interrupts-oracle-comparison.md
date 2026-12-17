# Timers and interrupts as the CPU sees them — oracle comparison and suite findings

*Session 2026-12-16, branch `timers-interrupts-suite` from `origin/main` (`43a306b`). No product code
was changed: the work is `tools/validation-harness/TimersInterruptsChecks.cs` (a new Debug-only
`check-timers-interrupts` command), its `Program.cs` registration/usage line, and this report.*

## What the suite is

`check-timers-interrupts` drives the `Machine` through the bus and through real 68000 programs. Its 54
assertions cover:

- **timer registers and control writes** — TACR/TBCR/TCDCR read-back masks, the stopped-data load,
  same-value control writes, and one timer's control write not disturbing another;
- **counters** — live reads of TADR/TBDR/TCDR/TDDR at half and three-quarter period, stop preserving the
  main counter, restart continuing from it, armed data writes while running, immediate load while
  stopped, and interval expiry→pending for A, B, C and D;
- **modes and event edges** — pulse-width controls (`0x09`), Timer B's active DE edge selected by AER
  bit 3 (start of line vs end of line), and DE's release counting when AER bit 3 is 0;
- **the pending/enable gate** — pending only on an enabled channel (timer and GPIP path), no latent
  resurrection after enabling, IER disable clearing pending, same-value IER writes, IMR masking
  service but not the pending latch, and IPR `old & written`;
- **the encoder and CPU path** — pending ∧ IER ∧ IMR → level 6, stale acknowledge, vector
  `(VR & 0xF0)+source`, software/automatic EOI, ISR set at IACK, ISR write clearing, in-service
  blocking lower priorities, VR S-bit clearing ISR, fixed-priority selection when pending times differ,
  SR mask 6 blocking level 6, and handlers entered through the vector table for sources 13, 5, 4, 8.

**Run result on the audit tree (`3c34614`):** `dotnet tools/validation-harness/bin/Debug/net11.0/validation-harness.dll
check-timers-interrupts` → **`timers-interrupts FAIL — 26 of 54 assertion(s) differ`**
(28 ok, 26 fail, 3 `note`s). The three Timer D rows are the owner-confirmed ADR 0013 §4 ruling
(confirmed 2026-12-16) and print `note` rather than fail; the remaining 26 rows were the eight
difference groups filed as #362–#369 and fixed in the session recorded below.
**Green state after the fixes (2026-12-16):** `check-timers-interrupts` prints
`timers-interrupts PASS — 54 assertion(s)` — 54 ok, 0 FAIL, 3 `note`s, return code 0 — and the
companion checks `check-mfp-corners`, `check-gpip-channels`, `check-timer-a` and `check-gpip-port`
still print PASS with their adjusted rows.

Expectations in the suite come from the MC68HC901 User's Manual (`research/standard-parts-
implementation.md` cites it as `[38]`; consulted at `nxp.com/docs/en/reference-manual/MC68901UM.pdf`)
and from the two vendored oracles' code: `hatari/src/mfp.c` and
`steemsse-V4.2.0_R10/steem/{mfp.cpp,iow.cpp,ior.cpp}` (with `neost/src/io/Mfp.cpp` read only as a
third witness where it clarifies a rule).

## Differences found, grouped by root cause

### 1. Pending latch is not gated by the enable register (3 fails — ticket #362)

Datasheet §4.3.1: *"a disabled channel is completely inactive; interrupts received on the channel are
ignored by the MFP"*; §4.3.2: *"when an interrupt is received on an enabled channel, the corresponding
interrupt pending bit is set"*. Hatari `MFP_InputOnChannel` (`hatari/src/mfp.c:1099–1101`) sets pending
only inside `if (*pEnableReg & Bit)` and clears it otherwise; Steem `GetInterrupt`
(`steemsse-V4.2.0_R10/steem/mfp.cpp:877–881`) calls `SetPending` only when
`mfp_interrupt_enabled[irq]`; Steem's GPIP path (`iow.cpp:1576–1588`) and NeoST `Mfp::raiseAt` gate the
same way.

The model's `TimersAndEvents.SetPending` (`src/TheST.Machine/Chips/TimersAndEvents.cs:986`) sets the
pending bit unconditionally. CPU-visible consequences: a timer expiry or GPIP edge on a disabled channel
latches pending; enabling the channel later fires the stale event immediately. The suite fails on:
`a timer expiry with IERB clear sets no pending bit`, `enabling a channel afterwards does not resurrect
an event that arrived while it was disabled`, `a GPIP edge on a disabled channel sets no pending bit`.

**Verdict: our model is wrong; datasheet and both oracles agree.** Existing checks that encode the
ungated law and will need to be revisited when this is fixed: `check-gpip-channels`' `ChannelRow`,
`check-gpip-port`'s `TheDriversMoveTheLines`, `check-timer-a`'s `IntervalMode` and `TheCrossTalk` all
assert pending bits without ever setting the corresponding IER bit.

### 2. Enable-register write semantics: IERB mask inverted, read-back shadow stale (3 fails — ticket #362)

Datasheet §4.3.1: *"Writing a zero to a bit of interrupt enable register A or B will cause the
corresponding bit of the interrupt pending register to be cleared."* Both oracles implement
`IPRA &= IERA` (`mfp.c:2880`, `2912`) / `*Mfp.ipr &= *Mfp.ier` (`iow.cpp:1618`): an IER write keeps
pending bits whose new enable bit is 1 and clears those whose enable bit is 0.

The model's IERA branch computes the right mask; its IERB branch
(`TimersAndEvents.cs:606–611`) uses `_pending &= (ushort)(0xFF00 | (data ^ 0xFF))`, which keeps the
*disabled* bits and clears the *enabled* ones. So `IERB = 0x20` clears Timer C's pending bit while
`IERB = 0x00` leaves it set. In both branches, when `_pending` is cleared the shadow bytes `_r[0x0B]` /
`_r[0x0D]` returned by `ReadRegister` are not refreshed (`TimersAndEvents.cs:613–625, 762–766`): the
state changes but a read-back still reports the old pending byte. Suite fails on: `writing IERB=00
clears the pending bit it disables — both the state and its readback` (state stays `0020`),
`writing IERA=00 clears Timer A's pending bit` (state `0000`, read `20`), `rewriting IERB with the same
enable value leaves Timer C's pending bit set` (state `0000`, read `20`).

**Verdict: our model is wrong; datasheet and both oracles agree.**

### 3. Timer data reads return a stale reload value, not the live counter (4 fails — ticket #363)

Datasheet §6.2.1: the data register contains *"the value of their respective main counter … captured on
the last low-to-high transition of the data strobe pin"* — a bus read samples the live down-counter.
Hatari's `MFP_ReadTimer_AB`/`_CD` (`mfp.c:1552,1596`) compute the remaining count from
`CycInt_FindCyclesRemaining` with `MFP_CYCLE_TO_REG` (`mfp.c:393`, rounded up); Steem's
`CalcTimerCounter` (`mfp.cpp:364–412`) computes it from the deadline and returns the current count
(+1 floor-for-non-exact, within the ±4 tolerance). NeoST does the same.

The model's `CaptureCounters` (`TimersAndEvents.cs:732`) copies `_aCounter…_dCounter`, and those fields
are only written at reload/expiry — they never decrement with time. So a read mid-period answers the
reload value (`C8` for data 200) at every instant until expiry. Suite fails on TCDR at half period
(expected 100, got C8), TCDR at three quarters (expected 50, got C8), TADR and TBDR at half period
(each expected 100, got C8); TDDR's live read is in §7.

**Verdict: our model is wrong; datasheet and both oracles agree.** The existing `check-mfp-corners`
`TheLatch` test currently encodes the defect: its two reads are one `Step` (8 192 ticks) apart, which
at 2.4576 MHz / 32 MHz is 629 MFP clocks, ÷64 ≈ 9.8 counts, yet it asserts the two reads are identical
and equal to the reload value under the label "no count between them". It will have to be rewritten
alongside the fix.

### 4. Stopping a timer discards its main counter; restarting starts fresh (2 fails — ticket #364)

Datasheet §6.2.2: *"When the timer is stopped, counting is inhibited. The contents of the timer's main
counter are not affected, although any residual count in the prescaler is lost."* Hatari's control-write
handlers capture the remaining count on stop (`MFP_ReadTimerC(..., true)` at `mfp.c:3274`, `mfp.c:3238–3280`);
Steem's `SetTimerReg` calls `CalcTimerCounter` on the stop and restarts from `mfp_timer_counter` on the
next start (`mfp.cpp:161–190, 250–260`).

The model's `RestartCounters` (`TimersAndEvents.cs:802–891`) always reloads `_cCounter = data` on a
control write, including the stop (`TCDCR = 0`) and the restart. Suite fails on: `stopping Timer C
preserves its main counter` (read after stop answers C8 not ~64) and `restarting without rewriting
TCDR continues from the remaining count` (expiry 260 440 ticks after restart instead of ~130 208).

**Verdict: our model is wrong; datasheet and both oracles agree.**

### 5. Any timer control write restarts every timer, and same-value writes restart too (4 fails — ticket #365)

The four timers have independent control fields: TACR (A), TBCR (B), TCDCR high nibble (C), low nibble
(D). Hatari's handlers check `if (pMFP->TACR != new_tacr)` (`mfp.c:3176`), check the C and D fields
separately (`mfp.c:3238–3330`), and call only the corresponding `MFP_StartTimer*`; Steem compares each
timer's control field (`mfp.cpp:153`) in its TACR/TBCR/TCDCR loop and only starts the changed one.
Datasheet §6.2.2 describes one prescaler/counter per timer; changing an unchanged value is not a
prescaler change.

The model's `Register` dispatches TACR, TBCR and TCDCR to one `RestartCounters(instant)`
(`TimersAndEvents.cs:653–656, 802–891`) that unconditionally recomputes all four counters from their
data registers, whether or not the field changed. Suite fails on: same-value `TCDCR` write moves Timer C's
deadline; `TACR` write moves Timer C's deadline; `TBCR` write moves Timer A's deadline; changing only
TCDCR's low nibble moves Timer C's deadline.

**Verdict: our model is wrong; both oracles agree on the separate, change-gated restart.**

### 6. Control register read-back masks (4 fails — ticket #366)

Datasheet §6.2.2: bits 7–5 of TACR/TBCR are unused and *"read as zero"*; bit 4 is `RESET TAO/TBO`, an
output-reset pulse, not a mode bit. Both oracles store only the low nibble (`mfp.c:3174,3218`;
`iow.cpp:1648` masks TACR/TBCR with `0x0F`). For TCDCR, bits 7 and 3 are unused and read zero
(datasheet table); Steem masks `lobyte &= 0b01110111` (`iow.cpp:1657`). (Hatari's TCDCR handler has a
corner where a write changing both fields assigns the raw `new_tcdcr`, so Hatari reads FF after a FF
write; Steem and the datasheet agree on 77.)

The model stores the raw byte in `_r[index]` and returns it unchanged (`TimersAndEvents.cs:653–656,
771–774`), and `LoadStoppedCounter` compares the raw `_r[0x19]` to zero, so writing `TACR = 0x10`
(bit 4 only) leaves the timer considered "running" and a stopped data write is not loaded. Suite fails
on TACR F5→F5, TBCR FA→FA, TCDCR FF→FF, and the TACR=10/TADR=44 stopped load.

**Verdict: our model is wrong on TACR/TBCR/TCDCR masks and on bit-4 separation; datasheet + Steem
(and both oracles for TACR/TBCR) agree; Hatari's TCDCR raw-write corner is an oracle bug.**

### 7. Timer D does not run, expire, interrupt or answer a live read (3 notes — confirmed ruling, no fix ticket)

Datasheet §6.1: all four timers have delay mode and an interrupt channel (Timer D = source 4); Motorola's
own diagnostic T0 names all four. Both oracles run Timer D: Hatari `MFP_InterruptHandler_TimerD`
(`mfp.c:1832–1850`) calls `MFP_InputOnChannel(..., MFP_INT_TIMER_D, ...)`, Steem's
`SetTimerReg`/`handle_timeout` arm and raise `mfp_timer_irq[3] = 4`; both compute live reads through
`MFP_ReadTimer_CD`/`CalcTimerCounter` (`mfp.c:1596`, `mfp.cpp:364`).

The model's declared ADR 0013 ruling (`docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md` §4, #63)
leaves Timer D arithmetic-only while the USART is a stub: `_dExpiry` is always `long.MaxValue`
(`TimersAndEvents.cs:856–861`); no expiry, no pending source 4, no interrupt; its read is also the
stale reload value. Suite fails on the bus (`Timer D expires and sets source 4`), the live read
(`TDDR read answers the live down-counter`) and the CPU handler (`Timer D expires and interrupts the
CPU through vector 0x44`).

**Verdict (owner, 2026-12-16): the ADR 0013 §4 modeling decision is confirmed — keep Timer D
arithmetic while the USART is a stub.** The suite now asserts the ruled behaviour (static `TDDR`,
no expiry/pending, no CPU interrupt) and prints three `note`s for the oracle difference instead of
failing. The datasheet and both oracles still model D; the divergence is a deliberate, owner-confirmed
scope ruling (no ticket opened), and the reversal remains the additive one ADR 0013 §5 names.

### 8. Pulse-width mode controls `0x09–0x0F` are treated as event count (2 fails — ticket #367)

Datasheet §6.1.2 / §6.2.2: `1001`–`1111` are pulse-width measurement modes (timer runs while the
auxiliary input is active, interrupt on the terminating edge). Hatari explicitly folds them into delay
mode (`MFP_StartTimer_AB` `mfp.c:1360–1371`: `TimerControl > 8` → clear bit 3); Steem masks the field
with `MFP_TIMER_DELAY_MASK` (7) in `SetTimerReg` and runs delay mode (`mfp.cpp:153–160`).

The model tests bit 3 (`(_r[0x1B] & 0x08) != 0` in `RestartCounters`/`CountDe`, and same for Timer A) as
"event count", so controls 9–15 pick up TAI/TBI edges and ignore the prescaler; the suite's `TACR=09`
and `TBCR=09` rows never expire on the prescaler (0 expiries in 2 000 ticks for data 4 at ÷4).

**Verdict: none of the three implements the datasheet's pulse-width mode. The two oracles deliberately
approximate it as delay; our model instead turns it into event count, matching neither. Since the
design ruling is "pulse-width not modelled", mapping it onto event count is the worst of the three
choices — it changes what TAI/TBI count and consumes their edges.**

### 9. Timer B's event-count edge ignores AER bit 3 (2 fails — ticket #368)

Datasheet §6.1.3: *"The active edge of the auxiliary input signal is defined by the associated
channel's edge bit. GPIP4 of the AER specifies the active edge for TAI, and GPIP3 defines the active
edge for TBI."* Hatari documents and implements this in `MFP_ActiveEdge_WriteByte` (`mfp.c:2738`, 0→1
counts start of line, 1→0 counts end of line via `Video_AddInterruptTimerB`); Steem's
`ComputeNextTimerB` (`mfp.cpp:754–795`) selects `StartCycle` vs `EndCycle` from `AER & BIT_3`
(`MFP_GPIP_BLITTER_MASK`).

The model's DE subscriber (`ApplyInputs`, `TimersAndEvents.cs`) counts only records whose value bit 0 is
1 — i.e. only the asserting DE edge — and never consults AER bit 3; the releasing DE record is ignored
entirely. Suite fails on: with AER bit3=0 the start-of-line edge must not count; with AER bit3=0 the
release edge must count (IPRA bit 0 stays 0 at line 39's release). With AER bit3=1 the model matches by
accident.

**Verdict: our model is wrong; datasheet and both oracles agree.**

### 10. Clearing VR's S bit does not clear the in-service bits or re-evaluate IRQ (2 fails — ticket #369)

Datasheet §4.3.4: *"The bit is cleared whenever interrupt service is complete for an associated channel,
the S bit of the vector register is cleared, or the processor writes a zero to the bit."* Hatari's
`MFP_VectorReg_WriteByte` (`mfp.c:3106–3145`) clears `ISRA`/`ISRB` when S flips to 0 and calls
`MFP_UpdateIRQ`; Steem (`iow.cpp:1660–1672`) clears both ISR bytes when S is written 0 and calls
`UpdateNextIrq` after the write.

The model's VR branch (`TimersAndEvents.cs:649–651`) stores `_r[0x17]` and returns without touching
`_inService` or calling `UpdateIrq`. ADR 0013 §5 lists this flip as **`modelled-not`**, and design §6 says
so. Suite fails on the bus row (`ISR 0020` survives VR 48→40) and on the CPU program: after a software-
EOI handler writes VR=0x40 while Timer C is pending, Timer C never runs (its pending bit stays blocked
by the retained ISR bit; the model also never re-asserts IRQ because VR writes do not re-evaluate it).

**Verdict (owner, 2026-12-16): the deferral is withdrawn — do not leave this `modelled-not`. The
datasheet and both oracles agree, and the model's omission is an observable CPU bug in the EOI mode
switch. Ticket #369 fixes it; ADR 0013 §5 and design §6 record the withdrawal.**

## Oracle disagreements that are not our failures

- **Priority vs chronological order.** Datasheet §4.1.1 presents pending interrupts *"in order of
  priority"* and names the fixed highest-priority channel; Steem's `UpdateNextIrq`
  (`mfp.cpp:710–752`) scans 15→0 and picks the first pending/enabled/unmasked/in-service-allowed source.
  Hatari `MFP_InterruptRequest` (`mfp.c:993–1010`) additionally requires the candidate's pending time
  to be the oldest (`Pending_Time[Int] <= Pending_Time_Min`), and NeoST copied that rule
  (`neost/src/io/Mfp.cpp:1135–1168`). With Timer C (5) pending first and Timer A (13) later, both
  pending while CPU mask is 7, the suite's CPU test confirms the model takes 13 first and then 5 —
  matching Steem and the datasheet. Hatari/NeoST would take 5 first. This is their instruction-
  granularity artefact (the design's ADR 0013 already says so). **Our model is right here; no change
  warranted.**
- **Stale acknowledge.** Steem and NeoST model the spurious vector 24; Hatari leaves it a TODO
  (`mfp.c` IACK comments). Our model returns `TryVector=false` and the SCU raises BERR/spurious 24,
  matching the documented system rule and the two oracles that model it.
- **TCDCR unused bits in Hatari.** As noted in §6, Hatari's TCDCR handler has a corner that stores raw
  bits 7/3 when both fields change; Steem and the datasheet say unused bits read zero. Our model
  currently matches Hatari's corner and fails the datasheet/Steem expectation.

## What the suite confirms already works

The 28 `ok` rows (including the three Timer D ruling rows) include: armed data writes for A/B while running and immediate load while stopped for
all four; interval expiry setting source 13/8/5 for A/B/C; AER bit3=1 start-of-line counting; IERB
enable making a subsequent GPIP edge pending; IMR masking service while leaving pending latched;
IPR `old & written`; IRQ→level 6 and release on pending clear; stale acknowledge counter; software-EOI
vector `(VR&F0)+5` with pending clear and ISR set at IACK; fixed-priority CPU ordering; automatic vs
software EOI handler-visible state; in-service blocking of a lower pending source and its release by an
ISR write; SR mask 6 blocking level 6; real 68000 handler entry through the vector table with S=1/mask=6;
Timer B interval interrupt through vector 0x48.

## Tickets opened for the 26 remaining failing rows

All eight are open on the tracker, labeled `bug`, and described with source/oracle evidence and witness
rows: **#362** pending/enable semantics (§1–§2), **#363** live timer reads (§3), **#364** stop/restart
preserves the counter (§4), **#365** per-timer change-gated control writes (§5), **#366** control
register masks and stopped load (§6), **#367** pulse-width controls decode as delay (§8), **#368**
Timer B AER bit3 DE edge (§9), **#369** VR S-bit clear ISR/IRQ (§10). Timer D (§7) has no ticket:
its ADR 0013 §4 ruling is confirmed.

Suggested order for the single fix session: #362 first (pending/enable gate + existing checks), then
#363/#364/#365/#366 together for the timer model, then #369, #368, #367. The handoff is
`docs/handoffs/the-st-mfp-cpu-fixes.md`.

## Fix session — green state (2026-12-16)

All eight tickets landed on `main` in one session; Timer D (§7) remains the confirmed ruling with
its three `note`s and no ticket.

| Ticket | Fix commit | Rows turned green |
|---|---|---|
| #362 | `1f4d307` | `a timer expiry with IERB clear sets no pending bit`; `enabling a channel afterwards does not resurrect an event that arrived while it was disabled`; `a GPIP edge on a disabled channel sets no pending bit`; `writing IERB=00 clears the pending bit it disables — both the state and its readback`; `writing IERA=00 clears Timer A's pending bit — both the state and its readback`; `rewriting IERB with the same enable value leaves Timer C's pending bit set`; `rewriting IERA with the same enable value leaves Timer A's pending bit set` |
| #363 | `a92787f` | `TCDR read at half a period answers the remaining count (~100), not the reload value 200`; `TCDR read at three quarters answers ~50, so the counter follows time`; `TADR read answers the live down-counter, not the reload value`; `TBDR read answers the live down-counter, not the reload value`; `check-mfp-corners` `TheLatch` rewritten |
| #364–#366 | `155322c` | `re-writing TCDCR with the same value leaves the running deadline untouched`; `a TACR write changes Timer A only — Timer C's deadline is untouched`; `a TBCR write changes Timer B only — Timer A's deadline is untouched`; `changing only TCDCR's low nibble (Timer D) leaves Timer C's deadline untouched`; `TACR stores only its low nibble — bits 7-4 read zero`; `TBCR stores only its low nibble — bits 7-4 read zero`; `TCDCR stores bits 6-4 and 2-0 only — bits 7 and 3 read zero`; `TACR bit4 is RESET TAO, not a mode bit — a data write after it loads the stopped counter`; `stopping Timer C preserves its main counter — the read after the stop answers ~100, not 200`; `restarting without rewriting TCDR continues from the remaining count (~100), not a fresh 200` |
| #369 | `2d8c915` | `writing VR with S=0 clears the in-service bits — datasheet §4.3.4 and both oracles`; `clearing VR's S bit clears ISRA and lets the pending Timer C interrupt run` |
| #368 | `f060783` | `Timer B event count with AER bit3=0 — ignores the DE start-of-line edge (counts the release)`; `with AER bit3=0 Timer B counts the DE release edge (end of line)` |
| #367 | `e2c7199` | `TACR=09 is the pulse-width control — both oracles run it as delay ÷4 and it expires`; `TBCR=09 is the pulse-width control — both oracles run it as delay ÷4 and it expires` |

follow-up commit `6fd6f43` enables the IER bit in `check-io-polls`' MFP rows (the same ungated-law
assumption), re-blesses the witness goldens and widens the EmuTOS disk-less boot sound window to
1600 frames (the desktop moved 864 → 938 and the motor-off drop lands at frame 1239).
`check-timers-interrupts` output on the green tree: `timers-interrupts PASS — 54 assertion(s)`
(54 `ok`, 3 `note`s — the Timer D live read, expiry and CPU-interrupt rows). The suite is now a row
of `scripts/validate.sh` after `check-gpip-port`. `design/timers-and-events.md` carries the dated
corrections (§2 DE edge, §3 modes, §5 VR S-bit, §6 register table/live reads, §10.7 pulse-width
fold); this report keeps the audit findings above as the historical record.
