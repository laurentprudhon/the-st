# B — The unknowns

Which questions about this machine can nobody in this repository answer — and what would settle each?

> **In one page.** The register holds **88** questions and **58** of them are not settled: **34** that nobody has
> published and no test in this tree settles, **8** that would need a decapped die, and **16** that are tasks with a
> route already known (7 readings, 7 tests in this tree, 2 value the record's arithmetic already gives). Each row
> here is the register's own: the question, what settles it, and what is already known — no model commentary,
> because that is 4.7's job, and no state word in a column, because the state is the section's. The evidence, the
> adjudication and the dated corrections stay in `design/emulator-limitations.md`, which every section's source line
> names.

## 1. What this appendix is, and how it differs from 4.7

This is the register's non-settled rows, in the register's part order, in the register's own columns — the question,
what settles it, what the record already gives. It exists so that a reader can look up "is this known?" without
opening Part 4, and so that the answer is the same one the register gives: the rows are copied, not summarised, and a
check compares this appendix to the register in both directions. Part 4.7 is the same questions read the other way:
what an open row costs the model, and how a row lands. A row that is settled in the register leaves this appendix in
the same commit — it is not printed here as a question. A row that quotes a ledger id says `ledger 48`: this appendix
cites by path, and Appendix D's §2 is the table those ids point at.

*Sources: `design/emulator-limitations.md` §"How to read an entry" (the states and what each obliges); `book/part-4/4.7-what-we-do-not-know.md` §1 (the split between the two vocabularies); `scripts/check-book-sources.py` check 7.*

## 2. The open rows

**34** rows. None of them can be closed by work in this repository: each needs a board, a scope, a modified machine, a
program the machine runs or a 600 dpi read of a drawing. `open` is the register's word for a question nobody has
published an answer to and no test in this tree settles — a few of these rows would be closed by a 600 dpi read of a
drawing rather than a scope, which the row's own text says.

### The Blitter — `U101` (B8, B9)

| row | question | what settles it, and what is already known |
|---|---|---|
| B8 | What a bus error does to a blit in flight | Cwik's RTL terminates the cycle (`busEnd = !rBerr | !rDtack | !busOe`), and nothing else says anything: no vendor sentence, no forum measurement, and the EmuTOS-devel threads show emulators disagreeing about whether the blitter generates bus errors at all. Recorded, not chased: provoking it needs a cartridge or a hardware fault. |
| B9 | The design's `XCS`/`XIDS` pads against the board's symbol — the symbol has neither | The board's symbol names 60 pins and there is **no `CS` and no `DS`** among them, while the design's pad ring has `XCS` and `XIDS`. So either those pads are tied off on this board (the decode runs from `FC0–2` + address, which is why `FC` is on the symbol at all) or the symbol omits them. A read of pad sheet 11 at 600 dpi shows whether each is an `IPAD`, an `OPAD` or a `TS` driver — and a continuity beep on a board would settle it outright. |

### The System Control Unit — `U400` (G4, G5, G6, G7, G8, G9, G10)

| row | question | what settles it, and what is already known |
|---|---|---|
| G4 | The frame boundary when `top` is rewritten mid-frame | Nobody has published it, the memo does not cover it and no emulator models it (Hatari writes `top` and lets the counter run). A 20-line test program would settle it on hardware; recorded here until then. |
| G5 | The paddle/pen ADC's law | Hatari returns a host-joystick-derived constant; the STE FAQ documents the *range* (`$FF9211`, 8 bits) and not the law; Info-Coach documents the pins. A resistive sweep on a known divider would settle it. Nothing in the model depends on it (the ADC is stubbed). |
| G6 | Does refresh ever lose to `XSRQ` held low indefinitely? | The memo says a held `XSRQ` stops refresh; nobody has published what the machine does when it is held for a frame. Out of reach without cutting a trace; recorded and not chased. |
| G7 | Does the sound counter increment on the grant or on the `SLOAD` load? | The design's RTL increments on grant; the memo latches on `SLOADB`'s rising edge. The two orderings differ by one fetch at a refill boundary and the study records the disagreement rather than picking a branch (`research/gstmcu-silicon-implementation.md` §7 row 2, §8 test 3). The probe: poll `$FF8909/0B/0D` between two refills and correlate with `SLOAD`. |
| G8 | How many of a line's blanking slots a refresh actually takes | The address clock free-runs at 2 µs and the cycles wait for blanking, so the walk is 2.05 ms and the model keeps refresh off the deadline list either way; the count is a bound, not a task (`design/system-control-unit.md` §12). A scope on `RAS0` while `DE` is high counts it. |
| G9 | What `LATCH`'s payload is, and where the ring wraps | `LATCH`'s consumers lie outside both exports, and the ring's spacing is settled while its wrap is not (`research/gstmcu-silicon-implementation.md` §5, §9). A scope on `LATCH` (pin 131) across a line, plus one read of the wrap in the recovered `.DWG` text, would both land. |
| G10 | Which slot position carries a line's first video word — the phase of the free-running slot counter against `DE`'s edge | Nothing prints it: the slot counter free-runs and the window's edge arrives on a different clock, so the alignment exists and nobody has counted it (`research/memory-bus-slots.md` §2 item 1; §7's 2026-11-09 correction answers the intra-line *order* — four words, one per slot, no burst state machine — and not the phase). The model is insensitive by construction: every internal slot inside the window is video's, so a one-slot shift changes no count and no rate. A logic analyser on `DCYC`/`LOAD` against `DE` across one line counts the positions. |

