---
name: the-st-host-layer
description: "Use when serving the-st's page: shell, seam, host traps."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [emulator, atari-st, host-layer, websocket, kestrel]
    related_skills: [the-st-virtual-chips, the-st-handoffs, the-st-perf-measurement]
---

# The `the-st` host layer: `TheST.Host`, the seam and `ui/`

Map #217's slices (#231 the shell and the page, #232 input, #233 sound, #234 disks, #235 M1) build the emulator as
"a .NET 11 command-line program serving a web page" (ADR 0020). The contract is `design/host-layer.md`; the
lessons below are what building #231 taught, and each one costs a session if skipped.

**Depth:** `references/authoring-a-host-row.md` — the four edits a new gate row needs (and why the count ties
them), the granularity rule (a frame drains the queue, so a row reads counters), the minimal bare-machine program
that proves a register's bus path, the host-verb bench (a synthetic ROM driven through `MachineHost`) with the
machine-then-file read order, and the one-boot-per-row ordering.

**Depth, a stuck shell:** `references/diagnosing-a-stuck-host.md` — the frozen-while-answering signature (a held
`_gate` inside `Tick`), the `dotnet-dump` recipe (tool installed into scratch, `--type Heap`, `clrstack -all -a`,
reading private fields with `dumpobj`, wire-log rings with `dumparray` + channel ids, struct records with `dumpvc`),
how the dumped cursors decide whether a coroutine is spinning on a synchronously-completed await, and the
live-loop halted-CPU shape (`_halted`/`_busFaulted`/`_resetPending`, a faulted interrupt acknowledge that becomes
a spurious vector 24, a stale SCU MFP level, and why reset cannot revive a halted CPU while power off/on can).

**Depth, the keyboard panel:** `references/keyboard-table.md` — how `keyboard-layouts.json` is laid out (128-byte
tables indexed by matrix position), why the ST's visual rows cannot be derived from the position order, the one
physical grid that serves every language, and the rows a case photo settles.

**Depth, the page's sound:** `references/page-audio-and-witness.md` — the worklet ring's depth and its two counted
events, why the PCM is posted before the blit, the re-hello at the context's real rate, and the three instruments
that see what no harness row can (a frame recorder injected before the page's script runs, the worklet's own
counters read through `port.addEventListener`, and an `AudioBufferSourceNode.start/stop` wrapper that witnesses a
loop starting and being stopped — with the prove-the-injection-ran probe that a silent log needs).

## When to Use

- A `the-st` ticket that builds or changes the shell (`TheST.Host`), the seam (`Seam/`), the run loop
  (`MachineHost`) or the page (`ui/`).
- A row that measures the shell (the frame budget from the host's side, a recorded session, the geometry).
- A landing whose gate reds on G8 while `pops_per_frame` did not move — the host reading, not a regression.

## Where the pieces live

| piece | project | rule |
|---|---|---|
| the machine host, the run loop's policy, the projections, the command set, the seam | `TheST.Emulator` (`Host/`, `Seam/`) | platform-agnostic: no server, no WebSocket, no Web SDK — the WASM shell must link it |
| the CLI, the token, the port, the socket, `ui/` as static files | `TheST.Host` | owns only what its platform makes possible; the layer script asserts it never names a `TheST.Machine` type |
| the page | `ui/` (a directory, copied beside the binary) | plain HTML/CSS/JS, no framework, no build step; `putImageData` per rect into an offscreen buffer, one `drawImage` at the integer zoom with smoothing off |

## The rules that bite

- **The timer belongs to the shell; the Emulator's `Tick()` is the verb.** `MachineHost.Tick()` runs one frame at
  `FrameTicks` (641 024 colour, 448 896 mono), publishes to a one-slot mailbox and measures its own `LastFrameMs`;
  the shell paces it, and the WASM shell would drive the same verb from `requestAnimationFrame`.
  `check-layers.sh` must therefore ban the web stack *below* the Host (`Microsoft.AspNetCore`,
  `System.Net.WebSockets`, `Kestrel`, the Web SDK's name). **Pace on absolute deadlines in `Stopwatch` time
  (start + n × period), never a `PeriodicTimer` or a per-iteration delay:** a timer re-armed after the work
  adds the tick's own 2–7 ms to every period (measured 49.594 frames/s against the raster's 49.92 and a 48 kHz
  stream 0.7 % short — a permanent starvation the page's ring cannot absorb), while absolute deadlines keep the
  average exact. `Task.Delay` to just before the deadline (its granularity is a millisecond), spin the last
  millimetre rather than sleeping again, let a late tick catch up on the grid, and re-anchor when more than a
  whole frame late instead of firing a burst. Measure the pace on the wire — a scratch WebSocket client timing
  frame arrivals and summing `pcmCount` — fps and samples/frame are the proof.
- **`Engine.Run(until)` stops at its last event, not at `until`.** The loop's deadline is exact (N ticks = N
  periods) but `MachineTime` trails by up to one event gap — the SM124's first tick read 448 888 of 448 896. A
  `check-host-loop`-style row asserts the loop's deadline and puts `MachineTime` *inside* the last tick; comparing
  it to `N × period` reads red on a correct machine.
- **`permessage-deflate` is one flag, and the API is not the one a search suggests.** ASP.NET's
  `WebSocketAcceptContext` carries `DangerousEnableCompression` and `ServerMaxWindowBits` — not a
  `WebSocketDeflateOptions` object (that type belongs to `System.Net.WebSockets.WebSocketCreationOptions`). Have
  the page report `ws.extensions` at hello and print the negotiation, or its absence, in one line
  (`design/host-layer.md` §3's claim is the socket's — assert it, never believe it).
- **A loop task's unobserved exception reads as a frozen page — and the guard must cover the *notify*, not just
  the tick.** A `Task` nobody awaits dies silently, and everything stops with it, with nothing on the console.
  Catch the tick's failure and print it, **and treat every other statement in the loop body as able to kill it
  too**: the publish step is the one that does — `foreach (Client client in clients.Values) client.FrameReady()`,
  where `Client.Dispose` disposes the `SemaphoreSlim` that `FrameReady` releases, so a page that closes between
  the enumeration and the `Release()` throws `ObjectDisposedException`, which escapes the `while`, escapes an
  outer `catch (OperationCanceledException)` and faults the task. Three guards, one rule — **the machine's loop
  never dies**: `FrameReady` answers nothing for a closed client (a disposed semaphore is not an error), each
  client's notification stands alone in its own `try`, and the loop **task is supervised** by a wrapper that
  prints the fault with its stack and restarts it after a short delay — any unguarded statement added later
  reintroduces the same silence.
- **The state a dead loop leaves, and how to name it in one command.** The shell keeps serving: the commands
  answer, `status` reads `power: on, paused: false`, and `frames` / `instructions` / `pictureFrame` are all 0
  while the canvas holds nothing. `/proc/<pid>/stat`'s `utime+stime` is **identical over 10 s** (0 CPU is the
  discriminator: a live loop wakes 50 times a second, a dead task wakes nothing) — and `power on` still answers
  *"the machine is already on"* because the refusal path reads `IsPoweredOn` without taking the gate, so a stuck
  machine refuses the one verb that would help. Prove the class before fixing it: inject the suspect exception
  into the parent tree (`throw new ObjectDisposedException(nameof(SemaphoreSlim))` in the notify), watch the page
  reach the reported state to the number, revert, then land the guard.
