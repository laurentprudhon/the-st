# `#272` `#273` `#274` — the page's second look: the pointer, the mono, the drives' voice

**Briefed 2026-12-12, from the owner's second look at the live page** (`main` at `cb3385c`, his browser,
2560 × 1600). One file, three tickets, because his look found them together and they meet in one file set
(`ui/main.js`, `ui/drive-sound.js`, `src/TheST.Emulator/Host/ScreenGeometry.cs`) — but each section is its own
ticket and each lands as its own commit.

## 0. What his look confirmed first

> *"the power on/off, pause/resume, reset buttons now work"* · *"color or monochrome selector work"*

So #269 (`cb3385c`'s loop supervision) and #259/#260/#263/#265 (the page) are what they claim to be, and the
three tickets below are what his session could not work around. Nothing here re-opens those.

---

## 1. `#272` — the pointer: capture that begins only on a fresh entry, and a cursor that leaves the desk

### 1.1 His words

> *"after power off/on or a reset, the mouse is not captured anymore ! (even if i refresh the page)"*
> *"very important : the mouse pointer starts at the center of the screen : starting from there, i can only move
> it in the top left quarter of the screen, but i can never reach the bottom part of the screen before my mouse
> leaves the capture area - there is a difference between the mouse position on the host screen and the GEM
> pointer on the atari st desktop"*

### 1.2 What the page does today, and why both symptoms follow from it

`ui/main.js`:

```js
canvas.addEventListener('pointerenter', () => setCapture(mousePlugged()));   // :829
canvas.addEventListener('pointerleave', () => setCapture(false));            // :830
```

- **Capture begins on the *transition* into the canvas, and on nothing else.** A page that loads — or a machine
  that is power-cycled — with the host's cursor *already* over the picture never gets a `pointerenter`, so
  `capturing` stays false and every `pointermove` is dropped at `if (!capturing) return;`. That is his "even if I
  refresh the page": the cursor never left, so the page never armed itself.
- **`capturing` ends when the physical cursor leaves the element**, and `event.movementX/Y` only arrive while the
  element has the physical pointer. A 750 × 556 canvas is crossed by one diagonal of a hand's movement, so the
  guest's arrow stops for ever halfway — his "only the top-left quarter".

The machine's own start point is **not** a defect: TOS's desktop places the pointer at the middle of the screen,
and that is what he sees. What is missing is a pointer that does not run out of desk.

### 1.3 The fix, one rule: **the pointer is locked, and the page owns only what the lock gives it**

