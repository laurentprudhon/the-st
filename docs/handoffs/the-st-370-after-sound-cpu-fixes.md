# #370–#377 after-record — the sound subsystem as the CPU sees it

**Branch** `sound-cpu-fixes`, rebased onto `origin/main` (`7553e07`, the
`#387–#391` video landing merge; the code above the brief's base `5e5f180` is the
`#354–#360` disk landings and the `#387–#391` video fixes; every rebase left
the boot pair byte-identical and the folds PASS). Base at the brief: `5e5f180`.

**Commits (this branch, above the suite commit `a48d394`)**:

- `41eaea6` fix(sound): #370/#371 — PSG register interface and R7 port directions
- `f1b4080` fix(sound): #372/#373 — DMA register masks, 22-bit address width, stopped count and word cycles
- `d94399e` fix(sound): #374/#375 — 64-byte sound page decode and SNDCS byte lanes / SAMPMOD mask
- `5f8bd0a` fix(sound): #376 — Microwire shift read-back is left-shifted; data writes while busy are ignored
- `ff012dd` fix(sound): #377 — an empty frame with repeat=1 is the degenerate loop, not a boundary
- `9f23cc8` test(scu): adapt check-scu-registers to the #372/#373 sound masks and stopped count
- `fc5309b` bless(#370–#377): the boot wake chains re-blessed after the sound fixes

## Witnesses

| check | before | after |
|---|---|---|
| `check-sound-oracles` | PASS — 302 checks; 41 divergences vs both oracles, 16 oracle splits | PASS — 302 checks; **3 divergences vs both oracles** (the three sustained `ours-right` rows: `scn.mw.mask_during`, `scn.sint.gpip_while_playing`, `scn.sint.boundary_gpip`), 16 oracle splits |
| `check-sound-boundary` | PASS | PASS |
| `check-sound` | PASS | PASS (gains `TheEmptyLoop`, `TheShift` word<<bits value) |
| `check-ste-identity` | PASS (eleven register bytes answer, all other page bytes fault on read) | PASS (sixteen register bytes answer; other bytes of the 64-byte block read `$FF`; `$FF8940+` read and write fault; exit text updated) |
| `check-io-widths` | PASS (4 named divergences) | PASS (page sweep: 64 answering bytes, 192 read/store faults; base/top mask row; SAMPMOD `$0083`; registry reclassified, D6 narrowed to `$FF8900` + ACIA odd aliases) |
| `check-scu-registers` | PASS | PASS (bus-path row updated for the sound masks and stopped count) |
| `check-io-polls`, `check-view`, `check-tone` | PASS | PASS |
| Debug / Release builds | 0 warnings / 0 errors | 0 warnings / 0 errors |
| `check-scu-trace` / `check-mfp-trace` | PASS (old goldens) | PASS after re-blessing the two boot-chain goldens: SCU `221ab3b1… → 0c98936f…`, 4,043,840 → 4,043,840 wakes; MFP `fbf32814… → ae2da066…`, 125,783 → 125,783 wakes; both ladders agreed to 6 frames, first moved at 12; scripted legs unchanged |
| `scripts/cpu-shape-check.sh origin/main` (pre-bless `f4a479a`; rebased runs `runs/20261217T000721Z/shape` and `runs/20261217T001509Z/shape`, parent `c6820a0` / `7553e07`) | — | corpus MAME 317 500 / 317 500 state, 317 500 exact-clock, 127 files PASS; folds PASS after bless (`04b9ca02…/ac7c9a06…`, desktop 864); mono fold PASS (`57ae3ca4…/5ad06e5a…`, desktop 929); interface PASS; G8 host red (parent over budget too, desktop delta median +0.12 / +0.21 ms inside +0.3 slack) |
| `validate.sh` (clean tree, rebased) | — | `runs/20261216T230307Z`: all rows PASS except G8 — 7.20 ms/frame (budget 7.00, desktop 6.72), n 1254, pops 38 154.8 (2.48 a bus cycle), run under sibling `validate.sh` sessions at loadavg ~3; the parent reads over budget at the same load (shape series below). Gate quoted on `fc5309b`; this record commit is docs-only. A second clean-tree run `runs/20261216T232259Z` on `4cae379` read 8.38 ms/frame (desktop 7.54), same only-G8 red with loadavg still ~3 from sibling `validate.sh` sessions. |

### Remaining oracle splits / sustained divergences (left as documented)

- `scn.mw.mask_during` — `ours-right`: mask write during a transfer aborts
  (study §4.6 / Systematic Error demo); both oracles ignore/deny.
- `scn.sint.gpip_while_playing`, `scn.sint.boundary_gpip` — `ours-right`: the
  memo's 480 ns pulse, not the oracles' XSINT level.
- `scn.mw.late_530` — `hatari-right`: Steem's 576-tick latency is its own hack.
- High-lane / unused-lane splits kept `open` (do not invent a value):
  `dma.scntl.word_mask`, `dma.scntl.byte_lanes`, `samp.reset`,
  `samp.byte_8921_ff`, `samp.word_8920_ff87`, `samp.even_byte_8920`,
  `samp.mask_0f`, `samp.word_0003`; Steem-right splits on U401 byte
  duplication: `mw.mask_*`; Steem-right PSG port splits: `psg.port.r7_00/r7_80`.
- `$FF8802` data-port read stays `$FF` (#350 decision 3); `$FF8941` stays a
  bus fault.

## The boot pair — the owner's bless to ask

Measured with `Debug boot --frames 1400` on the same host (2026-12-16),
branch `41eaea6`/rebased `fc5309b` tree vs parent `0bfdb56` (also `5e5f180`
reads the same pair). Every work count is identical; only the digest/stream
bytes differ.

| tube | parent (`0bfdb56`) | branch (rebased `fc5309b`) | desktop | instructions | bus cycles | pops/frame | batches |
|---|---|---|---|---|---|---|---|
| colour | `6ab59f69… / ba2b2d98…` (EXPECT) | `04b9ca02… / ac7c9a06…` | 864 | 7 959 723 | 19 271 354 | 38 154.8 | 28 451 192 |
| mono | `a7714bb5… / 1fd9b6fd…` (EXPECT) | `57ae3ca4… / 5ad06e5a…` | 929 | 8 378 085 | 20 515 451 | 41 216.5 | 35 538 342 |

Full shas: colour parent `6ab59f69dbd15f374b832318cc058d0c6a5dcd9531727fd20fab25ef96630269` /
`ba2b2d98a9336a5ed6e321f36587fdc322e03c2782c7f4d49792a8cb3cb49560`; branch
`04b9ca020b650fdab1b2fa1418ece1ac39ed404e8fadeda5424bc12fc0445a93` /
`ac7c9a06f522e91d70c41d5177361d36295fc098b5f999b3878e7ebd7178ee32`; mono parent
`a7714bb58d7f75cbb833b5766f22de67ff553379b3fb1c9244cd39b272e6e047` /
`1fd9b6fd7c967d6387e24e70e42909da634907ce7b96fa7d8998e409e8b8b0c5`; branch
`57ae3ca40d3a25d7480f7c5e37290e40e81de6cf8b2183851c54dce758abfa21` /
`5ad06e5a9a2603ece88887d6846bf1341fcaa573d41acabd3804f6d63c15e3e5`.

`diff` first difference: colour batch 238 355 of 28 451 192, instant
`[6 488 776 .. 6 513 176)` ticks (frame ~10); mono batch 203 525 of
35 538 342, instant `[5 063 880 .. 5 084 936)` ticks, frame ~11. The trace
chains first moved at 12 frames with the same wake counts.

Both pairs were blessed by the owner on 2026-12-16 (*"bless the folds and push"*);
this commit updates the four constants in `scripts/cpu-shape-check.sh` and nothing
else. The branch is rebased over the docs-only `c6820a0` (the gate runs quoted
above are on the pre-video-landing tree; the shape rerun on the rebased tree
is recorded below).

## G8 under host load

Gate run `20261216T222422Z` and `runs/20261216T224707Z/shape` ran while three
sibling `validate.sh` sessions were on the same box (loadavg 3.0–3.7):

- gate G8: child 8.32 ms/frame (budget 7.00; desktop 7.58), pops 38 154.8,
  2.48 a bus cycle; the rebased gate read 7.20 ms (desktop 6.72) and the
  second clean-tree run 8.38 ms (desktop 7.54), all at loadavg ~3.
- shape interleaved pairs: parent 9.11 / 9.27 / 8.58 ms vs child
  8.54 / 8.75 / 8.59 ms; deltas +0.09 / +0.04 / −0.13, **median +0.04 ms** on
  the desktop window (390 vs 390 frames), desktop 7.87/8.03/8.01 vs
  7.96/8.07/7.88, pops 38 154.8 both sides. A separate two-pair Release series
  at loadavg 3.3 read parent 8.52 / 8.51 ms vs child 8.36 / 8.35 ms — the
  parent is red on the absolute budget too, the delta is inside the floor.
- G8 is a host reading, not a regression; re-run the absolute row on a quiet
  box for the gate's clean PASS (the traced rows, corpus, folds and interface
  are on the fresh tree).

## What the session found beside the tickets

- `check-scu-registers`' bus-path row asserted the old raw base/top readback
  and zeroed counter; updated to the #372 masks and #373 stopped-count law in
  `9f23cc8`.
- The trace-chain goldens are instrument goldens and were re-blessed in
  `fc5309b` with the full summary; the canonical boot pair constants are
  untouched (owner's ask above).
- Rebasing over the `#354–#360` disk landing left both boot pairs byte-identical
  to the pre-rebase branch/parent measurements (same counts, same shas); the
  landing was re-fetched before the final gate.
