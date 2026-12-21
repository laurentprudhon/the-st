# The reference emulators: where their constants live, and what they say

When a design question is "what does the machine do?" and the record is thin, Hatari and Steem SSE are a peer to
open — never the authority (their numbers are `T3`), but the thing the owner asks to see compared before he blesses
a definition-level change (a frame, a raster, a sample rate). This file is the map: how to get their source, which
file holds which constant, and the places they disagree.

## Confirming a defect fix against both oracles

A defect diagnosed from a live dump or a stuck host (a halted CPU, a stale interrupt level) is still a hypothesis
about the rule until both emulators are read at the same mechanism: the dump names what the model did, and Hatari
and Steem name the rule it broke. Open both at the reset / IACK / halt / timer path, quote their symbols and
`file:line` in the commit and the record, and check the model's own design sentence beside them — a design doc can
already state the rule the code violates. The owner asks for this comparison before a fix is accepted, so take it
before editing, not as a PR footnote.

- **A faulted interrupt acknowledge is spurious vector 24, never a halt.** Hatari `newcpu.c` `Exception_ce000`
  returns vector 24 when no device answers IACK and halts only for vectors 2/3; Steem `mfp.cpp` `Iack` raises
  `EXCEPTION_SPURIOUS_EXCEPTION` and enters the exception. Clear the core's bus-fault latch before the spurious
  entry or its post-frame double-fault check halts the CPU.
- **`/RESET` clears HALT.** Hatari `m68k_reset2` calls `cpu_halt_clear`; Steem's hardware reset restarts the core.
  A halted CPU must keep watching `Wires.Reset` and re-enter its reset sequence on the release.
- **MFP reset drops the interrupt line.** Hatari `mfp.c` `MFP_Reset` clears IPRA/IPRB/ISRA/ISRB/IERA/IERB/IMRA/IMRB/VR
  and sets `IRQ = 0`, `IRQ_CPU = 0`; Steem reloads the same registers and recomputes its IRQ. The model's reset
  must publish that release to the SCU, not clear its own latch before the IRQ-update call (which then early-returns
  and leaves the SCU driving a stale IPL).

## Getting the source

- **The clone's vendored copies first** (`hatari/`, `steemsse-V4.2.0_R10/`, whose `doc/` directories are themselves
evidence). They lag upstream, so for a timing or audio question take the current tree.
- **A whole repo**: `curl -sSL -o h.tgz https://codeload.github.com/hatari/hatari/tar.gz/main` then
`tar xzf h.tgz -C hatari --strip-components=1`. Hatari's default branch is `main`; `.../tar.gz/master` returns a
**404 page**, not a tarball, and `tar` then fails with `not in gzip format` — check the size or the magic before
untarring rather than reading the tar error as a network problem. Steem SSE is `steem-engine/steem-engine`.
- **One file**: `raw.githubusercontent.com/<owner>/<repo>/<branch>/<path>` — the fastest route to a single constant.
- The unauthenticated trees API answers `Not Found` for a repo whose default branch you guessed wrong; that is a
wrong guess, not a missing repository.
- Grep locally after fetching: `grep -rnE "<CONSTANT>" .` beats guessing file names. Steem in particular keeps its
video timing in `steem/code/draw.h`, its monitor constant in `code/display.h` and its `GPIP7` write in `code/psg.cpp`
— `display.cpp` holds none of the three.

## Where each answer lives

