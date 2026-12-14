# #319 and #321–#324 — the page after M1's look: the record

**Session 2026-12-14**, host the laptop (12th Gen Intel i7-12700H × 20). Brief
`docs/handoffs/the-st-319-324-page-after-m1.md`. Base `e927666` (`origin/main` after #327); branch
`319-324-page-after-m1`, worktree `/opt/data/the-st-wt/319-324-page-after-m1`.

**In it:** #322, #323 and #324 — the three page-local findings that needed no owner's ruling — landed as
`efbce4c` (#324), `ef01fa7` (#322) and `87377aa` (#323). **Named, not in this file:** #321 and #319 — their
answers (the brief's §8 and §5) were not given in this sitting, so both stay open, waiting on the owner's
word; #235 is already closed by his look of 2026-12-14, and #315's last bar is the same look.

## 1. What landed, in one table

| ticket | what it is | where | commit |
|---|---|---|---|
| #324 | `status.cpu` is absent with the machine off; the page invents no word for it | `src/TheST.Emulator/Seam/Projections.cs`, `tools/validation-harness/CheckSeam.cs`, `ui/main.js` | `efbce4c` |
| #322 | the status bar's height is a constant of the page: the count is abbreviated from a thousand (`12.8 M instructions`) and the bar is one `nowrap` line whose counter cells may shrink; the track cell's `cpu` word keeps its width | `ui/main.js`, `ui/style.css` | `ef01fa7` |
| #323 | the state word is a centred `--panel` card with a `--line` border and `--ink` text; the picture stays underneath, the pointer where the guest left it | `ui/style.css` | `87377aa` |

**One line of the design's contract moved, and it is #324's:** a projection answers only what exists. With
`power: "off"` there is no part, so `status` carries no `cpu` key; paused keeps the part's own word (a paused
CPU is still `running`; the PAUSED badge says the rest). The page stops reading an absent field as `running`.

## 2. The witnesses, before and after

**#324 — check-seam, 22 → 23 rows.** New row: *"with no machine the status answer carries no cpu — there is no
part to answer (#324)"*, measured `power off, cpu absent`. The on-state row is unchanged (*"the status answer
names what the CPU is doing — one of the machine's three answers, never a guess"*, `running`), and #254's six
`CpuActivityRule` rows stay green. In the Release page at 1280 × 800 after `power off`: the track cell reads
`frame 0 · 0 instructions`, with no `cpu` word and no `data-cpu` attribute.

**#322 — the bar at 1280 × 800.** Before: the brief's measurement at 12 781 826 instructions (27 → 59 px, the
track cell `x 875` line one → `x 12` line two), and this sitting's own read of the base page — **59 px**
already at frame 592 / 3 582 036 instructions, because `#status-frame` carries its own `· picture 592` and
had grown to 311 px; the track cell sat at `y 982` against every other cell's `y 950`. After (`ef01fa7`,
Release shell): bar **27 px** and every visible cell at **y 950** at 0 instructions (off,
`frame 0 · 0 instructions`) and at 20.4 M instructions (`frame 5978 · 20.4 M instructions · cpu stopped`,
track cell 332 px, `clientWidth = scrollWidth = 332`, fully visible); `#status-frame` ellipses to 199 of
318 px and `#status-audio` to 49 of 51 px; `scrollWidth` 1265 (the 1280 window minus its 15 px scrollbar), no
sideways scroll.

**#323 — the paused word.** Before: 12 px `var(--dim)` (#6d7a88) with no backing, illegible over the dither
(#235's screenshot). After (`87377aa`), paused over the live GEM desktop (desktop digest `a2adec95`,
`frame 6238`): `getComputedStyle(#waiting).backgroundColor` `rgb(22, 28, 36)`, `borderTopColor`
`rgb(36, 48, 64)`, colour `rgb(200, 208, 218)`, text `paused`, card 69 × 31 px centred at (353, 372) in the
picture; the word is legible at 100 % over the dither. Off draws `waiting for the machine…` on the same card;
an empty overlay is hidden (`#waiting:empty`).

## 3. The bar

- `check-frame-rect` 17 ok PASS, `check-frame-rgba` 11 ok PASS, `check-seam` **23 ok PASS** (22 → 23),
  `check-drive-sound` 17 ok PASS, `check-view` 90 ok PASS, `check-spool` 51 ok PASS, `check-layers.sh` 16 ok
  PASS.
- `boot --frames 1400` on the branch: `digest 6619156c…`, `stream c1df1cda…`, desktop **864**,
  `pops_per_frame` **38 152.6**, `batches` 28 449 191 — the base's own reading and the brief's, before and
  after the commits; nothing here reached the machine.
- `probe-frame roms/emutos-1.4/etos256uk.img 800 40`: `frames through the wire: 840`, `page ≠ machine on 0`.
- `scripts/validate.sh` stamp `runs/20261214T205112Z` — **1732 ok, one FAIL**: G8 — 7.45 ms a frame (budget 7.00; 6.82 on the desktop) at 38 152.6 pops, with a sibling session's harness boot holding a core and the owner's shell up (loadavg 1.61 at start, 1.7–2.5 during the run). Parent alone (`/opt/data/the-st-wt/319-parent`, `e927666`, Release, same sitting, loadavg 2.85/2.05/1.72 → 2.80/2.07/1.73): **7.59 ms** a frame at 38 152.6 pops, desktop 864 — the budget's red on the base tree too, so G8 is the box's reading, not this branch's; all other rows green.
- The page witnesses above were taken in a Release shell built from the branch (`--port 8081`, a scratch
  store, never the owner's 8080/store), at 1280 × 800, EmuTOS 1.4 UK colour; the desktop digest was
  `a2adec95` and the finished face's census unchanged.

## 4. Traps this sitting turned up

1. **The bar's wrap is structural, not an eight-digit threshold.** The base page already wrapped at frame
   592 (3.5 M instructions): `#status-frame` (`frame 8.6 ms / 20.0 ms (43 %) · picture 592`) was 311 px, so
   the point the ticket measured at 12 781 826 was where a running page happened to cross the line.
   Abbreviating the count alone is a fix for one string; the one-line bar with shrinkable counter cells is
   the invariant.
2. **The state card is the overlay itself, moved off `inset: 0`.** A full-bleed `#waiting` with `--panel`
   would hide the paused picture; a card at `left/top 50%` with `translate(-50%, -50%)`, `pointer-events:
   none` and `#waiting:empty { display: none }` keeps the picture, the pointer path and the contrast — and
   `getComputedStyle(#waiting).backgroundColor` is the non-transparent reading #323's witness asks for.
3. **In the status bar, shrink the counter cells, not the liveness word.** `#status-track` holds `flex: 0 0
   auto` because its tail is `cpu running/stopped` — #254's answer; `#status-frame` (which repeats the
   picture counter the track already carries) and `#status-audio` are the cells that give way.
4. **A fresh shell starts powered on.** The first open of `--port 8081` showed a running machine, so the first
   click on the toggle went to `power off` and the off-state witness is the second reading; a page opened
   while the tab is hidden runs no `requestAnimationFrame` until `Page.bringToFront`.

## 5. What the next sitting inherits

- **#321** is untouched: `#main-area` is still `display: flex` with no `flex-wrap` (`ui/style.css:159`),
  `#screen` has no `max-width` or `height: auto`, and the document is still 1002 px tall at 1280 × 800
  (`scrollWidth` 1520 in mono). The owner's two answers — shrink the picture or wrap the column, and whether
  the keyboard panel collapses — are the brief's §3/§6.
- **#319** is untouched: `DriveViewsJson` still writes `activity` as the instant and no `sector`;
  `DriveSample.SectorUnderHead` is computed at `DriveViewProjection.cs:62` and not serialised; `showDrives`
  still draws only `drive.track` in `.disk`; there is no `LastActivityTick` on `DriveSnapshot`. Its latch rule
  (hold and placement) is the brief's §5.
- #235 is closed; #315's last bar is the owner's look at his burst, unchanged.
