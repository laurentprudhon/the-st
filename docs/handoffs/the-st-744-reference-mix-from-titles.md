# #744 (W1) — the reference workload's mix, counted from the titles we can play

> **Handoff for `wayfinder:task` ticket W1** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base `60110d2f`; the material is on branch **`65-abl`** (`0027bbef`):
> `scripts/make-reference-disk.py`, `scripts/measure-reference.py`, `scripts/ablate-reference.py`,
> `scripts/ab-reference.py`, FINDINGS **§33**, and the map's brief
> `docs/handoffs/the-st-743-three-families.md`. W1 is **unblocked**; its answer feeds W2 (#745, the
> owner's mix ruling), and W3 (#746) re-measures after it. Nothing in `src/` changes here.

## 1. the question, and why it exists

The reference workload's seven blocks (`compute`, `palette`, `blit`, `ym`, `dma`, `timerb`, `disk`)
were sized from the chips' documentation and §31's census buckets — **not** from what titles do.
FINDINGS §33.1 says so, and the owner asked *"are all components tested, do we have the right mix of
each type of activity?"* W1 delivers the table that answers it: what a real ST title asks of the
machine, per frame, so W2 can rule a mix from counts.

**Deliverable** (the ticket's own words): an **activity → per-frame range** table (min / median / max
over the titles, N beside every row) to encode in `REFER.PRG`, plus the list of paths the titles
never or rarely exercise. A comment on #744 with the table, the sample, the recipe and the run id(s);
the numbers are also a FINDINGS §33 addendum (second reading) if the owner asks for a commit.

## 2. §0 — the one thing first

```bash
cd <worktree on 65-abl>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo
uptime                                                   # record loadavg; see §6
python3 scripts/measure-reference.py --tag smoke         # ~35 s: must read 11.0-11.3 ms + the peeks
```

Then confirm you can boot one title and read its activity before building anything: pick a `playable`
entry from §3, `tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 1200
--keep-frames --floppy <image> --out /tmp/w1-probe` and read `run.state` (the counters in §4 are
already there for the whole run).

## 3. the population (counted 2027-01-02, not stated)

- `~/the-st-software/data/emulation/runs.jsonl` — 2 954 entries, 5 590 runs (fields: `entry_id`,
  `sha256`, `name`, `title`, `rom`, `disks`, `verdict`, `note`, `seconds`, `menu`, `crash`, `steps`,
  `shots`). Verdicts: **playable 412**, title_only 1 241, menu_only 363, hang 2 034, no_autoboot
  1 148, crash 199, error 177, skipped 16 (`rom`: emutos 2 910, tos162 2 680).
- `~/corpus-cache/emu/<entry_id>/{emutos,tos162}/save.st` — 1 555 entries with an emulated state.
- `~/corpus-cache/scratch/manual-ten/<entry_id>/*.st` / `*.stx` — a hand-picked ten (Dungeon Master
  STX, Zak McKracken, Bad Dudes vs Dragon Ninja, Afterburner, Stunt Car Racer, Lotus II, Captain
  Blood, Another World, Mega lo Mania, Carrier Command).
- `~/the-st-software/data/catalogue.db` has the `emulation_run` schema (`observed` in
  `no_boot|desktop_only|title_only|menu_only|cracktro_only|black|crash|hang|refused`,
  `first_gameplay_frame`, `vbls`, `recipe`), currently 0 rows — the JSONL is the live store.
- The tree's own play row is `check-play [--floppy PATH]` (`tools/validation-harness/CheckPlay.cs`):
  the owner's Rick Dangerous image with an S4 schedule, windows boot/title/briefing/play; the image
  is the owner's and not in the tree (ADR 0010 §4), so that row is a documented skip without it.

**Sample design to settle on the ticket**: `playable` (412) and `title_only` (1 241) are the two that
reach a screen; `hang`/`crash`/`no_autoboot` are not candidates for a workload. A defensible sample
is N ≈ 20–30 titles across the two classes and the two ROMs, **documented as a list of entry_ids**;
state the selection rule (e.g. first 15 playable on EmuTOS 1.4 + first 15 title_only on TOS 1.62) so
the census is repeatable, and say "N of M, not a random sample".

## 4. what to count, and where each number comes from

Per title, in a **steady-state window** (see §5): frames after the title/menu has appeared, e.g.
frames 600–1200 when nothing is being keyed. Two sources, use both:

**(a) `run.state` counters, already per run** (the harness's own totals; divide by the window's
frames — `measure-reference.py --window` gives the mean but not per-counter deltas, so take the state
at the start and the end, or wrap `boot` in two runs and subtract):

| activity | `run.state` field | notes |
|---|---|---|
| instructions / bus cycles | `instructions`, `bus_cycles` | the guest's own load |
| SCU wakes / groups | `queue_pops`, `groups`, `pops_per_frame` | `groups` = video 16-pixel groups (4 001/frame on our reference guest) |
| interrupts by source | `interrupts`, `timer_c`, `timer_b_counts`, `timer_d` | `timer_c` counts at 200 Hz (≈4/frame is TOS's tick); `timer_d` > 0 means the title uses Timer D (e.g. Spectrum 512) |
| FDC/disk | `disk_commands`, `disk_bursts`, `disk_interrupts`, `disk_fdc_search_revs`, `disk_fdc_lost` | commands over the window → a minute = × 50 × 60 / frames |
| blitter | `blitter_transfers`, `blitter_accesses`, `blitter_grants`, `blitter_yields` | words = `blitter_accesses` |
| DMA sound / sound | no `sound_*` line today — use the census (b) or `--peek` of `$FF8901` (SCNTL), `$FF8921` (SAMPMOD) | mode (mono/stereo, rate) and on/off |
| desktop/guest state | `waits=`, `pc` (at the end), `peeks` of guest words | to confirm the title reached a screen |

**(b) the census build for register activity** — FINDINGS §31.1's instrument is a scratch copy of the
tree with `WakeCensus.cs` and one call at each of the engine's three resume sites; it **already
counts the guest's MFP register reads per register** (§31.4: 2 515 373 reads of GPIP `$FFFA01` in a
1 400-frame boot). W1 needs the same instrument extended to a general **I/O write-and-read
histogram** over the guest's address space for the counters that `run.state` does not carry:

| activity | addresses to histogram | how to turn it into per-frame counts |
|---|---|---|
| YM2149 writes | `$FF8800` (select) + `$FF8802` (data) | data writes = register writes a frame; also gives which registers (tone/envelope/noise/mixer) |
| palette writes | `$FF8240`–`$FF825E` | words a frame (palette rotation) |
| scroll / raster | `$FF8264` (fine X), `$FF8265` (fine Y), `$FF8260` (mode), `$FF820A` (sync/50–60) | writes a frame, mode and rate held |
| blitter registers | `$FF8A00`–`$FF8A3D` | commands (`$FF8A3C` writes = transfers), LOP/HOP written at `$FF8A3A` (histogram the value) |
| sound DMA | `$FF8901` (SCNTL), `$FF8921` (SAMPMOD), `$FF8900`–`$FF8913` | on/off, rate, mono/stereo |
| video base / counter | `$FF8201/03/05` (base), `$FF8207/09` (counter), `$FF820D` | tells a double-buffer flip from a single screen |
| MFP | `$FFFA00`–`$FFFA2D` | the GPIP poll share: reads of `$FFFA01` per frame (see §6) |

A simpler (and sufficient) alternative for the write histogram if extending the census is not
wanted: the harness's `CycleObserver` (`machine.Cpu.Emulator.CycleObserver` — one callback per bus
cycle with `isWrite`, `functionCode`, `address`, `data`, `src/TheST.Machine/Cpu/M68000.Bus.cs:337`)
counted in a scratch harness copy: a few lines, and it gives the per-address histogram directly for
one title at a time.

