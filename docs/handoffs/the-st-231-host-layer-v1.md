# #231 — it runs, it serves, it shows the desktop

The first slice of the host layer's build (map [#217](https://github.com/laurentprudhon/the-st/issues/217)). It
turns the contract into a program: a machine host with a run loop, the committed picture as RGBA8 rectangles, the
screen geometry, the seam, `TheST.Host` serving `ui/` on `0.0.0.0:8080` behind a token, and a page that draws
what it is sent.

**Readings in this file were taken on `main` = `2daa630` (2026-12-11, this WSL host), with a Debug build in the
shared clone.** The brief lands in the commit *after* them, so read the sha from `git log --oneline -1` rather
than from this line. Already in the tree: `design/host-layer.md`, ADR 0020, the four dated amendments
(`0bd14fe`), and map #217 with its five slices (#231–#235).

**Next ticket.** This one. The small alternative is #232 (keyboard/pointer/ports), #233 (sound) or #234 (disks) —
all three are blocked by this ticket only because they need its seam and its page; #235 (M1) comes last. **The
owner picks**; take #231 unless he names another.

## §0 — the one thing first

```bash
# any clone; the ticket's worktree, off the tip (do NOT reuse the shared clone's working tree)
git worktree add -b 231-host /opt/data/the-st-wt-231 origin/main
cd /opt/data/the-st-wt-231

# the corpus the gate reads is git-ignored — link it from the shared clone
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full

# the vendor tree is fetched, not tracked (the comments checker and every microcode walk read it)
scripts/fetch-m68000-microcode.sh

# the boot image is not in a fresh worktree, and every boot needs it
cp -a /opt/data/the-st/roms/. roms/

# the env must be in the SAME command string as the run — a new shell does not inherit it
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug -v q     # 0 errors   (warnings are errors)
dotnet build TheST.sln -c Release -v q   # 0 errors   (the gate runs the Release apphost and never builds it)

# the four readings the rest of this brief rests on, with 2daa630's numbers
bash scripts/check-layers.sh                                                        # layers PASS — 11 ok
tools/validation-harness/bin/Debug/net11.0/validation-harness check-view            # view PASS — 90 ok
tools/validation-harness/bin/Debug/net11.0/validation-harness check-input-view      # input-view PASS — 45 ok
tools/validation-harness/bin/Debug/net11.0/validation-harness check-resampler       # resampler PASS — 9 ok
```

If `check-layers` is not 11 ok rows, or the three harness rows are not 90 / 45 / 9, stop: the brief's numbers
belong to `2daa630` and the tree in front of you is a different machine.

## §1 — what the tree hands you (`2daa630`)

| the brief's claim | the tree today |
|---|---|
| the seam's payload | `FrameSnapshot(Raster, Columns, Rows, FramePicture? Picture, FrameBlock Block)` — `src/TheST.Emulator/View/FrameSnapshot.cs:115`; `Picture.Pixels` is `ImmutableArray<ushort>` of 0RGB words, palette already applied; `Block` is 5 008 entries of 250 kHz stereo |
| the frame's period | `Clocks.Frame` = 641 024 ticks = **20.032 ms**; `Video.MonoFrameTicks` = 448 896 = **14.028 ms** (`src/TheST.Machine/Clocks.cs:5`, `Chips/Video.cs:62`) |
| the resampler | `src/TheST.Emulator/Audio/BlockResampler.cs` — 32.32 step, linear, ring = a frame + 64, overruns dropped and **counted**; `check-resampler`'s 9 rows |
| the projections | `View/DriveViewProjection.cs`, `View/ControllersViewProjection.cs`, `View/FrameSnapshot.cs` — pure functions of one sample, already checked (`check-view`, `check-input-view`) |
| the input model | `Input/KeyResolver.cs` over 22 layouts (`check-resolver`), `KeyboardPositions.cs`, `KeyboardLayouts.cs`; `Controllers.Post` is ADR 0017's seam |
| the media store | `Media/MediaStore.cs` is **path-based**: handed a source path, write-back beside it (`:99`, `:280`) — the spool of `design/host-layer.md` §9 does **not** exist |
| the host projects | there is **no** `src/TheST.Host` and no `src/TheST.Web`; `src/` holds two product projects |
| the layer script | `scripts/check-layers.sh` hardcodes `src/TheST.WindowsHost/` and asserts the Windows host **does not exist yet** — see trap 2 |
| the page | there is **no** `ui/`; `tools/wasm-boot/wwwroot/index.html` says *"No presenter: #170 measures the machine, not a canvas (#12 owns the blit)"* |
| the docs | `design/host-layer.md` (the contract), ADR 0020 (the invariants), `design/validation.md` §5a (H1–H4, and M1 unchanged) |

## §2 — the asks, in the order to take them, each with its witness

1. **The machine host and its run loop** (`TheST.Emulator`). Create the machine for a monitor, power on/off and
   restart as lifecycle, pause, and the timer at `Clocks.Frame` / `Video.MonoFrameTicks` with a **one-slot
   mailbox**. *Witness*: a new harness row — propose `check-host-loop`, added to `validate.sh`: N ticks produce N
   snapshots at both periods, pause produces none, and a slow consumer drops snapshots without advancing machine
   time twice. This row is the ticket's own; H1–H4 do not cover the loop.
2. **The frame projection**: 0RGB → RGBA8 (×17 a channel, alpha 255) as a named constant, and the rect diff
   against the **last frame sent**. *Witness*: **H1** and **H2** (`design/validation.md` §5a).
