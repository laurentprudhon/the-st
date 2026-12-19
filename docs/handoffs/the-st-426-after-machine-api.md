# #426 — S1 after-record: the machine pauses on a condition and shows

Written 2026-12-19 on the owner's host (WSL), off `origin/main` at `deacf13c` (the handoff brief's
own commit). Branch `426-machine-api`; four code/doc commits before this record:

- `2ae39112` — A1/A2/A3/A4 in `TheST.Machine`: the pause machinery, the live debugger interfaces
  (owner's correction of this session), the RAM history, the 14 channel homes
- `a7b15b85` — A6: `check-mem-history`, `check-machine-api`, Program dispatch/usage, `validate.sh`
  rows; `StoreChecks` writes pass the new instant
- `860adb34` — A4: `design/analysis-toolchain.md` §3.2 "as landed" block + coverage table
- `756cc986` — gate rows count their own `  ok  ` lines (18 mem-history, 33 machine-api rows)

## The owner's correction, applied

Mid-session the owner corrected the shape of `MachineView`:

> "no, i didn't want a separate machineview object. my vision : the machine, all the chips, signals
> and buses each implement a public interface aimed for the debugger, exposing only what it needs;
> the debugger receives a reference to the machine object, but typed as this interface. the machine
> interface only exposes the chips interfaces, and so on. this way it is very efficient, and things
> stay in sync"

What landed instead of the brief's `MachineView` class and `Sample(now)` structs:

- **`MachineView` is a public interface implemented by `Machine` itself.** `Machine.View` returns
  `this` typed as `MachineView`; the engine holds that reference and passes it to every condition.
- **Each part implements its own interface over its live state:** `ICpuView` (M68000),
  `IScuView`+`IMemoryView` (SystemControlUnit), `IVideoView` (Video), `ITimersView`
  (TimersAndEvents), `ISoundView` (Sound), `IDiskView`+`IFloppyView`+`IDriveView`
  (Disk/Floppy/DiskDrive), `IControllersView`+`IAciaView` (Controllers/Acia6850), `IBlitterView`
  (Blitter), `IBusView` (BusGrant), `IWireLog` (ValueLog).
- **No copies, no snapshots, no `Sample(now)` structs:** a member reads the chip's own field at
  that instant, so the view cannot drift from the machine. `MachineView` exposes only the chip
  interfaces, `IDiskView` exposes the FDC and both drives, `IControllersView` exposes both ACIAs.
  No interface has a setter (row in `check-machine-api`).
- The simple call shape:

```csharp
var engine = machine.Engine;
engine.BreakWhen = Breaks.Instructions(machine);      // or AtTime, ChipStep, ChipRuns, AtPc,
if (engine.RunUntil(Breaks.ChipRuns(machine, machine.Cpu, 1_000), endInstant))
{
    MachineView view = machine.View;                  // the machine itself, typed as the interface
    Console.WriteLine($"{view.Instant} pc={view.Cpu.PC:X6} d0={view.Cpu.D0:X8}");
    engine.Resume();
}
```

`Engine.RunUntil` and the one-shot `BreakWhen` (cleared by the firing run) are the two conveniences
added beside the design's names; `Engine.Run` now returns the instant it stopped at.

## Commits and what moved

- **A1 — pause machinery** (`2ae39112`): `BreakCondition(long instant, in ChipRuns runs,
  MachineView view)`; `Engine.BreakWhen` (cleared when it fires), `Paused`, `Resume()`,
  `long Run(long)` (returns at once while paused, drains nothing), `RunUntil(condition, endInstant =
  long.MaxValue)`; `ChipRuns` readonly struct over `Engine._runs` (Count, indexer by index and by
  `Chip`, `IndexOf(Chip)`, `Total`), incremented once per resume that ran in `ExecuteDate`,
  `ExecuteImmediate` and `Execute` beside `cont.MoveNext()`. The queued-entry class `Resume` was
  renamed `QueuedResume` (the method `Resume()` could not share its name).
- **A2 — memory history** (`2ae39112`): `Ram` keeps four parallel arrays (value stays in `_bytes`,
  so `MachineBytes` is still the zero-copy span): `_setAt`/`_prevSetAt` filled `-1`, `_prev`;
  `Write(..., word, at)` stamps both lanes, `WriteByte(..., value, at)` one lane, same-value writes
  stamp too (T8); `SetAt`/`Previous`/`PreviousSetAt`; `Refresh` stamps nothing (T7). SCU:
  `AccessRam(..., long instant)`; `Access` passes its slot instant, `BurstCycle` passes its
  `instant`; `TranslateRam`/new `CellOf` shared with `IMemoryView`.
- **A3/A4 — interfaces, channels** (`2ae39112`, `860adb34`): the interface files
  (`MachineView.cs`, `ChipView.cs`, `*.View.cs` beside each chip) replace the brief's `Sample(now)`
  structs; 14 internal channel homes registered in `Channels.cs`, slots 0x47–0x54 (`CPU registers`,
  `CPU prefetch`, `video pixel`, `timer D`, `PSG registers`, `PSG envelope`, `audio FIFO`, `blitter
  operation`, `IKBD input`, `FDC transfer`, `disk DMA`, `IKBD buffers`, `SCU registers`, `drive
  state`). Registering appends no record; writers are the findings' follow-up (a folded anchor would
  move both folds and need the owner's bless).
- **A5 — host and seam untouched**: `MachineHost` and `Seam` code not edited;
  `check-host-loop` and `check-seam` pass in the gate.
- **A6 — witnesses and gate rows** (`a7b15b85`, `756cc986`): `check-mem-history` (18 rows),
  `check-machine-api` (33 rows, Debug only; Release prints the refusal sentence), dispatch/usage,
  `validate.sh` rows added.

## Witnesses

| witness | reading |
|---|---|
| Debug `boot --frames 1400` fold (no record added) | digest `6b42ff6e0f5851a1…`, stream `859b48161cebc5…`, `frames_to_desktop=939` — equal to `scripts/cpu-shape-check.sh`'s constants (unchanged; no bless owed) |
| `check-mem-history` | PASS, 18 `ok` rows — word write stamps both lanes; second write moves the pair; byte write leaves the other lane; same-value write still stamps; Refresh stamps nothing; MachineBytes span; instant 0 ≠ −1 |
| `check-machine-api` | PASS, 33 `ok` rows — paused-and-resumed 20-frame boot's `DigestWords` equal the plain run's 644 243 words word for word; Paused freezes `Run`/MachineTime/batches/pops; fixture counters 5 dated wakes = 5 resumes, awaited write = 2 pops / 1 resume; AtTime 3 000, ChipStep 4 000 then 5 000 re-armed, ChipRuns+3 8 000, All 10 000, Any 11 000; Instructions(10) fires at boundary 1 304 after 9 before and 10 at fire; AtPc fires at 253 800 with PC equal; MemoryChanges fires at 50 504 with `SetAt` 50 504; Record fires at 69 296 with the newest Group record at that instant; 15 interfaces read-only, each part implements its own |
| G8 alternating pairs (Release `boot --frames 1400`, branch vs parent `deacf13c`, 3 pairs AB/BA/AB, `pops_per_frame` 38 572.2 identical both sides, `n` 1 329, desktop 939, alloc 0.00, loadavg 1.03–1.47) | parent overall 7.64 / 8.14 / 7.94 ms (desktop 6.99 / 7.22 / 7.27); branch overall 7.59 / 7.63 / 7.59 ms (desktop 6.88 / 6.82 / 6.94); delta (parent − branch) +0.05 / +0.51 / +0.35 ms overall, +0.11 / +0.40 / +0.33 on the desktop — branch not slower in any pair. Both trees were over the 7.50 absolute in that series (host reading; parent shared the red); the gate's own Release boot read **7.30 ms** in the final run (budget 7.50, 6.44 on the desktop; the earlier clean pass read 7.32 / 6.71), green. |
| `scripts/validate.sh` | **PASS**, run `runs/20261219T151510Z` on commit `756cc986` (clean tree). Rows: layers PASS, all existing checks green, `mem-history` 18 assertions, `machine-api` 33 assertions, G8 green **7.30 ms** a frame (budget 7.50, 6.44 on the desktop, n 1329, 38572.2 pops/frame), boot desktop 939. |

## Traps that turned out real

1. **A nested class and a method cannot share a name**: `Engine`'s queued entry class was `Resume`;
   adding `Engine.Resume()` required renaming the class to `QueuedResume` (internal, no behaviour
   change).
2. **`grep -c '   ok '` did not count the new checks** (they print `  ok  ` like `StoreChecks`):
   the first gate printed "0 assertions" on both new rows; fixed the two patterns in `validate.sh`
   (`756cc986`) and re-ran the gate — the stamp above is the final run.
3. **A sibling session's `boot` was running during the first G8 alternating series** (process
   `video-raster-design/... boot --frames 1400`); the first launch was refused by the precondition,
   the series above ran after the box was clear (loadavg 0.9–1.5 quoted with each pair), and both
   trees still shared the > 7.50 absolute in that series — the gate's single Release boot was green.
4. **The `MachineView` record-struct plan was the brief's, not the owner's**: the owner's correction
   of this session replaced it before any sample struct was written; the design doc's §3.2 "as
   landed" block records the interfaces and the coverage audit.

## Findings beside the ticket

- **Fixed in the branch**: the surface `Controllers.Sample(long)` vs `IControllersView` conflict was
  avoided by giving the live interface its own members (`Column`, `InputLines`, modes, buffers, the
  two ACIAs) and leaving #152's `Sample` record intact for Layer 2.
- **Registered, writer deferred**: fourteen channel homes (slots 0x47–0x54) for the coverage
  audit's uncovered changing fields; registering writes no record, so the boot pair is unmoved.
  Adding anchors into them is a folded-record change (moves both folds → owner bless, not #426).
- **Finding, no channel**: the Shifter's held block/paint run is the display output itself (the
  Tube's face; `FrameSnapshot`), not a logged signal.

## Next

Closing #426 frees **S2 (#427)** and **S3 (#428)**, both blocked only by it (build map #425).