**How many frames to sample**: the window's length should cover a whole number of the title's own
cycle (a scroll step, a music bar) — 500–1 000 frames per title is enough for the counters above to
stabilise (±2 %), and `run.state`'s totals over the window are exact integers.

## 5. from counts to ranges in `REFER.PRG`

For each activity, take the **min / median / max** over the titles that use it and record N (how many
of the sample). Then the ranges become the block sizes in `scripts/make-reference-disk.py`:

- `blit` — words/frame, and LOP mix (copy vs fill vs mask); the guest's 288 words / 304 accesses is
  ~1/28 of a full-screen blit (`design/blitter.md`: 16 000–48 000 bus cycles) — expect titles to sit
  somewhere between a scroller (a few thousand words) and a screen switch (8 000 words).
- `palette` — words/frame (the guest's 16).
- `ym` — data writes/frame and which registers (the guest's 4 tone-A writes; music drivers do more and
  touch the envelope/noise).
- `dma` — on/off share, rates and mono/stereo actually seen (the guest is mono 12 517 Hz loop).
- `timerb` — interrupts/frame (the guest's ~10 at 500 Hz; TOS's own 200 Hz tick is free). Also record
  whether titles use `timer_d`/`timer_a` at all (the census will show).
- `disk` — FDC commands/frame over a title's game loop (loads happen in bursts, not every frame —
  the guest's one Fread every 4th frame may be far too steady; say so from the numbers).
- `compute` — instructions/frame and the **spin share** (see §6): a title's frame is its own work plus
  however much polling it does.
- **Coverage gaps**: list what the sample never writes (mid/high-res, overscan, `$FF8264/65` scroll,
  blitter HOG/smudge/skew/halftone, YM envelope/noise, DMA sound stereo/16-bit, Timer A/D, IKBD/mouse
  polls, FDC search retries on STX, …) — this list is as valuable as the ranges.

## 6. the traps that will distort a census

- **The desktop's own poll is in every title's boot** — EmuTOS's empty-drive `timeout_gpip` loop reads
  GPIP (`$FFFA01`) 1 796.7 times a frame on the bare boot and 398 with the disk mounted (§31.4). It
  is the guest's behaviour, not the machine's; measure the title's *steady state*, and report
  GPIP reads/frame beside the rest as the polling indicator.
- **A title screen is not its game**: `title_only` gives you the title's presentation loop; if the
  census wants the playing frame, it must drive input (`--scancode`/`--stick`, as `check-play` does)
  or say plainly that the sample's windows are title/menu loops.
- **The ROM matters**: TOS 1.62 vs EmuTOS 1.4 change what the boot does and what the title finds
  (the corpus records both as `rom`); state which ROM each row was taken on (the harness takes
  `--tos roms/...`).
- **STX / multi-disk / copy protection**: `.stx` images run the FDC's search path (the corpus has
  `disk_fdc_search_revs` for a reason); a 2-disk `set_id` needs disk 2 swapped in, which `boot` has no
  verb for — exclude or note it.
