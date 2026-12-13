# #303 — an inserted disk hangs the guest: `cpu stopped` at the desktop

> **EXECUTED — #303 is CLOSED (2026-12-13).** The fix landed in `c3ea908` (`Floppy.TransferIndex` is the
> exact inverse of `ByteInstant`, plus the two rows and the `probe-disk` instrument); the record is the
> closure comment on #303, and the brief's prose is the commit after it. The gate ran on the pushed tree as
> stamp `20261213T164547Z` (and once more before the rebase onto `7624bdf`, stamp `20261213T162014Z`):
> **every row green except G8**, which read 7.15 ms of the 7.00 budget (6.48 on the desktop) — and
> `origin/main` (`0cc7ba1`) read 7.45 / 7.07 / 7.57 ms in three interleaved Release pairs against this
> tree's 7.05 / 7.28 / 7.27 in the same session at 37 641.0 pops a frame on both, so the row is the box's
> ambient load, not this change. Three claims in this brief were corrected by the measurement (the closure
> comment's *three claims* block): `status.cpu == stopped` is the **idle desktop** (the disk-less boot reads it too), and
> the "instrument that does not exist" partly did (`boot --floppy`, `--insert-at`, `--click`,
> `--probe-every`). The successor's brief is [`the-st-305-lamp-motor.md`](the-st-305-lamp-motor.md).

**Session** 2026-12-13, reference host the laptop (12th Gen Intel i7-12700H × 20). **Every number below
was taken on `abc16fa`** (`origin/main`, 2026-12-13) — this brief lands in the commit after it, so
`git log --oneline -1` after the fetch is the authority, not this line.

**In it:** #303 (the defect). **Named but not closed here:** #305 (the lamp lit and the motor never
stopping) and #306 (no drive sounds on TOS 1.62's boot) are probably this ticket's symptoms — §5 says how
to prove or kill that, and neither is closed by this file.

## 1. The next ticket

**#303.** The small alternative: **#304** (the disk selector's label — one projection field and one page
line, two files, no boot), which is `A1` of [`the-st-304-310-page-doors.md`](the-st-304-310-page-doors.md).
The owner picks; a session that takes #304 instead of this one is not wrong, it is faster.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main
git worktree add -b 303-disk-hang /opt/data/the-st-wt/303-disk-hang origin/main
cd /opt/data/the-st-wt/303-disk-hang
ls -d /opt/data/the-st/tests/680x0/mame /opt/data/the-st/tests/680x0/full   # the two git-ignored corpora
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                                            # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/                                          # EmuTOS + its .sym
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-303
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll
dotnet $H check-disk            # `disk PASS`
dotnet $H check-fdc             # `fdc PASS`
dotnet $H check-disk-mediach    # 5 ok — “…the mount clears it, the drive list unmoved and the machine still running”
dotnet $H check-drive-sound     # `drive-sound PASS — a disk in and out, the spindle's two edges, a click a step and a rattle a seek`
dotnet $H boot --frames 1400    # frames_to_desktop=789, digest 2eb7e7e2…, pops_per_frame 37641.0 — the pair this ticket must not move
```

The five readers are this ticket's baseline: the drive's electrical half is green today, so a red one
after the fix means the fix reached below the fault.

## 2. The measurement, not the description

Owner's report, three sentences that are one defect:

> with emutos, the disk inserted in drive A is not found when i click on the drive A in the desktop, the
> alert dialog is now shown properly, but when i click on its cancel button, the screen is completely
> broken […] and the computer seems stuck
> powering the machine on with rick dangerous in the disk drive has no effect
> i get similar problems with tos 1.62

Measured in a real browser against the shell on 8080 (`--store /opt/data/the-st/store`, EmuTOS 1.4 UK):

| step | reading |
|---|---|
| the same machine, **nothing** mounted | `frame 15548 · 143212360 instructions · cpu running` |
| power off, insert `76599b6b7eb11d88.stx` (`Rick Dangerous - Firebird (UK) (France).stx`) into A, power on | desktop drawn — census `#FFFFFF` 298 128 · `#00FF00` 110 808 · `#000000` 8 064, exactly EmuTOS's face — then **`frame 1303 · 7689151 instructions · cpu stopped`** |
| the bar's lamps at that moment | power **on**, drive A **off**, drive B **on** — only A holds a disk |

**Ruled out, with the row that proves it:**

- *the loader and the mount*: `check-disk-mediach` mounts and ejects a real entry and ends **“the machine
  still running”** (5 ok today);
- *the boot's own `A:` probes*: the desktop is drawn **with** the disk mounted, so EmuTOS's three probes
  at frames ~275–750 completed — the stop arrives ~510 frames **after** the desktop;
- *the drive's electrical path*: `check-fdc` and `check-disk` PASS on this tree.

**The instrument's window**: the state to capture is `status.cpu == stopped` at frame ~1303; `--frames
1400` holds it, `--frames 1000` does not.

## 3. Suspects, in the order to test them

Cheapest first: one peek beats one trace, and a machine-state read beats a guest-state read.

**S1 — the reader asks for a sector and the medium answers nothing.** Confirm: a plain `.st` written by
`scripts/make-tone-disk.py`, mounted the same way, does **not** stop the guest. Kill: both formats stop.
This is the only suspect that separates the loader's `.stx` decode from the FDC.

**S2 — the completion interrupt never reaches the MFP.** In `STOP`, `SR`'s mask says what the guest is
waiting for: `STOP #$2700` is *interrupts masked* (the driver gave up and nothing will wake it — a
different bug), while `$2000`/`$2100` is *waiting for level 5/6* (the completion or the media-change).
Then read MFP `IPRA`/`IPRB` and `GPIP` beside the FDC's own `INTRQ` wire: a request latched at the WD1772
with no `IPR` bit set is the crossing, and `check-fdc`'s Type I/read benches are where the same edge is
already graded without a guest.

