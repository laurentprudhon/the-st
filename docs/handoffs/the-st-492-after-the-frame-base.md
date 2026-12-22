# #492 — braindamage after the 3D part: the ball section's frame reload (record)

Written 2026-12-22 on branch `492-braindamage-after-3d`: fix commit `2188e418` on
`origin/main` `24bbbf44`, merged with `origin/main` `afd32d77` (docs only above
`24bbbf44`: `design/game-revival.md`, #505; `src/`, `tools/`, `tests/`, `scripts/`
unchanged). Brief: `docs/handoffs/the-st-492-braindamage-after-3d.md`.

**One mechanism landed; the ticket is not done.** The ball section at frames 8488–8987
was a `src/TheST.Machine` defect, fixed with its unit row and a replay witness at an
anchor where both machines agree to 18 stack bytes. The later sections the owner named
(the white and blue flag, the late 3D part, the broken screens) were not compared at an
anchor in this sitting; the end of this record is what was measured and what is left.

## Commits

- `2188e418` fix(#492): the video base is sampled at the frame's reload, not at every line
  — `src/TheST.Machine/Chips/SystemControlUnit.Raster.cs`, `SystemControlUnit.cs` (one
  Reset line), `tools/validation-harness/CheckBeam.cs` (witness 12),
  `design/system-control-unit.md` §9, `design/beam-raster.md` §8.2, `scripts/validate.sh`
  label.
- `5efca0fa` merge of `origin/main` `afd32d77` (docs only).
- this record and the brief's revision.

## The mechanism

The video base registers (`$FF8201`/`$FF8203`/`$FF820D`) are the counter's *reload* value:
the study (`research/gstmcu-silicon-implementation.md` §5.5, the write-end-to-end chain)
has the value written invisible until the next frame boundary (`FRAME`); the register
listing has it apply at the next vertical blank, immediately when written during one;
Alive 6's hardware-scrolling note says the base only resets the shifter after a whole
screen and that mid-frame redirection is the writable counter's job. The model read
`VideoBase` live at every line start (`_vaLineStart = (VideoBase + _fieldVaOffset)`), so
a base store inside the active display moved the picture from the next line on.

Braindamage's ball section flips its double buffer at line ≈105 with
`move.l d0,$FF8200` (`$24ED4`) and clears and draws the new buffer during lines 101–268
of the same field (HOG clear at `$26334` → `$26364`, spans at `$263DC`). On the machine
the flip is invisible until the next frame's reload, so the field shows the previous
buffer whole; with the live read the raster scanned the buffer while the blitter and the
spans cleared and drew it — the wireframe fragments.

The fix: `_frameVaBase` is the field's sampled base, set at the frame's reload (wrap) and
while the beam is in the vertical blank (`!_v`); `BeginRasterLine` uses it.

## Witnesses

| witness | before | after |
|---|---|---|
| `check-beam` witness 12 (mid-field base store) | 34 ok, 2 FAIL: line 100 `$021720` → line 101 `$0317C0` (+65696); field 0 line 105 `$0E00` | 36 ok, 0 FAIL: line 100 `$021720` → line 101 `$0217C0` (+160), line 120 `$0223A0` (+3200); next field line 0 `$030000`; field 0 line 105 `$0E00` |
| braindamage frame 8500, guest state vs Hatari at `$253e6` hit 205 and the VBL after it (RAM agrees to 18 stack bytes, page 15 only) | the-st picture: wireframe fragment at lower right; Hatari: complete shaded ball | the-st picture: the same complete ball (the PPM's 3-bit cube clips the STE palette's bit 3, so the same tones read brighter) |
| replay to 11000 frames | — | `pc=002014`, 155 166 054 instructions, `machineTime=7 051 264 000`; pictures 8119, 8400, 9000–11000 byte-identical to the pre-fix run (only 8600–8900 moved) |
| replay to 32000 frames (post-fix) | — | `pc=029db2`, 312 721 606 instructions, no halt; the "AMEN." end screen from ~20500 |
| folds, `boot --frames 1400` Debug colour | `90dd15a9` / `d9c67e7d`, desktop 1121 | `90dd15a9` / `d9c67e7d`, desktop 1121 — unmoved, no bless owed |
| folds, `boot --frames 1400 --monitor mono` | `f51dbedf` / `fd8dcfd0`, desktop 891 | `f51dbedf` / `fd8dcfd0`, desktop 891 — unmoved |

The sharpest proof is the pair of pictures at the anchored VBL: identical guest memory
(18 stack bytes) with a torn picture before and the Hatari picture after.

## Gate

`scripts/validate.sh` on `2188e418` (clean tree, `TMPDIR=/opt/data/cache/scratch-492`),
stamp `runs/20261222T074106Z`: **PASS**, 3 082 ok, 0 FAIL; G8 11.11 ms a frame of 20.03
(budget 11.50) on the i7-12700H, `pops a frame` 68 221.3. `scripts/cpu-shape-check.sh`
was not run in this sitting; the folds above were taken directly.

## Traps that turned out real

1. **Hatari's VBL handler hit number is not the-st's frame.** A `b pc=$0c3062 :H` ladder
   number drifts from the demo frame (around the 8488 transition Hatari's counter ran
   ahead), so labelling a screenshot by `H + 6216` compared two different fields and
   manufactured a difference. Anchor Hatari's VBL on a timer-B hit (`$253e6` hit 205, the
   VBL after it: arm the `$0c3062` one-shot from the `$253e6` hit's `:file`), then compare
   the-st's RAM at that VBL and its committed picture.
2. **The PPM's 3-bit cube clips the STE palette's bit 3.** `picture-F.ppm` maps
   `R=((w>>8)&7)*255/7`; Hatari's screenshot maps the 12-bit value through a 4-bit
   expansion. The same palette word `(6,6,8)` shows `(218,218,0)` in the PPM and
   `(102,102,136)` in the BMP — the tool's documented cube, not the machine.
3. **The `$FF8205/07/09` counter write is still re-anchored mid-line** in the model
   (`WriteVideoCounter`), while the register documentation (Hatari's comment quotes the ST
   documentation) delays a counter write made after the display started to the end of the
   line. No section measured here writes the counter, so it was left alone.

## Left for the next sitting

- Frames ~11100–11700 (wireframe terrain), ~12200–13500 (the ribbon shape), 16000–16500
  (the yellow insect), 18000 (cube) and **18500–20000** were not compared at an anchor.
  18500–20000 is the suspicious one: the-st shows a torn grey block with black gaps and
  stray lines, while Hatari at a nearby anchor (`h12776`) shows a clean grey wipe; the
  non-screen RAM matched across many hits there, so the frame is not pinned yet and the
  difference is not proven.
- 20500 onward is the "AMEN." end screen.
- The mid-line counter-write rule above, if a demo needs it.
