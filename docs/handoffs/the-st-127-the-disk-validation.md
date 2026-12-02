> **EXECUTED — #127 is CLOSED**
>
> Landed on `main` by `bee42f8` (the `$9x`/`$B0` loops), `a7ec541` (the write direction through the
> DMA), `4c7cd88` (IOA0 is active low; the TOS-formatted fixture) and `b1831a5` (the fidelity tables).
> Record: the ticket's resolution comment of 2026-12-02. Gate: `scripts/validate.sh` PASS at
> `runs/20261202T230537Z`, G8 10.94 ms of 20.00 at n 799; `check-disk` 34 → **51**.
> The boot pair on that tip is `c637ed7a…` / `bfff33b1…` — #147's, awaiting the owner's blessing;
> #127 moved none of it (the parent `7cb2431` reads the same), and on #127's own base it was
> `4b4900b8…` / `721b7cae…`.
> Follow-on: **#153** — the boot never reaches `bootcheck` (a TOS-formatted disk is read and never
> executed); its brief is `/opt/data/handoffs/the-st-153-the-bootcheck.md`, and it is the disk map's
> last build stage.

# the-st — next: `#127`, the disk validation with real images

**Repo**: `/opt/data/the-st`, tip `b5a7632` (`origin/main`, clean; 131 commits on from `#125`'s own slices).
**Next ticket**: **`#127`** — *The disk validation: a boot disk, reads, writes and the digital classes*.
Open, nothing blocks it: `#125` closed on 2026-11-29 (the record is
`docs/handoffs/125-disk-in-the-machine.md` and the ticket's two comments) and `#124` (the write path at
the FDC and the drive) closed before it.
**This handoff covers the whole ticket**, sliced into four steps in the order that keeps each one
gate-able; the first step is the one that unblocks the rest.

## 1. The ticket's own words, so they are not paraphrased away

> Prove the path with real images: a TOS boot, a sector read and write, and the digital
> copy-protection classes the model can represent.
>
> - A bootable TOS disk image; a sector read and write-back; the write-protect refusal; the `NoDisk`
>   and `DiskWithoutImage` cases.
> - The digital classes: 10/11 sectors, a long track, the extra tracks, duplicate IDs, a bad CRC, a
>   long sector, an overlap.
> - The gate and a short report; the limits list updated with what the model does and does not prove.
> - **Hatari is a comparison point, not an authority**: a divergence is resolved from the primary
>   sources and recorded as a finding, never silenced by copying Hatari.
>
> **Out of scope**: the flux-only classes, the real copy-protected images (the validation ladder's D3).
>
> **Done when**: the boot disk reaches the desktop; the sector read and write round-trip; the protected
> disk refuses; each digital class is read and its result recorded; `validate.sh` green; the report
> names the cases and the flux deferral.

Note what "a boot disk" means here and does not: **a blank disk already reaches the desktop** (§2), and a
game image boots a game, not the desktop. The ticket wants a **TOS-formatted** disk whose boot sector
TOS accepts and mounts — which is also the only image that exercises `$9x` (§3, step 1).

## 2. What the tree already proves — do not re-derive it

`validate.sh` is green on this tip, and these are the counts it prints, so a later session can tell a
regression from a different tree:

| row | command | assertions |
|---|---|---|
| FDC | `check-fdc` | **60** — registers, Type I, the read path, INTRQ, LOST, the rates, the motor rule |
| drive + media | `check-drive` | **89** — spindle, carriage, write, snapshot |
| write at the FDC | `check-write` | **70** — Write Sector, Write Track, the gate, the splice, the refusals |
| byte cadence | `check-cadence` | **32** — a 6 283-byte track's instants |
| disk in the machine | `check-disk` | **34** — the decode, the aliases, the status word, the counter, the selects, the interrupt (GPIP5 + source 7), the ACSI face, the burst, NoDisk |
| the drive view | `check-view` | **66** |
| the images | `check-loader` | **91** |
| the ring | `check-window` | **13** |

The two boots, measured on this tip:

```
boot --frames 1400                       (no media)
  frames_to_desktop=1123  drvbits=03  g5=green g6=green
  digest 4b4900b8ad8aa24639838b310bf4f08562670a47717c52f589d16c158d387fb1
  stream 721b7caed3e6c65959153b2c18a73dae6a657872591b4371179bb52854ae1cab

boot --frames 900 --floppy blank-9spt.st  (a fresh 9-sector .st, `make-disk`)
  frames_to_desktop=787  drvbits=03  disk_bursts=512  disk_commands=30
  disk_interrupts=28  disk_dropouts=0  disk_fdc_running=idle
```

512 bursts = 16 sectors = 8 192 bytes through the SCU: the boot sector (TOS rejects it and goes on) plus
whatever TOS reads on the way. So **the transfer works** and the empty-drive path is *slower* than the
mounted one, because `NoDisk` has no index and TOS's own timeout ends the poll (the 2026-11-28 ruling,
`design/disk-drive-model.md` §8.1).

The instruments that make the above measurable, all in `tools/validation-harness/`:

- `boot [--frames N] [--floppy PATH] [--image ROM] [--trace] [--inject] [--out DIR]` — `--image` is the
  **ROM**, `--floppy` the drive's media (it was #125's collision to fix). `run.state` carries
  `disk_bursts`, `disk_commands`, `disk_interrupts`, `disk_dropouts`, `disk_mode`, `disk_lastwindow`,
  `disk_fdc_*` (ignored/unsupported/multireads/search revs/lost/track/sector) and both drives'
  `Track`/`MotorOn`/`IndexAt`/`selected`; `run.report` carries the FDC command log with its instants.
