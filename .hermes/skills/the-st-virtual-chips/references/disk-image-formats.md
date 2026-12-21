# Disk images: what a loader may synthesise, and the geometry it lays down

For an image-loader or format-reader ticket in `TheST.Emulator` (the five readers: `.st`, `.msa`,
`.dim`, `.stx`, `.stt`; flux deferred). Every constant here was read out of the vendored readers, not
from memory or from the repo's own study — cite the file:line in the design and the resolution comment.

## 1. The rule that settles every geometry dispute

**The medium is the file; the boot sector is a claim about the medium.** A headerless `.st`'s geometry
comes from its byte count, a header format's from its header, a per-track format's from its
per-track descriptors — and the BPB is *data* handed onward (with the volume label and the root
directory) to whatever judges the filesystem. A BPB that disagrees is recorded as a flag, never used
to reshape the disk: cracked and protected disks carry deliberately damaged ones, and rewrapping the
medium around the guest's own bad claim is a bug the emulator inherits.

**Owner ruling for `.dim` (compatibility over purity):** `.dim` is the exception — the 32-byte header is
validated for magic `$4242` and the `used sectors` byte `$03 == 0`, then stripped; geometry comes from
the **body/BPB** like Hatari and Steem. Prefer a valid exact body BPB (bytes/sector 512, total sectors ==
body/512, sides 1..2, spt with a layout row), else the `.st` size table, else Steem's guess loop
(`total = body/512`, sides from `total < 1100 ? 1 : 2`, search `t = 75..85`, `s = 8..13` for
`(t+1)*s*sides == total`); a body that still matches nothing is refused with a named reason. Do not let
the header's sides/spt/first/last/$0D density shape the medium, and do not silently drop trailing body
bytes. (The old header-authority sentence belongs to `.st`/`.msa` only.)

The vendored oracle already behaves this way — `hatari/src/floppy.c`, `Floppy_FindDiskDetails` +
`Floppy_DoubleCheckFormat`: the BPB is used only when its total-sector count equals `filesize/512`,
side ∈ 1..2 and spt ∈ 1..48; otherwise the size wins, sides = 1 below 500 KB else 2, and spt comes
from a table of 80–84 tracks × 9/10/11/12. Its own comment names a demo whose BPB is wrong.

Consequence to write down rather than rediscover: the size table is a **list of rows** (tracks × side
... spt → bytes), entered so two rows cannot match one size, and a size that matches none is a load
error with a named reason — not a guess.

## 2. The synthetic layout is a table, and each row sums to the revolution

A sector image carries no gaps, so the loader lays them down from a table keyed by **sectors per
track**. `steemsse/steem/disk_stw.cpp` (`STtoSTW`, sector image → byte track) with the geometry in
`floppy_disk.cpp` (`PostIndexGap()`, `PreDataGap()`, `PostDataGap()`, `PreIndexGap()`,
`RecordLength()`):

| spt | bytes/sector | index gap | post-data gap | pre-ID lock-up | interleave |
|---|---|---|---|---|---|
| 9 | 614 | 60 | 40 | 12 | none (1..9) |
| 10 | 614 | 22 | 40 | 12 | none (1..10) |
| 11 | 566 | 10 | 1 (`$FF`, no `$4E`) | 3 | 6 — `1 7 2 8 3 9 4 10 5 11 6` |
| 20 / 22 (HD) | 614 / 566 | 22 / 10 | 40 / 1 | 12 / 3 | none / 6 |

- **Every row is closed set arithmetic**: `index + spt × bytes + tail = track length`. Steem's rows
  sum to its 6 256-byte track; ours must sum to ours, so the tail gap absorbs the difference and the
  sector geometry never moves.
