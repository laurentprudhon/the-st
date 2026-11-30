# Physical board inventory — Atari 1040STE (CA4003290 family)

Scope: a mature-production Atari 1040STE, CA4003290 board, TOS 1.62, 30-pin SIMMs,
PAL / French Peritel. Serial, MIDI, printer and cartridge are out of scope except where
they share a pin with an in-scope subsystem.

Inventory built bottom-up: manual → packages → pins (`ic.pin`) → nets → subsystems.

---

## 1. Chosen document

### 1.1 Primary document

**Atari STe 520/1040 Computer Field Service Manual**, Atari Corporation part number
**C302481-001 Rev A, August 1991** (81 pages).

| Item | Value |
|---|---|
| File used | `atari-st-hardware/docs/downloads/ste_fsm_1991.pdf` (6.8 MB, 81 pages) |
| Obtained from | `https://jsobola.atari8.info/DEREATARI/atarisch/1040ste_fsm.pdf` |
| Text layer | Yes — the whole manual is retyped, and section 9 schematics are vector redraws |
| Printed vs PDF page | printed page = PDF page − 5 (manual's own note: numbering runs five behind) |
| Assembly covered | PCB sub-assembly **CA400329-101** (`ASSY PCB SUB STE NTSC W/MOD`), schematic **0300780-001** |
| Parts list revision | ASSY **CA400338-201** → **CA400339-201** → **CA400340-111** → **CA400329-101**; dated August 1991 |

**Provenance caveat, stated up front.** This file is not a photographic scan of Atari's
printing. Its cover reads "Updated by jer/eightbitter, May 2017": the body text and parts
list were retyped, and the eight section-9 schematic sheets were **redrawn in a CAD tool
in June 2017** (title blocks read "drawn by jer", 01 June 2017). The drawing content,
reference designators, pin numbers and net names agree with the 1989 factory drawing
wherever both were legible — including the drawing number itself (§1.2) — but a redraw can
carry transcription errors of its own (see §6). Anything that matters is therefore either
cross-checked against the 1989 factory drawing or marked as coming from the redraw only.

Why this is the best available document for a *mature* CA4003290 board: it is the last
service manual Atari published for the STE (1991), it covers the production board
(CA400329-101) rather than the 1989 pre-production drawing, its parts list carries the
production part numbers (C398739-001 DMA, C300589-001 GSTMCU, C300588-001 shifter), and
unlike every scan of this manual it is fully machine-readable, so pin numbers and net names
can be transcribed without guessing.

### 1.2 Secondary / cross-check document

**Atari 1040STE schematic set C300780-001 Rev A**, six A3 sheets, drawn by C./D. Penn,
October 1989, plus **Bill of Material EMR072 Rev 5** (ATMC rev 5 / world rev 14, authorised
09 SEP 1989), assembly `CA400329-0XX` / `SD400329-001`.

| Item | Value |
|---|---|
| File used | `atari-st-hardware/docs/downloads/atari_1040ste_service_manual.pdf` (13 pages) |
| Obtained from | already present in the repository; the file is a German "Circuit Diagram Service" reprint (cover: "Service Manual / 1040STE / PREISGRUPPE 25 / FACH P 1560") |
| Contents | PDF p1 cover; p2–p5 BOM pages 1–4; p6–p11 schematic sheets 1–6; p12 assembly drawing CA400329-1XX sheet 5 of 5 (rev 6, 12/7/89); p13 mechanical parts drawing |
| Resolution | schematic sheets 2468 × 1760 px over an A3 frame ≈ 100 dpi; BOM pages 1760 × 1228 px |
| Text layer | **none** — image-only scan |
| Drawing-number cross-check | the 1991 parts list cites the schematic as **`0300780-001`**; the 1989 title block reads **`C300780-001`** — the same drawing, with the O/0 transcription difference that runs through the whole retyped manual |

This is the *pre-production* drawing: its BOM **lists no 144-pin GSTMCU part at all** (the
BOM runs to item 76 and ends with `-- END --`, so it appears complete — the omission is in
the document, not in my reading), lists a separate 60-pin blitter `C101643` at U101, and
places the 555 timer at U106 rather than U104. It was used only to confirm sheet content and
to date the design; it is **not** the basis of the inventory.

### 1.3 Documents examined and rejected

| File | What it actually is | Why rejected |
|---|---|---|
| `atari_st_field_service_manual.pdf` (repo) | 49-page print of a **WordPress blog archive** ("The Blog Archive of Doom", retrohacks.net-style site). Contains no Atari content at all. | Not a manual. This is the file the repository label implies is the STE field service manual; it must not be used. |
| `atari_520st_1040st_service_manual.pdf` (repo) | 69-page scan, P/N C026118-002 Rev B, Jan 1987 | 520ST/1040ST, not STE |
| `atari_mega_ste_service_manual.pdf` (repo) | 270-page Mega STE manual, section 8 = Mega STE schematics | Different machine; no CA400329 board |

### 1.4 Pages actually read

| Printed page | PDF page | Content |
|---|---|---|
| 52–55 | 57–60 | Section 7 parts list, ASSY CA400329-101 and sub-assemblies |
| 58 | 63 | Section 9 index ("1. CPU, Blitter, ROM, clk … 8. DMA test fixture") |
| 59 | 64 | Sheet 1 — *ATARI 1040STe CPU, BLITTER, ROM and Cartridge* |
| 60 | 65 | Sheet 2 — *Atari 1040STe Input/Output* (PSG, MFP, RS-232, MIDI, parallel) |
| 61 | 66 | Sheet 3 — *ATARI 1040STe 03 DMA FDD CLK* |
| 62 | 67 | Sheet 4 — *Atari STe MCU, SHIFTER and VIDEO* |
| 63 | 68 | Sheet 5 — *ATARI 1040ST STEREO SOUND, JOYS and PADS* |
| 64 | 69 | Sheet 6 — *ATARI 1040STe RAM* |
| 65 | 70 | Sheet 7 — *Atari STe Power Supply Mitsumi SR98 CA070086-002* |
| — | 71 | Sheet 8 — DMA test fixture (out of scope, not read beyond its title) |

Cross-check pages read from the 1989 scan: BOM pages 1–4 (PDF p2–p5), schematic sheets 1–6
(PDF p6–p11) at reduced fidelity, title blocks only for sheets 2–6.

### 1.5 How pins were read, and what "verified" means

The 1991 sheets are vector drawings: every pin number, pin name and net label is a text
object with coordinates. Pins were extracted by pairing pin-number text with the pin-name
text lying 1.8 pt to its right on the same edge of a symbol, and the pairing was accepted
only when that offset held across the whole pin row (constant `dx = 1.8`, no unresolved
pins). The method was validated on devices whose pinout is fixed and known independently:

* U102/U103 extract to exactly the 27C010 32-pin assignment (A0=12 … A16=2, /OE=24, /CE=22);
* U301 extracts to exactly the WD1772 28-pin assignment (WG=21, WD=22, STEP=16, DIRC=17,
  /WPRT=25, TR00=23, /MO=20, IP=24, /RD=19, DDEN=26, DRQ=27);
* U100 extracts to the 68000 PLCC68 assignment with the characteristic skips at pins
  55/60 (VCC/GND) in the A1–A20 run.

Confidence tags used in §3:

| Tag | Meaning |
|---|---|
| **V** | pin number and pin name both read from the drawing, pairing unambiguous |
| **V\*** | pin number read, but the symbol row was staggered — pin *name* order verified, number position cross-checked against the datasheet-standard part |
| **U** | not legible / not extracted; **no number is asserted** |
| **D** | pin number read from the 600 dpi photographic scan (which has no text layer) and corroborated by an independent check — recorded per §3.4b, where the check is the completeness of a pin run against adjacent `V` pins |

Nothing in §3 or §4 is filled in from memory of what the chip "ought" to have. Where a
signal is obviously present but its pin number could not be resolved, the pin number is
written `unverified`.

**Whole-section limitation.** Sheet 3 (DMA/FDC) and sheet 4 (MCU/shifter) were fully
extractable. Sheet 2 (I/O) was only partly extractable when this inventory was written: the
YM2149's data/control pins and both 6850 ACIAs sit in symbol rows whose pin-name text is
drawn at a different offset, and a single global offset could not pair them. **Updated
2026-11-28:** the offset is per symbol edge, and §3.8–§3.10 are now complete
(`research/standard-parts-implementation.md` §2.2). Sheet 5 (sound) and sheet 6 (RAM) were read at signal level only. A sharper
scan of the 1989 sheets, or the original 1991 D-size plots, would be needed to close the
remaining gaps.

---

## 2. IC list

Every package on the board that carries an active device, from the Section 7 parts list
(ASSY CA400329-101). "Custom" = Atari-proprietary or Atari-programmed part.

### 2.1 Atari custom / programmed parts

| Ref | Drawn on | Part number as printed | Package | Function |
|---|---|---|---|---|
| U400 | sheet 4 (centre) | **C300589-001** IC STE MCU GLUE 144P | 144-pin PGA/PLCC | **GSTMCU** — glue, MMU, DMA arbitration, video timing, DRAM control, pad/pen ADC, blitter control |
| U401 | sheet 4 | **C300588-001** IC STESHFTR 84P NATIONAL | 84-pin PLCC | **GST Shifter** — bitplane shift, palette, DE/BLANK, Microwire controller (the "Super Hi-Res" label on this row was corrected 2026-11-11: no such mode exists on this board, see `research/ste-super-hires.md`) |
| U300 | sheet 3 | **C398739-001** IC DMA CONTL 40P (list prints `0398739-001`) | 40-pin DIP | **DMA controller** — bus arbitration, disk/sound DMA, ACSI |
| U101 | sheet 1 | **C101643** IC ST BLITTER CUSTOM 68 PIN | 68-pin PLCC | **Blitter** (discrete; merged into GSTMCU on later boards) |
| U102 | sheet 1 | **C301163-002** IC TOS ROM 1.62 USA HI STE | 32-pin DIP | TOS 1.62 high ROM |
| U103 | sheet 1 | **C301164-002** IC TOS ROM 1.62 USA LO STE | 32-pin DIP | TOS 1.62 low ROM |
| U202 | sheet 2 | **C025983** IC YM-2149 SOUND 40P | 40-pin DIP | PSG (3 tone + noise + envelope), 2 × 8-bit I/O ports |
| U203 | sheet 2 | **C025984** IC 68901 MFP 48P | 48-pin DIP | MFP: timers, USART, interrupt controller, 8-bit GPIO |
| U200, U201 | sheet 2 | **C025985** IC 6850 ACIA 24P | 24-pin DIP | Two 6850 ACIAs. **One is the keyboard/IKBD link at 7812.5 baud (÷64 of 500 kHz) and is in scope; the other is MIDI at 31250 baud (÷16) and is out of scope.** The parts list labels them "MIDI" and "RS-232", which is wrong on both counts — RS-232 is the MFP's USART, not an ACIA. Which reference is which is unresolved (§6) — **closed 2026-11-28: `U201` is the keyboard ACIA and `U200` is MIDI** (§3.10; Atari's own keyboard diagnostic checks 500 kHz on `U201` pin 3). |
| U208 | sheet 2 | **C025988** IC PC900 PHOTO COUPLER 6P | 6-pin DIP | MIDI input opto-isolator (out of scope) |

