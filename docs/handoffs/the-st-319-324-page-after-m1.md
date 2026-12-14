# #319 and #321–#324 — the page after M1's look: the two that wait on the owner

**Session** 2026-12-14. Host the laptop (12th Gen Intel i7-12700H × 20). Base `e927666` (`origin/main` after
#327); the landing is `docs/handoffs/the-st-319-324-after-page-m1.md`, commits `efbce4c` (#324), `ef01fa7`
(#322), `87377aa` (#323) on the branch `319-324-page-after-m1`, worktree
`/opt/data/the-st-wt/319-324-page-after-m1`. **Read the record first:** it carries what landed and the bar
re-taken on this tree.

**In it now:** only the two findings that wait on the owner's word — **#321** (the page does not fit a laptop
window) and **#319** (the drive's live readout). **Closed 2026-12-14:** #322 (the status bar holds one line),
#323 (the state word's card), #324 (`status.cpu` absent with the machine off). **Named, not in it:** #235
(closed by the owner's look of 2026-12-14) and #315's last bar (the same look).

## 1. The two left, and the word each waits on

| ticket | what it is | the owner's answer it waits on |
|---|---|---|
| [#321](https://github.com/laurentprudhon/the-st/issues/321) | the page does not fit a 1280 × 800 window; mono clips the drive panels | shrink the picture (non-integer) or wrap the column under it — and whether the keyboard panel collapses |
| [#319](https://github.com/laurentprudhon/the-st/issues/319) | each drive's live readout: track, sector under the head, seek/read/write | the latch's hold (until the next action, or a fixed window) and whether the readout replaces or sits beside `disk · track N` |

**Until each answer is given, its ticket is not a session's.** Both shapes are one small slice once chosen.

## 2. What the tree hands you

- **#321** — unchanged by the landing: `ui/index.html:71` `<main id="main-area">` holds `#screen-frame` (72)
  and `<aside id="drives">` (76); `ui/style.css:159` `#main-area` is `display: flex` with **no** `flex-wrap`,
  `#screen` at `176` is `display: block; image-rendering: pixelated` with no `max-width`; `screen-geometry`
  answers colour `zoom 1`, `device 750 × 556`, `available 1024 × 480` (`slackY -38`) and mono `zoom 2`,
  `device 1344 × 832`, `available 1024 × 480` (`slackX -160`, `slackY -176`). Measured at 1280 × 800: client
  width 1265 (15 px scrollbar), `scrollWidth` 1520 in mono, document 1002 px tall in colour. The mono floor
  of 2 is `design/host-layer.md` §5's own rule — **what changes is the layout, not the geometry projection**.
- **#319** — unchanged: `Seam/Projections.cs`'s `DriveViewsJson` (273-322) writes `track, side, rpm,
  activity, sectors, blank, mediaVersion` and no `sector`; the machine-off branch writes `activity: "off"`,
  `track 0`; `View/DriveView.cs`'s `DriveSample` (84) carries `Activity`, `SectorUnderHead` (computed at
  `DriveViewProjection.cs:62`), `LastStepTick`, `LastIndexTick` — no `LastActivityTick`; `ui/main.js`'s
  `showDrives` (897) draws only `.disk`. `DriveSoundDetector` (#255) reads `activity` as the instantaneous
  truth and keeps doing so.

## 3. The two asks, with their witnesses

**#321 — the page fits the window it is given** (after the owner's answer). Numbers to design against:
`scrollWidth` 1520 in a 1280 window in mono (canvas 1344 wide beside a ~176 px column), document **1002 px**
tall in an 800 px window in colour. Two shapes, and they compose: (a) the `#main-area` row wraps **under**
the picture when the canvas plus the column exceed the window (`flex-wrap: wrap` on `#main-area`, or a media
query); (b) the canvas may be allowed to shrink as a **whole** (`max-width: 100%; height: auto` on
`#screen`) — non-integer zoom, `image-rendering: pixelated` keeps the pixels hard, and the taste question is
the owner's. **Wrap alone does not fit the mono canvas** (1344 > 1265): `scrollWidth === clientWidth` needs
the shrink too. Witness: at 1280 × 800 no panel's `getBoundingClientRect().right` exceeds `innerWidth` and
`document.documentElement.scrollWidth === document.documentElement.clientWidth` (1265 with the scrollbar), in
colour and in mono; in colour the document's own height is ≤ the window's or the keyboard panel is
explicitly collapsible.

**#319 — the drive's live readout** (after §5's cadence answer). One field on the wire: `sector` from
`view.Sample.SectorUnderHead` (0 with no map, 0 in the machine-off branch beside `activity: "off"`); one cell
under each drive's `.disk`: `track 3 · sector 7 · reading` (or `idle` / `seeking` / `writing` / `formatting`),
from `drive-views`'s existing `activity`. The readout's value is the latched last action, not the
instantaneous `activity`; the sound detector (`DriveSoundDetector`, #255) keeps reading `activity` as it does
today. Witness: a harness row that mounts an image and reads `drive-views` across a seek (track changes, the
latched action names `seek`), and the page in a browser: the readout under drive A moves with a `DIR` the
owner types, and says `idle` once the motor spins down. The colours and the placement are the owner's.

## 4. The bar to reproduce, and the bar to leave

- `check-frame-rect` 17, `check-frame-rgba` 11, `check-seam` **23** (one row more than before #324),
  `check-drive-sound` 17, `check-view` 90, `check-spool` 51 green; `check-layers.sh` 16 ok. A page-only change
  never boots the machine twice in one row.
- `boot --frames 1400` — `6619156c… / c1df1cda…`, desktop 864, `pops_per_frame` 38 152.6, `batches` 28 449
  191. Both tickets are above the mailbox: a moved fold means the change reached into the machine.
- `probe-frame roms/emutos-1.4/etos256uk.img 800 40` — `page ≠ machine on 0` over 840 frames.
- **G8 is the box's**, not the branch's: this sitting's gate read 7.45 ms (budget 7.00) at 38 152.6 pops, and the parent alone paid 7.59 ms at the same pops in the same sitting (loadavg 2.85 → 2.80), with a sibling's harness and the owner's shell up — the box, not the change. Take the parent's number in the same minute before
  calling it a regression.
- The page: the chosen witness above in a Release shell at 1280 × 800; #319's new harness row beside
  `check-drive-sound` green (the detector must not learn the latch by accident).

## 5. #319's one design question, stated so it can be answered

`drive-views` is pulled at a human's rate — `askProjections()` every **500 ms** — and `activity` is an
instant, not an edge. A single sector's read is microseconds; a 500 ms sample reads `idle` on a working disk
almost always. So the readout needs a **latch in the sample's owner**: `DriveSnapshot` carries `Activity`
already, and `LastStepTick` / `LastIndexTick` are the same shape — add `LastActivityTick` (and what the last
action was, if the instant has moved on) and let the projection answer "what was the drive doing, and when
did it start". A latched window (a fixed number of ticks or one revolution) is a **rule**, and it belongs in
the view's contract, not in the page: a page that polls faster cannot see an edge the sample does not carry.
Decide with the owner: the latch's hold (until the next action, or a fixed window), and whether the readout
replaces or sits beside `.disk`'s `disk · track N`.

## 6. Traps

1. **The census is not a witness; the digest at one instant is.** `#ffffff 294 896 · #00ff00 120 536 ·
   #000000 1 568` is the GEM desktop before the AES draws its menu bar and icons; the finished face reads
   `298 128 · 110 808 · 8 064`.
2. **A reload is same-instant only on a static machine.** `status.cpu` reading `stopped` (the guest's own STOP
   with the desktop idle) is what makes the page's digest and a reload's comparable.
3. **The page is a module** — nothing is reachable but `window.theStCanvas()`. Do not add a second global for a
   test; the hook answers frame, digest, painted and skipped.
4. **`status.cpu` is the part's word, not the machine's** (#254): `running · stopped · stuck`. With no machine
   there is no part, so the key is absent since #324 — never read it with a `?? 'running'` fallback.
5. **The mono zoom floor of 2 is §5's rule**: `device 1344 × 832` against `available 1024 × 480` is the
   designed overflow. #321 changes the *layout*, never `screen-geometry`'s numbers.
6. **In `browser_exec`, never name a Python variable `recorder`** — it shadows the harness's own object and the
   next `cdp(...)` dies with `'str' object has no attribute 'observe'`. `inject` is a safe name. And a fresh
   `--port` shell starts powered on: the first toggle click is `power off`.
7. **A hex digest comparison needs the same buffer**: `putImageData` writes the offscreen 1:1, the visible
   canvas is a crop at an integer zoom. Compare the offscreen (`window.theStCanvas().digest`).
8. **`--store /opt/data/the-st/store`** for a look is the owner's own spool (`79c2d1d15e908ed2.stx`); a probe
   may copy it. Do not mount and write through the real spool in a test.

## 7. Reading list

- `docs/handoffs/the-st-319-324-after-page-m1.md` — the record, the three landings and the bar.
- **#235**'s comment of 2026-12-14 and `docs/handoffs/the-st-235-m1-the-look.md` — the look and the four
  findings; `docs/handoffs/the-st-315-after-canvas-base.md` — the hook, the resync and the three digests.
- **#319**, **#321** — each body carries its measurement and its witness.
- `ui/index.html` (71-100), `ui/style.css` (159-190), `ui/main.js` (`showDrives` 897, `askProjections` 241,
  the 500 ms beat, `theStCanvas` 602); `src/TheST.Emulator/Seam/Projections.cs` (`DriveViewsJson` 273-322);
  `src/TheST.Emulator/View/DriveView.cs` (`DriveSample` 84); `DriveViewProjection.cs` (41-128);
  `design/host-layer.md` §5 (the zoom), §6 (the drives' panel), §11.