- **The box's load moves wall times only**: use `run.state` counters (deterministic) for this ticket;
  no wall reading is needed here, so loadavg does not touch the answer. Say so, and record it anyway.
- **`--keep-frames`** for any run with `--pexec` (not needed for plain boots).
- **A window that starts before the title appears** counts the boot: check `pc` / a peek of the
  title's own screen state (as `check-play`'s five peeks do) before the window opens.

## 7. reading list

1. FINDINGS §33 (the workload and why the mix is uncalibrated), §31.4 (the GPIP poll and the Timers
   wake count), §31.1 (the census instrument: what it counts per chip, that it is inert in counts
   and not in timing).
2. `scripts/make-reference-disk.py` (the blocks and their sizes), `scripts/measure-reference.py`
   (`run.state` fields captured, window/peek handling), `tools/validation-harness/CheckPlay.cs`
   (how a play workload is scheduled and graded).
3. `tools/validation-harness/BootCommand.cs` (`--window`, `--peek-at`, `waits=`, the counters written
   to `run.state` around lines 1660–1720), `M68000.Bus.cs:337` (`CycleObserver`).
4. `~/the-st-software/data/emulation/runs.jsonl` and `~/the-st-software/tools/` (the corpus pipeline's
   own README); `docs/handoffs/the-st-743-three-families.md` §6 (the traps in one place).
5. The map #743's Notes (the three families, the witnesses and the rules).

## 8. what not to do / what a closed W1 shows

- Do **not** change `REFER.PRG` in this ticket (that is W3, after the owner's W2 ruling) and do not
  touch `src/TheST.Machine`. W1 is a census.
- Do not quote a single title as "what titles do": every row carries N, and the selection rule is
  written on the ticket.
- A closed W1: a comment on #744 with (a) the sample list (entry_ids, ROM, verdict class), (b) the
  activity table with min/median/max and N, (c) the proposed block ranges for `REFER.PRG` and the
  uncovered-path list, (d) the recipe (commands + the instrument used, scratch stays scratch).
  Then W2 (#745) opens for the owner's ruling; W3 (#746) follows.
