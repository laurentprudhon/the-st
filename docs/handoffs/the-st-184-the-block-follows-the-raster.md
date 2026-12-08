# 184 — the block follows the raster, and the hardware's 50 066-Hz family

**Brief for the next session, 2026-12-08, written on host WSL (12th Gen i7-12700H).** The numbers below
were taken on branch `180-mono` at **`568a266`**, after `#180` landed on `main`'s `#185` (the palette per
pixel); they are re-taken on the tip, not inherited. `main` carries the whole #180 branch once its merge
lands, so this tree and `main` differ only by what the next session writes.

> **The bar re-measured on the #186 tip (2026-12-08).** #186 is a View-only landing and moved nothing this
> brief measures: `boot --frames 1400` reads `6ab0d3ca…` / `7e1efb50…`, 786, 6 207 381, and the eight
> rows it added are `check-view`'s (88). §0 below is still executable as written.

**Next ticket is #184.** It waits on nothing now: #180 delivered the mono raster it needed, and the rule
#184 owns — *the block follows the raster* — has a measured cost stated in §"What #180 hands you".

## §0 — the first thing, before any reading

```sh
cd /opt/data/the-st-wt/184-sound-frame          # create it: git worktree add … -b 184-sound-frame main
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame   # git-ignored corpus, 1 GB, shared
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/                          # TOS image + .sym; boot and traces need both
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release
./tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --out /tmp/b184
grep -E '^(digest_sha256|stream_sha256|frames_to_desktop|instructions)=' /tmp/b184/run.state
#   expect 6ab0d3ca… / 7e1efb50…, 786, 6207381   — the blessed colour pair, the bar this ticket moves
./tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --monitor mono --out /tmp/b184m
#   expect bc8a5a3e… / 914d81a2…, 776, 6080058   — the mono machine's own pair, blessed 2026-12-08
#   (scripts/cpu-shape-check.sh's EXPECT_MONO_* — this ticket moves BOTH folds, so both bars move)
```

The env exports must sit in the same command string as the run. `roms/` and the corpus links are
git-ignored; a fresh tree checks the ROMs out empty and the harness then refuses the image by sha256.

## What #180 hands you

- **The SM124's raster is real and painted**, 736 × 501 — the 640 × 400 picture at column 16 / row 66,
  colour 0's mono value as the border. `SystemControlUnit.RasterNow` (public `Raster` struct:
  `LineTicks`, `Lines`, `FirstActive`, `Active`, `Groups`, `GroupTicks`, `DeAssert`, `LineBytes`), the
  mono constants (`MonoLineTicks 896`, `MonoLines 501`, `MonoFirstActive 66`, `MonoActive 400`,
  `MonoGroups 10`, `MonoGroupTicks 64`, `MonoDeAssert 16`, `MonoLineBytes 80`), and `Video`'s mono paint
  (64 px a group, MSB first, palette bypassed, colour 0's bit 0 inverting).
- **`LineNow` and `FrameStart`** on the System Control Unit: the counter's own line, its start, and the
  tick the frame in flight began at. Use them, never `instant % LineTicks` — a mid-frame `$FF8260` write
  leaves the absolute grid (trap 4 below).
- **The measured cost of the rule this ticket owns**: the machine frame is `Ticks.Frame` = 641 024 while the
  mono raster is 448 896 = **1.428 rasters a machine frame**. On the mono boot G5 reads **5 715** groups and
  **1 143** `DE` records a frame (1.428 × the colour catalogue), G6 reads **214** `_frclock` ticks over 150
  frames, and the block commits 5 008 entries at 641 024 ticks while the picture commits every 448 896 — so
  `FrameSnapshot.NamesSameFrame` is false on mono **by construction** and true on colour. Every one of those
  numbers is the arithmetic this ticket replaces.
- **`check-view`'s matrix** (four rows): tube × mode → raster, picture, and `Block.Count: 5_008` in all four.
  When the block follows the raster, three of those rows change their block count (3 507 on mono) — that is
  the ticket's own edit, and `FrameSnapshotProjection.Of` is where the count comes from (`sound.BlockCount`).

## The asks, in the order to take them

**1. The raster-following block.** `Sound` commits its block at `Ticks.Frame`; make the commit's period the
current raster's frame — 448 896 mono, 641 024 colour — and the entry count `period ÷ 128` (**3 507** mono,
5 008 colour). The chip must ask the System Control Unit, not a constant: `RasterNow`'s `LineTicks × Lines`,
the same one source Video uses. `BlockFirstTick` stays the frame's first tick on the raster's own grid, so
`NamesSameFrame` becomes true in both rasters and check-view's stamp rows can assert it on mono too.

