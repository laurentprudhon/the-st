# The WD1772 dossier (floppy controller)

For the stages that build on the controller: the write path, the DMA burst, the flux. The design is
`design/disk-path.md` §2–§4; the study is `research/standard-parts-implementation.md` §4; the drive and the
media are `design/disk-drive-model.md` §2.

## The clock and the track

- `CLK` is the board's 8.010613 MHz oscillator → **250.3 kbit/s**, so a byte is 32 µs = **1 024 ticks** on the
  32 MHz grid, and a 300 RPM revolution is 200 ms = **6 400 000 ticks**, **6 250 bytes**.
- **The index is the date's exact inverse, and the flat form is not.** `ByteInstant` floors
  `offset × RevolutionTicks / TrackLength` *from the index*, so recovering the index as
  `(now − transferStart) × TrackLength / RevolutionTicks` puts a second rounding into the pair: the two
  cancel only where that division is exact — 6 250 bytes, 1 024 ticks a byte. On a preserved track of
  6 233 bytes a neighbouring index comes back for 363 of a sector's 514 boundaries, the DMA takes bytes
  twice and skips others, `LOST` latches, and the guest's `decode_error` reads it as `EDRVNR` — *drive not
  responding* — on a disk the machine had just mounted. Invert as the largest offset whose boundary is at or
  before the instant: `((now − basis + 1) × length − 1) ÷ revolution − transferOffset`, with
  `basis = transferStart − transferOffset × revolution / length` taken from the transfer's own first byte so
  a bench with a double and no spindle still grades the clock. Assert it at **every** boundary
  (`TakeDataByte(DataByteInstant(k))` must answer byte `k`) — a row that samples a sixth of the way into the
  window agrees under both forms and is blind to the one-off. **The drive's pair is the tolerated one:**
  `BytePosition`/`NextInstantOf` is read by callers that can look a tick in, because the boundary is nil for
  a 31.8 µs byte; the controller's pair is clocked *by* the DMA at the exact instant, so there an off-by-one
  is lost data.
