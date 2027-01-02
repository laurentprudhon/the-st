# #750 (M4) — the SREQ arm (E1) studied to the bottom: what moves, and the shapes that keep the saving

> **Handoff for `wayfinder:task` ticket M4** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base `60110d2f`; material on branch **`65-abl`** (`0027bbef`, scripts,
> FINDINGS **§33**, map brief `docs/handoffs/the-st-743-three-families.md`) and branch **`65-exp`**
> (`7de52979`, the E2 experiment). M4 is **unblocked**. It is the deeper study the owner asked for of
> the E1 option; its recommendation goes to D1 (#752). No `src/` change lands from M4 itself — a
> surviving shape is proposed as a diff and D1 rules it.

## 1. what E1 is, and what it already showed

While the STE DMA sound channel plays, the SCU waits on **two** wires per wake — `Wires.Bus` and
`Wires.SoundRequest` (`SREQ`) — in `SystemControlUnit.Run`'s `SoundEnabled` / `_burstFifo is null`
branch (`SystemControlUnit.cs:340-356`). E1 drops the `SREQ` arm: replace `Wires.SoundRequest,
_sreqSeq,` with `default, 0,` in that `WaitFor(...)` (a one-line variant, not committed).

Measured on the reference workload (`scripts/ab-reference.py /tmp/ab/A /tmp/ab/B --pairs 3`, frames
1400–2400, loadavg 1.1–1.9):

| reading | baseline A | E1 B | delta |
|---|---:|---:|---:|
| window mean, pairs | 10.89 / 11.05 / 10.94 | 10.48 / 10.68 / 10.51 | **−0.41 / −0.37 / −0.43 ms** (median −0.41) |
| `subscriptions_per_frame` | 133 157.6 | 96 344.3 | **−36 813** |
| `pops_per_frame` | 58 364.8 | 58 131.2 | −233.6 |
| `instructions` | 24 950 568 | 24 950 568 | identical |
| Debug 1400 frames: `digest_sha256` | `4dccc119…c3cd` | `2d6af2aa…1c10` | **moved** |
| `stream_sha256` | `f30639e7…d2d9` | `6efa3910…7759` | moved |
| `batches` | 40 276 303 | 40 278 172 | +1 869 |

So the arm is **0.40 ms** (3.5 % of the 11.50 ms budget) and 36 813 of the frame's 133 158
subscriptions, but dropping it moves the record stream. **E2** (`65-exp` `7de52979`) showed where the
cost is *not*: caching SREQ's level in the SCU (`_sreqLevel` kept by the cursor `ConsumeSoundRequest`
already walks; `SoundSlotIsOwed()` reads the field) gave −0.09 ms median (spread −0.15…−0.03) with
identical folds (digest `4dccc119…`, stream `f30639e7…`) — i.e. the wire *reads* in `NextEvent` are
not the cost; the arm (subscription + wake) is.

## 2. §0 — the one thing first: reproduce E1 and get its two streams

```bash
cd ~/the-st-wt/65-exp           # branch 65-exp (E2 committed there); E1 is the one-line edit above
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
git checkout 7de52979 -- src/TheST.Machine/Chips/SystemControlUnit.cs   # E2 (or start from 60110d2f for E1)
# apply the E1 one-line edit, build Release and Debug, then:
dotnet build TheST.sln -c Debug -v q --nologo
tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --keep-frames \
  --floppy ~/the-st-wt/65-abl/runs/65-abl/refer-full.st --pexec '1140:A:\REFER.PRG' --out /tmp/e1-dbg
# baseline (main/65-abl's src, same disk, same frames) -> /tmp/a-dbg  (done 2027-01-01: /tmp/dbgA)
```

The baseline Debug run already exists in the session log (`/tmp/dbgA`: digest `4dccc119…`, stream
`f30639e7…`, batches 40 276 303, frames_to_desktop 380, instructions 9 688 693); regenerate it if
`/tmp` was pruned. E1's `/tmp/dbgB` existed too (digest `2d6af2aa…`) — a Debug run of the reference
workload is ~3 minutes under load, and its two 600 MB streams (`run.digest`, `run.stream`) are what
§3 needs.

## 3. the sub-questions, in order

