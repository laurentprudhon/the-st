# #305 + #306 — the motor line and the drives' voice: the pin the chip drives, the spindle the drive turns

**Session** 2026-12-13, reference host the laptop (12th Gen Intel i7-12700H × 20). Every number below was
**re-taken on `cb106e5`** (`origin/main`, #303's landing plus its docs) in a detached worktree — `git log
--oneline -1` after the fetch is the authority, not this line.

**One file, two doors, one mechanism.** This file **absorbs and replaces** `docs/handoffs/the-st-305-lamp-motor.md`
(deleted in the commit that adds this one: two briefs for one ticket is two authorities, and the deleted one
planned #305 as a `DropMotor` one-liner that the readings below half-falsify). Where the two disagree, this file
wins.

| ticket | the door | the state on `cb106e5` |
|---|---|---|
| [#305](https://github.com/laurentprudhon/the-st/issues/305) | the bar's lamp and the spindle's loop | **the defect is real and now measured on the MO *pin*, not the drop**: EmuTOS's disk-less boot holds `motor 1` from frame 100 to the end of the run, with `sel 0` (a drive is selected) — a fix |
| [#306](https://github.com/laurentprudhon/the-st/issues/306) | TOS 1.62's boot is silent | **not #305's boolean and not the shell's**: TOS 1.62's disk-less boot issues **60** FDC commands and the motor line **never rises** (`motor 0` at every cadence) — the same rule, seen from the other side: a fix, in the same mechanism |

**Named, not in this file:** #315 (the page and the machine disagreeing after a burst of pointer motion — its
own brief, its own instrument).

## 1. The next ticket, and the order

**#305 and #306 are one session** because they are one rule: the four lines below are the same hole read at two
social instants. Take them in this order — the machine first (A1, A2), the state's meaning second (A3), the rows
third (A4, A5) — because A3's reading is only true once A1 has made the pin rise.

**The owner's ruling is A3's second half** (does the lamp mean the pin or the spindle?), and it is the only
question in this file. Everything else is faithfulness to the part.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 305-306-drive-motor /opt/data/the-st-wt/305-306-drive-motor origin/main
cd /opt/data/the-st-wt/305-306-drive-motor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/                    # no ROM in a fresh worktree, and every boot needs one
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-305
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug          # Build succeeded, 0 warnings
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-fdc            | tail -1   # fdc PASS        (61 rows — the motor rule is §F, the no-disk case §H)
dotnet $H check-drive          | tail -1   # drive PASS      (90 rows, not the 20 the deleted brief said)
dotnet $H check-drive-sound    | tail -1   # drive-sound PASS — a disk in and out, the spindle's two edges, …
dotnet $H check-disk-mediach   | tail -1   # disk-mediach PASS (8 rows)
dotnet $H boot --frames 1400               # 2eb7e7e2… / 5c84df90…, desktop 789, pops 37 641.0,
                                           # and `disk_drive_motor=on` with `disk_drive_index=-1`  ← #305, in the report

# the two cadences this file's readings came from (both with NOTHING mounted: a mount frame past the run)
dotnet $H probe-disk roms/emutos-1.4/etos256uk.img /opt/data/the-st/store 79c2d1d15e908ed2 2000 600 \
  | grep -E '^f ' | awk '{for(i=1;i<=NF;i++) if($i=="drv") print $2,"present",$(i+2),"motor",$(i+4),"sel",$(i+8)}'
#   EmuTOS: f100…f600 → motor 1 at every line, sel 1 → -1 → 0        ← the line is up and never falls
dotnet $H probe-disk /opt/data/cache/tos162/tos162uk.rom /opt/data/the-st/store 79c2d1d15e908ed2 2000 900 \
  | grep -E '^f ' | awk '{for(i=1;i<=NF;i++) if($i=="cmds") c=$(i+1); for(i=1;i<=NF;i++) if($i=="drv") print $2,"cmds",c,"motor",$(i+4),"sel",$(i+8)}'
#   TOS 1.62: f300 cmds 11 motor 0 sel 0 · f800 cmds 60 motor 0 sel -1 ← the line never rises at all
```

`/opt/data/cache/tos162/tos162uk.rom` is accept-list entry **`1.62-uk-a`** (262 144 B, `sha256 c0c2cf66…`) —
`roms/tos-hashes.json` is the list, and `boot --tos <dump>` is the door (`--image` checks the *EmuTOS* manifest
and refuses a TOS dump by name; `probe-disk` reads bytes and accepts either).

## 2. The defect, as measured

**#305, EmuTOS, nothing in either drive** (`probe-disk … 2000 600`, drive 0's snapshot, `sel` = `SelectedDrive`):

```
f   100 present 0 motor 1 track 0 sel  1     ← frame 100: the line is already up
f   300 present 0 motor 1 track 0 sel -1
f   400 present 0 motor 1 track 0 sel  0     ← and a drive is selected again, for the rest of the run
f   900 present 0 motor 1 track 0 sel  0     ← (frames 1000/1100 of a longer run: identical)
```

`boot --frames 1400` says the same at the end of a settle window, from a different instrument:
`disk_selected=0`, `disk_drive_motor=on`, `disk_drive_index=-1`, `disk_fdc_running=idle` — 150 idle frames of
desktop, no command running, the line still up. `disk_drive_motor` is **drive 0's** `MotorOn`
(`BootCommand.cs:1394`) whatever `disk_selected` says.

**#306, TOS 1.62, nothing in either drive** (`probe-disk … 2000 900`):

```
f   100 cmds  0 motor 0 sel -1
f   300 cmds 11 motor 0 sel  0     ← TOS has selected drive A and run eleven commands
f   500 cmds 11 motor 0 sel  0
f   800 cmds 60 motor 0 sel -1     ← sixty commands, A deselected, and the line has never been up
```

Sixty commands against an empty drive and the motor line never rises: **that** is the silence. The detector's
rule is "the difference is the sound" (`DriveSoundDetector.Observe`: it answers only `Present`, `MotorOn` and
`Track` transitions, and nothing at all on the first frame it sees), so a line that never rises produces no
`motor-on`, no `motor-off`, and — with no media — no step. TOS 1.62's boot is silent by construction today.

**What is *not* the defect** (measured, so do not re-open it): with a disk mounted the spindle runs and stops —
`boot --floppy …` ends `disk_drive_motor=off`, `check-drive-sound`'s ten rows are green, `check-fdc`'s motor rule
(six revolutions before a cold command, nine idle ones after, `h = 1` never drops) is green. #303's read path is
byte-true on a preserved track; nothing here is #303.

**And the two tickets are not the same boolean** — the deleted brief's guess. #305 is "the line rises and is never
dated"; #306 is "the line is never raised". They are the two halves of `Floppy`'s motor rule, whose only clock is
the media's.

## 3. The mechanism, in four links, read off the part

One constant decides all four: **`DiskDrive.RevolutionTicks` is `_media is null ? 0 : DiskLayout.RevolutionTicks`**
(`Chips/DiskDrive.cs:333`) — zero exactly when the drive is empty. `Floppy.RevolutionTicks` (6 400 000, its own
oscillator's 200 ms) is the constant the chip has and the drive has not.

- **`SpinUp` (`Chips/Floppy.cs:1500-1505`) returns before it raises `MO`**: `if (_drive.RevolutionTicks <= 0) return at;`
  comes *before* `_motor = true; _drive.Motor(at, true)`. An `h = 0` command with no media therefore executes at
  once and the **pin never rises** — #306's chain, and it also means the six-revolution wait silently becomes zero.
- **`Complete(end, keepMotor)` (`:1594-1608`)**: `h = 1` sets `_motorOffTick = long.MaxValue` (correct — the bit
  says "do not drop") and `h = 0` calls `DropMotor` (`:1545-1550`), which **returns with no date** when
  `_drive.RevolutionTicks <= 0`. So an `h = 1` command's line has no date at all, and no later `h = 0` command
  can give it one on an empty drive.
- **`ForceInterrupt` (`:1454-1489`) ends a command and never touches the motor.** This is the link EmuTOS's own
  driver relies on: `flopcmd` (`bios/floppy.c:1532-1562`) polls with `timeout_gpip(motor_on ? MOTORON_TIMEOUT :
  MOTOROFF_TIMEOUT)`, and **on timeout writes `FDC_IRUPT`** (= a Force Interrupt) and returns −1. A guest whose
  probes all time out force-interrupts every one of them; every one leaves the line as it found it.
- **`DiskDrive.Select` (`Chips/DiskDrive.cs:260-264`) records `_select` and nothing else.** On the machine, `MO`
  is the chip's pin and the **spindle is the drive's** — a drive whose `SEL` is low cannot turn, and its LED is
  dark. Today the reported `MotorOn` is the pin (`:179`), so a deselected drive with `MO` high still reads as
  "spinning" to everything above: `Projections.cs:309` (`drive-views[].motorOn`), `MachineHost.MotionOf` →
  `DriveMotion.MotorOn` → `DriveSoundDetector`.

**The chip's own policy, from the guest that reads it.** EmuTOS says in so many words (`bios/floppy.c:229-243`):
*"when there is a diskette in the currently-selected drive, the FDC will automatically turn off the motor after
10 revolutions if the device remains idle. this clears the FDC_MOTORON status bit, which is then detected in
flopvbl() which deselects the drive. **however, this method does not work when no diskette is present, since
there are no diskette revolutions to be detected.** to handle this situation, the local variable `deselect_time`
stores the earliest time (in ticks) to deselect the currently-selected drive"* (`MOTORON_TIMEOUT` 1.5 s,
`MOTOROFF_TIMEOUT` 3.0 s). Two things follow, and they are the brief's spine:

1. **With no media, the real `MO` pin stays high** — the model's `DropMotor` guard is faithful. The pin is not
   the defect on its own.
2. **What the spindle does is the drive's answer**: the guest deselects (1.5 s), and on the machine that ends the
   rotation and darkens the LED. The model has no such answer — `Select` records the level and `MotorOn` keeps
   reporting the pin.

So the chain is: the guest force-interrupts (the model leaves `MO` high) → the guest deselects (the model records
`-1` and still reports the drive spinning) → the page's lamp stays lit and the sound loop never closes. **#305 is
a state-semantics defect with a machine-side first link** (`SpinUp` raising no pin is #306's), and the two land
together because a session that fixes one and not the other leaves the pair reading "lamp off, sound on".

## 4. The asks, in the order to take them

**A1 — `SpinUp` raises the pin on the chip's clock (machine, `Chips/Floppy.cs:1500`).** When
`_drive.RevolutionTicks <= 0`, raise `_motor`/`_motorOnTick`/`_drive.Motor(at, true)` first and then return `at`
— the chip asserts `MO` whatever is in the drive (EmuTOS's own comment about `flop_init`'s probe: *"the attempt
to detect it will leave the motor line on, causing drive 0 to spin until it's accessed, even if it contains a
diskette"*). Do **not** invent a six-revolution wait on a drive that cannot rotate: the wait's content is the
index, and `NoDiskDoesNotComplete` (`CheckFdc.cs:509`) grades the command staying `BUSY` for twenty revolutions.
*Witness:* the TOS 1.62 cadence above reads `motor 1` at `f300`–`f800` (today `0`), and `check-fdc`'s 61 rows stay
green.

**A2 — a force-interrupted command dates the drop (`Chips/Floppy.cs:1454`).** `_busy = false` today; the real chip
terminates the command and the `h` bit of *that* command decides what `MO` does next. The bit is not kept per
command today (each handler reads `command & 0x08` and calls `Complete`), so the fix stores it — one field, set at
`Command` dispatch — and `ForceInterrupt` calls `DropMotor(at)` when it was clear and leaves the line alone when it
was set. *Witness:* after A1+A2 the EmuTOS cadence's line falls about nine nominal revolutions after the last
force-interrupt (`probe-disk … 2000 1400` → `motor 0` by `f1100`); TOS 1.62's falls nine revolutions after its
last probe (`motor 1` at `f300`, `motor 0` by `f900`), which is exactly the two-edge sound #306 asks for.

**A3 — the drive answers for its spindle, and the page asks the drive (state).** Two halves:
*the machine's*: `DriveSnapshot.MotorOn` (and so `DriveMotion.MotorOn`) reads the **spindle** — `_motor && _select`
— while `Fdc.Status`'s bit 7 keeps reporting the **pin** (`CheckFdc.MotorRule` asserts that bit and EmuTOS polls
it: `motor_on = status & FDC_MOTORON`);
*the ruling*, which is the owner's: **is the bar's lamp and the spindle's loop the pin or the spindle?** The
recommendation is the spindle — it is what the drive's rotor and its LED do, and it is what makes EmuTOS's
deselect visible (`sel -1` at `f800` must read `motor 0` even with the pin high). A2's rule is unaffected either
way; A1's is unaffected too. Put the answer in `design/disk-drive-model.md`'s motor section and in
`DriveSnapshot`'s own doc comment, not in a commit message.
*Witness:* the page, driven through its own path (`check-drive-sound`'s `ASessionThatEndsPoweredOff` already
records that a session's last word on the wire is `motor-on` — that row exists because of this hole), and
`drive-views[].motorOn` for a deselected empty drive (today `true`, after A3 `false`).

**A4 — `CheckFdc`'s empty-drive motor rows (`tools/validation-harness/CheckFdc.cs`).** A sibling of `MotorRule`
(`:372`) built on the `NoDisk` bench (`:509`'s `Bench(_ => NoDisk)`):
> a cold `h = 0` command on a drive with no media: the motor line **rises at once** (no six-revolution wait —
> nothing rotates), the command stays `BUSY`, and a `Force Interrupt` ends it with the line falling nine
> **nominal** revolutions later. And with `h = 1`: the line rises and the force interrupt leaves it up.

Prove it red first (the tree has no such row): run it before the fix and quote the `FAIL`. `check-fdc` is 61 rows
today — state the delta in the record.

**A5 — the detector's own boot row (`tools/validation-harness/DriveSoundChecks.cs`).** #306's ticket asks for a
page-side count; the seam is not needed for the assertion, only for the sound. Add a row that drives **one
detector from a machine's frames** across a disk-less boot (`MachineHost` + `Tick`, the `boot` instrument's own
loop — the file has no such bench today, which is why a boot's silence is nobody's row):
> EmuTOS's disk-less boot yields `motor-on` … `motor-off` and nothing else; TOS 1.62's yields the same pair; a
> boot with a disk mounted yields `motor-on`, steps, `motor-off` — and never an `insert` (the first frame is
> silent, `TheFirstFrameIsSilent`).

Today the EmuTOS pass yields exactly one `motor-on` and no `motor-off`, and the TOS 1.62 pass yields nothing at
all: quote both before the fix. Keep `check-drive-sound`'s ten rows and its pinned count — the new rows go in
that file, and the record states the count it then prints (today `10`), not a number guessed here.

## 5. What the fix costs, in pair terms

**The pair moves, and the movement is the proof.** The `MO` pin is bus-visible: `Fdc.Status`'s bit 7 is what
EmuTOS's `flopcmd` reads to choose `MOTORON_TIMEOUT` (1.5 s) against `MOTOROFF_TIMEOUT` (3.0 s), so A1/A2 change
when a guest's poll times out, hence the guest's instruction count, hence `run.digest`/`run.stream`. Post **both
boots' pairs** for the owner's blessing in the record (the `the-st-virtual-chips` rule: a machine change that
moves the pair is the owner's to bless, never a session's):

| boot | today (`cb106e5`) |
|---|---|
| EmuTOS, `boot --frames 1400` | `2eb7e7e2…` / `5c84df90…`, desktop 789, pops 37 641.0 — the gate's `EXPECT_*` (`scripts/cpu-shape-check.sh:345-347`) |
| TOS 1.62, `boot --tos /opt/data/cache/tos162/tos162uk.rom --frames 900` | `f5619352…` / `85934b94…`, desktop 759, `disk_drive_motor=off` |

A3 alone (a snapshot's meaning) **cannot** move the pair — nothing the guest reads changes; if the pair moves
with A3 in the change, A1 or A2 moved it. That is the sentence to keep the baseline honest. The other rows that
move are `check-fdc`'s motor rows and `check-drive-sound`'s; quote them before and after.

**G8 on this host, today**: `scripts/validate.sh` reads 7.63 ms on this box against the 7.00 bar, *with the
parent at 7.90–7.99 in six interleaved Release boots at an identical 37 641.0 pops* — the host's ambient load,
not a change (see `the-st-304-311-after-page-doors.md` §3b). A/B before believing any G8 FAIL, and never measure
beside your own Debug boots.

## 6. The bar

- `check-fdc` 61 → 61 + A4's rows, all green; the new rows red before the fix, quoted.
- `check-drive` 90, `check-drive-sound` 10 (+ A5's rows), `check-disk-mediach` 8, `check-cadence` 35: green.
- `probe-disk`'s two cadences read as §4 A1/A2 say (EmuTOS `motor 0` by `f1100`; TOS 1.62 `motor 1` at `f300` and
  `motor 0` by `f900`).
- Both pairs posted (moved), the owner's bless asked in the record; `scripts/validate.sh` green apart from G8,
  quoted with its interleaved series.
- The page: the bar's lamp dark with both drives deselected, the spindle's loop with two edges, driven through
  the page's own path — not a screenshot.

## 7. Traps

1. **`disk_drive_motor` is drive 0's** (`BootCommand.cs:1394`), not the selected drive's; `probe-disk`'s `drv`
   block is drive 0's too, and its `sel` is `SelectedDrive`. A row that names a drive must say which.
2. **The pin and the spindle are two facts.** `Fdc.Status` bit 7 is `MO`; the drive's rotor is `MO ∧ SEL`. Every
   "the motor is on" sentence in this tree currently means the first and is read as the second.
3. **`RevolutionTicks` is 0 with no media** (`DiskDrive.cs:333`) — it is not the chip's clock. `Floppy.RevolutionTicks`
   (6 400 000) is. Sleep on the chip's constant when the media's is zero, never on a made-up 200 ms literal.
4. **`--image` is the EmuTOS door; a TOS dump needs `--tos`** (accept-list `roms/tos-hashes.json`; `--tos` also
   wants `--tos-anchors`, which `BootCommand` defaults). `--image` refuses the same bytes by name.
5. **`probe-disk` mounts by handle** (`SpoolStore.Find`), never by path; an omitted handle takes the first readable
   entry. A mount frame past `FRAMES` mounts nothing — which is how both cadences above watch empty drives.
6. **A force interrupt is the guest's routine, not an edge case**: EmuTOS's `flopcmd` writes `FDC_IRUPT` on every
   timeout (`bios/floppy.c:1553`), and a TOS 1.62 boot's 60 probes are 60 of them.
7. **The first frame is silent** (`DriveSoundDetector`: `seen` is false, so the first `Observe` answers nothing) —
   a disk in at power-on makes no `insert`, and a boot's first motor rise is a `motor-on`.
8. **`boot` exits 2 when no desktop is reached** — 2 is "no desktop", not "refused". The TOS 1.62 run reaches it
   at frame 759 of 900.
9. **Do not quote the deleted brief's numbers**: its `check-drive` was "20 rows" over a tree that prints 90, its
   `motorOn` citation was `Projections.cs:294` (now `:309`, with `:293` the machine-off branch #310 added), and its
   plan was `DropMotor` alone — half the mechanism.

## 8. Reading list

- **#305**, **#306** and their comments of 2026-12-13 (the `probe-disk` reading and the boot report are both on
  #305), **#303**'s closure comment (the read path this ticket must not re-open), **#315** (its own file).
- `src/TheST.Machine/Chips/Floppy.cs` — `SpinUp` (1500), `MotorOn` (1528), `DropMotor` (1545), `Complete` (1594),
  `ForceInterrupt` (1454), `SpinUpRevolutions` 6 / `MotorOffRevolutions` 9 / `RevolutionTicks` 6 400 000 (80–99).
- `src/TheST.Machine/Chips/DiskDrive.cs` — `MotorOn` (179), `MotorOnTick` (231), `Motor` (246), `Select` (260),
  `RevolutionTicks` (333), `SpinToSpeedTicks` / `ReadyTicks`.
- `src/TheST.Emulator/Seam/Projections.cs:293,309` (`motorOn`), `Host/MachineHost.cs:429` (`MotionOf`),
  `Host/DriveMotion.cs`, `Audio/DriveSoundDetector.cs` (`Observe`'s three transitions).
- `tools/validation-harness/CheckFdc.cs` (`MotorRule` 372, `NoDiskDoesNotComplete` 509), `CheckDrive.cs` (the
  spindle), `DriveSoundChecks.cs` (ten rows), `ProbeDisk.cs` (the cadence and its columns).
- **EmuTOS 1.4's own driver**: `roms/emutos-1.4/emutos-src-1.4.tar.gz` → `bios/floppy.c` — the deselect policy
  (229–243), the drive probe that leaves the motor on (325–345), `flopcmd`'s timeout and `FDC_IRUPT` (1532–1562),
  `flopvbl` and `deselect_time` (1259+). It is the oracle for the pin's policy, and it is why the guard is right
  and the state above it is not.
- `design/disk-path.md` §5 (the motor and the *NoDisk* ruling), `design/disk-drive-model.md` §2.1/§3.
