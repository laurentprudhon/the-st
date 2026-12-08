# `the-st` — `#92` after-record: what counts

`#92` asked for the last three places the core counted an emulated loop in C# rather than in the part:
`AU`'s six low bits for `MUL`/`DIV`, `PREN`'s mask walk for `MOVEM`, and `DCR`'s one-hot line for the
bit operations. Two of the three were already the die's on the tree the brief was written on (its §1
table says so); the session's own list turned out to be **the flag column of the two arithmetic loops,
the decoder, and the sixteen shift runs** — plus one wording question the owner answered mid-session.

Graded on `3412924` (`#92`'s fourth commit), parent `db97504`, stamp
`runs/20261208T223008Z/shape` (the shape check) and `runs/20261208T221552Z` (`validate.sh`).
**Landed as the merge commit `81746a3` on `main`** (2026-12-08) after the G8 re-take on a quiet host
(§5a): the branch's `ba1d5d9` merged with `main`'s `b69d350`, and `git diff 3412924 HEAD --
src/TheST.Machine/` is empty, so the machine code on `main` is the graded one.

## 1. The slices, and what each one was allowed to move

| commit | slice | allowed to move | moved |
|---|---|---|---|
| `973c7fe` | the multiply's six by-hand flag writes → row 7's cells (`Alu(R7, One/Two/Three, …, finish)`), and `AluMulRotate` for row 7 column 4's `is_mul` width variant (`roxr32mu`/`roxr32ms`) | nothing: a flag write's source, not a value or a clock | nothing |
| `15569d5` | the divides' 28 → row 1's cells; **two deletions** (`dvum5`/`dvum6`'s `sr_nzvc_u`, which the listing does not have) | nothing | nothing |
| `deb3d9c` | `_dcr`, `DcrEquals`, `Decoder4To16` called for the first time, `BranchCondition.D4`/`D4Not`; the four bit-op register forms branch on `d4` and mask with the decoder's line instead of `bit < 16` and `1 << (n & 15)` | nothing — measured, because §2.2 owns a *charge* | nothing (`--clocks`, 0 of 317 500 lines) |
| `3412924` | the sixteen shift `for (turn < count)` → `ShiftRunAsync` (the count in `AU`, `srrw1`'s load, `srrw2`'s test+step, `srrw3`'s repeat, `nbcr3`'s restore from the latch), and `RESET`'s `for (pass < passes)` folded into the `auz` loop whose instants it was emitting | the adder's value between states, which is why the boot is its witness | nothing |

## 2. The witnesses, before and after

| witness | before (`db97504`) | after (`3412924`) |
|---|---|---|
| `decode-golden` | 65 536 / 65 536 | 65 536 / 65 536 |
| `decode-vectors` | 60 167 / 60 167 (5 369 runtime) | 60 167 / 60 167 (5 369 runtime) |
| illegal census | 0 words / 0 families | 0 words / 0 families |
| `--corpus mame` | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | 317 500 / 317 500 state, 317 500 exact-clock, 127 files |
| `--corpus clk --dir tests/680x0/full` | 863 265 / 1 000 060, 124 files | 863 265 / 1 000 060, 124 files — the whole output diffed line for line, **0 differing lines** |
| `cpu-tests --corpus mame --clocks` | the dump | **byte-identical**, 0 of 317 500 records differing, `frame_pc`/`pc_counter`/`fetch_ptr` columns included — taken twice, after the DCR change and again after the shifts |
| folds `--frames 1400` | `6ab0d3ca…` / `7e1efb50…`, desktop 786 | same pair, desktop 786, 39 142.8 pops a frame |
| mono fold `--frames 1400 --monitor mono` | `bc8a5a3e…` / `914d81a2…`, desktop 776 | same pair, desktop 776, 41 769.6 pops a frame |
| `boot --frames 800` | `ab733cbd…` / `4b87d979…`, desktop 786 | same pair, desktop 786 |
| `cpu-surface` | PASS (frozen) | PASS (frozen); `gen.py` Sync+Folded, Release build ok |

**The witness that carried the ticket is the listing, state by state** — not the corpus. Two of the
session's facts are *invisible* to a corpus that compares the final state: the deleted `sr_nzvc_u` on
the divide's shift state (the next state's branch reads the ALU's own `N`, so the copy never reached a
record), and the *mask* of a flag write that a later state of the same instruction overwrites. Both
are facts about the die, and both were decided with `scripts/microcode-walk.py --op 0x80c0/0xc0c0/0x81c0`
in hand. The corpus's job here was the opposite one: to prove that nothing else moved, and the byte-
identical `--clocks` dump is the strongest form of that statement this ticket can make.

## 3. Found beside the ticket

- **The brief's own §1 row for the multiply was stale.** "MULU/MULS: the loop is counted by AU's six
  low bits — **not done**" is false on the tree the brief was written on: `mulr1`'s load
  (`FtuConstant(15)` + `AuEqualsFtu()`), `mulm4`'s step (`AuMinusOne()`) and the exit — the branch
  unit's `m01`, `(_au & 0x3F) == 0 ? 0 : …` — had all been there since `#90`'s sequencer. What was
  left was the flag column. A brief's table is a filing-day reading like any other; this one is
  corrected in the rewritten brief, not appended to.
- **`CHK` is row 6, and a row-blind flag sweep writes `R1` into it.** The working tree did, twice, and
  the corpus never reddened — the mask happens to be identical (`c=1 and m=.nzvc`). It is reverted and
  the reason is in the brief's traps: the row is the PLA's, per instruction, never inferred from the
  operation.
- **`d4` is bit 4 of the DCR latch, not "line 4" of the decoder.** `m68000-silicon-implementation.md`
  §6.2's "the branch variable `d4` exposes one of its bits" reads either way; the listing settles it
  (`m_t = m_dcr & 0x10`), and that is also what makes it the word selector row 80 charges for.
- **The shift run's restore is the one thing the corpus cannot see.** `_au` is this core's consumption
  counter, not the die's `m_pc`; the die restores `m_au = m_pc + 2` and the core has to give back what
  it took. Latching `AT ← AU` before the load and restoring after the last turn is what kept the pair
  unmoved over 1 400 frames of EmuTOS — a wrong restore shows up as the next instruction's fetch
  address, which no MAME record but every boot exercises.

## 4. Traps that turned out real

1. **A brief's table is a filing-day reading.** The multiply's counter was done; only its flags were
   not. Walk the body's bullets against the tree before sizing the session, and grep the *mechanism*,
   not the family's name.
2. **The row is the instruction's, not the operation's.** `CHK`'s row 6 and `DIV`'s row 1 hold the same
   `and`/`nzvc` cell; a sweep by operation writes the wrong one and nothing reddens.
3. **A flag write the corpus cannot see still has to be right.** The die's `sr_` line is the only
   authority for a state whose flags a later state overwrites; the diff between "the C# writes
   `sr_nzvc_u` here" and "the listing has no `sr_` line here" is not visible anywhere else.
4. **`(_au & 0x3F) == 0` is the ISA's `Dn & 63`.** The old `& 63` in C# was a rule; with the count in
   the adder it is the counter's width, and a count of 64 spends no turn for free.
5. **`G8`'s absolute is a host reading, again.** See §5.

## 5. The bar as it stands, stamped

`runs/20261208T223008Z/shape` (child `3412924`, clean tree; parent `db97504`):

| verdict | measured | status |
|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| folds | `6ab0d3ca…` / `7e1efb50…`, desktop 786, 39 142.8 pops | PASS |
| mono fold | `bc8a5a3e…` / `914d81a2…`, desktop 776, 41 769.6 pops | PASS |
| G8 | parent 9.04 / 10.57 / 9.41 vs child 9.87 / 10.58 / 9.46 ms; **delta median −0.21 ms** on the desktop; **absolute red on both sides** (parent's own desktop window 10.13 / 10.54 / 10.63 ms) | FAIL — the absolute sub-row, not the delta |
| interface | `cpu-surface` PASS (frozen); `gen.py` Sync+Folded, Release build ok | PASS |

The G8 red is the **absolute** sub-row and it is the host's: a sibling session's typed boot
(`/opt/data/the-st-wt/182-text`, `boot --frames 1400 --type abc`, stamp `runs/20261208T223034Z`) held a
core at 100 % during the row, and the *parent* reads the same 10.1–10.6 ms on its own desktop window —
the brief's `#176` note, third occurrence. The delta sub-row is at parity (median −0.21 ms, one pair
+1.82 ms while the sibling ran). `validate.sh` (`runs/20261208T221552Z`) is PASS on every row but G8's
absolute (8.04 ms of 20.03, budget 6.68), the same host reading from the same window. **Re-taken on a quiet
host in §5a (the owner's re-measure): the delta is at parity (+0.15 ms pooled, median), the absolute
marginal on both sides — and the ticket landed on that reading.**

### 5a. The G8 re-take on a quiet host (the owner's re-measure, 2026-12-08)

The gate's red row was the host's, and this is the reading that decides the ticket. Two series of three
interleaved Release pairs, `boot --frames 1400`, order alternating, parent = `main` (`b69d350`) built in
its own worktree, `loadavg` 0.64–0.91 of 20 cores with no sibling harness (`ps -eo exe` sampled before
and after every run):

| series | parent (ms) | child (ms) | deltas, whole run | deltas, desktop window |
|---|---|---|---|---|
| A | 6.75 / 6.91 / 7.26 | 6.89 / 7.11 / 7.41 | +0.14 / +0.20 / +0.15 | +0.31 / +0.33 / +0.06 |
| B | 7.48 / 7.05 / 6.94 | 6.88 / 7.26 / 6.92 | −0.60 / +0.21 / −0.02 | +0.00 / +0.13 / −0.07 |
| pooled, six pairs | — | — | **median +0.15, mean +0.01** | **median +0.09, mean +0.13** |

The two series' medians are **+0.31** and **0.00 ms** on the desktop window — the sign flips and the
parent's own spread (6.75–7.48 ms) is several times the median, which is the instrument's floor talking,
not the change. So: **parity, inside `parent + 0.3 ms`**, and the earlier series' red absolute is
superseded by a reading taken while the box was the session's. The absolute itself is marginal on *both*
sides against the 6.68 ms budget (parent 6.75–7.48, child 6.88–7.41) — `#176`'s host reading, quoted
beside the delta and never as a verdict on it.

## 6. What is left, and whose

- **The wording is settled.** The owner's ruling of 2026-12-08 on the shift loops: *simulate closely
  what the silicon does* — so the loops that count a hardware counter belong in the counter, and this
  session converted the sixteen shift runs rather than taking the reading that a C# local is the ROM's
  `goto`. Recorded here so it is not reopened.
- **Nothing of `#92`'s scope is left.** `MUL`/`DIV`'s counters and flags, `MOVEM`'s `PREN` walk,
  `RESET`'s countdown, the shifts and `DCR`/`d4` are the die's; the remaining `for`/`while` loops in
  `src/TheST.Machine/` are the host's (the engine's run loop, the arbitration waits, the single-step
  register dump), which no microcode counts.
- **The next ticket is `#93`** — the exception logic (`A0`/`A0S`, `SSW`, the frame orders, `INL`/
  `TPEND`) — whose brief is `the-st-93-the-exception-logic.md`. `#92`'s `D4`/`DCR` vocabulary is what it
  borrows: `EnterExceptionAsync` is still called from scripts rather than selected by the sequencer,
  which is exactly the `A0`/`A0S` slice.
