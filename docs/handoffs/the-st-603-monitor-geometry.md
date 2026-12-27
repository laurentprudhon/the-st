# #603 — the monitor geometry: the Display rectangle is the monitor's display size

> **Closing state, written 2026-12-27; landed as `58105a87` (PR #635, host `7aecd6e9d21c`)**.
> The program this file was (written 2026-12-26 on the batch tree `5bdd144f`) is executed: **A1,
> A2 and A3 landed**; the gate's G8 red row was read by the owner, who authorised the merge. The
> record is `docs/handoffs/the-st-603-after-monitor-geometry.md`.

## Next ticket

**#564 — stitched level maps** (`docs/handoffs/the-st-564-stitched-maps.md`, open, brief on `main`;
its §0 step 0 waits for `Merge #565`, whose branch `565-guide-builder` is in flight). The frontier
is the book's: #565 (guide builder), then #564, then the chapters #572–#575 (`the-st-software`).
Nothing is open in this ticket's area — its residue is #634 below.

## 1. What the tree hands you (on branch `603-monitor-geometry`, `10d745ed`)

**The one rule, landed:** the Display rectangle is the monitor's display size (owner's ruling
2026-12-26, #415 → #603).

| monitor | Display (face cells) | display size (manual) | mm per column × row | cells | PAR |
|---|---|---|---|---|---|
| colour SC1224 | 640 × 484.3 | 216 × 160 mm (glass 240 × 180) | 0.3375 × 0.33037 | 1.0216 : 1 | 0.844 low / 0.422 medium |
| mono SM124 | 640 × 443.2 | 210 × 130 mm | 0.328125 × 0.29332 | 1.1187 : 1 | 1.010 |

- `MonitorGeometryTable` carries `DisplayWidthMm`/`DisplayHeightMm`, `GlassWidthMm`/`GlassHeightMm`
  (colour 240 × 180 mm; mono null — its manual gives only the display area), `MmPerColumn`,
  `MmPerRow`, `CellAspect`, `DisplayAspect`, `PixelAspect(columns, rows)`. The old
  `AreaWidthMm`/`AreaHeightMm`/`AreaAspect` are gone.
- **Default window (Q1 answered 2026-12-27):** colour = the SC1224's visible glass 240 × 180 mm at
  0.3375 × 0.33037 mm a cell = 711.1 × 544.8 face cells, centred on Display → **712 × 545 at
  (76, 122)**, borders 36 / 30; mono = `EqualBorderCrop` kept → **672 × 521 at (0, 34)**
  (`ScreenGeometry.DefaultCrop` picks the glass where the table has one, else the equal-border
  crop).
- `screen-geometry` carries `cell { mmPerColumn, mmPerRow, aspect }`; `ui/main.js` `layout()` fits
  uniformly in millimetres from it (non-uniform in device pixels; `pixelated` only when both axes
  are exact integer multiples) and leaves the offscreen buffer untouched.
- Counts on `10d745ed`: `check-geometry` **51 ok**, `check-seam` 23, `check-spool` 66,
  `check-layers.sh` 16; folds unmoved (colour `82335cea… / 8c4f675e… / 1121`, mono `12c25539… /
  7ab87ff8… / 1191`, pops 68 251.5 / 73 460.0) — no bless owed.
- Docs: `design/beam-raster.md` §6.2/§6.5/§6.6, `design/host-layer.md` §5 (rewritten on the tube
  face), `design/video.md` §5.1, `design/validation.md` H3.

## 2. What is left

### 2.1 Nothing — landed

Landed as `58105a87` (PR #635, merged 2026-12-27 with the owner's word "ok, merge (ignoring G8)").
The gate on the clean tree at `045b7e9d` (stamp `runs/20261227T084011Z`) was 3 956 ok and one
FAIL — G8: 12.86 ms a frame against the 11.50 ms budget (68 251.5 pops a frame); the unchanged
parent read 13.23 ms in the same window, and on a quiet box (loadavg 1.09–1.21) Release
`boot --frames 1400` read child 11.35 / 11.29 ms against parent 11.45 / 11.52 ms. The red row is
kept in the record (`docs/handoffs/the-st-603-after-monitor-geometry.md`) — it is the host's and
the parent's, not this ticket's.

### 2.2 #634 — `PointerScale`'s Y is still the 840 × 284 raster's

Filed from this sitting (not fixed here): `PointerScale.Of` returns low 2Z × 2Z, medium Z × 2Z,
mono Z × Z — while a picture line is 2.4215 face rows in colour and 1.108 in mono. See #634 for
the measurement, the rows that pin it and the witness.

## 3. Traps paid for in this sitting

1. **A brief forecast is not a measurement**: the brief said "check-seam unchanged" — its count
   stayed 23, but the window row it asserts moved with Q1 (752 × 674 → 712 × 545). Read the row's
   numbers after the ruling, not only its count.
2. **The box was never quiet** — two sibling gates and several sibling Debug boots; G8 read
   12.3–14.7 ms on the unchanged parent. Quote the parent's series beside the child's, never the
   gate's single number alone.
3. **`origin/main` moved four times** during the sitting (#614/#558/#604/#559 → #608/#561/#622/#623
   → #631 → #624/#633); each merge was clean and no inbound file overlapped `layout()`,
   `ScreenGeometryJson` or the geometry table. Re-prove the folds on the merged tree against the
   inbound tip alone.
4. **`grep -c '^ *ok'` counts the check's own rows** (51 / 23 / 66); the gate's row pattern
   `'   ok '` reads 58 for check-spool (a row indented two spaces). Quote the pattern with the
   number.

## 4. Reading list

- `docs/handoffs/the-st-603-after-monitor-geometry.md` (the record).
- PR #635; #603 body; #415's measurement and close comments; #634.
- `src/TheST.Emulator/Host/{MonitorGeometry,ScreenGeometry}.cs`; `Seam/Projections.cs`
  `ScreenGeometryJson`; `ui/main.js` `layout()`; `tools/validation-harness/CheckGeometry.cs`.
- `design/beam-raster.md` §6.2, §6.6; `design/host-layer.md` §5; `design/video.md` §5.1.
- Sources: SC1224 V2 owner's manual p.10; SM124 service manual MT-21 §4; hatariB `core/core.c`.
