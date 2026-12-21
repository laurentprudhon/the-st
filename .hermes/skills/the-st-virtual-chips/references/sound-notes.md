# Sound — the PSG, the requester and the Microwire link

Dossier for the sound-chip work. The studies named at the end are the evidence; read the newest one first,
because a dated `Correction —` block in a study routinely overturns the design prose a ticket quotes.

## Ownership boundary (settled)

- **Counters and fetch: the System Control Unit (GSTMCU).** `SCNTL` `$FF8901`, base `$FF8903/05/07`, count
  `$FF8909/0B/0D` (read-only), top `$FF890F/11/13`. The frame boundary is `count == top`; base/top are a
  pending pair latched at the boundary; sound off holds the boundary condition; `SINT` is a 480 ns pulse
  pair. The SCU campaign built this side.
- **Requester: U401 physically, Sound by timeline.** `SREQ` (pin 36), `SLOAD` (pin 37), the word FIFO and
  the byte split on `SD0–SD7`. `SREQ` is a level (“not full”); a word is latched on the **rising edge of
  `SLOAD`**; the SCU serves up to four words back to back in blanking (ADR 0011).
- **Microwire + LMC1992: pins on U401, logic and registers Sound's.** `$FF8922` data, `$FF8924` mask;
  `*MWE`/`MWD`/`MWK` are the serial link. The LMC1992 is a member of Sound, so there is no new crossing.
- **SAMPMOD `$FF8920`/`$FF8921` is Sound's**, decoded through the SCU's `SNDCS` page; the Shifter's local
  decode in the RTL is a physical fact, not a second owner, and no Video → Sound crossing is needed. It is
  16-bit at `$FF8920`, `$FF8921` its byte; bits 0–1 the rate, bit 7 mono/stereo. The SCU row's `$FF8921`
  is corrected.
- **The DMA controller (U300) has no sound pin, no `SREQ`/`SLOAD` and no audio clock.** Do not put the
  counters there; that premise in an older ticket is stale.
- **The rule behind the split: a counter lives with the clock that advances it.** The PSG's tone, noise and
  envelope counters run on the PSG's 2 MHz, so they are Sound's; the sound DMA address counter steps on the
  **granted memory slot**, so it is the SCU's. A counter never moves with the subsystem it serves.

## PSG (YM2149)

- **Clock 2 MHz from the GSTMCU's `CLK2`**, not `SCLK/4`; `SEL` is open, so no divide by two. 2 MHz is the
  part's maximum with `SEL` high; 125 kHz is exactly 2 MHz / 16.
- **Registers R0–R15:** tone A/B/C periods 12-bit (8 fine + 4 coarse), noise 5-bit, mixer and port
  directions in R7, channel levels R8–RA, envelope period 16-bit in RB/RC, shape in RD, port data RE/RF.
- **Formulas:** `fT = fM/(16·TP)`, `fN = fM/(16·NP)`, `fE = fM/(256·EP)`; the envelope counter runs at
  `32·fE`, so one step is `EP/250 000` s. Shapes: CONT, ATT, ALT, HOLD.
- **Bus:** `SNDCS` = `BC1`, `SNDIR` = `BDIR`, `BC2` tied high. The select is held until the next address;
  write `tDW` 300 ns, read `tDA` 400 ns, release to high-Z within 100 ns. The select/data pair is the
  machine's whole PSG interface.
- **Ports:** A carries `IOA0` side select, `IOA1`/`IOA2` drive selects, `IOA3`/`IOA4` RTS/DTR, `IOA5`
  STROBE, `IOA6` GPO, `IOA7` n/c; B is the printer data bus. Unwritten ports read `$FF` (pull-ups).
  **R7 bit 6 is the port A direction (IOA), bit 7 the port B direction (IOB)** — the YM2149 datasheet
  and Steem (`BIT_6` gates `PORTA` writes/read-back); swapping them makes R7=`$40` an input and `$80` an
  output. Hatari ignores R7 direction for its port-A side effects, so it cannot arbitrate an input case;
  Steem and the datasheet can.
  **Sound owns the whole register file and the latches, including R14/R15; Controllers owns only the pin
  functions** — the drive selects, the printer, RTS/DTR. Disk reads `Sound.PortA`; a split of R14/R15
  would give R7 two owners.
- **`$FF8800` answers the selected register (masked after a select, the last unmasked data byte after a
  write); the data port `$FF8802` and the odd aliases `$FF8801`/`$FF8803` read `$FF`.** Both oracles answer
  `$FF` on the data port and odd aliases (Hatari `PSG_ff880x_ReadByte`; Steem only answers when
  `!(ad_byte & 2)`), and the ROM shadows the port-A latch through `$FF8800` (`PSG->control = PSG_PORT_A;
  old_a = PSG->control;`), so the address-mode read-back is required while the data port stays a write port.
  The standard-parts study's §6.4 row ("the data port never answers the selected register") agrees with both
  oracles.