- **A shell that still answers text but whose numbers are frozen is a held gate, not a dead loop — dump it before
  restarting.** `status` and the other projections do not take `_gate`, so they answer while `frames`, `instructions`
  and `machineTime` sit at one value (one core at 100 %); every verb that does take the gate (`power off`, `reset`,
  `disk-insert`, `run-ticks`, `step-instruction`) waits for ever, which is why the owner reads "the buttons do
  nothing". The stack is the only evidence and a restart throws it away: install `dotnet-dump` into scratch, `collect
  -p <pid> --type Heap`, `clrstack -all -a` names the frame holding `Tick` (`Engine.DrainInstant` ← a chip's
  `MoveNext`); the  recipe and the field/ring reads are `references/diagnosing-a-stuck-host.md`. File the defect
  ticket from the dump's own field table before restarting on the same main — the guest path wedges it again until
  the fix lands; say so with the new token URL. **When the owner explicitly asks for a restart because the fix is
  still in flight (the wedge already has an open ticket), restart without holding for a dump** — and make the
  restart a currency check: `git fetch origin`, compare `HEAD` to `origin/main`; unchanged means kill the wedged
  pid (`kill` first; on a held gate SIGTERM does not land within a second, so follow with `kill -9 <pid>`),
  launch the same binary with `background=true` + `exec`, read the new token and hand the fresh URL (the old one
  answers 403); moved means rebuild first. Confirm the old process is gone by **exact pid** —
  `ps -o pid,stat,cmd -p <pid>` (no row = gone) — never by `pgrep -af TheST.Host`: the terminal tool runs the
  check through a wrapper bash whose own command line contains the pattern, so `pgrep` prints a gigantic
  self-match and can still list the pid a moment after SIGTERM, which reads like the shell survived.
- **A frozen page whose loop still ticks is a halted CPU, not a held gate.** When `LastFrameMs` is a few milliseconds,
  `FramesRun`/`MachineTime` climb and no thread waits on `_gate`, but `instructions` stops moving and `reset` does
  nothing, dump `MachineHost._machine.Cpu`: `_halted=true` (with `_stopped=false`) means the CPU's `Run()` returned
  on a halt — `ResetSequenceAsync` clears `_halted`, but the coroutine that would sample `_resetPending` is gone, so
  the reset latch sits unread (`_resetPending=1`) and the button is dead. Read `_busFaulted`, `_acknowledge` /
  `_acknowledgeLevel`, `_faultAddress` (`0xFFFFFFF0 | level << 1` is an interrupt-acknowledge cycle) and the SCU's
  `_mfpLevel`/`_resolvedLevel` against the MFP's all-zero `_pending/_enabled/_masked/_inService`;
  `references/diagnosing-a-stuck-host.md` has the field table and the two design faults it names (a faulted
  acknowledge that keeps `_busFaulted` set and so halts the spurious entry; a reset that drops the MFP latch without
  telling the SCU). The host process is healthy: **power off → power on in the page** makes a fresh machine and
  recovers the sitting without restarting the shell — tell the owner which verb is dead and which recovers.
- **The mailbox is a copy you own, sized from the picture and never from a typed number.** One RGBA frame is
  3 104 768 B (colour face 1024 × 758) or 1 989 120 B (mono face 896 × 555): two mailbox buffers, one consumer
  buffer and the encoder's sent copy, reused forever; `TryTake` copies into the caller's buffer so a socket
  write can be in flight while the machine draws, and answers **false when that buffer is shorter than the
  picture** — the pump's `continue` then leaves a page whose `frames` climb while `drawn 0`, `picture 0` and the
  console stays quiet (the pump's `byte[] buffer` held the old 840 × 284 raster's bytes). A picture-geometry
  change needs a grep for every fixed byte count in the pump/mailbox; "published climbs, page never paints,
  log quiet" is this size, not the socket. The encoder's sent copy moves only on `Commit`, so a failed write
  costs a late frame, not a lost one.
- **The mode is not the raster.** `FrameSnapshot.Raster` collapses low and medium into `Colour`, and the pointer's
  scale needs the low/medium bit (`$FF8260 & 3`): put a `mode` in the projections, never widen the raster.
- **`check-view`'s surface row walks the `View` namespace only**, so a new `Host/` or `Seam/` namespace changes no
  assertion count — 90/45 stay 90/45 only if nothing in `View/` moves. Changing `View/` counts as a projection
  change and needs the row re-read.
- **Adding a product project fails in `check-layers.sh` before anything else**: the graph, the TFM rule, the step
  title and `validate.sh`'s step text move in the same commit (and the solution is BOM'd — `dotnet sln add`
  silently misplaces the project; add the `Project(...)` and its configuration lines by hand if it does).
- **The chip's keyboard seam takes a make code, and the resolver's position *is* one.** `Controllers.Press(byte)`
  is looked up in `_cells`, which is keyed by **make code**; `Controllers.Scancode(int)` takes a matrix **cell**
  (the scan order — CTRL is cell 2 carrying make `$1D`), so routing a resolver answer through it lands on another
  key. A brief that calls `Scancode(position)` "the join" is wrong about the tree: pass the resolver's byte to
  `Press` untouched, as `--type` already does, and let the ring read witness it (the UK image's `a` comes back
  `$1E`, which is its scancode and no cell index).
- **A stuck key on the machine is TOS's repeat, and it is nearly always a break the seam never sent.**
  `KeyResolver` keys pending by the character code point (`SeamSession.Key` passes `Position: character`) and the
  page drops modifier keys, so a release whose character changed and a shifted host digit both leave a make (or
  `ShiftMake`) latched — the machine beeps at TOS's repeat rate (PCM: bursts every ~4 frames) and the next
  unshifted letter prints shifted. Reproduce with two seam `post`s before blaming the guest; depth in
  `references/handing-the-page-to-the-owner.md` §11.
- **A guest halt on a pointer read is triaged to the image's own bytes before it is called a machine defect.**
  An EmuTOS panic carries `opcode`, `addr`, `pc`, `basepage`/`text` and `Crash at text+offset`; **the `opcode` is
  the word at `pc - 2`** (an address-error frame saves the faulting instruction's address + 2, not the next
  instruction's), so the instruction to disassemble starts at `pc - 2` (`text+offset - 2` when the offset names
  the pc) — `pause` first, `debug-disasm` is a command, refused while running — and resolve the dereferenced
  pointer through `roms/emutos-1.4/etos256*.sym`. An app that walks `Kbdvbase` → `vkbderr` + `$1C` assumes TOS
  1.x's vector code; EmuTOS 1.4's `vkbderr` is a two-byte `rts`, so the chain lands on an odd address inside
  `_ascii_out` — an OS-compatibility limit, not a chip fault. **The split is the same read under the other OS**
  (`boot-image tos162-uk`): TOS 1.62's `Kbdvbase` answers `$00000E6E`, `vkbderr` `$E03D08`, the `+$1C` word
  `$0100` → `$E03E24` even → no fault. Every such difference goes into the register at
  `design/os-incompatibilities.md` (C1..C5, the dossiers, the hash-keyed per-image patch plan — patches on the
  media only, never a chip or an OS ROM). Depth in `references/handing-the-page-to-the-owner.md` §11.
- **A host ticket's witness can be the machine's own memory, and `InternalsVisibleTo` is how the harness gets
  it.** `TheST.Emulator.csproj`'s `<InternalsVisibleTo Include="validation-harness" />` lets a row read
  `host.Machine` — TOS's `_ikbdiorec` ring, `Cpu.PC`, `Controllers.PressedCells`, `CountsSpent` — while
  `MachineHost.Machine` stays `internal`, so no *shell* can name a `TheST.Machine` type and `check-layers.sh`'s
  row still passes. Two details make the read honest: type at the frame the boot's own row already fixes (the
  desktop's first frame, `_deskstart` from the image's `.sym`, plus twenty — G9's injection point), and walk the
  ring over `(tail, now]`, because TOS's store advances `tail` *then* writes (reading the old tail names the
  previous record). Prime the size and tail *before* the first character or the first frame's record is skipped.
- **The chip has a stick path per port, and the socket is a parameter.** `Controllers.Stick(port, up, down, left,
  right, trigger, instant)` queues `$FE`'s record for port 0 and `$FF`'s for port 1; port 0's four switches ride
  DR4's low nibble (the pins the mouse's quadrature uses, so they carry the pad only while the port is not
  scanned as a mouse), its trigger is DR2's bit 1, and its level is `$16`'s first data byte and `$17`'s high
  nibble. A pad in port 0 still displaces the mouse — no counts, no capture — but that is now the *socket's*
  rule, not a missing path: `CommandSet.HoldsPad(port)` answers per socket, `SeamEvent` carries `port` (absent
  means 1, so an older recording replays unmoved), and no selection unplugs its neighbour. When a `$FE` path is
  what you are adding, the header is a lookup in the same pass that reads `$FF` — never a second branch that can
  disagree with the first.
- **The frame carries three halves since #233/#255, and a pump may not read the machine beside it.**
  `FrameSurface` holds the picture's geometry, the block's `BlockEntries` (16-bit stereo, PCM) and the two
  drives' `DriveMotion` (a disk, a spindle, a track). `TryTake` fills both buffers from one publish and
  `Tick` refuses a block whose stamp is not the picture's (`NamesSameFrame`); a consumer that reads
  `host.Snapshot` or `Disk.Drive(i)` separately can see another instant — a doubled tone, a lost click.
  The frame message is **version 2** (`pcmCount` at byte 38, `HeaderBytes` 42, the PCM after the payload); a
  still screen is still a message (no rectangle, a full PCM), so a page that only sends on rectangles goes
  silent on an idle desktop.
- **A host-side sound is events on the seam, not a third frame version.** The drives' noise (#255) is text:
  `drive-sound` with `{drive, kind, tracks}`, sent after the frame by a per-connection `DriveSoundDetector`
  (transitions only — a page joining mid-seek must hear no insert). The page plays four WAVs from `ui/drive/`
  through its own gain node on the volume slider; the machine's samples are scaled only by the Emulator's
  `BlockResampler.Gain`, fed from `CommandSet.Volume` by the pump. Those four WAVs are Steem SSE's and are
  **GPLv3** in an Apache-2.0 repo — `NOTICE` says so, the way it does for EmuTOS's images.
- **The page's drive voices follow Steem's own buffer rules, not one `BufferSource` per event.** One voice per
  drive and sample: a new event **restarts** that voice (never layers a second copy — a recalibration arrives as
  4–8 `seek` events within 60 ms, and stacking one full-length 0.84 s `drive_seek.wav` each time is a loud
  parasite, not a rattle). `seek` is a *looping* voice per drive whose playback rate follows the distance
  (`1 + tracks/80`) and whose stop is scheduled ~6 ms a track after the last seek event, ended early by the next
  step's click; `startup`/`spin` play only when `drive-views` says the drive `present` — an empty drive's boot
  probe clicks, but there is no medium to spin up (`DriveSounds.setPresent` is fed from `showDrives`). Witness
  the voices from outside the page without listening: inject a wrapper of `AudioBufferSourceNode.prototype.start`
  and `.stop` before the page script runs (`Page.addScriptToEvaluateOnNewDocument`) logging `{duration, loop,
  rate, start, stop}`; then boot a game and assert the max concurrent `seek` voices is 1 and each lives tens of
  ms, not ~0.84 s repeated.
- **`Take` returns samples, not words.** `BlockResampler.Take` answers a count of stereo samples; a span built
  with it as a length in `short`s carries half a frame (`pcm 442` where 44 100 Hz means 884) and every
  harness row stays green, because the pump is the shell's. The browser's first frame message is the witness.
- **`TMPDIR=<a directory that must already exist>`, and shut the build server down after a failed run.**
  A gate with a `TMPDIR` that does not exist reds both build rows in `0.00 s` (`MSB4014`/`MSB4223`, "a node of
  the required type InProc could not be created") and then passes every check with the stale binaries; a
  failed run leaves the MSBuild server pointed at the old `TMPDIR`, so the next run fails the same way —
  `dotnet build-server shutdown` before the re-run.
- **The page's message handler swallows its own exceptions.** A `command`/`projection` callback that calls a
  symbol nobody defined (`#231` left `applyCommand` referenced but absent) throws inside the socket's `onmessage`,
  the pending entry is never resolved, and the symptom is "the button does nothing" with a clean console only if
  you are watching it. After touching the handler, drive one successful command of each kind and one projection
  and read the console — a `ReferenceError` there is silent by design, not by accident.
