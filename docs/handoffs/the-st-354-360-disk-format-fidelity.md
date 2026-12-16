# #354–#360 — the disk containers' lost fields

STATUS: **brief for the next session** — seven tickets, one file, one sitting (or one slice per commit;
the order is A1…A7). Date 2026-12-16, host `7aecd6e9d21c`. Numbers were taken on `origin/main` at
**`43a306b`** (`test(disk): oracle reader/writer audit for the five image formats (#354-#360)`); sources
are identical to `7853611` (the #342–#344 merge) — `43a306b` adds only `docs/disk-format-oracle-audit.md`
and `tools/disk-format-audit/`. All seven tickets are open, unassigned, with no branch and no other brief.

The audit's artefact is on `main`: `docs/disk-format-oracle-audit.md` (the findings and the fresh
measurements), and the repeatable suite `tools/disk-format-audit/` (`README.md` has the three commands;
the generated fixtures and `results.json` are git-ignored). Re-run it before and after each slice; its
own `REPORT.md` is generated, never committed.

## Owner's answers (2026-12-16) — quoted, these settle the design questions

1. Order: **"1. bugs first"** — the four defect tickets before the two question/feature tickets
   (#354/#357/#358/#359 first, then #355/#356/#360, subject to the dependency order below).
2. #355: **"2. follow steem format"** — preserve each STT descriptor's IDs, order, track/side and payload
   length; no synthetic `1..N` substitution.
3. #356: **"3. admit 12 spt with the Hatari/Steem heuristic - we want compatibility rather than purity on
   an disk format that is invented anyway"** — this overrules the audit's recommendation to keep refusing
   12 spt; add the compatibility row and flag the non-closing track.
4. #359: **"4. derive geometry from the body/BPB like Hatari/Steem - again we want compatibility"** —
   the `.dim` header is not the geometry authority any more; the body/BPB is, matching the oracles.
5. #358/#360: **"5. Fix lost fields, preserve simple tracks, and implement revision-2 timing now"** —
   do all three; #360 is not deferred.
6. #357: **"i will follow your recommendation on #357"** — preserve `FirstTrack` on a partial `.msa`
   (do not shift to track 0 like the oracles).

## Ticket table

| ticket | the door | state on `43a306b` | ask |
|---|---|---|---|
| **#354** | STT sector-descriptor stride | `SttReader` strides **12** bytes; Steem and the format use **10**; `CheckLoader.SttLiteral` also writes 12, hiding it | **A1** — fix + witness |
| **#357** | partial `.msa` write-back | `MsaWriter.Encode` loops `0..TrackCount-1` and throws on a partial media whose maps start at `FirstTrack>0` | **A2** — fix + witness |
| **#358** | `StxWriter` fidelity | drops descriptor `ReadTime`, the fuzzy mask and `BlockFlags.Rnf`; rewrites simple tracks as image tracks | **A3** — fix + witness |
| **#359** | `.dim` geometry | header geometry wins and trailing body bytes are silently ignored; oracles strip the header and use the body/BPB | **A4** — body/BPB geometry + witness |
| **#356** | 12-sector-per-track media | every reader refuses 12 spt; owner ruled admit with Hatari/Steem's heuristic | **A5** — 12-spt row + witness |
| **#360** | STX revision-2 timing table | parsed only as a flag (`timing: … declared and not applied`); no table storage, no FDC clock; Hatari applies it | **A6** — parse, carry, apply, write + witness |
| **#355** | STT sector-section identity | after #354's stride fix the reader still ignores IDs/order/track-side/length and synthesises `1..N × 512` | **A7** — follow Steem + witness |

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b 354-360-disk-format-fidelity /opt/data/the-st-wt/354-360-disk-format-fidelity origin/main
cd /opt/data/the-st-wt/354-360-disk-format-fidelity

# the two corpus symlinks (git-ignored) and the vendor tree, as every fresh worktree needs
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/

export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# the readings the binary carries today, on 43a306b (expected lines as trailing comments)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-loader  | tail -2   # 93 ok; loader PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-stx     | tail -2   # 48 ok; stx PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-cadence | tail -2   # 41 ok; cadence PASS

# the audit suite (probe + oracle transcription; real images are read from the scratch cache only)
dotnet build tools/disk-format-audit/Probe/Probe.csproj -c Debug
python3 tools/disk-format-audit/run_suite.py     # 65 reader cases, 21 writer cases, 29 reader differences on 43a306b
```

Take the gate's own `TMPDIR` — `mkdir -p /opt/data/cache/scratch-354-360` and run
`TMPDIR=/opt/data/cache/scratch-354-360 bash scripts/validate.sh`. Do not edit `scripts/validate.sh`
while a run is in flight; its `ok` counts are printed by `grep -c '   ok '` and change when you add rows.
For a machine-side landing (`#360` touches `Floppy`, `DiskMedia`, `IDiskDrive`, `DiskDrive`), also run
`scripts/cpu-shape-check.sh origin/main` on a quiet tree: `EXPECT_DIGEST`/`EXPECT_STREAM` must not be
edited here; a moved pair is reported to the owner with both boots, never blessed by the branch.

---

## §1 — what the tree hands you

### #354 — STT descriptor stride (A1)

| bullet | the tree today (`43a306b`) |
|---|---|
| stride in `SttReader` | `src/TheST.Emulator/Media/SttReader.cs:15` documents "12 bytes a sector"; `:169-170` reads `Offset: U16(bytes, cursor + 8)` / `Length: U16(bytes, cursor + 10)`; `:172` `cursor += 12`; `:157` bounds `count * 12` |
| Steem's record | `steemsse-V4.2.0_R10/steem/floppy_disk.cpp:333-347` (`GetIDFields`: 4 ID bytes + 2 CRC bytes + `DWORD Dummy` = 10) and `:499-520` (`SeekSector`: 4 + 2 CRC + `WORD SectorOffset` + `WORD SectorLen` = 10; offset `+6`, length `+8`) |
| the loader's own fixture | `tools/validation-harness/CheckLoader.cs:1181` `new byte[9 * 12]`, `:1186` `((sector - 1) * 12)`, `:1198-1201` writes offset at `+8/+9` and length at `+10/+11` — consistent with the bug, so `check-loader` is green while real files are unreadable |
| audit measurement | `fixtures/stt-2track.stt` (track 0: nine 512-byte sectors, track 1 raw): ours reports nine payload hashes all `076a27c7…` (zero bytes); Steem's parser returns IDs/offsets `102, 614, …, 4198`; `stt-sector-order9`, `stt-sector-256`, `stt-track-id-mismatch` fail their semantic witnesses; `write-stt-sector` reports `reload_payload_matches=false` |

### #357 — partial `.msa` writer (A2)

| bullet | the tree today (`43a306b`) |
|---|---|
| the throw | `src/TheST.Emulator/Media/MsaWriter.cs:28` and `:49` iterate `track = 0 .. media.TrackCount-1`; `:38` throws `"the media carries no sector to write back"` when every `GetTrack` is null |
| why it is null | `MsaReader` stores a partial `.msa`'s maps at their **absolute** tracks (`MsaReader.cs` loop `for track = first..last`; `DiskImageLoader.BuildMedia` sets them by absolute number); `DiskMedia.TrackCount` is the count (`last-first+1`), not `last+1`; `FirstTrack` lives only in `ImageGeometry`, which `MsaWriter` never sees |
| header fields | `MsaWriter.cs:46-47` hard-code `first = 0`, `last = media.TrackCount - 1`; the format header has both words |
| flush path | `MediaStore.WriteSector` on `.msa` records no site and marks `_dirty` (`MediaStore.cs:186-193`); `Flush()` calls `MsaWriter.Encode(_media)` (`:270-276`), so a guest write on a partial `.msa` cannot save |
| audit measurement | `write-msa-partial` (`fixtures/msa-partial.msa`, first track 2, two tracks): `ok=false`, `source_tracks=2`, `encoded_tracks=null`; Hatari and Steem writers shift to track 0; owner ruled **preserve `FirstTrack`**, not shift |

### #358 — `StxWriter` lost fields and simple tracks (A3)

| bullet | the tree today (`43a306b`) |
|---|---|
| `ReadTime` | `src/TheST.Emulator/Media/StxWriter.cs:153` always writes `Add16(descriptors, 0)`; `StxReader` already carries `Block.ReadTicks = ReadTime * 32` (`StxReader.cs:662-696`) |
| fuzzy mask | `StxWriter.cs:82` always writes `fuzzyCount = 0` and never emits mask bytes; `SectorFlagFuzzy` survives from `id.Flags` (`:140-148`); `BuildMask` stores a byte per track byte on `TrackMap.Mask` (`StxReader.cs:712`, `DiskMedia.cs:382-392`) |
| RNF | `StxWriter.cs:128-130` sets `SectorFlagRnf` only `if (!hasData)`, ignoring `BlockFlags.Rnf` from the ID block |
| simple tracks | `StxReader.ReadSimpleTrack` (`:514-538`) turns a simple track (flag bit 0 clear, flag bit 6 clear, N × 512 bytes, no descriptors) into `TrackAssembler.Synthetic`; the shape is not recorded on the `TrackMap` | 
| rewrite shape | `StxWriter.cs:84` always writes `TrackFlagSectorBlocks | TrackFlagImage` and `:94-115` builds descriptors from ID blocks; `Body` writes a 2-byte image length + image + payloads, so a simple track is always re-emitted as an image track |
| audit measurement | `stx-roundtrip-writer-flags` (fixture with 16 000 µs ReadTime, CRC/RNF/deleted/fuzzy status and a 512-byte mask): ReadTicks `[512000]→[]`, fuzzy tracks `1→0`, RNF blocks `6→0`, deleted `6→6`, CRC `6→6`; real images: Pawn `180→0`, Captain Blood 1 `148→0`, Theme Park `14→0`, Pang `41→0`, Turrican `124→0` ReadTimes, Dungeon Master `1` fuzzy track → `0`; output still parses in both oracle parsers, but a fuzzy bit with `fuzzyCount=0` makes Hatari's `STX_BuildStruct` point `pFuzzyData` into the track data (`stx.c:1143-1145`, `:1656-1657`) |

### #359 — `.dim` body/BPB geometry (A4)

| bullet | the tree today (`43a306b`) |
|---|---|
| header geometry | `src/TheST.Emulator/Media/DimReader.cs:55-71` takes sides/spt/first/last/highDensity from the header; rejects `first > last`; `:75-83` refuses only when `available < expected`; `:115` iterates `track = first..last`; trailing bytes beyond `expected` are ignored |
| oracles | Hatari `floppies/dim.c:62-95` requires magic, `$03==0`, `$0A==0`, strips 32 bytes and calls `Floppy_FindDiskDetails` (`floppy.c:840-860`: valid BPB, else `Floppy_DoubleCheckFormat`); Steem `diskman.cpp:6736-6762` strips 32, requires magic and `$03==0`, ignores `$0A` and header geometry, reads BPB at body `$0B/$13/$18/$1A`, requires exact body length else guesses `(t+1) × s × sides` for `t=75..85`, `s=8..13` (`:6786-6840`) |
| audit measurements | `dim-header-sides` (header 1 side, body 737 280-byte 2-side image with valid BPB): ours `80×1×9`, drops half, only `bpb: disagrees`; Hatari/Steem `80×2×9`, full body. `dim-header-vs-bpb` (header spt 9, body BPB spt 10 total 1440): ours `80×2×9`; Hatari/Steem `72×2×10`. `dim-partial` (header first 2, body 78 tracks / 702 sectors, garbage BPB): ours `78×1×9` partial, Hatari refuses due `$0A`, Steem guesses `78×1×9` from track 0 |
| design school | `design/disk-loader.md` §3, §3.2, §5.3, §6 and §12 currently say the `.dim` header is the geometry authority; the owner's ruling dated 2026-12-16 overrides that for `.dim` |

### #356 — 12-sector-per-track media (A5)

| bullet | the tree today (`43a306b`) |
|---|---|
| the closed table | `src/TheST.Emulator/Media/DiskImageLoader.cs:42` `SectorCounts = { 9, 10, 11, 18 }`; `src/TheST.Machine/Chips/DiskFormat.cs:79-85` `Of` returns rows for 9/10/11/18 only; every reader (`StReader`, `MsaReader`, `DimReader`, `SttReader`, `StxReader.ReadSimpleTrack`/`ReadSectorTrack`) calls `Of` (or the size table) and refuses 12 |
| the oracles | Hatari `floppy.c:797-801` recognises `80..84 × 12 × Sides_fixed`; Steem `diskman.cpp:6786-6840` guesses spt `8..13`, and its MSA header allows `1..56` (`diskman.cpp:6575`, `FLOPPY_MAX_SECTOR_NUM=26`); Steem's default layout row is `PostIndexGap = 60`, `RecordLength = 614` (`floppy_disk.cpp:227-300`) |
| the arithmetic | `60 + 12 × 614 = 7 428 > 6 250`; twelve 614-byte sectors cannot close a DD revolution (even the compressed 566 row is `10 + 12 × 566 = 6 802`). This is why the audit recommended refusal; the owner overruled for compatibility and accepts the non-closing row |
| audit measurements | `st-12spt`, `msa-spt12`, `dim-spt12`, `stx-simple-12`, `stx-sector-only-12`, `stt-sector-12`: ours refuses `… has no layout row`; Hatari/Steem accept (or Steem alone for STT) |
| the 12-row interaction | `DiskFormat.SyntheticTrack` writes field offsets `SlotOffset = IndexGap + slot*SectorBytes`; a row whose `TrackLength` is shorter than `IndexGap + N*SectorBytes` throws/indexes out of range. `StxReader.Assemble` sets `Geometry.TrackLength` from the first `MfmSize`, not from the row; `SttReader` sets it from `longestTrack` (raw only), not from a synthetic map |

### #360 — STX revision-2 timing table (A6)

| bullet | the tree today (`43a306b`) |
|---|---|
| what is parsed | `StxReader.cs:52` `SectorFlagVariableTime = 1 << 0`; `:101` `Descriptor.VariableTime`; `:318-322` sets `anyVariableTiming`; `:363-366` emits `timing: a revision-2 per-16-byte table is declared and not applied`. The table bytes and the 4-byte `TimingFlags/TimingSize` record are never read; `Descriptor.Flags` does not carry bit 0 |
| what is stored | `src/TheST.Machine/Chips/DiskMedia.cs:344-351` `Block` has `ReadTicks` (whole sector, `ReadTime × 32`) but no per-16-byte timing field; `TrackMap` has `Mask` (`:382-392`) but no timing; `DiskMedia.Carry` (`:688-710`) copies `Flags/ByteTicks/ReadTicks`, `ClearWritten` (`:718-748`) clears them |
| what is applied | `src/TheST.Machine/Chips/Floppy.cs:298-303` `DataByteInstant` and `:482-502` `TransferIndex` are a single linear stretch for the whole payload (`_transferReadTicks`), set from `_drive.SectorReadTicks(dataMark)` at `:1068`; `DiskDrive.SectorReadTicks` (`:467-485`) returns `Block.ReadTicks`; `Disk.cs:795` proxies it; `Floppy.cs:2200` is the stub seam |
| the format / oracle | Hatari `stx.c:1152-1190` reads `MaxOffsetSectorEnd`, places `pTiming` at `trackData + MaxOffsetSectorEnd` (or after the track image if later), requires revision 2, reads `WORD TimingFlags` (real files: `5`), `WORD TimingSize` (real Theme Park: `132` = 4 + 128), then two big-endian bytes per 16 data bytes for each descriptor with data and no RNF and `VariableTime`; `:1664-1684` applies `Timing = value * 32 + 28` FDC cycles (8 MHz), interpolated per byte with `rint(Timing * (i%16 + 1) / 16)`, resetting per 16-byte block. Steem `disk_stx.cpp:132` ignores the timing table (`bMacrodos`) and only applies whole-sector `ReadTime` |
| real measurement (Theme Park Mystery, external only) | track 2 side 0: flags `$61`, 12 sectors, 2 VariableTime descriptors (`FDC_Status` bit 0), `TimingFlags=5`, `TimingSize=132`, 64 big-endian values (`007e 007e 007e 007d 007e 007c 007b 0079 …`); the table sits at the record's end, after the track image and sector payloads; do not copy the image into the tree |
| design school | `design/disk-loader.md` §5.4 and §7 (old 2026-11-29 ruling "record it, do not apply it", amended by #338 only for whole-sector ReadTime) and §12 (reopen condition "a protection measures within-sector rate") |

### #355 — STT sector-section identity and lengths (A7)

| bullet | the tree today (`43a306b`) |
|---|---|
| synthetic layout | `SttReader.cs:216` `DiskFormat.Of(sectors.Count, highDensity: false)`; `:233` `TrackAssembler.Synthetic(…, payloads.TryGetValue(sector, …))`; `:270-276` `SectorsPerTrack = Math.Max(highestSectors, 9)`; `:224-227` copies `Math.Min(sector.Length, 512)` and zero-pads; `:230` dictionary keyed by sector number overwrites duplicates |
| ignored fields | `SectorEntry` (`:33`) carries `Track/Side/Sector/SizeCode/Offset/Length` but the reader uses only Sector/Offset/Length; ID CRC bytes are never read; `TrackAssembler.WriteField` always writes the synthetic track's ID track/side and `$02` size; `DiskFormat.WriteField` hardcodes 512 payload bytes and computes the CRC |
| audit measurements | after A1's stride fix: `stt-sector-order9` (descriptors 2,5,7,1,4,9,3,8,6) still becomes 1..9; `stt-sector-256` pads 256 → 512; `stt-sector-3` and `stt-sector-12` are refused `no layout row`; `stt-track-id-mismatch` (ID track 1 on record track 0) is served as if track 0 |
| Steem | `floppy_disk.cpp:333-347` returns the IDs **in file order** from the sector section; `SeekSector` (`:499-526`) matches `TrackNum == Track && SideNum == current side && SectorNum == Sector && SectorLen != 0`, then seeks to `TrackStart + SectorOffset` and sets `BytesPerSector = SectorLen`; `floppy_disk.cpp:227-300` gives the default placement (`PostIndexGap`/`RecordLength`) |
| design school | `design/disk-loader.md` §5.5 and §11 currently leave STT sector semantics "the build's to prove"; the owner's ruling is now **follow Steem** |

---

## §2 — the asks, in order

### A1 (#354) — STT descriptor stride, 10 bytes

1. In `SttReader.cs`, make `SectorEntry` read the documented 10-byte record: `track = cursor`,
   `side = cursor+1`, `sector = cursor+2`, `sizeCode = cursor+3`, CRC bytes at `cursor+4/+5`,
   `offset = U16(bytes, cursor+6)`, `length = U16(bytes, cursor+8)`; `cursor += 10`, bounds `count*10`,
   and rewrite the header comment. Keep the raw-section path untouched.
2. Fix `CheckLoader.SttLiteral` to the same 10-byte layout (`9*10`, entry offset `(sector-1)*10`,
   payload offset at `+6/+7`, length at `+8/+9`) and strengthen `SttImage()` to assert **all nine**
   track-0 payloads, not only sector 1. Add a sector-write round-trip row (or extend `TheStore`) for
   `.stt` so `write-stt-sector`'s `reload_payload_matches` failure is caught by the harness, not just the
   audit probe.
3. Update the audit suite's note in `tools/disk-format-audit/run_suite.py` that says our reader strides
   12; after the fix `stt-2track` must pass its semantic witness and `write-stt-sector` must report
   `reload_payload_matches=true`; leave the order/256/mismatch rows to A7.

Witness: `check-loader` row with nine payloads and a sector write; `run_suite.py` `stt-2track` +
`write-stt-sector`. Cost: small, loader-only; no machine files.

### A2 (#357) — `MsaWriter.Encode` on partial media

1. Find the real range from the maps, not from `TrackCount`: scan `0..media.MaxTrack` for present
   `GetTrack(track, side)`; `first` = lowest present track, `last` = highest, `spt` = max sector count
   across present maps; preserve the full-disk `first=0/last=TrackCount-1` output byte-for-byte.
2. Write header `first`/`last` from that range (the format's `first` is the first stored track), and
   write a track block for every `first..last` × side; for a null map inside the range write zero
   payloads for that track's `spt` sectors (an MSA cannot leave a hole). Do not shift a partial image
   to zero: `first` must stay `2` for `fixtures/msa-partial.msa`.
3. Make `MediaStore`'s `.msa` flush path exercise this: a sector write on a partial `.msa` marks dirty
   and `Flush()` calls the fixed encoder; add a check that reloads the flushed file and compares every
   payload with the in-memory media.
4. Keep the no-map exception (`spt <= 0`) for a media with no track at all.

Witness: `check-loader` row for `MsaLiteral(first: 2)` encode/reload and store flush; audit
`write-msa-partial` (`decoded_equal=true`, `encoded_geometry.firstTrack=2`, `tracks=2`, source decoded
bytes equal encoded decoded bytes); `write-msa-sector` and `write-msa-compressible` unchanged
(737 610 bytes, raw tracks).

Trap: `media.TrackCount` is a **count** (2), not `last+1`; `MaxTrack` is 81 for a partial file and
includes tracks that are not present; `FirstTrack` is not a property of `DiskMedia`. Do not change
`MsaWriter`'s raw-track policy (no RLE) in this ticket.

### A3 (#358) — `StxWriter` fidelity, and simple tracks as simple tracks

1. **ReadTime**: when writing a descriptor for a sector's data block whose `ReadTicks > 0`, write
   `ReadTime = ReadTicks / 32` (the descriptor field's µs unit; `DiskFormat/StxReader` use
   `ReadTime * 32` ticks). A zero stays zero. Do not lose the value on simple tracks (simple tracks
   carry no descriptors; their synthetic layout has no `ReadTicks`).
2. **Fuzzy mask**: build the per-descriptor fuzzy table in descriptor order: for each descriptor with
   `SectorFlagFuzzy` and data present, take `SectorSize` mask bytes from `TrackMap.Mask` at the matched
   data field's `Start + 1` (the same `DataBlockFor` position rule as #344 — do not use the first
   `DataBlock` by sector number when duplicate IDs exist); write those bytes into the track's fuzzy
   block after the descriptors and set the track header's `fuzzyCount` to the total **bytes** emitted.
   For a fuzzy descriptor with no data (RNF+fuzzy), still emit its `SectorSize` bytes of `0xFF`
   (all-stable) so later descriptors' slices do not shift (Steem's pointer rule); if `TrackMap.Mask`
   is absent for a fuzzy descriptor, clear `SectorFlagFuzzy` rather than writing a lying mask.
3. **RNF**: set `SectorFlagRnf` when `(id.Flags & BlockFlags.Rnf) != 0` **or** the data field is
   missing (`!hasData`); when RNF is set do not emit a payload for it. Do not lose a descriptor's RNF
   merely because the track image still contains a data field.
4. **Simple tracks**: preserve simple tracks as simple. Carry the shape on the track map (e.g. an
   optional `bool Simple = false` on `TrackMap`, set by `StxReader.ReadSimpleTrack` only for
   flag-bit-0-clear/bit-6-clear tracks; make `DiskMedia.Replace`/`ReplaceTrack` carry it when a sector
   write replaces bytes in a simple track). `StxWriter` writes a simple map as: track flags `0` (no
   sector-block bit, no image bit), `sectorCount = N`, `fuzzyCount = 0`, `MFMSize = map.Length`, and the
   body is the `N × 512` payloads directly in logical sector order (no descriptors, no 2-byte image
   length word — `StxReader.ReadSimpleTrack` reads `block.TrackData` directly). The output must reload
   with the `simple tracks:` flag and `gaps: synthetic`, and its bytes/payloads must equal the source
   map.
5. Keep the writer's output accepted by both oracle parsers; preserve revision 2 (A6 adds the timing
   record). Blank/absent maps remain omitted as today (that is not reversed here).
