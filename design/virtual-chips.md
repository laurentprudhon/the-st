# Virtual chips and their pins

The machine is decomposed into **eight virtual chips**. Each one is a unit that can make progress on
its own — one timeline — and each keeps the pin names of the physical parts it is regrouped from, in
the form `Uxxx.PINNAME`. Sources: `design/board-inventory.md` (pin tables §3, connections §4,
subsystem grouping §5), `design/subsystems-spec.md` (the five-column partition), and
`research/bus-arbitration.md` (how each access path reaches RAM).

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

## The boundary rules

1. **A virtual chip is one timeline; the engine goes with the timeline it drives.** A physical IC that
   serves two independent timelines is split, and each half goes where its timeline goes. An analog
   tail is not a chip at all: the emulation ends at the digital boundary.
2. **Two kinds of DMA, split by how the device reaches the bus.** A continuous stream addressed by the
   memory controller itself — video fetch, sound fetch — belongs to the **System Control Unit**, because it *is* the
   controller's own schedule and never touches the CPU bus. A temporary burst that must take the bus —
   Disk DMA, the Blitter — belongs to **the chip that produces it**, because its request and its grant
   are moments the rest of the model can see.
3. **Arbitration is CPU-side.** `BR` → the 68000 finishes its cycle → `BG` → `BGACK` → the burst holds
   the bus → release. The GSTMCU's part in disk DMA is relaying (`*RDY` → `*BR`), not deciding; the
   Blitter drives `BR`/`BG`/`BGACK` itself.

Not chips: `U403` MC1377 encoder, `U405` RGB/mono mux, `U502/U503` DACs, `U504–U507` filters and
op-amps, `U302/U307/U509/U510/U512/U632` buffers and transceivers, `U304/U306` pipeline flip-flops,
`U511/U500/U501` latches and shift registers. They are either analog output stages or glue with no
state of their own; their behaviour is absorbed by the chip on whose pins they sit.

## Applied twice: the splits

| Physical IC | Split into | Because |
|---|---|---|
| U400 GSTMCU | **System Control Unit** (memory control, counters, decode, sync generation) + **Controllers** (pad/pen ADC, port logic) | the memory controller's timetable and the pad/pen logic progress independently. The video timing generator does **not** become a third piece: the beam counter and the fetch cadence are one counter, so they stay with the memory controller (`design/subsystems-spec.md` §1, §4 finding 3) |
| U202 YM2149 | **Sound** (PSG) + **Controllers** (I/O ports A/B) | the PSG has its own 2 MHz clock; the ports are a keyboard/joystick scanner |

`U300` (DMA controller) is **not** split: it is a bus master for disk DMA and the register slave for
the FDC, and both serve the platter's timeline.

> **Correction — 2026-11-21** (U300 study, `research/dma-controller-implementation.md` §3.1, §4.3). The split
> ruling stands — one chip, one timeline, nothing to divide — but **"bus master" is the wrong word for it**. The
> 40-pin symbol is complete and has no address output: U300 drives data and asserts `RDY`, and the GSTMCU
> arbitrates *and performs* every word of the burst from its own counter. The Blitter is the machine's second
> bus master; this chip is a client of the memory controller, and the distinction matters because a model that
> gives Disk an address bus is modelling pins that do not exist. `U400`'s memory half and `U401` (Shifter) are separate
chips: the counters that decide *when* a word is fetched are the System Control Unit's, the registers that turn it into
pixels are Video's.

## The eight chips

### 1. CPU — U100 MC68000

The MC68000 at 8 MHz, PLCC68 (`C398061-001`). Its pins are the ones it drives: `A1–A23`, `D0–D15`,
`AS`, `LDS`, `UDS`, `R/W`, `FC0–FC2`, `VMA`/`VPA`, `BR`/`BG`/`BGACK`, `IPL0–IPL2`, `DTACK`, `BERR`,
`CLK`, `RESET`. It also owns the **grant half** of arbitration: it is the chip that gives the bus away
and takes it back, 4 cycles each way on this machine.

The CPU never reaches into another chip: it asks, and either gets an answer (`DTACK`), an exception
(`BERR`, `IPL`), or is told to stop driving the bus (`BG`).

### 2. The System Control Unit — U400 memory half `C300589-001`, and the two stores it holds

Owns RAM, **everything needed to supply a stream of bytes to another chip**, and the timetable that
decides when each client is served. Its side of the video and audio divide is the *supply* side — the
Agnus role.