### The Shifter — `U401` (S5, S7, S10)

| row | question | what settles it, and what is already known |
|---|---|---|
| S5 | The ladder's per-bit resistor values | A meter on `U405`'s outputs. Four weighted resistors per channel are established; their values are not, and the model stops at the digital pin, so nothing depends on them. |
| S7 | The sound DMA FIFO's depth (carried as four words from Steem) | `SREQ` is the chip's own output, so software cannot starve the buffer to count its depth: it needs a logic analyser on U401 pin 36 under a frame written to overrun, or a franker reading of the reconstruction's own comment (which argues only that two words is too few). Nothing else in the machine depends on the figure — it changes when a sound word is dropped, not whether the path works. |
| S10 | Is the `$FF8265` non-zero-to-zero bug this chip's or U400's? | Both are plausible and the group boundary is shared: the extra group is fetched by the System Control Unit and shifted here, so the off-by-one can live on either side of the wire (`research/gst-shifter-implementation.md` §4.7). The probe is experiment 4 of that study's §7 with `$FF8265` written 8 → 0 mid-line. |

### The DMA controller — `U300` (D5, D6, D9, D10, D11, D12)

| row | question | what settles it, and what is already known |
|---|---|---|
| D5 | The counter's readback cadence | Nobody has published whether a read of `$FF8609/0B/0D` can disturb a transfer in flight; the study calls it a documented behaviour with no model. Recorded. |
| D6 | The reset state of a chip with no reset pin | Power-on state after a warm boot. A test program and a cold/warm boot; no other route. |
| D9 | The priority between `FDRQ` and `HDRQ` if both assert | Nothing in the record ranks them, and ADR 0007 forbids inventing a ranking; mode bit 7 gates one of the two, so the interesting case is a mode write landing between two requests. The probe is a scope on both request lines with the mode word rewritten mid-sector (study §7 test 4). |
| D10 | The silicon FIFO depth, and whether the write direction's 32-byte prefill is one operation or two | The 16-byte depth is Atari's own "what logically looks like a sixteen byte FIFO", not a measured count, and the prefill's shape is the model's (`research/dma-controller-implementation.md` §4.6). A scope on `DRQ` against `CA1` with a one-word transfer measures both. |
| D11 | What the reserved mode bits (0 and 5) do, and whether bit 6 is ignored at the pin or only in the models | Three emulators ignore the three bits and no document assigns them (`research/dma-controller-implementation.md` §5.5). A write-and-read on a real chip answers it in one line; nothing in our model depends on it. |
| D12 | Why `DRQ` is measurably shorter on the last two bytes of a sector | The field literature records the irregularity and no document explains it; it is where the FIFO's flush meets the device's last request (`research/dma-controller-implementation.md` §8). A scope on `DRQ` across a sector boundary with a known image measures the two-byte tail. |