- **The 11-sector case is why the table exists.** The index gap *plus* eleven 614-byte sectors is
  6 814 in a 6 250-byte revolution (`60 + 11 × 614`; the sectors alone are 6 754 — the figure is
  usually quoted with the gap included and the arithmetic then reads wrong); the 566-byte sector
  (3-byte lock-up, a single `$FF` post-data, no `$4E`) is what real 880 KB formatters laid down. `hatari/src/fdc.c` (`FDC_ReadTrack_ST` + `includes/fdc.h`'s GAP1..GAP4)
  has **no such case** — one 614-byte layout for every spt — so eleven sectors emit a stream longer
  than the revolution the FDC times: that is the counter-example to "one layout for everything", not
  a precedent.
- **HD changes the track length, not the sector**: 18 spt at 614 + a 60-byte index gap fits 12 500
  bytes (tail 1 388).
- **The interleave is a property of the format, not a guess about the file.** For exactly one spt the
  physical order is skewed (Steem's `DISK_11SEC_INTERLEAVE` = 6, applied in `STtoSTW` and in the ID
  list it synthesises); the file's logical order stays 1..N, and the FDC searches by ID so nothing
  but a Read Track or a timing measurement can tell.
- Mark every synthesised track `gaps: synthetic`. A gap check passes on a real disk and fails on a
  synthesised one, and without the flag that failure reads as an emulator bug.

**When an owner answers a question with "option N — look at what X and Y do", the constant table is
the deliverable**: each value cites its file and line in the rulings file, the design doc quotes the
row it builds from, and the numbers are never re-derived from the repo's own study without checking
the reader (a study can be right about a field and wrong about a count).

## 3. Two placements for a `.stx`, and what each may claim

`steemsse/steem/disk_stx.cpp` (`TImageSTX::FindID`) decides it by whether the track carries an image:

- **track image present** → the image's bytes *are* the track (`gaps: as-dumped`, everything
  `from-image`), but the **descriptor is the authority for where a sector is and what it holds**: a real
  producer's images are not byte-aligned MFM, so a scan for `A1 A1 A1` can find no field at all while
  `bitPosition` still tiles the layout exactly. Read the payload from `trackData + dataOffset` (Hatari's
  rule — it never scans an image) and place a field the image hides at `bitPosition/8 − 16`, flagged.
  This is the one place a byte-level model writes into a preserved image.
- **sector-only track** → the position is `PostIndexGap() + RecordLength() × i`, i.e. **the same
  per-spt table** as a sector image, with `spt = the track descriptor's sectorCount`. Gaps are
  `synthetic`; the IDs, the CRC/RNF/deleted status, the fuzzy mask, the sector sizes and the track
  length stay `from-image`.

A track image is what the controller's *Read Track* returns, so a sector-only `.stx` is a sector image
with better metadata, not a worse track image.

## 4. The fuzzy mask belongs on the media, and its mixer must be deterministic

A preserved `.stx` carries one mask byte per fuzzy sector byte (mask bit 1 = stable; the reader returns
`(data & mask) | (value & ~mask)`). The Machine's media holds bytes plus a `Fuzzy` *flag*, which is a
view colour and not a value — so a title that re-reads a sector to compare answers reads as clean
unless the mask reaches the byte the FDC fetches.

Put the mask on the track map (nullable; null for every synthesised track and every sector image) and
mix it at read time from **machine state only** — the byte's read ordinal, the media version, the
offset. Five reads then give five values while two runs of the same schedule stay byte-identical,
which is what G1/G2 require: an unseeded `Random` or a wall clock in the read path breaks the digest
contract that the whole gate rests on.

## 5. Timing is a real input; the status fields must reach the FDC too

A `.stx` carries a whole-sector `ReadTime` and a revision-2 table of two big-endian bytes per 16 bytes
of the sector.

- **Whole-sector `ReadTime` is applied by both vendored oracles.** Steem SSE stores `SectorTiming` in
  `steem/disk_stx.cpp:124-125` and uses it in `steem/fdc.cpp:1468`; Hatari applies it per data byte in
  `floppies/stx.c:1645-1684`. Hatari ALSO applies the revision-2 per-16-byte table (`Timing = timing *
  32 + 28`, interpolated per byte); Steem ignores only that table.
