# #362–#369 after-record — the MFP as the CPU sees it

**Branch** `mfp-cpu-fixes`, rebased onto `origin/main` (`26afa2a`; the tip this
landing sits on and every commit above it are named by `git log`). The branch
was rebased twice during the session — first over the sound + video landings
(`5e5eff8`), then over the disk #409 fix (`7ced1fe` / `26afa2a`); the MFP
witnesses and the boot trace chains stayed green across both rebases.

**Commits (this branch, above `origin/main`)**: 

- `1f4d307` fix(mfp): #362 — gate pending on IER, fix IERB mask, derive IPR/ISR reads from state
- `a92787f` fix(mfp): #363 — timer data reads answer the live main counter at the DS edge
- `155322c` fix(mfp): #364–#366 — per-timer control writes, stop preserves counter, control masks
- `2d8c915` fix(mfp): #369 — writing VR with S=0 clears ISRA/ISRB and re-evaluates IRQ
- `f060783` fix(mfp): #368 — Timer B's DE event edge is selected by AER bit 3
- `e2c7199` fix(mfp): #367 — pulse-width controls 9-15 decode as delay with the low three bits
- `3fed0d3` docs(mfp): #362–#369 — record the landed corrections and wire the suite into validate.sh
- `6fd6f43` test(mfp): #362–#369 — enable IER in io-polls rows, re-bless witness goldens, widen boot-sound window

## Witnesses

| check | before | after |
|---|---|---|
| `check-timers-interrupts` | FAIL — 26 of 54 differ (28 ok, 3 notes) | **PASS — 54 assertion(s)** (54 ok, 3 `note`s: the confirmed Timer D ruling) |
| `check-mfp-corners` | PASS (15) | PASS — `TheLatch` rewritten for live reads and elapsed counts |
| `check-gpip-channels` | PASS (16) | PASS — each row enables its channel's IER bit first |
| `check-timer-a` | PASS (17) | PASS — `IntervalMode`/`TheCrossTalk` enable their sources |
| `check-gpip-port` | PASS (22) | PASS — each pending row enables its channel (including `TheDiskLine`) |
| `check-io-polls` | 7 FAIL of 67 after the gate | PASS — 15 table rows, 8 devices, 67 assertions (MFP rows now enable IER) |
| `check-drive-sound` | PASS (17) | PASS — EmuTOS disk-less window widened to 1600 frames (motor-off at 1239) |
| `check-scu-trace` / `check-mfp-trace` | PASS (main goldens) | PASS after re-blessing the scripted and boot-chain goldens: SCU scripted `0ac7bbd5…`, 15,116 lines (161 moved), first instant 499736; MFP scripted `121f98ae…`, 4,740 → 4,977 lines (4,601 moved), first instant 385048; boot chains SCU 4,043,840 → 4,043,773 wakes (first moved at 12), MFP 125,783 → 125,781 wakes (first moved at 3) |
| Debug / Release builds | 0 warnings / 0 errors | 0 warnings / 0 errors |
| `validate.sh` (`runs/20261217T012137Z`) | — | every row PASS **except G8** — 7.52 ms/frame (budget 7.00, desktop 6.68), n 1329, pops 38,574.7 (2.48 a bus cycle), run under sibling `validate.sh`/disk-probe sessions at loadavg ~2.7–3.7. Parent Release boot at the same load read 7.43 ms/frame (desktop 6.69), n 1254, pops 38,154.8 — **the parent is over the absolute budget too; the child delta is +0.09 ms overall and −0.01 ms on the desktop**, so G8 is a host reading, not a regression. Gate quoted on `3fed0d3`/`6fd6f43`-equivalent tip (`6fd6f43`). |

## The boot pair — the owner's bless to ask

Measured with `Debug boot --frames 1400` on the rebased tip `6fd6f43` against
parent `origin/main` (`26afa2a`, whose pair is the `EXPECT_*` bar). The desktop
shift first appears at the #364–#366 commit (bisected on the pre-rebase branch:
desktop 864 through `#362`/`#363`, 938 from `#364–#366`). Every work count is
identical between the pairs; only the digest/stream bytes differ.

| tube | parent (`origin/main` `26afa2a`, EXPECT) | branch (`6fd6f43`) | desktop | instructions | bus cycles | pops/frame | batches |
|---|---|---|---|---|---|---|---|
| colour | `04b9ca02… / ac7c9a06…` | `425fd60b… / 30d278a4…` | 938 (parent 864) | 8 549 571 (parent 7 959 723) | 20 669 348 (parent 19 271 354) | 38 574.7 (parent 38 154.8) | 30 449 780 (parent 28 451 192) |
| mono | `57ae3ca4… / 5ad06e5a…` | `de944c24… / d898259c…` | 929 (parent 929) | 8 380 521 (parent 8 378 085) | 20 524 419 (parent 20 515 451) | 41 230.2 (parent 41 216.5) | 35 546 534 (parent 35 538 342) |

Full shas: colour parent
`04b9ca020b650fdab1b2fa1418ece1ac39ed404e8fadeda5424bc12fc0445a93` /
`ac7c9a06f522e91d70c41d5177361d36295fc098b5f999b3878e7ebd7178ee32`; branch
`425fd60b2a9d758844f1d01db4765bafb4c8ab3423508bb857e1d5c186edac0d` /
`30d278a4ee99124c7d93dd7f6ab67bb7167e2d94dd699121b5b3bc930f04fd06`; mono parent
`57ae3ca40d3a25d7480f7c5e37290e40e81de6cf8b2183851c54dce758abfa21` /
`5ad06e5a9a2603ece88887d6846bf1341fcaa573d41acabd3804f6d63c15e3e5`; branch
`de944c24ac69cda5ac72757dd4987186be40a01590c87dd60eddb41d657aefcf` /
`d898259c5b623bf6901032357602ed3a893b9a6b3f0795e17f13304f030f6cfe`.

`scripts/cpu-shape-check.sh`'s `EXPECT_DIGEST` / `EXPECT_STREAM` /
`EXPECT_DESKTOP` and `EXPECT_MONO_*` are **untouched** — the owner's bless is
asked before editing them. `cpu-shape-check.sh origin/main` has not been run on
this tree (the canonical folds would be red on the stale constants until that
bless; the MAME corpus row and the parent/child G8 series are not yet measured
for this landing).

## What the session found beside the tickets

- **`check-io-polls` encoded the same ungated law** as the four checks the brief
  named: seven rows asserted pending bits without enabling the channel. They now
  set the channel's IER bit before their edge or expiry (`6fd6f43`).
- **`check-drive-sound`'s disk-less EmuTOS boot** runs to motor-off; after the
  fixes the desktop lands at 938 (was 864) and the drop at frame 1239, past the
  old 1200-frame window — widened to 1600 (`6fd6f43`).
- **The `StopAndRestart` harness row** had computed half a period from the data
  write's step while starting the timer one step later; the live read exposed
  the 7-count error. Fixed in `155322c` (the row now measures from the control
  write's own step).
- **Timer D stays the confirmed ruling**: no fix, three `note`s.
- The scripted and boot-chain goldens are instrument goldens and were re-blessed
  in `6fd6f43` with the summaries above; the canonical boot pair is the owner's.

## Open item

The owner's bless of the new colour/mono boot pair (`425fd60b…/30d278a4…`,
desktop 938; `de944c24…/d898259c…`, desktop 929) and a quiet-host G8 rerun for
the gate's clean absolute PASS. The parent pair is `04b9ca02…/ac7c9a06…`
(desktop 864) and `57ae3ca4…/5ad06e5a…` (desktop 929).
