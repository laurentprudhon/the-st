# The image loader — identification, geometry, the five readers, and what pass 1 is handed

STATUS: **design (v1)** — 2026-11-29, ticket
[#67](https://github.com/laurentprudhon/the-st/issues/67). Every **Ruled** block is the owner's, quoted from
that ticket's sittings (`/opt/data/handoffs/67-rulings.md`); the arithmetic is mine and labelled
`derived`, `counted` (counted in a file or a table) or `read` (taken from a vendored implementation with
its symbol named). The build is
[#123](https://github.com/laurentprudhon/the-st/issues/123); the machine half it feeds is
[`design/disk-path.md`](disk-path.md) §2 and [`design/disk-drive-model.md`](disk-drive-model.md) §2–§3.

## 1. What it is, and what it is not

The loader is the one component in the product that opens a file. ADR 0016 puts it in
`TheST.Emulator` (a host concern, `net11.0`, no window, no dialog), and
[`design/disk-drive-model.md`](disk-drive-model.md) §6 leaves the renderer and the machine on either side:
the loader turns **bytes in a container** into **the media the machine sees** — a `DiskMedia` whose tracks
are `TrackMap`s of the described byte stream, and a `MediaDescriptor` that says what the medium is.

**One teachable rule: the container is identified by its structure, never by its extension, and the medium
is described by the container, never by the guest's boot sector.** The first half is `research/`
§6's finding (an extension is not a format); the second is §3's ruling. Everything else in this document
follows from the two.

Not this document's:

- **the flux containers** (`.ipf`, `.scp`, `.hfe`) — a declared defer with its reversal condition in
  `design/disk-path.md` §1;
- **the file dialogs, the recent-files list and the read-only/permission UX** — the Windows host's (#12);
- **the copy-protection classification of a file** — #127's, though §6.1 below is what it reads;
- **the host-side consequences of a load** (mounting, ejecting, the tab's menu item) — #12 again.

## 2. Identification, before anything else

`read` The five magics and where they sit, from the vendored readers: `.msa` `$0E 0F` big-endian at 0
(`hatari/src/floppies/msa.c:130`); `.dim` `$42 42` at 0 with a 32-byte header
(`floppies/dim.c:74`); `.stx` `"RSY\0"` at 0 with `version` = 3 (`floppies/stx.c:341`); `.stt` `"STEM"` at 0
with version 1 (`steemsse-V4.2.0_R10/steem/diskman.cpp:6691`); **`.st` has no magic at all** — a
512-byte-sector dump whose only identifying fact is its length (`floppies/st.c:33`).

`derived` The identification order is therefore: a known magic wins; `"PK"` (a zip) and `"7z"` are refused
with their own reason (§6); everything else that is a multiple of 512 and matches a row of §3's table is a
`.st`; anything else is refused. The extension is a **hint** that is compared with the magic and reported,
never obeyed: a file named `.st` whose bytes start `RSY\0` loads as Pasti and is flagged
`extension: mismatched`.

`read` This is stricter than either oracle: Hatari picks the reader by extension
(`ST_FileNameIsST`, `MSA_FileNameIsMSA`, …) and then validates the magic it finds.

## 3. Geometry — the medium is the file, the boot sector is a claim

**Ruled** (owner, 2026-11-29: "*1*"): *The medium is the file; the boot sector is a claim about the
medium.* `.st` → sides from the size (under 500 KB = one side), spt from the 80–84 × {9,10,11,12,18} table,
tracks = total ÷ (spt × sides); `.msa` → its header; `.dim` → its **body/BPB** (§5.3);
`.stx`/`.stt` → their per-track declarations.
The BPB is decoded and handed to pass 1 as data, and a disagreement with the medium is **recorded as a flag,
never used to reshape the disk** — except `.dim`, which the owner ruled is read like the oracles read it.
A 360 KB file is therefore 80 tracks × 1 side × 9 sectors.

> **Ruling 2026-12-16 (#359):** the owner overruled the header-authority sentence for `.dim` —
> *"derive geometry from the body/BPB like Hatari/Steem - again we want compatibility"*. The 32-byte
> `.dim` header is validated for magic `$4242` and `used sectors` `$03 == 0` and then **stripped**;
> its sides, spt, first/last track and DD/HD bytes are not geometry and no longer shape the medium.
> The body resolves as §5.3 says: a valid exact body BPB, else the `.st` size table, else Steem's
> guess loop. `.st`'s own ruling (the BPB is a claim) is unchanged; this exception is `.dim`'s alone.

### 3.1 The `.st` table

`derived` One row per (tracks, spt, sides) whose product is the file's sector count, with sides forced by the
500 KB threshold — Hatari's rule, `read` at `hatari/src/floppy.c:772-780` (its `Floppy_DoubleCheckFormat`
also recognises 80–84 × 12, `floppy.c:797-801`):

| file bytes | sectors | tracks × sides × spt | the disk |
|---|---|---|---|
| 368 640 | 720 | 80 × 1 × 9 | 360 KB, single-sided DD |
| 409 600 | 800 | 80 × 1 × 10 | 400 KB, Dungeon Master's medium |
| 450 560 | 880 | 80 × 1 × 11 | 440 KB, single-sided 11-sector |
| 491 520 | 960 | 80 × 1 × 12 | 480 KB, single-sided 12-sector (compatibility row) |
| 737 280 | 1 440 | **80 × 2 × 9** | 720 KB, the standard DD disk |
| 819 200 | 1 600 | 80 × 2 × 10 | 800 KB |
| 901 120 | 1 760 | 80 × 2 × 11 | 880 KB |
| 983 040 | 1 920 | 80 × 2 × 12 | 960 KB, 12-sector compatibility row |
| 1 474 560 | 2 880 | 80 × 2 × 18 | 1.44 MB, HD |
| 755 712 / 771 072 / … | — | 82–84 tracks at the same products | the extra-track images |

`read` 12 sectors a track is in the table because the owner ruled it admitted for compatibility
(2026-12-16, §4): Hatari recognises 80–84 × 12 × sides and Steem's guess loop covers spt 8..13, so a
`.st` of `80 × 2 × 12 × 512 = 983 040` bytes is a 960 KB medium, not a refusal.

`derived` **The one genuine collision is 737 280 bytes**: 80 × 2 × 9 (720 KB DD) and 80 × 1 × 18 (a
single-sided HD disk) are the same size. The 500 KB threshold resolves it to the two-sided DD disk —
Hatari's answer, and the common medium by orders of magnitude. Any row whose product collides is resolved
the same way (>= 500 KB is two-sided), and the resolution is written into the load's provenance row so a
later reader can see which reading was taken rather than assuming the file was unambiguous.

`derived` The table is entered as **rows of (bytes → tracks, sides, spt)**, not as a formula, because the
reverse of a product is ambiguous and a formula would silently pick one reading. A size that matches no row
is a refusal (§6), not a guess.

### 3.2 The declared formats

| container | geometry from | `MaxTrack` | notes |
|---|---|---|---|
| `.msa` | header: spt, sides−1, first/last track | last track | a file starting at track 1 is a *partial* disk; tracks below it are absent, not blank |
| `.dim` | body: exact BPB, else `.st` size table, else Steem's guess (§5.3) | body's track count | the 32-byte header is validated (magic, `$03 == 0`), not geometry — ruled 2026-12-16 (#359) |
| `.stx` | per-track descriptors (7-bit track + side) | max(81, highest declared) | sectors, sizes and lengths are per track; 12-spt simple/sector-only tracks use the 7 428-byte compatibility row (§4) |
| `.stt` | per-track table (4-byte offset, 2-byte length) | max(81, highest declared) | `SectorsPerTrack = 0xff` in Steem's reading — variable, i.e. unknown until the track is parsed; a 12-sector section uses the compatibility row (§4) |

`derived` The 12-sector row is declared in every container: `.st` through the size table, `.msa` through
header spt 12, `.dim` through the body BPB/size/guess, `.stx` through a simple or sector-only track with 12
sectors, `.stt` through a 12-entry sector section. Each of those loads carries the named compatibility flag
(§4, §6).

`derived` `MaxTrack` and `BeyondDocumentedDrive` are `design/disk-path.md` §6's ruling (2026-11-28): 81 by
default, 83 when an image declares 82/83, the flag set with it. A `.st` can only declare them by its size
(82 × 2 × 9 = 755 712 B); `.msa`/`.dim` by their last track; `.stx`/`.stt` per track.

### 3.3 The BPB, decoded but never obeyed

`derived` The boot sector's BPB is decoded at its DOS offsets — bytes/sector `$0B`, sectors/cluster `$0D`,
reserved `$0E`, FATs `$10`, root entries `$11`, total sectors `$13`, media `$15`, sectors/FAT `$16`, spt `$18`,
heads `$1A`, hidden `$1C`, total 32-bit `$20`, drive number `$24`, signature `$26`, volume id `$27`, label
`$2B`, fs type `$36` — and compared with the medium. A disagreement is one flag (`bpb: disagrees`), and
`ImageInfo` carries the raw 512 bytes beside the decoded fields so pass 1 can report what the guest claims
without re-reading the container (§9).

`read` Hatari's rule is the same one, in code: the BPB's total-sector count is believed only when it equals
`filesize/512` and its spt and sides are in range (`floppy.c:846-856`); otherwise the size decides — and its
comment names *Eat.st* as a demo whose BPB is wrong.

## 4. The synthetic layout — a table of real formatter geometry

**Ruled** (owner, 2026-11-29: "*1, look at what hatari and steem do*"): *The sectors-per-track names the
layout; the layout is a table.* Every synthesised track carries `gaps: synthetic`.

`read` The table's source is Steem's sector-to-track converter, `steemsse-V4.2.0_R10/steem/disk_stw.cpp:397-490`
(`STtoSTW`), with its geometry in `floppy_disk.cpp:227-300` (`PostIndexGap`, `PreDataGap`, `PostDataGap`,
`PreIndexGap`, `RecordLength`). `derived` Nine, ten, eleven and eighteen close the revolution; twelve is the
flagged compatibility row:

| spt | sector | index gap | post-data gap | pre-ID lock-up | track total |
|---|---|---|---|---|---|
| 9 | 614 | 60 | 40 `$4E` | 12 `$00` | 60 + 5 526 + 664 = **6 250** |
| 10 | 614 | 22 | 40 `$4E` | 12 `$00` | 22 + 6 140 + 88 = **6 250** |
| 11 | **566** | 10 | 1 (`$FF`, no `$4E`) | **3 `$00`** | 10 + 6 226 + 14 = **6 250** |
| 12, compatibility | 614 | 60 | 40 `$4E` | 12 `$00` | 60 + 7 368 + 0 = **7 428** (does not close) |
| 18, HD | 614 | 60 | 40 `$4E` | 12 `$00` | 60 + 11 052 + 1 388 = **12 500** |

> **Ruling 2026-12-16 (#356):** the owner overruled the table's refusal of 12 spt —
> *"admit 12 spt with the Hatari/Steem heuristic - we want compatibility rather than purity on an disk
> format that is invented anyway"*. The row is Steem's defaults: `PostIndexGap` 60, `RecordLength` 614,
> `12 => Layout(12, 614, 60, 7 428)`, tail 0. It does **not** close a DD revolution: `60 + 12 × 614 =
> 7 428 > 6 250` (even Steem's 566-byte row is `10 + 12 × 566 = 6 802`), so it is a real 7 428-byte track
> rather than a 6 250-byte row with a negative tail — slot 11 sits at `60 + 11 × 614 = 6 814`, past 6 250.
> Every load whose geometry uses 12 carries the named flag (`layout: 12 sectors a track laid on 7 428
> bytes — the row does not close the 6 250-byte revolution; admitted for compatibility`), never a silent
> acceptance; `HighDensity` stays reserved for 18; the logical order stays 1..12. Geometry `TrackLength`
> follows the row/map for simple, sector-only and `.stt` synthetic tracks so it cannot contradict the
> 7 428-byte map with a stale 6 250 `MFMSize` or raw-only length.

`derived` A 614-byte sector is `12 $00 · A1A1A1 · FE · t s n len · CRC2 · 22 $4E · 12 $00 · A1A1A1 · FB · 512 ·
CRC2 · 40 $4E`; a 566-byte sector is the same field list with a 3-byte lock-up, no post-data `$4E` and a single
`$FF` byte, which is what makes eleven of them fit at all — at the recommended geometry eleven are 6 814 bytes,
and even at the datasheet's minimum gaps (12-byte lock-ups, 24-byte post-data `$4E`) a sector is 598 and eleven
are 6 578. `derived` (The study's `research/floppy-media-and-images.md` §4.3 says 570 and 6 270 for that
minimum-gap case; 570 does not reproduce from its own field list — see §11's correction note.)

`read` **Eleven sectors are physically interleaved 6**: `STtoSTW` writes the IDs in the order
`1 7 2 8 3 9 4 10 5 11 6` (`DISK_11SEC_INTERLEAVE` = 6, `headers/parameters.h:153`; its comment names **Pang**
as the title that needs it), and `TFloppyDisk::GetIDFields` does the same for its synthetic ID list
(`floppy_disk.cpp:373`). `derived` The file's logical order is 1..11, so the interleave is a property of the
**format**, not a guess about the file: 9- and 10-sector tracks are laid out in logical order, 11-sector tracks
are not.

`read` Hatari is the counter-example that keeps a one-layout rule out: `FDC_ReadTrack_ST`
(`hatari/src/fdc.c:5414-5527`) builds one 614-byte sector for every spt and pads to `FDC_GetBytesPerTrack`, so
eleven sectors emit 6 814 bytes into a 6 268-byte track — a stream longer than the revolution the controller
is timing. `derived` That is exactly the defect `design/disk-path.md` §3 and #128/#129 were written about, at
the loader's end of it: a track's bytes and a track's duration must agree.

## 5. The five readers

Common to all five: a track is produced as **bytes plus a description**, never as a sector table the machine
would have to interpret (`design/disk-path.md` §2). The block stream is `DiskLayout.Describe`'s — one pass over
the bytes for the `A1A1A1` runs and the marks — so a reader never invents an ID or a CRC it did not write.

### 5.1 `.st` — a length and nothing else

`read` (st.c, 94 lines, read in full): sectors concatenated in logical order, track-major, side-minor
(`TRACK 0 SIDE 0, TRACK 0 SIDE 1, TRACK 1 SIDE 0, …`). No header, no gaps, no IDs, no CRCs, no geometry.

`derived` The loader infers the geometry from the size (§3.1), lays every track out with §4's row for its spt,
and flags `geometry: inferred`, `gaps: synthetic`, `fdc-status: recomputed`, `fuzzy: none`, `timing: nominal`.

### 5.2 `.msa` — the same bytes, RLE-compressed

`read` Header: `$0E0F`, sectors per track, sides−1, first track, last track (5 big-endian words). Per track, a
big-endian 16-bit data length: equal to `spt × 512` means the track is stored raw; otherwise the run-length
form `$E5 <value> <count:16 BE>` (`msa.c:159-233`).

`read` Hatari validates the header (`msa.c:137-140`: magic, end track ≤ 86, start ≤ end, spt ≤ 56, sides ≤ 1,
file longer than the header) and **clamps an overrunning run to the track's length**
(`msa.c:203-208`, "Illegal run length -> corrupted disk image?"). `derived` We refuse that case instead: a
clamped run means the file's track did not decompress to `spt × 512` bytes, and the difference would be silent
zeros in a payload. Premature EOF is a refusal in both.

`derived` `geometry: declared`, `gaps: synthetic` (the reader knows the track's *length*, not its gaps),
`fdc-status: recomputed`.

### 5.3 `.dim` — a validated header, then the body's geometry

`read` A 32-byte header (`floppies/dim.c:32-46`, its own layout comment): `$4242` at 0, an auto-detected byte at
`$02`, the *all sectors / used sectors* byte at `$03`, sides−1 at `$06`, sectors per track at `$08`, starting
track at `$0A`, ending track at `$0C`, the DD/HD byte at `$0D`, and an 18-byte copy of the BPB at `$0E`. Both
oracles strip the 32 bytes: Hatari requires magic, `$03 == 0` and `$0A == 0` and then passes the body to
`Floppy_FindDiskDetails` (`floppy.c:840-860`: a valid BPB, else `Floppy_DoubleCheckFormat`); Steem requires
magic and `$03 == 0`, ignores `$0A` and every header geometry byte, reads the body BPB at `$0B/$13/$18/$1A`
and on an invalid BPB guesses the format (`diskman.cpp:6736-6762`, `6786-6840`).

> **Ruling 2026-12-16 (#359):** the owner ruled *"derive geometry from the body/BPB like Hatari/Steem -
> again we want compatibility"*. The header is **validated, not geometry**: magic `$4242` and `$03 == 0`
> are required, `$0A` no longer refuses, and sides/spt/first/last/`$0D` are ignored. The 32 bytes are
> stripped and trailing body bytes are never silently dropped.

`derived` The body's geometry, in the oracles' order:

1. a **valid exact BPB** at the body's `$0B` (bytes/sector 512), `$13` (16-bit total sectors equal to
   `body.Length / 512`), `$18` (spt with a layout row), `$1A` (heads 1..2): those are the geometry
   (72 × 2 × 10 for a 720 KB body whose BPB says 10 spt, tracks = total ÷ (spt × heads));
2. otherwise the **`.st` size table** (`DiskImageLoader.LookupSize(body.Length)`);
3. otherwise **Steem's guess**: `total = body.Length / 512`, `sides = total < 1100 ? 1 : 2`, search
   `t = 75..85` and `s = 8..13` for `(t + 1) × s × sides == total` (spt = s, tracks = total ÷ s ÷ sides);
4. otherwise a **named refusal** ("matches no BPB row, no size-table row and no Steem guess").

Tracks are laid down synthetically from track 0 with the row for `spt` (HD when `spt >= 18`); site offsets
are `32 + (track × sides + side) × spt × 512 + (sector − 1) × 512`. `geometry: declared` stays the row's
value; `partial` no longer exists for `.dim`. `used sectors` is refused with its reason (§6), and an extra-track
body is flagged like any other container.

`read` The measured shapes (2026-12-16): a header saying 1 side over a full 737 280-byte two-sided body loads
`80 × 2 × 9` with every payload (Hatari and Steem agree); a header saying 9 spt over a body BPB saying 10
loads `72 × 2 × 10`; a 78-track single-sided body with a garbage BPB loads `78 × 1 × 9` from track 0 (Steem's
guess; Hatari refuses it at `$0A` — a recorded divergence accepted in Steem's direction).

### 5.4 `.stx` — Pasti, track by track

`read` File header (16 bytes): `"RSY\0"`, version 3, imaging tool, reserved, track count, revision, reserved.
Per track (16 bytes): record size, fuzzy count, sector count, track flags, track length (`MFMSize`), track
number, record type. Per sector (16 bytes): data offset, **bit position**, read time, ID (6 bytes: track, side,
sector, size code, CRC), FDC flags, reserved. Then the fuzzy mask and the data record
(`floppies/stx.c:1000-1205`, `research/floppy-media-and-images.md` §5.2 read against it).

`derived` The mapping into the machine:

| `.stx` field | becomes |
|---|---|
| track image present (track flag bit 6, + bit 7's 4-byte sync/size header) | `gaps: as-dumped`; the track's bytes are the image, its length is the stored image size (`TrackImageSize`, Hatari's `TrackSize`) — `MFMSize` only when that field is 0; a producer may store shorter than `MFMSize` (Speedball 2: 6 227 against 6 248), which is the track's own length, not a truncation (#735) |
| no track image | `gaps: synthetic`, sectors placed by §4's row for the track's own sector count — Steem's rule, `read` at `disk_stx.cpp:53-88` (`PostIndexGap() + RecordLength() * i` when `pSectorDesc == NULL`) |
| `trackLength` | `TrackMap.Length` — a 6 283-byte track stays 6 283, and #129's cadence follows it |
| sector descriptor `bitPosition` | the sector's order in the synthesised track (and the ID's place) |
| ID's size code | `ID_Size` — 128/256/512/1024, and a non-standard value is carried, not masked |
| FDC flags bits 7 (fuzzy), 5 (deleted), 4 (RNF), 3 (CRC) | `BlockFlags.Fuzzy` / `Deleted` / `Rnf` / `CrcError`, and the controller's status is `from-image` |
| the fuzzy mask | `TrackMap.Mask` (§7) |
| `ReadTime` and the revision-2 16-byte table | `ReadTime` is carried as `ReadTicks = ReadTime × 32` on the sector's data block; both it and the revision-2 table reach the drive and are applied to the sector's data bytes (§7; #338, #360) |
| track number 82/83 | `MaxTrack`/`BeyondDocumentedDrive` (§3.2) |

**Amended 2026-12-15 (#342, #343, #344):** the descriptor now reaches the controller, not only the map.
The ID's size code drives `Floppy.ReadSector`'s payload count (`128 << (size & 3)`, corrected 2026-12-17
on #402: the WD1772 uses only the low two bits of the ID size, so `$FF` is the alias of 3 = 1024 bytes),
CRC range, byte cadence and completion — 128/256/1024 read their own bytes, and the 512 path keeps its
514-byte transfer. Non-standard marks keep their stored byte (`$FC-$FF` IDAM, `$F8-$FB` data, `$F8/$F9`
deleted) and the loader patches a present field in place rather than replacing it with a standard one.
The FDC status bits come from the matched ID/data block's descriptor flags: CRC (bit 3) ORs into the
result's CRC ERROR (Steem `fdc.cpp:1082`, Hatari `FDC_ReadSector_STX` returning bits 3/5), deleted (bit 5)
sets RECORD TYPE, and RNF (bit 4) makes the record unusable — the search keeps walking for another
duplicate, Steem's `GetSector` retry at `disk_stx.cpp:113-116` (Hatari instead returns RNF on the nearest
descriptor), and a descriptor with RNF+CRC both is skipped as an invalid ID (`disk_stx.cpp:72`,
`FDC_NextSectorID_CRC_OK_STX`). Steem ends such an RNF after a one-second timer, Hatari immediately; this
model keeps the WD1772's four-revolution search window, the same bound as a missing ID. The fuzzy table
advances by `SectorSize` for every fuzzy descriptor even when it has no data (Steem `disk_stx.cpp:118-122`),
and a simple track skips its `fuzzyCount` bytes before its payloads (`:190-193`). Duplicate IDs are kept
distinct by descriptor position: annotation, mask, `ReadTicks` and store sites select the data/ID block by
`DataBlockFor`/`IdBlockFor`, and the FDC reads the nearest matching ID ahead of the head. A sector-only
track has one slot per sector number, so repeated descriptors there are refused (see §6). `check-stx` drives
these fixtures through `Floppy`; the loader's `check-loader` rows remain green.

**Amended 2026-12-16 (#360, owner ruling: "implement revision-2 timing now"):** the revision-2
per-16-byte timing table is now **applied**, not recorded: the reader finds the timing record at
`max(TrackData + max(DataOffset + SectorSize), afterImage)` (<c>stx.c:1152-1190</c>), requires
revision 2, reads `TimingFlags` (u16 LE; real files carry 5) and `TimingSize` (u16 LE; the whole record
including its 4-byte header), then two big-endian bytes per 16 data bytes for each descriptor with
data and the `VariableTime` flag (bit 0) in descriptor order. Every read is bounded by the track
block's own record — a truncated timing record is refused with its reason. Non-revision-2 files get
Hatari's fixed `TimingDataDefault` (`stx.c:77-82`). The table reaches the matched data block
(`Block.Timing`, `BlockFlags.VariableTime`; positional #344 lookup), survives `DiskMedia.Carry`
through untouched blocks, and is cleared with `ReadTicks = 0` on a sector write. `IDiskDrive.SectorTiming`
carries it to the controller; `Floppy` applies Hatari's formula (`stx.c:1664-1684`): per 16-byte block
`T = value × 32 + 28` FDC cycles at 8 MHz (= 4 machine ticks a cycle), byte `k` takes
`rint(T × (k + 1) / 16) − prev` cycles (`prev` reset per block), in precedence over whole-sector
`ReadTime` and the track cadence; CRC bytes and the 24 µs completion keep the part clock. `StxWriter`
emits the record (`TimingFlags = 5`, `TimingSize = 4 + tableBytes`, tables in descriptor order) after
the track data, and a variable-time flag with no table gets a nominal `0x7f` row rather than a short
record. Provenance `timing: declared` now means declared and applied; the old "declared and not
applied" flag is gone.

**Amended 2026-12-21 (#494):** a placed field is laid **around the circle**. A descriptor whose ID
field sits near the image's end and whose data field crosses the index (Xenon II disk 2, track 0:
sector 1 at `bitPosition` 50 152 of a 6 295-byte image — ID at byte 6 268, data mark wrapped to
byte 17) failed the old `start + SectorBytes <= length` fit and was skipped, so the track carried no
ID for that sector and the FDC answered RNF after its four-revolution search; the loader's prompt
loop retried sector 1 forever. The reader now places any field whose span fits the track at a
circular offset (`DiskFormat.WriteFieldCircular`, the same bytes `WriteField` makes), and
`DiskLayout.Describe` attributes a data mark to the ID field ahead of it **on the circle** — a
wrapped data mark is scanned before its own ID, so the walk seeds the sector and size from the
track's last ID field, and the wrapped field keeps its descriptor's `ReadTime` and flags. On a
linear track nothing moves: its first mark is its first ID field. The unit witness is `check-stx`'s
`#494` rows (a field at byte 6 208 of 6 250, data mark at 17, read clean by the FDC); the replay
witness is Xenon II disk 1 → disk 2 at frame 3 000 leaving the prompt for the title screen.

Both placement calls pass the descriptor's `ID_Size` (masked to its two bits) as the placed field's ID
size code — not the default 512-byte code 2 — so a placed 1024-byte sector's ID reads 3 and its data
block describes 1 025 bytes (Lemmings' sectors 101–105 read 512 bytes wide and the loader looped for
ever, #702).

**Amended 2026-12-31 (#735):** a track image's payload span is the **stored image size**
(`TrackImageSize`, read from the image header at `TrackData+0` or `TrackData+2` on sync tracks), not
`MFMSize`. `MFMSize` stays the declared track length for the long-track/high-density test only; the old
`imageSize < MfmSize` refusal as "a truncated record" is dropped, and the file-bounds refusal
(`imageStart + length > file length`) stays. Speedball 2 (Pasti Original) is a valid complete dump whose
track 0 stores 6 227 bytes against 6 248 and fourteen other tracks one byte short; Hatari reads
`TrackSize = pStxTrack->TrackImageSize` and never compares it with `MFMSize` (`stx.c:1092-1104,1421`), and
reading `MFMSize` bytes would swallow the bytes after the image (a payload or the timing record).
`ParseTimings` already took the stored image size; it is unchanged. The unit witness is `check-stx`'s
`#735` rows (the 1-byte-short case asserts the map length, its last byte, the sector's last payload byte
and the revision-2 timing table parsed from the true image end; a 21-byte-short sync-header track; both
real truncations still refused).

### 5.5 `.stt` — STEEM's track container

`read` Header `"STEM"`, version 1, flags, all-track flags, track count (≤ 86), sides; then a per-track
(4-byte offset, 2-byte length) table (`diskman.cpp:6691-6731`). A track is `"TRCK"` + a data-flags word, then a
**sector section** (IDs, CRC, data offset/length) and/or a **raw section** (a byte stream)
(`diskman.cpp` §5.2 of the study, and `TFloppyDisk::GetRawTrackData`, `floppy_disk.cpp:561-600`).

`derived` Same mapping as `.stx` where the field exists; `.stt` has **no** fuzzy mask, no timing and no
per-sector FDC status, so `fuzzy: none`, `timing: nominal`, `fdc-status: recomputed` for every track — and the
loader must not synthesise the missing status from the bytes it can see (`design/disk-path.md` §6.1's "never
repair a preserved track").

**Amended 2026-12-16 (#354, #355):** a sector descriptor is **10 bytes** — track, side, sector, size code,
two CRC bytes (big-endian), 16-bit payload offset at `+6`, 16-bit payload length at `+8` — per Steem's
`floppy_disk.cpp:333-347, 499-520`. A sector-section track is no longer rebuilt as synthetic sectors 1..N:
its descriptors are laid down **in file order** (`GetIDFields`/`SeekSector`), each with its own ID track,
side, sector, size code and CRC bytes, and **its own `Length` payload bytes** (no cap at 512, no zero-pad to
512). Slot placement is the per-count row (`DiskFormat.Of(count, false)`), else Steem's default — 60-byte
post-index gap, 614-byte records, a 6 250-byte track when the fields fit and a longer one when they do not;
an 11-sector row is 566 bytes but its descriptors already carry their order, so the `SlotOrder` skew is not
applied here. A descriptor whose `Length` disagrees with its size code (128/256/512/1024 for codes 0–3) is
flagged and its payload is still written as `Length` bytes (Steem's `BytesPerSector = SectorLen` rule), never
silently truncated; a descriptor whose ID track/side differs from the record's is written with those IDs, so
the FDC's track search does not serve it on the record's track. `SectorSite.Offset/Length` carries the
descriptor length, `MediaStore` patches/syncs only `site.Length` bytes (a 256-byte site never overwrites its
neighbour), and `TrackAssembler.Payload`/`TrackMap.DataField` return the block's own payload length. The raw
section path stays byte-identical (`FromImage`), including a record that carries both sections; mixed
image/synthetic images still report `provenance: mixed`.

### 5.6 The provenance row

`derived` Every load yields the six-flag row of `design/disk-path.md` §6.1 — `gaps`, `fdc-status`, `fuzzy`,
`timing`, `geometry`, `provenance` — and this document adds no seventh. The loaders set it as §5.1–§5.5 say;
`provenance` (preserved-original / cracked / unknown) is **not** derivable from a container and is the
catalogue's (#61), arriving with the file's record if it arrives at all.

## 6. What a load refuses, and what it flags

**Ruled** (owner, 2026-11-29: "*1*"): *Refuse only what cannot be represented; flag everything else.*

`derived` **Refused**, each with a named reason the host can show:

| case | why |
|---|---|
| a magic that contradicts itself or a file shorter than the header its magic implies | the container is not the format it claims |
| `"PK"` / `"7z"` (a wrapper) | a zip is a host concern, not a medium; refused by name, not by accident |
| a `.st` whose size matches no row of §3.1 | the geometry is a guess the table cannot make |
| an `.msa` whose run overruns the track, or which ends before every track declared | silent zeros would be the alternative |
| an `.msa` whose declared geometry overruns the file | the same, one level up |
| a `.dim` whose body matches no BPB row, no size-table row and no Steem guess | the body is the geometry authority (ruled 2026-12-16, §5.3) and cannot be laid down |
| a `.dim` with the `used sectors` byte set | it needs the FAT walked; refused with that reason |
| a `.stx`/`.stt` whose track block runs past its record, whose track length is zero, or whose sector count is 0 with no track image | nothing to lay down, or a truncated record |
| a `.stx` sector-only track whose descriptors repeat a sector ID | the synthetic layout has one slot per sector number and cannot carry two descriptors with the same ID; an image-track duplicate is representable and kept distinct (#344, 2026-12-15) |

`derived` **Flagged, never refused**: bad CRC, RNF, duplicate IDs on a track image, non-512 sector sizes, deleted DAMs, a long
track (6 283), extra tracks (82/83), unknown bytes in a track image, a BPB that disagrees with the medium, an
extension that disagrees with the magic, a **partial image** (a `.msa` whose first track is above 0)
as `geometry: partial` — not `.dim`, whose header is validated and not geometry since 2026-12-16 (§5.3) — and
every load on the **12-sector compatibility row** with its named flag (§4, ruled 2026-12-16). A
`used sectors` `.dim` is the exception above because it cannot be represented, not because it is unusual. The
sector-only duplicate refusal (2026-12-15) is the same test applied to a layout with one slot per sector number,
not a reversal of the duplicate-ID ruling for track images.

`derived` The test of this rule is the corpus: every protection class in the study's §7.1 is *representable*,
so a refusal on one would refuse the titles this map exists to read. Hatari's `.st` reader validates nothing at
all and its `.stx` reader fails only on structural overruns — the same shape, less discipline about the sizes.

## 7. The fuzzy mask, and the timing

**Ruled** (owner, 2026-11-29: "*1*"): *The mask lives on the track map and is mixed at read time from machine
state,* so five reads of a fuzzy byte give five values while two runs of the same schedule stay byte-identical.

`derived` `TrackMap` gains `ImmutableArray<byte>? Mask`, one byte per track byte, null where there is none;
`read` the convention is Steem's (`floppy_disk.cpp`'s MFM path, `disk_stw.cpp:1168-1244`): the mask is
`~(read1 ^ read2)`, bit 1 = stable, and a read returns `(data & mask) | (value & ~mask)`. The drive's byte read
is where the mix belongs — the media supplies bytes and a mask, the drive supplies the value from its own state
(the byte's read ordinal, the media version, the offset) so the machine stays deterministic and G1/G2 keep
their meaning. `BlockFlags.Fuzzy` remains what the view colours.

**Ruled** (owner, 2026-11-29: "*1*"): *Record it, do not apply it* — later amended for whole-sector
`ReadTime` on 2026-12-14 (#338) and replaced for the revision-2 table on 2026-12-16 (#360).

**Amended 2026-12-16 (#360):** the owner ruled *"Fix lost fields, preserve simple tracks, and
implement revision-2 timing now"* — the 2026-11-29 "record it, do not apply it" paragraph is replaced.
The revision-2 per-16-byte table is **applied** with Hatari's formula (`floppies/stx.c:1664-1684`):
per 16-byte block `T = value × 32 + 28` FDC cycles at 8 MHz (= machine ticks × 4), byte `k` takes
`rint(T × (k + 1) / 16) − prev` cycles with `prev` reset per block; it takes precedence over the
whole-sector `ReadTime` (#338) and the track cadence, while the two CRC bytes and the 24 µs completion
keep the part clock. Steem SSE still ignores the table (`disk_stx.cpp:132`), so the model follows
Hatari here; the provenance row's `timing: declared` now means **declared and applied** and there is
no "not applied" flag. A sector write clears the written sector's table (like `ReadTicks = 0`),
untouched blocks keep theirs through `DiskMedia.Carry`.

**Amended 2026-12-14 (#338):** the whole-sector `ReadTime` is now **applied**; the revision-2 per-16-byte
table was still recorded and unapplied until #360. Xenon II's CopyLock reads track 0 sectors 1 and 6 and checks
that their read durations differ by at least two polls; the image declares 16 404 µs and 17 172 µs
(`ReadTime × 32` ticks on each Data block), so equal cadence failed the check forever. The old evidence below
was wrong about the oracles: the vendored Steem SSE applies whole-sector `ReadTime` in
`disk_stx.cpp:124-125` (`SectorTiming = (readTime * NORMAL_TIMING) / (32 * BytesPerSector)`) and
`fdc.cpp:1468` (`SectorTiming - NStx::NORMAL_TIMING`), and Hatari applies it — and the revision-2 table —
per byte in `floppies/stx.c:1645-1684`. `Block.ReadTicks` carries the declared time to the drive; `Floppy`
stretches `DataByteInstant`, `TransferIndex`, DRQ and command end over the sector's data bytes (the ID's
size code, not a fixed 512 since #343), while the two CRC
bytes and the 24 µs completion stay on the part's own clock. A zero `ReadTime` keeps the track cadence.
`check-loader` asserts the loader carries both shapes and `check-cadence` asserts a declared slow sector's
span and bytes. The revision-2 table remained a flagged limitation until #360.

`read` The revision-2 table is parsed and recorded by both oracles' readers, and Hatari applies it per block
of 16 bytes (`floppies/stx.c:1664-1684`: `Timing = timing * 32 + 28`, interpolated per byte), while Steem
SSE applies only the whole-sector `ReadTime` in its sector path. The model now applies both, following
Hatari; Steem's silence on the table is a recorded divergence, not a limitation of the model.

## 8. The write-back store (the interface, not its policy)

`design/disk-path.md` §6.1 rules the policy (2026-11-28) and this document only fixes what the loader must own
for it: an `IMediaStore` per mounted image — `Save(track, side, bytes)` for a sector write **in place**,
`SaveRaw(bytes)` for a whole track as a **new `.stx`** (auto-converted from `.st`/`.msa`/`.dim`), `Flush` on
eject/exit, and the `<image>.wpt` sidecar's read-at-mount / write-on-change. A read-only directory downgrades
to session-only and reports it; the source file's read-only bit is a separate host failure. The store is
`TheST.Emulator`'s because it needs a path (ADR 0016 §3), and it is #123's to build.

## 9. What pass 1 is handed

`derived` The loader returns an `ImageInfo` beside the media, so `is-what-it-claims`'s pass 1 (#61) never
re-parses a container:

| field group | contents | source |
|---|---|---|
| geometry | tracks, sides, spt, bytes/sector, track length, density, `MaxTrack`, `BeyondDocumentedDrive` | §3 |
| the boot sector | the raw 512 bytes **and** the decoded BPB fields of §3.3 | the image's track 0 side 0 sector 1 |
| the volume label | the BPB's 11-byte label at `$2B`, and the root directory's `$08` volume-label entry if it has one | the boot sector, the root directory |
| the root directory | its entries as 8.3 name, attribute, first cluster, size, date/time — the root is at `reserved + FATs × sectorsPerFAT`, `rootEntries × 32` bytes, so no FAT walk is needed | the medium |
| provenance | §5.6's six flags | the reader |

`derived` Every field above is reported **as found**: a damaged BPB is reported damaged (the flag of §3.3),
not repaired, and a root directory that cannot be located is reported absent with the reason. Pass 1's job is
to compare the claim with the source's advertised strings; a loader that normalised the claim would be
comparing a value with itself.

## 10. Where the types live, and the one machine change

`derived` In `TheST.Emulator.Media`: `ImageFormat` (`St`, `Msa`, `Dim`, `Stx`, `Stt`), `ImageGeometry`,
`ImageProvenance` (the six flags), `ImageInfo` (§9), `LoadedImage` (`ImageInfo` + the media), `IMediaStore`,
and `DiskImageLoader.Open(string path)`. The loader constructs a `DiskMedia`, `SetTrack`s each `TrackMap`, and
returns the descriptor it built; no `TheST.Machine` type is *re-declared*, and none of these types appears in a
host signature (ADR 0016 §2).

`derived` **The one machine change this design requires** is §7's mask: `TrackMap` gains a nullable mask and
the drive's byte read mixes it. It is small but it is not the loader's to make silently — #123 carries it, and
if it is large enough to disturb the nominal digest it becomes its own machine ticket rather than a slice of
the reader. Everything else the loader touches already exists: `DiskMedia`, `TrackMap`, `MediaDescriptor`,
`DiskLayout.Describe`.

## 11. What this document does not decide

- **The flux path** — deferred, `design/disk-path.md` §1's condition.
- **`used sectors` `.dim`** — refused here (§6); expanding it is a follow-up ticket, named, if the ladder meets
  one.
- **The exact `.stt` sector-section semantics** — the study's §5.2 is `documented` from Steem's writer; the
  reader side is the build's to prove against a file, and a divergence is a finding, not a design change.
- **The `.wpt` sidecar's file format** — `design/disk-drive-model.md` §5.3 rules the lifecycle; its bytes are
  the store's (one flag, and the version that wrote it).
- **`provenance` (preserved-original / cracked)** — the catalogue's (#61), never inferred from a container.
- **A correction owed to the study**: `research/floppy-media-and-images.md` §4.3 says an 11-sector track at the
  datasheet minimums is "**570** bytes a sector and 6 270" — 570 does not reproduce from its own field list
  (12 + 3 + 1 + 4 + 2 + 22 + 12 + 3 + 1 + 512 + 2 + 24 = **598**, so eleven are 6 578). The conclusion
  stands — eleven do not fit at the minimums, which is why the compressed row exists — but the number is
  corrected in a dated block rather than carried.

## 12. What would reopen this

| falsifier | reopens |
|---|---|
| a title in the validation ladder needs a sector format whose size matches §3.1's table ambiguously and the 500 KB rule picks the wrong reading | §3.1 — the table becomes a per-file choice with a host prompt |
| an 880 KB `.st` plays differently on the 566-byte row than on the same game's `.stx` | §4 — the layout row, or the interleave |
| a protection measures within-sector rate and the ladder requires it | §7 — closed by #360 (2026-12-16): the revision-2 table is applied like Hatari; reopen only if a title measures a rate the table cannot express |
| a fuzzy-sector title reads identically five times, i.e. the mixer is not mixing | §7 — the mask's home, or the drive's read |
| a `.stx` with a track image but no sector descriptors is met | §5.4 — the layout for a track whose sectors are unnamed |
| a `.dim` with `used sectors` appears in the ladder | §6 — the refusal becomes a FAT walk |
| a `.dim` body whose valid BPB disagrees with the `.st` size table and the ladder needs the size instead | §5.3 — the BPB-before-size order (ruled 2026-12-16) is revisited |
| a 12-sector medium whose 7 428-byte non-closing track plays differently from a closing layout, or a real closing 12-sector layout is established (Hatari/Steem constants changed) | §4 — the compatibility row is replaced by the closing layout and the flag is dropped |

## 13. Measured against the real images (2026-11-29, #123)

`read` Eight published images were loaded and read — a `.st` at 360 KB, 400 KB and 800 KB, an `.msa`
of the same disk, `.dim` and `.msa` containers built from those `.st` files, and four `.stx`
(`The Pawn 2.1`, `Dungeon Master`, `Captain Blood` 1–2, `Pang`, `Theme Park Mystery`, `Turrican`).
Every one loaded, and five things the design's prose did not carry turned up. The images are
**not vendored**: they are copyrighted, they live outside the repository, and the readings below are
the record of a session that ran them (the loader's own `image-report` instrument).

- **A `.stx` track image is not byte-aligned MFM.** In five of the eight files the image's
  `A1 A1 A1` runs appear as `$14 A1 A1`, and a scan for the three sync bytes finds no field at all,
  while every descriptor's `bitPosition` still tiles the standard layout exactly (146, 760, 1 374 … on
  a 614-byte sector). Hatari never meets the problem because a sector is read from
  `trackData + dataOffset` and the image is never scanned. The reader therefore treats the
  descriptor as the authority for *where a sector is and what it holds* and the image as the
  authority for everything else: a field the image hides is placed at `bitPosition/8 − 16`
  (the 12-byte lock-up), flagged per disk — Captain Blood 1 is 722 sectors placed, Theme Park
  Mystery 1 600. §5.4's table already said "the sector descriptor's `bitPosition` → the sector's
  order (and the ID's place)"; this is that sentence applied to an image track, not a new rule.
- **A track with flag bit 0 clear is a "simple" track** — `SectorsCount` × 512 bytes and no
  descriptors, which Hatari reconstructs in `STX_BuildSectorsSimple` (numbering the sectors 1..N on
  the standard layout). Dungeon Master is 79 of them at ten sectors.
- **A sector count of zero with no track image is a blank track, not a refusal.** §6 lists it as
  refused; Pang carries four and Theme Park Mystery two, on disks that otherwise load, and a blank
  track is representable — the media simply has no map there. It is flagged instead.
- **The header's track count is byte 10 and its revision byte 11** (`STX_MAIN_STRUCT`), and a
  revision is not always 0 or 2: Dungeon Master's is `$CC`, from an imager whose tool id is `$CCCC`.
  Carried, never tested.
- **`MFMSize` is not a density.** Dungeon Master is 6 293 bytes a track and double density; the HD
  flag follows the sector count (18), not the length. §3.3's BPB rule also needs one refinement the
  real files forced: a `.stx`/`.stt` may carry extra tracks the filesystem does not use (Captain
  Blood is 83 tracks with a 720-sector BPB), so there the BPB's total must only *fit* the medium,
  while a `.st`'s must still *equal* the file's sector count.

`counted` Two arithmetic corrections, both in this document's own favour and both worth stating:
§4's "eleven sectors emit 6 814 bytes" is `60 + 11 × 614` — the index gap plus the sectors, not
eleven sectors alone, which are 6 754. And the study's §12.2 gives the Pawn's first ID CRC as
`0x6FCA`; the file's two bytes are `CA 6F`, read big-endian by `STX_BuildStruct` gives `$CA6F`, which
is exactly the CRC-16 of `A1 A1 A1 FE 00 00 01 02` — the study's value is the same bytes read the
other way.

`derived` What the comparison proved, and with what: the four sector formats' readers agree
**byte for byte** with Hatari's own `MSA_UnCompress`, `DIM_ReadDisk` and `.st` identity on eight
real files (`cmp` on the decoded image, no differences); and the `.stx` reads are semantically
right — the root directories of Captain Blood, Dungeon Master, The Pawn and Populous decode into
real filenames (`BLOOD_H`, `DESKTOP.INF`, `SWOOSH.IMG`, `GRAPHICS.DAT`, `THE_PAWN.TOS`), which a
track/side/sector mistake cannot produce.
