# #424 — sitting round 2 audio: the PSG level table, the DMA level, and the host's analog tail

**Ticket**: [#424](https://github.com/laurentprudhon/the-st/issues/424) — *Sitting round 2 audio: the
PSG level table is linear and the DMA level is 4x Hatari's*.
**Owner's words (2026-12-19)**: *"the music and voice samples don't sound right. we should also
compare them to hatari."*
**Repo**: worktree `/opt/data/the-st-wt/video-raster-design`, branch `419-421-sitting-round-2` (the
same sitting branch as #416/#419–#421; the #417 FDC fix `609251fc` is the tip before this brief).
**Session type**: a design decision + build; the owner's ruling is needed before the block's mix
changes, because #424's fix touches `Sound`'s output (the boot pair and the sound goldens).

## What is established

- The games' music and voice samples in the tried windows are **PSG level-DAC** (tone disabled):
  `Sound.SampleMode=0x00`, `Playing=false`, `Fifo=0`, `LeftLatch=RightLatch=0`,
  `ToneEnabled(0..2)=false`, `FixedLevel` 2–11 (Gods disk 1) and 12–14 (Xenon II disk 1).
- Against Hatari (same EmuTOS 1.4 UK, STE, 1 MB, colour, 48 kHz stereo), the **notes match** and the
  **level curve** does not. RMS after removing DC with a 20 ms moving average, 5 s windows after
  the first sound:
  - Gods disk 1: model / Hatari `1.34, 1.32, 1.25, 1.09, 1.07, 1.08` (0–5 s … 25–30 s).
  - Xenon II disk 1: `0.80, 0.84, 0.83` (0–5, 5–10, 10–15 s).
  The sign is the table's: the model is louder than Hatari at **low** levels and quieter at **high**
  levels.
- `src/TheST.Machine/Chips/Sound.cs` sums linear 4-bit levels (`psg += ChannelHigh ? level : -level`,
  `PsgUnit=512`). The vendored oracles use the measured curve:
  - `hatari/src/sound.c:209-212` `volumetable_original[16][16][16]` (16 level by 3 voice, measured);
    `hatari/src/sound.c:774-786` selects `YM_TABLE_MIXING` by default.
  - `steemsse-V4.2.0_R10/steem/psg.cpp:271-275`
    `psg_flat_volume_level[16] = {0,4,8,12,17,24,35,48,69,95,139,191,287,407,648,1000}`.
  - The 12→13 step is 120/1000 against the linear 66.7/1000; the 4→5 step is 7/1000.
- **Separately**, the model's DMA is `-((sbyte)latch * 256 * 3) / 4` = **byte × 192**;
  `hatari/src/dmaSnd.c:1325-1338` (`DmaSnd_LowPassFilterLeft/Right`, gain 4) and `:567`
  (`dma.FrameLeft * -((256*3/4)/4)/4`) give **byte × 48**. `design/sound-path.md` §6.4 and
  `design/emulator-limitations.md` P10 record the model's `3/4` as an unverified T3 calibration;
  the `/4` the low-pass filter compensates is the other half. No DMA was playing in the two measured
  windows, so this is an independent item (the games' voice samples that use DMA).
- The model's block has a positive DC offset for PSG level-DAC (Gods `+7781`, Xenon `+4381`); the
  page's `host_rick_music.wav` is centred (the page's output is AC-coupled). Hatari's
  `Subsonic_IIR_HPF` removes it. The DC itself is the expected PSG level-DAC property, not the
  owner's complaint; the **host analog tail** (#12's reconstruction/HPF) is unbuilt
  (`design/sound-path.md` §8.3), and `BlockResampler` only resamples.

## The decision to bring to the owner

1. **Where the measured YM2149 table lands.** The table is the chip's output, while the
   reconstruction filter and DC block are the host's. Two candidate shapes:
   - in `Sound.MixEntry` (the `Sound` block is the final stereo mix; the table is applied to the
     three channel levels before the LMC sum) — the model's block changes, so the boot pair and the
     sound goldens move, and the owner re-blesses;
   - in the host's analog stage (the `TheST.Emulator/Audio` stage #12, next to the DAC/resampler) —
     the machine block stays linear/digital, the host transforms the block, but the block is a
     *mixed* stereo sample and the three channel levels are no longer separable, so the table
     must be applied **before** the mix unless the block carries the per-channel levels.
   The simple, teachable shape is likely the block: `psg` is already `Σ ±level`; replace the linear
   sum with the measured 3-channel table (or the single-channel table `psg_flat_volume_level` for
   the 1-channel channels); record the source/accuracy (Hatari's table is 16×16×16 measured,
   Steem's is a 16-level single-channel fit) in the design and the P10 row.
2. **The DMA level.** Check `DmaUnit`/`DmaLevel` against Hatari's effective factor; add a
   DMA-only row with a known byte and the 3/4 vs 48/192 result, not just the current 3/4
   assertion.
3. **The host's analog tail** (#12) — at minimum a DC block/HPF and the reconstruction filter; if
   the table lands in the host, this is the stage that owns it. The board's `design/sound-path.md`
   §8.3 already assigns the DAC sample-and-hold/reconstruction and the analog channel mix there.

## How to reproduce the comparison

Scratch (not committed): `/opt/data/cache/scratch-beam-raster/` has the `soundprobe` source and the
existing WAVs/CSVs (`g.wav`, `xenon.wav`, `host_rick_music.wav`); the probe builds against this
worktree and takes `<floppy|-> <frames> <wav> <csv>`, `TRACE=1`/`DUMP=1` for the loader dumps. The
`SND` probe prints `SampleMode`, `Playing`, `Fifo`, `LeftLatch/RightLatch`, LMC and the three
`FixedLevel`/`ToneEnabled` at frames 1200–2300; add a frame-range argument or a per-frame CSV if
needed (the probe's current source has the 1200–2300 print hard-coded).

Hatari (built from `hatari/` with SDL2 in `/opt/data/cache/sdl-prefix`; use **real time**, not
`--benchmark`, or its audio drops):

```bash
cd /opt/data/the-st-wt/video-raster-design
LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib SDL_VIDEODRIVER=dummy \
SDL_AUDIODRIVER=disk SDL_DISKAUDIOFILE=/tmp/hatari.raw HOME=/opt/data/cache/hatari-home \
/opt/data/cache/hatari-build/src/hatari --machine ste --memsize 1 \
  --tos roms/emutos-1.4/etos256uk.img \
  --disk-a /opt/data/the-st/store/b5a61f03c83e504c.stx \
  --sound 48000 --run-vbls 3000 --log-level warn
ffmpeg -y -f s16le -ar 48000 -ac 2 -i /tmp/hatari.raw /tmp/hatari_gods.wav
```

The images: Gods disk 1 `b5a61f03c83e504c.stx`, Gods disk 2 `c626adc1b3d3c54c.stx`; Xenon II disk 1
`0658b248609a54fe.stx`, disk 2 `635736713dd053fb.stx`; Rick Dangerous
`05a43357dff2f9ab.st`/`79c2d1d15e908ed2.stx`. The model's `Sound` block is 250 kHz; the host
`BlockResampler` is 48 kHz. Compare **after** removing DC and aligning the first sound; the notes
will match while the level curve differs.

## Done when

- The owner's ruling on the table's location is recorded (a dated block in the design / P10), and
  the chosen fix is in `Sound.cs` or the host stage with the source `file:line` in the code comment.
- `check-sound`/`check-block` grade a handful of level tuples against the measured table and the
  DMA-only scale; the old 3/4-only row is updated with the /4 and its source.
- The two captured games are re-compared to Hatari; the record quotes the new RMS ratios.
- The gate (`scripts/validate.sh`) is run on the pushed tree; if the boot pair/goldens move, the
  owner's blessing is quoted before the fold constants change; if the table lands in the host only,
  the machine's colour/mono pairs stay `6b42ff6e…/859b4816…` and `bba91c42…/1bcfebfc…`.
- #424's closure comment quotes the tree, the gate stamp, the comparison and the owner's ruling.
