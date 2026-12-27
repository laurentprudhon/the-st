# #603 — after: the monitor geometry — the Display rectangle is the monitor's display size (PAR 0.844 / 0.422 / 1.010)

**Landed as `58105a87` (PR #635).** A1, A2 and A3 landed on `603-monitor-geometry` (code at
`10d745ed`, record at `4ece7b5d`, merged branch tip `62555ec6`) and the PR merged on 2026-12-27
with the owner's word *"ok, merge (ignoring G8)"* — he read the red row and authorised it, so the
row is **kept, not dropped as fixed**. The owner's Q1 ruling of 2026-12-27 is implemented (colour:
the SC1224's visible glass 240 × 180 mm → 712 × 545 cells at (76, 122); mono: the equal-border
crop kept → 672 × 521 at (0, 34)). `check-geometry` **51 ok**, `check-seam` 23, `check-spool` 66,
`check-layers.sh` 16; the folds are unmoved and no bless is owed. The gate
(`runs/20261227T084011Z`, commit `045b7e9d`, clean tree) was **3 956 ok and one FAIL — G8** (12.86
ms against the 11.50 ms budget), which the unchanged parent read too (13.23 ms in the same
window; 12.33 / 12.32 ms against the child's 12.55 / 12.59 ms in two interleaved pairs, pops
68 251.5 on every run). On a quiet box later (loadavg 1.09–1.21) Release `boot --frames 1400` read
child 11.35 / 11.29 ms against parent 11.45 / 11.52 ms, pops 68 251.5 throughout.

