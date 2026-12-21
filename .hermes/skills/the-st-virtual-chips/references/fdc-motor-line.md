# The FDC's motor line: the pin the chip drives, the spindle the drive turns

Depth note for any ticket that touches `Chips/Floppy.cs`'s motor rule, the drive's spindle, or the page's lamp
and drive sounds. Everything here is what two symptoms cost a session to tell apart.

## Two facts the tree conflates

- **`MO` is the controller's pin.** `Fdc.Status` bit 7 reports it, `CheckFdc.MotorRule` asserts it, and a guest
  polls it (EmuTOS's `flopvbl` keeps `motor_on = status & FDC_MOTORON` and uses it to choose a poll timeout).
  The pin is the controller's, gated per drive by `SEL`.
- **The rotor is the drive's.** A drive whose `SEL` is low cannot turn, and its LED is dark, however high `MO`
  sits. So "the motor is on" means the pin in one place and the spindle in another, and every projection that
  carries one boolean inherits the ambiguity: `drive-views[].motorOn`, `DriveMotion.MotorOn`, and therefore the
  bar's lamp and `DriveSoundDetector`'s two edges.

> **Ruled, and this is the rule the tree implements.** `MO` is U301 pin 20 and it leaves the controller for
> **both** connectors — `J303`'s 34-pin bus and the internal `J306` DIN (`design/board-inventory.md` §5's net
> list) — so the line is one and `DriveBank.Motor` fans out to both drives (handing it to `Current` alone is what
> let the two copies disagree, the `[lamp on, lamp, lamp on]` reading). What a *drive* does with that line
> depends on its own `DS`: **the spindle is `MO ∧ DS`** (`DiskDrive.MotorOn`), while `Fdc.Status`'s `MOTORON`
> stays the pin the guest polls. Do not gate the rotor on the medium instead: `MO ∧ media` looks physical and is
> a trap — it makes a disk-less drive silent for ever, and a real empty drive's mechanism does run while the
> guest probes it (that is the whole point of the two sounds below). The lamp follows the same level, so it is
> dark the moment the guest deselects, which is what EmuTOS's five-second deselect is for.

## Why an empty drive is the hard case

`DiskDrive.RevolutionTicks` is `_media is null ? 0 : DiskLayout.RevolutionTicks` — **zero exactly when the drive
is empty** — and it is the only clock `Floppy`'s motor rule uses. Four sites read it, and each fails
*differently* on an empty drive:

| site | with media | with no media |
|---|---|---|
| `SpinUp` (h = 0) | raises the pin, waits six revolutions | returns **before** raising: the pin never rises, and the wait silently becomes zero |
| `Complete(keepMotor)` | `h = 1` holds the pin; `h = 0` dates the drop | `h = 1` leaves `_motorOffTick = long.MaxValue` **for ever**; `DropMotor`'s guard returns with no date |
| `ForceInterrupt` | ends the command | ends the command and never touches the motor, so an interrupted command dates nothing |
| `DiskDrive.Select` | records `SEL` | records `SEL` — and `DriveBank.Select` is a no-op, so the bank owns the select and `DriveSnapshot.DriveSelect` reads false on both drives |

The two visible symptoms are the two halves of that table: a line that **never falls** (a lamp stuck on, a
spindle loop with one edge) and a line that **never rises** (a boot with no drive sounds at all). They look like
one boolean and are not.

## The oracle: the guest that reads the pin

EmuTOS's own driver documents the hardware's policy (`bios/floppy.c`, in the image's vendored source):

> "when there is a diskette in the currently-selected drive, the FDC will automatically turn off the motor after
> 10 revolutions if the device remains idle. this clears the FDC_MOTORON status bit, which is then detected in
> flopvbl() which deselects the drive. **however, this method does not work when no diskette is present, since
> there are no diskette revolutions to be detected.**" — so the guest keeps a `deselect_time` (1.5 s with the
> motor on, 3.0 s with it off) and deselects.

Two consequences worth keeping: **the guest cannot time a drop on an empty drive** (no revolutions, no index),
so its own answer is a five-second deselect — which only works if the layer above the pin reports the *spindle*;
and **the chip still dates its pin itself**, nine nominal revolutions on its own clock, because a line that
never falls leaves the page's sound loop open for ever. The two are not in conflict: the pin is the chip's to
date, the rotor is `MO ∧ DS`. `flopcmd` also writes `FDC_IRUPT` (a force interrupt) on every timeout, so a
boot's probes are force interrupts: a `ForceInterrupt` that dates nothing is a leak on a *mounted* drive too.

**The pin falling is itself the guest's deselect trigger**, so dating it is not a local change. `flopvbl` reads
the status, then:

> `if ((hz_200 > deselect_time) || ((status & FDC_MOTORON) == 0)) { deselect(); motor_on = 0; }`

