# The bus exchange — the grant chain, the CPU's half, and its granularity

The machine's one ownership transfer: who asks for the bus, who grants it, what the model records, and how
coarse a bus master's loop may be. Read it before designing anything that takes the bus (the blitter, a disk
burst moved onto a real grant, a second master) and before touching `M68000.Pins`' arbitration trio.

Sources: `research/blitter-implementation.md` §3.4 and §4.2–4.3 (board pins, owner-confirmed off the service
manual's sheet-1 symbol); `design/board-inventory.md` §3.1–§3.2; `design/emulator-limitations.md` B3/B4; the
Motorola *M68000 8-/16-/32-Bit Microprocessors User's Manual* §5.2–5.3 vendored at
`atari-st-hardware/docs/downloads/motorola_m68000_users_manual.pdf`. `research/bus-arbitration.md` is older and
carries its own 2026-11-28 correction block at the top — its "the blitter bypasses the GSTMCU" and "4 per word"
lines are struck; do not cite them.

## The chain on this board

- **CPU → U101 → U400.** `U101`'s grant pads, read off the symbol: `BGI` **28** in (net `XCPUBG`, from the CPU),
  `BGO` **37** out (net `XBLTBG`, to the GSTMCU), `BGACK` **29** out (to the CPU), `BGKI` **40** in (from U400),
  and `BR` **30** out, **wired-OR with the GSTMCU's**. A part needs both ends of the grant and both ends of the
  acknowledge only when it is a *station* in the daisy chain — which is what makes the relay physical rather
  than a modelling choice.
- **The disk has no grant pins.** U300 carries no address outputs, no `DTACK`, no `BERR`; it raises `RDY` (pin
  38), U400 relays it into `BR`, and U400 performs the eight word cycles from its own counter while U300 drives
  the data. So a disk burst's grant arrives at U400 **through U101's `BGO`** and its acknowledge comes back the
  same way. That is the trace `#103`'s test 7 exists to scope on a real board; the model implements the
  inference, it does not invent a bypass.
- **Priority is politeness, published, and not a table.** The blitter yields while `BR` is already asserted and
  no `BGACK` is outstanding (Cwik's `canRequest`), which is the coder's own sentence "if a disk transfer is in
  progress, the DMA has priority over the blitter". The CPU's manual says the same thing from its end (§5.2.1):
  *"The processor, which is at a lower bus priority level than the external devices, relinquishes the bus after
  it completes the current bus cycle."* Nothing to rank, nothing to invent.
- U400's own arbitration rows in `design/board-inventory.md` are a second daisy chain (`BGI`/`BGO`/`BGACK`/`BR`);
  read that table's direction column before wiring one end, and take the *net* names from the study. The
  inventory's `BR` direction is the row to check first — the study's sentence is about the nets, not the pins.

## The CPU's half: a five-state machine, not a timer

The specification is the manual's, §5.2–5.3 and Figure 5-18, and it is small enough to implement as written:

- **A finite-state machine with inputs `R`** (internally synchronised `BR`) **and `A`** (internally synchronised
  `BGACK`), **outputs `G`** (`BG`) **and `T`** (the internal three-state control). The **2-wire** diagram prints
  its circles as `STATE 0`–`STATE 4`; the **3-wire** diagram — the machine this board uses — is drawn with
  **seven unnumbered circles**. So a state count comes from the figure the owner has read, never from the
  sibling diagram's numbering.
- **Synchronisation**: an asynchronous arbitration input is sampled on the falling edge of the clock and is
  valid internally after the *next* falling edge — one clock, maximum. Model that latency; do not make `BR`
  take effect on the edge it arrived.
- **No state change while the bus is in S0 or S1.** State changes otherwise occur on the next rising edge after
  the input is valid.
- **`BG` is asserted "as soon as possible"** — immediately after synchronisation, *except* when the processor has
  decided to run the next bus cycle and has not yet asserted `AS`: then `BG` waits until `AS` is asserted, so an
  external device can see that a cycle is in progress.
- **`T` places address, data and control in high impedance when `AS` is negated** — the three-state is gated by
  `AS`, not by `T` alone.
- **Three-wire handshake**: the new master waits until `AS`, `DTACK` and `BGACK` are all negated before asserting
  `BGACK`, and it negates `BR` after asserting `BGACK`. `BG` is negated only after `BGACK` is negated; the
  processor does not run an external cycle before it may reassert `BG` for a pending request.
- **Home on the die:** the floorplan's **BUS CONTROL** block, labelled *"DTACK · BERR · arbitration"*
  (`research/68000-silicon/schematics/00-floorplan.svg`), beside the bus state machine, not in the sequencer and
  not in the System Control Unit.

**The silicon study does not cover arbitration, and saying so is part of the design.**
`research/m68000-silicon-implementation.md` has no arbitration section — §12's unknown list does not even name
it, and the study's only `BR`/`BGACK` sentence is the VPA test mode (§11.5). What it does fix is the home (the
BUS CONTROL block) and the cycle: **eight states, S0–S7, over four clock periods = two microwords**, `DTACK`
sampled at the end of S4, wait states stretching the current microword and never the script
(`03-timing.svg`). So the manual is the unit's spec, the study is the unit's place on the die, and a design that
otherwise appears to quote "the research's state table" is quoting an invention.

**The 4 clocks are the master's, not the CPU's.** Models charge 4 clocks to acquire, 4 per access and 4 to
release; those belong to the blitter's own side of the handshake. The CPU's latency is the one-clock
synchroniser plus "as soon as possible", and neither is a deadline (ADR 0008 §5: nothing here declares
`nextDeadline`; the pattern latencies are computed between ownership-change instants).

## The arithmetic a model must not flatten

- **A word is 1–3 accesses at 4 clocks each**: fill (no reads) 4, one operand read 8, both operands read 12. The
  classic error is a flat 4 per word, which doubles every full-screen blit's speed.
- **An access is one bus cycle: 16 ticks = 500 ns = one internal slot then one external slot** (`Ticks` is
  32 MHz; a CPU clock is 4 ticks). Slot-aligned arithmetic is what lets a master's work interleave with the
  video fetch, the sound slot and refresh without moving their records.
- **A window is 64 accesses = 256 clocks = 32 µs**, counted on `AS` edges from the instant `BUSY` is set; each
  ownership change is 6 records (`BR`/`BG`/`BGACK` acquire, then release). A full 320×200×4 screen is 16 000
  words = 16 000 / 32 000 / 48 000 accesses.
- **Granularity: one suspension per access, for a bus master.** A computed region longer than one bus cycle
  straddles slots another owner has and lands their records late; the floor is the bus cycle, and it is the
  *only* place the floor is. Its mirror image is the device rule "never wake per byte" — inside one access the
  byte position is arithmetic, never a wake. The disk's computed burst is not a precedent for a long region: it
  is 8 words / 32 clocks and the same chip owns both the burst and the video schedule.
- **A release can fall inside a word**, between the destination read and its write. That is why the loop's unit
  is the access and the word's read-mix-write is a sequence of suspensions rather than one.

## What a blit costs — machine units first, host time kept separate

When the owner asks what a blit "costs", the answer is in the machine's own units; host milliseconds are a
second, labelled quantity and never the headline.

- 320 × 200 × 4 planes ÷ 16 pixels = **16 000 words**; at 4 clocks an access and 8 MHz: **8.0 ms fill, 16.0 ms
  copy, 24.0 ms masked** in HOG — 40 / 80 / 120 % of the 20 ms frame. Acquisition and release add 12 clocks
  (1.5 µs).
- **Non-HOG is 2× the bus time plus a 12-clock handshake a window** (256 clocks of blitter, 256 of CPU, 4 + 4 +
  4 for release, the idle four and the acquire): a copy lands at ~32.8 ms, not 32.0, and the window counts are
  whole before the 63-of-64 misattribution (250 fill, 500 copy, 750 masked).
- So per frame: **two fills, one copy, no masked full-screen blit.** That is the machine's budget, and it is the
  reason titles move strips rather than screens.
- **Granularity changes none of it.** The accesses are the same 4 clocks each whether the chip suspends once or
  48 000 times; only host time moves. One resume per access is 16 000–48 000 pops. A Release report that prints
  both milliseconds a frame and pops a frame lets you derive the marginal ("9.4 ms a frame at 107 215.6 pops" ⇒
  ~88 ns a pop) — but two workloads at the same wall time with 3× the pops disprove any such figure, so quote it
  as an extrapolation and let the build ticket measure the real blit. Never present the host figure as the
  machine's cost, and never let a cost question pass without the emulated milliseconds in the same sentence.

## Where the window lives, and why 63 is arithmetic

- **The counter is the blitter's own**, not an arbitration policy: seven bits (`tmoCntr`), incremented on every
  falling edge of `AS` from the instant `BUSY` is written, timeout at `tmoCntr[6]` = 64. On timeout the chip
  negates `BGACK` and re-requests. `HOG` gates the timeout, never the disk's precedence — a busy `BR` still wins.
- **Consequence, not special case:** the CPU's access inside the 4-clock start latency is counted as one of the
  blitter's, so 64 counted accesses carry 63 of data. That is the measured 63, and it is why B1 needs no anomaly
  clause. Its subscription to the bus's access records opens at the `BUSY` write and closes at the last access;
  outside a blit the chip hears nothing.
- **Falsifier:** a non-HOG blit with a CPU access placed inside the 4-clock latency must come out 63 data
  accesses on the blitter's side; a clean 64 falsifies the count's start point.

## Why the same blit can stall for 160 or 164 clocks

- **A stall is an instruction's excess over its corpus figure, not the blit's duration.** A 20-word HOG blit
  (`LOP=3`, per word one source read and one destination write) is 40 accesses × 4 clocks = **160 clocks**; an
  instruction that stalls 4 clocks more is the grant's alignment, not a blit defect.
- **The handshake's clock arithmetic:** the blitter raises `BR` four clocks after the control write
  (`_requestAt = instant + AccessTicks`), the CPU grants `BG` at the end of its *current* bus cycle
  (`PublishGrant` in `CycleEnds`), and the blitter takes the bus four clocks after the grant (`_takeAt =
  Clock + AccessTicks`, `BGACK`). So from start to release = 4 (request) + wait-to-cycle-end (0 or 4 clocks,
  the CPU's bus cycle is 4) + 4 (take) + 4 × accesses: **168 or 172 clocks**. The 4-clock wait appears when the
  deferred `BR` date falls *inside* the CPU's in-flight cycle; it vanishes when it coincides with a cycle end.
- **The measurement recipe:** in a replay trace (instruction entry ticks, 4/tick), compare the two stalls as
  `dur − nominal` and read the instruction between the control write and the stalled one — a first blit
  followed by an 8-clock instruction whose read cycle the `BR` date lands inside reads 164; a second blit whose
  `BR` date lands exactly on a cycle end reads 160. Two identical blits in one loop reading 160 and 164 are
  therefore the law working, not an unproven residue — do not touch `Blitter.cs` for it.

## The part's own side: reads, masks, and what proves the decode

- **The read set is the timing.** A word costs 1/2/3 accesses because the destination read *is* the op's
  dependence on the destination and the source read *is* the op naming it, plus `mask ≠ $FFFF` and `NFSR`'s added
  destination read. Derive the access count from the same table that computes the value: a hand-written
  "which ops read dst" list is a second truth, and its disagreement is a clock bug no value test can see. The
  die's `BITBLT` is one 16-entry table plus a 4-entry `HOP` merge — write the sixteen rows with a
  name-and-expression comment each, not sixteen code paths.
- **`FXSR` fires only when the op reads the source.** The study's §4.1 sentence ("forces this read even when it is
  not needed") is contradicted by both working implementations — Hatari `blitter.c:732`
  (`fxsr && !have_fxsr && need_src`), Steem SSE `blitter.cpp:249`
  (`FXSR && (Op%5)!=0 && (Hop>1 || Hop==1 && Smudge)`) — and by the manual's *"a read will only be performed if
  it is required"*. Gate on the op and give the study a dated correction.
- **The chip never computes an end mask.** The three masks are registers the guest writes; the merge is
  `(op & mask) | (destination & ~mask)`, and a mask ≠ `$FFFF` forces the destination read (Hatari
  `blitter.c:774-775, :853`). So a published table that disagrees with a derived mask rule by one pixel is a
  *caller's* formula — a test-helper problem, not chip behaviour — carried as `ours` with an experiment as its
  falsifier.
- **Counts are the counters and the addresses are the adder's register** — one storage each: a read returns the
  remaining count and the current pointer, which is also why `BUSY` 0 → 1 resumes from the same word with no
  reload. `BUSY` is set at the end of the control write, so a read in the 4-clock gap answers `BUSY = 1` with
  full counts and start addresses — and that read is itself a bus access the window counts. No lockout on
  register writes while busy; the registers are word-only and a byte access is dropped.
- **What proves the decode flip:** EmuTOS decides "no blitter" *from the bus error* at `$FF8A3C`, so decoding the
  block before the whole path completes makes the AES use a blitter that cannot finish — the missing-icons
  case. Keep the block faulting until start → accesses → `BUSY` clear → interrupt all work, and gate the flip on
  a **pixel-identical desktop** beside the boot pair: the same TOS must draw the same frame, and a one-pixel
  difference localises the bug (a whole column = an end mask, the last word of every line = the right mask, a
  diagonal edge = the skew).

## What the tree has today (do not assume a primitive)

- `M68000.Pins.cs`: `BR`, `BG`, `BGACK` are `=> false`, with "the campaign keeps arbitration out of scope". The
  **member list** is frozen (`cpu-surface` asserts each pin exists and is a `bool`; `SurfaceCommand.cs` does not
  assert values), so returning real levels does not trip the gate.
- `SystemControlUnit.Surface.cs`: `Pads.BR => false`, and its own comment says the burst is performed without a
  granted bus, so "the relay's six class-1 records exist in the catalogue and not in the machine".
- `Disk.Flush` → `PerformDiskBurst(now, words)` writes straight into RAM and appends nothing on the bus wires;
  `SourceAt`'s only callers are `check-address-path` (`cpuSelect = !Pads.RDY`), so the external-slot owner is a
  decode with one client today.
- `Wires` has no `BR`/`BG`/`BGACK` channel yet.
- **`Disk.BurstTicks = 32`** (`Disk.cs`) is 32 *ticks* = **1 µs** on this timebase, while its comment and
  `check-disk` say "32 clocks = 4 µs at 8 MHz / 4 µs at 125 ns"; 4 µs is **128 ticks**. The row asserts the
  constant against itself, so it is green either way — decide the number when the burst becomes a real grant,
  and do not inherit it.

## Reading the manual out of the tree

`atari-st-hardware/docs/downloads/motorola_m68000_users_manual.pdf` — the arbitration chapter is §5.2–5.3 and
Figures 5-13 to 5-21, around pages 56–64 of the PDF (0-indexed).

**To read a figure, render it.** `pdftotext`/`pdftoppm` are usually absent and `pypdf` cannot render a page at
all; PyMuPDF can, and it installs into a scratch directory with the toolchain's own pip, so nothing global moves:

```
<hermes>/tools/python-*/bin/pip3 install --quiet --target <scratch>/pylib pymupdf
PYTHONPATH=<scratch>/pylib python3 -c "import pymupdf; print(pymupdf.__version__)"
```

Clip rectangles, dpi and handing the crop to the owner: `hardware-reference-docs`,
`references/datasheet-figures.md`.

**Text only, as a fallback** — `pypdf` extracts prose (suppress its fontTools stderr; it floods ~300 KB):

```python
import pypdf, io, contextlib
err = io.StringIO()
with contextlib.redirect_stderr(err):           # fontTools warns once per CFF font and floods ~300 KB
    pages = [(i, pypdf.PdfReader(path).pages[i].extract_text()) for i in range(53, 66)]
open(scratch, "w").write("\n".join(f"### page {i}\n{t}" for i, t in pages))
```

**The labels *are* text; the arrows are not.** `page.get_text("words")` returns each label with its box
`(x0, y0, x1, y1, word)`, and that is how a state diagram's edges get drafted: filter by y-range, cluster by
position, and treat a lone `1` raised beside an arrow as a footnote marker rather than a state number.
**An unnumbered circle is a finding** — if the numbers are not in the word list the figure does not print them,
so do not adopt the sibling sub-diagram's numbering. Then have the owner read a tight 600–900 dpi crop: vision
loses rotated and overlined labels, and he is the instrument for pin numbers and tiny type.
