# #450–#451 — the sound path's records: the STE DMA capture, and the PSG anchors into channels 0x4B / 0x4C

**Brief written 2026-12-22 on `origin/main` `31c86a3a`** (sources identical to `df9abb78`, the #501
merge; readings taken on that tree). Two tickets: **#450** (the STE DMA sound capture, analysis
layer; residual of #430's S5 sound item) and **#451** (write the PSG register/envelope anchors into
`Channels.PsgRegisters` / `Channels.PsgEnvelope`, a machine change). **The owner asked for one
handoff file for #450/#451 on 2026-12-22** — this is that file and the whole program for both.
Sibling briefs filed the same day: `the-st-490-input-inject.md`,
`the-st-485-487-asset-decoders.md`, `the-st-479-depack.md`. Adjacent but **not** absorbed:
**#516** (`analysis-cli` audio output + per-frame sound-state log, filed above `df9abb78` by the S8
sitting) — a separate instrument.

## Ticket table (state on `df9abb78`)

| ticket | the door | state on `df9abb78` |
|---|---|---|
| **#450** | the analysis-side capture of the STE DMA sound path (`$FF8900–$FF899F`, requester FIFO/SREQ/SLOAD, Microwire/LMC, the committed `FrameBlock`) | **missing**: `Analysis/Assets` has only the YM2149 capture (`PsgCapture.cs`, reading `Wires.Bus`'s `$FF8800` page); no STE DMA capture type, no check rows |
| **#451** | anchors into `Channels.PsgRegisters` (0x4B) and `Channels.PsgEnvelope` (0x4C) | **missing**: both channels are registered with no writer (`Channels.cs:81-84`); `Sound.Register`/`Store` append nothing; the PSG capture reads the shared bus wire instead. Adding folded records risks moving `run.digest`/`run.stream` → **owner's bless ask** |

