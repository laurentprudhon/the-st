# `the-st` — `#213` after-record: the FDC's reset input, and the authority the DMA's share follows

**Written 2026-12-11, on `1c30922` in the worktree `213-the-fdcs-reset-input` (base `0bd14fe`).** Debug from
the worktree root, Release built for the gate. Three commits — the receiver, the bless, the census — plus
this record. The brief was `docs/handoffs/the-st-213-the-fdcs-reset-input.md`; nothing in it had to be
corrected, and the one number that moved outside its bar was a golden that was already stale on the parent.

## What landed, by slice

| commit | slice | what moved |
|---|---|---|
| `67f26b5` | the receiver | `Floppy.ResetRegisters(at)` + `ApplyReset()`; the fifth input on the idle loop's wait **and** on `SettleAt`; `IFdcSignals.ResetTransfer` + `Disk.ResetTransfer`; `check-reset` 13 → 20 rows (seven new) |
| `d0b5ace` | the bless | `tests/golden/boot-scu-wakes.txt` — 4 042 403 wakes (unchanged), top rung `97f24a82…` → `fb8babd5…`, the ladder agreed to 3 frames and first moved at 6; the scripted leg untouched (15 116 lines, `cb644345…`) |
| `1c30922` | the census | `design/emulator-limitations.md` §5.1's FDC and U300 rows, M3, and the paragraph on which of the two rows is whose; `the-st-101-the-reset-input.md`'s residue; `Disk.Resets`' doc (it counts mode toggles, not the pin) |
| this file | the record | |

## What the machine now says at the edge

`FDC_Reset(false)`'s content, on the asserting record and nowhere else: CR 0, SR 1 (verified on a real STF by
the reference), the command state null — `BUSY`, the pending slot, the transfer's start/length/served — the
result nibble back to the Type I image, `INTRQ` cleared **at the edge** rather than as a status read's side
effect, `DRQ` released if a transfer was live, the motor dropped, and **TR and DR kept**: the warm reset.
The queue is the reset's too — the command log's records at or before the edge are consumed, so a command
written *before* it cannot reappear when the chip next runs, while one written *inside* the 496-tick hold
survives the release, which is #101's edge rule on a part that had none.