- **The drive's writes reach a file only if the host carries them.** No chip calls `IMediaStore` (`#234`'s
  finding): `DiskDrive.WriteSector` replaces the medium's bytes and nothing else, so a store's file stays stale
  until someone diffs the medium against the source. The bridge that works is boundary-time — `Sync(media)` +
  `Flush()` on eject, on a swap and on the console's shutdown — because the Machine must not learn a file
  exists and a per-write callback from a chip is exactly that. `check-write`'s RAM-to-RAM round trip cannot see
  the gap; a row that reads the *file* back can. **And one entry is held by one drive:** a second insert of the
  same file gives one file two stores, each flushing its own copy, so the last one to leave wins — refuse the
  second insert by name in the verb and list that entry disabled in the page's selector.
- **The FDC's side select is active low, and a write's port-B value is what picks the side** (`Chips/Disk.cs`:
  `(port & 0x01) == 0` is side 1). A host row that drives a `$A0` write with `$BC` lands on **side 1** while
  `mediaVersion` and `WriteSectors` both look right — the RAM-to-RAM bench passes either way. `$BD` is side 0.
  Read the side back from the medium (`media.GetTrack(0, 0)`'s payload) before believing a write row.
  The two drive selects are the same register's bits 1 and 2, also active low (`(port & 0x02) == 0` → A,
  `(port & 0x04) == 0` → B, `_fdc.SelectDrive(selected >= 0)`): a boot that lights drive B first is the
  **guest's own probe order**, never the machine's decode.
- **The page's sound is a jitter-buffer ring the audio thread owns, its depth in output samples, held at half
  fill by a small rate servo.** Three nominal frames plus one device quantum — 3 × 960 + 128 = **3 008** output
  samples at 48 000 Hz, 3 × 882 + 128 = **2 774** at 44 100 — never the block's 5 008 entries (250 kHz entries;
  sized from them it would be five frames of latency, ADR 0018 §1 allows one). The first version was one frame
  plus a quantum (1 088 / 1 010, 2.6 ms of jitter headroom) and a live page read thousands of underruns and
  overruns an hour: a browser delivers frames with millisecond jitter, the host's timer drifts from the
  device's clock, and every oldest-drop is a click in the waveform — which is why sampled PSG level-DAC music
  (loud, dense, DC-biased) turns into a loud parasite while tone channels only crackle. So: depth three frames
  + quantum, target fill half the depth, and the worklet reads through a **fractional cursor** (linear
  interpolation between two samples) advancing by `1 + clamp(fill − target) × 10⁻⁵`, clamped to ±0.1 % —
  clock recovery in the analog tail, under two cents of pitch. A frame pushed at once makes the fill sawtooth
  by one frame around the target, leaving about a frame of headroom at either wall. A starved quantum is zeros
  plus one counted underrun — never a wait — and a full ring drops its oldest, counts the overrun and keeps
  the samples it had not played yet. The worklet posts its own counters back so the status bar draws a number
  the audio thread measured, not one the page worked out. `PcmRing` in the Emulator states the rule and
  `check-audio` grades it (both depths; a 60 s run at −500 / 0 / +500 ppm keeping the fill 512 samples from
  either wall with no drop). **The PCM is handed over before the blit**: the ring is the page's one deadline,
  and `putImageData` of a full raster is milliseconds it would otherwise spend starving.
- **Crackle on every sound is measured on the wire and in the status bar before anything else is suspected.**
  The owner's `audio N underrun(s) · ring N/depth · M overrun(s)` is the worklet's own reading: thousands of
  each means delivery pace or ring sizing, not the machine. Time the Host's frame arrivals with a scratch
  WebSocket to `/seam` (per-frame arrival `t` and `pcmCount`): fps below the raster's rate and samples/s below
  the context rate name a pacing defect; then confirm on the real page with the status bar — a headless
  Chromium runs the audio context at 44 100 and reads the same counters — not by listening.
- **A count is not a span, and the shell is where the two get confused.** A resampler's bulk read answers
  *output samples* (two words each) while a message's `pcmCount` counts samples: a span built from a returned
  count carries half a frame (the wire says 442 where 44 100 Hz means 884) and **every harness row stays
  green**, because the pump is the shell's and no row owns it. When a numeric hand-off crosses a unit boundary
  inside the shell, read the page's first few messages before believing any size (recipe in the reference).
- **A clock's row runs many periods against the cumulative count, not one period against a formula.** One
  block's produced count is right by construction; a per-boundary loss — a carried phase clamped at zero, worth
  a half-sample a frame, 108 samples a minute at 48 000 Hz — shows only as produced ≠ the device's own
  cumulative count over thousands of frames. Write the row as N frames against `n × frameTicks × rate /
  32 000 000` and assert a 1 kHz square's zero-crossing period beside it: the count proves the rate, the
  crossings prove the pitch.

