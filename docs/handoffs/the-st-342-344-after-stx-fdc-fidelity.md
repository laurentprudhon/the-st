# the-st — #342/#343/#344 after the STX descriptor at the FDC

**Session** 2026-12-16, executing `/opt/data/handoffs/the-st-342-344-stx-fdc-fidelity.md`.
**Repo**: branch `342-344-stx-fdc-fidelity`, worktree `/opt/data/the-st-wt/342-344-stx-fdc-fidelity`,
based on `origin/main` `08b3784` (the brief was written at `aa11fe0`; `#340/#346/#351` landed above it).
Code, design and check commit: **`4185f3c`** — `fix(stx): descriptor size, flags, fuzzy pointers and
duplicate IDs at the FDC (#342, #343, #344)`. This record and the handoff stamp land in the docs commit
on top of that graded tree. `git status --short` clean before the record commit; `runs/` is ignored.

## What landed

| ticket | change |
|---|---|
| **#343** | `Floppy.ReadSector` captures `Search`'s `size` and computes `dataBytes = 128 << Math.Min(size, 7)`; `_transferDataBytes` carries the payload count through `DataByteInstant`, `TransferIndex`, `Transfer`/`WriteTransfer`, `CommandStatus`'s DRQ/LOST bound, `DataCrcOk(dataMark, dataBytes)`, the data-field sweep and completion. `512` still transfers 514 bytes (`dataBytes + 2`). The write path's `_transferDataBytes` stays 512 — its existing `size` handling is unchanged. |
| **#342** | `IDiskDrive.FlagsAt(offset)` (default `None`; `DiskDrive` reads the block containing the offset; `DriveBank` forwards it) carries the matched ID/data block's descriptor flags to the FDC. `Search` skips an ID whose flags set RNF+CRC together (Steem `disk_stx.cpp:72`; Hatari `NextSectorID_CRC_OK_STX` is the same rule), skips an RNF descriptor and keeps walking for another duplicate (Steem `GetSector` retry `:113-116`). `ReadSector` ORs descriptor `CrcError` into CRC ERROR and descriptor `Deleted` into RECORD TYPE. `BuildMask` advances its fuzzy-table source by `SectorSize` for every fuzzy descriptor whether or not it has data (`:118-122`) and no longer caps the copy at 512. The parser sets `TrackData = fuzzyStart + fuzzySize` and `FuzzySize = fuzzySize` for simple tracks too, so `ReadSimpleTrack` skips `fuzzyCount` (`LoadTrack` `:190-193`). |
| **#344** | `TrackAssembler.Annotate` takes the descriptor's chosen ID block start and data block start, so duplicate IDs no longer merge flags across every block with that sector number. `StxReader` selects both blocks per descriptor by circular distance (`DataBlockFor` for the data block; new `IdBlockFor` for the nearest IDAM at `bitPosition/8 − 1`) and uses the data block for `BuildMask` and `RecordSites` (mirror per descriptor). `Floppy.Search` already walks from the head so it picks the nearest matching ID ahead; the RNF retry above makes the duplicate case Steem's. A sector-only track (one slot per sector number) with a repeated `IdSector` is refused with the reason *"sector-only descriptors repeat sector N — the synthetic layout has one slot per sector number and cannot hold two descriptors with the same ID"* (policy recorded in `design/disk-loader.md` §5.4/§6). |
| **docs** | `design/disk-loader.md` §5.4 (dated amendment), §6 (sector-only duplicate refusal), §7 (ReadTime spans the ID's data-byte count). `scripts/validate.sh` and `tools/validation-harness/Program.cs` register the new `check-stx` row. |

## Verification

- **`check-stx`** (new, `tools/validation-harness/CheckStx.cs`): **48 ok rows, `stx PASS`**. One fixture
  per mechanism, driven through `Floppy` on the real `DiskDrive`/`DiskMedia`; every expected byte/CRC/mask/
  instant/status is computed from the fixture's declared fields, never from `StxReader`. The rows cover:
  128/256/1024 sectors' own payload, CRC bytes, completion instants and `Transfer.Bytes`; a corrupted
  128-byte CRC still transferring its 128 bytes with CRC ERROR; a timed 256-byte sector stretching over its
  declared `ReadTime`; descriptor CRC/RNF/deleted status bits on clean bytes; an RNF+fuzzy descriptor
  skipping its fuzzy slice and a simple track with `fuzzyCount = 77` shifting its payloads; duplicate image
  descriptors with distinct flags/masks/ReadTicks/sites, nearest-ahead FDC selection from two head
  positions, Steem's RNF-duplicate retry, and the sector-only duplicate refusal.
- **Parent evidence**: the same `CheckStx.cs` compiled against `08b3784` (`tools/validation-harness`
  only) printed **`stx FAIL — 26 assertion(s)`** with 22 ok — the failing rows are the #342/#343/#344
  behaviours (`runs/check-stx-on-parent.log`).
- **Existing rows on the branch**: `check-loader` **93 ok** unchanged; `check-fdc`, `check-drive`,
  `check-cadence`, `check-write`, `check-disk`, `check-view` all PASS (Debug, 2026-12-16).
- **Real-image smoke** (`scripts/check-real-images.sh /opt/data/cache/disk-images/images`):
  **16 agreed, 0 failed**; `.st/.msa/.dim` byte-identical to Hatari's oracle and every `.stx` report
  loads (`runs/real-images-stx.log`, report dir `runs/real-images/20261215T232939Z`).

### Gate attempts (quoted, red and green)

| stamp | verdict | G8 reading | log |
|---|---|---|---|
| `20261215T230343Z` | **1833 ok / 1 FAIL** (G8 only) | 8.34 ms (budget 7.00, 7.27 desktop), n 1254, pops 38 154.8/frame (2.48/bus cycle) — three worktrees' gates ran concurrently | `runs/20261215T230343Z/validate.log` |
| `20261216T000449Z` | **1833 ok / 1 FAIL** (G8 only) | 7.48 ms (budget 7.00, 6.66 desktop), n 1254, pops 38 154.8/frame — one sibling gate running | `runs/20261216T000449Z/validate.log` |

No green `validate.sh` stamp was obtained on this shared host: every other row is green in both runs
(including the fold rows and `stx: 48 assertions`, `loader: 93 assertions`). **Parent A/B** (Release
`boot --frames 800`, alternating parent `08b3784` / child `4185f3c`, 3 pairs, load average 1.47):
parent 7.12 / 7.12 / 7.20 ms, child 7.04 / 7.08 / 7.20 ms (medians 7.12 vs 7.08), `pops_per_frame`
38 105.7 identical on both sides. A sibling worktree's `validate.sh` alone at 00:04 read 7.19 ms (red);
the host baseline is currently above the 7.00 ms budget for byte-identical code. No CPU, video or SCU
code changed here; the graded tree's disk-path changes do not execute in a floppy-less boot.

### Folds

The tip's `scripts/cpu-shape-check.sh` carries the `#340` bless (`e49c855`): colour 6ab59f69… / ba2b2d98…,
desktop 864; mono a7714bb5… / 1fd9b6fd…, desktop 929. The brief §3 quoted the older `aa11fe0` pair
(e61178aa… / 9801f85c…, mono 4e1e8334… / 088a7622…). Measured on `4185f3c`:
colour gate boot `run.state` `digest_sha256=6ab59f69dbd1…`, `stream_sha256=ba2b2d98a933…`,
`frames_to_desktop=864`; mono Debug boot (`boot --monitor mono --frames 1400`)
`digest_sha256=a7714bb58d7f…`, `stream_sha256=1fd9b6fd7c96…`, `frames_to_desktop=929`. Both tubes match
the tip's constants — no fold movement, no blessing owed.

## Oracle differences recorded (peers, not authorities)

| question | Steem SSE | Hatari | our model |
|---|---|---|---|
| RNF duplicate fallback | `GetSector` sees the nearest descriptor has RNF and retries `FindID` after +10 bytes (`disk_stx.cpp:113-116`) | `FDC_NextSectorID_FdcCycles_STX` returns the nearest descriptor; `FDC_ReadSector_STX` returns RNF (`stx.c:1626-1627`) | follows **Steem's** retry, per #344; `check-stx` row names the difference |
| RNF end instant | sets RNF and `FLOPPY_IRQ_ONESEC` = 1 s (`fdc.cpp:685-686`, timer at `:986/:1069`) | `FDCEMU_RUN_READSECTORS_RNF` sets RNF and completes immediately (`fdc.c:3357-3363`) | keeps the WD1772's four-revolution search window, the same bound as a missing ID |
| RNF+CRC together | skipped as invalid ID (`disk_stx.cpp:72`) | `NextSector_ID_Field_CRC_OK = 0` (`stx.c:1528-1532`) | skipped as invalid ID (both agree) |
| CRC / deleted status | descriptor `SectorFlags` ORed at completion (`fdc.cpp:1082`), RT bit during transfer (`:1285`) | returns bits 3 and 5 from `FDC_ReadSector_STX` (`stx.c:1691`) | descriptor bits reach the FDC result as CRC ERROR / RECORD TYPE; bytes unchanged |
| revision-2 timing table | ignored | applied per 16 bytes (`stx.c:1664-1684`) | remains recorded as `timing: declared`, unapplied (unchanged limitation) |

## The suite question — recorded answer

No blanket oracle-mirroring suite: Steem and Hatari are peers that disagree on STX details, so
copying both encodes disagreements as tests. The durable split is `.st/.msa/.dim` on
`scripts/check-real-images.sh`'s **byte-identical** Hatari-reader witness, and `.stx/.stt` on
**fixtures plus semantic witnesses** (descriptor/FDC rows here and in `check-loader`/`check-cadence`,
real-image reports for `.stx`). Flux containers stay out of scope (`design/disk-path.md` §1). If a
broader cross-format suite is wanted, it is a separate ticket after this descriptor matrix.

## Files changed in the graded tree (`4185f3c`)

`src/TheST.Machine/Chips/Floppy.cs`, `DiskDrive.cs`, `Disk.cs`;
`src/TheST.Emulator/Media/StxReader.cs`, `TrackAssembler.cs`;
`tools/validation-harness/CheckStx.cs` (new), `Program.cs`; `scripts/validate.sh`; `design/disk-loader.md`.
