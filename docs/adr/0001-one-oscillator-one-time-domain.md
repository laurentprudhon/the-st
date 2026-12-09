# One oscillator, one time domain

The machine model has a single 32 MHz oscillator and derives every clock from it by a power of two,
including the 8 MHz sound clock that a real STE takes from a separate 8.010613 MHz crystal. Machine
time is the machine's only time domain, so the scheduler never converts between clock domains. The
accepted divergence is −0.133 % (−2.3 cents) on the audio and PSG paths and the same on floppy bit
windows, because no documented software measures any of it, and because a second oscillator would buy
a permanent second-rate mechanism for a difference below measurement.

**Status**: accepted (2026-10-29)

## Context

- A PAL STE has two crystals: the 32.084988 MHz master and a separate 8.010613 MHz oscillator,
  `ATARI_STE_EXT_OSC` / SCLK / OSC U303 in Hatari's clock table.
  **Correction — 2026-11-28 (book 3.1's plan, owner's ruling).** This bullet said "(CPU = 8.021247 MHz)",
  i.e. the master divided by four. The board's own reading puts the **68000 on `U303`'s 8.010613 MHz**
  (`design/board-inventory.md` §2.3, §4.1: `U303` → `U100.34`, `U400.CLK`, `U300.39`, `U401.53`), and the
  master on the video side; 32.084988 / 8.010613 = **4.00531** is the ratio this ADR is about, so nothing
  below changes. The rule that settled it: the newest silicon research wins, and anything older is suspect.
- SCLK is **not** the master divided by four: the ratio is 4.00531. Its clocked subsystems are the
  DMA audio divider, the WD1772 floppy controller, and the YM2149 via SCLK/4 = 2.002653 MHz — so the
  "sound clock" is the clock of the audio, floppy-speed and PSG cluster, not of the audio alone.
- The four DMA sample rates are integer divisors of SCLK: 50 066 = SCLK/160, 25 033 = SCLK/320,
  12 517 ≈ SCLK/640, 6 258 ≈ SCLK/1 280. None divides 32 MHz.
- Because the ratio is not exactly four, the two domains do not hold a fixed phase offset: their
  relative phase slides by one SCLK period every ~94 µs, which is shorter than a scanline. "Two
  oscillators" would therefore mean a continuously sweeping sub-tick phase, not a constant skew.
- Prior art, read from the vendored sources: Hatari keeps one integer cycle counter and declares SCLK
  in its clock table without ever reading it at runtime (audio is generated from the host rate off the
  CPU counter); Steem SSE keeps one cycle counter and emits samples at the real rate through an
  integer accumulator, at CPU-cycle granularity; NeoST keeps one timeline with per-device fractional
  remainders and knowingly carries the −0.13 % error on its FDC. None of the three models a second
  time domain in its scheduler.
- The owner's instruction while charting was "only one 32 MHz clock source". The hardware disagrees;
  this ADR records the instruction, the hardware fact it overrules, and the exact cost of that.

## Decision

- **Timebase**: idealised 32 000 000 ticks/s. One line = 2 048 ticks (64 µs); one frame = 640 000
  ticks (20.000 ms, 50.000 Hz). The master is treated as exactly 32 MHz, not as the real crystal.

