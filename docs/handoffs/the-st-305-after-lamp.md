# #305 after the lamp — the spindle's level, and the recorder #315 asked for

**Session** 2026-12-13 (the same sitting as #303's closure), reference host the laptop (12th Gen Intel
i7-12700H × 20). The baseline numbers were taken on `cb106e5` (`origin/main` at the checkout, a clean
worktree, no sibling session's `dotnet` running); the branch is `305-lamp-motor`.

**In it:** #305 (fixed) and #315's instrument and measurement (the ticket stays open — see §4).

**Verdict: #305 is fixed, and the fix is a readout, not a machine.** `drive-views.drives[].motorOn` and
`DriveSoundDetector`'s `motor-on` edge answered the chip's `MO` pin latch; they now answer the spindle's
own level — `MO` **and** a medium. The guest's path does not move: the blessed pair is byte for byte
identical, and the ticket's own witness (`disk_drive_motor=on` on a disk-less boot) flips to `off`.

## 1. What moved, by commit

- **`cb9494d` `fix(chips): the lamp and the spindle's sound are the drive's level, not MO (#305)`**
  - `DiskDrive.MotorOn` is `_motor && _media is not null`, and `DriveSnapshot.MotorOn` is that property
    (was `_motor` alone in both places). One expression, and the lamp, the case's lens, the drive-sound
    detector and `probe-disk`'s own line all read it.
  - `DriveBank.Motor` fans out to both connectors (`Disk.cs`): `MO` is U301 pin 20, routed to **both**
    `J303` (the 34-pin bus) and `J306` (the internal DIN) — one line, every attached drive
    (`design/board-inventory.md` §5's net list, line 902) — so the drive that is not selected spins too
    and the two drives' copies of the line cannot disagree: the `[lamp on, lamp, lamp on]` shape the
    ticket opened with.
  - `Floppy.DropMotor` **keeps its guard**; only its comment moved. The sentence it now carries is
    EmuTOS's own (see §3).
  - Rows: `check-drive` **+3**, `check-disk` (its `NoDisk` section) **+2**, `check-drive-sound` **+2**.
- **`04a5de2` `tools(harness): probe-frame …`** — #315's recorder: `MachineHost.Tick` →
  `FrameMailbox.TryTake` → `FrameWireEncoder` → the six lines `ui/main.js` runs, with the ticket's own
  colour instrument printed per frame, and a burst of pointer motion posted through `Controllers.Move`.

## 2. Witnesses, before and after

| witness | before (`cb106e5`) | after (`cb9494d`) |
|---|---|---|
| `probe-disk` … 99999 1400, drive A, nothing mounted | `f 480 … present 0 motor 1` | `f 1200 … present 0 motor 0` |
| `boot --frames 1400` → `disk_drive_motor` | `on` | **`off`** |
| `boot --frames 1400` → `digest_sha256` | `2eb7e7e2540fd977…` | `2eb7e7e2540fd977…` (**identical**) |
| `boot --frames 1400` → `stream_sha256` | `5c84df90edd76891…` | `5c84df90edd76891…` (**identical**) |
| `frames_to_desktop` / `pops_per_frame` | 789 / 37 641.0 | 789 / 37 641.0 |
| `check-drive` | PASS, 90 rows | PASS, 93 rows |
| `check-disk` | PASS, 57 rows | PASS, 59 rows |
| `check-disk-mediach` | PASS, 8 rows | PASS, 8 rows, **file untouched** |
| `check-drive-sound` | PASS, 10 rows | PASS, 12 rows |
| `check-cadence`, `check-view`, `check-frame-rect` | PASS | PASS |

**The sharpest proof is the pair, and it is the *unchanged* one.** A fix that moved when a drive's motor
falls would have moved the disk-less boot's digest (the brief's §6 forecast). This one moved nothing the
guest can read — the status byte's `MOTORON` is still the chip's — so the pair, the desktop frame and
`pops_per_frame` are the blessed ones to the digit, and the two symptoms changed anyway. That is the
whole claim: the line was right and the *readout* was the wrong boolean.

The second proof is `check-disk-mediach`, by breaking it: an earlier attempt at this ticket gave
`DropMotor` a nominal nine-revolution date on an empty drive, and that check went red — `drive A was
never selected in 64 frames` on both of its drive rows — because EmuTOS's `flopvbl` deselects on the
first pass where the status byte's `MOTORON` reads clear (`bios/floppy.c:1393`). A row the ticket never
named caught the wrong fix, which is why it is quoted here and not in the branch.

## 3. The oracle that corrected the premise

The brief's §2 read the part and saw a hole: `Floppy.DropMotor` schedules the stop nine revolutions after
a command and returns without a date when the drive cannot rotate, so `_motorOffTick` stays at
`long.MaxValue` and the line stays up for ever. The reading is right and the conclusion was wrong. The
part's own manual and the guest's own code say the hole is the hardware's:

> *"when there is a diskette in the currently-selected drive, the FDC will automatically turn off the
> motor after 10 revolutions if the device remains idle. this clears the FDC_MOTORON status bit, which is
> then detected in flopvbl() which deselects the drive. however, this method does not work when no
> diskette is present, since there are no diskette revolutions to be detected."*
> — EmuTOS 1.4, `bios/floppy.c`, "Handling of drive deselection"

EmuTOS then names its own fallback (`DESELECT_TIMEOUT`, five seconds) and uses the status bit it latched
to decide whether a spin-up is needed (`motor_on = status & FDC_MOTORON`, and `flopcmd` reads it). So the
`MO` line *must* stay up on an empty drive; a model that drops it tells the guest something no ST ever
told TOS, and the guest acts on it (§2's red rows). What was wrong was the two things drawn from it.

The drive's own level is the ruling the design already made, not a new one: `design/disk-path.md` §5's
correction of 2026-11-28 — *"`NoDisk` (motor off, no index, `READY` false)"* — and TEAC FD-235HF §12.2(1),
*"the spindle does not rotate at any condition while no disk is installed"*. `MotorOn` is now that
sentence: the line and a medium. A disk put on a chuck whose `MO` is still asserted starts the spindle at
once, because it is a level and not an edge — which is a row (`check-drive`'s third).

## 4. Beside the ticket, and #315

- **#306 (TOS 1.62's boot plays no drive sounds) — measured, not fixed, and it is a *different* ticket.**
  `DriveSoundDetector` gates `step`/`seek` on `motion.Present && motion.MotorOn`
  (`Audio/DriveSoundDetector.cs:104`). With #305's rule an empty drive's spindle is silent *correctly*,
  but a real drive's **stepper still moves with no disk in it** — the carriage travels and clicks, the
  head is merely unloaded (TEAC §3, no load solenoid) — and TOS's boot on an empty drive issues
  Restore/Seek commands. So #306's silence is the detector's gate, not the machine's silence. Comment
  drafted for #306; **not** folded in here.
- **#315 (the page and the machine disagree after a burst of pointer motion) — instrumented and
  measured; still open, with the remaining half named.** `probe-frame` (landed, `04a5de2`) runs the
  recorder the ticket asked for without a browser. Burst at frame 801 (5 × −500,−500 then +125,+135):

  | reading | value |
  |---|---|
  | frames through the wire | 840 |
  | page model ≠ machine's picture | **0** |
  | machine's picture at 790 / 802 (menu-bar black) | 640 / 678 words — the text is still there |

  So candidate 1 as written is refuted on the encoder's path (the commit happens after the send, and a
  mailbox drop is invisible to the diff by design), and candidate 2's transient bad paint did not
  reproduce at 50 fps. What is left is the page's own paint: `drawFrame` applies rects one at a time and
  gives up on a message *after* the earlier ones, and `feedAudio` runs before the pixels, so an exception
  or a rejected frame leaves the page's buffer behind the server's — coherent again after a reload
  because a new connection's first message is a full raster. The next instrument is a page-side digest
  (`main.js` debug hook) compared with `probe-frame`'s machine half at the same frame number, taken at
  the ~10 fps / 143-dropped rate the owner saw.

## 5. Traps that were real

1. **The oracle outranks the brief.** §2's mechanism was right and its conclusion was a one-line change
   that would have taught the machine to lie to EmuTOS. The vendored source (`roms/emutos-1.4/`'s
   `emutos-src-1.4.tar.gz`, `bios/floppy.c`) answered in one sentence what an hour of reasoning had not:
   read the guest's own comment about the hardware before "fixing" the hardware's silence.
2. **A check nobody named is the falsifier.** `check-disk-mediach` is about media change, not the lamp,
   and it is what killed the wrong fix. Run the checks that *read the same field*, not the ones whose
   names match the ticket.
3. **`pgrep -f <pattern>` matches its own command line.** A `while pgrep -f "validation-harness"` wait
   loop never exits — the shell running it carries the pattern. Bracket a character (`pgrep -f
   'validation-harness[.]dll'`) or match the process name.
4. **A picture read beside a `dotnet build` is a torn reading.** One `probe-frame` run printed an
   all-white 840×284 raster because the harness was rebuilt while it ran; the same instant on a settled
   tree is white 177 390 / green 60 450 / black 640. Instruments that read a binary's own state are not
   safe beside the compiler that rewrites it.
5. **`insert_at=none` and `settle_cut=on` are in the boot report for a reason** — the 150-frame settle
   window is what makes a disk-less boot's `disk_drive_motor` a *settled* reading rather than a
   mid-probe one.

## 6. The bar as it now stands

Stamped `8dc8972` (branch `305-lamp-motor`, working tree clean), reference host, both gates run alone
with nothing else building on the box:

- `scripts/cpu-shape-check.sh cb106e5` — **corpus mame 317 500 / 317 500** state and exact-clock
  (127 files) **PASS**; **folds PASS** — digest `2eb7e7e2…` / stream `5c84df90…`, desktop executed 789
  (782, sampled 823), `pops_per_frame` 37 641.0, i.e. **the blessed pair, unchanged**; **mono fold PASS**
  (`12b7b7c3… / 1da03eae…`, desktop executed 780, 40 321.0 pops); **interface PASS** (`cpu-surface`
  frozen, comment-states 0, `gen.py` + both builds).
- **G8 is red on this host and red on the parent too.** The three interleaved pairs, whole run: parent
  **7.72 / 7.42 / 7.56** ms against child **7.49 / 7.58 / 7.59** ms — deltas −0.09 / +0.21 / +0.07,
  median **+0.07 ms**, inside the `parent + 0.3 ms` rule; `pops_per_frame` 37 641.0 on both sides, so the
  work is the same and the delta is the answer. The desktop window is under budget on both: parent
  6.99 / 6.75 / 6.84 against child 6.90 / 6.96 / 6.91 (390 frames a side). `scripts/validate.sh`'s own
  G8 row read **7.15 ms of 20.03 (budget 7.00, 6.48 on the desktop), n 1179** on this tree — the same
  ambient-load reading the brief recorded on `origin/main` (7.45 / 7.07 / 7.57) and on #303's tree
  (7.05 / 7.28 / 7.27). **A/B before believing a G8 FAIL**: this one is the box, not the change.
- the pair, the desktop frame and `pops_per_frame` are `cb106e5`'s to the digit — this ticket needs no
  re-bless.