Expect the consequences rather than diagnosing them as a regression: `SelectedDrive` then alternates `-1`
(deselected, chip idle) with the selected drive when the next probe lands, so a row that samples
`sel == 0 && !busy` at frame boundaries can lose its window — sample it on the guest's eighth-of-a-VBL grid, or
assert a state that is stable for whole frames. And `flopcmd` uses `motor_on` to choose its timeout (1.5 s
against 3.0 s), so a pin that rises and falls on an empty drive moves the guest's whole poll cadence, hence the
boot pair and the desktop frame. That movement is the faithfulness, not a defect: post both boots' pairs for the
owner's blessing and keep the old figures quoted beside them.

## How the tree separates the two levels

- **The spindle is `pin && DS`.** `DiskDrive.MotorOn => _motor && _select`, and the snapshot's `MotorOn` takes
  that property — never `_motor` directly. `_motor` stays the chip's pin latch, so `Status`'s bit 7 keeps
  answering the guest. `Disk.ApplyBoard` already hands each drive its own `DS`, so this needed no new wiring.
- **`SpinUp` raises the pin whatever is in the drive.** On `NoDisk` it sets `_motor`, `_motorOnTick` and
  `_drive.Motor(at, true)` and *then* returns `at`: the six-revolution wait's content is the index, so it has
  none, but the line is the chip's and the chip asserts it (EmuTOS's own note: "the attempt to detect it will
  leave the motor line on"). Returning before raising it is what made a disk-less boot silent.
- **A drop is dated on the chip's clock when the drive has none.** `DropMotor` uses the drive's
  `RevolutionTicks` when it is positive and `Floppy.RevolutionTicks` (6 400 000 — the chip's own 200 ms)
  otherwise; the guard that returned with no date left `_motorOffTick` at `long.MaxValue` for the rest of the run.
- **A force interrupt terminates the command and dates the drop from the interrupted command's `h` bit** — the
  chip keeps that bit (Type IV excluded: its low nibble is the interrupt condition) because the interrupt is
  how every timed-out probe ends. `h = 1` leaves the line alone.
- **`MO` is the cable's, so `DriveBank.Motor` fans out to both drives**, like `Side` and `Density` already do:
  two copies of one line cannot then disagree, and a stop that lands after the select moved cannot leave the
  other drive's copy up for ever.
- **The rows that pin it**: the status byte carries `MOTORON` on an empty drive while an unselected drive's
  `MotorOn` is false and a selected one's is true; a cold `h = 0` command raises the line at once and stays
  BUSY for want of an index; a force interrupt leaves it up for nine nominal revolutions and it falls; `h = 1`
  holds it. And on a boot: EmuTOS and TOS 1.62 both give drive A one `motor-on` and one `motor-off`, with
  nothing else (an empty drive has nothing to read).

## The instrument, and how to read it

`probe-disk` prints **drive 0's** snapshot every ten frames after its mount frame (every hundred before) plus
`sel` = `SelectedDrive`, so a cadence with the mount frame past the run watches two empty drives:

```
dotnet $H probe-disk <rom-or-dump> <store> <handle> 2000 900
```

Read the pair of cadences — same instrument, same instants, two operating systems: the difference between
`motor 1` on every line and `motor 0` on every line is the whole diagnosis, and one image alone cannot produce
it. `boot`'s `disk_drive_motor` is the same drive's line at the end of a settle window (drive 0, whatever
`disk_selected` says). `DriveSoundDetector` answers only `Present`/`MotorOn`/`Track` transitions and nothing on
the first frame it sees, so a line that never rises is total silence by construction — and `probe-disk` reads
bytes while `boot` validates, so a user-supplied dump boots through the probe even when the manifest refuses it.

## Pair cost

The pin is bus-visible (status bit 7), so any change to when it rises or falls moves a guest's poll timeouts,
hence its instruction count, hence `run.digest`/`run.stream` — post both boots' pairs and take the owner's bless.
A change that only redefines what the *snapshot* means (pin → spindle) cannot move the pair; if the pair moved
with such a change in the tree, something else moved it. Quote the pair before and after anyway: an identical
pair is the proof that the fix touched no guest-visible state, and it is the sentence the record wants — not a
disappointment to explain away.

## The oracle for "the part is silent here"

Before correcting a chip because a field looks unset, read the guest's own comment about that hardware: the
vendored source is `roms/emutos-*/emutos-src-*.tar.gz` → `bios/*.c`, and for the floppy it is the block headed
"Handling of drive deselection", which states in one sentence that the FDC cannot drop the motor without
revolutions to count and that the driver deselects after five seconds instead. A part whose silence the guest
documents *and routes around* is not a hole: the defect is in a readout built on that field (a lamp, a sound,
a view), and the fix belongs in the level the readout names.

And the falsifier of a two-level bug is a **check nobody named**: when one field feeds both a machine fact and
a projection, run every check that reads that field, not the one whose title matches. `check-disk-mediach` — a
media-change check — is what refused a `DropMotor` date that the motor's own rows had passed.
