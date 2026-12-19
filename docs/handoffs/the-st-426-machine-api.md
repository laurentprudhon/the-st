# #426 — S1: the machine pauses and shows — Engine conditions, the machine view, the memory history

**Session brief, written 2026-12-19 on the owner's host (WSL).** Numbers taken on `bdec45b1`
(`origin/main` at write time — the design correction of #423 that made `MachineView` the machine's
interface for the debugger, not a copy of it). Ticket **#426** — S1 of the build map
[#425](https://github.com/laurentprudhon/the-st/issues/425), design
[`design/analysis-toolchain.md`](../design/analysis-toolchain.md) (#423) — is **open, unassigned, and
the frontier**: none of S2–S6 (#427–#431) is takeable before it. Single ticket; no alternative.

The design's §3 is the contract. Read §3.1–3.4 before writing a line: the names are the design's
(`BreakCondition`, `ChipRuns`, `MachineView`, `Breaks`, `Paused`, `Resume`, `Ram.SetAt/Previous/
PreviousSetAt`, `Sample(now)`), and the after-record quotes them.

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 426-machine-api /opt/data/the-st-wt/426-machine-api origin/main
cd /opt/data/the-st-wt/426-machine-api

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-426
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-stores   | tail -1   # stores PASS
$H check-phases   | tail -1   # phases PASS
$H check-scu-trace | tail -1  # scu-trace PASS          (~20 s, 9 ok rows)
$H boot --frames 1400 --out "$TMPDIR/fold" | grep -E 'digest_sha256|stream_sha256|frames_to_desktop'
# digest_sha256=6b42ff6e0f58…  stream_sha256=859b48161ceb…  frames_to_desktop=939   (~2 min, Debug)
bash scripts/check-layers.sh | tail -1   # layers PASS — Host → Emulator → Machine
```

The fold pair above is the colour bar of `scripts/cpu-shape-check.sh` (:443–445, `--frames 1400`,
Debug, from the repo root): **this ticket adds no record, so the pair must come back unchanged** and
no blessing is asked for. `boot --frames 300` fails its settle cut ("never reached the desktop") — it
is not a reading, use 1400.

## §1 — What the tree hands you

| the tree today | where |
|---|---|
| `Engine.Run(long endInstant)` is the only advance: `NextInstant()` → `MachineTime = t` → `BeforeBatch(t)` → `DrainInstant(t)` → `AfterBatch(t)` (Debug wraps the three in Stopwatch timing, release path the same calls) | `src/TheST.Machine/Engine.cs:178-221` (`MachineTime = t` at :196) |
| one instant, fully drained, three wake paths: `Execute(Entry, t)` (a queued wake, :812), `ExecuteDate(Chip, t)` (a held date, :442), `ExecuteImmediate(t)` (:721) — each checks `token != chip.WakeToken` first (stale → `StaleWakes++`, the chip **did not run**), then `DropDate`, `Disarm`, `chip.Clock = t`, Debug `WakeDispatch`, Debug `BeforeResume`, `continuation.MoveNext()`, Debug `AfterResume` | `Engine.cs:268-360`, :442-458, :721-750, :812-840; partials at :995-1004 (bodies in `Engine.Debug.cs`) |
| `Engine.Chips` (11 registered: Cpu 10, SCU 11, Video 12, Timers 13, Sound 14, Disk 15, Controllers 16, Controllers.Keyboard, Controllers.Midi, Blitter 17, ResetNetwork 9 — `Machine`'s constructor order); `Chip.Id`, `Chip.Name`, `Chip.Clock` | `Engine.cs:75`, `Chip.cs:30-60`, `Machine.cs:47-108` |
| `Engine.Logs` (all `ValueLog`s), `Engine.Log(Channel)`; a `ValueLog` is a ring, `DefaultCapacity = 256`, with `ValueAt(t)`, `NextValue(t)`, `IndexAtOrBefore(t)`, `OldestInstant`, `NewestInstant` | `Engine.cs:78,114`, `ValueLog.cs:37,111,128` |
| `Channel` = (kind `Wire`/`Internal`, id, name); internal ids are composed per chip as `(chip.Id << 8) | slot`; the catalogue in `Channels.cs`: `Register` slot 0, `FloppyCommand` 0x40, `KeyboardAciaReceive` 0x41, `MidiAciaReceive` 0x42, `KeyboardCommand` 0x43, `BlitterCommand` 0x44, `KeyboardAciaTransmit` 0x45, `MidiAciaTransmit` 0x46 | `Channel.cs`, `Channels.cs` |
| `Record` = (Instant, Seq, Channel, Driver, Mask, Value) | `Record.cs:20-26` |
| `Ram` = one `byte[]` of 1 MiB (machine byte order), `Read(bank,row,column)`, `Write(bank,row,column,word)`, `ReadByte(…,lane)`, `WriteByte(…,lane,value)`, `Refresh(row)` (a no-op), `MachineBytes` (the zero-copy span); the SCU writes it only in `AccessRam(physical, size, isWrite, lane, writeValue, ref data)` (:906-927), called at `:837` inside the bus cycle (`PerformBusCycle(Clock)` :296) and at `:1103`/`:1115` inside `BurstCycle(long instant)` (:1087) — **the instant is in scope at both sites** | `Stores/Stores.cs:32-67`, `Chips/SystemControlUnit.cs:296, 564, 830-840, 906-927, 1087-1120` |
| state samples that already exist: `SystemControlUnit.TraceSample Sample()` (:229), `TimersAndEvents.TraceSample Sample()` (:1280), `DiskDrive.Snapshot(long now)` (:703) and `DriveView View(now)` (:734); `Video.Mode` (:356), `PlaneLatch` (:349), `Raster` (:367), `Palette(i)` (:392) | `src/TheST.Machine/Chips/*` |
| `MachineHost`: `IsPaused` (:83), `Pause()` (:350), `Resume()` (:353), `Tick()` checks `IsPaused` (:337, :392), `RunTicks` (:468), `StepInstruction()` (:491-518) — loops `Engine.Run(MachineTime + 4)` until `Cpu.Emulator.Instructions` reaches target+1 (`StepGranularity = 4`, guard `StepGuardClocks = 200 000`) | `src/TheST.Emulator/Host/MachineHost.cs` |
| the seam's verbs: `power pause resume reset step-instruction run-ticks monitor boot-image port0 port1 volume disk-insert disk-eject`; `pause`/`resume` call `_host.Pause()/Resume()`; `reset` refuses while paused | `TheST.Emulator/Seam/Commands.cs:112-205` |
| the digest: Debug-only, folded in `Engine.Debug.cs` (`DigestWords` :29, `AfterRecordAppended` :175); `DigestArtifacts.Write` in the harness writes `run.digest`/`run.stream` | `Engine.Debug.cs`, `tools/validation-harness/DigestArtifacts.cs:30-68` |
| engine purity: `TheST.Machine` names no I/O, no thread, no clock; `check-layers.sh` is the witness | `scripts/check-layers.sh` |

Green and must stay so: the §0 readings (stores PASS, phases PASS, scu-trace PASS, layers PASS, the
colour fold pair 6b42ff6e… / 859b4816… at desktop 939).

## §2 — The asks, in order

### A1 — the pause machinery (`TheST.Machine`)

1. **`BreakCondition`**: `public delegate bool BreakCondition(long instant, in ChipRuns runs, MachineView view);`
   — the three objects of the ruling: the absolute machine time of the batch just drained, the
   per-chip counters, the view. One null test per instant when no condition is set.
2. **`ChipRuns`**: a `readonly struct` over the engine's `long[]` + the count (`Count`, indexer,
   `int IndexOf(Chip)`), **no heap**. One counter per `Engine.Chips` index. Incremented by one for
   each chip resume that actually runs (after the stale-token check, beside `cont.MoveNext()` — in all
   three paths, Release-compiled, not inside the Debug partials). Cumulative for the engine's life.
3. **`Engine`**: `BreakCondition? BreakWhen { get; set; }`, `bool Paused { get; private set; }`,
   `void Resume()`, and `long Run(long endInstant)` — returns the instant it stopped at
   (`MachineTime`). While `Paused`, `Run` returns at once and drains nothing. In the loop: after
   `AfterBatch(t)` (both `#if DEBUG` branches), `if (BreakWhen is { } c && c(t, new ChipRuns(_runs),
   _view)) { Paused = true; return t; }`. No state to restore on resume: after `DrainInstant(t)` every
   entry at `t` is consumed, so the next `Run` continues at the next instant.
4. **`MachineView`** — **the machine's public interface for the debugger** (T1): one object, created
   once, owned by the machine — `Machine` has the chips, the `Ram` and the `Grant`; `Engine` holds the
   reference (the Engine does not know `Ram`) and passes it. Nothing is allocated, copied or
   snapshotted at the boundary. Members read the live state at `MachineTime`: `long Instant` (read
   from the engine, never carried), `ChipRuns Runs`, the chip samples (`Cpu`, `Scu`, `Video`,
   `Timers`, `Sound`, `Disk`, `Controllers`, `Blitter` — `readonly record struct`s built on access),
   `ushort Wire(Channel)`, `ValueLog Log(Channel)` (the ring, read-only), `Memory` (`Byte/Word/Long`,
   `SetAt`, `Previous`, `PreviousSetAt`, addressing through the SCU's own `TranslateRam`), the bus
   (`Wire(Wires.BR/BG/BGACK)` + the grant's state). No setters; no path into `Engine`'s writes.
5. **`Breaks`** (`static class`, `TheST.Machine`): `AtTime(long)`, `ChipStep(int chip)` (fires when
   that chip's counter grew since the previous call), `ChipRuns(int chip, long n)` (fires when it is
   ≥ its value at construction + n), `Instructions(long n)` and `AtPc(uint pc)` (the CPU's
   `Emulator.Instructions` / `PC`), `MemoryChanges(uint address, int bytes)` (any cell's `SetAt` >
   its value at construction — needs A2), `Record(Channel, Func<Record,bool>)` (a record on that
   channel since the previous call), `Any(...)`, `All(...)`. Stateful factories capture their
   baseline at construction from the engine/the view; cheap comparisons first (time, counters) and a
   chip read last.

Witness: **`check-machine-api`** (new harness command, Debug-only because it reads the digest) — a
run with a condition that fires at some instant, `Resume()`, run to the same end: its `DigestWords`
equal the plain run's word for word; every `Breaks` factory fires at its expected instant; the
counters equal the resumes the engine counted (`Pops`, or a small driven fixture); `Paused` stops the
machine and `Run` returns at once; the view reads each chip's sample, the logs and memory.

### A2 — the memory history (`Ram` + the two SCU call sites)

1. **Four parallel arrays per byte cell** (the SoA of design §3.3): `_bytes` **the existing value
   array** (so `MachineBytes` stays the zero-copy span, T6), `_setAt` (`long[]`, filled `-1`),
   `_prev` (`byte[]`), `_prevSetAt` (`long[]`, filled `-1`) — 18 MiB for the 1 MiB population.
2. **`Write(int bank, int row, int column, ushort word, long at)`** stamps both lanes with `at`;
   **`WriteByte(int bank, int row, int column, Lane lane, byte value, long at)`** stamps that lane
   only. Every write stamps, **even when the value is unchanged** (T8): the old pair moves into
   `Previous`/`PreviousSetAt`.
3. **Accessors**: `long SetAt(int,bool…)`, `byte Previous(...)`, `long PreviousSetAt(...)` per lane;
   `-1` = never written.
4. **The instant** comes from the caller: `PerformBusCycle(Clock)` → `Clock`; `BurstCycle(long
   instant)` → its `instant` (T5). `Refresh` stamps nothing (T7).
5. **Reads pay nothing**; `Read`/`ReadByte` unchanged.

Witness: **`check-mem-history`** (Debug or Release, no digest) — a word write is 2 cells, `SetAt ==
at`, `Previous`/`PreviousSetAt` empty; a second write moves the pair; a byte write leaves the other
lane's history alone; a same-value write still moves `SetAt`/`Previous`; `SetAt == -1` on untouched
cells. Then **G8**: the Release `boot --frames 1400` row before/after (see §3).

### A3 — the chips' state samples

`CpuState`, `VideoState`, `SoundState`, `DiskState`, `ControllersState`, `BlitterState` as
`readonly record struct Sample(long now)` in each chip (`read` the fields from the chip's own
registers, the design's table in §3.2 gives the minimum: CPU d0–d7/a0–a7/pc/sr/prefetch/instruction
counter/bus cycle; Video mode/plane latch/palette[16]/pixel clock/DE; Sound PSG regs/envelope/DMA
requester/FIFO; Disk FDC command/status/track/sector/data/side/drive/motor + DMA address/count + both
drives (`DriveSnapshot` exists); Controllers IKBD mode/buffers + ACIA state + matrix; Blitter regs,
busy, operation). A sample is a read — no record, no log, no change. The SCU's and the MFP's already
exist (`Sample()`); the view exposes them all.

### A4 — the coverage audit

For each chip's `Sample` fields and each changing field of the machine: mark it **wire** (a `Wires.*`
channel), **channel** (an internal log, 256-record ring), **memory** (RAM cell history), or **no
history — channel added** (register it in `Channels.cs`, next free internal slots 0x47+; name it).
Land the table in `design/analysis-toolchain.md` §3.2 as a dated "as landed" block, and list the new
channels in the after-record. This is the ruling's "we need to make sure we have history for all
parts of the machine"; a field that changes and has no history is a finding, not an oversight.

### A5 — the host and the seam stay as they are

`MachineHost.StepInstruction()` may be re-expressed on `Breaks.Instructions(1)` (optional; its answer
`{"ticks":…,"instructions":…}`, guard and granularity stay); `pause`/`resume`/`reset`'s seam
behaviour is unchanged; `check-seam` and `check-host-loop` must pass. `Engine.Paused` (the
condition's pause) and `MachineHost.IsPaused` (the host loop's) remain two things (design §3.1).

### A6 — the gate rows

Add `check-machine-api` and `check-mem-history` to `tools/validation-harness/Program.cs` (dispatch +
usage, the Debug-only refusal sentence in Release where the digest is read) and to
`scripts/validate.sh`.

**Order**: A1 → `check-machine-api` green → A2 → `check-mem-history` green + G8 → A3 → A4 →
`scripts/validate.sh` → commit, push, PR or direct land as the repo's flow requires (the-st's
handoff skill: scripts/validate.sh is the gate, the folds are `scripts/cpu-shape-check.sh`).

## §3 — The bar to reproduce

- **Folds** (colour): `boot --frames 1400` (Debug, from the repo root) → digest `6b42ff6e…`, stream
  `859b4816…`, `frames_to_desktop=939`; mono `boot --frames 1400 --monitor mono` → `bba91c42…` /
  `1bcfebfc…`, desktop 929 — the constants of `scripts/cpu-shape-check.sh:443-445` and the mono
  pair. **Unchanged** — this ticket adds no record (the counters, the view, the RAM history are
  outside the record stream and the digest fold). No blessing asked; a moved pair means the change
  reached the machine's behaviour and is a bug.
- **G8**: the budget is the `frame_budget_ms` the harness reads (7.5 ms since #408); on this tree the
  row read 7.43–7.51 ms on a loaded host earlier the same day (desktop 6.91), so this ticket's
  write-path cost lands **on top of a tight budget**: measure the Release `boot --frames 1400` on the
  parent and on the branch, alternating, with `pops_per_frame` identical between them and each run's
  `loadavg` quoted; the perf skill's sign rule decides. If the history breaks the budget, report the
  numbers and the refinement inside the ruling's shape (also do not drop the history — the ruling
  requires it).
- `scripts/validate.sh` PASS (on a quiet host; the G8 row is one Release boot), including the two
  new rows. `scripts/check-layers.sh` PASS.

## §4 — Traps

**T1 — `MachineView` is NOT a copy of the machine.** The owner's correction of 2026-12-19, verbatim
(design §3.2): *"be careful, the MachineView should not be a copy of the machine, it would be way too
much expensive to allocate a new object like that at each batch boundary ! this should rather be the
public interface of the machine for the debugger"*. One object, made once, handed by reference; the
boundary allocates nothing, copies no chip, builds no snapshot. The condition is called ~24 000 times
a frame (`Engine.cs:199-201`); `new MachineView(…)`, a copied state struct, or `new
ChipRuns(array)` per call is exactly the defect being corrected. `ChipRuns` is a struct over the
existing array; each chip's `Sample` is a `readonly record struct` returned only when the condition
asks for it.

**T2 — counters by `Engine.Chips` index, not by `Chip.Id`.** Ids are sparse (9..17 and the two
ACIAs' own chips); index 0..10 is `Engine.Chips`' order. `IndexOf(Chip)` scans 11 entries — price it
once at construction, never per call.

**T3 — a chip "ran" only when its continuation ran.** In `Execute`, `ExecuteDate` and
`ExecuteImmediate` the stale-token check comes first (`StaleWakes++`, return — nothing ran); count
after it, beside `cont.MoveNext()`. The Debug `WakeDispatch`/`BeforeResume` partials are compiled
out of Release (ADR 0008 §6) — the counter cannot live there.

**T4 — the check goes after `AfterBatch(t)`** in both branches of `Run` (`#if DEBUG` has the
Stopwatch wrapper around the three calls). `if (Paused) return MachineTime;` at the head of the loop
so a call while paused drains nothing and writes nothing. Do not touch `BeforeBatch`/`AfterBatch`
(the Debug instruments and `drain_ms`/`instrument_ms` are not this ticket's).

**T5 — the instant at the two `AccessRam` call sites.** `:837` is inside `PerformBusCycle(Clock)`
(`:296` calls it with `Clock`); `:1103`/`:1115` are inside `BurstCycle(long instant)` (`:1087`) —
pass that `instant`, not `Clock`. `grep -n "AccessRam(" src/TheST.Machine/Chips/*.cs` lists exactly
three call sites; no other write path into `Ram` exists (`_ram.Write` only in `AccessRam`).

**T6 — `MachineBytes` stays the zero-copy span over `_bytes`.** Keep the value in today's `byte[]`
and add three parallel arrays (`_setAt`, `_prev`, `_prevSetAt`); a struct cell array would break the
span, the dumps and `ImageBytes`.

**T7 — `Refresh` is not a write** (`Stores.cs:62` is a no-op; call at `SystemControlUnit.cs:564`):
stamp nothing.

**T8 — a same-value write still stamps**: the ruling stores "the machine time it was set"; so
`Previous = value`, `PreviousSetAt = old SetAt`, `SetAt = at`. Pin it with a witness row. The
alternative (change-only) would be a change to the ruling — ask the owner, do not assume.

**T9 — G8 is measured, not assumed.** The RAM history is on the write path of every guest write;
the frame budget is tight (7.43–7.51 ms against 7.5). Run the Release G8 row alone on a quiet host,
alternating parent/branch, `pops_per_frame` identical, the sign rule from `the-st-perf-measurement`;
quote both series with their loadavg. Never edit `validate.sh` or a budget to pass.

**T10 — Debug-only stays Debug-only, Release-compiled stays compiled in.** `check-machine-api`
reads `DigestWords` → Debug-only (the refusal sentence pattern in `Program.cs`); the product surface
(`BreakWhen`, `Paused`, `Resume`, `MachineView`, `Breaks`, the Ram history) is in Release — ADR 0008
§6 is about the digest and the assertions, not about observation.

**T11 — `MachineHost.StepInstruction()` already counts the CPU's `Instructions`** (`:491-518`,
granularity 4 ticks, guard 200 000): re-expressing it on `Breaks.Instructions(1)` is optional; if
done, `step-instruction`'s answer and the seam's `check-seam`/`check-host-loop` rows stay as they
are.

**T12 — the shared clone and `origin/main` move.** Work in your worktree only; `git fetch` before
the push; the design doc `design/analysis-toolchain.md` is the contract — names come from it.

## §5 — Reading list

- **#426** (this ticket), **#425** (build map; S1's row and the slices S2 #427, S3 #428, S4 #429,
  S5 #430, S6 #431), **#423** (the design ticket: the six rulings of 2026-12-19 and the addendum on
  `MachineView`).
- `design/analysis-toolchain.md` §3.1–3.4 (Layer 1: the run, the view, the memory, the factories),
  §9 (the two checks), §10 (what stays open); study `research/st-disk-image-analysis.md` §9.
- `src/TheST.Machine/Engine.cs` (:75-78, :114, :178-221, :268-360, :442-458, :721-750, :812-840,
  :995-1004), `Engine.Debug.cs` (:29, :175, :199), `Chip.cs`, `Machine.cs` (:47-108), `Channel.cs`,
  `Channels.cs`, `Record.cs`, `ValueLog.cs`, `Stores/Stores.cs`, `Chips/SystemControlUnit.cs`
  (:296, :564, :830-840, :906-927, :1087-1120), `Chips/TimersAndEvents.cs` (:1275-1288),
  `Chips/DiskDrive.cs` (:703, :734), `Chips/Video.cs` (:349-392).
- `src/TheST.Emulator/Host/MachineHost.cs` (:83, :337, :350-353, :392, :468-518), `Seam/Commands.cs`
  (:112-205).
- Skills: `the-st-68000-core` (chip/timing laws), `the-st-perf-measurement` (G8 protocol), `the-st-
  virtual-chips` (a chip's state and its wires), `the-st-handoffs` (the after-record and the
  landing).
- **After the session**: `docs/handoffs/the-st-426-after-machine-api.md`; closing #426 frees S2
  (#427) and S3 (#428), both blocked only by it.