Order: **A1 #450 → A2 #451**. They are independent; A1 is analysis-only and owes no bless, A2 is a
machine ticket whose folded record is measured against the parent and asks for the owner's word if
the pair moves. One record at the end: `docs/handoffs/the-st-450-451-after-sound-records.md`

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-450; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 450-451-sound-records /opt/data/the-st-wt/450-451-sound-records origin/main
cd /opt/data/the-st-wt/450-451-sound-records
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-sound check-assets check-debugger check-input-map check-probe check-trace-diff check-volume; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^\s+ok\s')"
done
bash scripts/check-layers.sh | tail -1
```

Expected readings (re-taken on `df9abb78`, 2026-12-22; both builds and the harness project's own
build print `0 Warning(s), 0 Error(s)`):

```
check-sound     PASS — 124 ok
check-assets    PASS — 54 ok
check-debugger  PASS — 36 ok
check-input-map PASS — 26 ok
check-probe     PASS — 42 ok
check-trace-diff PASS — 18 ok
check-volume    PASS — 64 ok
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host — 16 ok
```

Baseline folds for A2 (the constants the tree carries, `scripts/cpu-shape-check.sh:485-491`):
colour `90dd15a9… / d9c67e7d…`, desktop 1 121, 68 221.3 pops; mono `f51dbedf… / fd8dcfd0…`,
desktop 891, 66 575.3 pops.

## 1. What the tree hands you, per ticket (on `df9abb78`)

### #450 — the STE DMA capture

- **The capture pattern exists for the YM2149 only.** `PsgRecorder` (`Assets/PsgCapture.cs:130`) takes
  `(Engine, MachineView)`, scans `Wires.Bus` at `RunTo` (`:162`), decodes the PSG page
  `$FF8800–$FF88FF` with the PSG's D15–D8 lane rule, and returns a `PsgCapture` (`:27`) of
  `PsgWrite(Instant, Frame, Register, Value)` cut at the video frame `Ticks.Frame = 641 024`
  (`FrameOf`, `:61`; `ByFrame`, `WritesIn`), counting selects and ignored writes. `check-assets` §5
  (`CheckAssets.cs:721-867`) drives a literal 68000 program across three frames (7 writes, 8 selects,
  2 ignored) and compares it to the capture (`check-assets` 54 ok).
- **The machine's sound state is already modelled and viewable.** `ISoundView` (`ChipView.cs:83-108`)
  exposes `SelectedRegister`, `Psg(0..15)`, tone/noise/envelope periods and levels, `SampleMode`,
  `Playing`, `SoundRequest`, `FifoOccupancy`, `NextSample`, `LeftLatch`/`RightLatch`,
  `WordsLatched`, `SamplesDrained`, `Underruns`, `MicrowireShift`, `MicrowireWord`/`Mask`.
  `Sound.cs`: `Page(...)` (`:617`) handles `$FF8920`/`$FF8921` SAMPMOD (implemented bits `& 0x83`,
  rate 0–1 + mono/stereo; a byte write duplicates on both halves), `$FF8922`/`$FF8923` the shift word
  (starts `StartMicrowire`, `:1488`), `$FF8924`/`$FF8925` the mask (a write during a transfer aborts
  it; counters `MicrowireTransfers`:1636, `MicrowireAborts`:1639); `FifoDepth = 4` (`:55`), the
  requester `ChannelEnabled` (`:1331`) on the `SCNTL` edge, the coroutine waiting on
  `Wires.SoundLoad` (`SLOAD`, `Wires.cs:82`) and publishing `Wires.SoundRequest` (`SREQ`, `:81`);
  the Microwire command log `Sound.MicrowireLog = Channels.Slot(0x44, "Microwire")` (`:124`).
  `SystemControlUnit.Sound.cs` holds the STE block's register cells: `SCNTL` `$FF8901`, frame base
  `$FF8903/05/07`, counter `$FF8909/0B/0D`, frame top `$FF890F/11/13`; frame boundaries are the
  counter-equals-top predicate with the memo's four sentences; `SINT` is a 15-tick pulse on
  `Wires.SoundFrameEnd` (`Wires.cs:63`), `SoundFrameBase`/`SoundFrameTop`/`SoundInterrupts` are
  readable.
- **The committed block** is `Sound.Block` (`Sound.cs:1715`), `BlockFirstTick` (`:1718`),
  `BlockCount` (`:1724`), `BlockCompletions` (`:1727`) — 16-bit signed stereo interleaved samples —
  projected by `FrameSnapshotProjection.Of(video, sound, tube)` (`View/FrameSnapshot.cs:129-150`) as
  `FrameBlock(Count, FirstTick, Frames, Samples)` (`:61-70`), with `FrameSnapshot.NamesSameFrame` /
  `PictureLag`; the projection returns `null` until the picture and block are committed.
- **The channels and the design's own words**: `Channels.PsgRegisters` (0x4B),
  `Channels.PsgEnvelope` (0x4C), `Channels.AudioFifo` (0x4D) are registered with no writer
  (`Channels.cs:81-87`; design §3.2 table rows 304–308); the paragraph after the table
  (`design/analysis-toolchain.md:327-329`) says writing anchors into the homes is "the finding's
  follow-up (a folded record would move both folds and is the owner's bless, not this ticket's);
  Sound's two homes are `#451`". §6 (`:663-664`) names `#450` as the STE DMA residue.
