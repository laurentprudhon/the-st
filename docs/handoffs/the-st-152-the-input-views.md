# the-st — after #149: the input views (#152), the map that closed, and the frontier it leaves

> **EXECUTED — #152 is CLOSED (2026-12-03).** Landed by `e05fa84` (the sample:
> `Controllers.Sample`), `8e81c8d` (the projection and `check-input-view`, 45 rows), `f391d19` (§5.7 of
> `design/input-path.md`) and the docs commit that carries this stamp. The gate ran on the rebased tip at
> **`runs/20261203T234634Z` — 998 `ok` rows, no red row**, G8 **`11.59 ms`** of the 12.00 budget (12.22 on
> the desktop, n 936, 39 077.2 pops a frame); the prediction above that G8 would be red was wrong on that
> run, and the parent series is quoted anyway: at the same `n`, parent `9d6b780` reads 12.24 / 11.45 / 11.51
> ms mean (desktop 12.58 / 12.12 / 12.37) against this tree's 12.05 / 11.65 / 12.32 (desktop 12.46 / 12.46 /
> 17.04 with one spike) — median delta **+0.09 ms** on the desktop window, inside the owner's +0.3 ms. The
> earlier, pre-rebase run of the same gate (`runs/20261203T233025Z`, 957 `ok`) was red at **13.16 ms**
> (desktop 15.06) with a parent that read 12.43–13.21 ms beside it: the same host, two windows, and both
> sides of every pair in one band.
>
> **The canonical pair did not move for this ticket.** Its own fold, taken on the pre-rebase tip, is the
> blessed `6aa71a0e…` / `d3e853f3…`. On the rebased tip it reads `78e5823b…` / `040b1316…` — #157's PSG
> landing, every count identical (instructions 6 203 510, bus cycles 14 730 748, pops 39 077.2, desktop
> 787), as that ticket's own handoff records and asks the owner to bless.
>
> The record is #152's closure comment; the map's line is on #144, and #12 carries what the window inherits.

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at writing **2026-12-03
00:45Z**, `origin/main` = **the tip this file lands on** (`9d842d3` at the time of writing, plus this
document's own commit).
**Ticket handed over**: **`#152`** — *"The input views: the matrix, the ball's two wheels and the stick's
contacts, drawn from one sample"*, `wayfinder:task`, **0 blockers** (`#147` built, `#149` closed 2026-12-03),
one comment carrying what #149 leaves (2026-12-03).
**Session type**: a build (autonomous), one sitting, in `TheST.Emulator` plus **one** sample accessor in
`TheST.Machine` — no machine behaviour. **`#12` (the host layer) is the next frontier and it is a grilling
session**: it needs the owner in the room, and it is not this file's work.

---

## 0. The paste-ready kickoff prompt (for #152)

```
Work the-st's input views: ticket https://github.com/laurentprudhon/the-st/issues/152 ("The input views: the
matrix, the ball's two wheels and the stick's contacts, drawn from one sample"), on map #144 (whose
destination #149 reached on 2026-12-03).

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 152 --add-assignee @me            # claim first
git worktree add /opt/data/the-st-wt/152-input-views -b 152-input-views origin/main
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame     # or the corpus row reports "no corpus"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: the ticket body (its Scope is the contract, its Done-when is your assertion list), then
references/host-view.md in the the-st-virtual-chips skill (the four rules, the project-creation traps, what the
check owes), then #126's precedent — src/TheST.Emulator/View/*, tools/validation-harness/CheckView.cs — and
design/input-path.md §5.2 (the matrix walk and the Gray walk), §5.3 (the reset window's latches) and §8 (the
port block). Then the chip's own members: src/TheST.Machine/Chips/Controllers.cs.

Deliver: Controllers.Sample(long now) -> ControllersView (a gather of the members the check already reads, no
new state), ControllersViewProjection.Of(sample) in TheST.Emulator (pure, no clock, mirrored enums), and
check-input-view (Program.cs + scripts/validate.sh + a step row) with one printed row per acceptance sentence
and the two rows host-view.md asks of every projection (the same sample answers identically at a later instant;
a stale sample draws its own instant; the mirrors name exactly the model's members, by reflection).

The typed boot is your workload: `boot --type abc` types at the desktop (one character a frame, desktop + 20)
and `--type-frame N` types at an absolute frame — so a live sample can be moved reproducibly and the run has a
digest to compare. Do not change the machine: #152 has no machine code beyond the one accessor.

Record: resolution comment (the rows pasted from runs/<stamp>/, the two premised corrections if the sample
finds any), close, one line on #144 if the map's list needs it, a comment on #12 naming what the window
inherits (the three projections' entry points and their sample grid), the stamp on this file and a comment —
not a new brief — on #12, whose own session is a grilling with the owner.
```

---

## 1. The map's frontier, counted 2026-12-03T00:45Z

| ticket | type | blocked_by | takeable |
|---|---|---|---|
| **#152** the input views | task | 0 (`#147` built, `#149` closed) | **yes — first** |
| #12 the host layer | grilling, HITL | 0 | interactive only; prose questions, never the `clarify` form |
| #143 a 6801 core + the ROM image | defer | — | not work |

The map **#144** reached its destination with #149 (a boot typed at the desktop, read back through EmuTOS's own
ring). #152 is the last build the map filed; when it closes, the map is complete and #12 is the frontier.

