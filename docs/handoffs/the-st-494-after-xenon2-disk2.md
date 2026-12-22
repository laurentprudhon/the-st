# the-st — #494 after: Xenon II disk 2 — the STX field across the index, placed around the track

**Repo**: branch `494-xenon2-disk2`, worktree `/opt/data/the-st-wt/494-xenon2-disk2`; code commit
`472566a6` (fix) + `b8b8232a` (record and brief), **merged as `fca2a532` on `main` 2026-12-22** on
the owner's word ("merge"), over `origin/main` `4ed78f59` (PR #502). The gate ran on `2472dd7b`
(on `7ba0288c`); the tip had been rebased onto the docs-only inbound (#496, #498) and its message
reworded for one count corrected here — the compiled sources are byte-identical to the graded tree
and to the merged tree (`git ls-tree -r <sha> -- src tools tests '*.sln' | sha256sum` =
`cc747da3a161750e6572d32916b2d22458a8689ae32674e3b809d99adfef2fa7` on `2472dd7b`, `472566a6` and
`fca2a532`). `date -u` = 2026-12-22T05:48Z.
**Ticket**: #494 (bug), owner's round-3 sitting (#412). Owner's sentence, verbatim: *"Xenon II runs
well until it asks for disk 2, then seems to be stuck in a loop between sector 0 and 5 of track 0
of disk 2"*.
**Session**: defect fix, Hatari oracle cross-check, unit rows, residue filed (#501).

## 1. Root cause and what landed

One mechanism, in the STX reader and the track description, not in the FDC.

- Xenon II disk 2's track 0 side 0 (`store/635736713dd053fb.stx`, track block 0, 6 295 bytes) is a
  Pasti track image whose hidden-sync bytes (`$14 A1 A1`, `design/disk-loader.md` §13) decode to
  no field, so each descriptor's field is placed from its `bitPosition`. Its ten descriptors are
  sectors 2..10 then sector 1 at `bitPosition` 50 152 (byte 6 269): its field starts at byte
  6 253, its IDAM sits at 6 268, and its data field crosses the index — data mark at byte 17,
  payload 18..529, CRC 530..531.
- `StxReader.ReadImageTrack` guarded the placement with `start + layout.SectorBytes <= length`
  (6 253 + 614 > 6 295), so that one field was dropped: the loaded track 0 carried **9 ID and 9
  Data blocks** (sectors 2..10) and no sector 1. The FDC's Search for sector 1 missed and answered
  RNF after its four-revolution window (40 frames a command); the guest's prompt loop (CopyLock
  loader: read track 0 sector 1 into `$6760E`, check `$67610 == "X2B "`, repeat) never saw the
  marker and issued one Read Sector every 39.94 frames forever — `fdc.txt` on the base: 14 `$80`
  commands across the 600 frames after the swap at 3 000, nothing else, the picture static.

Landed in `472566a6` (the one code commit):

| file | change |
|---|---|
| `src/TheST.Machine/Chips/DiskFormat.cs` | `FieldBytes` (how many bytes `WriteField` writes) and `WriteFieldCircular`: the same field bytes laid at a circular offset |
| `src/TheST.Machine/Chips/DiskMedia.cs` | `DiskLayout.Describe`: a data mark is attributed to the ID field ahead of it on the circle — the walk seeds sector and size from the track's last ID field, so a wrapped data mark (scanned before its own ID) keeps its sector, size, `ReadTime` and flags |
| `src/TheST.Emulator/Media/StxReader.cs` | `ReadImageTrack` places a field whose span fits the track (`FieldBytes <= length`) circularly when `start + fieldBytes > length`; `start` taken modulo the track length |
| `src/TheST.Emulator/Media/SttReader.cs` | reuses `DiskFormat.FieldBytes` instead of its own copy of the formula |
| `tools/validation-harness/CheckStx.cs` | `#494` section (6 rows) |
| `design/disk-loader.md` | §5.4 amended 2026-12-21 (#494) |

Disk 2 track 0 now loads **10 Idam + 10 Data blocks**: sector 1 Data at offset 17 with ReadTicks
524 928 (its descriptor's 16 404 µs), Idam at 6 268. Disk 1 track 0 unchanged (10 + 10).

## 2. Witnesses before / after

| witness | base (`7ba0288c`) | branch (`2472dd7b` / `472566a6`) |
|---|---|---|
| `check-stx` #494 rows | 6 FAIL (no Data block for sector 1; FDC still BUSY at the declared end, status `$81`) | 6 ok; `check-stx` **67 ok** (61 + 6) |
| real image, track 0 map (scratch `stxdump`) | 9 Idam + 9 Data (sectors 2..10) | 10 + 10; sector 1 Data at offset 17, ReadTicks 524 928; Idam 6 268 |
| replay `probe --floppy 0658… --insert-at 3000:6357… --frames 3600` | digest `82EB132877247005` at 3 100 / 3 300 / 3 600; `pc=041440`, 33 269 642 instructions; fdc after the swap: `$80` only, 14 commands one per 39.94 frames (RNF retry) | digest `82EB132877247005` through 3 168, **changes at 3 169** (`435726923B6DF50E`, `pc=007404`, pixelDiff 148 906) — the XENON 2 MEGABLAST title; 3 300 `8947DA702D1AA803`, `pc=008214`; 3 600 `25B83BFBD117B47A`, `pc=007f7e`, 37 975 393 instructions; fdc after the swap: `$80` at 1 950 888 400 then `$d0` at 1 952 813 952 — no retry |
| frames.csv through frame 3 000 | — | byte-identical to the base (0 rows differ) |
| Hatari 2.6.1-devel + Pasti, same two `.stx`, emutos-1.4 | — | prompt state `$426E2 = 0006 760e 0000 0040` at 59.4 s; disk 2 swapped in; breakpoint `$41454` (after the `X2B ` check) hit at 60.7 s; RAM at the hit: `$6760E` = `601c58324220` (`"X2B "` at `$67610`); evidence in `/opt/data/cache/scratch-494/hatari-xenon/` |

**The sharpest proof** is the loaded-track census beside the digest change: the map goes 9+9 → 10+10
with sector 1's Data block at offset 17 carrying its ReadTime (the mechanism), and the guest's own
prompt loop then passes its `X2B ` test and the picture leaves the prompt at 3 169 (the symptom,
gone). Hatari agrees at the guest level: the same check point (`$41454`) fires after the swap with
the same payload marker in RAM.

Pictures: `/opt/data/cache/scratch-494/swap-fixed/picture-3300.png` and `picture-3600.png` (Xenon II
Megablast title with starfield), `picture-3000.ppm` the prompt screen ("INSERT OTHER DISK").

## 3. Found beside the ticket

- **Filed as #501**: after #494, a read of an index-crossing sector starts its data one revolution
  early when the command's head is in bytes 0–17 or 6 269–6 294 of the 6 295-byte track (44 of
  6 295 phases, 0.70 %). `Floppy.Search` computes `dataStart = NextByteInstant(dam + 1, at)` from
  the circular data-mark offset and drops the revolution the found IDAM lies in; the bytes and the
  status stay right, only the completion instant is ~1 rev early (measured table in the issue). Not
  this ticket's witness — the swap replay's read starts at a mid-track head phase and completes cleanly.
- `SttReader`'s inline field-bytes formula moved into `DiskFormat.FieldBytes` in the same commit.
- Nothing else found.

## 4. Traps that were real

1. **A dropped index-crossing field is invisible until the FDC reads it.** The image loads, disk 1
   boots identically (frames.csv identical through 3 000) and the loader reports nothing; the
   symptom is an RNF retry cadence on the FDC log (`$80` every 39.94 frames = four revolutions at
   the track's 200 ms) with the picture static.
2. **`Describe` scanned linearly.** Once the field is placed circularly, the wrapped data mark is
   scanned *before* its own IDAM: without seeding the sector walk from the track's last ID field the
   Data block takes sector 0, `DataBlockFor` misses it and ReadTicks/flags never reach the field.
3. **The first seek after the prompt's idle is slow by design**: the prompt loop reads every ~12
   frames, the motor drops after nine idle revolutions, and the first seek then pays six
   revolutions of spin-up (1.2 s) + 79 × 3 ms steps = 1.437 s = 71.7 frames before its `$80`
   arrives; that gap in `fdc.txt` is the model's motor rule, not a hang.
4. **Hatari on the Xenon II swap**: poll the game's own prompt-state word `$426E2`
   (`0006 760e 0000 0040`) to time the disk swap; arm `b pc = $41454 :trace :once :file` for "left
   the prompt". The breakpoint fires 1.3 s after the swap; the `:file` screenshot runs before
   `$41454` executes, so it still shows the prompt.
5. **G8 is a host reading on this box today** — see the bar below; quote the parent alone and the
   sibling caught.

## 5. The bar, stamped

- **Shape check** on `2472dd7b` (clean tree; `runs/20261221T233500Z/shape`; parent `7ba0288c`):
  corpus **317 500 / 317 500 state and exact-clock, 127 files — PASS**; colour fold **90dd15a9… /
  d9c67e7d…, desktop executed 1 121, 68 221.3 pops a frame — PASS**; mono fold **f51dbedf… /
  fd8dcfd0…, desktop 891 — PASS**; interface PASS (cpu-surface frozen, comment-states 0, gen.py
  Sync+Folded + Release build); **G8 FAIL**: parent `12.64 / 11.87 / 11.86` vs child `12.41 /
  12.03 / 11.99` ms over the run, deltas `-0.39 / +0.50 / -0.14`, median **-0.14 ms on the desktop**;
  on the desktop `11.45 / 10.53 / 11.12` vs `11.06 / 11.03 / 10.98` (278 vs 278 frames a side);
  pops a frame `68 221.3` both. The red is the absolute sub-row (child median 12.03 > 11.50), and
  the parent's own absolute is over the budget too: **parent alone**, same host, quiet box
  (loadavg 0.83 → 1.16), one `Release boot --frames 1400` on `7ba0288c`: **12.46 ms** a frame,
  desktop 11.20, frames 1 399, `68 221.3` pops. No regression; folds and pops unmoved: **no bless
  owed**.
- **`scripts/validate.sh`** (clean tree, stamp `runs/20261221T234434Z`): **3 074 `   ok` rows, 1 FAIL
  — G8 only**: 12.84 ms a frame of 20.03 (budget 11.50, 13.24 on the desktop), n 1399, 68 221.3
  pops. A **#493 sibling session's boot** was running at the time (`boot --frames 15000 --floppy
  /opt/data/the-st/store/b5a61f03c83e504c.stx --out /opt/data/cache/scratch-493/gods`, pid
  1515037). Every other row green, incl. `stx 67`, `fdc 80`, `loader 120`, `cadence 46`, `drive
  96`, `disk-mediach 8`, `rebuild 39`, G1–G9, L1.
- Quick readings on the tip `472566a6` (re-taken after the rebase onto `4ed78f59`; sources
  byte-identical to the graded tree, `cc747da3…`): `check-probe 42`, `check-trace-diff 18`,
  `check-fdc 80`, `check-phases 14`, `check-bus 24`, `check-reset 25`, `check-host-reset 23`,
  `check-stx 67`, `check-loader 120`, `check-cadence 46`, `check-disk-mediach 8`, `check-drive 96`.
- The machine diff: `git diff --stat 7ba0288c 472566a6 -- src/TheST.Machine` touches
  `Chips/DiskFormat.cs` and `Chips/DiskMedia.cs`; the boot path loads no image and the folds above
  are the proof — moved: nothing.

- **Merged-tree proof** (`fca2a532`, fresh worktree): sources hash `cc747da3…` (identical to the
  graded tree); the quick readings re-taken identical: `check-probe 42`, `check-trace-diff 18`,
  `check-fdc 80`, `check-phases 14`, `check-bus 24`, `check-reset 25`, `check-host-reset 23`,
  `check-stx 67`, `check-loader 120`, `check-cadence 46`, `check-disk-mediach 8`, `check-drive 96`;
  the witness replay re-taken on the merged tree gives
  the same `pc=007f7e`, 37 975 393 instructions, digest `82EB132877247005` through 3 168 and
  `435726923B6DF50E` at 3 169 (`pc=007404`), fdc `$13` → `$80` → `$d0`; `boot --frames 1400`
  reads digest `90dd15a9…` / stream `d9c67e7d…`, desktop 1 121, 68 221.3 pops a frame — the
  blessed pair. After this merge `main` moved on (`24bbbf44` Merge #493 — the FDC's DRQ level on a
  cancel; `324011ca` the #501 brief): re-taken on `324011ca`, the same witness replay (`pc=007f7e`,
  37 975 393 instructions, `435726923B6DF50E` at 3 169, fdc `$13`/`$80`/`$d0`), the same fold
  (`90dd15a9… / d9c67e7d…`, desktop 1 121, 68 221.3 pops) and the quick readings identical except
  `check-fdc 83` (its three new rows).

**The one red row was G8, and it is the host reading quoted above** (parent alone over budget on a
quiet box, deltas inside slack, pops identical, fold constants matched). It was named in PR #502
and on the ticket; the owner said "merge" (2026-12-22) and the PR merged as `fca2a532`.

## 6. Closing state and next

- #494: merged as `fca2a532` on `main` (2026-12-22), PR #502; ticket closed the same day with the
  merged-tree proof in its closing comment.
- Next tickets: **#493** (Gods disk 1 hangs on LOADING GAME) and **#492** (braindamage after the 3D
  part) — the round-3 siblings' briefs are already on `main` (`the-st-493-gods-loading-again.md`,
  `the-st-492-braindamage-after-3d.md`); a sibling session was already running #493's boot during
  this sitting's gate. **#501** is the new residue ticket from this sitting; **#490** and
  **#485–#487** are the named parallel alternatives. #496/#498 (Rick Dangerous S6/S7) landed on
  `main` while this sitting ran.
