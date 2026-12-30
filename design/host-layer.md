# The host layer — a page, a server, and the projections between them

**Status**: ruled in [#12](https://github.com/laurentprudhon/the-st/issues/12) (session of 2026-12-10), V1 scope.
[ADR 0020](../docs/adr/0020-the-emulator-is-a-server-and-the-page-is-its-client.md) carries the invariants this
document applies. The machine is untouched: everything here is host-side.

**One sentence.** The emulator is a program that runs the machine and serves a web page; the page shows what it
is given and sends back what a human did; **nothing crosses from the machine to the page**.

## 1. Three platforms, four projects, one page

| platform | machine | shell | page |
|---|---|---|---|
| Windows / Linux | `TheST.Machine` + `TheST.Emulator` | `TheST.Host` (net11.0): the CLI, the port, the WebSocket, the machine's lifecycle | `ui/` |
| Web (later effort) | same two projects, published for `browser-wasm` | `TheST.Web`: the `[JSExport]` shim | `ui/`, byte for byte |

- `TheST.Emulator` owns every platform-agnostic host concern: the machine host and its run loop, the
  projections, the input translation, the resampler, the media store, the JSON shapes and the command set.
- **`TheST.Host` is not a place for emulation.** It owns only what its platform makes possible: a socket, a
  port, a process's lifetime, the page's files. (ADR 0016 §2's rule — *a line of code belongs to the lowest
  layer that can own it* — applied to the third project's new job.)
- `TheST.Web` exists only because the SDK differs (`Microsoft.NET.Sdk.WebAssembly` for the browser, not the Web
  SDK), and it is thin **because the interface is the Emulator's**: a handful of exported functions that call
  the same C# the server calls.
- `ui/` is a directory of static files, not a project: plain HTML, CSS and JavaScript, no build step, no
  framework, no dependency. Both shells publish it.
- **The page carries its own version** (#420): at start-up the shell hashes every file under `ui/`
  (SHA-256, twelve hex digits) and serves `index.html` `no-cache` with that version in
  `<meta name="the-st-ui">` and in its `style.css?v=` / `main.js?v=` links; the page passes the same `?v=` to
  its worklet, its `drive-sound.js` import and the four drive WAVs. A versioned file answers
  `Cache-Control: public, max-age=31536000, immutable` — its URL changes with its bytes — and anything
  unversioned answers `no-cache`. The browser therefore cannot reuse yesterday's script after a rebuild: a
  plain reload revalidates the HTML and sees the new hash.
- **The server listens on `0.0.0.0:8080`** (the owner's ruling of 2026-12-10), so the page is reachable from any
  host that can route to port 8080 — not only from the machine it runs on. **That is a real exposure and it is
  recorded as one**: the command set can power the machine, insert a disk image (bytes the Emulator will spool
  and the machine will execute) and write back into the store, so an unauthenticated listener on `0.0.0.0` is a
  filesystem-writing service offered to the network. The design therefore carries a **start-up token**: the
  server prints a URL carrying a random token, and a client without it is refused before it reaches any verb.
  It is one line in the CLI's output and ten in the server; it is the difference between "my LAN" and "whoever
  is on this network". (Alternatives and their costs: none/trusted LAN; the token; an address allow-list; the
  token plus a `Host` check against DNS rebinding.)

## 2. The seam

The page owns a small interface; each shell implements it. V1's members:

| member | direction | what it is |
|---|---|---|
| `frame` | server → page, **pushed** | the newest committed frame: a rect list and the pixels those rects carry |
| `post` | page → server | keyboard, pointer and joystick events, each with the instant the page sent it |
| `projection(kind)` | page → server, **pulled** | one pure function of one machine instant, answered as JSON |
| `upload` | page → server | one 48 KiB chunk of a disk image's bytes, base64, on its way into the store (#234) |
| `command(name, …)` | page → server | `power`, `pause`, `resume`, `reset`, `step-instruction`, `run-ticks`, `monitor`, `boot-image`, `port0`, `port1`, `volume`, `disk-insert`, `disk-eject` |

**The projection contract, which is what makes V2 additive:** every panel the page draws is a projection — a pure
function of one machine instant, its own JSON shape, its own headless check. The frame is the only projection
that is *pushed* (the machine commits it 49.92 times a second); the rest are *pulled*, at whatever rate a human
looks. A new panel is a new projection plus its check, and **no transport changes**. The precedent is already on
`main` three times over: `DriveViewProjection` (`check-view`), `ControllersViewProjection`
(`check-input-view`), `FrameSnapshotProjection`.

V1's projections: `screen-geometry`, `drive-views` (one per drive), `status`, `keyboard-table`,
`machine-identity`, `store` (#234).

## 2.1 The projections' shapes, as they landed (#231)

One JSON object per kind, answered by `projection(kind)` and refused by name when the kind is not one this
seam answers. The kinds are the Emulator's (`Seam/Projections.cs`), the shape is each kind's own, and a new
panel adds a kind without touching the transport (ADR 0020 §3's falsifier).

| kind | members |
|---|---|
| `screen-geometry` | `raster`, `framePeriodMs` (the raster's own period — 20.032 colour, 14.028 mono, #279), **`mode`**, `monitor`, `rowRepeat`, `sourceColumns`, `sourceRows`, `source{x, y, width, height}`, `window{x, y, width, height}`, `border{x, y}`, `zoom`, `device{width, height}`, `available{width, height, slackX, slackY}` — §5's window twice: the crop in the raster's coordinates and the same window in doubled ones |
| `machine-identity` | `emulator`, `model`, `image`, `monitor`, `format`, `framePeriodMs` |
| `status` | `power`, `paused`, `monitor`, `raster`, **`mode`**, `framePeriodMs`, `frameMs` (the backend's own measurement), `machineTime`, `frames`, `instructions`, **`cpu`** (`running`/`stopped`/`stuck`, #254 — the part's own answer, never the picture's), `published`, `dropped`, `pictureFrame`, `format`, `version` |
| `drive-views` | `drives[]` of `index`, `present`, `writeProtected`, `motorOn`, `track`, **`sector`** (under the head, 0 when no map / machine off — #319), `side`, `rpm`, `activity` (the instant, `idle`/`seek`/`read`/`write`/`format`; `off` with no machine), **`latchedActivity`** (#319: the last action held until the next action or one revolution, `idle` once the motor is off; `off` with no machine), `sectors`, `blank`, `mediaVersion` — V1's two selectors; the face, the strip and the badges are the V2 panel's and come from the same projection (#234) |
| `keyboard-table` | `format` (`the-st/keyboard-table/3`, #232, #264), `layout` (the image's own table, never null in an answer that carries rows), `positions`, `pairs`, `singles`, `alternatives`, `rows[]` of `position`, `block`, `plain`, `shift` — **one row per position the image's table names**, its unshifted character and, where the shifted column prints a different one, that character as the same key's alternative (§6, and `design/input-path.md` §6's keyboard paragraph) — and `grid`, the keyboard's **places** (#264, `the-st/keyboard-rows/1` below): `rows[]` of `name` and `slots[]` of `position`, `name` (only where the key's cap is a word), `left`, `width` and `class` (`legend`, `keypad`, `chrome`, `modifier`), `null` in a shell with no grid file. **The rows are the matrix's order and the grid is the keyboard's**: the page draws one grid and hangs the image's characters on it |
| `images` | `current` (the id the next `power on` boots), `images[]` of `id`, `os`, `version`, `language`, `available`, `reason` — the four start-up images (#295): EmuTOS 1.4 and TOS 1.62, each in UK and FR. An entry the shell could not vouch for is **listed** with its sentence (`available: false`), never dropped: a missing option reads as a missing feature. The TOS 1.62 entries are the store's uploaded images verified against the accept-list (and `--tos-dir`'s), re-read at every ask — an upload lands here without a restart (#334) |
| `store` | `format` (`the-st/store/1`, #234), `maxBytes` (the outermost ceiling — the largest of `byFormat`'s five disk containers), `byFormat{}` (`st` 1 548 288, the geometry table's largest row; `stx` 3 147 664; `msa` 1 603 594; `dim` 1 603 616; `stt` 3 776 790 — **each format's own largest legal file**, #267; `tos` 262 145 — a TOS 1.62 image, #334), `chunkBytes` (48 KiB), `entries[]` of `id` (the content hash's first sixteen hex digits), `name` (the display name), `bytes`, `format`, `handle` (`<id>.<ext>`, what a verb takes), `insertedIn` (null, 0 or 1) and — for a file the loader cannot read — `error` carrying the loader's sentence. **No row carries a path**, and a TOS 1.62 image in the store is **not a row** here: it is the `images` projection's (#334) |

The answer is `{"id", "kind", "value"}`, the value is the object above, and a refusal is `{"id", "kind",
"error"}` with no value. The text messages are `hello`, `welcome`, `post`, `post-ack`, `projection`,
`projection-answer`, `command`, `command-answer` and `error`; `command` carries `name` and an optional
`arg` string.

`post` carries `events[]` of `kind` and `at` plus the kind's own payload (#232): `key-down`/`key-up`
carry `character`, `block` (0 main, 1 keypad) and `held` (bit 0 Shift, 1 Ctrl, 2 Alt); `pointer` carries
`dx`, `dy` **in host pixels** and `button` (bit 0 right, bit 1 left); `stick` carries `levels` (bits 0–3
up, down, left, right; bit 7 the trigger); `blur` carries nothing. `post-ack` answers `accepted`, `acted`
and `ignored`: the events the seam understood, those that reached the machine, and those it could not act
on (a key with no image table loaded, a pointer with no mouse in port 0, a pad whose socket the chip
cannot report). `at` is the page's own number, kept for the log — no machine event is stamped with it
(`design/input-path.md` §7).

`upload` carries `id`, `name`, `offset`, `total` and `data` (48 KiB of base64, #234); `upload-ack`
answers `received`, `complete`, and — on the last chunk — `entry{hash, bytes, format, name}`. A refusal
is an ack with an `error` sentence, never a dropped message (§9).

**`the-st/keyboard-rows/1` carries no character at all** (#264), and that is its point: `grid` says where
the machine's 95 keys sit — six rows, each slot a matrix position with its width in key units and its
offset from the keyboard's left edge — and `keyboard-table`'s `rows` say what the loaded image prints at
those positions. Two facts, two sources, and neither can supply the other: the matrix's own order is not
the keyboard's (the keypad's run is column-major, and the ten function keys, `Help`, `Undo` and the five
modifiers print nothing), and the physical grid is one for every language — AZERTY, QWERTZ and the Nordic
images move legends, not slots. `research/keyboard-rows.json` is the grid and
`scripts/check-keyboard-rows.py` grades it against a reference image (every printing position exactly
once, no slot orphaned, the eighteen keypad keys where the matrix puts them); the shell loads it from
`--keyboard-rows` and answers `grid: null` when it has none, where the page says so instead of drawing a
second keyboard's shape.

## 3. What crosses — the frame

- **The pixels are RGBA8.** The Emulator expands the machine's committed 0RGB words by ×17 a channel (0…15 →
  0…255, exact) and fixes alpha at 255. The layout is a named constant with a check, so the page asserts a
  format rather than discovering one.
- **The picture crosses whole.** The committed raster is 840 × 284 (colour) or 736 × 501 (mono) — 954 240 B and
  1 474 944 B as RGBA8. The crop and the line doubling of §5 are *drawing* rules and stay in the page, so the
  projection on the wire is exactly what the machine committed.
- **Rectangles, against the last frame *sent*.** The backend keeps the frame it last transmitted, diffs the new
  one against it and ships `{frame, firstTick, raster, rects[{x, y, w, h}], payload}`. Because the diff is
  against what was *sent*, the one-slot mailbox's dropped frames cost nothing: the next message simply carries a
  larger rectangle. A full-screen change is one rect covering the raster.
- **A page that cannot paint a message asks for the whole raster** (#315). The diff is against what was
  *sent*, so a message a consumer could not paint leaves the page one frame behind and every later message a
  patch on a base it never had — the page cannot repair that by itself, and no counter on the server can see
  it. The page's way back is the one verb it already has: **`hello` on the same socket is the page saying
  "treat me as new"**, and the seam resyncs that connection's encoder, so the next message is one rect over the
  raster. The request is one-shot (a second is held back while one is outstanding), so a systematic fault
  costs one full message, never a loop of them. `check-frame-rect`'s page-model row asserts that a skipped
  message stays skipped, `check-seam` grades the flag, and the page's own `theStCanvas()` hook — the frame it
  last drew, a digest of the offscreen buffer, the counts of messages painted and skipped — is what compares it
  against the machine at the same instant.
- **The transport compresses; nothing else does.** RFC 7692 `permessage-deflate` with context takeover is
  negotiated (browser support since Chrome 32 / Firefox 37 / Safari 9 / Edge 12; .NET's
  `WebSocketDeflateOptions`, `ClientContextTakeover` and `ServerContextTakeover` default true, window bits 15).
  The page therefore holds **no decoder and no mode byte** — the browser decompresses every message.
- **Why rectangles, given the extension.** The negotiated window is 2¹⁵ = 32 768 B: **3.4% of one 954 240 B
  frame, the bottom 9.75 rows.** Frame-scale similarity is out of its reach, which is also why a still screen
  still measured 9 378 B under a per-message XOR. Measured on this host: a TOS-like desktop deflates 954 240 B
  to 16 867 B in 0.26 ms; a 16-colour noise screen to 419 106 B in 3.07 ms (deflate codes runs, not distant
  references). Rectangles are what keep the page's main thread from decompressing and blitting 954 KB fifty
  times a second when only a cursor moved.
- **Sound rides with its picture.** `BlockResampler`'s output for frame N is sent with frame N (one frame of
  presentation latency, ADR 0018 §1).

## 3.1 The frame message, as it landed (#231, and version 2 with #233)

One binary message a frame, little-endian, **version 2**, a fixed header and then the rectangles, one payload
and the PCM:

| bytes | field |
|---|---|
| 0–3 | `"TSTF"` — the magic; a page that does not see it refuses the message |
| 4–5 | version (2) |
| 6 | raster (0 colour, 1 mono) |
| 7 | flags (0; reserved) |
| 8–9, 10–11 | columns, rows of the raster |
| 12–15 | the picture's frame number |
| 16–23 | the picture's first machine tick (i64) |
| 24–31 | the frame time the backend measured (f64, ms) |
| 32–33 | rectangle count |
| 34–37 | payload length |
| 38–41 | `pcmCount` — output samples, a stereo pair each (#233) |
| 42… | the rectangles: `x`, `y`, `w`, `h`, four u16 each, in row order |
| … | the payload: each rectangle's pixels, `w × h × 4` bytes, row-major, **no padding** — so one rectangle is one `ImageData` |
| … | the PCM: `2 × pcmCount` 16-bit words, little-endian stereo, at the message's end |

The payload carries only the rectangles' pixels, not the raster: a still screen sends no rectangle, and a
re-synchronised client is asked for one rect covering the raster. A rectangle is a run of rows that changed in
the same columns (§3), which is what keeps a cursor move from costing a 954 240-byte message.

**Version 2 is version 1 plus one field, and one state that is new.** `pcmCount = 0` is real — a paused machine,
a frame whose block does not name the same frame — and a page refuses any version but its own, so the field's
absence can never be guessed at. A still screen with a running machine is a message with **no rectangle and a
full PCM**: the picture's half costs the 42-byte header, and the sound does not stop because the desktop is
idle. The message is absent only when both halves are (§7).

`format` is the pixels' format and its name is `rgba8`: R, G, B, A per pixel, a 4-bit channel ×17 (exact),
alpha 255 (§3).

## 4. The run loop

- **One frame per timer tick, at the machine's own period**: `Clocks.Frame` = 641 024 ticks = **20.032 ms
  (49.9201 Hz)** colour, `Video.MonoFrameTicks` = 448 896 = **14.028 ms (71.286 Hz)** mono. There is no
  50.000 Hz to hold: a host ticking at exactly 50 Hz fabricates one frame every 12.5 s. The machine's period is
  the pace; the page's refresh is the *presentation*, and on a 60 Hz display 0.832 frames a tick is one picture
  shown twice in six.
- **The tick's deadline is absolute in the host's own clock, never "a period after the last tick's work"**
  (#416): a `PeriodicTimer` scheduled the next period when the loop asked again, so the 2–7 ms tick was added
  to every period — measured 49.594 frames a second against the colour raster's 49.92 and 47 627 samples a
  second against the device's 48 000, a stream the page's ring could never keep. The deadline is the grid
  (start + n periods); a tick that lands late makes the next wait short, a tick more than a frame late
  re-anchors rather than firing a burst, and the last millimetre of the wait is spun because `Task.Delay`'s
  granularity is a millisecond.
- **The hand-off is a one-slot mailbox, latest wins.** A slow socket drops pictures and never stalls the machine.
  Since #233 the block travels *in* that slot with its picture: one take is one frame's pixels and one frame's
  PCM, so a pump can never resample the same block twice (a doubled tone) or a block from another frame (a
  20 ms slip). A snapshot whose two halves do not name the same frame publishes no PCM.
- **Pause** stops the timer; the page keeps the last committed picture and the projections answer for the
  current instant. **Step** runs one instruction; **run-ticks** runs a span. A 68000 view's cycle stepping (V2)
  is the same verb with a smaller span.
- **Reset is the machine's own input** — the board's `/RESET` net, which `#239` gave its second driver: the
  reset network (`ResetNetwork`, id 9) pulls the line for 496 of the machine's own ticks and releases it, the
  CPU re-enters its reset sequence at the first boundary after the release, and the RAM is kept — a **warm**
  reset, the one TOS's own checks can tell from a cold start. **Power on, power off and restart are
  lifecycle**: create the machine, load the boot image per ADR 0010, destroy it. The verb's answer says which
  it did (`{"reset":"warm"}`), and it is refused while the loop is paused, because the hold would run the
  machine past an instant the pause was meant to freeze. The two rows that carry the claim are
  `design/crossings.md` §3's `RESET` row and the register's **M3** (`design/emulator-limitations.md` §5);
  `check-host-reset` is the set.
- **The status bar's frame time is the backend's own measurement**, against the raster's own period — 20.032 ms on
  the colour tube, 14.028 ms on the SM124, and the period rides `screen-geometry` so the page never falls back to
  the colour one (#279) — shipped with the frame it describes, never a number the page computes from its own clock.
- **Whether the machine is alive is the processor's answer, not the picture's** (#254). `status.cpu` is
  `running`, `stopped` or `stuck`, from the part's retired-instruction counter and its two latches
  (`CpuActivityRule`): the raster keeps turning on a guest that has stopped or died, so `pictureFrame`
  climbing is evidence about the video chip and nothing about the CPU.
- **The page's session is per connection, and so is its resampler** (#233, the ticket's §2.3). The greeting, the
  socket's extensions, the pointer's carried fractions and the **audio rate** are one page's facts, and a rate is
  a property of one `AudioContext`: one `SeamSession` per connection, and the frame pump builds a
  `BlockResampler` at that session's rate, re-created when the rate changes. Two pages at 44 100 and 48 000 in
  one process are two steps and two counts — `check-audio`'s last row. What stays the process's is the machine,
  the command set, the media spool (`#234`: one directory, whichever page uploads to it) and the *geometric*
  projections' drawing area (`AvailableWidth`/`AvailableHeight`), which is the one shared reading two pages
  still contend for: V1's page is one page per process, and a second one moves the first one's window.

## 5. The screen — the rule, as one function

`ScreenGeometry.For(raster, monitor, availableWidth, availableHeight)` is a pure function; its output is the
whole of this section, `design/beam-raster.md` §6.6 is the table it reads, and `check-geometry` asserts it.
The face is the tube's whole raster (1024 × 758 face cells colour, 896 × 555 mono); the host chooses which
crop of it to show and how large, in face cells.

| | colour (SC1224) | mono (SM124) |
|---|---|---|
| face | 1024 × 758 cells | 896 × 555 cells |
| **Display** — the picture | 640 × 484.3 cells = **216 × 160 mm** | 640 × 443.2 cells = **210 × 130 mm** |
| cell | 0.3375 × 0.33037 mm (2.15 % wider than tall) | 0.328125 × 0.29332 mm (11.86 % wider than tall) |
| **default window** | **712 × 545** at (76, 122) — the SC1224 glass | **672 × 521** at (0, 34) — equal borders |
| ③ zoom | 712Z × 545Z | 672Z × 521Z |

1. **The Display rectangle is the monitor's display size** (#603): the display size the manuals give is the
   active picture, not the whole raster — so the millimetres per cell are per axis and the pixel aspects are
   the monitors' own: **PAR 0.844 low, 0.422 medium (a 640 × 200 picture on 216 × 160 mm), 1.010 mono
   (640 × 400 on 210 × 130 mm)**; picture aspect 1.35 : 1 colour, 1.615 : 1 mono.
2. **The default window** (#603's owner ruling, 2026-12-27): colour — the SC1224's visible glass 240 × 180 mm
   (manual p.10 Screen Size) at the display's own per-axis scale = 711.1 × 544.8 face cells, centred on
   `Display` and clamped to the face (Display + 35.6 columns / 30.3 rows a side) → 712 × 545 cells at
   (76, 122). Mono — the SM124's manual gives no glass size (only the 210 × 130 mm display area), so the
   Display centred with equal borders stays: the smaller border `Standard` offers on each axis (16 columns
   and 38.7 rows) → 672 × 520.6 cells at (0, 34). `Standard` itself is asymmetric (colour 56 columns left
   against 144 right, mono 16 against 80) and leaves the picture off-centre; the three named crops
   (`Minimum`, `Standard`, `Maximum`) stay as §6.6's table states them.
3. **Scale by an integer**: `Z` is the largest multiple the window fits the drawing area at; both axes
   multiply by the same `Z`, so no cell is ever resampled (`check-geometry`'s table: Z 1 … 4, and the Z 1
   floor that may overflow by design).
4. **The page fits the window it is given, at the cells' physical ratio** (#321, and #603): the
   `screen-geometry` projection carries `cell` (`mmPerColumn`, `mmPerRow`, `aspect`); the **page** CSS-scales
   the canvas uniformly in millimetres — x and y by the same mm scale, so the non-square cell is drawn at
   its physical shape — and takes the space the window leaves (a filtered fractional fit when the fit is
   not an exact integer multiple on both axes; `pixelated` when both are). The offscreen buffer stays
   device pixels 1:1, so `theStCanvas()`'s digest is the machine's picture, unchanged by the stretch. When
   the column does not fit beside the picture it wraps below it, the two drives on one line; the keyboard
   panel collapses automatically when the window has not enough vertical space and its toggle is the
   owner's override.

**The pointer.** The pointer is *locked*, not merely captured (#272). The page asks for the Pointer Lock API
on the first click over the picture, so `movementX/Y` keep arriving past the canvas' edge and the host's cursor
is hidden by the lock itself (the `cursor: none` of #263 is the fallback); capture also arms on the first
`pointerdown` or `pointermove` over the canvas, never only on the transition into it, because a page that loads
with the cursor already on the picture gets no entry event; `Escape` releases the lock and a lock lost any other
way ends capture the same way, so the page never believes it has the pointer when the browser has taken it back.
The scale follows the mode, the tube and the zoom (`PointerScale.Of`): **a count is one emulated pixel of
displayed motion, and its size on the face is the Display rectangle's cells over the picture's own pixels**
(`design/beam-raster.md` §6.6, #634) — at Z 1 a low-res pixel is **2 × 2.4215** host pixels (the colour tube's
640 × 484.3 Display cells over 320 × 200), a medium one **1 × 2.4215** (the same cells over 640 × 200), the mono
picture **1 × 1.108** (the SM124's 640 × 443.2 over 640 × 400); at zoom Z each axis times Z. `counts += Δhost /
scale` with the fraction carried, per axis (ADR 0017 §3.4, amended): a CSS pixel of pointer motion is
`1 / displayScaleX` (or `Y`) host pixels, and the page carries that fraction before the seam's own
`PointerAccumulator` divides by the mode's `scale`; a zoom or mode change starts the carry at zero, because a new
scale is not a rounding debt.

## 6. Input

- **The keyboard is per character, not per key** (ADR 0017 §3.1): the host's `KeyboardEvent.key` is the
  character the image's table is indexed by, and the block (AltGr, dead keys, layout) is what the event carries.
  The event also carries the host key's own **position**, read from the keyboard table the panel already draws
  (`research/keyboard-rows.json` and the image's rows): it is the key's identity across a modifier change
  mid-stroke, and a key with no character — the three modifiers, the arrows, the function row, Help, Undo,
  Delete, Insert, Clr Home and Caps Lock — is posted as its own key-down/key-up with no character and that
  position, so the machine's Shift tracks the host's own key and every key the grid names travels by its
  grid slot (#685, #707, ADR 0017 §3.3). A no-character key the grid does not name is dropped, not posted
  at no position (`ui/main.js` `KEY_SLOTS`, `check-input-post` leg 5c). The page keeps no key-code table of
  its own.
- **The keyboard table is a projection** of the loaded image's table, and its columns are the image's
  (#232 settled the ticket's own question): **one column per position the table names**, the position's
  unshifted character on it and — where the shifted column prints a different one — that character as the
  same key's *alternative*. A pair is one position read twice (`KeyboardLayout.CodeAt` at `Normal` and at
  `Shifted`); a hard-coded pair list is what ADR 0017 §3.1 forbids, so a French image, or the rebuilt TOS
  that disagrees with its sibling in six shifted positions, groups itself. `design/input-path.md` §6's
  keyboard paragraph carries the rule and `check-input-post` the counts.
- **Port 0 is mouse or a joystick; port 1 is nothing or a joystick — and since #311 both may hold one.** The
  mouse is a device that can be displaced, not an assumption (ADR 0017 §3.7, amended). Capture and the lock apply
  only while it is plugged — a pad in port 0 arms nothing and asks for nothing.
  **Two pads, two sockets** (#311, dated below): the IKBD reads both sticks and reports them on `$FE` (port 0)
  and `$FF` (port 1), so selecting `joystick` on a socket no longer unplugs the other, and a second player has a
  controller. The only coupling left is physical — one device cannot be in two sockets — and that is the page's
  list to draw, not the seam's to enforce.
- **A pad that appears takes port 1 on its own** (#421, the owner's proposal of 2026-12-19). Port 1's default
  is `none` and port 0's the mouse, so a browser exposing a pad (Chrome fires `gamepadconnected` on the first
  button press inside the document) binds it to port 1 and sends `port1 joystick` without waiting for the
  owner to choose it in the dropdown; the seam's answer still draws both lists. Only an index the page has
  not seen before is bound — a `none` the owner chose deliberately stays, and a second pad is listed for port
  0 rather than displacing the first.
- **The chip has a stick path per port** (#232 gave it port 1's; #311 gave it port 0's). `Controllers.Stick(port,
  …)` takes the socket, and the pass that reads the four lines queues `$FE` for port 0 and `$FF` for port 1 —
  one rule with the header as a lookup, never two paths that could disagree. Port 0's four switch lines are the
  same pins the mouse's quadrature pairs ride, so they carry the pad only while the port is not scanned as a
  mouse (`$12`/`$14`); `$16`'s first data byte and `$17`'s high nibble are port 0's levels, and DR2's bit 1 is
  its trigger. `check-input-post` grades the seam's half and `check-controllers` row 22b the chip's.
- Losing focus sends a break, so no key is stuck down.

## 7. Sound

- The page's hello carries its `AudioContext` rate; `BlockResampler` is built with it (44 100 or 48 000). A
  reconnect re-creates it, so a reconnect costs one click.
- The ring is the page's (`AudioWorklet`); the Emulator only resamples, applies the **master gain** (the volume
  slider: the analog tail, ADR 0018 §2 — the program's own LMC volume still works beneath it) and ships the PCM.
- Frame N's PCM plays with frame N's picture.

Five rules, as #233 landed them: `PcmRing` in the Emulator states the first three, `BlockResampler` the fourth,
and the shell's pump the fifth. `check-audio` grades all five headlessly, the page's transcription from the
other side of the socket.

1. **The ring is a jitter buffer of three nominal frames plus one quantum, in output samples** — 3 × 960 + 128 =
   **3 008** at 48 000 Hz, 3 × 882 + 128 = **2 774** at 44 100 — and it is **held at half fill by a ±0.1 % rate
   servo** (#416). Not the block's 5 008 entries: those are 250 kHz entries, and a ring sized from them would be
   five frames deep and 104 ms of latency (ADR 0018 §1 forbids the second frame). One frame plus a quantum
   (1 088 / 1 010, the first version) left 2.6 ms of jitter headroom; a browser's delivery jitters by
   milliseconds and the host's frame timer drifts from the audio device's crystal, and the live page lost
   thousands of samples an hour. The target fill is half the depth (1 504 at 48 000) and a real colour frame
   pushed at once sawtooths the fill by its 962 samples around that target, leaving a frame's worth of headroom
   on either side. The worklet reads the ring through a fractional cursor (linear interpolation between two
   samples) advancing by `1 + clamp(fill − target) × 10⁻⁵`, bounded at ±0.1 % — the DAC's clock recovery, in
   the analog tail ADR 0018 §2 puts in the host; pitch error stays under two cents.
2. **A starved ring is silence, counted, and never a stall.** The worklet writes zeros for the quantum it could
   not fill, counts one underrun, and returns: it never blocks the audio thread on the socket, and the machine
   never waits for either. (This is the page's half of a frame the mailbox replaced; the server's resampler
   counts the other half, `Drops`.)
3. **A page that fell behind drops the oldest samples** — exactly the overflow, no more — and counts one
   overrun, so latency never grows past the depth: the backlog goes and the newest frame plays.
4. **The gain is applied once, in the Emulator, where a sample enters the resampler's ring.** Fed from
   `CommandSet.Volume` (the seam's `volume` verb is the only writer), it is 1.0 at 100, 0.5 at 50, 0 at 0; the
   page never scales a sample, and a host that scaled twice would be a 6 dB error that sounds fine.
5. **The page re-hellos at its context's real rate** (`audioRate` becomes `context.sampleRate`) and the pump
   rebuilds the resampler: the first hello's 48 000 is a guess, and the resampler is per connection (§4), so
   nothing has to be shared for that to be true.

### 7.1 The drives' own noise (the owner's ask, 2026-12-12)

- **It is the host's, not the machine's.** The block is the PSG/DMA mix; a floppy's motor and head are
  mechanics a speaker never carried. The Emulator therefore derives *events* — a disk going in or out, the
  spindle's two edges, a track change split by its distance (one track is a click, more is a rattle) — and
  the **page** plays four samples for them (`ui/drive/`: Steem SSE's `drive_startup`, `drive_spin`,
  `drive_click`, `drive_seek`; GPLv3, see `NOTICE`). `Audio/DriveSoundDetector.cs` is the event model and
  `check-drive-sound` grades it.
- **The state rides the frame and the events ride a text message.** `FrameSurface` gains the two drives'
  `DriveMotion` (a disk, a spindle, a track), the pump diffs them per connection, and a `drive-sound`
  message carries `{drive, kind, tracks}` — so the binary frame message keeps its one job (§3.1).
- **One slider, two gains.** The page's drive-sound gain follows the same `volume` value the Emulator's
  master gain does (a 0.6 ceiling), so `volume 0` is silence for the machine and the drives alike — and the
  machine's samples are still scaled only by the Emulator.
- **The first frame is silent**: a page joining a session mid-seek hears no insert, because the detector
  answers transitions and nothing else.
- **One voice per drive and sample, and the seek is a loop** (#419). Steem SSE keeps one fixed buffer per
  drive per sound and restarts it, and its `drive_seek` is a *looping* voice whose frequency follows the step
  rate and is stopped at the end of the command (followed by a step click). The page used to start a fresh
  `AudioBufferSourceNode` per event, so the four-to-eight seek events of one recalibration stacked
  full-length copies of the 0.84 s rattle — the loud parasite the owner heard when a disk load started.
  `DriveSounds` keeps `drive:sample` → one voice (restarted, never layered), holds one looping seek voice
  per drive (re-pitched with the distance, stopped about 6 ms a track after the last seek event, and ended by
  the following step's click), and plays `startup`/`spin` only for a drive whose `drive-views` `present` is
  true — a disk-less probe clicks, but there is no medium for it to spin up.
- **A loop's owner is the machine's state, not an event** (#274). The detector is fed by published frames, and a
  powered-off machine publishes none (`MachineHost.Tick` returns before staging a frame, and `check-host-loop`
  rows it), so the last edge such a machine ever sends is `motor-on`: a page that waits for `motor-off` waits for
  a machine that is alive. `DriveSounds.silence()` stops every spin and mutes the drive gain on exactly the states
  that mean "no machine" — `status.power` is not `on`, a closed socket, and no frame for a second (a paused
  machine publishes none either) — and an event that arrives while the page is silent starts nothing.
  `motor-off` stays the polite stop a live machine still sends.

## 8. The page, V1

Four regions, as the owner specified them, and the two corrections his first look paid for (2026-12-12, #235's
record and #259–#265):

- **the command bar** is a *state*, not a list of verbs: `off`, `running`, `paused` in a badge, one power
  toggle whose label and argument flip with it, one pause toggle (`pause`/`resume`), `reset`, the **monitor
  selector** (a start-up input, live only while the machine is off), the **operating system** selector
  beside it (`boot-image`, the same rule — four entries, an unavailable one disabled with its reason in
  the `title`; TOS 1.62 is uploaded into the store through the same file picker as a disk, recognised by
  its signature, and listed here, never in a drive's selector — #334), the two ports, the volume, and the
  **text** selector — one scale for the chrome, `--ui-scale`, which the canvas is deliberately outside of (#259:
  the picture is drawn at the projection's integer zoom, so one machine pixel stays one canvas pixel);
- **the main area**: the screen scaled by §5, and the two drive selectors, each showing the inserted disk's name
  or empty;
- **the keyboard panel**: the machine's keyboard as a grid — one line per physical row, one key per slot of
  `keyboard-table`'s `grid`, each at the keyboard's own offset and width in key units (1, 1.5, 2 and the space bar);
  a key whose cap is a word (`F1`, `Help`, `Alternate`) shows the word, every other key shows the character its
  position prints in the loaded image, with the shifted column's character small above it and **the host key that
  produces it in grey below** (#264). The panel's size is the bar's one scale (`text`), never a second control;
- **the status bar** names the machine, not its plumbing: `the-st`'s version, the model, **the OS, its version
  and its language** (`machine-identity`'s `os`/`osVersion`/`language`) rather than the image's file name, **the
  picture's resolution** (`status`'s `resolution`: 320 × 200, 640 × 200, 640 × 400) rather than the tube's
  colour, which the bar's own selector already says, the frame's time against the period **in tenths**,
  **`audio N underrun(s) · ring N/3 008`** — the worklet's own reading of its ring (§7) — the machine's state
  with the mailbox's dropped count, the picture frame and instruction count, and **one cell for a fault**, empty
  when nothing is wrong (the wire's negotiation is the shell's line, printed at hello, #265).

The pointer is the machine's: while the page has captured it the host's cursor is hidden (`cursor: none`), so
the GEM arrow is the only pointer on the picture (#263). A machine that is powered off blanks the screen and
says `waiting for the machine…`; a paused one says `paused` (#260).

`canvas` 2D with `imageSmoothingEnabled = false`, one `putImageData` per rect, one `drawImage` per integer zoom.
No framework, no bundler, no dependency; the page's only library is the browser.

## 9. Disks

The store owns a directory. A file the user picks is **uploaded as bytes** and spooled there; the selector lists
the store; an inserted disk's write-back and its `.wpt` land in the spool beside the spooled copy. **No page
names a host path** — the leak ADR 0016 §context names ("a disk loaded through a hidden global path") is closed
by construction. Updating the user's own file is an explicit export, not a side effect. The WASM build has no
filesystem, so this is the only insert path both platforms can share — which is why it is the seam's one verb.

**As it landed (#234), and the three choices that paragraph left open:**

- **An upload is named by its content.** The entry's handle is `sha256[0..16]` plus the extension the *loader*
  reads from the bytes (`.st`, `.msa`, `.dim`, `.stx`, `.stt`) — a hash is idempotent (the same file twice is one
  entry), cannot traverse, and answers "is this the image I uploaded" without trusting the client. The picked name
  is display, kept in the spool's small **`spool.json`** (`{"format": "the-st/spool/1", "names": {id: name}}`), not
  in the `.wpt`: the sidecar is the write-protect tab's one word, and giving it a second role would make two
  readers of one file's format.
- **The bytes cross as base64 text, in 48 KiB chunks** (`upload` / `upload-ack`), because the seam has no page →
  server binary message and a second protocol is exactly the exception a later panel extends. The spool bounds it,
  **and the bound is the format's own** (#267): the first chunk's bytes name the container, and `total` may be no
  larger than that container's largest legal file — 1 548 288 B for a raw sector image (the geometry table's row),
  3 147 664 B for a `.stx`, and `byFormat{}` in the `store` projection answers the same table. `offset` never past
  `total`, chunks in order, one upload per id. A refused chunk **ends** that upload (its `.part` is deleted; the page
  starts a new id), a completed id cannot be restarted, and the last chunk renames `upload-<id>.part` to
  `<hash>.<ext>` — so an interrupted console never leaves the store half-listing an image.
- **The file follows the media at the drive's boundaries.** The Machine never names a store, so nothing tells the
  store a sector was written: the host diffs the medium against the source and flushes it on **eject, a swap, and
  the console's shutdown** (`IMediaStore.Sync` + `Flush`). A title's last sector is therefore in the spool and
  nowhere else, with the original uploaded bytes patched in place — no second file.
- **And the file's name follows its bytes** (#253). Content addressing is one file per content, so a flush that
  changed the bytes leaves the file under a name that is no longer the hash of what it holds — and an `.msa` is
  re-encoded whole, so *any* write to one moves its bytes. The flush therefore renames its own file to the hash of
  what it now holds and moves the picked name to the new id (`IMediaStore.Refile`, which the spool hangs on the
  store when it opens the entry), so the listing still reads the name the user gave it and `entries[].id` is
  still the file's sha256. A mount and an eject with no write flushes nothing, so the file keeps its bytes, its
  name and its id — the two halves `check-spool` grades.

- **A TOS 1.62 image lives in the same store, uploaded through the same chunks, and is never a disk (#334).**
  The bytes name it: signature `60 2E 01 62` and a size of 262 144 (or 262 145 ending in rule 3's 0xFF) make
  a file a `tos` entry (`<hash>.tos`, spooled like any upload; the accept-list of #295 is still the verdict),
  and the upload's first chunk bounds it at 262 145 B. The `images` projection lists it in the
  operating-system selector — verified, trimmed or refused with the accept-list's own sentence — and refreshes
  at every ask, so an upload lands there without a restart. The `store` projection omits it and `disk-insert`
  refuses it by name: the two drive selectors are disks only. `--tos-dir` remains beside the store as an extra
  directory of the same files.

- **A disk goes in and out any time, whatever the machine or drive status** (#331 — the owner's ruling:
  *"we should be able to insert and eject a disk from drive anytime, whatever the current machine or drive
  status"*). Insert and eject are mechanical actions: **any machine state** (off, paused, running), **any
  drive state** (an empty drive takes a disk, an occupied one is replaced directly) and **any disk activity**
  (a drive mid-read or mid-write accepts the insert or eject — the controller fails the command it was
  running, as the real machine would). **One file, one store is kept by an explicit eject, not by a move**: a
  disk the other drive holds is not selectable in this drive's selector (the option is disabled and labelled
  `— in A` / `— in B`) and `disk-insert` refuses it (`is in drive <n> — eject it there first`); the page's
  **eject button**, live only while the drive holds a disk, is the one way out of a socket (the list's
  `— empty —` row is a placeholder and sends nothing). The page never arms capture or asks the Pointer Lock
  while the machine is not running; `insertedIn` drops to null on the eject.

The two verbs take one string each: `disk-insert` = `"<drive>:<handle>"`, `disk-eject` = `"<drive>"`, and both
answer the drive's own `drive-views` object so the page needs no second question. A shell with no filesystem hands
the seam no store and the verbs refuse by name.

## 10. Checks

| row | what it asserts | the harness command |
|---|---|---|
| **H1** | the 0RGB → RGBA8 expansion: a known word becomes the known four bytes, and alpha is 255 | `check-frame-rgba` |
| **H2** | the rectangle diff: two buffers become the expected rect list, including the no-change and full-change cases | `check-frame-rect` |
| **H3** | `ScreenGeometry`: §5's table for both tubes and several `Z`, plus the equal-border and aspect invariants | `check-geometry` |
| **H4** | the protocol round trip against a fake transport: a recorded session of commands, projections and frames decodes to the same values | `check-seam` |
| **H5** | §9 as one row (#234): the content hash and its idempotence, the upload's chunks and its three refusals, `store` / `disk-insert` / `disk-eject`, a guest's Write Sector through the real FDC landing in the spooled file on the eject, one string search over every answer for the spool's path — and, since #253, the entry after the write-back: the picked name kept, the file renamed to the hash of what it now holds, the same for a re-encoded `.msa`, and a mount-and-eject leaving the file byte-identical; since #331, the any-time verbs: insert and eject in off, paused and running, the occupied and the empty drive, the other drive's refusal, `insertedIn` null after the eject, and an eject with the controller mid-read and mid-write | `check-spool` |
| **M1** | unchanged and still manual: the owner boots it in the browser and looks at the GEM desktop (`design/validation.md` §5) | — |

The run loop's own row is the ticket's, not the contract's: `check-host-loop` asserts §4's four sentences
(the two periods, one picture a tick, nothing while paused, the newest kept when a consumer is slow), and
all five run in `scripts/validate.sh` (#231).

## 11. Not V1

V2's tabs and step-by-step control (the projection contract is what admits them); V3's catalogue (a separate
effort over `the-st-software`, and the same store); the WASM build itself (a later effort the seam admits, per
the map's amendment); breakpoints (a machine-side hook nobody has designed); the disassembler (an Emulator
concern with no function yet — `M68000.Decode.cs` decodes, nothing disassembles); the memory explorer.

## 12. Falsifiers

- **The seam is wrong** the day a new panel forces a change to the page's transport instead of adding a
  projection and its check (ADR 0020 §2's falsifier).
- **The scaling rule reopens only its line repetition** if a title or a geometry check shows the documented
  picture geometry is needed: 2.1909 instead of 2, i.e. rows of 2 and 3 device pixels distributed
  deterministically. Nothing else in §5 moves.
- **The rectangle is not needed** if a measurement shows the page can decompress and blit a full frame inside
  its own budget on the slowest target machine; then the frame message collapses to one rect.
- **The timer is wrong** if the status bar's frame time approaches 20.032 ms from below on a machine that plays
  nothing — that is the run loop, not the display, and it is ADR 0019's problem, not this one's.
- **`permessage-deflate` is not enough** (too slow, or too weak on this content) → Q8's payload deflate returns
  as one extra byte of header, with no message change.
