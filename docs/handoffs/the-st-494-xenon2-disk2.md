# #494 — Xenon II after the disk-2 request: the guest loops on track 0 of disk 2 and never leaves the prompt

> **Brief written 2026-12-21 on `origin/main` `c068f707`** (owner's sitting round 3, ticket #412;
> siblings #492 braindamage after the 3D part and #493 Gods disk 1). The owner's sentence, verbatim:
> *"Xenon II runs well until it asks for disk 2, then seems to be stuck in a loop between sector 0
> and 5 of track 0 of disk 2"*
>
> **Load `the-st-machine-debugging`** (`references/process.md`, `references/tools.md`) and read the
> records of the two landings that got Disk 1 this far: `docs/handoffs/the-st-338-after-stx-readtime.md`
> (§ the STX ReadTime carrier, the CopyLock check on track 0 sectors 1 and 6) and
> `docs/handoffs/the-st-339-after-scu-counter-pair.md` (the `$FF8207` read). `the-st-handoffs`
> governs the landing.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-494; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 494-xenon2-disk2 /opt/data/the-st-wt/494-xenon2-disk2 origin/main
cd /opt/data/the-st-wt/494-xenon2-disk2
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-probe check-trace-diff check-fdc check-phases check-bus check-reset check-host-reset; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ')"
done
```

Expected readings (re-taken on `c068f707`, 2026-12-21):

```
check-probe        42 ok
check-trace-diff   18 ok
check-fdc          80 ok
check-phases       14 ok
check-bus          24 ok
check-reset        25 ok
check-host-reset   23 ok
```

## 1. What the tree hands you (measured on `c068f707`)

| fact | value |
|---|---|
| the images | `/opt/data/the-st/store/0658b248609a54fe.stx` — "Xenon II - Megablast (Disk 1 of 2).stx", 932 682 B; `/opt/data/the-st/store/635736713dd053fb.stx` — "Xenon II - Megablast (Disk 2 of 2).stx", 933 010 B; both Pasti `.stx` |
| what is already green | Disk 1 boots: #338 (whole-sector STX `ReadTime` applied) and #339 (the SCU counter pair) — it reaches the Bitmap Brothers splash at frame ~3 000 (`boot --frames 3000 --floppy store/0658b248609a54fe.stx`, `pc=040b8e`, `disk_commands=372`; #338's record) |
| Disk 1 alone, 6 000 frames | `analysis-cli probe --floppy store/0658b248609a54fe.stx --frames 6000 --frames-csv --fdc-log`: the picture digest becomes **static at frame 2 973** (`sha16 82EB132877247005`, unchanged through 6 000); `pc=041448`, 55 878 781 instructions; the `fdc.txt` last 120 rows alternate command bytes **`0x13` and `0x80`** every ~7.6M ticks (~12 frames) |
| Disk 2 inserted at frame 3 000 | `--insert-at 3000:/opt/data/the-st/store/635736713dd053fb.stx --frames 3600`: the digest stays `82EB132877247005` at 3 100 / 3 300 / 3 600; `pc=041440`; the `fdc.txt` is then **`0x80` only**, one every ~25.6M ticks (~40 frames) — a short repeating read loop on track 0 (the owner's page readout: sectors 0–5) |
| the instruments | `analysis-cli probe` (`--fdc-log`, `--frames-csv`, `--picture-at`, `--trace`, `--call-lo/--call-hi`, `--ring`, `--peek`, Debug-only `--write-watch/--read-watch` on `$FF8604`/`$FF8606`), harness `boot --insert-at`, `scripts/hatari-oracle.py` (swap poll, `--disk-a/--disk-b`), `tools/disk-fdc-audit` for the STX descriptor side |
| the constraint | the images are untouched; a `src/TheST.Machine` fix moves the folds and needs the owner's blessing |

## 2. The measurement — the prompt, the swap, the loop

```sh
A=tools/analysis-cli/bin/Release/net11.0/analysis-cli
O=/opt/data/cache/scratch-494; mkdir -p $O
$A probe --floppy /opt/data/the-st/store/0658b248609a54fe.stx --frames 3000 \
   --dir $O/prompt --frames-csv --fdc-log --picture-at 2972,2973,3000
$A probe --floppy /opt/data/the-st/store/0658b248609a54fe.stx \
   --insert-at 3000:/opt/data/the-st/store/635736713dd053fb.stx --frames 3600 \
   --dir $O/swap --frames-csv --fdc-log --picture-at 3100,3300,3600
```

The prompt screen is the static digest `82EB132877247005` from frame 2 973; the guest sits in the
`0x0414xx–0x0416xx` block (the `0x041502/0x04150a/0x041608/0x04160a` PCs dominate the last rows).
After the swap the digest never changes: the prompt is never left. `fdc.txt` is command byte + time
+ sequence only — for the sector the loader asks for, watch the FDC command register with a Debug
probe: `--write-watch FF8604:FF8604 --watch-from 2990 --watch-to 3300` (cycles.txt; Debug is ~6×
slower than Release, so this window is enough) or read the FDC's own command log through the seam.

**What is ruled out**: Disk 1's boot (#338/#339, the splash is reached); the audio; the #493 Gods
loader — unrelated.

## 3. The asks, in order, with the observation that decides each

1. **What does the swap deliver?** Does the guest see disk 2 at all — is the read of track 0
   returning the right sector IDs and data, and what status does the FDC answer (RNF / CRC / no
   data)? Take the `$FF8604` watch (above) and the status bytes the guest reads back; check that the
   drive's media change at frame 3 000 cleared/kept the right state (the drive's own side/track
   after the swap, the media-change latch — `check-disk-mediach` is green on the tree).
2. **The disk-2 track-0 STX descriptors**: read them with `tools/disk-fdc-audit` (or the loader's
   STX parse) for track 0 side 0: sector IDs, sizes, `ReadTime`, fuzzy/duplicate flags (#338, #342,
   #343, #344 were the STX defects of Disk 1's family). Compare with what Hatari+Pasti delivers on
   the same read: the oracle's swap poll (`scripts/hatari-oracle.py --disk-a … --disk-b …`) runs
   the same two disks in Hatari and breaks at the same loop PC (`0x041448`, `0x041502`, `0x04150a`).
3. **The loader's check loop**: if the read data/timing differ from Hatari's, the loop is a
   CopyLock-style timing check or a sector-check that fails — the same shape #338 fixed for Disk 1's
   track 0 sectors 1 and 6 (measured `ReadTime` 16 404 µs vs 17 172 µs). The witness is the read
   duration the guest measures vs Hatari's.
4. **If the loop is the guest's own retry**: identify the branch at the dominant PC (`0x041502` /
   `0x04150a` / `0x041608`) with the probe's `--trace` and a RAM dump (`--ram-at 3000,3100`), and
   compare with Hatari's RAM at the same breakpoint (`--ram-a/--ram-b` in `trace-diff`).

## 4. Instruments

- `analysis-cli probe`: `--floppy`, `--insert-at F:PATH`, `--frames`, `--fdc-log`, `--frames-csv`,
  `--picture-at`, `--trace F0:F1`, `--call-lo/--call-hi/--call-max/--call-from/--ring`, `--peek`,
  `--ram-at`, and Debug-only `--write-watch/--read-watch`/`--watch-from/--watch-to`. A Release probe
  of 6 000 frames is ~1 m 47 s.
- `scripts/hatari-oracle.py` — the ladder, swap poll, trace window, per-hit RAM dumps, `.bmp`
  screenshot, timeline JSON (`--self-check` is what the gate runs). Hatari applies whole-sector
  `ReadTime` (the #338 correction); the revision-2 per-16-byte table is a documented limitation
  shared with Steem (`design/disk-loader.md` §7).
- `tools/disk-fdc-audit` — the FDC/disk-side instrument (STX descriptors, read paths).
- **Does not exist yet**: an `fdc.txt` row carrying the track/sector/status of each command — the
  `$FF8604` watch is the stand-in today; if you add the field, it is an instrument ticket of its own.

## 5. The row that would catch it

- A disk-loader/FDC fix: its unit row in `check-fdc` (80 `ok` today), `check-loader`, `check-cadence`,
  `check-disk-mediach`, `check-drive` — red on `c068f707` before the fix and green after, per the
  skill's red proof. Quote the counts you take, not these.
- The replay witness in the record: `probe --floppy 0658… --insert-at 3000:6357… --frames 3600`
  (or the `boot --insert-at` of the same two images) leaving the prompt — the digest changes after
  frame 3 000 — and the FDC command sequence beside Hatari's for the same bracket.

## 6. What the fix costs in pair terms

A `src/TheST.Machine` fix (floppy, FDC, media-change) moves the guest's timing or state ⇒
`run.digest`/`run.stream` move and need the owner's blessing: quote `boot --frames 1400` (Debug)
on the branch beside `scripts/cpu-shape-check.sh`'s constants, both tubes, and the two wake-chain
goldens (`check-scu-trace`, `check-mfp-trace`). A docs/instrument-only landing moves nothing.

## 7. Traps

1. **`.stx` sectors are not plain `.st` sectors**: descriptors carry `ReadTime`, fuzzy masks,
   duplicate IDs and sizes — #338/#342/#343/#344's family; read the record before assuming the
   loader's data is the image's.
2. **The probe's `--floppy` cannot be remounted**; the swap is `--insert-at F:PATH` (no `:PATH`
   remounts `--floppy`). The owner swaps in the page's drive; the same frame boundary is the
   probe's `--insert-at`.
3. **The prompt digest is a pictures measurement, not a stuck-frame claim**: the probe's
   `frames.csv` `sha16` is the picture digest — `82EB132877247005` from frame 2 973 is the prompt
   screen (verify with `--picture-at 3000`).
4. **A Debug probe is ~6× slower**; use Release for the replay and Debug only for the short
   `$FF8604` write-watch window.
5. **`fdc.txt` rows are command byte, time and sequence only** — no track/sector; the page's
   readout ("track 0 · sector 0–5") is the guest's requests, not in the log.
6. **Hatari is realtime**: the oracle takes its own breakpoint ladder; `--fast-forward` loops the
   AMEN starfield; screenshots are `.bmp` only.
7. **The `--frames` are harness tick slabs**, 641 024 ticks each; frame numbers are this tree's
   (the prompt at 2 973 on `c068f707`).

## 8. Reading list

- `docs/handoffs/the-st-338-after-stx-readtime.md` (the ReadTime carrier, CopyLock, the Steem audit),
  `docs/handoffs/the-st-339-after-scu-counter-pair.md` (the `$FF8207` read).
- `design/disk-loader.md` §5.4/§7 (the ReadTime ruling and the STX descriptor format),
  `design/disk-drive.md` (media change), `design/floppy.md`.
- `the-st-machine-debugging` — `references/process.md`, `references/tools.md` (probe flags,
  Hatari protocol, witnesses).
- Ticket #338, #339, #342, #343, #344, #398, #399, #409 (the FDC/STX family), #412 (the sitting).