6. Do not fix duplicate-ID **writer** selection beyond using the #344 positional lookup; note in the
   commit if duplicate descriptor writing remains a known limitation.

Witness: extend `CheckLoader.StxImage`/add a writer method with `PawnLiteral`, `SectorOnlyLiteral`,
`FlagsLiteral` and a new simple-track literal: round-trip each through `StxWriter.Encode` →
`DiskImageLoader.Open`, asserting ReadTicks (`16_306×32`, `17_172×32`), `HasMask` and mask bytes,
RNF/CRC/deleted flags, and simple flag preserved; audit `stx-roundtrip-writer-flags` now reports
`encoded_read_ticks [512000]`, `fuzzy_tracks 1`, `rnf_blocks 6`, deleted/CRC 6; real round trips keep
their counts (Pawn 180, Captain Blood 148, Dungeon Master fuzzy 1, etc.). Cost: moderate, two files
plus `TrackMap`/`DiskMedia`.

Trap: `StxWriter.Body` currently computes `trackData = 2 + length` and appends payloads after the image;
inserting the fuzzy mask moves the body offset but **not** the descriptors' `dataOffset` (those are
relative to the track-data start, after the fuzzy block). `TrackMap.Mask` is one byte per track byte;
copy from the data field starts, not from the image start. `SectorCount` must count IDAMs, while a
simple track has no IDAMs — use the map's sector count/payloads for the simple branch.

