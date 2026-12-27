# #634 — after: the pointer's scale is the Display rectangle's (2 × 2.4215 colour, 1 × 1.108 mono)

> **Executed and landed 2026-12-27** on `origin/main` `341da4e6` (host `7aecd6e9d21c`), **PR #649,
> merged as `0c591690`** (parents `43918e8a` + `d62c2de3`). Ticket **#634**, one sitting,
> host-only. Base `341da4e6`; branch `634-pointer-scale`, worktree
> `/opt/data/the-st-wt/634-pointer-scale`; commits `a30231c6` (the scale: fractional X/Y from the
> Display rectangle), `dfdbedb2` (the docs: host-layer §5, ADR 0017 §3.4's dated amendment, ADR
> 0020's dated correction), `beacf65a` (merge of `origin/main` `aab4fbb3` — #571's figure kit),
> `481fb268` (merge of `origin/main` `43918e8a` — #564's stitched maps, the graded tree), then
> `d62c2de3` (this record and the closing brief). The graded tree's sources are the branch's
> post-docs tree byte for byte (`ls-tree -r 481fb268 -- src tools tests '*.sln' | sha256sum` =
> `d0bb983429c9…`, the same on `d62c2de3` and on the merge `0c591690`).

**Done is met.** A pointer count is one emulated pixel of displayed motion and the scale is that
pixel's size on the face: the tube's Display rectangle (`design/beam-raster.md` §6.6) over the
mode's picture's own pixels, times the integer zoom. At Z 1 that is colour low **2 × 2.4215**
(640 × 484.3 cells over 320 × 200), medium **1 × 2.4215** (the same cells over 640 × 200), mono
**1 × 1.108** (the SM124's 640 × 443.2 over 640 × 400); at zoom Z each axis times Z. The scale was
the 840 × 284 buffer's (2Z / Z, mono Z) — 17.4 % short vertically on the colour tube and 9.8 % on
the SM124 — and `PointerScale.Of` now takes `(mode, monitor, zoom)`, so the table is read for the
tube actually plugged in.

## Commits

- **`a30231c6` feat(#634): the pointer's scale is the Display rectangle's, X and Y fractional.**
  `PointerScale` becomes `record struct PointerScale(double X, double Y)`; `Of(FrameMode,
  FrameMonitor, int zoom)` = `Display.Width ÷ pictureColumns × zoom`, `Display.Height ÷
  pictureRows × zoom` from `MonitorGeometry.Of(monitor)`; `FrameModes.PictureOf(mode)` is the one
  home of the picture sizes (320 × 200, 640 × 200, 640 × 400; `ResolutionOf` built from it);
  `Counts(double hostPixels, double scale, ref double carry)` keeps `Math.Truncate` on the total,
  never on the scale. `SeamSession.Pointer` reads one `_projections.Window` snapshot (Monitor and
  Zoom) and resets `PointerAccumulator` when the scale changes (`_pointerScale`), because a zoom
  or mode change is a new scale, not a rounding debt. `FrameMode`'s 840 × 284 summary and
  `PointerScale`'s old table are rewritten as the rule in words.
- **`dfdbedb2` docs(#634): the pointer's scale in host-layer §5, a dated amendment in ADR
  0017/0020.** §5's pointer paragraph states the rule and the three pairs at Z 1; ADR 0017 §3.4
  gains a dated blockquote (the pairs above were the 840 × 284 raster's; the decision stands) and
  ADR 0020 a dated correction right after its Status (its consequence line keeps its text).
- **`beacf65a` Merge origin/main (aab4fbb3) into 634-pointer-scale: #571's figure kit.**
  `Analysis/Guide/Figures/`, `CheckGuideFigures.cs`, `validate.sh`'s new row and two handoffs —
  nothing this ticket touches. Clean merge.
- **`481fb268` Merge origin/main (43918e8a) into 634-pointer-scale: #564's stitched maps.**
  `Analysis/Guide/{LevelMaps,RgbImage}.cs`, `CheckGuide.cs`, `Program.cs`, `validate.sh`'s rows —
  nothing this ticket touches. Clean merge; the gate was re-run on it (`validate.sh`'s row count
  moved: 4 088 ok on `beacf65a`, 4 105 ok here).

## Witnesses

| witness | before | after |
|---|---|---|
| `check-input-post` | 38 ok: scale table low `2 × 2` / `4 × 4`, medium `1 × 2` / `2 × 4`, mono `1 × 1` / `3 × 3`, "medium's cell is not square, and the scale says so"; pointer leg counts spent **100** at Z 1, **50** at Z 2; two descriptions say "752 × 674" | **38 ok** (same count; 6 table rows rewritten): low `2 × 2.4215` / `4 × 4.843`, medium `1 × 2.4215` / `2 × 4.843`, mono `1 × 1.108` / `3 × 3.324`, each on its own tube; pointer leg counts spent **91** at Z 1 (X 50, Y 41) and **45** at Z 2 (X 25, Y 20, scale `4 × 4.843`); descriptions read "712 × 545" |
| red proof against the old `int` table (same signature) | — | **8 FAIL** assertions in `check-input-post` (6 table rows + the two pointer totals 100 / 50), **1 FAIL** in `check-picture` (`pointer 2 × 4 at Z 2`); green again after restore |
| `check-picture` | 23 ok; medium at Z 2 asserted `2 × 4`, "a Z × 2Z cell" | **23 ok**: `2 × 4.843`, "a 1 × 2.4215-cell pixel" |
| `check-geometry` / `check-seam` / `check-spool` / `scripts/check-layers.sh` | 51 / 23 / 66 / 16 ok | **51 / 23 / 66 / 16 ok** (unchanged) |
| `src/TheST.Machine` | — | `git diff --stat 341da4e6..481fb268 -- src/TheST.Machine` empty |
| folds, Debug `boot --frames 1400` on `481fb268` | EXPECT colour `82335cea` / `8c4f675e` / desktop 1121; mono `12c25539` / `7ab87ff8` / 1191 | **unmoved**: colour `82335cea320b75b5…` / `8c4f675eb487d285…` / 1121, pops 68 251.5; mono `12c25539dd573d0d…` / `7ab87ff80d0705ae…` / 1191, pops 73 460.0 (mono exit 1 — G5/G6 are the colour tube's, by design) — no bless owed |
| `scripts/validate.sh` on the clean tree at `481fb268` | — | **PASS — 4 105 ok, 0 FAIL**, stamp `runs/20261227T160619Z`; G8 10.78 ms a frame (budget 11.50, 9.78 desktop) — n 1399, i7-12700H × 20, 68 251.5 pops a frame (2.36 a bus cycle) |

**The sharpest proof** is the pointer leg's own count at the chip, read off `CountsSpent` — the
scan spends what `Move` queued: 100 host pixels each way at Z 1 low res spend **91** counts where
the old table spent 100, and 45 at Z 2 where it spent 50, with X unmoved (50 / 25) and only Y
short (41 / 20), which is the geometry's 484.3 ÷ 200 = 2.4215 rows a line and nothing else. The
red proof shows the new rows are not self-confirming: with the old table behind the same
signature they fail by name and number.

## Gate

`scripts/validate.sh` alone, clean tree at `481fb268` (nothing of the session running; loadavg
1.0–1.1, the box quiet), `TMPDIR=/opt/data/cache/scratch-634`, stamp `runs/20261227T160619Z`:
**PASS — 4 105 ok, 0 FAIL** (`GATE_EXIT=0`).

```
   ok    G8: 10.78 ms a frame of 20.03 (budget 11.50, 9.78 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)
```

The gate's own Debug boot at the same stamp reads the colour fold (`digest_sha256=82335cea…`,
`stream_sha256=8c4f675e…`, `frames_to_desktop=1121`, `pops_per_frame=68251.5`); the mono fold was
taken on the same commit with one Debug `boot --frames 1400 --monitor mono` (its `run.state` and
`run.report` copied into the main checkout's `runs/20261227T160619Z/mono-fold`:
`12c25539… / 7ab87ff8… / 1191`, pops 73 460.0). An earlier
run on `beacf65a` (before #564's merge) read 4 088 ok, 0 FAIL, G8 10.77 ms, stamp
`runs/20261227T151824Z`; it is superseded because #564 added a `validate.sh` row and moved the
compiled sources — the stamp quoted above is the merged tree's.

## Beside the ticket

- **Fixed in `dfdbedb2`**: ADR 0017 §3.4's 2026-12-10 amendment and ADR 0020's consequence line
  still stated the 840 × 284 pairs (2Z × 2Z, Z × 2Z, Z × Z); both keep their text and carry a
  dated #634 blockquote pointing at the table that is now the authority.
- **Fixed in `a30231c6`**: `FrameModes.PictureOf` keeps the three picture sizes in one place
  (`ResolutionOf` is built from it), so the scale and the status bar cannot disagree.
- **Not touched**: `ui/main.js` (the page already divides CSS pixels by `displayScaleX`/
  `displayScaleY` separately), `design/beam-raster.md`, `scripts/validate.sh`.
- Nothing filed: no defect found outside the ticket.

## Traps that turned out to be real

1. **The fractional scale does not survive `==` against a decimal literal** (`443.2 / 400` is
   1.1079999999999999, not `1.108`): the six table rows compare with `Math.Abs(scale - x) < 1e-9`,
   never `scale == new PointerScale(x, y)`.
2. **The brief's red proof (stash `PointerScale.cs`) does not compile once the signature carries
   the monitor**, because the new harness rows call `Of(mode, monitor, zoom)` and read `double`
   fields. Run it as the old rule behind the new signature (return `(2Z, 2Z)` / `(Z, 2Z)` / `(Z, Z)`
   from `Of`), rebuild the harness project alone, count the FAIL rows, restore.
3. **The carry is reset on the scale change, and the Z 2 total cannot see it**: with the reset
   Y is `floor(100 / 4.843)` = 20 (carry 0.6484); without it 0.2967 + 20.6484 = 20.945 → 20 too.
   The check asserts the total 45 and quotes the reset in its comment; the reset is the design
   choice (§5, `PointerAccumulator.Reset`).
4. **`origin/main` moved twice during the sitting** (`b7d199c6` → `341da4e6` at the worktree cut,
   then `aab4fbb3` — #571 landed — then `43918e8a` — #564 landed after the first gate): both
   inbound ranges were merged `--no-ff` and the gate re-run on the merged tree, because #564's
   `validate.sh` row retires the earlier stamp.

## Files

- `src/TheST.Emulator/Host/PointerScale.cs`, `src/TheST.Emulator/Seam/SeamSession.cs`
- `tools/validation-harness/CheckInputPost.cs`, `tools/validation-harness/CheckPicture.cs`
- `design/host-layer.md`, `docs/adr/0017-how-the-host-becomes-the-machine.md`,
  `docs/adr/0020-the-emulator-is-a-server-and-the-page-is-its-client.md`
- this record and `docs/handoffs/the-st-634-pointer-scale.md` (rewritten as the closing state)
