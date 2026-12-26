# #527 after — `Colour60`'s line is 2 032 ticks; the reset 60 Hz block's wake moves the digests

**Session 2026-12-26 on `1e98a4d0`** (branch `527-colour60-line-ticks`, code commit `6820baa3`,
docs `5a0293d7`; merged as `159b7366` with PR **#548**; bless commit `72e21e06`; #527 closed).
The owner blessed the two digests on 2026-12-26 ("bless, merge, and handle #528 here") after the
first ask timed out; the merge, the bless and the ticket's close landed in the same sitting.

## 1. What landed

| ask | what | witness |
|---|---|---|
| A1 | `Raster.cs:111` `Colour60 = new(Line60Clocks * CycleClockTicks, 263, 34, …)` (2 032) | `RasterNow.LineTicks` 2 288 → 2 032; the SCU wraps 508 × 4 (`Raster.cs:553`) and the doc comment already said 2 032 (`Raster.cs:109`) |
| A2 | two rows in `SteDmaChecks.BlockCutIsTheChipsOwn`: the 60 Hz nominal (`LineTicks == 2_032`, `Lines == 263`, product 534 416) and the reset 60 Hz block's whole 4 175 entries (both blocks) | `check-assets` 109 → **111** ok 0 FAIL; detail line `tick 0/4175 entries, tick 534416/4175 entries` |
| A3 | the bless ask, measured on the branch (§2); blessed and cut in `72e21e06` | folds/mono-fold FAIL on the two moved digests until the bless; streams, desktops, pops, instructions and bus cycles identical |

Red proof (documented, both rows in with A1's line stashed): `check-assets` **109 ok 2 FAIL** —
`RasterNow.LineTicks=2288, Lines=263, LineTicks × Lines=601744`; `block 0: tick 0/4171 entries,
block 1: tick 534416/4171 entries`. A1 restored: 111 ok 0 FAIL; `check-sound` 126,
`check-sound-record` 33, `check-volume` 64 — unchanged, 0 FAIL. `Sound.RasterEntries` left alone
(no call site; the block is sized by the wake date, `BlockEnd`).

## 2. What moved and why

`boot --frames 1400` Debug on the branch (`6820baa3`) against the blessed constants (#538), and
re-taken fresh on the merged tree `159b7366` on each tube:

| | blessed | after #527 | moved |
|---|---|---|---|
| colour digest / stream | `6c132185…` / `d059c301…` | `fde44afc…` / `d059c301…` | digest only |
| colour desktop, pops, instructions, bus cycles, batches | 1 121, 68 251.7, 17 103 054, 40 487 532, 58 633 304 | 1 121, 68 251.7, 17 103 054, 40 487 532, 58 633 305 | batches +1 |
| mono digest / stream | `3e21ad1b…` / `7bceed69…` | `be3e0e58…` / `7bceed69…` | digest only |
| mono desktop, pops, instructions, bus cycles, batches | 1 191, 73 460.1, 17 802 497, 42 175 417, 65 017 118 | 1 191, 73 460.1, 17 802 497, 42 175 417, 65 016 066 | batches −1 052 |

The moved date is the reset 60 Hz block's turnover wake (first moved batch instant 38 912 colour:
543 312 against 543 328), dated at the field's wrap instead of 67 328 ticks past it — the brief's
trial reproduced to the digit. No stream, desktop, pop, instruction or bus cycle moved. The two
wake-chain goldens are unmoved: `check-scu-trace` PASS (`ceb186d6…`, 29 422 wakes) and
`check-mfp-trace` PASS (`53565343…`, 4 840 wakes). The bless (`72e21e06`) cut `EXPECT_DIGEST`
and `EXPECT_MONO_DIGEST` only, with the cause in the script's comment block.

## 3. The bar

- `validate.sh` → `runs/20261226T061841Z`: **PASS**, 3 860 ok, 0 FAIL; Debug and Release 0
  errors; G8 **11.08 ms** of 20.03 (budget 11.50, 10.09 on the desktop), n 1399, 68 251.7 pops a
  frame.
- `scripts/cpu-shape-check.sh 1e98a4d0` → `runs/20261226T075134Z/shape`: child `6820baa3`
  (working tree clean), parent `1e98a4d0`. Corpus **317 500 / 317 500** both columns, 127 files
  PASS; interface PASS (cpu-surface frozen, comment-states 0, gen.py Sync+Folded); G8 PASS —
  parent 11.52 / 11.14 / 11.28 vs child 11.17 / 11.12 / 11.26 ms, deltas −0.10 / −0.08 / +0.28,
  median −0.08 ms on the desktop (10.14 / 10.12 / 10.25 vs 10.04 / 10.04 / 10.53, 278 frames a
  side), 68 251.7 pops both; **folds FAIL** and **mono fold FAIL** — the two moved digests
  above, the owner's bless ask, not a regression.
- `origin/main` moved to `23d01d64` (#544, `docs/handoffs/` only) after the gate; sources
  unchanged above `1e98a4d0`. Source-tree hash
  `git ls-tree -r 6820baa3 -- src tools tests '*.sln' | sha256sum` =
  `c44f9d02a33c4c1ebf5cff457c833e36d26ed7cf227e21f0aed06b974bd0bb99` (the docs commit above it
  and the `159b7366` merge leave it equal — the machine diff vs the graded commit is empty).
- Post-bless `scripts/cpu-shape-check.sh 159b7366` on `72e21e06` →
  `runs/20261226T083253Z/shape`: **all four verdicts PASS** — corpus 317 500 / 317 500; folds
  `fde44afc…` / `d059c301…`, desktop 1121, 68 251.7 pops; mono fold `be3e0e58…` / `7bceed69…`,
  desktop 1191; G8 PASS, median 11.13 ms, delta −0.26 ms, 68 251.7 pops both; interface PASS.

## 4. Traps that turned out real

- The brief's §4 trap 4 count pattern: `check-assets`, `check-sound-record` and `check-volume`
  indent `ok` by two spaces, `check-sound` by three — count with `^ *ok ` or the check's own
  pattern.
- A sibling session's `cpu-shape-check.sh` / `validate.sh` ran on the box right before this
  gate; waited for `ps` to empty before starting the shape check (loadavg 0.33), which is why
  its G8 is green and quiet.

## 5. What is left

Nothing for #527. **#528** (the internal slot `0x44` claimed twice) was taken in the same
sitting — its own record. Then **#531** (the `Cpu.PC` study) and #546
(`scripts/hatari-shots.py`, filed by #544).
