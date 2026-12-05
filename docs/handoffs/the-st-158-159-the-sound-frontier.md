# the-st — next: #158 and #159, the sound build's parallel pair (and #160 behind them)

> **EXECUTED — #158 is CLOSED; #159 is this brief's remaining half.** `490004c` (the requester and its
> 23 `check-sound` rows, the SCU's slot service, the `$FF8920–$FF892F` decode and the SCU boot chain's
> re-bless) and `01d1bc8` (the design's dated notes, P7/P8) are on `main`; the record is
> [#158's closure comment](https://github.com/laurentprudhon/the-st/issues/158#issuecomment-7427728471).
> The gate at `runs/20261204T234649Z` is green except G8 (6.91 ms of the 6.00 bar, the host's load —
> a parent series quoted in the record). The boot pair moved by **a read's answer** at `$FF8921` and
> awaits the owner's blessing: `d96821e9…` / `39b7a60b…` vs `78e5823b…` / `040b1316…`, every count
> identical, desktop 787. **#159's brief is `docs/handoffs/the-st-159-the-microwire.md`** — read it
> instead of §3–§4 below, which describe the pair as it was handed over.

**Repo**: `/opt/data/the-st` — this brief lands with #157's close; `git worktree list` first, the PSG's
worktree `/opt/data/the-st-wt/157-psg` is stale after the merge.
**Tickets**: **#158** *the requester* and **#159** *the Microwire link and the LMC1992*, both
`wayfinder:task` on map **#156**, both free, both writing against the seams #157 landed — **they can run
in parallel, in two worktrees, and neither takes the other's registers**. **#160** (the block) needs all
three; **#161** (the wiring and the gate) needs #160.
**Session type**: a build (autonomous), one sitting each.

## 0. Paste-ready kickoff prompts

```
#158 —
Work the-st's sound build, stage 2: the requester, ticket
https://github.com/laurentprudhon/the-st/issues/158 ("Sound: the requester — the 4-word FIFO,
SREQ/SLOAD, the divider and the byte split"), on map #156.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 158 --add-assignee @me
git worktree add /opt/data/the-st-wt/158-requester -b 158-requester origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: design/sound-path.md §4 (the FIFO, the sample clock, the byte split, the underrun) and §6
(the run grain), research/gst-shifter-implementation.md §3.7/§4.5, src/TheST.Machine/Chips/Sound.cs
(the surface you add to), src/TheST.Machine/Chips/SystemControlUnit.Sound.cs (the slot service and
`SADSEL`), docs/handoffs/the-st-158-159-the-sound-frontier.md §2 (the seam).

Deliverable: `Sound` owns the requester — `SREQ` = not full, the 4-word FIFO, the word latched on the
rising `SLOAD`, the divider from `SCLK` (÷160/320/640/1 280), the high-byte-first split, the held-latch
underrun — with D2 (N × 1 000 words over N frames) and its rows added to `check-sound`, green in Debug
and Release, and `scripts/validate.sh` PASS. No LMC, no block. Record as #157 did.
```

```
#159 —
Work the-st's sound build, stage 3 (parallel with #158): the Microwire link and the LMC1992, ticket
https://github.com/laurentprudhon/the-st/issues/159 ("Sound: the Microwire link and the LMC1992 — the
frame, the eight functions, the mix"), on map #156.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 159 --add-assignee @me
git worktree add /opt/data/the-st-wt/159-microwire -b 159-microwire origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: design/sound-path.md §5, research/lmc1992-implementation.md (the datasheet read: the frame,
the eight functions, the 2 dB ladders, the two-register mute, the 6.8 nF corners, the selector mix, the
F1–F5 falsifiers), src/TheST.Machine/Chips/Sound.cs (`Page(...)` is the flat store you replace).

Deliverable: the Microwire controller (16-bit shift at 1 Mbit/s, the rotating mask, the abort, the
16 µs read-back) and the LMC1992 (eight functions, the ladders, the 100 dB mute, the tone corners, the
selector/DMA mix) as `Sound`'s members, with `check-sound` rows for each and `scripts/validate.sh` PASS.
No requester, no block. Record as #157 did.
```

## 1. What #157 landed, and what it deliberately did not

- **`Sound` is the YM2149** — `src/TheST.Machine/Chips/Sound.cs` (the stub file `Chips/Stubs.cs` is
  gone; the machine has no stub left). Registers, the three tone counters, the noise register, the
  envelope, the two port latches, the declared reset, and `Page(...)` for the `$FF8900` page.
- **The counters are arithmetic**: 250 kHz / 128 ticks is the fastest edge, `Advance(instant)` moves
  every generator to the observed instant in one division each. **No coroutine, no deadline, no
  per-edge record** — the block (#160) is the first consumer of `Advance`, and #158/#159 must not give
  the PSG a wake schedule of its own.
- **The `$FF8900` page is still flat** (`Sound.Page`): `SAMPMOD` at `$FF8920`/`$FF8921` and the
  Microwire latches at `$FF8922`/`$FF8924` answer what software wrote and nothing else. That is the
  "not built" path, and both tickets replace part of it.
- **`check-sound` exists** (39 assertions, Debug-only): `tools/validation-harness/PsgChecks.cs`, the
  `case` in `Program.cs`, the `usage:` line, and the row in `scripts/validate.sh`. #158 and #159
  **extend this command** and state the count they leave it at (`39 → N`, and which rows are new) —
  a count that moves for a stated reason is a measurement.
- **`Sound`'s own seam for the block** is `Advance(instant)` plus the accessors below; nothing else
  in the machine reads the PSG except `Disk` (`PortA`) and the SCU's bus decode.

## 2. The seam #157 hands over — `Sound`'s public surface

| member | direction | unit | what it means |
|---|---|---|---|
| `Register(offset, value, isWrite, instant)` | bus, in/out | byte | the PSG at `$FF8800`/`$FF8802`; bit 1 of `offset` is `A1` (address mode / data). **It calls `Advance(instant)` itself** — the SCU passes its own instant, and a read reflects the state that instant found |
| `Page(offset, value, isWrite)` | bus, in/out | byte | the `$FF8900` page's residual: SAMPMOD and the Microwire latches, still flat (#158/#159 replace it) |
| `Advance(instant)` | in | machine ticks | moves every counter to the instant; whole 250 kHz steps only, the remainder stays pending. Monotone — an earlier instant is ignored |
| `SelectedRegister`, `Psg(index)` | out | — | the select byte and the sixteen registers |
| `TonePeriod(c)`, `ToneHigh(c)`, `ToneToggles(c)` | out | 12 bits / level / count | channel `c` = 0…2; the half-period is `TP × 128` ticks |
| `NoisePeriod`, `NoiseHigh`, `NoiseRegister`, `NoiseShifts` | out | 5 bits / level / 17-bit state / count | the LFSR's state is exposed for the witness, not for the mix |
| `EnvelopePeriod`, `EnvelopeShape`, `EnvelopeLevel`, `EnvelopePosition`, `EnvelopeSteps` | out | 16 bits / 4 bits / 0…31 / 0…95 / count | the five-bit level and where in the shape it stands |
| `Enveloped(c)`, `FixedLevel(c)`, `ChannelHigh(c)` | out | — | `M`'s two branches and the channel's digital output: the square AND the noise, each gated by its mixer bit |
| `PortA`, `PortB` | out | byte | `R7`'s directions with the pull-ups: an input reads `$FF`. `Disk` reads `PortA` — keep the semantics |
| `Writes`, `Reads`, `Reset(instant)` | out / in | count / — | `Reset` clears everything **and dates the counters at `instant`** — a mid-run reset must pass the real instant or the counters replay from zero |

**What is invisible in code and load-bearing in behaviour**: a bus write cannot wake a chip that awaits
a date (`the-st-virtual-chips`' `references/engine-seams.md`); the PSG needs no wake because nothing
in it is observable between bus accesses until #160 samples it. If a row needs a wake, it is #160's.

## 3. #158 — the requester, sliced by instrument

Design: `design/sound-path.md` §4 (4-word FIFO, `SREQ` = not full, the divider, the split, the held
latch) and §6.1 (the run grain). Ticket acceptance is D2 plus the FIFO, the divider, the split and the
underrun.

1. **`SREQ` and the FIFO** — the level the SCU samples in blanking (`Wires.SoundRequest` already
   exists; `Sound` asserts nothing today, and the SCU's `SoundSlot`/`SADSEL` path answers it). One
   4-word grant fills the FIFO (|Steem's `DIGITAL_SOUND_BUFFER_LEN = 4`, `shifter.h:56`; Hatari's
   eight bytes, `dmaSnd.c:117`).
2. **The divider** — `SCLK` ÷160/320/640/1 280 = 50/25/12.5/6.25 kHz; **word**-addressed, so 50 kHz
   stereo is 1 000 words = 2 000 bytes a frame (the design's §4.2 vocabulary correction — D2's "1 000"
   is words, not bytes).
3. **The byte split** — high byte first, two 74F374 latches, mono = two samples a word.
4. **The held latch** — an underrun or a frame end holds the last byte (a DC level, not silence);
   reset clears the latches to 0. Hatari's `DmaSnd_FIFO_PullByte` returning 0 is a simplification, not
   evidence.
5. **D2** — with a DMA frame at the top rate, the SCU's address counter advances exactly N × 1 000
   words over N frames, no drift: the joint row, through the SCU's own slot service, not a stub.
6. **`check-sound` rows + the witness** — FIFO occupancy, `SREQ`, `SLOAD`, the divider, the split.

Do **not** take the Microwire or the LMC into this tree: #159 is writing the same file's `Page(...)`
face at the same time. If both land, the harness's `Program.cs` case list and `scripts/validate.sh`'s
step rows are the collision — resolve by taking upstream's file whole and re-applying the insertions
(`the-st-virtual-chips`, the rebase pitfall).

## 4. #159 — the Microwire link and the LMC1992, sliced by instrument

Design: `design/sound-path.md` §5; the datasheet read is `research/lmc1992-implementation.md` (settled
by #155). The register ownership is already right: `$FF8922` (data) and `$FF8924` (mask) are **Sound's**,
`$FF8920`/`$FF8921` SAMPMOD are Sound's, and `$FF8900`–`$FF8913` stay the SCU's.

1. **The shift** — a `$FF8922` write starts a 16-bit shift at 1 Mbit/s (one bit per eight `SCLK`
   ticks); the mask rotates with it and a `$FF8924` write **during** a transfer aborts it (the
   Systematic Error demo depends on it).
2. **The two instants** — the Shifter's mask read-back answers at 16 µs, the LMC latches at ~11 µs.
   One event each, not a per-bit schedule: the chip's timeline is the audio one (owner's ruling on #27).
3. **The LMC model** — eight functions, six wired; the 6-bit 2 dB volume ladder (0 = −80 dB, 40 = 0 dB,
   −1.0 dB absolute); 5-bit faders; the **two-register** mute (volume −80 **and** selector `OPEN`);
   bass/treble 13 levels with the 6.8 nF corners (142.6/845 Hz and 10.18/1.65 kHz); the selector gates
   the PSG only, the DMA DACs sum after it.
4. **`check-sound` rows + the witness** — the frame, the abort, the latch/read-back, the ladder, the
   mute, the corners. F1–F5 stay falsifiers; Hatari is the comparison, never the source.
5. **`$FF8922`/`$FF8924` leave `Page`'s flat store** — and `Page` keeps only SAMPMOD (or becomes the
   divider's, if #158 gets there first: say which in the record and in #160's brief).

## 5. #160 — the block, and why it is one ticket behind all three

The committed stereo block (`design/sound-path.md` §2, §6; ADR 0018): 250 kHz, 16-bit signed stereo,
5 000 entries a frame, the first tick and the count; the PSG/DMA/LMC mix; runs between the four events
of §6.1 with the counters advanced arithmetically; the block is **state, not a record**. Its wake
granularity is the only one that can move G8, and its acceptance is G8 plus the frame snapshot's seam
into `TheST.Emulator`.

## 6. Stale premises this brief corrects

- **"The PSG is one `Sound` object over three ranges"** — it never was and is not now: `$FF8800`/`$FF8802`
  is the PSG (`Register`), `$FF8900`–`$FF89FF` is the SNDCS page (`Page`, #158/#159's), `$FF9200` is
  Controllers'. Do not merge the faces.
- **"A read at `$FF8800` is an address-mode read that answers nothing"** — measured false: EmuTOS's
  `Giaccess` and its port-A shadow read the control address back (`bios/sound.c:101-106`,
  `bios/floppy.c:1411-1412`), and the model answers the selected register. See
  `design/sound-path.md` §3.4's dated note.
- **"The PSG's counters need a wake per edge"** — they are arithmetic and there is no wake; §6.1's four
  deadlines are the block's.
- **The boot pair was re-cut by #157** (`78e5823b…` / `040b1316…` at desktop 787, pending the owner's
  blessing — read `scripts/cpu-shape-check.sh` before quoting any pair) and the SCU's boot chain was
  re-blessed. A later landing that "moves nothing" is that session's sentence to verify, not to assume.

## 7. Traps that cost this session time

- **Never build or commit in `/opt/data/the-st`** — worktree only, and `git worktree add` on a branch
  already checked out fails: reuse the tree or pick a new slug.
- **The harness's `Bench` stages every step before `Launch`.** A `Write`/`Register` staged after the
  first `Run` throws inside the driver's coroutine, which nobody awaits: every later step silently
  never runs and the check looks like a model bug (this session lost half of the ports row to it).
- **`Edit`-style one-line mutations are the cheapest falsifier campaign**: apply, build, run, restore,
  sha256-check — six defects, six red rows, one script (`runs/probe/mutate.sh` in #157's worktree is
  the shape).
- **`validate.sh` runs the gate on the tree you push**: an edit made while it runs invalidates the
  stamp, and a sibling session's boot is a red G8 that is not yours — quote both interleaved series
  with the `loadavg` sampled beside them (this session's G8 read 12.86 ms under load and 11.17–12.09
  interleaved with its parent).
- **`TreatWarningsAsErrors`**, both configurations, 0 warnings; the check is Debug-only and the
  Release assemblies may not carry `Digest`/`ASSERTION`.
- **`set -u` makes `$FF8922` an unbound variable** in a `validate.sh` step string — escape it.

## 8. Definition of done (each ticket)

1. The part's behaviour is in `Sound`, with the ticket's acceptance rows as `check-sound` assertions
   (count stated, `39 → N`), green in Debug and Release.
2. The rows are falsifiers: at least three deliberate defects run, each turning a row red, logs quoted.
3. `scripts/validate.sh` PASS (or: every row green except the fold row when a pair movement is being
   blessed, with both pairs and the counts posted).
4. Debug and Release build 0 warnings; the Release assemblies carry no `Digest`/`ASSERTION`.
5. The record: the check's lines from `runs/<stamp>/` on the ticket; the comment; close; one line on
   #156's *Decisions so far*; stamp this brief; the next ticket's pointer.
