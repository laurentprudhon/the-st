# #450–#451 — after-record: the STE DMA sound capture and the PSG register anchor

Written 2026-12-23 on the owner's host (WSL), off `origin/main` `a8c5f31e` (sources identical to
`ec4ea3c4` and to the brief's `31c86a3a` / `df9abb78`). Branch `450-451-sound-records`:
`3518fda6` (#450), `196f3ef0` (#451), `535f93e9` (merge of `origin/main` `664e40a0`, docs-only —
the #516–#519 briefs), `c2b6a43e` (docs: design §3.2/§6/§9 and the analysis-toolchain reference),
`20309e50` (the record and the closing brief), `9f78e674` (merge of `origin/main` `a8c5f31e` —
the #479/#485–#487/#492/#516/#517 landings; conflicts in `design/analysis-toolchain.md` and the
two analysis-toolchain skill files resolved as a union — the #516/#518 sound-record/tilemap rows
beside this branch's §3.2/§6/§9 and Sound bullets, `check-assets` 92 + 15 + 2 = **109 `ok`**),
`11138613` (bless(#451)), `97fa31b1` (merge of `origin/main` `456a4d97`, docs-only — the #519 brief and the #516–#518 record). PR **[#526](https://github.com/laurentprudhon/the-st/pull/526) merged as
`d26585a4`** on the owner's word of 2026-12-23 (*"ok bless the folds, merge and push
everything"*): the folded anchor moved both tubes' pair and the two boot wake chains with every
work count identical to the parent, and the bless cut the four `EXPECT_*` constants and re-blessed
the two boot chains. Brief: `docs/handoffs/the-st-450-451-sound-records.md`.

## 1. What landed

- **`3518fda6` — #450, the STE DMA sound capture (analysis only).**
  `src/TheST.Emulator/Analysis/Assets/SteDmaCapture.cs`: `SteDmaCapture` (`Blocks` = the completed
  `FrameBlock`s in completion order; `Writes` = `SteDmaWrite(Instant, Block, Register, Value)`;
  `Loads` = `SteDmaLoad` (`SLOAD`); `Requests` = `SteDmaRequest` (`SREQ`); `MicrowireCommands` =
  `SteDmaMicrowireCommand`; `MicrowireTransfers` / `MicrowireAborts`; `BlockOf(instant)` and
  `WritesIn`/`LoadsIn`/`RequestsIn`/`MicrowireIn`) and `SteDmaRecorder(Machine)` in the
  `PsgRecorder` shape (`RunTo`, `Capture`, `Clear`). `tools/validation-harness/SteDmaChecks.cs`:
  `check-assets` section 9, 15 rows, called from `AssetsChecks.Run()`. `src/TheST.Machine`
  untouched (`git diff --stat 664e40a0 3518fda6 -- src/TheST.Machine` empty).
- **`196f3ef0` — #451, the PSG register anchor (machine).** `Sound.Register` appends one record on
  `Channels.PsgRegisters` (0x4B) for every accepted data-port write: `Mask = 0xFFFF`,
  `Value = (register 0–15 << 8) | byte` (the byte as the port received it, before the register's
  mask). A select write and the writes the chip ignores (the odd alias, a data write with no
  register selected) append nothing. `Channels.PsgEnvelope` (0x4C) stays empty, and its doc
  comment and design row say why: the tone/noise/envelope counters are arithmetic over the register
  file by ADR 0013 §4 — a named exception like `TimerD`; no second model of the counters.
  `PsgCapture` and the bus wire untouched (`PsgCapture.cs` doc comment updated only);
  `PsgChecks.TheRegisterAnchors` (2 rows) and `CheckAssets`' two anchor rows.
- **`c2b6a43e` — docs.** design §3.2 (Sound's two rows and the paragraph after the table), §6 (the
  STE DMA capture and its three decisions), §9 (the check-assets row); the-st-analysis-toolchain
  `SKILL.md` and `references/assets-and-inputs.md` (repo mirror and the installed copy).
- **`9f78e674` — merge of `origin/main` `a8c5f31e`.** #479 (analysis-cli depack), #485–#487 (the
  tracker decode / player), #492 (the video base latches read only at the `FRAME` pulse — a
  machine change to `SystemControlUnit.Raster.cs`), #516 (the sound-record WAV), #517
  (check-citations). The three doc conflicts resolved by keeping both sides; `check-assets` on
  the merged tree reads **109 `ok`** (92 from #485–#487/#516/#518 + 15 #450 + 2 #451) and
  `check-sound` **126 `ok`**.
- **`11138613` — bless(#451).** `scripts/cpu-shape-check.sh`'s four `EXPECT_*` constants (colour
  `ec6d726f` / `09ac2451`, mono `7e4061c2` / `e1657716`, desktop 1121 / 891 unchanged) with the
  dated comment block quoting the owner's word, both trees' boots and every unchanged count; the
  two boot wake-chain goldens re-cut (`check-scu-trace --boot-only --re-bless`,
  `check-mfp-trace --boot-only --re-bless`).

## 2. The three decisions (#450 — in `SteDmaCapture`'s class doc and design §6)

1. **Whose record is the reference.** The samples are the Sound chip's committed `FrameBlock` taken
   through `FrameSnapshotProjection.Of` (never a second oscillator); the programmed-state writes
   `$FF8900–$FF8915` / `$FF8920–$FF8925` decode from the shared bus wire with the parts' own rules
   (`AccessSoundChannel`, `Sound.Page`'s byte duplication), because `Channels.AudioFifo` (0x4D) has
   no writer; `SREQ`/`SLOAD` are the chip's own wires and the LMC commands its `MicrowireLog`.
2. **The block cut is the completed block's own stamps** (`FirstTick`, `BlockCompletions`,
   `BlockCount`), not the video-frame cut the PSG capture uses: the block follows the raster, so
   the reset 60 Hz field turns it over at 534 416 ticks where `Ticks.Frame` is 641 024 (a second
   fixture run witnesses block 1 at 534 416).
3. **The mixer's volume writes belong in the same capture**, as `SteDmaMicrowireCommand` records
   indexed by block: the command stream is the machine's only record of the LMC1992's volume,
   selector, faders and shelves.

## 3. Witnesses

| reading | before (`664e40a0`) | after (branch `196f3ef0` / merged `9f78e674`) |
|---|---|---|
| `check-assets` | 54 ok | **71 ok** on the branch (+15 #450 rows, +2 #451 rows); **109 ok** on the merged tree (92 from main's #485–#487/#516/#518) |
| `check-sound` | 124 ok | **126 ok** (+2 #451 rows) |
| `check-debugger` | 36 ok | 36 ok |
| `check-input-map` / `check-probe` / `check-trace-diff` / `check-volume` | 26 / 42 / 18 / 64 | unchanged |
| `scripts/check-layers.sh` | PASS, 16 assertions | PASS, 16 assertions |
| Debug + Release builds, harness Debug | 0 Warning(s), 0 Error(s) | 0 Warning(s), 0 Error(s) |
| `check-scu-trace` / `check-mfp-trace` | PASS | PASS (boot chains re-blessed `11138613`; scripted legs unchanged) |

**The sharpest proof is the two red proofs**, both reverted after observing red:

- #450: mutating one expected byte in the literal script (`0xFF8911` 0x0004 → 0x0025) reds
  `check-assets` **70 ok, 1 FAIL** (the programmed-state row).
- #451: deleting the anchor emission in `Sound.Register` reds `check-sound` **124 ok, 2 FAIL**
  and `check-assets` **69 ok, 2 FAIL**.

**#450's witness** (`SteDmaProgram`, a literal bare-machine 68000 program): Microwire mask `$0FFE`;
the sample buffer `0x1234 0x5678 0x9ABC 0xDEF0` at `$400` with top `$408` (the frame loops the four
words: 4 096 zero words would otherwise precede the wrap); the frame base/top bytes; SAMPMOD 3
(50 066 Hz stereo); one Microwire transfer aborted by a mask write; four LMC frames (selector
OPEN, volume 40, right fader 20, left fader 20); SCNTL `$03` (enable + repeat); STOP. Over three
frames: 15 programmed writes equal the script (register, value, order); three completed blocks
(5 008 entries at 0 / 641 024 / 1 282 048, Frames 1–3) equal the machine's committed `FrameBlock`
from the projection (block 0 against a control run at one frame; the last block against the
observed machine at the end); the first block's first sound is the literal buffer's first word
(−770 / −2225: byte × 48, LMC −1.0 dB); `SLOAD` 3 003 = `SoundFetches` = `WordsLatched +
SlotOverruns`, first words `0x1234 0x5678 0x9ABC 0xDEF0 0x1234`; `SREQ` 4 740 = `RequestEdges`,
alternating from high; every record's Block is the stamp whose span holds its instant; 5 transfers /
1 abort / 4 LMC frames; the 60 Hz run's block 1 at 534 416 ticks.

**#451's witness:** `check-sound`'s `TheRegisterAnchors` drives a literal script through the bus
cycles (three accepted writes, a select-only, the odd alias, a data write past select `$10`),
decodes the bus wire's own cycles and asserts the anchors equal them **record for record, instant
for instant** — anchor instants 132 / 332 / 632, the cycles' release (answer) instants.
`check-assets` adds: the 7 anchors equal the capture's 7 writes in register, value and order
(anchor instants 240 / 400 / 560 … against the capture's assertion instants 224 / 384 / 544); 8
selects and 2 ignored writes append none.

## 4. Folds — the pair moved, the work counts did not — blessed by the owner

`boot --frames 1400`, Debug harness, same host. Measured twice on the same numbers: on the branch
(`535f93e9`) against `664e40a0` (loadavg 2.77 → 4.84), and on the merged tree (`9f78e674`) against
`a8c5f31e` (the #492 machine change beside the anchor — the pair reads identical on both trees):

| tube | tree | digest | stream | desktop | pops a frame | instructions | bus cycles | batches |
|---|---|---|---|---|---|---|---|---|
| colour | parent `a8c5f31e` | `90dd15a9…` | `d9c67e7d…` | 1121 | 68 221.3 | 17 097 140 | 40 467 379 | 58 631 007 |
| colour | merged `9f78e674` | `ec6d726f…` | `09ac2451…` | 1121 | 68 221.3 | 17 097 140 | 40 467 379 | 58 631 007 |
| mono | parent `a8c5f31e` | `f51dbedf…` | `fd8dcfd0…` | 891 | 66 575.3 | 13 894 488 | 33 414 352 | 53 357 076 |
| mono | merged `9f78e674` | `7e4061c2…` | `e1657716…` | 891 | 66 575.3 | 13 894 488 | 33 414 352 | 53 357 076 |

Stamps `/opt/data/cache/scratch-450/boot-{parent,branch}-{colour,mono}` (branch vs `664e40a0`) and
`boot2/{parent,branch}-{colour,mono}` (merged vs `a8c5f31e`; the parent built in the detached
worktree `/opt/data/the-st-wt/450-451-parent`). Every work count is identical to the digit on both
tubes and on both trees — the movement is the folded records alone (one record per accepted PSG
data-port write; no wake, no subscriber, no guest read). The mono boot exits 1 on its inherited
G5/G6 rate rows against the colour catalogue, on both trees.

Wake chains re-blessed on the blessed tree (`11138613`, `--boot-only --re-bless`; logs
`/opt/data/cache/scratch-450/{scu,mfp}-rebless.log`):

| check | scripted leg | boot leg (100 frames) |
|---|---|---|
| `check-scu-trace` | passes — 29 804 lines, sha256 `1a9f8e70…`, unchanged | 7 134 899 wakes identical to the parent; chain hash `404ac1b1…` → `5fe5d73d…`; bisect frames (6, 12] |
| `check-mfp-trace` | passes — 5 225 lines, sha256 `4a096172…`, unchanged | 218 858 wakes identical; hash `166b6399…` → `09cd4d0d…`; bisect frames (6, 12] |

**The owner's word** (2026-12-23): *"ok bless the folds, merge and push everything"* — the four
constants and both chains cut in `11138613`.

## 5. Gate

`scripts/validate.sh` on `11138613` — clean tree, `TMPDIR=/opt/data/cache/scratch-450`, stamp
`runs/20261223T222935Z` (`/opt/data/cache/scratch-450/validate-blessed.log`): **PASS — 3 091 `ok`,
0 FAIL** (G8 `11.16 ms` a frame of `20.03`, budget 11.50, 10.15 ms on the desktop; 68 221.3 pops a
frame; both boot wake chains green; the boot reaches the desktop at 1121; L1 mono at 891; the
whole chip/harness sweep including `check-sound` 126 and `check-assets` 109). The earlier
unblessed run at `c2b6a43e` (stamp `runs/20261223T061433Z`, `/opt/data/cache/scratch-450/validate-branch.log`)
read 3 081 `ok` and three red rows — the two boot wake chains (identical wake counts) and G8
`16.24 ms` beside five sibling gates (loadavg 4.97–6.3).

`scripts/cpu-shape-check.sh a8c5f31e` on `11138613`: two earlier runs were red on G8 alone as host
readings beside sibling gates (`runs/20261223T231425Z`: deltas +0.75 / −0.07 / +0.27, median
+0.27 ms on the desktop, child frames median 11.55 beside parent 11.86/10.96/10.99;
`runs/20261223T232335Z` beside a sibling `cpu-shape-check.sh origin/main`: delta median +0.08 ms
with the parent itself at 12.28/11.74/11.73 ms over the 11.50 budget). The quiet-host run
(stamp `runs/20261223T234318Z`, `/opt/data/cache/scratch-450/shape-blessed-3.log`): PASS — corpus MAME 317 500 / 317 500 state and 317 500 exact-clock over 127 files; folds PASS (`ec6d726f… / 09ac2451…`, desktop 1 121); mono fold PASS (`7e4061c2… / e1657716…`, desktop 891); G8 PASS (child 12.31/11.49/11.29 vs parent 12.47/11.44/11.81 ms over the run, deltas +0.06 / −0.04 / −0.37, median −0.04 ms on the desktop, 68 221.3 pops a frame); interface PASS.

## 6. Findings beside the tickets

- **Filed #527** — `RasterNow`'s `Colour60` line reads 2 288 ticks (`60 * 4 + LineTicks`) while the
  SCU wraps 508-clock lines (2 032 ticks; the field is 534 416 ticks): `Sound.RasterTicks` reads
  601 744, so `BlockEnd` lands 67 328 ticks past the wrap on the 60 Hz field and a playing block is
  published at the next sample wake with a short `Count` (4 171 entries). Not fixed here — a
  machine file outside #451's anchor paths; found by #450's 60 Hz fixture.
- **Filed #528** — `Channels.BlitterCommand` and `Sound.MicrowireLog` are both `Internal 0x44` and
  share one `ValueLog`; `SteDmaRecorder` reads `Sound.MicrowireLog` and keeps only records whose
  driver is the Sound chip. Re-assignment is a machine change with a fold price (the owner's
  ruling); named in `SteDmaCapture`'s doc.

## 7. Traps that turned out real

1. **The block's `FirstTick` is the cut; `FirstTick + Count × 128` is not.** On the reset 60 Hz
   field the published block's `Count` is 4 171 entries (533 888 ticks) against a 534 416-tick
   field — the publish runs at the origin change before the fill catches up. A `BlockOf` computed
   from `FirstTick + Count × 128` put 534 415 in block 1; the stamp is the truth.
2. **The brief's "instant for instant" equality is the cycle's answer instant, not the assertion
   instant.** `PsgCapture` (unchanged) reads the CPU's assertion record (tick 224); `Sound.Register`'s
   `instant` is the SCU's answer (tick 240, the release record). The anchors equal the bus-wire
   writes in count, order, register and value, and equal the release instants exactly
   (`check-sound` decodes the cycles). Quoting the assertion instant as equal would have been false
   by 16 ticks.
3. **Sound on a short frame window:** with `top = base + 8` the frame loops the four literal words;
   with `top = base + 0x2000` the words after the buffer are zeros for 4 096 words before the wrap —
   a SLOAD assertion expecting the buffer back on the fifth word fails on `0x0000`.
4. **Sibling gates on the box:** the unblessed gate ran beside five sibling `validate.sh` runs
   (G8 16.24 ms against 11.16 ms on the quiet blessed run, same 68 221.3 pops); folds are
   deterministic, so the pair comparison stands, but G8 is a host reading.
5. **A sibling's docs landing and this branch edited the same three files.** The merge of
   `origin/main` (`a8c5f31e`) conflicted in `design/analysis-toolchain.md` and the two
   analysis-toolchain skill files; both sides' rows were kept (union) and `check-assets` re-read on
   the merged tree (92 + 17 = 109) — picking one side would have deleted #516/#518's rows silently.

## 8. The bar as it now stands

- `check-assets` **109 ok** on the merged tree (92 from main + 15 #450 + 2 #451), `check-sound`
  **126 ok**, `check-debugger` 36, `check-input-map` 26, `check-probe` 42, `check-trace-diff` 18,
  `check-volume` 64; Debug/Release and harness Debug builds `0 Warning(s), 0 Error(s)`;
  `scripts/check-layers.sh` PASS, 16 assertions.
- `scripts/validate.sh` at `11138613` (stamp `runs/20261223T222935Z`): **PASS — 3 091 ok, 0 FAIL**
  (G8 11.16 ms of 20.03, budget 11.50).
- `scripts/cpu-shape-check.sh a8c5f31e` at `11138613` (stamp `runs/20261223T234318Z`):
  PASS — corpus MAME 317 500 / 317 500 state and 317 500 exact-clock over 127 files; folds PASS (`ec6d726f… / 09ac2451…`, desktop 1 121); mono fold PASS (`7e4061c2… / e1657716…`, desktop 891); G8 PASS (child 12.31/11.49/11.29 vs parent 12.47/11.44/11.81 ms over the run, deltas +0.06 / −0.04 / −0.37, median −0.04 ms on the desktop, 68 221.3 pops a frame); interface PASS.
- Folds: blessed in `11138613` (colour `ec6d726f` / `09ac2451`, mono `7e4061c2` / `e1657716`,
  desktop 1121 / 891); both boot wake chains re-blessed in the same commit.
- Sources at the graded commit `11138613`: `git ls-tree -r 11138613 -- src tools tests '*.sln'`
  sha256 `aa4afd96afbaa39509a50b6c971ff8c01d54ba51c6c318f611a8bbb7f073b4cd`.

## 9. What is left

- Nothing for #450/#451: both landed in `d26585a4` and the tickets are closed with the graded
  table. The residue is **#527** (the 60 Hz field's `BlockEnd`) and **#528** (slot 0x44 claimed
  twice), both filed and neither this batch's. `Channels.AudioFifo` (0x4D) still has no writer — a
  machine ticket of the owner's making, and #516's sound-record WAV output is already on `main`.
