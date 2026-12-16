# #342/#343/#344 — STX descriptor fidelity at the FDC: flags, sector size, duplicate IDs — the brief

> **EXECUTED — #342/#343/#344 are CLOSED** on branch `342-344-stx-fdc-fidelity`, worktree
> `/opt/data/the-st-wt/342-344-stx-fdc-fidelity`, graded code tree `4185f3c` (based on `origin/main`
> `08b3784`; docs commit on top). `check-stx` PASS with 48 ok rows; `check-loader` stays 93; gate
> `20261215T230343Z` and `20261216T000449Z` both 1833 ok / 1 FAIL (G8 only, red on parent A/B too —
> see the record). Full record: `docs/handoffs/the-st-342-344-after-stx-fdc-fidelity.md` and the
> ticket closure comments.

**Session** 2026-12-15, written at the end of the sitting that landed #341 and closed #338/#339.
Host the laptop (12th Gen Intel i7-12700H × 20). State taken on `origin/main` at `aa11fe0`
(`Merge pull request #345 from laurentprudhon/xenon2-boot-tpend`).

**In it:** **#343, #342, #344** — three defects on the `.stx` descriptor's journey from
`TheST.Emulator.Media.StxReader` into the FDC's `ReadSector`, found by #338's comparison with Steem SSE.
The file is deliberately one brief for all three: they share `StxReader.Descriptor`, the track map's
block flags, and the FDC's `Search`/`ReadSector` contract. **Named, not in it:** the revision-2
per-16-byte timing table (still a documented limitation, not a ticket here), flux containers
(`.ipf/.scp/.hfe`), #341 (video register roles, separate), and #340 (the IO-width oracle sweep,
PR #346).

## The tickets, one screen

| ticket | the door | the state on `aa11fe0` |
|---|---|---|
| **#343** | descriptor `ID_Size` → `Floppy.ReadSector`'s length, CRC range, transfer cadence and completion | open — `Search` returns the size code, but `ReadSector` throws it away (`out _`, `Floppy.cs:1034`) and uses `SectorTransferBytes` (514) and `DataCrcOk`'s fixed 512 (`:1053`, `:1849-1863`). Write path already uses `size` (`:1189`). |
| **#342** | descriptor FDC status CRC/RNF/deleted/fuzzy → block flags and the FDC status; fuzzy-table advance and simple-track `fuzzyCount` | open — `StxReader` stamps `BlockFlags` only; `Floppy.Search`/`ReadSector` never read `CrcError`/`Rnf`/`Deleted`; `BuildMask` skips `!HasData` before advancing its source; `ReadSimpleTrack` starts at `block.TrackData` without skipping `fuzzyCount`. |
| **#344** | duplicate sector IDs → `TrackAssembler` annotation/mask/sites and `Floppy.Search`'s choice of ID | open — `DataBlockFor` already matches a descriptor by `bitPosition` for payload placement and `ReadTicks`, but annotation, `BuildMask`, `RecordSites` and `ReadSectorTrack`'s payload map still key by `IdSector`. No duplicate-ID fixture exists. |

## The suite question — answer first

The owner asked: *should we create a complete test suite for the different file formats based on Steem AND
Hatari?*

**No complete oracle-mirroring suite now; yes to a small, deliberate format-conformance matrix.** The two
emulators are peers, not authorities: they disagree on STX details (Steem ignores the revision-2 timing table;
Hatari applies it; their status/fuzzy handling differs), and a suite that copied both would encode disagreements
as tests. What exists already is the right spine:

- `.st`, `.msa`, `.dim`: `scripts/check-real-images.sh` already compares the loader's decoded sector image
  against `tools/image-oracle/oracle.c` (Hatari's own readers) **byte for byte**; `check-loader` also pins the
  format tables in literals.
- `.stx`, `.stt`: there is **no sector-image oracle** in either emulator (they read descriptors through the FDC);
  `check-real-images.sh` prints the loader's report and is a smoke test, not a byte-identical witness. Their
  conformance proof is descriptor fixtures plus FDC read rows plus semantic witnesses (root directories, load
  addresses, fuzzy reads).
- Flux containers stay out of scope (`design/disk-path.md` §1).

So for this batch: add a **small descriptor matrix per mechanism** (not a mega-suite): one fixture per flag
bit/size/duplicate case, driven through `Floppy` as the consumer, plus one real-file smoke pass in the scratch
cache. Compare with both oracles by name in the record and note disagreements; do not invent a third oracle
from two implementations. If a broader cross-format suite is still wanted, file it separately after these
fixtures exist, with `.st/.msa/.dim` on the byte-identical witness and `.stx/.stt` on the semantic witness.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 342-344-stx-fdc-fidelity /opt/data/the-st-wt/342-344-stx-fdc-fidelity origin/main
cd /opt/data/the-st-wt/342-344-stx-fdc-fidelity
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
ln -sfn /opt/data/the-st/research/vendor research/vendor
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-342-344
mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-loader | tail -1     # loader PASS — 93 ok rows on aa11fe0
$H check-fdc | tail -1        # fdc PASS
$H check-drive | tail -1      # drive PASS
```

The readings above were taken on a fresh worktree at `aa11fe0` on 2026-12-15. If a sibling has landed
above `aa11fe0`, prefer `#341`'s separate video-register commit if present; it touches
`SystemControlUnit.*` / `CheckVideo` and not the STX path, so these numbers are unchanged.

## 1. What the tree hands you

### #343 — the ID size code is carried everywhere except the read transfer

| bullet | the tree today |
|---|---|
| descriptor size formula | `StxReader.cs:70` — `SectorSize => 128 << (IdSize & 0x03)`; the ID's size byte is read at `:208` |
| loader keeps a non-512 ID | `CheckLoader.cs:518-519` asserts the Pawn ID's size byte is **carried, not masked**; `PayloadOf` reads only `Math.Min(descriptor.SectorSize, DiskLayout.DataBytes)` at `StxReader.cs:632-644`, so the FDC never sees a non-512 payload today |
| FDC's `Search` already knows the size | `Floppy.cs:1705-1760` returns the ID size code as `out int size` (`size = 2` default, `:1710`; `size = _drive.TrackByte(offset + 4)`, `:1760`) — `ReadSector` discards it with `out _` at `:1034` |
| FDC read is fixed at 512 | `_transferBytes = SectorTransferBytes` (514) at `:1053`; `DataCrcOk` hashes `DataBytes` = 512 at `:1849-1863`; `ReadTransfer` and `DataByteInstant`/`TransferIndex` use `DataBytes`/`512` at `:284-301`, `:493-496`, `:585`; completion is derived from `_transferBytes` at `:1063-1074` |
| write path already sizes | `Floppy.cs:1189` computes `dataBytes = 128 << Math.Min(size, 7)` and `:1211` names `MediaFeature.LongSector` for `> DataBytes`; this is the model's existing size vocabulary, not a new rule |
| witness gap | `CheckFdc.ReadSector` builds a 9 × 614 synthetic track of 512-byte sectors (`CheckFdc.cs:46-60, 88-147`); `CheckLoader` checks only the loader's ID bytes, never a 128/1024-byte read through `Floppy` |
| oracle references | Steem `disk_stx.cpp:123` sets `disc.BytesPerSector = pSectorDesc[found_pos].id.nBytes()`; `:124-125` uses it in `SectorTiming`; Hatari `stx.c:1629,1650-1691` copies `SectorSize` and loops it; ticket #343 has the same lines |

### #342 — flags are tags on blocks; the FDC never reads them

| bullet | the tree today |
|---|---|
| descriptor status mapping | `StxReader.cs:72-99` turns bits 3 (CRC), 4 (RNF), 5 (deleted), 7 (fuzzy) into `BlockFlags`; `HasData => (FdcStatus & SectorFlagRnf) == 0` at `:101-103`; parsed at `:210` |
| tags are stamped by sector number | `ReadImageTrack` annotates at `StxReader.cs:481-483`; `ReadSectorTrack` at `:549-551`; `TrackAssembler.Annotate` (`TrackAssembler.cs:91-105`) ORs the flags into every block with that sector; it does not touch the bytes |
| synthetic bytes are always clean | `TrackAssembler.Synthetic` (`:80-88`) calls `DiskFormat.SyntheticTrack`/`WriteField`, which writes a valid CRC and a normal `$FB` mark for every sector; the descriptor's CRC/RNF/deleted status never reaches the track bytes. `CheckLoader.FlagsLiteral()` builds distinct sectors 2–5 for CRC/RNF/deleted/fuzzy (`CheckLoader.cs:1019-1062`) |
| FDC ignores `BlockFlags` | `Floppy.Search` (`:1699-1770`) tests ID bytes, `IdCrcOk`, data mark presence and reads `deleted` only from the mark; `ReadSector` (`:998-1080`) sets `FdcStatus.CrcError` only from `DataCrcOk` and `RecordType` only from the mark; `BlockFlags.CrcError`, `.Rnf`, `.Deleted` are never consulted there |
| fuzzy table pointer | `StxReader.BuildMask` (`:650-683`) skips `!descriptor.HasData` before `source += size` (`:664-667`); Steem advances `pFuzzyTable` for every earlier descriptor with the fuzzy bit, RNF or not (`disk_stx.cpp:118-122`) |
| simple track fuzzy bytes | parser sets `trackData = descriptors ? fuzzyStart + fuzzySize : at` (`StxReader.cs:216`) and `FuzzySize = descriptors ? (int)fuzzySize : 0` (`:226-228`), while Steem skips `pTrackDesc->fuzzyCount` before `pStxTrackData` (`disk_stx.cpp:190-193`); `ReadSimpleTrack` (`:498-522`) reads payloads from `block.TrackData` so a simple track with fuzzy bytes shifts every payload |
| oracle / ticket rule | Steem `disk_stx.cpp:133` masks `SectorFlags` to avoid FUZZY/MACRODOS bits, `:144-146` refuses RNF, `:113-116` retries an RNF duplicate; `fdc.cpp:1082` ORs `SectorFlags` into `Fdc.str`, `:1285` applies record type, `:1377-1378` handles CRC status. Hatari `FDC_ReadSector_STX` (`stx.c:1626-1631,1650-1691`) returns RNF for an RNF descriptor and returns bits 3/5 from `FDC_Status`; the two models differ in details — record the difference, do not average them. |

### #344 — duplicate IDs are conflated by sector number

| bullet | the tree today |
|---|---|
| payload placement already position-aware | `DataBlockFor` (`StxReader.cs:564-594`) matches by `descriptor.BitPosition / 8 + 43` circular distance and falls back to the first matching block; used by `ReadImageTrack` `:444` and `AttachReadTicks` `:600-624` (both #338 additions) |
| remaining keys are `IdSector` | `ReadImageTrack` annotation `:481-483`; `BuildMask` `DataFieldStart(blocks, descriptor.IdSector)` `:669-670`; `RecordSites` mirror lookup `:735`; `ReadSectorTrack` payload map `Dictionary<int, byte[]>` `:537-542` overwrites the first duplicate; `TrackAssembler.Annotate`/`DataFieldStart` `:91-105, 123-133` have no position argument |
| synthetic sector-only track | `TrackAssembler.Synthetic` lays one sector per `sector = 1..N` slot from `DiskFormat`; two descriptors with the same `IdSector` cannot both own a slot; decide a policy for sector-only duplicates (handle by descriptor position, or refuse with a named reason) rather than silently dropping a payload |
| no duplicate fixture | `FlagsLiteral` uses distinct sector numbers 1..9 (`CheckLoader.cs:1020+`); `CheckLoader` has no duplicate-ID case |
| FDC search | `Floppy.Search` (`:1699-1770`) returns the first matching ID it walks past from the head; Steem `FindID` (`disk_stx.cpp:52-87`) picks the **closest** descriptor by `bitPosition/8` and retries an RNF duplicate (`:113-116`). A duplicate-aware search row belongs in the FDC check, not only the loader. |
| oracle references | Steem `disk_stx.cpp:52-87` (`FindID`, closest position, duplicate cases named Chimera 0.79.8/Dungeon Master 0.0), `:118-122` fuzzy-table advance, `:190-193` simple `fuzzyCount` skip; Hatari `stx.c:1353-1390` (`STX_FindSector` by position is used for writes; `FDC_ReadSector_STX` at `:1606-1691`). |

## 2. The asks, in the order to take them

### A1 — #343, drive the read transfer from the ID's size code (first; smallest and independent)

- Capture `Search`'s `size` in `ReadSector` (`Floppy.cs:1034`), compute the sector's data-byte count with the
  same `128 << Math.Min(size, 7)` rule the write path uses (`:1189`); pass the count into the transfer state so
  `DataByteInstant`, `TransferIndex`, `ReadTransfer`, `DataCrcOk`'s CRC range, DRQ fall and completion all use
  the actual count instead of `DataBytes`/`SectorTransferBytes` (`:284-301, :493-496, :585, :1053, :1063-1074,
  :1849-1863`). Keep the 512 path byte-identical (`SectorTransferBytes` remains 514 when size = 2).
- The ticket's Done block is the acceptance list: 128/256/1024-byte sectors read their own bytes/CRC exactly;
  the write path's existing `size` handling is the precedent; `512` keeps the `.st` folds unchanged.
- **Witness:** add a synthetic/media track with at least one 128-byte and one 1024-byte sector, read through
  `Floppy` (not just the loader), asserting length, payload bytes, CRC acceptance/error bounds and completion.
  Put it in `CheckFdc`'s read-sector section or a new `check-stx` row if the count is pinned; state any count
  delta in the record (`check-loader` currently 93 ok, `check-fdc` PASS; keep `check-loader`'s count if it stays
  the loader-only check).
- **Cost:** `.stx` path only; no `.st` boot change expected, so colours/mono folds should stay the quoted pair.
  Measure anyway (`boot --frames 1400` colour and mono) before saying so.

### A2 — #342, consume the descriptor flags and align fuzzy pointers (second)

- Make the selected descriptor's status reach the FDC's reported status, without corrupting the bytes the
  loader's `check-loader` rows assert: CRC, RNF and deleted come from the descriptor's `FdcStatus`/block flags
  on the matched field; follow the ticket's "same duplicate/fallback rule" for an RNF duplicate (Steem
  `disk_stx.cpp:113-116`), and record the Hatari/Steem status differences you find.
- Fix the two fuzzy-table alignment rules the ticket names: `BuildMask` advances its source for every earlier
  fuzzy descriptor even when `!HasData`; simple tracks skip `fuzzyCount` before payloads (parser's
  `FuzzySize`/`TrackData` at `:216, :226-228` plus `ReadSimpleTrack` at `:498-522`). Keep the fuzzy mixer's
  machine-state-only determinism (`TheMask`, `CheckLoader.cs:646-680`).
- **Witness:** extend the `FlagsLiteral` fixture (or a sibling literal) with one CRC, one RNF, one deleted and
  one fuzzy sector, plus an RNF+fuzzy descriptor before a fuzzy sector and a simple track with nonzero
  `fuzzyCount`; read the sectors through `Floppy`, asserting status bits, usable/unusable RNF, deleted record
  type and mask alignment per Steem's pointer rule. Do not ask the model for the expected mask/status; compute
  from the fixture and the oracle table.
- **Cost:** same `.stx`-only expectation; if a fuzzy/RNF path moves a boot fold, quote both tubes and ask the
  owner under the fold-blessing procedure rather than touching `cpu-shape-check.sh`'s constants.

### A3 — #344, keep duplicates distinct through the map and the search (third; structural decision)

- Replace the remaining `IdSector`-keyed operations with descriptor-position/block-start identity: annotate the
  data block selected by `DataBlockFor` (and the nearest ID block if flags are needed on both); have
  `BuildMask`, `RecordSites` and `ReadSectorTrack`'s payload map use that block/position; give
  `TrackAssembler.Annotate`/`DataFieldStart` a position-aware overload or a block-start parameter. Keep
  `DataBlockFor`'s circular distance semantics.
- Make `Floppy.Search` choose the closest matching ID ahead of the head when duplicates exist, following
  Steem's `FindID` rule; for `ReadSectorTrack`'s synthetic layout decide and document one policy (represent two
  blocks by descriptor position, or refuse with a clear reason; never drop one silently). State the policy in
  the record and in the ticket's `Done` context.
- **Witness:** a duplicate-ID `.stx` fixture (image track preferred, two descriptors same sector ID at
  different `bitPosition`, distinct flags/read-times/mask bytes) asserted in `check-loader` and/or `check-drive`
  plus an FDC read row that picks the right duplicate; assert both descriptors survive with distinct
  flags/masks/sites. If sector-only duplicates are refused, assert the refusal reason explicitly.
- **Cost:** structural; do not fold into A1/A2 commits unless the test fixture makes it cheaper; keep the
  record's own commit and gate.

## 3. The bar to reproduce

- `origin/main` at `aa11fe0`; `python`/syntax unaffected; `scripts/validate.sh` must finish green on the
  pushed tree, with its log kept in the worktree's `runs/<stamp>/` (and the gate's `EXIT:0` line read, not
  the shell's last grep-exit).
- Existing quick readings on `aa11fe0`: `check-loader` `loader PASS` with 93 `ok` rows; `check-fdc` `fdc PASS`;
  `check-drive` `drive PASS`.
- Fold constants on the tip's `scripts/cpu-shape-check.sh`: colour `e61178aa…` / `9801f85c…`, desktop 864;
  mono `4e1e8334…` / `088a7622…`, desktop 929. These tickets are `.stx`/FDC-path only; expect no fold movement.
  If one moves, quote both trees' boots, `pops_per_frame`, and sizes, then ask the owner before editing the
  shape script — a PR that moves a pair never touches the constants.
- `scripts/validate.sh` runs both Debug and Release; build Release before running it (the script does not build
  it for you) and use a dedicated `TMPDIR` when siblings may be running.

## 4. Traps

1. **A fixture built from the format's own table proves only that the reader agrees with your reading of the
   table.** For every new `.stx` row, compute the expected bytes/status/mask from the fixture's declared fields
   and the Steem/Hatari rule independently; use `check-loader`'s literals for the container, never `StxReader`
   as the expected-value oracle.
2. **Both oracles are peers.** Steem applies whole-sector `ReadTime` and status flags; Hatari also applies the
   revision-2 timing table and returns only CRC/record-type bits from `FDC_ReadSector_STX`. Record the
   difference and name which emulator each row follows; never average them or call either authoritative.
3. **`DataBlockFor` is for a descriptor's data block, not every block carrying the sector.** `IdSector`-keyed
   annotation/mask/sites still let duplicate descriptors overwrite one another; check every use of
   `DataFieldStart`, `Annotate`, and the payload dictionary (`StxReader.cs:537-542, 669-670, 735`).
4. **`HasData` is exactly `!RNF`.** Advancing the fuzzy source only when `HasData` shifts later mask bytes; the
   simple-track parser currently zeroes `FuzzySize` and points `TrackData` at `at` (`StxReader.cs:216, 226-228`),
   so `ReadSimpleTrack` cannot see the skipped fuzzy bytes until both are fixed.
5. **`Floppy`'s transfer arithmetic is hard-coded to 512 in several independent places** — `DataBytes` in
   `DataByteInstant`, `TransferIndex`, `ReadTransfer`, `DataCrcOk`, completion and the DRQ/served bound. A fix
   that changes only `_transferBytes` passes a lenient length row and still hashes/steals 512 bytes; grep every
   `DataBytes` use in `Floppy.cs` before editing.
6. **The write path already has the size rule.** `Floppy.cs:1189` (`128 << Math.Min(size, 7)`) and `:1211`
   (`LongSector`) are the model's vocabulary; don't invent a second formula. The write path's CRC marks are not
   the read path's status flags (`CrcError` on `BlockFlags` is from the container; `DataCrcOk` is the bytes).
7. **Do not put copyrighted disk images in the tree.** Real-image checks go through
   `scripts/check-real-images.sh <scratch-cache>`, which compares `.st/.msa/.dim` byte-for-byte with Hatari's
   oracle and only prints reports for `.stx/.stt` (no sector-image oracle). `TheST.Machine` must never see
   `System.IO` or a path (ADR 0016); fixtures live in the harness or emulator tests.
8. **Don't silently edit pinned check counts or `scripts/validate.sh` mid-run.** If a new check file is added,
   register its `case` in `Program.cs`, its usage line and its `validate.sh` row; count its printed `ok` rows
   after the last edit. During a gate run, don't edit the script or the tree.

## 5. Reading list

- **#343**, **#342**, **#344** ticket bodies (their Done blocks are the acceptance lists) and #338's
  after-record (`docs/handoffs/the-st-338-after-stx-readtime.md`, §"Other defects").
- `design/disk-loader.md` §5.4/§7 (the `.stx` record, flag mapping, `ID_Size` "carried, not masked", fuzzy mask),
  §6 (refusals: flag, never repair), §9 (how to prove a reader).
- `src/TheST.Emulator/Media/StxReader.cs` (Descriptor `:59-103`, parser `:150-230`, `ReadImageTrack` `:396-493`,
  `ReadSimpleTrack` `:498-522`, `ReadSectorTrack` `:524-555`, `DataBlockFor` `:564-594`, `AttachReadTicks`
  `:600-624`, `PayloadOf` `:632-644`, `BuildMask` `:650-694`, `RecordSites` `:711-748`).
- `src/TheST.Emulator/Media/TrackAssembler.cs` (`Annotate` `:91-105`, `DataFieldStart` `:123-133`),
  `StxWriter.cs` (round-trip writer; no duplicate case), `DiskFormat.WriteField`/`SyntheticTrack`.
- `src/TheST.Machine/Chips/Floppy.cs` (`ReadSector` `:998-1080`, `Search` `:1699-1770`, `DataCrcOk` `:1849-1863`,
  `DataBytes` `:102`, `ReadTransfer`/`TransferIndex` `:284-301, :480-496`), `DiskDrive.cs` (`TrackByte` `:444`,
  `CurrentTrack`, `WriteSector`), `DiskMedia.cs` (`BlockFlags` `:328-341`, `Block` `:344-353`, `TrackMap`
  `:382+`, `ReplaceTrack` `:656-680`).
- `tools/validation-harness/CheckLoader.cs` (`StxImage` `:466-563`, `FlagsLiteral` `:1019-1062`, `TheMask`
  `:646-680`, `StxFile` helper `:1074+`); `CheckFdc.cs` (`ReadSector` `:88-147`); `CheckDrive.cs`;
  `CheckLoader` line/flag constants.
- Oracles in the shared tree only: `steemsse-V4.2.0_R10/steem/disk_stx.cpp` (`FindID` `:52-87`, `GetSector`
  `:91-175`, `LoadTrack` `:190-217`), `steem/fdc.cpp` (`SectorFlags` use `:1082, :1285, :1377-1378`);
  `hatari/src/floppies/stx.c` (`STX_FindSector` `:1353-1390`, `FDC_ReadSector_STX` `:1606-1691`).
- `scripts/check-real-images.sh`, `tools/image-oracle/oracle.c`, and the skill note
  `the-st-virtual-chips/references/disk-image-formats.md` §§5–9.

## 6. What "done" reads like

- A1, A2 and A3 each have their own fixture and FDC-consumer assertion; every new row was seen red on
  `aa11fe0` (or on the parent of its slice) and green on the branch; the existing `check-loader` 93 rows stay
  green with any stated delta; `scripts/validate.sh` has a recorded green stamp.
- The suite answer above is recorded in the sitting's note/ticket comment: a descriptor matrix, not a blanket
  oracle-derived suite; `.st/.msa/.dim` stay on `check-real-images.sh`'s byte-identical witness; `.stx/.stt` stay
  on fixtures + semantic witnesses.
- Every ticket's own last comment names the commit(s), the check rows and the gate stamp; the brief's header
  sha and the PR body name the graded tree. No fold blessing is owed unless a measured boot fold moves — in
  which case both tubes' pairs and the owner's word are quoted before `scripts/cpu-shape-check.sh` changes.
