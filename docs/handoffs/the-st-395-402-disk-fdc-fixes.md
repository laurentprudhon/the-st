# #395–#402 — the disk subsystem as the CPU sees it: Type I and head-settle timing, Read Track, DMA pointer alignment, Read Address, Write Sector side timing, Write Track, $D4, STX marks/lengths

**`ea5d1b9` + `49e6954`** on branch **`disk-fdc-audit`** (`test(disk): CPU-visible disk/FDC audit suite
against Steem and Hatari`, then the #409 row update), based on **`425bceb`** (`origin/main` at the time of
writing). The suite commits are pushed on `origin/disk-fdc-audit`; **no product code is in the suite branch**.
A clean `git cherry-pick ea5d1b9` onto `425bceb` was verified in a throwaway worktree on 2026-12-17
(produced `591799c`); `49e6954` applies on top. **The suite is not on `main` yet: cherry-pick both first
(§0).** The handoff itself is a separate docs commit on `main`.

**#409 landed after this brief** (owner ruling 2026-12-17): multiple-sector commands now advance the Sector
Register until Force Interrupt or RNF; U300's sector count only drops blocks / sets its error bit.
`design/disk-drive-model.md:438`, `Floppy.cs` (`ReadSector`/`WriteSector` loops), `CheckDisk.MultiSector` /
`WriteDirection` and the suite's two `multi_sector_*` rows moved with it (commit `7ced1fe` on `main`; suite
follow-up `49e6954` on `origin/disk-fdc-audit`). The brief's baseline below is `ea5d1b9` before #409; on the
#409 tree the updated suite reads `PASS 56, ORACLE-DIFF 8, BUG 19, UNSUPPORTED 12`.

What the suite commit carries (all under `tools/disk-fdc-audit/`):

- `Probe/Program.cs` + `Probe/Probe.csproj` — standalone C# probe (`disk-fdc-probe`, `net11.0`, references
  `TheST.Emulator.csproj`). It builds a real `Machine`, stops the 68000 with a tiny STOP program, and
  issues every access as a raw 68000 bus cycle through the System Control Unit decode, PSG ports, MFP GPIP5
  and DMA bursts — no disk/FDC register is called directly.
- `build_fixtures.py` — 39 synthetic `.stx` fixtures covering the DrCoolZic rev1.4 data/timing mechanisms
  STX can express (image tracks, descriptors, fuzzy masks, revision-2 timing table, long/short tracks,
  mark/length aliases, duplicates, gaps, shifted/partial tracks, 5/10/11-sector layouts).
- `run_suite.py` → builds fixtures, builds/runs the probe, calls `make_report.py`; writes `out/observations.json`,
  `out/results.json`, `out/report.md` (generated outputs are gitignored; the report is regenerated on demand).
