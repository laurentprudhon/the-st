# #634 — `PointerScale`'s Y from the Display rectangle: a picture line is 2.4215 face rows (colour) and 1.108 (mono)

> **Brief written 2026-12-27 on `origin/main` `b2436f6d`** (host `7aecd6e9d21c`), the residue filed by
> #603 (`docs/handoffs/the-st-603-after-monitor-geometry.md`). Every number below was taken on that
> tree; re-take them on the tip you cut from (its `check-input-post` 38 ok, `check-picture` 23,
> `check-geometry` 51, `check-seam` 23, `check-spool` 66, `check-layers.sh` 16 were taken there).
> Ticket **#634**, assigned.

## Next ticket

**#634 — PointerScale's Y is the 840 × 284 raster's: a picture line is 2.42 face rows (colour) and
1.108 (mono), not 2 and 1.** Small alternative: the frontier's book briefs — **#572–#575** (chapters,
`the-st-software`) and **#564** (after `Merge #565`). The owner picks; #634 is one host-only sitting.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 MSBUILDDISABLENODEREUSE=1
export TMPDIR=/opt/data/cache/scratch-634; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 634-pointer-scale /opt/data/the-st-wt/634-pointer-scale origin/main
cd /opt/data/the-st-wt/634-pointer-scale
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-input-post | tail -1      # input-post PASS (38 ok) — boots EmuTOS to the desktop; minutes in Debug
$H check-picture | tail -1         # picture PASS (23 ok)
$H check-geometry | tail -1        # geometry PASS (51 ok)
$H check-seam | tail -1            # seam PASS (23 ok)
$H check-spool | tail -1           # spool PASS (66 ok)
bash scripts/check-layers.sh | tail -1   # layers PASS — Host → Emulator → Machine (16 ok)
```

## 1. What the tree hands you

**The rule (#603, landed `58105a87`; `design/beam-raster.md` §6.2/§6.6):** the Display rectangle is
the monitor's display size, so a picture pixel's size in **face cells** is
`Display.Width ÷ pictureColumns` by `Display.Height ÷ pictureRows`:

| mode | picture | Display (face cells) | face cells per pixel | device pixels per count at zoom `Z` | `PointerScale.Of` today |
|---|---|---|---|---|---|
| colour low | 320 × 200 | 640 × 484.3 | **2 × 2.4215** | 2Z × 2.4215Z | **2Z × 2Z** |
| colour medium | 640 × 200 | 640 × 484.3 | **1 × 2.4215** | Z × 2.4215Z | **Z × 2Z** |
| mono | 640 × 400 | 640 × 443.2 | **1 × 1.108** | Z × 1.108Z | **Z × Z** |

`2.4215 = 484.3 ÷ 200`; `1.108 = 443.2 ÷ 400`. The Y scale is 17.4 % short on the colour tube and
9.8 % short on the SM124: the guest's arrow moves fewer host pixels per count than its own pixel is
tall. `ui/main.js` already divides CSS pixels by `displayScaleX`/`displayScaleY` separately
(`:1688-1697`), so only the Emulator's half moves.

| where | the tree today | what moves |
|---|---|---|
| `src/TheST.Emulator/Host/PointerScale.cs` `:39-47` | `record struct PointerScale(int X, int Y)`; `Of(mode, zoom)` returns low `2Z × 2Z`, medium `Z × 2Z`, mono `Z × Z` | the rule: X and Y from `MonitorGeometryTable.Display` and the mode's picture size (e.g. `Of(mode, monitor, zoom)`: `X = table.Display.Width / pictureColumns * zoom`, `Y = table.Display.Height / pictureRows * zoom`); fractional (`double`) scales or a rational |
| `PointerScale.cs` `:62` `Counts(double hostPixels, int scale, ref double carry)` and `:95-97` `Take` | `scale` is `int` | the Y scale is not an integer (`2.4215`, `1.108` at Z 1): make the scale fractional and keep the truncation in `Counts` on the total (`Math.Truncate`), never on the scale |
| `PointerScale.cs` doc comments `:5-15`, `:28-38` | `FrameMode`'s summary says "low and medium res share the 840 × 284 colour raster"; "Low … 2Z × 2Z host pixels", "Medium … its own 0.46 : 1 cell: Z × 2Z", "Mono: Z × Z"; `PointerScale` summary repeats the table | the rule in words: one count is one emulated pixel of motion on the face, its size from §6.6's table — no 840 × 284, no 0.46 |
| `src/TheST.Emulator/Seam/SeamSession.cs` `:273-274` | `PointerScale.Of(_host.Mode, _projections.Window.Zoom)` | pass the monitor too (`_projections.Window.Monitor`, or read the table from `_host.Monitor`) |
| `tools/validation-harness/CheckInputPost.cs` `:158-184` `TheScaleTable` | 6 rows: low Z 1 `2 × 2`, low Z 2 `4 × 4`, medium Z 1 `1 × 2`, medium Z 2 `2 × 4`, mono Z 1 `1 × 1`, mono Z 3 `3 × 3`; measured text "medium's cell is not square, and the scale says so" | the rows: low Z 1 `2 × 2.4215`, low Z 2 `4 × 4.843`, medium Z 1 `1 × 2.4215`, medium Z 2 `2 × 4.843`, mono Z 1 `1 × 1.108`, mono Z 3 `3 × 3.324`; rewrite the stale measured text |
| `CheckInputPost.cs` `:302-372` `ThePointer` | "100 host pixels at Z 1 low res are 50 counts an axis, and the scan spends all hundred" (measured `counts spent 100`); "the same 100 host pixels at Z 2 are 25 counts an axis" (measured `50`, "scale 4 × 4"); two description strings still say "752 × 674" (`:314`, `:350`) | X stays 50 at Z 1 and 25 at Z 2; Y reads `floor(100 / 2.4215)` = **41** at Z 1 and `floor(100 / 4.843 + carry)` = **20** at Z 2 → totals **91** and **45**; the two window strings: `712 × 545` (measured text already reads `712 × 545`) |
| `tools/validation-harness/CheckPicture.cs` `:472-479` | medium at Z 2 asserted `scale == new PointerScale(2, 4)`, text "a Z × 2Z cell" | `2 × 4.843`, text "a 1 × 2.4215-cell pixel" |
| `design/host-layer.md` §5's pointer paragraph `:268-277` | "The scale follows the mode (`PointerScale.Of`): a low-res pixel is 2Z × 2Z host pixels, a medium one **Z × 2Z**, the mono picture Z × Z" | the rule: the pixel's size on the Display rectangle, X and Y from the table; quote the three pairs (2 × 2.4215, 1 × 2.4215, 1 × 1.108 at Z 1) |

`FrameModes.ResolutionOf` (`PointerScale.cs` `:120-125`) already names the picture sizes —
320 × 200, 640 × 200, 640 × 400. `MonitorGeometry.Colour`/`Mono` (`MonitorGeometry.cs`,
`Display` at `:107`) are the tables, same namespace `TheST.Emulator.Host`.

## 2. The asks

### A1 — the scale from the Display rectangle (one commit)

One rule: **a pointer count is one emulated pixel of displayed motion, and the scale is that
pixel's size on the face**: X = `Display.Width ÷ pictureColumns × Z`, Y = `Display.Height ÷
pictureRows × Z`, read from `MonitorGeometry` for the monitor plugged in. `PointerScale` becomes a
fractional pair and `Counts` divides by it with the fraction still carried, per axis, truncation
toward zero as today (opposite moves cancel). Update `SeamSession.Pointer` (and any other caller
the grep finds: `git grep -n 'PointerScale\.Of' src tools`).

**Witness:** `check-input-post`'s TheScaleTable rows read the six fractional pairs above, and
ThePointer's totals read **91** at Z 1 and **45** at Z 2 (X 50 / 25, Y 41 / 20) with the same
`CountsSpent` witness the check already uses; `check-picture`'s medium-at-Z-2 row reads `2 × 4.843`.
Red proof: `git stash push -- src/TheST.Emulator/Host/PointerScale.cs`, rebuild the harness
project alone, run both checks, count the FAIL rows (the new values against the old `int` table),
`git stash pop`, rebuild, re-run green.

### A2 — the rows' texts and the doc

The stale strings the rows print: "752 × 674" → `712 × 545` (`CheckInputPost.cs:314`, `:350`),
"medium's cell is not square, and the scale says so" → the measured pixel shape; `CheckPicture`'s
"a Z × 2Z cell"; `PointerScale.cs`'s own comments and `design/host-layer.md` §5's pointer
paragraph rewritten in the same commit.

**Bar:** host only — `git diff --stat <base>..HEAD -- src/TheST.Machine` empty; folds unmoved
(Debug `boot --frames 1400`: colour `82335cea… / 8c4f675e… / 1121`, mono `12c25539… / 7ab87ff8… /
1191`; `pops_per_frame` 68 251.5 / 73 460.0 — no bless owed); `scripts/validate.sh` PASS alone on
the clean tree; `check-input-post`'s new count, the rest as today (`check-picture` 23,
`check-geometry` 51, `check-seam` 23, `check-spool` 66, `check-layers.sh` 16).

## 3. Traps

1. **The scale is in device pixels (face cells × Z), not millimetres and not CSS pixels.** The page
   divides CSS pixels by `displayScaleX`/`displayScaleY` before posting; its two factors stay
   separate and `ui/main.js` does not change.
2. **The Y scale is not an integer.** `PointerScale`'s fields and `Counts`' `scale` parameter are
   `int` today; casting `2.4215` to `2` keeps the bug and still passes a row written from the cast.
   Make the scale fractional and truncate the *total* in `Counts` (`Math.Truncate`), not the scale.
3. **The accumulator carries across the check's zoom change.** `ThePointer` posts the Z 1 move,
   then a `Hello` setting Z 2, then the Z 2 move on the same `PointerAccumulator`; `SeamSession`
   does not reset it on a zoom change. With the fractional scale the Z 1 post leaves `carryY` ≈
   0.2967, so the Z 2 post's total is `0.2967 + 100 / 4.843` → 20 counts. Either reset the
   accumulator when the window's zoom or mode changes (a new scale is not a rounding debt — the
   class's own doc says so) or quote the total with the carry as it stands; assert it explicitly.
4. **Which monitor.** `FrameMode.Mono` is only reached on the SM124, but the type does not say so:
   pass the monitor (or the `ScreenWindow`, which carries `Monitor` and `Zoom`) so the table is read
   for the tube actually plugged, never assumed from the mode.
5. **A row's description is read as the truth.** Fix the two stale "752 × 674" strings and the
   "medium's cell is not square" text in the same commit as the numbers; a row whose measured value
   contradicts its own sentence is a second defect a later session debugs.
6. **The `FrameMode` summary still names the 840 × 284 raster** (`PointerScale.cs:6-8`) and the
   `PointerScale` summary the old table (`:29-37`): they are code comments but they are where the
   next reader looks, and the `design` sentence is in `host-layer.md` §5 only.

## 4. Reading list

- **#634** body; `docs/handoffs/the-st-603-after-monitor-geometry.md` (the finding and the rule);
  the `the-st-603-monitor-geometry.md` closing brief §1.
- `src/TheST.Emulator/Host/PointerScale.cs` (whole file); `src/TheST.Emulator/Seam/SeamSession.cs`
  `:262-280`; `src/TheST.Emulator/Host/MonitorGeometry.cs` `:75-104`; `Host/ScreenGeometry.cs`
  (`ScreenWindow.Monitor`, `Zoom`).
- `tools/validation-harness/CheckInputPost.cs` `:155-184`, `:300-375`; `CheckPicture.cs` `:460-483`.
- `design/host-layer.md` §5 `:228-278`; `design/beam-raster.md` §6.2, §6.6.
- `ui/main.js` `layout()` (`:608-690`) and the pointer handler (`:1688-1700`) — read only.