### Machine-level (M5)

| row | question | what settles it, and what is already known |
|---|---|---|
| M5 | Which slot each client actually occupies — the blitter's and disk's share of the bus, and the STE's internal share | `design/partition-audit.md` carries the estimate and flags it as an estimate; the studies give the per-access cost and not the scheduling (`research/blitter-implementation.md` §4.2, `research/dma-controller-implementation.md` §4.2). A cycle-counting program with a scope on `BGACK` and `AS` would measure the share; nothing in the model depends on the average, only on the order. |

### The drive and the medium (A4, A5, A6, A7, A8, A9, A10, A11)

| row | question | what settles it, and what is already known |
|---|---|---|
| A4 | The reference drive's speed error, wow and flutter | The model's spindle is exactly 300 RPM and its index exactly 5 Hz. A tachometer on a real drive would bound the tolerance; the target is the nominal machine, so the row is a bound, not a task. |
| A5 | The preamp/AGC transfer curve and the DPLL's capture range | The WD1772's inspection window is 2 µs nominal; the part's *analogue* capture range and the drive's slicer are not in the datasheet. A bit-error-rate sweep against cell width would settle them; the model stops at the digital cell. |
| A6 | Write splice and erase behaviour when a sector is rewritten | IPF's own document says the analyzer cannot archive modified disks because a sector rewrite leaves undefined bytes in the gaps and a slight drift of the sector against the track (the write splice).ledger 48 `design/disk-drive-model.md` §5 now specifies the byte-level window, marks the splice, writes a sector back in place and a raw track to a new file; the exact extent and bit phase are **A9**. |
| A7 | **The spindle's spin-up/deceleration curve** | The specs give the endpoints (0 → 300 rpm in 480 ms; 505 ms to READY), not the shape. The model uses a linear ramp and 300 rpm constant; a logic analyser on `IP`/`MO` at power-on settles it (study E1). |
| A8 | **Actuator dynamics, resonance, micro-stepping, seek errors at the 2 ms step rate** | The model uses one track per `STEP`, 3/4 ms intervals and 15 ms settle; the FDC's 2 ms rate is below the drive's 3 ms spec. A scope on `STEP`/`TR00` and a step-settle sweep settles it (study E2). |
| A9 | **The write splice's exact extent and bit phase** | The model marks the gap 2/gap 3 window and the index gap; the first flux position varies with spindle speed and write timing. A write/rewrite test and a flux capture settle it (study E3). |
| A10 | **The ST drive's erase-head timing and current** | The model uses the MC3471's 500 µs / 1 ms and 40 mA examples as defaults; the drive's internal values are not in its public specification. A head-current probe or the drive's schematic settles it (study E4). |
| A11 | **The ST drive's index phase and burst tolerance** | ECMA's ±400 µs is a drive bound, not a measurement of the ST's drive; the model sets index at track byte 0 and jitter 0 for v1. The read path is unaffected (self-clocked; the index only times the four-rev timeout); the TEAC's period is 197–203 ms (±1.5 %, up to ±94 bytes a revolution) and its burst error ±400 µs (±12.5 bytes); a Write Track's tail varies by that, and a protection measuring index-to-index could see it. An index-vs-byte-0 + jitter capture (study E1) settles it. |

### The IKBD — `HD6301V1` (K1, K3, K4)