3. **`ScreenGeometry`**: §5 of the contract as one pure function. *Witness*: **H3**, whose table is colour
   **750 × 556** (borders 55 columns, 78 rows) and mono **672 × 416** (16 columns, 8 rows).
4. **The seam and its fake transport**: `frame`/`post`/`projection`/`command`, their JSON, one binary frame
   message, `permessage-deflate` negotiated. *Witness*: **H4** — a recorded session decodes without a socket.
5. **`TheST.Host`**: the CLI, the token printed with the URL, Kestrel on `0.0.0.0:8080`, `ui/` as static files.
   *Witness*: the printed URL loads; the bare address is refused; `dotnet run` reaches the command set.
6. **The page's canvas and status bar**: one `putImageData` per rect into an offscreen buffer, one `drawImage` at
   the integer zoom, and the status bar's frame time shipped with the frame. *Witness*: the desktop is on screen
   at an integer zoom (the informal look here; **#235** takes M1 formally).

## §3 — the bar to reproduce

- `scripts/validate.sh` green, with `check-host-loop` and H1–H4 added as rows.
- **The machine is untouched**: `EXPECT_DIGEST` / `EXPECT_STREAM` unmoved and the boot's desktop frame unmoved
  against `2daa630`. A host-layer ticket that moves a fold has reached into the machine and is wrong.
- Release compiles: every new assertion or hash on a `boot` path is `#if DEBUG`, and `DigestArtifacts` does not
  exist there.

## §4 — traps

1. **No host clock in the Machine, and no web stack in the Emulator.** The timer belongs to the Emulator's host;
   `check-layers.sh` asserts the Machine's purity (no clock, thread, path, stream, device, environment) and the
   Emulator's portability (0 references to a UI toolkit, a Windows API or P/Invoke). Referencing the Web SDK or
   Kestrel from `TheST.Emulator` breaks the second and, with it, the WASM shell — which must link the Emulator
   with no server in it (ADR 0020 §4).
2. **`check-layers.sh` fails you for *adding* a project.** It hardcodes `src/TheST.WindowsHost/TheST.WindowsHost.csproj`,
   asserts the Windows host does not exist, and asserts no product project carries a `-windows` TFM. Adding
   `TheST.Host` (net11.0, Web SDK) and `TheST.Web` (browser-wasm) means editing that script — its graph, its TFM
   rule, its step title, and `validate.sh`'s step text — in the same commit, and keeping its 11 rows green.
3. **The mailbox is a copy you own, not a reference.** `Pixels` is 238 560 words (477 KB) and its RGBA8 form is
   954 KB: allocating per frame at 50 Hz is 71 MB/s of garbage. Reuse two buffers, and copy *into* the mailbox slot
   rather than publishing the machine's own array (ADR 0012 §1's one copy a frame is the budget, not a target).
4. **`permessage-deflate` is not implied by using a WebSocket.** Enable it at the `UseWebSockets` /
   `AcceptWebSocketAsync` call (`WebSocketDeflateOptions`, context takeover on by default in .NET 6+) and have the
   page **report** `ws.extensions` at hello. Empty extensions means the wire is 3× bigger and the contract's
   claim in §3 is false — assert it, don't believe it.
5. **`putImageData` ignores the canvas transform.** The integer zoom is a `drawImage` from an offscreen canvas
   with `imageSmoothingEnabled = false`; `putImageData` writes device pixels 1:1 and would break the zoom.
6. **The mono picture is not centred**: it sits at column 16, row 66 of the 736 × 501 buffer (`design/video.md`
   §5's 2026-12-08 amendment), which is why the window is 672 × 416 and not 736 × 456. Take the numbers from
   `design/host-layer.md` §5; a "centred" assumption reproduces the exact error #12 caught.
7. **`0.0.0.0` trips the Windows firewall prompt, and `127.0.0.1` is not the URL.** The CLI prints the LAN address
   with the token; a browser on another machine must use that, and the token is the only gate.
8. **`scripts/validate.sh` never builds.** Two rows read "the release build did not run" if you skip
   `dotnet build -c Release`; and a stale binary prints an older assertion count, so build the clone you quote.
9. **A fold moving is the alarm, not the work.** If G1/G2/boot move, stop and diff the machine's files: this
   ticket has no business there, and "it was only the host" is how a host ticket corrupts the corpus.

## §5 — reading list

- `design/host-layer.md` — §1 (the shape and the shell rule), §2 (the seam), §3 (the frame on the wire), §4 (the
  run loop), §5 (the scaling rule and its five numbers), §8 (the page's regions), §10 (the checks).
- `docs/adr/0020-the-emulator-is-a-server-and-the-page-is-its-client.md` — all six decisions and the rejected
  alternatives.
- ADR 0012 §1 (one copy a frame), ADR 0018 §1 (the block and its stamp), ADR 0016 §2 + its 2026-12-10 amendment,
  ADR 0017 §3.4 and §3.7 + their amendments.
- `design/video.md` §5 and §5.1; `design/input-path.md` §6 and §7; `design/validation.md` §5 and §5a.
- `src/TheST.Emulator/View/FrameSnapshot.cs`, `Audio/BlockResampler.cs`, `Media/MediaStore.cs`;
  `tools/wasm-boot/wwwroot/main.js` (the export shape the browser shell will imitate).

## §6 — done, and what is not

**Done** is the ticket's own gate: the page shows the GEM desktop at an integer zoom, TOS boots from a store
image, the token gates the address, H1–H4 and `check-host-loop` are green, and the machine's folds are unmoved.
**Not here**: #232 (keyboard/pointer/ports), #233 (sound), #234 (disks), #235 (M1), V2's panels, V3's catalogue,
the WASM build, breakpoints and the disassembler.