> **Correction — 2026-12-06 (#173, the owner's ruling).** The frame is **the GSTMCU's period for the
> vertical-sync signal in the original silicon**: 313 lines of 512 clocks = 160 256 clocks = **641 024
> ticks = 20.032 ms, 49.92 Hz** — `research/gstmcu-silicon-implementation.md` §5.3, `derived` from the
> sheet's own ladder ("313 lines = 160,256 clocks = 20.03 ms ≈ 49.9 Hz"; 313 × 512 × 125 ns = 20.032 ms). The
> 640 000-tick / 20.000 ms frame above — and the integral sample counts this ADR took *"in exchange"* — is
> **withdrawn**: `Ticks.Frame` is 641 024, a frame is 313 lines exactly (no half-line, no rounding), and the
> four dividers are exact on the oscillator and on the frame **every five** (5 008 / 2 504 / 1 252 / 626),
> their per-frame counts being the hardware's own 1 001.6 / 500.8 / 250.4 / 125.2. G4's rows carry the
> G4's rows carry the arithmetic. Everything else here — one oscillator, one time domain, 2ⁿ clocks, integer ticks — stands.

> **Correction — 2026-12-08 (#184, on the owner's instruction of 2026-12-06).** The sound path takes the board's own
> rates; the rest of this ADR stands, and one accepted divergence changes sides.
>
> - **The four sample rates are `SCLK ÷ 160 / 320 / 640 / 1 280`** — 50 066 / 25 033 / 12 517 / 6 258 Hz — not the
>   idealised 8 MHz's round 50 000 / 25 000 / 12 500 / 6 250. None of them divides 32 000 000 or the 641 024-tick
>   frame: a period is the rational `32 000 000 × divisor ÷ 8 010 613`, 639.16 ticks at the top rate, and the counts
>   are 1 002.93 a frame and 5 014.64 over five.
> - **"Periodic instants have integer tick periods" survives, as it did for the MFP's crystal in the 2026-11-11
>   revision**: the divider carries the remainder exactly (`SampleRate.TicksFor(count, ref remainder)`, in
>   1/8 010 613 of a tick), so the instant it publishes is still an integer and no fractional period enters the
>   scheduler. The invariant was about the queue, and the queue is unchanged.
> - **The −0.133 % divergence changes sides rather than disappearing.** The model's second is 0.133 % long, so the
>   round rates were 0.133 % slow in wall time and exactly scaled with the frame; the board's rates on the same
>   second are the board's pitch, and 0.133 % fast against the machine's own frame. The sound path and the picture
>   are therefore no longer locked by construction. The change that would buy both is this ADR's rejected option,
>   the real 32.084988 MHz timebase; it stays rejected for the reason it was rejected, and #184 does not smuggle it in.
> - **The PSG does not move.** Its tap is `CLK2`, a sixteenth of the master, not `SCLK ÷ 4`, so its grain stays the
>   model's 2 MHz ÷ 8 = 250 000 Hz and the 0.265 % row of the 2026-11-28 correction stands. A "250 331 Hz grain"
>   (`SCLK ÷ 32`) is neither the hardware's PSG tick (2.005312 ÷ 8 = 250 664) nor the model's.
- **Every clock is 32 MHz ÷ 2ⁿ**: video 16 MHz, CPU/bus 8 MHz, sound DMA 8 MHz, PSG 2 MHz, floppy bit
  clock 8 MHz.
- **One oscillator, two clock domains, one time domain.** The clock domains are the main tree and the
  sound path; their frequency ratio is exactly 4 in this model (4.00531 on hardware). Machine time is
  the only timeline, so no instant is ever converted between domains.
- **The whole SCLK cluster derives**, not just audio: sound DMA, WD1772 bit rate and YM2149 all take
  their clock from the derived 8 MHz.
- **Periodic instants have integer tick periods**; no fractional period appears anywhere in the model.

## Divergences accepted

- Sound and PSG: 8.000000 / 2.000000 MHz against 8.010613 / 2.002653 → −0.133 %, i.e. −2.3 cents in
  pitch and −0.133 % in tempo.
- FDC: bit windows 0.133 % short when measured in CPU cycles (≈5 CPU cycles on a 500 µs gap).
- The timebase itself: 50.000 Hz against 50.053 Hz, CPU 8.000 against 8.021 MHz.

> **Correction — 2026-11-28 (book 3.1 and 3.4, on the corrected Context above).** Three figures in this list were
> computed from the retired assumption that the processor runs on the master divided by four.
> **(a)** The PSG is not on `SCLK ÷ 4` (2.002653 MHz) but on the controller's `CLK2` tap, a sixteenth of the master —
> **2.005312 MHz** (`research/standard-parts-implementation.md` §6.1, five witnesses). Its divergence is therefore
> **0.265 %**, 4.6 cents, not 0.133 %, and that is the figure the book prints.
> **(b)** The CPU's real clock is **8.010613 MHz**, not 8.021247.
> **(c)** With those two, the machine's own frame (313 lines of 512 clocks) is **20.005 ms, 49.99 Hz**, so the
> model's 50.000 Hz is 0.03 % fast rather than 0.11 % slow; 50.053 Hz was the master÷4 frame. The decision these
> bullets support — one oscillator, every clock `32 MHz ÷ 2ⁿ` — is unchanged, and so is the accepted cost of the
> sound path (0.133 %, 2.3 cents).
- Gained in exchange: the sample rates become 6 250 / 12 500 / 25 000 / 50 000 Hz, which are exactly
  125 / 250 / 500 / 1 000 samples per frame. On hardware none of those counts is integral.

## What software could observe

Three different strengths of "not observable", which the design must not conflate:

- **Unobservable in principle.** Reading the address counter (`$FFFF8909/0B/0D`) returns a buffer
  position, whose meaning is identical here and on hardware; only its rate could differ, which is the
  next group. Comparing playback against a recording of real hardware is a human judgement, and
  2.3 cents is below the ~5-cent discrimination threshold and below the tuning accuracy of any 8-bit
  DMA source.
- **Observable only by a purpose-written measurement.** A program that counts MFP Timer A ticks across
  a known sample count, or the address-counter delta per frame, or a floppy gap length in CPU cycles,
  reads a value 0.133 % off hardware. No documented software or validation target does that, and the
  software we do know about is insensitive to it: players read the DMA state rather than assume a
  ratio, and copy-protection schemes work in ±5–20 % windows. This ADR does not claim the divergence
  is invisible — it claims nothing known looks.
- **A judgement about contention.** Music synchronised to VBL, with palette changes per line while
  samples play, differs only where sound and video fetches compete for the same memory slot. At
  Level 1 no contention is modelled, so there is no observable to differ; at Level 2 there is.

**The one thing genuinely lost**: on hardware the phase between a sound fetch and a video fetch sweeps
through every alignment continuously; here it is constant forever, so contention between them would
resolve identically each frame at a fixed offset. That is a Level 2 fidelity gap, not a wrong result at
Level 1, and it is tracked on the map's audio-fidelity fog rather than only here.

## Consequences

- The scheduler ticket needs no cross-domain rule: instants are machine ticks, ordering is within one
  domain. The SCLK ratio must stay a single local constant so Level 2 can correct it.
- Level 2 may set the ratio to 4.00531. Periods then stop being integers, so the periodic-instant
  mechanism must not forbid a rational period; the contention phase rotation comes back with it.
- Host pacing uses 50.000 Hz, 0.1 % slower than a real PAL STE.
- Vocabulary: oscillator, clock, clock domain and time domain are four distinct terms (see
  `GLOSSARY.md`); the map's "one clock" note was a decision, not a description of the hardware.

## Considered options

- **Two oscillators with an exact rational ratio and accumulators.** Rejected: a permanent second-rate
  mechanism for 2.3 cents, and — decisively — the hardware does not offer a constant offset to model,
  since the relative phase slides a whole cycle every ~94 µs.
- **Real crystal timebase (32.084988 MHz, 641 024 ticks per frame, 50.053 Hz).** Rejected: it costs
  the round second and the integral sample counts, and no accuracy level requires it.
- **Derive audio and PSG but keep the WD1772 on the real rate.** Rejected: an exception to the
  invariant, bought for bit-level floppy tests we have no evidence anybody runs.
- **Not model the sound clock at all, as Hatari does.** Rejected: it produces the same 0.133 % while
  hiding the hardware fact, so the divergence becomes invisible to future readers instead of documented.

## Falsifier

A real-hardware test showing a demo or music class depends on the sample-to-line phase rotation, or a
documented program or burn-in test that measures the SCLK-to-MCLK ratio, reopens this ADR and promotes
the second clock domain from a constant to a scheduler concern.

## Revision — 2026-11-11 (ticket #28): a third clock domain, and it is exact

The MFP's timers do not count the bus clock: they count `Y200`, a **2.4576 MHz crystal** on the chip's
`X1`/`X2` pins (`board-inventory.md` §2.3, §3.8; the same figure in Hatari's `ATARI_MFP_XTAL` and NeoST's
`2457600`). This ADR's "every clock is 32 MHz ÷ 2ⁿ" was written about the video and sound trees and is
false for this one.

- **The ratio is exact**: 32 000 000 / 2 457 600 = **625/48**. It is not an approximation, and it is not
  the sound path's −0.133 % either: one MFP clock is 625/48 master ticks, no more and no less.
- **So the model gets a third clock domain, and it costs nothing.** Counters keep their position in
  subticks (1/48 of a master tick); an expiry is `t + N × 625/48`, rounded **up** to a whole tick, with the
  remainder carried. Every instant in the queue stays an integer and no fractional period appears — the
  invariant this ADR set out to protect survives untouched.
- **The OS's own clock proves it.** 200 Hz = 12 288 MFP clocks = 160 000 master ticks = exactly four per
  frame, so `_frclock`'s four-a-frame advance (`design/validation.md` G6) is arithmetic, not a number
  arranged in the model.
- **The two derived domains keep their rule**, and the third is stated as what it is. Quantising this
  crystal to a power of two was rejected in ADR 0013: TOS writes a count computed for 2.4576 MHz, so any
  other timer clock silently retimes the operating system.