### 2.2 Standard parts

| Ref | Part number as printed | Package | Function |
|---|---|---|---|
| U100 | **C398061-001** IC 68000 PLCC 68P | 68-pin PLCC | CPU, 8 MHz, 16-bit data / 24-bit address |
| U301 | **C026028-002** IC 1772 FDD CONTROLLER 28P ST | 28-pin DIP | WD1772 floppy disk controller |
| U206 | **C025986** IC MC1488 RS232C DRIVER 14P | 14-pin DIP | RS-232 line driver (out of scope) |
| U207 | **C101739-001** IC 1489A RS-232C RECEIVER 14P | 14-pin DIP | RS-232 line receiver (out of scope) |
| U403 | **C101001-117** IC MC1377 ENCODER 20 PIN (list prints `01001 17`) | 20-pin DIP | PAL/NTSC RGB→composite encoder (Peritel/modulator path) |
| U508 | **C398058-001** IC LMC1992 28P | 28-pin DIP | Stereo volume/bass/treble + mixer control |
| U502, U503 | **C398057-001** IC DAC0802 16P | 16-pin DIP | 8-bit DAC ×2 — L/R stereo DMA sound |
| U504, U507 | **C398055-001** IC LF347 14P | 14-pin DIP | Quad op-amp — audio output stage |
| U505, U506 | **C398056-001** IC MF4-100 8P | 8-pin DIP | Switched-capacitor low-pass filter (audio) |
| U104 | **C019748** IC 555 TIMER 8P | 8-pin DIP | Reset / power-on delay timer |
| U513, U514 | **C025989** IC LM556 DUAL PRECISION 14P | 14-pin DIP | Dual timer — floppy / ACSI timing, mouse/joystick timing |
| U204, U205 | **C070447** IC TL497A SW REGULATOR 14P | 14-pin DIP | Switching regulator (−12 V rail for RS-232) |
| U210, U305 | **C101609-006** IC 7406 DIP 14P | 14-pin DIP | Hex inverter, open collector — drive stage for FDD/ACSI/IRQ |
| U209 | **C101611-086** IC 74LS86 DIP 14P | 14-pin DIP | Quad XOR — address decode / video combine |
| U211 | **C101611-004** IC 74LS04 DIP 14P | 14-pin DIP | Hex inverter |
| U304, U306 | **C101611-074** IC 74LS74 DIP 14P | 14-pin DIP | Dual D flip-flop — clock/DE pipeline |
| U900 | **C101611-164** IC 74LS164 DIP 14P | 14-pin DIP | 8-bit shift register — the parts list calls it "keyboard/MIDI serialisation"; on later STE revisions it is the **8-stage `SINT`→`TAI` delay** (corrected 2026-11-28, §6.16) |
| U307, U509, U510, U512, U632 | **C101611-244** IC 74LS244 DIP 20P | 20-pin DIP | Octal buffer — address/control buffering |
| U302 | **C101611-245** IC 74LS245 DIP 20P | 20-pin DIP | Octal bus transceiver — data bus buffer |
| U511 | **C101611-373** IC 74LS373 DIP 20P | 20-pin DIP | Octal latch — video/palette address latch |
| U500, U501 | **C300259-374** IC 74F374 DIP 20P | 20-pin DIP | Octal D flip-flop — video shift pipeline |
| U405 | **C101610-257** IC 74S257 DIP 16P | 16-pin DIP | Quad 2:1 mux — RGB/mono video select |
| U405 (sic) | **C300259-257** IC 74F257 DIP 16P | 16-pin DIP | Alternative part for the same location (see §6) |
| U500 (sic) | **C070734-002** IC LM78L82 VOLTAGE REGULATOR 3P | TO-92 | Regulator; the printed location collides with the 74F374 above (see §6) |

### 2.3 Oscillators, crystal, non-IC packages that matter to the inventory

