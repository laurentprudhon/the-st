# the-st — #338 after the STX ReadTime: the declared sector time, the Steem audit, and the Xenon II boot

**Repo**: branch `xenon2-boot-tpend`, worktree `/opt/data/the-st-wt/xenon2-boot-tpend`, stacked on
`origin/after-m1-six-reports` (`a67f9b4`, PR #336's head — so it carries #335's TPEND fix, #330's blitter
byte lane and #328's dependencies). Commits on top: `f8c8c75` (prototype), `7246c8d` (#339 switch),
`8f47346` (#338 finish), `456d0b2` (#339 bus test). `git status --short` empty; `date -u` = 2026-12-14T23:54Z. Final gate run on the merged code commit `c93cee8` (merge of `origin/after-m1-six-reports`); the docs commits carrying this record follow it.
**Ticket**: #338 (bug) — <https://github.com/laurentprudhon/the-st/issues/338>; owner's report 2026-12-14,
Xenon II – Megablast Disk 1 (`store/0658b248609a54fe.stx`) with EmuTOS 1.4 English. Body and this record's
scope agree; **one body sentence is corrected below** (Hatari also applies ReadTime).
**Session**: defect fix + cross-reader audit (owner: "compare our stx code with steem's and see if we could
have other defects hidden like that").

> **EXECUTED — #338 is fixed on branch `xenon2-boot-tpend`; PR #345 is open (stacked on PR #336); gate stamp in
> §6.** Follow-on defects found by the audit are filed as **#342**, **#343**, **#344**; the #339 SCU audit
> filed **#341**.

## 1. Root cause and what landed

Xenon II's boot block copies ten sectors to `$40000`; CopyLock's stage-2 startup reads track 0 sector 1 and
sector 6 and requires their measured read durations to differ by at least two polls. The `.stx` descriptors
declare `ReadTime = 16 404 µs` (sector 1) and `17 172 µs` (sector 6, 4.68 % slower). The model recorded
`timing: declared` and never applied it (old 2026-11-29 ruling "Record it, do not apply it"), so both reads
took the same track cadence, CopyLock's check failed forever, and the run hit its TRACE (vector 9) panic at
frame ~970. The old design claim that Steem has no timing field was false: vendored Steem SSE applies
whole-sector `ReadTime` in `steemsse-V4.2.0_R10/steem/disk_stx.cpp:124-125` and `fdc.cpp:1468`.

Landed on the branch:

| commit | files | change |
|---|---|---|
| `f8c8c75` | `StxReader.cs`, `DiskMedia.cs`, `DiskDrive.cs`, `Floppy.cs`, `Disk.cs` | prototype: `Block.ReadTicks`; `IDiskDrive.SectorReadTicks(dataMark)`; `Floppy` stretches the 512 data bytes' `DataByteInstant`, `TransferIndex`, DRQ fall and command end by the declared time; CRC bytes and 24 µs completion keep the part's clock |
| `8f47346` | `StxReader.cs`, `DiskMedia.cs`, `Floppy.cs`, `design/disk-loader.md` | final: per-descriptor matching by `bitPosition` (`DataBlockFor`), duplicate-safe ReadTime annotation, fuzzy/patch placement; write path `Carry` preserves other sectors' `ReadTicks` and `ClearWritten` resets the written sector's; design §5.4/§7 amended |
| `8f47346` | `CheckLoader.cs`, `CheckCadence.cs` | loader asserts `ReadTicks = ReadTime × 32` for both image and sector-only shapes and zero stays zero; cadence asserts 549 504-tick data span, all 512 bytes in order, CRC at its end, end 25 216 ticks later than nominal, clean status, and write clears only the written sector |
| `7246c8d` + `456d0b2` | `SystemControlUnit.cs`, `RegisterChecks.cs`, `design/system-control-unit.md` | #339 fix and read-net bus audit (see the #339 handoff) |

**Design correction**: the ticket body's "Hatari still ignores it" was wrong too. Hatari
`floppies/stx.c:1645-1684` applies both the whole-sector `ReadTime` **and** the revision-2 per-16-byte timing
table (`Timing = timing * 32 + 28`, interpolated per byte). Steem applies whole-sector `ReadTime` only. The
model now applies whole-sector `ReadTime`; the revision-2 table remains recorded as `timing: declared` and
unapplied (documented limitation shared with Steem, not Hatari), noted in `design/disk-loader.md` §7.

## 2. Verification

- **Targeted checks** (Debug, 2026-12-14): `check-loader PASS`, `check-cadence PASS`, `check-scu-registers PASS`,
  `check-fdc PASS`, `check-write PASS`, `check-disk PASS`, `check-drive PASS`.
- **Xenon II boot**: Release `boot --floppy /opt/data/the-st/store/0658b248609a54fe.stx --frames 3000 --frame-out /opt/data/cache/scratch-xenon2/xenonfinal.ppm --out ...` exits 2 with `frames_to_desktop=never` (the game replaces the desktop; this is expected), `pc=040b8e`, `disk_commands=372`, `disk_sector_count=1`, `frame_mean_ms=8.30`, picture 840×284 words, stamp `1922430976`, sha256
  `5e7abee5d2983f207cb074158d9aa054629cab1ec16917689cc96b5cf04361bb`. Visually checked: the frame is the
  **"A BITMAP BROTHERS GAME"** splash (chrome hand logo), not a black/garbled screen. Pre-fix diagnostic:
  `--frames 1200` never reached desktop, ring looped at `040ab0/040ab2`, and the panic record showed
  `panic_lives=12345678 panic_enum=9 pc=e03daa` at frame ~970.
- **Full gate**: pre-merge gate on `456d0b2` (`20261214T233431Z`) — exit 0, 1745 ok / 0 FAIL, G8 6.91 ms a
  frame of 20.03 (budget 7.00, 6.33 on the desktop). Final gate on merged `c93cee8` (`20261214T235642Z`) —
  1757 ok / **1 FAIL, G8 only**: 7.19 ms vs budget 7.00 (6.63 desktop, n 1254; reruns 7.24 and 7.55 at load
  1.0–1.3). The parent `59725bd`'s own record says the same box reads ~7.4 ms for both trees; the pop count is
  unchanged (`38 154.8` pops a frame), so this is the known environmental G8 row, not a machine regression.
  The merged boot is green: `boot: reached the desktop at 864`, colour fold
  `e61178aa51aa31341edceb8ab2d97d7533b57fef527e3effecedac2d9307f4d2` / stream
  `9801f85ce097109a69581cd34b83f238817befe81f06a3e2602125454a81cfca` / 864 — **identical to parent**; mono
  L1 desktop 929, 9 146 907 instructions retired; targeted checks and the Xenon splash pass post-merge.

## 3. Audit against Steem SSE (`steemsse-V4.2.0_R10/steem/disk_stx.cpp`)

The whole reader was compared field-by-field with Steem's `TImageSTX`/`disk_stx.cpp` and with Hatari's
`floppies/stx.c`; duplicates were checked against `FindID`, `GetSector`, `LoadTrack`, `Open` and saved-sector
handling. Findings are filed rather than mixed into #338:

| finding | where today | Steem / Hatari evidence | ticket |
|---|---|---|---|
| descriptor `FdcStatus` bits CRC / RNF / deleted are only `BlockFlags` tags; `Floppy` never consults them, and synthetic tracks still write valid CRC bytes and a normal `$FB` mark | `StxReader.cs` annotate sites (`483`, `551`); `Floppy.Search`/`ReadSector`; `TrackAssembler.Synthetic` | Steem `disk_stx.cpp:133,144-146,61-63,113-116`; `fdc.cpp:1082,1285,1377-1378`; fuzzy-pointer advance `:118-122` vs our `BuildMask` skipping `!HasData` | **#342** |
| non-512 sector size (128/256/1024) is discarded by Read Sector: `out _` on `Search`, `_transferBytes = SectorTransferBytes` (514), `DataCrcOk` loops 512 | `Floppy.cs:1034,1053,1843-1855`; write path already uses `128 << size` | Steem `disk_stx.cpp:123-125` `BytesPerSector = id.nBytes()`; Hatari `stx.c:1629,1650-1651,1681,1691` | **#343** |
| duplicate sector IDs conflated by `IdSector` in `Annotate`, `BuildMask`, `RecordSites`, `ReadSectorTrack` payload dictionary; `TrackAssembler.Annotate` tags every block with that sector | `StxReader.cs:483-487,540-555,650-684,711-740`; `TrackAssembler.cs:91-105` | Steem `FindID` chooses the closest descriptor by `bitPosition/8` (`disk_stx.cpp:53-88`); Chimera/Dungeon Master duplicate comments | **#344** |
| fuzzy-table pointer advance: ours skips `!HasData` before `source += size` | `StxReader.cs:650-683` | Steem advances for every earlier descriptor with the fuzzy bit (`disk_stx.cpp:118-122`) | folded in **#342** |
| revision-2 per-16-byte timing table parsed, recorded, unapplied | `StxReader` `VariableTime` flag; design §7 | Hatari applies it (`stx.c:1664-1684`); Steem ignores it | documented limitation in `design/disk-loader.md` §7, no ticket |
| Steem accepts `version >= 3` ("only v3 described, assume higher compatible"), we require exactly 3 | `StxReader.cs` version check | `disk_stx.cpp:262-263` | observed, no defect in any known v3 image; leave |

Checked and not defects: out-of-order track records work because `DiskMedia.SetTrack` keys by
`(side, track)`; `HasImageSync`/first-sync header offsets match (`TrackData+2` vs `+4`); simple tracks with no
descriptors match `STX_BuildSectorsSimple`; saved-sector writes reset ReadTime (`Carry`/`ClearWritten` now do
the same for the written sector); track ordering of descriptors for synthetic tracks is asserted by
`check-loader`.

## 4. Traps met this sitting

- The prototype and finish commits are stacked on another session's **PR #336 branch** (`after-m1-six-reports`);
  do not cut a new branch from `/opt/data/the-st` `main` and expect these tests to compile without #336's
  TPEND/blitter changes. Work here was done in worktrees only; `/opt/data/the-st` untouched.
- `Floppy` tests build Debug only for harness rows; `RegisterChecks.TheBusPath` is `#if DEBUG` because
  `BusBench` is Debug-only and Release must still compile.
- `disk_stx.cpp`'s `GetSector` uses `pSectorDesc[found_pos].readTime` and `pSectorData = pStxTrackData +
  dataOffset`; our image-track reader still checks payload bytes against the image and patches disagreements
  (flagged), so a slow-sector test must assert durations, not assume payload placement.
- Reference path for the next reader audit is vendored Steem SSE (`steemsse-V4.2.0_R10/`, do not edit) and
  Hatari (`hatari/`, do not edit); re-import from upstream if needed.

## 5. Follow-ups and next tickets

- **#342** — STX descriptor FDC status flags (CRC/RNF/deleted) are tagged but never drive FDC status; includes
  fuzzy-table pointer alignment after an RNF+fuzzy descriptor.
- **#343** — STX non-512 sector sizes read as 512 in `Floppy.ReadSector`.
- **#344** — STX duplicate sector IDs conflated in mask/flags/sites/synthetic payloads.
- **#341** — SCU video base/counter roles (`$FF820D` base low, `$FF8205/07/09` counter) found during #339's
  audit; see `the-st-339-after-scu-counter-pair.md`.
- **#340** — existing open oracle sweep (every IO register width/lane vs Hatari/Steem SSE); do not duplicate
  its width work, only the role mapping is #341.
- The six-reports PR **#336** remains open against `main`; this branch is based on its head and should land
  after or with it. Folds from the stacked branch are reported by the gate stamp in §6.

## 6. Gate and ticket state

- **Gate**: merged-tree stamp `20261214T235642Z` — 1757 ok / 1 FAIL (G8 environmental 7.19 vs 7.00);
  pre-merge stamp `20261214T233431Z` on `456d0b2` was exit 0 with G8 6.91; code stack `f8c8c75` → `8f47346`
  → `7246c8d` → `456d0b2` → `447c23b` → `c93cee8` (merge base).
- **Ticket #338**: fixed on the branch; resolution comment posted; PR **#345** carries `Closes #338` and waits
  on the stacked PR #336 (`after-m1-six-reports` → `main`) or the owner's merge.
- **Branch/PR**: `xenon2-boot-tpend` pushed to `origin`; PR **#345** <https://github.com/laurentprudhon/the-st/pull/345>
  based on `after-m1-six-reports` (stacked on #336).

## 7. Reading list

- `the-st-virtual-chips/references/disk-image-formats.md` (`.stx` field table, fuzzy mask, Steem STX path).
- `the-st-virtual-chips/references/boot-failure-triage.md` (worktree, boot harness, ring/peek/panic).
- `the-st-handoffs/references/fold-blessing.md` (only if a stacked fold movement needs the owner's word).
- `design/disk-loader.md` §5.4, §7; `design/disk-drive-model.md` §4; `design/disk-path.md` §3; `git show
  a67f9b4:docs/handoffs/the-st-after-m1-six-reports-record.md` (the PR #336 context).