| row | question | what settles it, and what is already known |
|---|---|---|
| K1 | The exact matrix scan period — one pass over the IKBD's fifteen drive lines | The firmware scans one column per pass of its main loop, so the period is its instruction count; the column block is about 44 machine cycles at E=1 MHz and a full pass is fifteen of them, which bounds a pass at roughly 0.7–5 ms (hundreds of hertz) and does not fix it. A scope on `DR1` during a key press, or a cycle-exact count of every loop path, would. |
| K3 | What an unplugged keyboard's floating `RXD` reads as | `$FF` (a break condition) and noise are both plausible, and nothing published says which; whether the ST's ACIA reports `OVRN`, `FE` or silence is the same question one level up. Pull the cable mid-session on a real machine. |
| K4 | The reset window: its length, and whether the four known command pairs are the whole rule | Hatari records `$08 $14`, `$08 $0B $14`, `$12 $14` and `$12 $1A` arriving during the self-test as the trigger for reporting mouse and joystick together, with *Barbarian* and *Hammerfist* named; nothing else in the record generalises it. **The length is not a guess**: `IKBD_RESET_CYCLES 502000` (`ikbd.c:108`, "between sending the reset command and receiving `$F1`") is armed by `IKBD_Boot_ROM` (`:617`) and run out by `IKBD_InterruptHandler_ResetTimer` (`:637-651`), which both clears `bDuringResetCriticalTime` and sends the version byte — one timer, 62.75 ms, and the greeting's date is the window's close. The same timer is why nothing leaves the IKBD inside it (`IKBD_Send_Byte_Delay`, `:1022`) and why the self-test's own comments name *Lotus Turbo Esprit 2* as needing 50 000 cycles of it. |

### The PSG — `U202` (P6, P7)

| row | question | what settles it, and what is already known |
|---|---|---|
| P6 | Which latches the PSG's `RESET` pin clears | The datasheet names the pin and no source names the cleared state, so the model **declares** a seed: all sixteen registers zero (`R7` = 0 makes both ports inputs, and the pull-ups read `$FF`), the counters at zero, the shift register at 1 (Hatari's `RndRack = 1`, `hatari/src/sound.c:957`). `design/sound-path.md` §3.4's dated note carries the same sentence. Settles it: hold the part in reset, release it, and read `R0`–`R15`, `$FF8800`/`$FF8802` and both ports — or a board whose ROM relies on a non-zero power-on register. The `check-sound` reset row asserts *our declared* state and says so. |
| P7 | Whether the sound DMA's divider free-runs, or starts at `SCNTL`'s enable | The model starts the sample grid at the enable's edge: the first sample comes one period later, and a re-enable restarts the grid rather than replaying what it missed. No source says which the part does, and nothing in the occasional software this machine runs today can see it (a program can measure the first sample's instant only by polling the latches; #160's block publishes the samples and their stamp to the *host*, not to the machine's software — dated 2026-12-05). Settles it: enable the channel on a known tick and read the first non-zero entry against the block's stamp. `design/sound-path.md` §4.2's dated note carries the same sentence. |

### The 68000 — `U100` (C6, C7)

| row | question | what settles it, and what is already known |
|---|---|---|
| C6 | The test mode, exercised on hardware | Described in 1985 and never publicly exercised; the die shows the mode's decode and no program can reach it without a tester. A board with the mode's stimulus would settle what it observes versus what it injects. |
| C7 | The two clock rows T2 carries and the state rows do not — `MOVE to -(An)` whose write faults (`n` vs `n+2`) and `CHK` trapping when `bound − Dn` overflows 16 bits (8 vs 10 internal) | Two separate reasons, both measured 2026-12-10. **The instrument**: the referee built for #72 drives WinUAE's *generator*, so its `cyc` is "the clocks up to the exception" (a clean `CHK` reports `cyc=4` against a 38-clock instruction) and `excyc` is WinUAE's own model of the exception's cost; the Amiga-measured totals live in the tester's data and its `main.c` accounting, which the build does not carry. **The implementation**: the model has no state to hang the extra two on — `ChargeAbortedReadAsync`'s own comment states the asymmetry the microcode has (`a read is 8, an aborted write 4, the abort replaces the write's state`), and the `CHK` listing has no conditional state on the compare's overflow, so implementing either means a per-family table of exceptions. The owner's condition for ruling them was exactly that no such table be introduced, so the rows stand as they are until a state — not a table — is found. |