- **The model applies whole-sector `ReadTime`**: `Block.ReadTicks = ReadTime × 32` on the Data block
  matched by descriptor `bitPosition`, not by file offset; `Floppy` stretches the data bytes'
  `DataByteInstant`, `TransferIndex`, DRQ fall and completion over the declared span while CRC bytes
  and the 24 µs completion keep the part clock; zero means the track cadence. A sector write resets
  only the written sector's declared time (carry `ReadTicks` for untouched blocks, clear it for written
  blocks). Witness both the loader carrier (image and sector-only shapes, zero stays zero) and the FDC
  span/bytes/end.
- **Revision-2 timing is applied like Hatari (owner ruling: fidelity/compatibility — implement it, do not
  defer it).** The timing record is at the record's end: `TimingFlags` (u16 LE; real files use 5) +
  `TimingSize` (u16 LE; the whole record including the 4-byte header) + two big-endian bytes per 16 data
  bytes for each descriptor with data and the `VariableTime` flag (bit 0) in descriptor order. Its offset is
  `max(trackData + max(DataOffset + SectorSize), afterTrackImage)` — using `DataOffset` alone on an image
  track lands too early. Hatari `stx.c:1664-1684` applies per byte: for each 16-byte block `T = value * 32
  + 28` FDC cycles at 8 MHz (= machine ticks ×4), `cur = T*(k+1)/16`, byte cycles `= rint(cur - prev)`
  (nearest-even), `prev` reset per block; the table overrides whole-sector `ReadTime`, CRC bytes and the
  24 µs completion keep the part clock. A sector write clears the written sector's table (and `ReadTicks`),
  untouched blocks keep it; the writer emits the record (revision 2) and the fuzzy mask (which sits between
  descriptors and track data, with payload `dataOffset` still relative to the track-data start after it).
  The table lives on `Block.Timing` (raw file units) with `BlockFlags.VariableTime`; adding a `BlockFlags`
  member also means updating the Emulator view's `TrackBlockFlags` mirror and `DriveViewProjection` (see
  `references/host-view.md`), or `check-view` fails its two-sided enum row.

**Descriptor wiring as it stands (verify against the tree before calling a row open):**

| descriptor field | how the model applies it | oracle differences to record |
|---|---|---|
| `FDC_Status` CRC / RNF / deleted (bits 3, 4, 5) | `IDiskDrive.FlagsAt(offset)` carries the matched ID/data block's flags to the FDC (`DiskDrive` by block containing the offset; `DriveBank` forwards it). `Search` composes flags at the IDAM and data mark, skips RNF+CRC together as an invalid ID, skips an RNF descriptor and walks for another duplicate; `ReadSector` ORs descriptor `CrcError`/`Deleted` into CRC ERROR / RECORD TYPE without changing bytes. | Steem ORs `SectorFlags` at completion (`fdc.cpp:1082`, RT at `:1285`); Hatari returns bits 3/5 from `FDC_ReadSector_STX` (`stx.c:1691`). Steem retries past an RNF duplicate (`disk_stx.cpp:113-116`), Hatari returns RNF on the nearest (`stx.c:1626-1627`). Steem ends an RNF after `FLOPPY_IRQ_ONESEC` = 1 s (`fdc.cpp:685-686`), Hatari completes immediately (`fdc.c:3357-3363`); the model keeps the WD1772's 4-revolution search window (same bound as a missing ID). Both skip RNF+CRC together as invalid (`disk_stx.cpp:72`, `stx.c:1528-1532`). |
| `ID_Size` (128/256/512/1024) | `Search`'s size drives `ReadSector`: `dataBytes = 128 << Math.Min(size, 7)`; `_transferDataBytes` feeds `DataByteInstant`, `TransferIndex`, `Transfer`/`WriteTransfer`, the DRQ/LOST bound, `DataCrcOk(dataMark, dataBytes)`, the data-field sweep and completion. 512 still transfers 514 bytes; the write path keeps its existing `size` rule. | Steem `BytesPerSector = id.nBytes()` (`disk_stx.cpp:123`); Hatari loops `SectorSize` (`stx.c:1629,1650-1684`). **Trap:** changing only `_transferBytes` passes a lenient length row while cadence/CRC/status still use 512 — grep every `DataBytes` use in `Floppy.cs`. |
| duplicate sector IDs | `TrackAssembler.Annotate` takes the chosen ID and data block starts; `StxReader` selects each descriptor's own IDAM (`IdBlockFor`, nearest `bitPosition/8 − 1`) and data block (`DataBlockFor`, nearest `bitPosition/8 + 43`) by circular distance; `BuildMask`, `AttachReadTicks` and `RecordSites` use that data block, so flags/mask/ReadTicks/mirror stay per descriptor. `Floppy.Search` walks from the head and takes the nearest matching ID ahead. | Steem `FindID` picks the closest descriptor by `bitPosition/8` (`disk_stx.cpp:53-88`), descriptor-position identity (Chimera/Dungeon Master); Hatari uses position for writes and the next sector for reads (`stx.c:1353-1390`). **Policy:** sector-only tracks have one slot per sector number, so repeated descriptors there are refused with a named reason; image-track duplicates are representable and kept distinct. |
| fuzzy table pointer | `BuildMask` advances its source by `SectorSize` for every fuzzy descriptor, RNF or not; it writes mask bytes only where `HasData && IdSector > 0`, copying `min(size, track room, file room)` (no 512 cap). | Steem advances per descriptor with the fuzzy bit (`disk_stx.cpp:118-122`). |
| simple track + `fuzzyCount` | Parser sets `TrackData = fuzzyStart + fuzzySize` and `FuzzySize = fuzzySize` for simple tracks too, so `ReadSimpleTrack` skips `fuzzyCount` bytes before its payloads. | Steem `LoadTrack` skips `fuzzyCount` before `pStxTrackData` on every track (`disk_stx.cpp:190-193`). |

