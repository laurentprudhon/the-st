# #751 (M5) — the sound-path census: the 2.4 ms the STE DMA sound channel costs beyond its SREQ arm

> **Handoff for `wayfinder:task` ticket M5** (map [#743](https://github.com/laurentprudhon/the-st/issues/743),
> frontier). Written 2027-01-02. Base `60110d2f`; material on branch **`65-abl`** (`0027bbef`):
> scripts, FINDINGS **§33**, map brief `docs/handoffs/the-st-743-three-families.md`. M5 is
> **unblocked**; it is the follow-up named in FINDINGS §33.3, the companion of M4 (#750) — the same
> sound-on path, the part E1 did not explain. Its split goes to D1 (#752). No `src/` change lands.

## 1. what is known, and what is left

On the reference workload the **STE DMA sound channel playing** costs the frame **2.85 ms**
(leave-one-out `minus dma` 8.18 ms against `full` 11.0 ms; `only dma` 10.50 ms against the `floor`
7.76 ms — §33.2), with **unchanged instructions** (21 611 976 against the floor's 21 609 702) and:

| counter, per frame | floor (sound off) | only dma (sound on) | change |
|---|---:|---:|---:|
| `pops_per_frame` | 59 562.1 | 59 917.5 | **+355.4** |
| `subscriptions_per_frame` | 97 026.1 | 137 511.6 | **+40 486** |

Two pieces are priced already:
- **the SCU's `SREQ` subscription arm** (the second wire in `SystemControlUnit.Run`'s sound branch):
  **−0.40 ms** when dropped (E1, 3/3 pairs), removing 36 813 subscriptions/frame — but E1 moves the
  folds (the refill slips a window); M4 (#750) studies it;
- **the wire reads** in `NextEvent` (`SoundSlotIsOwed → Pads.SREQ → Engine.ValueAt`): **≈ 0**
  (E2, −0.09 ms median, folds identical; `65-exp` `7de52979`).

That leaves **≈ 2.4 ms a frame for the same ≈ 59 900 wakes** (≈ 40 ns a wake) — this ticket's question.
Note the `only dma` row's +355 pops are the sound side's own wakes (the Sound chip's `SLOAD` refills
while it plays) and the +3 673 subscriptions not accounted for by E1's 36 813 (probably the Sound
chip's own 3-channel wait — `SLOAD`, Microwire log, `/RESET` — times its wakes; verify).

## 2. §0 — the one thing first

```bash
cd <worktree on 65-abl>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo
python3 scripts/measure-reference.py --tag smoke        # 11.0-11.3 ms, 24 950 568 instr, 58 364.8 pops/f
python3 scripts/measure-reference.py --skip dma --tag smoke-dma   # sound off: the same workload without the channel
```

Confirm the two readings match §33's (`full` 10.8–11.3 ms; `minus dma` 8.18; the counters above). Then
build the census scratch copy — **the same instrument M1 (#747) needs** (FINDINGS §31.1's recipe:
`WakeCensus.cs` + one call at each of the engine's three resume sites, per-chip work counters). If M1
ran before, reuse its build and path. Check its inertness the §31.1 way: the counts must reproduce a
plain Debug run's folds (reference workload baseline: digest
`4dccc11964702a5e975271160aae0306cf002c86d7d2acd72e5165184a89c3cd`, stream
`f30639e762683b343d293c6dbee4c8ca4236665497acd01d992f8d26269ad2d9`, instructions 9 688 693 at 1 400
frames).

## 3. the split to take

**3.1 The SCU's body with sound on vs off.** Run the census on the reference workload **with** the
sound channel (the full guest) and **without** it (`--skip dma`). For the SCU: resumes/frame, work
deltas, ns per wake (machinery / body) in both, and the same for the Sound chip and for Video/Timers
(does the sound channel move another chip's wake count?). The sound-on body's extra ns × 58 365
SCU wakes/frame should explain most of the 2.4 ms. *Do not quote a frame mean from the census build*
(§31.1: 12.85 vs 12.42 ms): quote shares and counts, and the clean means from `measure-reference.py`.

**3.2 The code parts inside the sound-on SCU body**, in this order (a Stopwatch pair around each
named call in the scratch copy; the rent is ~17 ns a pair, so only parts worth > 1 µs a frame need
one — or sample every Nth wake):

| part | where (main at `60110d2f`) | why it is a suspect |
|---|---|---|
| `ConsumeSoundRequest()` | `SystemControlUnit.cs:477-491` | called on **every** SCU wake while `SoundEnabled` (`:289-292`): `Engine.Log(Wires.SoundRequest)` + `IndexAfter(_sreqSeq)` walk + a loop; ~59 900 calls a frame |
| `SoundSlotIsOwed()` / `SoundSlotAt()` | `:500`, `SystemControlUnit.Sound.cs:374-384` | evaluated inside **every** `NextEvent()` (`SystemControlUnit.Raster.cs:430-437`) — how many `NextEvent` calls does one wake make? Count them; `SoundSlotAt` does an arithmetic window (`/ CycleTicks`, a const shift) |
| the sound-on `WaitFor` shape | `SystemControlUnit.cs:329-357` | 4-arm wait with 2 real channels vs the sound-off 1-channel wait (`:325`) and 3-channel (`:360-365`); `WaitForEither` → `AddSubscriber` per real channel (`Engine.cs:696-767`) |
| `HandleEvent`'s slot work | `:512-…`, `BurstCycle`/`EndBurst` `:1151`/`:1195`, `AdvanceSound` (`SystemControlUnit.Counters.cs:79`) | one slot a granted word while SREQ stands: how many slots/frame (at 12.5 kHz mono ≈ 125 words/frame) |
| the Sound chip's own wakes | `Sound.cs:1389-1442` (`Run`, a `ValueTask` coroutine waiting on `SoundLoad`, `MicrowireLog`, `/RESET`), `:1365-1381` (`PublishRequest`, `:1735` `BlockCompletions`, `:1920` `WordsLatched`, `:1923` `SamplesDrained`, `:1932` `RequestEdges`, `:1926`/`:1929` `Underruns`/`SlotOverruns`) | +355 pops/frame; §31.3 measured the sound render at **1 wake a frame, 17.7 µs** on the boot — does the per-frame render grow when DMA plays (samples drained, mixer)? |
| the SCU's burst-branch arm | `SystemControlUnit.cs:331-338` | the 4-wire wait (Bus, DiskReady, Bg, SoundRequest) while a burst FIFO is published and sound plays; E1 only touched the no-burst branch — check whether the workload's Fread bursts make this arm count |

**3.3 Differential checks** (each with the Debug digest on boot + workload; a change that moves it is
not free): mute `ConsumeSoundRequest` (expect the stale-cursor failure or nothing — check), test the
sound-on wait with the `SREQ` arm dropped (E1's −0.40), with the `SREQ` arm only when low (M4's shape
a), and check whether the sound-off path (`_burstFifo is null && !SoundEnabled` → 1 channel) could be
the *only* wait the SCU uses while sound plays (i.e. whether the extra arms are needed at all while
the slot date exists). M4 and M5 share this ground: agree on who owns which variant — M4 owns the
SREQ arm and its shapes; M5 owns the other parts of the 2.4 ms and the Sound chip.

**3.4 The reconciliation**: the parts must sum to the channel's 2.85 ms (or to the 2.4 ms after E1's
0.40) within the pair spread (±0.2 ms). If they do not, say what is unexplained and how much.

## 4. what a closed M5 shows

A comment on #751 with: the SCU sound-on vs sound-off census table (resumes, ns/wake, body ns), the
part split summing to the 2.85 ms (with E1's share named), the Sound chip's wake count and ns with
sound playing, and the candidate optimisations ranked for D1 — each with its measured or estimated
ms/frame and whether it keeps the folds. A FINDINGS §33 addendum (or §33.5) if the owner asks.

## 5. witnesses

- The census counts (deterministic) per configuration; the clean Release window means and
  `cpu_ms_per_frame` from `measure-reference.py` (loadavg recorded); Debug digest and stream for any
  behaviour check; alternating pairs for any code change (`scripts/ab-reference.py`).
- The `full` and `minus dma` rows of §33.2 are the bar to reproduce.

## 6. traps

- **The census build taxes the frame** (12.85 vs 12.42 in §31.1, on a different tree): its frame mean
  is not a reading. Convert with clean means and the census's shares.
- **`--skip dma` changes the guest only** (it does not set SAMPMOD/SCNTL), which leaves the SCU with
  `SoundEnabled` false — the *code path* changes too (fewer branches, 1-channel wait). That is part
  of the price being measured (the channel's cost is not just the Sound chip's work); say so.
- **`SoundSlotAt` never returns a past slot** (window arithmetic), the FIFO is **4 × 16-bit words**
  (`Sound.cs:50`), `PublishRequest` writes one record per SREQ level change, `RequestEdges` counts
  them; `ConsumeSoundRequest` keeps the subscription cursor honest — keep it.
- **The Sound chip's `Run` is a `ValueTask`** (compiler state machine) — §31.9 named it as the last
  compiler-driven coroutine; if its wakes matter, its codegen is a candidate for M2's family.
- **The DMA sound plays forever** in the fixture (SCNTL repeat, 4 KB loop): the channel is on from
  the guest's setup (~frame 1285) to the end, so the window 1400–2400 is all sound-on — no
  transition inside the window to bias the mean.
- Do not re-measure E1 or E2: §33.3 has both (E1 −0.40 ms folds move; E2 −0.09 ms folds identical).

## 7. reading list

1. FINDINGS §33.2–§33.3 (the matrix, E1/E2, the 2.4 ms sentence this ticket exists for), §31.3 (wake
   cost and the 17.7 µs sound render), §31.1 (the census instrument).
2. `src/TheST.Machine/Chips/SystemControlUnit.cs:274-368` (`Run`), `:442-500`, `SystemControlUnit.Sound.cs`
   (`SoundSlotAt`, `SoundEnabled`, the slot), `SystemControlUnit.Counters.cs:79` (`AdvanceSound`).
3. `src/TheST.Machine/Chips/Sound.cs:50`, `:1361-1381`, `:1389-1442`, `:1735-1940` (counters).
4. `src/TheST.Machine/Engine.cs:696-782` (`WaitForEither`, `AddSubscriber`), `Chip.cs` (`Arm`/`Disarm`).
5. `design/sound-path.md` (the requester, the FIFO, the block), `design/disk-path.md` (the burst
   FIFO path the sound shares the SCU with).
6. `docs/handoffs/the-st-750-the-sreq-arm-e1.md` (the companion ticket) and
   `docs/handoffs/the-st-747-between-wakes-cost-table.md` (the shared census build).

## 8. what not to do

- No `src/TheST.Machine` change; no committed instrument; no frame mean from the census build.
- Do not fold M4's shapes into this ticket or M5's parts into M4 — the two are separate reviews for
  D1; cross-reference, don't merge.
- Do not present the 2.85 ms as one lever: E1 already showed a third of the *suspect* cost (the arm)
  is a re-bless question, and the rest has not been localised yet.
