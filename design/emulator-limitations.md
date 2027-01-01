# Documented emulator limitations — the questions a board would settle, and what the record already settles

The owner has no 1040STE and no logic analyser. Every question in this repository whose answer would need
either one is recorded **here**, not in the issue tracker: a ticket is a promise of work, and "nobody can
do this yet" is not work. Each entry says what the record already gives, whether **somebody outside has
already measured or published it**, what our model does instead, and what the cheapest honest route is.

Ruling, 2026-11-28 (owner): *"for every question you determine only a measurement on a real board could
settle: first do a deep search to look if someone already did this test, and if it is really undocumented at
the time, record it in a documented emulator limitations document, but don't create a separate ticket."*
This file is that document, and it supersedes ticket
[#103](https://github.com/laurentprudhon/the-st/issues/103), which asked for four such measurements.

## How to read an entry

| state | what it means | what to do |
|---|---|---|
| `documented` | a vendor document, the recovered design or the board's own prose states it | implement it; no measurement needed |
| `measured-elsewhere` | someone published a hardware result, with enough detail to model | model it and cite them; our own board would only confirm |
| `read` | a drawing settles it — a 600 dpi crop and the owner's eyes, not a scope | ask the owner to read it, with the crop in hand |
| `ours` | we can settle it in-house: our own model, a demo as witness, or a known-good implementation | a test in the tree, not a board |
| `open` | nobody has published it and no drawing decides it | it stays open **here**, with the experiment written down |
| `unmeasurable` | needs a decapped die | record it and move on |
| `derived` | the record's own arithmetic settles the value, and one measurement would confirm rather than correct it | implement it and name the constant; the measurement, when it comes, edits a value |

`open` and `unmeasurable` are the only rows that can never be closed by work in this repository. Everything
else is a task with a known route, and the row says which.

> **Added — 2026-11-29 (book 4.7).** `derived` was in use in a row's state cell (P4) and was not in this table.
> It is a question whose answer the record's arithmetic already gives: neither `open` (a value exists) nor
> `measured-elsewhere` (nobody measured it), and its measurement confirms a constant rather than deciding a
> question. `book/part-4/4.4` §1 lists the same vocabulary and gains the same word in the same commit.

**Readings and measurements are two registers, and the split was only written down at the closing audit
(2026-11-28).** A `read` row is a drawing question — a pin name, a net, a pad's direction — and its route is a 600
dpi crop and the owner's eyes, so the reading residue lives in `design/board-inventory.md` §6 and the component
pages, with the crop named. This file carries the *measurements*: a scope, a meter, a modified board, a firmware
dump. A row that mixes the two says which half is which.

## 1. The Blitter (U101)

The study is [`research/blitter-implementation.md`](../research/blitter-implementation.md). **No blitter is
implemented in `src/`** — the machine boots without one, and the stub contract is ticket
[#30](https://github.com/laurentprudhon/the-st/issues/30)'s. So for this chip every row below is a thing our
model does not do yet, whatever its state.

| # | question | state | what settles it, and what is already known |
|---|---|---|---|
| B1 | Is the non-HOG window 64 accesses, and why does hardware sometimes show 63? | **`measured-elsewhere`** | Settled, and the answer is "both, and the arithmetic is now public". **Cyprian** measured on a real STE (atari-forum, June 2020): *"the outcome from my tests on the real STe is that split is isn't stiff. CPU part can takes more bus cycles than 64 and the BLiTTER takes 65 on STE and 66 on Mega STE. And in two last cases, only 63 bus cycles are for data the rest are for bus mastering."* **npomarede** (Hatari): leaving arbitration aside it is 64/64, but *"the blitter will sometimes wrongly count 1 cpu bus access for prefetch as if it was 1 blitter bus access"*, so *"in the end the blitter will only do 63 bus accesses itself, processing one word less than expected."* **ijor** (Cwik): *"the Blitter **tries** to count 64 bus cycles used for itself, but because of the bug, sometimes it would include one bus cycle used by the CPU… At least one bus cycle is always wasted by Blitter when initializing its internal machine state."* Cwik's own RTL is the mechanism: a 7-bit `tmoCntr`, `timeOut = tmoCntr[6]`, incremented on every falling edge of `AS` **from the moment `BUSY` is set** — so a CPU access inside the 4-clock latency window is counted as one of the blitter's own. |
| B2 | The 4-clock latency, the 4-clock acquire and the 4-clock release | **`measured-elsewhere`** | Hatari's header records all three as measured on a real STE (and 8 to acquire on a Mega STE). No board needed: the numbers are published and the mechanism (the CPU finishing its write, then arbitration) is coherent with B1. |
| B3 | Which chip is first in the grant chain — U400 or U101? | **`documented`** (three ways, no board needed) | The design's pad ring carries a grant relay: `BGI` in, `BGO` out, `BGACKI` in, `BGACK` out (`ST-4051` sheet 11). Cwik's model names the two input ports for what they are — `iBGACKn  // GLUE output, or optionally additional bus masters` — and drives `BGOn` onward, i.e. **the CPU grants the blitter first and the blitter passes the grant to the GLUE**, taking `BGACK` back from it. Info-Coach says the same from the board's side: *"the Blitter has also these signals and thus does not need the GST MCU to make the request to the 68000"*. The one nuance a scope would still add is the *share* when both want the bus — and the coder's answer to that is already published: *"if a disk transfer is in progress, the DMA has priority over the blitter"* (atari-forum), which Cwik's RTL implements as politeness (`canRequest` waits while `BR` is already asserted and no `BGACK` is outstanding) rather than as a ranking. |
| B4 | The pin numbers and directions | **`documented`, closed 2026-11-28** | Read off the drawing, not measured. The service manual's sheet 1 is a **vector** page whose text layer carries the symbol's own pin numbers and names; aligning them by count (23 addresses ↔ 23 pins, 16 data ↔ 16, 13 control ↔ 13) gave the table, and the **owner confirmed the arbitration block off a 600 dpi crop**: `BGI` 28 in, `BGO` 37 out, `BGACK` 29 out, `BGKI` 40 in, `BERR` 38 in, `RESET` 39, `INT` 41, `FC0–2` 45/44/43, `AS/UDS/LDS/R/W` 23/24/25/26, `DTACK` 27, `BR` 30, `CLK` 34, `VCC` 1/33, `GND` 5/35, and **eight `N/C`** (22, 31, 32, 36, 42, 55, 60, 68) — 60 named + 8 unnamed = 68. The board's two grant nets, `XCPUBG` and `XBLTBG`, are the relay's two segments. `design/board-inventory.md` §3.2 carries the corrected table. He also read pins 1 and 33 as `VCC` — which falsifies the published DOIT_ST table's `VSS` on 33. A vision read of the same crop came back **shifted by one pin**, which is why the owner's eyes were the instrument. |
| B5 | Does the last pixel of a line get written — Atari's appendix table against its own prose | **`ours`** | Nobody has published anything about it; the widest-read references (The Paranoid's *BLiTTER in brief*, ray's page, the STE FAQ) repeat the manual's prose and copy Atari's `lf_endmask`/`rt_endmask` tables verbatim without discussing the edge. The tables are what every working Atari blitter routine uses, so **the arithmetic must be right and the derived rule in the study's §4.7 is what is suspect**. Route: compare our mask arithmetic against a known-good implementation on the same input — NeoST's etalons, or a screenshot of a TOS fill — with the published tables as the oracle. A one-pixel difference is findable in software. **Ruled 2026-12-03 (#30): it is not chip behaviour at all** — the three end masks are registers the *guest* writes and the chip's merge is `(op & mask) \| (destination & ~mask)`, with a destination read forced when the mask is not `$FFFF` (Hatari `blitter.c:774-775`, `:853`). So B5 is a **caller's formula**: `design/blitter.md` §4 and the tests' helper carry rule 2 (`k+1` bits) as `ours`, the published table read as indexed by the pixel *after* the last, with a TOS fill and `#103` test 4 as falsifiers |
| B11 | `FXSR` when the operation reads no source | **`ours`, ruled 2026-12-03 (#30)** | The study's §4.1 said `FXSR` forces the line-start read *"even when it is not needed"*. Both working implementations gate it on the operation reading the source — Hatari `blitter.c:732` (`fxsr && !have_fxsr && need_src`), Steem SSE `blitter.cpp:249` (`FXSR && (Op%5)!=0 && (Hop>1 \|\| Hop==1 && Smudge)`) — and the manual's own sentence for operand reads is *"a read will only be performed if it is required"*. The model gates it; the study takes a dated correction. Falsifier: a fill with `FXSR` set shows no source read (AS active only for the writes), `#103` test 5's shape |
| B12 | What a byte **read** of a blitter register returns | **`ours`, labelled 2026-12-03 (#30)** | Both implementations drop byte accesses to the word registers (`Blitter_CheckAccess_Byte`), so a byte read leaves the data bus holding what it held. The model does the same and says so rather than inventing a byte; the die's `UDS`/`LDS`-gated decode is consistent with the drop. No source states a value |
| B6 | Is `BINT` a pulse or a level, and where does it go? | **`documented`** | Atari: *"The interrupt line is a duplicate of this bit [BUSY]"*. Info-Coach, from the board: *"The Pin 60 \*BINT is the interrupt sent by the Blitter… based on the configuration of the MFP, it seems that this signal is still not taken into account on **I03** pin"*. Hatari's MFP names the source: *"3 : STF/STE : blitter, active low"*, `MFP_INT_GPIP3`. A homebrew blitter board wires its `BIRQ` to *"pin 25 of 68901"* and calls it *"blitter interrupt (INT3)"*. So: level, from U101's `INT` through U400 to `BINT` (U400.60) to MFP GPIP3/I3, and software must take it as an **edge** (68901 `AER` bit 3) because a level cannot interrupt twice. |
| B7 | `xcount = 1` with `NFSR`: the "strange results" | **`measured-elsewhere`** at `SKEW 0` (`blitemu.c`), **`ours`** at `SKEW ≠ 0` — Hatari's model by the owner's ruling of 2026-12-28 | Hatari's header still calls it the case no model covered, then notes the September 2020 fix from Cwik's Verilog; the EmuTOS-devel list has the real-hardware observation that fixed it (Christian Zietz could *not* reproduce the wrong icons in Hatari but *could* in Steem SSE 3.9.1, from a program that uses `X COUNT 1`, `Y COUNT 32`, negative increments and `ENDMASK 0xffff-ffff-0000`). Cwik's RTL has the rule: `skipNextSrc = XC2 & (bltState == ST_WDEST) & Nfsr`, `nfsrCycle = bltActive & writeCycle & Nfsr & XC1`, and the source increment picks Y instead of X when `XC1 \| (XC2 & Nfsr)`. The hardware capture (Zietz's `blitemu.c` + `test_out.txt`) settles the four sign × `FXSR` × `NFSR` combinations at `X COUNT 1`, `SKEW 0`: forward + `NFSR` writes the latch's own word (the destination stays `$FFFF`), reversed + `NFSR` writes the source words. At `SKEW ≠ 0` no hardware observation exists (the deep search of 2026-12-28 returned only models and prose — see the note below), so by the owner's ruling (*"we follow the Hatari model until proven wrong when the silicon implementation research + deep internet search return no answer on implementation design"*) the model follows Hatari's `Blitter_ProcessWord` at every word with `x_count == 1` — the only word of a one-word line (the source read happens) and the last word of a longer line (its source read is suppressed): the shifter shifts and fills from the last bus word before the LOP and again after the write (`hatari/src/blitter.c:762-766`, `:782-786`). That is a ruling, not a measurement: coverage at `SKEW 0` is the capture, coverage at `SKEW ≠ 0` is closed in this model by the ruling, and a board capture with `SKEW ≠ 0` re-opens it. A shipped guest has since drawn one cell of it — see the note below. |
| B8 | What a bus error does to a blit in flight | **`open`** | Cwik's RTL terminates the cycle (`busEnd = !rBerr \| !rDtack \| !busOe`), and nothing else says anything: no vendor sentence, no forum measurement, and the EmuTOS-devel threads show emulators disagreeing about whether the blitter generates bus errors at all. Recorded, not chased: provoking it needs a cartridge or a hardware fault. |
| B9 | The design's `XCS`/`XIDS` pads against the board's symbol — the symbol has neither | **`open`**, and it is now a documented-vs-design conflict rather than a missing measurement | The board's symbol names 60 pins and there is **no `CS` and no `DS`** among them, while the design's pad ring has `XCS` and `XIDS`. So either those pads are tied off on this board (the decode runs from `FC0–2` + address, which is why `FC` is on the symbol at all) or the symbol omits them. A read of pad sheet 11 at 600 dpi shows whether each is an `IPAD`, an `OPAD` or a `TS` driver — and a continuity beep on a board would settle it outright. |
| B10 | Which of the three revisions is the shipped mask | **`unmeasurable`** | `TA-4021` (Oct 1986), `ST-4051` (Mar 1988), `ST-4082` (Sep 1988); the Mega ST (1987) and the STE (1989) bracket them. A decap, which no STE custom has. It matters only for B1's `TMOUT` location, since the block structure is identical. |

> **Built — 2026-12-06 (#164), and two rows moved from prose to code.** **B11** is the gate, and the
> falsifier is now a row: a fill (`LOP` 0/F, `HOP` 0) with `FXSR` set performs **no** source read —
> `check-blitter` counts the reads, and four words cost four accesses, not eight. **B6**'s level is a
> pin: `Pads.INT` answers `BUSY`, and every `BUSY` edge drives the MFP's `GPIP3` (`IGpipPins.DrivePin`,
> active low) — measured before and after a transfer, so the row reads `INT` and `GPIP3` together.
> **B7**'s corner gained one half of its mechanism and not the other: the model's `NFSR` suppresses the
> line's last source read, forces that word's destination read (the manual's exchange, §8.1 of
> `design/blitter.md`) and steps the source by `dstY`'s rule when `XC2 & Nfsr` — Cwik's `isX` — but the
> four sign/`FXSR`/`NFSR` combinations at `X COUNT = 1` are still unenumerated, so B7's `coverage` stays
> `open`; the sweep is this row's own, and `hatari/tests/blitter/blitemu.c` is its harness. **B12**'s answer moved with the strobes: a byte
> **write** to a word register is dropped (the die's select needs both), the four byte fields take their
> own byte writes — EmuTOS declares them `UBYTE` — and a byte **read** is answered, because the mux
> drives the word for either strobe and `tas $FF8A3C` is the AES's own poll. B12's "what a dropped byte
> read returns" therefore has no case left on this part; the row stays as the record of the question.

> **Drawn — 2026-12-12 (#262), and the corner's mechanism is now the model's, graded.** A shipped guest
> leans on B7: the AES redraws a desktop icon through U101 with `SKEW 4`, `NFSR` set, negative source
> increments, `X COUNT 3` and `ENDMASK $f000/$ffff/$0fff` — three destination words from two source
> words. With the shifter untouched at the suppressed word the line's last word repeats the previous
> window and the cell gains a band **one `SKEW` wide**, 4 pixels at its left edge in all four planes,
> in the machine's own raster; the same click drawn by the CPU path (the decode shut, `665a6f5^`) is
> single. So the model now moves the remainder at the suppressed word and fills the half a read would
> have filled from the bus latch, the operand taken after the shift — and `check-blitter` grades that
> cell (`$4000 $3444 $1337 $2000 $1222 $0111`, a destination poked `$1234` so the latch is
> distinguishable from a zero fill and from a repeat of the last read). **What this does not do** is
> Hatari's *second* effect — the repeat of the shift after the write in its `x_count == 1` block — which
> no guest here can see (the screen is identical with and without it, measured) and the manual does not
> name; and note that Hatari's own gate is the register's `x_count == 1`, which the last word of this
> three-word line carries — **corrected 2026-12-28 (#283): this note first read that Hatari fired nothing at
> all on a longer line, and that was a misreading of its gate; its corner's shift-and-fill before the LOP
> (`hatari/src/blitter.c:762-766`) produces the same window and the same six words here, and only the
> post-write shift (`:782-786`) is extra.** The enumeration above is therefore still the whole of B7's
> `coverage`: one cell of it is now graded, the rest are not, and `#103` — named here for the sweep until
> this note — is closed and carried four measurements that are not this one. **`#283` carries the
> residue**: the three questions a board or a display artifact still has to answer (`SKEW ≠ 0` at all,
> Hatari's post-write second shift, and `X COUNT > 1` with `NFSR`, which no published model covers),
> with the protocol a demo or a game would be read through and the harness that would settle Q1 outright
> (`blitemu.c` plus a skew loop, on a board).

> **Ruled — 2026-12-28 (#283), and the corner is Hatari's at `x_count == 1`.** Q1 and Q2 are answered by
> Hatari's model under the owner's ruling of 2026-12-28 (*"we follow the Hatari model until proven wrong when
> the silicon implementation research + deep internet search return no answer on implementation design"*):
> `SKEW ≠ 0` has no hardware capture in the record. The deep search re-run this session — Atari-Forum, the
> EmuTOS-devel thread, Hatari, Steem SSE, MAME's `ataristb.cpp`, Cwik's `stBlitter`, the Paranoid's FAQ and
> the Atari Wiki's memory map — returned only models and prose; the Wiki's "quirk" rows say they are verified
> against Hatari's source, not a board. The model now follows Hatari's `Blitter_ProcessWord` at every word
> with `x_count == 1`: the only word of a one-word line performs its source read (Hatari's internal `nfsr`
> flag is set from `x_count == 2`, which a one-word line never has), the last word of a longer line has its
> read suppressed, and at both the shifter shifts and fills from the last bus word — the destination read
> when there is one, the source read otherwise — before the LOP and again after the write
> (`hatari/src/blitter.c:762-766`, `:782-786`), with no bus read. At `SKEW 0` that reproduces Zietz's
> capture: forward + `NFSR` writes the latch's own word over itself and reversed + `NFSR` writes the source
> words; `check-blitter` grades both, plus the `SKEW 4` fill and the second shift (six rows; main's
> two `FXSR` pointer rows from #686 ride along) — 106 → 114 on the merge. On #262's three-word line the corner produces the same six words
> (`$4000 $3444 $1337 $2000 $1222 $0111` unchanged): Hatari agrees with the guest on the pre-LOP shift, and
> **Q3 stays split** because no published capture covers `X COUNT > 1` with `NFSR` — the guest's shape is
> kept and the corner is Hatari's, not because Hatari fires nothing there (the 2026-12-12 note's aside,
> corrected above). **`#283` is closed**; the board capture at `SKEW ≠ 0` is what would overturn this, and
> `blitemu.c` plus a skew loop is still its harness.

### What B1 means for the model, in one sentence

The window counter is **not** a scheduler concept we can invent: it is a 7-bit counter of `AS` falling edges
that starts when `BUSY` is written and times out at 64, and the CPU's accesses inside the start latency count
towards it. That is reproducible **without a board** — it needs our model to count every `AS` edge the bus
sees, including the CPU's, from the instant `BUSY` is set.

> **Built — 2026-12-06 (#164).** The counter is `Blitter`'s `_edges`, 7 bits, incremented from the
> `BUSY` write by the chip's own accesses *and* by every exchange-begin record on `Wires.Bus` (the
> CPU's cycles, whoever drives them), reset only while `BUSY` is clear — the RTL's `tmoCntr` line for
> line. `check-blitter` grades both ends of the question: a shared-mode window is **64** accesses with
> no guest traffic, and **63** with one scripted bus access inside the four-clock latency. The second
> half of the mechanism is the one a model is tempted to smooth over: the counter wraps at 128, so the
> chip re-requests only after the other master's own 64 accesses — a halted guest therefore stalls a
> shared blit, and `HOG` is what completes behind a `STOP`. Board measurement is still `#103` test 1/8,
> and nothing here changes without it.

## 2. The GSTMCU (U400)

Study: [`research/gstmcu-silicon-implementation.md`](../research/gstmcu-silicon-implementation.md) §8.

| # | question | state | what settles it |
|---|---|---|---|
| G1 | Does refresh happen inside the display window? | **`measured-elsewhere`** | The atari-forum thread *"MMU control of CPU/BLITTER versus Shifter access cycles"* (already the campaign's source [13]) records the finding: refresh is taken on every MMU phase that is not a video access, i.e. **not** during the display fetch — which matches the design memo's "refresh only when `XSRQ` is high" and the design's own decode table. Model it; the scope would only re-confirm. |
| G2 | Is `SINT` a pulse, and how wide? | **`documented`** | The April 1988 design memo `TXL/DWG/SMOD.TXT` states the sound DMA's pin timings, including `SINT` as a 480 ns pulse. It is in the recovered archive, so no board. |
| G3 | Sound-DMA counter ordering, and the frame boundary | **`documented`** | The same memo: the frame boundary is `count == top`, and `FBASE`/`FCOUNT`/`FEND` are U400's. |
| G4 | The frame boundary when `top` is rewritten mid-frame | **`open`** | Nobody has published it, the memo does not cover it and no emulator models it (Hatari writes `top` and lets the counter run). A 20-line test program would settle it on hardware; recorded here until then. |
| G5 | The paddle/pen ADC's law | **`open`** | Hatari returns a host-joystick-derived constant; the STE FAQ documents the *range* (`$FF9211`, 8 bits) and not the law; Info-Coach documents the pins. A resistive sweep on a known divider would settle it. Nothing in the model depends on it (the ADC is stubbed). |
| G6 | Does refresh ever lose to `XSRQ` held low indefinitely? | **`open`**, and it needs a **modified board** | The memo says a held `XSRQ` stops refresh; nobody has published what the machine does when it is held for a frame. Out of reach without cutting a trace; recorded and not chased. |
| G7 | Does the sound counter increment on the grant or on the `SLOAD` load? | **`open`** | The design's RTL increments on grant; the memo latches on `SLOADB`'s rising edge. The two orderings differ by one fetch at a refill boundary and the study records the disagreement rather than picking a branch (`research/gstmcu-silicon-implementation.md` §7 row 2, §8 test 3). The probe: poll `$FF8909/0B/0D` between two refills and correlate with `SLOAD`. |
| G8 | How many of a line's blanking slots a refresh actually takes | **`open`** | The address clock free-runs at 2 µs and the cycles wait for blanking, so the walk is 2.05 ms and the model keeps refresh off the deadline list either way; the count is a bound, not a task (`design/system-control-unit.md` §12). A scope on `RAS0` while `DE` is high counts it. |
| G9 | What `LATCH`'s payload is, and where the ring wraps | **`open`**, and it is the one question the two netlist exports cannot answer | `LATCH`'s consumers lie outside both exports, and the ring's spacing is settled while its wrap is not (`research/gstmcu-silicon-implementation.md` §5, §9). A scope on `LATCH` (pin 131) across a line, plus one read of the wrap in the recovered `.DWG` text, would both land. |
| G10 | Which slot position carries a line's first video word — the phase of the free-running slot counter against `DE`'s edge | **`open`** | Nothing prints it: the slot counter free-runs and the window's edge arrives on a different clock, so the alignment exists and nobody has counted it (`research/memory-bus-slots.md` §2 item 1; §7's 2026-11-09 correction answers the intra-line *order* — four words, one per slot, no burst state machine — and not the phase). The model is insensitive by construction: every internal slot inside the window is video's, so a one-slot shift changes no count and no rate. A logic analyser on `DCYC`/`LOAD` against `DE` across one line counts the positions. |
| G11 | The sync block's compare constants the drawings do not print — `VSYNC` at 508 in colour or 510 in mono first — and with them where the vertical window puts the 113 blanked lines | **`read`** | The reconstruction asserts `VSYNC` at `vsc == 508`/`510` and the model's frame is 313 lines either way; the vertical counter and its compare sit in the sync block of sheets 26–30, whose text layer carries the nets and not the constant (`research/gstmcu-silicon-implementation.md` §5.3; `research/memory-bus-slots.md` §2). A 600 dpi crop of that block settles it with the owner's eyes — and the same block is why the split of the 113 blanked lines between the top and the bottom of the raster is not in the record either: no drawing prints the compares that would put it there. |

## 3. The GST Shifter (U401)

Study: [`research/gst-shifter-implementation.md`](../research/gst-shifter-implementation.md) §7.

| # | question | state | what settles it |
|---|---|---|---|
| S1 | The palette's four-bit weights (`1 8 4 2`) | **`documented`** | Atari's own register table and its worked fade sequence; two independent implementations (Hatari's table, the RTL's rotation) reproduce it. Nothing to measure. |
| S2 | Does a byte write to the palette duplicate into both halves? | **`documented`** | Hatari encodes it with worked examples (`move.b #7,$ff8240` → `$0707`) and the cause is the transparent latch; the mechanism is documented, the behaviour is a model task. |
| S3 | Is a palette write visible inside its own line? | **`measured-elsewhere`** | ijor's trace of the transparent latches, plus the entire Spectrum-512-style demo corpus, which is a hardware witness by construction: those effects do not work unless the write lands mid-line. |
| S4 | Does a non-zero pixel offset make U400 fetch one extra group? | **`documented`** | ijor's GLUE state machine (`PRELOAD`) and the design's own `$FF8265` handling: four extra groups in low res, one in high. Model it. |
| S5 | The ladder's per-bit resistor values | **`open`**, and it is an **analogue** question | A meter on `U405`'s outputs. Four weighted resistors per channel are established; their values are not, and the model stops at the digital pin, so nothing depends on them. |
| S6 | The Microwire frame's length and rate | **`documented`** | The board article and Atari's example: 1 Mbit/s, a mask that decides which bits clock out, 11 clocks for `$07FF`. A model task. |
| S7 | The sound DMA FIFO's depth (carried as four words from Steem) | **`open`** — the row that ticket [#26](https://github.com/laurentprudhon/the-st/issues/26) has been carrying | `SREQ` is the chip's own output, so software cannot starve the buffer to count its depth: it needs a logic analyser on U401 pin 36 under a frame written to overrun, or a franker reading of the reconstruction's own comment (which argues only that two words is too few). Nothing else in the machine depends on the figure — it changes when a sound word is dropped, not whether the path works. |
| S9 | Which pins 35, 52, 55, 72 and 76 carry — and therefore where the reset condition's second input comes from | **`read`** | A pin-name reading on the drawing, not a measurement: the 84-pin symbol's remaining unnamed pins are a 600 dpi crop each (`research/gst-shifter-implementation.md` §8). It decides nothing the model does today; it decides whether the internal reset has one input or two. |
| S10 | Is the `$FF8265` non-zero-to-zero bug this chip's or U400's? | **`open`** | Both are plausible and the group boundary is shared: the extra group is fetched by the System Control Unit and shifted here, so the off-by-one can live on either side of the wire (`research/gst-shifter-implementation.md` §4.7). The probe is experiment 4 of that study's §7 with `$FF8265` written 8 → 0 mid-line. |

## 4. The DMA controller (U300)

Study: [`research/dma-controller-implementation.md`](../research/dma-controller-implementation.md) §7. This is
the subsystem where the search paid off most: two of its seven tests are already answered by a vendor
document that the study did not use.

| # | question | state | what settles it |
|---|---|---|---|
| D1 | The select's width, and the `$FF8600` alias | **`documented`** | Info-Coach's *DMA / WD1772 Programming* document: `$FF8606` bit 3 selects `HDCS*`/`FDCS*`, and the mode register is the only thing that arms a transfer. The alias behaviour follows from the decode arithmetic. |
| D2 | Status bit 0's polarity | **`documented`** — the study's open conflict is closed | Same document: *"Bit 0: DMA error status: 1 = no error; 0 = error"*, and *"Bit 1: Sector count status: 0 if count has reached zero"*. So the Atari-side reading is `1 = no error`, and the "5 sources against 2" conflict in the study's §5.3 is decided by the vendor's own prose. Correct that section rather than measuring it. |
| D3 | The device window's high byte | **`documented`** | Same document's register table plus the 8-bit device port's wiring: the high half floats to ones. |
| D4 | `RDY`'s shape and rate | **`measured-elsewhere`** | The study's own burst arithmetic (8 words, 32 clocks, 32 bursts a sector) is derived from the DMA document's timing and matches the emulators' behaviour; a scope would show the same envelope. |
| D5 | The counter's readback cadence | **`open`** | Nobody has published whether a read of `$FF8609/0B/0D` can disturb a transfer in flight; the study calls it a documented behaviour with no model. Recorded. |
| D6 | The reset state of a chip with no reset pin | **`open`** | Power-on state after a warm boot. A test program and a cold/warm boot; no other route. |
| D7 | The double strobe | **`documented`, modelled 2026-12-09** ([#95](https://github.com/laurentprudhon/the-st/issues/95)) | Atari's own guide states it and no emulator models it. Modelled as U300's strobe arming: a device-window byte with no mode write since the last one is pulsed twice (`design/disk-path.md` §4.7, `check-disk`'s three rows). The **fact** is `documented`; the trigger's **width** is `ours`, read off one sentence, and §7.7's probe is what would narrow or falsify it. |
| D8 | How the direction reaches U400 — a latched copy of `$FF8606`, or a net the symbol does not name | **`read`** | The symbol names `CR/W` on the device port and nothing that carries direction to the GSTMCU (`research/dma-controller-implementation.md` §4.4). A crop of the two symbols and the §4.1 net column settles it; nothing depends on it while the model drives data only. |
| D9 | The priority between `FDRQ` and `HDRQ` if both assert | **`open`** | Nothing in the record ranks them, and ADR 0007 forbids inventing a ranking; mode bit 7 gates one of the two, so the interesting case is a mode write landing between two requests. The probe is a scope on both request lines with the mode word rewritten mid-sector (study §7 test 4). |
| D10 | The silicon FIFO depth, and whether the write direction's 32-byte prefill is one operation or two | **`open`** | The 16-byte depth is Atari's own "what logically looks like a sixteen byte FIFO", not a measured count, and the prefill's shape is the model's (`research/dma-controller-implementation.md` §4.6). A scope on `DRQ` against `CA1` with a one-word transfer measures both. |
| D11 | What the reserved mode bits (0 and 5) do, and whether bit 6 is ignored at the pin or only in the models | **`open`** | Three emulators ignore the three bits and no document assigns them (`research/dma-controller-implementation.md` §5.5). A write-and-read on a real chip answers it in one line; nothing in our model depends on it. |
| D12 | Why `DRQ` is measurably shorter on the last two bytes of a sector | **`open`** | The field literature records the irregularity and no document explains it; it is where the FIFO's flush meets the device's last request (`research/dma-controller-implementation.md` §8). A scope on `DRQ` across a sector boundary with a known image measures the two-byte tail. |

> **2026-12-02, #127 — the write direction landed, D10 stays open.** `Disk.Supply` pulls each
> sixteen-byte block *from* memory through the System Control Unit's burst (then `ReadDiskBurst`, and
> since #163 the burst's eight word cycles) and hands its bytes to
> the controller's data register at the block's own instants; a sector written from RAM and read back
> into a different window round-trips byte for byte (`check-disk`, the write-direction rows). The
> model still has **one** FIFO: nothing prefills two blocks before the gate opens, so D10's 32-byte
> prefill and its grant remain the part of this path no instrument here measures. The row is not
> closed by the landing.

## 5. Machine-level questions

| # | question | state | what settles it |
|---|---|---|---|
| M1 | Which nets are open-collector / multi-driver ([#23](https://github.com/laurentprudhon/the-st/issues/23)) | **`read`** | A schematic read, not a measurement — and the blitter's contribution is already known: `BR` and `BGACK` are **wired-OR** (open-drain on the 68000 side and on this chip's pads), `BG` is point-to-point, and the blitter's `BGO`→`BGACKI` is a second segment of the same chain. |
| M2 | The real pin-event rate ([#18](https://github.com/laurentprudhon/the-st/issues/18)) | **`ours`** | An *emulator* measurement: instrument a reference emulator. Nothing to do with a board. |
| M3 | The peripherals' `/RESET` receivers ([#101](https://github.com/laurentprudhon/the-st/issues/101)) | **`documented` in part — measured 2026-12-11 (#101, #213 for the FDC and the disk DMA, #214 for the IKBD)** | The CPU's own hold is captured in the corpus (124 clocks) and asserted by `check-reset` (two records, 496 ticks apart). The reference's receiver list is one function — Hatari's `customreset` (`src/cpu/hatari-glue.c:48`): the IKBD, the GLUE/Shifter, the PSG, the MFP and the FDC, and **no** blitter, DMA controller or System Control Unit. §5.1 carries the per-chip table of what each clears and what this tree does at the asserting edge; the MFP, the PSG, the Shifter, the FDC, the disk DMA's transfer state and the IKBD are subscribed — the first five move neither the boot's pair nor its two folds, and the IKBD moves the digest's bookkeeping and not the stream (§5.1 says why) — while **the ACIA and the blitter's `XRESET` are the residue**, each with its own line, because the board and the reference disagree. **#239 landed the wire's second driver** — `ResetNetwork` (id 9), with the CPU's own re-entry at the release — so a reset now has a *beginning* the host can ask for; what that driver clears is the pin's receivers and no more, so the residue above is unchanged by it. |
| M4 | The DMA-chip relay versus the blitter's direct request | **`documented`** | Both studies plus Info-Coach: the DMA asserts `RDY` and the GSTMCU performs the cycles; the blitter drives addresses and takes the grant. This row exists because it is the one contrast every summary of the machine gets wrong. |
| M5 | Which slot each client actually occupies — the blitter's and disk's share of the bus, and the STE's internal share | **`open`** | `design/partition-audit.md` carries the estimate and flags it as an estimate; the studies give the per-access cost and not the scheduling (`research/blitter-implementation.md` §4.2, `research/dma-controller-implementation.md` §4.2). A cycle-counting program with a scope on `BGACK` and `AS` would measure the share; nothing in the model depends on the average, only on the order. |
| M6 | The shipped mask of the three customs that have no decap (U400, U401, U300) | **`unmeasurable`** | No STE custom has been decapped, so the mask cannot be read off a die; the GSTMCU's archive holds three revisions differing in cell count, and the Shifter and DMA have no drawing at all (`research/gstmcu-silicon-implementation.md` §9, `research/gst-shifter-implementation.md` §8). It matters only for which stack a settled behaviour lives in — never for what the machine does. |
| M7 | The readings still owed on the board | **`read`** | `design/board-inventory.md` §6's remaining items: U400's `MAL0`–`MAL9`, `CLK` and ground pins; the two "all pins unverified" symbols (`U502`/`U503`, `U508`); and the redraw-versus-photographic-scan check for the GSTMCU. Every one is a crop and the owner's eyes, and none blocks a model change. |
| M8 | What a 1 MB machine answers between `$100000` and `$3FFFFF` — the RAM window is 4 MB and 1 MB is fitted | **`ours`, settled 2026-12-28** | *Added 2026-11-28 by book 2.4.* The decode compares only the address bits the fitted banks need (`research/gstmcu-silicon-implementation.md` §6 item 8), which leaves two readings: the window mirrors the fitted RAM, or the upper 3 MB is not decoded at all. Nobody published either. Hatari models the second (void: reads 0, no fault) and says so in `hatari/src/cpu/memory.c` `memory_map_Standard_RAM`. **The mirror is ruled out by TOS 1.62 (#687), which walks the window**: its memory test (`$E0015C`–`$E0019C`) steps 128 KB at a time — writes a 43-word pattern, reads it back, clears it — with its own bus-error handler at vector 2, and sizes the machine by where the pattern stops coming back. The pattern is the same in every block, so a mirror passes every step: the model's old alias (`address & $FFFFF`, #34's answer for the boot's early stack at `$602E0206`) made TOS 1.62 report 4 MB on the 1 MB machine — screen at `$3F8000`, TPA below it — and 1st Word Plus's zero-fill to the screen base then wrapped over the vector table and halted at `$00171A`. With the upper window not decoded, the same boot sizes 1 MB (`$100000` top, screen `$F8000`) and the editor runs; both folds stay byte-identical, so EmuTOS's boot never reads there. The model answers a bus fault (the cycle has no answer — `Access`'s own rule, `TranslateRam` returns −1). Whether the silicon faults or floats the data bus (Hatari's void) is still unpublished: the witness rules out the mirror only. |
| M9 | What the processor is presented with at addresses 0 and 4 after a reset — the ROM's own header, or something the decode installs there | **`read`** | *Added 2026-11-30 by book 6.3 §1 and 6.10.* The image is built for the answer (a two-byte branch, then `reseth: dc.l _main` at offset 4 — `bios/startup.S:114-119`), and every machine that runs the ROM must present those two longwords; but nothing in the tree says which part answers the fetch or how the decoder arranges it. Settles it: a reading of U400's sheet for what the decode drives at reset — a `read`, not a scope. **The oracle was read on 2026-12-01 and it answers by copying, not by decoding**: `hatari/src/stMemory.c:251–252` writes the ROM's first two longwords into RAM at `$00` and `$04` as its default configuration ends (*Mirror ROM boot vectors*), and Hatari's ROM bank is mapped only at `$E00000` (`hatari/src/cpu/memory.c:1783`). The ROM is built for that fetch from either side — `bra.s _main` at offset 0, `reseth: dc.l _main` at offset 4 (`bios/startup.S:114-119`) — and its first longword is not a stack: `_main`'s opening instructions set no stack at all (`bios/startup.S:189-200`), so a garbage SSP is harmless while the PC is the reset handler. What stays open is *which part* presents those bytes; **the model now presents them from the low RAM** — `Machine.LoadRom` mirrors the image's first two longwords into `$000000`/`$000004` (the oracle's own sentence above, adopted 2026-12-12 by #239), because a warm reset (`Machine.Reset`) does not re-arm the overlay and a processor re-entered at `$000000` must find the vectors there. The boot is byte-identical with the mirror in place (`boot --frames 1400`: digest `a61f107a…`, stream `17fb76c0…`, desktop 786, `pops_per_frame` 37 646.5) — the guest never reads those eight bytes while the overlay is off — and `check-host-reset` is the row that grades the warm path. |
| M10 | Does a guest's Timer D interrupt arrive — is Timer D a wake source? | **`ours`, settled 2026-12-31 (#738)** | *Added 2026-12-29 by #693; settled by #738 the same month.* Not a hardware unknown — the MC68901 datasheet defines Timer D and both oracles run it live; the owner lifted the 2026-12-16 ruling and the model's Timer D is now a **live interval timer gated on source 4's enable**: `UpdateTimerD(instant, oldField, newField)` on `TCDCR` bits 2–0 mirrors Timer C, an enabled `ExpireTimerD` sets pending source 4 (`IPRB` bit 4, vector `$44`) and re-arms from `TDDR` with the 625/48 carry, an enabled expiry anchors `Channels.TimerD` (0x4A), and `TDDR` answers live at the `DS` edge; while IERB bit 4 is clear the rollovers are arithmetic at the accesses that see them (`CatchUpTimerD`) with no date, anchor or pending (`SetPending`'s enable gate), and enabling arms the next expiry from the current phase (`TimersAndEvents.cs`; `design/timers-and-events.md` §2, §3, §5, §6, §8). Witnesses: `check-timers-interrupts` 67 assertions / 0 Timer D notes (live read, source 4, vector `$44`, and a gating row), `check-mfp-corners` 23 (the Timer D twins of the armed write and the DS latch); **Speedball 2 (Pasti Original)** boots to its intro (`final.ppm` sha256 `bc00805f…a7006`) under EmuTOS 1.4 UK and TOS 1.62 UK; **Spectrum 512** — the original witness, `$BF54` wait, `$B8CA` arms Timer D — reaches its Timer D handler and its editor on the P1-patched disk under EmuTOS 1.4 (1 095 expiries after the launch, `IERB=$70`, source 4 in service; screen face in the #738 record). The USART stays the stub (sources 9–12 never set, `TDO` dropped). |

### 5.1 The reset row — what a `RESET` instruction clears, per chip (#101)

The instruction's own timeline is settled (two records, 496 ticks apart, `check-reset`), and the
receivers are the question this table answers. **The reference's list is one function**: Hatari reaches
`customreset` (`src/cpu/hatari-glue.c:48`) when the CPU core runs the instruction, and it calls
`IKBD_Reset(false)`, `Video_Reset_Glue()`, `PSG_Reset()`, `MFP_Reset_All()` and `FDC_Reset(false)` — five
receivers and no others. The blitter, the DMA controller and the System Control Unit are not among them.
Below, "the edge" is the asserting one: the line is a *level* for 124 clocks, so a part acts once, when it
goes low, and a subscriber reads the level at its own clock rather than the record's carried value.

| package | the tree's entry point | what the reference clears on `/RESET` | what this tree now does at the asserting edge | state |
|---|---|---|---|---|
| U203 MFP (M68901) | `TimersAndEvents.ResetRegisters()`, and `Reset()` for power-on | `MFP_Reset` (`src/mfp.c:519`): the twenty registers 0 (GPIP, AER, DDR, IERA/B, IPRA/B, ISRA/B, IMRA/B, VR, TACR, TBCR, TCDCR, TADR, TBDR, TCDR, TDDR), the four counters 0, TAI/TBI 0, the pending and in-service state cleared | the register file, `DDR` = 0 (every line an input), the pending/enabled/masked/in-service words, the four deadlines and the delayed TAI transition; the IRQ line it may have held is retracted at the edge (`UpdateIrq`). The **pins keep their levels** and the record cursors stay the engine's | `documented`, modelled |
| U202 PSG (YM2149) | `Sound.ResetPsg()`, and `Reset(long)` for power-on | `PSG_Reset` (`src/psg.c:208`): the select 0, the read latch 0, R0–R15 0, port A `$FF` (both ports inputs, pull-ups) | the same, plus the three tone counters, the noise generator and the envelope, on the counters' own 250 kHz grid; **not** `SAMPMOD`, the FIFO, the sample clock, the Microwire link or the LMC1992 — those are U401's and the LMC's, and neither is behind this pin (`DmaSnd_Reset` is not in `customreset`; P9) | `documented` in part — P6: the cleared latches are a declared seed |
| U401 Shifter | **none — the part has no reset pin** (`research/gst-shifter-implementation.md` §8: its only reset condition is `LOAD` and `CS` asserted together) | `Video_Reset_Glue` writes `$FF8260` = the monitor's mode, but on this board that write has no pin behind it; the scroll offsets' reset values are unread either way | nothing, and that is the row: **`$FF8260` keeps what the guest wrote across the edge**, which is what `check-reset` asserts | `documented`, closed |
| U301 FDC (WD1772) | `Floppy.ResetRegisters(at)`, drained by `ApplyReset()` at the edge | `FDC_Reset(false)` (`src/fdc.c:1189`): CR 0, STR 0, SR 1 (type I), step direction 1, the command state null, the interrupt cleared, the index pulses lost, DMA status 1 and mode 0; **TR and DR kept on a warm reset** | the warm content at the asserting edge: CR 0, SR 1, the command state null (`BUSY`, the pending slot, the transfer's start/length/served), the result nibble back to the Type I image, `INTRQ` cleared **at the edge** rather than by a status read, `DRQ` released if a transfer was live, and **TR/DR kept** — the row that says the reset is warm. The motor drops (STR's bit 7), which is how the index pulses are lost; the step direction has no register here (the command word's bit 5, per command). A command written inside the 496-tick hold survives, a command written before it does not — the queue's records at or before the edge are discarded. The subscription is the fifth input on the idle loop's wait **and** on `SettleAt`, so a command suspended in its own spin-up is cancelled at the edge and never resumes | `documented`, modelled ([#213](https://github.com/laurentprudhon/the-st/issues/213)) |
| U201 ACIA (6850, keyboard) | none | nothing: the 24-pin package **has no reset pin** (`design/board-inventory.md` §3.10), so Hatari's `ACIA_Reset` (`src/acia.c:334`) only restarts the timers, and its own comment says so | nothing: the part's only reset is the control register's two master-reset bits, which the model already implements (`check-acia`'s master-reset row asserts `$02`) | `documented`, closed |
| U101 Blitter | none | **nothing** — `customreset` does not call `Blitter_Reset`, though the pad ring carries `XRESET`/`XRES` (`research/blitter-implementation.md` §3) | nothing | `read` — the board and the reference disagree on this receiver |
| U300 DMA controller | `Disk.ResetTransfer(instant)`, called from the FDC's receiver | `FDC_Reset` writes the transfer's own registers because Hatari's FDC module owns it: `FDC_DMA.Status = 1`, `FDC_DMA.Mode = 0`, then `FDC_ResetDMA()` — the FIFO emptied, the sector count 0, the transfer's cursors cleared — and **`ff8604_recent_val` kept**, which only the cold path clears (`src/fdc.c:1207`, `:1228`) | the same, and it is **the reference's clear, not the pin's**: mode 0, sector count 0, bytes-in-sector reset, no error, the FIFO emptied, the served-transfer cursors dropped; the device window's last value and the strobe arming (#95) stay. The part's symbol carries no reset input (`research/dma-controller-implementation.md` §3.1), so the call arrives through `IFdcSignals` — the MFP → SCU seam's shape — and this row is the machine's sentence about which authority a `RESET` mid-transfer follows: the reference's | `documented`, modelled on the reference's authority ([#213](https://github.com/laurentprudhon/the-st/issues/213)) |
| U400 GSTMCU | `SystemControlUnit.ApplyReset()`, and `Reset()` for power-on | `Video_Reset_Glue` writes `$FF820A` = 0, and that register is this block's `SYNCSEL`; the board's net reaches the package (`design/board-inventory.md` §4.7's fan-out, `LRESB` in the reconstruction §5.7) | `SYNCSEL` **0** at the asserting edge, compared against the store's own instant so a write made inside the hold stands (the latch is transparent while the line is low, §5.7); the overlay latch at address zero is left as it stood — whether the pin re-arms it is `read`, and no row claims it. Applied at the chip's first wake at or after the edge — **not** as a sixth wire on its wait, which cost 1.32 ms a frame on the desktop window when it was tried (#101's gate) — and every observer of the register is a wake, so the answer is the same at every instant a program can see. The counters, the arbitration and the video timing are not the instruction's | `documented` in part |
| the IKBD (6301, behind U201) | `Controllers.ResetKeyboard(long)` for the pin, and the construction for power-on | `IKBD_Reset(false)` (`src/ikbd.c:500`): the SCI cleared and the boot ROM entered, **the clock RAM kept** — it calls `IKBD_Boot_ROM(false)` (`:533-598`), the routine the host's `$80 $01` command runs too | **`BootRom`**, shared with the `$80` command so the two doors cannot drift: both buffers emptied, the key state and the scan's firmware cursors cleared (the switches' `_closed` and the encoder's `_phase` kept — they are the hand's), the mouse relative with its threshold 1,1 and the origin at the top, the stick in event mode (`AUTOMODE_JOYSTICK`, `:558`), the scan restarted at column 1, and **the boot timer armed**: `$F1` is not queued by the boot but sent when the timer expires 502 000 cycles later, together with the window's close (#238, `:617`, `:637-651`). **The six BCD cells are kept**: `IKBD_Reset(true)` is the cold variant (`:540-547`) and not this instruction. The SCI's clear is the **receive side's** — there is no shift register to clear (`design/input-path.md` §4's ruling) — so the character on the wire when the edge lands dies (`_receiveBarrier`, one character past the edge) and one the host writes *inside* the hold lands | `documented`, modelled — the boot state is the transcription's own reading of the reset path, not an instruction trace (#143 is the part) |

**Why the three that landed are pair-neutral, and what that is evidence for.** The boot executes `RESET`
once, at tick 1416 of a `--frames 800` run, and EmuTOS writes the MFP's vectors, the PSG's registers and
`SYNCSEL` *after* it. Subscribing the MFP, the PSG and U400 leaves `run.digest` and
`run.stream` byte-identical (`89804647…` / `18dfb5fc…`, desktop 786, 38 071.4 pops a frame) and both 1400-frame
folds unmoved (colour `4c060260…` / `59ceddae…`, 786; mono `b60344df…` / `b475e68b…`, 776) — the receivers
clear state that nothing reads before it is written again. What did move is the wake bookkeeping, and it is
the only place these subscribers are visible: `check-mfp-trace`'s boot chain goes from 130 004 to 130 006
wakes (one per edge) with its scripted leg untouched, while `check-scu-trace`'s chain does not move at all —
U400 sees the edge at a wake it already had, and that is the price rule this table now carries. A moved
desktop frame or fold would have been the finding instead: it would say a guest program written before the
edge reads a register the reference clears.

**#213's two rows: one is the pin's, the other is the reference's.** The FDC's receiver is the board's: the
net reaches `MR` (pin 13) and the content is `FDC_Reset(false)`'s warm image — CR 0, SR 1, the command state
null, the interrupt cleared at the edge, **TR and DR kept**. That last clause is the ticket's sharpest row:
a model that clears everything passes every row that never writes a track register. The disk DMA's share is
**not** the pin's — U300's symbol carries no reset input — but the reference's FDC module owns the transfer
and writes the DMA's status and mode itself, so this model follows the reference through the same cross-chip
seam the MFP uses for the SCU (`SetMfpInterrupt`), and the U300 row above says which authority it follows: a
`RESET` mid-transfer leaves the guest the reference's machine. Neither clear moves the guest: measured on the
branch that carried them alone, `run.digest` and `run.stream` stayed byte-identical to the parent
(`363fad88…` / `bc6bc2cc…` at 800 frames, desktop executed 786) and both folds unmoved, because the boot's one
`RESET` (tick 1416) arrives before EmuTOS writes either part — the same shape #101's three had. In this tree
the digest itself is `#214`'s movement and `run.stream` is still the same stream; the paragraph below says why.

**The Shifter's row is the correction, not a receiver.** The first cut of this table put the clear on
`$FF8260` because the reference's one function writes it; the part has no reset pin at all
(`research/gst-shifter-implementation.md` §8), so the write has nothing behind it on this board, and the row
is now the one that *does not move* — `check-reset` asserts the mode surviving the edge. That is also the
shape of this table's contract: a row is a receiver only where the pin and the reference agree.

**#214's IKBD row is the one receiver that moves the digest, and the movement is the finding.** The boot's
`RESET` at tick 1416 now enters the IKBD's boot state: the six BCD cells are kept (`IKBD_Reset(false)`), the
walk restarts at column 1, and `$F1` is offered at 1416 — where the ACIA is still unprogrammed, so the part
drops it by the rule of `design/input-path.md` §5.6 (rule 1: a boot's `$F1` must not arrive before
TOS writes `$96`). `run.stream` is byte-identical (`bc6bc2cc…` at 800 frames, `17fb76c0…` at 1400) and the desktop
is still executed at 786: **the guest reads nothing different**, which is what makes this a bookkeeping
movement rather than a behaviour change — the counters (`PinResets`, `BytesSent`, the ACIA's
`UnprogrammedDrops`) and the walk's phase. `run.digest` moved (`363fad88…` → `2ea14dca…` at 800 frames,
`a61f107a…` at 1400), and the pair is the owner's to bless, not a session's.

Two more readings this row settles. **The boot state is one routine, not two**: `$80 $01` and the pin both
enter the ROM's boot code with the clock kept (`ikbd.c:519-523`), so `Controllers` has one `BootRom` and two
counters — `Resets` is the command's, `PinResets` is the pin's, and a panel that added them would lie.
**And the transcription's version byte stays `$F1` on the reset**, because the cold answer `$F0` is a
first-release reading this tree does not record: a reset's greeting is the warm one.

**#238: the greeting moved to the boot timer's expiry, and the boot moved with it.** Until #238 the boot
state queued `$F1` and the window closed when the byte left the ring — one character, 1.28 ms, and the
register's K4 row said so (§6). The reference has one timer instead: `IKBD_RESET_CYCLES` (502 000 cycles)
armed by `IKBD_Boot_ROM`, run out by the handler that *also* sends the version byte (`ikbd.c:108`, `:617`,
`:637-651`). The model now runs that timer, and two things changed with it: nothing leaves the IKBD while it
runs (the reference's `IKBD_Send_Byte_Delay` returns early, `:1022`), and the self-test's stuck-key breaks
are held and sent at the close ahead of `$F1` — the test *is* the timer. **The boot reaches the desktop at
frame 789 instead of 786**, because EmuTOS waits for the greeting before it hands over: the missing 63 ms was
being spent, silently, at the old one-character answer. So this ticket is the first of the reset rows to move
the pair for a reason of its own rather than by bookkeeping: `boot --frames 1400` now reads
`a92b5f47…` / `53ce4ce5…` (desktop 789, `pops_per_frame` 37 648.3) against #214's `a61f107a…` / `17fb76c0…`,
and both wake goldens moved with it (`check-scu-trace` 4 042 403 → **4 043 855** wakes, `check-mfp-trace`
130 006 → **125 755**). A real machine's boot has this delay; the 786 was this model's shortcut, and the
owner blessed the correction on 2026-12-12 ("bless the folds") — the pair at 789 is the machine's own timing
from here.

## 6. The four standard parts (U203, U301, U200/U201, U202)

Study: [`research/standard-parts-implementation.md`](../research/standard-parts-implementation.md). These
parts are the campaign's opposite case — complete datasheets — so almost nothing here is `open`: a
datasheet answer is a *task*, and a wiring answer is a *reading*. What is left for a board is only the
pin-level reading of two nets and one strap.

| # | question | state | what settles it, and what is already known |
|---|---|---|---|
| P1 | Which of the YM2149's pins 24/25 is `A8` and which `A9` | **closed 2026-11-28** — the board wins and the datasheet is the suspect | The owner read the straps: `24 → VCC`, `25 → VSS`, i.e. `A8` 24 / `A9` 25. The datasheet's own programme wants `A8` = 1, `A9` = 0, and a mismatch drives `DA7–DA0` to high impedance — which would kill both the sound and the floppy select on this machine. So the redraw is right and Yamaha's pin figure (copied by Hatari) prints the pair transposed; a continuity check on a bare part would falsify it (`research/standard-parts-implementation.md` §9.4). |
| P2 | What clocks the WD1772 (`CLK`, pin 18) | **closed 2026-11-28** | `SCLK` — the 8.010613 MHz oscillator, the same clock the Shifter's sound divider and the CPU run on. The owner traced it; the part is 0.133% over the datasheet's 8 MHz ±0.1%, which MFM absorbs because the data separator locks to the data (bit rate becomes 250.3 kbit/s), `research/standard-parts-implementation.md` §4.2. |
| P3 | Which nets reach the MFP's `TAI` (19) and `TBI` (20) | **closed 2026-11-28** | `TAI` is wired to **`U900` pin 13 (`Q7`)** — the shift register's last stage, so the delay is in the path — and `TBI` carries a net labelled **`DE`**. The owner traced both, which is also the board-level confirmation of the 74LS164 story (§7 of the study). |
| P4 | The `XSINT`→`TAI` delay's exact value on *this* build | **`derived`**, one measurement away | 8 stages at `CLK2`'s 2 MHz is 4 µs = 32 CPU clocks, and the STE article and Hatari's comment agree. A frequency counter on `TAI` against a DMA-sound frame end would show it; until then Timer A's pending instant is 128 master ticks late, one constant (`design/timers-and-events.md` §10.1). |
| P5 | The YM2149's noise polynomial | **`measured-elsewhere`** — added 2026-12-03 by #157 | David Savinkoff's measurement on real hardware: a **17-stage** shift register with taps **17 and 14**. Hatari carries it (`hatari/src/sound.c:966-980`: `RndRack>>1 ^ 0x12000`), the study records only the noise *period* formula, and the model adopts the sequence with that provenance — the check asserts the recurrence and the 2¹⁷−1 period it implies, and labels the polynomial `inferred` from our side. A capture of a real STE's noise pin would close it; nothing else in the model depends on which taps, only on the noise's rate. |
| P6 | Which latches the PSG's `RESET` pin clears | **`open`** — added 2026-12-03 by #157 | The datasheet names the pin and no source names the cleared state, so the model **declares** a seed: all sixteen registers zero (`R7` = 0 makes both ports inputs, and the pull-ups read `$FF`), the counters at zero, the shift register at 1 (Hatari's `RndRack = 1`, `hatari/src/sound.c:957`). `design/sound-path.md` §3.4's dated note carries the same sentence. Settles it: hold the part in reset, release it, and read `R0`–`R15`, `$FF8800`/`$FF8802` and both ports — or a board whose ROM relies on a non-zero power-on register. The `check-sound` reset row asserts *our declared* state and says so. |
| P7 | Whether the sound DMA's divider free-runs, or starts at `SCNTL`'s enable | **`open`** — added 2026-12-04 by #158 | The model starts the sample grid at the enable's edge: the first sample comes one period later, and a re-enable restarts the grid rather than replaying what it missed. No source says which the part does, and nothing in the occasional software this machine runs today can see it (a program can measure the first sample's instant only by polling the latches; #160's block publishes the samples and their stamp to the *host*, not to the machine's software — dated 2026-12-05). Settles it: enable the channel on a known tick and read the first non-zero entry against the block's stamp. `design/sound-path.md` §4.2's dated note carries the same sentence. |
| P8 | How many words a stopped channel plays out | **`derived`** — added 2026-12-04 by #158 | A stop leaves the FIFO's words in it and the sample clock keeps running until it is empty (§4.4's "a one-shot frame that has ended" is read as the empty FIFO); the latches then hold. The alternative — the enable's fall silencing the converter at once — contradicts §4.4's held latch, so this is a reading rather than a choice. Visible to software only as the last sample's value, one to four samples after the frame's end. |
| P9 | The LMC1992's power-up state, and whether a warm reset clears it | **`documented` + `derived`** — added 2026-12-04 by #159; the second reset kind since 2026-12-12 (#239) | The datasheet states the power-up state ("volume and fader are at minimum and tone controls are flat") and the part has **no reset pin** — so the model declares that state (volume 0, faders 0, tone code 6, selector `OPEN`) at power-on, and `Sound.Reset` is the host's power-on path rather than a warm one. Hatari's `DmaSnd_Reset` deliberately does not clear the Microwire registers. **The machine has a warm reset since #239** (`Machine.Reset`, the wire's second driver), and it reaches this part only through the PSG's `RESET` pin, which the LMC is not on: the link's registers are kept — the PSG's file is cleared and nothing of the Microwire's link is. |
| P10 | The PSG/DMA relative level and the path's polarity | **`unknown`, carried as Hatari's T3 calibration** — added 2026-12-05 by #160; the level scale **re-cut 2026-12-19 by #424** | The datasheet and the article carry no number (`research/lmc1992-implementation.md` §6), so the mix declares Hatari’s: the DMA at **3/4** of one PSG voice — **byte × 48** in the block’s units, `hatari/src/dmaSnd.c:567`’s `-((256*3/4)/4)/4` with the low-pass’s gain 4 (`:1325-1338`), the two /4s the STE’s half-scale table (`sound.c:784-786`) and the low-pass — and **negated** (“the LMC1992 inverts the signal”, `dmaSnd.c:534-575`). The PSG’s level is the **measured 16-level by 3-voice table** (Paulo Simoes, `hatari/src/includes/ym2149_fixed_vol.h`), expanded to the five-bit envelope steps and normalised as Hatari does: three voices at 15 read 32 767, one voice at 15 read 17 344, one full-scale DAC byte 6 096 (before the LMC’s −1.0 dB). **#424, the owner’s ruling of 2026-12-19, put the table in the block** (`Sound.MixEntry`), not in the host’s analog stage; the block’s values are unipolar (the DC block is the host analog tail’s, #12), and the linear mix before it was 512 a PSG level and byte × 192 for the DMA (4× Hatari’s level). It is a **model choice, not a measurement**: #155’s F4 (a phase-coherent PSG+DMA mono sum on a real STE) is the falsifier, and a wrong polarity shows as partial cancellation, not as a level error. `design/sound-path.md` §5.3 and §6.4 carry the same sentence. |
| P11 | The tone network’s slope | **`unknown`** — added 2026-12-05 by #160 | The model implements Hatari’s shape — one first-order low shelf × one first-order high shelf, a biquad in Q16 — at the board’s **6.8 nF inflection** corners (142.6 Hz and 10 176.1 Hz) rather than the datasheet’s 8.2 nF evaluation circuit, and bypasses both bands at code 6. The two published breakpoints are 5.9× apart against a one-pole shelf’s 4×, so the shape beyond the corners is unverified; #155’s F1 (a +12 dB treble sweep whose −6 dB point is 4.65, 5.87 or 3.4 kHz) reopens it. The block’s rows measure the model’s own response against the transfer function recomputed in the check — they prove the arithmetic, never that the arithmetic is the part’s. |

| S8 | *(id kept: filed under §3 until 2026-11-29; its subject is the 6850)* What the ACIA does when the IKBD holds the line busy (ticket [#21](https://github.com/laurentprudhon/the-st/issues/21)) | **`documented`**, closed 2026-11-28 | The 6850's data sheet states all three cases: a one-byte receive register with an overrun flag ("neither the receive buffer nor the `RSR` is overwritten"), `CTS` high inhibiting `TDRE` ("the Transmit Data Register Empty bit is inhibited"), and `DCD` high inhibiting the receiver — so "busy" costs *bytes*, not time, and costs the transmitter only its status bit. The ÷64 clocking to 7812.5 baud is arithmetic on the 500 kHz reference (`design/timers-and-events.md`; `research/standard-parts-implementation.md` §5.2–§5.3). |

### 6.1 The floppy drive and the medium (2026-11-28, `research/floppy-media-and-images.md` §3, §8; `research/floppy-drive-mechanics.md` §4–§6, §12)

The drive and the diskette are the disk path's **analogue** half. None of these is in an image, and no imaging
tool measures it per disk; the model fixes the nominal drive and records the rest here. A1–A6 are the media
study's rows; A7–A11 are the drive study's, and the model/visual contract that consumes them is
`design/disk-drive-model.md`.

| # | question | state | what the record gives, and what the model does instead |
|---|---|---|---|
| A1 | Head alignment and azimuth on a worn drive | **`unmeasurable`** | A per-drive mechanical error, not a property of the media. The image carries the track *number*; the model has no head geometry to misalign, and adding one would be a different project. |
| A2 | Write current and the medium's coercivity | **`unmeasurable`** | Set by the mastering drive and the media batch; the copy-protection record uses it as the reason a weak bit cannot be copied, not as a number the model can consume.[51][52] |
| A3 | Media wear, dropout, and the marginal bits age produces | **`unmeasurable`** | An image can record the **instability observed at imaging time** (an STX fuzzy mask, an IPF `FZD`, SCP's raw flux), never the cause. The model reproduces the observed mask; it does not age the disk. |
| A4 | The reference drive's speed error, wow and flutter | **`open`** | The model's spindle is exactly 300 RPM and its index exactly 5 Hz. A tachometer on a real drive would bound the tolerance; the target is the nominal machine, so the row is a bound, not a task. |
| A5 | The preamp/AGC transfer curve and the DPLL's capture range | **`open`** | The WD1772's inspection window is 2 µs nominal; the part's *analogue* capture range and the drive's slicer are not in the datasheet. A bit-error-rate sweep against cell width would settle them; the model stops at the digital cell. |
| A6 | Write splice and erase behaviour when a sector is rewritten | **`open`, partly modelled** | IPF's own document says the analyzer cannot archive modified disks because a sector rewrite leaves undefined bytes in the gaps and a slight drift of the sector against the track (the write splice).[48] `design/disk-drive-model.md` §5 now specifies the byte-level window, marks the splice, writes a sector back in place and a raw track to a new file; the exact extent and bit phase are **A9**. |
| **A7** | **The spindle's spin-up/deceleration curve** | **`open`** | The specs give the endpoints (0 → 300 rpm in 480 ms; 505 ms to READY), not the shape. The model uses a linear ramp and 300 rpm constant; a logic analyser on `IP`/`MO` at power-on settles it (study E1). |
| **A8** | **Actuator dynamics, resonance, micro-stepping, seek errors at the 2 ms step rate** | **`open`** | The model uses one track per `STEP`, 3/4 ms intervals and 15 ms settle; the FDC's 2 ms rate is below the drive's 3 ms spec. A scope on `STEP`/`TR00` and a step-settle sweep settles it (study E2). |
| **A9** | **The write splice's exact extent and bit phase** | **`open`** | The model marks the gap 2/gap 3 window and the index gap; the first flux position varies with spindle speed and write timing. A write/rewrite test and a flux capture settle it (study E3). |
| **A10** | **The ST drive's erase-head timing and current** | **`open`** | The model uses the MC3471's 500 µs / 1 ms and 40 mA examples as defaults; the drive's internal values are not in its public specification. A head-current probe or the drive's schematic settles it (study E4). |
| **A11** | **The ST drive's index phase and burst tolerance** | **`open`; the model is nominal 0** | ECMA's ±400 µs is a drive bound, not a measurement of the ST's drive; the model sets index at track byte 0 and jitter 0 for v1. The read path is unaffected (self-clocked; the index only times the four-rev timeout); the TEAC's period is 197–203 ms (±1.5 %, up to ±94 bytes a revolution) and its burst error ±400 µs (±12.5 bytes); a Write Track's tail varies by that, and a protection measuring index-to-index could see it. An index-vs-byte-0 + jitter capture (study E1) settles it. |

## 7. The IKBD (HD6301V1)

Study: [`research/ikbd-implementation.md`](../research/ikbd-implementation.md). The part is a 6801-family MCU
running a mask ROM, so the study is a protocol study and what is left for a board is small: one cadence, one
floating line, and the rule behind a firmware quirk whose four known cases are already published. The two
buffer depths that used to be T3 numbers are now settled by the firmware itself and are recorded here as a
correction rather than as a question.

| # | question | state | what settles it, and what is already known |
|---|---|---|---|
| K1 | The exact matrix scan period — one pass over the IKBD's fifteen drive lines | **`open`** | The firmware scans one column per pass of its main loop, so the period is its instruction count; the column block is about 44 machine cycles at E=1 MHz and a full pass is fifteen of them, which bounds a pass at roughly 0.7–5 ms (hundreds of hertz) and does not fix it. A scope on `DR1` during a key press, or a cycle-exact count of every loop path, would. |
| K2 | The output ring's depth, and what is dropped | **settled 2026-11-28** — the row that used to say "8 in, 20 out, T3" | The ROM settles both: the command buffer is `$CD`–`$D4` with its counter `$CC` refusing a byte at 7 (**7 usable**), and the event/reply ring is `$D9`–`$ED` with its index wrapping at 21 (`cmpa #$15`) and a store test of `needed >= free` (**21 cells, 20 usable**) that drops the **whole report** it cannot fit. Hatari's "8 in, 20 out" is right in effect and wrong in size. |
| K3 | What an unplugged keyboard's floating `RXD` reads as | **`open`** | `$FF` (a break condition) and noise are both plausible, and nothing published says which; whether the ST's ACIA reports `OVRN`, `FE` or silence is the same question one level up. Pull the cable mid-session on a real machine. |
| K4 | The reset window: its length, and whether the four known command pairs are the whole rule | **`settled` 2026-12-11 (#238)** — the length by Hatari's own timer, the rule by its four flags | Hatari records `$08 $14`, `$08 $0B $14`, `$12 $14` and `$12 $1A` arriving during the self-test as the trigger for reporting mouse and joystick together, with *Barbarian* and *Hammerfist* named; nothing else in the record generalises it. **The length is not a guess**: `IKBD_RESET_CYCLES 502000` (`ikbd.c:108`, "between sending the reset command and receiving `$F1`") is armed by `IKBD_Boot_ROM` (`:617`) and run out by `IKBD_InterruptHandler_ResetTimer` (`:637-651`), which both clears `bDuringResetCriticalTime` and sends the version byte — one timer, 62.75 ms, and the greeting's date is the window's close. The same timer is why nothing leaves the IKBD inside it (`IKBD_Send_Byte_Delay`, `:1022`) and why the self-test's own comments name *Lotus Turbo Esprit 2* as needing 50 000 cycles of it. |

> **K4's ruling — 2026-12-11 (#238): the window is the boot timer, 502 000 cycles.** The model carried
> §5.1's one-character window until now, and the ticket that found the difference is right that a guest can
> see it: programmed ACIA or not, a command sent 2 ms after the reset now lands inside the window and one
> sent 63 ms after it does not. The window is `ResetWindowTicks` (502 000 × `TicksPerCpuClock`), armed by the
> boot state's two doors (the `$80 $01` command and the `/RESET` pin), and **the greeting is sent by the
> timer's expiry, not by the boot** — one instant for both, as `:637-651` has it. Two consequences are
> modelled with it: nothing leaves the IKBD while the window runs (`QueueReport` refuses and
> `ResetWindowDrops` counts, `:1022`'s early return), and the self-test's break codes are held and sent at
> the close ahead of `$F1`, because the test *is* the timer. What moved: the boot reaches the desktop at
> **789** frames instead of 786 (63 ms is 3.1 frames, and EmuTOS waits for `$F1` before it hands over), and so
> the pair and both wake goldens moved with it — a real machine's boot has this delay, and the old 786 was
> the shortcut. What did not move: every row of `check-controllers`, `check-input-view` and `check-reset`,
> rewritten to the timer's instant and green.

> **K4 built, its length then open — 2026-12-02 (#147).** The two latches are in `Chips/Controllers` and
> asserted (`check-controllers` rows 25–26: `$08`+`$14` inside the window keep both reports; `$12`+`$1A`
> inside it re-enable both). The window's reach, measured *then*, was the reset's own instant — `$F1` was
> handed to the ACIA in the same pass it was queued — which is the reading #238 corrected: the reach is the
> timer's, so the quirk now fires for every command that lands inside 62.75 ms of the reset. The other two statements stay:
> `$16`'s **port-0 byte is 0** (the model has one joystick,
> port 1's; port 0 is the mouse, and a mouse has no switches) and the monitoring pair's port-0 nibble is
> likewise 0. Neither is a hardware fact: both are what an empty socket answers in a model with one stick.
>
> **The two zeros closed — 2026-12-13 ([#311](https://github.com/laurentprudhon/the-st/issues/311)).** The model
> has a stick per port now, so `$16`'s first data byte and the monitoring pair's high
> nibble carry port 0's levels and trigger, `$FE` reports its switches, and DR4's low nibble is its four lines
> while the port is not scanned as a mouse. The paragraph above is kept as the dated reading it was.

> **K1 narrowed, not closed — 2026-12-01 (#21).** The guide's own tracking requirement puts a ceiling on a
> pass that reads the port lines once: 2 000 counts a second with the decoder needing a sample per quadrature
> state is 8 000 samples a second, so a pass at the band's own 5 ms (200 samples a second) could not follow a
> 10 in/s hand. The model therefore samples the port lines **every column** — 44 µs, 22 700 samples a second,
> 11 samples a count — which leaves the pass at **660 µs**, the band's low end, and makes the column period
> and the pointer's tracking one fact instead of two. The row stays `open`: the 44 µs is `derived` from the
> column block's 44 machine cycles, and a scope on `DR1` still replaces it.

> **D7 — the model's choices, recorded 2026-12-01 (#21).** `design/input-path.md` is the design; the table
> below is what it *chooses* rather than reads, so a later measurement edits one line instead of reopening a
> decision. **None of these is a hardware fact**, and the K rows above stay open beside them.

| what | the model's value | why it is a choice | the probe that would replace it |
|---|---|---|---|
| the reset answer's latency | **settled** since #238: `$F1` at `IKBD_RESET_CYCLES` — 502 000 cycles, 2 008 000 ticks, 62.75 ms after the boot state is entered, with the window closing at that instant | it was a choice (one character, input-path §5.1) until the boot's own length falsified it: EmuTOS waits for the greeting, so the missing 63 ms showed up in the desktop's frame | the reading stands on `ikbd.c:108`/`:617`/`:637-651`; the 0–3 000-cycle jitter Hatari adds is still not modelled |
| the matrix scan period (K1) | **modelled as the firmware's walk**: one column per resume, 15 to a pass — the column block's own 44 µs = 1 408 ticks, a pass 660 µs, ≈454 resumes a frame | the owner's instruction of 2026-12-01 is that the reader must see the scan (input-path §5.2); the block's 44 cycles are `derived`, the loop's other paths are not counted | a scope on `DR1` — the K1 row above |
| the port lines (K1's own constraint) | the mouse's two **quadrature pairs** and the pad's four switches are sampled **every column** (22 700 samples/s), the decoder accumulates, the threshold triggers a record | sampling once a pass would give 1 515 samples/s, under the guide's own 2 000 counts/s — so the reading is attached to the column, and that arithmetic is `derived` | a 2 000-count run in one second losing a count (input-path §11) |
| the pointer's reports | one count per quadrature state, one state per sample: at most **22 700 counts/s per axis**, and a fast flick is spread over its samples rather than applied at once | the real encoder cannot jump; the model refuses to fabricate a jump | a recording of a real mouse's edges against a scope |
| the reset window (K4) | modelled, on Hatari's rule (two latches inside the window), with the window **the boot timer's 502 000 cycles** — the same instant the greeting leaves (#238) | the rule is Hatari's T3 generalisation of the four published pairs; the length is `settled` on `IKBD_RESET_CYCLES` | nothing left to sweep: the reference's timer is the reading, and the model runs it |
| the time-of-day clock | six packed-BCD cells at `$82`–`$87`, the ROM/Hatari BCD limit table with day and month wrapping to 1 (75, 90), **no tick while month = 0**; `$1B` anchors the next tick one second after the command lands (ROM `$FA88`) | the rollover table and the `$1B` phase are the ROM's (`$FDCE`–`$FE29`, `$FA88`), reproduced by Hatari's `IKBD_UpdateClockOnVBL`; Hatari's `Clock_micro` stays free-running (oracle split) | a program counting `$FC` reads against `_nvbls` |
| `$20` / `$21` / `$22` | answer **nothing** | there is no core to load into, read from or execute — the deferral is [#143](https://github.com/laurentprudhon/the-st/issues/143) | one title that loads 6301 code |
| the joypad, paddle and pen block | **decoded and idle**: `$FF9200`/`$FF9202` answer the empty port's released bits (word access only), `$FF9211`–`$FF9217` and `$FF9220`/`$FF9222` a defined constant; **no host path feeds them** | scope ruling of 2026-12-01: *"we emulate the keyboard, mouse and joysticks, but not pads and pen"* (`design/input-path.md` §8; ADR 0017 §3.7's dated correction). The 2026-11-01 defer said the register was to be implemented — this narrows it to idle answers | a title that needs a pad, a paddle or the pen — and for a paddle, G5's law to measure |
| a byte with the ACIA unprogrammed | dropped, not queued | Hatari's rule (T3, `ikbd.c:1029-1035`): the IKBD cannot send before the host writes a divisor, and a boot's `$F1` must not arrive before TOS writes `$96` | a real machine with the ACIA left at master reset while the IKBD is asked to report |

## 8. The 68000 (U100)

Study: [`research/m68000-silicon-implementation.md`](../research/m68000-silicon-implementation.md); the model
comparison is [`design/cpu-silicon-todo.md`](cpu-silicon-todo.md), which is where this part's *code* residue lives
— twelve rows, each with a blocker or a ruling. What follows is the part's *evidence* residue: the six things the
die work did not settle, which the campaign's register was missing until the closing audit (2026-11-28).

| # | question | state | what settles it, and what is already known |
|---|---|---|---|
| C1 | A complete nanocode bit map (the ~40 named fields, not the 68-bit assignment) | **`ours`** | Two working cores decode it — FX68K identifies all control lines, rm68000 decodes 199 — but neither publishes a bit-level table. FX68K's RTL is public, so the map is a reading of that source, not a measurement: a session, not a board. |
| C2 | The `IRD` PLA bank's truth tables | **`read`** | Nobody has published them, and the block statement ("a ton of PLAs") is where the record stops. The die is photographed and delayered; a PLA plane at the archive's resolution would be read, not measured. Until then `Decode`'s families are the manual's list, which the study says plainly. |
| C3 | The internal clock generator beyond the `E` divider | **`unmeasurable`** | `eclock.v` extracts the divider from the netlist; what clocks it is inside the die's clock block and no photograph at the archive's resolution resolves it. Nothing in the model depends on it — `Pins.E` is undriven by ruling. |
| C4 | Die-revision differences (R9M and later, the `68HC000` CMOS conversion, the 68010's microcode changes) | **`unmeasurable`** | The die work covers one NMOS part; each revision is another die. It matters only if a corpus record ever disagrees with the manual in a way the 1983 photo cannot explain. |
| C5 | Why the micro/nanocode rows are laid out as they are (the address scramble's rationale) | **`unmeasurable`**, and academic | `rommap.txt` is readable and its rationale (layout pitch, decoder fan-out, column sharing) was never written up. The model does not use the row order. |
| C6 | The test mode, exercised on hardware | **`open`** | Described in 1985 and never publicly exercised; the die shows the mode's decode and no program can reach it without a tester. A board with the mode's stimulus would settle what it observes versus what it injects. |
| C7 | The two clock rows T2 carries and the state rows do not — `MOVE to -(An)` whose write faults (`n` vs `n+2`) and `CHK` trapping when `bound − Dn` overflows 16 bits (8 vs 10 internal) | **`open`**, and blocked on a decision as well as an instrument | Two separate reasons, both measured 2026-12-10. **The instrument**: the referee built for #72 drives WinUAE's *generator*, so its `cyc` is "the clocks up to the exception" (a clean `CHK` reports `cyc=4` against a 38-clock instruction) and `excyc` is WinUAE's own model of the exception's cost; the Amiga-measured totals live in the tester's data and its `main.c` accounting, which the build does not carry. **The implementation**: the model has no state to hang the extra two on — `ChargeAbortedReadAsync`'s own comment states the asymmetry the microcode has (`a read is 8, an aborted write 4, the abort replaces the write's state`), and the `CHK` listing has no conditional state on the compare's overflow, so implementing either means a per-family table of exceptions. The owner's condition for ruling them was exactly that no such table be introduced, so the rows stand as they are until a state — not a table — is found. |

`derived` The first two rows are the ones a later session can close without a board: one is a public RTL's
decode, the other a die image the archive already holds.

## 9. What the 2026-11-28 search changed

1. **The 63/64 conflict is closed** — three people (a demo coder with a real STE, Hatari's author, and the
   blitter's own reverse-engineer) published the answer, and the RTL shows the counter. Our study's §5.1 and
   `research/gstmcu-silicon-implementation.md` §6.6 can now say what the mechanism is, not just which number
   is documented.
2. **The grant chain's order is answered** by the pad ring plus Cwik's port comment: the CPU grants the
   blitter, the blitter passes the grant on to the GLUE, and the DMA yields only by politeness on a busy
   `BR` — not by ranking.
3. **The interrupt path is corroborated three times** (Atari's "duplicate of BUSY", Info-Coach's `I03` pin,
   Hatari's `GPIP3`), and a homebrew board wires it to the same pin.
4. **Two DMA questions are answered by a vendor document the study already cited but had not quoted** — a
   reminder that a source in a source list is not a source read (D1, D2, including the
   status bit's polarity, which the study had as a 5-vs-2 conflict).
5. **The pin numbers came from the drawing, not from the published pinout** — the service manual's sheet-1
   symbol is a vector page with a text layer, so aligning its pin blocks by count gave the whole table; the
   owner confirmed the arbitration block on a crop, and a vision read of the same crop shifted it by one pin.
   The published DOIT_ST table turned out to be right about the things that matter (`AS` 23, `BG` twice, `N/C`
   eight times) and wrong about one pin (33 as `VSS`).
6. **Nothing has been published about the endmask's last pixel** — which, given that every working blitter
   routine uses Atari's own tables, is evidence that the tables are right and the derived rule was wrong.

## 10. What is genuinely open, and nothing else

**Thirty-five** rows, and the closing audit (2026-11-28) is what made the list complete: before it, the register had
sixteen and four of the chips' residuals lived only in their studies. Two are on the blitter, seven on the GSTMCU,
three on the Shifter, six on the DMA controller, two machine-level, eight on the drive and the medium, three on the
IKBD, two on the PSG and **two** on the 68000 (C6 and C7, the latter added 2026-12-10); eight more rows in the
sections above are `unmeasurable`. None of the thirty-five can be
closed by work in this repository, every one has its experiment written down, and the rows whose route is a
*reading* rather than a scope are named as such — B9 among the open ones, and the seven `read` rows S9, G11, D8, M1,
M7, C2 and M9.

> **Correction — 2026-11-29.** The paragraph above read "twenty-five rows", "seven on the DMA controller", "three on
> the medium" and "four machine-level", which disagrees with the tables in §§1–8 and with `book/part-2/2.7` §7's
> "fourteen rows on this path" for the disk alone. The tables hold thirty-one `open` rows with the split this
> paragraph now prints; the rows were always right and the sentence that counted them was not.

> **Correction — 2026-11-29 (book 4.7).** The count is now **thirty-two** open rows, seven of them on the GSTMCU,
> and **six** `read` rows. **G10** was added because `book/part-3/3.2` §6 prints `unknown` for a question this
> register did not carry — the slot grid's phase against `DE`'s edge (`research/memory-bus-slots.md` §2 item 1,
> whose §7 correction answers the order and not the phase). **G11** (`read`, the sync block's compare constants —
> `VSYNC` at 508/510 first) was added for the same reason, from `research/gstmcu-silicon-implementation.md` §5.3.
> The tables hold the new numbers; the sentence is counted from them, not typed.

> **Correction — 2026-12-28 (#687).** M8 is settled (`ours`, §1's row): TOS 1.62's memory test walks
> the window in 128 KB steps and stops where the pattern comes back wrong, and on a 1 MB machine the
> decode no longer aliases the window above the two fitted banks — so M8 leaves this list. The paragraph
> above read "Thirty-five" rows; the table now holds **thirty-four**, and no other count moves.

| row | question | the one thing that would close it |
|---|---|---|
| B8 | what a bus error does mid-blit | a cartridge-driven fault on hardware, or a vendor sentence nobody has found |
| B9 | the `XCS`/`XIDS` pads against a symbol that has neither | a 600 dpi read of the pad sheet (a `read`, not a scope) |
| G4 | the frame boundary when `top` is rewritten mid-frame | a 20-line test program on a board |
| G5 | the paddle/pen ADC's law | a resistive sweep |
| G6 | `XSRQ` held low indefinitely | a modified board |
| G7 | the sound counter's increment instant (grant or load) | poll `$FF8909/0B/0D` between refills, correlate with `SLOAD` |
| G8 | how many of a line's blanking slots refresh takes | a scope on `RAS0` while `DE` is high |
| G9 | `LATCH`'s payload and the ring's wrap | a scope on `LATCH` (pin 131), plus one `.DWG` read |
| G10 | the slot grid's phase against `DE`'s edge | a logic analyser on `DCYC`/`LOAD` and `DE` across one line |
| S5 | the ladder's per-bit resistor values | a meter (analogue; nothing depends on it) |
| S7 | the sound FIFO's depth | a logic analyser on `SREQ` under an overrunning frame |
| P6 | which latches the PSG's `RESET` pin clears | hold the part in reset, release it, and read `R0`–`R15` and both ports |
| P7 | whether the sound DMA's divider free-runs or starts at `SCNTL`'s enable | enable on a known tick and read the first non-zero entry against the block's stamp |
| S10 | whether the `$FF8265` non-zero-to-zero bug is the Shifter's or U400's | experiment 4 with `$FF8265` written 8 → 0 mid-line |
| D5 | the counter's readback cadence | a poll-loop test against `RDY` on a scope |
| D6 | the disk chip's power-on state (it has no reset pin) | a cold/warm boot pair and a register dump |
| D9 | `FDRQ` against `HDRQ` priority when both assert | both request lines on a scope, mode rewritten mid-sector |
| D10 | the silicon FIFO's depth and the write prefill's shape | `DRQ` against `CA1` with a one-word transfer |
| D11 | what the reserved mode bits (0, 5, 6) do | a write-and-read on a real chip |
| D12 | why `DRQ` shortens on a sector's last two bytes | `DRQ` across a sector boundary with a known image |
| A4 | the reference drive's speed error, wow and flutter | a tachometer on a real drive |
| A5 | the preamp/AGC curve and the DPLL's capture range | a bit-error-rate sweep against cell width |
| A6 | the write splice of a rewritten sector | a write/rewrite test on hardware, then a flux capture |
| M5 | which slot each client actually occupies, and the STE's internal share | a cycle-counting program with `BGACK` and `AS` on a scope |
| A7–A11 | the spindle curve, actuator dynamics, splice extent, erase timing, index phase | the drive study's E1–E4 |
| K1 | the IKBD's matrix scan period | a scope on `DR1`, or a cycle count of the firmware's loop |
| K3 | a floating `RXD` on an unplugged keyboard | pull the cable mid-session |
| K4 | the reset window's **rule** beyond the four published command pairs | a title that still fails with the window at the reference's 502 000 cycles (#238 settled the length) — the rule, not the timer, would be the suspect |
| C6 | the 68000's test mode, exercised | a tester that drives the mode's stimulus and reads back what it observes |
| C7 | the two clock rows T2 carries and the state rows do not — `MOVE to -(An)` whose write faults and `CHK` trapping on a 16-bit overflow | a referee whose accounting carries the Amiga-measured totals, and a state rather than a per-family table |

> **D6 — the model's choice, recorded 2026-11-28 (#121).** The row stays `open`: nothing here is a
> hardware fact. What the *model* does, so a later measurement is an edit and not a re-derivation, is
> hold nothing at power-on — `Chips/Floppy.cs` computes the status register from the drive's levels,
> so an unselected machine answers `$00` and a selected drive parked at track 0 answers `$04`
> (`TR00`) with no command written. The skeleton's stub answers `$0000`; that is the stub's answer
> (`design/walking-skeleton.md` §1), not this chip's state, and the two must not be quoted as one.

Everything else in this document is a task with a route: implement it (`documented`), model it and cite the
person who measured it (`measured-elsewhere`), read a crop (`read`), or test it in our own tree (`ours`).
The rows that are `read` or `unmeasurable` but not in this list are in their sections above, and the board's reading
residue is `design/board-inventory.md` §6.

## Sources

- Atari — *User Manual for the Atari ST Bit-Block Transfer Processor (BLiTTER)*, 25 Jan 1990:
  <https://web.archive.org/web/2020id_/http://dev-docs.atariforge.org/files/BLiTTER_1-25-1990.pdf>
- atari-forum — *STE Blitter* (Cyprian's hardware measurement, npomarede's and ijor's answers):
  <https://www.atari-forum.com/viewtopic.php?t=38994>
- Jorge Cwik — `stBlitter.sv` (the RTL the MiSTer core copies): <https://github.com/ijor/stBlitter>
  and <https://github.com/MiSTer-devel/AtariST_MiSTer/blob/master/rtl/stBlitter.sv>
- Hatari — `src/blitter.c` (the measured 4/4/4 and the 63 note) and `src/mfp.c` (`GPIP3`):
  <https://github.com/hatari/hatari>
- Info-Coach — *Atari STE Hardware* (the GSTMCU's pins, `BINT`, `I03`): <http://info-coach.fr/atari/hardware/STE-HW.php>
- Info-Coach — *DMA / WD1772 Programming* (status bit 0, `FDCS`/`HDCS`):
  <http://info-coach.fr/atari/documents/_mydoc/FD-HD_Programming.pdf>
- DOIT_ST archive — *8.1.4 Blitter*, `Tabelle 54: 68 pin PLCC Blitter Chip Pinout`:
  <https://mikrosk.github.io/doitarchive/doit_st/080104.htm>
- Atari — *STE Schematic Rev A, C300780-001, Oct 3 1989*, 6 sheets:
  <https://archive.org/details/Atari_STe_Schematic_Rev_A_C300780-001_Oct_3_1989>
- agranlund — `STBlitter_RevA` (the `BIRQ`/68901 wiring and the `1K` pull-up):
  <https://github.com/agranlund/STBlitter_RevA>
- EmuTOS-devel — the blitter threads (`xcount = 1` with `NFSR`, and whether the blitter produces bus errors):
  <https://sourceforge.net/p/emutos/mailman/message/35829134/>,
  <https://sourceforge.net/p/emutos/mailman/message/35883014/>
- The Paranoid / Paradox — *The Atari ST(E) BLiTTER in brief*: <http://beyondbrown.d-bug.me/post/blitter-faq/>
- Motorola — *MC68901 Multi-Function Peripheral*, advance information ADI-984, January 1984:
  <https://www.bitsavers.org/components/motorola/68000/MC68901_Multi-Function_Peripheral_Jan84.pdf>
- Western Digital — *WD1772 Floppy Disk Controller Specification* V1.1 (J.-L. Guérin's edition):
  <https://hxc2001.com/download/datasheet/floppy/thirdparty/FDC/WesternDigital/WD1772-JLG-V11.pdf>
- Motorola — *MC6850/MC68A50/MC68B50* data sheet:
  <http://www.sprow.co.uk/bbc/hardware/extraserial/6850datasheet.pdf>
- Yamaha — *YM2149 Software-Controlled Sound Generator* (LSI-2121492, September 1992):
  <https://www.bitsavers.org/components/yamaha/YM2149_199209.pdf>
- Atari — *STe 520/1040 Computer Field Service Manual*, C302481-001 Rev A, August 1991 (2017 redraw):
  <https://jsobola.atari8.info/DEREATARI/atarisch/1040ste_fsm.pdf>
- Hatari — `src/psg.c` (the YM2149's 2 MHz clock and port A), `src/mfp.c` (the GPIP channel map),
  `src/dmaSnd.c` (the 74LS164 delay): <https://github.com/hatari/hatari>
- Atari — *Intelligent Keyboard (IKBD) Protocol* (the command set, the packet formats and the default modes),
  reproduced in the Linux kernel's input documentation: <https://docs.kernel.org/input/devices/atarikbd.html>
- Hatari — `src/ikbd.c` (the ROM analysis of the IKBD's buffers, the command table, the measured reset and
  reply delays, the reset-window quirk): <https://github.com/hatari/hatari/blob/master/src/ikbd.c>
- EmuTOS — `bios/ikbd.c`, `bios/aciavecs.S`, `bios/mouse.c` (the ACIA set-up, the packet parser and the
  mouse-mode commands): <https://github.com/emutos/emutos>
- Steem SSE — the commented HD6301 ROM disassembly and RAM map of the Atari IKBD, vendored in this tree under
  `steemsse-V4.2.0_R10/steem/doc/SSE/`: <https://sourceforge.net/projects/steemsse/>
- Hitachi — *8-bit single-chip microcomputer data book* (HD6301V1: the SCI's `E/128` table, the E-clocked
  free-running counter): <https://bitsavers.trailing-edge.com/components/hitachi/_dataBooks/1988_U71_8-bit_Single_Chip_Microcomputer_Data_Book.pdf>