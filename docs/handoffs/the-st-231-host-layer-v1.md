# #231 — it runs, it serves, it shows the desktop — **executed and closed**

**Closed 2026-12-11** on `f5f6b17` (the branch's second commit; the merge sha is in the PR). The session that
executed this ticket landed its whole §2 — six slices in two commits — with `scripts/validate.sh` green, and the
record of it is `docs/handoffs/the-st-231-after-host-layer.md`. Every number below was re-taken on the branch;
this file's own §0 readings were re-read on `9c13783` before the first line of code and matched.

**Next ticket: #232** (the keyboard, the pointer and the ports), whose brief is
`docs/handoffs/the-st-232-input-v1.md`. #233 (sound) and #234 (disks) are unblocked by this ticket too; **the
owner picks**, and #232 is the one the seam's `post` was built to carry.

## What the tree hands you (`f5f6b17`)

| the mechanism | where it is now | what it answers |
|---|---|---|
| the machine host and the run loop | `TheST.Emulator/Host/MachineHost.cs` | `PowerOn(image, monitor)`, `PowerOff()`, `Restart(image)`, `Pause()`/`Resume()`, `Tick()` (one frame at `FrameTicks`), `RunTicks(n)`, `StepInstruction()`; `FrameTicks` is 641 024 colour / 448 896 mono; `LastFrameMs` is the backend's own measurement; `Machine` is `internal`, so the Emulator's own code reaches the chips and a shell cannot |
| the hand-off | `Host/FrameMailbox.cs` | one slot, latest wins; `Stage`/`Publish`/`TryTake`/`Clear`; `Published` and `Replaced` |
| the wire's pixels and rectangles | `Host/FrameWire.cs` | `RgbaFormat` (`rgba8`, ×17, alpha 255), `ScreenDiff.Rects`, `FrameMessage.Encode/Decode` (version 1, magic `TSTF`), `FrameWireEncoder` (`Begin`/`Commit`/`Resync`) — the sent copy moves only on `Commit` |
| the window | `Host/ScreenGeometry.cs` | `ScreenGeometry.For(raster, monitor, width, height)` — 750 × 556 and 672 × 416 from 750 × 278 and 672 × 416 sources, `Zoom`, `RowRepeat`, `SlackX/Y` |
| the seam | `TheST.Emulator/Seam/` | `SeamText` + `SeamCodec` (nine text verbs), `FrameMessage` (binary), `SeamSession.Receive` (the seam with no socket), `SeamTranscript` (a recorded session), `ProjectionSource` (five kinds), `CommandSet` (twelve verbs, three refusing by ticket number) |
| the shell | `src/TheST.Host/` | the CLI (`--port`, `--image`, `--monitor`, `--layouts`), the token (403 without it, a cookie after the first), Kestrel on `0.0.0.0`, one `PeriodicTimer`, one client, `permessage-deflate` |
| the page | `ui/` | the four regions of §8, the canvas at the projection's zoom, the status bar, the keyboard table |
| the rows | `scripts/validate.sh` | `check-host-loop` 24, `check-frame-rgba` (H1) 11, `check-frame-rect` (H2) 11, `check-geometry` (H3) 28, `check-seam` (H4) 13; `check-layers.sh` 16 |

**The one thing that is now green and must stay green**: `check-layers.sh`'s fifth step — no server, no
`System.Net.WebSockets`, no Web SDK below the Host. It is what keeps the WASM shell able to link the Emulator.

**G8 reads at the bar on this host, and the owner accepted it** ("ok with G8", 2026-12-11; the record's table has
the series and the unchanged parent). Do not re-derive it: a G8 red on a tree that does not touch the machine is a
host reading, and the evidence is one Release boot on a quiet box beside the parent's own.

## The residue this ticket did not take, and whose it is

1. **`/RESET`'s host driver** — `#239` (filed by this session). §4 says `reset` is the machine's own input; the
   wire exists (`#101`) and the CPU's `RESET` instruction is its only writer, so V1's `reset` restarts the
   machine and `design/host-layer.md` §4 says so. Driving it from the host is a write into `Wires.Reset` that
   wakes the subscribers — a machine change, which this ticket's bar forbade.
2. **The keyboard, the pointer and the ports** — `#232`: `post` is accepted and counted (`SeamSession.Post`),
   `port0`/`port1` refuse with the ticket's number, and `keyboard-table` answers the image's table already
   (`ProjectionSource.Keyboard`, built from `research/keyboard-layouts.json` by the shell).
3. **Sound** — `#233`: `volume` is stored and its answer names the ticket; the frame message has no PCM section.
4. **Disks** — `#234`: `disk-insert`/`disk-eject` refuse by ticket number; the store still has no spool, and
   `drive-views` answers V1's two selectors only (the face and the strip are the V2 panel's).
5. **M1** — `#235`, the owner's look. This session took the informal one (the desktop at 750 × 556, Z 1), and the
   record quotes it; the formal row is still his.