*Sources: `design/emulator-limitations.md` §§1–8 for each row's text; §10 for the list that decides which rows are `open`.*

## 3. Why eight of them need a die, a bench or a worn part

A row is `unmeasurable` when the only instrument that would answer it is a microscope on the silicon or a worn part on
a bench: which mask revision a shipped custom carries (B10's three blitter revisions, and M6's three customs that have
never been decapped), the drive's mechanics and the medium's chemistry (head alignment and azimuth, write current
against coercivity, and the dropout a worn medium produces — A1 to A3), and the 68000's own die (the clock generator
beyond the `E` divider, the differences between die revisions, and why the microcode rows are laid out as they are —
C3 to C5). No STE custom has been decapped, and an answer would edit a value, not a decision.

*Sources: `design/emulator-limitations.md` §"How to read an entry" (`unmeasurable`), and the `unmeasurable` rows of §§1–8.*

## 4. The unmeasurable rows

**8** rows.

| row | question | what settles it, and what is already known |
|---|---|---|
| B10 | Which of the three revisions is the shipped mask | `TA-4021` (Oct 1986), `ST-4051` (Mar 1988), `ST-4082` (Sep 1988); the Mega ST (1987) and the STE (1989) bracket them. A decap, which no STE custom has. It matters only for B1's `TMOUT` location, since the block structure is identical. |
| M6 | The shipped mask of the three customs that have no decap (U400, U401, U300) | No STE custom has been decapped, so the mask cannot be read off a die; the GSTMCU's archive holds three revisions differing in cell count, and the Shifter and DMA have no drawing at all (`research/gstmcu-silicon-implementation.md` §9, `research/gst-shifter-implementation.md` §8). It matters only for which stack a settled behaviour lives in — never for what the machine does. |
| A1 | Head alignment and azimuth on a worn drive | A per-drive mechanical error, not a property of the media. The image carries the track *number*; the model has no head geometry to misalign, and adding one would be a different project. |
| A2 | Write current and the medium's coercivity | Set by the mastering drive and the media batch; the copy-protection record uses it as the reason a weak bit cannot be copied, not as a number the model can consume.ledger 51ledger 52 |
| A3 | Media wear, dropout, and the marginal bits age produces | An image can record the **instability observed at imaging time** (an STX fuzzy mask, an IPF `FZD`, SCP's raw flux), never the cause. The model reproduces the observed mask; it does not age the disk. |
| C3 | The internal clock generator beyond the `E` divider | `eclock.v` extracts the divider from the netlist; what clocks it is inside the die's clock block and no photograph at the archive's resolution resolves it. Nothing in the model depends on it — `Pins.E` is undriven by ruling. |
| C4 | Die-revision differences (R9M and later, the `68HC000` CMOS conversion, the 68010's microcode changes) | The die work covers one NMOS part; each revision is another die. It matters only if a corpus record ever disagrees with the manual in a way the 1983 photo cannot explain. |
| C5 | Why the micro/nanocode rows are laid out as they are (the address scramble's rationale) | `rommap.txt` is readable and its rationale (layout pitch, decoder fan-out, column sharing) was never written up. The model does not use the row order. |

*Sources: `design/emulator-limitations.md` §§1–8.*

## 5. The rows that are tasks, not unknowns

**16** rows: 7 readings from a drawing (a 600 dpi crop and the owner's eyes), 7 tests in this tree, 2 value the record's arithmetic already gives. A task is not a doubt: the route is known, and the row says what the route is.

| row | question | what settles it, and what is already known |
|---|---|---|
| B5 | Does the last pixel of a line get written — Atari's appendix table against its own prose | Nobody has published anything about it; the widest-read references (The Paranoid's *BLiTTER in brief*, ray's page, the STE FAQ) repeat the manual's prose and copy Atari's `lf_endmask`/`rt_endmask` tables verbatim without discussing the edge. The tables are what every working Atari blitter routine uses, so **the arithmetic must be right and the derived rule in the study's §4.7 is what is suspect**. Route: compare our mask arithmetic against a known-good implementation on the same input — NeoST's etalons, or a screenshot of a TOS fill — with the published tables as the oracle. A one-pixel difference is findable in software. **Ruled 2026-12-03 (#30): it is not chip behaviour at all** — the three end masks are registers the *guest* writes and the chip's merge is `(op & mask) | (destination & ~mask)`, with a destination read forced when the mask is not `$FFFF` (Hatari `blitter.c:774-775`, `:853`). So B5 is a **caller's formula**: `design/blitter.md` §4 and the tests' helper carry rule 2 (`k+1` bits) as `ours`, the published table read as indexed by the pixel *after* the last, with a TOS fill and `#103` test 4 as falsifiers |
| B11 | `FXSR` when the operation reads no source | The study's §4.1 said `FXSR` forces the line-start read *"even when it is not needed"*. Both working implementations gate it on the operation reading the source — Hatari `blitter.c:732` (`fxsr && !have_fxsr && need_src`), Steem SSE `blitter.cpp:249` (`FXSR && (Op%5)!=0 && (Hop>1 || Hop==1 && Smudge)`) — and the manual's own sentence for operand reads is *"a read will only be performed if it is required"*. The model gates it; the study takes a dated correction. Falsifier: a fill with `FXSR` set shows no source read (AS active only for the writes), `#103` test 5's shape |
| B12 | What a byte **read** of a blitter register returns | Both implementations drop byte accesses to the word registers (`Blitter_CheckAccess_Byte`), so a byte read leaves the data bus holding what it held. The model does the same and says so rather than inventing a byte; the die's `UDS`/`LDS`-gated decode is consistent with the drop. No source states a value |
| G11 | The sync block's compare constants the drawings do not print — `VSYNC` at 508 in colour or 510 in mono first — and with them where the vertical window puts the 113 blanked lines | The reconstruction asserts `VSYNC` at `vsc == 508`/`510` and the model's frame is 313 lines either way; the vertical counter and its compare sit in the sync block of sheets 26–30, whose text layer carries the nets and not the constant (`research/gstmcu-silicon-implementation.md` §5.3; `research/memory-bus-slots.md` §2). A 600 dpi crop of that block settles it with the owner's eyes — and the same block is why the split of the 113 blanked lines between the top and the bottom of the raster is not in the record either: no drawing prints the compares that would put it there. |
| S9 | Which pins 35, 52, 55, 72 and 76 carry — and therefore where the reset condition's second input comes from | A pin-name reading on the drawing, not a measurement: the 84-pin symbol's remaining unnamed pins are a 600 dpi crop each (`research/gst-shifter-implementation.md` §8). It decides nothing the model does today; it decides whether the internal reset has one input or two. |
| D8 | How the direction reaches U400 — a latched copy of `$FF8606`, or a net the symbol does not name | The symbol names `CR/W` on the device port and nothing that carries direction to the GSTMCU (`research/dma-controller-implementation.md` §4.4). A crop of the two symbols and the §4.1 net column settles it; nothing depends on it while the model drives data only. |
| M1 | Which nets are open-collector / multi-driver ([#23](https://github.com/laurentprudhon/the-st/issues/23)) | A schematic read, not a measurement — and the blitter's contribution is already known: `BR` and `BGACK` are **wired-OR** (open-drain on the 68000 side and on this chip's pads), `BG` is point-to-point, and the blitter's `BGO`→`BGACKI` is a second segment of the same chain. |
| M2 | The real pin-event rate ([#18](https://github.com/laurentprudhon/the-st/issues/18)) | An *emulator* measurement: instrument a reference emulator. Nothing to do with a board. |
| M7 | The readings still owed on the board | `design/board-inventory.md` §6's remaining items: U400's `MAL0`–`MAL9`, `CLK` and ground pins; the two "all pins unverified" symbols (`U502`/`U503`, `U508`); and the redraw-versus-photographic-scan check for the GSTMCU. Every one is a crop and the owner's eyes, and none blocks a model change. |
| M8 | What a 1 MB machine answers between `$100000` and `$3FFFFF` — the RAM window is 4 MB and 1 MB is fitted | *Added 2026-11-28 by book 2.4.* The decode compares only the address bits the fitted banks need (`research/gstmcu-silicon-implementation.md` §6 item 8), which leaves two readings: the window mirrors the fitted RAM, or the upper 3 MB is not decoded at all. Nobody published either. Hatari models the second (void: reads 0, no fault) and says so in `hatari/src/cpu/memory.c` `memory_map_Standard_RAM`. **The mirror is ruled out by TOS 1.62 (#687), which walks the window**: its memory test (`$E0015C`–`$E0019C`) steps 128 KB at a time — writes a 43-word pattern, reads it back, clears it — with its own bus-error handler at vector 2, and sizes the machine by where the pattern stops coming back. The pattern is the same in every block, so a mirror passes every step: the model's old alias (`address & $FFFFF`, #34's answer for the boot's early stack at `$602E0206`) made TOS 1.62 report 4 MB on the 1 MB machine — screen at `$3F8000`, TPA below it — and 1st Word Plus's zero-fill to the screen base then wrapped over the vector table and halted at `$00171A`. With the upper window not decoded, the same boot sizes 1 MB (`$100000` top, screen `$F8000`) and the editor runs; both folds stay byte-identical, so EmuTOS's boot never reads there. The model answers a bus fault (the cycle has no answer — `Access`'s own rule, `TranslateRam` returns −1). Whether the silicon faults or floats the data bus (Hatari's void) is still unpublished: the witness rules out the mirror only. |
| M9 | What the processor is presented with at addresses 0 and 4 after a reset — the ROM's own header, or something the decode installs there | *Added 2026-11-30 by book 6.3 §1 and 6.10.* The image is built for the answer (a two-byte branch, then `reseth: dc.l _main` at offset 4 — `bios/startup.S:114-119`), and every machine that runs the ROM must present those two longwords; but nothing in the tree says which part answers the fetch or how the decoder arranges it. Settles it: a reading of U400's sheet for what the decode drives at reset — a `read`, not a scope. **The oracle was read on 2026-12-01 and it answers by copying, not by decoding**: `hatari/src/stMemory.c:251–252` writes the ROM's first two longwords into RAM at `$00` and `$04` as its default configuration ends (*Mirror ROM boot vectors*), and Hatari's ROM bank is mapped only at `$E00000` (`hatari/src/cpu/memory.c:1783`). The ROM is built for that fetch from either side — `bra.s _main` at offset 0, `reseth: dc.l _main` at offset 4 (`bios/startup.S:114-119`) — and its first longword is not a stack: `_main`'s opening instructions set no stack at all (`bios/startup.S:189-200`), so a garbage SSP is harmless while the PC is the reset handler. What stays open is *which part* presents those bytes; **the model now presents them from the low RAM** — `Machine.LoadRom` mirrors the image's first two longwords into `$000000`/`$000004` (the oracle's own sentence above, adopted 2026-12-12 by #239), because a warm reset (`Machine.Reset`) does not re-arm the overlay and a processor re-entered at `$000000` must find the vectors there. The boot is byte-identical with the mirror in place (`boot --frames 1400`: digest `a61f107a…`, stream `17fb76c0…`, desktop 786, `pops_per_frame` 37 646.5) — the guest never reads those eight bytes while the overlay is off — and `check-host-reset` is the row that grades the warm path. |
| M10 | Does a guest's Timer D interrupt arrive — is Timer D a wake source? | *Added 2026-12-29 by #693; settled by #738 the same month.* Not a hardware unknown — the MC68901 datasheet defines Timer D and both oracles run it live; the owner lifted the 2026-12-16 ruling and the model's Timer D is now a **live interval timer gated on source 4's enable**: `UpdateTimerD(instant, oldField, newField)` on `TCDCR` bits 2–0 mirrors Timer C, an enabled `ExpireTimerD` sets pending source 4 (`IPRB` bit 4, vector `$44`) and re-arms from `TDDR` with the 625/48 carry, an enabled expiry anchors `Channels.TimerD` (0x4A), and `TDDR` answers live at the `DS` edge; while IERB bit 4 is clear the rollovers are arithmetic at the accesses that see them (`CatchUpTimerD`) with no date, anchor or pending (`SetPending`'s enable gate), and enabling arms the next expiry from the current phase (`TimersAndEvents.cs`; `design/timers-and-events.md` §2, §3, §5, §6, §8). Witnesses: `check-timers-interrupts` 67 assertions / 0 Timer D notes (live read, source 4, vector `$44`, and a gating row), `check-mfp-corners` 23 (the Timer D twins of the armed write and the DS latch); **Speedball 2 (Pasti Original)** boots to its intro (`final.ppm` sha256 `bc00805f…a7006`) under EmuTOS 1.4 UK and TOS 1.62 UK; **Spectrum 512** — the original witness, `$BF54` wait, `$B8CA` arms Timer D — reaches its Timer D handler and its editor on the P1-patched disk under EmuTOS 1.4 (1 095 expiries after the launch, `IERB=$70`, source 4 in service; screen face in the #738 record). The USART stays the stub (sources 9–12 never set, `TDO` dropped). |
| P4 | The `XSINT`→`TAI` delay's exact value on *this* build | 8 stages at `CLK2`'s 2 MHz is 4 µs = 32 CPU clocks, and the STE article and Hatari's comment agree. A frequency counter on `TAI` against a DMA-sound frame end would show it; until then Timer A's pending instant is 128 master ticks late, one constant (`design/timers-and-events.md` §10.1). |
| P8 | How many words a stopped channel plays out | A stop leaves the FIFO's words in it and the sample clock keeps running until it is empty (§4.4's "a one-shot frame that has ended" is read as the empty FIFO); the latches then hold. The alternative — the enable's fall silencing the converter at once — contradicts §4.4's held latch, so this is a reading rather than a choice. Visible to software only as the last sample's value, one to four samples after the frame's end. |
| C1 | A complete nanocode bit map (the ~40 named fields, not the 68-bit assignment) | Two working cores decode it — FX68K identifies all control lines, rm68000 decodes 199 — but neither publishes a bit-level table. FX68K's RTL is public, so the map is a reading of that source, not a measurement: a session, not a board. |
| C2 | The `IRD` PLA bank's truth tables | Nobody has published them, and the block statement ("a ton of PLAs") is where the record stops. The die is photographed and delayered; a PLA plane at the archive's resolution would be read, not measured. Until then `Decode`'s families are the manual's list, which the study says plainly. |

*Sources: `design/emulator-limitations.md` §§1–8 (the `read`, `ours` and `derived` rows).*

## 6. How a row leaves this appendix

A row is settled in the register first — a measurement, a publisher, a crop, a test — and the appendix follows: the
row moves out of this file and stays in the register with its new state and the evidence beside it. The check that
compares this appendix to the register fails on a missing row, an extra row, a row in the wrong section, and a settled
row printed as a question, so the copy cannot drift between the two files. What a settled row leaves behind is a value
the part's chapter prints, and a line in `design/emulator-limitations.md` saying what closed it.

*Sources: `scripts/check-book-sources.py` check 7 (the two-directional comparison); `design/emulator-limitations.md` §10's closing paragraph.*

## Where this comes from

1. `design/emulator-limitations.md` — the register: every row's text, state and evidence.
2. `design/emulator-limitations.md` §10 — the closing list that decides the `open` set.
3. `book/part-4/4.7-what-we-do-not-know.md` — the same questions, read as the model's cost.

*88 rows in the register; 58 printed here; 30 settled rows stayed in the register.*