- The FDC's clock sets the *bit* rate; the drive's spindle sets the *byte* rate. They agree only because the
  disk was written by the same class of machine — which is why a sector read is a cadence, not a duration,
  and since #128 the model computes it as one: a byte's instant is
  `index + offset × RevolutionTicks / TrackLength` (1 018.6 ticks on a 6 283-byte track, exactly 1 024 on
  the ST's). The **write path keeps the part's own 32 µs** — 531 bytes are 543 744 ticks whatever the track
  holds, and a Write Track lays 6 250 a revolution. `check-cadence` is the witness; the mixed rate on a long
  track is the deferral.
- Standard ST double-density track: **60-byte index gap + 9 × 614-byte sectors + 664-byte track gap**.\
  A 614-byte sector, offset from its start: `12×$00` (GAP2) · `A1 A1 A1` · `FE` · track · side · sector ·
  size ($02 for 512) · CRC(2) · `22×$4E` · `12×$00` · `A1 A1 A1` · `FB` (or `$F8` deleted) · 512 data ·
  CRC(2) · `40×$4E`.
- CRC is CCITT: poly `$1021`, init `$FFFF`, no final inversion, computed over the sync bytes **and** the mark
  (`A1 A1 A1 FE` + 4 ID bytes; `A1 A1 A1 FB` + the 512).

## Registers and the command map

| A1:A0 | register |
|---|---|
| 0 0 | command (write) / status (read) |
| 0 1 | track |
| 1 0 | sector |
| 1 1 | data — and the **destination track for SEEK** |

`CA1`/`CA2` are not the CPU's address lines: `$FF8606` bits 1–2 select the register and bit 3 selects
`FDCS`/`HDCS`, so the FDC is reached through the DMA's device port (`$FF8604`) and never on the CPU's bus.
`$FF8609/B/D` are the **DMA's** 24-bit counter, not the FDC's.

| opcode | command | | opcode | command |
|---|---|---|---|---|
| `$0x` | Restore | | `$80`/`$90` | Read Sector (single / multiple) |
| `$1x` | Seek (destination = **data** register) | | `$A0`/`$B0` | Write Sector (single / multiple) |
| `$2x`/`$3x` | Step (retains the last Seek/Step direction; `u` gates TR update) | | `$C0` | Read Address (six ID bytes) |
| `$4x`/`$5x` | Step In | | `$E0` | Read Track |
| `$6x`/`$7x` | Step Out | | `$F0` | Write Track |
| | | | `$Dx` | Force Interrupt (condition in bits 3–0) |

Type I bits: `u` (4) update Track Register (clear = physical head moves but TR stays), `h` (3)
motor-on/keep, `v` (2) verify, `r1 r0` (1–0) rate. Type II: `m` (4) multiple, `h` (3),
`e` (2) 15 ms settle, `p` (1) precompensation, `a0` (0) deleted mark.

## Status register

| bit | Type I | Type II/III |
|---|---|---|
| 0 | BUSY | BUSY |
| 1 | INDEX (`IP` level) | DRQ |
| 2 | TRACK 0 | LOST DATA |
| 3 | CRC ERROR | CRC ERROR |
| 4 | SEEK ERROR | RECORD NOT FOUND |
| 5 | record type / spin-up | record type (data mark) |
| 6 | WRITE PROTECT | WRITE PROTECT |
| 7 | MOTOR ON | MOTOR ON |

Live bits on a Type I read: `IP`, `TR00`, `WPRT` come from the drive at the instant of the read (Hatari
notes that the `WPRT` bit is updated after a Type I command contrary to the datasheet). Hold only the result
nibble; compute everything else.

## The numbers, in one place

- **16 µs (MFM) / 32 µs (FM)** before the same register may be read after being written; the answer is the
  register's **previous** contents.
- **4 revolutions** for the ID search, then Record Not Found. **43 bytes** (MFM) / 30 (FM) from the ID's
  last CRC byte to the data mark; a miss restarts the search. A miss inside the data-mark window is not the
  sector.
- **6 revolutions** before a cold command with `h` = 0; **9 idle revolutions** before `MO` falls.
- **24 µs** (MFM) after the last CRC byte is the command's end / `INTRQ`. `INTRQ` is cleared by a status
  read or a new command.
- Step rates `r1 r0` = **6 / 12 / 2 / 3 ms**; `DIRC` is valid 24 µs before the first pulse; the step pulse is
  4 µs (MFM) / 8 µs (FM); **15 ms** of settle with `v` (Type I) or `e` (Type II/III).
- `$D0` terminate without interrupt, `$D4` interrupt on the next index, `$D8` interrupt immediately — and a
  command loaded inside 16 µs **nullifies** the forced interrupt.

## Force Interrupt: the two branches

- **While a command runs**: `BUSY` is reset and *the rest of the status is unchanged* — the image stays the
  running command's, result bits and all.
- **While idle**: the result bits are updated or cleared and the register reflects a Type I command (the
  motor bit set, the spin-up bit cleared on a real STF).

That asymmetry is the cheapest test of the whole chip: latch a CRC error on a corrupted sector, interrupt a
second read while it runs (bit 3 must survive), then force-interrupt when idle (bit 3 must clear).

**Cancelling the command must unpublish its transfer, not only clear `BUSY`.** The disk's serving coroutine
drives off the controller's `Transfer` (schedule, start, bytes) and `DRQ`; a Force Interrupt or a superseding
command that ends the command coroutine while leaving `_transferBytes`/`_transferStart` set lets the server
keep draining the dead transfer into RAM after the guest believes the command ended — a Read Track's whole
revolution overwrote the loader's bytes past the abort. Clear the schedule and give `DRQ` back at the abort
instant (`CancelTransfer(at)` at the command dispatcher's head and in Force Interrupt) and add a `check-fdc`
row asserting `Transfer is null` and `DataRequest` false after a Force Interrupt; without the call it reads
`transfer = 6250`. A new command starts a new transfer, so the cancel belongs at the dispatcher's head, not
only in the `$D0` branch.

## Audit traps checked through the CPU

`tools/disk-fdc-audit/run_suite.py` is the standalone CPU-visible matrix for the disk subsystem
(98 probe cases in 95 report rows: bus/DMA/PSG, Type I–IV, and a DrCoolZic copy-protection matrix).
Run it before/after any disk/FDC change; `out/report.md` records primary-vs-oracle verdicts and the
STX capability table. The rules below are the laws the model must keep.

- **Unit trap — microseconds are not 32 MHz ticks.** One microsecond is 32 machine ticks. The
  datasheet's Type I step rates are **6 / 12 / 2 / 3 ms = 192 000 / 384 000 / 64 000 / 96 000 ticks**,
  and the 15 ms verify/E settle is **480 000 ticks** (`15L * 32_000`, one shared helper). A model or
  check that returns/writes 6 000/12 000/2 000/3 000 or 15 000 ticks while its comment says “ms” is
  32× too fast: fix the helper **and** every `check-fdc`/probe wait and constant that encoded the old
  value — those rows are the defect's twin, not the specification — and do the same for any timing
  law change before trusting a red or green check row.
- **Step and verify semantics.** `u` gates the Track Register update, a plain Step keeps the last
  Seek/Step direction (do not hard-code inward), and verify must scan ID fields until one has a
  matching track byte and valid CRC or the search bound expires — not just `FirstIdField`.
- **Marks ignore their LSB and length uses low bits.** WD1772 accepts `$F8–$FB` as DAM (deleted
  when the `$F8/$F9` class) and `$FC–$FF` as IDAM; sector length is `128 << (size & 3)` so `$FF` ≡
  `$03` = 1024 bytes. `DiskLayout.Describe`/`StxReader` may not rewrite a preserved track image:
  descriptions must recognise the mark classes and exact bytes, and "place field from descriptor"
  is only for an image whose sync run is not byte-aligned — never overwrite a `$F9/$FA/$FC/$FF`
  field with a standard `$FE/$FB` field. `StxReader.ReadImageTrack` must patch the full descriptor
  sector size (do not clamp to 512) and keep the image CRC coherent.
- **Read Address has two duties.** Deliver the six ID bytes even when the ID CRC is bad (status CRC
  Error set; only Read Sector refuses that record), and copy the ID's track byte into the Sector
  Register on every Read Address.
- **Force Interrupt `$D4` is interrupt-on-index** and must stay alive through its own wait; do not
  reject the index wait because the command set an abort flag. `$D8` is immediate; `$D0` terminates
  without interrupt. The condition nibble is bits 3–0, not the `h` bit.
- **Multiple-sector `m=1` is a documented model choice on this tree, not a ticket to “fix” to the
  oracle.** The WD1772 has no DMA-count input, but `design/disk-drive-model.md:438` and
  `CheckDisk.MultiSector` assert the count-gated loop (`_signals.SectorCount` ends it) as a known
  simplification. The audit suite keeps its two `multi_sector_*` rows `BUG` on purpose (with a note
  naming the model choice); only an explicit owner ruling and the design row's dated correction may
  retire it.
- **A status read must not cancel a pending write.** Every `Disk` register access calls
  `ApplyBoard`; update the drive's `_lastSideTick` only when the PSG port A side line actually
  changes. Polling status during Write Sector must not make `CanWriteAt(gateStart)` fail with WPRT.
- **Write Track must feed and format the track.** It needs `Request/DRQ` raised to U300 across one
  revolution with the transfer length equal to the part's 6 250 known bytes (not `DataBytes`=512), and
  it must translate the WD1772 track language: `$F5` emits A1 and **presets the CRC register to
  `$CDB4`** (the state three A1 marks leave CRC-16/CCITT in, equivalent to hashing A1×3 before the
  mark — resetting to `$FFFF` gives the wrong CRC), `$F6` emits C2 and adds it to the CRC, `$F7` emits
  the two current CRC bytes (both added to the CRC) and makes the **next** software byte literal
  (escaping, even if it is `$F5/$F6/$F7`), ordinary bytes are literal and added to the CRC. `$F5/$F6/$F7`
  are commands everywhere except after `$F7`, so a literal standard track whose payload or CRC happens
  to contain those codes cannot be fed verbatim as a raw stream — formatter tests must build the
  language stream (and must avoid those codes in payload fills). The stored track must contain the
  actual A1/C2/CRC bytes so `Search` and Read Track see them.
- **DMA pointer is word aligned** (`& 0x3FFFFE`: low bit 0 cleared, 22-bit DRAM window); **Read Track**
  (`$E0–$EF`) returns one full revolution of raw stored bytes from the next index, with DRQ/INTRQ and
  24 µs completion, never the Type I stub. Its length is the drive's `TrackLength` (6 250 / 6 283 /
  6 000), and because 6 250 is not a multiple of 16 the DMA burst path must carry the **partial tail
  block**: `Disk.Serve`/`Supply` loops `ceil(bytes/16)` blocks, `Flush`/`SupplyBlock` pass that block's
  byte count to the SCU's burst word count and only take/hand over that many bytes, and `CountBlock`
  counts the actual bytes — dropping the 10-byte tail or advancing the pointer a full 16 bytes is the bug.
  The word-aligned pointer means an odd track (6 283) advances to the next even byte, so compare the
  delivered RAM bytes up to `TrackLength`, not the pointer delta, for exactness.
- **Oracle differences to keep recorded, not copy:** 4-rev RNF (ours) vs 5-rev/1 s (oracles), 16 us
  re-access stale read (ours), image CRC/ID-CRC checks (ours) vs descriptor-trust in STX, `$F8`
  deleted mark from image bytes, duplicate-RNF retry (ours/Steem) vs Hatari's immediate RNF, and
  Steem ignoring the revision-2 per-block timing table.

## The Oracle: Hatari, `hatari/src/fdc.c`

| point | Hatari | the datasheet | verdict |
|---|---|---|---|
| status bits | `FDC_STR_BIT_*`, the map above | the same | agree |
| spin-up / motor-off | `FDC_DELAY_IP_SPIN_UP` 6, `FDC_DELAY_IP_MOTOR_OFF` 9 | 6 / 9 | agree |
| index gating | `FDC_IndexPulse_CheckUpdate` returns early unless `MOTOR ON` **and** the drive is enabled with a disk inserted | no rotation, no index, with no disk | agree — an empty drive has no index in either |
| index phase at motor start | **random**: `FDC_IndexPulse_Init` seeds it with `Hatari_rand() % FdcCyclesPerRev` | a fixed phase (`MOTOR ON` + 480 ms), jitter 0 for v1 | deterministic wins: a digest has no random source, and nothing observes an absolute phase (software times intervals) |
| drive-level READY | none — the drive is "up" once 6 index pulses have passed (1.2 s at 300 rpm) | 480 ms to speed, 505 ms `READY` | follow the datasheet; unobservable, because no ST pin carries READY and the chip's own 6-revolution wait survives |
| ID search window | `FDC_DELAY_IP_ADDRESS_ID` = **5** index pulses | **4 revolutions** | follow the datasheet; it moves only the RNF latency (800 ms vs 1 s), under TOS's 3 s probe |
| write-protect on a write | sets bit 6 at the command's **start** and completes with `FDC_CmdCompleteCommon(true)` | terminates the command, no bytes written | agree — a protected disk fails fast, with `INTRQ` |
| standard track length | `FDC_TRACK_BYTES_STANDARD` = **6 268** | **6 250**, which is what makes 32 µs × 6 250 = 200 ms exact | 6 250; a longer image track stretches the cells per its own length |
| `LOST` on a Read Sector | never set on a real ST — the DMA's 16-byte FIFO drains the FDC faster than a byte can be lost | set when the previous byte was not read | the divergence is the **missing FIFO**, not the controller; the burst ticket closes it |

**`LOST` must be bounded by the data field — the boot depends on it (#153).** The status is computed from
the byte-clock position, and a read's `_transferBytes` carries its **two CRC bytes** because the byte
clock needs them. Counting them as bytes "nobody took" (`index > _served + 1`) makes *every completed
read* answer `LOST` the instant the head reaches the CRC — and EmuTOS's `decode_error()`
(`roms/emutos-1.4/src/bios/floppy.c`) reads `LOST` as `EDRVNR` (−2), so `flop_boot_read` returns −2,
`bootcheck` returns 3 and no TOS disk's boot sector is ever executed. No image's bytes can matter while
that holds, so a boot that is "byte-identical with every disk" is the symptom. Bound the position the way
the chip already bounds its own `Transfer` record (`Math.Min(_transferBytes, DataBytes)`) before computing
`DRQ`/`LOST`; a write's `_transferBytes` is its data field already, so the read is the only path needing
it. Witnesses worth keeping in the gate: serve all 512 bytes then read the status at completion
(`check-fdc`), and read the status after a `$80` through the DMA (`check-disk`) — expect `LOST` clear.

Hatari's own file header is also the best short account of the ST's floppy corner cases (the double strobe,
the `$FF8606` mode register, why a command on an empty drive waits rather than failing).

## The write side (built in #124)

`Write Sector` (`$A0`/`$B0`), `Write Track` (`$F0–$FF`) and `Read Track` (`$0E`) are built in
`Chips/Floppy.cs`. What the stages had to add, and what the next one must not re-derive:

- **The window is the media's, not the chip's.** The drive's `WindowOf(sector, now)` gives
  `Start = dataBlock.Start − 15` (the 12 × `$00` gap-2 preamble and the 3 × `A1`) through
  `End = dataBlock.Start + dataBlock.Length + 2 + 1` (the mark and data, the CRC, the first gap-3 byte):
  **531 bytes = 543 744 ticks = 16.992 ms** on a 6 250-byte track. A Write Sector does **not** rewrite the ID.
- **The transfer is 512 bytes; the window is 531.** The *software* supplies only the data bytes (the data
  register, 512 of them — `fdc.c`'s `BytesToTransfer = 128 << LEN` then its separate CRC state); the *part*
  lays down `12×$00 · A1A1A1 · FB|F8 · <the 512> · CRC(2) · 4E` itself. A design or handoff line saying the
  software supplies "the 531 bytes" is wrong: `fdc.c` and the datasheet settle it.
- **Write Track carries a revolution**: `RevolutionTicks / ByteTicks` = 6 250 bytes from index to index,
  whatever the source's length; a missing byte is `$00` and LOST, never a wrap.
- **The refusal instants differ between the two commands in the oracle.** `FDC_UpdateWriteSectorsCmd` tests
  WPRT on every update call (refused at the command's start); `FDC_UpdateWriteTrackCmd` tests it in
  `FDCEMU_RUN_WRITETRACK_INDEX` — after the spin-up, on the index whose gate would open. Both complete with
  status bit 6 + `INTRQ`.
- **The read-after-write inhibit** is 690 µs (1 MB) / 650 µs (2 MB) from `WG` false (TEAC §8.3.10(4)(c)).
  The byte model's media is exact immediately, so the honest use is to let the ID search skip the bytes the
  DPLL could not trust — not to fabricate a torn read.
- **Bulk, not per byte.** The controller collects the bytes on the byte clock (`TransferIndex`, the read
  path's own arithmetic, with the software's data-register *writes* as the source) and hands the whole window
  to the drive at the command's end; the drive replaces the range, marks the splice at both ends, times the
  erase coil (500 µs on, 1 ms off) and bumps the media's version. Precompensation (`p`) cannot change a byte
  stream: accept it, count it, and say so.
- **The refusal completes.** A write-protected disk sets status bit 6, ends with `INTRQ` and changes no byte.
- **Still outside the byte model**: flux-level mechanisms (fuzzy track, no-flux area, write splices)
  and a multiple-sector command's termination on the DMA's sector count is the documented model choice
  above, not an unfinished feature.
