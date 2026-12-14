# #319 and #321–#324 — the page after M1's look: closed

**Session** 2026-12-14. Base `bd06588` (the merge that landed #322–#324); host the laptop (12th Gen Intel
i7-12700H × 20). **All five tickets of this file are landed and closed.** This file is the closing state, not
a program.

- **#322, #323, #324** — merge `bd06588` (PR #329); record `docs/handoffs/the-st-319-324-after-page-m1.md`.
- **#319, #321** — branch `319-321-layout-readout`, commits `4b7ed8d` (#319) and `241e244` (#321); record
  `docs/handoffs/the-st-319-321-after-page-m1.md`; landed from the owner's rulings of 2026-12-14.

## 1. What the tree hands you

| ticket | what is now on the tree |
|---|---|
| #322 | the status bar is one `nowrap` line; the instruction count is abbreviated from a thousand (`12.8 M instructions`, exact value in `status.instructions`), the counter cells shrink with an ellipsis, the track cell's `cpu` word keeps its width |
| #323 | `#waiting` is a centred `--panel` card with a `--line` border and `--ink` text (`pointer-events: none`, empty hidden); the picture stays underneath |
| #324 | `status.cpu` is absent with `power: "off"`; the page reads `frame 0 · 0 instructions` and never invents `running` |
| #319 | `drive-views` carries `sector` and `latchedActivity` (the last action held until the next action or one revolution, `idle` when the motor is off; `off` with no machine); the drive sample carries `LastActivity`/`LastActivityTick`, the controller marks Read Sector's data field (`IDiskDrive.Reading`), and the page's `.disk` line is the full status (`disk · track 0 · sector 3 · reading`, or `idle`/`seeking`/`writing`/`formatting`) |
| #321 | the page fits the window: the canvas is CSS-scaled as a whole (fractional and filtered when not an integer multiple) to the space left, the drives wrap under the picture on one line when the column does not fit, the keyboard auto-collapses when the window has not enough vertical space and its toggle overrides, and the pointer's CSS pixels are divided by the fitted scale |

The geometry projection's numbers are unchanged; `screen-geometry` still answers the device's integer zoom
(750 × 556 colour, 1344 × 832 mono at Z 2). `check-seam` is 23 rows since #324; `check-view` 95 (was 90);
`check-spool` 58 (was 51); folds `6619156c… / c1df1cda…`, desktop 864, `pops_per_frame` 38 152.6.

## 2. What is next

- **`docs/handoffs/the-st-after-m1-the-owners-six-reports.md`** — the owner's six reports after M1's look,
  the brief for the next sitting (landed #328 on `e927666`; unchanged by this file).
- #235 is closed (the owner's look of 2026-12-14); #315's last bar is the owner's own look at his burst,
  unchanged.
- The landing's bar and both sittings' traps live in the two records named above; no residue of these five
  tickets is left here.