### A4 (#359) — `.dim` geometry from the body/BPB

1. Keep identifying `.dim` by magic `$4242` and the 32-byte header; keep refusing `$03 != 0` (`used
   sectors`, both oracles) and malformed magic/short header. Drop the header **geometry** fields
   (`sides`, `spt`, `first`, `last`, `$0D` density) and the `first > last` refusal; `$0A` no longer
   refuses (Hatari's `$0A==0` check is not compatibility with Steem, and the owner ruled body/BPB).
2. Strip the 32-byte header and resolve the body's geometry like the oracles:
   - read the body BPB at body `$0B` (bytes/sector), `$13` (total sectors 16-bit), `$18` (spt), `$1A`
     (heads); if bytes/sector is 512, total sectors matches `body.Length / 512` exactly, sides is
     1..2 and spt has a layout row, use those values;
   - otherwise use the existing `.st` size table (`DiskImageLoader.LookupSize(body.Length)`);
   - if the BPB is invalid and no size row matches, use Steem's fallback guess (`total = body.Length /
     512`, `sides = total < 1100 ? 1 : 2`, search `t=75..85` and `s=8..13` for `(t+1)*s*sides == total`,
     with `spt=s` and `tracks=(total/s)/sides`); if that fails, refuse with a named reason.
   This makes `dim-header-sides` load `80×2×9` from the full body, `dim-header-vs-bpb` load
   `72×2×10` from the body BPB, and `dim-partial` load as Steem's `78×1×9` from track 0 (Hatari refuses
   it at `$0A`, which is a divergence we now accept in Steem's direction).
3. Build tracks `0..tracks-1` synthetically with `DiskFormat.Of(spt, highDensity: spt>=18)`; site
   offsets are `HeaderBytes + (track*sides + side)*spt*512 + (sector-1)*512` (body-relative + 32);
   `FirstTrack=0`, `MaxTrack=Math.Max(81, tracks-1)`, `BeyondDocumentedDrive=tracks>80`, flags as the
   reader already emits (extra tracks, bpb disagreement when the BPB was not used). Remove the
   partial-geometry provenance/flags for `.dim`; the header is validated, not geometry.
4. Amend `design/disk-loader.md` §3/§3.2/§5.3/§6/§12 with the owner's 2026-12-16 ruling and a dated
   blockquote; update the old "header is the geometry" sentences in place (no appended addendum).
5. Rewrite `CheckLoader.DimImage()` rows for the new behaviour: header says 1 side while body is
   two-sided → `80×2×9` and full-body payload; header spt 9 vs body BPB spt 10 → `72×2×10`; header
   `first=2` on a full 80-track body → no partial, `80×2×9` from track 0; `used sectors` still refused;
   truncated body refusal has the new named reason. Keep the header density byte out of the test.

Witness: `check-loader` `.dim` rows; audit `dim-header-sides` and `dim-header-vs-bpb` match the
oracles' geometry and decoded bytes; `dim-partial` is accepted as `78×1×9` (Steem note), while
`dim-360k`/`dim-720k`/`dim-used` unchanged. Cost: moderate, loader + docs + tests.

Trap: `.dim` `DimLiteral` in `CheckLoader` takes a full `.st` body and a misleading header; after this
change the header fields are ignored except magic and `$03`; do not accidentally make `StReader` obey
BPB/guess too (the owner's answer is scoped to `.dim` here; `.st`'s §3 ruling stays).

### A5 (#356) — admit 12 sectors per track, compatibility row

1. Add `12` to `DiskImageLoader.SectorCounts` (`:42`) so the `.st` size table constructs 80–84 × 1–2 ×
   12 rows (`80×1×12 = 491 520`, `80×2×12 = 983 040`, plus 81–84 variants; the 500 KB rule gives 1 side
   under 500 KB and 2 sides over — check the products do not collide with an existing row).
2. Add the `DiskFormat.Of` row for 12 from Steem's defaults
   (`floppy_disk.cpp:227-300`: `PostIndexGap=60`, `RecordLength=614`):
   `12 => new Layout(12, 614, 60, 60 + 12 * 614)` = `TrackLength 7 428`, `TailBytes 0`.
   Do **not** make it a 6 250-byte row with a negative tail: `SyntheticTrack` writes slot 11 at
   `60 + 11×614 = 6 814`, past 6 250. A 7 428-byte track is accepted in the model as a long track
   (the `#128/#129` cadence follows the map's length; geometry `HighDensity` stays false for 12; keep
   HD only for 18).