Two things the reference clears have no counterpart here, and the code says so rather than inventing a
field: the step direction (DIRC is the command word's bit 5, computed per command and handed to the drive
before each step) and the index pulses (the model keeps no IP state — `IP` is the drive's revolution armed
from `MO`, so dropping the motor is exactly what loses them, and it is also STR's bit 7).

## The findings

1. **A command in flight is a wait, not a state — and the brief's subscription does not reach it.** "On
   `Floppy`'s own wait, with the drain at the top of its loop" clears the *idle* chip: a Read Sector
   suspended in its six-revolution spin-up is suspended in `SettleAt`, where a record on `/RESET` never
   woke it. The first row written for this passed anyway — the clear sets `BUSY` false while the coroutine
   is still asleep, and the command resumed 38.4M ticks later, completed and raised `INTRQ`. So the
   subscription went onto **`SettleAt` as well**, the funnel every command's suspension already goes through
   (its own comment: "every wait goes through `SettleAt`"), and `ApplyReset()` returns whether the edge
   cancelled the command. The row now runs to tick 40 000 000 — past the spin-up's own end — and asserts
   that nothing resumed: with the pin taken off that wait the command completes and `INTRQ` fires
   (`/opt/data/cache/scratch/213/mutations2/arming/check-reset.log`).
2. **`check-scu-trace`'s boot golden was stale on the parent, and this ticket inherited the red.** The golden
   was blessed at #165 (`97f24a82…`); `0bd14fe` and `8a5f0e7` both run `fb8babd5…` — the same hash, the same
   4 042 403 wakes — so #205's body placement (`b1f8530`) moved the chain over frames (3, 6] and did not
   re-bless this leg. Re-blessed here, with the counts and the scripted leg quoted in the bless commit; the
   movement is #205's, not this ticket's, and the parent/child hash equality is the evidence.
3. **The motor is the index-pulse bookkeeping.** The reference loses the IP positions "because the motor is
   now OFF"; this model keeps no IP state, so the motor dropping is the whole mechanism — the same field
   STR's bit 7 reads, which is why the row can assert it without a second instrument.
4. **`Disk.Resets` was one word away from meaning two things.** The DMA chip already had a `Resets` counter —
   mode words that toggled the direction — and the pin's counter is `Floppy.Resets`. The doc now says so in
   both places; a reader who saw `Disk.Resets == 0` after a `RESET` would otherwise read it as a defect.

## The falsifiers

Six deliberate defects, each built, run and restored by sha256 (`scripts/mutate-and-run.sh`; the sixth needs a
two-line edit, so it is the same campaign's shape done by hand; logs under
`/opt/data/cache/scratch/213/mutations1`, `mutations2` and `mutations2/arming`):

| mutation | red row |
|---|---|
| the edge never clears (`… & 1) == 0xFF`) | six — the command state, TR/DR + SR, the hold, the spin-up, `INTRQ`, the DMA |
| the cold reset (TR cleared too) | TR and DR survive — `TR 0, DR $05, SR 1` |
| the motor kept (`StopMotor` removed) | the spin-up row — `motor bit True` at 2000 |
| no DMA clear (`ResetTransfer` uncalled) | the DMA row — `Mode $0090, count 10, status $0003` |
| the edge not cancelling (`ApplyReset() && Clock < 0`) | the spin-up row, once it was made to run past 40M — the **finding** above, caught by its own mutation |
| the pin off the command's wait (`SettleAt` back to one input) | the spin-up row — `BUSY True` at 2000, `interrupts 1` at 40M: the command survives the edge and completes 38.4M ticks later |

A seventh attempt — the last defect written as a one-line mutation — did not compile (the truncated
`WaitFor` call had six arguments and no overload takes six), so it is recorded as void, not as green.

One count in `67f26b5`'s message is off by one: it says "13 → 19 rows — six new". The check has **20** rows
and **seven** are new (the two DMA rows are separate), which is what every table here and `check-reset`'s own
header say; the rows are the record, the message was written before the last two were split.


## The witnesses

| witness | parent `0bd14fe` | this tree |
|---|---|---|
| `check-reset` | 13 `ok` | **20 `ok`**, `reset PASS` |
| `check-fdc` / `check-disk` / `check-drive` / `check-write` / `check-bus` / `check-acia` | PASS | PASS, unmoved |
| `boot --frames 800` | `363fad88…` / `bc6bc2cc…`, desktop 786 | **identical**, `cmp` on both files |
| folds `--frames 1400`, colour | `719611a3…` / `17fb76c0…`, desktop 786, 37 646.5 pops | **identical** |
| folds `--frames 1400`, mono | `d24dd09b…` / `01d7c9de…`, desktop 776, 40 301.3 pops | **identical** |
| `check-mfp-trace` | PASS | PASS, chain unmoved |
| `check-scu-trace` | **FAIL** — `fb8babd5…` vs the stale golden | PASS after the re-bless (`fb8babd5…`) |
| `cpu-tests --corpus mame` | 317 500 / 317 500, exact 100.0 %, 127 files | same |
| `decode-golden` | 65 536 / 65 536 | same |
| interface | `cpu-surface` PASS, `comment-states` 0 in 14 files | same; `gen.py` Sync+Folded, both variants built |

**The pair is motionless and that is not the proof the receiver ran**: a clear that never fires makes the
same pair. `check-reset`'s rows are the proof, and the falsifier table is the proof of the rows.

## The merge, and what it cost

`origin/main` had moved a long way while this branch was graded — #231's host layer, #232's input path, #239's
brief and **#214's IKBD receiver** — so the ticket landed as a merge (`5d79fd9`) rather than a fast-forward,
and the graded paths changed, which is the one case where a stamp cannot be inherited.

Two conflicts, both kept as a merge of the two answers rather than a choice between them:
`CheckReset.cs`'s header row list (#214's keyboard item plus this ticket's FDC/DMA clause — `check-reset` now
runs **24** rows: this ticket's 20 and #214's 4, all green), and §5.1's **M3** one-liner (both tickets named,
the residue down to the ACIA and the blitter's `XRESET`). §5.1's table itself needed no conflict — #214's IKBD
row and this ticket's FDC and U300 rows are different rows, and they now sit in one table. A third file,
`the-st-101-the-reset-input.md`, auto-merged into a contradiction: both tickets had written "next sitting is
the other one", so its header and its IKBD bullet now say both landed.

**The pair moved, and it is #214's movement, not this ticket's.** On the merged tree `boot --frames 800`
reads `2ea14dca…` / `bc6bc2cc…` — the stream identical to what both branches measured alone, the digest moved
by the IKBD's bookkeeping (`PinResets`, the walk's phase, the dropped `$F1`), which §5.1's #214 paragraph
explains. This ticket's own contribution to the pair is still nil: measured on its branch alone, the digest and
the stream were byte-identical to `0bd14fe`.

## The bar, as it stands

**Read this section in two halves: the branch's stamp, taken on a quiet box, and the merged tree's re-take,
taken on a busy one.** The gate's absolute G8 row is a reading of the host (#176 said so when it moved the bar
to 7.00), so the two are quoted together with the parent's own figures beside them.

### The branch alone — stamp `20261211T223412Z`, PASS

`scripts/cpu-shape-check.sh 0bd14fe`, stamp `20261211T223412Z`, child `1c30922`, parent `0bd14fe`,
**working tree clean** at the run's start — **PASS**:

- corpus mame — 317 500 / 317 500 state, 317 500 exact-clock, 127 files;
- folds — `719611a3…` / `17fb76c0…`, desktop executed 786 (779 sampled, 788), 37 646.5 pops a frame;
  mono `d24dd09b…` / `01d7c9de…`, desktop executed 776, 7 161 153 instructions, 40 301.3 pops;
- G8 — parent `6.98 / 6.79 / 6.84` vs child `6.95 / 6.90 / 6.71` ms over the run, deltas `−0.12 / +0.06 /
  −0.17`, **median −0.12 ms on the desktop**, frames median 6.90 ms; on the desktop `6.61 / 6.38 / 6.37`
  vs `6.49 / 6.44 / 6.20` (390 vs 390 frames a side), 37 646.5 pops both sides — the child is *faster* on
  the median, which is what a receiver that adds no per-wake work should look like;
- interface — `cpu-surface` PASS (frozen), `comment-states` 0 findings, `gen.py` Sync+Folded, both variants
  built.

`scripts/validate.sh` — **PASS** at 22:34 on this tree: the layer invariant, G4, T1's 525 312 cases, the
stores' round trip, the FDC/drive/write rows, the device view, G1/G2 on the synthetic trace, G3's assertions
silent from reset to the desktop, G5, G6 (391 of 391), the desktop's face (389 + 1 307 pixels), G9, G7, no
digest in Release, and G8 at **6.87 ms a frame of 20.03** (6.39 on the desktop), n 1176. M1 is the owner's.

### The merged tree — every row green except G8's absolute half, and the parent is red too

`scripts/validate.sh` on `5d79fd9` (stamp `20261212T070134Z`): **every row green but G8** — the layer
invariant (now 16 with the host layer's), G4, T1, the stores, the FDC/drive/write/disk/cadence/loader rows,
the device view, `check-reset` at **24** rows, G1 (4 855 216 digest words, identical), G2, G3 silent, G5, G6,
the desktop's face, G9's four rows, G7, no digest in Release — and G8 at **7.68 ms** (7.15 on the desktop),
n 1176, 37 646.5 pops.

That row is the box, and the box's own evidence is the parent: on `2b65182` (origin/main, in the untouched
worktree `/opt/data/the-st-wt-239-base`, same Release harness, same command) the same boot reads

| tree | runs (`frame_mean_ms` / on the desktop) |
|---|---|
| parent `2b65182` | 8.43 / 7.88 · 8.15 / 7.56 · 7.72 / 7.47 · 7.75 / 7.39 |
| child `5d79fd9` | 8.51 / 8.38 · 8.39 / 7.73 · 8.24 / 7.68 · 7.24 / 6.73 · 7.60 / 7.49 · 7.92 / 7.36 |

Same distribution, child median at or below the parent's, `pops_per_frame` 37 646.5 on both — and on the
quiet box of the section above both trees read ~6.9. Two other sessions' 1 400-frame boots and a live
`TheST.Host` on port 8099 were running on this host throughout; when they stopped, both trees fell to ~7.5
and stopped there, which is what the box costs today with a host process resident. **Nothing in this ticket
adds a pop, a frame allocation or a wake**, and the row that says so — the parent/child delta with the pop
count equal — is green in every pairing measured.

The stamp of this ticket's own change therefore remains `20261211T223412Z`, taken on the quiet box. On a graded
path, the only file this ticket touches after that stamp is `CheckReset.cs` — its header comment, resolved by
hand — and its rows run green at **24**. The rest of the merged tree's graded diff is the inbound range
(#231's host layer and its four harness checks, #232's input path, #214's four rows), which the owner graded on
their own tickets; nothing here re-opens them.


**The first stamp, `20261211T221623Z`, is kept because it failed and says why.** It measured everything green
except G8 — parent `8.45 / 7.78 / 7.79` vs child `8.43 / 8.17 / 7.80` ms, deltas `+0.14 / +0.55 / +0.05`,
median `+0.14 ms` — and the verdict was the *absolute* budget: median 8.17 ms over 7.00. The parent's own
median was 8.45 ms, i.e. above the budget too, because another session (`the-st-wt-231`) was running its own
full gate on the same host at the same time. The delta, which is the ticket's claim, was inside `+0.3` on the
median; the re-take above is the same tree on a quiet host, and both stamps are under `runs/`.


## What is left

`#214` — the IKBD's `IKBD_Reset(false)` (the SCI cleared, the boot ROM entered, the clock RAM kept) — is the
last row §5.1 leaves without a receiver, and its brief is
`docs/handoffs/the-st-214-the-ikbds-reset-input.md`. The blitter's `XRESET` stays `read`: the pad ring
carries it and the reference resets nothing, so the row waits on a crop of the net, not on code.