A clean read on a title whose descriptors have only `size = 2` and no status flags proves nothing about
the rows above; audit descriptors against the vendored reader and add one fixture per mechanism. Put
the descriptor matrix in its own `check-stx` (case + usage line + `validate.sh` row) rather than growing
`check-loader`'s pinned count; drive it through the real `DiskDrive`/`DiskMedia`/`Floppy`, compute every
expected byte/CRC/mask/instant from the fixture's declared fields, and run the same check against the
parent tree to see the new assertions go red. Two fixture traps: a fuzzy sector read through `Floppy`
hashes mixed bytes on each `TrackByte` call, so the FDC CRC naturally errors — assert the stable masked
bits and record type, not a clean CRC; and `StxReader.Read(bytes)` is internal-visible to the harness,
so loader-level assertions of duplicate map blocks/ReadTicks/masks/`ImageBuild.Sites` can inspect it
directly. In fixtures, `bitPosition/8` is the byte after `$FE` (IDAM at `−1`, data mark at `+43`), and a
sector-only descriptor's `dataOffset` is relative to `TrackData` (after descriptors and fuzzy table).

## 6. Refusals

Refuse only structural impossibilities — a bad magic, a truncated file, an RLE run past the track, a
header whose geometry matches no legal row, a track record longer than the track it claims. Everything
else loads *and is flagged*: a bad CRC, a record-not-found sector, a duplicate ID on a track image, a 247, a fuzzy mask.
The loader never repairs a preserved track (no recomputed CRC over a bad one, no renumbering), because
the flag is the model's honesty and the repair is the model's false claim. A sector-only `.stx` whose
descriptors repeat a sector ID is the one duplicate-ID refusal: the synthetic layout has one slot per
sector number and cannot carry both fields, so it throws with that reason rather than silently dropping
a payload; image-track duplicates stay flagged and distinct.

## 7. What the real images taught the reader

Fifteen published images were loaded with a scratch cache outside the tree (`scripts/check-real-images.sh`)
and compared with Hatari's own readers (`tools/image-oracle/oracle.c`, a standalone transcription of
`MSA_UnCompress` / `DIM_ReadDisk` / the `.st` identity). `.st`, `.msa` and `.dim` decode
**byte-identical**; the `.stx` files (The Pawn 2.1, Dungeon Master, Captain Blood 1–2, Pang, Theme
Park Mystery, Turrican) produced five findings this note must carry, because the prose above assumes
them away:

- **A `.stx` track image is not byte-aligned MFM.** Five of the eight files carry `$14 A1 A1` where a
  reader wants `A1 A1 A1`, so a scan for three sync bytes finds *no field at all*, while every
  descriptor's `bitPosition` still tiles the standard layout exactly (146, 760, 1 374 …). Hatari never
  meets it — it reads `trackData + dataOffset`, never the image. Treat the descriptor as the authority
  for where a sector is and what it holds; place a hidden field at `bitPosition/8 − 16` and flag it.
  This is the one place a byte-level model synthesises into a preserved image.
- **Flag bit 0 clear = a "simple" track**: `SectorsCount × 512` and no descriptors
  (`STX_BuildSectorsSimple`), sector numbers 1..N. Dungeon Master is 79 of them.
- **A blank track (0 sectors, no image) loads, flagged** — the media represents it by having no map.
  Refusing it refuses disks that work (Pang has four).
- **The file header is `RSY\0`, version, tool, reserved, then *byte 10* = track count and *byte 11* =
  revision** — and a revision is not always 0 or 2 (Dungeon Master `$CC`, tool `$CCCC`).
- **`MFMSize` is not a density** (6 293 bytes and DD); the HD flag follows the sector count, and a
  `.stx`/`.stt` may carry extra tracks the filesystem does not use, so its BPB total need only *fit*
  the medium where a `.st`'s must *equal* the file's sector count.
- **Theme Park Mystery's track 2 side 0 has 12 descriptors but only 10 placed sectors**: the last two are
  the overlapping end-of-track sectors (their ID sync is 2 bytes), so no `Data` block matches their
  `VariableTime` descriptors and the parsed timing table attaches to no block even though the load flag says
  `timing: … applied`. Do not claim the real-file probe as timing evidence for that title; the exact evidence
  is the synthetic `stx-rev2-timing` / writer fixture and the cadence rows.

And two readings to check before quoting: the Pawn's first ID CRC is the bytes `CA 6F`, which
`STX_BuildStruct` reads big-endian as `$CA6F` — the CRC-16 of `A1 A1 A1 FE 00 00 01 02` (a study that
reports `0x6FCA` read the two bytes the other way); and a `.stx` root directory is a real semantic
witness — `BLOOD_H`, `SWOOSH.IMG`, `THE_PAWN.TOS` cannot come out of a wrong track/side/sector mapping.

## 8. What the loader hands the Machine

Per track: the bytes, the block description read off those bytes, the version, the optional fuzzy mask,
and the per-block cadence. Per disk: the geometry (tracks, sides, spt, length, `MaxTrack`,
`BeyondDocumentedDrive`, HD, blank, write-protected) and the provenance record (`gaps`, `fdc-status`,
`fuzzy`, `timing`, `geometry`, `provenance`). Nothing in that list may be a host fact: the path, the
stream and the file handle stay in the loader, and the Machine never learns that a file exists.

## 9. How to prove a reader

1. **Fetch into a scratch cache outside the tree** — never the repo: a disk image is copyrighted and the
   licence position commits none. `scripts/check-real-images.sh <dir>` is the driver; it builds the oracle
   at run time and writes its reports under `runs/` (gitignored).
2. **Pick the files for the hard cases, not the popular ones**: the title a vendored comment names for a
   layout quirk, the demo a comment calls a wrongly-imaged boot sector, one medium per sector count, a
   protected title per class. A dozen files pays for itself; the awkward ones are what pay off.
3. **Compile the oracle from its own sources.** `tools/image-oracle/oracle.c` transcribes Hatari's
   `MSA_UnCompress`, `DIM_ReadDisk`'s strip and the `.st` identity; the binary is built into the scratch
   directory and never committed. Its independence is the point — your reader and its reader share no line.
