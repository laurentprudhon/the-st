# The chips as their silicon — readable state and order, and the witness that proves it

The companion to [`cpu-silicon.md`](cpu-silicon.md), one layer down: that document is how the 68000 core
was re-expressed from its patents and its manual, and this one is how the System Control Unit and Timers and
events are re-expressed from a recovered gate-level design and a datasheet. It was opened by the witness
ticket ([#132](https://github.com/laurentprudhon/the-st/issues/132), 2026-11-29) and each campaign's
closure adds its own section; the map that charts both campaigns is
[#131](https://github.com/laurentprudhon/the-st/issues/131).

Nothing here is a plan. The rule below is the one a reviewer applies, the witness is the instrument that
runs beside every block, and the last section is what neither of them can do.

## 1. The readability rule

The owner's words for the chips — *"match the internal registers exactly, do things in the same order
exactly, and keep functions with 'what it does' names — do not reproduce the logic gate by gate"* — are
ADR 0015 §9–§10 applied to a part that has no microcode. Three layers, and only the first two are code:

| in the silicon | in the C# | example |
|---|---|---|
| **state** — registers, latches, counters | named fields with the design's names; one accessor per section where a register is wider than its access | `_vcount`, `_soundAddress`, `ReadVideoBase()` |
| **control** — the equations, decodes and tables | one function per decode, named for what it does, its branches in the equation's or the table's own order, the sheet and net in a comment | `SourceFor(...)`, `AtSoundBoundary` |
| **atoms** — gates, muxes, latches, sense amps | **nothing.** They live inside the function as a comment, never as types | `// sheet 25: ten 4:1 muxes, one select per MAD line` |

**The test a reviewer applies: a function must be readable without the netlist, and its comment must say
which sheet, equation or datasheet sentence it implements.** A `Mux41` class, a `SenseAmplifier`, a
`TimePhase` enum with eight members used as a bit pattern, or a ten-element array of address sources all
fail it — they are the interpreter returning, which §10 refuses for the 68000's control stores and this
map refuses here. The shape is what a green trace cannot buy: a block that lands as a graph of gates is
reverted even when every assertion passes.

## 2. The witness

`harness Debug check-scu-trace` and `harness Debug check-mfp-trace` are one instrument per chip, built from
four kinds of fact — the four a refactor can move, and the four the machine's own record stream cannot
report:

1. **the instant it wakes, and why** — `date` (an instant the chip computed for itself), `wire:<net>#<seq>`
   (a record on a wire it subscribed to), or `write:<net>` (its own awaited write);
2. **the records it appended during that wake** — inline for the first six, folded always, anchors
   included, because ADR 0008 §6's internal logs are part of what the chip publishes;
3. **its published counters** — the sampled fields, never a register access (a bus access *is* a wake, and
   the MFP's counter read is a latch taken at the last `DS` edge);
4. **`nextDeadline`** — the date the chip holds after it re-armed, which no record carries and which is the
   value a "fewer wakes, identical trace" refactor moves first.

The reason is the engine's fact, not the trace's inference. `WaitFor(deadline, params Channel[])` arms on a
date and on several wires and the resume knows only that it fired, so the engine records the reason at
dispatch (`Chip.LastWake`, written from a partial method) and a Debug-only sink hands it out once per
resume with the chip's own sample. In Release neither the field write nor the sink exists — ADR 0008 §6's
rule, and the reason the witness costs nothing G8 measures.

**Two legs, split by the owner's ruling (2026-11-29).**

- **The scripted leg is the traced one.** Three frames of a harness workload that drives the machine the
  way the synthetic trace does — a `Chip` in the tests, issuing the bus's own four assertion records and its
  release, so nothing here is machine knowledge. It sweeps the decode at known instants (bank sizes, video
  base, sync mode, the scan doubler, medium and mono resolutions and back), writes and reads the whole MFP
  register file through `MFPCS`, programs the modes the boot never uses (Timer A, Timer B's interval mode,
  Timer C at four prescalers down to 52 ticks, the USART's registers, the unmasked interrupt path), pokes
  `SINT` as a source, and probes the Blitter's empty range for its `BERR`. Every instant is a function of
  ticks, so every line is; 3 frames ≈ 15 080 SCU lines and 4 876 MFP lines, and the file is gzipped.
- **The boot is the hash-chain leg.** 38 002 SCU wakes a frame is not a committable file, so the boot folds
  every wake and every grid sample into one sha256, and keeps the line count, the first and last lines, and
  a **ladder** of rungs — `frames`, `frames/2`, `frames/4`, … — so a divergence is bisected by halving the
  frame count and comparing each rung against the golden's own. 100 frames is 3 515 510 SCU wakes and
  41 214 MFP wakes. There is deliberately **no traced window of the boot**: the desktop arrives at frame
  574, so a window is either the wrong frames or a second golden to re-bless every time behaviour
  legitimately moves.

**At a fixed grid — every 5 000 ticks, 128 samples a frame, so every frame boundary is one — both legs
also sample the chip's whole register file.** The System Control Unit's is 8 KB and is folded (its 8 KB of
hex a sample is not a trace); the MFP's is 64 bytes and is printed whole, read through the chip's own read
path (`ReadRegister`, which appends nothing) rather than through the bus.

**Where the goldens are, and the one way they change.** `tests/golden/`: `<chip>-scripted.trace.gz` with a
`.txt` beside it carrying the content's sha256, its line count and the gzip's size, and
`boot-<chip>-wakes.txt` with the image's sha256, the frame count, the wake count and the ladder. A golden
changes only through `--re-bless`, and the re-bless prints its summary — lines moved, the fields that moved,
the first divergent instant — which the ticket's record quotes. A generator that can rewrite its own
expected values silently turns the campaign's only witness into a rubber stamp. The sha256 is over the
trace's text, never over the gzip: a deflate stream is an implementation's business and a compiler upgrade
must not re-bless.

**Both checks must be seen red before a campaign leans on them.** The ticket's proof: one constant offset
by one tick (`DeAssertOffset` 56 → 57), and both chips' traces and both chains went red — the SCU's first
divergence at line 111, `dl: 79928 → 79929`, then line 112's `instant: 79928 → 79929` with its `DE` group
one tick late and its record fold moved; the MFP's at `instant 79928 → 79929`; the SCU's boot chain from
3 515 510 wakes to 3 664 668, and the bisect reaching frame 1. Then reverted, the boot's `run.digest` and
`run.stream` byte-identical across the whole instrument's landing (`4bb4c771…` and `ee613799…`, a 300-frame
Debug boot either side).

## 3. What the trace cannot see

**The trace observes the model's own decisions, so it proves a refactor moved nothing — never that the
model is right.** Every line is computed from the fields the model holds and the instants the model chose:
a chip whose phase generator is wrong in one place and consistently wrong everywhere produces a perfectly
reproducible trace, and a green one is still not fidelity. That distinction is `design/validation.md` §7's
standing limit and it is the sentence a session must not lose: **the trace is the witness of invariance, the
study is the witness of behaviour, and neither substitutes for the other.**

Four narrower blind spots, each structural rather than accidental:

- **It sees the chip it names, at the wakes it has.** A fact that a chip never decides — the RAM's refresh
  row (`Ram.Refresh(int row)` is a no-op: the row is charged and nothing observable happens), a register no
  code path reads, the sound chip's silence — has no wake to be sampled at. The grid is the only answer, and
  a grid is a sampler: a value that changes and changes back between two samples is invisible.
- **It sees records as records.** The trace reports the wire, the mask, the value and the instant, and folds
  their contents; it does not know which byte lanes a record was supposed to drive, so a model that drives
  the right value on the wrong lane in a record whose mask hides it is a divergence the digest sees and the
  trace's prose does not explain.
- **The reason names the wake, not the cause.** A chip woken by `wire:MFPS` has a record at that instant; why
  software wrote it, and whether the register it wrote is the one the part decodes, is the study's question.
  Two wires sharing an instant are not ambiguous here only because the engine records the one that fired —
  but a *stale* arm that fires late names the wire that woke it, not the one that should have.
- **The boot's chain is one number.** It says a divergence happened within a frame and (through the ladder)
  which frame; it does not say which field, because a sha256 cannot be undone. The scripted leg is where the
  fields get named, which is why it carries the register sweep and the boot carries the count.

**And the schema is a model, not a measurement of completeness.** Four kinds of fact is what this ticket
could name — instant, reason, counters, appended records, deadline at the grid. A later session may find a
fifth (the chip's own *pending* obligations at a wake, the byte lanes of a record, a second chip's reaction
inside the same instant) and will then extend the line and re-bless with the summary quoted. Nothing in this
document says the list is closed; saying so would be the same mistake as quoting a green trace as fidelity.

## 4. The MFP, read through its datasheet and its two oracles (#137)

The campaign's closing section, and the shape the next chip's campaign can copy: **the datasheet is the
authority, the two vendored emulators are peers, and a divergence is a verdict with a line number, never a
preference.** `hatari/src/mfp.c` and `steemsse-V4.2.0_R10/steem/mfp.cpp` are in the tree; both were opened
and read for this table, and every cell names the symbol the behaviour lives in. A cell that says "neither"
is a finding too — the two oracles agree far more often than not, and where they agree against the
datasheet the datasheet still wins.

### 4.1 What the three models agree on

These are the parts of the part that needed no adjudication, and the model's own rows against them:

| behaviour | the datasheet | Hatari | Steem | ours |
|---|---|---|---|---|
| prescaler ladder `0000` stop, `0001`–`0111` ÷4…÷200 | documented | `MFPDiv[]` | `mfp_timer_prescale[]` | `Divider()` |
| data `00` means 256 | documented | `TimerData == 0 → 256` | `BYTE_00_TO_256` | `_r[..] == 0 ? 256 : …` |
| `GPIP` bit *n* → source `0,1,2,3,6,7,14,15` | derived, §3.1 | `MFP_GPIP_LineToIntNumber[]` | `mfp_gpip_irq[]` | `GpipChannel()` |
| the edge detector is `GPIP ⊕ AER` and fires on the **fall** | documented | `MFP_GPIP_Update_Interrupt` | `old_1_to_0_detector_input` in `iow.cpp` | `EvaluateEdges` |
| a change of `AER` is itself an interrupt-producing transition | documented | re-runs the update on the write | re-runs it on the write | re-runs `EvaluateEdges` |
| the timer's channel: A 13, B 8, C 5, D 4 | documented | `MFP_INT_TIMER_A…D` | `mfp_timer_irq[] = {13,8,5,4}` | `SetPending(13/8/5/4)` |
| `IMR` is a second enable, `IPR & IMR` is the request | documented | `(IPRA & IMRA) \| (IPRB & IMRB)` | `UpdateNextIrq` | `Connected() = pending & enabled & masked` |
| source *n* is the priority, and "at or above" blocks | documented | `ISRA & 0xe0` for A | strictly-higher (diverges) | `Selected()` |
| the vector is `(VR & 0xF0) + channel` | documented | `MFP_ConvertIntNumber` | `Iack()` | `TryVector` |
| a stale acknowledge is a bus error → vector 24 | documented | a TODO | modelled | `StaleAcknowledges`, vector 24 |

### 4.2 Where the oracles diverge from the datasheet, and what we did

| # | the question | what each oracle does | the verdict |
|---|---|---|---|
| 1 | **`TAI`'s edge polarity in event-count mode** | Hatari gates on `AER` bit 4 (`MFP_TimerA_Set_Line_Input`: `Bit != AER_bit → return`); Steem gates on `AER & MFP_GPIP_ACIA_MASK` at the frame end *and* at `SoundStop` (`mmu.cpp`) | **follow the datasheet**: the count pulse is "the active transition as defined by the associated Interrupt Channel's edge bit" — the same rule as the port, one comparison. Both oracles are doing the same thing in two places; ours is one (`ApplyTaiTransition`) |
| 2 | **the `I3`/`I4` cross-talk** | Hatari: absent — `MFP_TimerA_Set_Line_Input` sets only `MFP_INT_TIMER_A`. Steem: present, unconditionally (`TimerATick` → `GetInterrupt(MFP_INT_ACIA)` after every tick, with the datasheet sentence quoted in the comment) | **datasheet** ("the interrupt channel associated with the input … is allowed to function normally"): built, `SetPending(GpipChannel(4))` beside the count |
| 3 | **the 74LS164 delay** | neither models it — Hatari's comment says why ("we don't take into account this delay of 32 CPU cycles") | ours is the delayed copy, as a **date** (128 ticks) in the deadline minimum; a model that counted at the record's instant fails `check-timer-a`'s first half |
| 4 | **the `GPIP` write** | Hatari: `GPIP = (old & ~DDR) \| (data & DDR)` — input bits keep the pin. Steem: `gpip_buffer` keeps the old output bits for the input ones (`iow.cpp:1547`) | **ours stores the whole byte** (the datasheet's latch), which is what makes the read-modify-write corner hold; the *write-moves-no-input* half is blocked by #130 (§4.3) |
| 5 | **the `GPIP` read** | Hatari writes the pin levels back into its `GPIP` field on every read (`MFP_GPIP_ReadByte_Main`) — so a read *is* the multiplexer, for free. Steem keeps `reg[GPIP]` (inputs) and `gpip_buffer` (outputs) apart | the datasheet's multiplexer is ours to build and is **not landed** (§4.3) — the shape we kept is Hatari's, one register byte |
| 6 | **pulse-width modes `1001`–`1111`** | Hatari folds them into delay mode (`TimerControl > 8 → &= 0x07`); Steem "very unlikely, not emulated" | **ruled out** with the board's evidence (design §10.7) |
| 7 | **the prescaler's indeterminate first period** | both take the clean restart | ours too, stated as the model choice it is (§10.8) |
| 8 | **a data write while the timer runs** | Hatari: applied at the next timeout (`MFP_StartTimer_AB` off `TAADR`); Steem: `period_change` at the roll-over | datasheet ("not loaded into the timer until the timer counts through 01") — #136 landed it; ours reloads from the register at the roll-over |
| 9 | **what a counter read answers** | Hatari: recomputed from the cycles remaining (`MFP_ReadTimer_AB`); Steem: `CalcTimerCounter` at the read | datasheet: the `DS`-latched capture — #136 landed it; both oracles are "live", and the datasheet is not |
| 10 | **the even lane of the window** | Hatari: not in `ioMemTabST.c` at all, so `IoMem_BusErrorEvenRead`; Steem: `iow.cpp` decodes `$FFFA00 + n`, `n` from the register number — the even offsets are simply never produced | **the decode faults the even byte** (#137, `SystemControlUnit.AccessIo`); `$FFFA30`'s mirror exists in no oracle — it is the model's own choice, stated |
| 11 | **`FDINT` → `GPIP5`** | Hatari drives it (`fdc.c:2266/2302`, `MFP_GPIP_Set_Line_Input(…, MFP_GPIP_LINE_FDC_HDC, …)`); Steem drives its own ghost | **not wired**, and the reason is TOS, not the part: `disk_interrupts`, `check-gpip-port`'s counted note, #125's measurement re-taken by #137 (§4.3) |

Two lessons the table makes legible, and both are the skill's own rules arriving with names attached:
**an oracle's silence is a finding** (Steem's timer A has no `AER` gate at the count site at all; Hatari's
`fdc.c` drives a line our machine's probe cannot retire), and **agreement is not authority** (both oracles
answer a counter read live, both fold the pulse-width modes away, and both are wrong against the datasheet
in the first and merely economical in the second).

> **Corrected — 2026-12-02 (#137's closure).** Three cells above describe 2026-11-30, not the tree. **Row 4**'s
> "the *write-moves-no-input* half is blocked by #130" and **row 5**'s "not landed" were both closed by `#140`
> on 2026-12-01: `_r[0x01]` is the data register's latch, `_inputs` the input buffers a driver moves, and
> `LineLevels()` is the multiplexer every read and the edge detector sample — so a write to the data register
> moves no input (which `check-gpip-port`'s three multiplexer rows assert), and the shape kept is the
> datasheet's two stores, not Hatari's one byte. **Row 11**'s "not wired" is false for the same landing:
> `GPIP5` follows the WD1772's `INTRQ` through the GSTMCU's NOR, its falling edge is source 7, and the three
> `FDINT` rows of `check-gpip-port` measure it. What #125 measured and #137 re-measured — a level on `GPIP5`
> that raises an interrupt nothing can retire — was the line wired *alone*, and #140 found the cause one chip
> over (`$FF8606` bit 3, `HDCS`). §4.3 is the rewritten record; the cells above stay as the state on
> 2026-11-30, because that is what the campaign knew then.

### 4.3 The MFP's open half, with its number

**The port's read-multiplexer — "when the `GPIP` is read, data will be passed directly from the bits of the
data register for pins which are defined as outputs", input pins "from the input buffers" — landed on
2026-12-01 (#140), after two refusals and one measurement that overturned the second.**

`#137` built it, measured it and **withdrew it**: EmuTOS's `bios/mfp.c`'s `timeout_gpip` polls `GPIP` bit 5
for the FDC's `INTRQ`, and with the read answering the pins the probes became honest and waited for
completions the machine did not deliver — no desktop in 1 600 frames, a 4-second retry loop at `e02fe4`
(`f131-330@e02fe4/4000ms` and its repeats), against frame 603 on the tree blessed then. The diagnosis it
wrote down was that the devices had to learn to retire what the probes wait for.

`#140` found the actual defect by measurement, and it was not the floppy controller: **the ACSI probe's CDB
bytes were reaching the WD1772**, because mode bit 3 (`HDCS`) was ignored and every device-window access went
to the FDC. The probe's `$80`/`$A0`/`$C0` bytes executed as floppy commands against a drive with no diskette,
which hung BUSY and dropped the commands behind it. With the port on the window (`$FF8606` bit 3; the
undriven bus answers `$FF`, which is what retires TOS's `send_command`), with `GPIP5` driven by the WD1772's
`INTRQ` through the GSTMCU's NOR, and with the read the datasheet's multiplexer, the boot runs EmuTOS's honest
device probing and reaches the desktop.

**And the ticket's own first slice was built, measured and reverted.** It asked for the FDC to *refuse* a
search it cannot complete on an empty drive (Record Not Found at four revolutions). Built, it makes TOS retry
the read six times where it abandons a timed-out one: the desktop moves from frame 1 123 to **1 395**, with
4.8-second stalls in `timeout_gpip` that the honest machine does not have. The empty drive keeps its hang —
TEAC §12.2(1), Hatari's `"will wait forever"` note, the owner's ruling of 2026-11-28 — and what changed is
that nothing else answers in its place. `#125` had measured the same trap from the other side, with `GPIP5`
alone, and left `Disk.cs`'s comment as the record.

**The price is the boot's own time, and it is the pair's fifth movement.** `boot --frames 1400` (the run now
stops 150 frames after the desktop, at frame 1 273): `run.digest` `f5de0491…` / `run.stream` `ed9ba5d1…`,
desktop text first executed at **frame 1 123** (was 602), 8 751 322 instructions (4 151 993), 20 921 735 bus
cycles (10 385 890), 30 284 013 digest words (15 299 269), 40 486.2 pops a frame (34 335.2). **Blessed on the
owner's word of 2026-12-01**, re-measured once on the rebased tip. It is the
*fifth* shape a fold has, and the one before `#125`'s kind is closest to: a machine that changed, because its
device answer changed. Measured, posted and **blessed** on #140 (owner's word, 2026-12-01).

> **Corrected — 2026-12-02 (#137's closure): the shas above are the pair #140 blessed, not the tip's.** `#138`
> re-blessed the pair on 2026-12-02 for the six-byte exception frame's write order (PCL, SR, PCH — the die's
> order) with every count above **identical**: `run.digest` `6eb496a1…` / `run.stream` `383024f4…`, desktop
> text first executed at frame 1 123, 8 751 322 instructions, 20 921 735 bus cycles, 30 284 013 digest words,
> 40 486.2 pops a frame. `scripts/cpu-shape-check.sh` carries the new pair as `EXPECT_DIGEST`/`EXPECT_STREAM`;
> `design/cpu-silicon.md` and `design/system-control-unit.md` still quote `f5de0491…` and are #138's to
> re-date.

## 5. The System Control Unit, read back through its own campaign (#133–#135)

The other half of the map, and the one this document was opened for: the GSTMCU has a recovered gate-level
design instead of a datasheet, so its authority is a netlist with sheets, a reconstruction that transcribes
it, and one April 1988 memo by the designer. The campaign ran three sessions — the surface (#133), the
address path and the counters (#134), the two faces and the closure (#135) — and this section is the
reading a reviewer applies to the seven files it left.

**The surface is §8's crossing list and nothing else.** Every pad is a level the engine's wires carry, read
at the chip's own clock (`Surface.cs`); the selects that are decoded but have no subscriber say so, the
strobe pads say they are a pulse and not a pin state, and the four nets that enter the package and leave it
as another chip's line answer `false` with their reason (`DISKINT`, `HDINT`, `BINT`, and `FDINT`'s polarity,
which `check-ipl` found inverted the first time anything read it). §8's **never** list is the boundary: the
slot decisions, the owner equation, the phase counter, the address latch, the refresh counter, the buffer's
occupancy and the counters' progress have no pad, and a member named for one of them is the layer leak the
file exists to prevent.

**The state is fields with the design's names**, and the register block is the two nets it is: `HasReadNet`
/`HasWriteNet` are the `NoRead`/`NoWrite` asymmetry written once, so a load answers a byte only where the
drawings put an `R…` twin, and a store lifts nothing onto a lane the design drew no `W` for. The array stays
the state — a two-port bank type was offered and refused (owner, 2026-11-29) — and the read-only pairs
(`$FF8207/09`, `$FF8909/0B/0D`) answer a counter rather than a latch, which is what makes "read only" a
fact about the part instead of a rule about the model.

**The control is one function per decode, in the equation's order, with the sheet in the comment**:
`SourceFor` is sheet 23's printed table, `RefreshIsOwed`/`SoundIsEnabled` are `REFB = HDE1 | SREQ` and
`SADEN = ~HDE1 & SREQ`, `RasIsAsserted`/`CasIsAsserted`/`DataCycleStrobe` are sheet 48's waveform and sheet
21's cells, `ResolveLevel` is sheet 28's encoder, and `AtSoundBoundary` is the memo's own sentence. The atoms
are comments: ten 4:1 muxes on `MAD`, the `CLK` sample-and-hold's one latch delay, `TGEN`'s internals, and
the `74LS148` the ST carried on the board.

**The model choices, named where they are decided** — five, and each is one line's price to change:

| choice | where | what it costs if wrong |
|---|---|---|
| the sound counter steps **on the grant**, not on the load | `Sound.cs` | one slot's address; unobservable to software this machine runs (study §7 q2, experiment §8.3) |
| the sound registers' latches read back as written; the effective pair is masked to 21 bits and word-aligned | `Sound.cs` | a read-back's top three bits on the high byte (Hatari masks the store, `DMA_MaskAddressHigh`); no corpus software reads them |
| the sound slot's gate is `HDE1`, with no second term for "horizontal blanking only" | `Sound.cs` | the memo's vertical-blanking silence is the requester's behaviour, not a second gate; sheet 20's `SADSEL` has one term |
| an enable that ends a held boundary reloads and raises **no** pulse | `Sound.cs` | a Timer A event software never scheduled |
| the SINT width is 15 ticks, not 16 | `Sound.cs` | 468.75 ns against the memo's 480; the part's own bound is "under two clocks" |

**What this section does not decide**, stated so the next session does not read a green gate as completeness:

- **Whether the shipped mask is the drawn one.** Three design revisions exist and nothing in the design
  fixes which shipped in `C300589-001` (study §9);
- **how many of a line's blanking slots the refresh actually spends** (32 of 48 is the budget, not a
  measurement), which no instant depends on;
- **`LATCH`'s payload, and the ring's wrap** (study §9) — consumers outside both netlist exports;
- **which tap reaches which `MAL` pin** beyond the owner's ten-stage reading (§13's correction, §3.4);
- **the sound requester** — the FIFO's depth, the byte split and "up to four words back to back" are
  U401's (`research/gst-shifter-implementation.md` §3.7), and this chip is its consumer.

**And the study's ten questions, nine of which now have a home in code**: q1 (refresh as filler) is
`RefreshIsOwed` plus `check-address-path`; q2 (grant or load) is the first model choice above, an
`unknown` with its experiment written down; q3 (`SINT`'s width) is 15 ticks and `check-sound-boundary`'s
pair; q4 (a mid-frame `top` write) is the latched pair and the same check's control row; q5 (the refresh
period) is `RefreshRowAt` and `check-refresh-walk`; q6 (the paddle law) belongs to Controllers (§4.3's
evidence, out of this chip); q7 (313 × 512 and the `DE` edge) is Video's, with §5's contributors unchanged;
q8 (the CPU's every second slot) is `SlotIsInternal` and `check-address-path`; q9 (`$FF8001`) is the read
nets and `check-scu-registers`; q10 (`BINT`) is `no lane`, with the blitter study's `GPIP3` pass-through as
the answer. The one honest `unknown` is q2, and it is labelled as one in `Sound.cs` rather than decided.
