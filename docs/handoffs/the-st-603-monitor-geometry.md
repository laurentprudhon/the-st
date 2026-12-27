# #603 — the monitor geometry: the display rectangle is the monitor's display size

> **Brief written 2026-12-26 on the batch branch's graded tree `5bdd144f`** (PR #608, host
> `7aecd6e9d21c`), the successor of the closed #415 (the aspect check) and the residue of
> `docs/handoffs/the-st-334-546-loose-ends.md`. Every number below was taken on that tree; re-take
> them on the tip you cut from (its `check-geometry` 48 ok, `check-seam` 23, `check-spool` 66,
> `check-boot-image` 27/29, `check-serve` 20 were taken there).

## Next ticket

**#603 — Monitor geometry: the Display rectangle is the monitor's display size (PAR 0.844 / 0.422 / 1.010)** —
the one open ruling it carries is the window around the picture (ask it first, §1 Q1). Small alternative:
none named; it is a host-only geometry change and can be taken alone.

## Q1 — the one ruling asked before editing

The owner's ruling of 2026-12-26 (in #415): *"emulating as closely as possible the original atari
color and mono monitors: we must scale the host rendering to match as closely as possible the
original screen rendering"*. The rule is measured and settled (#415's measurement comment and #603):
the active picture is the monitor's display size. **What stays open is the window shown around the
picture** — ask in the first message:

1. Keep the current equal-border default crop, in face cells (colour 752 × 674, mono 672 × 521);
2. The monitors' visible glass: colour SC1224 240 × 180 mm = 711.1 × 544.8 face cells (Display +
   35.6 columns / 30.3 rows a side); the SM124 manual gives no glass size — at the new scale its
   field is 896 × 555 cells = 294 × 162.8 mm (the black surround is the raster's own blanking plus
   unscanned glass).

