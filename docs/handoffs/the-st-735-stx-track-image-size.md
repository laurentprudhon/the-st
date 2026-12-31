# #735 — StxReader refuses a valid Pasti .stx when the stored track image is shorter than MfmSize

> **Brief for the next sitting.** Written 2026-12-30 from the `the-st-software` catalogue workstream
> (phase 2 batch-01, triage of the 4 reader-refused images). Numbers taken on `main` at `9c74d708`
> (after the #734 brief). Ticket **#735**, open. Evidence dossier: `the-st-software`
> `data/emulation/the-st/batch-01-refused.json` (entry 4, `main` ≥ `ce4bc1e`), scripts
> `tools/emulation/stx_probe.py`, `stx_sizes.py`.
> No worktree exists yet:
> `cd /opt/data/home/the-st && git worktree add -b 735-stx-track-image-size /opt/data/home/the-st-wt/735-stx-track-image-size origin/main`
> (the shared clone has the tracked `roms/`).

## 1. the ticket and the small alternative

**#735** — `Speedball 2 (Pasti Original).stx` (1284652 B, sha256
`c2ddc582ed2993177cede7de23e289603974e4907f16aef5a8557208300430cb`) is a **valid, complete Pasti dump**
that Hatari boots to the Speedball 2 intro. `StxReader.ReadImageTrack` refuses it:

```
refused: Pasti: track 0 side 0's image is 6,227 bytes, shorter than the 6,248 it declares — a truncated record
```

15 of its 160 track records store a `TrackImageSize` below `MfmSize` (track 0: 6227 vs 6248, 21 short;
14 others: 6251 vs 6252, one short). Hatari takes `TrackImageSize` as the track length and never compares
it with `MfmSize`. Fix the reader to use the stored image size as the payload length (and grade it with a
`check-stx` fixture row).

The small alternative is nothing separate: the change is one guard and one span length in
`src/TheST.Emulator/Media/StxReader.cs` plus a fixture. The other three batch-01 refusals were broken
containers (`ac797b35` 23 trailing junk bytes, `b2fbb552` one extra zero sector, `e38894c6` a 32 KB
truncation) — those are handled by trim records in `the-st-software` `patches/`, not by reader leniency.

## 2. §0 — the one thing first

Run this block as one command string (a fresh shell does not inherit the exports):

```sh
cd /opt/data/home/the-st && git fetch -q origin \
  && git worktree add -b 735-stx-track-image-size /opt/data/home/the-st-wt/735-stx-track-image-size origin/main \
  && cd /opt/data/home/the-st-wt/735-stx-track-image-size \
  && export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
  && dotnet build TheST.sln -c Release -v q \
  && mkdir -p /opt/data/cache/scratch/735 \
  && cp ~/corpus-cache/blobs/c2ddc582ed2993177cede7de23e289603974e4907f16aef5a8557208300430cb /opt/data/cache/scratch/735/sb2.stx \
  && tools/validation-harness/bin/Release/net11.0/validation-harness image-report /opt/data/cache/scratch/735/sb2.stx \
  && tools/validation-harness/bin/Release/net11.0/validation-harness check-stx | tail -1
```

Expected on `9c74d708`: `Build succeeded.`, then the refusal sentence above, then `stx PASS` (quote its
`ok` count — the check has no row for this shape yet).

## 3. what the tree hands you

- **The file** (`c2ddc582…`, from archive.org `mean-18-the-ultimate-edition` zip
  `Speedball 2 (Pasti Original).zip`; stage with a `.stx` suffix — the blob has none):
  Pasti v3 header 16 bytes (`"RSY\0"`, `U16@4 = 3`, `trackCount = bytes[10] = 0xA0 = 160`,
  `revision = bytes[11] = 0`); track blocks from offset 16 — `U32 blockSize, U32 fuzzySize,
  U16 sectorCount, U16 flags, U16 mfmSize, U8 trackNumber, U8 recordType`, then `sectorCount × 16 B`
  descriptors when `flags & 1`, then `fuzzySize` bytes, then the track image. Flags (Hatari
  `src/includes/floppies/stx.h:83-85`): bit 0 `SECTOR_BLOCK`, bit 6 `TRACK_IMAGE`, bit 7
  `TRACK_IMAGE_SYNC` → when bit 7 is set the image header is `U16 syncPosition` + `U16 imageSize` at
  `trackData` (`trackData + 4` is the image); else `U16 imageSize` at `trackData` (+2).
- **Not truncated**: the 160 blocks sum exactly to the 1 284 652-byte file (probe: parsed end == file
  size). Track 0 `flags=0xE1`, `fuzzy=512`, `nsect=10`, `mfm=6248`, stored `imageSize=6227` (−21).
  Tracks 1-159 `flags=0xC1`, `mfm` 6251-6253, `imageSize` 6251-6252; 14 of them have `imageSize = mfm − 1`
  (tracks 8, 12, 15, 23, 26, 42, 44, 55, 64, 66, 74, 101, 119, 136). 145 of 160 tracks have
  `imageSize >= mfm`. Of the 57 `.stx` images in batch 01 this is the only one with any track shorter
  than `mfm` (`stx_sizes.py`).