**3.1 What moves.** `run.stream` is one 64-bit hash per record (16 hex chars a line, no seq — the
same records as `run.digest` without their identity); `run.batches` maps a record ordinal to its
instant (sparse pairs `ordinal instant`, e.g. `0 0`, `1024 14320`). Diff A's and E1's `run.stream`
line by line in Python: the first differing line index is the first record that moved; read its
instant from `run.batches`; then describe the records around it (which channel, which chip drove it —
the record's channel/wire is in the identity in `run.digest`'s chain, or re-run with a Debug build
that prints the record, or diff with the harness's own `check-trace-diff` where it applies). Count
how many lines differ in total and classify them (SLOAD? SoundRequest? the sound block? the SCU's
slot anchor?) — that classification is the answer to "what does the arm guard?".

**3.2 How many refills slip, and is the arm really redundant.** The sound side's counters are on
`Sound` (`Sound.cs:1735-1940`): `BlockCompletions`, `WordsLatched`, `SamplesDrained`, `RequestEdges`
(SREQ changes), `Underruns`, `SlotOverruns`, `ToneToggles`, `EnvelopeSteps`, `NoiseShifts`; the SCU's
sound path is `SoundSlotIsOwed()` (`:500`), `SoundSlotAt()` (`SystemControlUnit.Sound.cs:374`),
`NextEvent()`'s slot date (`SystemControlUnit.Raster.cs:430-437`), `BurstCycle`/`EndBurst` (`:1151`,
`:1195`). Compare A and E1 over the run: how many more/less `RequestEdges`, block completions, and
how many slots are missed (a slot missed = a window late, because `SoundSlotAt()` **never returns a
slot in the past**). The arm's wake count is the difference in `pops_per_frame` (233.6/frame) and
`subscriptions_per_frame` (36 813/frame) — but note the subscription count also counts the *arm* of
the 4-channel wait, so per wake the SCU now arms 1 instead of 2.

**3.3 Behaviour-preserving shapes to measure** (each: 3 alternating pairs on the reference workload,
and a Debug digest/stream comparison on **boot and workload**):

| shape | the idea | expected effect | the risk to check |
|---|---|---|---|
| **a. arm SREQ only while it is low** | a *rising* edge is what the SCU must catch; while SREQ stands, the slot date from `NextEvent()` already wakes the chip | when SREQ is high (the channel playing and the FIFO not full) the second arm buys nothing | noticing a *falling* edge late: the slot date then fires with nothing owed — a wake that finds no work, not a wrong record. Expect folds identical if the argument holds — check |
| **b. arm SREQ only outside the display window** (`!_de`) | `SoundSlotIsOwed()` requires `!_de`, so during display the wire tells the chip nothing it can act on | saves the arm during the display portion | SREQ rising during display must be seen when `_de` falls — does the chip wake at that edge anyway? (`NextEvent`'s `_de` transitions) |
| **c. date the arm at the slot from SAMPMOD's rate** | instead of a wire, the Sound chip computes when its FIFO crosses the 4-word threshold (it knows its sample rate: `SampleTicks`/`NextSample`) and the SCU arms a `WaitUntil` at that instant | removes the wire wake entirely; a pure date is cheaper than a subscription + stale pop | the instant must be exact to the slot phase, or the refill is one window late (the same fold move as E1) |
| **d. subscribe once per block from the Sound side** | the Sound chip publishes SREQ per FIFO change; instead the SCU could ask for one wake at the next block boundary | fewer wakes than the wire's per-change records | the same slot-phase question |

Measure each shape's subscriptions/frame, pops/frame and the digest; report the pairs. A shape that
keeps the folds identical and saves ≥ 0.2 ms is a candidate diff for D1; a shape that moves the folds
is priced like E1 (the re-bless question) — remember E1's −0.40 ms is the *ceiling* of this study,
because it removes the arm entirely.

**3.4 The judgement D1 (and the owner) will need.** If no shape is fold-identical, write the
trade-off for the re-bless explicitly: what moves (the record classes of 3.1), how much time is saved
(−0.40 ms, 3.5 %), and what else the arm does for the machine (nothing once a refill is one window
late? — that is what 3.2 answers).

## 4. what a closed M4 shows

A comment on #750 with: the stream diff (first differing record, its instant, the classes and the
count), the refill/slot count (3.2), the table of shapes (pairs + digest for each), and a
recommendation for D1: the diff to take (if any), or "E1 is a re-bless question worth −0.40 ms".
Plus the finding §33.3 already holds: the wire reads are not the cost (E2 neutral) — so a session
does not need to redo E2.

## 5. witnesses

- Pairs through `scripts/ab-reference.py /tmp/ab/A/validation-harness <B> --pairs 3` (the median of
  the paired deltas is the datum; 3/3 same sign).