**Recommended: (2) for the colour tube** (the spec sheet gives the glass) **and, for mono, the
Standard crop's 672 × 521 cells kept as the window** (its border is ~2.5% / 8.7% a side against the
SM124's observed "about .5 inch or more" black surround): the page then shows what the monitor's
front shows. If he picks (1), the change is the mm scale alone.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 MSBUILDDISABLENODEREUSE=1
export TMPDIR=/opt/data/cache/scratch-603; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 603-monitor-geometry /opt/data/the-st-wt/603-monitor-geometry origin/main
cd /opt/data/the-st-wt/603-monitor-geometry
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-geometry | tail -1          # geometry PASS (48 ok today: the §6.6 table, default 752 × 674 colour / 672 × 521 mono, integer zoom, centred crops)
$H check-seam | tail -1              # seam PASS (23 ok)
$H check-spool | tail -1             # spool PASS (66 ok)
```

`scripts/validate.sh` is the gate on the final tree: run it **alone** and on a clean tree
(`TMPDIR=/opt/data/cache/scratch-603`, which must exist). Folds are unmoved (`src/TheST.Machine`
untouched): Debug `boot --frames 1400` colour `82335cea… / 8c4f675e… / 1121`, mono
`12c25539… / 7ab87ff8… / 1191` — no bless owed.

## 1. What the tree hands you

**The rule, measured (#415's last comment, #603's body):**

| monitor | Display rect (face cells) | display size (manual) | mm per column × row |
|---|---|---|---|
| colour SC1224 | 640 × 484.3 | **216 × 160 mm** (640 × 200 dots; glass 240 × 180) | **0.3375 × 0.33043** |
| mono SM124 | 640 × 443.2 | **210 × 130 mm** (640 × 400 dots) | **0.328125 × 0.29332** |

Target PAR: **0.844** low / **0.422** medium / **1.010** mono; picture aspect **1.35 : 1** / **1.615 : 1**.

| where | the tree today | what moves |
|---|---|---|
| `src/TheST.Emulator/Host/MonitorGeometry.cs` `MonitorGeometryTable` | `AreaWidthMm/AreaHeightMm` + face grid only; `Colour = (1024, 758, 216, 160)`, `Mono = (896, 555, 210, 130)`; cells **square** | per-axis mm from Display ↔ display size (`MmPerColumn`, `MmPerRow` or a `CellAspect`), Display 216×160 / 210×130 mm |
| `ScreenGeometry.cs` | crops + integer zoom in cells; `DefaultCrop` = Display + equal borders of Standard (colour 752 × 673.3, mono 672 × 520.6 cells) | window per Q1; keep the integer-zoom arithmetic; the page needs the x : y cell ratio |
| `Seam/Projections.cs` `ScreenGeometryJson` | writes the crop/zoom/window/rects in cells; no mm | carry the mm-per-cell ratio (or `cellAspect`) the page must draw at |
| `ui/main.js` `layout()` (~:646-676) | fits `nativeW/nativeH` uniformly and sets `canvas.style.width/height`; integer fit → `pixelated` else `auto` | non-uniform sizing using the ratio: colour ×1.0217, mono ×1.1176 on x against today; `theStCanvas()` digests are of the offscreen buffer (unchanged) |
| `tools/validation-harness/CheckGeometry.cs` | 48 ok, incl. "the face's cells are square on the tube's area" (:292-305) | that row becomes "Display maps to the monitor's display size"; add the three PAR rows (±0.001) and the window row per Q1; count moves |
| `design/beam-raster.md` §6.2, §6.6 | "216 × 160 mm (square cells at 4.74/mm)", "210 × 130 mm (square cells at 4.27/mm)"; crops and equal-border default | rewrite the mm lines; §6.6 crops in face cells stay |
| `design/host-layer.md` §5 | buffer table (840 × 284 words, 750 × 556 window, the 9.53 % / 4.8 % residuals) — stale vs §6.6 | rewrite §5's mm rows on the new rule (or point at beam-raster §6.6 as the table) |
| `design/video.md` §5.1 | "840 ÷ 216 = 0.2571 mm a buffer column", "0.91 / 0.46", "square-pixel output would stretch it by 2.2×" — the same wrong mapping (buffer → area) | rewrite on the Display ↔ display-size rule (PAR 0.844 / 0.422 / 1.010; "square pixels would make the 320×200 picture 1.6 : 1") |

## 2. The asks

### A1 — the mm rule (one commit)

`MonitorGeometryTable` carries the per-axis mm derived from Display ↔ display size; `ScreenGeometry`
and `screen-geometry` carry what the page needs; `CheckGeometry` rows: Display = 216 × 160 mm
(colour) / 210 × 130 mm (mono), PAR 0.844 / 0.422 / 1.010, and the window per Q1. **Witness:**
`check-geometry` (its new count) and `check-seam` unchanged.

### A2 — the page draws cells at the ratio

`ui/main.js` `layout()` sizes the canvas non-uniformly by the ratio and fits on mm dimensions;
integer fit rule stays (an exact integer ratio on both axes). **Witness:** `check-geometry`
(no page row exists — the look is the owner's, M1); a browser check is optional: a 640 × 200 test
picture's bounding box measured in canvas pixels is 216 : 160 (±1 px).

### A3 — the docs

`design/beam-raster.md` §6.2/§6.6, `design/host-layer.md` §5, `design/video.md` §5.1 rewritten in
the same docs commit as A1/A2 (one rule, three files; no stale mm table left).

**Bar:** host only — `git diff --stat <base>..HEAD -- src/TheST.Machine` empty; folds unmoved
(above); `scripts/validate.sh` PASS alone on the clean tree; `check-geometry`'s new count, the
other rows as today (`check-seam` 23, `check-spool` 66, `check-boot-image` 27/29, `check-probe` 50,
`check-serve` 20, `check-trace` 1, `check-host-loop` 27).

## 3. Traps

1. **The spec numbers are the active picture, not the raster.** SC1224 V2 owner's manual p.10:
   Screen Size 240 × 180 mm, Display Format 640 × 200 dots, Display Size 216 × 160 mm. SM124 MT-21
   §4: Display Area 210 × 130 mm, Display character 80 × 50. hatariB's `core/core.c` derives
   0.844 / 1.010 from the same manuals. Do not re-derive them from the old buffer tables.
2. **The colour cells are not square either** (0.3375 vs 0.33043 = 2.15% wider than tall): mapping
   Display → 216 × 160 with one uniform mm would leave the medium PAR at 0.413.
3. **`theStCanvas()`'s digest is of the offscreen buffer** (device pixels 1:1), not the CSS-sized
   canvas — a non-uniform CSS stretch changes what the eye sees, not the digest.
4. **The default crop's border today is 56 cols / 94.5 rows** (8.75% / 19.5% of the display a side
   in colour; 2.5% / 8.7% in mono): at the new scale that is 18.9 / 31.2 mm a side — larger than
   the SC1224 glass (12 / 10 mm). Q1 decides.
5. **A host geometry ticket still runs the gate**: `check-geometry` is a validate.sh row; run it
   alone on a clean tree with its own `TMPDIR`.
6. **Real monitors were adjustable** (H/V size pots; HatariB's note; DoIt ST's 420 × 284 overscan
   on a well-adjusted monitor): the spec number is the nominal target, not a hard guarantee — say
   so in the doc sentence, do not invent a range.

## 4. Reading list

- **#603** body; **#415**'s measurement and close comments (the numbers, the sources, the two
  options).
- `src/TheST.Emulator/Host/MonitorGeometry.cs`; `ScreenGeometry.cs`; `Seam/Projections.cs`
  `ScreenGeometryJson`; `ui/main.js` `layout()` (~:646-676); `CheckGeometry.cs` (:40-330).
- `design/beam-raster.md` §6.2, §6.6; `design/host-layer.md` §5; `design/video.md` §5.1.
- Sources: SC1224 V2 owner's manual p.10 (atarimania.com/documents/Atari_SC-1224_Color_Monitor_V2.pdf);
  SM124 service manual MT-21 §4 (lastin.dti.supsi.ch/VET/sys/Atari/SM124_Service_Manual_MT-21_text.pdf);
  hatariB `core/core.c` (github.com/bbbradsmith/hatariB); crtdatabase.com/crts/atari/atari-sm124-mt-9.