**2. The 50 066-Hz family.** `SampleRates` is ADR 0001's 6 250/12 500/25 000/50 000; the hardware's is
**6 258 / 12 517 / 25 033 / 50 066** (`8 010 613 ÷ 160`), so the model is 0.133 % slow in pitch and tempo.
The ticket's recommended route is (a): a **32.32 accumulator inside the chip**, `period = 639.16` ticks a
sample and a 250 331 Hz PSG grain — one oscillator, no second timebase. `check-clocks` (G4) and
`check-sound`'s D2 (1 003.0 words a colour frame at 50 066) are the rows that move.

**3. The host seam.** `TheST.Emulator` resamples the published block to the host rate with the same
accumulator, and on overrun **drops the block, resyncs and reports the drop as a counted, named event**
(Hatari's `Sound_BufferIndexNeedReset` + its log line; `design/sound-path.md` §2.4's "analog tail" grows a
resampler). One row for the resampler's ratio, one for the drop-and-resync.

**4. The prose.** `design/sound-path.md` §2.3 (the block's raster, replacing #180's "which raster the block
carries is #184's"), §4.2 and §8's rate rows; `design/video.md` §10.4's last paragraph (the 1.428 sentence
becomes "closed in #184"); the book's 3.1 §5 divergence row for the 0.133 % stops being true and the list
loses a row.

**5. The bar's two pairs.** The block's stamps and entries move the record stream, so **both** boots
change, and both are gated bars now (`scripts/cpu-shape-check.sh`: `EXPECT_DIGEST/STREAM/DESKTOP` for colour,
`EXPECT_MONO_*` for the SM124 — blessed 2026-12-08). Post both pairs with their counts and
`frames_to_desktop` and ask for the bless, exactly as #173 asked. Expect the fold to move *together* on
both tubes: the block is one chip and its schedule is the ticket's own change.

## Traps

1. **`Ticks.Frame` is not mode-dependent and must not be made so.** It is the machine's frame (ADR 0001,
   #173). The block *follows the raster*; the machine frame stays 641 024 and `SnapshotProjection`'s
   block-vs-picture comparison becomes a real comparison instead of a coincidence.
2. **The goldens are three kinds, and only one is the session's.** The scripted traces' goldens
   (`scu-scripted`, `mfp-scripted`) are the session's to re-bless with the summary quoted; the canonical
   boot pair is the owner's. A change in `Sound`'s commit period may move **both** scripted traces through
   the record `seq` column — read `ChipTrace`'s divergence block before assuming a rate row did it.
3. **`check-video`'s 30 rows and `check-picture`'s 13 are quoted baselines.** Add a `check-<name>` of its own
   for the resampler (the `check-palette` shape: `Program.cs` case + `usage:` line + a `validate.sh` row).
4. **G8 is marginal on this host and red on the parent too.** #180 measured 7 interleaved pairs: parent
   6.60–8.32 ms, its tree 6.58–6.97, budget 6.68 — so a lone red G8 says nothing. Alternating Release pairs
   with the load average beside each reading is the only honest series; never soften the budget.
5. **A `$FF8260` write is now reachable from the bus** (#180 fixed a mode register read at the wrong byte),
   so software can select a raster mid-run — and a raster change mid-line leaves the counter's origin off
   the absolute grid. `LineNow`/`FrameStart` exist for that; a consumer that re-derives `instant % LineTicks`
   lands in the neighbouring line.
6. **The mono desktop is drawn in inverse video.** EmuTOS writes `$FF8240 = $0FFF`, so the Shifter inverts and
   the screen RAM's set bits are the **black** pixels. `check-picture`'s mono row (all 256 000 compared, 0
   differing) is the shape to copy for any picture comparison on the boot's own bytes.
7. **The mono boot reaches the desktop at frame 776**, ten frames before colour, and its `--frame-out` is a
   736 × 501 PPM (#180 taught `--frame-out` to write the raster's own size; the picture inside it is
   640 × 400 at column 16 / row 66).

## Reading list

- `src/TheST.Machine/Chips/Sound.cs` (the block commit, the 128-tick entry, `BlockFirstTick`), `Ticks.cs`.
- `design/sound-path.md` §2.3's 2026-12-08 correction (which raster the block carries is this ticket's),
  §4.2, §8.
- Hatari `src/sound.c` (`Sound_Update`, `FreqRatio = (((int64_t)rate) << 32) / nAudioFrequency`,
  `Sound_BufferIndexNeedReset`) and `src/includes/sound.h` (`6258, 12517, 25033, 50066`).
- `design/video.md` §10.4's closing paragraph and `research/memory-bus-slots.md` §1 for the mono line.
- `tools/validation-harness/CheckView.cs`'s matrix rows and `src/TheST.Emulator/View/FrameSnapshot.cs`.
