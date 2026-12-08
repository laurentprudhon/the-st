# Sound commits a stereo block, and the Machine mixes it

Sound's output is not a wire per sample. It is a **stereo sample block** at 250 kHz — 5 000 entries a
20 ms frame, 16-bit signed, stamped with its first machine tick — written by the chip inside its own
run and read by the host. The PSG/DMA mix and the LMC1992's volume, bass, treble and source mix are
applied **inside the Machine**; the Emulator only resamples and captures, and the host only plays.
This is the audio counterpart of ADR 0012: Video commits a screen, Sound commits a block, and neither
appends a record per pixel or per sample.

**Status**: accepted (2026-12-02), on the owner's rulings during ticket #26's session — *"2. same as
video"*, *"ok with your recommendation"* (the final mix in the Machine), *"the audio blocks should be
transmitted to the host with a machine timestamp too"*, and *"ok"* to the design defaults. Ticket:
#26. Depends on ADR 0001 (one timebase), 0003 (independent timelines), 0008 (the run-ahead horizon,
anchors not samples), 0011 (the SCU owns the slot and the refill placement), 0012 (the Video
precedent) and 0016 (the seam table this ADR amends). The LMC's tables are #155's, landed as
`research/lmc1992-implementation.md`.

## Context

- A record per sample at 250 kHz is 250 000 records a second, five thousand a frame — the same order
  as the video pixel stream ADR 0012 refused, and two orders above the machine's crossing budget.
  ADR 0008 already gives the answer for counting state: anchors, not samples, and arithmetic between
  them.
- Video's precedent is exact: the chip commits the final picture (palette applied), the host scales it.
  The owner's ruling for Sound was *"same as video"*; the block is the final audible signal at the
  machine's own grid, and the host's device does the resampling and the analog tail.
- The partition rule says **physical location does not decide ownership; the timeline does**. The PSG,
  the requester, the Microwire controller and the LMC are one timeline — Sound's — even though their
  pins are split across U202, U401 and U508. The sound DMA counters stay the SCU's because their clock
  is the granted memory slot, not the sample clock.
- The seam table of ADR 0016 put *"sound generation (PSG, DMA)"* in the Machine and *"mixes, resamples,
  captures"* in the Emulator. The owner's second ruling moves the mix into the Machine, because the
  LMC's registers already live there and one producer of the audible signal is simpler than two.

## Decision

### 1. The block is state, and Sound is the only writer

- One stereo buffer, allocated once and overwritten per frame: **250 kHz**, 16-bit signed, interleaved
  `L`/`R`; **5 008 entries** in one frame — 641 024 ticks, the GSTMCU's vertical-sync period, since the
  owner's ruling of 2026-12-06 (#173; this ADR's first cut said 5 000 in a 20.000 ms frame, ADR 0001's
  idealisation) — (20 032 bytes), with a **count** for the 60/71 Hz modes. The grid is the PSG's fastest semantic edge: the envelope runs at `32 × fE`, maximum 250 kHz;
  the tone and noise generators top out at 125 kHz, one sample per half-period.
- The block carries its **first machine tick** (the 32 MHz timebase) and its sample count. The screen
  and the block are published as **one frame snapshot**, so the host can play frame N's audio with
  frame N's video; the one-frame presentation latency is shared by both.
- **No per-sample, per-edge or per-chunk record.** The PSG's counters and the DMA sample clock are
  advanced arithmetically inside Sound's run; the block is state and is outside the digest, exactly as
  Video's screen is.

### 2. The Machine mixes; the Emulator resamples and captures

- Sound applies the PSG/DMA sum and the LMC1992's volume, bass, treble and source mix, with the
  datasheet as the source and Hatari's model as the test (#155). The block is the final stereo signal
  **before the DAC**.
- The DAC sample-and-hold, the reconstruction filter, the resampling bridge and the audio device stay
  in the Emulator and the host (#12). The block stops at the digital boundary; the analog tail is not
  the Machine's.
- ADR 0016's seam row is amended in place, dated: the Machine owns **generation and mix**; the
  Emulator owns **resample and capture**; the host owns the device.

### 3. The run grain

- Sound fills the block in **runs between events**: the next CPU access to its registers, the
  next `SREQ` transition, the next Microwire latch (~11 µs) and Shifter read-back (~16 µs), the frame
  boundary. The PSG's internal edges
  and the DMA's sample clock are not scheduler wakes and are not logged per entry.
- `SREQ` remains the only sound output another chip must see at its own instant; the block and the
  register file are Sound's own state.

## Consequences

- `design/sound-path.md` is the shape; this ADR is the decision. #26's design is the document, and
  #155 supplies the LMC's tables.
- The block is 20 KB a frame; the digest does not change (the block is not a record stream), and the
  ~5 000-entry fill is a run, not 5 000 wakes.
- The LMC1992 becomes a Machine model, not a register set the Emulator interprets; the Emulator's
  audio stage shrinks to resample + capture + device.
- The one-frame latency is now a frame-contract fact, testable from the stamp; it is not a chip lag.
- The gate gains `check-sound` rows and a witness (§8 of the design); D2 remains the requester/SCU row.

## Alternatives rejected

- **Registers only, the host renders the PSG.** The owner rejected it: *"2. same as video"*. It would
  put a PSG synth and the LMC's mix in the host and leave the Machine with no audible state.
- **Raw digital lanes, the Emulator mixes.** The standing ADR 0016 row. The owner chose the final mix
  in the Machine; the LMC's registers are there, and one producer of the signal is simpler. The raw
  lanes are not kept as a second block: two truths for one signal.
- **A record per sample, or per PSG edge.** 250 000 records a second, and ADR 0008's anchors rule
  already forbids it.
- **A 50 kHz, 500 kHz or 2 MHz grid.** 50 kHz aliases every PSG tone above 25 kHz; 500 kHz and 2 MHz
  carry no state the 250 kHz grid does not, for two and eight times the data.

## Falsifier

A frame whose block's stamp disagrees with the screen's frame; a PSG edge or a DMA sample the 250 kHz
grid cannot represent; a program that distinguishes the Machine's LMC mix from the datasheet's response
(the #155 test); or a host that cannot play frame N's audio with frame N's video from the stamp. Any
of these reopens the block's grid, its content or its publication.

## Sources

- Ticket #26's rulings of 2026-12-02 (the owner's words quoted above), and #155 for the LMC tables.
- `design/sound-path.md` — the design this ADR decides.
- ADR 0001, 0003, 0008, 0011, 0012, 0016; `research/gst-shifter-implementation.md` §4.5;
  `research/standard-parts-implementation.md` §6; `hatari/src/sound.c` (the 250 kHz YM core).
