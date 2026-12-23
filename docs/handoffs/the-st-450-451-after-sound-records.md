# #450–#451 — after-record: the STE DMA sound capture and the PSG register anchor

Written 2026-12-23 on the owner's host (WSL), off `origin/main` `664e40a0` (sources identical to
`ec4ea3c4` and to the brief's `31c86a3a` / `df9abb78`: `git ls-tree -r` over src/tools/tests/.sln
sha256 `1f03c11874fbd38e191475fe0960d5f2974e5eb303777f57ce499346c84bd52d`). Branch
`450-451-sound-records`: `3518fda6` (#450), `196f3ef0` (#451), `535f93e9` (merge of `origin/main`,
docs-only — the #516–#519 briefs), `c2b6a43e` (docs: design §3.2/§6/§9 and the analysis-toolchain
reference). PR **[#526](https://github.com/laurentprudhon/the-st/pull/526) is open**: the folded
anchor moved both tubes' pair and the two boot wake chains, and **the owner's bless is the one
thing blocking the merge**. The word was asked in the turn the PR opened and was not received (the
question timed out), so `EXPECT_*` is untouched, no `bless(#451)` commit exists, and the tickets
stay open. Brief: `docs/handoffs/the-st-450-451-sound-records.md`.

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

| reading | before | after |
|---|---|---|
| `check-assets` | 54 ok | **71 ok** (+15 #450 rows, +2 #451 rows) |
| `check-sound` | 124 ok | **126 ok** (+2 #451 rows) |
| `check-debugger` | 36 ok | 36 ok |
| `check-input-map` / `check-probe` / `check-trace-diff` / `check-volume` | 26 / 42 / 18 / 64 | unchanged |
| `scripts/check-layers.sh` | PASS, 16 assertions | PASS, 16 assertions |
| Debug + Release builds, harness Debug | 0 Warning(s), 0 Error(s) | 0 Warning(s), 0 Error(s) |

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

## 4. Folds — the pair moved, the work counts did not; the bless is pending

`boot --frames 1400`, Debug harness, same host, loadavg 2.77 → 4.84 (three sibling gates live;
folds are deterministic):

| tube | tree | digest | stream | desktop | pops a frame | instructions | bus cycles | batches |
|---|---|---|---|---|---|---|---|---|
| colour | parent `664e40a0` | `90dd15a9…` | `d9c67e7d…` | 1121 | 68 221.3 | 17 097 140 | 40 467 379 | 58 631 007 |
| colour | branch `535f93e9` | `ec6d726f…` | `09ac2451…` | 1121 | 68 221.3 | 17 097 140 | 40 467 379 | 58 631 007 |
| mono | parent `664e40a0` | `f51dbedf…` | `fd8dcfd0…` | 891 | 66 575.3 | 13 894 488 | 33 414 352 | 53 357 076 |
| mono | branch `535f93e9` | `7e4061c2…` | `e1657716…` | 891 | 66 575.3 | 13 894 488 | 33 414 352 | 53 357 076 |

Full sha256s in the PR body; stamps `/opt/data/cache/scratch-450/boot-{parent,branch}-{colour,mono}`
(parent run from the detached worktree `/opt/data/the-st-wt/450-451-parent`). Every work count is
identical to the digit on both tubes — the movement is the folded records alone (one record per
accepted PSG data-port write; no wake, no subscriber, no guest read). The mono boot exits 1 on its
inherited G5/G6 rate rows against the colour catalogue, on both trees.

Wake chains measured unblessed on the branch (`/opt/data/cache/scratch-450/{scu,mfp}-branch.log`):

| check | scripted leg | boot leg (100 frames) |
|---|---|---|
| `check-scu-trace` | passes — 29 804 lines, sha256 `1a9f8e70…`, unchanged | 7 134 899 wakes identical; hash `404ac1b1…` → `5fe5d73d…`; bisect frames (6, 12] |
| `check-mfp-trace` | passes — 5 225 lines, sha256 `4a096172…`, unchanged | 218 858 wakes identical; hash `166b6399…` → `09cd4d0d…`; bisect frames (6, 12] |

**The ask** (in PR #526, posted the turn it opened; the reply timed out — silence is no):
bless the four `EXPECT_*` constants (colour `ec6d726f…` / `09ac2451…`, mono `7e4061c2…` /
`e1657716…`) and `check-scu-trace --boot-only --re-bless` + `check-mfp-trace --boot-only --re-bless`.
`EXPECT_*` is untouched; no bless commit exists; PR #526 stays open until the word.

## 5. Gate

`scripts/validate.sh` on `c2b6a43e` — clean tree, `TMPDIR=/opt/data/cache/scratch-450`, stamp
`runs/20261223T061433Z` (`/opt/data/cache/scratch-450/validate-branch.log`): **3 081 `ok` rows,
exit 1 on three rows**:

- `check-scu-trace` boot leg (100 frames): `404ac1b1…` → `5fe5d73d…`, **7 134 899 wakes
  identical** — the bless asked; the scripted leg passes unchanged;
- `check-mfp-trace` boot leg (100 frames): `166b6399…` → `09cd4d0d…`, **218 858 wakes identical** —
  the bless asked; the scripted leg passes unchanged;
- G8: `16.24 ms` a frame of `20.03` (budget 11.50, 16.05 ms on the desktop), 68 221.3 pops a frame
  — **a host reading**: five sibling `validate.sh` runs were live on the box (worktrees
  `479-depack`, `485-487-asset-decoders`, `490-input-inject` and others; loadavg 4.97–6.3), and
  the work count is the parent's own to the digit.

Every other row is green: the boot reaches the desktop at 1121 (G3, G5's 7 rates, G6 279/279, the
desktop's face), L1 mono at 891, G9, G1/G2 (`8 407 824 digest words`, identical), the ADR 0008
rows, and the whole chip/harness sweep including `check-sound` 126 and `check-assets` 71.

`scripts/cpu-shape-check.sh 664e40a0` was **not taken** on the unblessed branch: its fold rows
grade against the untouched `EXPECT_*` and would red on the movement measured and quoted in §4.
The folds were taken directly with the same blessed command (`boot --frames 1400`, Debug, both
tubes, both trees) and the shape gate belongs to the blessed tree (§9).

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
4. **Sibling gates on the box:** three `validate.sh` runs were live through the boots (loadavg
   2.77 → 4.84); folds are deterministic, so the pair comparison stands, but G8 is a host reading.

## 8. The bar as it now stands

- `check-assets` **71 ok** (from 54), `check-sound` **126 ok** (from 124), `check-debugger` 36,
  `check-input-map` 26, `check-probe` 42, `check-trace-diff` 18, `check-volume` 64; Debug/Release
  and harness Debug builds `0 Warning(s), 0 Error(s)`; `scripts/check-layers.sh` PASS, 16
  assertions.
- `scripts/validate.sh` at `c2b6a43e` (stamp `runs/20261223T061433Z`): 3 081 `ok`, three red rows —
  the two boot wake chains (identical wake counts; the bless asked) and G8 16.24 ms (host reading,
  five sibling gates live; 68 221.3 pops a frame = the parent's). No other row failed.
- Folds (`boot --frames 1400`, Debug, both tubes): moved; every work count identical to `664e40a0`;
  `EXPECT_*` untouched; **bless pending, PR #526 open**.
- `scripts/cpu-shape-check.sh 664e40a0`: not taken until the bless (its fold rows are red by
  construction on the measured movement).
- Sources at the graded commit `c2b6a43e`: `git ls-tree -r c2b6a43e -- src tools tests '*.sln'`
  sha256 `48c32f7ced9f50ab1b18f69804bde96f0294ecc67026f359260504e4192cf810`; the record commit is
  docs-only above it.

## 9. What is left

1. **The owner's word on the bless** — the four `EXPECT_*` constants (colour `ec6d726f…` /
   `09ac2451…`, mono `7e4061c2…` / `e1657716…`) and `check-scu-trace --boot-only --re-bless` +
   `check-mfp-trace --boot-only --re-bless`.
2. The `bless(#451)` commit: a dated comment beside the four constants with both trees' boots,
   work counts and the owner's word; the two `boot-*-wakes` goldens and their `.txt` sidecars
   re-cut (`--boot-only --re-bless`); both trace checks re-run green.
3. `scripts/validate.sh` and `scripts/cpu-shape-check.sh 664e40a0` on the blessed tree, on a quiet
   host (G8 without a sibling gate; the parent's own Release series if G8 reads over budget).
4. Merge PR #526 (`Merge #450–#451: …`), the branch pushed at the merge sha, and #450 / #451 closed
   with the graded table and the docs-only proof hash in the close comments.
5. #527 and #528 stay filed findings, not this batch's.
