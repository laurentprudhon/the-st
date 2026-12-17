# #387–#391 — the video subsystem as the CPU sees it — after-record

**Tickets** #387, #388, #389, #390, #391 (the video CPU-visible fix batch). The brief was
`docs/handoffs/the-st-video-cpu-fixes.md`; the suite commit is `091109b` (cherry-pick of `6871c31`
onto `origin/main` at `c6820a0` after the #392 design/docs landings, sources unchanged). All five
tickets are implemented on branch `video-cpu-fixes`; the PR carries the graded table below.

**In it:** one commit per ticket (#387 → #391), the scripted SCU/MFP golden re-bless, the io-polls
slot-law row and stale-note cleanup, and this record + the closing brief.
**Not in it:** #392 (mid-frame raster design — landed as `9c35e37`, ticket open on its five owner
rulings; none of its `Raster`/`RasterNow`/mode-latch code is touched here). The gate's G8 row reds on
the shared host (below) and waits for the owner; the five `#392` rows remain the suite's divergences.

## 1. Commits by slice

| commit | ticket | files | what moved |
|---|---|---|---|
| `091109b` | suite | `VideoOracleChecks.cs`, `Program.cs`, `scripts/validate.sh`, `video-oracle-probes.tsv`, `video-oracle-scenarios.tsv`, `research/video-oracle-comparison.md` | cherry-pick of `6871c31`; 92 probes + 13 scenarios, 422 assertions; baseline 38 divergences / 21 splits. |
| `4b0ac6d` | #387 | `SystemControlUnit.Surface.cs`, `SystemControlUnit.cs`, `Video.cs`, `IoWidthChecks.{Blocks,Registry}.cs`, `IoWidthChecks.cs`, `RegisterChecks.cs`, `io-widths-{divergences,registry}.tsv`, `video-oracle-probes.tsv`, design files | `$FF8210–$FF823F` and `$FF8280–$FF82FF` fault (BERR, read/write, word cycles included); STE void-zero locations `$FF820B`, `$FF8262/63`, `$FF8266–$FF827F` read `$00` and drop stores via `IsVoidZero` in both layers, no Shifter latch state, even holes keep the `$FF` idle image. D3 retired (divergences 4 → 3). 13 rows move to agree. |
| `b043bb0` | #388 | `SystemControlUnit.Surface.cs`, `SystemControlUnit.cs`, `RegisterChecks.cs`, `IoWidthChecks.{Registry,}.cs`, `CheckReset.cs`, `io-widths-{divergences,registry}.tsv`, `video-oracle-{probes,scenarios}.tsv`, design files | `$FF8201` stores `& $3F` (middle byte full; both still reset `$FF820D`); `$FF820A` stores the byte but reads `$FC | stored` (byte and word composition, `$FE00`); palette byte reads select the CPU lane (even high, odd low), word/byte-write duplication unchanged. D2 retired (divergences 3 → 2: D6, D8). 9 rows agree + `base.8200.word.read` split-N → split-H. |
| `b16608e` | #389 | `Video.cs`, `CheckVideo.cs`, `IoWidthChecks.Blocks.cs`, `video-oracle-probes.tsv`, `io-widths-registry.tsv`, design files | one shared HSCROLL latch (`_hscroll`, `value & $0F`) written by `$FF8264` or `$FF8265`, used by `PixelOffset`/`PixelPhase`/paint; `$FF8264` keeps its raw byte cell, `$FF8265` reads the effective masked value, word read composes `$0303`; prefetch flag follows the last `$FF8265` write (non-zero low nibble → 21st group); Shifter latches survive machine Reset (no reset pin). 5 rows agree + `scroll.8264.word.read` split-N → split-H (`hatari-right`). |
| `30ed7f8` | #390 | `SystemControlUnit.cs`, `video-oracle-scenarios.tsv`, `design/video.md` | `$FF820F` is an additive word stride: `LineWidthBytes() = (mono ? 80 : 160) + 2 * $FF820F`; values 3..255 ordinary; raster timing/DE/group count untouched. `scn.linewidth.stride` agrees (`160/162/164`, mono `80/82`). |
| `a8985de` | #391 | `SystemControlUnit.{Counters,Surface,AddressPath,}.cs`, `CounterChecks.cs`, `RegisterChecks.cs`, `IoWidthChecks.cs`, `video-oracle-scenarios.tsv`, design files | video counter is `VideoAddressAt(instant)`: line base + one word (2 bytes) per 16-tick (500 ns) slot while DE is open, floor at slot edge, clamped to 80 words colour / 40 mono; before DE base, after DE end, blanking base. Reads (`$FF8205/07/09`), `HeldAt`/`ReadRegister` and `AddressFor(Video)` use it; `DeliverGroup` fetches from `lineBase + 2*(4*groupIndex + word)`; `AdvanceVideo` gone. STE counter writes mask `& 0x3FFFFE` (high `$3F`, bit 0 clear) and re-anchor `lineBase = written − 2*slotsAt(instant)`. `scn.counter.quantum` `deltas=4,4,4,4`, `scn.counter.high_mask` `high=3F`. |
| `2c19255` | goldens | `tests/golden/{scu,mfp}-scripted.{trace.gz,txt}` | scripted traces re-blessed for the changed `$FF820A` answers and dropped `$FF8262` anchor; boot wake chains unmoved. |
| `bfb209a` | follow-ons | `IoPollChecks.cs`, stale comments in `SystemControlUnit*.cs`, TSV notes | `check-io-polls`' beam poll follows the slot law (`$78 → $9C`), D2/D3 comments and old-law notes corrected. |

## 2. Witnesses, before → after

| ask | witness | before (suite `091109b`) | after (branch) |
|---|---|---|---|
| #387 gaps + void-zero | 13 suite rows: `hole.8210/823F/8280/82FF.read`, `hole.8210/8280.write`, `hole.820B.write`, `hole.8262/8263.write`, `hole.8266.write`, `rst.820B.hole`, `rst.8266.hole`, `rst.827F.hole` | BERR expected, ours answered `$FF` / latched; 38 divergences | all 13 agree; `agree` 46 → 59, `diverges-both` 38 → 25 |
| #388 masks/lanes | 10 suite rows: `base.8201.mask`, `base.8200.word.read`, `rst.820A.sync`, `sync.read.00/02/A5`, `sync.word.write`, `sync.word.read`, `pal.read.even.byte/byte2` | `base.8201` raw `$FF`; `$FF820A` stored byte; palette byte read both lanes `$BC`/`$34` | 9 agree + `base.8200.word.read` split-H `FF3F`; `agree` 59 → 68, `diverges-both` 25 → 16 |
| #389 shared HSCROLL | 5 suite rows + `scroll.8264.word.read`: `scroll.8265.FF/80/writes.8264`, `scroll.8264.word.set`, `scroll.8265.cleared` | `$FF8265` raw `$FF/$80`; `$FF8264` write didn't update `$FF8265`; word read `$0300` | 5 agree; word read split-H `0303`; `agree` 68 → 73, `diverges-both` 16 → 11 |
| #390 line stride | `scn.linewidth.stride` | `low0=160 low1=320 low2=640 mono0=80 mono1=80` | `low0=160 low1=162 low2=164 mono0=80 mono1=82` agree; `agree` 73 → 74 |
| #391 counter | `scn.counter.quantum`, `scn.counter.high_mask` + `scn.counter.low_bit0`, `scn.counter.write_bytes` stay agree | `deltas=0,8,0,8`, `high=FF` | `deltas=4,4,4,4`, `high=3F` agree; `agree` 74 → 76, `diverges-both` 10 → 8 |
| whole batch | `check-video-oracles` | `422 check(s); 38 divergence(s) vs both oracles, 21 oracle split(s)`; `agree=46 diverges-both=38 split-H=18 split-S=1 split-N=2 total=105` | `video-oracles PASS — 422 check(s); 8 divergence(s) vs both oracles, 21 oracle split(s)`; `agree=76 diverges-both=8 split-H=20 split-S=1 split-N=0 total=105` |
| registry | `check-io-widths` | 4 named divergences (D2, D3, D6, D8) | 2 named divergences (D6, D8), 75 assertions PASS |
| instrument | `check-scu-trace` / `check-mfp-trace` | scripted goldens `d096f423…` / `2276323a…`; boot chains `221ab3b1…` / `fbf32814…` | scripted re-blessed `06d53909…` (15 116 lines, 99 moved, first instant 81944) / `24dc644a…` (4 740 lines, 1 047 moved, first instant 327736); boot chains unmoved (`221ab3b1…` 4 043 840 wakes, `fbf32814…` 125 783 wakes) |
| folds | `boot --frames 1400` Debug (colour) / `--monitor mono` | `EXPECT_DIGEST=6ab59f69`, `EXPECT_STREAM=ba2b2d98`, desktop 864; mono `a7714bb5` / `1fd9b6fd`, desktop 929 | byte-identical: `6ab59f69…` / `ba2b2d98…`, desktop 864, pops 38 154.8; mono `a7714bb5…` / `1fd9b6fd…`, desktop 929, pops 41 216.5 — **no bless owed** |
| checks | per-ticket checks | baseline PASS | `check-counters`, `check-scu-registers`, `check-io-widths`, `check-video`, `check-palette`, `check-picture`, `check-reset`, `check-io-polls`, `check-ste-identity`, `check-address-path`, `check-bus`, `check-scu-trace`, `check-mfp-trace`, `check-video-oracles` all PASS |

Sharpest proof: the suite's 30 moved rows went from recorded `ours` to the same answers on both
oracles without touching oracle columns (one oracle-column transcription error was corrected on its
own evidence — see §3); and the boot's own wake chains and both fold pairs are byte-identical, so the
batch is visible to software and invisible to the boot path.

## 3. Findings beside the ticket

1. **`pal.read.even.byte2` oracle columns were a transcription error — fixed in `b043bb0`.** Both
   Hatari (`Video_ColorReg_WriteWord`, video.c:5402-5426 masks `col &= 0xfff` before storing) and
   Steem (`TShifter::SetPal`, shifter.cpp:813-820 `NewPal &= 0x0FFF`) mask a palette store to 12 bits,
   so `ww $FF8242 $1234` stores `$0234` and both byte reads answer `$02/$34`, not `$12/$34`. The
   suite recorded `ok 0012 0034` for both oracles; the oracle columns now read `ok 0002 0034` and the
   row agrees with ours. No expectation was edited to hide a model error.
2. **Existing checks that encoded the old laws were rewritten, not bypassed:** `RegisterChecks`'
   `$FF820A`/`$FF8201` readback and 22-bit counter-write (`$65 → $25`) rows; `IoWidthChecks`'s
   SCU word-lane row (`$FD00`) and video-counter bus row (slot-law expected bytes computed from the
   answer instant); `IoPollChecks`'s beam poll (`$78 → $9C`); `CheckReset`'s `SYNCSEL` stored-byte
   expectations (`$FC`/`$FE`); `CheckVideo`'s no-prefetch fine-scroll fixture now writes `$FF8265=0`
   before `$FF8264=3` under the shared HSCROLL latch; `IoWidthChecks.Blocks`'s `PixelOffset` row
   follows the shared value (`$07` after word `$0507`) and `$FF8262/63` now assert void-zero.
3. **`check-timers-interrupts` (not in `validate.sh`) is red on unrelated rows** (IERB in-service
   bits, VR S-bit clearing) — it is an in-progress MFP check outside this batch, not this tree's
   change; `scripts/validate.sh` does not run it.
4. **`design/system-control-unit.md` has no §3.4/§5.3/§20 headings** as the ticket bodies named; the
   LINEWIDTH and video-address prose lives in §9 (updated there) and `design/video.md` §4/§6
   (updated there). The `#392` brief's baseline numbers were refreshed on the landed tip in the same
   docs commit (its `scn.reset.regs` ours now reads `820A=FC 8260=02 8265=01`).

## 4. Traps that turned out to be real

1. **`$FF820A`'s readback breaks every other check that read it as stored.** `check-reset`,
   `check-scu-registers`, `check-io-widths` and the scripted traces all asserted the stored byte; all
   four had to move with #388 (`$FC`/`$FE`, `$FD00`), and the scripted SCU/MFP goldens re-blessed.
2. **The boot does not sample the changed answers, but the scripted workload does.** Both boot wake
   chains and both fold pairs stayed byte-identical; the scripted traces moved (answers `$0002/$0000`
   → `$00FE/$00FC` and one `shifter/2203` anchor removed when the `$FF8262` store stopped latching).
3. **The video counter's group-quantized law was encoded in three harness places, not one:**
   `CounterChecks`, `RegisterChecks` (bus write mask and slot continuation) and `IoWidthChecks`, plus
   `IoPollChecks` (not named in the ticket body) — the gate's own io-polls row caught the last one.
4. **The slot-edge floor is exact at the SCU answer instant.** A bus read at `t` answers at
   `AckStrobe(t) = floor((t+31)/16)*16+8`; the 80-word clamp at DE's close makes reads after the
   window return the end value ($A0) while in-window reads step 2 bytes per 16 ticks ($78 → $9C at
   80 852/81 152).
5. **The shared HSCROLL latch makes write order load-bearing.** `$FF8264=3` followed by `$FF8265=0`
   now writes 0 to the shared value; checks that wanted "scroll 3, no prefetch" must write
   `$FF8265=0` first and `$FF8264=3` last.

## 5. The bar as it now stands

**Harness (Debug, `bfb209a`, rebased on `c6820a0`; sources identical to `eb63296` — `git ls-tree -r`
hash `eefc89ab…`)**: `video-oracles PASS — 422 check(s); 8 divergence(s) vs both oracles, 21 oracle
split(s)`; `io-widths PASS — 2 named divergence(s)` (75 assertions); `scu-registers PASS` (22
assertions); `counters PASS` (14); `video PASS` (32); `palette PASS` (13); `picture PASS` (21);
`io-polls PASS` (67); `scu-trace PASS` (golden `06d53909…`, 14 731 wakes); `mfp-trace PASS` (golden
`24dc644a…`, 4 355 wakes); `reset`, `ste-identity`, `address-path`, `bus` PASS.

**Folds (`bfb209a`, Debug, 1400 frames):** colour `digest_sha256=6ab59f69dbd15f37…`,
`stream_sha256=ba2b2d98a9336a5e…`, `frames_to_desktop=864`, `pops_per_frame=38 154.8`; mono
`a7714bb58d7f75cb…` / `1fd9b6fd7c967d63…`, desktop 929, pops 41 216.5 — both equal
`scripts/cpu-shape-check.sh`'s `EXPECT_*`; no bless owed.

**Full gate, `scripts/validate.sh` (`TMPDIR=/opt/data/cache/scratch-video-cpu-fixes`):**
- First run, stamp `runs/20261216T225535Z` (pre-`bfb209a`): **2 FAILs** — `io-polls` old-law beam
  row (fixed `bfb209a`) and G8 `8.00 ms a frame (budget 7.00, 7.47 on the desktop) — n 1254,
  38 154.8 pops`, with sibling `validate.sh`/boot runs on the box (load ~3.2).
- Second run, stamp `runs/20261216T232543Z` (tree `eb63296`, clean): **2 413 `ok` rows, every
  functional row PASS, only FAIL is G8** — `8.06 ms a frame of 20.03 (budget 7.00, 7.36 on the
  desktop) — n 1254, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 38 154.8 pops a frame (2.48 a bus
  cycle)`. `pops_per_frame` and `bus_cycles` unchanged from the parent, so the workload did not
  move; load average 2.4–3.1 from sibling gates (`mfp-cpu-fixes`, `sound-cpu-fixes`).
- G8 re-read alone (the gate's own Release `boot --frames 1400`, two reads): branch `7.46 ms` at
  load 0.82–1.0 (`6.75` desktop) and `7.51 ms` at load 1.23 (`6.85` desktop), n 1254, 38 154.8 pops;
  the unchanged parent tree alone at `0bfdb56` (Release build in `/opt/data/the-st-wt/video-briefs`,
  same command, load 2.15) read `7.38 ms` (`6.76` desktop), 38 154.8 pops, 2.48 pops/cycle — the
  parent itself is over the 7.00 absolute with identical counts, so the red row is the host, not
  this branch. **G8 is handed back as a host reading, not a regression**: every functional row is
  PASS, `pops_per_frame`/`bus_cycles` are identical to the parent and both folds are byte-identical;
  the PR stays open for the owner's read.

No instrumentation or diagnostics were committed; `git status --short` was clean at each commit.

## 6. Next

The five fix tickets are implemented and witnessed on branch `video-cpu-fixes`; the PR carries the
graded table and waits on the owner's read of the G8 host row. `#392` is the frontier: its design
landed (`9c35e37`, `design/video.md` §Raster timing revision + `research/raster-midframe-design.md`)
and it is open on the five §R6 owner rulings before slice tickets A–C. The suite's remaining 8
`diverges-both` rows are the 2 palette power-on `open` rows, `scn.reset.regs` (`ours-right`) and the
five #392 rows; the remaining registry divergences are D6 and D8.