- `make_report.py` — verdicts and the `F1–F15` findings / copy-protection matrix.
- **Baseline on `ea5d1b9`**: **98 probe cases, 95 report rows — `PASS 54, ORACLE-DIFF 8, BUG 21, UNSUPPORTED 12`**;
  15 findings F1–F15. On the #409 tree with the updated suite (`49e6954`) the baseline is **`PASS 56,
  ORACLE-DIFF 8, BUG 19, UNSUPPORTED 12`**. The 31 unique rows behind #395–#402 are the remaining modelling
  defects; the eight `ORACLE-DIFF` rows are in "Do not change" below.
- Reference files: `research/standard-parts-implementation.md:275-320` (WD1772 rates/settle/verify/Force
  Interrupt), `design/disk-path.md`, `design/disk-drive-model.md`, `design/disk-loader.md`,
  `research/floppy-drive-mechanics.md`, `research/floppy-media-and-images.md`; Hatari `src/fdc.c`,
  `src/floppies/stx.c`; Steem `fdc.cpp`, `disk_stx.cpp`; DrCoolZic *Atari Floppy Disk Copy Protection* rev1.4
  (downloaded for the survey; the relevant sections are quoted in the issue bodies).

**No product fixes are in the suite branch** (#409 is already landed on `main`). Each fix ticket updates the
suite's expected values/notes as its law moves; the suite must end at **`PASS 87, ORACLE-DIFF 8, BUG 0,
UNSUPPORTED 0`**, and `scripts/validate.sh` must pass on the clean tree.

## Ticket table

| # | Title | Suite rows | Root cause | Depends on |
|---|---|---|---|---|
| #395 | Disk FDC Type I: Step u/direction latch, step-rate and 15 ms settle/verify timing | 5 | `StepMilliseconds` returns µs constants as 32 MHz ticks; `15_000` ticks used for 15 ms settle; Step ignores `CR_U` and direction latch; verify reads only the first ID field | — |
| #396 | Disk FDC Read Track (`$E0-$EF`) is an unimplemented stub | 12 | `Floppy.cs:920-927` returns immediately with Type I image and no transfer; no `ReadTrack` method | #395 for shared settle helper |
| #397 | DMA pointer low bit must be word-aligned (`$FF860D` bit 0 masked) | 1 | `SystemControlUnit.Counter` masks only `0x3FFFFF`; low byte odd is stored and used | — |
| #398 | Read Address: copy ID track byte into Sector Register and deliver bad-CRC IDs with CRC Error | 6 | `ReadAddress` never writes `_register[2]`; `FirstIdField` filters out IDs failing `IdCrcOk` | #402 for `$FC` preserved ID bytes |
| #399 | Write Sector fails when status is polled: repeated `SelectSide` resets the 100 µs side-change timestamp | 1 | `Disk.ApplyBoard` calls `SetSide` per access; `DiskDrive.SetSide` stamps `_lastSideTick` even when unchanged | — |
| #400 | Write Track is broken through the DMA bus and lacks `$F5/$F6/$F7` track-language translation | 2 | No `_signals.Request(true)` on Write Track; `_transferDataBytes=512` caps the write transfer; literal bytes only | — |
| #401 | Force Interrupt `$D4` never raises the interrupt-on-index pulse | 1 | `ForceInterrupt` sets `_aborted=true` then awaits `SettleAt(next)`, which always returns false | — |
| #402 | STX loader: `$F8-$FF` mark aliases, 1024-byte payloads and low-bit ID sizes are rewritten | 4 | Exact `$FE/$FB/$F8` mark checks and `128 << min(size,7)` in `DiskLayout.Describe`/`Floppy`; `StxReader` caps payloads at 512 and rewrites fields | — |

All eight are labelled `bug`; each issue body has the exact source lines, oracle citations, row ids, fix
prescription and existing checks/docs to move with it. One row (`cp_nsi_nonstd_idam_fc_address`) is shared by
#398 and #402 and must pass with both.

**Fix order in one worktree/session:** #395 (timing helper, verify) → #402 (marks/lengths, full 1024) →
#398 (Read Address; needs #402's preserved `$FC` bytes) → #396 (Read Track; uses #395's settle helper) →
#399 (Write Sector side timing) → #400 (Write Track) → #401 (`$D4`) → #397 (DMA alignment, independent).
Build and run `run_suite.py` after each slice.

## Do not change — documented simplifications, oracle-right rows and deferred classes

These are deliberately **not** tickets; keep them as recorded divergences/notes, never bend them to an oracle:

- **Word-only byte access bus errors** (`bus_byte_access_faults`): ours raises BERR on byte access to
  `$FF8604/$FF8606` and aliases per project ruling #340/#350; Hatari/Steem accept bytes. Keep.
- **16 µs FDC re-access stale-read rule** (`fdc_reaccess_16us`): ours implements the WD1772 rule; neither
  oracle does. Keep.
- **Four-revolution RNF window** (`read_sector_rnf_timing`, `read_sector_missing_e0`, `cp_tnf_missing_track`):
  ours follows the datasheet's four revolutions (~800 ms) where Hatari uses five and Steem a 1 s timer; this
  is primary-right. `read_sector_missing_e0` is the E=0 baseline; only E=1 settle moves in #395.
- **CRC taken from image bytes and bad-ID-CRC Read Sector refusal** (`cp_dce_bad_data_crc`,
  `cp_iif_bad_id_crc_image`): ours computes CRC over the track image and Read Sector refuses a bad-CRC ID
  (hardware/primary-right); the oracles trust STX descriptor metadata. Keep. Read Address's bad-CRC delivery
  is a separate command and is #398.
- **RNF duplicate retry** (`cp_dsn_rnf_retry`): ours matches Steem (skips an RNF duplicate and walks to the
  next matching ID); Hatari returns RNF on the nearest. Recorded oracle split (`CheckStx.cs:27`), not a bug.
- **`$F8` deleted DAM and image CRC source** (`cp_nsd_deleted_f8`, `cp_ssz_1024_image`, `cp_sbv_timing_table`,
  `cp_iif_bad_id_crc_flagged_read_sector`, etc.): already PASS; preserve them through #402/#398.
- **Read Track's always-on mark detector / splice effects** are modelled only at the byte layer: the suite
  returns the stored track image for TLP/SFT/gap cases; it does not invent flux or splice values.

**Deferred / outside STX capability** (not suite rows and not tickets):

- **Fuzzy Track (2.1.20 FZT)**, **No Flux Area (2.2.4 NFA)** and **write splices (§4.12)** need flux-level
  timing/revolutions that Pasti STX does not carry — deferred to the flux layer (design ladder D3).
- **Invalid sector number 245–247 (2.1.6.4 ISN)**: cannot be formatted on an Atari because `$F5–$F7` are
  Write Track language commands; master-made images can be described in STX, and #400 makes the write path
  able to create such command bytes, but this survey has no ISN fixture row.

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b disk-fdc-fixes /opt/data/the-st-wt/disk-fdc-fixes origin/main
cd /opt/data/the-st-wt/disk-fdc-fixes
git cherry-pick ea5d1b9 49e6954  # suite files only; clean on 425bceb (ea5d1b9 verified -> 591799c)

# the fresh-worktree setup (same as every worktree)
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-disk-fdc-fixes
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline on the #409 tree with the updated suite (expected trailing comments)
python3 tools/disk-fdc-audit/run_suite.py
# wrote out/report.md (95 rows), out/results.json; verdicts: {'PASS': 56, 'ORACLE-DIFF': 8, 'BUG': 19, 'UNSUPPORTED': 12}
```

