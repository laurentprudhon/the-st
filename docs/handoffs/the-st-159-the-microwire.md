# the-st — next: #159, the Microwire link and the LMC1992 (and #160 behind it)

> **EXECUTED — #159 is CLOSED.** `6d6586f` (the link, the LMC's model and 16 `check-sound` rows) and
> `643bd9f` (the design's §5.4 note, P9) are on `main`; the record is
> [#159's closure comment](https://github.com/laurentprudhon/the-st/issues/159#issuecomment-7428358737).
> The gate at `runs/20261205T002143Z` is green except G8 (7.13 ms of the 6.00 bar, the host — a parent
> series in the record), and **the boot pair did not move**: `d96821e9…` / `39b7a60b…`, byte-identical
> to #158's, because EmuTOS never reaches `lmc1992_init` (`$FF8942` answers `$00`). **#160's brief is
> `docs/handoffs/the-st-160-the-block.md`.**

**Repo**: `/opt/data/the-st-wt/159-microwire` — branch from `origin/main` **after #158 merged**; check
`git worktree list` first (a `159-*` tree may already exist from a parallel session).
**Ticket**: **#159** *the Microwire link and the LMC1992*, `wayfinder:task` on map **#156**. Free.
**#160** (the block) needs #157, #158 and #159; **#161** (wiring and the gate) needs #160.
**Session type**: a build (autonomous), one sitting.

## 0. Paste-ready kickoff prompt

```
#159 —
Work the-st's sound build, stage 3: the Microwire link and the LMC1992, ticket
https://github.com/laurentprudhon/the-st/issues/159 ("Sound: the Microwire link and the LMC1992 —
the frame, the eight functions, the mix"), on map #156.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 159 --add-assignee @me
git worktree add /opt/data/the-st-wt/159-microwire -b 159-microwire origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: design/sound-path.md §5 (the frame, the registers, the model), research/lmc1992-implementation.md
(the datasheet read: the 11-bit frame, the eight functions, the 2 dB ladders, the two-register mute, the
6.8 nF corners, the selector/DMA mix, F1–F5), src/TheST.Machine/Chips/Sound.cs (the coroutine and
`Page(...)` — the flat store you replace), docs/handoffs/the-st-158-159-the-sound-frontier.md §4, and the
#158 record.

Deliverable: the Microwire controller (a 16-bit shift at 1 Mbit/s, the rotating mask, the abort, the 11 µs
latch and the 16 µs read-back) and the LMC1992 (the eight functions, the ladders, the 100 dB mute, the
6.8 nF corners, the selector/DMA mix) as `Sound`'s members, with `check-sound` rows for each, green in
Debug and Release, and `scripts/validate.sh` PASS. No block. Record as #157/#158 did.
```

## 1. What #158 landed, and what it deliberately did not

- **`Sound` is a `Chip`** (`src/TheST.Machine/Chips/Sound.cs`, id 14, `Engine.Add`-ed in `Machine`,
  launched by `Machine.Start`). The PSG's counters are still arithmetic; the requester is one
  coroutine (`Run()`), because `SREQ` is a wire the System Control Unit subscribes to.
- **`Page(offset, value, isWrite, instant)`** — the instant is new and is what a Microwire shift needs.
  `$FF8920`/`$FF8921` (SAMPMOD) are decoded there now; **`$FF8922`/`$FF8924` are still the flat
  `_page` store**, which is this ticket's to replace.
- **The range reaches the chip at all** only since #158: `$FF8920–$FF892F` used to fall into the
  System Control Unit's catch-all latch, so `Sound.Page` had never been called.
- **`check-sound` holds 62 rows** (39 PSG + 23 requester), `tools/validation-harness/RequesterChecks.cs`.
  Extend it and state the count (`62 → N`, and which rows are new).
- **The requester's coroutine is the place for the two Microwire instants.** `Run()` currently waits
  on `min(_nextSample, next SLOAD)`; a Microwire transfer adds a date (the latch at 11 bit-times = 352
  ticks, the read-back at 16 = 512), so the wait's date becomes the minimum of three and the wire set
  is unchanged.
- **`AdvanceTo(instant)`** is the bus path's and #160's entry point (it drains the requester); it is
  *not* where a Microwire transfer should run, because a transfer is a wake, not arithmetic.

## 2. The seam #158 hands over — `Sound`'s new public surface

| member | direction | unit | what it means |
|---|---|---|---|
| `Page(offset, value, isWrite, instant)` | bus, in/out | byte | the `SNDCS` page; SAMPMOD landed, the Microwire latches still flat |
| `ChannelEnabled(instant, playing)` | in | — | `SCNTL` bit 0's edge, called by the SCU; it publishes `SREQ` |
| `Launch()` | in | — | starts the coroutine; **an unlaunched chip publishes nothing** (`_launched`) — that is what keeps `check-sound-boundary`'s scripted `SREQ` its own |
| `AdvanceTo(instant)` | in | ticks | the PSG's counters and the requester's drains; monotone |
| `FifoOccupancy`, `SoundRequest`, `Playing`, `WordsLatched`, `SamplesDrained`, `Underruns`, `SlotOverruns`, `RequestEdges` | out | — | the requester's state, for the rows |
| `SampleMode`, `Mono`, `Rate`, `SampleTicks`, `NextSample`, `LeftLatch`, `RightLatch` | out | — | the divider and the split |
| `Writes`, `Reads`, `Reset(instant)` | out / in | — | as #157 |

## 3. #159 — sliced by instrument

1. **The shift.** A `$FF8922` write starts a 16-bit shift at 1 Mbit/s — one bit per eight `SCLK`
   ticks (32 master ticks), so 512 ticks = 16 µs. The mask (`$FF8924`) rotates with it, a mask write
   **during** a transfer aborts it (the Systematic Error demo depends on it), and the data register
   reads 0 once the shift is done — which is how EmuTOS's `write_microwire` polls
   (`bios/dmasound.c:152-165`: `DMASOUND->microwire_data = (data<<1) | 1; while (DMASOUND->microwire_data != 0)`).
2. **The two instants.** The LMC latches its frame when ENABLE rises after the mask's eleven clocks
   (~11 µs = 352 ticks); the Shifter's register answers the CPU at 16 µs (512). One record each, never
   a per-bit schedule (the owner's ruling on #27).
3. **The LMC model** — eight functions, six wired; the 6-bit 2 dB volume ladder (0 = −80 dB, 40 = 0 dB,
   −1.0 dB absolute); the 5-bit faders; the **two-register** mute (volume −80 **and** selector `OPEN`);
   bass/treble's 13 levels with the 6.8 nF corners (142.6/845 Hz, 10.18/1.65 kHz); the selector gates
   the **PSG only** and the DMA DACs sum after it. The tables are `research/lmc1992-implementation.md`'s;
   Hatari is the comparison, never the source.
4. **`check-sound` rows + the record.** The frame, the abort, the latch/read-back, the ladder, the
   mute, the corners — each an assertion whose expectation is the datasheet's arithmetic recomputed in
   the check.

## 4. The traps this ticket inherits

- **`$FF8942` decides whether EmuTOS ever touches the Microwire.** `has_falcon_dmasound` is answered
  *true* today because the System Control Unit's catch-all answers the Falcon's gpx port with `$00`
  and no fault (`bios/dmasound.c:128-148`), so `dmasound_init` takes the Falcon branch, calls
  `falcon_dmasound_init` (which writes SAMPMOD = `$03` through `soundcmd(6,0x0003)`) and **never runs
  `lmc1992_init`**. On a real STE the gpx read faults, `has_microwire` is true, and the six LMC writes
  run and poll. Decide, write the ruling down, and if the window starts faulting, expect the boot pair
  to move again — the poll must terminate (`$FF8922` reading 0 at completion is the requirement).
- **`check-sound-boundary` (#135) builds `Sound` but never launches it**, and its rows drive `SREQ`
  themselves. Do not start the chip there: its `TheRate` row counts every window as granted.
- **The gate's G8 bar is 6 ms** (#167/#169) and the host may carry a sibling session's boot: quote the
  `loadavg` beside the row and a parent series before reading a red as yours.
- **The boot pair**: read `scripts/cpu-shape-check.sh`'s `EXPECT_*` before quoting anything, and read
  the #158 record — #158 moved it (a *read's answer* at `$FF8921`, every count identical) and the
  blessing is the owner's.
- `set -u` makes `$FF8922` an unbound variable in a `validate.sh` step string — escape it.
- The harness `Bench` stages every step before `Launch`; a `Write` staged after the first `Run` never
  runs at all.

## 5. Definition of done

1. The part's behaviour is in `Sound`, with the ticket's acceptance rows as `check-sound` assertions
   (count stated, `62 → N`), green in Debug and Release.
2. The rows are falsifiers: at least three deliberate defects run, each turning a row red, logs quoted.
3. `scripts/validate.sh` PASS (or: every row green except G8 and the fold row, with the pairs, the
   counts and the `loadavg` posted).
4. Debug and Release build 0 warnings; the Release assemblies carry no `Digest`/`ASSERTION`.
5. The record: the check's lines from `runs/<stamp>/` on the ticket; the comment; close; one line on
   #156's *Decisions so far*; stamp this brief; the next ticket's pointer (#160).