- **A start-up input with four choices is a catalogue and a projection, not a flag (#295).** The boot image was the
  shell's `--image`; the page now offers EmuTOS and TOS 1.62 in two languages each, and the shape that works is:
  one `images` projection (`{current, images[{id, os, version, language, available, reason}]}`), one verb
  (`boot-image <id>`, refused while the machine is on — *"a start-up input — chosen while the machine is off"* —
  refused by name for an unknown id, refused **with its reason** for a file the shell could not vouch for), and the
  page's `<select>` built from the projection, `disabled` while `state !== 'off'` on the same `status` projection the
  tube's uses. Three details make it honest: **an entry the shell cannot vouch for is listed `disabled` with its
  reason in the `title`** (a missing option reads as a missing feature, and the owner's question is "why can I not
  pick TOS"); `current` is the id the next `power on` boots, so a reload shows the machine's own image rather than
  the first in the list; and the list is rebuilt only on a signature of `id/available/reason` while the value is
  left alone under focus, or a projection that re-answers undoes the choice being read. The verifier must be the
  gate's own — the harness's `TosImage` moved into `TheST.Emulator/Media` for exactly this — and the portable
  boundary applies to it: **ADR 0014's falsifier greps `src` for the words `Ram|Rom|MachineBytes` and excludes
  `tools/`, so a property named `Rom` is legal in the harness and a violation the moment it moves down a layer** —
  it is `Bytes` now, which is what it holds.
- **A start-up input the shell does not remember is one the owner loses.** `--tos-dir DIR` is read per start only
  — no default, no remembered path — so a fresh shell lists TOS 1.62 `disabled` with "no --tos-dir was given" in
  its title while the images sit untouched in the cache he put them in. Decide with him whether the shell
  defaults to a known cache directory or remembers the last flag; the disabled-with-reason sentence stays either
  way. **Owner's standing instruction: whenever a test shell is launched on this host, pass
  `--tos-dir /opt/data/cache/tos162-owner`** so TOS 1.62 stays selectable without him asking again.
- **A chip that answers a byte read with the whole word needs the lane selected at the SCU boundary — a
  guest's busy-wait finds any lane mistake.** The blitter's read mux drives the whole word for either strobe
  (`design/blitter.md` §2), and the SCU handed it to the CPU's byte load, which takes the low lane: `tas
  $FF8A3C` (EmuTOS `vdi_raster.c`'s blit wait) read the SKEW byte at `$FF8A3D`, whose FXSR bit (`$C0` in the
  AES's Cancel-repaint blit) read as BUSY → N=1 for ever. Fix: SCU picks the lane from `address & 1` (even =
  high half = status byte) and hands the byte to the CPU in the low lane. A chip-level check that reads the
  even lane off the word passes while the CPU path loops — add a guest-path row (`move.b $FF8A3C`), red first
  (`$0085` vs `$0005`). Hatari (`ioMemTabST.c` SIZE_BYTE per byte register) and Steem SSE (`ior.cpp` case 0x1e
  + `io_read_b` HI on even) both take the lane by address bit; land such fixes as a fold-moving change
  (quote old/new colour+mono pairs and ask the owner's blessing; the guest now really waits on BUSY).
- **`Machine.PeekByte` reads RAM, so a row about a ROM boots must read the ROM store.** `Machine.cs`'s peek is
  `Ram.MachineBytes[address & 0xFFFFF]`: at `$E00000` it answers the boot's own shadow (measured
  `602e0206 00e00030 00e00664…` where the file has `…00000000 0084c4`) and zeroes from `$E04000` up. That is a
  trap shaped to pass — the first four bytes of EmuTOS's two images are identical (`602e0206`) and so are TOS's
  (`602e0162`), so a four-byte peek looks like proof. Compare the whole file against `Machine.Rom.Bytes` (what
  `PowerOn` loaded), and if the witness needs a region where two images of one build differ, **compute it from
  the files** rather than writing an offset down (234 765 bytes differ; the first is `$E00016`).
- **A manifest names bare file names and can sit one level above its images.** `roms/emutos-1.4-manifest.json`
  describes files that live in `roms/emutos-1.4/`, so `Path.Combine(manifestDirectory, file)` names a file that is
  not there and the refusal says so — look in the manifest's directory and then one level down.
- **A page row is witnessed in a real browser, and the file picker is one CDP call:** `DOM.setFileInputFiles`
  on the input's `nodeId` (`DOM.getDocument` → `DOM.querySelector`) drives the upload loop end to end — a
  720 KiB image in fifteen acks — and a `<select>`'s `value` + a dispatched `change` event runs the verbs. Then
  reload the page *and* restart the shell on the same `--store` and read the listing: that pair is the only
  witness that a store survives a session.
- **A device list on the page is built from the host's enumerations, and the seam's answer is the authority.**
  A port selector is `navigator.getGamepads()` (live, by name) — not a fixed option list — and every refresh
  re-reads the verb's answer: each socket holds a pad of its own, so the only coupling left is **physical** — one
  device cannot be in two sockets — and that is the page's own list arithmetic over the socket's choice, not a
  seam rule to re-invent per panel. The option's `value` stays the verb's own word (`joystick`, `mouse`, `none`)
  so nothing on the wire changes. **A synthetic `gamepadconnected` cannot carry a fabricated pad**: `new
  GamepadEvent(type, {gamepad})` throws `TypeError: Failed to convert value to 'Gamepad'` for a plain object, so
  override `navigator.getGamepads` in the injected script, dispatch a plain `Event('gamepadconnected')` (the
  page's handler only re-enumerates, which is what it should do anyway), and then **drive the pad by assigning the
  returned object's `axes`/`buttons`** — the poller reads them each animation frame, so a stick post follows from
  the assignment with no event at all, which is the cheapest way to witness a two-pad poll. **A newly detected
  pad binds to port 1 by itself**: port 1's default is `none` and port 0's the mouse, so the page keeps a set of
  pad indices it has already answered for and, for a fresh index with port 1 not already `joystick`, sets its
  binding and sends `port1 joystick` (re-sent when the socket opens if the pad was already exposed at load).
  Only a fresh index is bound — a `none` the owner chose deliberately stays, and a second pad is listed for
  port 0 rather than displacing the first; the seam's answer still draws both lists.
- **The look's own instruments (#235) are the DOM, a colour census and the props, and four of their readings
  are traps.** `getImageData` over `#screen` and a per-colour tally is the sharpest picture witness there is
  (the GEM desktop is exactly three colours in fixed counts: 298 128 / 110 808 / 8 064 of 750 × 556, stable
  across reloads and restarts) — it says "the same face" without an eye. But: **`Input.dispatchMouseEvent`
  times out at ~5 s on a page streaming a raster** while the event still lands (read the `post` stash after the
  timeout; do not re-send); the `waiting for the machine…` line is `display: none`, so `innerText` still
  returns it — read `getComputedStyle(...).display`; a drive `<select>`'s option **value is the store's id**, its
  label is the name, so setting `value` to the file's name mounts nothing and reports nothing; and **the audio unlock is a one-shot `pointerdown`/`keydown` listener: a synthetic dispatched `PointerEvent`
  runs `startAudio`, creates a `suspended` `AudioContext` and removes the listener, so the worklet never runs and
  every later real click does nothing** — reload the page and make the first gesture a real CDP
  `Input.dispatchMouseEvent` click; the context then resumes and the status bar shows real counters (the wire's
  `pcmCount` 962 → 884 at 44 100 stays the rate witness). The pointer moves the machine's arrow by sending `dx/dy` through the page's own
  `pointerenter`/`pointermove` path, not by absolute coordinates. Two CDP details cost a call each:
  `Page.captureScreenshot`'s `scale` belongs **inside** `clip` (a top-level `scale=` is rejected as an invalid
  `params.clip.scale`), and a clip outside the viewport answers a **black** image unless
  `captureBeyondViewport=True` — a black crop is the clip, not the page.
- **One size bound cannot serve several formats.** `SpoolStore.MaxImageBytes` is the *sector geometry table's*
  max (84 × 2 × 18 × 512 = 1 548 288), and the upload's first chunk is refused against it before anything reads
  the header — so a real Pasti `.stx` (1.85 MB, it carries per-sector timing) never reaches the loader:
  `upload: … bytes is more than any image the loader takes`. Pick the bound from the format the header names,
  and answer the same bound in `store`'s projection so the page does not pre-refuse what the seam would take.
  The tell that the bound is a *pre-check* and not the reader: a header-only STX of 1.5 MB is accepted.
  **And the sniff needs a head:** a first chunk shorter than the longest magic names nothing yet, so it must
  fall back to the outermost ceiling rather than the raw table's — which makes a negative row whose chunk is
  one byte long go green by accepting everything. Give the refused fixture a header-long first chunk (512
  bytes of a `.st`), and bound each container from its own reader's limits with the arithmetic in the
  comment, so a legitimate Pasti image bigger than any raw sector image still passes.
- **A write-back costs a content-addressed `.msa` its name (#253).** `MediaStore.Flush` re-encodes an MSA whole,
  so after any guest write the file's bytes (and sha256) differ from the id it is named by, and a shell
  restarted on that store lists it as `<old hash>.msa` with the new hash as its value. A clean mount/eject is
  byte-identical; only a written disk moves. Do not read that listing as a store defect without first checking
  whether the guest wrote. **The store's invariant is "a file's name is the hash of its bytes", so the fix is a
  rename and not a new name:** the seam's `IMediaStore.Refile` hook (a `Func<string, string?>`, default `null`)
  is applied *after* `Flush()`, renames the flushed file to the hash of what it now holds and re-keys the
  sidecar entry — the store stays content-addressed and the guest's disk is still one entry. `SourcePath` keeps
  the path the user supplied and is set once, at mount: a null hook means "leave the user's own file alone",
  which is the default for a path that was never the store's to rename.

- **A correct page can show the owner's "broken" desktop, and the census cannot tell them apart (#315).** The GEM
  desktop is drawn in two beats: the pattern first (the green dither), the menu bar and the three icons hundreds
  of frames later — so `#ffffff 294 896 · #00ff00 120 536 · #000000 1 568` appears on a **correct** page for ~500
  frames, and the finished face reads `298 128 · 110 808 · 8 064`. A colour census is not a fault witness; the
  digest of the offscreen buffer at one instant is.
- **A reload is a same-instant measurement only on a static machine (#315).** Three digests (the page's, a
  reload, a second reload) are comparable when `status.cpu` reads `stopped` — the guest's own STOP with the
  desktop idle. With `cpu running` the guest may finish a draw between two of them and the comparison proves
  nothing.
- **`hello` is a resync since #315, and it is the page's only way back.** The encoder's sent copy is what makes a
  skipped message unrecoverable: a page that could not paint one is a patch-on-a-stale-base for ever, and no
  server counter can see it. The page says `hello` again on the same socket (one request outstanding), the seam
  resyncs **that connection's** encoder, and the next message is one rect over the raster. The instrument that
  answers the question from outside is `window.theStCanvas()` — the frame last drawn, an FNV-1a digest of the
  *offscreen* buffer, and the painted/skipped counts.
- **Separate "the page painted what it got" from "the page got the picture" with a second model.** Wrap
  `WebSocket.prototype.addEventListener` before the page's script runs and apply each message's rectangles to
  your own buffer: equality with the page's own digest is *expected*, and it is what rules the paint out and
  leaves delivery and the machine in play.
- **Read the picture's digest beside `status.frames` and `status.instructions`.** A frozen digest while
  `instructions` climb is the guest running with a picture that no longer changes (a boot that never reaches
  the desktop, a click that stops the redraw): two different reports, one reading. `cpu` toggling
  `stopped`/`running` on an idle desktop is the guest's own STOP, not a fault, and the drive lens is `motorOn`
  (selected), never a read. When `cpu` stays `running` and the instruction count keeps climbing while the
  picture does not move, the guest is **busy-waiting** — reproduce it in the harness with `--ring` and
  `--probe-every` and read the loop (`tas`/`btst` on a device status byte is the common shape); that is a
  machine chip bug, not the page, and the page's cells only point at it.
- **A repair is graded by forcing the fault.** `new ImageData` patched to throw once reproduces the exact state
  no natural run produces on demand (the PCM handed to the worklet, the pixels refused); read the cure as one
  extra 954 240-byte full raster plus the digest returning to the machine's — compared against two reloads of
  the same static machine.
- **In `browser_exec`, never name a Python variable `recorder`.** The harness's own `recorder` object lives in
  the exec'd globals; shadowing it kills the next `cdp(...)` with `'str' object has no attribute 'observe'`.

- **A projection answers only what exists: with `power: "off"` there is no part, so `status.cpu` must be
  absent.** The projection wrote the part's word (`running`) beside `power: "off"` and the page's
  `status.cpu ?? 'running'` fallback then printed `cpu running` under an `OFF` badge. Omit the key when the
  machine is off and let the cell say only what the machine can answer; `paused` keeps the part's own word,
  because a paused CPU is still `running`.

- **The status bar's wrap is a structure, not a digit count (#322).** A `flex-wrap: wrap` bar crosses the line whenever any cell grows — on the base page it already read 59 px at 3.5 M instructions because `#status-frame` had grown to 311 px, not only at eight digits on the track cell. Keep one `nowrap` line and give the counter cells `min-width: 0; overflow: hidden; text-overflow: ellipsis`; the track cell (whose tail `cpu running/stopped` is #254's liveness answer) stays `flex: 0 0 auto`, and spread the abbreviated count (`12.8 M instructions`, exact value stays in `status.instructions`) over it.
- **A state word over a live picture is a centred card, not a full-bleed overlay (#323).** Style `#waiting` itself at `left/top: 50%` with `translate(-50%, -50%)`, `background: var(--panel)`, `border: 1px solid var(--line)`, `color: var(--ink)` and `pointer-events: none`; add `#waiting:empty { display: none }` so the empty div shows no empty card before the first status. `getComputedStyle(#waiting).backgroundColor` is then non-transparent over the dither, and the picture stays underneath.
- **A projection answers only what exists: with `power: "off"` there is no part, so `status.cpu` must be absent (#324).** Write the key only while the machine is powered on; the page's `status.cpu ?? 'running'` fallback then invents a CPU under an OFF badge. A page reading of `frame 0 · 0 instructions` (no `cpu` word) and a `check-seam` row asserting no `cpu` key off beside the on-state row are the two halves of the witness.
- **Fitting the page fractionally moves the pointer's scale with it (#321).** The geometry projection keeps its integer device zoom; the page CSS-scales the canvas as a whole (exact integer multiple -> `pixelated`, a fractional fit -> filtered `auto`). That makes one CSS pixel `1 / fit` host pixels: divide `movementX/Y` by the fitted scale in the page and carry the fractional host pixels across events before the seam's `PointerAccumulator` divides by the mode's scale; rounding each event loses motion. Measure the chrome with `getBoundingClientRect` — the bars, drives and keyboard carry CSS `zoom: var(--ui-scale)`, so `offsetWidth/Height` is not the visual size at 125 %. The page fits by a viewport-height flex body, toggles `drives-below` when the device width plus the column does not fit (the aside becomes a row, both drives on one line), and auto-collapses the keyboard when the window cannot hold the device height with it open (the toggle sets `keyboardAuto = false`); subtract the main padding and the 1 px frame border or the floor overflows.
- **A live action readout needs a latch in the sample's owner, not a faster poll (#319).** Keep `activity` the instantaneous word (the sound detector's input) and add `latchedActivity` computed from the drive's `LastActivity`/`LastActivityTick` against one revolution (6 400 000 ticks), `idle` when the motor is off. `RD` is passive, so a read is the controller's mark: `Floppy.ReadSector` calls `IDiskDrive.Reading(dataStart, dataEnd)` and the interface supplies a default no-op so seam doubles ignore it. `DriveSnapshot`/`DriveSample` gain the two fields (optional defaults avoid touching literal fixtures); the page replaces the `.disk` label with the full status (`disk · track 0 · sector 3 · reading`).

- **A headless browser's default viewport is tiny, and the page's CSS fit then makes a correct picture look absent.**
  The page sets `canvas.style.width` from the available area, so a 760 × 316 viewport shrinks an 840 × 688
  canvas to ~8 px and a screenshot reads blank or clipped while `window.theStCanvas()` shows `drawn` climbing.
  Set a large viewport before loading (`cdp('Emulation.setDeviceMetricsOverride', width=1500, height=1150,
  deviceScaleFactor=1, mobile=False)`), reload, and judge the picture by `getImageData` on a row (first/last
  non-black column, a few samples) rather than by the screenshot: CSS scaling makes an eye read clipping the
  canvas data does not have.

## The wire, as it landed (#231; version 2 with the sound)

One binary frame message, little-endian, **version 2**: `"TSTF" | u16 version | u8 raster | u8 flags | u16 columns |
u16 rows | u32 frame | i64 firstTick | f64 frameMs | u16 rectCount | u32 payloadLength | u32 pcmCount | rects
(u16 x, y, w, h) | payload | pcm (2 × pcmCount 16-bit words)`, where each rect's pixels are `w × h × 4` bytes
row-major with **no padding** (one rect is one `ImageData`) and the PCM is interleaved stereo at the message's
end. The header is 42 bytes, `pcmCount` is in **output samples** (a stereo pair each), and two states are real:
`pcmCount = 0` (no sound for this frame) and a message with **no rectangle and a full PCM** — a still screen with
a running machine, which used to send nothing at all. The page refuses any version but its own, so a v1 header is
refused by version and never guessed at. Text messages: `hello`, `welcome`, `post`, `post-ack`, `projection`, `projection-answer`, `command`,
`command-answer`, `error`; answers carry their value as JSON **text**, so a new panel never touches the transport
(ADR 0020 §3's falsifier). Both are written into `design/host-layer.md` §2.1 and §3.1.

## Handing the page to the owner, and grading what he reports

The campaign's last mile is the owner opening the page in his own browser and reporting what he sees; that loop
runs several rounds, and each round's output is tickets, not prose. **Depth: `references/handing-the-page-to-the-owner.md`**
— the nine steps and their traps: proving the URL from his side, probing on a second port, measuring the machine
and the page separately, one screen per state, no host cursor, triage by magic bytes, the chrome's one scale, the
bar as a state (and a verb that must not start the machine), and the one-ticket-per-finding shape. Its §11 drives a
probe shell over the raw seam without a browser: the protocol's traps (`arg`, int-only posts, the 42-byte frame
header, PCM peak as a sound witness), launching a PRG from the GEM desktop with pointer posts, splitting the
guest's screen memory (`_v_bas_ad` = `$00044E`) from the paint, the `$00359A` blitter A/B, and the guest-panic triage (panic numbers, `text+offset`, the image's `.sym`), and the two keystroke signatures
(`scripts/seam-probe.py` is the ready-made client for all of it).

**A round of his reports is measured before it is briefed** — reproduce each one, write a reproduced /
not-reproduced / partial table with its readings, then the suspects cheapest-first; filing the tickets is the
next session's step 1, not a fix this session owes. When his word is what closes a ticket (the look, the taste),
what the record owes him is an **ask**: the questions he can answer in one word, each naming the ticket it
decides (the `the-st-handoffs` skill's range-brief reference has the shape).

needed. **When the owner asks to test himself, the server up and the URL in the reply come first; the sitting
ticket is one cheap check beside the build, never a gate before it.** Run the tracker lookup
(`gh issue list --state open --search 'owner sitting OR owner look'`, with `GH_TOKEN` taken from the clone's
origin URL) in parallel with the build and cite an existing open sitting ticket by number; create one
(`Part of #217`, naming what the sitting covers: boot to playfield, input, sound, disks, picture) only when
none is open. The owner-look ticket is a single round (its gate is "the sitting happened and its result is
written down"), closed with that round's findings, so a standing one usually exists. Do not let bookkeeping
delay the URL and do not narrate the steps: the reply is the URL, the build hash, and the ticket number.
Findings from the sitting become their own tickets filed against it.
- **Feedback that arrives in turns with "do nothing until I tell you" is absorbed, not filed.** He may sit at the page and send items one by one ahead of a go-ahead: acknowledge each in one line with what it affects, keep his shell serving and never touch his page, and file tickets / change code only when he says so (then: one ticket per finding, fix, gate, re-serve with the fresh token URL).
- **The host's default window is the `Display` rectangle centred with equal borders — never the raw `Standard` crop.** `ScreenGeometry.DefaultCrop` grows `Display` by the smaller border `Standard` offers on each axis (`2 × border + picture`, clamped to the face): colour 752 × 674 at (56, 58) — 56 columns and 94.5 rows of border a side — and mono 672 × 521 at (0, 34) — 16 columns and 38.7 rows. `MonitorView.Standard` is asymmetric (colour 56 columns left against 144 right, mono 16 against 80) and leaves the picture left-shifted with a large right/bottom border; the three named views stay the table's crops, not the host default. An owner report of "too much border" or "not centred" is this rule, not a taste call.
- **An aspect-ratio report is measured in face cells before anything changes.** The tube's pixel geometry is physical: a medium-resolution pixel is 1 face column (16 MHz over the same 40 µs window) against low res's 4 ticks = 2 columns, so GEM's 8 × 8 cells are 8 cols × 19.4 rows and look narrow by hardware; a 256-pixel-wide game (centred in a 320-px screen) reads 256 : 200 in cells by its own design, not the host's. Confirm against a reference emulator's screenshot and the design's mapping (§6.2/§6.3); if the picture is faithful, file the measured "not a defect — owner's ruling asked" ticket with the numbers and do not distort the model. A host-side aspect override (stretch pixels to square) is his ruling, never a session's default.
- **Measure the committed face with `boot --frame-out`; drive a booted game through the Host, not `boot --type`.** `--frame-out PATH` writes a P6 PPM of the tube face — 1024 × 758 colour or 896 × 555 mono — so a crop question is answered by a bounding box in face cells (canvas px ÷ CSS scale, + the window offset = face columns). `--type` only fires once the GEM desktop frame exists (`type_frame=never` for a floppy-booted game), so scripted keys into a game go through a probe shell on a second port: `power off` → `disk-insert 0:<handle>` → `power on`, then a seam `post` of `key-down`/`key-up`.
- **Serve the current `main` build and hand him the store he already has.** `git fetch origin` and compare
  `git rev-parse HEAD` with `git rev-parse origin/main`: when the shared clone `/opt/data/the-st` is already at
  the tip and clean, build the Release `TheST.Host` in place
  (`dotnet build src/TheST.Host/TheST.Host.csproj -c Release` — it also copies the current `ui/` beside the
  binary); only when it lags `origin/main` build/run from a worktree at `origin/main`. Always pass
  `--store /opt/data/the-st/store` so the disks he uploaded in earlier rounds are listed in the page and his new
  uploads land in the same canonical spool, alongside the standing `--tos-dir /opt/data/cache/tos162-owner`.
  The shell's console prints the fresh token and both `open http://…/?token=…` lines at start — read them from
  the `process_manage` poll.
- **Prove the URL from his side before handing it over** — `powershell.exe … Invoke-WebRequest` through
  `device="user"`: the bare address **403**, the token URL **200**. Then prove the served page is *this* build:
  read the script `index.html` names (`<script type="module" src="main.js">`) and fetch that path with the
  token — `curl '…/main.js?token=…' | grep -c <the new symbol>`. The `ui/` prefix is the *source tree's* path and
  not the URL's, so `/ui/main.js` answers nothing and reads exactly like a page that was never rebuilt; and
  every static file needs the token, so a fetch without it is the 403 line, not a missing file. **When
  `device="user"` is unavailable or refused** (the app's own "Execution on this computer" switch is off),
  prove what the agent side can — bare URL 403, token URL 200, the `<meta name="the-st-ui">` hash out of the
  HTML, and `/main.js?v=<hash>&token=…` sha256 equal to `sha256sum src/TheST.Host/bin/Release/net11.0/ui/main.js`
  — hand over the URL, and say in one line that the Windows-side probe was not run and which switch re-enables
  it. Do not report the page as unverified because only one side of the proof exists.
- **Keep his host on 8080 and probe on another port** (`--port 8081 --store /tmp/<probe>`): his page is his session.
  Never drive his live shell from your own browser probe — even a power cycle or a `boot-image` change from your
  tab is his machine's state and he is watching that page; and after any rebuild of `TheST.Host`, restart with
  the fresh build and hand him the new token URL.
- **When he says a verb "has no effect", read `#status-disk` / `#status-track` / `#status-frame` and the canvas'
  colour census before and after the click**: the verbs usually work and the page is mute.
- **The page's own cells are a machine instrument, and toggling one input beats writing a probe.** A report about
  the machine (a disk that is not found, a game that does not boot, a screen that smears after a dialog) is
  reproduced in minutes by driving the page and diffing `status.cpu` and `status.instructions` across **one
  changed input**: the same machine read `frame 15548 · 143212360 instructions · cpu running` with no disk and
  `frame 1303 · 7689151 instructions · cpu stopped` with one mounted, which names the defect (the guest executed
  `STOP` and nothing woke it) before any harness exists for the scenario. `status.cpu` is the part's answer
  (#254), so `stopped` and a frozen picture mean different things — and the harness may have **no door** for the
  case at all (no `--drive`: a mounted medium is not something `boot` can do today), which is the ticket's first
  deliverable rather than a reason to wait.
- **A report that needs a dialog or a double click reproduces in the harness only with the AES's clock.**
  `boot --click X Y` holds the first press 34 frames and releases at +40 (~680 ms), outside the AES's
  double-click window (`gl_dclick` = `ev_dclick(3)` = 220 ms = 44 ticks ≈ 11 frames at 50 Hz), so its second
  press at +46 never forms a double click and the run shows only the single-click (select) path. Inside the
  window: down at `clickFrame+6`, up at `+10`, down at `+12`, up at `+16`. A dialog that must be dismissed needs a
  second scripted click — walk the pointer to the button (`Controllers.Move(dx,dy,…)` counts 1:1 on the 320×200
  screen; `--screen-out` is 32 000 bytes at `$F8000`, render it to see the alert's Cancel near (120,125)), press,
  release; a throwaway env-driven click in `BootCommand` is fine for the diagnosis, revert it before committing.
- **The owner's product rulings, which the page carries as rules and not as local choices.** A key cap prints the
  **host** key only when it differs from the Atari's (an identical pair prints one legend); the keyboard panel
  follows the **operating system chosen on the bar**, which means the shell re-picks the table when
  `images.current` changes — it is read once at start-up today, so a French image leaves an AZERTY guest with a
  QWERTY panel; a disk insert/eject is a **mechanical action**, allowed with the machine on *or* off (a disk is
  inserted before power-on precisely to boot from it), **and any time whatever the drive's own status too** — a
  selector that disables the option for a disk the other drive holds, or a verb that refuses it (one file, one
  store), breaks that rule: the host moves the disk (flush and empty the other drive) in the same command,
  keeps the one-store invariant, and the page disables nothing (and `insertedIn`, read from `StorePathOf` while
  `PowerOff` keeps the media, must flip with the move and drop on eject or a signature-deduped select keeps a
  stale option); and where the **browser** needs a gesture the page says so
  in words (Chrome exposes a gamepad only after a button press inside the document, and an empty list reads as
  "no pad"), exactly as it says why a choice the machine cannot honour exists (one pad, one stick path). A UI
  that omits either sentence sends him back with the same report.
- **Every state the machine can be in needs its own screen** (off = the waiting line and no picture, paused = a
  word, running = the picture). **A word drawn over the machine's own picture needs a surface of its own** —
  12 px `var(--dim)` on the green dither cannot be read, and the off state hides the defect because `blank()`
  clears the canvas first; hide `#screen` to tell a missing overlay from an illegible one.
- **The page draws no cursor of its own over the display** — `cursor: none` while capturing; the raster's arrow is
  the cursor.
- **The pointer must be *locked*, not merely captured** — capture that begins only on `pointerenter` never fires
  for a page that loads with the cursor already inside (reload, refresh, a power cycle), and without the Pointer
  Lock API the host's cursor leaves the canvas after half a diagonal, so the guest's arrow can never reach the
  bottom half. Lock on the first click, `Escape` releases, a lost lock ends capture, and capture also arms on
  `pointerdown`/`pointermove` over the canvas (the arming rule and the lock are two different jobs). **Gate
  the `pointerdown` arm on the machine's state as well as `arm()`**: a `showStatus` that releases capture when
  off or paused while the `pointerdown` handler still calls `setCapture(true)` + `lockPointer()` leaves one
  click on the picture while the machine is off holding the pointer — cursor hidden, the selects
  unreachable until Escape. **A refused
  lock must not un-arm capture**: Chrome answers `WrongDocumentError` ("The root document of this element is not
  valid for pointer lock") for a hidden document, and clearing the capture state on that rejection loses the
  pointer the page already had. `pointerlockchange` is the authority; `pointerlockerror` changes nothing.
- **The picture's zoom is per mode** — a mono pixel is Z × Z against low res's 2Z × 2Z, so one `Z` for every mode
  makes the SM124's 640 × 400 half size. Mono's Z is the largest **even** integer, never below 2 (1344 × 832 where
  colour is 750 × 556; 2688 × 1664 at 4K), and the floor of 2 is the one place the device may overflow the page's
  claimed drawing area — say so in the row instead of hiding it. **The page's layout, not the geometry, answers
  that overflow**: a 1 344 × 832 canvas in a 1 280 px window scrolls sideways and clips the drive panels unless
  the panel column wraps under the picture — the geometry is never shrunk to fit a window. The pointer's table
  follows for free: mono at Z 2 is 2 host pixels a count, the low-res cell at Z 1.
- **A page loop stops on the machine's state, not on an event** — a loop that waits for `motor-off` outlives a
  machine that is powered off, because a dead machine publishes no frames to compute the edge from. `silence()`
  (every spin stopped, gain 0) on `power !== 'on'`, a closed socket and a second without a frame; `wake()` restores
  the gain and resumes nothing; an event arriving while silent starts nothing — one boolean, so a 500 ms poll
  cannot flap the audio graph. The machine's half (a powered-off `Tick` publishes no frame, and a frame is the
  only thing that carries a block) belongs in `check-host-loop`, not in `check-drive-sound`, whose header says
  "no machine, no clock, no image".
- **An indicator lamp follows the pin, not a derived hint, and its colour is one table.** The case's drive
  lens is wired to the spindle: light it from `drive-views.drives[].motorOn`, never from `activity`, which is
  the recent-access hint the sound uses — a lamp lit by it blinks on seeks the motor is not part of. The page
  decides a *state* and nothing else (`classList.toggle('on', …)`), and the colours live as one `:root` table in
  `style.css` (green power, the drive lens's colour, dark off) so a cell the owner confirms from a case photo is
  one line. A colour invented by the page is a claim nobody measured: land the mechanism, leave  the cell with a
  comment naming it as his, and say so in the record — the page's drawing has no headless row, so the witness is
  the projection's claim (the field is set at the edge the sound's detector hears) plus his look. **When he
  supplies the photo, measure it instead of matching it by eye:** crop each lens and tally its saturated pixels
  (PIL is enough) — a lit LED clips in a phone photo, so the core alone paints the lens white-yellow while the
  upper quartile, mixed with the beige case, paints it olive; the value that reads like the case is the midpoint
  of the two, and both measurements go in the comment beside the chosen hex so the cell is auditable and
  re-derivable. Identify the machine from model-specific keys (the STE's Help/Undo keys, two slot lenses on the
  front lip) rather than from the badge's lettering, and take his word for the model: a wrong identification
  reaches the commit message and the record, and the commit has to be reworded.
- **A mono boot halts the guest, and it is not the ticket's.** On `main` and on the #273 branch, `--monitor mono`
  draws the full GEM desktop and then stops retiring instructions while `pictureFrame` keeps advancing, because
  the Shifter still renders the raster from memory. The count is a **reading, not a constant** (a Release shell
  read 8.5 M, the gate's mono row 9.1 M against the halted-machine note's 7 951 032): quote the run's own
  number. The guest's arrow and the keyboard do nothing after that: a mono witness can only be about pixels,
  geometry or the page's state — never "the arrow moved" — and a canvas diff taken just after the desktop
  appears is the desktop being drawn, not the pointer working. Colour boots past 2 M instructions and climbs.
- **An upload's extension is not its format**: the loader identifies by magic, so triage the bytes, not the suffix.
- **A repair that scales the chrome must not scale the canvas.**

## The bar before landing

- `scripts/validate.sh` green with the host's rows (`check-host-loop`, `check-frame-rgba` (H1),
  `check-frame-rect` (H2), `check-geometry` (H3), `check-seam` (H4)); `check-layers.sh` 16 ok (or its new count).
- **`check-serve` spawns `src/TheST.Host/bin/Debug/net11.0/TheST.Host.dll` as a process, and building the
  harness does not rebuild it.** After editing `src/TheST.Host`, a standalone `validation-harness check-serve`
  grades yesterday's shell (new assertions fail with absent headers, no build error); run
  `dotnet build src/TheST.Host/TheST.Host.csproj` (Debug) first — `scripts/validate.sh` builds both, only the
  hand-run row is exposed.
- No file under `src/TheST.Machine` moves, and the boot's pair equals `EXPECT_DIGEST`/`EXPECT_STREAM` **as
  `scripts/cpu-shape-check.sh` carries them today** — read the pair, the desktop frame and `pops_per_frame`
  from that script and from the run, never from this file: they move whenever a machine ticket is blessed, and a
  note quoting an older figure makes a correct tree read red. A host ticket that moves a fold is wrong.
- **G8 is the host's reading, not the ticket's verdict**: this box sat at the 7.00 ms bar (parent alone: 7.17 /
  7.09 / 6.97, the branch 7.23 quiet and 7.41 with a sibling's boot holding a core) with `pops_per_frame`
  identical on both trees. Quote both series and the parent alone, and leave the bar to the owner.
  **The shell you handed the owner is itself a consumer**: a live `TheST.Host` ticking a machine costs ~25 % of a
  core, and the row moves for it (7.15 ms with the host up against a 7.00 budget, **6.80 ms** once it was
  stopped, `pops_per_frame` 37 648.3 both times) — stop it for the G8 run, or quote both readings with the
  consumer named and the identical pops as the proof the workload did not move.
  **Interleave the two trees' runs and quote each run's `loadavg`**: a parent measured at load 2.6 reads 7.44
  while the branch at load 1.1 reads 6.77–6.85, and a branch run taken at the parent's own load then reads
  7.26 — the difference between those series is the box, not the change. Alternating parent/branch runs in one
  sitting, each with its load, is the only way the two numbers are comparable; the verdict stays the owner's,
  and a `pops_per_frame` identical across every run is what says the workload itself did not move. The parent
  alone is a detached worktree at the branch's base built with `dotnet build tools/validation-harness -c
  Release` — that pulls the Emulator and the Machine, and a boot measurement needs nothing else.
- **A host ticket's folds are the parent's, and `main` can move while you work.** A sibling's machine ticket
  can land a **re-bless** (a new `EXPECT_DIGEST` / `EXPECT_STREAM` / `EXPECT_DESKTOP` and a new
  `pops_per_frame`) between your base and your merge, so a branch that reads the old constants is right about
  the old machine and wrong about the tip. Merge `origin/main` into the ticket worktree, then prove the landing
  behaviour-neutral **against the inbound tip, never the base**: `boot --frames 1400` on the merged tree and on
  `origin/main` alone must print the same `digest_sha256`, `stream_sha256`, `frames_to_desktop`,
  `pops_per_frame` and `batches`. Quote the merged tree's own gate stamp in the record and say which reading
  belongs to which machine — quoting a pre-merge pair beside post-merge constants reads as a moved fold.
- **A twenty-minute gate outlives the session's own bookkeeping.** A `background=true` gate was
  `SIGTERM`ed (exit 143) ~5 min in while a long foreground call ran, and a second attempt kept running
  *orphaned* — its `terminal` session id no longer resolvable — while its `runs/<stamp>/` directory was
  deleted under it mid-gate (nothing in `validate.sh` deletes it). Run it as `bash scripts/validate.sh 2>&1 |
  tee /opt/data/cache/scratch/gate.log | grep --line-buffered -E '^(==|   ok|   FAIL)'` and grade from that
  file: the stamp directory is not durable evidence, the teed stdout is, and a `FAIL` from a row whose
  inputs vanished reads exactly like a real one — check the stamp still exists before believing it.
  **And never edit `scripts/validate.sh`, or any `.sh` the run is inside, while it runs**: bash reads a script
  incrementally, so the save lands mid-parse — rows print twice, then the file dies at a `fi` that is no longer
  where the parser expects it, and the whole run is void. Finish the edit, then start the gate; when a fix has to
  land mid-run, kill the run rather than let a half-parsed script grade the tree.
- **The shell serves `bin/Release/net11.0/ui/`, not `ui/`.** The page is copied beside the binary at build time, so
  a `ui/` edit after the build is not the page the browser loads: rebuild `src/TheST.Host`, restart the shell, and
  prove it — `curl '<addr>/main.js?token=…' | grep -c <the new symbol>` — or you will read the old script and
  report a fix that never ran. **And the page now carries its own version**: at start-up the shell takes a
  12-hex SHA-256 over every file under `ui/`, serves `/` and `/index.html` `no-cache` with
  `<meta name="the-st-ui">` and `style.css?v=` / `main.js?v=` links, and marks a static file fetched with the
  current `?v=` `public, max-age=31536000, immutable` (bare paths `no-cache`). The page reads the meta and
  appends `?v=` to its worklet (`audioWorklet.addModule`), to its dynamic `drive-sound.js` import (a static
  `import` cannot carry a query) and to the drive WAVs. A plain reload therefore always revalidates the HTML and
  sees a new build; a tab loaded before versioning still needs one hard reload and shows the old fingerprint
  (the audio status line's ring depth, e.g. `…/2774` against `…/1088`) until it gets it. Prove the served copy
  is this build by reading the `the-st-ui` hash out of the HTML, fetching `/main.js?v=<hash>&token=…`, and
  comparing it byte-for-byte with the build: `curl -s '…/main.js?v=<hash>&token=…' | sha256sum` must equal
  `sha256sum src/TheST.Host/bin/Release/net11.0/ui/main.js` — exact, with no symbol to pick; a fetch without the
  token answers the 403 line, not a missing file.
- **A hidden tab runs no `requestAnimationFrame`.** The page's stick poller lives on rAF, so a background tab
  posts nothing and reads exactly like a broken poller (a `window.requestAnimationFrame` counter that stays at 0
  says which it is); `cdp('Page.bringToFront')` or `document.hidden` is the first thing to check.
- **An event's target is the browser's to choose.** After a pointer lock ends (Escape, a lost focus) the next
  `pointermove` is delivered to the **document**, not to the element the page armed from — so a page that arms on
  its canvas' own listener stays un-armed for ever with no event left to arm it. Decide capture by *where the
  pointer is* (`getBoundingClientRect` + `clientX/Y`), from the window's listener, and let `pointerlockchange` own
  the lock alone.
- **A `<select>` whose options share one value binds by index, not by value.** Two gamepads both offer `joystick`,
  so `select.value = 'joystick'` picks the *first* pad and `option.selected = true` does not reliably move it — the
  page's change handler reads `selectedOptions[0].dataset.index`. Drive such a selector by `selectedIndex`, then
  dispatch `change`.
- **A content-addressed store whose file name drifted has two ids.** A spool file whose stem is a hash but not
  *its* hash (an old build's write-back, a copy taken mid-write) leaves `DisplayName` keyed to an id nothing
  answers to, and the page prints `<hash>.stx` as a disk's name. Repair it where the tree re-hashes — the listing
  renames the file to the hash it holds and re-keys the picked name — never in a projection's fallback.
- **`SpoolStore.Commit` is content-addressed (`<hash>.<format>`, `RecordName` renames and never adds), so
  identical bytes cannot list twice.** A duplicate in the selector means **two ids**: a write-back whose old file
  survived beside the new one, or an upload that was not byte-identical. Print the ids before chasing the DOM.
- The page, looked at with the ticket's own shell: the GEM desktop at 750 × 556, Z 1, `permessage-deflate;
  client_max_window_bits=15`, the bare address 403, and — once the desktop settles — nothing on the socket while
  the machine runs (the rectangle diff paying for itself). M1 itself stays the owner's (#235).

## Session notes

- A shell that reads `--image` relative to the working directory needs the image copied into a fresh worktree's
  `roms/` (the brief's §0 does it), and `research/keyboard-layouts.json` for the keyboard panel.
- `reset` is the machine's own `/RESET` (a warm reset reaches `Wires.Reset` through `ResetNetwork`, and
  `check-host-reset` is its row; `check-reset`'s count moved when the row split, so read it rather than assuming).
  Do not restore a cold `Restart` as the page's `reset`: a warm reset and a cold start are different machines and
  the guest can tell. If the reset path looks like a restart, the tree in front of you is older than the driver.
  A plain boot's `pops_per_frame` 37 648.3 is still the sharpest statement that no id fired that should not have.
- Stop the shell with `process_manage(kill)` on its `terminal(background=true)` session; a shell left running
  holds port 8080 and the browser will connect to a stale machine. **Kill it by pid, never by `pkill -f
  <pattern>`**: the pattern matches the shell's own command line (the command you just typed contains it) and
  the signal lands on your shell — `ss -ltnp | grep :8080` for the pid, then `kill <pid>`. If `pkill` is
  unavoidable, bracket one character (`pkill -f 'TheST.Host --port 809[6]'`) and re-read `pgrep -af` before
  believing the process is gone. **Start the shell with `exec` in the command** (`exec dotnet
  src/TheST.Host/bin/Release/net11.0/TheST.Host.dll --port 8080 …`): without it the pid a `background=true` call
  reports is the wrapper bash's, so killing it leaves the `dotnet` child holding the port and the next start dies
  with a bind exception — while `ss -ltnp | grep :<port>` may already print nothing. `ps -o pid,stat,cmd -p <pid>` on the pid you started (no row = gone) is the
  authority on whether a shell is still up — a `pgrep -af` pattern matches the terminal tool's own wrapper bash
  and reads as a surviving shell — and an unprivileged `ss -ltnp` printing nothing for a socket it does
  not own is **not** the opposite evidence (it shows no name, not no socket), so a "dead" verdict from `ss` sends
  you restarting a shell the owner is using. **And the token is minted at every start**, so
  a page opened after a restart with the previous token answers the 403 line ("this address needs the token the
  server printed"): read the token out of the shell's own console each time (`process_manage` poll shows the
  `open http://…/?token=…` lines), never from an earlier turn. **Restart it with `background=true`, never a
  foreground `terminal` call**: the foreground tool returns at its own timeout and takes the shell down with it
  (a server that answered 200 one minute and 000 the next had been started in the foreground). `kill <pid>` may
  not have stopped it within a second (the machine loop keeps ticking): confirm with the exact pid and `kill -9`
  if it is still listed, then launch with `background=true`, read the new token from the
  `process_manage` poll, and curl the page for 200 before handing the URL over.
- **Prove the page's input on the wire, not by driving the mouse.** A page streaming ~950 KB a frame keeps its
  main thread busy enough that a CDP `Input.dispatchMouseEvent` can wait past the daemon's timeout, while the
  cheap instrument answers immediately: stash `WebSocket.prototype.send`, dispatch `KeyboardEvent`/`PointerEvent`
  objects (`movementX`/`movementY` set by hand) from `js(...)`, restore the prototype, and print what was sent —
  the exact `post` events, their `character`/`block`/`held`/`dx`/`dy`, and the ones that correctly sent nothing
  (an arrow, a meta-key chord). Drive the real pointer afterwards for the one thing only it can show (the
  machine's own cursor moving), and read `document.body.className` for the capture state. Each `post` also
  answers a `post-ack` whose `accepted/acted/ignored` separate a page that posted from a seam that refused it
  (`acted 0` = the socket is not a pad: send `port1 joystick` first); whether the IKBD then put a byte on the
  wire is the next question, and the input triage ladder that reads it (`debug-input`'s `bytesReceived` and
  `readingPc`) is the `the-st-machine-debugging` skill's.
- **Read the page's own frame stream — and its worklet's counters — from outside the page.** Inject a recorder
  before the page's script runs (`cdp('Page.addScriptToEvaluateOnNewDocument', source=…)`, then navigate): wrap
  `WebSocket.prototype.addEventListener` to parse every `ArrayBuffer`'s version, rect count, payload length and
  `pcmCount`, and subclass `AudioWorkletNode` to attach `port.addEventListener('message', …)` + `port.start()`.
  Two traps: the registered scripts **accumulate** across reloads (six probes ran at once and their numbers
  disagreed), and the page assigns `port.onmessage` *after* the node's constructor returns, so a capture taken
  there is silently overwritten. **A second WebSocket to `/seam` is not a frame witness**: the mailbox is one
  slot for the process, so the page's pump takes the frames and the second connection starves. It is, however,
  the cheapest channel for the debugger's text answers — open a throwaway `WebSocket('/seam?token=…')` from the
  page's JS, send `hello` then `{"type":"projection","kind":"debug-input"}` (or a `command` such as
  `debug-disasm <addr>:<count>`), and read the `projection-answer`/`command-answer` text frame while ignoring
  the binary ones.
- **`browser_exec` keeps one browser per session name, and the default is shared with sibling sessions.** A probe
  that navigates must pass `session="<name>"` or it inherits the default session's tab: a sibling session's
  `goto_url` replaced the tab mid-run here and every reading after the gap belonged to *its* shell on another
  port. Re-read `location.href` before trusting a reading taken after a pause.