The suite script uses `DOTNET_ROOT`/`PATH` above and writes `tools/disk-fdc-audit/out/` (ignored). The probe
builds itself from `Probe/Probe.csproj`; `run_suite.py` regenerates all 39 fixtures first.

## §1 — slices, asks and traps

Each ticket body is the detailed spec; this section is the worktree's map and the traps that cost time.

### #395 — Type I Step/rates/settle and verify (5 rows)

Source: `Floppy.cs:83,971-1065,1022,1099,1262,1555,1417,2093-2099`; oracles Hatari `fdc.c:420,454,2511,2692,2702-2781,2847,2878-2957,3012,3036-3115`; Steem `fdc.cpp:185-225,213,541-552,1035,3079-3088,` `milliseconds_to_hbl(15)`.

- `StepMilliseconds` is a tick helper: return `192_000 / 384_000 / 64_000 / 96_000` (32 MHz ticks). `15_000` is **µs-style** legacy: the 15 ms settle is `480_000` ticks. Use one `HeadSettleTicks = 15L * 32_000` helper for Type I verify, Read/Write Sector E bit, Read Address and Write Track.
- Type I decode: operation = high nibble; `CR_U` is bit 4. Seek/Restore update TR as today; Step (`$2x/$3x`), Step In (`$4x/$5x`), Step Out (`$6x/$7x`) update TR **only when u=1**. Keep a `_directionOutwards` latch: Seek sets it by DR vs TR, Step In sets inward, Step Out sets outward, Restore outward; plain Step uses the latch (do not force inward).
- Verify: remove the single `FirstIdField(end)` compare. Scan all ID fields over the four-revolution `SearchRevolutions` window, matching track byte to TR; raise `SeekError` only if none matches. Missing track must stay BUSY through settle + four revs; second-ID track 0 on track 0 succeeds.
- Traps: do not change `RecordNotFound`'s existing four-rev (registered ORACLE-DIFF); `CheckFdc.cs:302-331,350` still asserts old unit constants — move those rows with the fix. `read_sector_missing_e1` expects E=1 RNF at ~800 ms + 15 ms; E=0 stays four-rev ORACLE-DIFF.

