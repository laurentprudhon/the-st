# The Timers and events chip — one encoder, four counters, one line

Implementation-facing companion to ticket [#28](https://github.com/laurentprudhon/the-st/issues/28) and
[ADR 0013](../../docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md). Decisions live in the ADR; this
file is the shape the code takes, so #10 and the later device tickets have nothing left to interpret.
Engine rules assumed: ADR 0001 (one time domain; revised here for the third crystal), ADR 0003 (a chip
owns its clock), ADR 0004 (wires are append-only logs), ADR 0006 (subscriptions), ADR 0007 (no priority
table), ADR 0008 (two write shapes, anchors not samples, a wake only where a chip meets another chip),
ADR 0009 (the CPU's sampling side), ADR 0011 (the System Control Unit owns the slot).

Rates are `design/crossings.md`'s. The register map, the source numbering and the encoder's bit semantics
are read from `hatari/src/mfp.c`, `neost/src/io/Mfp.cpp` and `steemsse-V4.2.0_R10/steem/mfp.cpp`, and
from `design/board-inventory.md` §3.8 for the pins.

> ### Correction — 2026-11-11 (ticket #31, owner's ruling)
>
> The virtual chip this file calls *Memory* is the **System Control Unit**, and the DRAM and the TOS
> ROMs are no longer members with pins: they are plain data structures (`Ram`, `Rom`) inside it —
> stores with no timeline, no record, no subscription and no wake. Every statement below about the
> counter, the owner equation, the clients, the beam, the buffer or the leaf stands unchanged; only
> the name and the store boundary moved. Owner's words: *"GSTMCU is too cryptic when you want to
> understand the machine, what about keeping only three letters of the name : SystemControlUnit ?"*
> See [ADR 0014](../docs/adr/0014-the-stores-are-data-structures.md) and `design/system-control-unit.md`.

> ### Correction — 2026-11-11 (owner's ruling, same session)
>
> This chip is the **Timers and events chip** (`TimersAndEvents`). It was *Timers and interrupts* in the
> partition and *Timers* in every operational artefact — a half-renamed vocabulary, which is what made
> the name worth settling. Owner's words: *"maybe we could name it : TimersAndEvents ?"*, on the rule
> that at this stage the chip **selects and names an event**, and presenting it to the CPU as a level is
> the System Control Unit's act. The block that does the selecting is the **event selector**; the file
> `design/timers.md` is now `design/timers-and-events.md`. No decision, rate, record or instant changed.

> ### Correction — 2026-12-16 (owner's rulings after `check-timers-interrupts`)
>
> **Timer D stays arithmetic** (§2, §3, §6, §8): the ruling is confirmed. It arms no date, sets no
> pending bit and `TDDR` reads back the programmed value while the USART is a stub. The CPU-facing
> suite asserts that and `note`s the oracle/datasheet difference (both oracles run Timer D live).
> **Reversed 2026-12-31 (#738): see the correction above — Timer D is live.**
>
> **The `VR` S-bit flip is no longer `modelled-not`** (§5, §6): clearing the S bit must clear
> `ISRA`/`ISRB` and re-evaluate `IRQ` (datasheet §4.3.4; both oracles). Ticket #369 implements it.
>
> ### Correction — 2026-12-31 (owner lifted the Timer D ruling; ticket #738 — gated 2026-12-31)
>
> **Timer D is a live counter whose expiry is a date only while source 4 is enabled (IERB bit 4).**
> The owner lifted the 2026-12-16 ruling, then ruled the gated shape the same day: pending is
> enable-gated (`SetPending` returns on a disabled channel and enabling later cannot resurrect a past
> expiry), `TDO` is dropped, and a `TDDR` read is arithmetic at the `DS` edge — so a disabled Timer D
> needs **no wake, no anchor and no pending bit**. `UpdateTimerD(instant, oldField, newField)` mirrors
> Timer C on `TCDCR` bits 2–0 with the 625/48 carry (`_dRemainder`); while disabled its rollovers are
> rolled forward arithmetically at the accesses that see them (`CatchUpTimerD`: a `TDDR` read, a
> `TCDCR`/`TDDR` write, an `IERB` write), closed form; enabling source 4 arms the next date from the
> current phase; `ExpireTimerD` (`TimerDExpiries++`, anchor `Channels.TimerD` 0x4A, `SetPending(4, Clock)`,
> reload from `TDDR`) is reached only while enabled. `TDDR` answers the live main counter at the `DS`
> edge; a stopped write loads the counter at once and a running write is armed until roll-over;
> `/RESET` clears the deadline, counter, latch and remainder. **The USART remains the stub** (§5):
> sources 9–12 still never set, and the `TDO` pin stays dropped. Timer D's view reads `dexp=none`
> while disabled. The CPU-facing witness is green: `check-timers-interrupts` **67 assertions, 0 Timer D
> notes** (the 2026-12-16 block below recorded 54; the tree read 59 at that date), including a row that
> grades the gating itself (no date, no anchor, no pending while disabled; the phase continues; enabling
> arms the next expiry).

> ### Correction — 2026-12-16 (tickets #362–#369 landed)
>
> The CPU-facing witness is green: `check-timers-interrupts` 59 assertions, 3 Timer D notes (this block
> was first written as 54; the tree read 59 at the correction's own date).
>
> - **Pending is gated on the enable bit** (§4): an event on a disabled channel is ignored and is not
>   latched; an IER write clears the pending bits whose new enable bit is zero (`IPR &= IER`), and
>   `IPRA`/`IPRB`/`ISRA`/`ISRB` reads are derived from the state words, not shadow bytes (#362).
> - **A timer data read captures the live main counter at the `DS` edge** (§3, §6): the remaining
>   counts come from the deadline and divider at the bus cycle's instant; event-count timers keep
>   their edge count and stopped timers the preserved count (#363).
> - **A control write is per timer and change-gated** (§6): an unchanged field is a no-op; a stop
>   captures the live main counter and drops the prescaler residual, and a restart without a data
>   write continues from it; `TACR`/`TBCR` store only the low nibble, `TCDCR` `0x77`, and the stopped
>   data load tests the decoded field (#364–#366).
> - **Pulse-width controls `0x09–0x0F` run as delay** with the low three bits as the prescaler; only
>   exact `0x08` is event count (#367, §10.7).
> - **Timer B's DE active edge is selected by AER bit 3** (§2): bit3=1 counts the start-of-line
>   edge, bit3=0 the end-of-line edge (#368).
> - **Writing `VR` with S=0 clears `ISRA`/`ISRB` and re-evaluates `IRQ`** (#369, §5).

## 1. What the chip is

**Members (inside Timers and events):** the four counters and their prescalers, the four control and four
data registers, **the event selector** (the sixteen event inputs — the hardware calls an input a *source*,
because that is what an acknowledge names — and the four bit-files over them: pending, enable, mask,
in-service, with the selected event and the acknowledge path), the vector register, `GPIP`/`AER`/`DDR`
with the eight port lines, and the **USART register file as a declared stub**.

**Not members, and not the chip's:** the `IPL0–IPL2` lanes and the arbitration between levels (**the System Control Unit's** —
it drives those three pins, `board-inventory.md` §4.3); the VBL and HBL autovectors (the System Control Unit's line and
frame counters); the address decode and `MFPCS` (the System Control Unit's); the RS-232 line drivers and the ACIA (out of
scope and Controllers').

**The MFP has no `IPL` pins.** `IPL0–IPL2` belongs to the GSTMCU and the MFP to level 6 only, for all
sixteen of its sources, over the one `IRQ` line (`U203.32`).

## 2. What arrives, and what Timers and events takes

| Arrives as | Wire | Rate | How Timers and events treats it |
|---|---|---|---|
| `DE`, second subscriber | `System Control Unit → Timers and events` (`TBI`, pin 20) | 200 counts/frame (of the wire's 400 records: 200 asserting + 200 releasing) | **event count** for Timer B: one count per active line, on the edge selected by AER bit 3 — asserting start-of-line when bit3=1, releasing end-of-line when bit3=0 (datasheet §6.1.3; #368) |
| sound frame end | `SINT` (`U400.105`) — 480 ns pulse — and the DMA sound channel's active line `XSINT` | per frame end | `XSINT` (`Wires.SoundActive`, high while playing) drives `GPIP7` XOR `MONOMON` and sets source 15's pending bit on its falling edge; **Timer A counts the `SINT` pulse 128 ticks later** (`TAI`, through the 74LS164) — **landed 2026-11-30, #137**, split out 2027-01-02, #758 |
| floppy / disk DMA completion | `FDINT`, `DINT` (one shared line) | per completion | drives `GPIP5` (source 7) — **landed 2026-12-01, #140**: the WD1772's `INTRQ` through the GSTMCU's NOR, after the two devices behind the line learned to retire what a poll waits for (§7) |
| blitter completion | `BINT` | per blit | sets source 3's pending bit; nothing else |
| keyboard ACIA event | `N6850` → `GPI4` | per key or mouse event | sets source 6's pending bit |
| register writes and reads | `MFPCS` | per access | writes are one subscription each; reads answer the cycle |

**An input with a driver is an arm of this chip's wake, never a cursor it advances itself.** `DE` is
armed (`Run`: `WaitFor(min(bExpiry, min(cExpiry, dExpiry)), MFPCS, select, DE, deSeq)` — **corrected
2026-11-30, #136**: §2 printed `min(cExpiry, dExpiry)` while `_bExpiry` was computed and never awaited),
because a cursor only moves
when the chip is awake: a quiet chip then falls arbitrarily far behind a log that keeps being written,
and the scan restarts at the window's oldest record instead of answering "nothing" — a silent loss no
digest can see. #43's assertion 8 found it on `DE` (`a cursor at seq 380464 is below the window`) and
#50 removed the need for the 4 096-record window it had been given. `SINT` is an arm since #137 — the wire carries no records
in the boot (nothing drives `SREQ`, so no frame end happens) but a `Sink` step and the System Control Unit's
own sound channel drive it, and the port's pin 7 is where it lands. **Named 2026-12-01 (#135):** the driver
exists now — `AtSoundBoundary` fires the pair on `Wires.SoundFrameEnd`, 15 ticks apart — and the boot is still
quiet because the requester (U401's four-word FIFO) is the missing half. `FDINT` is an arm since #140 (the floppy's `INTRQ` on `GPIP5`, with the ACSI port's `_IRQ` as the line's
other driver and no device on it); `BINT` is still read by cursor because the Blitter is absent (§10) and
becomes the same arm when it lands. `GPI4` is not a cursor at all — it is a `GPIP` level that a register read answers.

> **Landed — 2026-11-30 (ticket #137), and completed 2026-12-01 (#140).** The wait is
> `WaitFor(min(aedge, aexp, bexp, cexp, dexp), MFPCS, DE, SINT, FDINT)` — **four event inputs**, so the
> engine's awaiter grew from one wire and a date (`Chip.cs`, `WaitForAwaiter`, `Engine.WaitForEither`) to
> three further ones. `FDINT` was passed as the absent channel (id 0) for one day: **#140 wires it**, and
> the two device answers that had to land first are its own (the FDC's refusal is *not* one of them —
> measured, see §7's correction).
>
> **And the wait carries a date of its own**: the delayed `TAI` transition (§3) is an instant this chip
> armed from a record, so it is in the deadline minimum and not a lazy check at the next wake. The
> 74LS164 is modelled as its eight stages, not as one constant with a single pending transition: a
> three-tick pulse (`SINT` asserted and released) must reach `TAI` as a three-tick pulse, and a
> one-slot model loses the assertion and counts the release instead (measured by #137's
> `check-timer-a`: the count landed one transition late).

**Timers and events declares one `nextDeadline`** (ADR 0008 §5): the minimum over the counters that can
assert a pending bit — **A, B and C**, and **D only while source 4 is enabled** (IERB bit 4) — and over
the delayed `TAI` transition (`aedge`, #137). A disabled Timer D's rollovers are arithmetic at the
access (`CatchUpTimerD`), never a date (#738). The assertion is unchanged: *if `nextDeadline` is
set, a queued `Resume` for Timers and events exists at or before it.*

**Timers and events drives exactly one wire that starts work elsewhere**: `IRQ`, one record per assertion and one per
release. Everything else it does is either an answer inside an open exchange (`IACK`, the vector byte, the
register read) or invisible.

## 3. The four counters

```
MFP clock    = 2.4576 MHz  (Y200, X1/X2 pins 17/18 — a third crystal, not CLK4)
1 MFP clock  = 625/48 master ticks   (32 000 000 / 2 457 600 = 625/48, exact)
1 master tick= 48/625 MFP clocks
```

- **The clock is a third domain, and the ratio is exact.** A counter keeps its position in **subticks**
  (1/48 of a master tick); an expiry is `t + N × 625/48` ticks, the remainder is carried to the next
  period, and the instant handed to the scheduler is that value **rounded up** to a whole tick — an
  expiry may never precede the count it needs. No floating point, no fractional instant in the queue.
- **The 200 Hz tick is the proof, not an assumption.** 200 Hz = 12 288 MFP clocks = **160 000 master
  ticks = exactly four per frame**. Whatever (prescaler, data) pair TOS writes, if the pair multiplies to
  12 288 the OS's `_frclock` advances four times a frame by arithmetic alone — G6's second reading.
- **The prescaler field** (`TACR`/`TBCR` bits 0–2; in `TCDCR`, Timer C is bits 6–4 and Timer D is bits 2–0 — §4's source table has channel 4 = Timer D; corrected 2026-12-31, #738):

  | field | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
  |---|---|---|---|---|---|---|---|---|
  | divider | **stopped** | ÷4 | ÷10 | ÷16 | ÷50 | ÷64 | ÷100 | ÷200 |

- **Two modes are modelled.** *Interval* (fields 1–7, and pulse-width fields 9–15 folded to their low
  three bits by the oracles' declared delay approximation, #367): the counter counts
  `data × divider` MFP clocks (data 0 means 256) and expires. *Event count* (exactly `TACR = 0x08`):
  the counter decrements once per selected input edge and expires at 1, reloading from the data register.
- **The two output shapes are not modelled.** `TAO`/`TBO`/`TCO`/`TDO` reach nothing on this board; a
  square-wave or one-pulse timeline would be a pin nobody reads.
- **Timer C** is the only clock-driven counter the skeleton uses: 200 Hz, 12 288 MFP clocks, 160 000 ticks.
- **Timer B** is an event counter, never a period: a prescaler-driven B would disagree with the beam on
  every line that is not exactly 2 048 ticks. Its expiries are the only Timer B instants; its *counts* are
  the `DE` records, which already exist (`crossings.md` §2).

  > **Correction — 2026-11-30 (ticket #136).** The sentence above is true of *this board's use*, not of the
  > part, and the model must not take it as a licence to compute a period and discard it: `TBCR`'s mode
  > table is the datasheet's (`0000` stops, `0001`–`0111` are the seven prescalers, `1000` is event
  > count), and `TADR…TDDR` writes already branch on bit 3. A program that writes `TBCR = 0x01` clocks
  > Timer B from the prescaler, and until this ticket the model armed `_bExpiry` for exactly that case and
  > never awaited it — `Run()` waited on `min(C, D)`, so the counter never expired while §2 and §8 both
  > promised a deadline that was "the minimum over A, B and C". **Landed: B is armed.** `Run()` waits on
  > `min(B, C, D)`, `ExpireTimerB` mirrors `ExpireTimerC` (anchor on slot 3, pending source 8, re-arm from
  > the data register), the 625/48 carry is its own `_bRemainder` (the B path declared a local and dropped
  > it), and the event-count branch clears `_bExpiry` so a stale interval date cannot fire once at an
  > instant nobody programmed. **Measured, both ways:** the scripted leg shows `dl=none → 513069` at the
  > `TBCR = 0x01` write and a `timerB` expiry there (`pend c000 → c100`), and the boot's own chain did not
  > move by one wake — TOS leaves `TBCR` counting `DE`, so `bexp=none` throughout, which is the reading
  > the witness's `bexp` field was added for.
- **Timer A** is an event counter on `SINT`, at `TAADR` events.

  > **Landed — 2026-11-30 (ticket #137).** Timer A exists: `_aCounter`, `_aExpiry`, `_aRemainder`,
  > `_aLatch` and the shift register's `_tai` queue, `CountTimerA` on the delayed edge and `ExpireTimerA`
  > for interval mode, slot 2, source 13 (`IPRA` bit 5), reload from `TADR` at the roll-over. `TADR`'s
  > read answers Timer A's own `DS` latch — the lie #136 left standing (`case 0x1F: return
  > (byte)_cCounter;`) is gone. The edge is `SINT`'s level 128 ticks later (`U900` pin 13, `Q7`; §10.1),
  > and the active transition is the one whose level equals `AER` bit 4 — the datasheet's "as defined by
  > the associated Interrupt Channel's edge bit", `I4` being `TAI`'s channel. **The documented cross-talk
  > is built**: the same transition sets channel 6 ("the interrupt channel associated with the input (I3
  > for TBI or I4 for TAI) is allowed to function normally") — one place, `ApplyTaiTransition`, both
  > effects. Steem models it too (`TimerATick`: `GetInterrupt(MFP_INT_ACIA)` after every tick, the
  > datasheet sentence quoted there); Hatari does not.
  >
  > **What the model does not do, and states:** the input rate bound ("the input must remain in each
  > state for four periods of the timer clock", ~52 master ticks) is not a filter here — nothing on this
  > board comes within three orders of magnitude of it (one `SINT` a frame, 160 000 ticks), and a filter
  > would be a model choice with no witness. A second transition inside the 4 µs window is *kept*, not
  > collapsed: eight stages, eight transitions in flight, a ninth lost — the part's own depth.
- **Timer D** is a live interval timer on `TCDCR` bits 2–0, the same law as Timer C, with the expiry
  **gated on source 4's enable** (IERB bit 4): a changed field arms `data × divider`, an enabled expiry
  sets pending source 4 (`IPRB` bit 4, vector `$44`), anchors and reloads from `TDDR` (data 0 = 256)
  with the 625/48 carry kept; while disabled the rollovers are arithmetic at the accesses that see
  them (no date, anchor or pending — `SetPending`'s enable gate); `TDDR` reads the live main counter at
  the `DS` edge; a stop captures the counter and drops the remainder; a running data write is armed
  until roll-over; enabling arms the next expiry from the current phase. The USART it clocks remains
  the stub (§5), and the `TDO` pin stays dropped (#738).

## 4. The event selector — one rule, no table

**What enters:** sixteen events — eight port lines (`GPIP` bits 0–7, live on 3, 4, 5 and 7; the others
tied inactive-high), four counter expiries (A, B, C, D) and four USART conditions (a stub, so they never
arrive). The hardware calls each input a *source*; the thing that arrives on it is an **event**
(`GLOSSARY.md`). Nothing at this stage knows about priority *levels* — those belong to the System
Control Unit, and this chip never computes one.

**Selected source / selected event** = the highest-numbered source that is (a) pending, (b) enabled in
`IER`, (c) enabled in `IMR`, and with (d) **no source numbered *n* or above in service**. `IRQ` asserts
exactly while such a source exists.

> **Correction — 2026-11-13 (ticket #34).** (c) read *unmasked* until the boot proved the polarity
> wrong. `IMR` is a **second enable**, not a mask, whatever its name says: EmuTOS's
> `enable_mfp_interrupt()` sets *both* the `IER` and the `IMR` bit for a source, and Hatari's
> `MFP_UpdateIRQ()` tests `(IPRA & IMRA) | (IPRB & IMRB)` before asking which source is selected. With
> the bit required clear, every interrupt the ROM enables is invisible: Timer C expired four times a
> frame while `IRQ` never asserted, `hz_200` never moved, and every BIOS wait loop that spins on it
> (the ACSI probe's `while (hz_200 < next_acsi_time)`) hung for ever. Two independent witnesses, one
> rule: **pending ∧ IER ∧ IMR**.

- The number *is* the priority: source *n* is `IPRA` bit *n−8* for *n* ≥ 8, else `IPRB` bit *n*. So
  "highest number" is a bit position, never a ranked list, and no sixteen-entry table is written down.
- **(d) is "at or above", not "above".** A source already in service must not be re-selected, or a second
  edge during its handler would loop. Hatari masks the candidate's own bit (`ISRA & 0xe0` for Timer A) and
  NeoST tests `highestInService() < n`; Steem SSE tests only strictly-higher sources and diverges — we take
  the Hatari/NeoST reading.
- **No chronological tie-break.** Hatari and NeoST serve the *oldest* pending request first inside one
  instruction; that is an artefact of instruction-granularity emulation. Our key is `(instant, seq)`
  (ADR 0007) and the source number decides at the same instant.

| Source | Register bit | Atari line | Producer in v1 |
|---|---|---|---|
| 15 | `IPRA` 7 | `XSINT` (STE sound-DMA active XOR mono detect) | System Control Unit/Sound |
| 14 | `IPRA` 6 | RS-232 ring indicator | **tied inactive-high** |
| 13 | `IPRA` 5 | Timer A | its own counter |
| 12 | `IPRA` 4 | USART receive buffer full | **stub, never sets** |
| 11 | `IPRA` 3 | USART receive error | **stub, never sets** |
| 10 | `IPRA` 2 | USART transmit buffer empty | **stub, never sets** |
| 9 | `IPRA` 1 | USART transmit error | **stub, never sets** |
| 8 | `IPRA` 0 | Timer B | its own counter |
| 7 | `IPRB` 7 | `FDINT` + `DINT`, one shared line | Disk |
| 6 | `IPRB` 6 | keyboard/MIDI ACIA | Controllers (keyboard) |
| 5 | `IPRB` 5 | Timer C | its own counter |
| 4 | `IPRB` 4 | Timer D | its own counter |
| 3 | `IPRB` 3 | `BINT`, blitter done | Blitter |
| 2 | `IPRB` 2 | RS-232 CTS | **tied inactive-high** |
| 1 | `IPRB` 1 | RS-232 DCD | **tied inactive-high** |
| 0 | `IPRB` 0 | Centronics busy | **tied inactive-high** |

## 5. The vector path

- **`VR`** (`$FFFA17`): the high nibble is the vector base, bit 3 is the end-of-interrupt mode, bits 0–2
  are unused. The vector byte is `(VR & 0xF0) + n`, where *n* is the source selected **at the acknowledge
  instant** (Q5 — the encoder re-runs there, so the byte names exactly the handler the CPU will run).
- **`IACK`** (`U203.45`) is class 2 in the catalogue: it answers the cycle `IPL` opened. On the
  acknowledge, at that instant, Timers and events appends three records — the vector byte (data), the pending clear
  (anchor), and the in-service write (anchor) — then re-evaluates `IRQ`, so a still-pending source
  re-asserts inside the same instant.
- **State moves at the IACK cycle, never at `RTE`.** Pending clears when the vector is passed; in-service
  is *set* only when `VR` bit 3 = 1 (software EOI, the handler writes 0 to `ISR` at its end) and stays
  clear in automatic mode. Clearing `VR`'s S bit (a write with bit 3 = 0) clears every in-service bit
  and re-evaluates `IRQ` at the write's instant, so a pending lower source asserts (datasheet §4.3.4;
  #369).
- **A stale acknowledge is a bus error.** If nothing is selected at the acknowledge instant, Timers and events answers
  nothing; the System Control Unit times the 6800-style cycle out and drives `BERR`; the CPU takes the **spurious vector
  24 ($60)**. Steem and NeoST model this; Hatari leaves it a TODO. A debug assertion on this chip's side
  reports such an acknowledge as a conflict — it must never be a normal path.
- **`/RESET` drops the `IRQ` line with the registers.** The pin clears `IPRA`/`IPRB`/`ISRA`/`ISRB`/
  `IERA`/`IERB`/`IMRA`/`IMRB` and re-evaluates `IRQ` (Hatari `MFP_Reset` sets `IRQ = 0`, `IRQ_CPU = 0`),
  so the System Control Unit's MFPINT level falls at the asserting edge and no stale level 6 outlives
  the reset (#440).
- **The `IPL` record is the System Control Unit's**, one three-lane record per level change, resolved by
  `max(MFP 6, VBL 4, HBL 2)`. Timers and events never computes a level and the System Control Unit never learns a source.

## 6. The register file

| Register | Write semantics |
|---|---|
| `GPIP` `$FA01` | outputs write the latch; inputs read the driven level — see §7 for what the model does today, and what it does not |
| `AER` `$FA03` | stores; a change is re-evaluated as an edge (see §7) |
| `DDR` `$FA05` | stores; a change is re-evaluated as an edge; `0x00` = all inputs at reset |
| `IERA/B` `$FA07/.09` | stores, **and clears the pending bits it disables** (`IPR &= IER`) |
| `IPRA/B` `$FA0B/.0D` | **`value = old & written`** — write 0 clears a pending bit, write 1 leaves it |
| `ISRA/B` `$FA0F/.11` | same rule: write 0 clears an in-service bit, write 1 leaves it |
| `IMRA/B` `$FA13/.15` | stores |
| `VR` `$FA17` | stores; clearing the S bit clears every in-service bit and re-evaluates IRQ (datasheet §4.3.4; ticket #369 — no longer `modelled-not`) |
| `TACR/TBCR/TCDCR` `$FA19/.1B/.1D` | low nibble (`TACR/TBCR`) / `0x77` (`TCDCR`) stored (#366); each timer's field is compared with its own previous value — an unchanged write is a no-op and a changed field restarts only that timer (#365); a stop captures the live main counter, a restart without a data write continues from it (#364) |
| `TADR…TDDR` `$FA1F/.21/.23/.25` | one byte at the odd address; 8-bit counter, data 0 = 256; **a write while the timer runs takes effect at the next expiry**, not immediately; a read answers the live main counter captured at the `DS` edge (#363); a stopped write loads the counter at once |
| `SCR/UCR/RSR/TSR/UDR` `$FA27–.2F` | the USART stub (§7) |

Every one of these is logged as an anchor on every write (ADR 0008 §6): a register that changes only on a
software write is logged on every write, value and register.

> **Landed — 2026-11-30 (ticket #136).** Two of the rows above are now what the datasheet says rather
> than what the model did. **`TADR…TDDR` is armed, not applied:** a write while the timer runs stores the
> register and nothing else, and the roll-over reloads the counter from the register *there* — Timer C's
> `ExpireTimerC`, Timer B's `CountDe` — so the period that follows the write is the new value's and the
> one running is untouched ("is not loaded into the timer until the timer counts through 01
> (hexadecimal)"). A write to `TACR`/`TBCR`/`TCDCR` still restarts at once, because the prescaler "takes
> effect immediately" and the first timeout is the datasheet's indeterminate one — the model takes the
> clean restart, as §3 chooses. **A counter read is a `DS` latch, not a live sample:** "the value of the
> counter which was captured on the last low-to-high transition of the `DS` pin", so one `Register()`
> call — which *is* that cycle, the System Control Unit performing the access inside the CPU's exchange —
> captures the counters and a read answers the capture; the witness's grid sampler asks the same
> question and moves nothing. What the latch cannot show is a decrement between two bus cycles: the
> counters' inner steps are §9's "never", and the model's countdown is arithmetic between two dates.
> The rows are `check-mfp-corners`' armed-write and latch scenarios.

> **Correction — 2026-12-16 (#363).** The paragraph above was written when a read answered the
> never-decremented reload field. The `DS` capture now computes the **live main counter** at the
> bus cycle's own instant from the deadline and divider (datasheet §6.2.1's "value of their
> respective main counter … captured on the last low-to-high transition of the data strobe";
> Hatari `MFP_ReadTimer_AB/CD` with `MFP_CYCLE_TO_REG`, Steem `CalcTimerCounter`), rounding within
> one count of the 625/48 rational. Event-count timers change only on edges, a stopped timer reads
> the preserved main counter, and Timer D was the ruled static read until #738 lifted the ruling (it
> now reads live by the same law). The latch is still taken once
> per `Register()` call and the grid sampler still answers the last capture without moving it.
> `check-mfp-corners`' `TheLatch` was rewritten in the same commit: its two reads one `Step` apart
> differ by the counts that elapsed, and the armed data value 8 is not visible until roll-over.

`A0` is not decoded by the MFP — five register-select lines (`RS1–RS5`, pins 2–6) carry `A1–A5`
(`derived`) — so all thirty-two registers sit at odd addresses, and `DS` (pin 47) is tied to the **lower**
data strobe (`XLDS`), which is why the vector byte "must be located in the low byte of the data word".

> **Decided — 2026-11-30 (ticket #137, #130's row 5).** The even byte of `$FFFA00–$FFFA3F` is **not the
> MFP's and answers nothing**: an access whose address is even faults in `SystemControlUnit.AccessIo`,
> before the register file is reached (`Register()` is handed `address & 0x3F` and cannot tell the lanes
> apart, so the decode is the only place the decision can live). Hatari agrees by omission — `ioMemTabST.c`
> lists `$fffa01`…`$fffa3f` only, and its unassigned bytes take `IoMem_BusErrorEvenRead`. The row is
> `check-gpip-port`'s even-lane scenario. **The `$FFFA30` mirror is the model's own choice**, stated as one:
> the board does not decode it (the second MFP a TT carries sits at `$FFFA80`), and it is kept because
> nothing in the corpus reaches it and removing it would change no golden — it is an *alias* of
> `$FFFA00–$FFFA0F`, not a copy, so the port's read answers there too.
>
> **Correction — 2026-12-14 (#340).** The sentence above was about the even **byte** access; as written
> ("an access whose address is even faults") it also swept up a **word** cycle at the even base, and
> `check-gpip-port`'s row tested a word read while calling it a byte read — so the suite stayed green
> while a word access faulted. A word cycle asserts both strobes, LDS reaches the MFP (`DS` is tied to
> the lower strobe), and the select `A1–A5` names the odd register beside the even address; the low byte
> is the register and the high byte floats (`$FF`). Both oracles agree (Hatari's `IoMem_wget` calls the
> odd byte's handler; Steem `ior.cpp:855` checks `lds`), and `check-io-widths` now grades the byte and
> word accesses separately. The oracle references are `hatari/src/ioMemTabST.c:117` /
> `ioMemTabSTE.c:213` (`$fffa01` is `SIZE_BYTE` while `IoMem_wget` calls the odd handler) and Steem
> `ior.cpp:855` (`if(ad_byte<0x40 && lds)`). The two layers stay separate: `Timers.Register()` receives
> `address & 0x3F`, a register index, and cannot see the width or lane; the bus decode is the only layer
> that can, and the mapping is design/system-control-unit.md §18. **Wrong-width test trap:** the old
> `check-gpip-port` row called a default word read a byte read — a bus-level row must pass `Byte: true`
> for an even-address byte access.

## 7. `GPIP`, `AER`, and the USART stub

**The edge rule, one sentence:** a level change on a line configured as input (`DDR` bit = 0) sets that
line's pending bit **when the new level equals its `AER` bit** — i.e. when `GPIP ⊕ AER` falls to 0. That is
why a write to `AER` or `DDR` is itself re-evaluated as a possible edge.

> **Landed — 2026-11-30 (ticket #136).** The model now compares with the *previous* XOR instead of testing
> the level, which is what "falls to 0" says and what the datasheet's gate is: "an exclusive-OR gate whose
> inputs are the edge bit and the input buffer". A write that changes nothing therefore fires nothing —
> the falsifier this row used to fail: with `GPIP` = 0 and `AER` = 0, re-writing `AER` = 0 re-armed all
> eight channels, because equality held. Two consequences the model now gets from the same comparison:
> lowering the edge bits over low pins is an interrupt-producing transition on every channel it moves
> ("changing the edge bit while interrupts are enabled may cause an interrupt on the corresponding
> channel"), and raising them is not. **One model choice, because the datasheet is silent:** a pin that
> *becomes* an input on a `DDR` write has no previous XOR to fall from, so the model takes its state at
> that write as its previous state and a `DDR` write cannot fire (carrying the XOR from while the pin was
> an output fires seven of the eight on the tied lines' idle image, `$FB`). The rows are
> `check-mfp-corners`' falling-edge, `DDR` and edge-bit scenarios.

| `GPIP` bit | Source | Line | v1 |
|---|---|---|---|
| 3 | 3 | blitter done `BINT` | live (Blitter, #30) |
| 4 | 6 | keyboard ACIA `N6850` | live (Controllers, #21) |
| 5 | 7 | `FDINT` + `DINT` | live (Disk, #29) |
| 7 | 15 | `XSINT`, DMA sound active (XOR `MONOMON`); `TAI` takes the `SINT` pulse | live (Sound/System Control Unit), and `TAI` |
| 0, 1, 2, 6 | 0, 1, 2, 14 | printer busy, DCD, CTS, RI | **inputs tied inactive-high** — they read 1, never set a bit, and their sources are never selected |

A `GPIP` read is a **sample**, never a wake: the pin level at the reader's instant, no record, no
subscription. Its changes are anchored (§8).

> **Landed — 2026-12-01 (ticket #140), and the two halves in the order the measurement forced.** **The
> lines are real**: `_r[0x01]` the data register's latch, `_inputs` the input buffers a driver moves
> (`DrivePin`, the one entry the wires and the tests share), `DDR` deciding which bit answers from which,
> and the edge detector comparing the multiplexer's output. A driven edge fires its channel, a driver
> loses to an output, and **a write to the data register moves no input** — the datasheet's sentence this
> model could not keep while one byte was both.
>
> **What had to land first, and what it cost.** With the multiplexer alone (#137's tree) the boot never
> reached the desktop in 1 600 frames: `timeout_gpip` (`bios/mfp.c`) polls `GPIP` bit 5 for the FDC's
> `INTRQ`, and the two devices behind that line could not retire what an honest probe waits for. #140
> found the actual causes by measurement, and they were not the floppy controller:
> **the ACSI probe's CDB bytes were reaching the WD1772** (mode bit 3, `HDCS`, was ignored — `$FF8606`
> bit 3 now selects the port at `J301`, whose undriven byte is `$FF` and which raises no interrupt), so
> the probe executed `$80`/`$A0`/`$C0` as floppy commands on an empty drive and left the controller BUSY
> (11 command writes dropped in the boot). **The ticket's own A1 — "make the FDC complete on an empty
> drive" — was built, measured and reverted**: refusing the search with Record Not Found at four nominal
> revolutions (800 ms) makes TOS retry the read six times where it abandons a timed-out one, and the
> desktop moved from frame 1 123 to **1 395**, with 4.8-second stalls in `timeout_gpip` that the honest
> machine does not have. The empty drive keeps its hang (TEAC §12.2(1), Hatari's `fdc.c`, the 2026-11-28
> ruling); what changed is that nothing else answers in its place.
>
> **The price is the boot's own time**, and it is the owner's to bless: the fabricated `GPIP` read had
> been handing TOS an instant "the device answered", and an honest machine waits out its probes — see
> `design/chips-silicon.md` §4.3's pair row for the frame and the shas.
>
> **Landed — 2026-11-30 (ticket #136).** The model now implements this table, and the channel numbers
> are the datasheet's, not the bit numbers: `GPIP` bit *n* is source *n* only for *n* ≤ 3, then
> `GPIP4`→6, `GPIP5`→7, `GPIP6`→14, `GPIP7`→15 — because the four USART channels take 9–12 and the
> timer channels 4, 5, 8 and 13 (`research/standard-parts-implementation.md` §3.1, "the single most
> useful table in this study"). Until this commit the model set source *n* for all eight bits, so the
> keyboard's interrupt landed on Timer D's channel and the disk's on Timer C's. The board lines behind
> the four remapped bits: `GPIP4` the two ACIAs' `IRQ` tied together, `GPIP5` `FDINT`+`HDINT` on one
> line, `GPIP6` RS-232 `RI`, `GPIP7` `SINT` XOR `MONOMON` through a real 74LS86 (`U209D`).
>
> **2026-12-06 (#180): `MONOMON` is an input now, not a constant.** The model drove `GPIP7` with
> `SINT`'s level alone and its comment said "mono is fixed high" — the XOR was the identity, which is
> the colour tube. The level is the machine's start-up input (`Monitor`, ADR 0016's seam: the host
> chooses the tube before the chips launch, nothing writes it afterwards), and the gate is the
> board's: a colour monitor leaves the pin following the line, the SM124 inverts it. That inversion
> is the only way software sees which tube is plugged in — Hatari's `MFP_Main_Compute_GPIP7` and
> Steem's `mfp_gpip_set_bit(MFP_GPIP_MONO_BIT, COLOUR_MONITOR ^ dma_sound_control)` are the same
> gate, and Steem's `TOS ≥ 1.06` condition on it is a workaround for older TOS behaviour rather than
> the chip's rule, so this model has no such condition. `check-gpip-port` has the row.
> `check-gpip-channels` asserts one row per bit, its expectation written from the datasheet's table and
> not read out of `GpipChannel()`.
>
> **Corrected — 2026-12-08 (#180, the mono boot).** Two of the sentences above are wrong in a way only a
> boot could show. **The colour tube is the pin *high*, not the identity at rest**: `MONOMON` is pin 15 of
> the monitor socket and a mono monitor grounds it, so a colour machine holds `GPIP7` high and the SM124
> holds it low; Hatari's `MFP_Main_Compute_GPIP7` says it outright — "Color monitor : set bit 7 /
> Monochrome monitor : clear bit 7" — before its `XSINT` XOR. The first build inverted only the driven
> level (`SINT`), left the *rest* image at `$FB` on both machines, and an idle mono boot therefore answered
> "colour": EmuTOS's VBL handler read `GPIP7`, found a colour pin under a colour mode, and the run was
> byte-identical to the colour boot's. The rest level is the tube's now (`$FB` colour, `$7B` mono) and the
> driven level is `MONOMON XOR XSINT`, so the SM124 is the colour machine's inverse at every level.
> `check-gpip-port`'s two mono rows assert that — the pre-fix expectation (`idle $FB`, `frame end $7B`) is
> what they used to assert, and the handoff that quoted it quoted the model's inversion as the machine's.
> The colour boot's pair is unmoved by the correction: nothing drives `SINT` in an idle boot, so only the
> rest level matters and the colour one is unchanged.
>
> **Corrected — 2027-01-02 (#758).** The XOR input is the DMA sound channel's *active* line (`XSINT`,
> high while the channel plays, low at a frame end and while idle or stopped — Hatari
> `DmaSnd_Update_XSINT_Line`, Steem's `dma_sound_control`), not the 480 ns `SINT` frame-end pulse.
> The model had driven `GPIP7` from that pulse, so with `SCNTL` bit 0 set the pin no longer inverted
> while playing; TOS 1.62's VBL monitor check reads `SCNTL` bit 0 and inverts its `GPIP7` sample, saw
> the colour tube as monochrome, switched to high resolution and called the reset vector — the
> Atari Legend `AUTO/DMINTR.PRG` cracktro appeared to loop because the machine rebooted under it.
> `SINT` still reaches `TAI` through the 74LS164; `XSINT` is its own wire (`Wires.SoundActive`).

**The USART is a declared stub**, because RS-232 is out of scope on the map:

| Register | The stub returns / does |
|---|---|
| `TSR` `$FA2D` | reads with the transmitter-empty flag set (`0x80`), so a poll loop exits on its first pass |
| `RSR` `$FA2B` | reads `0` — no received byte, no overrun, no framing error |
| `UDR` `$FA2F` | reads `0`; a write is accepted and discarded |
| `UCR` `$FA29`, `SCR` `$FA27` | store what is written, change nothing |

- **No USART source ever sets a pending bit** (9, 10, 11, 12): a source with no producer is never selected
  (Timer D, which used to be cited here as the same rule, is live since #738).
- **Declared stub, not an exclusion.** The reversal is additive: a serial ticket re-enables sources 9–12
  and gives `UDR` a producer.
- **A debug assertion reports any `IERA`/`IERB` write that enables a stubbed source**, so a program that
  programs the USART is reported rather than silently ignored.

## 8. Records, anchors, deadlines

**Anchors** (internal register log, one driver, stamped with the chip's clock):

| Log | Anchor at |
|---|---|
| the whole register file | **every software write** — register, value |
| each counter | **every expiry** — C 200/frame, B one per `TBDR` events or one per period in interval mode, A one per sound frame end at `TAADR`, D every expiry while it runs **and source 4 is enabled** (#738) |
| `GPIP` | **every external level change** — the instant a pending bit moves with no write to blame (slot 4, value `(levels << 8) | bit`; #137) |

Every other instant is arithmetic: a counter's value between two expiries, the selected source (a pure
function of the bits), the `IRQ` level, and the vector byte (recorded once, at the `IACK`). `DE` counts
into Timer B are **not** anchored — they are the `DE` wire's own records.

**`nextDeadline` is the minimum over A, B and C, and over D while source 4 is enabled** (§2), with the
delayed `TAI` edge. #63 took D off the list on the rule that "a counter whose expiry changes nothing
another chip can observe is arithmetic"; #738 restored it **gated on the enable bit**: when source 4 is
enabled an expiry is observable (pending/`IRQ`), when it is disabled the counter is arithmetic at the
access and its rollovers are inner steps — the observability rule keeps its content and the boot pays
nothing.

**Rate test (G5):** Timer B 200 counts a frame, of which one expiry per `TBDR` events; Timer C 200
expiries; Timer A one per sound frame end; register writes ~20 idle; `GPIP` changes per completion. Total
anchors sit in the same order as the System Control Unit's 313 line anchors and two orders below a per-tick log.

## 9. What crosses out, and what never does

**Out (exactly the catalogue's rows, no additions):** `IRQ` (one record per assertion, one per release);
`IACK` as the class-2 answer; the vector byte on `D0–D7`; and, as an input, nothing — `DE`, `SINT`,
`FDINT`/`DINT`, `BINT` and `N6850` arrive as records their drivers already append.

**Never (invisible by construction):** the counters' inner steps, the prescaler arithmetic, the selected
source, the pending/in-service bits between anchors, the encoder's scan, the `GPIP` level between changes,
the USART stub's state.

**The one thing Timers and events does not drive:** an `IPL` lane, a VBL, an HBL, or a refresh. All four exist; none of
them here. A second source would fire twice and the digest would not see it (two identical runs).

## 10. Open points

1. **The 74LS164's 4 µs — closed 2026-11-28.** Still `derived` (128 master ticks = 8 stages × 500 ns at
   `CLK2`), now with two witnesses that agree: the STE article's four-microsecond figure and Hatari's
   `dmaSnd.c` comment ("delayed by 8 shifts using a 74LS164 running at 2 MHz, which is equivalent to
   32 CPU cycles"). If it is wrong, only Timer A's pending instant moves — one constant
   (`research/standard-parts-implementation.md` §7).
2. **The 74LS164 story is doubled — resolved 2026-11-28** (`board-inventory.md` §6.16,
   `research/standard-parts-implementation.md` §7): **one part**, on the `SINT`→`TAI` delay, eight stages at
   2 MHz. The keyboard link needs no shift register. The model takes the delayed copy (Q3), which is the
   mature-board wiring.
3. **Which timer input `KHZ500` reaches — resolved 2026-11-28: neither.** `TAI` (19) is the delayed
   `SINT` and `TBI` (20) is `DE`, and the 500 kHz reference's clients are the two 6850 ACIAs' clock pins
   and the floppy timing (`research/standard-parts-implementation.md` §3.1, §5.3). v1 drives neither input
   from a 500 kHz source, which is correct.
4. **`SINT`'s driver is the System Control Unit in the catalogue, and the sound-DMA frame end is Sound's fact.** The split
   stays as catalogued (#26 keeps the sound side); if #26 re-homes the record, only the `Driver` cell moves.
5. **the chip's `nextDeadline` gained and lost a counter in one ticket:** §2's list is A, B, C and D
   while source 4 is enabled — #63 cut D off, #738 restored it gated on the enable bit (ADR 0008 §5's
   four counters, with D's expiry a date only while its pending bit can latch). That is a correction
   to that ADR, recorded there, not a silent change.
6. **The exact IACK latency is not modelled beyond the CPU's sampling window.** Hatari and NeoST hold `IRQ`
   invisible to the CPU for 4 cycles after it asserts; ADR 0009 already samples interrupts in the
   instruction's last bus cycle inside a 4-clock window, so the delay is subsumed rather than duplicated.
7. **The pulse-width modes (`1001`–`1111`) are `not modelled`.** `documented`, and nothing on this board
   uses them: `TAO`/`TBO`/`TCO` reach no net, `TDO` only feeds `TC`/`RC`, and no compiled title in the
   corpus programs a mode above `1000` (the field's own rule, `references/software-usage-evidence.md`).
   Hatari folds them into delay mode (`MFP_StartTimer_AB`: "pulse mode → delay mode", clearing bit 3);
   Steem says they are "very unlikely, not emulated". The ruling is the same as theirs and the reason is
   the board's, not theirs: a mode whose only output is a pin nobody reads is a timeline nobody can
   falsify.

   > **Landed — 2026-12-16 (#367).** Controls `0x09–0x0F` now follow the two oracles' *declared delay
   > approximation*: only exact `0x08` is event count, and `0x09–0x0F` run as delay with the low three
   > bits as the prescaler (Hatari `MFP_StartTimer_AB` clears bit 3 when `TimerControl > 8`; Steem
   > `SetTimerReg` masks with `MFP_TIMER_DELAY_MASK = 7`). The model previously read bit 3 alone as
   > event count — neither oracle's behaviour and a mode that consumed TAI/TBI edges. The datasheet's
   > true pulse-width measurement remains not modelled; this records the oracle consensus as the
   > approximation rather than a claim about the silicon.
8. **The prescaler's indeterminate first period is a model choice.** "The first time out pulse will occur
   at an indeterminate time no less than one nor more than 200 timer clock cycles": the model takes the
   clean restart (`t + data × divider`), which is the datasheet's own ceiling and what Hatari does. A
   carrier that depends on where the prescaler's phase was would be a second state with no witness.
9. **`BINT` (pin 3 / source 3) is `not modelled`, and the negative evidence is named**: the Blitter is
   absent from this machine (#30; the Blitter's range faults instead, `design/walking-skeleton.md` §1), so
   nothing drives the line. The port
   reads its tied level and its source never selects; the day the Blitter lands, `DrivePin(3, …)` is the
   whole change.
10. **The USART is a declared stub, and its contract is three sentences** (`research/standard-parts-
   implementation.md` §3.2): `UCR`'s `CLK` bit selects ÷1 or ÷16; a received word is transferred to the
   buffer only if the previous one was read; an overrun "occurs when a received word is due to be
   transferred to the receive buffer, but the receive buffer is full", and neither the buffer nor the
   status is overwritten. That is what a future USART inherits — `TSR` answering transmitter-empty
   (`0x80`) and `RSR` `0x00` is today's whole behaviour, and no source of 9–12 ever sets.

   > **Corrected — 2026-12-02 (#137's closure): the contract is inheritance, not behaviour.** The model has
   > no overrun path at all, because it has no receive path — `RSR` answers the constant `0x00` and `UDR`
   > discards what is written, so there is never a second word to arrive against a full buffer. The three
   > sentences say what a serial ticket inherits; nothing in this tree makes any of the three observable, and
   > `check-*` has no row for them because a stub has no receive path to falsify. What *is* asserted is the
   > stub's own shape (§7's table) and that no source of 9–12 ever sets.
