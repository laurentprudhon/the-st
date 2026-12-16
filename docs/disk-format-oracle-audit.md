# Disk-format oracle audit — readers and writers

**Session** 2026-12-16. Base: `origin/main` at `43a306b`
(`test(disk): oracle reader/writer audit for the five image formats (#354-#360)`), which includes the
#342/#343/#344 merge (`7853611`). The suite was re-run on `43a306b`: the same 65 reader / 21 writer
cases and 29 reader differences; the writer fixture's RNF blocks read **6** on the merged tree (the
counts below are re-taken). The concurrent STX session's #342/#343/#344 mechanisms are merged and are
not re-audited here; the audit does not duplicate them.

**Amended 2026-12-16 (batch #354–#360, branch `354-360-disk-format-fidelity`):** the seven findings
below were implemented. On the batch tip the suite has **66 reader / 21 writer cases and 16 reader
differences** (the remaining differences are the recorded deliberate refusals/divergences, e.g.
`.st` 100-sec/non-512 refusals, `.st` BPB `72×2×10`, `.msa` single/overrun/last86, `.dim`
`dim-partial` vs Hatari, `.stx` version 4/2/empty/truncated refusals, `.stt` truncated-table refusal).
The former refusals now load: `st-12spt`, `msa-spt12`, `dim-spt12`, `stx-simple-12`,
`stx-sector-only-12`, `stt-sector-12`; the `.stt` semantic witnesses (`stt-2track`,
`stt-sector-order9`, `stt-sector-3`, `stt-sector-256`, `stt-sector-12`, `stt-track-id-mismatch`)
pass; `stx-roundtrip-writer-flags` keeps ReadTime, fuzzy mask, RNF/deleted/CRC and the revision-2
timing table (source/encoded timing blocks 1, track timing `1:32:126`), and `dim-header-sides` /
`dim-header-vs-bpb` match the oracles' geometry. The measurements in §1–§3 are the pre-fix
baseline at `43a306b` and are kept as such.

**Test suite (repeatable):** `tools/disk-format-audit/` — `run_suite.py`,
`oracles.py` (independent transcriptions of the vendored oracles with `file:line`
citations), `Probe/` (a C# probe over `TheST.Emulator`'s readers/writers/store; it
changes no product code), and generated fixtures under `fixtures/` / `out/`
(git-ignored). Run:

```bash
cd tools/disk-format-audit
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build Probe/Probe.csproj -c Debug
python3 run_suite.py
```

`run_suite.py` builds `tools/image-oracle/oracle.c` (Hatari's `.st/.msa/.dim`
readers) into `out/oracle_hatari`, generates deterministic containers, drives the
repository's loader/writers on them, drives the transcription oracles, and writes
`REPORT.md` + `results.json`. The last run covered **65 reader cases** and
**21 writer cases**, including 15 real images from the scratch cache
`/opt/data/cache/disk-images/images` (never committed; copyright).

**What "based on Hatari and Steem" means here.** `.st`, `.msa`, `.dim`:
- readers are checked **byte-for-byte** against `oracles.hatari_*` and the compiled
  `oracle.c` binary, and against a Steem transcription of `diskman.cpp`'s
  `TSF314::SetDisk` path; geometry is compared from each side.
- writers are compared against Hatari's `MSA_WriteDisk` (RLE-or-raw),
  `ST_WriteDisk`/`DIM_WriteDisk`, and Steem's MSA write-back path.

`.stx`, `.stt` have no sector-image oracle (the emulators drive descriptors through
the FDC); their checks are acceptance/structure against transcribed parsers plus
**semantic witnesses** (payload hashes, track-image bytes, mask/timing/flag counts).

---

## 1. Findings at a glance

| # | format | divergence | ours vs oracles | verdict / recommendation | ticket |
|---|---|---|---|---|---|
| 1 | `.stt` | sector entry stride | ours **12** bytes; Steem/format **10** | **fix** (parser defect) | **#354** |
| 2 | `.stt` | sector-section identity | ours ignores entry IDs/order/track/side/length and synthesises 1..N × 512; Steem serves the descriptors as listed (irregular numbers, 1 KB sectors) | **follow Steem/format**; design decision | **#355** |
| 3 | all | 12 spt refused | ours refuses; Hatari/Steem accept via size heuristics | **owner ruled 2026-12-16: admit 12 spt with the Hatari/Steem heuristic** (compatibility over purity; non-closing 7 428-byte row, flagged) | **#356** |
| 4 | `.msa` | partial `.msa` writer | ours throws on encode; Steem/Hatari write (shifting to track 0) | **fix writer** to preserve `FirstTrack` (owner accepts the recommendation) | **#357** |
| 5 | `.stx` | writer round-trip | `ReadTime`, fuzzy mask and RNF status lost; simple tracks rewritten as image tracks | **owner ruled 2026-12-16: fix lost fields, preserve simple tracks, implement revision-2 timing** | **#358** |
| 6 | `.dim` | trailing body bytes | ours reads header geometry and drops the rest unflagged; oracles ignore header and read body | **owner ruled 2026-12-16: derive geometry from the body/BPB like Hatari/Steem** | **#359** |
| 7 | `.stx` | revision-2 timing table | parsed, not applied; Hatari applies, Steem ignores | **owner ruled 2026-12-16: implement revision-2 timing now** (Hatari formula) | **#360** |
| 8 | `.st`/.msa/.dim | BPB vs file/header geometry | ours file/header; oracles BPB when it validates | **keep ours** — ruled "medium is the file; BPB is a claim" | — |
| 9 | `.st` | unknown sizes / non-512 multiples | ours refuses; Hatari accepts anything, Steem guesses | **keep refusal** — size table or no guess | — |
| 10 | `.msa` | overrunning RLE run | ours refuses; Hatari clamps; Steem rejects big / accepts tiny | **keep refusal** — silent clamp/zeros is the alternative | — |
| 11 | `.msa` | real files' stored lengths | ours + Hatari ignore the stored length while decoding compressed tracks; Steem rejects two cached real files whose stored length exceeds 4 608 | **keep ours/Hatari** (real files decode byte-identically) | — |
| 12 | `.msa` | single track / last track 86 | ours + Hatari accept; Steem refuses (`Start>=End`, max 85) | **keep ours/Hatari** | — |
| 13 | `.msa`/`.dim` | partial images | ours keeps `FirstTrack` on `.msa` and used to on `.dim`; Hatari shifts (MSA) or refuses (DIM), Steem shifts | `.msa` **keep ours** per design (#357 fixes its writer); `.dim` **owner ruled body/BPB** (#359 removes header partial) | — |
| 14 | `.stx` | version / empty / truncated | ours refuses version≠3, trackCount 0, truncated records; Hatari ignores version and is unbounded; Steem accepts version≥3, no bounds checks | **keep strict** (safety, spec) | — |
| 15 | `.stt` | truncated table / bounds | ours refuses; Steem accepts with zero-filled table | **keep refusal** | — |
| 16 | writers | raw track write policy | ours copy-on-write new `.stx` for all sources; Hatari/Steem write back in place / block STT Write Track | **keep ours** — ruled copy-on-write | — |
| 17 | `.dim` writer | save support | ours in-place = Steem; Hatari's `DIM_WriteDisk` is compiled out (`#undef SAVE_TO_DIM_IMAGES`) | **ours matches Steem, better than Hatari** | — |
| 18 | `.msa` writer | compression | ours writes raw tracks = Steem's writer exactly; Hatari RLE-compresses when smaller (970 vs 737 610 bytes on zeros) | **keep raw** — valid, exact, ruled, accepted by both oracles | — |
| 19 | `.stx` reader | simple/sector-only count not in table (e.g. 12) | ours refuses; Hatari/Steem accept | part of #356 | — |

---

## 2. Reader findings in detail

### 2.1 `.st` — size table vs BPB, unknown sizes

- **Keep:** `st-360k`, `st-720k`, `st-800k`, `st-880k`, `st-1440k`, `st-82trk` all
  decode byte-identically to Hatari's oracle and agree with both oracles' geometry.
- `st-100sec` (51 200 bytes, zero BPB): ours refuses (`matches no row of the
  geometry table`); Hatari accepts and guesses `100 × 1 × 1` (spt fallback
  `TotalSectors/80`) — a geometry no real ST medium has; Steem refuses
  (`FIMAGE_WRONGFORMAT`). **Keep ours.**
- `st-non512` (737 281 bytes): ours refuses at identification (`not a multiple of
  512`); Hatari reads it as a `.st` and floors to 80×2×9; Steem also accepts
  (flooring `FileLen/512`). **Keep ours**: a non-multiple of 512 is not a sector
  image.
- `st-bpb-spt10` (720k file; BPB claims 10 spt × 2 sides × 1440 sectors, which sums
  to the file size): ours `80×2×9` + `bpb: disagrees`; Hatari and Steem both trust
  the valid-looking BPB: `72×2×10`. This is the ruled divergence
  (`design/disk-loader.md` §3.3: the medium is the file, the BPB is a claim), and
  the flag is recorded. **Keep ours.**
- 12 spt: see #356.

### 2.2 `.msa` — refusal rules, partials, and real-file quirks

- Full valid `.msa` fixtures and real `jsw-9spt.msa` / `backup-0009.msa` /
  `jet_set_willy_software_projects.msa` decode **byte-identically** to Hatari's
  `MSA_UnCompress`.
- **Stored-length quirk in real files (oracle divergence):** In the three cached
  real `.msa` files, some compressed tracks carry a stored length larger than the
  raw track (`jsw-9spt.msa`: 13 284 and 17 176 > 4 608; `backup-0009.msa`: 9 028 >
  5 120). Hatari ignores the stored length while decoding a compressed track and
  advances by the bytes it actually consumes (`msa.c:174-212`); Steem checks
  `Len > spt*512` first (`diskman.cpp:6597`) and rejects the file. Our reader
  follows Hatari and the real file wins. **Keep ours/Hatari**; a Steem-style
  length check would refuse working images.
- **Overrunning RLE runs:** `msa-overrun-big` (run 0xFFFF into 4 608 bytes) — ours
  refuses, Hatari clamps to the track and warns, Steem refuses (its output buffer
  hits `pSTBufEnd`); `msa-overrun-small` (overrun by 4 bytes) — ours refuses,
  Hatari clamps, Steem accepts (its check only trips at `trackBytes + 8`).
  **Keep our refusal** (the design's "refuse overrun rather than silent zeros",
  `design/disk-loader.md` §5.2); both oracles' clamps are repairs that hide the
  malformed stream.
- **Single-track `first == last = 0`:** ours and Hatari accept; Steem refuses
  because its header test is `StartTrack >= MSA_EndTrack` (`diskman.cpp:6576`)
  where Hatari checks `start > end`. **Keep ours/Hatari** (Steem's rule looks like
  an off-by-one in its own header validation).
- **Last track 86:** ours and Hatari accept (Hatari limit `> 86`); Steem refuses
  (`FLOPPY_MAX_TRACK_NUM_CST = 85`). **Keep ours/Hatari.**
- **Partial `.msa` (`first = 2`):** ours preserves `FirstTrack=2`, tracks 2–3,
  `geometry: partial`; Hatari decompresses the slice but `Floppy_FindDiskDetails`
  then interprets the decoded buffer as a full disk from 0 (it reported zero
  geometry for a tiny zero-BPB body); Steem shifts to track 0 and sets tracks
  `EndTrack+1`. **Keep ours** per the partial-image design ruling. The writer
  crash on this shape is #357.
- 12 spt: #356.

### 2.3 `.dim` — header authority, partials, trailing bytes

- Valid `.dim` (`dim-360k`, `dim-720k`) decodes byte-identically to Hatari's oracle
  (header strip + body) and agrees with Steem.
- `dim-used` (byte `$03 = 1`): all three refuse: ours and Steem name the reason;
  Hatari reports `not a valid DIM image`. Agree.
- `dim-partial` (header first=2, body = tracks 2–79): ours accepts with
  `FirstTrack=2`, 78 tracks; Hatari refuses (`$0A != 0`); Steem accepts but does
  not check `$0A` at all and loads the body as a full disk from 0 (78 tracks by
  its guess). The owner ruled on 2026-12-16 to derive geometry from the body/BPB
  like the oracles, so the header fields stop being geometry (planned in **#359**):
  `.dim` loads the body as 78×1×9 from track 0 like Steem (Hatari's `$0A` refusal
  becomes a recorded divergence), and the partial-header reading is removed.
- `dim-header-vs-bpb` (header spt=9; body BPB spt=10, total 1440 matching body
  size): ours keeps header `80×2×9` + `bpb: disagrees`; both oracles strip the
  header, trust the body BPB and load `72×2×10`. **Owner ruling 2026-12-16: follow
  body/BPB** — the planned **#359** change loads `72×2×10` and amends the old
  container-is-the-medium sentence for `.dim`.
- `dim-header-sides` (header says 1 side; body is a full 737 280-byte two-sided
  image with a valid two-sided BPB): ours loads `80×1×9`, decodes only the first
  368 640 bytes and ignores the rest (only `bpb: disagrees`); Hatari and Steem load
  the full body as `80×2×9`. **Owner ruling 2026-12-16: follow body/BPB** — the
  planned **#359** change loads the full body as `80×2×9`; no silent trailing
  bytes.
- 12 spt: #356.

### 2.4 `.stx` — parser strictness, shapes, and known limitations

Scope excludes #342/#343/#344 mechanisms (in flight on `4185f3c`).

- Valid sector-only, simple, image (2-byte size and 4-byte sync+size) tracks:
  accepted by ours, Hatari's parser and Steem's parser. Semantic witnesses pass:
  sector-only 9 → payload hashes match the fixture; simple 10 → 10 payload hashes
  match; image tracks → the full image bytes equal the standard 9-sector track
  generated for the fixture; blank track loads with no map; revision `$CC` carried.
- **Simple/sector-only track with 12 sectors:** ours refuses (no layout row);
  Hatari and Steem accept (Steem's `GetIDFields` synthesises IDs 1..12 with
  `RecordLength()=614`). See #356; the same physical-closure argument applies (the
  oracles' layout itself overruns a 6 250-byte revolution for 12 × 614).
- **Version:** ours accepts only version 3 (`Identify`/`StxReader`); Hatari's
  `STX_ReadDisk` checks only `"RSY\0"` (version ignored → accepts v2), Steem
  refuses `< 3` and accepts `≥ 3` (`disk_stx.cpp:270`). **Recommend keep `== 3`**
  (the only documented version; a future v4 is a deliberate change, not a silent
  acceptance).
- **Empty/truncated:** trackCount 0 and a truncated track record are refused by
  ours; Hatari's `STX_BuildStruct` and Steem's `Open` do not bounds-check records
  (they would read past the file; our test transcription guards them only to
  measure acceptance). **Keep our strict refusal.**
- **Revision-2 per-16-byte timing:** still parsed/flagged only, Hatari applies,
  Steem ignores; real `Theme Park Mystery.STX` carries it. **Owner ruled
  2026-12-16: implement it now** (Hatari's `Timing = value × 32 + 28` per 16-byte
  block, applied and round-tripped; **#360**).

### 2.5 `.stt` — descriptor stride and identity (the largest gap)

- **#354 (defect):** sector descriptors are 10 bytes in Steem and the format
  description; our reader strides 12 (`SttReader.cs:157-172`). The audit's
  correctly-built `stt-2track.stt` returns zero payload hashes for track 0 from our
  loader where Steem reports nine IDs/offsets (`102, 614, …, 4198`, length 512);
  `stt-sector-order9`, `stt-sector-256`, `stt-track-id-mismatch` fail their
  semantic witnesses the same way, and `write-stt-sector` cannot round-trip.
  `CheckLoader.SttLiteral` also reserves 12 bytes per entry, which is why
  `check-loader` did not catch this.
- **#355 (fidelity):** even with the stride fixed, `SttReader` ignores the sector
  entries' own `track`/`side`/`number`/size code/length, always lays down a
  synthetic `1..N` 512-byte track from `DiskFormat.Of(sectors.Count)`, zero-pads
  short payloads and refuses counts with no layout row (3 and 12 fixtures refused
  while Steem accepts). Steem's `GetIDFields`/`SeekSector` uses the IDs as listed
  and sets `BytesPerSector = SectorLen`; info-coach's STT description explicitly
  notes support for irregular sector numbers and 1 KB sectors. STT exists to
  carry these protections, so the recommendation is to follow Steem/format, with
  the owner deciding how the variable payload length maps onto `TrackMap`/FDC.
- Raw-section tracks work: a raw-only `.stt` loads its bytes as the track (Steem's
  `GetRawTrackData` agrees), and a two-track fixture with one sector section and
  one raw section loads both shapes.
- **Truncated track table:** ours refuses; Steem reads the missing entries as zero
  and accepts the file (`diskman.cpp:6710-6715` ignores `FREAD` failures).
  **Keep our refusal.**
- Header validation (magic, version 1, all-track flags bit 0) agrees with Steem on
  refusal of version 2 and flags-without-sector-bit.

---

## 3. Writer findings in detail

### 3.1 Sector writes

| source | ours | comparison |
|---|---|---|
| `.st` | in-place patch of the 512 payload bytes; re-read shows new payload, same size/length; oracle decodes to the patched body | matches Hatari `ST_WriteDisk`/Steem's file-handle write |
| `.dim` | in-place patch, header 32 bytes unchanged | matches Steem; Hatari's DIM writer returns false (compiled out) |
| `.msa` | `WriteSector` marks dirty; `Flush` re-encodes the media as **raw tracks**; oracle decodes to the patched image; header keeps spt/sides/0..79 | matches Steem's uncompressed MSA write-back; Hatari's writer RLE-compresses |
| `.stx` | copies the source site and its mirror (e.g. Pawn image+descriptor payload: 1 020 bytes change for one 512-byte write); reload shows new payload, other sectors preserved | Hatari writes a `.wd1772` sidecar; Steem protects `.stx` by default |
| `.stt` | patches the sector site in the file (raw section unchanged); **round-trip currently fails because of #354's mis-strided sites** | Steem allows sector writes through its file handle; blocks Write Track on STT |

### 3.2 Writers on full media

- **`.msa` full-disk encode equals Steem's writer byte-for-byte** on `.st` input
  (737 610 bytes raw track blocks, header spt/sides/start 0/last 79). Hatari's
  writer chooses RLE when smaller: on a zero-filled 720k `.st` it produces 970
  bytes while ours and Steem produce 737 610. Both outputs decode to the same
  source bytes through `oracle_hatari`/`hatari_msa`. **Keep raw** — it is legal
  MSA, exact by construction, matches Steem, and the design's §"Every track is
  written raw" ruling; compression is an optimisation, not a requirement.
- **`.msa` partial encode is broken (#357):** `MsaWriter.Encode` iterates
  `0..TrackCount-1` while partial media stores maps at absolute tracks
  `FirstTrack..LastTrack`; it throws `InvalidOperationException: the media
  carries no sector to write back`, so a sector write on a partial `.msa` cannot
  flush. Recommendation: preserve `FirstTrack` in header and iterate the real
  maps (above).
- **Raw track writes (all source formats):** ours always creates a new `.stx`
  beside the source (`WriteTrack`), leaves the source byte-identical, writes a
  sidecar for the new file, and the new file reloads. This is the ruled
  copy-on-write policy (`design/disk-drive-model.md` §5.3); Hatari/Steem write
  raw changes back into the original (Steem also blocks Write Track on `.stt`).
  **Keep ours**; documented deliberate divergence.
- **`.stx` writer fidelity (#358):** measured in `stx-roundtrip-writer-flags`
  and six real images:
  - descriptor `ReadTime` is written as 0 (`StxWriter.cs:153`): Pawn 180 → 0,
    Captain Blood 1 148 → 0, Theme Park 14 → 0, Pang 41 → 0, Turrican 124 → 0,
    fixture 16 000 µs → none;
  - `fuzzyCount` is always 0 and no mask is emitted (`StxWriter.cs:82`):
    Dungeon Master's 1 fuzzy track → 0, fixture 1 → 0; descriptor fuzzy status
    survives, which makes Hatari read mask bytes out of track data (Hatari's
    `STX_BuildStruct` sets `pFuzzyData` unconditionally for a fuzzy descriptor,
    `stx.c:1143-1145`, and `FDC_ReadSector_STX` mixes with it `:1656-1657`;
    Steem applies only when `fuzzyCount != 0`);
  - `SectorFlagRnf` is set only when no data field is present
    (`StxWriter.cs:128-130`), ignoring `BlockFlags.Rnf`: fixture RNF blocks
    6 → 0;
  - CRC and deleted status are preserved (6 → 6 each) and track bytes/payloads
    are preserved; simple tracks are rewritten as image tracks (flags change from
    synthetic gaps to as-dumped). Owner ruled 2026-12-16: fix the lost fields and
    preserve simple tracks (**#358**).
- **`.stt` writer:** neither oracle writes `.stt`; ours converts a raw track write
  to a new `.stx`, which is the generic copy-on-write rule. Keep; document.

---

## 4. Conformance suite status and what it is not

- The suite is a **matrix of 66 reader + 21 writer cases** (65 on the `43a306b` baseline) and is
  designed to be run on any tree; it includes real-image checks when the scratch cache exists and
  is skipped gracefully otherwise.
- It is **not** a complete oracle-mirroring golden suite: for `.stx/.stt` the
  checks are semantic/structural because neither oracle exposes a sector-image
  decoder; for `.st/.msa/.dim` the Python transcriptions plus the compiled
  `tools/image-oracle/oracle.c` binary are two independent witnesses.
- Two places where the two oracles disagree and we must not average them:
  1. `.msa` malformed stored lengths / RLE overruns (Hatari clamps/ignores,
     Steem rejects/truncates differently);
  2. `.stx` revision-2 timing (Hatari applies, Steem ignores) and fuzzy mask with
     `fuzzyCount=0` (Hatari uses pointer regardless, Steem checks count).
- Scope excluded: flux containers (`.ipf/.scp/.hfe`), `.stw` (not one of our five
  containers), real copy-protected boot testing (that is #127's). The #342/#343/#344
  work is merged in `7853611` and re-run here (48 ok check-stx); the simple-track
  fuzzyCount case is covered there and not duplicated in this audit's rows.

## 5. Ticket index (created 2026-12-16)

- **#354** — STT sector descriptors parsed with a 12-byte stride vs 10 in Steem (A1, fix)
- **#355** — STT sector sections lose the sectors' own IDs/order/track-side/lengths (A7; owner ruled follow Steem)
- **#356** — 12-sector-per-track media (A5; owner ruled admit with Hatari/Steem heuristic, compatibility)
- **#357** — MsaWriter.Encode throws on partial `.msa` (A2; owner accepts preserve-`FirstTrack`)
- **#358** — StxWriter drops ReadTime, fuzzy mask and RNF status, and rewrites simple tracks (A3; owner ruled fix + preserve simple)
- **#359** — DimReader silently ignores trailing body bytes (A4; owner ruled body/BPB geometry like oracles)
- **#360** — STX revision-2 per-16-byte timing table (A6; owner ruled implement now)