- **Select is a full 8-bit byte, not a 4-bit index:** a select >= 16 is stored, ignores data writes, and
  reads `$FF` from `$FF8800` (both oracles; Hatari's `PSG_Set_SelectRegister` comment cites real ST tests).
  Do not mask with `& 0x0F` — that aliases `$10` onto R0.
- **The read latch is not the masked register:** after a data write, until the select changes, `$FF8800`
  returns the *unmasked* byte last written (Hatari `PSGRegisterReadData = val`, Steem `psg_reg_data =
  hibyte`); selecting the register again returns the masked stored value.
- **The noise LFSR's polynomial is not in the PSG study.** The 17-stage, taps 17/14 sequence is
  `inferred` from the working implementations (`hatari/src/sound.c:971`); a real-STE noise capture settles
  it.
- **`$FF9200` is not the Microwire.** It is Controllers' port block; the Microwire is
  `$FF8922`/`$FF8924`, and the old study's "Microwire at `$FF9200`" row is the pre-move label.

### The part as the model carries it (built from the section above)

- **Each register holds only its implemented bits** — tone 12 (eight fine, four coarse), noise 5, a level 5
  (bit 4 the envelope mode, bits 0–3 the fixed level), envelope period 16, shape 4 — so a `$FF` write reads
  back masked. `R7` is the one full byte: top two bits the port directions, middle six the mixer, so masking it
  to `$3F` (as one oracle does) would lose both directions.
- **The counters count up and compare after the increment.** A period written mid-phase therefore extends the
  phase (new period above the count) or restarts it at the next 250 kHz step (below it), with no special case,
  and `TP`/`NP`/`EP` = 0 behave as 1 for the same reason. This is measured on hardware (Hatari's header says so
  in as many words); the datasheet describes a countdown.
- **The envelope is one rule over three 32-step blocks**, and the sixteen shape codes fall out of it: block 0 is
  the ramp `ATT` names (0→31, or 31→0); `CONT` low leaves both later blocks flat at 0; `CONT` with `ALT` low
  repeats block 0, or holds at the ramp's *end* when `HOLD` is set; `CONT` with `ALT` high reverses the ramp for
  block 1 and repeats block 0 for block 2, or holds at the ramp's *start* when `HOLD` is set. Positions run
  0…31 once and then loop 32…95 (blocks 1 and 2 repeat) — not a 96-step cycle, so "position 0" is reachable
  only in the first pass and a check that aligns on it must sample before the wrap.
- **A write to `RD` restarts the envelope** — position and counter both — which is what the sync-buzzer effects
  rely on; measured, not a datasheet sentence.
- **The reset is a declared seed, not a datasheet fact**: both oracles zero the sixteen-register array then
  set **R14/port A to `$FF`** (no drive selected, side 0); `R7 = 0` makes both ports inputs. The model now
  seeds R14 to `$FF` (`ResetPsg`), so `$FF8800` after selecting R14 reads `$FF` at reset; R15 and the rest
  keep the all-zero declared seed. The board test that settles R15/other registers is still open (hold
  `RESET`, release, read `R0`–`R15` and both ports).
- **The seam the next stages consume**: `Register(offset, value, isWrite, instant)` for `$FF8800`/`$FF8802`
  and a separate `Page(offset, value, isWrite)` for the rest of the `SNDCS` page — **two faces, never one
  register file**, because `$FF8900` is the SCU's page, `$FF8920`/`$FF8922`/`$FF8924` are Sound's and `$FF9200`
  is Controllers'; plus `Advance(instant)`, which moves every counter to the instant in whole 250 kHz steps and
  leaves the remainder pending. The register call advances itself, so a caller that samples between accesses
  calls `Advance` with the instant it observed and never with an earlier one (an earlier instant is dropped, not
  rejected — a silent no-op reads as a model that stopped counting).

## SAMPMOD and the Microwire registers through the CPU

- **SAMPMOD stores only bits 0–1 and 7 (`& 0x83`)** — Steem's `SoundSetMode` and `design/sound-path.md`
  §5.3; Hatari's `& 0x8f` wrongly preserves bits 2–3. The register is 16-bit at `$FF8920` with its active
  byte at `$FF8921`; the high byte is unused and its read value is open (Hatari/ours `$00`, Steem `$FF`).
- **U401 has no UDS/LDS pins and no A0** (pin symbol: A1–A6, CS, R/W). It cannot distinguish `$FF8920`
  from `$FF8921`, nor `$FF8922` from `$FF8923`, and the 68000 puts a byte write on both halves of the data
  bus. So byte writes to `$FF8920`/`$FF8921` both set the mode to `(byte & 0x83)`, and byte writes to
  Microwire data/mask duplicate the byte across the 16-bit register (`$ABAB`/`$EFEF`, Steem's model);
  Hatari's byte-shadow partial update (`$AB00`, `$ABEF` …) is the wrong shape for this part. The model now
  duplicates byte writes (`written * 0x0101`) and lane-selects byte reads (even = high half, odd = low
  half); `$FF8920` even byte reads `$00` (Hatari-right; Steem `$FF` stays an open split). On a part *with*
  UDS/LDS the lane law in `io-byte-lanes.md` applies.
- **Microwire during a transfer:** the data register read-back is `word << k` in both oracles (the physical
  left-shifting register), while the mask is rotated left by k; the model now returns `_mwWord << bits`
  (`0` at 16 bits). A data write while shifting is ignored by Hatari and denied by Steem (Steem's 576-tick
  window is its own "hack, TODO" past the 512-tick shift; Hatari accepts after 512); the model now ignores
  a data write while busy (`_mwStart >= 0`) rather than restarting. A **mask** write while shifting aborts
  and clears the mask in our model per the GST Shifter study §4.6/reconstruction's Systematic Error note;
  both oracles ignore/deny it — this is the one Microwire corner where the study, not the oracles, is the
  authority. Byte writes to data/mask follow the U401 duplicate rule above.

## DMA sound and its page through the CPU

- **The sound page decodes 64 bytes: `$FF8900–$FF893F`.** Both oracles bound it there (Steem `ior.cpp` /
  `iow.cpp` bus-errors `ad_byte > 0x3e`; Hatari `ioMemTabSTE` ends the void run at `$FF893F` and bus-errors
  from `$FF8940`); inside the window bytes with no read net return `$FF` (void), and stores inside the void
  run are ignored. The hardware-motivated TOS probe is `$FF8941` (outside the block) and bus-errors; do not
  generalise that one probe into “every hole in `$FF8900–$FF89FF` faults”. The model now decodes the
  64-byte window: non-register bytes inside answer `$FF` with stores ignored, and `$FF8940` and above fault
  on reads and stores.
- **SCNTL stores only bits 0–1 (`& 3`)** — both oracles; bits 2–3 reserved, 4–7 unused (memo). The word
  high byte at `$FF8900` is open (`$00` Hatari, `$FF` Steem); the model masks the store to `& 0x03` and
  answers `$00` at the `$FF8900` byte (Hatari-right; Steem `$FF` stays the open split).
- **Frame base/top are masked on write** (high byte `& 0x3F`, low byte `& 0xFE`, both oracles); the address
  is **22-bit byte / 21-bit word** (Steem `& 0x3FFFFE`, Hatari `DMA_MaskAddressHigh 0x3F`). A 21-bit *byte*
  mask (`0x1FFFFF`) drops address bit 21 and aliases base `$200000` to 0.
- **The count registers read the base while the channel is off** in both oracles (Hatari returns the base
  register; Steem reloads `uSoundFetchAd` on stop/off writes) — the memo's sound-off boundary condition
  makes values written before enable effective immediately. The model now answers the base while the
  channel is off and reloads its counter from a base/top write while off. Count writes are ignored.
- **A 68000 word cycle at an even hole + odd register decomposes into both bytes**: word reads at
  `$FF8902/04/06/08/0E/10/12` answer `$FF<odd byte>` in both oracles (Steem's `lobyte` + `$FF` high; Hatari's
  VoidRead + odd handler); word writes at `$FF8902` etc land the low byte in the odd register. The model
  now reads the word as `$FF<odd byte>` and applies the word write to the odd register (the `clr.w` case
  included).
- **Empty frame `base == top` with repeat=1** is verified on real STE by both oracles: the counter advances
  and no frame-end interrupt fires; the model now skips the boundary in that degenerate loop and keeps
  `SCNTL` `$03` with fetches advancing. With repeat=0 both oracles and the model stop immediately with no
  pulse.
- **SINT/GPIP7 while playing:** both oracles model XSINT high for the whole play level so GPIP7 reads `$7B`
  mid-frame; the April 1988 GSTMCU memo says SINT is high for 480 ns after the boundary and low otherwise,
  so our 15-tick pulse on GPIP7 (`$7B` during the pulse, `$FB` after) matches the memo and the oracles' level
  is a simplification. Mid-frame GPIP7 `$FB` is the memo's answer; do not “fix” it toward the oracles' `$7B`
  without a board measurement.

## Requester and sample clock

- **Rates:** 8 MHz `SCLK` divided by 160/320/640/1280 gives 50/25/12.5/6.25 kHz, i.e. 1000/500/250/125
  words per 20.000 ms model frame. **Superseded 2026-12-08 (#184, below)**: the model now carries the board's
  own rates (`SCLK ÷ 160…1 280` on 8 010 613 Hz, rational periods, the remainder carried). The rest of this
  bullet is the history of that trade. A crossings note that says "1 001/frame" is the 20.032 ms arithmetic;
  the model's frame is 20.000 ms, so 1 000 is the gate's figure — and that 20.000 ms is **ADR 0001's
  idealisation, not the silicon's period** (313 lines = 641 024 ticks; see "The frame, against the oracles").
- **FIFO depth: 4 words (settled).** Both reference emulators use four: Steem SSE
  `DIGITAL_SOUND_BUFFER_LEN = 4` (`shifter.h`) with `SREQ = SoundFifoIdx < 4 && SOUNDPLAY`, fetching up to
  four words at scanline; Hatari's `DMASND_FIFO_SIZE = 8` is **bytes** (four words), refilled whole on every
  HBL, and it models no `SREQ`/`SLOAD`. The only 8-**word** claim is the reconstruction's depth-8 ring; the
  Shifter study marks the real depth `unknown` (T3) and names a logic analyser on pin 36 as the only
  settlement. Four is the model's number because it fills one grant and lets `SREQ` deassert, giving
  refresh the rest of the blanking slots.
- **`SREQ`** asserts when the FIFO is not full. The SCU answers in the first blanking internal slot, up to
  four words back to back, never inside a display window; four words at the top rate is 1.25 lines, so
  refills cannot exceed one per line.
- **Byte split:** each 16-bit word leaves as two bytes, high byte first, on `SD0–SD7`, each captured by its
  own `74F374` from its own strobe; the two `DAC0802`s get one channel each. The split is arithmetic; the
  **block entry** is the state.

## Committed block and run grain (settled)

- **Sound commits a per-frame stereo PCM block** — the audio analogue of Video's screen, not a register log
  and not per-edge records. Grid: **250 kHz** (one entry per PSG tick, 4 µs), 16-bit signed stereo
  interleaved, 5,000 entries in a 20.000 ms frame; the 60/71 Hz modes carry a count. The block's header
  carries its **first machine instant and sample count**.
- **250 kHz is the PSG's own tick.** Hatari's PSG core runs at 250 kHz (YM clock / 8) and downsamples its
  internal buffer to the host rate; the fastest semantic edge is the envelope at 250 kHz, with tone and
  noise at 125 kHz. That is the block's grid, not a host rate.
- **The block is the final mix:** PSG and DMA mixed, with the LMC1992's volume/bass/treble/source mix applied
  inside Sound. The Emulator resamples and captures; the DAC sample-and-hold, the reconstruction filter and
  the resampling stay in that stage. Screen and block are published as **one frame snapshot**; the one-frame
  presentation latency is shared by both, and the timestamp makes the alignment testable.
- **Run grain: runs between external events.** Sound wakes on the next CPU access to its registers, the next
  `SREQ` transition, the next Microwire latch (~11 µs) and Shifter read-back (~16 µs), or the frame boundary;
  it fills the block in a loop up to that instant, then suspends. The PSG counters and the DMA sample clock
  are arithmetic inside the run; the block is state, so nothing is logged per entry. A mid-frame register
  write must suspend the run — filling past it would use the old value.
- The scheduler's old "FIFO underflow deadline, `*SINT` frame end" is stale: the underflow is internal (it
  produces zeros, no wire), and `*SINT` is the SCU's; the four deadlines above replace it.

### The block, as built (#160, 2026-12-05)

- **`Sound.Block`** (interleaved `L`/`R` `short`s, 5 000 entries), **`BlockFirstTick`** (the last
  *completed* frame's first tick, −1 until one ends), `BlockCount`, `BlockCompletions`,
  `BlockEntriesFilled`, `ChannelGain(ch)`. Filled in `AdvanceBlock`: one entry a 250 kHz step, the
  requester drained to that step's instant **before** the entry is mixed; a *quiet* chip (no level, no
  latch, stopped, filter at rest) clears the span and takes the counters in one division each.
- **The units — the block's declared choice, not the YM2149's level curve.** One PSG level 512 in the
  16-bit sample, one DAC byte 256, the DMA at **3/4 and negated** (Hatari's T3 — limitations P10, F4).
  `psg = Σ ±level`; the selector gates the PSG only. Both factors are model units: Hatari's measured PSG
  output is the nonlinear `volumetable_original` (Steem's `psg_flat_volume_level[16]`), and its DMA mix has
  a low-pass gain 4 and a second `/4`, so its effective DMA is byte × 48, not the model's byte × 192. See
  "The level curve against the oracles" below before reading either as the hardware's mixed level.
- **The mix's gain**: master + fader in dB as one Q16 gain per channel (left = the left front fader,
  function 5!), with the datasheet's −1.0 dB at 0 dB; the 100 dB mute falls out of volume −80 + `OPEN`,
  and the DMA's path keeps its 80 dB.
- **The tone**: Hatari's first-order low × high shelf, one biquad in Q16 at the 6.8 nF **inflection**
  corners (142.6 / 10 176.1 Hz), **bypassed at code 6**. The Q16 bias puts a +12 dB DC shelf at 12.17 dB.
- **The frame boundary is the coroutine's fourth event**, so a silent chip still turns the block over —
  and that wake moves `run.digest` alone (stream identical, every count identical; `design/sound-path.md`
  §8.3). Any chip that must publish per frame costs one empty batch a frame; ask for the re-bless.
- **Two defects the mix found**: `ChannelHigh`'s polarity (see the skill's pitfall) and the block's left
  channel paired with the *right* front fader.

### The block follows the raster, and the board's rates (#184, 2026-12-08)

- **The block commits on the raster's frame, not `Ticks.Frame`**: `SystemControlUnit.RasterNow.LineTicks × Lines`
  with the origin from `FrameStart` — **5 008 entries** colour, **3 507** mono. `Sound` takes the System Control
  Unit in its constructor (a part built outside a machine has no raster and never turns a block over), and the
  snapshot's `NamesSameFrame` becomes a comparison of two instruments instead of a coincidence, on both tubes.
  `BlockEntries` stays 5 008 because it is the widest raster's — the buffers are sized to it and the header
  carries the count.
- **A predicted boundary is only a prediction.** Remember the origin last seen and re-read `FrameStart` each
  wake; three cases are *not* a re-timing and must not adopt — the origin is where the block already starts, it
  is where the block ends (the ordinary wrap the fill is about to publish), or it lies entirely behind the block
  (a bench advancing the chip ahead of the machine). Anything else is a mid-frame `$FF8260` writing a new
  raster: adopt the origin, run the counters over the gap **without writing an entry** (those steps belong to
  no frame the picture names), and set the fill to the elapsed entries. Jumping the chip's clock forward loses
  the counters' steps; publishing at a non-origin tick leaves the two stamps a whole frame apart for ever, on
  every later frame — the failure reads as "the picture and the block disagree" and never as a code error.
- **The rates are the board's**: `SCLK ÷ 160/320/640/1 280` = 50 066 / 25 033 / 12 517 / 6 258 Hz, periods as the
  rational `(32 000 000 × divisor) ÷ 8 010 613` (639.16 ticks at the top rate), carried exactly by
  `SampleRate.TicksFor(count, ref remainder)` — the MFP crystal's mechanism. 1 002.93 words a frame, no
  aggregate exact. A held byte's run is then the floor or the ceiling of 4.993 / 9.987 / 19.974 / 39.947
  entries, and the *span* is what a row asserts.
- **The grain does not move**: the PSG takes `CLK2` (2.005312 MHz on the board, 2.000000 in the model), so its
  grain stays 250 kHz and the block's grid stays 128 ticks. `SCLK ÷ 32 = 250 331 Hz` is neither clock — a
  ticket that asks for it is conflating the two crystals, and the book's 0.265 % PSG row still stands.
- **The host seam** is `TheST.Emulator/Audio/BlockResampler`: Hatari's `FreqRatio = ((int64_t)rate << 32) /
  nAudioFrequency`, linear between two entries (nearest folds every PSG edge above 22 kHz back), a ring a frame
  deep, and a slow host's overrun **dropped, resynchronised and counted** (`Drops`, `DroppedSamples`,
  `LastDrop` with the block's tick). Its witness is `check-resampler`, which needs no machine and runs in both
  configurations.

### The frame, against the oracles — one clock, or two

Both vendored emulators define a frame as the **VBL period** and clock the sound off the line, so neither has
a second grid to drift against:

- **Hatari**: `ATARI_STF_CYCLES_PER_VBL_PAL 160256 /* 512 cycles * 313 lines */` and `…_HI 112224 /* 224
  cycles * 501 lines */` (`src/clocks_timings.c`), with `CYCLES_PER_LINE_50HZ 512` / `_71HZ 224`
  (`includes/video.h`). The DMA sound has no frame of its own: `DmaSnd_STE_HBL_Update` (`dmaSnd.c`) refills the
  FIFO on every HBL, called from `video.c` right after `Video_EndHBL()`; its own comment says the precise VBL
  rates are needed "to synchronize cpu and dma sound (as they both use 2 different clocks)".
- **Steem**: `GLU_PAL_SCANLINES 313`, `GLU_MONO_SCANLINES 501` (`headers/parameters.h`), with `glue.cpp`'s
  comment "At 50hz, the ST displays 313 lines every frame, instead of 312.5 like in the PAL standard";
  `SoundVBL` writes one buffer per VBL (`((sound_freq/50)+1)` samples per channel, `sound.cpp`), consumed a
  scanline at a time by the DMA channel.

So a model that carries the block on 5 000 × 128 = 640 000 keeps ADR 0001's **idealisation** (20.000 ms,
integral sample counts) while the raster completes on the silicon's 641 024; a frame on the VBL period carries
**5 008** entries exactly at 250 kHz, and D2's count at 50 kHz becomes the hardware's 1 001.6 words a frame.
Adopting it moves `Ticks.Frame`, every `frames_*` figure and the boot pair — the owner's bless, asked with
both pairs; and mono is a third period (501 × 224 clocks), never this one resized.

## The level curve against the oracles

Comparing a rendered 48 kHz capture is a three-step measurement, and raw RMS is the wrong first step:

1. **Align the first sound and remove DC.** PSG level-DAC leaves a large positive DC in the block
   (~+7 800 on Gods, ~+4 400 on Xenon II in the 16-bit sample). It is expected; Hatari's
   `Subsonic_IIR_HPF` removes it and the host's browser output is AC-coupled. A 20 ms moving-average
   high-pass (or the host's own HPF) before RMS is required: raw RMS makes the model look louder even
   where its AC level is 0.80× Hatari's.
2. **Measure 5 s RMS windows after the first sound.** The notes will match; the level curve is the
   difference.
3. **Read the mix source before naming a defect.** The rendered level is downstream of the PSG volume
   table and the DMA gain; the sample-rate constant is not the level.

Findings that belong to the model's declared units, not to the hardware's mix:

- **The PSG level is linear in the model (`PsgUnit = 512`, `psg += ±level`); the oracles' measured output
  is strongly nonlinear.** Hatari `src/sound.c` uses `volumetable_original[16][16][16]` (measured, 16 level
  by 3 voice; `YM_TABLE_MIXING` is the default), `src/sound.c` `YM2149_Normalise_5bit_Table`; Steem
  `steem/psg.cpp` `psg_flat_volume_level[16] = {0,4,8,12,17,24,35,48,69,95,139,191,287,407,648,1000}`.
  The linear model is louder than the measured table at low levels and quieter at high levels: measured
  on two PSG level-DAC games (tone disabled; `Sound.SampleMode=0x00`, `Playing=false`, `Fifo=0`,
  `LeftLatch=RightLatch=0`), the model/Hatari RMS ratio was `1.07–1.34×` at fixed levels 2–11 and
  `0.80–0.84×` at levels 12–14, while the note content matched. `design/emulator-limitations.md` P10
  records the relative level but not the nonlinear table.
- **The DMA is 4× Hatari's effective level.** `Sound.cs` computes
  `−((sbyte)latch * 256 * 3) / 4 = −byte × 192`; Hatari `src/dmaSnd.c` computes
  `dma.FrameLeft * -((256*3/4)/4)/4` with `DmaSnd_LowPassFilterLeft/Right` returning the input at gain 4
  (`src/dmaSnd.c`), so the effective is `−byte × 48`. The model's `/4` counts the STe YM table once; the
  low-pass filter's compensating `/4` is missing. The measured windows above had no DMA playing; this is
  the DMA voice-sample path, independent of the level-DAC music.
- **Capture recipe.** Run Hatari in real time with
  `SDL_AUDIODRIVER=disk SDL_DISKAUDIOFILE=<raw> --sound 48000 --run-vbls <frames>`; do **not** pass
  `--benchmark` (it prints "Your system is too slow, some sound samples were not correctly emulated" and
  drops samples). The disk driver writes raw S16LE stereo; convert with
  `ffmpeg -f s16le -ar 48000 -ac 2 -i <raw> out.wav`. The model side is `Sound.Block` through
  `BlockResampler(48000)`. If Hatari is built from source with SDL2 built from source, configure SDL2
  with `SDL_JOYSTICK` enabled (SDL_HAPTIC requires it).

## Microwire / LMC1992

- Writing `$FF8922` starts a **16-bit shift at 1 Mbit/s** (one bit per eight `SCLK` ticks); `$FF8924` is a
  rotating mask; a mask write during a transfer **aborts** it; the mask reading back is completion.
- The documented message is **11 bits**: `10` select + 3-bit function + 6-bit data, MSB first, data valid on
  the rising clock, **latched atomically when ENABLE goes high**. Surplus bits are legal — the last nine bits
  before ENABLE are used. **The LMC has no read path**: `$FF8922`/`$FF8924` are Sound's registers, not the
  part's; the mask read-back is the Shifter's, and it has no counterpart in the datasheet.
- **Timing is two instants, not one.** The shift runs 16 bit-times (16 µs), when the mask returns to the CPU;
  the mask lets eleven clocks leave, so the LMC latches its frame at about **11 µs**. Model one start and one
  completion per transfer, never a per-bit schedule; the LMC registers change at the latch, the CPU's poll
  answers at the read-back.

### The part (datasheet TL/H/10789, read by the LMC study)

- **Eight functions, not six:** 0 input select, 1 bass, 2 treble, 3 master volume, 4 right front fader,
  5 left front fader, 6/7 right/left rear fader. On the STE only the front outputs reach the RCA jacks, so
  6/7 are unused; Atari's "right volume"/"left volume" are the front faders.
- **Volume:** 6 bits, 2 dB/step, 0 = −80 dB, 40 = 0 dB, codes 41–63 undefined; absolute gain at the 0 dB
  setting is **−1.0 dB**. **Faders:** 5 bits, 2 dB/step, 0 = −40 dB, 20 = 0 dB; master + fader add in dB.
- **Mute is a recipe, not a code:** volume at −80 dB **and** selector `OPEN` gives 100 dB.
- **Tone:** ±12 dB in 2 dB steps, 13 levels, code 6 flat; two breakpoints per band. With the STE's
  **6.8 nF**: bass inflection 142.6 Hz / turnover 845 Hz, treble inflection 10.18 kHz / turnover 1.65 kHz.
  The datasheet's 8.2 nF numbers are its evaluation circuit, not the board's.
- **Mixing gates the PSG only.** The YM2149 is selector input 1; the DMA DACs are summed **after** the
  selector at SELECT OUT → SELECT IN, so 0/2/3 cut the PSG and 1 passes it. The DMA path gets tone and volume
  but no selector attenuation.
- **Hatari as the test:** its tone corners are the datasheet's *inflection* frequencies at 8.2 nF, called
  "turnover" — 17–21 % low on the STE. Its volume ladder is right but lacks the −1.0 dB insertion loss and
  the 100 dB mute; its mixing architecture is right; its 3/4 DMA level and DMA negation are T3 calibration.
- **1 Mbit/s against the datasheet's 500 kHz:** the machine runs the part at twice its rated clock; the
  datasheet's own row ("1.0 typ / 0.5 max") is `disputed`; a scope on `MWK` is the settlement.
- The LMC's volume/tone/mix is **inside Sound** (the block is the final mix); only the DAC, the filters and
  the resampling are the host's.

## What stays outside

- The `SINT` record and its two Timer subscriptions (the SCU's).
- The DAC sample-and-hold, the reconstruction filters and the resampling (the Emulator's audio stage). The
  LMC1992's digital volume/tone/mix is inside Sound; only its transfer into the converter is outside.
- No Super Hi-Res: `MWE`/`MWD`/`MWK` are the Microwire link, not a memory-write path.

## Settled by the design grilling

- **Boundary:** a per-frame stereo block (not registers, not edges); final mix inside Sound; the Emulator
  resamples/captures; screen + block one frame snapshot with a machine timestamp and sample count.
- **Grid:** 250 kHz, 16-bit signed stereo interleaved, 5,000 entries per 20 ms frame, a count for other
  refresh rates.
- **FIFO:** 4 words; `SREQ` not full; one 4-word grant fills it.
- **Run grain:** runs between external events (CPU access, `SREQ` transition, Microwire latch/read-back,
  frame boundary); PSG counters and the sample clock are arithmetic inside the run.
- **PSG ports:** Sound owns R14/R15 and the latches; Controllers owns the pin functions.
- **SAMPMOD:** Sound's, decoded through `SNDCS`, no Video → Sound crossing.
- **LMC:** datasheet-first, Hatari as the test; the eight functions, the 6-bit 2 dB ladder, the
  two-register mute and the 6.8 nF tone corners above.

## Resolved — the LMC model's source of truth

- **Datasheet first, Hatari as the test** (the owner's ruling). The deliverable is
  `research/lmc1992-implementation.md`; its tables are the model's, and Hatari's are compared row by row.
- **What it settled:** eight functions, the 6-bit 2 dB volume ladder with −1.0 dB absolute, the 5-bit
  faders, the two-register 100 dB mute, the 6.8 nF tone corners, and the selector/DMA mix.
- **What stays open**, each with its falsifier in the study: the 6.8 nF is the ST Magazine's statement and
  no net names C2/C3 (F1, the treble sweep); the PSG/DMA relative level and polarity (F4); the tone
  network's slope (F1's 3.4 kHz one-pole outcome); 1 Mbit/s against 500 kHz (F5, `MWK`); the DMA sum's
  injection point.
- The stub answers and the D2 row remain build-time, not design questions.

## The page's holes, and the word at a register's base

A rule of the shape "every read in `$FF8900-$FF89FF` that reaches no net is `BERR`" faults the machine's own
boot, because the 68000 reads a **word** where a register lives: TOS 1.62's STE setup is `clr.w $FF8900`
(`bios/startup.S:536`), and `clr` is a read-modify-write — it reads `SCNTL` before it clears it. EmuTOS's
blessed boot stayed green while that build halted at frame 277 with 2 314 exceptions, so **grade a page with a
second OS**, never with the blessed one alone.

The repair is two-sided, and each half is the smallest that answers the hardware:

- the decode answers the **word at the register's base** (`AccessSoundChannel` gains `$FF8900` beside
  `$FF8901` — one byte register reached two ways), and
- the hole rule tests **span containment**, not address: an access whose own bytes lie inside a register's
  span answers; a single byte of a gap still faults. `$FF8941` (the Falcon's probe) is outside and still does.

Keep a positive row for the word read and move the holes list off it — 17 holes, 17 faults, and the row's
intent unchanged. EmuTOS's pair is unmoved by the correction (`2eb7e7e2… / 5c84df90…`), which is the
signature of a fix that only adds what the hardware answers.

## CPU-visible oracle suite

`tools/validation-harness/SoundOracleChecks.cs` (`check-sound-oracles`, registered in `Program.cs` and
`scripts/validate.sh`) drives `sound-oracle-probes.tsv` (fixed bus scripts across PSG, DMA, SAMPMOD,
Microwire and page holes) and `sound-oracle-scenarios.tsv` (timed/stateful Microwire shift, DMA stop/empty
frame, SINT/GPIP7, sample rates) through the CPU bus. Each row carries `hatari`, `steem`, `ours`, `verdict`,
`refs` and `note`; `ours` records the model's current law and a run prints every `DIFF`/`SPLIT` with its
verdict. Run it before changing sound semantics; a fix should update the `ours` column and the divergence
verdict, not silently drop a row. **PASS means the table is complete and self-consistent, not that the
model matches the oracles:** the deliberate `ours-right` rows (the memo's SINT pulse, the study's
mask-write abort), the `hatari-right` late-write timing and the open high-lane splits stay in the table;
tickets cover only rows whose verdict names the oracles/Steem as right and the model as wrong, and cite
the row ids as their witnesses. After the fix batch the remaining non-agree rows are only the deliberate
ones — `scn.mw.mask_during`, `scn.sint.gpip_while_playing`, `scn.sint.boundary_gpip` (`ours-right`),
`scn.mw.late_530` (`hatari-right`) and the open high-lane / unused-lane splits — and every fixed row's
`ours` cell and verdict travel in the same commits as its code. A corrected register law also retires the
older bus-path checks' literals (`check-scu-registers` asserted raw base/top readback and a zeroed stopped
counter): grep the harness for the register's address and update those expectations in the same ticket
commit, or the full gate reds on a check the oracle suite never touches.

## Reading the studies

- Newest first: `ls -lt research/*implementation*.md`.
- `search_files(pattern='YM2149|LMC1992|microwire|PSG|SREQ|FIFO|sample rate', path='research',
  file_glob='*-implementation*.md')`.
- `research/gst-shifter-implementation.md` §3.7 (the sound side), §4.5 (one DMA-sound word), §4.6 (one
  Microwire transfer); `research/gstmcu-silicon-implementation.md` §4 and §5.2 (counters and the slot
  timetable); `research/standard-parts-implementation.md` §6 (the YM2149);
  `research/dma-controller-implementation.md` §4.7 (why U300 is not in the path);
  `research/ste-super-hires.md` §3 (Microwire, not Super Hi-Res);
  `research/lmc1992-implementation.md` (the LMC1992 datasheet read, the Hatari comparison, F1–F5).