3. Flag the non-closing row rather than hiding it: every load whose geometry uses 12 carries a named
   flag (e.g. `layout: 12 sectors a track laid on 7 428 bytes — the row does not close the 6 250-byte
   revolution; admitted for compatibility`). Amend `design/disk-loader.md` §3.1 (the size table rows),
   §3.2 (`.dim` geometry after A4, `.stx`/`.stt` declarations), §4 (dated owner ruling 2026-12-16,
   compatibility over purity; the row's arithmetic 60+12×614 and the negative-tail trap), §6 (flag,
   never refuse) and §12 (the reopen condition now names a real closing layout if one is ever
   established).
4. Fix the places that assume a row closes the revolution or derives length from something else:
   `StxReader.Assemble` geometry `TrackLength` should follow the layout row/map length for a simple or
   sector-only 12-spt track (not a 6 250 `MfmSize` that contradicts a 7 428 map); `SttReader`'s final
   geometry `TrackLength` must include synthetic map lengths, not only `longestTrack` from raw sections;
   `Layout.TailBytes` stays `0`; `SyntheticTrack` must not allocate past `TrackLength`.
5. Update `CheckLoader.SyntheticLayout` expected rows (`(12, 614, 60, 7 428)`) and `SizeTable` rows;
   add rows that `.st` 12 (80×2×12), `.msa` 12, simple/sector-only `.stx` 12 (and, after A4/A7, `.dim`
   12 and `.stt` 12) load with sector count 12 and payloads preserved; update the audit suite's
   expectations for the 12-spt fixtures from refusal to acceptance and record the flag.

