# #452 — after-record (sitting 2): the timer-B frame job at the manual's clock — DTACK answers one bus cycle past the assertion, on the external-slot grid

> **Written 2026-12-20 on the merged tree (`origin/main` `ffaf43b3` merged into `452-3d-flicker` at
> `d4acf9ae`; graded code commit `7e3be6d2`). Ticket #452, parent sitting #412. Closed by PR #466.**
> Sitting 1's record: `docs/handoffs/the-st-452-after-3d-flicker.md` (the crash chain, the oracle, the
> flicker sequence). Evidence outside scratch: `/opt/data/cache/stuck2-452/`; sitting 2's scratch:
> `/opt/data/cache/scratch-452/` (probe copy, boot states, validate logs, later-part pictures).

## 1. The one line

`SystemControlUnit.AckStrobe` rounded the assertion up to the **window** boundary and then added
`SlotTicks` unconditionally, so an assertion already standing in the external slot (phase 8) was
answered 32 ticks (8 clocks) later instead of 16 (4) — every CPU bus cycle in the machine path cost
1.5–2× its MC68000 figure. The corrected rule is the design's own sentence: **the external-slot
instant (phase 8) at or after one full bus cycle past the assertion** — 4 clocks zero-wait from phase
8, 6 clocks from phase 0 (one slot lost: study §5.4's "a slot's worth of waiting costs 250 ns = two
clocks"). The single-step core was never involved: `cpu-tests --corpus mame` was and stays 317 500 /
317 500 in both columns (the corpus's own `MOVE.l` dump was 2 500 / 2 500 exact-clock before the
change).

## 2. Commits (off `3d17b0a2`, base of the sitting)

| commit | what | what moved |
|---|---|---|
| `7fdc0d35` | fix(scu): the `AckStrobe` rule; `design/system-control-unit.md` §3/§5; `check-phases` recomputation; `check-bus` S5 row accepts `halves == 8` | the machine: every boot, every dialectic |
| `b3c239f0` | test(#452): `check-palette` (bus delay 12 665 → 16 895, `dbra` 48 ticks), `check-reset` (reset loop 3 000 → 4 500), `check-timers-interrupts` (c) (no-op level-2 HBL vector 26), `check-sound-boundary` (count from the enable's first grant), `check-video-oracles` (linewidth reads at `lineStart − 8`) | no: those rows were timing-calibrated to the slow bus |
| `370ef3d7` | test(#452): `check-assets` §5 (`Delay(11 000)` → `13 700`), `check-disk-mediach` (sample walks each frame at 512 ticks for `flopvbl`'s drive-A selection; `DesktopFrame` 900 → 1 400) | no: ditto, plus the boot's floppy-probe timeouts moved the desktop frame |
| `4be4697f` | merge `origin/main` (`419e3717`: #443/#460, analysis + `CheckReverseC` only) | no machine source |
| `c35a9b7a` | bless(#452): the six fold constants + comment block; `boot-scu-wakes.txt` / `boot-mfp-wakes.txt` re-blessed | the bar: colour `654642d0… / 7288a4c4…` desktop 1124; mono `309aa22f… / 3ce6c8c7…` desktop 894 |
| `7e3be6d2` | re-cut(#452): G8 budget 7.50 → 11.00 ms in `scripts/cpu-shape-check.sh`, `BootCommand.cs` `BudgetMs`, `design/validation.md` G8 row + trace table | the bar: frame budget |
| this commit | docs: this record, the closing brief (`the-st-452-3d-flicker.md`), the residue ticket named | docs only |

## 3. Witnesses (braindamage replay, `--floppy A --insert-at 2300:B`)

| reading | before (`3d17b0a2`) | after | Hatari 2.6.1 oracle |
|---|---|---|---|
| instructions a field (VBL→VBL) | 6 004–6 164 | 10 508–10 546 | 10 347–11 270 |
| idle `$213D0` spins a field | ≈290 | 5 400–5 438 | ≈4 600 |
| heavy path `$21634` → `rte` | 140 252 clocks | 83 276 clocks | ≈83 000 (the 160 256-clock field less ~4 600 × 16-clock spins; the brief's 114 000 was inferred from a wrong idle budget) |
| 3D part begins | frame 9376 | frame 7729 | — |
| PC stream from hit 5's `$21634` | identical 854 instructions, then `$21722` (VBL lands in the sprite loop) | identical **1 181** instructions (VBL at 1 181 vs Hatari's 1 236) | — |

The sharpest proof is the RAM agreement, not the instruction counts: at heavy hits 1, 5 and 9 the
st and Hatari dumps now differ only by **8–15 bytes of stack residue** (sitting 2: 227 bytes at hit
5 and 52 **graphics** bytes at hit 9). The STE DMA-sound player state that differed from hit 1 in
sitting 2 (`$C30F0` pointer, `$E097A` sample buffer) **agrees now too** — it was a knock-on of the
bus timing, not a separate defect.

- **Crash gone; the later parts are there.** A 12 000-frame replay never reads `pc=$00031e`;
  it runs past the old crash instant (159 313 097 instructions at frame 12 000; `pc=$0ffc40`).
  Pictures dumped and viewed (`/opt/data/cache/scratch-452/later/picture-{9059,9808,10557}.png`,
  demo-relative 135.4 / 150.4 / 165.4 s after the swap): frame 9808 shows **"ORDER UTOPOS® NOW!"**
  and frame 10557 the **fire fractal** — the oracle's later parts (`rv10`, `rv11`); frame 9059 is
  the demo's colour **wireframe cube** during the 3D part (the oracle's `rv9` at that wall-time is
  a filled sphere: the two machines' scenes are offset by then, but the order 3D part → UTOPOS →
  fractal matches).
- **Flicker gone.** The per-field digest CSV has no lag-4 repeat across the 3D part; the four
  flicker fields (old 8618–8621) no longer exist and the sequence advances 8615/16/17 → 8622/23/24 in
  six fields (new 7207–7212, matched by digest against the sitting-1 CSV).

## 4. What the plain boot does now (and why it moved)

The desktop text (`_deskstart`) executes at **frame 1124** in colour (was 939) and **894** in mono
(was 929). Cause, traced through EmuTOS's `bios/floppy.c`: the boot's empty-drive probe sits in
`flopcmd` → `_timeout_gpip` for one **1.5 s (MOTORON)** or **3 s (MOTOROFF)** timeout per attempt,
with the timeout chosen from `motor_on = status & FDC_MOTORON` that `flopvbl` latches once every
8th VBL. The guest's schedule inside the frame moved with the bus, one attempt's sampled bit
flipped, and the attempt count rounds differently (last probe timeout ends at frame 1 304 in
colour). Work counts: colour 8 547 419 → 16 623 189 instructions, 20 665 639 → 39 344 649 bus
cycles, 38 572.2 → 66 450.5 pops a frame, interrupts 6 631 → 7 003, exceptions 12 244 → 11 265,
bus faults 16 → 16; mono 8 374 555 → 13 529 167 instructions, 41 207.8 → 64 862.5 pops, interrupts
7 131 → 6 736, bus faults 16 → 16.

## 5. The bless and the G8 re-cut (the owner's words, both on 2026-12-20)

- Folds: *"bless the folds"*, given on the four numbers (the colour and mono pairs, the two
  desktop frames, the two pops-per-frame readings) quoted with the two trace chains named in the
  same ask. Six constants in `scripts/cpu-shape-check.sh`; wake chains re-blessed beside them
  (`check-scu-trace --boot-only --re-bless`: 4 572 731 → 7 179 095 wakes, top rung `091fded2…` →
  `31dc978f…`; `check-mfp-trace --boot-only --re-bless`: 126 529 → 211 784 wakes, `eff4b11a…` →
  `d74cbf07…`; both ladders agree to 0 frames and first move at frame 1; scripted legs untouched at
  29 842 / 5 223 lines).
- G8: *"re-measure G8 on the quiet host, and re-cut the budget according to the measure"*. Measured
  in three interleaved Release pairs (`boot --frames 1400`, parent `419e3717` in a worktree with
  this tree's harness):

  | | parent (ms) | child (ms) |
  |---|---|---|
  | whole run, pair 1 / 2 / 3 | 7.23 / 7.05 / 7.09 | 10.95 / 10.75 / 10.74 (median 10.75) |
  | desktop window | 6.60 / 6.35 / 6.39 | 10.11 / 9.74 / 9.79 |

  The bar is **11.00 ms** (0.25 above the child's median, the shape of the 2026-12-18 ruling: ~7.4
  measured, 7.5 bar), in the script's `G8_BUDGET`, the harness's `BudgetMs` (`frame_budget_ms`) and
  `design/validation.md`'s G8 row. The delta row waives itself: the desktop windows differ (390 vs
  275 frames a side) and the workload moved (66 450.5 vs 38 572.2 pops a frame).

## 6. The bar as it stands (stamps on the clean committed tree)

- `scripts/cpu-shape-check.sh 419e3717` → `runs/20261220T175629Z/shape`: corpus PASS (317 500 / 317 500,
  127 files); colour fold PASS (`654642d0… / 7288a4c4…`, desktop 1124, 66 450.5 pops); mono fold
  PASS (`309aa22f… / 3ce6c8c7…`, desktop 894, 64 862.5 pops); G8 FAIL on that run because the host was loaded by a sibling (worktree `447-s9-the-metal`, building and booting `check-emutos-step` at the time): parent 8.14 / 7.67 / 8.26 vs child 11.74 / 11.56 / 11.20 ms (median 11.56 above the 11.00 bar), desktop window 7.28 / 7.17 / 7.01 vs 10.87 / 11.02 / 10.28 — every reading on both sides ~8 % high against the quiet-host series below; the owner's word on it: *"if the host machine is currently under load, just reuse your previous quiet measure of G8, and let's move on"*;
  interface PASS (cpu-surface 0 divergence, comment-states 0 findings, gen.py + Release build ok).
- `scripts/validate.sh` on `4be4697f` → `runs/20261220T161622Z`: every row green except
  `check-scu-trace` and `check-mfp-trace` (the goldens re-blessed afterwards at `c35a9b7a`) and
  G8, which read **10.42 ms** a frame of 20.03 (9.42 on the desktop, 66 450.5 pops a frame)
  against the then-bar of 7.50 — under the re-cut 11.00 ms bar (`7e3be6d2`) that reading is green.
  The graded code commit of this landing is `7e3be6d2`; above it are `d54474fa` (these docs) and
  the merge `d4acf9ae` of `origin/main` `ffaf43b3` (#460, the analysis toolchain and its checks
  only — `src/TheST.Machine`, `BootCommand` and the bar untouched; the merged tree's 1400-frame
  `boot` reads the blessed pair `654642d0… / 7288a4c4…`, desktop 1124, 66 450.5 pops, so the
  merge is behaviour-neutral).
- `cpu-tests --corpus mame`: 317 500 passed, 0 failed, both columns.
- `check-scu-trace`, `check-mfp-trace`: PASS on the re-blessed goldens.

## 7. Findings beside the ticket (disposition)

- **The STE DMA-sound state difference is gone** (`$C30F0` pointer, `$E097A` buffer now agree with
  Hatari at hits 1/5/9). No ticket: fixed by the same commit.
- **Residue: assertions standing in the internal slot still cost 6 clocks, and the `$21718` loop's
  blit stall is 160/164 clocks against Hatari's ~150** — per iteration 568 clocks against the
  nominal 580/558 (measured: 021722 `lea (d8,pc,xn)` 16 vs 12, 02175a `dbf` 12 vs 10), and from hit
  5's entry the VBL still lands at instruction 1 181 against Hatari's 1 236 (same instant, 4.5 %
  fewer instructions). Filed as **#467**. The mechanism is named there: a 4-clock zero-wait
  answer from phase 0 would put the read-data record on `Wires.Md` at a phase-0 instant, where the
  video's group deliveries (four `Md` records per 64 ticks at phase 0 mod 16) sit — the shared wire
  collides, so the model answers phase-0 assertions at phase 8 (6 clocks). That is a wire-level
  problem, not a second AckStrobe formula.

## 8. Traps that were real

1. **A zero-wait answer for phase-0 assertions collides on the shared `MD` wire.** Trying
   `AckStrobe = assertion + CycleTicks` (rounding to the 4-tick CPU clock) reds the boot: TOS
   panics (480 exceptions, 467 bus faults, interrupts 0). The tell was `check-io-widths` ("`$FF9203`:
   `$00FF` → `$0000` after a store of `$5A`") and the MD log showing the video's group-delivery
   records at the same instant as the bus answer: `ValueAt(instant)` returns the last writer. The
   external-slot grid (phase 8) is load-bearing for that reason.
2. **EmuTOS's boot floppy probe is a timeout machine.** Its desktop frame depends on whether
   `flopvbl`'s once-every-8-VBL `motor_on` latch sees the motor on: 1.5 s vs 3 s per attempt. Any
   change to the guest's speed inside a frame can move the desktop frame by ~150 frames (one
   timeout) — here colour +185, mono −35. `check-disk-mediach`'s fixed frame 900 and its
   "drive stays selected" assumption were both broken by it (the settled desktop deselects the
   drive; the row now samples inside the frame).
3. **`dbra` is 12 clocks (48 ticks) an iteration on the four-clock bus**, not 16 (64). Two fixtures
   (`check-palette`, `check-assets` §5) had counted on the old figure; any delay loop written
   against the old bus is ~33 % off now.
4. **The gate's `run.digest` mass.** Five gate/boot runs in this session left ~2 GB of digest/stream
   files under `runs/`; prune with
   `find runs -type f \( -name run.digest -o -name run.stream -o -name run.batches -o -name run.tail \) -delete`
   before the next grading run.

## 9. Next ticket

The frontier's next ticket is **#447 (S9)** — *the metal in reversible C* — brief already on main:
`docs/handoffs/the-st-447-s9-the-metal.md` (written by #460's closing session). Small alternative:
**#461** (or **#456**). The owner picks between them.
