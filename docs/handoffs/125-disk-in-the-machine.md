# Handoff — #125: the disk is in the machine; the boot with a mounted image is still owed

> **Addendum, later the same day — read this before anything below.** The tree moved 131 commits and
> three of this file's statements are now history:
>
> - **The MFP half is built.** `#140` (`c64c40a scu(#140): GPIP5 and the read-multiplexer`, and the
>   ACSI face) wired `I05` on the datasheet's terms and `Chips/TimersAndEvents.cs` now consumes
>   `Wires.FloppyDone` itself; `check-disk` grew to **34 assertions** and the one that said "not wired
>   yet" is gone. The measurement below still explains why #125 could not land it alone.
> - **The disk boot works.** `boot --frames 900 --floppy blank-9spt.st`: **512 bursts** (16 sectors)
>   through the SCU, FDC idle, 0 dropouts, desktop at **787** — faster than the empty-drive path,
>   because a valid-but-unbootable disk completes the probe instead of being timed out. The 11 ms
>   abort below was #140's two halves, not a TOS quirk.
> - **The pair is blessed with the drive detection in it.** Today's `origin/main` boots to the desktop
>   at **1123** with `_drvbits=$03`, digest `4b4900b8…`, stream `721b7cae…` — the campaign's own fold.
>   The "awaiting a re-bless" sentence below is satisfied de facto.
>
> What this file still owns: the two model choices (one FIFO, the computed burst), the FDC fixes, and
> the two handoff premises that were wrong. The *slices* it lists are now `#127`'s (`$9x`
> multi-sector reads are on the path to a bootable TOS disk; the write direction is its write-back).

Written 2026-11-29, at the end of the #95 §3 / #125 session. Supersedes
`/opt/data/handoffs/the-st-95-125-disk-wiring.md`, whose plan this session executed and whose two
premises the measurements corrected (below, "What the handoff had wrong").

## Where things are

```bash
cd /opt/data/the-st-wt/dma          # branch 95-125-disk-wiring, pushed to origin/main
set -a; . /opt/data/.env; set +a; export GH_TOKEN="$GITHUB_TOKEN"; export PATH=/opt/data/bin:$PATH
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
```

`gh issue view` is still broken on this repo — `gh api repos/laurentprudhon/the-st/issues/N`.

## What landed

| slice | verdict |
|---|---|
| **0 — #95 §3, docs only** | `design/disk-path.md` §4's correction of 2026-11-29 (the direction reaches U400 by one register decoded twice, with the study's falsifier), `design/system-control-unit.md` §14 (the counter is U400's; `$FF8609` high / `$FF860B` mid / `$FF860D` low, written low → high, 22 bits) and §1's "bus master" sentence, `research/bus-arbitration.md`'s two body restatements. **No code.** |
| **1+2 — the chip and the burst** | `Chips/Disk.cs`: U300's two registers and their `A1` aliases, the window's CA2:CA1 select, the 16-byte FIFO, `RDY` per burst, the sector count and terminal count, two `DiskDrive`s behind one `Floppy` (`DriveBank`), PSG port A (`Sound.PortA`), `FDINT` as a level record. `SystemControlUnit`: the counter, the direction latch, `PerformDiskBurst`. `Machine`: the stub is gone, `Disk` is a chip, `Engine.Add` + `Start`. |
| **3 — the boot** | `boot --floppy PATH` mounts a `.stx`/`.st` through `DiskImageLoader`, `make-disk PATH` writes a fresh 9-sector `.st` from `DiskLayout.Payload`, and `run.report`/`run.state` carry the floppy, the burst/command/interrupt counts and the drives. |

`check-disk` (new, registered in `Program.cs`, its `usage:` block and `scripts/validate.sh`) — **28
assertions, green**. It drives a **68000 program** through the real bus, so the SCU's decode is under
test, not the last decoder in the chain.

## The three numbers a next session needs before it changes anything

