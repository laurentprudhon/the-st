# The emulator is a server and the page is its client

The host is **a .NET 11 command-line program that serves a web UI on `0.0.0.0:8080`**, and the page it serves is
the one UI for every platform the emulator is built for. Nothing crosses from the machine to the page: the page
names *projections* and *commands*, the Emulator answers both, and a projection is a pure function of one machine
instant with its own headless check. The page owns a small interface; each shell implements it — `TheST.Host`
over a WebSocket, and later `TheST.Web` over compiled-in exports — and the shell that serves understands only what
its platform makes possible: a socket, a port, a process, the page's files.

**Status**: accepted (2026-12-10), on the owner's rulings during [#12](https://github.com/laurentprudhon/the-st/issues/12)'s
session. It amends ADR 0002 (the UI clause and "WebAssembly leaves the map"), ADR 0016 (the third project) and
ADR 0017 (§3.4's pointer scale, §3.7's ports). It depends on ADR 0001 (one timebase), 0010 (image
provisioning), 0012 (Video commits a screen), 0016 (three projects, the layer rule), 0017 (how the host becomes
the machine) and 0018 (Sound commits a block). The contract it carries is
[`design/host-layer.md`](../../design/host-layer.md).

> **Correction — 2026-12-27 ([#634](https://github.com/laurentprudhon/the-st/issues/634)):** §3.4's scale is
> still per mode and per axis, but its pairs are the Display rectangle's cells over the picture's pixels
> (`design/beam-raster.md` §6.6), not the 840 × 284 raster's — at Z 1, low res 2 × 2.4215, medium 1 × 2.4215,
> mono 1 × 1.108. The consequence line below keeps its text; `design/host-layer.md` §5 is the authority for
> the pair.

## Context

- **The owner changed the binding constraint mid-session**, in his words: *"i changed my mind, i want to
  implement the emulator as a .NET 11 command line program serving the UI as a web app on local port 8080. this
  way i can reuse the UI when running an alternative WASM version of the emulator (which i prototyped before)"*,
  and then, on the layering: *"nothing goes directly from the machine to the UI … the emulator controls the
  machine, translates its outputs and its inputs, prepares views, and serves the web UI … the web UI talks the
  the emulator, displays the controls and the screen, plays the sound, and channels the keyboard/mouse/joystick
  inputs"*, and on the platforms: *"the emulator is built for 3 platforms : Windows/Linux => .NET 11 CLI + web UI,
  web => WASM core + the same web UI"*.
- **ADR 0002 had chosen the opposite** — Avalonia, "one custom control for the emulated screen, whose content is a
  raw framebuffer blitted into a `WriteableBitmap`", with *"the browser is not a delivery target"* and
  *"WebAssembly leaves the map"*. Its **language** decision (C#, one implementation) stands untouched; its **UI
  delivery** decision is what this ruling re-cuts, and its own rejected alternative — *"Native core plus
  TypeScript UI. The shape WASM forced"* — returns for the UI half.
- **The page has no author yet.** `tools/wasm-boot/wwwroot/index.html` says it in one line: *"No presenter: #170
  measures the machine, not a canvas (#12 owns the blit)"*. So "reuse the UI" is a constraint on the page this
  work writes, not a match against something that exists — and the WASM build already exists as a measurement
  (both folds byte-identical in a page; NativeAOT-LLVM 14.46 ms a frame, Mono AOT 23.69 ms).
- **The seam's payloads were already committed** by ADR 0012 and 0018: one copy of the committed picture and one
  committed stereo block per frame, both stamped with the machine's own ticks, neither per-pixel nor per-sample.
  This ADR only decides how they leave the process.
- **The precedents for a panel are already on `main` and checked headlessly**: `DriveViewProjection`,
  `ControllersViewProjection`, `FrameSnapshotProjection` each take one sample and produce one shape.

## Decision

### 1. The seam's first law

**Nothing crosses from the machine to the page.** The Emulator is the only server and the page is only a client;
the page never names a `TheST.Machine` type, never reads a chip, never holds a clock. This is ADR 0016 §2 (*the
host may not name a `TheST.Machine` type*) raised one level, and it is what makes the WASM build a second
implementation of an interface rather than a second program.

### 2. The page owns the interface; each shell implements it

`frame` (pushed, the newest committed picture as a rectangle list), `post` (input, page → server), `projection`
(pulled, JSON), `command` (page → server: power, pause, resume, reset, step-instruction, run-ticks, monitor,
port0, port1, volume, disk-insert, disk-eject).

### 3. Every panel is a projection

A pure function of one machine instant, its own JSON shape, its own headless check; the frame is the only one
pushed, at the machine's own rate. A new panel is a new projection and its check — **no transport change**. The
falsifier is one sentence: *the day a new panel forces a change to the page's transport, the seam is wrong.*

### 4. A shell owns only what its platform makes possible

A socket, a port, a process's lifetime, the page's files (`TheST.Host`); a compiled-in export table and nothing
else (`TheST.Web`). Whether the machine is on, paused or stepping, what any panel shows, and where the pixels are
cropped all belong to the Emulator — which is why the browser shell is a handful of functions and the page is a
directory of static files, not a fifth project.

### 5. The machine's own period is the pace

One frame per timer tick at `Clocks.Frame` (20.032 ms, 49.9201 Hz) or `Video.MonoFrameTicks` (14.028 ms,
71.286 Hz). The page presents what it is given — 0.832 machine frames a display tick at 60 Hz, i.e. one picture
shown twice in six. A frame hand-off is a one-slot mailbox, latest wins, so a slow socket drops pictures and never
stalls the machine.

### 6. The transport compresses, and rectangles cover what its window cannot

RFC 7692 `permessage-deflate` with context takeover is negotiated, so the page holds no decoder; the rectangles
exist because the negotiated window is 32 768 B — 3.4% of one 954 240 B frame — and because a still screen must
not cost the page a full decompress-and-blit fifty times a second. The pixels are RGBA8 (0RGB ×17 a channel,
exact), which makes the format an Emulator fact with a check.

## Rejected

- **Avalonia, or any desktop toolkit** — the owner's change of mind; and a page is what the WASM build can share.
- **One project compiled to two targets** — blocked in fact: the SDK differs (`Microsoft.NET.Sdk.WebAssembly`
  for the browser, the Web SDK for the server), the SDK is chosen per project, and ASP.NET Core has no
  browser-wasm target. A `#if BROWSER` server would ship compiled out.
- **A lossless video codec** (WebCodecs, or a native encoder) — no lossless encoder exists in the .NET BCL;
  the browser's `VideoEncoder` would put the encode in the page, the wrong side of the seam; lossless profiles
  are browser-specific; and deflate already reduces the raster 56× in 0.26 ms on this host.
- **Official payload deflate with no transport extension** — redundant once RFC 7692 is negotiated, and it puts a
  `DecompressionStream` call in the page where the browser would have done the work for free.
- **A backend filesystem browser for disk images** — a host path by the back door (ADR 0016 §context), and the
  WASM build has no filesystem, so the page would need the upload path anyway. The store spools uploads instead.
- **Audio played by the process** — it would put a device on one platform and not the other, and the ring is the
  page's (`AudioWorklet`) on both.

## Consequences

- **ADR 0002** is amended, dated: its UI clause (Avalonia, the custom control, the `WriteableBitmap`) and its
  *"WebAssembly leaves the map"* keep their history and lose their force.
- **ADR 0016** is amended, dated: the third project is `TheST.Host` (net11.0, the server), a fourth is
  `TheST.Web` (browser-wasm, the shim), and `ui/` is a directory.
- **ADR 0017** is amended, dated: §3.4's scale is per mode and per axis (low res 2Z × 2Z, medium Z × 2Z, mono
  Z × Z); §3.7's mouse is a device that a joystick can displace.
- **M1 is unchanged and still the only pixel evidence** — a manual look, never automated; the host layer's own
  rows (H1–H4) are headless and named in `design/host-layer.md` §10.
- **V2 and V3 are admitted, not built**: tabs and step-by-step control reuse the projection contract; the
  software catalogue is a separate effort over `the-st-software` and the same store.
- **The browser build remains a later effort**, and the map's *Out of scope* says so with this session's words.
