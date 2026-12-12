# `#272` `#273` `#274` — the page's second look: **closed** (the pointer, the mono, the drives' voice)

**Executed 2026-12-12 from `main` `95c24a7`.** Commits `036295e` `page(#272)`, `98d7a92` `host(#273)`,
`34e9fc2` `page(#274)`; one PR. The gate it landed on is `runs/20261212T165628Z` (1 577 `ok`, one `FAIL` — G8's
host reading, re-taken alone; the after-record carries the three pairs), and the record beside this file is
`the-st-272-274-after-the-pointer-the-mono-and-the-drives-voice.md`.

**Next ticket: `#278` — the mono machine halts after its desktop.** Not a page ticket, but it is the one that
blocks the next SM124 look: the guest stops at exactly 7 951 032 retired instructions, so no mono witness that
needs the guest (the arrow, a typed key, a drive's motor) can be taken until it is fixed. `#279` — the frame
cell divides by 20.032 on the SM124 because `screen-geometry` never carried `framePeriodMs` — is a small,
independent display fix and the parallel alternative.

## 1. What the tree hands you

| ticket | the rule the tree now states | where it is written | the row that grades it |
|---|---|---|---|
| #272 | the pointer is **locked** — `requestPointerLock` on the first click over the canvas — and capture arms on the first `pointerdown`/`pointermove` as well as on entry; `Escape` and any lost lock end capture; a **refused** lock leaves the page unlocked and still following the cursor (`WrongDocumentError` is what a hidden document answers) | `ui/main.js`'s pointer block, `ui/style.css`'s capture notice, `design/host-layer.md` §5 "The pointer." and §6's port-0 bullet | the page's own state; no harness row exists for the page (M1 is the owner's, `design/validation.md` §5) |
| #273 | on the SM124 `Z` is the largest **even** integer, never below 2 — 1344 × 832 where the colour picture is 750 × 556, 2688 × 1664 on a display that takes it. The window, its slack and the crop do not move; the floor of 2 is the one place the device may overflow the drawing area, and the row says so | `ScreenGeometry.For`'s ③ and its class doc, `design/host-layer.md` §5 (rule ③, the ③ table row, the pointer's cell) | `check-geometry` — 34 assertions, including his own 2048 × 780 area in both tubes, the 672 × 480 floor that overflows, 3840 × 2160 at Z 4 and not 5 |
| #274 | the drives' sound belongs to the machine's **state**: `silence()` (every spin stopped, drive gain 0) on `power !== 'on'`, a closed socket and a second without a frame; `wake()` restores the gain and resumes nothing; an event arriving while silent starts nothing; `motor-off` stays the polite stop | `ui/drive-sound.js`, `ui/main.js`'s `syncDrives`, `design/host-layer.md` §7.1 | `check-drive-sound` (10 assertions — the wire's half: a session that ends powered off has `motor-on` as its last word) and `check-host-loop` (27 — the machine's half: a dead machine publishes no frame, and a frame is the only thing that carries a block) |

**One correction to the program this file used to be.** §2.3 asked for `Z' = min(availW / (672/2),
availH / (416/2))`, which is *twice the largest fit* and always overflows the window it was computed in — the
brief's own illustration (1344 × 832 at Z 2) cannot come out of it. What landed is the reading its witness and
ticket #273's ("scales to Z 4 on a display that can take it") both describe: the largest **even** multiple,
never below 2. Same numbers for his window, a rule that fits.

**And §3.4's single headless row became two**, because the ticket's sentence has two halves and they have two
owners: the machine's half is `check-host-loop`'s (it boots EmuTOS, which `check-drive-sound`'s header forbids by
design — "no machine, no clock, no image"), the wire's half is `check-drive-sound`'s.

Bar that must hold for anything built on this: `scripts/validate.sh` green apart from G8 (the box's reading,
quoted with its load and re-taken alone), `check-layers.sh`, and the boot's pair at
`scripts/cpu-shape-check.sh`'s constants (`a92b5f47` / `53ce4ce5`, desktop 789, `pops_per_frame` 37 648.3) —
measured identical on this branch and on `95c24a7` alone. No file under `src/TheST.Machine` moved, so no bless
was owed.

## 2. The residue that is not these tickets'

- **#278** — the mono guest halts at 7 951 032 retired instructions after its desktop, on both trees and every
  boot tried; `status.instructions` freezes while `pictureFrame` climbs and the guest's arrow and keyboard do
  nothing. Found by #273's pointer witness, never by its code — the branch is right to have quoted the halt
  instead of inventing the reading.
- **#279** — `screen-geometry` carries no `framePeriodMs`, so `ui/main.js`'s `?? 20.032` is the only period the
  status bar ever divides by: the SM124 reads 43 % high. A projection-shape decision (which projection owns the
  period), filed rather than guessed at inside a page commit.
- **The page still has no harness row.** #272's and #274's page halves were witnessed live — the page's own
  state, its posts on the wire, an instrumented `AudioBufferSourceNode` — and both remain one browser session
  away from a regression. Nothing carries that work yet; M1 (`design/validation.md` §5) is where the campaign
  keeps it.
