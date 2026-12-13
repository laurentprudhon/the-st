# #305 + #306 after the drive motor — the pin rises, is dated, and the drive answers for its own select

**Session** 2026-12-13 (the second sitting on these two tickets). Reference host the laptop (12th Gen Intel
i7-12700H × 20). The brief this record answers is `docs/handoffs/the-st-305-306-drive-motor.md`; its numbers
were taken on `cb106e5`, and **the tree this record's baseline is `7adcc87`** — the merge of #316, which landed
the first sitting's work.

**In it:** #305 and #306, as the brief orders them: A1, A2 (machine), A3 (state), A4, A5 (rows). **Named, not
in this file:** #315 (its own instrument and measurement, landed in #316).

**Verdict: both tickets are closed by one rule, and the pair moved as the brief forecast.** The pin is the
chip's and now rises on an empty drive and is dated nine *nominal* revolutions after the last `h = 0` command
or the force interrupt that ended it; the **spindle** is that pin **and** the board's select, which is what the
lamp, the rotor and the drive sound read. A disk-less boot now makes one `motor-on` and one `motor-off` on both
OSes — TOS 1.62's sixty silent probes included.

## 0. The brief changed under the previous sitting, and this record says so

`c2ecd24` (`docs(handoffs): the brief for #305 and #306 — one motor rule, two symptoms`) deleted
`the-st-305-lamp-motor.md` and added the file this record answers. It landed after that sitting's worktree was
cut from `cb106e5`, so the sitting executed the *superseded* brief and merged #316 on it. Where the two files
disagree, the new one wins, and #316's own reading was half-right:

| ask | #316 said / did | this brief | now |
|---|---|---|---|
| A1 `SpinUp` raises the pin | untouched (`return at` before raising) | raise it on the chip's clock | **done** |
| A2 a force interrupt dates the drop | untouched; `DropMotor` guarded on a period that is 0 | keep `h`, date it on the chip's 200 ms | **done** |
| A3 the spindle is `MO ∧ ?` | `MO ∧ _media` — no disk, no rotor | `MO ∧ _select` | **replaced**, and the three rows #316 added rewritten |
| A4 `check-fdc`'s empty-drive motor rows | none | §K, red first | **done**, 61 → 66 |
| A5 a boot, heard | none | rows on a machine's frames | **done**, 12 → 16 |