### #396 — Read Track (12 rows)

Source: `Floppy.cs:905-927` stub, `318-332` Transfer/WriteTransfer, `489-508` ReadData; `Disk.cs:476-558` Serve; `DiskDrive.TrackByte`/`ByteInstant`; oracles Hatari `fdc.c:3783-3870`, Steem `fdc.cpp:823-895,1543-1835`.

- Add `ReadTrack(command, at)` for dispatch `0x0E`: honor h (spin-up/motor-on) and E (15 ms settle); wait next index; set `_typeOneImage=false`, `_writing=false`, Type III clean status (WPRT as read commands do), `_transferOffset=0`, `_transferBytes = _drive.TrackLength` (6 250 standard; 6 283/6 000 image tracks; 6 250 synthetic), `_transferDataBytes = _transferBytes`, `_transferStart` at offset 0, `_transferReadTicks=0`, `_transferSchedule=null`.
- Assert `_signals?.Request(true, transferStart)` for one revolution and release at end; `ReadData` already returns `TrackByte(_transferOffset + index)`. Return **all** bytes (including gaps, sync, nonstandard marks, sector-less tracks) — no ID search, no data-mark window, no sector timing table. Complete 24 µs after the last byte; INTRQ; status PASS/clean.
- Traps: `Floppy.Transfer`/`WriteTransfer` and `Disk.Serve`/`Supply` use `Bytes / 16` blocks; make the raw read/write transfer's exact byte count (6 250 is not a multiple of 16) consistent across `Transfer.Bytes`, `DataByteInstant(last)` and `Disk.TransferBytes`/the probe — do not silently drop the 10-byte tail. NoDisk/no rotation must still never complete (no synthetic index). 12 rows cover SFT/TLP/NOS 10/11/SNI/DTT/HDG/HDT/IDG/ISS/PUT plus standard; update `UnsupportedCommands` boot reporting if needed (`CheckBootImage.cs:1387`).

### #397 — DMA pointer alignment (1 row)

Source: `SystemControlUnit.cs:1164-1182` (`Counter`), `1296-1332` (`BurstCycle`), `223`; oracles Hatari `fdc.c:5082-5165` (`FDC_WriteDMAAddress` masks high `0x3f`, low `0xfe`), Steem `dma.cpp`/CPU masks `0xfffffe`.

- Mask `_dmaAddress` with `0x3FFFFE` on writes/reads in `Counter` and effective addresses in `BurstCycle`; keep the 22-bit high window. An odd `$FF860D` write reads back `$FE`; `high/mid/low = 12/17/254`; increments stay even. Add an odd-low row to `CheckDisk.cs:145-175` (existing even `$34` row stays). Trap: do not weaken high-byte `0x3F` masking or change `DmaAddress` register writes to word-only.

### #398 — Read Address (6 rows; shared NSI row with #402)

Source: `Floppy.cs:1555-1600` (`ReadAddress`), `1899-1914` (`FirstIdField`), `1845` (Search CRC filter); oracles Hatari `fdc.c:3626-3780` (SR copy at `3745`), `7227-7245` (`FDC_ReadAddress_MFM`), `7018-7110`; Steem `fdc.cpp:790,1511-1540` (`Fdc.sr=IDList[idx].track` at `1532`), `774-810`.

- Scan for the **first** IDAM (A1×3 + `$FC-$FF` mark) regardless of CRC; transfer six bytes exactly from the track image; set `_register[2]` to the ID's **track** byte (byte 0) before completion; set `FdcStatus.CrcError` if `!IdCrcOk(offset)` / descriptor RNF|CRC; no ID within four revs -> RNF as today. `Search`'s Read Sector CRC filter stays (`:1845`) so Read Sector still refuses bad IDs; `cp_iif_bad_id_crc_flagged_read_sector` stays PASS.
- Traps: SR is track byte, not sector byte; preserved `$FC` ID CRC (`0x8EEC`) only after #402; don't replace the actual CRC bytes with descriptor's `CA6F`. Shared row `cp_nsi_nonstd_idam_fc_address` needs both tickets.

