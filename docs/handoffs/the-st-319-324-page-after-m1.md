# #319 and #321–#324 — the page after M1's look: the brief

**Session** 2026-12-14, written at the end of the sitting that landed #315 and took #235's look. Host the laptop
(12th Gen Intel i7-12700H × 20). Every number below was taken on `origin/main` at **`62ee936`** (after #320 and
#325); `git log --oneline -1` after a fetch is the authority, not this line.

**In it:** the five tickets that sitting filed against the page — **#319** (the drive's live readout, the owner's
own ask), **#321** (the page does not fit a laptop window), **#322** (the status bar wraps), **#323** (`paused`
cannot be read over the picture), **#324** (`status.cpu` says `running` with the machine off). **Named, not in
it:** **#235** (V1's M1 — the owner's look; record `docs/handoffs/the-st-235-m1-the-look.md`; the ask that closes
it is §8) and **#315**'s last bar (the owner's burst, the same look).

## 1. The five, and the order to take them

| ticket | what it is | owner's word needed first? |
|---|---|---|
| [#322](https://github.com/laurentprudhon/the-st/issues/322) | the status bar wraps at eight digits and changes height | no |
| [#323](https://github.com/laurentprudhon/the-st/issues/323) | `paused` is 12 px dim grey with no backing, over the dither | no |
| [#324](https://github.com/laurentprudhon/the-st/issues/324) | `status.cpu` answers `running` with `power: "off"` | no |
| [#321](https://github.com/laurentprudhon/the-st/issues/321) | the page does not fit a 1280 × 800 window; mono clips the drive panels | **yes** — shrink the picture (non-integer) or wrap the page under it |
| [#319](https://github.com/laurentprudhon/the-st/issues/319) | each drive's live readout: track, sector under the head, seek/read/write | **yes** — the cadence (§5) |

**One sitting for the three that need nothing**: #322, #323, #324 are page-local, ~40 lines and four rows in
all, and none of them touches the machine. #321 waits for the owner's answer (both shapes are cheap once
chosen). **#319 is its own sitting** — a seam field and, in the likely case, one field on the sample.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 319-324-page-after-m1 /opt/data/the-st-wt/319-324-page-after-m1 origin/main
cd /opt/data/the-st-wt/319-324-page-after-m1
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/                    # no ROM in a fresh worktree, and every boot needs one
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-319
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug          # Build succeeded
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-frame-rect | tail -1    # frame-rect PASS — no change is no rect, a full change is one, and a failed send is carried again
dotnet $H check-frame-rgba | tail -1    # frame-rgba PASS — the format is 'rgba8', 17 a channel, alpha 255
dotnet $H check-seam | tail -1          # seam PASS — the four members' messages, one binary frame, and a session that decodes without a socket
dotnet $H check-drive-sound | tail -1   # drive-sound PASS — a disk in and out, the spindle's two edges, a click a step and a rattle a seek
dotnet $H check-view | tail -1          # (the projection's rows — read it before #319 touches a projection)

dotnet $H boot --frames 1400 | grep -E "digest_sha256|stream_sha256|frames_to_desktop|pops_per_frame"
#   digest 6619156c… · stream c1df1cda… · desktop 864 · pops_per_frame 38 152.6 — the folds, unmoved
```

The page needs the shell; **Debug** is ~10 fps (the owner's rate), **Release** is 50 fps (what a look should be
done on):

```bash
dotnet build src/TheST.Host -c Release
dotnet src/TheST.Host/bin/Release/net11.0/TheST.Host.dll --port 8080 --store /opt/data/the-st/store
#   prints the token; open http://localhost:8080/?token=<token>
#   from Windows: powershell.exe Invoke-WebRequest — bare 403, with the token 200 (localhost, not 172.18.0.2)
#   the page's door in the console: window.theStCanvas() → {frame, drawn, skipped, asked, digest, columns, rows}
```

## 2. What the tree hands you

- **The status bar** — `ui/style.css:333` (`display: flex; flex-wrap: wrap; gap: 18px; font-size: 12px`), the
  cells' text `ui/main.js:839-845` (`frame N · M instructions · cpu X`, the `status.cpu ?? 'running'` fallback is
  line 839). Measured at 1280 × 800: the bar is **27 px** while the counter fits, **59 px** once it reaches eight
  digits, and `#status-track` moves from `x 875` on line one to `x 12` on line two.
- **The overlay** — `ui/style.css:181` (`#waiting`: `position: absolute; inset: 0`, `color: var(--dim)`,
  `font-size: 12px`, no background), `ui/main.js:1044` (`setWaiting`), and the capture hint that already owns a
  backing: `.capturing::after` at `ui/style.css:317` (`background: var(--panel); border: 1px solid var(--line)`).
- **The status projection** — `src/TheST.Emulator/Seam/Projections.cs:259` writes
  `"cpu": MachineIdentity.ActivityName(_host.Activity)` unconditionally; `StatusJson` already knows `power`.
  `MachineIdentity.ActivityName` is at `Projections.cs:36`.
- **The layout** — `ui/index.html:71` `<main id="main-area">` holds `#screen-frame` (72) and
  `<aside id="drives">` (76); `ui/style.css:160` (`#main-area`: `display: flex`, **no** `flex-wrap`),
  `#screen` at 176 (`display: block; image-rendering: pixelated`). `screen-geometry` answers the device size:
  colour `zoom 1`, `device 750 × 556`, `available 1024 × 480` (`slackY -38`); mono `zoom 2`,
  `device 1344 × 832`, `available 1024 × 480` (`slackX -160`, `slackY -176`). The mono floor of 2 is
  `design/host-layer.md` §5's own rule — **what changes is the layout, not the geometry projection**.
- **The drive views** — `Projections.cs:294-313`: `track, side, rpm, activity, sectors, blank, mediaVersion`
  (the machine-off branch writes `activity: "off"`, `track 0`, no `sector`); `View/DriveView.cs`: `DriveActivity`
  (`idle · seek · read · write · format`), `DriveSample.SectorUnderHead` (the map's, computed at
  `DriveViewProjection.cs:62`, **not serialised**), `LastStepTick` / `LastIndexTick` already on the sample.
  `ui/main.js:813` `showDrives` draws `drive.track` into `.disk` from the **500 ms** `askProjections` beat
  (`ui/main.js:1460`, `setInterval(..., 500)`).
- **The page's canvas witness** — `window.theStCanvas()` (`ui/main.js`, #315): the offscreen digest and the
  painted/skipped counts. The census (`#ffffff 298 128 · #00ff00 110 808 · #000000 8 064` on a settled desktop)
  is **not** a fault witness — see trap 1.
- **The seam's resync** — `Seam/SeamSession.cs:56` `TakeResync()`, `TheST.Host/Program.cs:556`: `hello` is the
  page asking to be treated as new (#315). Nothing in this brief's five touches it.

## 3. The asks, with their witnesses

**#322 — the bar's height is a constant of the page.** Either the track cell shrinks and clips
(`min-width: 0; overflow: hidden; text-overflow: ellipsis` on the cell, `flex: 0 1 auto` on it and not on the
others), or the count is abbreviated (`12.8 M instructions`, exact value kept in `status.instructions`). The
owner's taste picks; **do not** do both. Witness: at 1280 × 800 the bar's `getBoundingClientRect().height` is the
same at `instructions` 0 and at 20 M, and no cell's `y` differs from the first cell's. A page row in a browser
(§0's second block), not a harness row — the harness does not lay out HTML.

**#323 — the state word carries its own surface.** One shared card style for `#waiting` (`.state-card` or
`#waiting` itself): `background: var(--panel)`, `1px solid var(--line)`, the page's own 11-12 px, the card
centred; `off` keeps reading as it does (on black the same card is an improvement, not a regression). The
machine's arrow must not be the thing the word hides behind: the card is centred and the pointer stays where the
guest put it. Witness: paused in a browser — `getComputedStyle(#waiting).backgroundColor` is not transparent,
and the word is legible over the green dither at 100 % (the #235 screenshot is the before: two grey smudges
either side of the arrow).

**#324 — no part, no word.** `status` with `power: "off"` answers **no** `cpu` key (the projection already
branches on the machine elsewhere; follow that shape), and `ui/main.js:839` stops inventing `'running'` for an
absent field — the cell reads `—` or is left saying only what the machine can answer. The paused state keeps
`cpu` as the part's own word (a paused machine's CPU is still `running`; the `PAUSED` badge says the rest).
Witness: `check-seam` (the projection rows) — with the machine off the status answer carries no `cpu`; with it
on the three words are unchanged (#254's rule and its row must stay green).

**#321 — the page fits the window it is given** (after the owner's answer, §9). Numbers to design against:
`scrollWidth` 1520 in a 1280 window in mono (canvas 1344 wide beside a ~176 px column), document **1002 px**
tall in an 800 px window in colour. Two shapes, and they compose: (a) the `#main-area` row wraps **under** the
picture when the canvas plus the drive column exceed the window (`flex-wrap: wrap` on `#main-area`, or a media
query); (b) the canvas may be allowed to shrink as a **whole** (`max-width: 100%; height: auto` on `#screen`) —
non-integer zoom, `image-rendering: pixelated` keeps the pixels hard, and the taste question is the owner's.
Witness: at 1280 × 800 no panel's `getBoundingClientRect().right` exceeds `innerWidth`, `scrollWidth === 1280`,
in colour and in mono; in colour the document's own height is ≤ the window's or the keyboard panel is
explicitly collapsible.

**#319 — the drive's live readout** (after §5's cadence answer). One field on the wire: `sector` from
`view.Sample.SectorUnderHead` (0 with no map, 0 in the machine-off branch beside `activity: "off"`); one cell
under each drive's `.disk`: `track 3 · sector 7 · reading` (or `idle` / `seeking` / `writing` / `formatting`),
from `drive-views`'s existing `activity`. The readout's value is the latched last action (§5), not the
instantaneous `activity`; the sound detector (`DriveSoundDetector`, #255) keeps reading `activity` as it does
today. Witness: a harness row that mounts an image and reads `drive-views` across a seek (track changes, the
latched action names `seek`), and the page in a browser: the readout under drive A moves with a `DIR` the owner
types, and says `idle` once the motor spins down. The colours and the placement are the owner's.

## 4. The bar to reproduce, and the bar to leave

- `check-frame-rect`, `check-frame-rgba`, `check-seam`, `check-drive-sound`, `check-view`, `check-spool` green
  before and after; a page-only change never boots the machine twice in one row.
- `boot --frames 1400` — `6619156c… / c1df1cda…`, desktop 864, `pops_per_frame` 38 152.6. **All five are above
  the mailbox** (#319 reads a sample, #321–#324 touch only HTML, CSS and one projection word): a moved fold
  means the change reached into the machine.
- `probe-frame roms/emutos-1.4/etos256uk.img 800 40` — `page ≠ machine on 0` over 840 frames, unchanged.
- **G8 is the box's**, not the branch's: the gate read `7.99 ms` (budget 7.00) at 38 152.6 pops, and the parent
  alone read `7.99–8.08` at the same pops in interleaved runs with `loadavg` 1.8–2.3. If G8 is red again, take
  the parent's number in the same minute before calling it a regression.
- The page: #322–#324 by the witnesses above in a Release shell at 1280 × 800; #319's `check-drive-sound` green
  (the detector must not learn the latch by accident).

## 5. #319's one design question, stated so it can be answered

`drive-views` is pulled at a human's rate — `askProjections()` every **500 ms** (`ui/main.js:1460`) — and
`activity` is an instant, not an edge. A single sector's read is microseconds; a 500 ms sample reads `idle` on a
working disk almost always. So the readout needs a **latch in the sample's owner**: `DriveSnapshot` carries
`Activity` already, and `LastStepTick` / `LastIndexTick` are the same shape — add `LastActivityTick` (and what
the last action was, if the instant has moved on) and let the projection answer "what was the drive doing, and
when did it start". A latched window (a fixed number of ticks or one revolution) is a **rule**, and it belongs in
the view's contract, not in the page: a page that polls faster cannot see an edge the sample does not carry.
Decide with the owner: the latch's hold (until the next action, or a fixed window), and whether the readout
replaces or sits beside `.disk`'s `disk · track N`.

## 6. Traps

1. **The census is not a witness; the digest at one instant is.** `#ffffff 294 896 · #00ff00 120 536 · #000000
   1 568` is the GEM desktop before the AES draws its menu bar and icons — it appears on a correct page for
   ~500 frames, and the finished face reads `298 128 · 110 808 · 8 064`.
2. **A reload is same-instant only on a static machine.** `status.cpu` reading `stopped` (the guest's own STOP
   with the desktop idle) is what makes the page's digest and a reload's comparable.
3. **The page is a module** — nothing is reachable but `window.theStCanvas()`. Do not add a second global for a
   test; the hook answers frame, digest, painted and skipped.
4. **`status.cpu` is the part's word, not the machine's** (#254): `running · stopped · faulted`. With no machine
   there is no part — that is #324's whole point, and the fix is the projection's field, not a new state word.
5. **The mono zoom floor of 2 is §5's rule**: `device 1344 × 832` against `available 1024 × 480` is the designed
   overflow. #321 changes the *layout*, never `screen-geometry`'s numbers.
6. **In `browser_exec`, never name a Python variable `recorder`** — it shadows the harness's own object and the
   next `cdp(...)` dies with `'str' object has no attribute 'observe'`. `inject` is a safe name.
7. **A hex digest comparison needs the same buffer**: `putImageData` writes the offscreen 1:1, the visible canvas
   is a crop at an integer zoom. Compare the offscreen (`window.theStCanvas().digest`).
8. **`--store /opt/data/the-st/store`** for a look is the owner's own spool (`79c2d1d15e908ed2.stx`); a probe may
   copy it. Do not mount and write through the real spool in a test.

## 7. Reading list

- **#235**'s comment of 2026-12-14 and `docs/handoffs/the-st-235-m1-the-look.md` — the look, with the numbers
  each of the four findings rests on; `docs/handoffs/the-st-315-after-canvas-base.md` — the hook, the resync and
  the three digests that are #235's instrument.
- **#319**, **#321**, **#322**, **#323**, **#324** — each body carries its measurement and its witness.
- `ui/index.html` (71-100), `ui/style.css` (160-190, 317, 333), `ui/main.js` (`showStatus` 800-860, `showDrives`
  813, `setWaiting` 1044, `askProjections` 220-270, the 500 ms beat 1460, `theStCanvas` ~600).
- `src/TheST.Emulator/Seam/Projections.cs` (`StatusJson` ~250-262, `DriveViewsJson` 268-320);
  `src/TheST.Emulator/View/DriveView.cs` (1-130, `DriveSample` 90, `DriveView` 211);
  `src/TheST.Emulator/View/DriveViewProjection.cs` (41-120); `design/host-layer.md` §5 (the zoom), §6 (the
  drives' panel), §11 (the V2 panel that #234's face and strip belong to).

## 8. The owner's ask — look, then close #235

**This is the one step that is not a session's.** #235's gate is *"the look happened, and its result is written
down"*: the second half is done (`docs/handoffs/the-st-235-m1-the-look.md`, four findings filed), the first is
the owner's own eyes and his answers to four questions.

1. Start the shell on a build of `main` (**Release**, the good rate) on the port the page is opened at:
   `dotnet src/TheST.Host/bin/Release/net11.0/TheST.Host.dll --port 8080 --store /opt/data/the-st/store`, and
   open `http://localhost:8080/?token=<the token it prints>`. The page's door in the console is
   `window.theStCanvas()`.
2. Look at the desktop; then the four states, in this order: **off** (black, `waiting for the machine…`),
   **paused** (the last picture held — finding #323 lives here), **mono** (the monitor selector, while off —
   finding #321 lives here), and a disk in drive A (the drive cell and the lens).
3. Answer, and these are what #321 and #322 wait on:
   - **#321**: may the mono picture **shrink** (non-integer zoom, 1344 → whatever fits) or should the drive
     column **wrap under** the picture?
   - **#322**: abbreviate the instruction count (`12.8 M instructions`) or let that cell **scroll**?
   - **#323** and **#324**: worth the next sitting, or leave them on the shelf?
4. Then **close #235** — a word on the ticket (or to the session) that the look happened, and the four answers
   above; the findings are already ticketed, so nothing else is owed. #315's last bar is the same look: if the
   burst leaves the canvas identical to a reload's digest, say so there too and #315 closes with it.
