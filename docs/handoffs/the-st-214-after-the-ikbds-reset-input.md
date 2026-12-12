# `the-st` — `#214` after-record: the IKBD's reset input, and the greeting the boot drops

**Written 2026-12-11, graded on `421a8d9` against the parent `2daa630`** — the commit the branch was cut
from. `origin/main` has since moved to `9c13783`, a docs-only brief for #231 (`git diff --stat 2daa630
origin/main` touches one handoff file), so the readings below describe the sources unchanged. Debug from the
worktree root, Release built for the gate.

The brief was a decision before a build, and the owner took both halves of it: **landing order (a)** — the
receiver on the transcription — and, on the clear itself, that the character in flight at the edge **dies**
(his words, 2026-12-11). The first choice is what §5.1's IKBD row now records; the second is
`_receiveBarrier`.

## What landed, by slice

| commit | slice | what moved |
|---|---|---|
| `421a8d9` | the receiver, the boot state, the rows | `Controllers`: `ResetKeyboard` (the pin), `BootRom` (the state, shared with the `$80 $01` command), `_receiveBarrier` (the receive side's clear), `PinResets` (the pin's own counter), `ApplyReset` on the **fifth input** of the wait `Run()` already had. `check-reset`: four rows, 13 → 17. `design/emulator-limitations.md`: §5.1's IKBD row rewritten, M3's residue sentence moved |

One code commit, and the docs commit that carries this record and the brief's closing state follows it.

**The count is 17, not the brief's 16.** §4 of the brief says "`check-reset` from 13 `ok` to 16, and one row
that reads `VersionByte` after the edge" — but §3 names three rows and §4's greeting is a fourth, so the
tree carries four keyboard rows and the check prints 17. Nothing was dropped to reach 16.

## The witnesses, before and after

| witness | parent `2daa630` | `421a8d9` | verdict |
|---|---|---|---|
| `check-reset` | 13 `ok`, `reset PASS` | **17 `ok`, `reset PASS`** | the ticket's own rows |
| `check-controllers` / `check-acia` / `check-input-view` | PASS | PASS | unmoved — the rows this ticket must not move |
| `boot --frames 800` | `363fad88…` / `bc6bc2cc…`, desktop 786, 38 071.4 pops | `2ea14dca…` / **`bc6bc2cc…`**, desktop 786, 38 071.4 pops | stream and work unmoved, digest moved |
| the fold, colour `--frames 1400` | `719611a3…` / `17fb76c0…`, 786 | `a61f107a…` / **`17fb76c0…`**, 786 | stream unmoved, digest moved |
| the fold, mono `--frames 1400` | `d24dd09b…` / `01d7c9de…`, 776 | `76952d36…` / **`01d7c9de…`**, 776 | stream unmoved, digest moved |
| `cpu-tests --corpus mame` | 317 500 / 317 500, exact-clock 317 500, 127 files | same | unmoved |
| `decode-golden` | 65 536 / 65 536 | same | unmoved |
| `check-bus` | PASS, 24 `ok` | same | unmoved |
| `comment-states.py --check` | 0 in 14 (`Cpu`), 0 in 21 (`Chips`) | same | no file added, both directories read |

**The sharpest proof is the pair of rows that disagree, not the unmoved stream.** A subscriber that never
fired would also leave `run.stream` byte-identical, so the fold is *not* the evidence that the pin reached
the part. `check-reset`'s first keyboard row is: the same `$0F` byte, on the same programmed wire, written
before the edge — **0 received, the Y origin still at the top** — and with the `RESET` taken out of the
program, **1 received, the origin at the bottom**. The edge is at 22 680, inside the 40 960-tick character.
That is the clear firing, and its control is the same byte landing when it should.

## The movement, and why it is a finding rather than a bless

EmuTOS executes a `RESET` of its own at **tick 1416** of a boot (`driver 10` — the CPU, and 496 ticks
between the two records; the hold is 124 clocks). Until this ticket nothing in the model took it. Now the
IKBD does, and three things follow, in the order the machine does them:

1. **The walk restarts** at column 1 at 1416 instead of keeping the power-on phase (`_nextColumn` moves by
   1 416 ticks), which moves the scan's dates and therefore the batch boundaries;
2. **`$F1` is offered** at 1416 into an ACIA that is still **unprogrammed** (`divisor 0`, measured) — so the
   part drops it by `design/input-path.md` §5.6 rule 1, the rule that exists so a boot's `$F1` cannot arrive
   before TOS writes `$96`. `BytesSent` and the ACIA's `UnprogrammedDrops` each count one;
3. **the counters** (`PinResets`, and the extra subscription on the wait) join the digest.

**Nothing the guest can read changed.** `run.stream` is byte-identical at 800 and at 1400 frames on both
tubes, the desktop is still executed at 786 (colour) and 776 (mono), the colour boot's `pops a frame` is 38 071.4 on
both trees and its `machine time` is the same 512 819 200 ticks, and `batches` moves by −1 830 words over
800 frames — the walk's phase, not the guest's work. (`frame_mean_on_desktop_ms` moves with the host and is
Debug wall-clock: 80.47 → 82.78 ms in a run that shared the box with two other sessions.) `run.digest` moved: `363fad88…` → `2ea14dca…` at 800,
`719611a3…` → `a61f107a…` (colour) and `d24dd09b…` → `76952d36…` (mono) at 1400.

So the ask is one line: **bless both digests, leave both streams and both desktop frames as they stand.**

## What the session found beside the ticket

1. **The brief's boot-state list is wrong in one word, and the source wins.** §2 of the brief says the
   stick returns "at `Off`". Hatari's `IKBD_Boot_ROM` sets `JoystickMode = AUTOMODE_JOYSTICK` (`ikbd.c:558`),
   and `includes/ikbd.h:76` makes that the event mode — the model's `StickMode.Events`, which is also the
   part's power-on default. A boot state that put the stick at `Off` would have made construction and reset
   disagree for no reading. §5.1 carries the corrected sentence.
2. **The clear cannot be built on the command log's cursor, and the measurement is what said so.** The
   engine materialises a command record at its **landing** instant (`Engine.Write` batches), so at the edge
   the log holds nothing to skip and the first cut of `ResetKeyboard` cleared nothing: the row read "1
   received, Y origin −1" on both benches. The clear had to be a date — `_receiveBarrier = edge +
   CharacterTicks` — which is also what keeps "a byte written inside the hold lands" true by construction
   (a write at `edge + 100` lands at `edge + 41 060`).
3. **A byte the IKBD offers is complete one character after the offer.** `Acia6850.Receive` records the
   offer and `StartCharacter` loads the register at `offerAt + CharacterTicks`, so the greeting is readable
   at `edge + 40 960`, not at `edge + 4 000`: the first cut of that row read status `$02` (TDRE alone) and
   looks exactly like a model defect. Rows that poll the ACIA late are right; rows that poll it one wake
   after the offer are reading the wire, not the register.
4. **The reference delays the boot's greeting and this model does not.** `IKBD_RESET_CYCLES` is 502 000
   cycles (~63 ms at 8 MHz, `ikbd.c:108`) between the reset and `$F1`, and `bDuringResetCriticalTime` — the
   window §5.3's both-disabled rule reads — lasts exactly as long. Here the greeting leaves at the edge and
   the window closes when it does, one character later (~1.3 ms). At boot this is invisible (the ACIA is
   unprogrammed, and TOS writes `$96` long after), but a guest that programs the ACIA, resets and then
   sends `$12`/`$1A` inside 63 ms sees the reference's window and not this model's. Filed as [#238](https://github.com/laurentprudhon/the-st/issues/238): it is
   #146's rule, not this row's, and the boot pair does not move either way.

## Traps that were real

1. **The clock row needs a program, not just a write.** `$1B` and its six BCD bytes take seven characters
   (286 728 ticks), and the edge has to fall *after* the last of them or the row proves nothing. The bench
   carries the loop (`MOVE.L #3000,D0` / `SUBQ.L #1,D0` / `BNE.S` — ~113 ticks an iteration), and the row
   asserts the edge's own instant against the last landing.