- `make-disk PATH [--tracks N] [--sides N] [--sectors N]` — a fresh `.st` from `DiskLayout.Payload`, so a
  run can prove the transfer and still reach the desktop.
- `image-report PATH...` — geometry, provenance, the six flags, the root, the per-sector digests. This is
  the ticket's own instrument for the digital classes (§5).
- `BusDriver.cs` (a chip that answers a scripted bus), `ChipTraceChecks` (`check-scu-trace`,
  `check-mfp-trace`), `SoundChecks`, `RegisterChecks` — the newer benches' idioms; copy them rather than
  inventing a harness.

## 3. Step 1 — `$9x` and `$B0`: the multiple-sector loop, which is what a TOS disk needs

**The gap, in the code's own words** (`Chips/Floppy.cs`, on `MultipleSectorReads` and
`MultipleSectorWrites`): *"the model reads the one sector and stops. A multiple-sector read ends on the
DMA's sector count, which is #125's register, so the 'until the counter runs out' half cannot be answered
here; the opcode is served as `$8x` and counted."* A mounted volume's FAT and root reads are multi-sector
reads, so a formatted disk cannot boot without this — a blank one does, which is why nothing has failed
yet. **The witness is already in `run.state`**: `disk_fdc_multireads` (the FDC's `MultipleSectorReads`)
reads **0** on every run today, blank disk included; the day a formatted disk mounts it must be non-zero,
and that number is the step's acceptance rather than a belief about TOS.

The seam to build, and the reason it is small:

- **The count already lives in the right place.** `Disk._sectorCount` decrements once per 512 bytes and
  the block flush stops at zero (`Disk.Flush`). The FDC's loop only has to ask it.
- **The query belongs on `IFdcSignals`** (the interface `Disk` already implements for `Request`/`Interrupt`):
  one member, e.g. `int SectorCount { get; }`, documented as *the DMA's terminal count, the FDC's own
  input on this board* (Hatari's `FDC_DMA_GetSectorCount` is the same shape).
- **The loop is in `ReadSector`**: after the sector's CRC step, if the command's `m` bit is set and the
  count is still non-zero, advance the sector register (the part increments `SR` itself), re-run the
  search from the *end instant of the last sector's data*, and repeat. `WriteSector` mirrors it for
  `$B0`. Every wait inside the loop must go through `SettleAt`/`Superseded` exactly as the single-sector
  path does, or a `$D0` mid-transfer will not stop it.
- **DRQ is one level per sector, still.** `Disk.Serve` is already keyed on `transfer.Start` and the
  `_servedTransfer` guard; a 9-sector command is nine windows and must not be re-served. `check-disk`'s
  burst row is the place to add "nine sectors in one command = 288 bursts, the counter + 4 608".

The falsifier, as the campaign wants it: with the loop *not* built, a TOS-formatted image fails to mount
or reads garbage for its FAT; with it built, the same boot reaches the desktop and the sector count on
the DMA reads zero at the end. Do not accept "the desktop came up" as the proof — assert the sectors.

## 4. Step 2 — the write direction through the DMA

`Disk.Flush` currently raises `RDY` for a block in the write direction and only counts `UnbuiltWrites`.
The ticket's "sector read and write-back" needs the other half of the FIFO:

- **Pull, don't push**: the block's sixteen bytes come *from* memory through the SCU
  (`SystemControlUnit.PerformDiskBurst` writes; the read side needs its counterpart, same eight word
  cycles and the same counter), then go to the FDC one byte at a time at the transfer's own instants
  (`Floppy`'s write path takes bytes through the data register).
- **The prefill is the part's**: with a write direction the DMA loads the first two blocks before the
  gate opens (Hatari's `FDC_DMA_FIFO_Pull` comment states the two-buffer reason and that it prefills 16,
  and the ticket's own study calls the second buffer invisible until something measures the grant).
  `design/disk-drive-model.md` §7's "write-back: exact bytes" is the promise; the write-protect refusal
  is already exact at the drive (`check-write` asserts it), so the DMA half must *stop* and report, not
  pretend.
- **The round-trip assertion**: write a sector through the command, read it back, compare to the source
  bytes, and confirm the image store gained exactly one sector and the original file is untouched
  (`IMediaStore`, `.st` auto-convert).

## 5. Step 3 — a TOS-formatted boot disk

Nothing in the cache is DOS-formatted: the images are game disks (`Turrican`, `Dungeon Master`, `The
Pawn`, `Theme Park Mystery`, `Pang`, `Captain Blood` — all `.stx`, several copy-protected) and game
`.st`/`.msa`/`.dim` dumps, plus `blank-9spt.st` from `make-disk`. So the disk has to be **found or
written**, and whichever it is, its provenance goes in the record (that is #98's business; `image-report`
prints the flags to quote).

- A genuine TOS-formatted image is the stronger evidence: fetch one, record its URL and digest, and
  check `image-report`'s BPB row agrees. If none is reachable, write one *from the primary source's
  numbers* — a boot sector TOS accepts (the OEM field and the checksum TOS tests), a BPB
  (`DiskImageLoader.DecodeBpb`/`BpbAgrees` already parse and check it), and then the FAT/root/data
  sectors — **and say in the record that the image is the model's own**, because then "TOS mounts it" is
  the only claim it can carry.
- The acceptance for this step: `_drvbits` `$03`, the boot sector read through the DMA, the FAT and root
  reads served by `$9x` (step 1), the desktop at the ordinary frame, and `check-loader` still green on the
  image's own parse.

## 6. Step 4 — the digital classes, read

The classes are already *constructible*: `check-write`'s raw-write rows create `DuplicateIds`, `BadCrc`,
`DeletedDam`, `Overlap` and `LongSector` and assert the FDC's answer. What #127 adds is **an image that
carries them and a read that reports what the model found**, which is `image-report` plus a check that
reads each track through the FDC and records the result.

What the cache already offers, measured today with `image-report`:

| image | what it carries |
|---|---|
| `Turrican - Rainbow Arts.stx` | **long track** (6 422 bytes) and **extra tracks to 82/83**, 1 051 descriptor-placed fields, sync runs not byte-aligned |
| `Dungeon Master.stx` | **10 sectors a track**, 512-byte sectors, no descriptors |
| `backup-0009.msa` | 10 spt × 80 × 2, 6 250-byte tracks |
| `Jet Set Willy …st`, `jsw.dim` | 9 spt, one side, nominal |
| any `.stx` | `fuzzy: mask`, `fdc-status: from-image`, timing declared — quote the flags, do not assume |

Missing from the cache and to be built or found: **duplicate IDs, a bad CRC, an overlap, an 11-sector
track** as *images* (the model can write them — `check-write` proves the writer — so writing a fixture is
legitimate as long as the fixture's provenance says "written by the model's own writer to the datasheet's
layout").

The two states the ticket names beside the classes:

- **`NoDisk`** — no media: no rotation, no index, BUSY stays, TOS's timeout ends the poll. Asserted in
  `check-disk`'s last section.
- **`DiskWithoutImage`** — blank media: the motor spins, the index exists, every track is blank, the
  search returns record-not-found (`design/disk-drive-model.md` §8.1 keeps them distinct). Already
  asserted **at the media's own level** (`check-drive` §G: 6 250 bytes, an index, `media.Blank`, four
  revolutions → RNF, one interrupt; `check-view` reads the same state). What no row covers is the case
  **in the machine**: a `new DiskMedia()` with no track maps mounted on drive A, where the DMA must move
  nothing, the FDC must time out, and TOS must still reach the desktop — the middle state between
  `check-disk`'s `NoDisk` (no rotation) and today's `blank-9spt.st` (IDs present, transfer works). It is
  the cheapest new row of this ticket.

## 7. Traps this ticket inherits

- **No per-byte wakes.** The byte positions are arithmetic and the DMA reads them at their instants
  (`Disk.Serve`, `IFdcSignals.Request` is one level per sector's data field). A record a byte is the
  shape the design forbids; the whole 512-byte sector is one wake per sixteen bytes.
- **The burst's six class-1 records are not emitted** (`BR`/`BG`/`BGACK`, acquire and release —
  `research/dma-controller-implementation.md` §4.2). `DiskBursts` is the accounting. If #127's report
  quotes the catalogue's 192 records a sector, name this as a gap rather than the model being right.
- **One FIFO, not the part's two** — invisible until the write direction (§4) makes the prefill matter.
- **The pair and the gate**: `validate.sh`'s boot row is `--frames 1400`; a digest that moves is quoted
  with both hashes and the reason, and a *blessing* is the owner's. The current fold is
  `4b4900b8… / 721b7cae…` with `_drvbits $03`.
- **Hatari is a comparison point.** Where it disagrees, the primary sources decide and the divergence is
  a finding (`design/emulator-limitations.md` is where they go).
- **A stub-shaped answer is a bug, not a simplification**: `#125`/`#140` lost a session to a probe whose
  interrupt nothing could retire, and the disk still answers `$9x` as `$8x`. Where the model cannot do
  the thing, count it and name it (`MultipleSectorReads`, `UnbuiltWrites`, `Dropouts`).
- **Run the checks you are not touching** before a commit: they are seconds each and the counts above
  are the pass mark.

## 8. Order of work, and what each commit owes

1. `$9x`/`$B0` + the count seam + a `check-disk` row for nine sectors in one command. Gate: the counts
   above unchanged, `check-disk` grown.
2. The DMA write direction + the round-trip assertion + the write-protect stop. Gate as above; `check-write`
   untouched (it is the FDC's half).
3. A TOS-formatted boot disk (found or written, provenance recorded) + the mount and the `$9x` reads.
   Gate: the boot row green with `--floppy`, the digest quoted.
4. The digital classes read, `DiskWithoutImage` asserted, and the report + the limits list updated
   (`design/emulator-limitations.md`, `design/disk-drive-model.md` §7's table if a fidelity line
   changes).

Then the ticket's "Done when" is a table like #125's closing comment: each row a command and a number.

## 9. References

- `design/validation.md` §3 and §6 (the ladder and the report), `research/floppy-media-and-images.md` §6
  (the digital classes), `design/disk-drive-model.md` §7 (fidelity) and §8.1 (`NoDisk` vs
  `DiskWithoutImage`), `design/disk-path.md` §4–§5 (the DMA and the drives).
- `research/dma-controller-implementation.md` §4.2/§4.6 (the burst, the FIFO, the count) and §5.5 (the two
  buffers).
- `docs/handoffs/125-disk-in-the-machine.md` — the model choices behind the chip that is in the machine
  now, the FDC fixes, and the two handoff premises that were measured wrong.
- `hatari/src/fdc.c` — `FDC_DMA_FIFO_Push`/`_Pull` and `FDC_DMA_GetSectorCount` for the shapes; not for
  the rulings.
