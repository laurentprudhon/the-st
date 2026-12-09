# 184 — the block follows the raster, and the hardware's 50 066-Hz family

> **EXECUTED — 2026-12-08, and one item is the owner's.** Landed as `d5d376c` (the block commits on the
> raster's frame), `f512499` (the board's 50 066-Hz family and its carried remainder), `39d7163` (the host
> resampler and its counted drop), `fd1c19c` (the design's dated notes and the book's row) and `a136bc2`
> (the resampler's rows in the gate's column), rebased onto #182's bless; `origin/main` is `a136bc2`.
>
> - **The gate is `runs/20261209T002059Z`, exit 0**: G8 6.38 ms a frame of 6.68 (6.00 on the desktop,
>   `loadavg` 0.56), `check-view` **90** rows, `check-sound` **112**, `check-resampler` **9**. An earlier
>   run of the same code (`runs/20261208T235541Z`) was red on G8 alone at 6.91 with the parent reading
>   6.93–7.13 against the same budget under another session's load; both runs are on the ticket.
> - **The pair, on the tip**: colour `5d3389ce… / 05ff0dc3…` — #182's blessed pair, **unmoved** — and mono
>   `e0b21e33… / dc2c47a1…`, whose stream, instruction count, bus-cycle count and desktop frame are the
>   parent's own. So **`EXPECT_MONO_DIGEST` `65a4ca59…` → `e0b21e33…` is the one constant the landing waits
>   on, and the bless is the owner's**; until it lands `scripts/cpu-shape-check.sh`'s mono fold row is red
>   on a tree whose behaviour did not move. The record is #184's comment of 2026-12-08 and its addendum.
> - **Two corrections the brief's own text needed**, both recorded in the design rather than absorbed
>   silently: the "250 331 Hz PSG grain" is `SCLK ÷ 32`, which is neither the hardware's PSG tick
>   (`CLK2 ÷ 8` = 250 664) nor the model's (250 000), so the grain stays 250 kHz and the block's counts
>   stay 5 008 / 3 507 (§4.2's dated note); and the colour fold **did not move at all**, because that
>   raster's frame *is* `Ticks.Frame` — the brief expected both folds to move together.
>
> **Blessed, 2026-12-08** ("bless the fold"): `9ba60bc` re-cuts `EXPECT_MONO_DIGEST` `65a4ca59…` →
> `e0b21e33…` with the paragraph above the constants, and fixes the bar's own fallback — a landing that
> *adds* a harness source file leaves it untracked in the parent worktree, so `git checkout --` restored
> the tracked files and left the copied `ResamplerChecks.cs` failing to compile against the parent's
> machine; the fallback now `git clean -fdq`s the directory (proved in the parent at `4502d2a`: 2 errors
> before the clean, 0 after). The shape check on the re-cut tree (`runs/20261209T010223Z`): **corpus
> 317 500 / 317 500, both folds and the interface PASS**, G8 red on its absolute sub-row alone — median
> +0.15 ms on the desktop (the 0.3 rule green) with the median frame 6.71 against the 6.68 budget, and the
> parent reading 6.71 / 6.30 / 6.51 in the same series — #176's row, not this landing's.

**Brief, 2026-12-08, host WSL (12th Gen i7-12700H, 20 cores).** Every reading below was **re-taken on the
tip `903c127`** (`origin/main` = `db97504` + #186's two commits), in `/opt/data/the-st-wt/186-fetch-dates`,
never inherited from the branch this file was first written on (`180-mono` at `568a266`). Since then
#91's datapath merge and #186's View landing came in — #91 moved neither fold, and #186 changed only
`TheST.Emulator/View/` and `check-view`'s row count (80 → 88); neither touches anything this ticket
measures.

**Next ticket is #184.** It waits on nothing: #180 delivered the mono raster the block's other length
needs, and the owner's instruction of 2026-12-06 ("we should also use hardware's 50 066-Hz family … and
how it drops samples when the emulator is too slow") is the whole of the scope.

## §0 — the first thing, before any reading

```sh
cd /opt/data/the-st
git fetch origin && git log --oneline -1            # 903c127 at this writing; re-check, main moves
git worktree add /opt/data/the-st-wt/184-sound-frame -b 184-sound-frame origin/main
cd /opt/data/the-st-wt/184-sound-frame
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame   # git-ignored corpus, 1 GB, shared
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/                          # TOS image + .sym; boot and traces need both
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H boot --frames 1400 --out /tmp/b184
grep -E '^(digest_sha256|stream_sha256|frames_to_desktop|instructions|batches)=' /tmp/b184/run.state
#   expect 6ab0d3ca… / 7e1efb50…, 786, 6207381, 21803865   — the colour bar this ticket moves
$H boot --frames 1400 --monitor mono --out /tmp/b184m; echo exit=$?
grep -E '^(digest_sha256|stream_sha256|frames_to_desktop|instructions|batches)=' /tmp/b184m/run.state
#   expect bc8a5a3e… / 914d81a2…, 776, 6080058, 25369322   — the mono pair, blessed 2026-12-08
```

The env exports must sit in the same command string as the run. `roms/` and the corpus links are
git-ignored; a fresh tree checks the ROMs out empty and the harness then refuses the image by sha256.

**The mono boot exits `1`, and that is the ticket's arithmetic, not a broken tree.** Its G5 row reads
**5 715 groups** and **1 143 `DE` records** a frame, and G6 **214 `_frclock`** over 150 frames — all
against the **colour** catalogue (4 000 / 400 / 200), because the mono raster runs 1.428 rasters to a
641 024-tick machine frame and its window is 400 lines, not 200. Those rows are #180's inheritance and
**this ticket does not make them green** (they never enter its scope below); the pair the boot prints is
the bar, and both pairs are blessed constants in `scripts/cpu-shape-check.sh` (`EXPECT_*` and
`EXPECT_MONO_*`). Do not read the exit code as a precondition failure.

## What the tree hands you

- **The block's three sites, and the constant behind them.** `Sound.BlockEntries = (int)(Ticks.Frame /
  StepTicks)` (`src/TheST.Machine/Chips/Sound.cs:161`, `StepTicks = 128` at :47); `PublishBlock` adds
  `Ticks.Frame` to `_blockStart` (:920); and the chip's own frame wake is `Math.Min(_nextSample,
  _blockStart + Ticks.Frame)` while it plays, `_blockStart + Ticks.Frame` when it is stopped (:1116,
  :1123). `Ticks.Frame = 313 * Line` (`Clocks.cs:36`) = 641 024 — the machine frame, **not** the raster's.
- **The raster's own frame is one expression away.** `SystemControlUnit.RasterNow` (`Raster`:
  `LineTicks`, `Lines`, `FirstActive`, `Active`, `Groups`, `GroupTicks`, `DeAssert`, `LineBytes`)
  gives 313 × 2 048 = 641 024 colour and 501 × 896 = **448 896** mono; ÷ 128 = **5 008** and **3 507**
  entries exactly. `LineNow`/`FrameStart` are the counter's own origin (a mid-frame `$FF8260` write
  leaves the absolute grid — trap 5).
- **The census on this tip, from `/tmp/b184m`'s `run.report` and `run.state`** (mono boot, 150 frames on
  the desktop): video groups **5 715**/frame, `DE` records **1 143**, chunks **5 715**, Timer B **572**,
  HBL **1 431**/frame, `_frclock` **214** over 150 frames — each 1.428× the colour catalogue, because the
  catalogue counts a raster's window and the harness divides by a machine frame.
- **The block does not follow any of it yet**: `check-view`'s matrix rows all read `Block.Count: 5_008`,
  and the block's frame is 641 024 by code (`PublishBlock`), while the picture commits every 448 896 on
  mono — so `FrameSnapshot.NamesSameFrame` is false on mono **by construction** and true on colour. When
  the block follows the raster, three of those four rows change their count (3 507 on mono) and the stamp
  rows can assert `NamesSameFrame` on both tubes; `FrameSnapshotProjection.Of` is where the count comes
  from (`sound.BlockCount`).
- **The row counts to quote are this tip's**: `check-view` **88**, `check-video` **32**, `check-picture`
  **14**, `check-palette` **13**, `check-sound` **112**. Older briefs and `validate.sh`'s comments say
  76/80/30/13/106 — those are filing-day counts; re-read the check's own log, never the prose.

## The asks, in the order to take them

**1. The raster-following block.** Make `Sound` commit its block on the **current raster's** frame —
`RasterNow.LineTicks × Lines`, the same one source Video uses — and the entry count that period ÷ 128
(**3 507** mono, 5 008 colour). `BlockFirstTick` stays the frame's first tick on the raster's own grid, so
`NamesSameFrame` becomes true in both rasters. The chip must ask the System Control Unit (a public
accessor already exists), never a second constant.

**2. The 50 066-Hz family.** `SampleRates` is ADR 0001's `6 250 / 12 500 / 25 000 / 50 000`
(`Clocks.cs:93`); the hardware's is **6 258 / 12 517 / 25 033 / 50 066** — the board's 8.010613 MHz
oscillator over 1 280/640/320/160 (`research/memory-bus-slots.md`'s rate table, `derived` from Hatari
`src/dmaSnd.c:215-218` and the repo's `02-…:882-887`), so the model is **0.133 % slow in pitch and
tempo**. Take route (a) as the ticket proposes: a **32.32 accumulator inside the chip**, `period = 639.16`
ticks a sample and a 250 331 Hz PSG grain — one oscillator, no second timebase. `check-clocks` (G4) and
`check-sound`'s D2 (1 003.0 words a colour frame at 50 066) are the rows that move.

**3. The host seam.** `TheST.Emulator` resamples the published block to the host rate with the same
accumulator, and on overrun **drops the block, resyncs and reports the drop as a counted, named event**
(Hatari's `Sound_BufferIndexNeedReset` and its `Log_Printf` line; `design/sound-path.md` §2.4's "analog
tail" grows a resampler). One row for the ratio, one for the drop-and-resync.

**4. The prose.** `design/sound-path.md` §2.3 (the block's raster, replacing the sentence that says the
raster is this ticket's), §4.2 and §8's rate rows; `design/video.md` §10.4's last paragraph (the 1.428
sentence becomes "closed in #184"); the book's 3.1 §5 divergence row for the 0.133 % stops being true
and the list loses a row.

**5. The rows and the bar.** A new `check-<name>` for the resampler (the `check-palette` shape: a
`Program.cs` `case`, its `usage:` line, a `validate.sh` row) — do not add to `check-video`'s or
`check-picture`'s counts. The block's stamps and entries move the record stream, so **both** boots change:
post both pairs with their counts and `frames_to_desktop` and ask for the bless, exactly as #173 did.
Expect the fold to move *together* on both tubes: the block is one chip and its schedule is the ticket's
own change.

## Traps

1. **`Ticks.Frame` is not mode-dependent and must not be made so.** It is the machine's frame (ADR 0001,
   #173). The block *follows the raster*; the machine frame stays 641 024, and the snapshot's
   block-versus-picture comparison becomes a real comparison instead of a coincidence.
2. **The goldens are three kinds, and only one is the session's.** The scripted traces (`scu-scripted`,
   `mfp-scripted`) are the session's to re-bless with the summary quoted; the canonical boot pair is the
   owner's. A change in `Sound`'s commit period can move **both** scripted traces through the record `seq`
   column — read `ChipTrace`'s divergence block before assuming a rate row did it.
3. **`check-video`'s 32 rows and `check-picture`'s 14 are quoted baselines** (measured on this tip), and
   so are `check-view`'s 88 and `check-sound`'s 112. A count that moves for a stated reason is a
   measurement; one that moves silently reads as a regression.
4. **G8 is marginal on this host and red on the parent too.** #180 measured seven interleaved pairs:
   parent 6.60–8.32 ms, its tree 6.58–6.97, budget 6.68 — and #186's gate read 7.76 with the parent at
   8.10 / 8.46 / 8.00 under a sibling session's load. Alternating Release pairs with the `loadavg` beside
   each reading is the only honest series; never soften the budget, and quote a red row with its parent.
5. **A `$FF8260` write is reachable from the bus** (#180 fixed a mode register read at the wrong byte), so
   software selects a raster mid-run — and a raster change mid-line leaves the counter's origin off the
   absolute grid. `LineNow`/`FrameStart` exist for that; a consumer that re-derives `instant % LineTicks`
   lands in the neighbouring line.
6. **The mono desktop is drawn in inverse video.** EmuTOS writes `$FF8240 = $0FFF`, so the Shifter inverts
   and the screen RAM's set bits are the **black** pixels. `check-picture`'s mono row (every pixel of the
   screen's own bytes compared) is the shape to copy for any picture comparison on the boot's own bytes.
7. **The mono boot reaches the desktop at frame 776**, ten frames before colour, and its `--frame-out` is
   a 736 × 501 PPM (the picture inside it is 640 × 400 at column 16 / row 66).
8. **A silent chip still owes the block wake.** `_blockStart + Ticks.Frame` is the stopped chip's one
   wake; a raster-following period makes that wake 448 896 ticks on mono and 641 024 on colour, so both
   the woken and the stopped branches move — and the published block must still turn over even when
   nothing plays (`design/sound-path.md` §6.1's fourth event).

## Reading list

- `src/TheST.Machine/Chips/Sound.cs` (the block publish, `BlockEntries`, `StepTicks`, `Rate`, the
  requester's dates), `src/TheST.Machine/Clocks.cs` (`Ticks.Frame`, `SampleRates`, `SampleRate`).
- `design/sound-path.md` §2.1–§2.3 (the 250 kHz grid, the 5 008-entry block, the frame contract and its
  2026-12-06 correction), §4.2 (the sample clock), §6.1 (the run grain, the fourth event), §8.1 (D2) and
  §8.3 (the pair the frame wake moves).
- `research/memory-bus-slots.md`'s rate table (the 6 258 / 12 517 / 25 033 / 50 066 family and the slot
  cost per line) and `research/standard-parts-implementation.md` §4.2 (the 8.010613 MHz oscillator).
- Hatari: `src/dmaSnd.c:215-218` (`DmaSndSampleRates_STE`), `src/sound.c` (`Sound_Update`,
  `FreqRatio = (((int64_t)rate) << 32) / nAudioFrequency`, `Sound_BufferIndexNeedReset`),
  `src/falcon/crossbar.c:208-211` and `src/gui-sdl/dlgSound.c` for the four figures as text.
- `design/video.md` §10.4's closing paragraph, `research/memory-bus-slots.md` §1 for the mono line, and
  `tools/validation-harness/CheckView.cs`'s matrix rows with `src/TheST.Emulator/View/FrameSnapshot.cs`.
- `docs/handoffs/the-st-186-after-the-four-fetch-dates.md` — the session just before, and the spike's
  measurement method (four alternating Release pairs, the paired delta, the load quoted beside it).
