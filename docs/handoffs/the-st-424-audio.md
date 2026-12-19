# #424 — sitting round 2 audio: the YM2149's measured level table, and the DMA's byte × 48

> **EXECUTED — #424 is CLOSED (2026-12-19).** Merge **`cea99599`** (PR #433). The owner's ruling
> (2026-12-19): *"Block, measured table: 16³ measured table (Hatari/Paulo Simoes) interpolated to 32³
> for the envelope's 5-bit levels, lookup in MixEntry"* — the table lands in the block, not the host's
> analog stage. Code commits `ee7cf43d` (the table, the DMA's factor, the rows) and `97f225b4`
> (`check-tone` read from its own level transitions), graded on `deacf13c` at `97f225b4`; docs
> `7fa0b9fa` (sources byte-identical: `git ls-tree -r <tip> -- src tools tests '*.sln' | sha256sum` =
> `741dbee7…`, 376 paths); merge of `origin/main` (`5b37081f`, #426) `a4b5e293`. The gate is
> `scripts/validate.sh` `runs/20261219T153826Z` (stdout `gate-stdout.log`, loadavg 0.36 before):
> **PASS — 2 971 `ok`, 0 `FAIL`**, G8 7.36 ms of the 7.50 budget (desktop 6.64, n 1329, 38 572.2 pops
> a frame), `check-sound` 123 assertions, `check-tone` 15. **No fold moved** (no bless asked):
> colour `6b42ff6e… / 859b4816…` desktop 939, mono `bba91c42… / 1bcfebfc…` desktop 929 — identical on
> the merged tree and on `5b37081f` alone; `cpu-tests --corpus mame` 317 500 / 317 500 on the merged
> tree. The record is [#424's closure comment](https://github.com/laurentprudhon/the-st/issues/424#issuecomment-7870320308).
> **Next brief: `docs/handoffs/the-st-426-machine-api.md`** — #426 was filed and executed by a
> sibling while this ticket ran and is already merged (`5b37081f`); its after-record is
> `docs/handoffs/the-st-426-after-machine-api.md`, which names S2 (#427) and S3 (#428) as what its
> closing frees.

> **The G8 host question, written down.** The same row on the same workload (38 572.2 pops a frame in
> every run, n 1329) read 7.50 ms green on `ee7cf43d` (`runs/20261219T143123Z`, loadavg ≈1.6), 7.80 ms
> red on `97f225b4` (`runs/20261219T145328Z`, loadavg 1.26–2.06 — another session's
> `426-machine-api` checks at 100 % and `VBCSCompiler` at 80 % sampled), and 7.29 ms green when its
> Release boot was run alone (loadavg 0.41 → 0.50). The green gate is `runs/20261219T153826Z`.

## 1. What the tree hands you

| the tree today | where |
|---|---|
| the PSG's three-voice mix is the **measured YM2149 table** — 16 levels by 3 voices (Paulo Simoes, 2012, `hatari/src/includes/ym2149_fixed_vol.h`), expanded to the chip's 32 envelope steps in Hatari's `interpolate_volumetable` loop order and normalised to **32 767** for three voices at 15 (one voice at 15: 17 344; three singles at 15 would add to 52 032) | `src/TheST.Machine/Chips/Ym2149Volume.cs` (`Sum` :48, `FiveBit` :37, the measured literal :145); `Sound.MixEntry` (`Sound.cs:1048`) reads `Ym2149Volume.Sum(ChannelLevelIndex(0..2))` under `LmcPsgPasses`, `ChannelLevelIndex` at `:1069` |
| the block's values are **unipolar** (0 … 32 767): the chip's pin carries its DC; the coupling capacitor / HPF is the host analog tail's | `design/sound-path.md` §6.4, §9; ADR 0018 §2; #12 |
| the DMA is **byte × 48**: `DmaUnit = 256`, `DmaLevel = 3`, `DmaDivider = 16` (`Sound.cs:182, 189, 199`) — Hatari's `-((256*3/4)/4)/4` with the low-pass's gain 4 (was byte × 192, 4×) | `src/TheST.Machine/Chips/Sound.cs` |
| `check-sound` prints **123 `ok`** (116 on `deacf13c`): `MeasuredTuples` (8 table tuples, `BlockChecks.cs:62`), the envelope row at 17 344, the LMC rows at 17 344, the treble rows at level 11 (a full-level square's ±8 672 swing would clamp under +12 dB), the DMA-only row (a full-scale byte −5 433 = 127 × 48 × 10^(−1/20)); the step label said 106 and now says 123 | `tools/validation-harness/BlockChecks.cs` (`ThePsgMix` :146, `TheDmaMix` :215); `scripts/validate.sh:552` |
| `check-tone`'s period row reads the tone disk's square by its own level transitions about the waveform's midpoint (zero crossings vanish on a unipolar block): 18 transitions, 284.00 entries, 440.14 Hz | `tools/validation-harness/ToneChecks.cs:362` (`Measure`) |
| the two captured games against Hatari: Gods 1.43…1.08 → **0.90–0.93**, Xenon II 0.81–0.84 → **0.90–0.91**; the −1.0 dB zero setting predicts 0.891, the residue is Hatari's PWM filter and resampler | `design/sound-path.md` §6.4b |
| the limitations register's P10 carries the new numbers and stays `unknown` (the DMA's 3/4 and its negation are still Hatari's T3 calibration; F4 the falsifier) | `design/emulator-limitations.md` P10 |

## 2. The residue — not this ticket's

- **The host's analog tail (#12)** — the DC block/HPF that removes the block's unipolar DC (Gods
  +3 753, Xenon II +8 542), the DAC sample-and-hold and the reconstruction filter, the device;
  `TheST.Emulator/Audio` holds only `BlockResampler.cs`.
- **P10's remaining unknown** — the DMA's 3/4 relative level and its negation, and the table's
  absolute scale (Hatari's normalisation): F4 (#155, a phase-coherent PSG+DMA mono sum on a real
  STE) is the falsifier.

## 3. How the comparison was taken

Hatari in real time (`SDL_AUDIODRIVER=disk`, `--machine ste --memsize 1 --tos
roms/emutos-1.4/etos256uk.img --disk-a store/<image>.stx --sound 48000 --run-vbls 3000` Gods, `2300`
Xenon II); the model from the `Sound` block through `BlockResampler` with the sitting's scratch
`soundprobe` (4000 frames Gods, 3200 Xenon II; captures in
`/opt/data/cache/scratch/the-st-424-audio/`). RMS after a 20 ms moving-average DC block, 5 s windows
after the first sound; the ticket's own filing read 1.34 / 1.32 / 1.25 / 1.09 / 1.07 / 1.08 for Gods
and 0.80 / 0.84 / 0.83 for Xenon II.
