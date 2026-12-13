# #305 — the lamp is lit and the motor never stops: an empty drive's `MO` has no date to drop on

**Session** 2026-12-13, reference host the laptop (12th Gen Intel i7-12700H × 20). The numbers below were
taken on `d6d2d7c` (#303's fix, `origin/main` once this brief is pushed) — `git log --oneline -1` after the
fetch is the authority, not this line.

**In it:** #305 (the motor line and the lamp). **Named but not closed here:** #306 (TOS 1.62's boot plays
no drive sounds) — §5 says how one measurement separates them, and neither is a row in this file. **Filed
while #303 closed:** #315 (the page and the machine disagreeing about the picture after a burst of pointer
motion — not this ticket, but the same sitting's instrument drives the page).

## 1. The next ticket

**#305.** It is now measurable and cheap: #303 landed `probe-disk`, which mounts a store entry through the
page's own path and prints the drive's mechanics every ten frames. **Do not re-open #303** — the guest's
reads are byte-true on a preserved track and its rows are green.

The measurement this brief rests on is already on the ticket (the comment of 2026-12-13): read it before
planning anything, and re-take it rather than trusting it.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main
git worktree add -b 305-lamp-motor /opt/data/the-st-wt/305-lamp-motor origin/main
cd /opt/data/the-st-wt/305-lamp-motor
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-305
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll
dotnet $H check-disk-mediach                                    # 8 rows, "disk-mediach PASS"
dotnet $H check-cadence                                         # 35 rows, "cadence PASS"
dotnet $H check-drive-sound                                     # "drive-sound PASS"
dotnet $H boot --frames 1400                                    # 2eb7e7e2… / 5c84df90…, desktop 789, pops 37 641.0
dotnet $H probe-disk roms/emutos-1.4/etos256uk.img /opt/data/the-st/store 79c2d1d15e908ed2 1500 1100   # mount frame past FRAMES: watch `motor` with nothing in A
```

## 2. The defect, as measured

Owner, on #305: *"the disk LED is on all the time with emutos, and the motor sound never stops"*; the
page's bar read `[lamp on, lamp, lamp on]` — power on, **drive A off, drive B on** with nothing mounted.

`probe-disk` on an EmuTOS boot with **nothing** in either drive:

```
f   480 act running  pc e0a2b6 sr 2300 ins 2696565 | fdc cmds 13 irq 6 BUSY lost 0 bursts 0 … | drv present 0 motor 1 track 0 sel 0
```

`present` 0 and `motor` **1** at the same instant. That field is what both symptoms are drawn from —
`View/DriveViewProjection.cs`'s `motorOn` (the bar's lamp) and `Audio/DriveSoundDetector`'s `motor-on`
edge (the spindle's loop, which no `motor-off` ever closes).

Note the *lamps* no longer agree with the ticket's pair: in this session's browser, both drives empty, the
bar read `{a: "lamp on", b: "lamp"}` — the mirror of the ticket's `[lamp on, lamp, lamp on]`. Both are one
boolean at two instants, so the row must name the drive and the instant it reads.

**The mechanism, read off the part.** `Floppy.DropMotor` (`Chips/Floppy.cs`) schedules the stop nine
revolutions after a command whose `h` bit was clear — and returns **without a date** when
`_drive.RevolutionTicks <= 0`, which is exactly the *NoDisk* state (no media, no index, §5 of
`design/disk-path.md`'s ruling). `Complete` then leaves `_motorOffTick` at `long.MaxValue`, the idle loop
never wakes to stop the motor, and `_motor` — hence `MotorOn` — stays true for ever. Two candidates:

- **S1 — the motor line has no date on an empty drive.** Confirm: `MotorOn` still true (and
  `_motorOffTick` still `long.MaxValue`) thousands of frames after the last command, with no media.
- **S2 — the line is right and the projection is wrong** (a lamp drawn from the other drive's snapshot).
  Confirm: `Drive(0).MotorOn` and `Drive(1).MotorOn` at one instant, read from the machine, not the page.

S1 is what the model does today; the ticket's own scope names both.

**What is *not* the defect.** With a disk mounted the motor legitimately runs while the guest reads and
drops after: `boot --floppy …` ends with `disk_drive_motor=off`, and `check-drive-sound`'s four
transitions are green. A fix must not stop the spindle under a live transfer.

## 3. The instrument, and the one field it already prints

`probe-disk` (`tools/validation-harness/ProbeDisk.cs`, landed with #303) walks the page's own path —
`SpoolStore` → `Find(handle)` → `Open` → `MachineHost.PowerOn` → `Insert` → `Tick` — and prints one line
every ten frames (every hundred before the mount):

```bash
dotnet $H probe-disk [ROM] [STORE-DIR] [HANDLE] [MOUNT-FRAME] [FRAMES]
```

Each line carries `act` (`host.Activity`, #254), `pc`/`sr`, the controller's commands/INTRQ/BUSY/LOST,
`bursts`, `dropouts`, and the drive's `present`, **`motor`**, `track`, `sel` — the exact fields the lamp
and the sound are drawn from. `HANDLE` is the store's content hash (`SpoolStore.Find`), never a path; an
omitted handle takes the store's first readable entry. A mount frame past `FRAMES` mounts nothing and
watches both drives empty — which is this ticket's reading.

The guest's own symbols: `roms/emutos-1.4/etos256uk.sym` for `boot --watch`/`--peek`. TOS 1.62 has no
`.sym` (ADR 0010 §4.3) and is not this ticket's instrument.

## 4. The row that would catch it, and where it goes

`tools/validation-harness/CheckDrive.cs` (the drive's own file), one row and no boot:

> a drive with no media, a `Read Sector` written to it through the part, and its motor line: `MotorOn`
> true while the command is up, **false again nine revolutions after the idle loop's own date** — the same
> nine `MotorOffRevolutions` a mounted drive gets, or whatever the owner rules for a drive that cannot
> rotate.

`check-drive` is 20 rows today; state the delta in the record. Prove the row red first: revert
`DropMotor`'s guard (or the fix's line), rebuild, quote the `FAIL`, restore by sha256.

## 5. What #306 needs from the same sitting

#306 (*no drive sounds on TOS 1.62's boot*) is one measurement from being this ticket or the shell's: the
detector's `motor-on` fires on the first frame it sees the line high, so a line that never drops cannot
produce the second edge — and `check-drive-sound`'s `ASessionThatEndsPoweredOff` already records that the
session's last word on the wire is `motor-on`. If S1 confirms, #306's silence is the same boolean; say so in
a comment on #306 rather than fixing two tickets in one.

## 6. What the fix costs, in pair terms

The blessed pair (`2eb7e7e2… / 5c84df90…`, desktop 789, pops 37 641.0) is a **disk-less** boot, so a fix
that moves when an empty drive's motor falls will move exactly that boot's digest — post both pairs for the
owner's blessing rather than treating the movement as a defect (`the-st-virtual-chips`' rule, and #303's own
record for the shape of the sentence). `check-drive-sound`'s and `check-disk-mediach`'s rows are the ones
that move if a motor's timing changes: quote them before and after.

**G8 on this host, today**: `scripts/validate.sh`'s G8 row reads **7.45 / 7.07 / 7.57 ms** on
`origin/main` and 7.05 / 7.28 / 7.27 ms on #303's tree in three interleaved pairs — above the 7.00 budget
on both, i.e. the host's ambient load, not the change. A/B before believing any G8 FAIL, and quote the
`g8/run.state` figures, never a single run's mean.

## 7. Traps

1. **The lamp is a level, not an event.** `DriveSnapshot.MotorOn` is the drive's `_motor` at the sampling
   instant, and `drive-views` is pulled at a human's rate. Two readings that differ are two instants.
2. **`DropMotor` needs a date and *NoDisk* has none** (`RevolutionTicks` 0). A fix that special-cases the
   empty drive must leave the mounted drive's nine revolutions untouched — `check-drive-sound`'s
   `motor-off` edge is that row.
3. **`Machine.PeekByte` reads RAM only** (`Machine.cs:191`): at `$E00000` it answers the boot's shadow.
   Read `Machine.Rom.Bytes` for a ROM.
4. **The store is content-addressed.** A file dropped into `store/` is not an entry until `spool.json` and
   the scan agree; go through `SpoolStore.Commit`/`Find`, never a path — and a spooled file's *name* is not
   its handle (the owner's store holds `79c2d1d15e908ed2.stx` named `76599b6b7eb11d88.stx`, #253's
   write-back rename).
5. **`boot` exits 2 when no desktop is reached** — 2 is "no desktop", not "refused".
6. **Do not measure G8 beside three Debug boots** and never beside another session's shell: this host
   carries several. Kill your own hosts (`pgrep -af TheST.Host`) before quoting a frame figure.
7. **The page's pointer is relative and clamped**; a synthetic walk of large negative moves can leave the
   canvas and the machine disagreeing (#315) — read the machine, not a screenshot of the page, when the
   question is the drive's state.

## 8. Reading list

- **#305** (and the comment of 2026-12-13 on it), **#306**, **#315**, and #303's closure comment — the
  preserved-track row is the neighbour this ticket must not re-open.
- `design/disk-path.md` §5 (the drive's motor and the *NoDisk* ruling), `design/disk-drive-model.md` §2.1/§3.
- `src/TheST.Machine/Chips/DiskDrive.cs` (`Motor`, `MotorOnTick`, `IndexAt`), `Chips/Floppy.cs` (`SpinUp`,
  `MotorOn`, `DropMotor`, `StopMotor`, `Complete`).
- `src/TheST.Emulator/View/DriveViewProjection.cs` (`motorOn`), `Audio/DriveSoundDetector.cs`.
- `tools/validation-harness/CheckDrive.cs`, `CheckDisk.cs`, `DriveSoundChecks.cs`, `ProbeDisk.cs`.
- EmuTOS's `bios/floppy.c`: `flopcmd`'s `FDC_HBIT` and `flopvbl`'s deselect-after-timeout — the driver's own
  motor policy is the oracle for who should drop the line.