- `screen.requestPointerLock()` on the first `pointerdown` over the canvas — a gesture the browser accepts — so
  `movementX/Y` keep arriving past the canvas' edge, unbounded, and the host's cursor is hidden by the lock
  itself (making #263's `cursor: none` a fallback rather than the mechanism);
- **capture also arms on `pointerdown` and on `pointermove`** over the canvas, never only on `pointerenter`: a
  page that loads with the cursor inside is a page whose first move arms it;
- `Escape` releases the lock, exactly as the page's own announcement already promises
  (`ui/main.js:785-791`, and `body.capturing #screen-frame::after`'s *"pointer captured — Escape releases it"*);
- `pointerlockchange` to `null` ends capture the same way `pointerleave` does — the page must never believe it
  has the pointer when the browser has taken it back (the user pressed Escape twice, the tab lost focus, the
  lock was denied);
- the posts keep their shape (`{kind:'pointer', dx, dy, button, at}`) — the machine's `$10` path, the pointer
  accumulator and the scale (`PointerScale`: 2Z × 2Z low, Z × 2Z medium, Z × Z mono) are untouched.

Two traps, both already paid for elsewhere in this tree:

1. **`requestPointerLock` returns a promise in the newest browsers and a value in the older ones**, and it is
   refused without a gesture or when the document is not focused — a refusal must leave the page in its
   *unlocked* state, not in a half-captured one;
2. **the lock swallows the browser's own shortcuts** while it is held — the page's Escape rule already handles the
   way out, and the brief that added capture (#232) named the same trap. Nothing else may be swallowed.

### 1.4 The witness

- live: click once on the picture, draw a circle with the mouse — the arrow goes all the way round and never
  stops at an edge; Escape hands the cursor back; a reload *with the cursor already on the picture* captures on
  the first move;
- the page's own state as a row: `document.pointerLockElement === canvas` while captured, `null` after Escape and
  after a power cycle, `body.capturing` in step with it.

---

## 2. `#273` — the mono picture is half the colour one, and the zoom rule is why

### 2.1 His words

> *"you should zoom x2 the monochrome screen"*

### 2.2 The numbers

`ScreenGeometry.For` (`src/TheST.Emulator/Host/ScreenGeometry.cs:152-154`) takes **the largest integer that fits
both axes**:

```csharp
int zoom = Math.Min(availableWidth / width, availableHeight / height);
zoom = Math.Max(zoom, 1);
```

and §5's own cell table says what one emulated pixel costs: **2Z × 2Z** in low res, **Z × 2Z** in medium,
**Z × Z** in mono. So in the same window:

| mode | window (Z 1) | an emulated pixel | the desktop on screen |
|---|---|---|---|
| low res | 750 × 556 | 2 × 2 host px | 640 × 400 host px |
| mono | 672 × 416 | **1 × 1 host px** | 640 × 400 host px, half the area of the colour one |

His complaint is the *cell*, not the window: the SM124's 640 × 400 at one host pixel a pixel is a postage stamp
beside the same desktop in low res, and the largest-integer-that-fits rule has no reason to prefer bigger.

### 2.3 The fix, one rule: **a mono pixel costs 2Z × 2Z, like a low-res one**

- the mono zoom is computed against **half** the window (`Z' = min(availW / (672/2), availH / (416/2))`), so the
  SM124's picture is **1344 × 832** at the size class the colour picture occupies;
- `Z` stays an **integer** and the canvas keeps `imageSmoothingEnabled = false`: a mono pixel is square, so ×2 is
  the one scale that adds no lie;
- the pointer's scale reads the same table (`PointerScale`: mono is Z × Z), so a ×2 zoom also means two host
  pixels a count — one rule, read twice;
- the tube selector (#260) already re-asks the geometry after a change, so a switch to mono arrives at the right
  size without a page reload.

### 2.4 The rows that move, and the bar that must not

`check-geometry` (H3) asserts the table's numbers and the two invariants — the mono 672 × 416 at Z 1 and its
`SlackX`/`SlackY` are its rows, so this ticket **re-reads and re-stamps them deliberately**, with the ruling's
own sentence amended in `design/host-layer.md` §5.2 (the mono cell). The colour numbers do not move; the boot's
pair does not move.

### 2.5 The witness

The page's own numbers: mono at the new rule → canvas **1344 × 832**, `screen-geometry`'s `zoom` 2, and the
pointer moving the guest's arrow one GEM pixel per two host pixels. The owner's eyes for "the same size class as
the colour picture", which is the whole point.

---

## 3. `#274` — the drives' voice outlives the machine

### 3.1 His words

> *"the drive motor sample plays, but then never stops, whatever happens"*
> *"while the machine is powered off, the sound seems to still be coming to the page"*

### 3.2 What the tree does

`ui/drive-sound.js` keeps a spinning source per drive and stops it **only on the event**:

```js
case 'motor-on':  this.play('startup'); this.spin(event.drive, true); break;   // :83-86
case 'motor-off': this.spin(event.drive, false); break;                        // :88-89
```

The events are `DriveMotion` edges computed per connection from `FrameSurface.Drive0/1` — and a machine that is
powered off publishes **no frame at all** (`MachineHost.Tick` returns before any surface), so the last edge the
page ever saw is `motor-on`. Its 0.228 s loop runs for the life of the page. The two symptoms are one:
what he hears after `power off` is the drive's loop, not the machine's PCM (the worklet's ring starves within a
frame of the last message, and `status` already says `off`).

### 3.3 The fix, one rule: **the page's sound belongs to the machine's state, not to an event**

- `DriveSounds` grows a **`silence()`** — every spin stopped, the gain's drive side at 0 — and the page calls it
  on exactly the states that mean "no machine": `status.power !== 'on'` (the badge the #260 page already draws),
  a closed socket, and a machine that has published no frame for a second;
- **`motor-off` stops being the only way to be quiet**: it stays the polite stop (a click, a fade), and
  `silence()` is the guarantee;
- **the pump says nothing for a machine that is off** — that is already true (`Tick` returns false before
  staging), and this ticket's first job is to *prove* it in a row so the "audio while off" report can never be
  the machine's: a powered-off machine publishes no message with `pcmCount > 0`;
- a `motor-off` that arrives while powered off is not required for silence, and a `motor-on` that arrives while
  off is ignored (the state wins over the event).

### 3.4 The witness

- headless: `check-drive-sound` grows a row — a machine stopped mid-`motor-on` publishes **no frame with a
  block**, and the page's handler, driven by the same `{drive, kind, tracks}` events a recorded session carries,
  ends with every spin stopped;
- live: insert a disk, hear the spindle start, press `power off` — silence within a frame, and the `audio`/`state`
  cells say why.

---

## 4. How the three land

**One PR, three commits** — the three meet in `ui/main.js` and one look grades all of them, and the brief for
each is a section above, so nothing is swept:

1. `page(#272): the pointer is locked, and the page arms on the first move` — `ui/main.js` (+ `ui/style.css`'s
   capture notice);
2. `host(#273): a mono pixel costs 2Z × 2Z` — `ScreenGeometry.cs`, `design/host-layer.md` §5.2, `check-geometry`'s
   re-read rows;
3. `page(#274): the drives' voice belongs to the machine's state` — `ui/drive-sound.js`, `ui/main.js`,
   `check-drive-sound`'s new row.

The order is the owner's experience: **#272 first** (without a pointer he cannot test anything), then **#273**
(one geometry rule and its rows), then **#274** (the audio's stop condition).

## 5. The bar

`scripts/validate.sh` as always. What moves: `check-geometry`'s mono rows (#273, re-read and re-stamped
deliberately), `check-drive-sound` (+1 row, #274). What must not move: the boot's pair (`frames_to_desktop` 789,
`face_bar` 389, `face_desktop` 1307), `check-picture`, `check-frame-rgba`/`-rect`, and `check-view` (no
projection moves — `screen-geometry`'s **values** change for mono, its **shape** does not). G8 is this box's
reading; quote it with the load, and re-take it alone if it is over budget — that is how #269's was settled.
