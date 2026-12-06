> **EXECUTED — #160 is CLOSED.** The block landed as `5dfcabd` (the code and its rows), `8534e08`
> (the design: §6.4, §8.3, limitations P10/P11) and `26de169` (the harness's usage line); `check-sound`
> is 78 → **107 rows**; the gate is `runs/20261206T073448Z/`, exit 0. Two defects fell out of the mix and
> are fixed (`ChannelHigh`'s polarity and the left/right fader pairing). The boot pair's re-bless is
> **#171** — the frame wake moves `run.digest` alone. The record is the closure comment on #160;
> successor: `docs/handoffs/the-st-161-the-wiring.md`.

# the-st — next: #160, the committed stereo block (and #161 behind it)

**Repo**: `/opt/data/the-st-wt/160-block` — branch from `origin/main` **after #159 merged**; `git worktree
list` first (a `160-*` tree may already exist).
**Ticket**: **#160** *the block: the 250 kHz mix, the stamp and the frame snapshot*, `wayfinder:task` on
map **#156**. Free. **#161** (wiring and the gate) needs it.
**Session type**: a build (autonomous), one sitting.

## 0. Paste-ready kickoff prompt

```
#160 —
Work the-st's sound build, stage 4: the committed stereo block, ticket
https://github.com/laurentprudhon/the-st/issues/160 ("Sound: the block — the 250 kHz mix, the stamp and
the frame snapshot"), on map #156.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 160 --add-assignee @me
git worktree add /opt/data/the-st-wt/160-block -b 160-block origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: design/sound-path.md §2 (the block's shape), §6 (the run grain), §5.3–§5.4 (the LMC's
numbers), docs/adr/0018-sound-commits-a-stereo-block.md, src/TheST.Machine/Chips/Sound.cs (the
coroutine and every accessor it now exposes), and the #158/#159 records.

Deliverable: Sound commits a per-frame block — 250 kHz, 16-bit signed stereo interleaved, 5 000 entries
in a 20.000 ms frame, stamped with its first machine tick and its count — filled inside the run from the
PSG's three channels and the DMA's latches, through the LMC1992's selector/volume/tone, with the DMA
joining after the selector. Add the `check-sound` rows (the grid, the stamp, the snapshot, the mix's
levels) and `scripts/validate.sh` PASS. Record as #157–#159 did.
```

## 1. What #157–#159 landed, and what the block inherits

- **`Sound` is a `Chip`** (id 14), launched by `Machine.Start`, with one coroutine `Run()` and
  `AdvanceTo(instant)` — the block's own clock. The PSG's counters and the requester's drains are
  arithmetic inside `AdvanceTo`; the Microwire's two instants are the run's events.
- **The PSG's output**: `ChannelHigh(c)` (the square AND the noise, each gated by its mixer bit),
  `EnvelopeLevel` (0…31) or `FixedLevel(c)` (0…15), `Enveloped(c)`.
- **The requester's output**: `LeftLatch`/`RightLatch` (the two `74F374`s — held on an underrun, §4.4),
  `Mono`, `SampleTicks`, `SamplesDrained`, `Underruns`.
- **The LMC's controls**: `LmcPsgPasses` (the selector gates the PSG **only**), `LmcVolumeDb`,
  `LmcFaderDb(c)`, `LmcChannelDb(c)`, `LmcBassDb`, `LmcTrebleDb`, `LmcMuted`, and the four 6.8 nF
  breakpoints (`BassInflectionHz` 142.6, `BassTurnoverHz` 845, `TrebleInflectionHz` 10 176.1,
  `TrebleTurnoverHz` 1 648.2).
- **`check-sound` holds 78 rows**; extend it and state the count.

## 2. The block — design §2 and §6.3, ADR 0018

| field | value |
|---|---|
| grid | 250 kHz, one entry per PSG tick (4 µs = 128 ticks) |
| frame length | 5 000 entries in a 20.000 ms frame; a count field carries the 60/71 Hz modes |
| entry | 16-bit signed stereo, interleaved (`L`, `R`), 4 bytes |
| stamp | the block's **first machine tick** and its **sample count** |
| log | **none** — the block is state, exactly as Video's screen is (ADR 0012/0018) |

The grid is exact because 640 000 / 128 = 5 000. The block is published with the frame's screen as one
snapshot; the Emulator resamples and captures (#12), and the host plays.

## 3. Sliced by instrument

1. **The grid and the stamp.** A block per frame with 5 000 entries, its first tick equal to the frame's
   first tick and its count 5 000; two frames' stamps differ by exactly 640 000. A row that reads the
   header, not the samples.
2. **The PSG's mix.** One channel at a fixed level with its tone disabled (mixer bit 1) → a constant;
   the envelope at a known position → the level the shape gives; the mixer bit cutting the channel → 0.
   Assert against the level arithmetic recomputed in the check.
3. **The DMA's mix.** A known word in the frame's memory, stereo and mono, at each of the four rates →
   the latched bytes appear as samples, held for the divider's period (`Ticks/128` grid entries).
4. **The LMC.** Volume 0 dB vs code 20 (−40 dB) → a factor of 100 in amplitude; the mute (100 dB) → the
   PSG silent and the DMA still audible; `INPUT2` → the PSG cut; the tone at +12 dB vs flat at two
   frequencies on either side of the breakpoint.
5. **The run grain and G8.** The block is filled in runs, not per entry: no new record, no new wake per
   sample. G8's bar is 6 ms and the host is noisy — quote the `loadavg` and a parent series.

## 4. Traps this ticket inherits

- **The block is not a record.** If `run.digest` moves, something is being logged that should not be
  (`design/sound-path.md` §6.3: the block is outside the digest, like the screen).
- **`AdvanceTo` is monotone** and the drains are its own: a block that also advanced the counters would
  double them.
- **An idle, stopped chip waits with `long.MaxValue`** (the engine's wire-only form); a date one tick
  ahead makes the chip wake every tick and every run time out.
- **The PSG's mix is a 4-bit level** (or the 5-bit envelope) — a scale, not a dB value; the LMC's ladder
  is dB. Pick one integer representation (a gain in 1/256ths is Hatari's shape at ×65536) and write the
  choice down; the acceptance rows must recompute it, never read it back.
- **F4 stays a falsifier**: the PSG/DMA relative level and polarity are `unknown` (Hatari's 3/4 and its
  negation are T3). Record the choice as a model choice with its falsifier, and do not present it as a
  measurement.
- **The tone's shape is `unknown`** (F1: 4.65 / 5.87 / 3.4 kHz at the −6 dB point). A one-pole shelf at
  the 6.8 nF corners is the datasheet-first reading Hatari also makes; say which was implemented and
  that F1 reopens it.

## 5. Definition of done

1. The block is in `Sound`, with the ticket's acceptance rows as `check-sound` assertions (count stated,
   `78 → N`), green in Debug and Release.
2. The rows are falsifiers: at least three deliberate defects run, each turning a row red, logs quoted.
3. `scripts/validate.sh` PASS (or: every row green except G8, with the pairs, the counts and the
   `loadavg` posted).
4. Debug and Release build 0 warnings; the Release assemblies carry no `Digest`/`ASSERTION`.
5. The record: the check's lines from `runs/<stamp>/` on the ticket; the comment; close; one line on
   #156's *Decisions so far*; stamp this brief; the next ticket's pointer (#161, the wiring and the gate).
