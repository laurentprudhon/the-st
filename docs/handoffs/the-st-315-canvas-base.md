# #315 — the canvas that goes stale: the page's own half of the picture

**Session** 2026-12-14 (the brief for the sitting after #305/#306). Reference host the laptop (12th Gen Intel
i7-12700H × 20). Every number below was taken on the `305-306-drive-motor` tree at `925665e`; `main` after
#317's merge is the tree this file lands on, and `git log --oneline -1` after the fetch is the authority, not
this line.

**In it:** #315 (the page and the machine disagreeing after a burst of pointer motion). **Named, not in this
file:** nothing — the two neighbours it must not absorb are closed by the tree it starts from (#305/#306's
motor rule, #303's read path).

## 1. The next ticket, and the alternative

**#315**, and it is now a *browser* ticket: the machine's half and the wire's half are measured and **both
pass**, so what remains is the page's own paint and the rate the owner saw it at. The alternative — if the owner
would rather have a feature than a search — is `#235` (V1: M1, his own look), which is the same page and the same
kind of sitting (a browser, a checklist, findings filed as tickets).

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 315-canvas-base /opt/data/the-st-wt/315-canvas-base origin/main
cd /opt/data/the-st-wt/315-canvas-base
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/                    # no ROM in a fresh worktree, and every boot needs one
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-315
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug          # Build succeeded
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-frame-rect | tail -1    # frame-rect PASS — the rect arithmetic, a failed send carried again
dotnet $H check-frame-rgba | tail -1    # frame-rgba PASS — the format is 'rgba8'
dotnet $H check-drive-sound | tail -1   # drive-sound PASS (16 rows) — the page's sounds, the boot included
dotnet $H boot --frames 1400            # 6619156c… / c1df1cda…, desktop 864, pops 38 152.6

# the recorder this ticket already owns (#315's instrument, landed in #316)
dotnet $H probe-frame roms/emutos-1.4/etos256uk.img 800 40
#   f 790 … page = machine · f 802 … page = machine · frames through the wire: 840, page ≠ machine on 0
#   the machine's own frame at 802 still holds its menu-bar text (black 678 words, 640 at 790)
```

To reproduce the owner's observation you need the **page**, which needs the shell:

```bash
dotnet build src/TheST.Host -c Debug
dotnet src/TheST.Host/bin/Debug/net11.0/TheST.Host.dll --port 8099 --image roms/emutos-1.4/etos256uk.img --store /opt/data/the-st/store
#   the shell prints its token and its addresses; open the page with the token
```

## 2. The defect, as measured, and what is ruled out

The owner's reading (2026-12-13, a Debug build, ~10 fps, `frame 88.2 ms / 20.0 ms`, `running · 143 dropped`): a
burst of five moves of −500,−500 and one of +125,+135 through the page's own handler left the canvas a **green
field** — `#ffffff 294 896 · #00ff00 120 536 · #000000 1 568` against `298 128 · 110 808 · 8 064` before it —
with the menu bar and the three icons gone and a fragment of `DISK A` left. A page **reload** (a full frame)
was coherent again.

`probe-frame` (landed with #305/#306's sitting) runs the same burst through the machine and the wire without a
browser:

| reading | value |
|---|---|
| frames through the wire | 840 |
| the page's model (rects applied in message order) ≠ the machine's committed picture | **0 of 840** |
| the machine's own frame at 790 / 802 (menu-bar black) | 640 / 678 words — the text is still there |
| the machine's colours at 802 | `#FFFFFF 177 402 · #00FF00 60 480 · #000000 678` (840 × 284 raster) |

**So two halves are ruled out, and the ruling is worth keeping:**

1. **The wire is honest.** `FrameWireEncoder.Commit` runs after the send and only after it, `ScreenDiff.Rects`
   diffs against what was *committed*, and a mailbox drop is invisible to the diff by design (the next message
   carries a larger rect). A page that draws every message it receives cannot be behind the server.
2. **The machine's picture survives the burst at 50 fps.** The menu-bar text is still in the frame.

**What is left, in the order to test it:**

- **P1 — the page skips a message and the encoder does not know.** `ui/main.js`'s `drawFrame` paints rect by
  rect and gives up on a *later* rect (`bad frame: a rect overruns the payload`), and `feedAudio` runs **before**
  the pixels (`new Int16Array(buffer, at, samples * 2)` throws on a short message). Either leaves the page's
  buffer behind a frame the server committed, and from then on every diff is a patch on a stale base — coherent
  again only after a reload, because a new connection's first message is a full raster. `note()` logs the one
  case; an exception logs itself to the console. **Look for the console line first** — it is one click away and
  it would name the cause.
- **P2 — `present()` and the geometry.** `present()` returns early when `geometry` is null, and the visible
  canvas is a `drawImage` of a crop at an integer zoom; a `hello`/`askGeometry` round trip that lands between a
  frame and a resize is the only way the canvas can differ from the buffer it was drawn from.
- **P3 — the machine's paint at 10 fps.** `probe-frame` runs as fast as the machine will go; the owner's run was
  a Debug build at 143 dropped frames. A transient bad paint that a later frame corrects would look like this
  too, and the row that separates them is the recorder's `page = machine` column at a *rate-limited* pump.

## 3. The asks

**A1 — the page's half of the recorder (`ui/main.js`, no seam change needed).** Expose one debug hook on
`window` that answers, for the last frame drawn, its frame number and a digest of the offscreen buffer
(`source.getImageData(0, 0, offscreen.width, offscreen.height)` → a 32-bit FNV or a short murmur; a full hash is
not needed to compare two buffers). `main.js` is a module, so nothing in it is reachable today — that is why the
owner's observation could not be pinned from the outside. **Witness:** the same numbers twice for one frame
number, and a digest that changes only when a rectangle lands.
*Cost:* nothing in the machine; the hook is inert unless called.

**A2 — the comparison row, in the harness, not in the page.** `check-frame-rect`'s file is the right home: a
row that takes a scripted series of surfaces, encodes them through `FrameWireEncoder`, applies the messages to a
page model, and asserts the model equals the source at every step **including the steps where the consumer
"drops"** — a page that never sees a message is not modelled by dropping it *before* `Begin` (that is the
mailbox, and it is invisible), but by dropping it *after* `Commit`, which no correct encoder can produce.
**Witness:** a row that stays green when a message is dropped before `Begin` and goes red if one is skipped
after it — prove it red first by deleting the `Commit` call in the tree and quoting the failure.

**A3 — the browser run at the owner's rate.** With A1 in place: start the shell, open the page, let the desktop
arrive, take the hook's digest, post the burst through the page's own pointer path (five moves of −500,−500 and
one of +125,+135 — `ui/main.js`'s `post` with `kind: 'pointer'`), take the digest again, then reload and take it
a third time. **The two post-reload digests are the witness**: the machine's frame is the same at both instants,
so a canvas that disagrees before the reload is the page's. Run it at ~10 fps (`frame 88 ms`) to match the
observation — that is the state where the mailbox drops, which is the state the owner was in.

**A4 — the fix, once A3 names the half.** Two shapes, and the ticket's own scope names both: a `try/catch` around
`drawFrame`'s paint that drops the whole message and asks for a resync (a `hello`, which a new connection makes a
full frame) instead of leaving the buffer stale; or the seam gaining a `resend` verb so the page can ask for a
full raster without reconnecting. The first is the page's own; the second is a protocol change and belongs to the
owner's taste. **Do not "fix" the encoder**: it is honest, and H2's rows would go red for the wrong reason.

## 4. The bar to reproduce, and the bar to leave

- `check-frame-rect`, `check-frame-rgba`, `check-drive-sound`, `check-view`, `check-spool` — green before and
  after; this ticket's path never boots the machine twice in one row.
- `boot --frames 1400` — `6619156c… / c1df1cda…`, desktop executed 864, `pops_per_frame` 38 152.6. **A change
  here means the fix reached into the machine**: the page's paint cannot move a fold.
- `probe-frame` — `page ≠ machine on 0` over 840 frames, before and after.
- The page: the owner's burst leaves the canvas identical to the machine's own frame at the same frame number,
  **and** the colours are back to his `#ffffff` / `#00ff00` / `#000000` proportions. That is M1-shaped and only
  he can close it.

## 5. Traps

1. **The page is a module.** `import { DriveSounds } from './drive-sound.js'` — nothing in `main.js` is a global,
   which is why the first sitting could not read the canvas from outside. A1's hook is the door.
2. **A mailbox drop is not a missed message.** The diff is against what was *committed*; dropping before
   `Begin` costs a larger rect, never a stale base. A2's row must drop on the right side of `Commit` to mean
   anything.
3. **`putImageData` ignores the transform, `drawImage` does not.** The rects are device pixels into the
   offscreen; the visible canvas is a crop at an integer zoom. Comparing the *canvas* to the raster requires the
   same crop — compare the offscreen.
4. **A picture read beside a `dotnet build` is torn.** One `probe-frame` run printed an all-white raster because
   the harness was rebuilt under it; the same instant on a settled tree reads three colours.
5. **The pointer is relative and clamped** (`#309`): a synthetic walk of large negative moves pins the cursor at
   the origin and is the harness's own way to name a position — the six moves of the burst are one such walk,
   not six gestures the AES would see from a hand.
6. **`boot` exits 2 when no desktop is reached** — 2 is "no desktop".

## 6. Reading list

- **#315** and its comment of 2026-12-13 (the measurement above, and the two candidates), **#316**'s and
  **#317**'s records for the instruments this file starts from.
- `ui/main.js` — `drawFrame` (479), `present` (533), `feedAudio`, the pointer handlers (1402+), `hello`/`askGeometry`.
- `src/TheST.Emulator/Host/FrameWire.cs` — `ScreenDiff.Rects`, `FrameWireEncoder.Begin`/`Commit`, `FrameMessage`.
- `src/TheST.Host/Program.cs` — `PumpAsync` (511), the mailbox take, the send, `Client.SendFrameAsync`.
- `src/TheST.Emulator/Host/FrameMailbox.cs` — `Stage`/`Publish`/`TryTake` and the `Replaced` counter.
- `tools/validation-harness/ProbeFrame.cs` (this ticket's recorder), `CheckFrameWire.cs` (H1/H2).
- `design/host-layer.md` §3 (the wire, the diff's contract), §3.1 (why the picture rides one message).