| question | Hatari | Steem SSE |
|---|---|---|
| host sample rate | `src/sound.c`: `int nAudioFrequency = 44100;` | `code/psg.h`: `sound_freq INIT(50066)` — the PAL line rate, not 44.1 kHz |
| what the sound is clocked from | the CPU clock: `YM2149_Run(CPU_Clock)` then `Sound_Update(CPU_Clock)`, several times a VBL | the scanline: DMA countdowns advance by `dma_sound_freq * scanline_time_in_cpu_cycles_at_start_of_vbl` |
| DMA sample rates | `src/dmaSnd.c`: `6258, 12517, 25033, 50066` | `dma_sound_mode_to_freq[mode & 3]`, same family |
| resampling | a 32.32 accumulator: `FreqRatio = (rate << 32) / nAudioFrequency` | the PSG's counters rescaled by `sound_freq` |
| PSG level curve | `src/sound.c`: `volumetable_original[16][16][16]` (measured, `YM_TABLE_MIXING` default) | `steem/psg.cpp`: `psg_flat_volume_level[16]` = `{0,4,8,12,17,24,35,48,69,95,139,191,287,407,648,1000}` |
| DMA mix level | `src/dmaSnd.c`: `dma.FrameLeft * -((256*3/4)/4)/4` and `DmaSnd_LowPassFilter*` gain 4 → effective byte × 48 | `sound.cpp`: `DMA_SOUND_MULTIPLIER` (64/32/8 by mode); the PSG level is the 16-entry table, not linear |
| mono raster | `501 × 224` (`SCANLINES_PER_FRAME_71HZ`, `CYCLES_PER_LINE_71HZ`), 400 visible, 34 above / 67 below | `61 + 400 + 40 = 501`, `SCANLINE_TIME_IN_CPU_CYCLES_70HZ 224` |
| which raster a mode gets | the mode bits, not the monitor: `if ((IoMem_ReadByte(0xff8260) & 3) == 2) RefreshRate_new = VIDEO_71HZ;` | `case 0xff8260` picks the geometry; the monitor flag is a separate global |
| monitor detect | `Video_Get_MONO_Line()` from the config; `MFP_Main_Compute_GPIP7()` returns `mono ? 0 : 1`, then `^= 1` if STE/TT has DMA sound playing | `mfp_gpip_set_bit(MFP_GPIP_MONO_BIT, bool(COLOUR_MONITOR) ^ bool(dma_sound_control & BIT_0))`, **only when `tos_version >= 0x106`** |
| a slow host | drops the block, resets the ring buffer's index and warns once: `"Your system is too slow, some sound samples were not correctly emulated"` | keyed to its own buffer timing (`psg_time_of_last_vbl_for_writing`) |
| host input | `GuiEvent_EventHandler()` called from `IKBD_InterruptHandler_AutoSend()`, a cyclic interrupt every `Keyboard.AutoSendCycles = 150000` 8 MHz cycles (18.75 ms), so input is sampled *inside* machine time | `keyboard_buffer` consumed by `agenda_ikbd_process`, scheduled in **HBLs** (`IKBD_HBLS_FROM_COMMAND_WRITE_TO_PROCESS`) |

## Reading them correctly

