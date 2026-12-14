# #319 and #321 — the page after M1's look: the record

**Session 2026-12-14**, host the laptop (12th Gen Intel i7-12700H × 20). Brief
`docs/handoffs/the-st-319-324-page-after-m1.md` (the remainder after #322–#324 landed, PR #329); base
`bd06588`; branch `319-321-layout-readout`, worktree `/opt/data/the-st-wt/319-321-layout-readout`.

**In it:** the two tickets the previous brief waited on the owner for — **#319** (the drive's live readout)
and **#321** (the page fits the window) — both landed from the owner's rulings of 2026-12-14:

- **#321**: *"an arbitrary non integer zoom, maybe with anti aliasing or something, so that the screen takes
  all the available vertical or horizontal space on the page"*; *"enable the drives below the screen when there
  is not enough horizontal space, but then the two drives should be on the same line, not in the same
  column"*; *"yes, make the keyboard collapsible when there is not enough vertical space"*.
- **#319**: *"the full disk status should replace the current label under the disk. the latched action should
  hold until the next action or for a fixed window, whatever happens first."*

**Named, not in it:** the six reports after M1 (`docs/handoffs/the-st-after-m1-the-owners-six-reports.md`, the
next sitting's brief) and #315's last bar (the owner's burst, unchanged).

## 1. What landed, in one table

| ticket | what it is | where | commit |
|---|---|---|---|
| #319 | `drive-views` gains `sector` and `latchedActivity`; the drive sample carries `LastActivity`/`LastActivityTick`; the controller marks a Read Sector's data field; the page's `.disk` line becomes the full status | `DiskDrive.cs`, `Floppy.cs`, `Disk.cs`, `DriveView.cs`, `DriveViewProjection.cs`, `Projections.cs`, `CheckSpool.cs`, `CheckView.cs`, `ui/main.js`, `design/host-layer.md` §2.1 | `4b7ed8d` |
| #321 | the page fits the window: fractional filtered CSS fit of the canvas, the drives under the picture on one line, the keyboard collapsible (auto and a toggle), the pointer's CSS pixels divided by the fit | `ui/index.html`, `ui/style.css`, `ui/main.js`, `design/host-layer.md` §5 | `241e244` |

**One rule moved, and it is #319's:** the drive's `activity` stays the instantaneous word (the sound detector's
input), while the readout reads **`latchedActivity`** — the last action the drive or the controller began, held
until the next action or **one revolution** (6 400 000 ticks), whichever comes first, and `idle` at once when
the spindle stops. The controller's own mark is `IDiskDrive.Reading` (a default no-op, so seam doubles ignore
it): `RD` is a passive output, so the drive cannot see a read.

## 2. The witnesses, before and after

**#319 — check-view 90 → 95, check-spool 51 → 58.** `check-view`'s `TheLatch` five rows: the sample carries
`LastActivity`/`LastActivityTick` and the latch names it inside the window; at `Revolution − 1` it still holds;
at `Revolution` it answers `idle`; a later action replaces the old one; a stopped spindle reads `idle` at once.
`check-spool`'s `TheReadout` seven rows: `sector 4` matches the projection's own sample at track 0 (byte
offset 2061); a step changes the track and both `activity` and `latchedActivity` name `seek`; after the settle
`activity` is `idle` while `latchedActivity` still names `seek`; one revolution later the latch is `idle`; a
second step refreshes it (`track 2`, `seek`); motor off reads `idle`; the machine-off branch carries `sector
0`, `activity off`, `latchedActivity off`. `check-drive` 93, `check-fdc` 66, `check-disk` 59, `check-write`
70, `check-drive-sound` 17 unchanged green.

In a Release shell at 1280 × 800, disk A mounted: the `.disk` line read `disk · track 0 · sector 5 · idle`,
then `sector 0 · idle` as the head passed the index. Booting with the disk inserted: off reads `disk · in the
drive, read at power on`; on it read `disk · track 0 · sector 0 · idle`, at **8.05 s** `disk · track 0 ·
sector 3 · reading`, at 9.06 s `sector 4 · idle`, at 10.08 s `sector 0 · idle`. (That boot-with-disk-in-A does
not reach the desktop is the six-reports brief's report 6, untouched here.)

**#321 — the page at 1280 × 800.** Before: mono `scrollWidth` 1520 with the drive panels clipped, colour
document 1002 px tall in an 800 px window (brief §3). After (`241e244`, Release shell, EmuTOS 1.4 UK):

- **colour**: `clientWidth × clientHeight` 1280 × 800, `scrollWidth × scrollHeight` **1280 × 800**; canvas
  bitmap 750 × 556 at CSS **821 × 608** (scale 1.0947 × 1.0935, `image-rendering: auto`); the column beside
  at x 847…1268; keyboard auto-collapsed (37 px header, body `display: none`, button `show`); no visible box
  right of 1280 or below 800.
- **mono**: `scroll` **1280 × 800**, `main-area.drives-below`; the drive row 1256 × 146 px with drive A at
  x 12…635 and drive B at x 645…1268 — **same y 641, side by side**; canvas bitmap 1344 × 832 at CSS
  **736 × 456** (scale 0.5476 × 0.5481); keyboard collapsed; no box right of 1280 or below 800.
- **the keyboard toggle**: opening it manually keeps the page inside 800 px (main 406 high, canvas 358 × 222,
  scroll still 1280 × 800); closing restores 736 × 456 — the auto state is overridden by the owner's click.
- **125 % chrome text scale**: scroll 1280 × 800, canvas 619 × 383, keyboard collapsed; the fit uses
  `getBoundingClientRect` because the bars and the drives carry the CSS `zoom`.
- **the pointer**: at the mono fit (scale 0.5476), two 10 CSS-px moves posted `dx 18` each with the fraction
  carried, then −5 CSS px posted `dx −8` — CSS pixels divided by the fit before the seam's own accumulator.

## 3. The bar

- `check-frame-rect` 17 ok PASS, `check-frame-rgba` 11 ok PASS, `check-seam` 23 ok PASS, `check-drive-sound`
  17 ok PASS, `check-view` **95** ok PASS (90 → 95), `check-spool` **58** ok PASS (51 → 58), `check-layers.sh`
  16 ok PASS. `check-drive` 93, `check-fdc` 66, `check-disk` 59, `check-write` 70 green.
- `boot --frames 1400` on the branch: `digest 6619156c…`, `stream c1df1cda…`, desktop **864**,
  `pops_per_frame` **38 152.6**, `batches` 28 449 191 — identical to the base; the #319 machine-side mark
  (`Reading`) landed nothing the guest reads, and #321 is page-only.
- `probe-frame roms/emutos-1.4/etos256uk.img 800 40`: `frames through the wire: 840`, `page ≠ machine on 0`.
- `scripts/validate.sh` stamp `**1744 ok, one FAIL**: G8 — 7.52 ms a frame (budget 7.00; 6.82 on the desktop) at 38 152.6 pops, loadavg 1.07–1.47 around the run. Parent alone (`/opt/data/the-st-wt/319-321-parent`, `bd06588`, Release, same sitting, loadavg 1.47/1.40/1.34 → 1.71/1.45/1.36): **7.58 ms** a frame at 38 152.6 pops, desktop 864 — the budget's red on the base tree too, so G8 is the box's reading, not this branch's; all other rows green`.

## 4. Traps this sitting turned up

1. **A CSS fit makes a CSS pointer pixel not a host pixel.** With the canvas scaled as a whole, `movementX/Y`
   must be divided by the fitted scale; the page carries the fractional host pixels across events (two 10 px
   moves at 0.5476 → 18, 18 with the remainder kept), before the seam's `PointerAccumulator` divides by the
   mode's scale. `pixelated` is right only at an exact integer multiple; a fractional fit is filtered
   (`image-rendering: auto`).
2. **`zoom: var(--ui-scale)` is not `offsetWidth`/`offsetHeight`.** The bars, the drives and the keyboard carry
   the chrome's CSS zoom, so the fitter must measure them with `getBoundingClientRect`; mixing unzoomed
   offsets with `window.innerHeight` under-fits at 125 %.
3. **A fixed-height page needs a remembered keyboard height.** With `body { height: 100vh }` and the main area
   the flexible row, the keyboard's body is `display: none` when collapsed; the auto-collapse decision keeps
   the body's last measured height and the heading's own height, and a toggle sets the choice free of auto
   (`keyboardAuto = false`) so a resize never undoes the owner's click.
4. **The readout's latch is the start of the last action, not the instant.** `SetActivity` records the tick;
   `LatchedActivity` compares `sample.Tick − LastActivityTick` against one revolution and checks `MotorOn`
   first — a step past the 15 ms settle is already `idle` instantaneously while the latch still names `seek`.
5. **A read is the controller's mark.** No drive code sets `DriveActivity.Read`; `Floppy.ReadSector` calls
   `IDiskDrive.Reading(dataStart, dataEnd)` on the data field's byte instants, and the default interface
   implementation is a no-op so `SyntheticDrive` (check-fdc) and seam doubles need no change.
6. **A fresh `--port 8081` shell starts powered on** (as the previous record notes), and a hidden tab runs no
   `requestAnimationFrame`; both bit the page measurement until the page was brought to front.

## 5. What the next sitting inherits

- **The six reports** — `docs/handoffs/the-st-after-m1-the-owners-six-reports.md` (landed #328; written on
  `e927666`; its reports are the owner's six and are *not* #235's word). That is the next sitting's program.
- **#319 and #321 are done**; both closed on the ticket with the merge that carries these commits, and the
  brief `docs/handoffs/the-st-319-324-page-after-m1.md` is rewritten as the closing state.
- #235 is closed; #315's last bar (the owner's own look at his burst) is unchanged.
