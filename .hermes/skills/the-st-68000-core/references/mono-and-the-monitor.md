# The monochrome monitor: a detect pin, a raster of its own, and what the oracles do

Use when a ticket touches mono/high-res display, the monitor an emulator was started with, or `GPIP7`.
Everything here is either the recovered wiring (our research) or an emulator fact (T3) — keep the labels.

## The machine side (our research)

- **`MONOMON` is a pin from the monitor**, XORed with `SINT` through a 74LS86 (`U209D`, sheet 2) into the
MFP's `GPIP7` — so bit 7 reads `SINT ⊕ MONOMON` and software can *detect the monitor type* by reading it.
Sources: `research/standard-parts-implementation.md` (pin 15 row and its note), `design/timers-and-events.md`.
- **The detect level therefore enters before the boot**, as the model's own start-up input. Our
`TimersAndEvents` currently hardcodes it ("mono fixed high on this model, so the pin is the line's inverse")
— colour is the level today, and a mono machine has to be told.
- **The mono raster is not the colour frame at another size.** `research/memory-bus-slots.md` §1: a mono
line is **224 CPU clocks = 28 µs** (Hatari `video.h:49` cross-checked against the SM124 manual's 20 µs
active line), `DE` at clocks 4–163, `BLANK` asserted at 184 (`research/gst-shifter-implementation.md` §6),
**40 video words a line** instead of 80, 112 internal slots of which up to 14 go to refresh.
- **The GSTMCU study has no mono frame ladder** — its ladder is colour (313 lines, 160 256 clocks). Mono
appears only as that slot split and as the reconstruction's `VSYNC` at `vsc == 510` in mono, which the study
labels `inferred` and says the sheets' text layer cannot settle. So the frame's line count is a monitor
fact, not a controller fact.
- **Line and frame counts: 501 lines, 400 visible.** 501 × 224 = 112 224 clocks = 14.028 ms = 71.29 Hz, and
35.71 kHz horizontal ÷ ~71.2 Hz vertical ≈ 501; 500 would need 71.43 Hz exactly. Two emulators state the
same geometry independently (below), which is what makes 501 the number rather than Hatari's guess.

## The oracles (T3 — comparison points, not authorities)

| | the monitor | `GPIP7` | which raster |
|---|---|---|---|
| **Hatari** | `Video_Get_MONO_Line()`, from the config (`MONITOR_TYPE_MONO`) — a start-up setting | `mono ? 0 : 1`, then `^= 1` when STE/TT **and** `DmaSnd_Get_XSINT_Line()` | the **mode bits**: `if ((IoMem_ReadByte(0xff8260) & 3) == 2) RefreshRate_new = VIDEO_71HZ;` → `SCANLINES_PER_FRAME_71HZ 501`, `CYCLES_PER_LINE_71HZ 224`, `VIDEO_HEIGHT_HBL_MONO 400`, `VIDEO_START_HBL_71HZ 34` (so 67 blank below) |
| **Steem** | `COLOUR_MONITOR`, a config constant | `mfp_gpip_set_bit(MFP_GPIP_MONO_BIT, bool(COLOUR_MONITOR) ^ bool(dma_sound_control & BIT_0))`, **only when `tos_version >= 0x106`** | mono = `SCANLINE_TIME_IN_CPU_CYCLES_70HZ 224`, `61 + 400 + 40 = 501` lines, `HBLS_PER_SECOND_MONO (501.0*71.42857)`, `MONO_HZ 72 /*71.47*/` |

What the three share, and what to build to:

- **The monitor is an input, and `GPIP7` is the XOR.** Both emulators implement the recovered gate; Steem's
TOS-version guard is a workaround for old TOS behaviour, not the chip.
- **The raster follows the mode register, not the monitor.** Both switch timings on `$FF8260 & 3`; the
monitor setting changes `GPIP7` and how the host converts the picture. The incoherent pairs (mono monitor in
low/medium res, colour monitor in high res) are therefore a *host* statement — "no picture" — not something
the machine refuses to emit.
- **Their frame rates disagree slightly** (Hatari's geometry implies 71.29 Hz; Steem writes 71.42857 next to
a 501-line geometry, which would make its line 223.55 clocks). The geometry is the evidence; the rate is
yours to derive from 224 clocks a line.
- **Sound is slaved to the machine's clock — and, in both models, to the raster.** A mono machine *does*
  advance audio faster per frame; do not repeat the earlier reading that it does not. Hatari: host device at
  `nAudioFrequency = 44100`, the YM run at 250 kHz against machine time (`YM2149_Run(CPU_Clock)`),
  `Sound_Update(CPU_Clock)` called several times a VBL, DMA sound resampled by a 32.32 ratio over
  `6258, 12517, 25033, 50066` — samples follow the CPU clock, which the raster divides;
  `SAMPLES_PER_FRAME (nAudioFrequency/nScreenRefreshRate)` is buffer sizing, not the generator. Steem:
  `sound_freq INIT(50066)` (the PAL line rate) with `SCREENS_PER_SOUND_VBL 1`, and its DMA countdown advanced by
  `dma_sound_freq * scanline_time_in_cpu_cycles_at_start_of_vbl` — **counted per scanline**. Consequence worth
  quoting when the block is defined: 501 mono lines hold 501/313 of the colour frame's samples (3 507 block
  entries at 250 kHz = 448 896 ÷ 128), and whether the block follows the raster or stays on the colour frame
  is the owner's definition to rule.
- **Neither ties input to audio.** Hatari samples host input on a cyclic interrupt every
  `Keyboard.AutoSendCycles = 150000` CPU cycles (18.75 ms, "approx every VBL") and pushes the key into the
  IKBD's output buffer; Steem's IKBD drains `keyboard_buffer` through `agenda_ikbd_process`, scheduled in HBLs.
  Both sample input in machine time, never at host frame boundaries — the precedent for our own seam.
- **Both play the hardware's rate family (6 258…50 066); our 50 000 is ADR 0001's idealisation** — say so where
  a chapter prints both numbers, because it is the 0.13 % the sound path's divergence already records.

## What a mono machine costs the checks

- It is a **different machine**, not a display mode: its `GPIP7` reads the other way, so its boot cannot
share the colour pair's `digest`/`stream`. Expect a second `EXPECT_*` pair, blessed separately.
- The colour path must stay byte-identical: same pair, same goldens, same `frames_to_desktop`. A colour
regression here is the way this work gets reverted.
- The buffer is 640 × 400, one bit a pixel, palette bypassed (colour 0's bit 0 inverts), border always
black — `design/video.md` §5.

## A mono machine that stops retiring instructions (#278)

- **`Emulator.Halted` is the `HALT` pin; `Emulator.Stopped` is the `STOP` instruction's latch.** Two
flags, two owners, and a silent halt detector says nothing about `STOP`: the parked guest on the SM124
had `_stopped` set from EmuTOS's idle `stop #$2300` and `Halted` false. Read both before calling it "not
a `STOP`".
- **A `STOP`'s `_au` is its successor** (`aaa01` rolls the adder back onto the status word), so the
instruction boundary's `CheckInterruptAsync(returnPc: _au - 4)` frames the `stop` opcode itself. A
stopped part must not answer at the boundary at all: `WaitForStop` samples `INL` four clocks later and
takes the request with `_au` — and it must clear `_stopped` first, or a handler entered from a stopped
part re-enters the wait one instruction in and parks with the level it was interrupted at masked out
(`sr = $2600`, Timer C's own level 6).
- **`G6` is a colour-tube row.** "`_frclock` advanced by N ± 1 over N frames" is the 50 Hz raster's
arithmetic; the SM124 fits 1.4269 VBLs per harness frame, so the tube-free form is the **ratio**
`_frclock : vbl` ≈ 1. Row L1 grades exactly that plus "no frame with no retired instruction".
- **A 1 400-frame fold cannot see a halt at ~1 445**, and with the settle cut it ends near frame 930.
A mono liveness question needs its own longer run (L1 runs 1 600 frames in Release — 11 s), never a
re-bless of the pair.
