# 180 — the monochrome path, the remainder

> **CLOSED — 2026-12-08, the owner's bless in hand ("bless the folds").** The bar `scripts/cpu-shape-check.sh`
> now carries **two** folds — the colour pair and the mono machine's, `EXPECT_MONO_DIGEST/STREAM/DESKTOP =
> bc8a5a3e / 914d81a2 / 776`, blessed in `cbcaabb` — and the bar's stamp `runs/20261208T211049Z` reads
> `folds PASS` and `mono fold PASS` (G8 red at 6.80 ms of 6.68 and within the parent's +0.3 ms, which is
> #176's row: "the absolute budget is a host reading"). **Every ask is in.** The paint,
> the snapshot's matrix, the prose, the mono boot and the harness rows landed on `180-mono`, rebased onto
> `main`'s #185: `abab779` (the paint, `PaintMonoGroup`, the mode-register fix, the group arithmetic, the
> tube's rest level, `LineNow`/`FrameStart`, the matrix, `--monitor`), `6742827` (the prose), `568a266`
> (the scripted goldens, re-blessed with their summaries). **The colour pair is unmoved** —
> `6ab0d3ca…` / `7e1efb50…`, desktop 786, 6 207 381 instructions — and **the mono machine has its own**:
> `bc8a5a3e…` / `914d81a2…`, desktop 776, 6 080 058 instructions, asked for below; and **amended the same
> day on the owner's instruction, the mono buffer is the raster with its border — 736 × 501, picture at
> column 16 / row 66, border always black (`524fed0`: the paint, the two rows that asserted 640 × 400 and
> every doc block moved with it; both boot pairs unmoved, because the border is painted pixels rather than
> records). Rows: `check-video`
> 22 → **32**, `check-view` 76 → **80**, `check-picture` 10 → **14**, `check-gpip-port` 20 (its two mono
> rows corrected). The record is issue #180's comment of 2026-12-08. Successor:
> `the-st-184-the-block-follows-the-raster.md`.

**Brief for the next session, 2026-12-06, written on host WSL (12th Gen i7-12700H).** The numbers below were
taken on branch `180-mono` at **`13a8d3e`** and re-taken after the build, not inherited. `main` is **not** this
tree: #173 is blessed and closed on `main`, and this branch carries #180's first two slices unmerged.

**Next ticket is #180** — this file is its remainder, not its start. The small alternative is **#184** (the
50 066-Hz family and the host resampler), which is filed and **waits on #180** because it owns the rule that the
block follows the raster: mono's block is 3 507 entries (448 896 ÷ 128), the colour one 5 008. Whoever opens
#180 should not open #184 first.

## §0 — the first thing, before any reading

**A worktree already exists. Do not create one.** Two slices are landed on it and a second `worktree add` off
`main` loses them.

```sh
cd /opt/data/the-st-wt/180-mono
git log --oneline -3                 # 13a8d3e, 048ff21 — the two slices, on branch 180-mono
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame   # git-ignored corpus, 1 GB, shared
cp -a /opt/data/the-st/roms/. roms/                          # TOS image + .sym; boot and traces need both
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release
./tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --out /tmp/b180
grep -E '^(digest_sha256|stream_sha256|frames_to_desktop|instructions)=' /tmp/b180/run.state
#   expect 6ab0d3ca… / 7e1efb50…, 786, 6207381   — the blessed colour pair, unmoved
./tools/validation-harness/bin/Debug/net11.0/validation-harness check-video | tail -3
#   expect video PASS, 22 rows — five of them the SM124's
./tools/validation-harness/bin/Debug/net11.0/validation-harness check-gpip-port | tail -3
#   expect gpip-port PASS, 20 rows — two of them the SM124's
```

The env exports must sit in the same command string as the run: a fresh shell and a `background=true` call do
not inherit a previous call's `export`, and the harness then fails with "You must install .NET". `roms/` and
the corpus link are git-ignored; `research/vendor/` is **not** in this worktree and nothing here needs it.

## What the tree hands you

**`048ff21` — `MONOMON` is an input.** `TheST.Machine.Monitor` (`Colour | Mono`) is a start-up parameter of
`Machine` (`Machine(Monitor monitor = Monitor.Colour)`), held for the machine's life; `TimersAndEvents` drives
`GPIP7` with `SINT ^ _monoMonitor`, so the colour tube is the identity and the SM124 inverts. `MfpBench.Bench`
takes a `Monitor`; `CheckMfpPort.TheMonoMonitorInvertsTheLine` is the row (idle `$FB`, frame end `$7B`).

**`13a8d3e` — the SM124's raster is real.** `SystemControlUnit.Raster` holds two static values and
`Current` picks by `Video.Raster` (i.e. `$FF8260 & 3 == 2`), read at each scheduling decision:

| | colour | SM124 |
|---|---|---|
| line | 2 048 ticks | **896 ticks (224 clocks, 28 µs)** |
| lines | 313 | **501** |
| window | 39…238, 200 active | **66…465, 400 active** |
| group | 64 ticks | **16 ticks** |
| groups a line | 20 | **40** |
| `DE` opens | 56 ticks | **16 ticks (clock 4)** |
| frame | 641 024 | **448 896 = 501 × 896** |

Published constants on the SCU: `MonoLineTicks 896`, `MonoLines 501`, `MonoFirstActive 66`, `MonoActive 400`,
`MonoGroups 40`, `MonoGroupTicks 16`, `MonoDeAssert 16`; the colour ones are untouched. `LineAt` walks the
current raster. `VsyncLines = 19` is named and its provenance is written down (the manual prints the sync's
*position*, no source here gives the width in high res).

**Green and must stay green:** `check-clocks`, `check-counters` (10 rows), `check-phases`, `check-window`,
`check-bus`, `check-arbitration`, `check-video` (22), `check-picture`, `check-gpip-port` (20), `check-sound`,
`check-sound-boundary`, `check-timer-a`, `check-mfp-corners` — thirteen checks, zero failures on `13a8d3e` —
and the colour boot pair above. A red one means the change you just made broke the colour machine, not the
mono one.

**What is not there at all:** Video paints colour only. `_mono` (640 × 400) exists and nothing writes it;
`PaintGroup`, `RowStart`, `FillBorder`, `CommitPicture` and `FrameCompletions` are all colour geometry; the
`Frame`/`FrameFirstTick` snapshot is the colour raster's; `check-view` has no matrix; `design/video.md` §10.4
is still the open question.

## The asks, in the order to take them

**1. Video's mono paint** — the only ask that turns the raster into a picture.

- Ask the SCU for the geometry rather than re-deriving it: either make `Current` public or add accessors
  (`RasterNow`), and keep **one** source for 896/40/16/16 — two copies of these numbers is the bug this ticket
  would then have to find.
- One group = **one MD word = 16 pixels**, written into `_mono` at row `line - MonoFirstActive`, column
  `group * 16`. The mono raster has no border inside its buffer: 640 columns are the picture
  (`design/video.md` §5), and the border is *black by rule*, not a filled area.
- Palette bypassed: a pixel is black or white by the word's bits, and **colour 0's bit 0 selects inverse
  video** — the same latch `RegisterPalette(0, …)` already holds (`research/gst-shifter-implementation.md`
  §6 item 9: "a second copy of bit 0 of the first palette register … both registers are updated together").
- Witness: `check-video` rows — 640 × 400 buffer, one word a group with the two halves equal, a known pattern
  reading black on 0 and white on 1, the inverse flipping it, and every one of the 400 rows painted.

**2. The snapshot and the view's matrix** — #161's `FrameSnapshot` must say *which raster* it carries.

- `FrameSnapshot`/`FrameSnapshotProjection` (`src/TheST.Emulator/View/`) carries the picture and the block with
  their first ticks. In mono the picture is 640 × 400 of a **448 896-tick** raster, not 840 × 284 of 641 024.
  The raster and the geometry must follow `Video.Raster`, never a relabel.
- `check-view`'s raster row grows into the matrix #180's body names: colour tube + low/medium → 840 × 284 with a
  picture; **mono tube + high res → 640 × 400 with a picture** (this ticket flips #161's `Picture = null`);
  the two incoherent pairs → no picture, block half unchanged. The matrix is the *host's* reading of a
  coherent pair; the **machine** follows `$FF8260` alone, as both reference emulators do.

**3. The prose** — `design/video.md` §10.4 closes with the three candidates recorded beside the number used
(66/400/34 from MT-9 p.9 and MT-21 p.10; Hatari's 34/67; Steem's 61/40), the origin stated (**line 0 is
VSYNC**), and the scope capture named as the falsifier. `design/sound-path.md` §2.3's mono bullet says which
raster the snapshot carries. `design/timers-and-events.md` already carries the `MONOMON` note.

**4. The mono boot and its own pair** — **it cannot share the colour digest.** `GPIP7` reads inverted from
reset, so TOS takes a different path from the first frame: the mono machine needs its own `EXPECT_*` triple and
the owner's bless, asked with both trees' boots exactly as #173's was. Land the machine-side rows first; the
pair's re-cut is a `bless(#180)` commit after the merge, never inside the PR.

**5. The gate** — a `check-video`/`check-view` step already exists in `scripts/validate.sh`; the mono rows ride
in those steps. `scripts/cpu-shape-check.sh` is untouched by this branch and must not be edited here: the
colour pair it asserts is unmoved, and the mono machine is a *synthetic* machine in the checks, never the boot.

## The bar to reproduce

| witness | command | expected |
|---|---|---|
| colour folds | `boot --frames 1400` | `6ab0d3ca…` / `7e1efb50…`, desktop 786, 6 207 381 instructions |
| video | `check-video` | PASS, 22 rows (5 mono) |
| gpip-port | `check-gpip-port` | PASS, 20 rows (2 mono) |
| counters | `check-counters` | PASS, 10 rows |
| the thirteen | the list above | 0 `FAIL` each |

All figures are `13a8d3e`'s, taken after a Debug and a Release build, tree clean.

## Traps

1. **Never stage by directory after a rebase.** `git add src/ tools/` on a branch rebased onto an older `main`
   records that tree's older files as edits and **deletes** whatever a neighbouring ticket added — it happened
   to #178's `CheckPicture.cs` and its `validate.sh` step on `main` this same day, and the gate passed because
   the row that would fail was the one deleted. Stage the files you mean, read `git status` for `D` rows, and
   after landing run `git diff --name-status <old-tip>` — an `A` or `D` you did not intend is a peer's work.
2. **`MachineModel` is not a global alias.** It is declared per file in the harness; `CheckVideo` has only
   `TheST.Machine.Machine`. A row that copies `new MachineModel(...)` from another check fails to compile with
   CS0246 and the *stale binary* then runs the old rows and prints PASS — the trap inside the trap.
3. **`Raster.Colour` must qualify the outer class's constants.** Inside the struct, `LineTicks` resolves to the
   struct's own field; the initializer needs `SystemControlUnit.LineTicks` (CS0236 otherwise).
4. **`Current` is read per scheduling decision, so a mid-frame `$FF8260` write changes the line length in
   flight.** That is the hardware's behaviour (the counter reloads on the write), and it means a row that
   switches the mode mid-frame is testing a real edge — decide what it should assert before writing it, and
   never cache `Current` in a field.
5. **The colour pair is the invariant, not a casualty.** Every slice of this ticket must leave
   `6ab0d3ca…`/`7e1efb50…` byte-identical: mono is a synthetic machine, and a moved colour digest means the
   `Current` indirection leaked into the colour path.
6. **#173's frame is colour-only.** `Ticks.Frame` is 641 024 and the block is published on it; mono's 448 896 is
   a *raster* figure. The rule that the block follows the raster is **#184's**, not this ticket's — do not
   change the block here, and do not "fix" `Ticks.Frame` to be mode-dependent.
7. **Steem's `TOS ≥ 1.06` guard on the `GPIP7` XOR is not copied**, and the reason is in
   `design/timers-and-events.md`: the XOR is the chip's, and the guard is a workaround for older TOS. If a mono
   boot's `GPIP7` reads inverted where TOS expects otherwise, the finding is a TOS behaviour, not a licence to
   add a version check.
8. **The 19-line `VSYNC` width in mono is a declared value.** The manual's chart gives the sync's *position*
   (the one-line interval), not its width; do not present it as a reading, and if a source appears, correct it
   in place with its date.

## Reading list

- `research/standard-parts-implementation.md` §3.1 row 15 and its `derived` paragraph — `MONOMON` pin 15,
  `U209D`, the XOR.
- `research/memory-bus-slots.md` §1 (the 224-clock mono line, `DE` 4–163, 112 slots) and the 640×400 table.
- `research/gst-shifter-implementation.md` §6 item 9 (colour 0's bit 0 as the inverse latch) and §5 (the
  `BLANK` edges, asserted at 184 in mono).
- `design/video.md` §5 (the mode selects the buffer), §9 (the snapshot), §10.4 (the open point this closes).
- `design/timers-and-events.md` — the 2026-12-06 note on `MONOMON`.
- `docs/adr/0016-three-projects-three-namespaces.md` — the three-project split behind "the host chooses the
tube, the machine owns the raster"; the ticket body states the seam, the ADR states why it has to be a seam.
- `src/TheST.Machine/Chips/SystemControlUnit.cs` (the two `Raster` values, `Current`, the fifteen scheduling
  sites) and `Chips/Video.cs` (`PaintGroup`, `RowStart`, `CommitPicture`, `_mono`).
- Hatari `src/includes/video.h` (`SCANLINES_PER_FRAME_71HZ 501`, `CYCLES_PER_LINE_71HZ 224`,
  `VIDEO_START_HBL_71HZ 34`) and `src/video.c:4526` (`if ((IoMem_ReadByte(0xff8260) & 3) == 2)` → 71 Hz); Steem
  `steem/code/draw.h` (`SCANLINE_TIME_IN_CPU_CYCLES_70HZ 224`, 61/400/40) and `steem/code/psg.cpp:528`
  (`GPIP7 = COLOUR_MONITOR ^ dma_sound_control`, guarded by `tos_version>=0x106`).
