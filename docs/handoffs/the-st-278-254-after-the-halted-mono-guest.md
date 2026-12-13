# `#278` `#254` `#279` after — the stopped part answered at the wrong boundary

**2026-12-12, on `278-mono-halt` off `main` at `c301ccd`** (this host, Release build; the numbers below
were re-taken here). Three commits: `8eed48d` (`#254`, the field), `4fe2c17` (`#278`, the halt and its
row) and `2e88af7` (`#279`, the period). The brief asked for two tickets and two commits, and it was
right: the projection could name a halted CPU before the halt had a cause. `#279` came along because it
was the sitting's cheap tail.

## The halt was a `STOP` the part re-entered inside the handler it never finished

`boot --monitor mono --frames 1600 --keep-frames` reproduces it in eleven seconds, and the readings are
the brief's, re-taken on `c301ccd`:

| reading | SM124, before | SM124, after | colour, before and after |
|---|---|---|---|
| `instructions` | **7 951 032** (frozen from ~frame 1 445) | **8 378 283**, climbing | 8 475 549 |
| `pc` | `e0080c` (`_int_timerc+4`) | `e13ca2` (the AES's wait loop) | `e13ca2` |
| `_frclock` / `vbl` | **2 051** / 2 283 | **2 275** / 2 283 | 1 593 / 1 600 |
| `cpu_state` / `stuck_frames` | `stuck` / 157 (re-run on the unfixed core) | `stopped` / 0 | `stopped` / 0 |

Two readings in the brief's §2 were wrong, and both pointed away from the bug:

- **"Not a `STOP` the guest asked for"** — `Cpu.Emulator.Halted` is the **HALT pin's** latch
  (`_halted`), a different flag from `_stopped`, which is what the `STOP` instruction sets. The engine's
  halt detector was silent *because* it watches the pin. The part was stopped, and had been since
  `$e13c9e`, the `stop #$2300` at the bottom of EmuTOS's idle loop — the same instruction the colour
  tube executes all day.
- **"the CPU is one instruction into the Timer C handler"** — the `rol.w` never ran. The handler's
  `addq.l #1,($4ba).w` retired and `_hz_200` stood still at 5 745 for the rest of the run; `$e0080c`
  was a pc, not a suspended access.

What happens, in the core's own order:

1. `STOP` executes. `StopAsync` sets `_stopped`, and `aaa01` rolls the adder back onto the status word,
   so `_au` is the STOP's successor (`$e13ca2`) — the position the machine's loop keeps so an `RTE`
   resumes past the `STOP`.
2. The run loop falls through to the **instruction boundary's** `CheckInterruptAsync(returnPc: _au − 4)`,
   the call every other instruction gets. On a stopped part it framed `$e13c9e` — the `stop` opcode
   itself — and, worse, left `_stopped` standing.
3. `_stopped` is true at the top of the loop, so the part enters `WaitForStop` **inside the handler it
   has just entered**. There it samples `INL`, finds Timer C's level 6 equal to the mask the interrupt
   entry loaded (`sr = $2600`), and parks: levels 6 and below are masked, the board wires nothing above
   6, and only a reset ends it.
4. The raster keeps turning, so nothing in the boot's report looks wrong: `vbl`, `timer_c` and
   `machine_time` all climb. Only the guest's own counters freeze — `#254`'s whole complaint.

The fix is the design's own sentence and one guard: **a stopped part does not answer at the instruction
boundary at all**. `WaitForStop` is the only place a parked part takes a request — it samples `INL` four
clocks later, takes the request with `_au` (the successor) as the frame's PC, and clears `_stopped`
before it asks. The brief's suspects — the RMW (`rol.w (xxx).l`) suspended on its second read, the
grant path, the exception frame — were all innocent; the §4 order was the right order and the answer sat
one rung above it.

## What moved, and what did not

| witness | stamp | reading |
|---|---|---|
| corpus, `cpu-tests --corpus mame` | `runs/20261212T185540Z` | **317 500 / 317 500**, 317 500 exact-clock, 127 files |
| fold, colour, `--frames 1400` | `runs/20261212T185540Z` | **`a92b5f47…` / `53ce4ce5…`**, desktop **789**, 37 648.3 pops a frame |
| fold, mono, `--frames 1400` | `runs/20261212T185540Z` | **`c53961fa…` / `2f53134c…`**, desktop **780**, 7 199 111 instructions |
| colour boot, `--frames 1600 --keep-frames` | this session | 8 475 549 instructions, pc `e13ca2` — identical before and after |
| `check-seam`, `check-geometry` | this session | green, with the rows below |
| gate `scripts/validate.sh` | `runs/20261212T182908Z` | every row green except **G8** — see below |
| shape check `cpu-shape-check.sh origin/main` | `runs/20261212T185540Z` | corpus, both folds and the interface **PASS**; **G8** red on its absolute half only |

**No bless is owed.** The brief's §6 forecast the mono pair moving and quoted the four numbers to put
beside it; both pairs are byte-identical, because the defect happened *after* the blessed bar. The guest
died at frame ~1 445, and the fold's 1 400-frame run ends near 930 once the settle cut is applied — the
fold could never have caught it, which is exactly why the row this ticket leaves is not a bless.

### G8, and why its red is the host's

Two runs of one Release boot at `--frames 1400`, both on a box another session was using (its
`TheST.Host --port 8200 … --store /opt/data/cache/scratch-252-264/store` held a core at ~100 %, load
average 1.9–3.0):

| | mean frame | on the desktop | pops a frame | verdict |
|---|---|---|---|---|
| child (this branch), gate run | **8.22 ms** | 7.65 | 37 648.3 | red absolute |
| child, re-run alone | **8.10 ms** | 7.73 | 37 648.3 | red absolute |
| **parent alone** (`c301ccd`, detached worktree) | **8.32 ms** | 7.51 | 37 648.3 | red absolute |
| shape check, parent vs child, 390 frames a side | parent 7.66 / 7.67 / 7.38 · child 7.51 / 7.56 / 7.38 | median **−0.27 ms** | 37 648.3 both sides | delta **passes** |

The parent alone reads slower than the child, with the same workload (identical `pops_per_frame` and
`pops_per_bus_cycle`) and the same instructions. The absolute half of G8 is a reading of this host at
this hour; the delta half, which is the row that can see a change, says the child is 0.27 ms *faster*.
Both series are kept here rather than the passing one alone.

## The row: L1, headless and bless-free

`design/validation.md` gains **L1**: over each frame after the desktop, did the part retire an
instruction? `boot` classifies every frame with `CpuActivityRule` (`#254`'s rule), reports `cpu_state`
and `stuck_frames` in `run.state`, prints the row in `run.report`, and gates its exit code on it.
`scripts/validate.sh` runs the SM124 at **1 600 frames in Release** (11 s — the defect is state, not a
digest) and asserts three things: no stuck frame, ≥ 8 000 000 instructions, and the guest's own VBL
counter keeping up with the raster (`_frclock : vbl` in 0.99–1.01 — 1 : 1 on the colour tube, 1.4269
harness frames a VBL on the SM124, so the ratio is the row and the frame count is not). Run against the
unfixed core it reads red at 157 stuck frames; on the fixed tree, green at 0.

## `#254`: the page reads the part, not the picture

`status.cpu` is `running`, `stopped` or `stuck`, from `CpuActivityRule.Of(retiredSomething, stopped,
halted)`, and the order in that signature is the ticket: **the counter first, the latches second**. A
live guest retires thousands of instructions in a 640 000-tick frame, so a part that retires none is
dead to its program whatever its latches say; if it did retire, the latches only name what the judge
found — parked (`STOP`, `HALT`) or working. Asking the latch first is exactly the mistake that would
have hidden `#278`: the halted guest had its `STOP` latch set and would have answered "stopped, waiting
for an interrupt" for the rest of the run.

The status track now reads `frame N · M instructions · cpu stopped`, so an idle desktop and a dead one
are different words; `check-seam` grades the field on the wire over its recorded session and the rule's
six cases, including the one `#278` was (`0 instructions, STOP held: stuck`).

## `#279`: the frame cell divides by the raster's own period

`screen-geometry` carries `framePeriodMs` — one function of the raster, `ScreenGeometry.FramePeriodMs`,
over the same two constants the host paces a tick at — so the page's `?? 20.032` fallback is never
taken and the SM124's cell reads 14.0 ms instead of 43 % high. `check-geometry` asserts both periods,
the 70.03 % a mono frame reads against the colour period (the cell's arithmetic, as a row) and that the
period follows the window's own raster; `check-seam` folds the field into the geometry answer's row.

## Findings beside the ticket

- **`Cpu.Emulator.Halted` and the `STOP` latch are two facts with two owners**, and the brief's §2 read
  them as one. Fixed here: `Emulator.Stopped` exists, documented against `Halted`, and the probes keep
  their `HALTED` line for the pin alone.
- **`tools/cpu-dissection` links the machine's root vocabulary files by hand**, so a new one
  (`CpuActivity.cs`) broke the bench's generated variants — the shape check's interface row caught it
  (`CS0246` in `Gen/Sync` and `Gen/Folded`) and the csproj now links the file. Fixed in `8eed48d`.
- **A boot's `G6` is a colour-tube row:** `_frclock` advanced by `N` ± 1 over `N` frames is the 50 Hz
  raster's arithmetic and is red on the SM124 by construction. L1 carries the tube-free version as a
  ratio. Not filed; `design/validation.md`'s G6 cell says "frames on the desktop" and the mono fold
  never runs it as a gate.
- **The `--ring` tail cannot show a stall:** it holds retired instructions, so a stopped part's tail is
  the instruction *before* the one that never ran. The instrument for this class is the per-frame
  classification, which is now in the boot.
- **The comments checker needs the fetched vendor tree** (`research/vendor` is git-ignored): in a fresh
  worktree the interface row reads `? findings` until `scripts/fetch-m68000-microcode.sh` has run or the
  shared clone's `research/vendor` is symlinked. It reads `0 findings in 14 file(s)` here.

## Traps that were real

1. **`Halted` is the pin.** Reading a silent halt detector as "the guest did not `STOP`" sends the
   session to the RMW and the grant path. Read `_stopped` (`Emulator.Stopped`) as well.
2. **A `STOP`'s `_au` is its successor, and the boundary's `_au − 4` is its opcode.** Any interrupt
   taken at a stopped part's boundary frames the `STOP` itself, so an `RTE` would re-execute it.
3. **The `STOP` wait must clear `_stopped` before it asks**, or a handler entered from a stopped part
   re-enters the wait one instruction later — the exact park this ticket fixed.
4. **The blessed mono fold cannot see this class.** A mono measurement must run past ~1 450 frames or
   assert liveness per frame; 1 400 frames with a settle cut ends near 930.

## The bar as it now stands

- corpus **317 500 / 317 500** (`runs/20261212T185540Z`), 127 files, release build.
- folds **`a92b5f47…` / `53ce4ce5…`** colour (desktop 789) and **`c53961fa…` / `2f53134c…`** mono
  (desktop 780) — unmoved, so `#238`'s bless of 2026-12-12 stands.
- interface `cpu-surface` frozen, `comment-states 0 findings in 14 file(s)`, `gen.py` + Release build ok.
- gate `scripts/validate.sh` `runs/20261212T182908Z`: all rows green but G8's absolute half, whose red
  the table above hands to the host (parent slower than child, same workload, parent alone 8.32 ms).
- SM124 liveness: 8 378 283 instructions, `cpu_state=stopped`, 0 stuck frames, `_frclock : vbl` =
  0.9965.

**Next ticket after this trio:** `#283` when a demo or game draws through `NFSR` with `SKEW ≠ 0` (the
brief's own residue — it is not a sitting until its artifact exists), then the page/disk queue `#269`
`#268` `#267` `#266` `#261` `#264` `#253` `#252`.