- `U400.MAD0–MAD9` (110–119), `RAS0` 127, `RAS1` 124, `CAS0H` 126, `CAS0L` 125, `CAS1H` 123,
  `CAS1L` 122, `WE` 121 — the multiplexed DRAM interface;
- the refresh counter — in the recovered design it is a ten-stage address chain whose outputs reach the
  DRAM muxes as `RA0`–`RA9`, one row per 2 µs (`research/gstmcu-silicon-implementation.md` §3.4). The
  `MAL0–MAL9` name in the pin list is probably our own label for the same ten lines; the archive carries no
  `MAL` net at all;
- `U400.A1–A23` (41–65), `D0–D15` (75–91), `AS` 67, `LDS` 68, `UDS` 69, `R/W` 70, `FC0–FC2` — the
  CPU-bus side it decodes, answered with `DTACK` 71 or `BERR` 23;
- `U400.BR` 29, `BGI` 28, `BGO` 27, `BGACK` 26 — the arbitration relays;
- **the video beam counter, `LINEWIDTH` and the scroll registers, and the fetch cadence derived from
  them** — one counter decides both where the beam is and when the next group is fetched, so it cannot
  be split across two chips;
- **the sound-DMA counters and the sample-rate divider** (`$FF8900`–`$FF8921`), which decide when the
  next sample word is due;
- `U400.HSYNC` 143, `VSYNC` 142, `DE` 141, `BLANK` 140, `LATCH` 131 — generated here, where the beam is;
- `U400.DCYC` 138 and `SLOAD` 106 out, `SREQ` 107 in — the two handshakes it answers;
- `U400.FCS` 136, `MFPCS`, `SNDCS` 19, `SNDIR` 18, `ROM0–ROM6` (13–7) — the chip selects its decode
  asserts;
- `U400.IPL0–IPL2` (33/34/35) — the level-4 (VBL) and level-2 (HBL) requests it raises from its own
  line and frame counters;
- `U400.KHZ500` 6, `CLK8/CLK4/CLK2` (3/4/5) — the clock outputs it distributes.

### 3. Video — U401 GST Shifter

The *interpretation* side — the Denise role. It receives a stream of bitplane words and turns them
into pixels and colours; it does not decide when a fetch happens.

- `U401`: `MD0–MD15` (fetched words arrive from the System Control Unit), `PD0–PD15` (palette/pixel path),
  `MWE`/`MWD`/`MWK` (the Microwire link to the LMC1992 — the pins are this chip's, the logic is Sound's), `R0–R3`/`G0–G3`/`B0–B3` (12-bit RGB out),
  `MONO`/`COLOR`, `SCLK`, `FCLK`, `CLK`, `A1–A6`/`CS`/`LD`/`HD`/`R/W` (register interface);