1. **The boot pair moved, and #125 is why it had to.** Desktop **603** (was 602), `_drvbits` **$03**
   (was $00), `digest_sha256=01dd3918d024a164317d9f932da68f2d198f6dfe450072f76f2e4ad74ef42c87`,
   `stream_sha256=f4b8d6ff174ebd03479bbf4d808ce3da1b468a058e54283df4df685650f00459`. The previous
   pair on `origin/main` is `b78fe7c2…`/`4378575c…` (measured again on the parent commit this session).
   The cause is #125's own acceptance: a real controller answers the probe — the drive is there, the
   motor spins, `TRACK0` is true — so TOS registers **two drives**, and its boot-sector read against
   an *empty* drive is what fails (the 2026-11-28 ruling: `NoDisk` has no index, so the FDC's search
   cannot count and TOS's own timeout ends the poll). The stub answered silence and TOS registered
   none. **The pair awaits the owner's re-bless**; both hashes are on the ticket.
2. **`FDINT` cannot be wired into the MFP alone.** Wired to `GPIP` bit 5 — the level only, then again
   with source 7's pending bit — TOS takes the interrupt and never recovers: no desktop at 1 200 or
   1 600 frames. Disconnected, the same tree reaches the desktop at 603. The pin is now a record
   (`Wires.FloppyDone`) and the `I05`/source-7 path is #130's row 3; `check-disk` asserts the level and
   that the MFP does not take it, so the gap is visible. The ack/vector path is the next experiment.
3. **The boot with a disk mounted still does not transfer.** `boot --floppy blank-9spt.st --frames
   900`: `_drvbits=$03`, **49 FDC commands, 18 interrupts, 0 bursts**, FDC busy at the end, drive
   deselected, `mode=$0080`. The command log (in `run.report`) starts
   `40:40 41:60 41:80 52:d2 56:df …` — TOS steps in, verifies, issues a **Read Sector (`$80`) at
   41 ms**, and force-interrupts it (`$D2`) at 52 ms, eleven milliseconds later, i.e. long before the
   first byte can arrive (the command spins up six revolutions first, 1.2 s). Then it repeats the
   whole probe at 228 ms. **That 11 ms abort is the thing to understand**: either TOS's probe polls
   something our model answers wrongly (the DMA status bit 2, the FDC's busy bit, `GPIP` bit 5), or
   its timeout is an iteration count that our machine outruns. The instruments exist: the command log
   in `run.report`, `--probe-every`, and `--trace` (a 224 MB trace for 300 frames at `runs/slice3-t`).

## What the handoff had wrong (all three measured)

- **`$FF8608`/`$FF860A` are not "the FDC's sector and data registers".** They are `A1` = 0 / `A1` = 1,
  i.e. **register 0 and register 1** — the same aliases as `$FF8600`/`$FF8602` and `$FF860C`/`$FF860E`
  (`research/dma-controller-implementation.md` §3.5). Hatari maps them as void on the STE
  (`ioMemTabSTE.c`), which is the oracle's choice, not the decode. `check-disk` asserts the alias rows.
- **PSG port A's bits are `IOA0` side, `IOA1` drive 0, `IOA2` drive 1** — all active low
  (`research/standard-parts-implementation.md` §6.1, Atari's diagnostic: "pin 20 should go low when
  drive A is selected"). The handoff said "select, side, motor": there is no motor bit on the port —
  `MO` is the FDC's.
- **`boot --image` is the ROM.** The drive's media needed its own flag: `--floppy`.

## The code's own model choices (written down, not hidden)

- **One FIFO, not two**: invisible until something measures the 4 µs grant; the part's second buffer
  exists only so the drain and the fill overlap (`research/dma-controller-implementation.md` §5.5).
- **The CRC bytes are not pushed**, so a sector is exactly 32 blocks (Hatari's read loop agrees).
- **A burst's eight word cycles are a computation** (`SystemControlUnit.PerformDiskBurst`), not eight
  wakes: no other chip can observe a byte in flight (the CPU is off the bus), and the six class-1
  grant records per burst are not emitted — the counter `DiskBursts` is the accounting. If a later
  ticket needs the grants, this is where they go.
- **No `BERR` on a DMA access outside RAM** — `TranslateRam` returning −1 skips the word silently.

## Fixed on the way, and why it mattered

- **The FDC's Restore completed one rate period early** (`Complete(end)` with `end` in the past while
  the coroutine was already at the next pulse). Harmless while nothing observed it; the moment INTRQ
  became a wire it was engine assertion 1. Now the command ends at the pulse instant that observes
  `TR00`, and `check-fdc`'s motor rule counts from `first = start + rate` — its old arithmetic passed
  for the wrong reason.
- **INTRQ is reset by a new command as well as by a status read** (the datasheet's sentence; #121 had
  only the second half).

## The slices the next session should take, in this order

1. **The boot with a mounted image.** Understand the 11 ms abort above; then `_drvbits` non-zero, the
   boot sector through the DMA, a sector read from the desktop. This is the half of #125's "Done when"
   the ticket still owes.
2. **Multi-sector reads (`$9x`).** The FDC serves them as `$8x` and counts `MultipleSectorReads`
   (`Chips/Floppy.cs`, the `m` bit comment). TOS reads the FAT and the root directory with them, so
   they are on the path to any real boot. The loop needs the DMA's count, i.e. a seam from the FDC to
   the controller (`IFdcSignals` is the obvious place), and `check-disk` should assert 9 sectors in one
   command.
3. **The write direction** (the handoff's slice 4): `Disk.Flush` counts `UnbuiltWrites` and raises `RDY`
   without performing anything — the pull side of the FIFO, the 32-byte prefill, `A0`/`B0` through the
   DMA.
4. **#130's row 3, the `I05` acknowledge path**, with the measurement above as its falsifier: the boot
   must stay green with the interrupt connected.

## Done said

- `check-disk` 28, `check-fdc` 60, `check-drive` 89, `check-write` 70, `check-cadence` 32, `check-view`
  66, `check-loader` 91, `check-window` 13, `cpu-surface` 0 divergence, `layers` 11 — the counts the
  handoff predicted, unchanged except the one this slice's fix corrected.
- The stub is gone (`Chips/Stubs.cs` has no `Disk`), `NoDisk` still times out, the boot reaches the
  desktop with `_drvbits=$03`.
- The pair is quoted with both hashes and awaits the re-bless.