### #399 — Write Sector side-change timestamp (1 row)

Source: `Disk.cs:411-437` (`ApplyBoard` → `SelectSide`), `Floppy.cs:377`, `DiskDrive.cs:292,344-348` (`SetSide`), `594-599` (`CanWriteAt`); design `design/disk-drive-model.md:323`; tests `CheckWrite.cs:265-290,298-370`.

- `SetSide`: update `_side` and `_lastSideTick` only when the level changes; repeated `ApplyBoard` samples with the same PSG port bit leave `_lastSideTick` untouched. Keep sentinel/first-selection and real 100 µs refusal semantics. Update `CheckWrite`/`CheckDrive` tests that re-stamp the same side directly (toggle to create a real edge rather than weakening the rule). Trap: `Disk.ApplyBoard` still runs per register access by design; do not remove the call, make the drive's setter edge-sensitive.

### #400 — Write Track DMA path and `$F5/$F6/$F7` (2 rows)

Source: `Floppy.cs:1417-1550` (`WriteTrack`/`WriteDataByte`), `318-332` (`WriteTransfer`/`_transferDataBytes`), `Disk.cs:476-497,636-703` (`Run`/`Supply`/`SupplyBlock`); oracles Steem `fdc.cpp:3606-3668` (F5/F6/F7 + `F7_escaping` + CRC reset/add), `fdc.cpp:1852-1884`; Hatari `fdc.c:3919-4043` (index-to-index FIFO transfer, full 6250 track, `FDC_WriteTrack_*`); DrCoolZic §4.3-§4.8.

- Raise `_signals?.Request(true, transferStart)` for the whole revolution and release at end; set `_transferDataBytes = trackBytes` so `WriteTransfer.Bytes` is 6250, not `min(...,512)`. Make partial tail (6250 % 16 = 10) supplied at its instants; keep WPRT/capability refusal and release/normalise to 6250 at index.
- Translate the WD1772 write-track language into stored track bytes: `$F5` -> `$A1` missing-clock sync and reset CRC; `$F6` -> `$C2` and add to CRC; `$F7` -> emit current CRC high then low; a byte immediately following `$F7` is literal; ordinary bytes literal and added to CRC. `WriteDataByte` must feed the translator so the stored `_writeBytes` contain actual `A1` runs/CRC for later `Search`/Read Track.
- Traps: `CheckWrite.WriteTrack` passes today because it pokes `DataRegister` directly on a bench without the U300 wire — extend it to a real bus/DMA path rather than assuming it proves the fix. Don't change the 6250-byte normalisation rule (a 6 283 source truncates at index).

### #401 — Force Interrupt `$D4` (1 row)

