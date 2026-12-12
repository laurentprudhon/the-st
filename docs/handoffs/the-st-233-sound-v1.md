# #233 — V1 sound: the page's ring, and what it costs

The third slice of the host layer's build (map [#217](https://github.com/laurentprudhon/the-st/issues/217)), after
[#231](https://github.com/laurentprudhon/the-st/issues/231) (the loop, the message, the page) and
[#232](https://github.com/laurentprudhon/the-st/issues/232) (the input). It makes the machine's sound audible: the
committed block is resampled to the page's own rate, the master gain is applied on the sample path, the samples
ride with their frame, and the page owns a ring that plays them and counts what it loses.

**Readings in this file were taken on `84a59ab`** (the merge of #239, 2026-12-12, this WSL host, a fresh
worktree, Debug). Read the sha from `git log --oneline -1` rather than from this line: the brief lands in the
commit after it. Already in the tree: the whole host layer — `MachineHost`, `FrameMailbox`, `FrameWire`
(version 1), `ScreenGeometry`, `Seam/`, `src/TheST.Host`, `ui/` — the input path, the warm reset, and
`TheST.Emulator/Audio/BlockResampler.cs`, which the harness grades and the host does not use.

**Next ticket: this one.** Then **#234** (disks), with **#235** (M1 — the owner's look) the row only he can
grade and **#238** the IKBD's reset window. **The owner picks.**

## §0 — the one thing first

```bash
git -C /opt/data/the-st worktree add -b 233-sound /opt/data/the-st-wt-233 origin/main
cd /opt/data/the-st-wt-233
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                 # the vendor tree is fetched, not tracked
cp -a /opt/data/the-st/roms/. roms/               # the boot image is not in a fresh worktree

export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug -v q              # 0 errors (warnings are errors)
dotnet build TheST.sln -c Release -v q            # 0 errors (the gate runs the Release apphost)

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh                      # layers PASS — 16 ok
$H check-reset                                    # reset PASS — 25 ok
$H check-view                                     # view PASS — 90 ok   (must not move)
$H check-input-view                               # input-view PASS — 45 ok (must not move)
$H check-input-post                               # input-post PASS — 33 ok
$H check-host-loop                                # host-loop PASS — 24 ok
$H check-seam                                     # seam PASS — 13 ok
$H check-resampler                                # resampler PASS — 9 ok
$H check-sound                                    # sound PASS — 112 ok
$H check-frame-rgba && $H check-frame-rect        # H1, H2 — 11 ok each
```

If the numbers are not 16 / 25 / 90 / 45, stop: they are `84a59ab`'s and the tree in front of you is not it.

## §1 — what the tree hands you

| the ticket's clause | the tree today |
|---|---|
| the machine's block | `Sound.Block` is 16-bit signed stereo interleaved, **one entry per PSG tick — 250 000 entries a second of machine time**, stamped with the frame's first tick and carrying the raster's count: **5 008** colour, **3 507** mono (`BlockResampler.cs:20-31`, `design/sound-path.md` §2.4) |
| the block already crosses to the host | `FrameSnapshot.Block` (`View/FrameSnapshot.cs:120`, built at `:186-193`): `Samples` is an `ImmutableArray<short>` of `count × 2` — a copy, taken at the picture's tick. `NamesSameFrame` (`:128`) says whether the block and the picture are the same frame |
| its resampler | `Audio/BlockResampler.cs` — `BlockRate` 250 000, Hatari's 32.32 step (`_step = (BlockRate << 32) / hostRate`), linear interpolation, the phase carried across blocks, `Produced`/`Consumed`/`Pending`, and the overrun as a **whole block dropped, resynchronised and counted** (`Drops`, `DroppedSamples`, `LastDrop`, `LastDropTick`). Its default ring is `hostRate / 50 + 64`: **1 024** samples at 48 000, **946** at 44 100 (`:71`) |
| who builds it | **nobody**. `git grep -n BlockResampler -- src` answers only the file itself; the harness builds one per row (`ResamplerChecks.cs`, 9 rows) |
| the hello's rate | the page sends `audioRate` (`Messages.cs:77`, read at `:283`), the session keeps it (`SeamSession.cs:80`), the console prints it (`Program.cs:343`) — and **nothing else reads it**. The page hard-codes `audioRate: 48000` (`ui/main.js:50`, `:531`) |
| the frame's message | version **1**, `HeaderBytes` 38 (`Host/FrameWire.cs:184-187`): magic, version, raster, a **reserved `flags` byte at offset 7**, columns, rows, frame, first tick, frame ms, rect count, payload length — then rectangles and the rectangles' RGBA. **No PCM, and no field for it** |
| the volume | the seam's `CommandSet.Volume` is 0…100, default 100 (`Seam/Commands.cs:41`), set by the `volume` verb; the page's slider sends it (`ui/main.js:391-395`). **Nothing scales a sample with it** — `check-sound`'s LMC rows are the machine's own volume, which stays beneath the master (ADR 0018 §2) |
| the page | `ui/main.js` has no `AudioContext` and no worklet: the picture path is a `Blob`-free `ImageData` blit per rectangle, and the status bar is `#status-*` |
| the hand-off | one frame a tick through a **one-slot, latest-wins** mailbox (`Host/FrameMailbox.cs`); the pump takes it and encodes **per client** (`FrameWireEncoder` per `PumpAsync`, `Program.cs:376-404`) |
| the seam's session | **one `SeamSession` per process** (`Program.cs:79`, passed to every `RunClientAsync`), so `AudioRate`, `Greeted` and `Extensions` are shared by every page that connects |
| the design's three sentences | `design/host-layer.md` §7: the hello's rate builds the resampler, a reconnect re-creates it ("a reconnect costs one click"), the ring is the page's, the Emulator applies the master gain, frame N's PCM plays with frame N's picture. §2's last bullet: one frame of presentation latency (ADR 0018 §1) |

## §2 — the asks, in the order to take them

**2.1 The ring's depth and the underrun policy — the ticket's own question, settled in numbers.**

The ring is the page's, and it is measured in **output samples**, not block entries: a colour frame is 20.032 ms
so it is **960** samples at 48 000 (882 at 44 100), and the worklet renders in **128-frame quanta**. So the depth
is *one frame plus one quantum*: **1 088** at 48 000, **1 010** at 44 100 — the resampler's own default
(`hostRate / 50 + 64`) with the margin changed from 64 to the quantum. The policy on a starved ring is
**silence, counted, and never a stall**: the worklet writes zeros for the quantum it could not fill, counts it,
and returns; it never blocks the audio thread waiting for the socket, and the machine never waits for either.

*Witness*: a `check-audio` row that starves the ring on purpose (no push for three quanta) and asserts zeros
out, three counted underruns, and no exception; and a second row that pushes 3 000 frames' worth and asserts
`Produced − Consumed` never exceeds the depth.

**2.2 The PCM on the frame message.** The PCM is one more field on a message that already exists: **version 2**
with a `pcmCount` (u32, output samples) after the payload length, and `2 × pcmCount` bytes of 16-bit
little-endian stereo at the end. A version-1 message stays legal to *parse* for nothing (the page refuses it by
version, as it does now), and `pcmCount = 0` is a real state — a mono bookkeeping frame or a paused machine.
*Witness*: `check-frame-wire`'s rows gain two — a v2 message with 0 and with N samples round-trips, and the
page's decoder refuses a v1. Nothing is added to the rectangles' path: the PCM is after them, one slice.

**2.3 One resampler per connection, at that connection's rate.** The seam's session is one per process today, so
`AudioRate` is the *last* page's — two pages at 44 100 and 48 000 would share one step. The pump already builds
its encoder per client, so the resampler goes beside it, and the rate it is built with is that client's hello:
either a `SeamSession` per connection or a `Rate` on the `Client` set at the greeting — settle which in the first
commit and say so in §4 of `design/host-layer.md`. **A reconnect re-creates it** (design §7), which is the page's
answer to the autoplay policy: the first hello's rate is a guess (`48 000`) and the ring is rebuilt at the real
one after the first gesture.
*Witness*: two seams at 44 100 and 48 000 in one process, both pushed the same block, and their steps differ —
`250 000 / 44 100 = 5.6689` versus `5.2083` entries a sample, the row reading `Produced` per frame.

**2.4 The master gain, on the sample path.** A `Gain` on the resampler (a `float` 0…1, the identity by default),
applied where a sample enters the ring — the Emulator's own arithmetic, never the page's CSS. Fed from
`CommandSet.Volume` each tick by the pump's owner, so the seam's `volume` verb stays the one writer.
*Witness*: rows at 100 (the samples are the block's own), 50 (every sample halved, within rounding) and 0
(silence), with the LMC's own volume untouched beneath it (`check-sound`'s rows unmoved).

**2.5 The page's side.** An `AudioWorkletProcessor` that owns the ring of 2.1: the main thread posts each
frame's `Float32Array` (or a transferable `Int16Array` converted on the audio thread — settle it and say why),
the processor fills the device quantum from the ring and counts the underruns. The `AudioContext` is created at
the first gesture, at its own `sampleRate`, and the page re-hellos with it (§2.3). The status bar gains one
field: `underruns N · ring N/1 088`, so a starved ring is visible rather than audible-as-a-mystery.
*Witness*: the page's tone row (§3) and the counter moving when the tab is backgrounded (a real starvation).

**2.6 The rows.** A new `check-audio` (headless, in `validate.sh` beside `check-resampler`): the ring's depth
arithmetic for both rates and both rasters, the underrun policy, the message's field, the gain's three points,
and a **minute without drift** — 3 000 frames pushed at the machine's own period, the produced-versus-consumed
identity holding to a sample (the pitch is the machine's: the row proves the rate, not the intonation).
`check-resampler`'s 9 rows stay as they are (they are the arithmetic's own rows).

*Witness*: `check-audio` green, and `check-reset` 25, `check-view` 90, `check-input-view` 45, `check-input-post`
33, `check-host-loop` 24, `check-seam` 13, `check-resampler` 9, `check-frame-rgba`/`-rect` 11 each, all unmoved.

## §3 — the bar

- **The machine must not move**: `boot --frames 1400` reads `a61f107a…` / `17fb76c0…`, desktop 786,
  `pops_per_frame` 37 646.5 — the block already existed in the snapshot, so this ticket is host-side only.
- `scripts/validate.sh` green with the new rows; `check-reset` 25, `check-view` 90, `check-input-view` 45,
  `check-layers.sh` 16 unmoved; G8 green (the Release boot's frame mean under the 7 ms bar).
- **A tone plays in pitch for a minute with no drift; the slider scales it; a starved ring is silence plus a
  counter, not a click and not a stall** (the ticket's own gate). The drift half is `check-audio`'s identity
  row; the pitch half is a listening row — the owner's ears, filed with the ticket's closing comment.
- Release compiles with 0 errors, and the page's audio survives a **reset** (a warm reset keeps the machine, so
  the block keeps coming: `#239`).

## §4 — traps

1. **The block's count is not a sample count.** 5 008 is *entries* at 250 kHz (one a PSG tick); the ring is in
   output samples (960 a frame at 48 k). A ring sized from 5 008 would be twenty times too deep and would add
   300 ms of latency — the one thing ADR 0018 §1 forbids.
2. **The mailbox is latest-wins, so a dropped picture drops its PCM.** That is the design (one frame of
   presentation latency), and it is why the *page* must smooth over a lost frame and count it: the resampler's
   `Drops` is the server's half of the same event, the worklet's underruns the page's. Two counters, one cause —
   report both in the status line or the next session will read one as the other.
3. **`NamesSameFrame` is a real test.** A paused machine publishes no new picture, and a mono boot's block is
   3 507 entries: a pump that reads `Block.Samples` without checking the flag can resample the same block twice
   (a doubled tone) or resample a block from a different frame (a 20 ms slip per frame).
4. **The rate is a guess until a gesture.** `ui/main.js:50/:531` say `48000`; the browser knows its real rate
   only once an `AudioContext` exists, which needs a user gesture. Design §7 accepts the reconnect; the page must
   therefore *rebuild* the worklet's ring at the real rate, not merely re-use the first one.
5. **The gain is applied once.** The LMC's volume and the PSG's own level are the machine's (§3 of the sound
   path); the master gain is the analog tail above them (ADR 0018 §2). A page that also scaled its samples, or a
   server that applied the gain twice (once at push and once at read), would be a 6 dB error that sounds fine.
6. **Audio must never stall the engine.** The resampler lives on the pump's thread, the worklet owns the device's
   clock, and the machine neither waits for the socket nor for the audio thread — the same rule as the picture's
   one-slot mailbox. `check-host-loop`'s "a slow consumer drops pictures and never stalls the machine" is the
   precedent, and the audio row must be written against it.
7. **`check-sound` (112 rows) is the machine's and must not move.** If a row of it moves, the ticket has reached
   into the block's production instead of its transport.
8. **One `SeamSession` per process is the tree's own shape** (`Program.cs:79`), so §2.3 is a change to the seam's
   ownership, not only a new field: two pages in one process is the row that proves it.

## §5 — reading list

- `design/host-layer.md` §2's last bullet (sound rides with its picture), §3 (the wire), §3.1 (the message's
  table, version 1), §4 (the loop, the mailbox), §7 (sound, three sentences).
- `design/sound-path.md` §2.4 (the block's grid and the analog tail), §4 (the requester), §6 (the block's shape).
- `docs/adr/0018-*` §1 (one frame of latency) and §2 (the master gain above the LMC's own volume).
- `src/TheST.Emulator/View/FrameSnapshot.cs:120-193`, `Audio/BlockResampler.cs` (the whole file),
  `Host/FrameWire.cs:160-300`, `Host/FrameMailbox.cs`, `Host/MachineHost.cs` (`Tick`, `LastFrameMs`),
  `Seam/Messages.cs:77-150`, `Seam/SeamSession.cs:40-90`, `Seam/Commands.cs:41-60`,
  `src/TheST.Host/Program.cs:283-404` (the request loop and the pump), `ui/main.js:40-60`, `:380-400`, `:520-540`.
- `tools/validation-harness/ResamplerChecks.cs` (the 9 rows, and the bench idiom: a fake device that reads its
  own period), `CheckFrameWire.cs`… (the message's own rows), `CheckSeam.cs` (the hello).
- Ticket #184 (the resampler's landing) and #160 (the block).

## §6 — done, and what is not

**Done** is the page's tone: the block resampled at the page's own rate, the master gain in the Emulator, the
PCM on the frame message, a ring of one frame plus a quantum that plays in pitch for a minute with no drift,
a slider that scales it, and a starved ring that is silence plus a counter — with the machine's pair,
`pops_per_frame`, `check-sound` and the four host counts unmoved.

**Not here**: the transport (the PCM is one more field on a message that exists), the LMC's own volume and the
PSG's arithmetic (the machine's, `check-sound`'s), the recorder, any codec, and V2's audio scopes.