**S3 — the spindle never stops, so the guest's own timeout never expires** (this is #305). Confirm:
`DiskDrive.MotorOn`/`MotorOnTick` (`Chips/DiskDrive.cs:231`, `:256`) still set at the stop, and the
DriveSoundDetector's own transitions silent for thousands of frames. Kill: the motor line drops and the
guest stops anyway.

The order: S2's two reads first (they cost one instrument and name the wire), then S1 (one `.st` and one
boot), then S3 (read the field the lamp is drawn from).

## 4. The instruments — and the one that does not exist yet

**It is this ticket's first deliverable.** `boot` has no `--drive` option (`grep -n '"--drive'
tools/validation-harness/BootCommand.cs` answers nothing) and `check-disk-mediach` mounts without a guest
that reads. What is missing is small and worth landing first:

> a harness probe that walks `SpoolStore` → `SpoolStore.Find(handle)` → `SpoolStore.Open(entry)` →
> `MachineHost.PowerOn(rom, FrameMonitor.Colour)` → `MachineHost.Insert(0, image)` → `RunTicks` past the
> desktop → prints `host.Activity` every 100 frames.

`host.Activity` is the part's own answer (#254, the same field the bar's `cpu` cell shows), so the probe
measures the symptom the owner sees rather than a proxy. The guest's own bytes: `roms/emutos-1.4/etos256uk.sym`
gives the floppy driver's and the AES's symbols for `--watch`/`--peek`; TOS 1.62 has **no** `.sym`
(ADR 0010 §4.3) and is not this ticket's instrument.

## 5. The row that would have caught it, and today's reading

Today: **no row mounts a disk and then boots a guest that reads it** — the count is zero, and that is half
the reason the ticket exists. The row goes in `tools/validation-harness/CheckDisk.cs` (the file that owns
`Chips/Disk`; `check-disk-mediach` is its nearest neighbour and grades the socket, not a read), and it
asserts the sentence `check-disk-mediach` already prints for a bare mount — *"the machine still running"* —
one desktop later, with a guest that has asked for sector 0.

**Keep #305 and #306 out of it until measured.** If S3 confirms, the lamp's row belongs to #305 and the
sound's to #306; folding them in here makes one ticket's failure read as three.

## 6. What the fix costs, in pair terms

The blessed pair (`2eb7e7e2… / 5c84df90…`, desktop 789, 37 641.0 pops) is a **disk-less** boot, so a fix
confined to the mounted path should leave `run.digest`/`run.stream` **byte-identical** — and if it does
not, the change reached the boot path and the owner must bless it. `check-fdc`'s and `check-disk`'s
goldens are the ones that move if the fix alters a timing those benches grade: quote them before and after.

## 7. Traps

1. **`Machine.PeekByte` reads RAM only** (`Machine.cs:191`, `Ram.MachineBytes[address & 0xFFFFF]`): at
   `$E00000` it answers the boot's own shadow and zeroes from `$E04000`. Read `Machine.Rom.Bytes` for a
   ROM, and `PeekByte` only for RAM. (This cost #295 two rewrites.)
2. **`boot` exits 2 when no desktop is reached** — 2 is "no desktop", not "refused"; grading the exit
   code alone makes a good image look broken.
3. **The store is content-addressed.** A file dropped into `store/` is not an entry until `spool.json`
   and the scan agree; go through `SpoolStore.Commit`/`Find`, never a path. `disk-insert` refusing while
   the machine is off is **#310**, not this ticket.
4. **`status.cpu` is the part's answer, not the picture's.** A frozen picture with `cpu running` is a
   different bug (#254 exists for exactly that confusion).
5. **Do not measure G8 in the same run.** The frame budget is a host reading; a boot measuring it beside
   three Debug runs reads 7.7 ms on a fine tree.
6. **A Pasti `.stx` is a preservation format**: its sectors carry timing, and the trace/geometry the
   loader builds is not the raw 9×512 the benches use. If S1 confirms, read the loader's own tests
   (`check-loader`) before touching the FDC.

## 8. Reading list

- **#303** (this ticket's measurement — the browser table is the body's, not this file's), **#305**, **#306**.
- `design/disk-path.md` (the drive, the controller, the media), `design/validation.md` §3's drive rows.
- `src/TheST.Machine/Chips/Disk.cs`, `Chips/DiskDrive.cs`, `Chips/Floppy.cs` — the ports, the motor line,
  the timing.
- `src/TheST.Emulator/Media/SpoolStore.cs`, `DiskImageLoader` (the `.stx` path), `Host/MachineHost.cs:199`
  (`Insert`) and `:221` (`Eject`).
- `tools/validation-harness/CheckDisk.cs`, `CheckFdc.cs`, `CheckDiskMediach.cs`, `CheckLoader.cs`.
- EmuTOS's own source (`roms/emutos-1.4/emutos-src-1.4.tar.gz`) — the floppy path's motor-on and
  media-change state machine is the oracle when the guest's behaviour is the symptom.
