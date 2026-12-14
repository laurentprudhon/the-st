# #315 — the canvas that goes stale: the record

**Session 2026-12-14**, host the laptop (12th Gen Intel i7-12700H × 20). Brief
`docs/handoffs/the-st-315-canvas-base.md`. Base `f3a3baf` (`origin/main`, the merge that landed #317); branch
`315-canvas-base`, worktree `/opt/data/the-st-wt/315-canvas-base`.

**In it:** #315's four asks (A1 the page's door, A2 the model row, A3 the browser run, A4 the cure). **Named,
not in this file:** #235 (M1, the owner's look) — the sitting the brief offers as the alternative, and the one
that can close #315's last bar.

## 1. What landed, in one table

| ask | what it is | where |
|---|---|---|
| **A1** | the page's one door: `window.theStCanvas()` answers the frame it last drew, an FNV-1a digest of the **offscreen** buffer, and the counts of messages painted and skipped | `ui/main.js` |
| **A2** | `check-frame-rect`'s page-model row: a scripted desktop carried through `FrameWireEncoder` into a page-side buffer, green when a message is dropped **before** `Begin`, red when one is skipped **after** `Commit` — and a resync row | `tools/validation-harness/CheckFrameWire.cs` |
| **A3** | the browser run at the owner's rate, with two instruments: the page's digest and an independent page-side model built from the messages themselves (injected, not the page's own arithmetic) | this record, §3 |
| **A4** | a skipped message asks for a full raster: the page says `hello` again on the same socket, the seam resyncs **that connection's** encoder, the next message is one rect over the raster | `ui/main.js`, `Seam/SeamSession.cs`, `TheST.Host/Program.cs`, `design/host-layer.md` §3 |

**One line of the design's contract is new, and it is the whole of the fix:** a `hello` on a live socket is the
page saying *"treat me as new"*. Before this ticket a hello changed the audio rate and the drawing area and
nothing else, so a page that could not paint a message had no way back — the encoder's sent copy already
contained pixels the page had not received, and every later rectangle was a patch on a base the page never had.
That is the defect class the ticket was opened on; the reload in the owner's report was the only recovery
because a new connection builds a new encoder.

## 2. The instruments, and how they were proved

**A1.** `main.js` is a module and nothing in it was reachable, which is why the first sitting could not read the
canvas at all. The hook answers, in one call: `{frame, drawn, skipped, asked, columns, rows, bytes, digest}`.
The digest is over the **offscreen** buffer, never the visible canvas — `putImageData` writes device pixels 1:1
while the canvas is a crop at an integer zoom, so the same machine frame is two different pictures there (the
brief's trap 3). Witness, in the browser: the same numbers on two reads of one frame (a static desktop, twice at
one-second intervals: `a2adec95` both times), and the digest changing only when a rectangle lands — a pointer
move of two steps changed it once, `a2adec95 → 8c346efd`, and the census moved by exactly the arrow's pixels
(`#ffffff` 298 128 → 298 020, `#000000` 8 064 → 8 036).

**A2.** Every row H2 had graded the diff arithmetic on buffers it already held; none could see a *base*, because
none had a consumer that could fall behind. The new row carries a page-side model through a seven-frame scripted
desktop (a field, a menu bar, two icons, a pointer that walks) and asserts it equals its source after **every**
message:

- a message dropped **before** `Begin` (the mailbox's refusal): 6 messages carry 7 frames, 0 frames disagreed —
  bytes, never pixels;
- a message skipped **after** `Commit` (the page's fault): 3 of 3 frames after the skip disagree, the last one
  included, and the skipped frame's own pixels are still the frame before it (`008800` where the source says
  `FFFFFF`) — the stale base, modelled;
- a full raster repairs it, and a `Resync()` makes the next `Begin` the whole raster.

**The red proof, taken first**: with the row's `Commit` call deleted, the row went red — *"a skipped message
leaves the page behind on every later frame: **0 of 3** frame(s) after the skip disagree"* — because without a
commit every message is a full raster and a skip is repaired for free. The row is not vacuous and it is tied to
the commit's semantics, exactly as the brief's A2 asked.

**A3.** Two instruments, and the second one matters: the page's own digest can only say the page agrees with
*itself*, so the browser was also given an **independent model** — a second `WebSocket.prototype.addEventListener`
wrapper, injected before the page's script runs, that parses every binary message and applies its rectangles to
its own buffer (`window.__modelDigest`). Page and model agreed on every read of every run (the page's paint is
its message stream, no more and no less).

## 3. The browser run — what it found, and what it did not

Shell: `TheST.Host` built **Debug** (`20.032 ms` a frame, ~19 pictures/s on this box), EmuTOS 1.4 UK, the owner's
store copied to a probe spool (`79c2d1d15e908ed2.stx`, Rick Dangerous), the page at 750 × 556, Z 1,
`permessage-deflate`.

**The owner's burst did not reproduce.** With the desktop settled, the disk mounted and the machine idle: arm
(`body.className = capturing`), five `pointermove`s of −500,−500 over the canvas and one of +125,+135 through the
page's own handler — the `post` messages carry exactly `{kind:'pointer', dx:-500, dy:-500}` ×5 and
`{dx:125, dy:135}` — and then three readings of the same instant:

| reading | digest |
|---|---|
| the page, after the burst | `8c346efd` |
| a reload of the page (the machine's own committed raster, one message) | `8c346efd` |
| a second reload | `8c346efd` |

The machine was `cpu stopped` (the guest's own STOP with the desktop idle) and its picture was static, so the
three digests are the same instant. **The page was the machine's picture.** `skipped 0`, `drawn` advancing one
per frame number, and a 396-message trace with **no frame-number gap** in a later window (frames 2 623…3 018, one
message each) say the same thing from the other side: at this rate nothing is dropped and nothing is skipped.

**One correction to the brief's reading, and it is worth keeping.** The census the ticket was opened on —
`#ffffff 294 896 · #00ff00 120 536 · #000000 1 568` — is **not** a fault signature. On this tree, with no burst
and no pointer motion at all, the desktop reads exactly those three counts at frame 1 019 (and again right after
a mount): it is the GEM desktop *before the AES has drawn its menu bar and the three icons*, which it finishes
some hundreds of frames later (`#ffffff 298 128 · #00ff00 110 808 · #000000 8 064`, the finished face). So the
owner's "after" number and the owner's "before" number are two moments of the machine's own desktop draw, and
the census alone cannot say whether a canvas is stale. The instrument that can is the digest at one instant —
A1's hook against a reload — and that is what the ticket leaves behind.

**What the run did see: one real skip.** In one session `skipped` reached 1 during the boot (the note cell was
overwritten before it could be read — the next evidence is the recovery): the next full-raster message,
954 240 B at frame 863, is the resync that healed it. The class is real on this page; it is not frequent, and it
is not the burst's.

**The cure, forced and measured.** With the machine static (`cpu stop`, desktop settled, digest `a2adec95`), the
page's `ImageData` constructor was patched to throw once — the fault shape of the brief's P1, the PCM handed to
the worklet and the pixels refused:

- `skipped` 0 → 1, one `hello` added to the socket's stream, `ImageData` threw once;
- one more 954 240-byte message arrived (a full raster, `fulls` 1 → 2);
- the page's digest after it: `4f61ca95` — the machine's picture with the arrow at its new place;
- **and two reloads of the same static machine also answered `4f61ca95`**. The page was exact, without a reload,
  one message after the fault.

Without A4 the same fault leaves the buffer at `a2adec95` for ever: the row in §2 is that statement, and the
owner's reload is what it costs.

## 4. The bar

- `check-frame-rect` **PASS** (the diff, the encoder, the page's model, the resync); `check-frame-rgba` **PASS**;
  `check-seam` **PASS** (with *"a hello asks for a resync once"* and *"a second hello on the same socket asks
  again"*); `check-view`, `check-spool`, `check-drive-sound` unchanged and green.
- `boot --frames 1400` — **the folds are the parent's, unmoved**: `digest 6619156c…`, `stream c1df1cda…`, desktop
  executed 864, `pops_per_frame` 38 152.6, `batches` 28 449 191. This ticket touched no machine path (it cannot:
  the encoder, the seam's session and the page's paint are all above the mailbox).
- **G8 is the box's reading, not this change's.** The gate's own run read `frame_mean_ms` **7.99** (budget 7.00)
  at 38 152.6 pops a frame, and the brief's parent reads the same 38 152.6 — so the workload did not move and
  the budget did. Interleaved parent/branch runs in one sitting, each with its `loadavg`, say the same:

  | run | branch | `loadavg` | parent (`f3a3baf`, same tree minus this branch) | `loadavg` |
  |---|---|---|---|---|
  | 1 | 8.08 ms (desktop 7.32) | 2.28 1.27 1.19 | 7.99 ms (desktop 7.56) | 2.24 1.29 1.20 |
  | 2 | 8.07 ms (desktop 7.50) | 2.05 1.28 1.20 | 8.08 ms (desktop 7.36) | 1.82 1.27 1.19 |

  Every run: `frames_to_desktop` 864, `pops_per_frame` 38 152.6. The parent alone reads the budget's red too,
  so this is the box (load ~2 on 20 cores, a browser and a shell shut down but the daemon still with it), and
  the verdict stays the owner's.

- `probe-frame` — `page ≠ machine on 0` over 840 frames, unchanged.
- The page: the burst leaves the canvas identical to the machine's own frame at the same frame number (§3), and
  the colours are the desktop's own three. **That witness is A1's and A3's; the owner's own look is #235's**,
  which is the sitting this brief offered as the alternative and the one that closes the last bar.

## 5. Traps this sitting added to the skill

1. **The census is not a witness; the digest at one instant is.** Three fixed counts are two moments of the
   AES's own desktop draw, hundreds of frames apart. A page that is *correct* shows the green field while the
   guest is still drawing, and a page that is *stale* shows it for ever — the numbers cannot tell them apart.
2. **A reload is a same-instant measurement only on a static machine.** `status.cpu` reading `stopped` (the
   guest's own STOP, the desktop idle) is what makes three digests comparable; with `cpu running` the machine
   may have finished a draw between two of them and the comparison proves nothing.
3. **A page-side model is the instrument that separates "the page painted what it got" from "the page got the
   picture"**: wrap `WebSocket.prototype.addEventListener` before the page's script runs and apply the
   rectangles yourself. Equality with the page's own digest is expected — and it is what rules the *paint* out
   while leaving the *delivery* and the *machine* in play.
4. **A forced fault is the only way to grade a repair.** `new ImageData` patched to throw once is one line in the
   page, and it reproduces the exact state (PCM handed over, pixels refused) that no natural run reproduces on
   demand. Read the recovery as a *second* full-raster message plus the digest returning to the machine's.

## 6. What the next sitting inherits

- **#315 stays open on one bar only**: the owner's own look at his burst (`#235`'s sitting). A1's hook is what
  makes that look decidable from outside — `window.theStCanvas()` before a reload, and again after it.
- **#319** was filed during this sitting (the owner's ask): each drive's live readout — track, sector under the
  head, and what the drive is doing — beneath the drive's own cell. Half of it is already on the wire
  (`drive-views` carries `track`, `rpm`, `activity`; `sectorUnderHead` is computed and not yet serialised), and
  the design question is the cadence (a 500 ms poll cannot see a sector read).