4. **Compare the decoded sector image, whole.** `image-report --st-out` against the oracle's output and
   `cmp`; not a header field, not a geometry summary, the entire medium.
5. **For a format with no sector-image oracle** (`.stx`, `.stt` — the emulator's FDC reads the descriptors
   and never the stream), use a semantic witness no wrong mapping can produce: the root directory's
   filenames, a program's load address, a checksum the guest itself verifies. `image-report` prints the
   root for exactly this reason.
6. **When a real file contradicts the prose, the file wins** — correct the design in a dated block *and*
   the sentence here that misled (§3 was wrong about image tracks until a real one was read), and mark the
   correction with what a literal-built check could not have seen. A check assembled from the format's own
   field table is green through every offset error it shares with its author.
7. **Do not build a "complete" format-conformance suite by copying both emulators as goldens.** Steem SSE
   and Hatari are peers that disagree on `.stx` details (the revision-2 timing table, status-bit handling),
   so a suite derived from both would encode the disagreement. Keep `.st`/`.msa`/`.dim` on the
   byte-identical Hatari oracle (`scripts/check-real-images.sh`) and `.stx`/`.stt` on per-mechanism
   descriptor fixtures plus FDC read rows plus semantic witnesses; add one fixture per field or defect,
   record where the oracles disagree, and leave flux formats out.

## 10. Auditing readers and writers against both oracles

When the question is "where does our format support diverge from Hatari and Steem, and which side should
win?" rather than "build the loader," use a **matrix audit** in a throwaway worktree; change no product
code until the owner rules. The committed instrument is `tools/disk-format-audit/` on `main`
(`run_suite.py`, `oracles.py`, `Probe/`, generated fixtures/out gitignored; its prose report is
`docs/disk-format-oracle-audit.md`): build the Probe Debug, then `python3 tools/disk-format-audit/run_suite.py`
for the 65-reader/21-writer matrix; the compiled `tools/image-oracle/oracle.c` binary is built into its `out/`.
Re-run it on the merged tip before writing any successor brief — a sibling landing can change probe counts
(e.g. RNF blocks) without fixing the writer.

1. **Probe the product assembly, not a copy of its code.** A small console project referencing
   `TheST.Emulator` loads each fixture and prints a compact report (geometry, flags, track/block hashes,
   payload digest). Transcribe each oracle reader/writer independently (`oracles.py` or a standalone C
   binary) with `file:line` docstrings — never call emulator code, and never share a parser with ours.
2. **One fixture per boundary, one row per fixture with three columns** (`ours`, Hatari, Steem): refusal and
   reason, loaded geometry/flags, decoded-medium `sha256`/byte equality, semantic witnesses. Generate the
   matrix programmatically and write `results.json` plus a prose `REPORT.md`; strip embedded decoded bytes to
   digests before serialising or the JSON grows to hundreds of MB.
3. **Writers are audited by re-decoding their output with the oracle readers**, not by checking lengths:
   compare unaffected bytes, header preservation, source-file immutability where writes are copy-on-write,
   and round-trip of six or more real `.stx` files (tracks equal is not enough — check `ReadTicks`, fuzzy
   masks, status flags, revision and provenance flags). Patch a probe that bypasses the drive's write path
   to mirror `DiskDrive.WriteSector`'s window replacement instead of replacing a payload sub-range.
4. **File one ticket per distinct defect or ruling**, not per matrix row; group every format's identical
   cause under one ticket (e.g. "12-spt admission" once, not per container). Label the recommendation
   (follow oracle / keep ours / owner question) and cite both oracles' lines plus our file:line. Note in the
   report which rows are deliberate divergences and why, so the next reader does not re-litigate them.
5. **Keep the matrix out of the gate** until a ruling lands: it is an audit instrument whose expected
   values are two disagreeing oracles, not a conformance test. Generated fixtures and results stay
   gitignored; the three-column report and ticket bodies are the committed output.

### Format traps the matrix exposed