Source: `Floppy.cs:1606-1652` (`ForceInterrupt`), `1761-1775` (`SettleAt` returns `!_aborted`), `890-897` (`Accept` resets `_aborted`, 16 µs nullification); oracles Steem `fdc.cpp:957-970,1106-1114,3005-3010` (D4 re-arms at each revolution); Hatari `fdc.c:4376-4410` lacks D4 (don't copy).

- Keep `_aborted=true` for stopping a running command, but schedule D4's index interrupt on the engine's agenda/timer independently of `SettleAt`; at each next index call `SetInterrupt(true,next)` and re-arm every `RevolutionTicks` until a new command/`$D0`/reset cancels it. Do not clear `_aborted` in a way that lets the old command's `SettleAt` resume. Add a repeating `$D4` row to `CheckFdc` section D; `$D8`/`$D0` rows stay green.

### #402 — STX marks, lengths and 1024 payloads (4 rows; shared NSI row with #398)

Source: `DiskMedia.cs:179-230` (`Describe`), `Floppy.cs:1129,1285,1833-1847,1931-1944`; `StxReader.cs:83,470-481,486-495,773-784,1015-1033`; docs `design/disk-loader.md:260-267`, `design/disk-path.md:335-350`; oracles Hatari `src/includes/fdc.h:13`, `fdc.c:3544,7161`, `floppies/stx.c:1132-1139`, Steem `headers/fdc.h:111-113`, `disk_stx.cpp:53-122`.

- Mark aliases: IDAM `(mark & 0xFC) == 0xFC` (`$FC-$FF`), DAM `(mark & 0xFC) == 0xF8` (`$F8-$FB`), deleted `(mark & 0xFE) == 0xF8` (`$F8/$F9`), normal `$FA/$FB`. Keep original mark byte; CRC over actual stored bytes (so `$FC` ID gives `0x8EEC`, `$F9` keeps deleted/RecordType, `$FA` is normal).
- Lengths: `128 << (size & 3)` in `DiskMedia.Describe` (`:188,216`), `Floppy.ReadSector/WriteSector` (`:1129,1285`); `StxReader` already uses `&3` at `:83`; update the stale `min(size,7)` sentence in `design/disk-loader.md:267`.
- `PayloadOf` returns full descriptor.SectorSize; `ReadImageTrack` patches all bytes into a 1024-byte field and updates the field's CRC bytes consistently after replacing payload (expected clean read in `cp_ssz_1024_external_payload`); `SectorSite` sizes full descriptor.SectorSize; do not rewrite preserved bytes when a field is already present (`StxReader.cs:411-421`). `cp_ssz_1024_image`/`cp_nsd_normal_fa`/`cp_nsi_nonstd_idam_fc_sector` must remain PASS.
- Traps: `0xFF` length is 1024, not 16384/512; don't touch `$F8` PASS row; extend `CheckStx.SectorSizes()`/loader rows to the aliases and full 1024.

## §2 — final bar and close-out

- `python3 tools/disk-fdc-audit/run_suite.py` ends with **`PASS 87, ORACLE-DIFF 8, BUG 0, UNSUPPORTED 0`** and
  `out/report.md` has no stale finding text for #395–#402 (update the detail/note strings in `make_report.py`
  as each law moves; the 8 ORACLE-DIFF rows stay ours-right notes; #409's two rows are already PASS on the
  baseline). 98 probe cases, 95 report rows.
- Existing checks after their row updates: `check-fdc` PASS (step/settle rows; new Read Track/Read Address/D4/
  WriteTrack rows as added by each ticket), `check-disk` PASS (DMA pointer odd row; `MultiSector` already
  updated by #409), `check-write` PASS (side edge test, DMA Write Track row), `check-drive`
  PASS (SetSide edge), `check-stx` PASS (mark/size/1024 rows), `check-loader` PASS, Debug **and** Release builds
  0 warnings/0 errors.
- `TMPDIR=/opt/data/cache/scratch-disk-fdc-fixes bash scripts/validate.sh` PASS on the clean tree. **Boot/fold
  watch:** #395 (Read/Write Sector/Read Address settle), #398 (Read Address SR), #399/#400 (write path) and
  #402 touch paths TOS polls during boot. If the boot pair (`run.digest`/`run.stream`, `_frclock`) or the
  SCU/MFP trace chains (`check-scu-trace`, `check-mfp-trace`, tests/golden) move, run both boots (branch vs
  parent on the same host) and ask the owner for the bless; never self-bless `EXPECT_DIGEST`/`EXPECT_STREAM`/
  `EXPECT_MONO_*` or trace goldens. Run `scripts/cpu-shape-check.sh origin/main` on a quiet tree if the
  machine path moves.
- Commit per ticket or coherent pair on the fix branch (suggested pairs: #395 alone; #402 + #398; #396; #399;
  #396 needs #395 first; #400; #401; #397) with the corresponding `make_report.py` expected/note updates and
  any design/loader sentences in the same commits. Every commit must leave `run_suite.py` at the target
  verdicts for the rows already fixed and existing checks green. Do not mix the other CPU-visible batches
  (#362–#369 MFP, #370–#377 sound, #387–#391 video) into this branch; the suite branch `disk-fdc-audit`
  stays unmerged once cherry-picked.
- No second handoff is needed unless the owner asks; the tickets are #395–#402 and this brief is the single
  door for all of them.
