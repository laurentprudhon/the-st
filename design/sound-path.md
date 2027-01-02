# The sound path — the YM2149, the requester, the LMC1992 and the block

Ticket [#26](https://github.com/laurentprudhon/the-st/issues/26). This document is the machine side of
the sound path: what the Sound virtual chip owns, the block it commits to the host, the PSG, the DMA
requester, the Microwire link and the LMC1992, and the timeline that ties them together. It is the
counterpart of [ADR 0018](../docs/adr/0018-sound-commits-a-stereo-block.md), which fixes the block as
the chip's committed state, and it amends [ADR 0016](../docs/adr/0016-three-projects-three-namespaces.md)'s
seam row: the Machine owns generation **and mix**, the Emulator resamples and captures.

> **Status — settled, ready for the build.** Ten rulings of 2026-12-02 are quoted where they are used:
> the block is the final stereo mix, "same as video" (§2); 250 kHz / 16-bit stereo (§2.2); a 4-word FIFO
> (§4.1); runs between external events with a machine-timestamped block (§6); Sound owns the PSG's
> register file and SAMPMOD (§7); the LMC is datasheet-first with Hatari as its test (§5, #155); the
> 74F374 latches hold on underrun (§4.4); the gate is D2 plus per-part `check-sound` rows and a witness
> (§8). §5's LMC tables are settled by [#155](https://github.com/laurentprudhon/the-st/issues/155):
> `research/lmc1992-implementation.md` reads the datasheet and tests it against Hatari, and §5.3
> carries the values the model uses. The design is ready for the build.

Sources: `research/gst-shifter-implementation.md` §3.7/§4.5/§4.6 (the requester, the byte split, the
Microwire frame), `research/gstmcu-silicon-implementation.md` §4/§5.2 (the counters and the slot),
`research/standard-parts-implementation.md` §6 (the YM2149), `research/ste-super-hires.md` §3 (the
Microwire link), `research/memory-bus-slots.md` (the four-word figure), `hatari/src/dmaSnd.c` and
`hatari/src/sound.c` (the working model and the LMC cross-check), `steemsse-V4.2.0_R10/steem/headers/shifter.h`
and `mmu.cpp` (the four-word FIFO), and the vendored `gstshifter.v` reconstruction for the Microwire
state machine.

## 1. What crosses, and what is on each side

The partition rule is the one in `design/subsystems-spec.md`: **physical location does not decide
ownership; the timeline does**, and a counter lives with the clock that advances it. Sound owns the
sample clock and the bytes; the System Control Unit owns the memory slot and the address counter.

| what | who owns it | why |
|---|---|---|
| the sample clock, the 4-word FIFO, `SREQ`, the byte split | **Sound** | the sample clock is Sound's timeline; the pins are U401's but the logic is Sound's (owner's ruling, 2026-11-05) |
| `SCNTL`, `FBASE`, `FCOUNT`, `FEND`, the 22-bit byte / 21-bit word address counter, `SLOAD` | **System Control Unit** | the counter steps on a granted internal memory slot (`SADSEL = ~HDE1 & SREQ`), which is the SCU's clock |
| the PSG's 16 registers, tone/noise/envelope counters, ports A/B | **Sound** | the PSG's own 2 MHz clock; one register file, one owner (§7) |
| `$FF8920`/`$FF8921` SAMPMOD, the sample-rate divider | **Sound** | sample format and rate are Sound's timeline; the SCU's `SNDCS` page carries the access (§7) |
| the Microwire controller, the LMC1992's registers and mix | **Sound** | the LMC is a Sound member; the pins are U401's, the logic is Sound's (owner's ruling, 2026-11-11) |
| the DAC sample-and-hold, the reconstruction filter, the host device | **the Emulator / the host** | the analog tail; #12 owns the stage, the block stops before the converter |
| `SINT` (the sound-frame-end pulse) | **System Control Unit** | the frame boundary is `count == top`; the pulse is the SCU's record, with two Timers subscribers; the DMA sound active line (`XSINT`, `Wires.SoundActive`) is the level `GPIP7` XORs with `MONOMON` (#758) |

Two consequences are constraints, not commentary:

- **The block is committed state, not a stream of records.** Sound writes a stereo sample block per
  frame, exactly as Video writes a screen; the host reads the block, never a per-sample wire.
- **`SREQ` is the only sound output another chip must see at its own instant.** It is the level the
  SCU samples in blanking; every other product of the chip is either its own block or the register bus.

## 2. The block — Sound's committed state

### 2.1 The shape

The owner's ruling is **"same as video"**: Sound commits a per-frame block the host reads, and the
block is the **final stereo mix** — the PSG/DMA mix and the LMC1992's volume, bass, treble and source
mix are applied inside Sound. The Emulator only resamples and captures; the host only plays.

| field | value |
|---|---|
| grid | **250 kHz**, one entry per PSG tick (4 µs = 128 machine ticks) |
| frame length | the **raster's**: **5 008 entries** on the colour frame (641 024 ticks, the GSTMCU's VBL period) and **3 507** on the SM124's (448 896) — the count field carries it |
| entry | **16-bit signed stereo, interleaved** (`L`, `R`); 4 bytes an entry |
| block size | 20 032 bytes on the colour raster, 14 028 on the SM124's |
| stamp | the block's **first machine tick** (the raster frame's origin) and its **sample count** |

The grid is the PSG's own fastest semantic edge: the envelope counter runs at `32 × fE`, whose maximum
is 250 kHz (EP = 1); the tone and noise generators top out at 125 kHz, one sample per half-period. No
counter in the chip changes between two 250 kHz entries, so the grid loses nothing. The DMA's samples
are held for five entries at 50 kHz, forty at 6.25 kHz.

### 2.2 Why 250 kHz is the right grid

- **It is the PSG's update rate, not an arbitrary host rate.** Hatari reached the same figure from the
  other direction: its YM2149 core has run at 250 kHz since 2017, "the base frequency used by real
  YM2149 to handle its various counters" (`hatari/src/sound.c:34,233`), and downsamples that internal
  buffer to the host rate.
- **It is the smallest grid that carries every digital edge.** 500 kHz would double the block for no
  new state; 2 MHz would be eight times the data for the same counters; 50 kHz would alias every PSG
  tone above 25 kHz (125 kHz folds to 25 kHz).
- **It is exact in the machine's timebase.** 4 µs = 128 ticks of the 32 MHz oscillator, so a frame is
  exactly 5 008 entries and the block's stamp is an integer.

