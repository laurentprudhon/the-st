# #354–#360 — the disk containers' lost fields — after-record

**Tickets** #354, #355, #356, #357, #358, #359, #360 (the seven-container fidelity batch). The brief was
`docs/handoffs/the-st-354-360-disk-format-fidelity.md` (owner's answers of 2026-12-16 quoted at its head:
bugs first; #355 follow Steem; #356 admit 12 spt with the Hatari/Steem heuristic; #359 body/BPB geometry;
#358/#360 fix lost fields, preserve simple tracks and implement revision-2 timing now; #357 preserve
`FirstTrack`). The brief's numbers were taken on `43a306b`; this branch was cut from `b7ea7d3`
(`docs(chips): #348 …`, above `43a306b` + the handoff commit). `origin/main` moved to `173fd0c` during
the sitting (the #362–#385 briefs and their test suites); the product code was not touched by those.

**In it:** A1–A7 (one commit each), the audit report amendment, the view-mirror fix the gate caught, and
this record.
**Not in it:** #362–#385, #342–#344's already-landed STX mechanisms, the corpus, and a merge to `main`
(the gate's G8 row is a host reading — §4 below).

## 1. Commits by slice

| commit | ticket / ask | files | what moved |
|---|---|---|---|
| `ba5017a` | #354 (A1) | `SttReader.cs`, `CheckLoader.cs`, `run_suite.py` | STT sector descriptor is **10 bytes** (track, side, sector, size code, CRC at +4/+5, offset at +6, length at +8), not 12; `SttLiteral` now writes the same layout and asserts all nine track-0 payloads plus a sector-write flush/reload round trip. |
| `7238560` | #357 (A2) | `MsaWriter.cs`, `CheckLoader.cs` | `MsaWriter.Encode` finds the present range from the maps and preserves a partial `.msa`'s `FirstTrack` instead of shifting to 0; a sector write on a partial `.msa` flushes and reloads equal. |
| `c87cf5b` | #358 (A3) | `StxWriter.cs`, `DiskMedia.cs`, `StxReader.cs`, `CheckLoader.cs` | Writer emits `ReadTime`, the fuzzy mask (`fuzzyCount` = bytes), CRC/RNF/deleted/fuzzy status and preserves simple tracks as simple (`TrackMap.Simple` carried through mutation). |
| `978eff4` | #359 (A4) | `DimReader.cs`, `CheckLoader.cs`, `design/disk-loader.md` | `.dim` header is validated (`$4242`, `$03 == 0`) then stripped; geometry comes from the body BPB → `.st` size table → Steem's guess; `$0A` no longer refuses; no partial-geometry flag. |
| `0afdc4a` | #356 (A5) | `DiskFormat.cs`, `DiskImageLoader.cs`, `StxReader.cs`, `SttReader.cs`, `CheckLoader.cs`, `run_suite.py`, `design/disk-loader.md` | 12 spt row `Layout(12, 614, 60, 7 428)` (tail 0) and size-table rows 491 520 / 983 040; every load using 12 carries the named compatibility flag; geometry `TrackLength` follows the longest built map. |
| `053a69f` | #360 (A6) | `StxReader.cs`, `StxWriter.cs`, `DiskMedia.cs`, `DiskDrive.cs`, `Disk.cs`, `Floppy.cs`, `ImageFormat.cs`, `CheckCadence.cs`, `CheckLoader.cs`, `Probe/Program.cs`, `run_suite.py`, `design/disk-loader.md` | Revision-2 timing record parsed at `max(trackData+maxEnd, afterImage)`, `TimingFlags`/`TimingSize` validated against the record, big-endian u16 per 16 bytes attached by the #344 positional rule (`Block.Timing`, `BlockFlags.VariableTime`); carried through `Carry`, cleared on writes; applied in `Floppy` with Hatari's `T = value×32+28` / `rint` per 16-byte block (precedence table > ReadTime > cadence); writer emits `TimingFlags=5`, `TimingSize=4+bytes`, tables after payloads; revision 0 gets Hatari's default table. |
| `709ab14` | #355 (A7) | `SttReader.cs`, `DiskFormat.cs`, `DiskMedia.cs`, `TrackAssembler.cs`, `MediaStore.cs`, `CheckLoader.cs`, `Probe/Program.cs`, `run_suite.py`, `design/disk-loader.md` | STT sector-section track laid down in file order from the descriptors with their own track/side/sector/size code/CRC and `Length` payload bytes; unknown counts on Steem's 60/614 placement (6 250 track when fields fit, longer otherwise); `SectorSite`/`MediaStore`/`Payload`/`DataField` use the real length; mismatch descriptors flagged (Steem `BytesPerSector = SectorLen`); raw path byte-identical. |
| `8c25c2d` | A6 §5 | `docs/disk-format-oracle-audit.md` | Dated amendment: batch tip 66 reader / 21 writer cases, 16 differences, the accepted 12-spt/STT/DIM cases and writer timing evidence; §4 matrix count 65→66. |
| `4ab1b1e` | A6 view mirror | `src/TheST.Emulator/View/DriveView.cs`, `DriveViewProjection.cs` | `TrackBlockFlags.VariableTime = 64` and its projection — the first gate run caught that the view's two-sided enum mirror lacked the new `BlockFlags` member. |

## 2. Witnesses, before → after

| ask | witness | `43a306b` (brief) | branch tip (`4ab1b1e`) |
|---|---|---|---|
| A1 #354 | `check-loader` STT rows; audit `stt-2track`, `write-stt-sector` | `stt-2track` payloads all `076a27c7…`; `reload_payload_matches=false` | nine payloads correct, sector-write round trip passes; audit `stt-2track` semantic witness `true`, `write-stt-sector` `reload_payload_matches=true` |
| A2 #357 | `check-loader` MSA partial; audit `write-msa-partial` | `ok=false`, `encoded_tracks=null` | `source_tracks 2`, `encoded_tracks 2`, `decoded_equal true`, geometry `firstTrack 2, maxTrack 81`; store flush reloads equal |
| A3 #358 | `check-loader` StxWriter rows; audit `stx-roundtrip-writer-flags`, real images | fixture `ReadTicks [512000]→[]`, fuzzy `1→0`, RNF `6→0`; real Pawn 180→0 etc. | fixture keeps ReadTicks/fuzzy/RNF/deleted/CRC; simple track stays simple (`flags $0000`, reloads `simple tracks:`); audit writer fixture keeps all counts; real reads keep theirs |
| A4 #359 | `check-loader` Dim rows; audit `dim-header-sides`, `dim-header-vs-bpb`, `dim-partial` | 80×1×9, 80×2×9, 78×1×9 partial | 80×2×9 full body, 72×2×10 BPB, 78×1×9 Steem-direction guess (Hatari refuses at `$0A`, recorded divergence); `$03 != 0` still refused (named reason) |
| A5 #356 | `check-loader` layout/size/reader rows; audit 12-spt cases | six fixtures refused `… has no layout row` | `.st` 491 520/983 040 rows, `.msa`/`.stx` simple/sector-only/`.dim`/`.stt` 12 all load with the compatibility flag and payloads intact; `stt-sector-12` 7 428 bytes |
| A6 #360 | `check-cadence` Revision2TimingTable; `check-loader` timing parse+write; audit `stx-rev2-timing`, `stx-writer-flags` | flag only, table never read; `TimingSource.Declared` "not applied" | cadence row asserts exact instants from independent arithmetic for a two-exception 32-block table, served bytes, CRC start, command end, no LOST, table > ReadTime precedence, write-clear/carry; `check-loader` parse → `Block.Timing` (32 values) → `StxWriter` → reload equal; audit `stx-rev2-timing` `timingBlocks 1`, track timing `1:32:124`; writer fixture source/encoded timing blocks `1`, track timing `1:32:126`; both oracles parse the output; Theme Park probe accepts (162 tracks, 14 ReadTimes, flag `timing: a revision-2 per-16-byte table is applied…`) |
| A7 #355 | `check-loader` STT rows; audit STT semantics | order9 becomes 1..9; 256 padded; 3/12 refused; mismatch served on track 0 | seven new loader rows pass: file order 2,5,7,1,4,9,3,8,6 with own IDs/CRCs, 3 sectors, 12 sectors, 256-byte block/payload with 256-byte store write, mismatched ID track byte 1 flagged, mixed raw+sector raw bytes identical; audit `stt-sector-order9`/`stt-sector-3`/`stt-sector-256`/`stt-sector-12`/`stt-track-id-mismatch` semantics `true` |
| whole batch | harness counts (`4ab1b1e`) | 93 loader, 48 stx, 41 cadence, 29 audit differences | **120 loader, 48 stx, 46 cadence, 95 view** (all PASS); audit **66 reader / 21 writer, 16 differences**, exit 0 |

Sharpest proof: the STT stride fix made the harness's own fixture stop hiding the bug (`stt-2track`'s synthetic payloads turned from all-zero hashes into nine distinct payloads and `write-stt-sector` reloaded), and the A6 cadence row's independent per-block `rint` arithmetic pinned byte instants, CRC start and command end that a rounded-once or whole-sector model cannot produce.

## 3. Traps that turned out to be real

1. **The loader and its fixture agreed on the wrong stride.** `SttReader` and `CheckLoader.SttLiteral` both used 12-byte sector entries, so `check-loader` was green while every real `.stt` parsed as zeros. A fixture written by the same session as the parser shares its mistakes — the audit's Steem transcription was the witness that exposed it. Fix both in one commit.
2. **`media.TrackCount` is a count, not `last+1`.** A partial `.msa` whose maps live at absolute tracks 2..3 has `TrackCount=2` and `MaxTrack=81`; `FirstTrack` is in `ImageGeometry`, not `DiskMedia`. Scanning present maps is the only range.
3. **A new `BlockFlags` member is a two-sided mirror.** `CheckView` compares `TrackBlockFlags` and `BlockFlags` member-for-member; `053a69f` added `VariableTime` to the model only and the first full gate run failed `view` (1 assertion). `4ab1b1e` adds the mirror and its projection. Run `check-view` after any `BlockFlags` change.
4. **STX timing record placement needs both ends.** `timingStart = max(TrackData + max(DataOffset+SectorSize), afterImage)`; `TimingSize` includes its 4-byte header; Hatari's `rint` resets `prev` every 16-byte block and uses `T = value×32+28` FDC cycles (×4 machine ticks). A whole-sector rounding or an `afterImage`-only start gives wrong instants.
5. **`Theme Park Mystery.STX` has 12 descriptors on track 2 side 0 but only 10 placed sectors in our map** (the last two are the overlapping end-of-track sectors: their ID sync is 2 bytes and the field placement window fails). Its timing record parses and the load flags `timing: … applied`, but the two VariableTime descriptors (11/12) match no `Data` block, so `timingBlocks` stays 0 on that real file; the exact table evidence is the synthetic `stx-rev2-timing` and `stx-roundtrip-writer-flags` fixtures and the cadence rows. The real-file probe remains evidence of parse/acceptance only. This is pre-existing overlapping-sector layout territory (#123/#127), not a regression from this batch; not filed as a new ticket here.
6. **A descriptor whose `Length` disagrees with its size code** is flagged and written as `Length` bytes (Steem's `BytesPerSector = SectorLen`); `MediaStore` must patch `min(site.Length, data.Length)`, and `TrackAssembler.Payload`/`TrackMap.DataField` must not cap at 512, or a 256-byte write clobbers its neighbour.
7. **`.dim`'s header is a claim, not geometry.** Validate magic and `$03 == 0`, strip 32 bytes, then body BPB → `.st` size table → Steem guess; `$0A != 0` no longer refuses; the body's trailing bytes are the medium.

## 4. The bar as it now stands

**Harness (Debug, `4ab1b1e`):** `check-loader` **120 ok, loader PASS**; `check-stx` **48 ok, stx PASS**;
`check-cadence` **46 ok, cadence PASS**; `check-view` **95 ok, view PASS** (run individually after the last
edit to each check).

**Audit suite (exit 0):** **66 reader cases, 21 writer cases, 16 reader differences**. The differences are
the recorded deliberate refusals/divergences (`st-100sec`, `st-non512`, `st-bpb-spt10` 72×2×10,
`msa-single`/`msa-partial`/`msa-overrun-*`/`msa-last86`, `dim-partial` Hatari-vs-Steem, `stx-version-2/4`/
`stx-empty`/`stx-truncated` refusals, `stt-truncated-table`, real `.msa` Steem refusals). `stx-roundtrip-*`
real images and writer fixture show zero payload/track losses and both oracle parsers accept.

**Full gate, `scripts/validate.sh`, stamp `runs/20261216T215750Z` (`TMPDIR=/opt/data/cache/scratch-354-360`):**
**1 986 `ok` rows; every functional row PASS including `view`; the only FAIL is G8** —
`8.61 ms a frame of 20.03 (budget 7.00, 7.71 on the desktop) — n 1254, 38 154.8 pops a frame`, read on a
host concurrently running sibling sessions' gates and boots (load average ~3.0–4.0; `ps` showed
`/opt/data/the-st-wt/mfp-cpu-fixes/... boot --frames 1100`, `/opt/data/the-st-wt/sound-cpu-fixes/... check-tone`,
and their `validate.sh` runs). The first run (`runs/20261216T212129Z`) additionally failed `view` on the
missing flag mirror (fixed `4ab1b1e`) and read G8 at 7.55 ms; its G8 is kept as the other host series.

**Shape check, `scripts/cpu-shape-check.sh origin/main`, stamp `runs/20261216T221914Z/shape` (child `4ab1b1e`, parent `173fd0c`):**
- corpus MAME **317 500 / 317 500 state, 317 500 exact-clock, 127 files — PASS**;
- folds **digest `6ab59f69…` / stream `ba2b2d98…`, desktop 864, 38 154.8 pops — PASS** (blessed constants unchanged, **no bless owed**);
- mono fold **digest `a7714bb5…` / stream `1fd9b6fd…`, desktop 929 — PASS**;
- interface — PASS (`cpu-surface` frozen, comment-states 0, gen.py + build ok);
- **G8 — FAIL, host reading:** parent `9.03 / 9.78 / 8.59` vs child `8.36 / 8.43 / 8.70` ms over the run,
  deltas `+0.43 / +1.15 / -0.04`, median `+0.43` ms on the desktop; on the desktop parent
  `7.94 / 7.60 / 7.97` vs child `8.37 / 8.75 / 7.93`; pops a frame `38 154.8` vs `38 154.8` — the parent
  itself is far over the 7.00 ms budget with the siblings running, so the absolute and the delta are not a
  verdict on this branch. The same host contention is named in §3 of `the-st-350-after-width-rulings.md`.

No bespoke instrumentation or temporary traces were left in the tree; `git status --short` is clean after
each commit.

## 5. Next

The batch's seven tickets are implemented on `354-360-disk-format-fidelity`; the PR carries the graded
table above. `#362–#385` are the current frontier (latest briefs on `origin/main`); `#356`/`#360`'s
owner-ruled designs are recorded in `design/disk-loader.md` §4/§5.4/§5.5/§7, and the remaining 16 audit
differences are the documented compatibility divergences, not work items.
