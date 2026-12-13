# #302 — medium-resolution paint: the brief

**Written 2026-12-13** on this instance (WSL, Linux 6.18, `dotnet` at `/opt/data/.dotnet`). Sources and
every reading below were taken on **`91af716`** — the tip when this file was written, which is the commit
that carries the ticket's own correction; the brief lands in the commit *after* it, so re-read
`git log --oneline -1` after the `fetch` and say in the record which tip you actually measured.

**Parked, deliberately.** [#302](https://github.com/laurentprudhon/the-st/issues/302) is filed but not on
the frontier: v1's look is low res ([#235](https://github.com/laurentprudhon/the-st/issues/235),
[#217](https://github.com/laurentprudhon/the-st/issues/217)) and nothing in the gate fails today. Take it
on the owner's word, or when a title in the corpus needs a 640 × 200 screen.

The family survey that found it is [#301](https://github.com/laurentprudhon/the-st/issues/301)'s appendix
(the beam-timing tricks and their homes); **#301 itself is a separate, parked deferral** — do not absorb it.

## 1. The ticket, and what a session does with it

One mechanism: **the colour paint has only the low-res law**, so a medium-res screen paints 320 wide out of
two-plane data. It is a *defect against the record*, not an unbuilt feature — `design/video.md`'s U401
correction has said "32 [pixels] in medium" since 2026-11-21, and the code is the low-res case of it.

The small alternative: a comments-only pass moving `VideoMode.Medium`'s host-side name and the `resolution`
projection onto the new law's vocabulary. Cheap, and it is *not* a substitute — the paint stays wrong. The
owner picks; the default reading of the ticket is the paint.

## 2. §0 — the block, copy-pasteable

```sh
cd /opt/data/the-st && git fetch -q origin main
git worktree add -b 302-medium-res ../the-st-302 -q origin/main && cd ../the-st-302
# the vendored microcode is fetched, not tracked; the corpus symlinks and the TOS image are not in a worktree
scripts/fetch-m68000-microcode.sh            # only cpu-tests needs these three; this ticket's witness is video
cp -a /opt/data/the-st/roms/. roms/          # boot and every trace check need the image *and* its .sym
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-video   | grep -c '   ok '   # 32   — the chunk path, the two rasters, the 4 000 deliveries
$H check-palette | grep -c '   ok '   # 13   — the per-pixel journal, 0 dropped of 15 920 writes
$H check-picture | grep -c '   ok '   # 14   — 256 000 mono pixels, 112 736 border words
$H boot --frames 800 | tail -6        # desktop 789 · digest 97a0e6ca… · stream c9f4c5ef…
                                      # batches 18 271 640 · pops 30 457 764 (38 072.2/frame), Debug
```

The exports must sit **in the same command string as the run**: a new call does not inherit them and the
harness then dies with `app-launch-failed` / "You must install .NET" (it did, once, taking the counts with
it — that output is not a red check). The `boot` tail also prints *"G5 is red, G6 is red and G8 is not
measured in Debug"*: those are the harness's rate and frame-time rows, measured only in Release, and they
are inherited rather than this ticket's.

## 3. What the tree hands you

| the claim | the tree today |
|---|---|
| one decode law | `Video.FlushGroup` (`src/TheST.Machine/Chips/Video.cs:473–539`): `for (pixel = 0; pixel < 16; …)`, `words[0..3]` read as four planes, `_colour[at + pixel * 2] = rgb` — no branch on the mode |
| the **column** span is already right in both colour modes | `GroupColumns = 32` (`:96`), `_pendingColumn = LeftBorderColumns + (group * GroupColumns)` (`:457`); a group is 64 ticks, so 32 columns is 2 ticks a column |
| the picture's box does not move | `PictureColumns = 640` (`:99`): 320 low-res pixels × 2 columns = 640 columns, and 640 medium pixels × 1 = the same 640 — the raster's geometry is mode-independent |
| the record says 32 | `design/video.md`, *Corrections from the U401 study*, item 1: *"a group is 16 pixels in low res, **32 in medium and 64 in mono**, and a line carries 20, 20 and **10** groups respectively"* |
| the fetch does not change | `SystemControlUnit.GroupsPerLine = 20`, `DisplayTicks = 320 * 4` (`SystemControlUnit.cs:39–52`); `LineWidthBytes()` (`:805–822`) is the line *step*, not the group |
| the machine never names medium | `git grep -n "Medium" src/TheST.Machine` → **no hits**. `VideoMode.Medium` exists for the host: `TheST.Emulator/Host/PointerScale.cs:45` (`Z × 2Z`), `MachineHost.Mode` (`:139`), the `resolution` projection (`:123`, "640 × 200") |
| nothing grades it | `git grep -rn -i medium tests/ tools/` → no hits; the three checks above pass over a tree whose medium path is the low-res one |
| the mono path is the *other* law | `PaintMonoGroup` — 64 pixels a group, one a column, into `_mono`, on the SM124's own 736 × 501 / 448 896-tick raster. Do not unify them |
| the rows you must not move | 32 / 13 / 14 `ok`, and `boot --frames 800` at `97a0e6ca…` / `c9f4c5ef…`, desktop 789, batches 18 271 640, 38 072.2 pops a frame (Debug, `91af716`) |

## 4. The asks, in the order to take them

**A1 — the decode law.** In `FlushGroup`, branch on the mode: **medium is four words = two plane-pairs,
32 pixels, one column a pixel, 2 ticks a pixel.** Pixels 0–15 take `(words[0], words[1])` as planes 0 and 1;
16–31 take `(words[2], words[3])`. Colour = `bit15..bit0` of the pair, two bits. Low res keeps its loop
unchanged, byte for byte.
*Witness*: a new row in `check-picture` that paints a 640 × 200 screen through the chunk path and compares
**128 000** pixels (200 × 640) — the parallel of the two rows already there: the low-res one compares
**64 000** (200 × 320, the doubled law) and the mono one **256 000** (400 × 640, one bit each). The low-res
row must stay green and unmoved.

**A2 — the palette's pixel grid.** The journal cursor compares `held + (pixel * 4)` (`:510`). In medium a
pixel is **2 ticks**, so the same expression must be `held + (pixel * 2)` there. Leaving it makes every
write inside a group land at twice its true column, which reads as a colour seam at the group's tail — not
as an exception.
*Witness*: the existing palette rows stay green, plus one row that writes a colour twice inside one medium
group and reads the columns it recoloured.

**A3 — the host already knows.** Nothing to change in the page: `PointerScale` carries `Z × 2Z` and the
`resolution` string. One row that the mode reaches the host (`check-view`'s resolution member, or
`check-geometry`), because the law changed and the projection is what a reader checks it against.

**A4 — the docs, corrected in place.** `design/video.md` §3's "sixteen pixels a chunk" gains the mode's own
number, and §5's bullet ("medium and mono write 16") plus the dated correction under it are **rewritten and
deleted** — that correction is mine, filed the same day, and a second dated block saying "now fixed" is the
appended addendum the house rule forbids.

**Cost in pair terms: none.** The paint writes no record and takes no wake, so `run.digest`/`run.stream`,
`batches`, `pops_per_frame` and the desktop frame must all be **identical** on the branch. If any of them
moves, something other than the paint moved and the session stops and says what.

## 5. The bar to reproduce

- `check-video` **32 `ok`**, `check-palette` **13 `ok`**, `check-picture` **14 `ok` + the new rows** (quote the
  printed counts from the same run that has your last edit to the check file).
- `boot --frames 800`: the pair **identical** to `97a0e6ca…` / `c9f4c5ef…`, desktop **789**, batches
  **18 271 640**, pops **38 072.2** a frame — against the same command on `91af716`. (The gate's own pair is
  `--frames 1400`, `EXPECT_DIGEST=2eb7e7e2` / `EXPECT_STREAM=5c84df90`, `EXPECT_DESKTOP=789`: a different
  command, so never quote one against the other.)
- `git diff --stat`: `Video.cs`, one check file, `design/video.md`, this brief and its record. Nothing else.
- The corpus (`cpu-tests --corpus mame`) is untouched by a paint change: run it only if you touched
  something that fetches.

## 6. Traps

1. **`GroupColumns = 32` is the column span, not the pixel count.** It is correct in both colour modes and
   must not change; the two numbers that change are pixels-a-group (16 → 32) and columns-a-pixel (2 → 1).
2. **A medium pixel is 2 ticks, not 4.** Both the paint loop's instant arithmetic *and* the palette journal's
   cursor (`:510`) assume 4; the second is the one a session forgets, and its symptom is colour, not width.
3. **The fetch is not the bug.** Four words a group in every colour mode; in medium they are two plane-pairs.
   Steem's `steem/code/draw_c/draw_c_medres_scanline.cpp` is the shape to check the pairing against (`WORD
   w[2]`, sixteen pixels a pair, source advanced a word at a time); Hatari converts per line with `bpp = 2`
   (`video.c:4680`). Grep the reference before assuming a word order.
4. **The mono path is a different law on a different buffer** — `PaintMonoGroup`, 64 pixels, its own raster
   and its own stamps. A "one loop for three modes" refactor is the failure this ticket would introduce.
5. **`check-video`'s "238,560 colour words, all black" row is the mono frame's effect on the colour buffer.**
   A medium branch that writes into the wrong buffer reds it; that row is your cheapest guard.
6. **A check written from the same wrong formula passes.** The group's paint and the medium row's expected
   pixels must not both be computed as "16 px × 2 columns": the row compares **128 000** pixels laid out
   640 × 200, one column each, and the low-res row beside it stays the doubled law.
7. **No bless is owed, and the pair is the negative witness.** Do not touch `EXPECT_*`; a moved pair is a
   finding, not a blessing request.
8. **The docs' correction is not a ruling.** `design/video.md` §5's block dated 2026-12-13 was written with
   the ticket, not by the owner: when the paint becomes the law, the bullet is rewritten and the block is
   deleted, in the same commit as the code.

## 7. Reading list

- [#302](https://github.com/laurentprudhon/the-st/issues/302) — the ticket, and its `Done when`.
- [#301](https://github.com/laurentprudhon/the-st/issues/301) — its **appendix** only: the family table,
  where this row sits and what it does not cover.
- `design/video.md` §3 (the shifter, one chunk at a time), §5 (the virtual screen, and the bullet this
  ticket rewrites), §6 (scroll — the pixel offset's own arithmetic), and *Corrections from the U401 study*
  item 1 (the 16/32/64 law).
- `src/TheST.Machine/Chips/Video.cs:466–539` (`FlushGroup`, the journal cursor), `:283–311` (the mono
  group's law and `PixelPhase`), `:830–845` (`$FF8264`/`$FF8265`).
- `src/TheST.Machine/Chips/SystemControlUnit.cs:39–52`, `:102–134` (the raster constants and `GroupsPerLine`),
  `:805–822` (`LineWidthBytes`, three mode values).
- `src/TheST.Emulator/Host/PointerScale.cs` (the host's two scales and the `resolution` projection).
- `steemsse-V4.2.0_R10/steem/code/draw_c/draw_c_medres_scanline.cpp`; `hatari/src/video.c:4680`.