> **Correction — 2026-12-06 (#173, the owner's ruling).** The table above said *5 000 entries in a 20.000 ms
> frame, 20 000 bytes* — ADR 0001's idealisation. The frame is the **GSTMCU's vertical-sync period**,
> 313 lines = 641 024 ticks = 20.032 ms (49.92 Hz); 641 024 ÷ 128 = **5 008 entries**, exact on the 250 kHz
> grid, and the block is 20 032 bytes. The word rate of §4.2 is no longer 1 000 a frame at 50 kHz: it is
> **1 001.6** (1 001 or 1 002), exact over five frames — which is what the hardware does. §8.1's D2 is
> restated to the five-frame aggregate.

### 2.3 The frame contract

A block is published with the frame's screen as one snapshot. The owner's refinement: "the audio
blocks should be transmitted to the host with a machine timestamp too." So the Emulator receives
`(first_tick, count, samples)` and plays frame N's audio with frame N's video; the one-frame
presentation latency is shared by both, and the stamp makes the alignment testable. The host's device
period and the capture pipeline are #12's; the stamp is #26's.

> **Added — 2026-12-06 (#161, the build).** The snapshot exists as `FrameSnapshot` in
> `src/TheST.Emulator/View/`, and five statements are what the build had to add — each of them measured by
> a `check-view` row:
>
> - **Both halves are committed state, and both are copied.** `Video.Frame` copies the raster into a
>   second buffer at the last group of the last active line (477 120 bytes a frame); `Sound.Block` copies
>   the working block into a second buffer at the frame boundary (20 000 bytes). Reading either in place
>   is a mixture: the raster repaints from line 39's first group to line 238's last, and the block refills
>   entry by entry as the sample clock wakes the chip. The snapshot then copies each once more, so the
>   value a host holds is its own — a span into the machine would be a buffer the run keeps writing,
>   which is the defect the copy exists to avoid (500 KB a frame, ~60 µs).
> - **The picture is a raster, and a mono machine has none in this model.** The screen half is the raster the
>   Shifter drives: low and medium res are the 840 × 284 colour raster; high res is the SM124's **640 × 400**
>   on its own document clock (~71 Hz, palette bypassed, border black), so a mono machine does not get the
>   colour picture at another size (`design/video.md` §5, §10.4). The snapshot carries the raster and its
>   geometry and answers `Picture = null` in mono — never a colour buffer relabelled 640 × 400, never an empty
>   picture pretending to be one; `check-view`'s raster row writes `$FF8260` both ways to say so, and the
>   enum mirror is guarded by reflection.
> - **The two stamps are one frame.** A frame is the GSTMCU's vertical-sync period — **313 lines = 160 256
>   clocks = 20.032 ms, 49.92 Hz**, i.e. 641 024 ticks (`research/gstmcu-silicon-implementation.md` §5.3) —
>   and both halves complete on it (#173, the owner's 2026-12-06 ruling): the picture at 488 696 into the
>   frame, the block at its end. So the snapshot's stamps are equal for ever, and `check-view` asserts it
>   at frames 148, 149, 775 and 1 401 — the four where the old two-grid build diverged. The host's pairing is
>   therefore trivial, and the pacing stays #12's.
> - **A snapshot refuses before the first frame.** `BlockFirstTick` and `FrameFirstTick` are −1 until a
>   frame ends, and the projection answers `null` — "no frame yet", never a zero-length block or a
>   blank picture.
> - **The projection is a pure function of the two committed values**, as the drive and input views are:
>   no clock, no cache, no "last seen" counter. `check-view` takes one snapshot at a picture's completion
>   and one at a mid-paint host boundary and asserts they are the same picture word for word, while the
>   raster in flight has already moved — the trap this section's stamp was written for.
> - **The witness is `check-sound`'s rows, and no trace is added** (§8.2): each row recomputes its number
>   from this document's arithmetic, and a per-wake Sound trace would witness the schedule, not the mix —
>   the run grain's rows already hold the four events, and a trace of the mix would be either a second
>   producer of the block or a per-entry record, both of which ADR 0018 refuses.

> **Corrected — 2026-12-08 (#180).** Two sentences in the block above are no longer true. **The model does
> paint a mono picture**: the SM124's raster is real (§`design/video.md` 10.4, closed), and the snapshot's
> screen half is the SM124's 736 × 501 raster — the 640 × 400 picture inside its black border — on a
> **448 896-tick** frame, stamped with the tick its raster
> frame began at — not the colour 840 × 284 on 641 024, and never a relabelled colour buffer. The pair is a
> matrix and the snapshot says so: a picture only where the tube and the mode agree (colour tube in low or
> medium res, SM124 in high res), `Picture = null` for the two incoherent pairs, and the block half unchanged
> in all four (`check-view`'s four rows). **Which raster the block carries is #184's question and is still
> open**: the block completes on `Ticks.Frame` (641 024, 5 008 entries) while the mono picture completes every
> 448 896, so on a mono boot the two halves are 1.428 rasters apart in time — the snapshot's `NamesSameFrame`
> is false there by construction, and the ticket that makes the block follow the raster is #184.

> **Closed — 2026-12-08 (#184).** Two of the sentences above are now history, and they were the two the
> ticket was written for:
>
> - **The block follows the raster.** `Sound` holds the machine's System Control Unit (its constructor's
>   fourth argument — a part built outside a machine has no raster and never turns a block over) and commits
>   on `RasterNow.LineTicks × Lines`: **5 008 entries** on the colour raster's 641 024 ticks, **3 507** on the
>   SM124's 448 896. The origin is `FrameStart`, the counter's own, not `instant % period`, so a mid-frame
>   `$FF8260` write re-anchors the block where it re-anchored the counter (`check-view`'s SM124 row).
> - **`NamesSameFrame` is true on both tubes**, and it is a comparison now rather than a coincidence: the
>   picture commits at its raster's end and so does the block, at the same tick, on either raster.
>
> What it cost the boot: the colour pair did not move at all — that raster's frame *is* `Ticks.Frame`, so the
> boundary the chip wakes at is the same instant — and the mono pair moved in its **digest alone** (§8.3).
> What it did not touch: `Ticks.Frame`, which stays the machine's 641 024 (ADR 0001, #173); G5/G6's catalogues,
> which divide by the machine frame whatever the block does; and the grid, which stays 250 kHz. The block's
> grid is the **PSG's** own tick, and the PSG stays on `CLK2`'s 2 MHz in the model — §4.2's dated note says
> why the 250 331 Hz figure in the ticket is neither the hardware's PSG tick (250 664) nor the model's.

### 2.4 The analog tail — resampling, and a slow host's drop (#184)

The machine's block is 250 000 entries a second of machine time; the device wants 44 100 or 48 000. That
conversion is the **host's**, in `TheST.Emulator/Audio/BlockResampler.cs`, and it is Hatari's shape:

- **The ratio is Hatari's own expression** — `FreqRatio = ((int64_t)rate << 32) / nAudioFrequency`
  (`hatari/src/sound.c`, the DMA sound's resampler): a 32.32 step through the block of `250 000 ÷ hostRate`
  entries a sample, 5.6689 at 44 100 Hz, and a **linear** interpolation between two entries (nearest would
  fold every PSG edge above 22 kHz back into the band).
- **A slow host is a counted, named event, not a lie.** Hatari's ring overrun sets
  `Sound_BufferIndexNeedReset`, resynchronises the play index to the write index and prints "Your system is
  too slow, some sound samples were not correctly emulated". The resampler does the same and keeps the count:
  the pending samples are dropped, the cursor resynchronised, `Drops`/`DroppedSamples` incremented and
  `LastDrop` carries the sentence with the block's tick in it — one record a block, never a per-sample one,
  and never a gap that reads as a defect in the guest's music.
- **The ring is a frame's worth** (`250 000 ÷ 50` entries converted, plus a margin), which is the pacing the
  snapshot gives the host: block N's audio plays with block N's picture. A host that keeps pace never drops;
  one that stalls loses the blocks it could not drain and is told so.

The witness is `check-resampler`: the ratio at both rates, a DC block, a ramp interpolated against its own
position, the drop-and-resync, a host in step, and both rasters' counts.

## 3. The PSG — U202 YM2149

### 3.1 Clock, select and bus

The PSG's clock is **2 MHz**, the GSTMCU's `CLK2` tap on pin 22 — not `SCLK/4`
(`research/standard-parts-implementation.md` §6.1). `SEL` is open and has an internal pull-up, so the
master clock equals the input clock; 2 MHz is the part's maximum with `SEL` high, and the 125 kHz
noise ceiling is exactly 2 MHz ÷ 16.

The board wires two control pins and ties the third high: `BC1` = `SNDCS`, `BDIR` = `SNDIR`, `BC2` =
`VCC`. The register select is held until the next address; a write takes 300 ns, a read answers in
400 ns, and the bus releases in 100 ns. Those times fit inside the 68000's 500 ns cycle, so a PSG
access completes in the CPU's own bus cycle and never waits.

### 3.2 The register file

Sixteen byte registers, `$FF8800` selecting and `$FF8802` reading or writing the selected one. The
functions are formulas over the registers, not tables:

| function | registers | formula |
|---|---|---|
| channel A/B/C tone | `R0`/`R1`, `R2`/`R3`, `R4`/`R5` | `fT = fMaster ÷ (16 × TP)`, `TP` 12 bits |
| noise | `R6` | `fN = fMaster ÷ (16 × NP)`, `NP` 5 bits |
| mixer and port directions | `R7` | a `0` in a mixer bit enables that source; a `0` in `B6`/`B7` makes the port an input (`B6` = port A / `IOA`, `B7` = port B / `IOB`) |
| channel level | `R8`–`RA` | `M` = 0: a fixed 4-bit level; `M` = 1: the envelope's 5-bit output |
| envelope period | `RB`/`RC` | `fE = fMaster ÷ (256 × EP)`; the counter runs at `32 × fE` |
| envelope shape | `RD` | `CONT`, `ATT`, `ALT`, `HOLD` |
| port data | `RE`/`RF` | 8-bit latches with pull-ups; an unwritten input reads `$FF` |

The counters are the PSG's own: the tone and noise generators are clocked at 2 MHz ÷ 16 = 125 kHz;
the envelope counter at `32 × fE`, whose maximum is 250 kHz. The noise generator is the standard
**17-stage LFSR with taps 17 and 14** (`hatari/src/sound.c:971`; the study records the noise period
formula, not the polynomial — the sequence is `inferred` from the working implementations).

### 3.3 The ports

`R14`/`R15` are the PSG's own port latches, and the register file has one owner: **Sound**. The
direction bits are `R7`'s top two bits — bit 6 is port A (`IOA`) and bit 7 port B (`IOB`), the
YM2149 datasheet's order (corrected by #371; Hatari `psg.c` and Steem `psg.cpp` `BIT_6`/`BIT_7`); a
zero makes the pin an input, and the pull-ups read `$FF`.
Port A carries the board's functions, not the keyboard's:

| pin | bit | function |
|---|---|---|
| `IOA0` | 0 | floppy side select (active low) |
| `IOA1`, `IOA2` | 1, 2 | drive 0 and drive 1 selects (active low) |
| `IOA3`, `IOA4` | 3, 4 | RS-232 `RTS`/`DTR` (serial out of scope) |
| `IOA5` | 5 | parallel `STROBE` (printer out of scope) |
| `IOA6` | 6 | general-purpose output (`GPO`), unused |
| `IOA7` | 7 | unconnected |

Port B is the printer's data bus. `Controllers` owns what the pins **do**; Sound owns the bits that
hold them, so `Disk` reads `Sound.PortA` and the printer reads `PortB` — one register file, one owner,
no split of `R7`'s mixed direction/mixer bits (`subsystems-spec.md`'s "owned by Controllers" is
corrected in §9).

### 3.4 Reset and readback

`XRESET` clears the register file except `R14`, which is seeded to `$FF` (no drive selected, side 0,
as Hatari `PSG_Reset` and Steem `TYM2149::Reset` both do); the ports come up as inputs with
pull-ups, so they read `$FF`. A data-port **write** changes the selected register; since #350
decision 3 a data-port **read** (`$FF8802`) floats `$FF`, while a read at `$FF8800` answers the
**read latch** — the unmasked byte the last data write presented, or the masked stored register a
select write named (`$FF` when the select is above 15). The select is a full 8-bit byte: values
16–255 are stored, and a data write or read while one is selected is ignored / answers `$FF`. The
odd byte of each pair (`$FF8801`, `$FF8803`) is a void alias: a read floats `$FF`, a store is
ignored; the even select/data pair repeats every four bytes across `$FF8800–$FF88FF`. The select
cannot be read back — the part has no register for it.

> **Added — 2026-12-03 (#157, the build).** The build takes this section's cleared state as a
> **declared seed, not a datasheet fact**: the part has a `RESET` pin and no source says which latches
> it clears, so "registers zero, both ports inputs, the counters at zero and the shift register at
> Hatari's seed of 1" is the model's choice (`design/emulator-limitations.md` §6, the reset row).
> Four consequences the build fixed in writing the check:
>
> - **A read at `$FF8800` answers the selected register**, not a released bus. The build first read
>   this section's "the select cannot be read back" as "the control address answers nothing" and put
>   `$FF` on the cycle; the boot's own trace then moved EmuTOS's registers at `$E05838` — and the ROM
>   is the authority. The routine is `set_psg_porta`, the floppy's port-A shadow: `PSG->control =
>   PSG_PORT_A; old_a = PSG->control;` (`bios/floppy.c:1405-1420`), and `Giaccess` reads the control
>   address back the same way (`bios/sound.c:101-106`). Hatari models the same answer
>   (`hatari/src/psg.c:510-530`). What *cannot* be read back is the select **byte** — the selected
>   register's value comes back, not the number that selected it.
>   *(Corrected 2026-12-03 by #157's bless: the first cut of this note placed `$E05838` inside
>   `_sndstatus`. That symbol is at `$E056A8` in `etos256uk.sym`, the image the boot runs; the
>   `$E0582C` one I quoted belongs to another language image's table. `$E05838` sits in `floppy.o`
>   (`+$C4`), whose port-A shadow is the statement above — the correction keeps the verdict and fixes
>   the routine.)*
> - **The registers hold only their implemented bits** — tone 12 (eight fine, four coarse), noise 5,
>   level 5 (bit 4 the envelope mode), envelope period 16, shape 4 — so a `$FF` write to `R1` reads
>   back `$0F`. `R7` is the one full byte: its top two bits are the ports' directions and its middle
>   six the mixer, so masking it to `$3F` (as one oracle does) would lose both directions.
> - **A write to `RD` restarts the envelope**, position and counter both — the sync-buzzer behaviour
>   Hatari's author measured on real hardware (`hatari/src/sound.c:60-68`), which the datasheet does
>   not state either.
> - **The counters count up** and reset when they reach the period, which is what lets a period
>   written mid-phase extend or restart the phase by itself (`hatari/src/sound.c:47-57`, measured
>   against a real STF capture); the datasheet describes a countdown. `TP`/`NP`/`EP` = 0 behave as 1
>   for the same reason — the compare comes after the increment.

> **Correction — 2026-12-15 (#340): the PSG ports on a word cycle.** `$FF8800`/`$FF8802` are even-address
> byte registers wired to `D15–D8`; a word write at `$FF8800`/`$FF8802` uses the **high** byte (a word
> `$FF8800` selects the register named by its high byte; a word `$FF8802` writes the selected register
> from its high byte) and does not strobe the byte-only odd shadow
> `$FF8801`/`$FF8803`; a word read returns the even port's answer above and the floating `$FF` below
> (`$22FF`). Before #340 the SCU passed the whole word into `Sound.Register` and the chip used the low
> byte, so word `$FF8800`/`$FF8802` wrote the wrong register. Oracles: Hatari `ioMemTabST.c:80–83` /
> `ioMemTabSTE.c:137–140` list all four as `SIZE_BYTE`, and `PSG_ff8801_WriteByte` guards on
> `nIoMemAccessSize == SIZE_BYTE` (`hatari/src/psg.c:577–579`); Steem `ior.cpp:51` builds the word and
> `:71`/`:1094` pick the strobes/lane, `iow.cpp:1832` duplicates a byte into both halves. **#350 decision 3
> (2026-12-15)**: a data-port **read** at `$FF8802` (and its data-port aliases) now floats `$FF`, a word
> read composes `$FFFF`, and the selected-register read-back stays at `$FF8800` because EmuTOS's
> `Giaccess`/port-A shadow reads it there (`bios/sound.c:101–106`, `bios/floppy.c:1411–1412`) and
> Hatari models that (`psg.c:510–514`). Both oracles float `$FF8802`: Hatari `PSG_ff880x_ReadByte`
> returns `$FF` (`psg.c:531–535`), Steem answers only when `!(ad_byte & BIT_1)` (`ior.cpp:437–467`).
> **Uncertainty kept:** the datasheet's read mode names the data port, so the `$FF` at `$FF8802` is a
> ruled family bus law, not a die measurement; the part has not been probed. The odd aliases and
> `$FF8900`'s byte-as-SCNTL convenience remain named divergences.
> `Sound` is layer 1; `SystemControlUnit`'s PSG branch is layer 2 — see
> design/system-control-unit.md §18 and §19.

> **Correction — 2026-12-16 (#370/#371: the PSG register interface and the port directions).**
> The #350 block above left the odd aliases and the select/read-latch law as named divergences;
> both are now settled against both oracles and the YM2149 datasheet. **(a)** The select register is
> eight bits and is not masked to `$0F`: selecting 16–255 leaves no register selected, so a data
> write is ignored and a read at `$FF8800` answers `$FF` (Hatari `PSG_Set_SelectRegister`,
> `psg.c:252–267`; Steem `iow.cpp:656–658`). **(b)** `$FF8800` answers a read latch, not
> `_r[_selected]` live: a data write stores the unmasked byte in the latch before `Store()` masks
> it (`PSGRegisterReadData = val`, Hatari `psg.c:320–345`; Steem `iow.cpp` `psg_reg_data = hibyte`),
> and a select write sets the latch to the masked stored register (or `$FF` if invalid). **(c)** The
> odd bytes `$FF8801`/`$FF8803` (and their mirrors) are void: reads `$FF`, stores ignored. **(d)**
> Reset seeds `R14` to `$FF` (Hatari `psg.c:223`; Steem `psg.cpp:56`). **(e)** `R7` bit 6 is port A's
> direction and bit 7 port B's — the model had them swapped, so `R7 = $40` left port A an input and
> `R7 = $80` wrongly drove the drive selects; `Disk.ApplyBoard` reads `PortA`, so an input port now
> leaves `Disk.SelectedDrive` unchanged (Steem `iow.cpp:694` `BIT_6`; YM2149 datasheet). Witness:
> `check-sound-oracles` rows `psg.select16.*`, `psg.width.r01/r03/r05/r06/r08/r09/r0A/r0D`,
> `psg.odd_alias.read`, `psg.mirror.read`, `psg.reset.r14`, `psg.port.r7_40/r7_80/r7_00_drivesel`,
> and `check-sound`'s register-file, ports and reset rows.

> **Added — 2027-01-02 (#740: `R7` bit 6 is the floppy's enable — a guest mixer value can lose the disk).**
> `R7`'s top two bits are the ports' directions, and the board's drive and side selects are port A's
> pins (§3.3's table: `IOA1`/`IOA2` drive 0/1, `IOA0` side, all active low). While bit 6 is clear,
> `Sound.PortA` answers `$FF` — the pull-ups — whatever `R14` holds, so `Disk.ApplyBoard` reads "no
> drive selected" (`SelectedDrive = −1`) and every GEMDOS disk call runs into TOS's floppy timeout.
> **The polarity is the model's, and it stands: a set bit is an output.** Steem gates its port-A
> write on `psg_reg[PSGR_MIXER] & BIT_6` (`steemsse-V4.2.0_R10/steem/iow.cpp:694`), EmuTOS names
> `0x40` `PSG_PORTA_OUTPUT` (`roms/emutos-1.4/src/bios/psg.h:27`) and writes both direction bits
> `$C0` at boot (`bios/sound.c:79`), and `research/standard-parts-implementation.md` §6.1's register
> row reads the YM2149 datasheet's direction bit as "a `0` … makes the port an input". Hatari is the
> outlier: it stores `R7`'s full byte (`hatari/src/psg.c:352`) but ignores bits 6/7 for the mixer
> (`hatari/src/sound.c:1445` masks its copy to `$3F`) and gates port A on nothing — a hatari
> divergence, not a model defect. **A guest writing `R7 = $3E`** (an ordinary "tone A on, noise
> off" mixer value with bit 6 clear) therefore takes port A to input: the selects read `$FF` and
> drive A is deselected at that instant. EmuTOS's `set_psg_porta` (`bios/floppy.c:1405–1420`) reads
> the old latch, writes `(old & 0xF8) | n` to `R14` and restores it, and never writes `R7`; the
> guest's `R7` survives every GEMDOS call, so the disk stays lost until the guest writes `R7` with
> bit 6 set again (`$7E`). Steem's gate is on the port-A write (clearing bit 6 leaves its last
> select in place); the model's read-out rule is the electrical one — pins floating high are no
> select. **A guest must leave `R7` bit 6 set** (TOS/EmuTOS boot does; the reference fixture writes
> `$7E`). Witness: `check-disk`'s drive-selection rows (`R7 = $3E` → `PortA = $FF`,
> `SelectedDrive = −1`; `$7E` → drive A selected again with the same `R14`) and `check-sound`'s
> ports row. No model change: the polarity is the sources' and has been the model's since #371.

## 4. The requester — the sample clock, the FIFO and the byte split

### 4.1 The FIFO is four words

The FIFO is **four 16-bit words** (eight bytes), the figure Steem carries (`shifter.h:56`,
`DIGITAL_SOUND_BUFFER_LEN = 4`) and the one Hatari models as eight bytes
(`hatari/src/dmaSnd.c:117`). The RTL reconstruction's depth-8 ring (seven usable words) is the only
8-word claim, and the Shifter study records the real depth as **unknown, T3**; its timing argument
rules out two words, not four. The four-word figure stands, and the pin-36 logic-analyser test is the
named falsifier (`research/gst-shifter-implementation.md` §8).

`SREQ` is a **level: "not full"**. A refill takes the first blanking internal slot after `SREQ` is
asserted, up to four words back to back, and never enters a display window (ADR 0011). One 4-word
grant fills the FIFO, so `SREQ` deasserts and refresh gets the rest of the blanking slots — the
memo's "holding `SREQ` low indefinitely stops refresh" has a hardware answer, not a special case.
At 50 kHz a 4-word FIFO holds 1.25 lines, so refills cannot exceed one a line: ≤ 313 a frame, the
catalogue's row.

### 4.2 The sample clock

The divider runs from `SCLK`, the 8.010613 MHz sound clock: `÷160` = 50 066 Hz, `÷320` = 25 033 Hz,
`÷640` = 12 517 Hz, `÷1 280` = 6 258 Hz. One vocabulary correction: the counter is **word-addressed**
(22-bit byte address, 21-bit word; bit 0 cleared — mask `0x3FFFFE`, #372), so the 50 066 Hz top rate
advances **1 002.9 words = 2 005.9 bytes** a frame in
stereo and half that in mono. D2's count is the sample/word count, not a byte count (§8.1).

> **Corrected — 2026-12-08 (#184).** This paragraph said the divider was the *idealised* 8 MHz's
> `÷160 = 50 kHz` …, that "the model's idealised 8 MHz makes the periods exact integers", and that the
> frame's count was "the hardware's own 1 001.6 / 500.8 / 250.4 / 125.2, exact over five frames (5 008 /
> 2 504 / 1 252 / 626)". The first two were ADR 0001's trade and the third its arithmetic; the owner's
> instruction of 2026-12-06 took the board's own rates instead, and **none of the four divides the model's
> second or its frame**:
>
> - **The periods are rationals.** `32 000 000 × divisor ÷ 8 010 613`: **639.16 ticks a sample** at the top
>   rate, 1 278.30 / 2 556.61 / 5 113.22 at the other three. The fraction is carried exactly, in the MFP
>   crystal's own mechanism — `SampleRate.TicksFor(count, ref remainder)`, the remainder in 1/8 010 613 of a
>   tick — so every instant stays an integer, a long series never drifts, and the counter and the closed form
>   agree sample for sample (`check-clocks`' accumulator row).
> - **The frame's count is the hardware's and is not integral anywhere**: 1 002.93 / 501.46 / 250.73 / 125.37
>   a frame, 5 014.64 / 2 507.32 / 1 253.66 / 626.83 over five. The old "exact over five frames" is gone with
>   the idealised oscillator: 5 008 over five was 641 024 × 5 ÷ 640, i.e. the model's own 8 MHz.
> - **What did *not* change is the PSG's tap.** The ticket for this work asked for "a 250 331 Hz PSG grain" —
>   `SCLK ÷ 32`. That is the 8.010613 MHz oscillator over four, and the board does **not** clock the YM2149
>   from it: the PSG takes the GSTMCU's `CLK2`, a sixteenth of the 32.084988 MHz master = **2.005312 MHz**
>   (ADR 0001's correction of 2026-11-28, `research/standard-parts-implementation.md` §6.1, five witnesses), so
>   the hardware's grain is 2.005312 ÷ 8 = **250 664 Hz** and the model's is **250 000**. 250 331 is neither,
>   it is the two crystals' conflation; adopting it would contradict the 0.265 % row the book prints for the
>   PSG, which this change does not retire. The grain stays on the PSG's own tick, which is also why the block
>   stays on its 128-tick grid (§2.1) and its counts stay 5 008 / 3 507 instead of becoming fractional.
> - **The cost, named.** The sound path is now 0.133 % *fast* against the model's own CPU clock (the board's
>   two oscillators differ by 4.00531, not 4), where before it was 0.133 % slow against real time and exact
>   against the CPU. That is what "use the hardware's rates" costs on an idealised 32 MHz master; the book's
>   3.1 §5 carries the sentence.

> **Correction — 2026-12-16 (#372/#373: the sound DMA registers, address width, stopped count and
> word cycles).** **(a)** `SCNTL` stores bits 0–1 only (`& 0x03`); the frame base/top high bytes
> store `& 0x3F` and their low bytes `& 0xFE` — the latches read back masked and the effective
> registers agree (Hatari `dmaSnd.c` write masks / `& 3`, Steem `iow.cpp` `& 0x3F`/`& 0xFE`).
> **(b)** The address is **22-bit byte / 21-bit word** (`SoundAddressMask = 0x3FFFFE`): base
> `$200000` remains `$200000`; the old 21-bit mask aliased it to 0 (Hatari `DMA_MaskAddressHigh
> 0x3F`, Steem `iow.cpp & 0x3F`, study §4.2). **(c)** `$FF8900` is the word's unused high byte, not
> SCNTL: a byte read at `$FF8900` answers `$00` (Steem's `$FF` is the open high-lane split), a word
> read answers high `$00` + low SCNTL, a word write stores its low byte, and a byte write at
> `$FF8900` is ignored — only `$FF8901` is the SCNTL byte. **(d)** While the channel is stopped
> (`SCNTL` bit 0 low) the count registers `$FF8909/0B/0D` answer the programmed frame base, and a
> base/top write while off reloads the counter to the new base at once; disabling also latches the
> frame and puts the counter at base (Hatari `DmaSnd_GetFrameCount`, Steem stop sets `fetch=base`).
> **(e)** A 68000 word cycle at an even address `$FF8902–$FF8913` decomposes into the even hole
> (high lane: reads `$FF`, ignores stores) and the odd register byte (low lane, after the register's
> mask; the count stays read-only); a word read at `$FF8908/0A/0C` composes `$FF` with the count
> byte (`$FF00` while stopped at base 0). Witness: `check-sound-oracles` rows `dma.scntl.*`,
> `dma.base.*`, `dma.count.stopped_after_base`, `dma.wordwrite.*`, `dma.wordread.*`,
> `scn.dma.stop_counter`; `check-sound-boundary`; `check-io-widths`' base/top mask row.

> **Added — 2026-12-04 (#158, the build).** The requester is `Sound`'s coroutine and its state, and
> four things this section did not say are now facts of the model:
>
> - **`SAMPMOD` was decoded nowhere.** `$FF8920`/`$FF8921` fell into the System Control Unit's
>   catch-all latch — `AccessShifterOrDma`'s `$FF8000–$FF8FFF` window — so `Sound.Page` had never
>   been reached by a single access, and a page that answers everything hid it. #158 routes
>   `$FF8920–$FF892F` to `Sound` at last (§7). The boot never reads the register, so the boot pair
>   did not move.
> - **The divider's phase starts at the enable.** `SCNTL`'s rising edge sets the first sample one
>   period later, and a re-enable after a stop restarts the grid rather than replaying the samples it
>   missed. No source says whether the divider free-runs; this is a model choice
>   (`design/emulator-limitations.md` §6 P7).
> - **A stop lets the FIFO play out.** The sample clock runs while the channel plays **and** while
>   the FIFO still holds words, so a one-shot frame that ends with two words buffered plays those two
>   before the latches hold (§4.4's "a frame that has ended" is the empty FIFO, not the stopped
>   channel). `SREQ` is gated by the enable — Steem's `SOUNDPLAY` — so a stopped channel asks for
>   nothing (§6.1's fourth event is the *level*, not the clock).
> - **`SREQ` chatters at the sample clock, and that is the design's own rate.** The FIFO fills, the
>   level deasserts, the next drain raises it and the next slot fills it again: two records a sample
>   at the top rate, which is §6.2's "a record on each refill word and each sample drain" seen from
>   the wire. A `check-sound` row bounds it at two a sample, so a per-tick publish would fail.
>
> The byte split's mono rule is exact in one place: a word's two halves leave on **two consecutive
> sample instants**, so the mono word count is half the sample count and both `74F374`s see the same
> byte at each sample (`hatari/src/dmaSnd.c:599-612`).


### 4.3 The byte split

On each sample the word leaves as **two bytes, high byte first**, on `SD0–SD7`; each byte is captured
by its own 74F374 latch (`U502`/`U503`'s DACs), strobed by pins 19 and 20. In stereo the high byte is
the left channel and the low byte the right; in mono each byte is a sample, so a word carries two
mono samples and the sample clock consumes half as many words.

### 4.4 Underrun and frame end

The 74F374s are edge-captured latches, not zeroing registers. When the FIFO is empty (an underrun, or
a one-shot frame that has ended), no new byte is latched and each DAC **holds its last value** — a DC
level, not silence. The reset state clears the latches to zero, so silence before the first sample is
zero; after it, a missing sample holds. Hatari's `DmaSnd_FIFO_PullByte` returning 0 and Steem's
sample routine playing 0 are simplifications, not evidence.

> **Added — 2026-12-16 (#377).** An empty frame **with repeat set** (`base == top`, `SCNTL` bit 1)
> is the real STE's degenerate loop, not a boundary: the counter fetches the word at its address
> and advances, `SCNTL` stays `$03`, and no `SINT` pulse or interrupt fires (Hatari
> `dmaSnd.c:471`'s note on "A Little Bit Insane", Steem `mmu.cpp`'s lazer comment). An empty frame
> with repeat clear still stops at once with no pulse (`StopIfNothingToPlay`).

## 5. The Microwire link and the LMC1992

### 5.1 The frame

Writing `$FF8922` starts a transfer. The chip shifts a **16-bit field at 1 Mbit/s** — one bit per
eight `SCLK` ticks — and gates `MWK` with the mask written at `$FF8924`. The mask **rotates** with the
shift; the data register's read-back is the shift register, **MSB-first**: the written word shifted
left by the bits that have left (`word << bits`, reaching 0 at the sixteenth bit; Hatari
`dmaSnd.c` `data << (16 - steps)`, Steem `ior.cpp` `Microwire.Data << nShifts`; #376). A write
to the mask **during** a transfer aborts it (the Systematic Error demo depends on it), and a data
write while a transfer runs is ignored; the mask's read-back is how software waits for completion.
**The LMC1992 has no read path**: `$FF8922`/`$FF8924` are Sound's registers, not the part's.

The documented message is **11 bits**: two to select the circuit (`10`), three for the function, six
for the data. The shift runs sixteen bit-times (16 µs), so the Shifter's read-back completes 16 µs
after the write; the mask lets eleven clocks leave, so the LMC latches its frame at about 11 µs. The
part is a shift register with a latch: data is valid on the rising clock, and **nothing changes until
ENABLE goes high**; a stream may carry surplus bits — the last nine before ENABLE are used
(`research/lmc1992-implementation.md` §2).

**The word's shape, and the bit a model reads wrong.** The eleven clocks are the mask's bits. With the
BIOS's own mask (`MICROWIRE_MASK = $0FFE`, `dmasound.c:77`) they are bits 11..1 of the register, and
**bit 0 is the stop bit ENABLE rides on**: TOS writes `(command << 1) | 1` (`dmasound.c:157`) and polls
the register for zero, which is how it knows the shift is over. A model that reads bits 0..10 as the
frame puts the stop bit where the command's low bit belongs and drops the device's top bit, so every
frame decodes as device `00` and the LMC hears nothing — #291, and the misreading survived a year of
green rows because the only guest that ever drove the link had been written against the model rather
than against TOS. The frame is **the last eleven bits the mask shifts out**, which is
`Sound.ShiftedFrame`.

This is one event, not a per-bit schedule: the chip's timeline is the audio one, and a transfer is one
record at its start and one at its completion (owner's ruling on #27,
`research/ste-super-hires.md` §3).

### 5.2 The registers

The part has **eight functions**, three function bits and six data bits; six are wired on this board:

| code | function | on the STE |
|---|---|---|
| 0 | input select | `INPUT1` = the YM2149; `OPEN` cuts it (the mute partner), 2 cuts the PSG, 3/4 unused |
| 1 | bass | 13 levels, 2 dB/step, code 6 flat |
| 2 | treble | 13 levels, 2 dB/step, code 6 flat |
| 3 | master volume | 6 bits, 2 dB/step, 0 = −80 dB, 40 = 0 dB |
| 4 | right front fader | 5 bits, 2 dB/step, 0 = −40 dB, 20 = 0 dB |
| 5 | left front fader | 5 bits, 2 dB/step, 0 = −40 dB, 20 = 0 dB |
| 6/7 | right/left rear fader | unused: only the front outputs reach the RCA jacks |

`$FF8920`/`$FF8921` (SAMPMOD) is Sound's too: bits 0–1 select the DMA rate, bit 7 selects mono/stereo;
bits 2–3 do not exist on the part (Steem `shifter.cpp:897` `& 0x83`; #375 — the model had carried
Hatari's `& 0x8F`). The register is decoded on the `SNDCS` page, not by a new Video → Sound crossing.
The three registers at `$FF8920`/`$FF8922`/`$FF8924` are 16-bit words on U401, which has **A1–A6,
CS and R/W only — no UDS/LDS and no A0** (`design/board-inventory.md` §3.5): a 68000 byte write
presents its byte on both halves, so a byte write to `$FF8920–$FF8925` builds
`(byte & 0xFF) * 0x0101` and writes the 16-bit register with it (Steem `iow.cpp` `io_write_b`);
a byte read selects the lane — even address the high byte, odd the low byte. SAMPMOD's high byte
at `$FF8920` is an unused lane kept at `$00` (Hatari `$00`, Steem `$FF`: the open split); the
implemented mode is the low byte at `$FF8921`, and a word read answers `$00 | mode` (#375).

### 5.3 The model

The datasheet is the source; Hatari's `dmaSnd.c` is the comparison (#155,
`research/lmc1992-implementation.md` §7). The numbers the model carries:

| item | value |
|---|---|
| volume | 6 bits, 2 dB/step; 0 = −80 dB, 40 = 0 dB; the 0 dB setting is **−1.0 dB absolute**; codes 41–63 undefined |
| faders | 5 bits, 2 dB/step; 0 = −40 dB, 20 = 0 dB; master + fader add in dB |
| mute | volume = −80 dB **and** selector = `OPEN` → 100 dB; there is no mute code |
| bass/treble | ±12 dB, 13 levels, 2 dB/step, code 6 flat; **two breakpoints per band** |
| tone corners at the STE's 6.8 nF | bass 142.6 Hz (inflection) / 845 Hz (turnover); treble 10.18 kHz / 1.65 kHz |
| mixing | the selector gates the **PSG only**; the DMA DACs are summed after the selector at SELECT OUT → SELECT IN, so 0/2/3 cut the PSG and 1 passes it |
| PSG/DMA level | not in the datasheet or the article; **byte × 48** in the block's units — Hatari's 3/4 of a voice through the half-scale table and the low-pass's /4 — is a T3 calibration, `unknown` (#424) |
| polarity | not specified; Hatari negates the DMA, `unknown`; F4 tests it |
| clock | the datasheet says 500 kHz max; the STE runs 1 Mbit/s — the machine wins, the row is `disputed` |

The differences from Hatari, named: its tone corners are the datasheet's **inflection** frequencies at
the 8.2 nF evaluation circuit, called "turnover" — 17–21 % low on the STE's 6.8 nF; its volume ladder
is right but lacks the −1.0 dB insertion loss and the 100 dB mute; its mixing architecture is right;
its DMA level is 3/4 of one voice through the STE's half-scale table and the low-pass's /4 — byte × 48
in the block's units, #424 (`hatari/src/dmaSnd.c:567, 1325-1338`) — and its DMA negation is unverified.
The model follows the datasheet and keeps Hatari's architecture where it agrees.

The falsifiers are #155's F1–F5 (`research/lmc1992-implementation.md` §8): F1, a real-STE treble
+12 dB sweep whose −6 dB point is 4.65 kHz (Hatari today), 5.87 kHz (re-tuned to 6.8 nF) or 3.4 kHz
(one-pole fit); F2 the volume ladder; F3 the two-register mute; F4 the polarity; F5 `MWK` at 1 MHz
against the datasheet's 500 kHz.

What the model still does not know: the 6.8 nF capacitor is the ST Magazine's statement (no net in
the board inventory); the DMA sum's injection point; the PSG/DMA relative level; the polarity; the
1 Mbit/s against 500 kHz; and whether the tone network is steeper than one pole — its two published
breakpoints are 5.9× apart (15.4 dB) against a stated 12 dB range.

### 5.4 The model, as built (#159)

> **Added — 2026-12-04 (#159, the build).** The link and the part are `Sound`'s, and the sections
> above are the shape. Four statements the build had to add:
>
> - **The shift is arithmetic with one wake.** A `$FF8922` write starts a sixteen-bit shift at 32
>   master ticks a bit; the two instants are `+352` (the mask's eleven clocks — the LMC latches its
>   frame) and `+512` (the sixteenth bit — the Shifter's registers answer 0 and the mask is home).
>   Nothing is scheduled per bit: `AdvanceMicrowire` is arithmetic like the PSG's counters, and the
>   run wakes at the latch because that instant changes state another stage reads (§6.1's third
>   event). A bus write cannot wake a chip awaiting a date, so the transfer's start is written to the
>   chip's own command log and the coroutine subscribes to it (`references/engine-seams.md`).
> - **The read-backs are the rotation, not a flag.** `$FF8922` answers its unshifted remainder, so it
>   reaches 0 at the sixteenth bit — EmuTOS's poll (`bios/dmasound.c:152-165`) terminates on it — and
>   `$FF8924` answers the mask rotated by the bits shifted so far (the Shifter's own register; Hatari
>   rotates the same way in `DmaSnd_InterruptHandler_Microwire`). A mask write while a transfer runs
>   clears it: the abort the Systematic Error demo depends on.
>   *(Corrected 2026-12-16 by #376: the data read-back is the written word **shifted left** by the
>   bits that have left — `word << bits`, MSB-first — not the low-aligned remainder; both oracles
>   shift the same way, and the physical register leaves the bits on the high side. A data write
>   while a transfer runs is ignored, separately from the mask's abort.)*
> - **The frame is the last eleven bits.** `(frame >> 9) & 3` is the device — `2` is the LMC — `bits
>   8–6` the function and `bits 5–0` the value, which is exactly `MICROWIRE_COMMAND(2, f << 6 | p)`
>   in EmuTOS. A frame for another device is ignored and counted; functions 6 and 7 (the rear faders)
>   latch and are heard by nothing, because only the front outputs reach the RCA jacks.
> - **The part's power-up state is declared.** The LMC has no reset pin; the model starts at the
>   datasheet's own sentence — volume and faders at minimum, tone flat, the selector `OPEN` — and a
>   warm reset would keep it (Hatari's rule, its `DmaSnd_Reset`'s note). `Sound.Reset` is the
>   power-on path, not a warm one, and the check says which it asserts.
>
> The tone controls stay **numbers**, not a filter: the four 6.8 nF breakpoints and the two band gains
> are §5.3's, and the shelf's shape is the block's (#160), where the mix is computed. A filter here
> would be a second producer of the audible signal, which ADR 0018 refuses.

## 6. The timeline

### 6.1 The run grain

Sound fills the block in **runs between events**, not per 4 µs entry. It wakes on:

1. the next CPU access to its registers (the PSG select/data pair, the Microwire data/mask, SAMPMOD);
2. the next `SREQ` transition (FIFO full ↔ not full);
3. the next Microwire latch (the LMC's registers change at ~11 µs) and the Shifter's read-back
   (~16 µs, when the mask answers the CPU);
4. the frame boundary — **the raster's**, 641 024 ticks on the colour raster and 448 896 on the SM124's
   (#184; the block commits on `RasterNow.LineTicks × Lines` and is stamped with `FrameStart`).

Between them it fills the block in a loop, advancing the PSG counters and the DMA sample clock
arithmetically, and suspends at the next deadline. The PSG's internal edges and the DMA's sample clock
are not scheduler wakes and are not logged per entry; the block is state, not a record.

### 6.2 What is logged

ADR 0008 §6's rule is "anchors, not samples":

| state | log |
|---|---|
| the FIFO's occupancy | one counter log; a record on each refill word and each sample drain |
| the PSG's registers, the LMC's registers | a record on every software write/command |
| the Microwire shift and mask | anchors at start, abort and completion |
| the PSG's tone/noise/envelope counters | **not** logged per edge; advanced arithmetically and committed as the block |
| the block | **state**, not a log; the host reads the latest completed block |

### 6.3 The digest and the witness

The block is outside the digest (Video's screen is the same case: the digest is the record fold, and
the block is state). The witness of §8 is the per-decision trace that makes the FIFO, the divider, the
byte split and the Microwire state machine re-checkable.

### 6.4 The block, as built (#160)

> **Added — 2026-12-05 (#160, the build).** The block is `Sound`'s state and the run fills it. Six
> statements the build had to add, each of them measured by a `check-sound` row:
>
> - **The fill is one entry a 250 kHz step.** `AdvanceBlock` steps the counters, drains the sample
>   clock to that step's instant and then writes the entry — so a DMA sample lands on the entry its own
>   clock produced, never one late. A **quiet** chip (no channel carrying a level, both latches zero, the
>   requester stopped with an empty FIFO, the tone filter at rest) clears the span and takes the counters
>   in one division each: a silent frame costs no per-entry arithmetic, which is the boot's own case and
>   G8's. The bulk and step forms are held against each other by a row, because a division that drifts
>   from the counter it replaces is the one defect no entry-level row would see.
> - **The units (#424).** The PSG's three outputs are the **measured YM2149 volume table** — 16
>   levels by 3 voices (Paulo Simoes, 2012; `hatari/src/includes/ym2149_fixed_vol.h`), expanded to the
>   chip's five-bit envelope steps and normalised as Hatari normalises it (`sound.c:505-535`,
>   `:700-742`, `:774-786`): three voices at level 15 read **32 767** (the STE's half scale), one
>   voice at level 15 reads **17 344**, and three single voices at 15 would add to 52 032 where the
>   measured sum reads 32 767. A channel contributes its level's five-bit index when its output is
>   high and 0 when low; a disabled source holds the output high (the YM's OR), so a level-DAC's
>   steady level reads its entry. One DAC byte is **48** — Hatari's `-((256*3/4)/4)/4` with the
>   low-pass's gain 4 (`dmaSnd.c:567, 1325-1338`), the two /4s the half-scale table and the low-pass:
>   `dma = −byte × 256 × 3 / 16`, negated. The block's values are **unipolar** (0 … 32 767): the chip's
>   pin carries its DC, and the capacitor that removes it is the board's — the host analog tail's DC
>   block (§9, ADR 0018 §2, #12), not the block's. Summed *before* the tone amplifier with the selector
>   gating the PSG only (§5.3); the 3/4 and the negation are Hatari's T3 calibration, declared as the
>   model's choice — `design/emulator-limitations.md` P10 — never as a measurement; F4 is the falsifier.
>
>   **The owner's ruling, 2026-12-19 (#424):** the measured table lands in the block's mix
>   (`Sound.MixEntry`), not in the host's analog stage — the block is the chip's audible state and
>   the curve is its DAC; the DC block and the reconstruction filter stay the host's (#12). The
>   block's linear mix before this ruling was 512 a PSG level and byte × 192 for the DMA (4× Hatari's
>   level), and the two captured games' 48 kHz level curve against Hatari now follows the table
>   (§6.4b).
> - **The tone is Hatari's shape at the board's corners.** One first-order low shelf times one
>   first-order high shelf, a single biquad in **Q16** (the "gain in 1/256ths at ×65536" shape), with the
>   6.8 nF inflection frequencies — 142.6 Hz and 10 176.1 Hz — as the corners and the 2 dB ladder as the
>   gain. **At code 6 both bands are bypassed**: a 0 dB digital filter is the wire, and rounding one is a
>   distortion the part does not have. The slope stays `unknown` (F1, P11).
> - **The volume is master + fader in dB**, as one Q16 gain per channel: left is the left front fader
>   (function 5), right the right one (function 4), and the 0 dB setting carries the datasheet's −1.0 dB
>   absolute. The mute falls out of the two registers rather than being a code: the selector cuts the PSG
>   and the volume's −80 dB attenuates what is left, which is the 100 dB; the DMA's path keeps its 80 dB.
> - **The stamp.** The block publishes at the frame's end with its first tick and its count, and the chip
>   arms the frame boundary as §6.1's fourth run event, so a silent, stopped chip still turns the block
>   over. **That wake moves `run.digest` alone**: the fold counts batches, while `run.stream`, the
>   instruction count and `frames_to_desktop` are byte-identical (measured — §8.3).
> - **The block found one defect in the shipped PSG.** `ChannelHigh` read `ToneEnabled || high`, which
>   held every *enabled* channel high and made the square inaudible; no #157 row could see it, because
>   those rows count toggles and never the gate the mix reads. Corrected to `!ToneEnabled || high`, with
>   the correction in the property's own comment.

### 6.4b The level curve against Hatari (#424)

> **Measured — 2026-12-19 (#424), on the tree that lands the table.** Same EmuTOS 1.4 UK, STE, 1 MB,
> colour, 48 kHz stereo, the same disk image booted in both; Hatari run in real time
> (`SDL_AUDIODRIVER=disk`, `--sound 48000 --run-vbls 3000` Gods, `--run-vbls 2300` Xenon II), the
> model from the `Sound` block through `BlockResampler` (4000 frames Gods, 3200 Xenon II). RMS after
> a 20 ms moving-average DC block, 5 s windows after the first sound; ratios are model ÷ Hatari, the
> *before* column the linear mix of #160 on the sitting's own captures (`g.wav`, `xenon.wav`) against
> the same Hatari WAVs (the ticket's own filing read 1.34 / 1.32 / 1.25 / 1.09 / 1.07 / 1.08 for Gods
> and 0.80 / 0.84 / 0.83 for Xenon II on its 29–30 s captures, the first-sound alignment a touch
> different; the sitting's 40 s `xenon.wav` stops before the third window):
>
> | window after first sound | Gods before | Gods after | Xenon II before | Xenon II after |
> |---|---|---|---|---|
> | 0–5 s | 1.43 | 0.93 | 0.81 | 0.90 |
> | 5–10 s | 1.31 | 0.92 | 0.84 | 0.90 |
> | 10–15 s | 1.23 | 0.92 | | 0.91 |
> | 15–20 s | 1.09 | 0.91 | | 0.90 |
> | 20–25 s | 1.07 | 0.90 | | 0.91 |
> | 25–30 s | 1.08 | 0.90 | | |
>
> **The after column is flat at 0.90–0.93**: the datasheet's −1.0 dB zero setting predicts 0.891, and
> the residue is Hatari's default PWM aliasing filter (`hatari/src/sound.c:290-291, 481-492`) and its
> weighted-average resampler, which the model does not carry. The notes matched before and after — the
> level curve was the difference the owner heard.
>
> The raw block's DC is now the measured table's unipolar average: Gods **+3 753** (was +7 781),
> Xenon II **+8 542** (was +4 381), peaks inside 16 bits (Gods 9 521, Xenon II 20 634). The coupling
> capacitor that removes it is the host's analog tail (#12, unbuilt) — the place §9 and ADR 0018 §2
> already assign it.

## 7. The registers, and the ownership corrections

| address | register | owner |
|---|---|---|
| `$FF8800` | PSG select | Sound |
| `$FF8802` | PSG data | Sound |
| `$FF8920`/`$FF8921` | SAMPMOD | **Sound** (was the SCU's in `subsystems-spec.md`) |
| `$FF8922` | Microwire data (the shift word) | Sound |
| `$FF8924` | Microwire mask | Sound (the LMC has no read path; these are the Shifter's registers) |
| `$FF8900`–`$FF8913` | sound DMA control, base, count, top | System Control Unit |

> **Added — 2026-12-04 (#158).** The two `Sound` rows above are decoded by the System Control Unit's
> `SNDCS` page and handed to `Sound.Page(...)`; until #158 the range fell through to the block's
> catch-all latch and no access ever reached the chip. The Microwire latches at `$FF8922`/`$FF8924`
> are still that page's flat store — #159's.

> **Added — 2026-12-12 (#291); corrected — 2026-12-16 (#374).** #291's probe was right and its
> generalisation was one block too wide: EmuTOS's Falcon probe (`check_read_byte($FF8941)`,
> `dmasound.c`'s `detect_dmasound`) must bus-error on an STE, or `has_falcon_dmasound` comes out 1,
> `has_microwire` 0, `lmc1992_init` never runs, and the mix stays at the part's −80 dB power-up
> whatever a guest programmed. But the *block* is **64 bytes, `$FF8900–$FF893F`** — U401 has
> A1–A6, Steem bounds every access at `ad_byte > 0x3e` (`ior.cpp`), and Hatari's STE void run ends
> at `$FF893F` with the bus error from `$FF8940`. Inside the window the sixteen register bytes
> answer (`$FF8900`'s word rule, #294/#372), and **every other byte reads the idle image `$FF` and
> its store is ignored — no fault, no latch** (the old "hole" rule faulted every non-register
> byte of the whole 256-byte page, and latched stores in the array bank). Outside the window,
> `$FF8940–$FF89FF`, **reads and writes bus-error**; `$FF8941` is still a fault. The rows are
> `check-ste-identity`'s (the two probes, the tuple they decide, the inside voids answering `$FF`,
> the outside faults on read and write) and `check-io-widths`' page sweep; `check-tone` witnesses
> the consequence.


The dated corrections this design lands:

- `subsystems-spec.md`: the Sound row owns `R14`/`R15`, the port latches and `$FF8920`/`$FF8921`; the
  Controllers row owns the port *functions*, not the latches; the SCU row drops `$FF8921`.
- `crossings.md`: the sound word rate is **1 000 words/frame at 50 kHz stereo**, not "1 001"; the
  1 001 was the 20.032 ms arithmetic, and the model's frame is 20.000 ms.
- `scheduler.md:174`: Sound's deadlines are the four of §6.1, not "FIFO underflow, `*SINT` frame end";
  ADR 0008 §5's `nextDeadline` list carries the same dated correction.
- `validation.md` D2: the counter is the GSTMCU's, and "1 000 bytes" becomes 1 000 words (2 000 bytes
  in stereo); the test is #26's, not #10's.
- ADR 0016's seam row: Machine = generation **and mix**; Emulator = resample and capture.

## 8. The gate

### 8.1 D2 — the counter

The acceptance test of #26: with a DMA frame playing at the top rate, the SCU's sound address counter
advances **1 002.93 words a colour frame, 5 014.64 over five**, with no drift — the fraction is carried,
not dropped. The test is joint — Sound's `SREQ` and FIFO demand drive the SCU's counter — and it is the
only row that proves the requester and the memory slot agree. The byte count at 50 066 Hz stereo is
2 005.9 a frame; the count is the sample/word count, and the design corrects the ticket's "bytes" wording.

> **Restated — 2026-12-08 (#184).** This section's figure was **5 008 words over five frames, 1 001.6 a
> frame** — the numbers ADR 0001's idealised 8 MHz gives (641 024 × 5 ÷ 640), which #173 made the bar. The
> board's divider is `SCLK ÷ 160 = 50 066 Hz`, whose period is 639.16 ticks and divides neither the second nor
> the frame, so the count is **1 002.93 a frame and 5 014.64 over five**, carried by the accumulator
> (`SampleRate.TicksFor`) and asserted in `check-sound`'s divider rows against the closed form
> ⌈(T + 1) × 8 010 613 ÷ (32 000 000 × divisor)⌉ − 1 rather than against a round number. The bar's other half
> is unchanged: the counter's walk against the fetches, the FIFO's lookahead and no drift.

### 8.2 `check-sound` — the per-part rows, and the witness

The owner's ruling is D2 **plus a `check-sound` row per part, with a witness**:

| part | rows |
|---|---|
| PSG | tone/noise/envelope period arithmetic against §3.2; the register readback; the ports and pull-ups |
| requester | `SREQ` = not-full; a 4-word refill; `SLOAD` on the rising edge; the byte split high-first; the held-latch underrun |
| divider | the four rates from `SCLK`; the word counts of §4.2 |
| Microwire | the 11-bit frame, the mask rotation, the abort, the 11 µs latch and the 16 µs read-back |
| LMC | the eight functions (six wired), the volume/fader ladder, the 100 dB mute, the 6.8 nF tone corners, the selector/DMA mix — the datasheet values of §5.3 |
| block | the raster's count (5 008 colour, 3 507 mono, #184), the stamp, the frame snapshot, the mono/stereo split |

Every row is derived from the design's own arithmetic, not from an emulator. Hatari stays the mix
cross-check (#155), never the gate's oracle.

### 8.2b A disk that plays a tone — the row nobody could take (#252)

Every row above is **silent**: they grade a chip, not a sound, and M1's sixth region ("tones from a
title, the slider's gain, no clicks") and #233's listening half ("a tone in pitch for a minute") could
be taken by nobody — not by a session, not by the owner with one of his own disks, because the only
audible path EmuTOS has is the IKBD's key click and no chip here models it.

`scripts/make-tone-disk.py` is that witness: a 720 KB image whose sector 0 sums to `$1234` (the one
thing that makes TOS jump into it, `bios/blkdev.c`'s `bootcheck`), programs tone A on the PSG and spins.

- **The pitch is the model's own clock**: 2 MHz ÷ 16 = 125 kHz of tone clock, so `N = 125 000 / 440 = 284`
  (`$1C`/`$01`) is 440.14 Hz. The ticket as filed said `$8A2` = 2210, which is 56.6 Hz — a row written
  from that number would grade a tone two octaves and a fifth low.
- **The guest writes no Microwire word at all** (#291's fix, 2026-12-12): the BIOS opens the LMC1992
  itself now that `$FF8941` faults, so the tone reaches the mix because the machine reads as an STE and
  not because the disk un-muted it. The disk carried the mask and the six registers `lmc1992_init` writes
  until #291; that half is gone, the sector's parse asserts zero word writes, and the six LMC frames the
  boot lands are TOS's own.
- **`check-tone` grades it without ears**: the door (the checksum and the four PSG writes read out of the
  sector), the machine (TOS read the sector into its own boot buffer at frame 312 and entered it at 313,
  and the register file answers the guest's period), and the **period, not the amplitude** — the
  committed 250 kHz block's square wave has its toggles `N` entries apart (284.00 measured, 440.14 Hz).
  A DC offset passes `peak > 0` and has no crossings at all, which is why the row reads the distance
  between them.

### 8.3 The pair the frame wake moves (#160)

> **Measured — 2026-12-05 (#160).** The block's only cost on the boot is its frame wake, and it moves
> `run.digest` **alone**. A 1400-frame Debug boot of the parent (`a350fac`, origin/main) and of the
> #160 tip (`5dfcabd`), same image, same host:
>
> | reading | parent | #160 |
> |---|---|---|
> | `run.stream` | `39b7a60b…` | `39b7a60b…` (identical) |
> | `run.digest` | `d96821e9…` | `0eb8eb6f…` |
> | `instructions` | 6 203 510 | 6 203 510 |
> | `frames_to_desktop` | 787 | 787 |
> | `bus_cycles` | 14 730 748 | 14 730 748 |
> | `pops_per_frame` | 39 077.2 | 39 077.2 |
>
> The cause is isolated, not inferred: suppressing only the chip's frame-boundary wake returns the
> parent's digest **byte for byte** (27499fc1… on the 300-frame boot), with the stream and the counts
> unchanged — the fold counts batches, and a wake that appends no record is one empty batch a frame.
> **The bar in `scripts/cpu-shape-check.sh` was still #157's pair** (`78e5823b…` / `040b1316…`) while
> main's own boot read `d96821e9…` / `39b7a60b…` — moved by **#158** (this line said #162 until
> 2026-12-05; #158's closing comment on #156 quotes the pair, and #170's record restates it for the tree
> #162 landed on) and recorded by #170 without a re-cut. #160 moves it a second time — `0eb8eb6f…`, the
> digest growing 21 790 369 → **21 790 811** words (+442 empty batches over 1 400 frames). **The owner
> blessed it on 2026-12-05** (*"bless the folds"*): the constants are re-cut as `0eb8eb6f…` /
> `39b7a60b…`, with #158's step named in the same paragraph so a later session can tell the two movements
> apart (#171, closed).
>
> **#161 moved nothing.** The frame snapshot's two committed copies (477 120 bytes of picture, 20 000 of
> block, a frame) and the requester's frame-boundary date append no record on a boot that never sounds: a
> 1 400-frame Debug boot on `161-wiring` reads `digest_sha256=0eb8eb6f…`, `stream_sha256=39b7a60b…`,
> instructions 6 203 510, desktop 787, bus 14 730 748, pops 39 077.2 — the blessed pair, byte for byte
> (`runs/20261206T081623Z/boot/run.state`). That is this section's fourth reading: **on a boot that never
> sounds**, the copies append no record and the new `min(sample, boundary)` date arms nothing the old
> `_nextSample` date did not — so the pair cannot move, and it is quoted rather than assumed because both
> changes sit in the chips' own paths.
>
> **#173 moved it, and the owner blessed that too.** The frame is now the GSTMCU's VBL period — 313 lines =
> 641 024 ticks — where this section's pairs were measured on ADR 0001's 640 000; every frame-stamped
> instant moves, and both files move together. `main`'s tree before it (`998610ee…` / `e2b4fd2b…` — #177's
> pair, desktop 787, 6 203 508 instructions, 14 730 751 bus cycles) against **`6ab0d3ca…` / `7e1efb50…`**,
> desktop **786**, **6 207 381** instructions, **14 740 074** bus cycles, 39 142.8 pops a frame
> (`runs/20261206T225032Z`). The bar in `scripts/cpu-shape-check.sh` carries the same paragraph; the
> witness goldens were re-blessed with it too.

> **Measured — 2026-12-08 (#184). The two tubes moved apart, and the colour one did not move at all.** The
> block now commits on the raster's frame, so the colour boot's block wake is the same instant it always was
> (that raster's frame *is* `Ticks.Frame`) and its pair is **byte-identical**: `6ab0d3ca…` / `7e1efb50…`,
> desktop 786, 6 207 381 instructions, 21 803 865 batches — the parent tip `f185c43`'s pair and this tree's,
> on the same 1 400-frame Debug boot. The mono boot is where the schedule changed, and it moved **the digest
> alone**:
>
> | reading | `f185c43` (parent) | #184 |
> |---|---|---|
> | `run.stream` | `914d81a2…` | `914d81a2…` (identical) |
> | `run.digest` | `bc8a5a3e…` | `3497941d…` |
> | `batches` | 25 369 322 | 25 368 587 |
> | `instructions` | 6 080 058 | 6 080 058 |
> | `bus_cycles` | 14 632 467 | 14 632 467 |
> | `frames_to_desktop` | 776 | 776 |
>
> The stream is byte-identical because the block appends no record: the movement is the *fold*, i.e. the wake
> dates the chip now holds (448 896-tick boundaries instead of 641 024's), and 735 fewer batches over 1 400
> frames is that arithmetic, not a behaviour change. Both boots' instructions, bus cycles and desktop frame
> are unchanged — a machine whose guest never plays sound cannot see the block. The bar's
> `EXPECT_MONO_DIGEST` is therefore the one constant this ticket moves, and it is the owner's to bless; the
> colour constants and both desktop frames stand.

## 9. What is not modelled

- **The DAC sample-and-hold and the reconstruction filter** — the Emulator's stage (#12); the block stops
  before the converter. The *resampling* is #184's and is built (§2.4: `TheST.Emulator/Audio/BlockResampler.cs`),
  as a type the device will drive — the device itself, and the analog tail after it, stay #12's.
- **The LMC1992's analog output stage and the phono jacks** — the host's.
- **The PSG's analog channel mix and the DC block** — the three-voice sum and its compression are the
  measured table inside the block (#424); the coupling capacitor that removes the block's DC level and
  the output stage before the phono jacks are the host's analog tail (#12).
- **Super Hi-Res** — there is no fourth resolution on this board (`research/ste-super-hires.md`).

## 10. What is still unknown

| question | state | falsifier |
|---|---|---|
| the FIFO's real depth | unknown; 4 words carried, 8/7 in the RTL | logic analyser on `SREQ`, pin 36, under an overrun frame |
| the STE's tone capacitors | 6.8 nF is the ST Magazine's statement; no net names C2/C3 | F1: the treble sweep's −6 dB point (5.87 kHz vs 4.65) |
| the PSG/DMA relative level and polarity | not specified; Hatari's byte × 48 (3/4 of a voice through the table and the low-pass) and its DMA negation are T3 (#424) | F4: a phase-coherent PSG+DMA mono sum |
| the tone network's slope | two breakpoints 5.9× apart against a one-pole shelf's 4× | F1: the 3.4 kHz one-pole outcome |
| 1 Mbit/s against the datasheet's 500 kHz | the machine wins; the datasheet's own row is `disputed` | F5: a scope on `MWK` during one `$07FF` transfer |
| the DMA sum's injection point | the article's SELECT OUT → SELECT IN, no pin | board continuity |
| the PSG's noise polynomial | inferred from the working implementations (17-stage, taps 17/14) | a datasheet that states it, or a scope on the noise pin |
| the block's host presentation | #12; the stamp is this design's | frame N's audio played with frame N's video |

## 11. Sources

- `research/gst-shifter-implementation.md` — §3.7 the sound side, §4.5 one DMA-sound word, §4.6 one
  Microwire transfer, §6 row 7, §8 the unknown depth.
- `research/gstmcu-silicon-implementation.md` — §4 the sound counters and the memo's four sentences,
  §5.2 the line's slot table, §8 the unmeasured depth.
- `research/standard-parts-implementation.md` — §6 the YM2149: clock, pin table, formulas, bus, ports.
- `research/lmc1992-implementation.md` — the LMC1992 datasheet read (#155): the eight functions, the
  6-bit 2 dB volume ladder, the two-register mute, the 6.8 nF tone corners, the selector/DMA mix, the
  Hatari comparison and the F1–F5 falsifiers.
- `research/ste-super-hires.md` — §3 the Microwire link; no fourth resolution.
- `research/memory-bus-slots.md` — the 4-word figure is Steem's, `inferred`.
- `hatari/src/dmaSnd.c`, `hatari/src/sound.c` — the working FIFO/LMC model and the 250 kHz PSG core,
  read-only.
- `steemsse-V4.2.0_R10/steem/headers/shifter.h`, `mmu.cpp` — the 4-word FIFO.
- `gyurco/gstmcu` `hdl/gstshifter.v` — the depth-8 reconstruction, the Microwire state machine.
- `design/subsystems-spec.md`, `design/virtual-chips.md` §4, `design/crossings.md` §2,
  `design/scheduler.md`, ADR 0001, ADR 0008, ADR 0011, ADR 0016, ADR 0018.
