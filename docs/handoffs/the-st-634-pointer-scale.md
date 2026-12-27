# #634 — the pointer's scale: the Display rectangle over the picture (closing state)

> **Closing state, written 2026-12-27; PR #649 (host `7aecd6e9d21c`)**. The program this file was
> (written 2026-12-27 on `b2436f6d` by #603's sitting) is executed: **A1 and A2 landed**; the
> graded tree is `481fb268` and the record is `docs/handoffs/the-st-634-after-pointer-scale.md`.
> The merge sha lands in the follow-up docs commit after PR #649 merges.

## Next ticket

The **four chapter rewrites** — **#572** (chapters 4–5 and 15), **#573** (6–7), **#574** (8–9) and
**#575** (10–12) — briefs on `main` (`docs/handoffs/the-st-572-chapters-4-5-15.md` … `-575-`), in
`the-st-software`, unblocked by #571's figure kit (`c88518d4`). #564 (stitched maps) landed
(`d6b6c663`); **#566** follows #574, **#567** follows #566, **#568** waits on #573/#574/#575, and
#562/#570 come after the chapters. Nothing is open in this ticket's area.

## 1. What the tree hands you (on `origin/main` after PR #649)

**The one rule, landed:** a pointer count is one emulated pixel of displayed motion, and its size
on the face is the tube's Display rectangle over the mode's picture's own pixels
(`design/beam-raster.md` §6.2, §6.6), times the integer zoom:

| mode | picture | Display (face cells) | host pixels a count at Z 1 | at zoom Z |
|---|---|---|---|---|
| low | 320 × 200 | colour 640 × 484.3 | **2 × 2.4215** | 2Z × 2.4215Z |
| medium | 640 × 200 | colour 640 × 484.3 | **1 × 2.4215** | Z × 2.4215Z |
| mono | 640 × 400 | SM124 640 × 443.2 | **1 × 1.108** | Z × 1.108Z |

- `PointerScale` is `readonly record struct PointerScale(double X, double Y)`;
  `PointerScale.Of(FrameMode mode, FrameMonitor monitor, int zoom)` reads
  `MonitorGeometry.Of(monitor).Display` over `FrameModes.PictureOf(mode)` (320 × 200, 640 × 200,
  640 × 400 — the one home of the picture sizes; `FrameModes.ResolutionOf` is built from it);
  `PointerScale.Counts(double hostPixels, double scale, ref double carry)` truncates the total
  (`Math.Truncate`), never the scale.
- `SeamSession.Pointer` reads one `_projections.Window` snapshot (`Monitor`, `Zoom`), calls
  `PointerScale.Of(_host.Mode, window.Monitor, window.Zoom)`, and resets `PointerAccumulator`
  whenever the scale changes — a zoom or mode change is a new scale, not a rounding debt.
- Witnesses on `481fb268`: `check-input-post` **38 ok** (the six table rows read the fractional
  pairs; the pointer leg reads counts spent **91** at Z 1 — X 50, Y 41 — and **45** at Z 2 — X 25,
  Y 20 — with "712 × 545" in its descriptions), `check-picture` **23 ok** (medium at Z 2
  `2 × 4.843`), `check-geometry` 51, `check-seam` 23, `check-spool` 66, `check-layers.sh` 16.
- Folds unmoved (Debug `boot --frames 1400`: colour `82335cea… / 8c4f675e… / 1121`, mono
  `12c25539… / 7ab87ff8… / 1191`, pops 68 251.5 / 73 460.0) — no bless owed. `src/TheST.Machine`
  untouched since `341da4e6` (`git diff --stat 341da4e6..481fb268 -- src/TheST.Machine` empty).
- Docs: `design/host-layer.md` §5's pointer paragraph (the rule and the three pairs); ADR 0017
  §3.4's 2026-12-27 amendment and ADR 0020's dated correction — the decision (a pair per mode and
  axis, the fraction carried) stands, the pairs are the Display rectangle's now.
- `ui/main.js` did not move: the page already divides CSS pixels by `displayScaleX`/`displayScaleY`
  separately before the seam's accumulator.

## 2. What is left

- Nothing of #634's: A1 (the scale) and A2 (the rows' texts and the doc) landed in PR #649.
- The book's chain (#572–#575 in `the-st-software`, then #566–#568, #562, #570) is not this
  ticket's and is already briefed.

## 3. Traps paid for in this sitting

1. **A fractional scale does not survive `==` against a decimal literal** (`443.2 / 400` reads
   1.1079999999999999): compare the scale pairs with `Math.Abs(scale - x) < 1e-9`.
2. **A red proof that stashes the source whose signature the new rows call does not compile**:
   run it as the old rule behind the new signature instead.
3. **The accumulator reset is invisible in the Z 2 total 45** (with it Y = `floor(100 / 4.843)` =
   20; without it 0.2967 + 20.6484 = 20.945 → 20): the row asserts the total and the comment names
   the reset.
4. **The two ADRs asserted the old pairs** in dated text that the short brief list did not name:
   fixed as dated blockquotes, their decision text kept.
5. **An inbound landing that adds a `validate.sh` row retires the gate stamp**: #564 landed while
   the sitting ran, so the gate was re-run on the merged tree (4 088 → 4 105 ok) rather than
   quoting a stamp from a tree whose script moved.

## 4. Reading list

- Issue **#634** (closed); `docs/handoffs/the-st-634-after-pointer-scale.md` (this sitting's record
  and gate stamp `runs/20261227T160619Z`); PR #649.
- `src/TheST.Emulator/Host/PointerScale.cs`; `src/TheST.Emulator/Host/MonitorGeometry.cs`
  (`MonitorGeometry.Colour`/`Mono`); `src/TheST.Emulator/Seam/SeamSession.cs` `Pointer`;
  `src/TheST.Emulator/Seam/Projections.cs` `Window`.
- `tools/validation-harness/CheckInputPost.cs` `TheScaleTable`, `ThePointer`;
  `tools/validation-harness/CheckPicture.cs` `TheMediumModeReachesTheHost`.
- `design/beam-raster.md` §6.2, §6.6; `design/host-layer.md` §5; ADR 0017 §3.4 (2026-12-27
  amendment); ADR 0020 (correction blockquote).