| Ref | Part | Value | Notes |
|---|---|---|---|
| Y200 | C025993 | 2.4576 MHz crystal | **MFP timer clock only** (`XTAL1`/`XTAL2`, pins 17/18). The YM2149's clock is the GSTMCU's `CLK2` net at 2 MHz — **corrected 2026-11-28** (`research/standard-parts-implementation.md` §6.1, §9.1) |
| U303 | C398066-001 | 8.010613 MHz oscillator | 68000 clock (32.042454/4) |
| U402 | C398068-001 | 32.215905 MHz oscillator | NTSC master clock |
| U402 | C398097-001 | 32.084988 MHz oscillator | **Peritel/PAL master clock** — one of the two is fitted, never both |
| U600–U603 | C398063-001 / C398152-001 | 30-pin SIMM sockets on `PCB SIMM 256K x 8 DIP STE` | 4 sockets; 16 × `C0101743-002` DRAM 256K×1 120 ns populate them (1040STE = 2 banks populated). **Correction 2026-11-11** (ticket #31): the 16 parts are **per bank** — 16 × 256K×1 = 512 KB is one 16-bit-wide bank (`CASnL` + `CASnH`), so two banks are 32 parts and the machine's 1 MB. With refresh strobed on both `RAS` lines at once, one row counter (512 rows) serves both banks, which is why 7.8 µs × 512 = 4 ms |
| P100 | C101008-122 | resistor network 1.2 kΩ 9P | pull-ups |
| P101–P103, P500–P502 | C101008-472 | resistor network 4.7 kΩ 9P | bus pull-ups |
| P104, P105, P600 | C070448 | resistor network 10 kΩ 9P | pull-ups |
| S100 | C070119 | push switch | reset |
| VR / U500 | C070734-002 | LM78L82 | regulator (location as printed) |

### 2.4 Connectors (nets leaving the board)

| Ref | Part | Function | In scope? |
|---|---|---|---|
| J100 | C070136 | 6-pin DIN, power in from PSU | yes (power) |
| J103 | C070129 | 6-pin right angle, cartridge | no (shares bus pins) |
| J200, J201 | C070033 | 8-pin DIN ×2 — MIDI in/out | no |
| J202 | C070132-002 | DB-25 — printer | no |
| J203 | (D-25 female) | RS-232 serial | no |
| J301 | C070130-002 | DB-19 — ACSI hard disk | yes (disk) |
| J302 | CA070023-009 | 4-pin cable, FDD power | yes (disk) |
| J303 | CA070024 | 34-pin flat cable, FDD data | yes (disk) |
| J306 | C070131 | 14-pin DIN — external floppy | yes (disk) |
| J304 | — | external FDD control header | yes (disk) |
| J500, J501 | C398066-001 (as printed) | DB-15 — joystick/paddle ports 0 and 1 | yes (controllers) |
| J502, J503 | C398065-001 | phono jacks — audio L/R | yes (sound) |
| J600 | C070136 | 13-pin DIN — monitor/Peritel | yes (video) |

---

## 3. Pin list

Format: `Uxxx.PIN` — pin number, signal name as printed, direction, active level.
Direction and active level are properties of the **device pin** (from the manual's symbol
and the part's own datasheet behaviour), not of the net.

### 3.1 U100 — MC68000, PLCC68 (C398061-001)

Sheet 1 (printed p59). Every pin whose number could be paired is tagged `V` in the table
below; the remainder of the symbol is drawn on staggered rows whose pin numbers could not be
separated, and are listed as `unverified` with no number.
**Corrected 2026-11-30 (#116):** this note said "24 pins … resolved cleanly", a count of the
earliest extraction's rows — the table it introduces carries every paired pin.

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

The 68000's `A1…A20` run is pins 46–67 with gaps at 55 and 60 (VCC and GND), and
`A21…A23` are pins 2–4 — the standard PLCC68 corner assignment.

### 3.2 U101 — ST Blitter, PLCC68 (C101643)

Sheet 1. Discrete blitter, present on this board revision; on later CA4003290 boards the
same function is inside U400 and U101 is not fitted (see §6).

**Read from the drawing, 2026-11-28.** The service manual's sheet 1 is a *vector* page whose text layer
carries the symbol's own pin numbers and names, and the owner read the arbitration block off a 600 dpi crop to
confirm the alignment (`design/emulator-limitations.md` B4). Every named row below is `V`.
**Corrected 2026-11-30 (#116):** this note said "the table above", and claimed every row `V` — the table is
below, and its last row is the eight pins the symbol leaves unnamed.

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

`derived` Sixty names on a 68-pin part leaves **eight unnamed pins**, which is exactly what the published
DOIT_ST pinout calls `N/C` — two independent readings agreeing on the arithmetic. There is **no `CS` and no
`DS`** pin on the symbol: the design's pad ring has `XCS` and `XIDS`, so one of the two is wrong or those pads
are tied off, and that conflict is recorded in `design/emulator-limitations.md` B9 rather than guessed here.

`A1…A23` on the blitter are the *CPU* address bus, not the MAD bus: the blitter is a bus
master that drives addresses onto the system bus through the GSTMCU.

> **Correction — 2026-11-28** (U101 study, `research/blitter-implementation.md` §3.4). The rows this table used
> to carry for pins 19, 21, 23, 24, 25, 26 and 27 — `HALT`, `VMA`, `VPA`, `BERR`, `IPL2`, `IPL1`, `IPL0` — named
> signals this part does not have, and the power, clock and data pins were a 68000 layout. The chip has no
> `HALT`, `VMA`, `VPA` or `IPL*` at all: it does not halt the CPU (it takes the bus from it) and it has no
> interrupt-priority encoder — one `INT`, into the GSTMCU. `BERR` is an **input** and `FC0–FC2` are **inputs**
> the decode uses (driven only while it is master), which is why the old "out" on pin 24 and "in" on 28–30 were
> wrong. The grant relay the old table missed is rows 28/37/29/40 above, and the board's two grant nets —
> `XCPUBG` (CPU → blitter) and `XBLTBG` (blitter → GSTMCU) — are the two segments of that chain.

### 3.3 U102 / U103 — TOS ROM 27C010, 32-pin DIP

Sheets 1. Both devices wired identically; U102 = high half, U103 = low half.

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

Jumper block W102/W103/W104 selects 27C256 / 27C512 / 27C010-27C1001-571000 (sheet 1
"ROM jumper settings", note: *jumpers are shown set for 1 Meg ROMs*).

### 3.4 U400 — GSTMCU, 144-pin (C300589-001)

Sheet 4 (printed p62) of the 1991 set. This is the densest symbol in the set. The vector
extraction below resolved the three staggered pin-number rows on the top edge; the remaining
edges were closed on **2026-11-02** from the 600 dpi photographic scan, and are listed
separately in §3.4b so that the two provenances stay distinguishable.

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

#### 3.4b Pins resolved from the 600 dpi scan (2026-11-02)

Read off the photographic 600 dpi scan (`1040 STE 600dpi.pdf`, gossuin.be), **sheet 5**, where
the GSTMCU is drawn as one symbol with `U400` under it. Note the sheet number differs from the
1991 vector set: in the 600 dpi scan sheet 4 is the WD1772/DMA sheet, so any cross-reference
between the two documents must go by drawing content, not by page number.

Method and why these are `documented` and not `inferred`: the owner read the numbers from the
symbol at print resolution, and the reading was then checked for internal consistency against
pins already extracted by vector from the 1991 sheet — the two bus runs are *complete* between
their anchors except for exactly the non-address pins that already had a `V` number:

* addresses span pins **41–65** (25 numbers) for 23 signals, with the two spare slots occupied by
  `N6850` (48, `V`) and `BINT` (60); anchors read at `A23`=41, `A12`=53, `A6`=59, `A5`=61, `A1`=65;
* data span pins **75–91** (17 numbers) for 16 signals, with the spare slot occupied by `IACK`
  (83, `V`); anchors read at `D15`=75, `D8`=82, `D7`=84, `D0`=91;
* `HDINT` 15 and `FDINT` 16 sit immediately below `DINT` 17 (`V`); `BERR` 23 sits beside `VMA` 24
  and `VPA` 25 (`V`); `HSYNC` 143 falls between `VSYNC` 142 and `VCC` 144 (both `V`); `PAD0X` 94
  through `PAD1Y` 97 end at `PADRST` 98 (`V`).

No pin was assigned twice and no new number collided with a `V` pin. A misread would have had to
break one of those runs, so the ranges are recorded as ranges rather than as 39 individual rows.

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

Still unresolved on this symbol: the `MAL0–MAL9` refresh-counter pins, `CLK` in, the internal-only
`RAM`/`DEV`/`DMA` nets, and the ground pins (drawn but not individually numbered at this scale).

*Correction — 2026-11-21 (U300 study, `research/dma-controller-implementation.md` §4.5).* Rows 15 and 16 are
the wrong way round: `HDINT` and `FDINT` are **inputs** to this chip's interrupt combiner, driven by the ACSI
header's `_IRQ` (`J301.10`) and by the WD1772's `INTRQ` (`U301.28`) — Info-Coach describes them as "the
\*HDINT and FDINT interrupt signal **inputs** that takes the signals coming respectively from the hard disk
controller (HD) and from the floppy disk controller (FD)". Pin 17 `DINT` is the output that leaves the chip:
`*DISKINT`, the NOR of the two, into the MFP's `I05` (GPIP bit 5).

*Note, 2026-11-21 (memory population, now sourced): a stock 1040STE has no motherboard DRAM — four 30-pin
SIMM sockets (`U600`–`U603`) hold 4 × 256 KB, each SIMM being eight 256K×1 devices of the 41256 family
(`HYB41256-12`, `M5M4256P`, `TMS4256`, `HM50256`), 9 address bits split 9/9, so **512 rows per bank** and
32 devices in total. The 41256 refreshes on 256 cycles per 4 ms, which a single-row RAS-only walk of 512
rows must complete inside 8 ms.*

*Note, 2026-11-21: the recovered design (`research/gstmcu-silicon-implementation.md` §3.4, §3.6) has **no
`MAL` net at all**. The chip symbol carries `MAD0`–`MAD9` — the multiplexed DRAM address — and the refresh
counter reaches those ten lines as `RA0`–`RA9` through the ten `MX41` address muxes. So "`MAL0–MAL9`" here
is probably this symbol's name for the same ten pins; worth re-checking against the service manual's drawing
before it is cited as a separate refresh bus.*

### 3.5 U401 — GST Shifter, 84-pin PLCC (C300588-001)

Sheet 4. Both edges resolved.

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

> **Correction — 2026-11-11** (ticket #27, `research/ste-super-hires.md`). Pins 29–31 were read as `in`
> from `U400`. They are the **Microwire** link the Shifter *drives into the LMC1992* (MicroWire
> Enable/Data/clocK — ST Magazine n°44 §"The GST Shifter"; the LMC1992's first three pins), so the
> direction is `out`. The same page's §4.2 row carried the error with a "Super Hi-Res" purpose; **no
> Super Hi-Res mode exists on this board** — the name is the TT Shifter's.

> **Correction — 2026-11-21** (U401 study, `research/gst-shifter-implementation.md` §5.3–§5.5). The same
> board article corrects three more rows of this table, and names one of the illegible pins:
>
> * **Pin 33 `SCLK` is an `in`, pin 34 `FCLK` an `out`.** The Shifter receives an 8 MHz clock from its own
>   oscillator on `SCLK` — the article's "only necessary for the management of the sound DMA", verified by
>   pulling it — and generates `FCLK` from it for the sound filters. §4's "`CLK8`/`CLK4`/`CLK2` → `U401.FCLK`"
>   row inherits the same error.
> * **Pins 19 `LD` and 20 `HD` are `out`.** They are the two latch strobes the Shifter drives to the `74F374`s
>   that split its 8-bit sound bus into a channel each ("transmitted obviously by Shifter (pins 19 and 20)").
> * **Pin 73 is `LOWP`, and unused** on this board; **pin 51 `COLOR` is a colour-clock output (NTSC) for the
>   modulator stage**, not a colour/mono mode select, and not composite video.
>
> The rows above are left as transcribed; the article's readings are the ones the study used, and the
> manual's sheet 4 settles them if anybody re-reads it at 600 dpi.

### 3.6 U300 — DMA controller, 40-pin DIP (C398739-001)

Sheet 3 (printed p61). Every pin numbered; the corrections below qualify three of the direction cells.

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

> **Correction — 2026-11-21** (U300 study, `research/dma-controller-implementation.md` §3.1, §5.1). Three
> direction cells above are the *peripheral's* eye view, and the nets say the opposite:
>
> * **`FDRQ` (21) and `HDRQ` (23) are inputs.** `FDRQ` is wired to the WD1772's `DRQ` (`U301.27`), which the
>   datasheet calls "this active high **output**", and the ACSI `_DRQ` "is driven by the peripheral with an open
>   collector output". Two chips cannot both drive a net.
> * **`ACK` (37) is an output**, the host's acknowledge of a byte: Atari's own guide says the handshake happens
>   "with the host asserted _ACK signal and the peripheral controller asserted _DRQ signal".
>
> The rest of the column stands (`FDCS`, `HDCS`, `CR/W`, `CA1`, `CA2` and `RDY` are outputs).
>
> Two consequences for the rows that are *not* in this table: the three address bytes are **not in this
> package** — `$FF8609/0B/0D` are the GSTMCU's 24-bit DMA counter (its sheet 16, `DMAH/DMAM/DMAL`), decoded by
> `U400`, while `U300` sees only `A1` and drives no address line at all — and `U301.28` is named by the WD1772
> datasheet as **`INTRQ`**, the command-complete output that resets on a status read, not "a supply/test pin".

### 3.7 U301 — WD1772 FDC, 28-pin DIP (C026028-002)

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

### 3.8 U203 — MFP 68901, 48-pin DIP (C025984)

Sheet 2 (printed p60).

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

> **Correction — 2026-11-28** (`research/standard-parts-implementation.md` §3.1, §9.3). This
> table previously left pins **7, 8, 9, 12, 21 and 46** unresolved and carried a separate
> "port A/B" block that could not be reconciled. The block is **the YM2149's**: its pins
> sit at `21…14` and `13…6` with the same 1.8 pt number/name offset, on the symbol drawn
> beside this one, and re-read against its own symbol the MFP's six gaps close as `TC` 7,
> `SO` 8, `SI` 9, `N/C` 12, `RESET` 21 and `DTACK` 46. The check is arithmetic: 47 named
> pins plus the unnamed 12 is 48, which is the package. The 68901's §8.1 pin figure prints
> the same assignment, `NC` included.

### 3.9 U202 — YM2149, 40-pin DIP (C025983)

Sheet 2. Complete.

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

`SEL` and `TEST1` are not drawn at all, and both are safe to leave open by the datasheet's own
wording: `SEL` "has pullup resistance, allowing for full pin compatibility with the AY-3-8910 ... when
this pin is not connected", so an undrawn pin means the clock is not divided, and `TEST1` is the
part's test output ("do not connect to anything").

Port A is the **control port** on the STE — `IOA0` the floppy side select, `IOA1`/`IOA2`
drives 0 and 1, `IOA3`/`IOA4` the RS-232 `RTS`/`DTR` outputs, `IOA5` the parallel
`STROBE` — and port B is the **parallel port's data bus**, `D0–D7`. Port A's keyboard and
joystick reads are the ST-era use; on this board the same pins carry the floppy and
handshake lines, which is why the drive-select diagnostics name PSG pins 19 and 20.

> **Correction — 2026-11-28** (`research/standard-parts-implementation.md` §6.1, §9.4,
> §9.9). This table previously resolved only the ports and called the rest `unverified`;
> it also read port B as the "controller select / FDD side select" byte. The pin numbers
> now come from the same offset pairing as the MFP's, and the YM2149 datasheet prints the
> same layout. Two things to keep straight: the **clock is the GSTMCU's `CLK2` at 2 MHz**,
> not `Y200` (§2.3's crystal row is corrected with it), and the **`A8`/`A9` numbering is the
> redraw's, not the datasheet's** — the owner read the straps on 2026-11-28 (`24 → VCC`,
> `25 → VSS`), and that is what a working machine requires, because the datasheet's own
> select programme is `A8` = 1 / `A9` = 0 and a swapped strap would leave the PSG's data bus
> high-impedance. The datasheet's figure prints `25 A8`, and is the suspect
> (`research/standard-parts-implementation.md` §9.4).

### 3.10 U200 / U201 — 6850 ACIA, 24-pin DIP (C025985)

Sheet 2. Complete, and in scope: `U201` is the **keyboard** ACIA (the field manual's
keyboard test checks for 500 kHz on its pin 3), `U200` is MIDI.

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

> **Correction — 2026-11-28** (`research/standard-parts-implementation.md` §5.1). §6.4's note that the 6850 rows could not be paired is closed: the rows are readable once the offset is taken **per symbol edge**
> (1.8 pt along the pin axis, 8.3 pt across it), and the result is the datasheet's DIP-24
> assignment on all 24 pins. Both ACIAs' `IRQ` outputs meet at `GPIP4`, which is why the
> MFP's channel 6 names the pair rather than either chip.

### 3.11 U302 — 74LS245 octal transceiver, 20-pin

Sheet 3. Standard pinout; the extracted rows confirm it (A-side pins 2–9, B-side pins 11–18,
`DIR` on 1, `/OE` on 19). **Corrected 2026-11-30 (#116):** this note listed a mixed pin set that
double-counted 11–17 against the table's own ranges.

| Pin | Signal | Dir | Active | Tag |
|---|---|---|---|---|
| 1 | DIR | in | H = A→B | V |
| 2–9 | A1 … A8 | I/O | H | V* |
| 10 | GND | pwr | — | V* |
| 11–18 | B8 … B1 | I/O | H | V* |
| 19 | /OE (printed `2OE`) | in | L | V |
| 20 | VCC | pwr | — | V* |

### 3.12 U307 — 74LS244 octal buffer, 20-pin

Sheet 3. Drawn as two 4-bit halves with `1OE`/`2OE`; numbers extracted as 2,4,6,8 (1A1–1A4),
11,13,15,17 (2A1–2A4), outputs 18,16,14,12 and 9,7,5,3. Marked **U** for the individual
numbers: the row mixed U302 and U307 columns and the halves could not be separated with
confidence.

### 3.13 U403 — MC1377 encoder, 20-pin

Sheet 4. Out of the enumerated set: only `U403` and the part number are legible; the
symbol's pins are drawn on a rotated block and were not extracted. **All pins unverified.**

### 3.14 U508 — LMC1992, 28-pin

Sheet 5 (printed p63).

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

(Left/right serial in-out, treble in-out, bass/volume out — the four-wire serial control
interface to the GSTMCU's `SNDCS`/`SNDIR` lines is on the pins not resolved.)

### 3.15 U502 / U503 — DAC0802, 16-pin

Sheet 5. Not extracted (rotated symbol block); the sheet shows the two DACs fed from the
shifter's `SD0–SD7` and clocked from `SNDCS`/`SNDIR`. **All pins unverified.**

### 3.16 U104 — 555 timer, 8-pin

Sheet 1. Signals legible: `TRG`, `THR`, `DIS`, `OUT`, `RES` (reset), `VCC`, `GND`, plus the
`RESET` net. Pin numbers were extracted as 3→OUT, 6→THR, 7→DIS but the row is incomplete;
treat numbers as **U**.

---

## 4. Connection list

Nets that join two or more pins. Power (`VCC`, `+5 V`, `+12 V`, `−12 V`, `GND`) is excluded.
"off-board" marks a net that leaves the PCB through a connector.

Notation: `Uxxx.NN` — pin. Where one endpoint's pin number is unverified the IC is given
without a pin (`U400.HSYNC`).

### 4.1 CPU and system bus (sheet 1)

| Net | Endpoints | Notes |
|---|---|---|
| D0–D15 | U100.21…6 · U101.5…1,68…58 · U300.4…19 · U203.37…44 (D0–D7) · U102/U103.13,14,15,17,18,19,20,21 · U302 (A/B side) | buffered onto the peripheral bus by U302 |
| A1–A20 | U100.46–54, 56–59, 61–67 · U101.32–51, 53–55 · U401.17…12 (A1–A6) · U102/U103 (A0–A16) | A21–A23: U100.2–4 only (ROM/decoder) |
| A21, A22, A23 | U100.2, U100.3, U100.4 · U101 (A21–A23 present on the blitter symbol) | |
| AS / LDS / UDS | U100.23, .25, .24 · U400.AS/.LDS/.UDS · U101 | nets `XAS`, `XLDS`, `XUDS` in the 1989 drawing |
| R/W | U100.26 · U400.R/W · U300.1 · U301.2 · U401.10 | |
| DTACK | U100.27 · U400.DTACK · U101.10 | |
| BERR | U100.38 · U400.BERR · U101.24 | |
| FC0/FC1/FC2 | U100.45, .44, .43 · U400.FC0–2 · U101.30, .29, .28 | function-code lines, decode to `CMPCS`/`FCS` |
| IPL0/IPL1/IPL2 | U400.33, .34, .35 · U100.28, .29, .30 | interrupt priority, **driven by the GSTMCU alone**. The MFP has no IPL pins: it raises `IRQ` (U203.32) into the GSTMCU, which combines it with VBL (level 4) and HBL (level 2) and drives the highest asserted level (MFP = 6). Corrected 2026-11-05 from the 68901 pin table (§3.8, pin 32 `IRQ`, 33 `IEO`, 34 `IEI`, 45 `IACK`) — the earlier note "driven by MFP + GSTMCU" was wrong |
| IACK | U400.83 · U203.45 · U200/U201 | interrupt acknowledge chain |
| VPA / VMA | U400.25 · U100 · U101.23, .21 | MFP auto-vector / 6800 peripheral cycle |
| BR / BG / BGACK | U400.29, .28, .27, .26 · U100 (unverified pins) · U101.30 (`BR`), .28 (`BGI`), .37 (`BGO`), .29 (`BGACK`), .40 (`BGKI`) | the grant chain: request and acknowledge **wired-OR**, the grant point to point. **Corrected 2026-11-28** (book 2.3, from `design/emulator-limitations.md` B4 and `research/blitter-implementation.md` §3.4): this row used to carry `U101.13, .11`, which are `D13` and `D11`; the blitter's grant pads are the five above |
| CLK (8 MHz) | U303 (8.010613 MHz osc) → U100.34 · U400.CLK · U300.39 · U401.53 | the same oscillator's net is `SCLK` (below), so the CPU, the DMA, the Shifter's sound divider and the FDC share one 8 MHz clock |
| SCLK | U303 → U401.33 (in) · **U301.18 (`CLK`)** | 8.010613 MHz. **Added 2026-11-28**: the FDC's clock, owner-traced on sheet 3 (`research/standard-parts-implementation.md` §4.2) |
| CLK8 / CLK4 / CLK2 | U400.3, .4, .5 → U401.FCLK, U300, MFP | divided pixel clocks |
| KHZ500 | U400.6 → the two 6850 ACIAs' `RXC`/`TXC` (and the floppy's timing) | 500 kHz reference. **Corrected 2026-11-28**: it does *not* reach the MFP — `TAI` is the delayed `SINT` and `TBI` is `DE` (`research/standard-parts-implementation.md` §3.1, §5.3) |
| ROM0–ROM6 | U400.13, .12, .11, .10, .9, .8, .7 → U102.CE / U103.CE and the ROM jumper block | chip-select/segment decode |

### 4.2 RAM access, refresh and video fetch (sheets 1, 4, 6)

| Net | Endpoints | Notes |
|---|---|---|
| MAD0–MAD9 | U400.110–119 → SIMM sockets U600–U603 (address pins) | multiplexed row/column address to the DRAMs |
| RAS0 / RAS1 | U400.127, .124 → SIMM bank 0 / bank 1 | row address strobe per bank |
| CAS0L / CAS0H | U400.125, .126 → SIMM bank 0 low/high byte | |
| CAS1L / CAS1H | U400.122, .123 → SIMM bank 1 low/high byte | |
| WE | U400.121 → SIMM sockets | write enable, common to both banks |
| MWE / MWD / MWK | U401.29, .30, .31 → U508 (LMC1992) | the **Microwire** link: MicroWire Enable (active low), Data, and bit clocK, driving the LMC1992's volume/tone registers. **Correction 2026-11-11** (ticket #27, `research/ste-super-hires.md`): this row previously read `← U400` and "shifter memory write path for Super Hi-Res" — the direction is out of the Shifter, and there is no Super Hi-Res mode on this board |
| MD0–MD15 | U401.56–71 | video data from RAM to shifter (16-bit fetch) |
| DE | U400.141 → U401.54 **and U203.20 (`TBI`)** | display enable, gates the video fetch slot; the MFP's Timer B input carries the same net (owner's read of sheet 2, 2026-11-28 — §6.15 now closed) |
| BLANK | U400.140 → U403 / video output stage | blanking |
| HSYNC / VSYNC | U400.142 (VSYNC, V) · U400.HSYNC (U) → U403 and J600 | off-board at J600 |
| LATCH | U400.131 → U511 (74LS373) / palette latch | |
| SLOAD | U400.106 → U401.LOAD (37) | shifter load |
| SREQ | U401.36 → U400.107 | shifter request for a fetch slot |
| SCLK | U401.33 | shifter clock out |

### 4.3 Video output (sheets 4, 5)

| Net | Endpoints | Notes |
|---|---|---|
| R0–R3, G0–G3, B0–B3 | U401.41–38, .45–42, .49–46 → U405 (74S257) → U403 (MC1377) | 12-bit RGB, 4096 colours |
| MONO | U401.50 → U405 | mono monitor select |
| COLOR | U401.51 | colour/mono mode select |
| PD0–PD15 | U401.78–84, .1–9 | palette / pixel data path to the 74F374 pipeline (U500/U501) and U511 |
| HSYNC/VSYNC → J600 | U400 → J600 pins 9/10 region | **off-board**, 13-pin DIN monitor/Peritel |
| AUDIO L / R | U508 → J502 / J503 | **off-board**, phono jacks |

### 4.4 Sound (sheets 2, 5)

| Net | Endpoints | Notes |
|---|---|---|
| SNDCS | U400.19 → U508, U502/U503 | sound chip select (PSG or DMA DACs) |
| SNDIR | U400.18 → U508 | LMC1992 serial data/clock direction |
| SD0–SD7 | U401.28…21 → U502/U503 (DAC0802) and U202 (YM2149 data) | 8-bit sound sample bus |
| IOA0–IOA7 | U202.21…14 → floppy side/drive selects, RS-232 `RTS`/`DTR`, printer `STROBE` | **corrected 2026-11-28** (`research/standard-parts-implementation.md` §6.1, §9.9): port A is the control port on this board; the keyboard/joystick matrix is the ST-era use of the same pins |
| IOB0–IOB7 | U202.13…6 → the parallel port's data lines `D0`–`D7` | corrected 2026-11-28 with the row above |
| ACC | U202.38 | A/D converter input (paddles) |

### 4.5 Disk and storage (sheet 3)

| Net | Endpoints | Notes |
|---|---|---|
| FCS | U300.3 ← U400.136 | DMA chip select from GSTMCU |
| FDCS / FDRQ | U300.22, .21 → U301.1 (CS), U301.27 (DRQ) | FDC chip select and DMA request |
| CD0–CD7 | U300.36…29 ↔ U301.12…5 (DAL7…DAL0) | DMA data bus FDC↔DMA |
| CR/W | U300.25 ↔ U301.2 (R/W) | |
| CA1 / CA2 | U300.26, .27 → U301.4, .3 (A1, A0) | register address |
| RDY | U300.38 → U400.135 | DMA ready/status |
| DCYC | U400.138 → U300 | DMA cycle acknowledge |
| HDCS / HDRQ | U300.24, .23 → J301 (DB-19 ACSI) | **off-board** hard disk DMA |
| ACK | U300.37 ← J301 | **off-board** |
| STEP / DIRC / WG / WD / MO / RD / DDEN | U301.16, .17, .21, .22, .20, .19, .26 → J303 (34-pin) and J306 (14-pin DIN) | **off-board** drive control |
| TR00 / WPRT / IP | U301.23, .25, .24 ← J303/J306 | **off-board** drive status |
| MR | U301.13 ← reset circuit | |
| SCLK | U303 → U301.18 (`CLK`) | the FDC's 8 MHz clock; 0.13% above the datasheet's window and absorbed by MFM's self-clocking (2026-11-28) |
| FDD POWER | J302 | **off-board**, 4-pin |

### 4.6 Controllers (sheets 2, 4, 5)

| Net | Endpoints | Notes |
|---|---|---|
| JOYAH / JOYAL / JOYWE / JOYWL | U400.99, .100, .101, .102 → J500/J501 via 74LS244 (U509/U510) | **off-board** DB-15 joystick ports |
| BUTTON | U400.103 ← J500/J501 fire buttons | **off-board** |
| PEN | U400.PEN ← light pen / J500 pin 4 | **off-board** |
| PAD0X / PAD0Y / PAD1X / PAD1Y | U400 → 74LS244 → J500/J501 | analogue paddle inputs into the GSTMCU ADC |
| PADRST | U400.98 | paddle/pad reset |
| IOA0–IOA7 | U202.21…14 ↔ floppy selects, `RTS`/`DTR`, `STROBE` | see §4.4's correction: port A is the control port on the STE |

### 4.7 System coordination, reset, power

| Net | Endpoints | Notes |
|---|---|---|
| RESET | U104 (555) → through the reset network to U400, U100, U301.MR (13) and U203; also S100 | active low; the exact fan-out beyond the 555 output is drawn partly as net labels and is not fully traceable in this redraw |
| MFPCS | U400.MFPCS → U203.48 (CS) | active low |
| CMPCS | U400.139 → (68000 shadow / cartridge) | out-of-scope consumer, listed for completeness |
| N6850 | U400.48 → U200/U201 (ACIA CS) | out of scope, shares a GSTMCU pin |
| DINT | U400.17 → MFP / 68000 interrupt | disk interrupt |
| FDINT / HDINT | U400 → IPL chain | floppy / hard-disk interrupt |
| BINT / SINT | U400 → blitter interrupt / sound interrupt | |
| EINT3 / EINT5 / EINT7 | U400.30, .31, .32 | MFP external interrupt inputs (parallel/serial/MIDI) |
| TEST | U400.TEST | factory test, tied inactive |

---

## 5. Subsystem grouping

Each IC and net assigned once. Where a part serves two subsystems it is assigned to the one
that owns its pins, with the secondary use noted.

### 5.1 Video

ICs: **U401** (GST Shifter), **U403** (MC1377 encoder), **U405** (74S257 RGB/mono mux),
**U500/U501** (74F374 pixel pipeline), **U511** (74LS373 palette latch),
**U304/U306** partly (DE/LOAD pipeline), **U209** partly (video combine gate).

Nets: `MD0–MD15`, `PD0–PD15`, `SD0–SD7` (shared with sound), `R0–R3/G0–G3/B0–B3`,
`MONO`, `COLOR`, `DE`, `BLANK`, `HSYNC`, `VSYNC`, `SLOAD`, `SREQ`, `SCLK`, `FCLK`, `LATCH`,
`MWE`, `MWD`, `MWK`, `J600` (monitor/Peritel, off-board).

### 5.2 Sound

ICs: **U202** (YM2149), **U508** (LMC1992), **U502/U503** (DAC0802), **U504/U507** (LF347),
**U505/U506** (MF4-100 filters), **U513/U514** partly (LM556 used for the audio/paddle
timing? — assigned to disk/controllers, see §6).

Nets: `SNDCS`, `SNDIR`, `SD0–SD7`, `LSI/LTI/LTO/LAO/RAO/RTO/RTI/RSI`, `ACC`,
`AUDIO L/R` → J502/J503 (off-board).

### 5.3 Disk / storage

ICs: **U300** (DMA controller), **U301** (WD1772), **U305** (7406 drive buffers),
**U307** (74LS244, ACSI data), **U302** (74LS245, data bus side), **U513/U514** (LM556 —
floppy/ACSI timing).

Nets: `FCS`, `FDCS`, `FDRQ`, `CD0–CD7`, `CR/W`, `CA1`, `CA2`, `RDY`, `DCYC`, `HDCS`,
`HDRQ`, `ACK`, `STEP`, `DIRC`, `WG`, `WD`, `MO`, `RD`, `DDEN`, `TR00`, `WPRT`, `IP`, `MR`,
plus `J301`, `J302`, `J303`, `J304`, `J306` (all off-board).

### 5.4 Controllers

ICs: **U400** (GSTMCU joystick/paddle/pen ADC and port logic), **U509/U510/U512** (74LS244),
**U202** (YM2149 port A/B), **U632** (74LS244), **U513/U514** partly.

Nets: `JOYAH`, `JOYAL`, `JOYWE`, `JOYWL`, `BUTTON`, `PEN`, `PAD0X/PAD0Y/PAD1X/PAD1Y`,
`PADRST`, `IOA0–IOA7`, `IOB0–IOB7`, plus `J500`/`J501` (off-board).

### 5.5 Power / reset

ICs: **U104** (555 reset timer), **U204/U205** (TL497A switching regulators),
**LM78L82** regulator, PSU (sheet 7, Mitsumi SR98 CA070086-002), **U513/U514** partly
(power-fail timing).

Nets: `RESET`, `POWER` (J100, off-board), `+5 V`, `+12 V`, `−12 V`, `GND` (excluded from
§4).

### 5.6 RAM access and refresh

ICs: **U400** (MMU/refresh/RAS-CAS generation), the 16 DRAMs and 4 SIMM sockets
**U600–U603**, **U101** partly (blitter writes through the same path).

Nets: `MAD0–MAD9`, `RAS0/RAS1`, `CAS0H/CAS0L/CAS1H/CAS1L`, `WE`, `MWE/MWD/MWK`.

### 5.7 CPU and buses

ICs: **U100** (68000), **U101** (blitter, bus master), **U302** (74LS245 data buffer),
**U307** (74LS244 address/control buffer), **U102/U103** (TOS ROMs), **U209** (74LS86
decode), **U210/U305** (7406 open-collector drives).

Nets: `D0–D15`, `A1–A23`, `AS/LDS/UDS`, `R/W`, `DTACK`, `BERR`, `FC0–FC2`, `VMA/VPA`,
`BR/BG/BGACK`, `CLK`, `ROM0–ROM6`.

### 5.8 System coordination

ICs: **U400** (GSTMCU — decode, clocks, interrupts, bus arbitration), **U203** (MFP —
timers, interrupt controller), **U900** (74LS164 keyboard/MIDI serialiser),
**U200/U201** (ACIAs — out of scope, share `N6850`).

Nets: `MFPCS`, `CMPCS`, `DINT`, `FDINT`, `HDINT`, `BINT`, `SINT`, `IPL0–IPL2`, `IACK`,
`EINT3/EINT5/EINT7`, `CLK8/CLK4/CLK2`, `KHZ500`, `N6850`, `TEST`.

**Out of scope but sharing pins:** `N6850` (U400.48), `CMPCS` (U400.139), `EINT3/5/7`
(parallel, serial and MIDI interrupt inputs), the cartridge bus on `J103`, and **the MIDI 6850 ACIA** —
the *keyboard* 6850 shares `N6850` but is in scope, since the machine cannot be typed on without it.
These are listed only because they occupy in-scope GSTMCU pins.

---

## 6. Open questions

1. **The redrawn schematics are a 2017 CAD redraw, not Atari artwork.** Everything above
   comes from that redraw except the parts list, which is a retyped transcript of Atari's.
   A pin-level check against a photographic scan would be worth doing for the GSTMCU
   before any emulator depends on pin numbers.
2. **U400's bottom-edge pin numbers — resolved 2026-11-02.** The 600 dpi scan settles them:
   the CPU bus (`AS` 67, `LDS` 68, `UDS` 69, `R/W` 70, `DTACK` 71, `BERR` 23, `RESET` 66,
   `VMA` 24, `TEST` 74), `D0–D15` on pins 75–91, `A1–A23` on pins 41–65, the pad/pen ADC pins
   94–97 plus `PEN` 137, and the interrupt outputs 15/16/60/105 are now numbered — see §3.4b.
   Still open on this symbol: `MAL0–MAL9`, `CLK`, and the individual ground pins.
3. **`HSYNC` on U400 — resolved 2026-11-02: pin 143.** The earlier extraction produced 146,
   which does not exist on a 144-pin package; the 600 dpi scan shows `HSYNC` at 143, between
   `VSYNC` (142) and `VCC` (144), which is where the symbol draws it.
4. **YM2149 data/control pins and both 6850 ACIA pin numbers — resolved 2026-11-28.** The
   rows are readable: the number/name offset is per symbol *edge* (1.8 pt along the pin axis,
   8.3 pt across it), and a single global offset is what produced duplicates. §3.9 and §3.10
   now carry the complete tables; `research/standard-parts-implementation.md` §2.2 has the
   recipe and §5.1 the 6850's.
5. **Designator disagreements between the two documents:**
   * 555 timer: **U104** in the 1991 parts list and on the 1991 sheet 1, **U106** in the
     1989 BOM.
   * 74LS164: **U900** (1991) vs **U211** (1989).
   * Blitter: 1989 BOM calls it `C101643 IC ST BLITTER CUSTOM 60PIN` at U101; the 1991
     list calls it `C101643 IC ST BLITTER CUSTOM 68 PIN` at U101. The package is a 68-pin
     PLCC socket, so 68 is right and "60PIN" is the 1989 list's error.
   * 74LS244 vs 74LS266: the 1989 BOM reads `C101611-266 IC 74LS266 OCTAL TRI-STATE 20P`
     at U307,509,510,512,632; the 1991 list reads `C101611-244 IC 74LS244 DIP 20P` at the
     same locations. 74LS244 is a 20-pin octal buffer, 74LS266 is a 14-pin quad XOR — the
     pin count in the description proves **74LS244** is correct.
6. **Two part numbers share location U405** in the 1991 list (`C101610-257` 74S257 and
   `C300259-257` 74F257) and the LM78L82 regulator is printed at **U500**, which is also a
   74F374. These look like transcription errors in the retyped parts list; the drawing
   shows one 74S257-type mux at U405 and the regulator elsewhere.
7. **The 1989 BOM has no GSTMCU at all**, and no separate entry for the 144-pin chip; the
   part (`C300589-001`) appears only in the 1991 list. Anyone reconstructing the board from
   the 1989 document alone would conclude the STE has no GSTMCU, which is why the 1991
   manual was chosen as primary.
8. **Blitter population.** The parts list and sheet 1 include a discrete blitter at U101;
   the board-generation note in `02-atari-ste-hardware-overview-for-emulation.md` §1.2 says
   later CA4003290 boards drop it and fold the function into the GSTMCU. This inventory
   describes the **with-blitter** population. A no-blitter board differs in exactly one
   package (U101) and its artefact nets; the GSTMCU pinout is unchanged as far as this
   drawing shows.
9. **Part-number OCR damage in the 1991 list** (it is a retyped document with visible OCR
   artefacts): `0398739-001` for the DMA (should be `C398739-001`), `01001 17` for the
   MC1377, `IC ST GLITTER` for BLITTER, `0398088`-style splits in the oscillator rows.
   Numbers in §2 are given as printed, with the obvious corrections noted.
10. **RAM population is not fixed by the board.** 520STE = one bank (2 SIMMs), 1040STE =
    two banks. The inventory lists four sockets because the PCB has four; which are
    populated is a configuration question, not a board-revision question.
11. **Peritel vs modulator.** Sheet 1 carries a "Stuffed in NON-Modulator Versions ONLY"
    block (`U402` 32.084988 MHz Peritel oscillator, RF output components) and a
    "Stuffed in PAL systems only" note. For the French Peritel target the 32.084988 MHz
    oscillator is fitted and the 32.215905 MHz NTSC one is not. Parts-list quantities
    cannot distinguish the two variants.
12. **LM556 assignment is uncertain.** U513/U514 appear on sheet 3 (disk) region and on sheet 5
    in the audio/controller area; the two sheets show them in different contexts
    and I could not determine which subsystem each half serves. **Partially resolved 2026-11-01: the
    paddle half is documented** — the service manual's J7 paddle test states that the RC network
    "varies the output pulse of the LM556" and that "the pulse width is measured by the GSTMCU",
    so it belongs to the controller path. The other half is still unattributed.
13. **The two 6850 ACIAs are mislabelled in the 1991 parts list, and resolved here from external
    evidence.** The list calls one "MIDI" and the other "RS-232"; the machine's own register map puts
    the **keyboard ACIA at `$FFFC00`/`$FFFC02`** and the **MIDI ACIA at `$FFFC04`/`$FFFC06`**, both
    clocked from 500 kHz with the keyboard dividing by 64 (7812.5 baud) and MIDI by 16 (31250 baud)
    — so one of the two ACIAs is the IKBD link and **is in scope**. RS-232 is the MFP 68901 USART
    (`$FFFA29` control, `$FFFA2F` data) through the MC1488/1489 drivers U206/U207, and involves no
    ACIA at all. Sources: the ST/STe hardware register listing (AtariForumWiki) and an MC6850
    implementation cross-checked against Hatari's `acia.c`. **Still unresolved:** which of U200/U201
    is the keyboard, because neither the redraw's symbol rows nor the parts list distinguish them
    (§6.4). **Resolved 2026-11-01: U201 is the keyboard ACIA** — the service manual's "Keyboard Not
    Responding" procedure says to verify that pin 3 of U201 carries 500 kHz, and pin 3 of a 6850 is the
    receive clock. U200 is therefore MIDI. See `research/schematic-evidence.md` §4.
14. **Two video/sound handshake labels conflict with the STE hardware article.** The redraw shows
    `SLOAD` (`U400.106`) → `U401.37`, labelled `LOAD`, and `SREQ` (`U401.36`) → `U400.107`; it draws
    `DCYC` (`U400.138`) only towards `U300`. The ST Magazine 44 (1990) STE article describes
    **`SREQ`/`*SLOAD` as the *sound* DMA handshake** (`*SLOAD` being "the counterpart of `*LOAD` used for
    the video") and `*DCYC` as the signal telling the Shifter that fetched video data are available.
    Either the redraw collapsed the two handshakes onto one pair of pins, or it mislabelled them. This
    must be settled from a photographic scan before any pin-level model is built. **Half resolved
    2026-11-01:** the service manual §2.9.4 states that "DCYC strobes data from the display memory
    into the Video Shifter", so `DCYC` is the video strobe and the redraw's single-ended net is
    incomplete: it must fan out to the Shifter as well as to `U300`. `SREQ`/`*SLOAD` remain the
    sound handshake per the ST Magazine article. See `research/schematic-evidence.md` §1.
15. **`DE` reaches the MFP's Timer B input — closed 2026-11-28, the net is drawn.** *Status: the owner traced `U203.20` to the net labelled `DE` on sheet 2; `TAI` (19) goes to `U900` pin 13 (`Q7`).* The original note below is kept for its reasoning. *Atari ST
    Internals* (Abacus, §1.4) states it plainly: "Timer B is used for counting screen lines in
    conjunction with `DE` (Display Enable)". Hatari's MFP pin diagram records the same wiring for every
    machine it models — `TBI : connected to video DE` (ST, STE, TT). The connection list in §4.2 has
    `DE` (`U400.141`) going only to `U401.54`, so either the CAD redraw dropped the MFP branch or it is
    routed under a label the extraction did not pair. **Status: documented at the signal level;**
    the pin is `TBI` 20 (§3.8), and on 2026-11-28 the field manual's own prose joined the two
    witnesses — "Timer B ... external input can be used to count horizontal display lines"
    (`research/standard-parts-implementation.md` §3.1). The net itself is still a `read`. Consequence for the model: one
    `System Control Unit → Timers and events` crossing per display line, which is how the machine counts
    scanlines. (The chip's name was settled on 2026-11-11 — `GLOSSARY.md`, *Timers and events*.)
16. **Two 74LS164 stories do not fit one part — resolved 2026-11-28, in favour of the delay.**
    The parts list has a single 74LS164 at `U900` and calls it "keyboard/MIDI serialisation";
    Hatari's `dmaSnd.c` states what it is on later STE revisions — "the signal to Timer A input is
    now delayed by 8 shifts using a 74LS164 running at 2 MHz, which is equivalent to 32 CPU cycles"
    — and nothing in the keyboard link needs a shift register, because the 6850's `TXD`/`RXD` *are*
    the link. So: **one part, eight stages, the `SINT`→`TAI` path, 4 µs**, and the parts list's
    description is prose rather than a circuit (`research/standard-parts-implementation.md` §7).
    Early STE revisions connect `SINT` to `TAI` directly, so the delay is a *board* fact, not a
    chip one.
17. **U401 pin 34 `FCLK`: the table says `in`, the section's correction says `out`.** The correction
    (2026-11-28) argues that the Shifter receives an 8 MHz clock on `SCLK` and generates `FCLK` for the sound
    filters, so that row should read `out`; the table has not been changed. One crop of pin 34 settles which way
    the arrow points. Until then `book/appendix/A-pin-tables.md` prints both and follows the correction, as its
    §1 says it does.
18. **U401 pin 73: `names illegible` in the table against `LOWP, and unused` in the correction.** A 600 dpi read
    of the symbol at pin 73 decides whether the name is legible and whether it is `LOWP`. Recorded 2026-11-30
    (#116), from the second read of the pin appendix.