Witness: `check-loader` size-table/layout/reader rows; audit reader cases `st-12spt`, `msa-spt12`,
`dim-spt12`, `stx-simple-12`, `stx-sector-only-12`, `stt-sector-12` accepted where the oracle accepts
them. Cost: small–moderate; mostly loader/format table, one layout flag.

Trap: `DiskFormat.Layout` is a record struct with computed `LockUpBytes`/`PostDataBytes` keyed on
`SectorBytes == 566`; a 614-byte 12 row behaves like the 9/10 row (40-byte post-data gap). The
`check-loader` existing message "every row closes the revolution exactly" in the test header becomes
false for this one row — rewrite its wording and assert the two facts (9/10/11/18 close; 12 is the
named compatibility exception), not a false universal. Do not change `SlotOrder` for 12 (logical order
1..12).

### A6 (#360) — revision-2 timing table: parse, carry, apply, write

1. **Parse** in `StxReader`: for a track block with `revision == 2` and at least one descriptor with
   data (`HasData`, i.e. no RNF) and `VariableTime` (FDC flag bit 0), compute the timing record start
   exactly as Hatari `stx.c:1152-1190`:
   `maxEnd = max(DataOffset + SectorSize)` over data-bearing descriptors; `trackData` is the block's
   record start after the fuzzy block (`block.TrackData`); `afterImage = HasImage ?
   TrackData + (HasImageSync ? 4 : 2) + imageSize : TrackData`; `timingStart = max(TrackData + maxEnd,
   afterImage)`. Read `TimingFlags` (u16 LE), `TimingSize` (u16 LE; total bytes including the 4-byte
   header; real files use flags `5`, size `4 + table bytes`), then for each qualifying descriptor in
   **descriptor order**: `(SectorSize / 16) * 2` bytes, each a big-endian u16 per 16-byte block.
   Validate all reads against the track block's own `recordStart+blockSize` (a truncated timing record
   is refused/flagged with its reason; do not read past the block). For revision 0 with bit 0 set,
   Hatari uses the fixed `TimingDataDefault` (`stx.c:77-82`); either mirror that table or flag the
   revision-0 case clearly — at minimum revision 2 (Theme Park) must work.
