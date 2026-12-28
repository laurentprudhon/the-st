# #65 — the measures from zero on the finished machine, and a workload that plays a game

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `bb719785`; re-take them
> on the day — the box is shared and the tree moves. Measurement ticket: no change to the
> machine's behaviour, a new section of `tests/performance/FINDINGS.md` and (for the play
> workload) a harness row. Ticket body: #65.

## Next ticket

**#65**, re-oriented by the owner's ruling of 2026-12-28 (paraphrase; the words are the owner's):

> the *main goal* is to **refresh every measure from zero**, now that the machine is fully
> implemented — and to add a **workload that boots and plays a disk like Rick Dangerous**, not
> only a boot to the TOS desktop.

The ledger's levers are history (see §1); the ticket now carries the measurement campaign, not a
lever to implement.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 65-measures-refresh /opt/data/the-st-wt/65-measures-refresh origin/main
cd /opt/data/the-st-wt/65-measures-refresh
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build TheST.sln -c Release -v q -nologo
mkdir -p /tmp/g8 && tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 1400 --out /tmp/g8 >/tmp/g8.log 2>&1
grep -E '^(frame_n|frame_mean_ms|frame_mean_on_desktop_ms|frame_budget_ms|pops_per_frame|frames_to_desktop|g8)=' /tmp/g8/run.state
#  on this box 2026-12-28, with another session running:
#  frame_n=1399  frame_mean_ms=12.53  on_desktop=11.59  budget=11.50  pops_per_frame=68251.5  frames_to_desktop=1121  g8=red
#  (the box's load; the same tree reads ~11.1 ms of 11.50 on a quiet box — quote the host, cores and
#   loadavg with any G8 figure; the budget is the harness's BudgetMs = 11.50 in BootCommand.cs)
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-blitter | grep -c '   ok '    # 106 ok, 0 FAIL
```

The harness `boot` is where the G8 frame row comes from (`tools/validation-harness/BootCommand.cs`,
`BudgetMs = 11.5`; the row reads whatever `run.state` says — `frame_budget_ms`, `frame_n`,
`frame_mean_ms`, `frame_mean_on_desktop_ms`, `pops_per_frame`, `frames_to_desktop`).

## 1. What the tree hands you

**The old bill and the ladder — `tests/performance/FINDINGS.md` §15–§30, measured 2026-11-15 →
2026-11-18 on `b289504`…(then) and closed 2026-12-04.** What they say, in one paragraph: the frame
was 16.2–16.9 ms with 82 % inside continuations (`CPU` 14 408.8 resumes × 620.3 ns, `SCU` 38 001.7 ×
92.3 ns, `Video` 3 994.5 × 133.3 ns, `TimersAndEvents` 6 418.6 × 89.3 ns, residual ~2.9 ms); the one
rule was *the price is per suspended frame crossed, not per byte* (#62 1.44 ms, #46 0 ms for 1.80 MB);
the campaign's end (#168 `SimTask`, #169 the CPU's depth) put the frame at **5.60 ms of a 6 ms
budget, 0.00 MB/frame**; the ladder's remaining rungs were priced no's in the record's own terms
(#42 leaf 0.16 ms, #49 chip threads no-go, L1 runtime-async superseded by `SimTask`, the
source-generator flattening deferred, stackful coroutines rejected). The one lever never priced
by a landing is **L3 — fold the instruction layer into one flat dispatch** (~5.3 ms projected in
the 2026-11-15 numbers, high readability cost, an ADR 0009 decision).

**What has changed since §30 — the machine is now the full one.** The accurate beam raster/tube
(#403–#408, #583, #603, #634), the sound path, the blitter, the IKBD instrument (#490/#519) and
the rest of the analysis map have landed; the budget moved 6 → 7.5 → **11.50 ms** (`BootCommand.cs`
`BudgetMs`, the owner's words of 2026-12-18 and 2026-12-20; `scripts/cpu-shape-check.sh`
`G8_BUDGET` 11.50); G8 reads ~11.1 ms of 11.50 on a quiet box (the closing sweep's figure) and
12.5 on a loaded one. Every number in §15–§30 is therefore **stale as a price** — it was taken
before the tube existed and on a machine whose workload stops at the desktop.

**The workload is boot-to-desktop only.** `harness boot --frames 1400` boots EmuTOS and times
1 400 frames (the settle cut keeps ~150 on the desktop, so the row measures mostly the easy part —
as `validate.sh` itself notes). `boot` takes `--floppy <image>`, `--type <text> --type-frame F`
(the host's characters at one fixed frame boundary) and `--insert-at FRAME[:PATH]`, but **no raw
injection schedule**; the `keys` verb (`Analysis/Inputs/InputSchedule.cs`, `KeysCli.cs`) has the
schedule (`--floppy`, `--scancode MAKE:DOWN:UP`, `--stick PORT:LEVELS:DOWN:UP`, `--expect`,
`--stop-when`, `--peek`) but **no frame timing**. The play schedule that reaches play on the
owner's disk is recorded in `docs/handoffs/the-st-549-after-the-last-gap.md`'s timeline: the
cracktro key (`0x14`) at frame 1300, a Space (`0x39`) at 1600, stick triggers at 1700 and 2100,
stick right (`0x08`) at 2200–2225 → in play by 2 400 (with the disk at
`/opt/data/the-st/store/05a43357dff2f9ab.st`, the owner's image — outside the tree, ADR 0010;
never commit it).

**The instruments today:** the harness `boot` G8 (above); `tools/suspension-bench` (the
one-chip bench, `research/suspension-cost.md`); `tools/cpu-dissection` (links the CPU's sources);
FINDINGS §18's **census recipe** — a scratch copy of the tree with counters on `Resume`, one work
counter per chip and a bracket for the three buckets (resumed with a record / on a date / with
nothing to do), proved inert by the streams/digest/pop counters before its shares were quoted
(the build is *not* inert for frame time: 17.5–20.5 ms against 16.2–16.7 — quote shares, never a
frame mean, from an instrumented build); §15's per-cycle split (suspension 421 ns, state machine
42.7 ns, the work 40.8 ns in 2026-11-15's measurement).

## 2. The asks, in the order to take them

1. **The census and the bill from zero, on today's tree.** Re-do §18's census (three buckets per
   chip, resumes/frame, alloc/frame, the machinery-versus-work split) and §15's per-cycle split on
   the current machine — a scratch copy outside the tree (as §18 did), or an instrument that is
   proved inert by the streams/digest/pop counters — and write **FINDINGS §31** with the date, the
   tree sha, the host and the loadavg. This is the "from zero" the owner asks for: every price in
   §15–§30 is re-taken, none quoted from the old section.
   *Witness:* the new section's table against `run.state`'s own pop counters and the folds
   (`run.digest` / `run.stream` byte-identical with the instrument off); the count per chip
   (resumes/frame, the buckets) beside the old one.
2. **A workload that plays — the second clock.** Add a row (or an extension of `boot`) that boots
   the owner's Rick Dangerous disk with the raw schedule above and reports the frame time over the
   **play window** (e.g. frames after the briefing: the `keys` verb's schedule parsed by the same
   `RawInjection`, the harness's own timing loop, `frame_mean_ms` per window: boot / title /
   briefing / play). The desktop boot stays the G8 gate; say in the record whether the gate gains
   the play workload or the play row is a study row (the owner has not asked to move the gate).
   *Witness:* the row prints the frame mean over the play window and the schedule reaches play
   (peek `current_level` `0x3D172`, the player `0x3C33E`/`0x3C340` as the last-gap record does); two
   runs agree; the disk path is a scratch path, never committed.
3. **Re-price the ladder against the new numbers.** With the census and the play workload: does
   **L3** (the folded dispatch) still carry its 5.3 ms projection? what is the residual now (§18's
   L6 was never decomposed — 24 450 `ApplyWrite` + 36 007 batch instants a frame)? did the tube
   move the `Video` share from 3.2 %? is there a lever the old ladder could not see (the
   per-pixel beam path, the sound render)? One line per lever, its new price in the counter it
   lands in, and what would settle it.
   *Witness:* the same section — a lever without a number is not on the ladder.
4. **Publish and record.** FINDINGS §31 ff., the record
   `docs/handoffs/the-st-65-after-measures-refresh.md` (the six alternating pairs, the host, the
   tree sha, the workloads), and a note on #65 closing or narrowing to what the new numbers leave
   open.

## 3. The bar to reproduce

- Measurements do not move the machine: `git diff <base> HEAD --stat -- src tools tests` touches only
  the harness/instrument files the tickets own; folds `run.digest` / `run.stream` byte-identical
  to `origin/main`'s; `src/TheST.Machine` ls-tree `1cfd9ee2f836…` unchanged.
- `scripts/validate.sh` as the tree leaves it, G8 quoted with host, cores, `loadavg`, `frame_n`;
  `check-blitter` 106 and the other rows unchanged.
- Every new number: six adjacent alternating Release pairs where it is a frame price (or the
  census's own counts with the instrument proved inert), the counter named in advance, the host
  named beside it.

## 4. Traps

1. **An instrumented build is not inert in frame time** (§18: counters alone 17.5 ms, with the
   bracket 19.2–20.5, against 16.2–16.7 for the tree). Quote *shares* from it; re-take frame means
   only on an unimplemented (clean) Release build.
2. **The box's load is part of the reading** (§176's rule: the same tree reads 5.58 ms quiet and
   6.3–7.3 loaded; today 12.5 on a loaded box). Interleave parent/branch pairs, name the host and
   `loadavg`, never compare two G8 figures across a different `frame_n` (`scripts/cpu-shape-check.sh`'s
   own trap list).
3. **G8's row excludes the warm-up** (150 settle frames), and `--frames 1400` is the desktop boot.
   A play workload's timing window is the owner's question (boot / briefing / play) — say which
   frames are in it, and keep the desktop row comparable to the old one.
4. **The disk image is the owner's** (ADR 0010): `/opt/data/the-st/store/05a43357dff2f9ab.st` is not
   in the tree, never `git add` a copy; the harness row takes a path and skips (or asks) when it
   is absent — `check-*` must stay green without it.
5. **The play schedule is the last-gap record's, not a guess**: the cracktro key `0x14` at 1300, a
   Space at 1600, triggers at 1700 and 2100, stick right at 2200–2225; frame numbers were taken
   on this host's deterministic clock (the machine steps by frame ticks, not host time) — if the
   workload's frames move, re-derive with a peek, not by eye.
6. **`boot`'s `--inject` means the harness's G2 injection point**, not a keys schedule; do not
   reuse the flag — add the schedule option under a name of its own and parse it with
   `RawInjection`.
7. The budget is the owner's word (6 → 7.5 → 11.50): this ticket measures, it does not re-budget
   the gate. A refresh that suggests a new budget goes to the owner as a sentence, not a commit.

## 5. Reading list

- **#65** body (the bill table, L1–L6, the "Done" tests); **#168**, **#169**, **#42**, **#63**,
  **#49**, **#62**, **#46** (the ladder's history); **#176** (G8's absolute half is the host's).
- `tests/performance/FINDINGS.md` §15 (the bench), §16–§18 (folds, the rented `Resume`, the census),
  §19–§20 (runtime async, the ladder re-priced), §21–§22 (Timer D, the residual), §24 (#42),
  §25 (#49), §29–§30 (#168/#169, the 6 ms bar).
- `tools/validation-harness/BootCommand.cs` (`--frames`, `--floppy`, `--type`, `--type-frame`,
  `--insert-at`, `BudgetMs = 11.5`, the G8 report lines); `scripts/validate.sh` §G8 (~1521–1558);
  `scripts/cpu-shape-check.sh` (its trap list); `tools/suspension-bench`, `tools/cpu-dissection`.
- `src/TheST.Emulator/Analysis/Inputs/InputSchedule.cs` (`RawInjection`), `KeysCli.cs` (`--floppy`,
  `--scancode`, `--stick`, `--peek`); `docs/handoffs/the-st-549-after-the-last-gap.md` (the play
  schedule and its peeks).