Base `bd2cb6d9` (origin/main); branch `603-monitor-geometry`, worktree
`/opt/data/the-st-wt/603-monitor-geometry`; commits `c8577856` (A1), `a29afb53` (A2), `045b7e9d`
(A3), `4ece7b5d` (the record and the closing brief); merges `33e7a0f5` (3a03696f), `4856b183`
(13fda083), `c5499702` (624090da), `10d745ed` (b47d2694), `62555ec6` (b51235ef); **landed as
`58105a87`** (PR #635, first parent `b51235ef`, no inbound between `62555ec6` and the merge).
The merged tree's proofs: `src/TheST.Machine` diff vs `b51235ef` empty; the ticket's paths diff
`62555ec6..58105a87` empty; Debug `boot --frames 1400` on `62555ec6` and on `b51235ef` alone
byte-identical (colour `82335cea… / 8c4f675e… / 1121`, pops 68 251.5, batches 58 633 305; mono
`12c25539… / 7ab87ff8… / 1191`, pops 73 460.0, batches 65 016 066). Host `7aecd6e9d21c`,
2026-12-27.

## Commits

- **`c8577856` feat(#603): the Display rectangle is the monitor's display size (PAR 0.844 / 0.422 /
  1.010).** `MonitorGeometryTable` gains `DisplayWidthMm`/`DisplayHeightMm` (216 × 160 / 210 × 130),
  `GlassWidthMm`/`GlassHeightMm` (240 × 180 colour, null mono — MT-21 gives only the display area),
  `MmPerColumn` 0.3375 / 0.328125, `MmPerRow` 0.33037 / 0.29332, `CellAspect` 1.0216 / 1.1187,
  `DisplayAspect`, `PixelAspect(columns, rows)` (0.84375 low, 0.42188 medium, 1.0096 mono);
  `AreaWidthMm`/`AreaHeightMm`/`AreaAspect` and `ScreenGeometry.ColourAreaAspect`/
  `MonoAreaAspect`/`AreaAspect` are deleted. `ScreenGeometry.DefaultCrop` = the glass over the
  display's own scale where the table carries one, else `EqualBorderCrop` (new).
  `screen-geometry` adds `cell { mmPerColumn, mmPerRow, aspect }`. `check-geometry` rewritten
  (48 → 51 ok); `check-seam`'s window row reads 712 × 545 (23 ok).
- **`a29afb53` feat(#603): the page draws face cells at the monitor's cell ratio.** `ui/main.js`
  `layout()` scales the canvas uniformly in millimetres from `cell.mmPerColumn`/`mmPerRow`;
  `pixelated` only when both axes are exact integer device multiples; the offscreen buffer
  untouched.
- **`045b7e9d` docs(#603): the display size rule in beam-raster, host-layer, video and
  validation.** `design/beam-raster.md` §6.2/§6.5/§6.6 (the one rule, the per-axis cells, the PARs,
  the glass and equal-border windows, the pots caveat); `design/host-layer.md` §5 rewritten on the
  tube-face rule (the 840 × 284 buffer table and its two residuals were stale vs §6.6; the pointer
  paragraph drops the even-zoom clause the tree no longer has); `design/video.md` §5.1 on the
  Display ↔ display-size rule; `design/validation.md` H3.
- Merges: `33e7a0f5` (3a03696f — #614/#558/#604/#559), `4856b183` (13fda083 — #608/#561/#622/#623),
  `c5499702` (624090da — #631's briefs), `10d745ed` (b47d2694 — #624/#633). None touched this
  ticket's files; the inbound `ui/main.js` edit is in `uploadDisk()` (#334), the inbound
  `Projections.cs` edit in `ImagesJson()`/`StoreJson()` (#334).

## Witnesses

| witness | before | after |
|---|---|---|
| `check-geometry` | 48 ok, "the face's cells are square on the tube's area", cells 0.21094 × 0.21108 (colour) / 0.23438 × 0.23423 (mono), default 752 × 674 colour / 672 × 521 mono | **51 ok**: Display maps to 216 × 160 / 210 × 130 mm at 0.33750 × 0.33037 / 0.32812 × 0.29332 mm a cell (1.0216 : 1 / 1.1187 : 1); PAR 0.8438 / 0.4219 / 1.0096; colour window 712 × 545 at (76, 122), borders 36 / 30 |
| `check-seam` | 23 ok, colour window 752 × 674 | 23 ok, colour window 712 × 545 |
| `check-spool` / `check-layers.sh` | 66 ok / 16 ok | 66 ok / 16 ok |
| the page (browser, probe :8096, 1500 × 1150, Debug) | one uniform fit factor; cells drawn square | canvas 712 × 545 device px, CSS box 974 × 730 → **cell ratio 1.02130** (table's 1.0216, floor rounding); Display inside it 875.5 × 648.7 CSS px = **1.3496 : 1** (216 : 160 = 1.35); `theStCanvas()` digest of the offscreen buffer unchanged |
| folds, Debug `boot --frames 1400` | EXPECT_DIGEST `82335cea`, EXPECT_STREAM `8c4f675e`, desktop 1121; mono `12c25539` / `7ab87ff8` / 1191 | **byte-identical** on the merged tree and on origin/main (`624090da`) alone; pops 68 251.5 / 73 460.0, batches 58 633 305 / 65 016 066. No bless is owed |
| `src/TheST.Machine` | — | diff vs origin/main empty (and vs the base) |

**The sharpest proof** is the geometry check's PAR rows: they read the monitor's pixel aspect off
the Display rectangle's own mapping (216 mm / 320 px against 160 mm / 200 lines → 0.8438), so the
rule and its consequence are one assertion; the browser reading (1.02130 against the table's
1.0216) is the cross-check that the CSS box carries it, and the folds say the machine did not
move.

## Gate

`scripts/validate.sh` alone, clean tree at `045b7e9d`, `TMPDIR=/opt/data/cache/scratch-603`, stamp
`runs/20261227T084011Z`: **3 956 ok, one FAIL** —

```
   FAIL  G8: 12.86 ms a frame of 20.03 (budget 11.50, 12.37 on the desktop) — n 1399, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 68251.5 pops a frame (2.36 a bus cycle)
```

The row is the host's and the parent's. `origin/main` at `3a03696f` (unchanged parent, same
Release harness, `boot --frames 1400`) read **13.23 ms** while the gate ran (a sibling's gate in
`/opt/data/the-st-wt/334-546-loose-ends` held the box; its own G8 read 12.75 ms). Two interleaved
Release pairs at load 2.3–2.5:

| pair (load parent / child) | parent `3a03696f` | child (merged) | desktop parent / child | pops |
|---|---|---|---|---|
| 1 (2.51 / 2.40) | 12.33 ms | 12.55 ms | 11.36 / 11.66 | 68 251.5 both |
| 2 (2.49 / 2.35) | 12.32 ms | 12.59 ms | 11.61 / 11.75 | 68 251.5 both |

At load 3–5 (later sibling boots and a decompile): parent 14.54 / 14.67 ms, child 14.34 / 14.55
ms. The 11.50 ms budget is the owner's word of 2026-12-20 on #467, 0.19 ms above the 11.31 ms
quiet median measured then; the box never read quiet in the sitting that graded the tree. Later,
on a quiet box (loadavg 1.09–1.21), Release `boot --frames 1400` read child **11.35 / 11.29 ms**
against parent **11.45 / 11.52 ms** (desktop 10.50 / 10.18 and 10.16 / 10.69; pops 68 251.5
throughout) — the child under the budget, the parent at it. No full gate re-run was taken on the
quiet box: the owner read the red row and authorised the merge ("ok, merge (ignoring G8)"), so
the red row is kept in this record.

## Beside the ticket

- **Filed #634** — `PointerScale`'s Y is still the 840 × 284 raster's (low/medium 2Z against 2.42
  face rows a line, mono Z against 1.108), unchanged since #408; #603 made the picture's cells
  physical, so the pointer's vertical lag is the remaining mismatch. Not fixed here.
- `scripts/validate.sh`'s step title for check-geometry still reads "750 x 556 colour and 672 x
  416 mono (#231)" — stale since #408; not touched (editing the gate script retires its stamp).

## Files

- `src/TheST.Emulator/Host/MonitorGeometry.cs`, `Host/ScreenGeometry.cs`, `Seam/Projections.cs`
- `ui/main.js`
- `tools/validation-harness/CheckGeometry.cs`, `CheckSeam.cs`
- `design/beam-raster.md`, `design/host-layer.md`, `design/video.md`, `design/validation.md`
- this record and `docs/handoffs/the-st-603-monitor-geometry.md` (rewritten as the closing state)