- Debug folds: `run.state`'s `digest_sha256` and `stream_sha256` (the baseline numbers in §1), on the
  boot (`boot --frames 1400` with no `--floppy`, its own baseline taken on the same branch) **and**
  on the reference workload.
- Counts: `subscriptions_per_frame`, `pops_per_frame`, `instructions` are deterministic — every
  shape's row must carry them.

## 6. traps

- **`SoundSlotAt()` never returns a slot in the past** (`SystemControlUnit.Sound.cs:374-384`: the
  window is `(Clock - StrobePhase + CycleTicks - 1) / CycleTicks`, bumped by one if it equals
  `_soundWindow`). A wake that arrives after the strobe loses the window — this is *why* E1 moves the
  folds, not a bug.
- **The SREQ FIFO is four 16-bit words** (`Sound.cs:50`), the wire is a **level** published on each
  change (`PublishRequest`, `Sound.cs:1365-1381`: one record per change), and `RequestEdges` counts
  them. `ConsumeSoundRequest()` (`:477-491`) walks those records up to `Clock` and keeps the
  subscription's cursor honest — do not drop it.
- **`NextEvent()` calls `SoundSlotIsOwed()`** (`SystemControlUnit.Raster.cs:430`), which reads
  `Pads.SREQ` → `Engine.ValueAt(Wires.SoundRequest, Clock)` → `ValueLog.ValueAt`. E2 showed reading
  the wire is ~0 cost, so don't chase that again (the E2 commit is `65-exp` `7de52979`).
- **The 4-channel `WaitFor`** skips `default` arms by `Id != 0` (`Engine.cs:749-767`); two real
  channels means two `AddSubscriber` (each `chip.Arm()` + `SubscriberSet.AddOrReplace`). A wake on
  one channel leaves the other's subscriber entry in place until it is replaced or fires stale.
- **`Wires.SoundRequest` has another driver**: with `SoundEnabled` and a published burst FIFO the
  SCU also subscribes to it in the 4-wire branch (`SystemControlUnit.cs:331-338`) — E1 only touched
  the `_burstFifo is null` branch. Check whether the burst branch matters for the workload (the
  guest reads the disk every 4th frame, so bursts do happen).
- The census counters for the sound side are §31.1's (`RequestEdges`, `WordsLatched`, ...); the
  reference workload's counts are in §33 (58 FDC commands, 23 483 interrupts, 306 736 blitter words).

## 7. reading list

1. FINDINGS §33.3 (E1, E2, the 2.4 ms remainder), §33.4 (the tree), §31.3 (what a wake costs).
2. `src/TheST.Machine/Chips/SystemControlUnit.cs:274-368` (`Run`, both `SoundEnabled` branches),
   `:442-468` (`ConsumeBusRecords`), `:470-500` (`_sreqSeq`, `ConsumeSoundRequest`, `SoundSlotIsOwed`).
3. `src/TheST.Machine/Chips/SystemControlUnit.Sound.cs:374-384` (`SoundSlotAt`),
   `SystemControlUnit.Raster.cs:405-440` (`NextEvent`'s slot date), `SystemControlUnit.Sound.cs:121`
   (`SoundEnabled`), `SystemControlUnit.Combiner.cs:111` (`RecomputeIpl`).
4. `src/TheST.Machine/Chips/Sound.cs:50` (the 4-word FIFO), `:1361-1381` (`PublishRequest`),
   `:1389-1442` (`Run`, a `ValueTask` coroutine), `:1905` (`SoundRequest`), `:1735-1940` (counters).
5. `src/TheST.Machine/Engine.cs:696-768` (`WaitForEither`, 4 and 5 channels), `:775-782`
   (`AddSubscriber`), `:960-1015` (`FireSubscriptionsSet`, the single-subscriber fast path).
6. The E1/E2 numbers as recorded in §33.3 and the `65-exp` commit message `7de52979`; the sound path's
   design: `design/sound-path.md` (the requester and the block).

## 8. what not to do

- Do not land a shape that moves the folds without an owner ruling (D1); do not edit `src/` on
  `65-abl` — experiments live on `65-exp` or a fresh scratch worktree.
- Do not re-run the whole ablation matrix: §33.2 is the bar, and E1's effect is measured against it.
- Do not confuse the `minus dma` delta (−2.85 ms, the **whole** sound channel: SCU arm + Sound chip +
  slots + subscriptions) with the arm's share (−0.40 ms); M5 (#751) splits the 2.4 ms remainder and
  is the companion ticket — coordinate on the same scratch census build if you both build one.
