# A — Pin tables

Which pin is which, on every part this machine has? It is a lookup: one table per part, as the board's
drawings were read, with the grade of every reading beside it.

> **In one page.** The machine's pin list has sixteen parts; twelve carry a table — 326 rows in all — and four do
> not, and their sections say why. Every row carries the grade its reading earned: `V` read off the symbol, `V*` a
> staggered row cross-checked against the standard part, `D` read from the 600 dpi photographic scan, `U` not
> legible. So a pin number here is never surer than its tag, and a row whose number could not be separated from its
> neighbour's says so in the tag — `U (row not resolved)` — rather than printing a number it cannot support. A
> section is the inventory's own text, copied in the inventory's order, with a dated correction beside the rows it
> qualifies; where a correction and a row disagree, the correction is the later reading and the appendix prints both
> rather than choosing for the reader.

## 1. What a pin table here is, and what its tags mean

A row is a **device pin**, not a net: `Uxxx.PIN` is the designator on the board and the number on the part, and the
signal, its direction and its active level are properties of the device — the net it lands on is a different question,
and §4 of the inventory answers that one. The format is the inventory's own, and so are its four tags. `V` is a pin
whose number and name were both read from the drawing with the pairing unambiguous. `V*` is a number read from a
staggered symbol row, whose name order was verified and whose position was cross-checked against the
datasheet-standard part. `D` is a number read from the 600 dpi photographic scan — a page with no text layer — and
corroborated by the completeness of a pin run against its `V` neighbours. `U` is not legible or not extracted, and it
asserts no number at all: an unnumbered row is a gap, not a claim.

A row is never the whole story of a part, so each section carries the inventory's own note and its dated corrections —
which sheet, what resolved, what did not — because a table read without its caveat claims more than the reading does.
Where a correction and a row of the table beside it disagree, the correction is the later reading; this is the one
place in the book where a reading's history is printed, because the grade of a pin number is what the reader came for.
Four parts have no table at all — U307, U403, U502 / U503, U104 — and their sections keep the sentence that says why.

*Sources: `design/board-inventory.md` §1.5 (what "verified" means, and the four tags); §3's own format line; §6 (the reading's open questions).*

## 2. U100 — MC68000, PLCC68 (C398061-001)