## 2. Environment (verified 2026-12-03T00:45Z)

- .NET **11.0.100** at `/opt/data/.dotnet` (not on PATH); invariant globalization; `nproc` 20.
- **Gate `runs/20261203T001825Z`**: **911 `ok` rows, one red — `G8: 12.30 ms`** at n 799, measured while a
  peer session's harness held a core. The interleaved parent series at `--frames 800 --keep-frames` (both
  n 799, load 1.2–1.3): parent **11.00 / 11.32 / 11.09** vs child **11.45 / 11.82 / 11.58** ms — **both sides
  above the 11.0 budget on this host**, delta +0.49 ms, which is the keyboard link's 454 column wakes a frame
  (`design/input-path.md` §9). **Expect a red G8 too**: this host reads 11–12.3 ms for the same tree across runs.
- **The canonical pair moved with #149 and the owner blessed it on 2026-12-03**: `6aa71a0e…` / `d3e853f3…` /
  `787`, `instructions=6203510`, 21 790 369 digest words, 14 730 748 bus cycles, 39 077.2 pops a frame, on
  `boot --frames 1400`; the constants are in `84268cf` and the shape check's fold row is **PASS**
  (`runs/20261203T220640Z`). **Its G8 row is red and it is the keyboard link's price**: median delta
  **+0.40 ms** over the parent against the owner's `parent + 0.3 ms` slack, median frame 11.23 above the 11.0
  budget. **Both were re-cut by the owner on 2026-12-03** (`ef795c4`): the budget is **12 ms**, and the delta is
  judged on the **desktop window** with the pair order alternating — both gates are green (`runs/20261203T231054Z`
  shape check, folds/G8/interface PASS; `runs/20261203T225916Z` validate.sh, 912 ok). The link's own cost is
  measured: 37–62 ns a wake, **+0.31 ms median on the desktop window** over six pairs.
- `check-controllers` **61** assertions, `check-acia` 40, `check-resolver` 77, `check-view` (the precedent)
  green. G9 is four boots in `scripts/validate.sh` (`typed-a`, `typed-b`, `typed-g2`, `typed-fr`).
- The corpus: `tests/680x0/mame` is not in a fresh worktree — symlink it (above) or the shape check's corpus
  row reports "no corpus". With it: 317 500 / 317 500 state and exact-clock, 127 files.
- **Two sessions run on this repo in parallel** (this session's own gate collided with a peer's harness and a
  peer pushed three times while it ran). Fetch → rebase → gate → push immediately, and classify what came in
  before deciding whether the earlier gate still speaks for the tree.

## 3. Facts already established (do not re-derive)

1. **The chip is the machine's** (`6ab2a2e`): `Machine.Controllers` is `Controllers`, built with the machine's
   `Timers` (its `IRQ` is `GPIP4`, MFP source 6), its two ACIAs added to the engine and launched with it, and
   the SCU's `$FFFC00–$FFFC07` decode hands `Register` the machine's drained instant. The stub is deleted —
   `ControllersStub` no longer exists, so a check that named it will not compile.
