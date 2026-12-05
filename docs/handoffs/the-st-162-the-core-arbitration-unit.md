# #162 — the core's arbitration unit: the brief

> **EXECUTED — #162 is CLOSED (2026-12-05).**
>
> Landed on `162-arbitration` as five commits — `arb`: the **BUS CONTROL unit** (the seven states, the
> seventeen transitions, the synchroniser, the pads' real levels, `M68000.Arbitration.cs`); `arb`: the
> **hook in the bus cycle**; `test`: **`check-arbitration`**, its `Program.cs` case and its `validate.sh`
> row; `arb`: the **inert cycle's guard**; `docs`: the note in `design/cpu-core.md` §1 and this stamp.
> Rebased three times onto a moving `main` (`140f21f` #152, `84fa410` #158/#168/#169, `478840f` #159); the
> second rebase had one conflict, in `M68000.cs`, where #169 had split `Cycle` into
> `BeginCycle`/`EndCycle` — the hook's `StrobesAsserted()` moved to the end of the first half.
>
> Gate on the exact tip pushed, **`runs/20261205T003910Z`: 1066 `ok` rows, one red — G8 6.35 ms of the 6.00
> bar** (6.32 on the desktop, n 936, 39 077.2 pops a frame at 2.49 a cycle). The same gate on the tree before
> #159's rebase was **fully green — `runs/20261205T002442Z`, 1051 `ok`, G8 5.88 ms of 6.00**. The one red row
> is the host, not the landing: six alternating Release pairs on this exact pair of trees (parent `478840f`,
> `--frames 1400`, load sampled beside each boot) read **parent median 6.03 / this tree 6.26 ms, delta median
> +0.00** — deltas +0.49 +0.31 +0.00 −0.07 −0.08 −0.22 at `loadavg` 1.6–2.5 — and the parent's own range
> 5.96–6.33 crosses the bar by itself. Every guest count is identical (39 077.2 pops a frame, 936 timed).
>
> *Addendum, same evening:* the bar moved to **6.66 ms** (3 x realtime, the owner's word of 2026-12-05,
> `cc235f8` on #167). Under it this landing is green — `runs/20261205T074558Z`, 1067 `ok`, exit 0, **G8
> 6.11 ms of 6.66** — and a standalone Release boot on a quiet moment reads 5.86 ms.
>
> **The machine did not move, and it is quoted as numbers.** `cpu-tests --corpus mame`: **317 500 / 317 500**
> exact-clock over 127 files, both columns, before and after the guard. `cpu-surface`: **0 divergences**
> from ADR 0015 §1 — the member list is unchanged and `BR`/`BG`/`BGACK` now return real levels behind the
> freeze. The boot pair at `--frames 1400` (the gate's own boot): **`d96821e9…` / `39b7a60b…`**,
> instructions 6 203 510, bus cycles 14 730 748, pops 36 615 302 (39 077.2 a frame), pc `e0a2ba`, desktop
> 787, 21 790 369 batches — **exactly the pair `main` carries** (#158's handoff quotes the same two shas for
> the same landing, awaiting the owner's blessing). Before the second rebase, on the tree the unit first
> landed on, the same command read `78e5823b…` / `040b1316…`, the blessed pair, every count identical; and
> the guard's tree re-read `d96821e9…` byte for byte (`cmp` on `run.digest`).
>
> **`check-arbitration` holds 29 assertions**: 17 transitions + the S0/S1 hold (2) + the delayed grant (2)
> + the synchroniser (2) + the hook (6). The ticket's nineteen are there in the order it names them: the
> seventeen as `(state, R, A) → (state, G, T)` (each also asserting the print's `G`/`T` pattern), the hold,
> and the delay. The hook's six run the core's own cycle: an instruction with `BR` asserted ends its cycle
> with `BG` up and no extra bus cycle; with none, `BG` down and the unit in `top`; `T` three-states the
> control pads; `OwnsBus` is false with `A` in. **The synchroniser's two were added because a mutation that
> collapsed the two stages stayed green on the table's rows** — they present a pair and then step, so they
> cannot see the stage count. Five mutations were run and each went red with the rows it should (the hold 4,
> the hook's release 2, `G` in `bottom` 3, a pair of swapped overbars 1, the synchroniser 1).
>
> **The inert cycle had to be made free, and the way it was made free is exact.** #169 put G8 at 6 ms and
> the hook is three calls on each of a frame's ~16 000 bus cycles, so `CycleBegins` now caches the corner
> "`top` and neither input asserted" and the cycle's other two instants return on it: in that corner every
> edge is the identity (`Sample` shifts false onto false, `Next(top, 0, 0)` is `top`), so no state, output
> or later sample changes — a request asserted mid-cycle is still granted at the end of the first cycle it
> is present for. The gate paragraph's six pairs are the measurement, and a series with the hook compiled
> out read the same as with it: **the cost sits under this host's noise band, not above it**.
> `OpenWindow`/`AssertStrobes` are the two instants without the guard, for the bench's two rule rows and for
> #163's per-clock drive.
>
> **What the build found.** The table's labels are the print's and the overbars are load-bearing: `RĀ` is
> *R asserted and A negated*, `R̄A` the other way round, so "stay" appears twice in the same state facing
> opposite ways (`bottom` has `RĀ`, `upper-right` has `R̄A`). Read as decoration, the two swap and only a
> row-by-row check catches it — it did, on the first run. And the incremental build has a trap of its own:
> restoring a mutated file with `mv` gives it an older mtime than the `.dll`, so the next `dotnet build`
> silently reuses the mutated binary — `touch` after every restore, or the mutation log lies.
>
> **The successor is #163's brief** (the wire set, the relay station, the disk's burst made real). What it
> inherits: the unit's two inputs are `Arbitration.Br`/`Arbitration.Bgack` (the pads already read them), so
> the wires drive those; `Arbitration.OwnsBus` is the predicate its wait asks before a cycle may begin, and
> the wait itself is the acknowledgement's own record; `CycleEnds()` is where `G` rises, once per bus cycle
> today — the wires give the unit its own clock (`OpenWindow`/`Sample`/`Decide` are the primitives) and a
> real 4-clock acquire. The four latencies stay computed intervals, never suspensions (ADR 0019 §7): the
> corpus is exact-clock.

**One screen.** The 68000 is a bus master that must yield, and the model has never had its half of the
protocol. Build the manual's Figure 5-18 machine inside `M68000`, in the block the die's floorplan calls
**BUS CONTROL**: seven states, seventeen transitions, `R`/`A` in, `G`/`T` out. It is **inert without a
requester**, and that inertness is the whole witness: the corpus must stay 317 500/317 500 and the boot pair
must not move.

## 1. Where this sits

[#30](https://github.com/laurentprudhon/the-st/issues/30) closed 2026-12-03 and cut four build tickets. This
is the first, and the other three wait on it because a real transfer needs a CPU that grants:

| order | ticket | what it adds | why it waits |
|---|---|---|---|
| 1 | **#162** (this) | the core's unit | — |
| 2 | #163 | the wire set, the relay station, the disk's burst made real | a transfer needs `G` from the core |
| 3 | #164 | U101's engine, no decode | needs the wires and the relay |
| 4 | #165 | the decode flip | needs the engine |

The design is settled and written down; **no design question is open here**. Read, in this order:
[ADR 0019](../adr/0019-the-bus-is-owned-in-turns.md) §4 and **§4.1** (the table), the manual's §5.2–5.3 with
Figures 5-18 to 5-21 (`atari-st-hardware/docs/downloads/motorola_m68000_users_manual.pdf`, pages 5-15 to 5-19),
and `research/68000-silicon/schematics/00-floorplan.svg` for where the block sits on the die.

## 2. Suggested skills

- **`the-st-68000-core`** — mandatory, and its references are the contract: `references/port-progress.md`
  (what the corpus is and how it is quoted), `references/silicon-shape.md` (the boot pair's hashes and the
  state rule), `references/comments-pass.md` (the comment style the `Cpu/*.cs` files use). Loading it is not
  optional: it carries the core campaign's standing rulings and the commands below.
- `the-st-virtual-chips` — for the pads' vocabulary (a chip's public surface is the manual's pins).
- `wayfinder-github` — the tracker ritual: claim, resolution comment, close, one line in #1, stamp this file.

## 3. Paste-ready kickoff prompt

> Read `docs/handoffs/the-st-162-the-core-arbitration-unit.md`, then execute it. The design is ADR 0019 §4.1
> and it is settled — no design questions. Build the unit, hook it at the bus cycle, write
> `check-arbitration`'s nineteen rows, and prove the machine did not move: `cpu-tests --corpus mame` at
> 317 500/317 500 both columns, `cpu-surface` unchanged, the boot pair byte-identical.

## 4. Environment (verified 2026-12-03)

- .NET is **not** on `PATH`: `export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` (no ICU on this host). `scripts/validate.sh` sets these itself.
- **Work in a worktree.** `/opt/data/the-st` is shared and another session commits there:
  `git worktree add /opt/data/the-st-wt/162-arbitration -b 162-arbitration origin/main`.
- The gate is `bash scripts/validate.sh`: ~**13 minutes** in Debug, writes `runs/<stamp>/`, and its boot row
  must be **byte-identical** to the baseline you take before touching anything.
- `tools/validation-harness/bin/Debug/net11.0/validation-harness` carries the rows; `cpu-tests --corpus mame`
  grades the 317 500 in ~10 s and needs nothing else. Both run from the repo root.
- The host is shared: check `ps -eo pid,args | grep validation-harness` before believing a timing row, and
  never run the gate while another session's boot is in flight.
- G8's budget is **12 ms** of the 20 ms frame (the owner's word of 2026-12-03, #149). A Release boot is
  ~15 s; measure there, not in Debug.

## 5. Facts established — do not re-derive

**The machine.** Seven states, seventeen transitions, all in ADR 0019 §4.1 with the print's own overbars. Two
of them carry `G` negated and `T` asserted (`ḠT`): that pair *is* the release handshake, and the request path
passes through it. An `(R, A)` pair with no edge means **stay**. The two notes on the figure are rules:
no state change while the bus is in `S0` or `S1`, and a request made after the processor has decided on the
next cycle but before `AS` is asserted delays `G` by one more rising edge.

**Where the hook goes.** `M68000.Cycle(...)` in `src/TheST.Machine/Cpu/M68000.cs` (from `LatchAob` through the
release record) is the whole bus cycle: the control records are written at the `asserted` instant, `BusCycles++`,
then `await WaitFor(long.MaxValue, Wires.Answer, _answerSeq)`, then the release record at `answerInstant`. The
arbitration decision belongs at the **start** of that method: while a grant is outstanding the next cycle must
not assert `AS`; when `R` is seen the cycle in flight completes and `G` is asserted at its end.

**The surface is frozen by reflection, not by values.** `tools/validation-harness/SurfaceCommand.cs:306`
asserts each `Pins` member is a `bool` property. `Pins.BR`, `Pins.BG`, `Pins.BGACK` already exist
(`src/TheST.Machine/Cpu/M68000.Pins.cs:187-192`) and return `false`; they may return real levels with **no**
change to the member list.

**The wires do not exist yet.** `Wires.Br`/`Bg`/`Bgack` are #163's. This ticket must therefore put the unit
behind a seam the bench can drive — two internal inputs, `R` and `A`, settable by `check-arbitration` — and
leave the wiring to #163. Do not invent the channels here.

**The CPU's pins** (for the docs, `design/board-inventory.md` §3.1): `BR` 28, `BG` 30, `BGACK` 37 — the
blitter's are different pads (30/28/37/29/40) and the two must not be conflated.

## 6. Stale premises this brief corrects

1. **"Five-state"** — that was diagram (b), the 2-wire degenerate machine, whose circles alone are numbered.
   Diagram (a), the 3-wire machine this board uses, has **seven** unnumbered circles. Fixed in ADR 0019 §4.1,
   the handoff stamp, #162's body, #1's line and #30's answer comment; if you meet the phrase again, it is a
   leftover.
2. **The ADR is 0019, not 0018.** `0018` is the sound path's (`docs/adr/0018-sound-commits-a-stereo-block.md`),
   merged while #30 was being written.
3. **"Arbitration is out of scope"** — ADR 0015 §1.1 said so for the core campaign; ADR 0019 §4 amends the
   sentence, not the surface. Do not re-open it.

## 7. How to slice it

Four commits, each gated:

1. **The unit as data and a state machine**, with no hook: the seven states, the transition table, `G`/`T` as
   the states' outputs, the one-clock synchroniser and the `S0`/`S1` hold. Nothing calls it yet.
2. **The hook** in `Cycle(...)`: a cycle that cannot start while `A` is outstanding, and `G` asserted at the
   end of the cycle that saw `R`. This is the commit that can move the corpus — it must not.
3. **`check-arbitration`**, nineteen rows: the seventeen transitions written as `(state, R, A) → (state, G, T)`,
   the `S0`/`S1` hold, and the decided-but-`AS`-not-asserted delay. Rows are named, not numbered, in the
   comment; the count is in the ticket's answer.
4. **The record**: `cpu-surface` unchanged, the corpus and the boot pair quoted, the docs touched
   (`design/cpu-core.md` if it has a bus-cycle section, the skill's `port-progress.md` row), and this file
   stamped.

## 8. Pitfalls

- **The corpus is exact-clock.** `cpu-tests` compares `4 × bus cycles + internal clocks` against the length;
  a "harmless" extra tick breaks rows in the thousands. The unit must be arithmetic on state already known,
  never an extra suspension or a new wake.
- **`Wires.Answer` is awaited at `long.MaxValue`** and the answer's instant is the answer record's. The
  arbitration must not swallow or re-time that wait: the corpus measures the cycle's length, not its result.
- **The gate writes into `runs/`** and its boot row is the witness the owner reads; quote the pair as both
  shas with the counts, never "unchanged".
- **G3's assertions are silent or the row is red**: a chip suspended with nothing queued, a backdated instant,
  a next deadline not queued. A new state machine is exactly the shape that trips them.
- **Do not `git add -A` in the shared tree.** Worktree only; the other session's `commit -a` sweeps files.
- **`cpu-surface` is a list, not a behaviour**: passing it while the pins still return `false` is the failure
  mode this ticket exists to avoid — assert the *values* in `check-arbitration`.

## 9. Done criteria

1. `check-arbitration` exists, runs in the gate, and its nineteen rows are named in the ticket's answer comment.
2. `cpu-surface` unchanged; `check-corpus`/`cpu-tests --corpus mame` at **317 500/317 500** on both columns.
3. The boot pair byte-identical to the pre-change baseline, quoted as both shas with `frames`, `pc`,
   `bus_cycles` and `queue_pops`.
4. `bash scripts/validate.sh` green on the pushed tree (or the one red row quoted with its parent series and
   the host's load).
5. Record: resolution comment → close → one line in #1 → this file stamped → the successor is **#163**'s
   brief.
