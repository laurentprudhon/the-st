# #747 (M1) — the between-wakes cost table: every component, every part, in host ms a frame

> **Handoff for `wayfinder:task` ticket M1** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base `60110d2f`; material on branch **`65-abl`** (`0027bbef`):
> the four measurement scripts, FINDINGS **§33**, and the map's brief
> `docs/handoffs/the-st-743-three-families.md`. M1 is **unblocked**; it is the measurement the owner
> asked for before any micro-optimisation ("we should measure the cost off all code parts for all
> components, have it in a table"). Its table feeds D1 (#752) and D2 (#753). No `src/` change.

## 1. the question

Where does a frame's host time go **inside the chips' wake bodies** — per component and per code part
— on the **reference workload** (the #65 guest, 11.0 ms a frame) and on the **desktop boot** (G8, 7.76
ms)? §31.2–§31.3 gave the boot's per-chip counts and ns-per-wake (the census); this ticket adds the
column they lacked: **the body split by named code region** (which functions inside the chip's
continuation absorb the ticks). Deliverable: one table, component × code part × host ms a frame, on
both workloads, with evidence tiers, committed as a FINDINGS section (§33's follow-up or a new
section) and its method (recipe) written down; the instrument stays scratch.

## 2. §0 — the one thing first

```bash
cd <worktree on 65-abl>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo
python3 scripts/measure-reference.py --tag smoke      # 11.0-11.3 ms, 24 950 568 instr, 58 364.8 pops/f
```

Then build the **census scratch copy** (§31.1's recipe): a copy of the tree outside the checkout with
`WakeCensus.cs` and one call at each of the engine's three resume sites (`ExecuteDate`,
`ExecuteImmediate`, `Execute(QueuedResume)` in `Engine.cs`), its counters keyed per chip. The
recipe of §31.1 is the prior art — **re-read it before writing a line**: it enumerates the work
counters it reads per chip (CPU bus cycles + instructions; SCU bus answers, groups, events, line
ends, faults, register writes, acknowledgements; Video groups, pixels, loads, reloads, palette
replays; Timers expiries, DE counts, IRQ assertions, register writes, TAI edges, acknowledges;
Sound reads/writes, block completions, samples drained, request edges, words latched, envelope
steps, tone toggles; Controllers columns, bytes, events; ACIA; Blitter accesses/grants/transfers;
Disk reads/writes/bursts).

**Smoke the scratch build before trusting it**: the census build changes no record stream — its
counts must reproduce a plain Debug run's folds (`run.digest`, `run.stream`, and the deterministic
`run.state` counters: instructions, bus_cycles, groups, queue_pops, subscriptions, stale_wakes). On
the reference workload the Debug baseline of today's tree is **digest
`4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`, stream
`f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, instructions 9 688 693,
frames_to_desktop 380, batches 40 276 303** at 1 400 frames. If the census build moves them, it is not
inert and its numbers are not quotable.

## 3. what is already known (the prior art to extend, not redo)

**The boot, 1 400 frames, Release, `faadfc2f` (FINDINGS §31.2–§31.3):**

| chip | resumes/frame | ns a wake | ms a frame | share | machinery ns | body ns |
|---|---:|---:|---:|---:|---:|---:|
| CPU | 36 980.3 | 171.2 | **6.33** | 50.7 % | 2.9 | 168.3 |
| SystemControlUnit | 67 386.6 | 76.1 | **5.13** | 41.1 % | 2.7 | 73.4 |
| Video | 4 401.5 | 143.2 | **0.63** | 5.0 % | 2.9 | 140.3 |
| TimersAndEvents | 2 195.8 | 118.1 | **0.26** | 2.1 % | 3.1 | 115.0 |
| Controllers | 455.3 | 219.3 | 0.10 | 0.8 % | 2.9 | 216.4 |
| Sound | 1.0 | 17 722.9 | 0.02 | 0.1 % | 8.6 | 17 714.3 |
| **the chips** | **111 422.1** | | **12.48** | 100 % | **0.31** | **12.16** |

Method of that table (reuse it): a `Stopwatch.GetTimestamp` pair around the engine's dispatch and one
around the continuation, in a scratch build, alternating three runs each — the in-situ rent of a pair
is **17.03 ns** and every figure has one pair subtracted; "machinery" is `DropDate`/`Disarm`, the clock
write, the debug hooks and the continuation's structure; "body" is the continuation itself. Closure:
12.48 ms of chips against the clean boot's 12.42 ms. The census build's own frame reads 12.85 ms
against 12.42 — **quote shares and counts, never a frame mean from the census build**.

**The reference workload, 2 400 frames, Release** (§33.2): window mean 11.0 ms, `pops_per_frame`
58 364.8, `subscriptions_per_frame` 133 157.6, 23 483 interrupts, 306 736 blitter words, 58 FDC
commands; the **floor** (guest with no blocks) 7.76 ms, `pops/frame` 59 562.1, `subs/frame` 97 026.1.
The per-chip split has never been taken on it — this ticket's first new number. Expect the DMA sound
channel to dominate the difference (only-dma is +2.74 ms and +40 486 subs/frame: §33.3).

## 4. the new column: the body split by code part

The census bracket stops at "the continuation". Split it by instrumenting **named regions inside a
chip's body** in the scratch copy (a pair opened/closed around the call to each named method; one
pair's rent is 17 ns, so only regions taking more than ~1 µs a frame are worth a pair — or
accumulate per-region counters and sample every Nth call to amortise the rent). The order is by
share: **CPU (6.33 ms) and SCU (5.13 ms) are 91.8 % of the chips' bill on the boot** — do those two
to per-part resolution; the rest (Video 0.63, Timers 0.26, Controllers 0.10, Sound 0.02) need only a
coarse split, unless the reference workload moves them (Sound will: the DMA channel plays).

Code parts to name (the method that owns each region, in `main` at `60110d2f`):

| chip | parts (method, file:line) |
|---|---|
| CPU | the instruction loop's frame: boundary → take exception → execute the word → close instruction (`M68000.cs` `Run`/`RunLoop` around `:1498`); bus cycle begin/end (`M68000.Bus.cs` `BeginCycle`/`EndCycle`); the grant wait (`M68000.Arbitration.cs`); the microcode scripts (`M68000.Scripts.cs`); `WaitForStop` (`M68000.cs:1667`) |
| SystemControlUnit | `ConsumeBusRecords` (`SystemControlUnit.cs:442`), `ConsumeGrantChain` (`:1064`), `ApplyReset` (`:400`), `ConsumeSoundRequest` (`:477`), `PerformBusCycle` (`:725`), `NextEvent` (`SystemControlUnit.Raster.cs:410`), `HandleEvent` (`:512`), `BurstCycle` (`:1151`), `EndBurst` (`:1195`), `SoundSlotIsOwed`/`SoundSlotAt` (`:500`, `SystemControlUnit.Sound.cs:374`), `RecomputeIpl` (`SystemControlUnit.Combiner.cs:111`) |
| Video | `ProcessGroup` (`Video.cs:1020`), `TryEmitLowBlock` (`:248`), `EmitLowBulk` (`:759`), `EmitOne` (`:891`), `AdvancePixelClockBefore` (`:665`), `ApplyDeUpTo` (`:589`), `DrainGroupsBefore` (`:1111`), `FlushHeld` (`:192`), `FlushRun` (`:136`) |
| TimersAndEvents | `Run` (`:197`), `NextDeadline` (`:292`), `ExpireTimerA/B/C/D` (`:1078/1107/1125/1145`), `UpdateTimerA/B/C/D` (`:949/992/1030/1049`), `SetPending` (`:1232`), `RecomputeIpl` |
| Sound | `Run` (`Sound.cs:1389`, a `ValueTask` coroutine), `PublishRequest` (`:1365`), the block/DMA path; counters `BlockCompletions` (`:1735`), `WordsLatched` (`:1920`), `SamplesDrained` (`:1923`), `RequestEdges` (`:1932`), `Underruns` (`:1926`), `SlotOverruns` (`:1929`), `ToneToggles` (`:1767`), `EnvelopeSteps` (`:1792`), `NoiseShifts` (`:1776`) |
| Blitter | `PerformAccess` (`Blitter.cs:723`), `BeginWord`/`FinishWord`, `FetchSource`, `Merge`, `ReadWord`/`WriteWord` (`:909`/`:916`) |
| Disk / FDC | `Disk.Register`/`RegisterZero`/`RegisterOne` (`Disk.cs:220/241`), `Status` (`:340`), the FDC's `Search` (`Floppy.cs:2136`) and sector read |
| Engine (the non-chip part) | `Run` (`Engine.cs:247`), `NextInstant` (`:315`), `DrainInstant` (`:354`), `ExecuteImmediate` (`:819`), `EnqueueResume` (`:867`), `HoldDate`/`DropDate` (`:463`/`:513`) — §31.3 put the whole engine's resume path at 2.7–3.1 ns a wake (0.31 ms a frame); split it only if the sum does not close |

**Acceptance for the table**: (a) every cell has an evidence tier (`counted` from the census build,
`derived` from a share × total); (b) the parts of a chip sum to that chip's measured body time
within the pair spread; (c) the chips sum to the clean workload's frame within the spread (the §31.3
closure test: 12.48 vs 12.42); (d) the same table on the boot so the two readings can be compared;
(e) the census counts (resumes, work deltas, "no work" share) beside the times, since they are
deterministic.

**A note on alternatives that are not installed**: `perf` is absent on this box (`perf_event_paranoid=2`)
and `dotnet-trace` is not installed. A sampling profiler would be the cheaper way to find the hot
code parts; if you want one, download `dotnet-trace` (a `dotnet tool install -g dotnet-trace`) and say
so on the ticket — the repo's convention for now is the scratch Stopwatch instrument with its recipe
in FINDINGS.

## 5. what a closed M1 shows

A comment on #747 + a FINDINGS section with:

1. the boot table and the reference-workload table (component × part × ms/frame, shares, ns/wake
   machinery/body, counts);
2. the reconciliation (chips vs clean frame; parts vs chip);
3. the **ranked list of the three or four code parts** whose cost is worth attacking, handed to D1
   (#752) — with each part's share of the frame and the reason you think it can move (e.g. "SCU
   `NextEvent` 0.9 ms because it re-evaluates 12 conditions per wake"; "Video `TryEmitLowBlock` 0.4
   ms for 16 pixels a group"; "CPU instruction loop X ms at 1.28 wakes a bus cycle");
4. the recipe (scratch path, the pairs' placement, the rent subtracted).

## 6. traps

- **The census build is not timing-inert**: §31.1 gave 12.85 vs 12.42 ms for the instrumented frame.
  The counts are exact; the times are shares of a taxed frame — quote the shares and the counts, and
  take the clean frame mean from a plain Release run of the same workload.
- **The count of resumes is not the count of pops**: `queue_pops` counts queued wakes; a held date
  (#40) is a resume with no pop; `stale_wakes` is a pop that resumes nothing. The census's table
  reconciles them (§31.2's "the machine" row): `pops/frame 68 251.5 = 68 161.8 wire + 89.7 stale`.
- **A zero work delta is a wake that found no work** — that is the signal M3 (#749) uses; keep the
  per-chip work counters in the instrument so M3 can reuse the build.
- **One instrument, three tickets**: M1, M3 (mute-and-compare) and M5 (the sound-path census) all
  need this scratch census build on the reference workload; write it once, in a shared scratch
  outside the checkout, and record its path in the ticket (scratch is rent, FINDINGS §14 — do not
  commit it).
- **`--keep-frames`** with `--pexec`; window from frame 1400 (the child starts ~1277); progress words
  at `$F000+4n` and the Fopen handle at `$F080` in the peeks.
- The reference workload's `--skip` rebuilds the guest from the script (the image is regenerated on
  every `measure-reference.py` run unless `--disk` names one).

## 7. reading list

1. FINDINGS §31.1–§31.3 (the census instrument, the per-chip table, the pair rent and closure), §33
   (the reference workload and its ablation), §18 and §22 (the earlier instrument and its traps).
2. `src/TheST.Machine/Engine.cs` (Run, NextInstant, DrainInstant, the resume sites), `Chip.cs`
   (Arm/Disarm), `SimTask.cs` (the continuation).
3. `docs/handoffs/the-st-743-three-families.md` §3 (what the tree hands you) and §6 (traps).
4. `docs/handoffs/the-st-751-sound-path-census.md` and `the-st-749`-equivalent §4 — the other two
   users of this instrument (tickets #751 and #749).

## 8. what not to do

- No `src/TheST.Machine` change; no committed instrument; no frame mean from the census build.
- Do not quote §31's numbers as today's: the tree moved (#738 landed Timer D's gate; the boot row is
  7.76 ms now against §31's 12.42) — re-take the boot table on `65-abl`'s base.
- One ticket a session: M1 answers "where does the time go"; it does not propose an optimisation as
  landed work — the ranked list goes to D1 (#752) as evidence.