- **Quote the line, not the memory.** Every sentence in a record that says what an emulator does carries its
`file:line`, because a comparison written from memory is a fabricated finding — and the owner checks.
- **A value used for buffer sizing is not the generator.** Hatari's `SAMPLES_PER_FRAME (nAudioFrequency /
nScreenRefreshRate)` reads like the sample schedule and is only a size and a stats figure: the samples come from the
CPU clock, and a 71 Hz machine simply emits fewer per frame.
- **Where the two disagree, record the disagreement.** The 400-line mono window sits at 34/67 above/below in Hatari
and 61/40 in Steem; both sum to 501, neither cites a source, and the monitor's own sync position is the thing that
would settle it. That is a register row or a question for the owner, never a pick inside a chapter.
- **A version-guarded workaround is the model's, not the chip's.** Steem applies the monitor XOR only for TOS ≥ 1.06.
The silicon's gate is unconditional; copy the gate, never the guard, and say which is which.
- **A model's timing choice can be an idealisation of its own.** The hardware's sample family is the PAL CPU clock
over 160/320/640/1 280 (`8 010 613 ÷ 160 = 50 066.3`); an emulator that plays at 44 100 or 50 066 and a model that
plays at 50 000 are three different departures, and the record names which one it took and why.
- **The rendered level is not the sample-rate constant.** For an audio comparison, read the PSG volume
  table and the DMA mix/gain in the source (`sound.c` / `psg.cpp`, `dmaSnd.c`) before calling a level
  difference a defect; the measured comparison and the capture recipe are in `sound-notes.md`.

## The comparison as an argument

Put the three columns side by side (the silicon/study, each emulator, this model) and let the shape speak: when both
emulators agree with the study and the model does not, the model is visibly the outlier and the change is a
correction rather than a preference. Carry the cost of the model's departure in the same table (a rate 0.133 % low in
pitch and tempo is the usual price of a round number), so the owner's ruling is about a named trade.

### MFP timers and interrupts (MC68901/MC68HC901) — the laws the oracles agree on

For a standard part the datasheet is the primary source; quote its section and read the *consumer* in each
emulator, not only the constant. Checked against Hatari `src/mfp.c`, Steem SSE
`steem/{mfp.cpp,iow.cpp,ior.cpp}` and NeoST `src/io/Mfp.cpp`:

- **Pending is gated by the enable register.** Datasheet §4.3.1: a disabled channel is *completely inactive*;
  §4.3.2: pending is set on an *enabled* channel. Hatari `MFP_InputOnChannel` and Steem `GetInterrupt` only set
  pending when the IER bit is 1 (and clear it when off); NeoST `Mfp::raiseAt` does the same. Enabling later does
  not resurrect an event that arrived while disabled.
- **IER write clears the pending bits it disables.** Hatari `IPRA &= IERA` / `IPRB &= IERB`; Steem
  `*Mfp.ipr &= *Mfp.ier`. The pending read-back must follow the cleared state, not a stale shadow byte.
- **A timer data-register read answers the live down-counter at the DS edge**, not the reload value.
  Datasheet §6.2.1. Hatari `MFP_ReadTimer_AB`/`_CD` compute remaining MFP cycles with `MFP_CYCLE_TO_REG`
  (rounded up); Steem `CalcTimerCounter` computes it from the deadline; both return the current count.
- **Stopping preserves the main counter; restarting continues from it.** Datasheet §6.2.2: stopped contents are
  not affected (only the prescaler residue is lost). Hatari captures the count on the stop
  (`MFP_ReadTimerC(..., true)`), Steem `CalcTimerCounter` at the stop and restart.
- **Control writes are per timer and change-gated.** TACR affects only A, TBCR only B, TCDCR's high nibble C and
  low nibble D; a write whose field is unchanged is a no-op. Hatari compares each field before calling
  `MFP_StartTimer*`; Steem compares `GetTimerControlRegister(ti) != new_control`. TACR/TBCR store only the low
  nibble (`& 0x0F`); TCDCR's unused bits 7 and 3 read zero (`& 0x77` in Steem; Hatari has a raw-store corner when
  both fields change). A data write while running is armed until the roll-over; while stopped it loads the
  counter at once (all three models).
- **Timer D runs, expires, sets source 4 and answers a live read** in both oracles and the datasheet; a model
  ruling that leaves it arithmetic-only is a declared CPU-visible abbreviation, not a hardware truth.
- **Pulse-width controls `1001`–`1111`:** the datasheet defines a pulse-width mode; both oracles fold them to
  delay mode (`TimerControl > 8` → clear bit 3; Steem masks the field with 7). Treating bit 3 as event count is
  a third behaviour matching neither.
- **Timer B's event-count active edge is AER bit 3** (GPIP3/TBI): bit 1 counts DE start-of-line, bit 0 counts
  DE end-of-line/release. Hatari `MFP_ActiveEdge_WriteByte`/`Video_AddInterruptTimerB`, Steem
  `ComputeNextTimerB`; datasheet §6.1.3. Counting only the asserting DE record ignores the release and AER.
- **Clearing VR's S bit clears the in-service registers and re-evaluates IRQ** (datasheet §4.3.4): Hatari
  `MFP_VectorReg_WriteByte` clears `ISRA`/`ISRB` and calls `MFP_UpdateIRQ`; Steem `iow.cpp` clears `*Mfp.isr`
  and calls `UpdateNextIrq`. Without it a software→automatic EOI switch blocks lower pending channels forever.
- **Priority is fixed, highest source first** (datasheet §4.1.1; Steem `UpdateNextIrq` scans 15→0). Hatari
  `MFP_InterruptRequest` and NeoST additionally require the oldest pending time (`Pending_Time <= Pending_Time_Min`);
  that chronological tie-break is their instruction-granularity artefact, not the 68901's rule.
- **Acknowledge state moves at IACK, not RTE**: vector `(VR & 0xF0) + source`, pending cleared, ISR bit set only
  when VR bit 3 (software EOI) is 1; automatic mode leaves ISR clear. Stale acknowledge: Steem/NeoST model
  spurious vector 24; Hatari leaves it a TODO. IRQ becomes visible to the CPU after about 4 CPU cycles in both.
  A Timer A cross-talk edge also sets channel 6 (Steem models it; Hatari does not).
- **Timing-model choices are not readings.** Both oracles restart a changed prescaler as a clean full period,
  while the datasheet calls the first timeout indeterminate (1–200 timer clocks); record that as a model choice.
- **The diagnostic suite for these laws is CPU-facing**: `TimersInterruptsChecks.cs` (`check-timers-interrupts`)
  drives the bus through `Machine` and runs real 68000 programs with RAM vectors and handlers. It is kept on
  its branch while red; its header and a short report list the failure groups and the stale companion checks
  (`check-mfp-corners` latch, `check-gpip-*`/`check-timer-a` pending without IER) that encode the old law. A
  green companion check is not corroboration when it spells the model's shortcut.