2. **Carry** the table to the matched Data block using the #344 positional rule (`DataBlockFor(blocks,
   descriptor, length)` — duplicate IDs stay distinct): add an optional `ImmutableArray<ushort>?`
   field on `Block` (alongside `ReadTicks`; e.g. `Timing` raw file units) and a `BlockFlags.VariableTime`
   bit (or equivalent per-block flag) so a writer knows descriptor bit 0 even if a table is absent.
   Preserve `Timing` in `DiskMedia.Carry` for untouched blocks and clear it in `ClearWritten` for a
   written sector (a sector write uses standard timing, like `ReadTicks = 0` today); preserve it
   through any `TrackMap` `with`.
3. **Apply** in the FDC clock. Add `IDiskDrive.SectorTiming(int dataMark)` (or a richer record) returning
   the table for the matched Data block, default `null` in the stub (`Floppy.cs:2200`), delegated in
   `DiskDrive.SectorReadTicks`'s neighbour and `Disk.cs:795`'s wrapper. Precedence at a read transfer:
   `Timing` table (revision-2 variable) > whole-sector `ReadTicks` (#338) > the track's cadence.
   Implement Hatari's formula (`stx.c:1664-1684`): for each 16-byte block, `T = table[block] * 32 + 28`
   FDC cycles at 8 MHz (= machine ticks ×4); for byte `k` in the block
   `cur = T * (k+1) / 16.0`, `byteCycles = round(cur - prev)` (`rint` nearest-even), `prev +=
   byteCycles`; accumulate per-byte machine ticks. The block's rounded bytes sum to `T` cycles. Index
   the payload bytes 0..dataBytes-1 (the ID size code's count, #343); the two CRC bytes and the 24 µs
   completion keep the part clock (`2 × ByteTicks + CompletionDelayTicks`). Update
   `DataByteInstant`, `TransferIndex`, DRQ/dataEnd and command end accordingly; keep the existing
   whole-sector path exact (no change when no table/ReadTicks). Clear the new transfer schedule at
   every transfer reset. Add a row in `check-cadence` (the existing `DeclaredSectorReadTime` is the
   model) with a two-block table of known values, asserting byte instants, served bytes at instants,
   CRC start, command end and no lost bit; also add a `check-stx`/`check-loader` parse+write row.
4. **Write** the table in `StxWriter` (with A3's mask/ReadTime/RNF/simple fixes): track header
   `fuzzyCount` is the fuzzy mask bytes; body order is descriptors, fuzzy mask, track data (image +
   payloads), timing record. At the end, if any descriptor has `Timing`/`VariableTime` and no RNF,
   write `TimingFlags = 5` (u16 LE), `TimingSize = 4 + tableBytes` (u16 LE), then the tables in
   descriptor order, `SectorSize/16` big-endian u16 each. If only `VariableTime` flag exists without a
   table, emit a stable/all-nominal table or clear the flag — never a flag with a short/missing table.
   Keep revision 2.
5. **Amend the design** §5.4 (timing row: `ReadTime` whole-sector and the revision-2 table both reach
   the drive; table parsed at the record's end after data; flags/size), §7 (dated 2026-12-16 owner
   ruling replaces the 2026-11-29 "record it, do not apply it" paragraph: apply Hatari's
   `Timing = value*32 + 28` per 16-byte block; Steem still ignores it; provenance `timing: declared`
   now means declared and applied; no "not applied" flag), §12 (mark the within-sector-rate reopen
   condition closed by #360). Update the audit docs/report accordingly.

Witness: new `check-cadence` revision-2 rows (assert exact instants from an independent calculation,
not from the implementation), new fixture round trip in `check-loader` or `check-stx` (parse →
`TrackMap` timing → `StxWriter` → reload equal table), audit `stx-writer-flags` extended with a
variable-timing table and a new `stx-rev2-timing.stx` fixture; real Theme Park Mystery through
`check-real-images.sh`/probe can be evidence only (no vendored image). Cost: the heaviest machine
change in the batch — `StxReader`, `DiskMedia`, `DiskDrive`, `Disk.cs`, `Floppy`, `StxWriter`, tests,
two design sections.

Trap: the table location depends on the **track image's** end as well as sector payload offsets; using
`Descriptor.DataOffset` alone for an image track puts `timingStart` too low. `TimingSize` is the whole
record (4 + bytes), not just the table. Hatari's `rint` rounding is per block (reset `prev` every 16
bytes); rounding the whole sector once does not match its byte instants. Real-time comparison default
values in Theme Park are around `0x7E`, not `0x80`; exact `Timing` values must be tested with
hand-computed values.

### A7 (#355) — STT sector-section identity, order, track/side and lengths

1. Replace the synthetic `1..N` construction for a sector-section track (no raw section) with a track
   laid down from the descriptors in **file order** (Steem's `GetIDFields` order): slot `i` uses the
   layout row `DiskFormat.Of(count, false)` when one exists, else Steem's default placement
   (`PostIndexGap`: 10/11 rows have their rows, otherwise 60; `RecordLength`: 11 → 566, otherwise 614;
   for unknown count use a 6 250 track if the fields fit, or a longer track as in A5 for 12). Do not
   apply the 11-sector `SlotOrder` skew here: STT descriptors already carry their order.
2. Write each descriptor's ID field with its own `Track`, `Side`, `Sector`, `SizeCode` and CRC bytes
   (not the fixture's/record's track number and not a hardcoded `$02`); preserve the descriptor CRC
   bytes as Steem's `GetIDFields` returns them, and update the audit fixture builder to write valid
   CRCs over each ID so checks can read sectors. Write the descriptor's `Length` bytes of payload
   (do not cap at 512 / zero-pad to 512); for size codes 0..3 the field is 128/256/512/1024 bytes and
   `DiskLayout.Describe`/the FDC already use `128 << min(size, 7)` (#343); for a descriptor whose
   `Length` disagrees with its size code, record a flag and follow Steem's `BytesPerSector =
   SectorLen` rule (name the trap in the commit; do not silently truncate).
3. Preserve the descriptors in `SectorEntry`: track, side, sector, size code, CRC, offset, length.
   `SectorSite.Offset`/`Length` must use the descriptor length (and `MediaStore` must not write 512
   bytes over a 256-byte site); `TrackAssembler.Payload`/`DataField` must return the block's own
   payload length for variable sectors, not always `min(512, …)`.
4. Keep the raw-section path byte-identical (`FromImage`) and mixed tracks (`ImageTracks`/synthetic
   counts/provenance `Mixed`); sectors with `Track`/`Side` different from their record's track/side are
   written with those IDs, so the FDC's track search (and Steem's `SeekSector` `TrackNum/SideNum`
   check) does not serve them on the record's track — the `stt-track-id-mismatch` fixture must expose
   that, not hide it under synthetic 1..9.
5. Update audit semantic checks and probe output if needed so `stt-sector-order9` compares each
   descriptor's ID/order/payload by its own sector (not an assumed 1..9 physical sort), and
   `stt-sector-256` expects 256-byte payloads; update `stt-sector-3`/`stt-sector-12` from refused to
   accepted after A5; `stt-truncated-table` refusal stays (our stricter rule). Add `CheckLoader.SttImage`
   rows for: descriptor order/IDs, 256-byte sectors, 3 sectors, 12 sectors (after A5), mismatched ID
   track, mixed raw+sector track; keep the sector-write round-trip from A1.

Witness: `check-loader` `.stt` rows above; audit suite's `stt-2track`, `stt-sector-order9`,
`stt-sector-3`, `stt-sector-256`, `stt-sector-12`, `stt-track-id-mismatch` semantic witnesses;
`write-stt-sector` reload match. Cost: largest loader change; needs a variable-sector field writer
(shared with A5/A6's 12/byte-size work if convenient) and a few tests.

Trap: `DiskFormat.WriteField` computes the ID CRC over the bytes it writes and always writes 512
payload bytes; STT's descriptor CRC and `Length` are the container's, so either add a general field
writer taking `idCrc` + payload length or patch the synthesized field after writing. `SttReader`'s
`Geometry.SectorsPerTrack = Math.Max(highestSectors, 9)` and `TrackLength = longestTrack` final
assignment currently ignore synthetic map lengths; A5's 12 row and A7's variable tracks expose that.

---

## §3 — the bar to reproduce

- Baseline on `43a306b` (the tree before any slice): `check-loader` **93 ok** `loader PASS`,
  `check-stx` **48 ok** `stx PASS`, `check-cadence` **41 ok** `cadence PASS`; `run_suite.py` **65
  reader / 21 writer**, 29 reader differences. Quote the run's own `grep -c '   ok '` lines on the
  slice's merged commit; counts change as rows land — do not edit old briefs' counts silently.
- Per-slice witnesses: every ask above lands its `CheckLoader`/`CheckCadence`/`CheckStx` rows (the
  harness is the gate witness); the audit suite's `run_suite.py` report is the independent oracle
  matrix and should shrink its known differences (12-spt rows accepted, STT semantic witnesses pass,
  writer round-trip fields preserved, dim rows match oracles).
- Final gate on the batch tip: build Debug **and** Release; run
  `TMPDIR=/opt/data/cache/scratch-354-360 bash scripts/validate.sh` to PASS; run
  `scripts/cpu-shape-check.sh origin/main` (folds, corpus, interface) on a quiet tree. For the
  machine-side #360 landing, quote the pair with the gate's own stamp; do not edit
  `EXPECT_DIGEST`/`EXPECT_STREAM` without the owner's bless, and if the pair moves, report both boots
  (branch and parent) rather than blessing it in the branch. The audit suite command from §0 is the
  cheap independent check; it must still exit 0.
- Real images: never commit `.st/.msa/.dim/.stx/.stt` files; use
  `scripts/check-real-images.sh <scratch-cache>` or the scratch cache paths from the audit report.
  Add regression fixtures only as generated literals in the harness or `tools/disk-format-audit`.

## §4 — reading list

- `docs/disk-format-oracle-audit.md` §1–§5 (the fresh report; RNF block counts on `43a306b` are 6, not
  the earlier 7; section 2.5's STT stride finding is A1) and `tools/disk-format-audit/README.md`.
- `design/disk-loader.md` §3, §3.1, §3.2, §4, §5.1–§5.6, §6, §7, §12 — the sentences A3–A7 amend.
- `design/disk-drive-model.md` §2.2/§5.1/§5.3 (block record, writes, copy-on-write).
- `research/floppy-media-and-images.md` §5.2/§7/§8.1 (STX/STT/format fields, fuzzy/timing losses).
- Oracles: `steemsse-V4.2.0_R10/steem/floppy_disk.cpp:227-300, 333-347, 499-526`,
  `diskman.cpp:6575, 6736-6762, 6786-6840`, `disk_stx.cpp:53-175`;
  `hatari/src/floppies/dim.c:62-95`, `hatari/src/floppy.c:766-860`, `hatari/src/floppies/stx.c:77-82,
  1000-1205, 1606-1691`, `hatari/src/fdc.c:5414-5527`.
- Existing checks: `tools/validation-harness/CheckLoader.cs` (literals and rows),
  `CheckStx.cs` (descriptor/FDC fixtures), `CheckCadence.cs` (`DeclaredSectorReadTime` as the model
  for A6), `scripts/validate.sh` lines 239-320 (how checks are invoked and counted).
- `tools/disk-format-audit/run_suite.py` fixtures: `stt-2track`, `stt-sector-order9`,
  `stt-sector-3`, `stt-sector-256`, `stt-track-id-mismatch`, `stt-sector-12`, `msa-partial`,
  `dim-header-sides`, `dim-header-vs-bpb`, `dim-partial`, `st-12spt`, `msa-spt12`, `dim-spt12`,
  `stx-simple-12`, `stx-sector-only-12`, `stx-writer-flags`.

## §5 — ticket notes

The seven tickets are unassigned; this brief lands first and each ticket gets its comment with the
pointer and the fresh fact from `43a306b`. #356 and #360 are questions the owner answered in the
ruling section above, so their brief work is the implementation named in A5/A6, not a re-litigation.
#342/#343/#344 are already on `main` (`7853611`) and their `CheckStx` rows (48 ok) are the baseline for
the STX timing additions; do not delete them.