- **`.stt` sector descriptors are 10 bytes, not 12**: six ID bytes (track, side, sector, size) followed by
  two `WORD`s (offset +6, length +8), matching Steem's `GetIDFields`/`SeekSector`. A 12-byte stride is
  self-consistent with STT literals built at the same stride and therefore hides the defect; parse real
  `.stt` files or an independently transcribed table. **Follow Steem for the sector section**: list order
  is slot order (no 11-sector interleave), each descriptor keeps its own ID track/side/sector/size code,
  CRC bytes, payload offset and `Length` (variable sizes; Steem sets `BytesPerSector = SectorLen`), and
  sites/store patches must use the descriptor length rather than 512. A track number in the ID that differs
  from the record's must stay different (the search will not serve it on the wrong track).
- **A partial `.msa` starts at `FirstTrack > 0`.** A writer looping `0..TrackCount-1` throws "the media
  carries no sector to write back" (`TrackCount` is a count, not `last+1`, and `FirstTrack` lives in
  `ImageGeometry`, not `DiskMedia`); encode from the media's present-track range and preserve first/last in
  the header (owner ruled preserve `FirstTrack` rather than shift). `MediaStore.WriteSector` on `.msa` marks
  dirty without a site, so the flush path is the same encoder.
- **`.msa` RLE boundaries are not symmetric across emulators**: Hatari clamps an overrunning run, Steem
  refuses the file, and our explicit refusal is defensible because clamping silently fills zeros. Stored
  track lengths above `spt × 512` can still decode correctly (our walker and Hatari agree byte-for-byte) even
  when Steem rejects them — compare the decoded medium, not the stored length.
- **`.dim` body bytes past the header's declared geometry** (`tracks × sides × spt × 512`) are silently
  dropped if only the header geometry is read. **Owner ruled body/BPB geometry like Hatari/Steem** (see §1):
  a header saying 1 side over a 2-side body must load the full `80×2×9` body; a body BPB with spt 10 over a
  720k file is `72×2×10`; a 78-track/702-sector body with an invalid BPB loads as `78×1×9` from track 0
  (Steem's guess). The header is validated for magic and `$03 == 0` only; never silently drop bytes.
- **`.stx` writers must carry every descriptor field the reader preserves**: whole-sector `ReadTime`
  (`ReadTicks/32`), the fuzzy mask bytes and `fuzzyCount` (total bytes, including stable fillers for an
  RNF+fuzzy descriptor whose slice still advances a later descriptor's mask), and the RNF flag even when the
  sector has data. A fuzzy status bit with `fuzzyCount = 0` makes Hatari take mask bytes from track data and
  change the payload. **Preserve simple tracks as simple**: carry the shape on the track map (set only by
  `ReadSimpleTrack`), emit flag bit 0 and bit 6 clear, `sectorCount=N`, body `N×512` payloads directly (no
  descriptors, no 2-byte image-length word); sector writes must carry the shape. Compare six or more real
  `.stx` round-trips against the source, not only against each other. Use positional `DataBlockFor`/
  `IdBlockFor` lookups when duplicate IDs exist.
- **12 spt has no closed synthetic row** (`60 + 12 × 614 = 7 428 > 6 250`; even the 566 row is 6 802).
  **Owner ruled admit it for compatibility with Hatari/Steem** (Hatari recognises 80–84 × 12; Steem's guess
  loop covers 8..13): add `12` to `SectorCounts` and a `DiskFormat.Of` row `(12, 614, 60, 7 428)` with
  tail 0, flagged as a non-closing compatibility row — never a 6 250-byte row, whose negative tail makes
  slot 11 at `60 + 11×614 = 6 814` index past the buffer. Update geometry `TrackLength` on simple/sector-only
  `.stx` and STT synthetic maps to follow the row/map, not a stale `MfmSize`/raw-only length.
- **A raw-track write to a preserved image is copy-on-write**: `MediaStore` creates a new `.stx` and its own
  `.wpt` sidecar rather than editing the source in place. An audit probe that calls `Media.Replace`
  directly is measuring a different path than the drive.