The two predicates are not a detail: `MO ∧ _media` makes a disk-less boot silent by construction, which is the
opposite of what the owner asked for ("the real machine does make noises when the drive is empty and the machine
tries to access it"). `MO ∧ _select` gives the empty drive an edge while it is being probed and takes the lamp
dark the moment EmuTOS deselects.

## 1. What moved, by commit

- **`02952d2` `fix(chips): the pin rises and is dated, the spindle answers for its own select (#305, #306)`**
  - `Floppy.SpinUp`: on `NoDisk` the line rises at once (`_motor`, `_motorOnTick`, `_drive.Motor`) and the
    command runs with no six-revolution wait — the wait's content is the index, and there is none. A pending
    drop date is cancelled, as on the mounted path.
  - `Floppy.DropMotor`: nine revolutions on the drive's period when it has one, on `Floppy.RevolutionTicks`
    (6 400 000, the chip's own 200 ms) when it does not. The guard that returned with no date is gone.
  - `Floppy`: `_commandH` keeps the `h` bit of the command the chip last took (Type IV excluded — its low
    nibble is the interrupt condition), and `ForceInterrupt` calls `DropMotor(at)` when that bit was clear.
    This is the link EmuTOS's `flopcmd` leans on: every timed-out probe writes `FDC_IRUPT`.
  - `DiskDrive.MotorOn` = `_motor && _select`, and `DriveSnapshot.MotorOn` is that property.
  - `design/disk-drive-model.md` §3 carries the ruling beside `DriveSnapshot`, not only in a commit message.
- **`380b285` `test(harness): a boot, heard — the drives' sounds from a machine's own frames (#306)`** — the
  bench `check-drive-sound` never had: `MachineHost` + `Tick`, one `DriveSoundDetector` per connection, fed from
  the published surfaces exactly as the frame pump feeds one.

## 2. Witnesses, before and after

| witness | before (`7adcc87`) | after (`02952d2`) |
|---|---|---|
| EmuTOS pair / desktop / pops | `2eb7e7e2… / 5c84df90…`, 789, 37 641.0 | **`6619156c… / c1df1cda…`**, **864**, **38 152.6** |
| TOS 1.62 pair / desktop | `f5619352… / 85934b94…`, 759 | **`1db321e6… / c57130bd…`**, 759 (the desktop frame did not move) |
| `boot --frames 1400` → `disk_drive_motor` | `off` (the pin was never raised, #306's chain) | `off`, and the pin rose and fell on the way |
| `check-fdc` | 61 rows | **66** rows, PASS |
| `check-drive-sound` | 12 rows | **16** rows, PASS |
| `check-drive` / `check-disk` | 93 / 59, PASS | 93 / 59, PASS (three + two rows rewritten to the spindle) |
| `check-disk-mediach` / `check-cadence` / `check-view` | PASS | PASS |

**The two cadences the brief asks for (§4's A1/A2 witnesses), on the fixed tree:**

```
probe-disk … 2000 1200   EmuTOS, nothing mounted
f   400 motor 1 sel  0      ← the pin rises when the guest starts probing the drive
f  1100 motor 1 sel  0
f  1200 motor 0 sel -1      ← and falls nine nominal revolutions after the last command

probe-disk … 2000 900    TOS 1.62, nothing mounted
f   300 cmds 11 motor 1 sel  0   ← the pin rises (was `motor 0` at every cadence — the silence)
f   800 cmds 60 motor 1 sel  0
f   900 cmds 60 motor 0 sel -1   ← sixty probes, and the line has both its edges
```

**A5's readings, quoted:**

```
EmuTOS's disk-less boot gives drive A one motor-on and one motor-off — motor-on, motor-off
and nothing else — B:motor-on, B:motor-off, motor-on, motor-off
TOS 1.62's disk-less boot yields the same pair — motor-on, motor-off
a boot with a disk in it is the spindle's two edges and no insert — B:motor-on, B:motor-off, motor-on, motor-off
```

**A4 red first** (the tree before A1, `check-fdc`):

```
an empty drive's motor — the pin rises at once, and the force interrupt dates the drop
   FAIL  a cold h = 0 command raises the line at once — spinning False, motor-on at 0, command at 0
   FAIL  and the status byte's bit 7 reports it, which is what the guest polls
   FAIL  the force interrupt ends the command and leaves the line up for the nine revolutions it owes — spinning False, running False at 83199000
   ok    and the line falls nine nominal revolutions after the interrupt — motor off at -9 223 372 036 854 775 808
```

The fourth row passed for the wrong reason (a line that never rose has no date to miss); it now asserts the
date itself, `Math.Abs(MotorOffTick − drop) ≤ 2 × ByteTicks`, so it cannot pass vacuous again.

## 3. Beside the tickets

- **EmuTOS blips drive B, and that is the guest, not a second spindle.** `flopvbl` samples one drive every
  eighth VBL and takes floppy 1 on the odd multiples of eight (`bios/floppy.c`), so with the pin up drive B's
  `MO ∧ DS` goes true for the microseconds of that sample. The row names both drives instead of demanding
  silence from the one the guest does not use.
- **A blank disk boots nothing, so a boot does not click.** `DiskMedia.Formatted()` has no boot sector: EmuTOS
  reads track 0, finds no valid sector and stops, so there is no seek and no step sound. The step and seek
  sounds stay graded by `TheFourTransitions`' scripted motions; a boot-based step row would need a bootable
  image in the tree, which is a different (and unruled) instrument.
- **#316's rows were rewritten, not deleted.** The pin/spindle contrast they encoded is the valuable half; only
  the predicate changed (`_media` → `_select`).

## 4. Traps that were real

1. **The brief moved under the session.** `c2ecd24` replaced the file mid-flight, and the sitting that executes
   the *old* file lands an answer to a question nobody is asking. `git fetch` + `git log --oneline -1` before
   the first commit, and read the file from `origin/main`, not from the worktree you cut yesterday.
2. **`SpinUp`'s early return is two bugs in one line**: no pin (#306) and a six-revolution wait that silently
   becomes zero (a timing the mounted path never shows).
3. **`ForceInterrupt` is not an edge case.** Every probe a guest times out on ends there, and a TOS 1.62 boot is
   sixty of them; a command's `h` must survive into it or the line can never be dated.
4. **`DriveBank.Select` was never the problem**: `Disk.ApplyBoard` already hands each drive its own `DS`
   (`_drives[index].Select(instant, index == selected)`), so `MO ∧ _select` needed no wiring — only the
   predicate. Check what the board already does before building a distribution for it.
5. **A row that can pass with the line absent is not red.** Quote the FAIL *and* make the assertion do the work
   (the date, not just "not spinning").

## 5. The bar as it now stands

Stamped `00012bf` (branch `305-306-drive-motor`, working tree clean), reference host, both gates run alone:

- `check-fdc` **66** rows, `check-drive-sound` **16**, `check-drive` 93, `check-disk` 59, `check-disk-mediach` 8,
  `check-spool`, `check-cadence` 35, `check-view` — all PASS.
- `scripts/validate.sh` — **1 green tree with two red rows, both of them the moved fold and the box**: every
  row passes except `L1: the mono boot reached the desktop at '929', not the 780 the fold is blessed at`
  (the fold, below) and `G8: 7.14 ms a frame of 20.03 (budget 7.00, 6.62 on the desktop) — n 1254,
  38 152.6 pops a frame`.
- `scripts/cpu-shape-check.sh 7adcc87` — corpus **317 500 / 317 500** both columns (127 files) PASS;
  interface PASS (`cpu-surface` frozen, comment-states 0, `gen.py` + both builds); **the folds FAIL because
  they moved**, and that is the owner's re-bless:

  | fold | blessed (`cb106e5`) | this tree |
  |---|---|---|
  | EmuTOS | `2eb7e7e2… / 5c84df90…`, desktop executed 789 | **`6619156c… / c1df1cda…`**, desktop executed **864** (857, sampled 869), **38 152.6** pops |
  | mono (SM124) | `12b7b7c3… / 1da03eae…`, desktop executed 780 | **`c671fda0… / 715f81fa…`**, desktop executed **929**, 8 377 923 instructions, **41 215.8** pops |
  | TOS 1.62 | `f5619352… / 85934b94…`, desktop 759 | **`1db321e6… / c57130bd…`**, desktop 759 |

- **G8 is the host, not the change**: parent 7.19 / 7.08 / 7.31 against child 7.03 / 7.25 / 7.03, deltas
  −0.11 / +0.18 / −0.15, **median −0.11 ms** — inside `parent + 0.3 ms` — and the desktop window is under
  7.00 on both sides (6.62 / 6.57 / 6.61 vs 6.51 / 6.75 / 6.46). `pops_per_frame` differs by design here
  (37 641.0 → 38 152.6): the guest really does more work, because it now sees `MOTORON` and polls with the
  shorter timeout.
- **Why the folds move, in one sentence**: `MO` is bus-visible (`Fdc.Status` bit 7), so a pin that now rises
  changes `flopcmd`'s choice between `MOTORON_TIMEOUT` (1.5 s) and `MOTOROFF_TIMEOUT` (3.0 s), hence when its
  polls return, hence the guest's instruction count — and the desktop arrives 75 frames later on EmuTOS and
  149 later on the SM124 for the same reason. The movement *is* the faithfulness; a pair that stayed would be a
  pin the guest never saw.