2. **The sample's raw material, one member at a time** (`src/TheST.Machine/Chips/Controllers.cs`): the matrix —
   `CellClosed(cell)`, `CellOf(make)`, the 120-byte `Scancodes` table, `PressedCells`, `Pattern`, `Columns`,
   `Rows`, `ColumnTicks`; the pointer — `Pending(axis)`, `Phase(axis)`, `Accumulator(axis)`, `Threshold(axis)`,
   `YOrigin`, `LeftButton`/`RightButton`, `MouseOn`; the stick — `StickLevel`, `TriggerLevel`, `Mode`,
   `DirectionLines`, `ButtonLines`; the window and modes — `ResetWindowOpen`, `ResetWindowClosesAt`,
   `BothReporting`; the counters — `BytesSent`, `ReceivedBytes`, `RefusedBytes`, `IgnoredBytes`,
   `DroppedReports`, `RingUsed`, `RingCells`, `CountsSpent`, `LostCounts`, `MouseRecords`, `StickRecords`,
   `MonitoredPairs`, `FireBytes`, `PortReads`, `Resets`, `StuckKeyBreaks`, `Seconds`, `Passes`,
   `WorstColumnGap`/`BestColumnGap`.
3. **The injection shape is the harness's** (`b600556`): `boot --type TEXT` resolves each character through
   #148's tables for **the image's own layout** and posts make/break at the desktop + 20, **one character a
   frame**, each held one frame; `--type-frame N` types at an absolute frame. Three runs (two plain, one
   `--inject`) share one digest (`87d0f0bc…` / `b7ee58ac…`).
4. **A burst at one instant is reported in the scan's phase order** (measured: `abc` at one boundary came back
   `c b a` — the walk reached columns 4, 5, then 2). The view must draw the columns the chip reports, in that
   order, and a check that asserts typing order from a single-instant burst is asserting a property the machine
   does not have (`design/input-path.md` §7).
5. **TOS's ring stores `tail += 4` then writes** (`bios/ikbd.c:157-173`) — relevant only if a row reads the ring
   back; the view reads the chip, not the OS.
6. **The precedent is #126's**: `src/TheST.Emulator/View/` holds a projection whose sample is
   `TheST.Machine.Chips.DriveView`, `tools/validation-harness/CheckView.cs` is its check, and
   `references/host-view.md` carries the four rules and the traps (the BOM'd `.sln` that `dotnet sln add`
   silently fails on, `DriveView`'s name clash, `ImmutableArray<T>`'s reference equality inside record equality).
7. **The machine may not grow the view's state**: `Sample(now)` gathers, it does not cache. Anything the
   projection needs that the chip does not carry is a ticket, not a field.

## 4. Stale premises

- **"#152 needs #149 for a live window"** — the ticket's blocker line. #149 landed, but **the window is #12's**:
  #152's deliverable is the sample, the projection and the check, none of which needs a window.
- **"#149 is blocked by #147"** (the bodies of #144 and #152 both imply a chain) — both are built; the tracker's
  `blockedBy` is the truth.
- **"the position → block table has 94 entries"** (`design/input-path.md` §6, the ticket) — the ROM's own data
  and Hatari's key map carry **95** (18 keypad positions, and `=` `$61` is not one of them); `check-resolver`
  asserts the bijection. Do not re-derive it.
- **"the scan's cadence is unmeasured"** — it is the model's, `ColumnTicks = 1 408` (44 µs), 15 columns a pass,
  ≈454 passes a second at the machine's own frame. A view that draws a pass at a host frame rate is drawing
  something else.

## 5. How to slice it

One commit per face, each with its own rows:

1. **the sample** — `ControllersView` (a readonly record struct of the members above, every one an existing
   accessor) and `Controllers.Sample(long now)`; the check's first rows read it from a bench (`check-controllers`
   has one: `Engine` + chip + an `IGpipPins` double) and assert it agrees with the members it gathers.