Sheet 1 (printed p59). Every pin whose number could be paired is tagged `V` in the table below; the remainder of the
symbol is drawn on staggered rows whose pin numbers could not be separated, and are listed as `unverified` with no
number. **Corrected 2026-11-30 (#116):** this note said "24 pins … resolved cleanly", a count of the earliest
extraction's rows — the table it introduces carries every paired pin.

The 68000's `A1…A20` run is pins 46–67 with gaps at 55 and 60 (VCC and GND), and `A21…A23` are pins 2–4 — the standard
PLCC68 corner assignment.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | VCC | pwr | — | V |
| 2 | A21 | out | H | V |
| 3 | A22 | out | H | V |
| 4 | A23 | out | H | V |
| 5 | GND | pwr | — | V |
| 6 | D15 | I/O | H | V |
| 7 | D14 | I/O | H | V |
| 8 | D13 | I/O | H | V |
| 9 | D12 | I/O | H | V |
| 10 | D11 | I/O | H | V |
| 11 | D10 | I/O | H | V |
| 12 | D9 | I/O | H | V |
| 13 | D8 | I/O | H | V |
| 14 | D7 | I/O | H | V |
| 15 | D6 | I/O | H | V |
| 16 | D5 | I/O | H | V |
| 17 | D4 | I/O | H | V |
| 18 | D3 | I/O | H | V |
| 19 | D2 | I/O | H | V |
| 20 | D1 | I/O | H | V |
| 21 | D0 | I/O | H | V |
| 23 | AS | out | L | V |
| 24 | UDS | out | L | V |
| 25 | LDS | out | L | V |
| 26 | R/W | out | H=read | V |
| 27 | DTACK | in | L | V |
| 33 | VCC | pwr | — | V |
| 34 | CLK | in | ↑ | V |
| 35 | GND | pwr | — | V |
| 38 | BERR | in | L | V |
| 43 | FC2 | out | H | V |
| 44 | FC1 | out | H | V |
| 45 | FC0 | out | H | V |
| 46–54, 56–59, 61–67 | A1 … A20 | out | H | V |
| 28, 30, 37 | BG / BR / BGACK (order on the row is BR, BG, BGACK) | — | L | V* |
| 22, 29, 31, 32, 36, 39, 40, 41, 42, 68 | HALT, RESET, IPL0–IPL2, VMA, VPA, E, GND — present on the symbol, pin numbers not separable | — | — | U |

*Sources: `design/board-inventory.md` §3.1 — the reading, its tags and its caveats.*

## 3. U101 — ST Blitter, PLCC68 (C101643)

Sheet 1. Discrete blitter, present on this board revision; on later CA4003290 boards the same function is inside U400
and U101 is not fitted (see §6).

**Read from the drawing, 2026-11-28.** The service manual's sheet 1 is a *vector* page whose text layer carries the
symbol's own pin numbers and names, and the owner read the arbitration block off a 600 dpi crop to confirm the
alignment (`design/emulator-limitations.md` B4). Every named row below is `V`. **Corrected 2026-11-30 (#116):** this
note said "the table above", and claimed every row `V` — the table is below, and its last row is the eight pins the
symbol leaves unnamed.

`derived` Sixty names on a 68-pin part leaves **eight unnamed pins**, which is exactly what the published DOIT_ST
pinout calls `N/C` — two independent readings agreeing on the arithmetic. There is **no `CS` and no `DS`** pin on the
symbol: the design's pad ring has `XCS` and `XIDS`, so one of the two is wrong or those pads are tied off, and that
conflict is recorded in `design/emulator-limitations.md` B9 rather than guessed here.

`A1…A23` on the blitter are the *CPU* address bus, not the MAD bus: the blitter is a bus master that drives addresses
onto the system bus through the GSTMCU.

> **Correction — 2026-11-28** (U101 study, `research/blitter-implementation.md` §3.4). The rows this table used to
> carry for pins 19, 21, 23, 24, 25, 26 and 27 — `HALT`, `VMA`, `VPA`, `BERR`, `IPL2`, `IPL1`, `IPL0` — named
> signals this part does not have, and the power, clock and data pins were a 68000 layout. The chip has no `HALT`,
> `VMA`, `VPA` or `IPL*` at all: it does not halt the CPU (it takes the bus from it) and it has no
> interrupt-priority encoder — one `INT`, into the GSTMCU. `BERR` is an **input** and `FC0–FC2` are **inputs** the
> decode uses (driven only while it is master), which is why the old "out" on pin 24 and "in" on 28–30 were wrong.
> The grant relay the old table missed is rows 28/37/29/40 above, and the board's two grant nets — `XCPUBG` (CPU →
> blitter) and `XBLTBG` (blitter → GSTMCU) — are the two segments of that chain.

| Pin | Signal | Dir | Active | Note |
|---|---|---|---|---|
| 46–54, 56–59, 61–67, 2, 3, 4 | `A1` … `A23` (in that order) | in | H | the *CPU* address bus, not MAD |
| 21, 20, 19, 18, 17, 16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6 | `D0` … `D15` (in that order) | I/O | H | |
| 45, 44, 43 | `FC0`, `FC1`, `FC2` | in | H | the register decode uses these; as a master it also drives them |
| 23, 24, 25, 26 | `AS`, `UDS`, `LDS`, `R/W` | I/O | L | |
| 27 | `DTACK` | I/O | L | |
| 28 | `BGI` — bus grant **in** | in | L | from the CPU, on net `XCPUBG` |
| 37 | `BGO` — bus grant **out** | out | L | to the GSTMCU, on net `XBLTBG` |
| 29 | `BGACK` | out | L | to the CPU |
| 40 | `BGKI` — bus acknowledge **in** | in | L | from the GSTMCU, the other end of `BGO` |
| 30 | `BR` | out | L | wired-OR with the GSTMCU's |
| 38 | `BERR` | in | L | the state sheet consumes it |
| 39 | `RESET` | in | L | |
| 41 | `INT` | out | L | net `XBLTINT`, pull-up `R118` 1 k, into U400 pin 60 `BINT` |
| 34 | `CLK` | in | ↑ | 8 MHz |
| 1, 33 | `VCC` | pwr | — | both read off the symbol and confirmed by the owner, 2026-11-28; the published DOIT_ST table's `VSS` on 33 is wrong |
| 5, 35 | `GND` | pwr | — | |
| 22, 31, 32, 36, 42, 55, 60, 68 | not named on the symbol | — | — | eight pins carry no name — 60 named + 8 unnamed = 68, and the published pinout calls the same eight `N/C` |

*Sources: `design/board-inventory.md` §3.2 — the reading, its tags and its caveats.*

## 4. U102 / U103 — TOS ROM 27C010, 32-pin DIP

Sheets 1. Both devices wired identically; U102 = high half, U103 = low half.

Jumper block W102/W103/W104 selects 27C256 / 27C512 / 27C010-27C1001-571000 (sheet 1 "ROM jumper settings", note:
*jumpers are shown set for 1 Meg ROMs*).

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | VPP (tied) | — | — | U (row not resolved) |
| 2 | A16 | in | H | V |
| 3 | A15 | in | H | V |
| 4 | A12 | in | H | V |
| 5 | A7 | in | H | V |
| 6 | A6 | in | H | V |
| 7 | A5 | in | H | V |
| 8 | A4 | in | H | V |
| 9 | A3 | in | H | V |
| 10 | A2 | in | H | V |
| 11 | A1 | in | H | V |
| 12 | A0 | in | H | V |
| 13, 14, 15, 17, 18, 19, 20, 21 | I/O0 … I/O7 | I/O | H | V |
| 16 | GND | pwr | — | V |
| 22 | CE | in | L | V |
| 23 | A10 | in | H | V |
| 24 | OE | in | L | V |
| 25 | A11 | in | H | V |
| 26 | A9 | in | H | V |
| 27 | A8 | in | H | V |
| 28 | A13 | in | H | V |
| 29 | A14 | in | H | V |
| 30 | NC | — | — | V |
| 31 | PGM | in | H | V |
| 32 | VCC | pwr | — | V |

*Sources: `design/board-inventory.md` §3.3 — the reading, its tags and its caveats.*

## 5. U400 — GSTMCU, 144-pin (C300589-001)

Sheet 4 (printed p62) of the 1991 set. This is the densest symbol in the set. The vector extraction below resolved the
three staggered pin-number rows on the top edge; the remaining edges were closed on **2026-11-02** from the 600 dpi
photographic scan, and are listed separately in §3.4b so that the two provenances stay distinguishable.

**3.4b Pins resolved from the 600 dpi scan (2026-11-02)**

Read off the photographic 600 dpi scan (`1040 STE 600dpi.pdf`, gossuin.be), **sheet 5**, where the GSTMCU is drawn as
one symbol with `U400` under it. Note the sheet number differs from the 1991 vector set: in the 600 dpi scan sheet 4
is the WD1772/DMA sheet, so any cross-reference between the two documents must go by drawing content, not by page
number.

Method and why these are `documented` and not `inferred`: the owner read the numbers from the symbol at print
resolution, and the reading was then checked for internal consistency against pins already extracted by vector from
the 1991 sheet — the two bus runs are *complete* between their anchors except for exactly the non-address pins that
already had a `V` number:

* addresses span pins **41–65** (25 numbers) for 23 signals, with the two spare slots occupied by `N6850` (48, `V`)
and `BINT` (60); anchors read at `A23`=41, `A12`=53, `A6`=59, `A5`=61, `A1`=65; * data span pins **75–91** (17
numbers) for 16 signals, with the spare slot occupied by `IACK` (83, `V`); anchors read at `D15`=75, `D8`=82, `D7`=84,
`D0`=91; * `HDINT` 15 and `FDINT` 16 sit immediately below `DINT` 17 (`V`); `BERR` 23 sits beside `VMA` 24 and `VPA`
25 (`V`); `HSYNC` 143 falls between `VSYNC` 142 and `VCC` 144 (both `V`); `PAD0X` 94 through `PAD1Y` 97 end at
`PADRST` 98 (`V`).

No pin was assigned twice and no new number collided with a `V` pin. A misread would have had to break one of those
runs, so the ranges are recorded as ranges rather than as 39 individual rows.

Still unresolved on this symbol: the `MAL0–MAL9` refresh-counter pins, `CLK` in, the internal-only `RAM`/`DEV`/`DMA`
nets, and the ground pins (drawn but not individually numbered at this scale).

*Correction — 2026-11-21 (U300 study, `research/dma-controller-implementation.md` §4.5).* Rows 15 and 16 are the wrong
way round: `HDINT` and `FDINT` are **inputs** to this chip's interrupt combiner, driven by the ACSI header's `_IRQ`
(`J301.10`) and by the WD1772's `INTRQ` (`U301.28`) — Info-Coach describes them as "the \*HDINT and FDINT interrupt
signal **inputs** that takes the signals coming respectively from the hard disk controller (HD) and from the floppy
disk controller (FD)". Pin 17 `DINT` is the output that leaves the chip: `*DISKINT`, the NOR of the two, into the
MFP's `I05` (GPIP bit 5).

*Note, 2026-11-21 (memory population, now sourced): a stock 1040STE has no motherboard DRAM — four 30-pin SIMM sockets
(`U600`–`U603`) hold 4 × 256 KB, each SIMM being eight 256K×1 devices of the 41256 family (`HYB41256-12`, `M5M4256P`,
`TMS4256`, `HM50256`), 9 address bits split 9/9, so **512 rows per bank** and 32 devices in total. The 41256 refreshes
on 256 cycles per 4 ms, which a single-row RAS-only walk of 512 rows must complete inside 8 ms.*

*Note, 2026-11-21: the recovered design (`research/gstmcu-silicon-implementation.md` §3.4, §3.6) has **no `MAL` net at
all**. The chip symbol carries `MAD0`–`MAD9` — the multiplexed DRAM address — and the refresh counter reaches those
ten lines as `RA0`–`RA9` through the ten `MX41` address muxes. So "`MAL0–MAL9`" here is probably this symbol's name
for the same ten pins; worth re-checking against the service manual's drawing before it is cited as a separate refresh
bus.*

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 3 | CLK8 | out | ↑ | V |
| 4 | CLK4 | out | ↑ | V |
| 5 | CLK2 | out | ↑ | V |
| 6 | KHZ500 | out | ↑ | V |
| 7 | ROM6 | out | L | V |
| 8 | ROM5 | out | L | V |
| 9 | ROM4 | out | L | V |
| 10 | ROM3 | out | L | V |
| 11 | ROM2 | out | L | V |
| 12 | ROM1 | out | L | V |
| 13 | ROM0 | out | L | V |
| 17 | DINT | out | L | V |
| 18 | SNDIR | out | H | V |
| 19 | SNDCS | out | L | V |
| 25 | VPA | out | L | V |
| 26 | BGACK | in | L | V |
| 27 | BGO | out | L | V |
| 28 | BGI | in | L | V |
| 29 | BR | in | L | V |
| 30 | EINT3 | in | L | V |
| 31 | EINT5 | in | L | V |
| 32 | EINT7 | in | L | V |
| 33 | IPL0 | out | L | V |
| 34 | IPL1 | out | L | V |
| 35 | IPL2 | out | L | V |
| 36 | VCC | pwr | — | V |
| 48 | N6850 | out | L | V |
| 72 | VCC | pwr | — | V |
| 83 | IACK | in | L | V |
| 98 | PADRST | out | L | V |
| 99 | JOYAH | in | H | V |
| 100 | JOYAL | in | H | V |
| 101 | JOYWE | out | L | V |
| 102 | JOYWL | out | L | V |
| 103 | BUTTON | in | H | V |
| 106 | SLOAD | out | H | V |
| 107 | SREQ | in | L | V |
| 108 | VCC | pwr | — | V |
| 110 | MAD0 | out | H | V |
| 111 | MAD1 | out | H | V |
| 112 | MAD2 | out | H | V |
| 113 | MAD3 | out | H | V |
| 114 | MAD4 | out | H | V |
| 115 | MAD5 | out | H | V |
| 116 | MAD6 | out | H | V |
| 117 | MAD7 | out | H | V |
| 118 | MAD8 | out | H | V |
| 119 | MAD9 | out | H | V |
| 120 | VCC | pwr | — | V |
| 121 | WE | out | L | V |
| 122 | CAS1L | out | L | V |
| 123 | CAS1H | out | L | V |
| 124 | RAS1 | out | L | V |
| 125 | CAS0L | out | L | V |
| 126 | CAS0H | out | L | V |
| 127 | RAS0 | out | L | V |
| 129 | WDAT | in | H | V |
| 130 | HDAT | in | H | V |
| 131 | LATCH | out | ↑ | V |
| 135 | RDY | in | L | V |
| 136 | FCS | out | L | V |
| 138 | DCYC | out | H | V |
| 139 | CMPCS | out | L | V |
| 140 | BLANK | out | L | V |
| 141 | DE | out | H | V |
| 142 | VSYNC | out | L | V |
| 143 | `HSYNC` | out | L | D |
| 144 | VCC | pwr | — | V |
| — | `GND` (several pins, both edges), `MAL0–MAL9` (refresh counter), `CLK`, and the internal-only `RAM`, `DEV`, `DMA` | — | — | U |
| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 41–65 | `A1–A23` (ascending; `N6850` = 48 and `BINT` = 60 interleaved) | out | H | D |
| 66 | `RESET` | in | L | D |
| 67 | `AS` | in | L | D |
| 68 | `LDS` | in | L | D |
| 69 | `UDS` | in | L | D |
| 70 | `R/W` | in | H/L | D |
| 71 | `DTACK` | in | L | D |
| 74 | `TEST` | in | L | D |
| 23 | `BERR` | out | L | D |
| 24 | `VMA` | out | L | D |
| 75–91 | `D0–D15` (ascending; `IACK` = 83 interleaved) | bidi | H | D |
| 15 | `HDINT` | out | L | D |
| 16 | `FDINT` | out | L | D |
| 60 | `BINT` | out | L | D |
| 105 | `SINT` | out | L | D |
| 94 | `PAD0X` | in | analog | D |
| 95 | `PAD0Y` | in | analog | D |
| 96 | `PAD1X` | in | analog | D |
| 97 | `PAD1Y` | in | analog | D |
| 137 | `PEN` | in | — | D |
| 143 | `HSYNC` | out | L | D |

*Sources: `design/board-inventory.md` §3.4 — the reading, its tags and its caveats.*

## 6. U401 — GST Shifter, 84-pin PLCC (C300588-001)

Sheet 4. Both edges resolved.

> **Correction — 2026-11-11** (ticket #27, `research/ste-super-hires.md`). Pins 29–31 were read as `in` from `U400`.
> They are the **Microwire** link the Shifter *drives into the LMC1992* (MicroWire Enable/Data/clocK — ST Magazine
> n°44 §"The GST Shifter"; the LMC1992's first three pins), so the direction is `out`. The same page's §4.2 row
> carried the error with a "Super Hi-Res" purpose; **no Super Hi-Res mode exists on this board** — the name is the
> TT Shifter's.

> **Correction — 2026-11-21** (U401 study, `research/gst-shifter-implementation.md` §5.3–§5.5). The same board
> article corrects three more rows of this table, and names one of the illegible pins:  * **Pin 33 `SCLK` is an
> `in`, pin 34 `FCLK` an `out`.** The Shifter receives an 8 MHz clock from its own oscillator on `SCLK` — the
> article's "only necessary for the management of the sound DMA", verified by pulling it — and generates `FCLK` from
> it for the sound filters. §4's "`CLK8`/`CLK4`/`CLK2` → `U401.FCLK`" row inherits the same error. * **Pins 19 `LD`
> and 20 `HD` are `out`.** They are the two latch strobes the Shifter drives to the `74F374`s that split its 8-bit
> sound bus into a channel each ("transmitted obviously by Shifter (pins 19 and 20)"). * **Pin 73 is `LOWP`, and
> unused** on this board; **pin 51 `COLOR` is a colour-clock output (NTSC) for the modulator stage**, not a
> colour/mono mode select, and not composite video.  The rows above are left as transcribed; the article's readings
> are the ones the study used, and the manual's sheet 4 settles them if anybody re-reads it at 600 dpi.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | PD7 | in | H | V |
| 2–9 | PD8 … PD15 | in | H | V |
| 10 | R/W | in | H=read | V |
| 11 | VCC | pwr | — | V |
| 12 | A6 | in | H | V |
| 13 | A5 | in | H | V |
| 14 | A4 | in | H | V |
| 15 | A3 | in | H | V |
| 16 | A2 | in | H | V |
| 17 | A1 | in | H | V |
| 18 | CS | in | L | V |
| 19 | LD | in | ↑ | V |
| 20 | HD | in | ↑ | V |
| 21 | SD7 | I/O | H | V |
| 22 | SD6 | I/O | H | V |
| 23 | SD5 | I/O | H | V |
| 24 | SD4 | I/O | H | V |
| 25 | SD3 | I/O | H | V |
| 26 | SD2 | I/O | H | V |
| 27 | SD1 | I/O | H | V |
| 28 | SD0 | I/O | H | V |
| 29 | MWE | out | L | V |
| 30 | MWD | out | H | V |
| 31 | MWK | out | ↑ | V |
| 32 | VCC | pwr | — | V |
| 33 | SCLK | **in** | ↑ | V — driven by the 8.010613 MHz oscillator; also clocks `U301.18` (§3.5's note, 2026-11-28) |
| 34 | FCLK | in | ↑ | V |
| 36 | SREQ | out | L | V |
| 37 | LOAD | in | ↑ | V |
| 38–41 | R3, R2, R1, R0 | out | H | V |
| 42–45 | G3, G2, G1, G0 | out | H | V |
| 46–49 | B3, B2, B1, B0 | out | H | V |
| 50 | MONO | in | H | V |
| 51 | COLOR | in | H | V |
| 53 | CLK | in | ↑ | V |
| 54 | DE | in | H | V |
| 56–71 | MD0 … MD15 | in | H | V |
| 74, 75 | GND | pwr | — | V |
| 77 | HDAT | in | H | V |
| 78–84 | PD0 … PD6 | in | H | V |
| 35, 52, 55, 72, 73, 76 | present on symbol, names illegible | — | — | U |

*Sources: `design/board-inventory.md` §3.5 — the reading, its tags and its caveats.*

## 7. U300 — DMA controller, 40-pin DIP (C398739-001)

Sheet 3 (printed p61). Every pin numbered; the corrections below qualify three of the direction cells.

> **Correction — 2026-11-21** (U300 study, `research/dma-controller-implementation.md` §3.1, §5.1). Three direction
> cells above are the *peripheral's* eye view, and the nets say the opposite:  * **`FDRQ` (21) and `HDRQ` (23) are
> inputs.** `FDRQ` is wired to the WD1772's `DRQ` (`U301.27`), which the datasheet calls "this active high
> **output**", and the ACSI `_DRQ` "is driven by the peripheral with an open collector output". Two chips cannot
> both drive a net. * **`ACK` (37) is an output**, the host's acknowledge of a byte: Atari's own guide says the
> handshake happens "with the host asserted _ACK signal and the peripheral controller asserted _DRQ signal".  The
> rest of the column stands (`FDCS`, `HDCS`, `CR/W`, `CA1`, `CA2` and `RDY` are outputs).  Two consequences for the
> rows that are *not* in this table: the three address bytes are **not in this package** — `$FF8609/0B/0D` are the
> GSTMCU's 24-bit DMA counter (its sheet 16, `DMAH/DMAM/DMAL`), decoded by `U400`, while `U300` sees only `A1` and
> drives no address line at all — and `U301.28` is named by the WD1772 datasheet as **`INTRQ`**, the
> command-complete output that resets on a status read, not "a supply/test pin".

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | R/W | in | H=read | V |
| 2 | A1 | in | H | V |
| 3 | FCS | in | L | V |
| 4–19 | D0 … D15 | I/O | H | V |
| 20 | GND | pwr | — | V |
| 21 | FDRQ | out | H | V |
| 22 | FDCS | out | L | V |
| 23 | HDRQ | out | H | V |
| 24 | HDCS | out | L | V |
| 25 | CR/W | out | H=read | V |
| 26 | CA1 | out | H | V |
| 27 | CA2 | out | H | V |
| 28 | GND | pwr | — | V |
| 29–36 | CD7 … CD0 | I/O | H | V |
| 37 | ACK | in | L | V |
| 38 | RDY | out | L | V |
| 39 | CLK | in | ↑ | V |
| 40 | VCC | pwr | — | V (pin number inferred from the package's power pin; not on the extracted rows) |

*Sources: `design/board-inventory.md` §3.6 — the reading, its tags and its caveats.*

## 8. U301 — WD1772 FDC, 28-pin DIP (C026028-002)

Sheet 3. Every pin numbered and tagged `V`.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | CS | in | L | V |
| 2 | R/W | in | H=read | V |
| 3 | A0 | in | H | V |
| 4 | A1 | in | H | V |
| 5–12 | DAL0 … DAL7 | I/O | H | V |
| 13 | MR | in | L | V |
| 14 | GND | pwr | — | V |
| 15 | VCC | pwr | — | V |
| 16 | STEP | out | L | V |
| 17 | DIRC | out | H | V |
| 18 | CLK | in | ↑ | V |
| 19 | RD | out | L | V |
| 20 | MO | out | L | V |
| 21 | WG | out | L | V |
| 22 | WD | out | L | V |
| 23 | TR00 | in | L | V |
| 24 | IP | in | L | V |
| 25 | WPRT | in | L | V |
| 26 | DDEN | out | H | V |
| 27 | DRQ | out | H | V |
| 28 | INTRQ | out | H | V |

*Sources: `design/board-inventory.md` §3.7 — the reading, its tags and its caveats.*

## 9. U203 — MFP 68901, 48-pin DIP (C025984)

Sheet 2 (printed p60).

> **Correction — 2026-11-28** (`research/standard-parts-implementation.md` §3.1, §9.3). This table previously left
> pins **7, 8, 9, 12, 21 and 46** unresolved and carried a separate "port A/B" block that could not be reconciled.
> The block is **the YM2149's**: its pins sit at `21…14` and `13…6` with the same 1.8 pt number/name offset, on the
> symbol drawn beside this one, and re-read against its own symbol the MFP's six gaps close as `TC` 7, `SO` 8, `SI`
> 9, `N/C` 12, `RESET` 21 and `DTACK` 46. The check is arithmetic: 47 named pins plus the unnamed 12 is 48, which is
> the package. The 68901's §8.1 pin figure prints the same assignment, `NC` included.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | R/W | in | H=read | V |
| 2–6 | RS1 … RS5 | in | H | V |
| 7 | TC | out | — | V |
| 8 | SO | out | — | V |
| 9 | SI | in | — | V |
| 10 | RC | in | — | V |
| 11 | VCC | pwr | — | V |
| 12 | **N/C** | — | — | V (unnamed on the symbol; the package's one free pin) |
| 13 | TAO | out | — | V — no-connect cross (owner, 2026-11-28) |
| 14 | TBO | out | — | V — no-connect cross |
| 15 | TCO | out | — | V — no-connect cross |
| 16 | TDO | out | — | V |
| 17 | XTAL1 | in | 2.4576 MHz | V |
| 18 | XTAL2 | out | 2.4576 MHz | V |
| 19 | TAI | in | ↑ (← `U900` pin 13, `Q7`) | V |
| 20 | TBI | in | ↑ (`DE`) | V |
| 21 | RESET | in | L | V |
| 22–29 | IO0 … IO7 | I/O | H | V |
| 30 | TR | out | — | V |
| 31 | RR | in | — | V |
| 32 | IRQ | out | L | V |
| 33 | IEO | out | L | V |
| 34 | IEI | in | L | V |
| 35 | CLK | in | ↑ (4 MHz, `CLK4`) | V |
| 36 | GND | pwr | — | V |
| 37–44 | D0 … D7 | I/O | H | V |
| 45 | IACK | in | L | V |
| 46 | DTACK | out | L | V |
| 47 | DS | in | L | V |
| 48 | CS | in | L | V |

*Sources: `design/board-inventory.md` §3.8 — the reading, its tags and its caveats.*

## 10. U202 — YM2149, 40-pin DIP (C025983)

Sheet 2. Complete.

`SEL` and `TEST1` are not drawn at all, and both are safe to leave open by the datasheet's own wording: `SEL` "has
pullup resistance, allowing for full pin compatibility with the AY-3-8910 ... when this pin is not connected", so an
undrawn pin means the clock is not divided, and `TEST1` is the part's test output ("do not connect to anything").

Port A is the **control port** on the STE — `IOA0` the floppy side select, `IOA1`/`IOA2` drives 0 and 1, `IOA3`/`IOA4`
the RS-232 `RTS`/`DTR` outputs, `IOA5` the parallel `STROBE` — and port B is the **parallel port's data bus**,
`D0–D7`. Port A's keyboard and joystick reads are the ST-era use; on this board the same pins carry the floppy and
handshake lines, which is why the drive-select diagnostics name PSG pins 19 and 20.

> **Correction — 2026-11-28** (`research/standard-parts-implementation.md` §6.1, §9.4, §9.9). This table previously
> resolved only the ports and called the rest `unverified`; it also read port B as the "controller select / FDD side
> select" byte. The pin numbers now come from the same offset pairing as the MFP's, and the YM2149 datasheet prints
> the same layout. Two things to keep straight: the **clock is the GSTMCU's `CLK2` at 2 MHz**, not `Y200` (§2.3's
> crystal row is corrected with it), and the **`A8`/`A9` numbering is the redraw's, not the datasheet's** — the
> owner read the straps on 2026-11-28 (`24 → VCC`, `25 → VSS`), and that is what a working machine requires, because
> the datasheet's own select programme is `A8` = 1 / `A9` = 0 and a swapped strap would leave the PSG's data bus
> high-impedance. The datasheet's figure prints `25 A8`, and is the suspect
> (`research/standard-parts-implementation.md` §9.4).

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | VSS | pwr | — | V |
| 2, 5 | N/C | — | — | — (not drawn) |
| 3 | ANALOG CHANNEL B | out | — | V |
| 4 | ANALOG CHANNEL A | out | — | V |
| 6–13 | IOB7 … IOB0 | I/O | H | V |
| 14–21 | IOA7 … IOA0 | I/O | H | V |
| 22 | CLOCK | in | 2 MHz (`CLK2`) | V |
| 23 | RESET | in | L | V |
| 24 | A8 | in | tied high (`VCC`) | V — owner read 2026-11-28 |
| 25 | A9 | in | tied low (`VSS`) | V — owner read 2026-11-28 |
| 26 | SEL | in | H (pull-up; clock not divided) | U — not drawn on the symbol |
| 27 | BDIR | in | H | V |
| 28 | BC2 | in | H (tied to VCC) | U (not paired; wired per Hatari's table) |
| 29 | BC1 | in | H | V |
| 30–37 | DA7 … DA0 | I/O | H | V |
| 38 | ANALOG CHANNEL C | out | — | V |
| 39 | TEST1 | — | — | U — not drawn on the symbol |
| 40 | VCC | pwr | — | V |

*Sources: `design/board-inventory.md` §3.9 — the reading, its tags and its caveats.*

## 11. U200 / U201 — 6850 ACIA, 24-pin DIP (C025985)

Sheet 2. Complete, and in scope: `U201` is the **keyboard** ACIA (the field manual's keyboard test checks for 500 kHz
on its pin 3), `U200` is MIDI.

> **Correction — 2026-11-28** (`research/standard-parts-implementation.md` §5.1). §6.4's note that the 6850 rows
> could not be paired is closed: the rows are readable once the offset is taken **per symbol edge** (1.8 pt along
> the pin axis, 8.3 pt across it), and the result is the datasheet's DIP-24 assignment on all 24 pins. Both ACIAs'
> `IRQ` outputs meet at `GPIP4`, which is why the MFP's channel 6 names the pair rather than either chip.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | GND | pwr | — | V |
| 2 | RXD | in | — | V |
| 3 | RXC | in | ↑ (500 kHz) | V |
| 4 | TXC | in | ↑ (500 kHz) | V |
| 5 | RTS | out | L | V |
| 6 | TXD | out | — | V |
| 7 | IRQ | out | L (open drain) | V |
| 8, 10 | CS0, CS1 | in | H | V |
| 9 | CS2 | in | L | V |
| 11 | RS | in | H = data | V |
| 12 | VCC | pwr | — | V |
| 13 | R/W | in | H = read | V |
| 14 | E | in | ↑ | V |
| 15–22 | D7 … D0 | I/O | H | V |
| 23 | DCD | in | L | V |
| 24 | CTS | in | L | V |

*Sources: `design/board-inventory.md` §3.10 — the reading, its tags and its caveats.*

## 12. U302 — 74LS245 octal transceiver, 20-pin

Sheet 3. Standard pinout; the extracted rows confirm it (A-side pins 2–9, B-side pins 11–18, `DIR` on 1, `/OE` on 19).
**Corrected 2026-11-30 (#116):** this note listed a mixed pin set that double-counted 11–17 against the table's own
ranges.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | DIR | in | H = A→B | V |
| 2–9 | A1 … A8 | I/O | H | V* |
| 10 | GND | pwr | — | V* |
| 11–18 | B8 … B1 | I/O | H | V* |
| 19 | /OE (printed `2OE`) | in | L | V |
| 20 | VCC | pwr | — | V* |

*Sources: `design/board-inventory.md` §3.11 — the reading, its tags and its caveats.*

## 13. U307 — 74LS244 octal buffer, 20-pin

Sheet 3. Drawn as two 4-bit halves with `1OE`/`2OE`; numbers extracted as 2,4,6,8 (1A1–1A4), 11,13,15,17 (2A1–2A4),
outputs 18,16,14,12 and 9,7,5,3. Marked **U** for the individual numbers: the row mixed U302 and U307 columns and the
halves could not be separated with confidence.


*Sources: `design/board-inventory.md` §3.12 — the reading, its tags and its caveats.*

## 14. U403 — MC1377 encoder, 20-pin

Sheet 4. Out of the enumerated set: only `U403` and the part number are legible; the symbol's pins are drawn on a
rotated block and were not extracted. **All pins unverified.**


*Sources: `design/board-inventory.md` §3.13 — the reading, its tags and its caveats.*

## 15. U508 — LMC1992, 28-pin

Sheet 5 (printed p63).

(Left/right serial in-out, treble in-out, bass/volume out — the four-wire serial control interface to the GSTMCU's
`SNDCS`/`SNDIR` lines is on the pins not resolved.)

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 9 | LSI | in | — | V |
| 10 | LTI | in | — | V |
| 11 | LTO | out | — | V |
| 12 | LAO | out | — | V |
| 18 | RAO | out | — | V |
| 19 | RTO | out | — | V |
| 20 | RTI | in | — | V |
| 21 | RSI | in | — | V |

*Sources: `design/board-inventory.md` §3.14 — the reading, its tags and its caveats.*

## 16. U502 / U503 — DAC0802, 16-pin

Sheet 5. Not extracted (rotated symbol block); the sheet shows the two DACs fed from the shifter's `SD0–SD7` and
clocked from `SNDCS`/`SNDIR`. **All pins unverified.**


*Sources: `design/board-inventory.md` §3.15 — the reading, its tags and its caveats.*

## 17. U104 — 555 timer, 8-pin

Sheet 1. Signals legible: `TRG`, `THR`, `DIS`, `OUT`, `RES` (reset), `VCC`, `GND`, plus the `RESET` net. Pin numbers
were extracted as 3→OUT, 6→THR, 7→DIS but the row is incomplete; treat numbers as **U**.

---


*Sources: `design/board-inventory.md` §3.16 — the reading, its tags and its caveats.*

## Where this comes from

1. `design/board-inventory.md` §3.1–§3.16 — the pin list this appendix renders, unchanged.
2. `design/board-inventory.md` §1.5 — what a tag means and how each pin was read.
3. `design/board-inventory.md` §2.1–§2.3 — the designators, house numbers and packages the headings use.
4. `design/board-inventory.md` §6 — the readings still owed, and the crop each one needs.