- **A slot collision to know about**: `Channels.BlitterCommand` is `Internal 0x44` (`Channels.cs:61`)
  and `Sound.MicrowireLog = Channels.Slot(0x44, "Microwire")` (`Sound.cs:124`) is also `Internal
  0x44`; `Engine.LogInternal` keys internal logs by `channel.Id` (`Engine.cs:159-163`), so both
  channels resolve to one `ValueLog` (design rows 308 and 318 both print 0x44). A capture that
  reads 0x44 by number will also see blitter control records; name the collision as a finding in
  the after-record (a slot re-assignment is a machine change and the owner's ruling).
- **What does not exist**: any STE DMA capture class, any rows for it, any `Wave`/WAV output (that
  is #516, not this ticket).

### #451 — the PSG anchors

- `Channels.PsgRegisters` (0x4B, "PSG register file writes — visible only on the shared bus wire
  today") and `Channels.PsgEnvelope` (0x4C, "PSG tone/noise/envelope counters and levels — no anchor
  exists today") (`Channels.cs:81-84`); register appends no record
  (`Channels.cs:62-67` comment).
- `Sound.Register(int offset, ushort value, bool isWrite, long instant)` (`Sound.cs:525`): even
  `$FF8800`/mirrors (`(offset & 0x02) == 0`) is the select port (stores `_selected`, sets the read
  latch, `Writes++`); odd bytes (`$FF8801/$FF8803`) are void aliases (read floats `$FF`, store
  ignored); `$FF8802`/mirrors is the data port — a write with `_selected < 16` sets the read latch
  then `Store(_selected, written)` (`:712`, clamping to the implemented bits); a write with
  `_selected >= 16` is ignored; a data-port read floats `$FF`. No `Engine.Log(...)` record is
  appended anywhere on these paths.
- The record machinery exists: `Chip.Write(t, channel, mask, value)` (`Chip.cs:135`) →
  `Engine.Write` → a `ValueLog` of records `(Instant, Value, Mask…)`; `Engine.Log(channel)`
  (`Engine.cs:132`); internal logs are folded into the digest/folds.
- `PsgRecorder`/`PsgCapture` currently read the shared **bus wire** (`$FF8800–$FF88FF`); the ticket
  forbids touching the bus wire's records or the capture's public shape — its output must stay
  identical when read through the channel.
- The ticket's price note is the rule: a folded record moves `run.digest`/`run.stream` (design
  §3.2 says so); measure the pair on the branch with the blessed command, quote `pops a frame`,
  `batches` and the desktop frame, and ask for the bless in the same turn the PR opens. The PR that
  moves the pair never touches `EXPECT_*`.

## 2. The ticket's asks, in the order to take them

**A1 — #450: the typed STE DMA capture (analysis layer only).**

1. New type(s) in `TheST.Emulator.Analysis.Assets` (beside `PsgCapture`), a recorder over the live
   machine in the `PsgRecorder` shape: observe the machine's records and the Sound view at batch/
   block boundaries; record per block (indexed by the Sound block's own `Frames`/`FirstTick` and
   what the capture calls a block): (a) the programmed state — SAMPMOD writes
   (`$FF8920/$FF8921`), Microwire shift word and mask writes (`$FF8922–$FF8925`) with the transfer/
   abort counts, the frame base/top/SCNTL register writes (`$FF8900–$FF8915`), and the `SREQ`/
   `SLOAD` wire records; (b) the block's samples from the machine's committed `FrameBlock`
   (`FrameSnapshotProjection.Of` path, not a second oscillator); (c) the LMC1992 mixer volume
   — the Microwire command bytes (`MicrowireLog`) — recorded by block index if the slice includes
   it (the ticket asks to decide; recommend yes, as Microwire command records, because that is the
   only volume record the machine keeps).
2. **Write down the three decisions in `design/analysis-toolchain.md` §6 and the class doc**: whose
   record is the reference (the Sound chip's committed `FrameBlock` for samples; the shared bus wire
   for the `$FF8920–$FF8925`/`$FF8900–$FF8915` programmed writes, since `Channels.AudioFifo` 0x4D
   has no writer); the block-cut rule (the completed block — `BlockFirstTick`/`BlockCompletions` —
   not the video frame cut the PSG capture uses); whether the mixer's volume writes belong in the
   same capture (recommended yes, as above).
3. **Witness**: a literal 68000 fixture (bare machine, in the `PsgProgram` style) that programs
   SAMPMOD and the frame base/top/`SCNTL`, loads a short literal sample buffer into RAM, enables
   the channel, writes a Microwire volume and runs N frames. Assert: the capture's programmed-state
   rows equal the literal script; the first block's samples equal the literal buffer and the
   machine's own committed `FrameBlock` for the same block; a block's `FirstTick`/`Frames` are the
   Sound chip's; the SREQ/SLOAD events and the abort/transfer counts match. Put the rows in
   `check-assets` or a new `check-ste-sound` with its own `Program.cs` case and `validate.sh` row
   (own `ok` prefix and count from the run); prove one row red under a mutated expected byte.

**A2 — #451: the anchors into `Channels.PsgRegisters` / `PsgEnvelope` (machine ticket).**

1. Emit one record into `Channels.PsgRegisters` (0x4B) from the Sound chip's own register-write
   path for every PSG register write, with a record shape fixed here (instant, register 0–15,
   value; decide and document whether a select write is a record too and whether writes the chip
   ignores — odd alias, data write with select ≥ 16 — are recorded; recommend: accepted data
   writes only, with the rule in the channel's doc comment and the design row).
2. `Channels.PsgEnvelope` (0x4C): decide whether it takes the counters' anchors (the counters are
   arithmetic by ADR 0013 §4 — a named exception like `TimerD` in the design table) or stays empty
   with that sentence written where the field is. Whatever the call, put it in the design row and
   the commit message; do not invent a second model of the counters.
3. Do not touch the bus wire's records or `PsgCapture`'s public shape; the capture's output must
   stay identical when read through the channel (the new row and the existing capture rows both
   pass).
4. **Witness**: a row (in `check-sound`, `check-assets`, or a new check) that runs a literal PSG
   write script through the machine's bus cycles and asserts `Channels.PsgRegisters`' records equal
   the decoded bus-wire writes record for record, instant for instant; the count printed; prove the
   row can fail (delete one emission, observe red, restore). `check-assets` **54 ok** and
   `check-debugger` **36 ok** stay green.
5. **The price, measured before the PR**: take the folds on the branch — `boot --frames 1400`
   (Debug, colour) and `boot --frames 1400 --monitor mono` — beside the parent (`origin/main` at
   the session's start), quoting both pairs, `pops a frame`, `batches`, desktop and `loadavg`.
   If the pair moved: open the PR with both trees' boots and ask for the bless in the same turn;
   do not edit `EXPECT_*`; after the owner's word the `bless(#…)` commit cuts the four constants
   and re-blesses `check-scu-trace`/`check-mfp-trace` if their chains moved. If the pair is
   unmoved: write **no bless owed** in the record with the readings.
6. Run `scripts/validate.sh` and `scripts/cpu-shape-check.sh <parent>` (a machine ticket); quote
   each, with the G8 series and the parent-alone reading if G8 is red.

**Docs (both slices)**: `design/analysis-toolchain.md` §3.2 (Sound rows' state/decision) and §6 (the
new capture/decisions); the-st-analysis-toolchain → `references/assets-and-inputs.md` (sound
capture section); the batch record `docs/handoffs/the-st-450-451-after-sound-records.md` naming both
slices and their stamps.

## 3. The bar to reproduce

- **A1 (#450):** analysis-only — `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no
  new package; `net11.0`; CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS
  (`16 ok`); both builds and the harness project's own build 0/0; `check-assets` 54 + new rows
  green (count from the run); `scripts/validate.sh` PASS on the clean committed tree, own
  `TMPDIR=/opt/data/cache/scratch-450`, no sibling harness; machine folds/wake chains/corpus
  unmoved, **no bless owed**.
- **A2 (#451):** machine ticket — `check-sound` **124 ok**, `check-assets` **54 ok**,
  `check-debugger` **36 ok** at the start, all green after with the new witness count; folds
  measured on the branch beside the parent (both tubes; the baseline constants above); if moved, the
  PR carries both trees' boots and the bless ask, `EXPECT_*` untouched; `scripts/validate.sh` PASS
  (or its G8 host reading quoted with both series and the parent alone); `scripts/cpu-shape-check.sh
  <parent>` PASS or its G8 host reading quoted; `src/TheST.Machine` moves only the anchor paths
  (`Sound.cs`, and the channel docs if needed).

## 4. Traps

1. **Slot 0x44 is claimed twice.** `Channels.BlitterCommand` (`Channels.cs:61`) and
   `Sound.MicrowireLog = Channels.Slot(0x44, "Microwire")` (`Sound.cs:124`) are both `Internal 0x44`
   and `Engine.LogInternal` keys by id (`Engine.cs:159-163`): the two share one `ValueLog`. Do not
   decode "slot 0x44" as Microwire in a capture; use `Sound.MicrowireLog` and expect foreign
   records until the slot is re-assigned. Name it in the record (and fix it only if the owner rules
   — it is a machine change with a fold price).
2. **`Channels.AudioFifo` (0x4D) has no writer — and #450 is analysis-only.** The bus wire is the
   record for the `$FF8920–$FF8925` writes and the `ISoundView` fields/`SREQ`/`SLOAD`/`FrameBlock`
   are the sample path; adding a writer to the FIFO is a separate machine ticket and the owner's
   bless.
3. **The block cut is the Sound chip's, not the video frame.** `PsgCapture` cuts at `Ticks.Frame`
   (641 024) because the PSG writes are frame-programmed; the STE block is a completed block
   (`BlockFirstTick`, `BlockCompletions`, `BlockCount`), and `FrameSnapshotProjection.Of` returns
   `null` until both the picture and the block exist. A capture that cuts at video frames reports
   the wrong block boundaries; the samples are 16-bit signed stereo interleaved (`FrameBlock`).
4. **Byte writes on the STE page duplicate the byte on both halves.** U401 has no A0: a byte write
   presents `(byte * 0x0101)` on the 16-bit register; the odd/even byte read selects the lane
   (`Sound.Page`'s `size`/`lane` doc). The PSG's D15–D8 lane rule (`PsgRecorder`) is not the DMA
   page's rule; decode the `$FF8920–$FF8925`/`$FF8900–$FF8915` records with `Sound.Page`'s
   semantics.
5. **A folded record moves the digest and both folds.** Design §3.2 says so in its own words; the
   PR that moves the pair never edits `EXPECT_*`; measure both tubes (colour + mono) and quote
   `pops a frame`, `batches`, desktop and `loadavg`, and ask for the bless in the same turn the PR
   opens. A capture/recorder is an observer: it must add no record, wake or fold (the
   `PsgRecorder`/`ReplayProbe` rule).
6. **The two sound checks print different `ok` prefixes.** `check-sound` prints `   ok  ` (three
   spaces; `PsgChecks.cs:700`) and `validate.sh:680` counts `'   ok '`; `check-assets` prints
   `  ok  ` (two spaces) and `validate.sh:554` counts `'^  ok  '`. A copied row with the other
   pattern prints 0 beside a green `PASS`; run the check after the last row edit and quote that
   count.
7. **Drive the fixture through bus cycles, not the chip's methods.** A literal 68000 program that
   writes `$FF8901`, `$FF8903…`, `$FF8920…`, `$FF8800/$FF8802` exercises the decode, the lane rule
   and the bus record the capture reads; a probe that calls `Sound.Register`/`Sound.Page` directly
   passes over both and proves nothing about the capture.
8. **Adjacent tickets stay separate.** #516 (audio WAV output + per-frame sound-state log) is the
   S8 instrument, not #450; do not write a WAV writer here. #451 touches only the PSG channel
   anchors (and the envelope decision); the STE DMA register/FIFO anchors are not in it.
9. **Fixtures are literals.** No owner tune or sample is committed (the S5 record's rule); the
   title's driver/samples stay outside the-st.

## 5. Reading list

- Tickets **#450** and **#451** (bodies carry scope, price, witness, must-not-move, reading list).
- `design/analysis-toolchain.md` §3.2 (the channel table; the paragraph at `:327-329`), §6 (Sound
  bullet), §9 (checks); `design/sound-path.md` (§3 PSG, §4 requester FIFO/SREQ/SLOAD, §5 Microwire/
  LMC1992, §6 block); `research/st-disk-image-analysis.md` §6.3.
- `docs/handoffs/the-st-430-after-assets-and-inputs.md` (S5 record: the bus-wire capture, its
  witness and the finding).
- `src/TheST.Machine/{Channels.cs,Wires.cs,Chip.cs,Engine.cs}`,
  `src/TheST.Machine/Chips/{Sound.cs,SystemControlUnit.Sound.cs}`,
  `src/TheST.Emulator/View/FrameSnapshot.cs`,
  `src/TheST.Emulator/Analysis/Assets/PsgCapture.cs`,
  `tools/validation-harness/{CheckAssets.cs,PsgChecks.cs,MicrowireChecks.cs}`.
- The `the-st-handoffs` skill's `references/fold-blessing.md` (the bless protocol, both tubes, the
  wake chains).
