# The bus cycle as an instrument (`the-st`)

How to see one bus cycle — its lanes, its instants, and the pins/states inside the wait — without
adding a record, a counter or a stored latch. Read this before a ticket that touches `BeginCycle`,
`EndCycle`, the pads, the access class or a state display; the code's own headers carry the same facts,
and this file carries the *measurement* recipes.

## 1. Instants are when a chip acts, ticks are when time moves

- `Engine.MachineTime` is the **last instant that was drained**, not the tick the host asked for:
  `Engine.Run(t)` leaves it at the last instant ≤ t that had work.
- A chip's `Clock` jumps between resumptions; a CPU suspended in a bus cycle keeps the clock it was
  resumed at (the assertion instant) for the whole wait.
- So a per-instant reader sees almost nothing inside a cycle: the assertion and the release, nothing
  between. **A state between two instants is a state nobody is in** — do not build a display that
  claims otherwise, and do not conclude the state machine is broken when a loop over `Engine.Run(tick)`
  never prints the middle states.
- The recipe that does show them: a **pure reader** `StateAt(tick)` (records + tick in, name out),
  walked over ticks **after** the cycle has run. Decide the display member as `StateAt(MachineTime)`.
- The transfer/release-shaped states are read from the **release record, which is the answer's own
  record**: a live reader inside the wait cannot know when its slave will answer, which is the point of
  a wait. Either walk them after the fact, or report the wait state live and say so.

## 2. Reading the pads inside a cycle

`Pins`/`Pads` read at the **chip's** clock, so during a wait every `Pads.*` read is that cycle's levels
— the assertion instant's. A harness row therefore steps the engine one tick at a time and snapshots:

```csharp
for (long tick = 0; tick <= limit; tick++)
{
    bench.Run(tick);                       // Machine.Engine.Run(tick)
    M68000.Pins pads = bench.Machine.Cpu.Pads;
    if (!pads.AS || !pads.RW) continue;     // a read cycle's strobes, or a fetch: skip
    var level = (pads.A1, pads.UDS, pads.LDS, pads.AS, pads.RW,
                 (pads.FC2 ? 4 : 0) | (pads.FC1 ? 2 : 0) | (pads.FC0 ? 1 : 0));
    if (lanes.Count == 0 || lanes[^1] != level) lanes.Add(level);   // equal neighbours = one cycle
}
```

Dedupe on the **tuple**, never on `cpu.Clock`: back-to-back cycles assert at the instant the previous one
released, so the clock does not change between them and a clock-keyed dedupe swallows a cycle.

## 3. A minimal bench

Reset vectors in a zeroed 0x40000 `Rom` (`SSP` at 0, `PC` = `$100`), the program written as words into
`Ram.MachineBytes` at `$100`, `Machine.Start()`, then `Engine.Run(tick)` in a loop. That is the smallest
machine on which any pin, record or state is the witness — no TOS, no disk, no frames.

## 4. The record group, and how long a cycle really is

At the assertion instant the leaf writes four records on `Wires.Bus`, then the release (mask 0x8000) at
the answer:

| lane | value |
|---|---|
| `0xFF00` | `A1–A23` high half |
| `0xFFFE` | the **even** address (A0 is never on the bus) |
| `0xFFFF` | the control word: `RW`=0x0100, `size`=0x10, odd lane=0x01, `FC0–FC2`=bits 12–14 |
| `0xFFFF` | the data word |

A cycle runs `answer − assertion` ticks, which is **16 — four CPU clocks** — for an assertion on the
CPU clock's 4-tick grid (`SystemControlUnit.AckStrobe`: the `ICLK8B` flip-flop's edges are one CPU
clock apart and the answer is one full bus cycle past the assertion, wherever in the 16-tick window
the assertion stood, phase 0 or phase 8). An assertion off that grid rounds up to the next 4-tick edge.
The old six-clock story (a phase-0 assertion losing a slot) is gone: do not read it off an instant.

**A wire with two writers is read by sequence, never by instant.** `Wires.Md` carries this chip's
bus-answer word *and* the video's four-word group delivery, which lands on a phase-0 instant every 64
ticks — so `ValueLog.ValueAt(answerInstant)` can return the video's last word as the CPU's data. The
read is the `MD` record immediately before the reader's `Answer` record (`_mdLog.IndexBefore(_answerSeq)`;
the two writes are adjacent statements of `PerformBusCycle`), and a faulted answer — which writes no
`MD` — reads 0, as does a record the 256-ring has dropped. **Every reader carries its own copy of the
read**: `M68000.EndCycle`, the harness `WorkloadDriver`, and the standalone `tools/disk-fdc-audit`
probe (`RawBus`). Grep `Wires.Md` across the tree before changing the answer rule; fixing one leaves
the benches blind or red. The same sweep applies to a moved formula: a harness check that recomputes
the answer rule locally (a copy of the old grid arithmetic) is a second site, and its row can still
pass because it compares a coarse byte — a 16-tick shift leaves the high byte unmoved.

## 5. The two pitfalls that cost a session each

- **`size` is 0 = byte, 1 = word.** The address-error rule is on **words only** (a word at an odd
  address); any byte address is legal, because there is no A0. A refactor that turns the `size`
  argument into a named value must spell the test `IsWord` — reading it as `Size == 0` inverts the rule,
  and **the corpus will not catch it**: a record is one instruction, and the fault becomes an exception
  the corpus already expects. What catches it is a *harness* row that runs a program: a byte write to an
  odd register address (say a byte port at `$FFxxxx+1`) faults, and the program never reaches the next
  thing it does.
- **A display composed on read is a reading, not a latch.** Re-expressing the leaf must move **no**
  number: dump `--clocks` and `--reads` on the parent and on the branch and `cmp` them (one line per
  record, so the diff is the proof), beside the corpus both columns and the fold pair. A moved dump is a
  changed machine, never a cosmetic edit.