- `DCYC` arrives with the fetched word and `LOAD` latches it — **this is the video handshake**;
- `SREQ` leaves the chip and `SLOAD` arrives — **this is the sound-DMA handshake**, and although both
  pins are drawn on this chip, the requester side belongs to **Sound** (the 4-word FIFO and the byte
  split, owner's ruling 2026-11-05). The Shifter is where the wire physically sits:
  `sound.gstshifter.shifter.SREQ`;
- `DE` and `BLANK` arrive as inputs that gate display.

Analog tail excluded: the RGB outputs stop at the chip boundary; `U403`/`U405` are the host's video
encoder, not the machine's.

### 4. Sound — U202 YM2149 `C025983` + U508 LMC1992

- `U202`: `SD0–SD7` (the sample bus to the DACs, 8 lanes), the register interface `$FF8800`/`$FF8802`
  with `SNDCS`/`SNDIR` as the two-wire select/data pair, `ACC` (paddle A/D input), the PSG's port
  latches `R14`/`R15` (the latches are Sound's; the pin functions are Controllers', #26), and its own
  **2 MHz clock from the GSTMCU's `CLK2` net** — corrected 2026-11-28: it is not a divider on the
  Shifter's `SCLK` (`research/standard-parts-implementation.md` §6.1);
- `U508`: volume, bass, treble and mixing, driven over Microwire **from the Shifter**; the LMC is a
  **member of Sound**, so its registers, its mix and the Microwire controller are this chip's
  (owner's ruling 2026-11-11);
- **`$FF8920`/`$FF8921` SAMPMOD** — the sample rate and mono/stereo bits, the divider they select; on
  the `SNDCS` page, Sound's (2026-12-02, #26);
- **the sound-DMA requester side: the 4-word sample FIFO, `SREQ`, and the split of each fetched word
  into two bytes on `SD0–SD7`.** The pins are physically on the Shifter, the demand is this chip's —
  the sample clock is Sound's timeline, which is why Sound initiates the refill exchange and the System Control Unit
  answers it (`design/crossings.md` §2);
- **the committed block**: a 250 kHz, 16-bit stereo block of 5,000 entries a frame, stamped with its
  first machine tick and sample count. The PSG/DMA mix and the LMC's volume/bass/treble are applied
  here; the Emulator resamples and captures (ADR 0018, `design/sound-path.md` §2);
- the fetched words themselves are the System Control Unit's business; this chip consumes them.

### 5. Disk — U300 DMA controller `C398739-001` + U301 WD1772 + drive buffers

- `U301`: `CS`, `DRQ`, `R/W`, `A0/A1`, and the drive control/status pins `STEP`, `DIRC`, `WG`, `WD`,
  `MO`, `RD`, `DDEN`, `TR00`, `WPRT`, `IP`, `MR`;
- `U300`: `FDCS`, `FDRQ`, `CD0–CD7`, `CR/W`, `CA1`, `CA2`, plus the bus-master side `FCS`, `RDY`,
  `DCYC`, `HDCS/HDRQ/ACK`;
- off-board: `J301` ACSI, `J303`/`J306` floppy.

Disk DMA is the *mediated* burst: `U300.RDY` (38) → `U400` 135, the GSTMCU relays `*BR`, the CPU
grants, and `DCYC` (U400.138) acknowledges each DMA cycle.

### 6. Timers and events — U203 MFP 68901

the four counters A–D, the event selector, and the USART that carries the IKBD link: `MFPCS`, `IACK`,
`DINT`, `FDINT`, `HDINT`, `BINT`, `SINT`, `IPL0–IPL2` (drive side), `KHZ500` (timer reference),
`EINT3/EINT5/EINT7` (out of scope, but occupying pins).

Timer B counts `DE` transitions — that is how the machine measures scanlines, and it is a crossing in
its own right (`DE` from the System Control Unit to Timers and events), not a shortcut inside the video code.

### 7. Controllers — U400 pad/pen/port logic + YM2149 ports + keyboard ACIA (and the IKBD behind it)

> **Correction — 2026-11-28** (`research/ikbd-implementation.md` §8). Three statements in this section were
> wrong and are replaced below. `U900` is **not** the keyboard's serialiser: the one 74LS164 is the
> `SINT`→`TAI` delay (`research/standard-parts-implementation.md` §7), and the link is `TXD`/`RXD` between
> `U201` and the HD6301, nothing else. The keyboard ACIA is `U201` (settled by Atari's own diagnostic: 500 kHz
> on its pin 3), so the "U200 or U201" doubt is closed. And `U202`'s ports A/B are **not** the keyboard matrix
> on this board — they carry the floppy selects and the parallel port (`design/board-inventory.md` §4.4); the
> matrix belongs to the IKBD's own ports `DR1`/`DR3`/`DR4`, which is the far side of the link and is this
> chip's business because it is what produces the bytes the ACIA receives.

- `U400`: `JOYAH/JOYAL/JOYWE/JOYWL` (99–102), `BUTTON` 103, `PEN` 137, `PAD0X/PAD0Y` 94/95,
  `PAD1X/PAD1Y` 96/97, `PADRST` 98;
- `U202`: `IOA0–IOA7` (floppy selects and RS-232/printer control), `IOB0–IOB3` (parallel port data) — the
  PSG's ports are a *different* device from the keyboard on the STE;
- `U201` — the keyboard MC6850 at `$FFFC00`/`$FFFC02`, ÷64 on the 500 kHz tap (7 812.5 baud, 8N1), its `IRQ`
  meeting MIDI's at `GPIP4` → event channel 6;
- `U900` 74LS164 — **not a member**: the `SINT`→`TAI` delay it performs is Timers and events' path, not this
  one;
- **the IKBD's side of the link**, which no board symbol carries because the chip sits in the keyboard case: a
  command state machine keyed on parameter counts, an output ring that drops the whole report it cannot fit
  (21 cells, 20 usable), and the make/break and mouse/joystick record encodings (`research/ikbd-implementation.md`
  §3–§7). It has no timeline of its own in the model — it is driven by the ACIA's writes and by whatever the
  host says the keyboard is doing — which is why it belongs to this chip rather than to a ninth one.

### 8. Blitter — U101 ST Blitter

The machine's heaviest bus client and a **station in the grant chain**: the CPU grants it (`BGI` 28 in),
it passes the grant on to the System Control Unit (`BGO` 37 out), and the acknowledge comes back to it
(`BGKI` 40 in) before it acknowledges the CPU (`BGACK` 29 out). Its request is `BR` on pad 30, wired-OR
with the GSTMCU's. It costs 4 clocks to acquire, **4 clocks per bus access — and a word is one to three
accesses** (fill 4, copy 8, masked 12) — and 4 to release. Pins: `A1–A23`, `D0–D15`, `AS`/`UDS`/`LDS`,
`R/W`, `DTACK`, `BERR` (in), `FC0–FC2`, `BR` 30, `BGI` 28, `BGO` 37, `BGACK` 29, `BGKI` 40, `INT` 41,
`CLK` 34, `VCC` 1/33, `GND` 5/35, eight `N/C` — **no `HALT`, `VMA`, `VPA` or `IPL*` on this part**.
Registers: the whole `$FF8A00–$FF8A3D` block (31 word locations: 16 halftone words, then the increments,
addresses, end masks, counts, `HOP`/`LOP`, control and skew). The chip's design is
[`design/blitter.md`](blitter.md); the bus rules it obeys are
[ADR 0018](../docs/adr/0018-the-bus-is-owned-in-turns.md).


## Consequences worth stating

- **Eight chips; two physical ICs split.** U400 divides into the System Control Unit and Controllers; U202 into Sound
  and Controllers. The pin count of each virtual chip is the union of its members' external pins; the
  nets that run *between* members (`FDCS`/`FDRQ`, `IOA`/`IOB`) are internal and disappear.
- **The two handshakes cross, and they are different handshakes.** `DCYC`/`LOAD` carry the video word
  (16 000 words per frame, 4 000 groups of 4); `SREQ`/`*SLOAD` carry the sound word (125–1 000 samples
  per frame). An earlier revision of this document had them the other way round and called the
  Shifter↔timing pair intra-chip; both were wrong (`research/bus-arbitration.md`,
  `research/schematic-evidence.md` §1).
- **The System Control Unit is where the machine's hard timing lives** — refresh, the two fetch streams, the beam
  counter, and the decode that answers every CPU cycle.
- **The Blitter is a chip, not a unit inside the System Control Unit.** It takes the bus by itself; folding it into
  the System Control Unit would hide a bus master inside the memory controller, which is what the two-DMA rule exists
  to prevent. **Confirmed 2026-12-03 (#30)**, and the *later* CA4003290 revision that does fold the function into
  `U400` is recorded here as a machine this model **chooses not to be**: with the function inside the memory
  controller the relay, the wired-OR request and the 64-access phase between two masters have no wires to be seen on
  ([ADR 0018](../docs/adr/0018-the-bus-is-owned-in-turns.md)).
- **Both bursts are mediated, and differently.** Disk DMA is relayed by the System Control Unit (`RDY` → `BR`) and
  its cycles are performed by `U400`; the Blitter takes the grant through its own relay. What separates them is the
  relay chain, not mastership: **both are real transfers** after #30 (the disk's six grant records are no longer
  catalogue-only).
- **U400's CPU-bus pins now carry numbers** (`design/board-inventory.md` §3.4b, tag `D`), read from the
  600 dpi scan. Only `MAL0–MAL9`, `CLK` and the ground pins remain unresolved.

## Revision — 2026-11-02

This document said *seven* chips and put the Blitter inside the System Control Unit, on the 2026-10-30 resolution of
[ticket #5](https://github.com/laurentprudhon/the-st/issues/5). Three later rulings supersede that:

1. **Two kinds of DMA** (`design/subsystems-spec.md`, from `research/bus-arbitration.md`): a burst that
   asks for the bus belongs to the chip that produces it — so the Blitter is a chip again and the System Control Unit no
   longer holds it.
2. **Arbitration is CPU-side**; the GSTMCU only relays `*RDY` → `*BR` for disk DMA.
3. **`SREQ`/`*SLOAD` are the sound path and `DCYC`/`*LOAD` the video path** — the opposite of what this
   file and `design/crossings.md` said, confirmed twice (`research/bus-arbitration.md`,
   `research/schematic-evidence.md` §1).

The seven-chip list also had U400 splitting three ways; it splits two. Nothing else moved: every pin
above is the inventory's, with the number it carries there.