2. **The fifth input is the whole mechanism** (#101's one-wake rule): a second coroutine beside `Run()`
   never fires, and the pin costs one subscription per resume — `subscriptions / frame` 62 212.1 → 62 667.4,
   which is the only bookkeeping the wait's new input adds.
3. **`IKBD_Reset(true)` is not the instruction** (the brief's trap 2): a model that cleared the six cells
   would pass every row that never writes the clock, and the clock row is the one that writes it.

## The bar as it now stands

`scripts/cpu-shape-check.sh 2daa630` on `421a8d9`, stamp `runs/20261211T222214Z/shape`, the tree clean at
the run's start:

| verdict | reading |
|---|---|
| the corpus | 317 500 / 317 500 state and exact-clock over 127 files — **PASS** |
| the fold, colour | digest `a61f107a…` / stream `17fb76c0…`, the desktop executed at 786 (779, sampled 788), 37 646.5 pops a frame — **RED on the digest** (the bar is `719611a3…`); the stream and the desktop frame are the bar's own |
| the fold, mono | digest `76952d36…` / stream `01d7c9de…`, desktop 776, 7 161 153 instructions, 40 301.3 pops a frame — **RED on the digest** (the bar is `d24dd09b…`); the stream and the desktop frame are the bar's own |
| G8 | parent 8.24 / 8.28 / 8.24 vs child 8.26 / 8.24 / 8.09 ms; deltas +0.04 / −0.03 / +0.02, **median +0.02 ms**; the desktop window 7.69 / 7.80 / 7.67 vs 7.73 / 7.77 / 7.69 (390 frames a side); pops a frame 37 646.5 on both — the delta is inside the bar, the absolute (8.24 ms against 7.00) is **red on both trees**, which is the host: the run shared the box with two sibling sessions (`/opt/data/the-st-wt/213-the-fdcs-reset-input`'s own gate and `/opt/data/the-st-wt-231`'s typed boots, both visible in `ps` during it), and the parent's own three pairs read 8.24 / 8.28 / 8.24 ms, i.e. at the budget without any child to compare against |
| the interface | `cpu-surface` 0 divergences from ADR 0015 §1, `comment-states` 0 findings in 14 files, `gen.py` Sync+Folded (18 090 lines each) and a Release build of both — **PASS** |

The gate's verdict is **FAIL**, and every red row is named above: the two digests are the bless ask, and
G8's absolute is the host's. Nothing in the gate says the machine behaves differently — the streams, the
desktop frames, `pops a frame` and the workload are unmoved.

## What is left

- **The bless landed** — `8e5147e`, on the owner's word: `EXPECT_DIGEST` colour `a61f107a…`, mono `76952d36…`,
  measured on the merge `2b65182` in a fresh worktree. `EXPECT_STREAM` (`17fb76c0…` / `01d7c9de…`) and
  `EXPECT_DESKTOP` (786 / 776) stand as they were, and the gate reads the folds PASS on that commit; its only
  red is G8's absolute (8.38 / 8.13 / 8.29 ms against 7.00, parent 8.53 / 7.86 / 8.15 — the same host
  reading, the delta median +0.00 ms).
- **#238** — the reset window's length (a character here, `IKBD_RESET_CYCLES` there), filed from finding 4.
- **The next ticket is #239** ("the host's reset: a driver that is not the CPU's instruction", brief
  re-read on `8e5147e`); the parallel alternative is **#232** (the keyboard, the pointer and the ports), then
  #233 (sound) and #234 (disks). #213 (the FDC's reset input) is still open beside them.