- **The code** — `src/TheST.Emulator/Media/StxReader.cs`, `ReadImageTrack` (line 424):
  - line 430-431: `imageStart = block.TrackData + (block.HasImageSync ? 4 : 2)`;
    `imageSize = block.HasImageSync ? U16(bytes, block.TrackData + 2) : U16(bytes, block.TrackData)`
    — the stored image size (same fields Hatari reads).
  - line 440: `int length = block.MfmSize != 0 ? block.MfmSize : imageSize;`
  - line 446-450: `if (imageSize < length) throw new ImageLoadException("…shorter than… — a truncated record");`
  - line 452: `var data = bytes.AsSpan((int)imageStart, length).ToArray();` — reads `length` bytes, i.e.
    `mfmSize` bytes from an image that stores `imageSize`: on the 14 −1 tracks that would swallow the
    first byte of the record's timing table, on track 0 it would eat 21 bytes. So **do not just delete
    the throw** — read `imageSize` bytes.
  - Downstream `ParseTimings` already receives `imageSize: TrackImageSize(bytes, flags, trackData,
    recordStart + blockSize)` (line 236-237) — it is consistent with the stored size; only
    `ReadImageTrack` builds its span from `MfmSize`.
- **What Hatari does** — `hatari/src/floppies/stx.c`: lines 1092-1104 set
  `TrackImageSize = U16(pTrackData + 2)` and `pTrackImageData = pTrackData + 4` on sync tracks (or
  `U16(pTrackData)` / `+2` without sync); lines 1421 and 1504 set `TrackSize = pStxTrack->TrackImageSize`;
  `MfmSize` is never compared with it. Booted headless (`SDL_VIDEODRIVER=dummy`, EmuTOS 1.4 UK, 5000
  VBLs): the Speedball 2 intro screen ("ATTEMPTING TO REGAIN PUBLIC INTEREST") — the image is good.
- **The check** — `tools/validation-harness/CheckStx.cs` (`check-stx`): descriptor/size/flags/fuzzy/
  duplicate fidelity at the FDC with literal fixtures; no row yet for a stored image shorter than
  `MfmSize`. The synthetic `.stx` writer is `StxWriter.cs`; a fixture is a literal byte array plus the
  boot/read assertions, no owner image.

## 4. the ticket's asks (in order)

1. **Fix the payload length** in `ReadImageTrack`: keep the bounds refusal (`imageStart + imageSize >
   bytes.Length`), drop the `imageSize < MfmSize` refusal and read `imageSize` bytes from `imageStart`
   (e.g. `int length = imageSize > 0 ? imageSize : block.MfmSize;` and keep `block.MfmSize` as the
   declared track length where it is used for the map / long-track flags). If the track is shorter than
   the sectors' descriptors expect, the existing descriptor placement still applies — the descriptor is
   the authority for where a sector is and what it holds (the method's own doc). Update the comment
   that says the shorter image is "a truncated record".
2. **Grade it in `check-stx`**: add a synthetic Pasti fixture with an image track whose stored
   `TrackImageSize` is 1 byte below `MfmSize` (and one 21 bytes below, the track-0 shape) and a sector
   in it: `image-report`/`check-stx` must accept it and read the sector payload intact (the 1-byte-short
   case catches the read-past-image bug: assert the last sector's payload byte and that the timing table
   parsed from the true image end). Keep a row for the genuinely truncated record (block bounds past the
   block/file) still refused. Re-run `check-stx` after the last edit and quote its own `ok` count.
3. **Re-take the reproducer** with the fixed Release harness: `image-report` on the staged Speedball 2
   `.stx` must accept it (160 tracks, report the geometry/digest it now prints), and
   `boot --floppy sb2.stx --frames 5000 --keep-frames` under EmuTOS 1.4 UK must reach the Speedball 2
   intro screen class (Hatari's reading at 5000 VBLs); TOS 1.62 UK likewise if it boots. Do not commit
   the image.
4. **Update the ticket** (#735) with the before/after (`image-report` sentence → accepted, the
   `check-stx` count, the boot screenshot hash), and the-st-software batch-01 refusal record entry 4
   (`final_status` → resolved when tested).

## 5. the bar to reproduce

- On `9c74d708` before the change: `dotnet build TheST.sln -c Release -v q` succeeds; `check-stx` PASS
  (quote its `ok` count); `image-report` on `c2ddc582….stx` prints the refusal.
- After the change: `check-stx` PASS with the new rows (quote `grep -c '^  ok  '`); `image-report`
  accepts `c2ddc582….stx` and prints a digest; the 5000-VBL boot shows the intro; `scripts/validate.sh`
  PASS (build both configurations first). `git diff --stat` must show only
  `src/TheST.Emulator/Media/StxReader.cs`, `tools/validation-harness/CheckStx.cs` and docs/skill files;
  no image bytes committed.

## 6. traps

- **`MfmSize` is also the "long track" test**: `block.MfmSize > DiskFormat.DoubleDensityLength` (line
  ~310) flags long tracks and picks `highDensity`; keep using `MfmSize` there — only the payload span
  length changes.
- **`ParseTimings` boundary**: it is given the stored `imageSize` already; a fix that passes `length`
  (MfmSize) there instead would compute `afterImage` 1/21 bytes late and parse timings from inside the
  image. Leave line 236-237 as it is.
- **The 1-byte case is the subtle one**: `imageSize = 6251`, `mfm = 6252` — reading `mfm` bytes from the
  image spills one byte into the timing table, so a fix that merely relaxes the throw keeps a silent
  corruption. Assert the last payload byte in the check.
- **Not a track-length change**: the track image is a raw MFM image with the same 6 251-6 252-byte
  cadence the other tracks declare; do not synthesise gaps or rescale the map.
- **Do not generalise into leniency for malformed `.st`**: the three broken batch-01 containers have
  trim records in `the-st-software` `patches/` (`vroom-cr-empire-a-trailing-23-bytes`,
  `speedball2-replicants-st-amigos-extra-zero-sector`); adopting Hatari's BPB-driven `.st` geometry is a
  separate ruling (see the patches' README, "General mechanism alternative").