2. **the matrix** — the 15 × 8 grid, the make code per cell, the driven column lit, the debounce's re-read.
3. **the ball** — the two wheels on the Gray walk (`00 → 01 → 11 → 10`), the counts owed, the accumulator, the
   threshold, `$0F`'s sense.
4. **the stick** — four contacts and the trigger from `DirectionLines`/`ButtonLines`, the record the chip
   queues (`$FF` + `%x000yyyy`), and the mode that suppresses it.
5. **the state strip** — the reporting modes, the reset window and its latches, the ring's use, the counters.
6. **the record** — the closure comment, the map line if it needs one, and the comment on #12 naming what the
   window inherits.

## 6. Pitfalls that bite this stage

- **`dotnet sln add` prints "added" and writes nothing on this BOM'd solution** — hand-edit the `Project(...)`
  block and its six configuration pairs (host-view.md).
- **No `TheST.Machine` type in the Emulator's public surface** (ADR 0016 §2): mirror the enums
  (`StickMode`, the axes, the blocks) and make the projection's switches throw on an unnamed value; a check row
  asserts by reflection that each mirror names exactly the model's members.
- **The projection is a pure function of one sample**: no cached angle, no clock, no "last frame". The row that
  proves it is "the same sample answers identically after the machine has moved on", plus the stale sample
  drawing its own instant.
- **`ImmutableArray<T>` compares by reference inside record equality** — compare fields or `SequenceEqual`.
- **`TreatWarningsAsErrors`** in both projects; a private field assigned and never read (CS0414) fails the build.
- **Never run the gate in `/opt/data/the-st`** while another session builds there, and expect a red G8 on this
  host — quote the parent series with the `loadavg` sampled during the row, never a culprit you did not sample.
- **A `validate.sh` step or `ok` string that names an address dies under `set -u`** (`$FF8000` is an unbound
  variable): escape it, and run `bash -n scripts/validate.sh` before the gate.
- **The Release row greps the assemblies for `Digest` and `ASSERTION`**: name a helper `Fingerprint`, or put it
  behind `#if DEBUG`.
- **`boot --frames 800` is not the fold pair.** A run's length keys on the desktop + 150 (937 here), so 800
  frames stores a different digest (`9005a3cf…` against the blessed `6aa71a0e…`) — the shape check's
  `FOLD_FRAMES=1400` is the bar, and G8's own runs are the only place `--frames 800 --keep-frames` is right.
- **The main clone's `bin/` can be days stale** (a session that built at another commit leaves it so); a boot run
  from `/opt/data/the-st` without a build reports a *different machine*'s numbers (measured: desktop 602,
  4 110 085 instructions, the pre-#140 pair). Build in the tree you are measuring, or use the worktree.

## 7. Done criteria

1. `check-input-view` exists, is registered in `Program.cs`'s `case` list, its `usage:` block and a
   `scripts/validate.sh` step, and prints one row per sentence of the ticket's Done-when with the measured value
   in its unit (a cell, a phase, a count, a level, a record's bytes).
2. The four faces draw from one sample: a key pressed and released between two samples moves the cell and its
   break; the wheels turn one state a count on the Gray walk and stop; the threshold explains a waiting report;
   the stick's four contacts and its trigger are `DirectionLines`/`ButtonLines`' bits.
3. The purity rows: the same sample answers identically at every later instant; a stale sample draws its own
   instant; the mirrors are guarded by reflection.
4. Debug and Release build with 0 warnings; the Release assemblies carry no `Digest` member and no `ASSERTION`
   literal.
5. The gate's stamp, its `ok` row count and any red row's parent series (G8 will be red: the host, with the
   series quoted).
6. **The record order**: the check's lines pasted from `runs/<stamp>/`; the closure comment on #152; close; a
   comment on #12 naming what the window inherits (the three projections and their sample grid) — **not a new
   brief**, because #12's session is a grilling with the owner; the stamp on this file.

---

**What the owner still owes**: one blessing — the canonical boot pair `6aa71a0e…` / `d3e853f3…` (desktop 787),
asked on #149 with both shas and the parent's own boot. Nothing else: the map's stages are all built or
deferred by his own instruction.
