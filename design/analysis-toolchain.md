# The analysis toolchain — the machine that pauses and shows, the debugger API, and the offline agent-driven reverse-engineering process

STATUS: **design (v1)** — 2026-12-19, ticket
[#423](https://github.com/laurentprudhon/the-st/issues/423). Every **Ruled** block is the owner's, quoted
verbatim from that ticket's session of 2026-12-19, and from #411's plan of 2026-12-18; the rest is
`derived` (an argument from the quoted sources and the read code) or `read` (a fact of the tree, with its
file). The study it implements is [`research/st-disk-image-analysis.md`](../research/st-disk-image-analysis.md)
(#411); the build map is [#425](https://github.com/laurentprudhon/the-st/issues/425), slices S1–S6
(#426–#431).

## 1. What it is, and what it is not

`derived` The toolchain is **two API layers, one agent kit, and one process**:

| part | lives in | answers |
|---|---|---|
| **Layer 1 — the machine API** | `TheST.Machine` | what the machine is at an instant, what it was, and how to stop it there: a run that pauses on a condition at a batch boundary, and a view of every chip, wire and memory cell with its history |
| **Layer 2 — the debugger and analysis API** | `TheST.Emulator` | what the raw state *means*: CPU, memory, disk, input and video views, the analysis pipeline (volume, disassembly, CFG, the reversible C and its compiler, assets, the input map), and the session store |
| **the agent's kit** | `tools/analysis-cli` and `.hermes/skills/` | the commands an AI agent scripts and the skills that teach it the process |
| **the process** | offline, driven by an agent end to end | a reverse-engineering run whose output is its own repository of decompiled C and assets that compiles back to the original bytes |

`Ruled` (Q3, 2026-12-19) — the process's place:

> "a disk image analysis and decompilation process is not run in the host page process. this is an offline process driven by an IA agent from end to end. the-st emulator gives the AI agent skills and tools to drive the process. the decompiled code and assets projets is its own repo, starting empty with the disk images. the AI agent writes the decompiled code and assets projet using all the tools, skills and context. it can also search the web to get more info about the game. it can run the machine and observe what happens."

**Not this document's**, and each has its home:

- **the page's debugger panels** — their layout, their controls, their tabs: the host layer's (#217, #12).
  The seam's debug verbs and projections are fixed here (§8), nothing else about the page.
- **the decompiled project's contents** — its own repository; only the shape `init` creates is fixed (§7.3).
- **the emulator's own analysis UI** — there is none: the process is offline and the agent is its UI.
- **the flux containers and copy-protection circumvention** — declared deferrals elsewhere
  (`design/disk-path.md` §1); protection is a finding to report, never a thing to circumvent.
- **the workload's licensing** — the owner's own disks, never committed; fixtures in checks are built as
  literals.

**Taken as given** (settled before this ticket): the three projects and their layering (ADR 0016, with
`scripts/check-layers.sh` as the mechanical witness); wires as append-only value logs with the log as the
history the UI draws (ADR 0004); the internal register logs and the Debug-only digest (ADR 0008 §6); "a
breakpoint is not a suspension in the model: the host stops popping the queue at a batch boundary, so no
record and no digest can differ" (ADR 0009 §8); the seam's verbs and projections (ADR 0020); the five
containers, the BPB and the root directory (`design/disk-loader.md`); the EmuTOS symbols and the hash
accept-list (ADR 0010); the content-addressed store (`design/host-layer.md` §9); the `not V1` row that
named breakpoints, the disassembler and the memory explorer as undesigned (`design/host-layer.md` §11 —
this document is where they are designed).

**Already settled** by the 2026-12-18 rulings in #411: no new dependency; our own analyzers and our own
decompiler; the machine internals are ours to run a disk image on; an LLM is in the loop for naming; code
goes into `TheST.Emulator`; witnesses from the owner's collection, never committed; inputs cover
keyboard/joystick and mouse/GEM.

---

## 2. The rulings of 2026-12-19, quoted

**Q1 — pause on a condition at the batch boundary.**

> "at each batch boundary in Engine, we evaluate a condition, and pause the machine if it is true. the caller then needs to un-pause the machine explictily to resume execution. the condition is a  boolean function which gets 3 objects as input parameters : the absolute time of the machine, a list of counters - one by chip - incremented  for the chips which ran in this batch, a view of the machine - the internal state of all chips/wires/buses including the RAM - at the present time + their history records of previous values.  we then can express all kinds of breakpoints : run for a certain amount of time, run step by step for a specific chip, run a chip for n steps, run instruction by instruction based on the CPU internal state, run until a memory cell (variable / pixel ...) value changes (by looking at their history - we need a convenience function to express this), etc ..."

**Q2 — 256 values, history for every part, memory keeping one previous value.**

> "for now, i don't think we will need a history of more than 256 previous values. the main goal of this project is educational. we will need to be able to display diagrams of wire signals over time and history of changes to the internal state of the machine. if we want to display them to a user, 256 values seem already a lot to visualize and understand. but we need to make sure we have history for all parts of the machine. for example, memory (RAM) has no history. we should change the data structure to change memory : store 4 values for each memory cell : the value, the machine time it was set, the previous value, the previous machine tilme when it was set. the emulator can always run a chip for 256 steps, capture the state, and resume for a new iteration if it ever needs a longer trace."

**Q3 — offline, agent-driven (quoted in §1).**

**Q4 — fully typed C, and reversible.**

> "i want fully typed C code with named structs, variables and functions. after thinking about it, i also need areversible process : this code should compile back to the original machine code. so there should be not optimization process in either direction. Just naming things for what they are, but keeping one to one code structure fidelity."

**Q5 = a** — the session store lives in the store directory, `analyses/<id>.json`, keyed by the image id.

**Q6 = b** — this design also fixes the seam's debug verbs and projections (§8).

**#429's four questions, settled 2026-12-20** — "1. yes; full sweep. 2. no sugars. 3. yes, byte arrays.
4. ok with your lean." — the compiler's inverse is witnessed over all 65 536 first words; the decompiler
emits one statement per instruction (tier 1 where its lowering is the exact bytes, else the tier-2
intrinsic) and no sugars (the tier-3 sugars live in the compiler for the agent, and the gate judges
them); non-code bytes round-trip as byte arrays with initializers, which the agent may retype as a packed
struct with a field initializer; the operator tier is the §5.2 list, everything else an intrinsic.

**The Atari ST standard library and the assembly project, 2026-12-20** — the owner's answers: the call
catalogue and the tier-3 call sugars are filed and added to the map (#442 S7, #443 S8); the reversible
assembly project is filed as a candidate (#441) and **deferred** — not to be started until scheduled.
Widening the same day, in the owner's words: "we don't only want a TOS standard library, we also want an
Atari ST standard library for the programs which read / write / subscribe directly to the machine chips
addresses / interrupts" — #442's catalogue covers the TOS side (GEMDOS/BIOS/XBIOS/AES/VDI signatures and
register conventions) **and** the machine side (every `$FFxxxx` chip register family the machine exposes,
with the value fields of its registers — shifter, PSG YM2149, MFP 68901, FDC/DMA, IKBD and MIDI ACIAs,
STE sound/blitter — and the subscribe/acknowledge contract of the vectors and MFP sources); #443's sugars
cover both classes of semantic item (an OS call and a machine idiom, each with one fixed lowering).

---

## 3. Layer 1 — the machine API (`TheST.Machine`)

### 3.1 The pause-on-condition run

`Ruled` (Q1) The three arguments and the pause are the owner's; `derived` the shapes below are the C#
spelling of them.

```csharp
namespace TheST.Machine;

/// A condition, called at each batch boundary — once per instant, after that instant's batch has been
/// drained, before the next instant is picked. The three arguments are the ruling's three objects.
/// `view` is the machine's own interface for the debugger — one object, allocated with the machine,
/// never a copy of it (the owner's correction of 2026-12-19, §3.2).
public delegate bool BreakCondition(long instant, in ChipRuns runs, MachineView view);
```

- **The instant** is the absolute machine time of the batch just drained (`MachineTime`).
- **`ChipRuns`** is "a list of counters, one by chip, incremented for the chips which ran in this batch":
  one slot per chip in `Engine.Chips` order (`Count`, the indexer, and `int IndexOf(Chip)`); a chip's
  counter goes up by one each batch it was resumed in (any of the three wake paths: a queue entry, a
  held date, an immediate continuation), and by nothing in a batch it did not run. The counters are
  cumulative for the engine's life.
- **`MachineView`** is "the view of the machine — the internal state of all chips/wires/buses including
  the RAM — at the present time + their history records of previous values": **the machine's public
  interface for the debugger** — one long-lived object that belongs to the machine and reads its live
  state; the boundary passes the reference and allocates nothing (§3.2).

```csharp
public sealed partial class Engine
{
    /// The condition for the next Run, or null. Set by the caller; cleared by the run that fired it.
    public BreakCondition? BreakWhen { get; set; }

    /// True between a condition firing and the caller's Resume(): a paused machine does not advance —
    /// Run returns at once, drains nothing, writes no record, and MachineTime does not move.
    public bool Paused { get; private set; }

    /// The one way out of a pause (the ruling: the caller un-pauses explicitly).
    public void Resume() => Paused = false;

    /// Unchanged meaning for every existing caller; returns the instant it stopped at (MachineTime).
    public long Run(long endInstant);
}
```

`derived` The loop in `Run` grows two sentences and nothing else changes:

```csharp
while (true)
{
    if (Paused) return MachineTime;                       // a paused machine does not advance
    long t = NextInstant();
    if (t == long.MaxValue || t > endInstant) break;
    MachineTime = t;
    BeforeBatch(t);
    DrainInstant(t);                                      // counts each chip it resumes into _runs[i]
    AfterBatch(t);                                        // Debug-only instrument, untouched
    if (BreakWhen is { } c && c(t, new ChipRuns(_runs), _view))   // _view: one object, made once
    {
        Paused = true;                                    // stop here; the caller decides
        return t;
    }
}
```

`derived` The properties the ruling's design has to keep, and the witness for each:

1. **The condition is called at a clean boundary.** It runs after `DrainInstant(t)` has emptied the batch
   at `t` (every entry stamped at `t`, every chip's held date at `t`, and everything born while draining
   it) and before `NextInstant()` is asked again — so the view is a legal quiescent state, never a
   half-drained instant. The paused machine's `MachineTime` is `t`; the next instant has not begun.
2. **The condition observes and cannot write.** Its arguments are reads: `MachineView` exposes no
   setter and no path back into the machine; `ChipRuns` is a `readonly struct` over the engine's
   counter array that exposes counters, never the array. No condition can append a record, move an
   instant or write memory.
3. **The digest is untouched.** A Debug run that pauses at `t`, is resumed and runs to `endInstant`
   produces the same record stream and the same digest words as one uninterrupted `Run(endInstant)` —
   the run's only new state (`Paused`, `_runs`, `BreakWhen`) is outside the digest fold. The harness
   witness compares the two folds. This is ADR 0009 §8's sentence made a mechanism.
4. **A pause costs one call a batch, and allocates nothing.** `Engine.Debug.cs` records ~24 000 instants
   a frame on a boot; a condition is therefore called ~24 000 times a frame when one is set, and
   **zero times** when none is (`BreakWhen is { } c` is one null test per instant). The boundary hands
   over the view's reference — the one `MachineView` the machine owns — and a `ChipRuns` struct (an
   array reference and a count, no heap); nothing is constructed, copied or snapshotted there, and a
   condition that reads only `instant` or `runs` never touches a chip.

`derived` The host keeps its own pause beside this one, because the two are different things:
`MachineHost.IsPaused` stops the frame's `Tick()` (the host loop's pause — the page's `pause` verb);
`Engine.Paused` stops the machine inside a `Run` (the condition's pause). The seam's `resume` clears
both; the seam's `pause` sets only the host's (a pause is not a breakpoint). `design/host-layer.md`'s
"nothing while paused" row keeps its meaning.

### 3.2 The machine view — the machine's interface for the debugger

`Ruled` (2026-12-19, the owner's correction after reading the first draft of this section):

> "be careful, the MachineView should not be a copy of the machine, it would be way too much expensive to allocate a new object like that at each batch boundary ! this should rather be the public interface of the machine for the debugger"

`derived` So the view is **not a snapshot and not a value that is made at the boundary**: it is one
object, created with the machine, that is the machine's public read surface for the debugger. The
condition is handed its reference; the boundary allocates nothing, copies no chip, and walks no state.
A member is a read of the live machine at `MachineTime` — at the condition's call that instant is the
batch's `t`, the batch is drained, and the next instant has not begun, so "live" *is* the state at
`t`. The chips' state records are values the accessor returns on request (a `readonly record struct`,
built from the chip's own fields — no allocation), and the histories are the arrays and rings the
machine already keeps, read in place.

| member | what it reads | source today |
|---|---|---|
| `long Instant` | the machine's present instant (at the condition's call: the batch's `t`) | `Engine.MachineTime` — read, never carried |
| `ChipRuns Runs` | the per-chip counters | `Engine`'s run counters |
| `CpuState Cpu` | d0–d7, a0–a7, pc, sr, usp/ssp, IRD/prefetch, the instruction counter, the current bus cycle | `M68000` — a new `Sample(now)` record |
| `ScuState Scu` | the slot grid, latch lines, raster position, refresh row | `SystemControlUnit.Sample()` (exists as `TraceSample`) |
| `VideoState Video` | mode, plane latch, the 16 palette words, the palette latches, the pixel clock, DE | `Video.Mode/PlaneLatch/Palette(i)` + a new `Sample(now)` |
| `TimersState Timers` | the four counters, expiries, remainders, lines, pending/enabled/masked/in-service, IRQ | `TimersAndEvents.Sample()` (exists as `TraceSample`) |
| `SoundState Sound` | PSG register file, envelope state, the DMA requester, the FIFO | a new `Sample(now)` |
| `DiskState Disk` | FDC command/status/track/sector/data/side/drive/motor, DMA address/count, both drives | `DiskDrive.Snapshot(now)` (exists) + the FDC's registers |
| `ControllersState Controllers` | IKBD mode, the Rx/Tx buffers, the ACIA state, the matrix | a new `Sample(now)` |
| `BlitterState Blitter` | the register file, busy, the operation in flight | a new `Sample(now)` |
| `ushort Wire(Channel c)` | the current value of a wire | `ValueLog.ValueAt(Instant)` |
| `WireLog Log(Channel c)` | the ring's records (read-only: count, indexer, `ValueAt(t)`, `OldestInstant`) | `Engine.Log(c)` / `ValueLog` (exists) |
| `MemoryView Memory` | RAM at the instant, with history: `Byte/Word/Long(addr)`, `SetAt(addr)`, `Previous(addr)`, `PreviousSetAt(addr)` | `Ram` with the history arrays (§3.3); addresses go through the SCU's own address mapping |
| `BusState Bus` | who owns the bus (`BR`/`BG`/`BGACK` levels, the grant's current state) | the grant nets' wires (`Wire(…)`) + `BusGrant`'s state |

`read` The names missing a state record today (`Cpu`, `Video`, `Sound`, `Disk`'s FDC registers,
`Controllers`, `Blitter`) get one `readonly record struct Sample(long now)` each, in the tree's own
idiom (`TimersAndEvents.TraceSample Sample()` and `SystemControlUnit.TraceSample Sample()` are the
precedent; `DiskDrive.Snapshot(long now)` / `DriveView` the other). A state record is a *read* of the
live chip — it appends no record, enters no log and changes nothing; its size is per chip a handful of
words, returned by value. The `MachineView` members call them on demand, so a condition that asks for
the CPU pays for the CPU and nothing else, and one that asks for nothing pays nothing.

`derived` "History records of previous values" is, per part, the history each part already keeps:

- **wires and chip-internal registers** — the append-only value log, a ring of 256 records a channel
  (`ValueLog.DefaultCapacity`, ADR 0004); a channel's history is `view.Log(channel)`.
- **memory** — the new per-cell history of §3.3 (the ruling: value, the time it was set, the previous
  value, the time that was set).
- **chip state that is not a wire** — a `Sample` reads it *now*; its *history* is only what the chip
  logs on its internal channels (`Channels.Register` slot 0, plus the chip's own: `FloppyCommand`,
  `KeyboardAciaReceive`, `MidiAciaReceive`, `KeyboardCommand`, `KeyboardAciaTransmit`,
  `MidiAciaTransmit`, `BlitterCommand` — `src/TheST.Machine/Channels.cs`).

`derived` **The coverage rule** (the ruling's "we need to make sure we have history for all parts of the
machine"): every piece of state that changes over time and that a diagram or a condition could ask
about is reachable through exactly one of those three — a wire, a chip-internal channel, or a memory
cell. The audit is part of S1: each chip's `Sample` fields are listed and each changing field is marked
*wire*, *channel*, or *has no history — add a channel (slot 0x47…)*. A channel is the existing
mechanism (one driver, a 256-record ring); the design adds no fourth kind of history. The 256-value
bound is the ruling's: a longer trace is taken by the caller's own loop — run a chip 256 steps, capture,
resume (§3.4's `ChipRuns` and `ChipStep` are exactly that loop).

**As landed (2026-12-19, ticket #426) — the interfaces and the coverage audit.** The owner's
correction of this session: *"the machine, all the chips, signals and buses each implement a public
interface aimed for the debugger, exposing only what it needs; the debugger receives a reference to the
machine object, but typed as this interface. the machine interface only exposes the chips interfaces,
and so on."* So there is no separate view object and no `Sample(now)` record structs:

- **`MachineView` is a public interface implemented by `Machine` itself** (`MachineView.cs`). Its members
  return the parts' own interfaces: `ICpuView Cpu`, `IScuView Scu`, `IVideoView Video`, `ITimersView
  Timers`, `ISoundView Sound`, `IDiskView Disk` (which exposes `IFloppyView Fdc`, `IDriveView Drive0/1`),
  `IControllersView Controllers` (which exposes `IAciaView Keyboard/Midi`), `IBlitterView Blitter`,
  `IBusView Bus`, `IMemoryView Memory`, plus `Instant`, `ChipRuns Runs`, `ushort Wire(Channel)` and
  `IWireLog Log(Channel)`. `Machine.View` returns `this` typed as `MachineView`.
- **Each part implements its own interface over its live state** (`ChipView.cs` for the chips'
  interfaces, `CoreView.cs` for the chip-free view contracts — `ICpuView`, `CpuBusCycle`, `IBusView`,
  `IWireLog` — that the CPU's own sources and `tools/cpu-dissection` share, and
  `*.Debug.cs` beside each chip — the owner's ruling: debugger-only fields and methods on chip classes
  live in a partial `Chip.Debug.cs`, with `Chip.Debug.cs` for the base chip's engine slot and
  `Machine.Debug.cs` for the machine's debugger-only reads): a read is the chip's own field or property at
  that instant — no copy, no snapshot, always in sync, allocation-free. `ValueLog` implements `IWireLog`
  (its ring read-only), `SystemControlUnit` implements `IMemoryView` (its own `TranslateRam` mapping),
  `BusGrant` implements `IBusView` (the three nets and who pulls them).
- **`Engine`**: `BreakCondition? BreakWhen` (cleared by the run whose evaluation returns true), `bool
  Paused`, `void Resume()`, `long Run(long)` (returns the instant it stopped at; while `Paused` returns
  at once), and the convenience `bool RunUntil(BreakCondition, long endInstant = long.MaxValue)`.
  `BreakCondition` keeps its three arguments: `(long instant, in ChipRuns runs, MachineView view)`.
  `Breaks` keeps the catalogue: `AtTime`, `ChipStep(Machine, Chip|int)`, `ChipRuns(Machine, Chip|int,
  long)`, `Instructions(Machine, long)`, `AtPc(uint)`, `MemoryChanges(Machine, uint, int = 1)`,
  `Record(Machine, Channel, Func<Record,bool>? = null)`, `Any`, `All`.
- **Witness**: `check-machine-api` (Debug: compares `DigestWords` of a paused-and-resumed run against the
  plain run word for word; counters on a driven fixture; every factory at its instant; live-interface
  equality against the chips; no setters) and `check-mem-history` (RAM's four arrays).

| part / field (the interface's own members) | history as landed |
|---|---|
| **CPU** `D0`–`D7`, `A0`–`A7`, `USP`/`SSP`, `PC`, `SR` | **no history — channel added**: `Channels.CpuRegisters` (slot 0x47) |
| CPU `Ird`/`Ir`/`Irc`, `IrcValid` | **no history — channel added**: `Channels.CpuPrefetch` (0x48); fetched words visible on wire `bus` |
| CPU `Instructions`, `Stopped`, `Halted` | derived (emulator counter / latches, `SR` reflects STOP); home channel 0x47/0x48 — counters, no record today |
| CPU `Cycle` | wire `bus` + wire `answer` |
| **SCU** `Line`, `LineStart` | channel: SCU slot 0 `line` (`Anchor` at each line start) |
| SCU `Group` | wire `group` |
| SCU `De` / `Blank` | wire `DE` / wire `BLANK` |
| SCU `Vbl` / `Hbl` / `ResolvedLevel` | wires `VSYNC`/`HSYNC`/`IPL` |
| SCU `MemConfig`, `RomAtZero`, register file `_regs` | wire `bus` (the long write at `$FF8001` etc.); **no dedicated log — channel added**: `Channels.ScuRegisters` (0x53) |
| SCU refresh row | channel: SCU slot 1 `refresh` |
| SCU RAM cells (`IMemoryView`) | **memory**: the per-cell history of §3.3 |
| **Video** `Mode`, `PlaneLatch`, `Stopped`, `Prefetch`, `PixelOffset` | channel: Video slot 2 `shifter` (`$FF8260`/61/64/65 writes) |
| Video `Raster` | derived from the SCU timing latch (`$FF8260` write + timing) |
| Video `TicksPerPixel`, `NextPixelTick`, `ClockRunning`, `PixelCounter`, `PixelBit` | **no history — channel added**: `Channels.VideoPixel` (0x49) |
| Video `De` | wire `DE` |
| Video `Line`/`LineStart` | channel: SCU slot 0 `line` (the Shifter's line follows the SCU's) |
| Video `Palette(0..15)` | channel: Video slot 1 `palette` |
| Video held block / paint run (the emitted pixels) | **output**, not a log: the Tube's committed face (`FrameSnapshot`); finding: per-pixel output is the display itself, no channel |
| **Timers** `TimerA`/`TimerB`/`TimerC`, expiries, `AEdge` | channels: slots 2/3/1 `timer A`/`timer B`/`timer C`; TAI edge slot 4 `port` |
| Timers `ARemainder`/`CRemainder` | derived from the expiry arithmetic (the 625/48 carries); no record |
| Timers `TimerD`, `DExpiry` | **no history** (arithmetic by ADR 0013 §4) — **channel added**: `Channels.TimerD` (0x4A) |
| Timers `Lines` | channel: slot 4 `port` |
| Timers `Pending`/`Enabled`/`Masked`/`InService`/`Irq` | channels: slot 0 `register`, slot 5 `IRQ`, slot 6 `acknowledge`; wire `IRQ` |
| **Sound** `SelectedRegister`, `Psg(0..15)`, `TonePeriod`, `NoisePeriod`, `EnvelopePeriod`, `EnvelopeShape`, `SampleMode` | channel **`Channels.PsgRegisters` (0x4B)** — one anchor per accepted data-port write (#451): the register (0–15) in bits 11–8, the byte the port received in bits 7–0, full mask; a select write and the writes the chip ignores (the odd alias, a data write with no register selected) append nothing. The bus wire stays the PSG capture's source (`PsgCapture` cuts at the CPU's assertion record; the anchor is stamped at the cycle's answer instant) |
| Sound `ToneHigh`, `NoiseHigh`, `EnvelopeCount`/`Position`/`Steps` | **arithmetic by ADR 0013 §4 — a named exception like `TimerD`**: the counters are formulas over the register file and there is no per-edge record (`Sound`), so `Channels.PsgEnvelope` (0x4C) is registered and owes no anchor (#451) |
| Sound `Playing`, `SoundRequest` | wires `SREQ` (`Wires.SoundRequest`) and `SLOAD` (`Wires.SoundLoad`) |
| Sound `FifoOccupancy`, `NextSample`, `LeftLatch`/`RightLatch`, `WordsLatched`, `SamplesDrained` | **no history — channel added**: `Channels.AudioFifo` (0x4D) |
| Sound `Underruns`, `MicrowireShift`, `MicrowireWord`/`Mask` | counters; command bytes on channel `Microwire` (slot 0x55 — its own since #528; 0x44 is `Channels.BlitterCommand`), request wires `SREQ`/`SLOAD`; shift derived from it |
| **Disk** `Mode`, `SectorCount`, `LastWindow`, `BytesInSector`, `DmaError` | channel: Disk slot 0 `register` (`$FF8600` selected) + wire `bus` (writes `$FF8604`–`$FF860D`); counters derived — **no dedicated log — channel added**: `Channels.DiskDma` (0x51) |
| Disk `DmaAddress`, `DmaWrite` | wire `bus` (`$FF8609`/B/D, `$FF8606` bit 8) + channel added `Channels.DiskDma` (0x51) (burst progress) |
| Disk `SelectedDrive` | wire `bus` (PSG port A `R14` writes) |
| Disk `Fdc`: command/track/sector/data registers, `Status`, `Running`, `InterruptRequest`, `DriveSelected`, `Density`, `Outwards`, `Writing`, `RawTrackWrite`, `TransferBytes` | channel `FDC command` (0x40), wires `FDRQ`/`FDINT`; transfer progress **no history — channel added**: `Channels.FdcTransfer` (0x50); motor/drive select in `Channels.DriveMotion` (0x54) |
| Disk `Drive0`/`Drive1` (`Snapshot`: motor, track, side, gates, media) | **no history — channel added**: `Channels.DriveMotion` (0x54) |
| **Controllers** `AbsoluteMode`, `KeycodeMode`, `Mode`, pointer/stick/threshold/`YOrigin`/`MouseOn` | channel `IKBD command` (0x43) + wire `bus` (the IKBD's register writes) |
| Controllers `Column`, `Pattern`, `InputLines`, `PressedCells`, `CellClosed` | **no history** (host input: `Press`/`Release`/`Move`/`Stick` append no record) — **channel added**: `Channels.IkbdInput` (0x4F) |
| Controllers `BufferCount`, `CommandBufferMissing`, `InputFull`, `DrainLeft`, `DataLeft`, `MonitorAt`, `MonitorTicks` | **no history — channel added**: `Channels.IkbdBuffers` (0x52); outbound bytes on `IKBD command` (0x43) |
| Controllers `Keyboard`/`Midi` (`IAciaView`) | channels `ACIA IKBD receive` (0x41) / `ACIA MIDI receive` (0x42), `ACIA IKBD transmit` (0x45) / `ACIA MIDI transmit` (0x46); control writes wire `bus`; IRQ wire `IRQ` |
| **Blitter** register file (`Source*`, `EndMask*`, `Dest*`, `XCount`/`YCount`, `Hop`/`Lop`, `Control`, `SkewByte`, `Halftone`) | wire `bus` (when the decode opens) + channel `blitter control` (0x44) for the control write |
| Blitter operation in flight (`Busy`, `Hog`, `Smudge`, `Paused`, `Fxsr`, `Nfsr`, `Skew`, `Armed`, `Requesting`, `Owning`, `WordStarted`, `Edges`, `BusWord`) | wires `BR`/`BG`/`BGACK` + `BINT`; **no dedicated log — channel added**: `Channels.BlitterOperation` (0x4E) |
| **Bus grant** (`IBusView`) `Br`, `Bg`, `Bgack`, requests/acks | wires `BR`/`BG`/`BGACK` (the nets are the logs) |
| `IBusView.Conflicts` | bit 15 of the wired-OR net's record + the `Conflicts` counter |
| **Wires/logs** `Wire(Channel)`, `Log(Channel)` | wires (`Wires.*`) and internal channels: the 256-record rings (`IWireLog`) |

The fourteen new channel homes (0x47 `CPU registers`, 0x48 `CPU prefetch`, 0x49 `video pixel`, 0x4A
`timer D`, 0x4B `PSG registers`, 0x4C `PSG envelope`, 0x4D `audio FIFO`, 0x4E `blitter operation`, 0x4F
`IKBD input`, 0x50 `FDC transfer`, 0x51 `disk DMA`, 0x52 `IKBD buffers`, 0x53 `SCU registers`, 0x54
`drive state`) are registered in `Channels.cs`; registering a channel appends no record, so the boot pair
stays unmoved. Writing anchors into them is the finding's follow-up (a folded record would move both
folds and is the owner's bless, not S1's). **#451 took Sound's two homes:** `Channels.PsgRegisters`
(0x4B) carries the anchor above from `Sound.Register` — a folded record, so its pair is the owner's
bless; `Channels.PsgEnvelope` (0x4C) is settled as the arithmetic exception like `TimerD` (ADR 0013
§4): registered, no anchor owed, and no second model of the counters.

### 3.3 Memory keeps one previous value

`Ruled` (Q2) — the owner's words:

> "we should change the data structure to change memory : store 4 values for each memory cell : the value, the machine time it was set, the previous value, the previous machine tilme when it was set."

`read` Today `TheST.Stores.Ram` (`src/TheST.Machine/Stores/Stores.cs`) is one `byte[]` of
`Banks × Rows × Columns × 2` = 1 MiB, machine byte order, and its whole interface is the pins:
`Read(bank,row,column)`, `Write(bank,row,column,word)`, `ReadByte(…, lane)`, `WriteByte(…, lane, value)`,
`Refresh(row)`, and the host's `MachineBytes` span; no instant, no record, no clock (ADR 0014 §4: "the
instants are the System Control Unit's slot grid and never the store's"). The SCU writes it at one
place: `SystemControlUnit.AccessRam` → `_ram.Write` / `_ram.WriteByte`.

`derived` The change, inside the pin rule:

```csharp
public sealed class Ram
{
    // Per byte cell: the value, the instant it was set, the previous value, the instant that was set.
    // Four parallel arrays (SoA): 1 + 8 + 1 + 8 = 18 bytes a cell, 18 MiB for the 1 MiB population.
    readonly byte[] _bytes;       // the cell's value — the byte[] that exists today
    readonly long[] _setAt;       // -1 = never written
    readonly byte[] _prev;
    readonly long[] _prevSetAt;

    public void Write(int bank, int row, int column, ushort word, long at);              // two lanes, same instant
    public void WriteByte(int bank, int row, int column, Lane lane, byte value, long at); // one lane

    public long SetAt(int bank, int row, int column, Lane lane);
    public byte Previous(int bank, int row, int column, Lane lane);
    public long PreviousSetAt(int bank, int row, int column, Lane lane);
}
```

- **A cell is a byte.** A word write touches two cells, each stamped with the same instant; a byte write
  touches one and leaves the other's history alone — the two CAS strobes are the two cells.
- **The instant is an argument, not a clock.** The SCU passes its own `Clock` at the slot — the same
  instant it already uses in `AccessRam`'s callers. The store keeps no clock, no record and no wake; ADR
  0014 §4's "no instants" is amended to "no clock of its own: the instant of a write is the slot's, and
  the store keeps the cell's one previous value with its instant".
- **`SetAt == -1` is never written** (`_setAt` and `_prevSetAt` are filled with `-1` at construction):
  a cell written at instant 0 is then distinguishable from one never touched.
- **The cost is on the write path and is measured, not assumed.** Every byte written copies one long and
  one byte into the previous pair and stores one long: the hot loop gets two extra 8-byte stores and two
  small copies per lane. The G8 frame budget is the witness (S1); if the measurement says so, the
  refinement is the ruling's own shape kept intact — the arrays stay, their stores are narrowed to the
  paths that write (e.g. a word write stamps both lanes in one pair of stores).
- **Reads pay nothing**: `Read`/`ReadByte` are the same two instructions; `MachineBytes` is the same
  span.
- The view's address-level API (`view.Memory.Word(addr)`) maps a 68000 address to `(bank, row, column,
  lane)` through the SCU's own mapping (`AccessRam`'s arithmetic, shared, not copied) — the same way
  every other read of RAM goes.

### 3.4 The conditions a caller writes

`Ruled` (Q1) the catalogue is the owner's; `derived` the factories are a small static class
`TheST.Machine.Breaks`, each returning a `BreakCondition` (small sealed classes or lambdas; a lambda
takes the view by `in`, so it can read `view.Cpu`, `view.Log(…)`, `view.Memory` and capture what it
needs):

| the ruling's breakpoint | factory | fires when |
|---|---|---|
| run for a certain amount of time | `Breaks.AtTime(long t)` | `instant >= t` |
| run step by step for a specific chip | `Breaks.ChipStep(int chip)` | `runs[chip]` grew since the previous call |
| run a chip for n steps | `Breaks.ChipRuns(int chip, long n)` | `runs[chip] >= (value at construction) + n` |
| run instruction by instruction from the CPU's state | `Breaks.Instructions(long n)`, `Breaks.AtPc(uint pc)` | the CPU's instruction counter grew by n / `view.Cpu.Pc == pc` |
| run until a memory cell changes | `Breaks.MemoryChanges(uint address, int bytes)` | any of the cells has `SetAt >` (its value at construction), read from the cell's history — no polling of the value |
| a wire or an internal log changed | `Breaks.Record(Channel c, Func<Record, bool> match)` | a record on `c` since the previous call matches |
| any of the above | `Breaks.Any(…)`, `Breaks.All(…)` | the obvious |

`derived` The stateful ones capture their baseline **at construction** (from the engine: the view at the
pause, the counters, the memory's `SetAt`), so the factory takes the engine (or is built by
`engine.BreakAt…` helpers); the step-by-step form is the one that remembers its last-seen counter in the
condition object. "Run the CPU one instruction" is `Breaks.Instructions(1)`; the host's existing
`StepInstruction()` becomes a caller of it and keeps its contract.

`derived` The educational loop the ruling names — a 256-step capture and a resume — is a few lines on
this API and needs no fourth mechanism: set `Breaks.ChipRuns(chip, 256)`, `Run(long.MaxValue)`, read the
view, `Resume()`, repeat.

### 3.5 What Layer 1 does not know

`derived` Unchanged from #411 §9.4: no TOS, no trap table, no file format, no FAT, no disassembly text,
no symbol, no screen geometry, no notion of "a game". It exposes the machine's own names (`Wires.*`,
`Channels.*`, the chips' register names) and raw numbers; every interpretation lives in Layer 2.

---

## 4. Layer 2 — the debugger and analysis API (`TheST.Emulator`)

`derived` Two namespaces, one obligation: **the Emulator reaches the machine only through Layer 1's
surface** (the view, the logs, the control) — it is the one product project that references
`TheST.Machine` (ADR 0016), and the Host never sees a Machine type.

### 4.1 The views (`TheST.Emulator.Debugger`)

| view | answers | reads |
|---|---|---|
| `CpuView` | registers, the next instruction in text, the stack from the active SP, step-instruction | `view.Cpu` + the disassembler (§5.2) |
| `MemoryView` | dump, word/long/ASCII, search, a cell's history (value, setAt, previous, previousSetAt), the base page, the TPA, the screen at the video base | `view.Memory`, `view.Video`, `view.Scu` |
| `DiskView` | the FDC and the drives in the drive's terms; **the sector-read ledger** — one row per sector read (instant, track, side, sector, DMA address, PC); the protection facts beside the bytes | `view.Disk`, FDC records, the DMA's registers |
| `InputView` | each byte received on the keyboard ACIA with its instant and the PC that read it; the vectors installed (`$118`, `$70`, `$454/6`) and when | ACIA receive records + CPU `PC` records, the vector writes as memory history |
| `VideoView` | the committed frame, the palette latches, the planar decode | `view.Video`, `FrameSnapshot` (exists) |

`derived` The **loading-phase map** is `DiskView`'s derived artefact, not new machine machinery: the
ledger's rows grouped by the PC that issued the read and the DMA address it landed at, printed as the
phase table of the study's §4.3. The ledger is built from what the machine already records — the FDC's
command channel (`Channels.FloppyCommand`) and the DMA registers in the FDC records — and it is the
study's slice 4 witness.

**As landed (2026-12-19, ticket #427).** `TheST.Emulator.Debugger.MachineDebugger` owns the five
views over `MachineView` and the observation loop: `RunTo(long endInstant)` installs its own
`BreakCondition`, drains the ledgers at each boundary and resumes; `StopWhen` lets the caller stop
with the machine paused, read the live views, resume and run on. The views read only the machine
view (`Cpu`, `Memory`, `Disk`, `Input`, `Video`) and never a Machine type. One ledger row is
`SectorReadRow(Instant, Track, Side, Sector, DmaAddress, Pc, Drive, Command, Multiple)`; the phase
map groups consecutive rows by issuing PC and contiguous DMA range into `PhaseRow(Phase, Pc, Drive,
DmaStart, DmaEnd, Tracks, Sides, Sectors, FirstInstant, LastInstant, Reads)`. Witness
`check-debugger`: a literal 720 KB fixture disk booted to the desktop, the boot sector's two Read
Sector commands matched by sector and DMA address, the destination bytes through
`MemoryView.Dump`, the desktop's base page read back at the `_run` breakpoint (Dump == RAM, `p_xdta =
base + $80`, `p_tbase` = `_ui_start`), TOS's own ACIA bytes and vector installs, and the five
views answering the live machine (36 assertions).

### 4.2 The pipeline (`TheST.Emulator.Analysis`)

| module | delivers | slice |
|---|---|---|
| `Volume` | FAT12 walk (end-of-chain `$FF8`–`$FFF`), subdirectories through `.`/`..`, file extraction; the boot sector and the BPB report (little-endian fields on a big-endian machine); the PRG parse — `$601A` header, relocation stream with the `1`-byte rule, DRI symbols; the EmuTOS `.sym`/`.src` files consumed as symbols; the writer beside it: `VolumeWriter.ReplaceFile` (a same-size replace in place on the file's own chain, the rest of the volume byte-for-byte) and `Media.StWriter` (`StReader`'s inverse — the logical sector dump verbatim, its length naming a geometry row) (#478) | S3, S5 |
| `Disassembly` | the text listing over `M68000.Decode` (literals, extension words, addresses — never a placeholder); the annotation model — traps with their selectors, hardware registers, low-memory vectors, TOS symbol hits; recursive traversal from the entry, relocated pointers, jump tables, function recovery, the CFG | S3 |
| `ReverseC` | the reversible C: the decompiler (bytes → C), the compiler (C → bytes), the round-trip report | S4, §6 |
| `Assets` | planar screen, palette (ST `$0RGB` and STE 12-bit), masked sprites, the own PNG writer (`System.IO.Compression`, no package), the YM2149 register-write capture per frame, the SNDH wrap, the RSC reader | S5 |
| `Inputs` | the input map: the ACIA ledger, the vector watch, deterministic scancode injection one key at a time, each state change attributed to the reading PC | S5 |
| `Session` | the session store: names, comments, labels, the phase map, findings, the evidence note per name | S3–S6, §5.3 |

### 4.3 The session store

`Ruled` (Q5 = a) — in the store directory beside the spool, keyed by the image id.

`derived` `analyses/<id>.json`, one file per image content, `id` the spool's own content id
(`sha256[0..16]`, the same handle the spool gives the image — a hash is idempotent and cannot traverse);
schema tag `"the-st/analysis/1"`; the file carries the image's hash and format, the names (address →
name, kind, evidence), the comments and labels, the phase map rows, the findings, and the notes. No
page names a host path: the page reaches an analysis through the seam, the CLI through `--store <dir>`
(defaulting to the same directory the Host serves). The rename file of the study's §5.6 *is* the names
section of this file; a name without an evidence note is flagged by the session lint, never silently
accepted.

`derived` The store is the tool's own record. The **decompiled project's** names live in its C
declarations (§6, §7.3) — a name that survived verification is written there; the store keeps why.

---

## 5. The reversible C

`Ruled` (Q4) — the owner's words: fully typed C, named structs, variables and functions; the C
compiles back to the original machine code; no optimisation in either direction; one-to-one code
structure fidelity; naming things for what they are.

### 5.1 The contract

`derived` The contract is one equation, checked per function and per segment:

> **compile(decompile(bytes)) == bytes** — TEXT, DATA, the relocation stream and the header fields equal
> the original; and the same after any edit to names, types, structs or comments, because those are
> not code.

`derived` Three consequences:

- **There is no assembler dependency.** The compiler is ours, in `TheST.Emulator`: a *notation
  compiler* — one C statement lowers to exactly one 68000 instruction (or to the one fixed pattern a
  sugar names), never to several, never to a "better" sequence. That is what makes the equation provable
  rather than aspirational: no real C compiler could compile typed C back to the original bytes without
  optimising the text away.
- **The decompiler emits only what the compiler lowers back to the same bytes.** Where a C operator
  would be ambiguous (which size, which encoding variant), the decompiler emits the mnemonic intrinsic
  that names the encoding (§5.3); the round trip catches any wrong choice at its address.
- **Names and types are free, the code is the encoding.** Renaming a function, naming a struct's fields,
  typing a variable, adding comments — the compiler re-derives the bytes from the declarations'
  addresses and layouts; the gate re-compiles and compares.

### 5.2 The language

`derived` C's syntax, parsed by our own small parser (no package), read by our own compiler only, with
one placement extension. The declaration files and the statement files are one notation:

**Types.** `u8`, `u16`, `u32`, `s8`, `s16`, `s32` (no floating point — the 68000 has none);
`T*` pointers (an address is `u32`; `p + n` is bytes, `p++` on a `u16*` adds 2, as C does); `bool`;
`struct Name { … }` **packed** — alignment 1, offsets in declaration order, the compiler checks that the
layout the agent wrote matches the sizes the statements use; `const`/`#define` constants.

**The machine's own objects** (in a generated `machine.h`, declared, never stored):

```c
u32 d0l, d1l, … d7l;   u16 d0w, … d7w;   u8 d0b, … d7b;    /* the register aliases, one per size */
u32 a0, a1, … a6, sp;                                     /* sp = the active a7 */
u8  n, z, v, c, x;                                        /* the condition codes, 0 or 1 */
```

**Placement** (the one extension): a top-level declaration may carry `@ expression` —
`extern struct Player player @ 0x00123456;`, `void ReadByte @ 0x00012345;` — which the compiler binds
to that address. Offsets, sizes and addresses are the truth the round trip checks.

**The three tiers of statement lowering.** Every tier compiles to one instruction or one fixed pattern:

1. **Operators** — the data instructions C can name unambiguously because the operand types pin the
   size: `d0l = d1l;` → `move.l d1,d0`; `d0w = 5;` → `moveq` (the compiler's one rule for a constant
   that fits s8) or `move.w #5,d0` when it does not; `d0w += d1w;` → `add.w d1,d0`; `a0 += d1l;` →
   `adda.l`; `*(u16*)(a0 + 4) = d0w;` → `move.w d0,4(a0)`; `*(u16*)(a0++)` → `(a0)+`; `*(u16*)(--a0)`
   → `-(a0)`; `*(u16*)(a0 + d1l)` → `d8(a0,d1.l)`; `d0w &= 0x0F;` → `andi.w`; `d0l <<= 3;` → `lsl.l`; …
   The lowering table is written in S4 from the decoder's own families, one row per family, and is
   **total by construction with the next tier**. The per-family summary is `LoweringTable`; the
   equivalence table — one row per family × size × addressing mode, with the C spelling, the lowered
   instruction, a bytes witness and the intrinsic fallback — lives in `design/reverse-c-notation.md`,
   is generated from the tree by `scripts/derive-reverse-c-notation.sh` and is graded by
   `check-lowering-table` (#550). That file is the authority for what a statement means as bytes.
2. **Mnemonic intrinsics** — one declared call per instruction that has no unambiguous operator form,
   typed in its operands and parameterised by size — `cmp_w(a, b)`, `tst_w(a)`, `addi_w(4, d0w)`,
   `bne_s(L_1234)`, `bne_w(L_1234)`, `bra_s(L)`, `bsr_w(L)`, `jmp(addr)`, `lea(0x1234, a0)`,
   `movem_l_to(mask, ea)`, `seq(d0b)`, `tas(ea)`, `trap(1)`, … . The family list is the
   decoder's: because the decoder is graded over all 65 536 first words (`tests/680x0/decode-golden.txt`),
   the intrinsic table derived from it is total — every instruction of the machine has a spelling.
3. **Sugars** — structured shapes over the instruction tiers, each with one fixed lowering.
   - **The branch sugars**: `if (cc) goto L;` = `bcc_w(L)`; `if (cc) { A } else { B }` = inverted
     branch + `bra` + labels; `while (cc) { A }` = the test at the top, `bra` back at the bottom;
     `do`, `for`.
   - **The catalogue sugars (#443, S8; #461)**, keyed by the #442 rows in `SugarRegistry` (856
     entries). A pushed-selector trap row (GEMDOS/BIOS/XBIOS; 106 rows) lowers to the argument pushes
     right-to-left, `move.w #selector,-(sp)`, `trap #n`, and one of five stack adjusts: base
     (`addq.l` for N 1..8, `lea N(sp),sp` above), `_addaw` (`addq.l` / `adda.w`), `_addal`
     (`addq.l` / `adda.l`), `_addqw` (`addq.w` / `lea`), `_noadj` (no adjust: the frame's epilogue
     restores sp). Each argument expression pins its push instruction: `move.{w,l} expr,-(sp)`,
     `pea(address)` (PEA), `clr()` (CLR.{w,l}); the argument widths come from the row's structured
     `StackArguments`. **Packed-Pea BIOS/XBIOS forms (#461)**: 42 forms (32 `_selpack`, 10 `_pack`),
     each in the same five stack adjusts — `_selpack`: `pea $((selector << 16) | arg0)` (selector
     high word, first word argument low; any remaining arguments pushed right-to-left before it; no
     separate selector push); `_pack`: `pea $(((arg0 & 0xFFFF) << 16) | (arg1 & 0xFFFF))` then
     `move.w #selector,-(sp)` (two word arguments in one long, remaining arguments before it). The
     packed arguments are word constants; the matcher decodes the PEA's high/low words and still
     requires the statement's lowering to reproduce the exact bytes. The 72 AES/VDI rows are named
     refusals (arguments in the AESPB/VDIPB block, varying per call). The eleven machine idioms are keyed by their hardware/vector rows —
     `psg_select`, `psg_write`, `palette_set`, `palette_add`, `shifter_mode`, `shifter_mode_clr`,
     `mfp_enable`, `mfp_enable_bset`, `mfp_ack`, `mfp_ack_bclr`, `vector_install` — each in four
     address encodings: base `abs.w`, `_l` 24-bit `abs.l` ($00FFxxxx), `_l28` 28-bit `abs.l`
     ($0FFFxxxx), `_l32` 32-bit `abs.l` ($FFFFxxxx). Each name has one fixed lowering; a refused
     row, a missing or mistyped argument or a malformed `pea()`/`clr()` wrapper is a named compile
     error at its statement line.
   - **No sugar is an optimisation**: it is a rename of the same bytes. The agent may write one the
     same way, the decompiler emits one only when its lowered bytes are exactly the original's,
     and the gate is the judge either way.

`derived` **No optimisation, either direction**: the decompiler folds nothing (no constant folding, no
dead-code removal, no loop normalisation, no expression merging — one statement per instruction); the
compiler improves nothing (it emits the instruction the statement names, the size its types pin, the
variant its intrinsic names). The structure the agent reads is the structure the machine has.

### 5.3 The decompiler and the compiler

- **Decompiler (bytes → C).** Linear per function from the recovered entry: decode with
  `M68000.Decode`, emit the canonical form per encoding (tier 1 when its lowering is the same bytes,
  tier 2 otherwise), labels at branch targets, functions at recovered entries, the relocations applied
  per the PRG's table (so a relocated operand is the address the code runs with). Names come from the
  session store when one exists; otherwise address names (`sub_12345`, `L_1234`, `d_1234`). Types come
  from the operand sizes; struct layouts are proposals (`Assets`/`Structs` proposal tool reads the
  access patterns' offsets and sizes), the agent adopts and names them. Each statement's comment
  carries the instruction's #442 annotations (trap contract, hardware value decode, subscription
  sentence) so a site no sugar matches still reads its semantics. Sugars are emitted by default
  (owner's ruling, 2026-12-20 — `emitSugars: false`, or the CLI's `--no-sugars` on `decompile` and
  `init`, disables them); the decompiler emits a catalogue sugar only when lowering the candidate
  through the same compiler reproduces the consumed instructions word for word.
  **The code/data gate (#460):** a relocated pointer names code only when a bounded trial decode
  from it ends at a terminator and no other relocated pointer lies strictly inside one of that
  decode's instructions; every other pointer is a data target. The decompiler keeps the closure
  reachable from the entry and the code pointers over the CFG's decodes (fall-through, branch, call
  and jump-table edges), never entering a data target, never starting an instruction inside a
  relocation slot, never overlapping an instruction already placed — so every byte of TEXT and DATA
  is a statement's or a data declaration's, once. **The gate is the CFG's too (#456):**
  `ControlFlow.RelocatedPointerTargets` / `GatePointerSeeds` is the one authority;
  `ControlFlow.Build(PrgFile…)` and the CLI `cfg` seed `BuildCore` with the accepted code pointers
  only, so the CFG's function list equals the decompiler's placed functions and a data pointer's
  bytes stay unknown (listed with their reason) rather than fake functions. The trial decode sees
  the executable image alone (TEXT + DATA at its loaded address, never the header, symbols or
  relocation stream). A trap #13/#14's selector is a pushed word (TOS and
  EmuTOS both pop it from the stack, EmuTOS `bios/vectors.S` `biosxbios`: `move.w (sp)+,d0`); the
  reader never reads the word after the trap as an inline selector.
- **Compiler (C → bytes).** Two passes: layout (every `@` placed declaration at its address, functions
  at their addresses, labels at their offsets) and lowering (each statement to its instruction bytes;
  a longword at a slot the manifest's relocation set names — the original PRG's offsets from TEXT's
  start — stored as target − textBase and reported as a fixup, ordered by position; a longword at any
  other slot stored as written, even when its value names an address inside the loaded image). The
  value range is not the rule: a real PRG relocates a pointer past the loaded image and a PRG with an
  empty relocation stream stores an in-image absolute constant (#460). The output is a PRG image:
  TEXT + DATA, the relocation stream (the 4-byte empty stream when the fixup list is empty, absflag
  PRGs included), the header fields from the manifest (the original's base, tsize/dsize/bsize/ssize,
  PRGFLAGS, ABSFLAG).
- **The ROM manifest variant (#447, S9).** A ROM image is not a PRG: `Manifest.Kind = "rom"` carries
  the whole image as TEXT (len 262 144), no 28-byte header, no DATA, no symbols and no relocation
  stream (`ImageStart = LoadBase` for a ROM, `LoadBase + 28` for a PRG). The image's own first 28
  bytes are its start-up code and vector words, decompiled like every other byte; the gate compares
  one `image` segment (the whole 262 144 bytes) against the manifest's `original.image` and reports
  the rebuilt ROM's sha256. The decompiler's ROM path (`DecompileRom`) seeds the CFG from the symbol
  table's `T` entries inside the image (RAM sysvars below the base never seed or name anything), and
  the CFG also discovers the vector handlers a decoded `move.l #handler,vector` installs (EmuTOS's
  start-up stub installs `0xE00074` and `0xE00088`, neither of which has a symbol). A symbol at a
  recovered function entry names the function, a `D` symbol names the data piece at its address, and
  a ROM places one function per recovered entry (a contiguous run of code is split at each entry).
  Every CFG unknown byte is listed with its address and reason by the `cfg` verb (`unknownRanges`).
- **The report.** The gate compares function by function and stops at the first difference with the
  address, the statement's source line, the expected and the actual words — the agent reads it as a
  compiler error. A declaration whose layout or type contradicts an operand's size is a compile error at
  the declaration.

### 5.4 What the reversible C buys the process

`derived` The naming pass becomes safe by construction: an agent can name a thousand things and the
gate proves the machine code did not change; a misunderstood shape is caught at its address the moment
the statement or the type is wrong. The "round-trip equality" bar of #411's §5.5 (a real assembler, a
per-title step) is superseded by a bar that runs on every edit, on our own machine — the compiler is
ours because the bar is ours. And the decompiled project's `verify` is one command (§7.3).

---

## 6. Assets and inputs (summarised; the build is S5)

`derived` The decoders the study's §6–§7 names, each paired with a round-trip check and each reading
from the view rather than from a search over the file:

- **Screen and palette**: planar decode (`view.Memory` at the video base), the palette from the palette
  latches (`view.Video.Palette(i)`), ST `$0RGB` and STE 12-bit words side by side; the committed frame
  (`FrameSnapshot`, exists) is the reference a decode is compared against.
- **Sprites and tiles**: the mask field ahead of the planes, a set bit means transparent; a sprite set
  is a typed data structure the agent names. Two sprite layouts: `masked` (five 16-bit fields a
  16-pixel group, the mask first) and `longword-row` (#486: 32-pixel groups of four big-endian
  32-bit planes, bit 31 the leftmost pixel, no mask — a pixel whose four plane bits are all clear is
  transparent). Three planar layouts as data: `word-interleaved`
  (width % 16), `contiguous-planes`, and `plane-byte-rows` (#485: each row carries plane 0's bytes,
  then plane 1's, …, `width / 8` bytes a plane, bit 7 the leftmost pixel — an 8 × 8 four-plane tile
  is 32 bytes, eight rows of four plane bytes). A tile set composes into a sheet PNG (up to 16 tiles
  a row) whose `tEXt` metadata carries the partition rule (`sheet=tiles,8,8,256,plane-byte-rows`), so
  `binary → sheet PNG → binary` rebuilds every tile byte; a longword-row sprite set does the same
  (`sheet=sprites,32,21,256,longword-row`); the tilemap renderer (`#518`: `assets map` composes a
  tileset and a big-endian cell grid — `--cols`, `--rows`, `--cell`, `--index-mask`, `--scale` — into
  a `PlanarImage`, writes it through `Png`/`PictureAsset` so the round trip holds, and `--rows-out`
  prints one text line per cell row).
- **PNG writer**: ours, over `System.IO.Compression` (the shared framework's DEFLATE — no package), the
  metadata block holding the first word, the palette and (for a tile/sprite sheet) its sheet rule so
  `binary → PNG → binary` returns the identical bytes.
- **Sound**: the YM2149 register-write capture per frame (`Assets/PsgCapture.cs`, cut at the video
  frame `Ticks.Frame`, read from the shared bus wire — `Channels.PsgRegisters`, 0x4B, now carries the
  Sound chip's own anchor, one record per accepted data-port write, #451, and the capture's writes
  equal it in register and value, stamped at the cycle's assertion vs answer instant), the SNDH wrap
  of an unmodified driver, the machine's own sound block recorded to a 16-bit PCM WAV with a per-frame
  log (`#516`: `Analysis/Sound/SoundRecord.cs` + `Wav.cs`, the `sound-record` verb — the block is
  stereo interleaved and is written as two channels, pushed once per `Sound.BlockCompletions` and
  resampled through the Emulator's `BlockResampler`), the tracker decode and the relocatable player
  (`#487`, below), and the STE DMA sound capture (`Assets/SteDmaCapture.cs`, #450): a recorder over
  the live machine and a typed capture whose **three decisions** are fixed here and in the class doc
  — (1) *whose record is the reference*: the Sound chip's committed `FrameBlock` for the samples
  (through `FrameSnapshotProjection.Of`, never a second oscillator), the shared bus wire for the
  programmed-state writes `$FF8900–$FF8915` and `$FF8920–$FF8925` (since `Channels.AudioFifo`, 0x4D,
  has no writer), the chip's own wires for `SREQ`/`SLOAD` and its `MicrowireLog` for the commands;
  (2) *the block cut*: the completed block's own stamps (`BlockFirstTick`/`BlockCompletions`/
  `BlockCount`), not the video-frame cut the PSG capture uses — the block follows the raster, so the
  reset 60 Hz field turns it over at 534 416 ticks where `Ticks.Frame` is 641 024; (3) *the mixer's
  volume writes belong in the same capture*, as Microwire command records indexed by block: that
  command stream is the only record the machine keeps of the LMC1992's volume, selector, faders and
  shelves.
- **Tracker decode and player (#487)**: `SoundTrackerDriver.Read` reads the engine's 8 070-byte
  region (`TrackerLayout`): the 29 × 8 channel table, the 9 × 6 song table (bookings 0..7 and
  27 → songs 0..8), the 84 periods, the 51 note-offset words (selectors 51..54 read the words that
  follow the table — envelope row 0's `03DE..03F6` — exactly as the reader does without a bound; a
  selector whose word is past the 1 032-byte blob is refused by name), the 9 × 10 instruments,
  20 × 13 effects and 6 × 8 envelopes. `DecodeSong` walks each channel's pattern stream (selector,
  tick count `0x80..0xBF`, scratch write `0xC0..0xFD`, `0xFE` transpose, `0xFF` end) and the
  phrases it selects (note / `0x7E` raw period / `0x7F` rest each with its duration byte,
  `0x80..0x88` scratch-slot instrument, `0x89..0xBF` flag nibble, effect commands, `0xFF` phrase
  end); `TrackerEngine` is the music path's port (`Play` the SNDH init for a booking and the replay
  flag, `Tick` the per-tick play entry) rendering each tick's register writes in bus order.
  `SoundTrackerPlayer.Wrap` emits the relocatable SNDH: the driver's absolute-long
  self-references (44 sites in the four linear-decodable code spans, the timer-vector install's
  `$134 ← $00036C0E` immediate among them) are found with the tree's own instruction reader,
  listed in a rebase table, and added to the load delta by a 43-word init shim that takes the SNDH
  subtune in `d0` (0..8 → the channel-table booking), calls `sound_timer_install` and
  `sound_play(booking, 1)`; play stays `sound_tick`, exit `psg_reset`. `assets sndh <driver>
  --player` wraps; `assets sndh decode <driver> [--song n] [--frames n]` answers the tables, the
  decoded streams and a rendered register-write stream per song and tick.
- **Inputs**: the ACIA receive ledger with the reading PC; deterministic injection of a make/break pair
  through the host's existing input path; each state change attributed to the handler that read it —
  the per-screen input map.

---

## 7. The agent's kit: tools, skills, the decompiled project, the process

### 7.1 The console tool (`tools/analysis-cli`)

`derived` A new console project under `tools/`, in the style of `validation-harness`: references
`TheST.Emulator`, no UI, no package, `net11.0`, `InternalsVisibleTo` not needed (it uses the public
Layer 2 surface — what it cannot reach publicly is the sign the surface is missing a member). Verbs,
stable for an agent to script (S3–S6):

| verb | answers |
|---|---|
| `survey <image>` | container, geometry, BPB, volume label, root directory, FAT map, per-track entropy, boot-sector verdict (`$1234` or not) |
| `files`, `extract` | the file tree; extraction of one file or all to a directory |
| `prg <file>` | header fields, segment sizes, the relocation table, DRI symbols, the PRG verdict (packed or not) |
| `depack <file> [--out <prg>]` | the Medway Boys / Zippy packer decoder (#479): the packed GEMDOS PRG's bytes to the GEMDOS PRG it holds — `outlen`, the output `sha256`, `words` (32-bit stream words consumed), the decoded `header` (`magic`, `tlen`, `dlen`, `blen`, `slen`, `flags`, `absflag`); `--out` is the decoded PRG (the verb's own flag, like `extract`, so stdout keeps the one envelope); malformed streams are the named `ok:false` refusal, exit 1 |
| `disasm <prg\|bin>` | the annotated listing (text, or JSON rows for the agent) |
| `cfg <prg\|bin>` | functions, blocks, edges, the recovered entry points |
| `decompile <prg\|rom> [--base <addr>] [--symbols <sym>] [--src <src>] [--no-sugars]` | the C project (statements + declarations + manifest); a PRG carries its own header, a ROM (an image that is not `$601A`) needs `--base` and takes its names from `--symbols` (`--src` loads the source map beside it); sugars on by default, `--no-sugars` keeps them raw |
| `compile --verify <project>` | the bytes rebuilt, the round-trip verdict, the first mismatch (four segments for a PRG, one `image` segment for a ROM) |
| `run <image>` | boot (or run to an instant) with a condition; the phase map from the sector ledger; dumps at breakpoints |
| `assets`, `keys` | decoded assets; the input map. `assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>] [--tile-width N --tile-height N] --map <offset> --cols <n> --rows <n> [--cell 2] [--index-mask M] [--scale 1] [--palette <16 words>] [--png <path>] [--png-roundtrip] [--rows-out <path>]` is the tilemap renderer (#518): tiles read through `Tiles.Decode` in the layout's own rule (tile shape derived from `--tile-bytes` and the layout: 8 px wide for `plane-byte-rows`, 16 for `word-interleaved`/`contiguous-planes`), cells big-endian in `--cell` bytes with the tile index their low `--index-mask` bits, composed cols × rows at `--scale` into a `PlanarImage` written through `Png`/`PictureAsset` (`--png-roundtrip` re-reads the PNG's metadata and pixels) and `--rows-out` one text line a cell row (the masked tile indices in hex, `2 × --cell` digits) — the brief's `--rows <n>` and `--rows <path>` collide, so the text path is `--rows-out` |
| `keys <rom> [--floppy <image>] [--frames N] [--type <text> --type-frame F --layouts <file> --layout <id>\|--image <name>] [--scancode MAKE:DOWN:UP]… [--stick PORT:LEVELS:DOWN:UP]… [--expect ADDR:MASK:VALUE]… [--stop-when ADDR:MASK:VALUE]… [--stop-when-pc LO:HI]… [--peek FRAME:ADDR:LEN]… [--peek-diff <file>]` | the input map with the raw IKBD instrument (#490, the S4 witness row): `--type` resolves characters through the image's own keyboard table; `--floppy` mounts the image in drive 0 before `Start` (the mount `ReplayProbe` makes: `DiskImageLoader.Open` → `Disk.Drive(0).Insert`); each `--scancode` (make byte ≤ `$7F`) closes and opens one matrix cell (`Controllers.Press`/`Release`) and each `--stick` (port 0–1, levels bits 0–3 up/down/left/right and bit 7 trigger) offers a port's record then releases it to all-false (`Controllers.Stick`), repeatable in argument order on the machine's `Ticks.Frame` clock (byte fields hex, frames decimal inside `[0, frames)`, down < up); the payload is the `keys` envelope unchanged and `injected[]` adds `{kind:"scancode",make,downFrame,upFrame}` / `{kind:"stick",port,levels,downFrame,upFrame}` rows after the `--type` rows; the run's conditions (#519): `--expect ADDR:MASK:VALUE` (repeatable — a word test the run must reach), `--stop-when ADDR:MASK:VALUE` (repeatable — ends the run without failing), `--stop-when-pc LO:HI` (repeatable), `--peek FRAME:ADDR:LEN` (repeatable, the `probe --peek` form, frames `[1, frames]`) and `--peek-diff <file>` (a text file beside the JSON). A word test is 16 bits, `(word & MASK) == (VALUE & MASK)`, read at an even ADDR through the RAM window `$000000–$0FFFFF`; `LO <= HI`; every refusal names its field (the grammar, the RAM window, the width, an odd address, a `LEN` of 0, a frame outside `[1, frames]`, `--peek-diff` with no `--peek`). Frames run `1..--frames` (frame `f` = instant `f x Ticks.Frame`), the schedule's frame-0 events posted before the first boundary: at each boundary the events due there are posted first, then the peeks read and the conditions evaluated; the run stops at the first boundary any condition holds (the first in option order named). The envelope adds `peeks[]` (`{frame, address, bytes}`, option order then frame order) and `stop {reached, frame, kind, condition}` always present (`kind` `expect`|`stop-when`|`stop-when-pc`; `null`s when the run reached `--frames`; spelled as the payload's own `Hex()` — `expect 0003C33E:FFFF:000A`, `stop-when-pc 0003F968:0003F990`); `reached` stays the reached instant (`Engine.Run` leaves it at its last event inside the frame); `ok:false` and exit 1 iff an `--expect` was given and no `--expect` held (a `--stop-when`/`--stop-when-pc` that holds is success; an expect cut short is a failure). `--peek-diff` writes `<frame> <addr:x6> -- -> <value>` for each watched word's first reading, then `<frame> <addr:x6> <old> -> <new>` per change, in frame order, ending with a newline |
| `session` | the session store for an image: show, lint (evidence), merge |
| `init <dir>` | the decompiled project's shape (§7.3): `--prg <file> [--base <addr>]` or `--rom <file> --base <addr> [--symbols <sym>] [--src <src>]` |
| `library [calls\|registers\|vectors] [--family <F>]` | the Atari ST standard library catalogue (#442): the TOS trap rows with signature, argument locations, result, clobbers and provenance plus the four family conventions; the chip register rows with direction, value fields, source link, reset and provenance, beside the 16 PSG registers and 16 MFP sources; the vector and sysvar rows with source, enable, ack, handler and the handler convention |
| `probe --rom <file> [--floppy <file>] [--insert-at FRAME[:PATH]] --frames N --dir DIR [--frames-csv] [--ram-at F,…] [--ram-hit H,…] [--peek F:ADDR:LEN]… [--call-lo HEX --call-hi HEX --call-max N --call-from F --ring N] [--trace F0:F1] [--no-digest] [--picture-at F,…] [--fdc-log] [--read-watch LO:HI --write-watch LO:HI --watch-from F --watch-to F]` | the deterministic replay probe (#472, `design/machine-debugging.md` §4): `ReplayProbe` drives a `TheST.Machine.Machine` frame by frame (`Engine.Run(frame * Ticks.Frame)`), writes `trace.txt`, `calls.txt`, `frames.csv`, `ram-F.bin` / `ram-hit-H.bin`, `picture-F.ppm`, `peek.txt`, `fdc.txt` and (Debug only) `cycles.txt` under `--dir`; the cycle watch is a Release refusal named in the payload; `--out` stays the CLI payload file |
| `sound-record --rom <file> [--floppy <file>] [--frames N] [--from-frame F] [--rate Hz] --wav <file> [--log <file>] [--peek FRAME:ADDR:LEN]…` | the machine's sound out (#516): boots as `probe` boots, steps frames with `MachineDebugger.RunTo(frame × Ticks.Frame)`, pushes each new committed block (`Sound.BlockCompletions`; `Sound.BlockCount` entries — 5 008 colour / 3 507 SM124) through `BlockResampler` at `--rate` (default 44 100) and writes a PCM 16-bit **stereo** WAV (the block's own two interleaved channels; nothing summed or decimated) to `--wav`; `--from-frame` opens the recording at that frame (earlier frames still run); `--log` writes one JSON object a recorded frame (`{frame, blocks, samples, peeks}`, `blocks` = `Sound.BlockCount`, `peeks` = `{address, bytes}` hex); `--out` stays the CLI payload file and the stdout envelope is `{ok, verb, outBytes}` |
| `trace-diff --st-trace <file> --hatari-log <file> [--ram-a <file> --ram-b <file>] [--frames-csv <file>] [--field-anchor HEX] [--loop-pc HEX]… [--spin-pc HEX]…` | the pure-analysis half of the compare loop (#472, `design/machine-debugging.md` §4): `commonPrefix`, `firstDivergence`, per-PC / loop / spin counts, per-field segmentation on the anchor, the RAM diff by address class (`graphics` / `dma-sound` / `stack` / `other`) and the frames-CSV lag-4 repeats; no machine boot, basenames only |
| `rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]` | the rebuild (#478, S5): compiles the project, replaces every volume entry whose 8.3 name equals the project's source name (`project.json` `prg.name`/`rom.name`, case-insensitive, any directory — `RICK.PRG` → `RICK.PRG` + `AUTO/RICK.PRG`) or the one at `--path` via `VolumeWriter.ReplaceFile`, reads every touched and untouched file back through a fresh volume, encodes the container with `StWriter` (`.st` only) and reports `image.originalSha256`/`rebuiltSha256`/`equal` beside `replaced[]` and `preserved[]`; `ok:true` when it ran, `equal` when the bytes and the image match the originals, exit 1 on `equal:false`; `--write` is the image destination (`--out` stays the payload), no host paths |
| `check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]…` | the guide's citations checked from the tree (#517): every `*.md` of the directory (sorted by name) read for three classes kept apart — an **address token** (`0x` and 5 or more hex digits; a shorter token is a 16-bit constant) that must be present in the C texts, or inside a declared array's range, or a measured PC of a ledger, or a project base; a **`name` 0xADDR pair** that must name a function, a declaration or a store name and agree with its address (a name placed at two addresses is unresolved); and a **symbol mention** (a backticked lowercase identifier containing `_`) that must exist in a vocabulary or in the C texts, counted apart from a pair of the same name. Vocabularies: each `--project`'s functions, declarations, array ranges, C literals and identifiers and `LoadBase`/`ImageStart`; the `--store`'s name table; each `--ledger`'s measured PCs (`readingPc`, `pc`, the vector and handler PCs). An array covering more than nine tenths of its project's image is the whole-image blob and its range is skipped. Prints the four counts (`addressTokens`, `pairs`, `mentions`, `unresolved`), `clean`, the `gaps[]` rows (`file`, `kind`, `token`, `reason`) and the vocabularies' own counts; exit 1 when unresolved > 0 |
| `excerpt <project> <function>` | one function's block copied verbatim out of the project's statements text — from the `name(...) @ 0xADDR {` line to its closing brace at column 0 — fenced as a markdown guide embeds it (`{ok, verb, name, address, lines, fenced}`); an unknown or an ambiguous name is refused by name |

`derived` The envelope: one JSON object on stdout (`{"ok":true, …}` or
`{"ok":false,"error":"…","where":…}`), exit code 0 or 1, `--out <file>` for payloads too large to read;
deterministic (byte-stable keys, no timestamps, no absolute host paths in the payloads) so an agent can
diff two runs.

### 7.2 The skills

`derived` The repo already carries its agent skills under `.hermes/skills/` (`the-st-68000-core`,
`the-st-perf-measurement`, `the-st-research-studies`); the toolchain adds **`the-st-disk-analysis`** —
the end-to-end process of §7.4 with the commands of §7.1 — and the references it loads: the reversible-C
grammar and lowering rules, the evidence rule for names (a name is proposed only with the body fact that
supports it, as the study's §5.6 derives it), the pitfalls of the study's §5 (relocation `1` bytes,
desync-augmented censuses, decimal selectors, `_dskbuf`), the per-step recipes and the reading order.
The skill is written for an agent that has the CLI on its path and the web to search; it is copied into
the decompiled project by `init`.

### 7.3 The decompiled project — its own repository

`derived` `init <dir>` creates the shape, and the agent fills it (the images are the owner's own and are
placed there by the owner, never in the-st):

```
disks/            the owner's images (never committed to the-st)
project.json      the manifest: original PRG hash, base, header fields (tsize/dsize/bsize/ssize/flags)
src/              the C: one file per function or module, the statements of §5.2
decl/             machine.h, the structs, the placed globals and functions with their types
assets/           decoded screens, sprites, palettes, sounds (PNG, raw, SNDH)
analysis/         notes, the phase map, findings, the names with their evidence
skills/           the the-st-disk-analysis skill, copied
verify            one command: compile --verify the project, the round trip the stopping criterion
```

`derived` Nothing of the emulator is vendored there: the project depends on the-st's `analysis-cli`
only, and its `verify` is the gate every change passes.

### 7.4 The process the skill teaches

1. **Survey** — container, volume, files, boot sector, entropy map. `survey`.
2. **Loading phases** — run the image with the machine API; the sector ledger becomes the phase map;
   a dump per phase. `run`.
3. **The program** — PRG, relocations, symbols, disassembly, functions, CFG. `prg`, `disasm`, `cfg`.
4. **Names** — evidence-anchored (traps, hardware, strings, callers), into the session store and the
   project's declarations.
5. **The C** — `decompile`, then `compile --verify` after every edit; a name that fails the gate is a
   wrong name or a wrong type, never a wrong byte.
6. **Assets** — screens, sprites, palettes, sounds, with their round trips.
7. **Inputs** — the key map by deterministic injection; each state change attributed to its reading PC.
8. **The write-up** — `analysis/` holds the phase map, the findings, why each name is its name.

---

## 8. The seam's debug verbs and projections (Q6 = b)

`derived` The page's debugger is a panel over the seam (ADR 0020): verbs are commands, projections are
pure functions of a sample. The existing verbs already include `pause`, `resume`, `step-instruction`,
`run-ticks`; the debugger adds the ones the machine API now makes possible, in the same command form
(`Commands.cs`), and the projections in the same shape (`Projections.cs`). Every payload is built from
Emulator types only — no `TheST.Machine` type crosses the seam (ADR 0016 §2, `check-layers.sh`).

**Verbs** (the debug set, prefixed `debug-`):

| verb | argument | answers |
|---|---|---|
| `debug-break` | a descriptor from the closed set: `time:<instant>`, `chip:<i>:<n>`, `pc:<addr>`, `mem:<addr>`, `record:<wire>` | the machine's paused state + the instant it stopped at |
| `debug-break-clear` | — | the paused state |
| `debug-mem` | `<addr>:<len>` | the bytes, and per cell the history (setAt, previous, previousSetAt) |
| `debug-poke` | `<addr>:<hexbytes>` | accepted only while paused, between two batches (the settled poke of `design/system-control-unit.md`); refused with the reason otherwise |
| `debug-disasm` | `<addr>:<count>` | the next instructions in text, with addresses and words |

**Projections** (request/response, not per-frame — the debugger asks, the page draws):

| projection | answers |
|---|---|
| `debug-state` | powered, the host pause, the condition pause, where it stopped, the machine time, the frame count |
| `debug-cpu` | the registers, SR, PC, the next instruction (text + words), the stack's top words |
| `debug-mem` | a window around an address: bytes, words, per-cell history |
| `debug-disk` | the FDC's registers, both drives, the last rows of the sector ledger |
| `debug-input` | the last bytes received on the keyboard ACIA with their instants and reading PCs; the installed vectors |
| `debug-emutos` | the PC (or `debug-emutos <addr>`) resolved into the booted image's reversible C project (#447, S9): the function name, the statement's line in the project's statements, its address and text; `emutos: null` when the address is not a placed statement or the booted image has no matching project; no host path |

`derived` The seam's contract stays what it was: `pause`/`resume` are the host loop's; `resume` also
clears a condition pause; `reset` refuses while paused (unchanged); a debug verb that the route does not
permit (a poke while running) refuses with its reason. The panels themselves — their layout, what they
draw, how they call these — are the host layer's (#217), not this document's.

---

## 9. Checks and witnesses

| check (harness / gate) | what it proves | slice |
|---|---|---|
| `check-machine-api` | a run paused by a condition and resumed to the same instant folds to the same digest words as the plain run; each `Breaks` factory fires at its expected instant; the counters equal the chips' resumes; `Paused` stops the machine until `Resume()`; the view reads every chip's sample and the logs at the instant | S1 |
| `check-mem-history` | word and byte writes stamp `SetAt` with the slot's instant, move the old pair into `Previous`/`PreviousSetAt`, leave the untouched lane alone; `-1` reads as never written; the G8 measurement of the write path's cost is recorded | S1 |
| `check-debugger` | boot of a real image: the sector ledger matches the sectors the boot sector's code names and the DMA destinations; dumps at a breakpoint sit at the true base (the base page reads back) | S2 |
| `check-volume` | extracted bytes re-hash equal; a broken FAT chain is reported; a PRG's fixup count matches an independent count and no fixup sits 254 bytes after the previous one | S3 |
| `check-volume` section 10 | the CFG's relocated-pointer seeds are the code/data gate's (#456): a literal RICK-shaped PRG (one `rts` entry, four relocated pointers into the TEXT blob) gives the CFG one function (the entry) and the decompiler one placed function and the blob `u8 d_0001001E[40]`; the coverage row is code 2 / unknown 92 (not code 14 / unknown 80), the unknown range 0x1001E/64 with its reason, and CLI `cfg` agrees — 64 `  ok  ` | #456 |
| `check-disasm` | a listing re-encodes to the same bytes; zero instructions the encoder refuses on the sample; a function known from a string is found from the entry alone; the coverage is counted | S3 |
| `check-reversec` | a literal fixture PRG: bytes → C → bytes equal (TEXT, DATA, relocations, header); after renaming/typing declarations the same bytes; a deliberate wrong statement is reported at its address | S4 |
| catalogue sugars (§8, §11 of `check-reversec`) | the 856-row registry keyed by the catalogue; thirty-five sugar statements (eight OS-call variants with `pea()`/`clr()` pushes and the five stack adjusts, twenty-seven chip idioms in four address encodings) compile to hand-written 68000 words and the decompiler matches only exact bytes; non-matching sites stay raw with their annotations; the census reports tier 3 by class; thirteen named compile errors at their lines; section 11: the four EmuTOS-sourced GEMDOS rows (Cconos 0x10, Cprnos 0x11, Cauxos 0x13, Super 0x20) and the packed-Pea BIOS/XBIOS calls (`_selpack`/`_pack`, both shapes, prefix-pushed form, five stack adjusts) compile to hand-written words, decompile to one statement each and round-trip equal; GEMDOS 0x16 / XBIOS 11 / XBIOS 255 stay unrowed named refusals — 102 `ok` | S8, #461 |
| `check-lowering-table` | the instruction equivalence table (#550, `design/reverse-c-notation.md`): 1 799 rows over 77 decodable families (690 operator, 1 109 intrinsic), derived from the 65 536 first words × 12 extension probes through reader → `RenderStatement` → `Lowerer` → `InstructionEncoder`; the 15 modes are `OperandKind`; every row's spelling lowers to its witness and its fallback lowers too; the census agrees with `LoweringTable`; the zero-extension sweep lands on a row; the document's generated block parses back and is byte-identical to the generator's — 17 `  ok  ` | #550 |
| `check-assets` | binary → PNG → binary identical; the palette equals the committed frame's at the frozen instant; the PSG writes' first frames equal a known-good player; the tilemap renderer (`#518`: a literal two-tile tileset and a 3 × 2 cell grid — composed pixel sha256, the PNG read back pixel for pixel and `--png-roundtrip`, the rows text, byte-identical second run, `--scale 2`, `--index-mask 1`, the refusals); `Channels.PsgRegisters` equals the bus-wire capture's writes in register and value, and `check-sound` compares the anchors with the decoded bus-wire cycles record for record, instant for instant (#451); the STE DMA capture (#450): a literal 68000 program's 15 programmed-state writes, three completed `FrameBlock`s equal to `FrameSnapshotProjection.Of`, the literal buffer's `SREQ`/`SLOAD` words and the Microwire/LMC commands, the reset 60 Hz field's block cut at 534 416 ticks — 109 `  ok  ` | S5, #450, #451, #518 |
| `check-input-map` | one injected scancode changes the state and is attributed to its reading PC; the uninjected run's frame equals the injected run's up to the key | S5 |
| `check-input-inject` | literal fixtures only (#490, the S4 input instrument): the raw schedule parser (`MAKE:DOWN:UP`, `PORT:LEVELS:DOWN:UP`) and its named refusals (malformed triple, make above `$7F`, port outside 0–1, levels bits 4–6, down not below up, frame outside `[0, frames)`); a bare machine's polling handler with one scancode make/break and one port-1 stick `$80` trigger + release through `RawInjection.Post` (`Controllers.Press`/`Release`/`Stick`) — the ledger's `$14`/`$94`/`$FF`/`$80`/`$FF`/`$00` bytes all read at the handler's PC, the state byte `$94` then `$80`, the control run untouched; and `keys --floppy` over a literal ROM loader (FDC sector 1 → `$080000`, jump) and a literal 368 640-byte `.st` whose boot sector polls the ACIA — exit 0, the `injected[]` rows, a byte-stable payload with no host path, the ledger attributed to the boot program's reading PC `0x08005C`, `--out`, the same schedule without `--floppy` logging no byte, and a make above `$7F` refused ; and #519's run conditions on the same verb, on two literal 256 KiB ROMs (a level-4 VBL counter guest at `$400` up to six and a `bra.s *` spin): the condition parser's refusals (malformed triple, RAM window, 16-bit width, odd address, `LO > HI`, `--peek` frame 0 or past `--frames`, `LEN` 0, `--peek-diff` with no `--peek`); a peek sweep every boundary giving the fixture's own count; `--expect` stopping at the counter's own boundary with `stop {reached, frame, kind:"expect", condition}` and the `peeks[]` row there, the mask ANDing the value (`000F:0016` holds on `0006`), a never-held expect → `ok:false`, exit 1 and `--out` keeping it; `--stop-when` and `--stop-when-pc` (kind `stop-when`/`stop-when-pc`, exit 0), an `--expect` cut short → `ok:false`, exit 1; `--peek-diff`'s six change lines in the text file while the JSON stays JSON — 44 `  ok  ` in ~59 s inside a stated 120 s budget | #490, #519 |
| `check-citations` | literal fixtures only (#517): a project document (a ROM manifest, two arrays, a struct and three functions), a store and a ledger under the temp directory beside three markdown guides: the clean guide's four counts (2 files, 10 address tokens, 4 pairs, 8 mentions, 0 unresolved) and exit 0; the vocabulary's counts (the 32-byte array kept, the 240/256 blob skipped, 1 store name, 4 measured PCs); the dirty guide's three unresolved rows (a `name` at a wrong address, an address inside the skipped blob, an unknown symbol) and exit 1; both sides of the five-hex-digit rule and the pair/mention split; a name placed at two addresses unresolved; `excerpt`'s verbatim fenced block and its two named refusals; `--out`, determinism, no host path — 15 `  ok  ` | #517 |
| `check-seam-debug` | the debug verbs and projections round-trip over a fake transport and refuse loudly; no Machine type in any payload | S6 |
| `check-st-calls` | the three trap shapes resolve to their catalogue rows with signature, argument locations and result; a constant hardware write resolves to the register row and the field meaning (PSG select, palette, shifter mode, MFP enable, ISR ack, vector install) and names the subscription; the row census; the CLI `library` verb; the four new GEMDOS rows (Cconos/Cprnos/Cauxos/Super) resolve with their EmuTOS provenance and the unrowed selectors stay null — 48 `ok` | S7, #461 |
| `check-probe` | the replay probe's literal fixture (a 256 KB fake ROM with a tiny guest program, two literal 720 KB disks): the CLI envelope and its key order; `frames.csv` header and rows; `trace.txt` format and window; the call ring's header, entries and chip counters; `ram-F.bin`/`ram-hit-H.bin`; `peek.txt`; `picture-F.ppm`; `--insert-at` swapping media changes guest RAM; `--call-from` installing late; the Debug-only cycle watch and the Release binary's named refusal; neutrality against a plain machine run (same instructions, pc, machineTime, 1 MiB RAM and picture digest); the `hatari-oracle.py --self-check` — 42 `ok`, Debug harness, ~25 s | #472 |
| `check-sound-record` | `analysis-cli sound-record` over literal fixtures (a 256 KB "ROM" whose 68000 program selects the 50 Hz field, writes a PSG tone and programs the LMC1992's selector through the Microwire; the same program with those writes removed as the silent control): `--out`'s small envelope and payload keys; the WAV's RIFF/WAVE header, PCM 16-bit stereo at the asked rate, length N × rate / 50 within one block, non-zero samples on both channels (the block's own stereo pair); the per-frame log `{frame, blocks, samples, peeks}` with `blocks` equal to the machine's own `Sound.BlockCount` (5 008, not 5 000) and a peek answering the guest's counter; `--from-frame`'s window; `drops` = 0; two runs byte-identical; the named refusals and the reader refusing a mutated header — 33 `  ok  `, Debug harness, ~8 s | #516 |
| `check-trace-diff` | `analysis-cli trace-diff` over inline literal fixtures: a clean match with symbol-loading noise filtered, a one-instruction divergence (opcode, pc and a short stream), the per-PC/loop/spin counts, the field anchor, the RAM diff in every §1.4 class, the frames-CSV lag-4 repeat and non-repeat, and the error envelopes — 18 `ok` | #472 |
| `check-rebuild` | literal fixtures only (`#478`, S5): a 368 640-byte FAT12 `.st` at the owner image's geometry (80×1×9×512, BPB 512/2/1/2/112/720/$F8/5/9/1) with a contiguous file (`HELLO.BIN`, chain 2→3), a fragmented one (`FRAG.BIN`, chain 8→5), a same-named copy in `AUTO`, sentinel tails: `VolumeWriter.ReplaceFile` reads back equal through a fresh volume, the diff census keeps every changed byte inside the file's own clusters below its Size, the boot sector / both FAT copies / root directory / other files byte-identical, the last partial cluster's tail kept, the fragmented chain written at cluster 8 then 5 with its contiguous neighbour untouched, the refusals (size change 1499/1501, missing path, directory) leaving the image byte-identical; `StWriter.Encode` verbatim and refusing 368 639 bytes, round-tripping through the reader; `rebuild` end to end (init + compile --verify, both same-named entries replaced, three files preserved, image sha256 equal, geometry, no host path, byte-stable, `--write` equals the input, `--path` selects one, missing entry and size-change volume `ok:false` exit 1 with no output) — 39 `  ok  ` | #478 |
| `check-depack` | literal fixtures only (`#479`): a hand-built packed GEMDOS PRG (TEXT 60 B, absflag `$FFFF`, 4-byte trailer) whose stream covers all six tokens (short/long literal runs, copies of 2/3/4/longer bytes, overlapping copies, the refill sentinel crossed eight words deep, 11 words consumed) decodes to a literal 52-byte PRG (bytes, sha256 `3483f003…`, header magic `601A`/tlen 20, `PrgFile.Parse` clean, a different dead second seed at `text_end - 8` decoding identically); `analysis-cli depack` envelope, determinism, no host path, `--out` writing the PRG with stdout keeping the depack object; eight named refusals (not a PRG, TEXT length not fitting, outlen below a header, stream past TEXT, copy beyond the written output, literal past outlen, decoded magic not `601A`, decoded sizes too big) through `InvalidDataException` and the CLI's `ok:false` exit 1 — 22 `  ok  ` | #479 |
| `check-reversec` section 10 | a literal ROM: a decoded `move.l #handler,vector` seeds the CFG, the unknown bytes carry reasons, the ROM manifest carries the whole image, the round trip equals the 24 bytes, a symbol names a function entry or data piece (RAM sysvars name nothing), two decompiles equal, the manifest round-trips through the JSON, a wrong statement is reported at its address, the CLI `decompile --symbols` / `compile --verify` / `init --rom` path | S9 |
| `check-emutos-reversible` | the real 256 KB UK image: the symbol-seeded CFG coverage (177 948 code / 1 262 data / 82 934 unknown bytes in 439 listed ranges, 1 287 functions, the stub's handlers), the plain and symbol-named decompiles both rebuilt byte-identical to the image (sha256 `3bfdc561…`), the census (54 528 instructions, 54 178 statements, 1 287 functions, 84 198 data bytes, 1 019 of 1 199 symbols resolved, 485 tier-3 instructions), two decompiles byte-identical, the init directory, a tampered statement reported, the shipped artifact (4 382 721 B project, 868 038 B gzip, GPL-2 notice) regenerated byte-identically and embedded in the Emulator — 36.0 s inside a stated 120 s budget (row in `validate.sh`) | S9 |
| `check-emutos-step` | the project's address ↔ line bijection over 54 178 statements, `debug-emutos` at `_main` 0x00E00030 and the live PC, `emutos: null` off-project, a named error on a malformed argument, no host path, and a boot-sector `trap #13` step landing on `_biostrap` 0x00E00BB2 — 41.6 s inside a stated 120 s budget (row in `validate.sh`) | S9 |
| the end-to-end report | an agent's run on the owner's own disk: survey, phase map, decompiled C, `compile --verify` equal, assets, key map — recorded in the project's `analysis/` | S6 |

`derived` The G8 frame budget is re-measured in S1 after the memory history lands: the write path is the
one hot loop this design touches, and the measurement — not an estimate — says whether the four-field
cell stands as written.

---

## 10. What is still open

`unknown` The memory history's cost on G8 — measured in S1; the refinement inside the ruling's shape
(narrower stores, the word write's two lanes stamped together) is S1's to choose by the number.

`unknown` The condition's cost at ~24 000 calls a frame when one is set — the view is handed over by
reference and allocates nothing, so a cheap condition stays cheap; a condition that reads a chip's
sample or the memory history on every call pays for that read on every call, and the convenience
factories are written to compare the cheapest thing first (the time, a counter) before anything else.

`unknown` How wide the operator tier must be after the first real title: the intrinsic tier is total by
construction, so coverage is never at risk; readability is — the count of intrinsics per hundred
statements on the first title is the number S4 reports. (#429 landed the §5.2 list: 56 fixture
instructions — 26 tier 1, 30 tier 2, 36 families.)

`derived` The breadth of the Atari ST standard library (#442, S7; landed 2026-12-20). The catalogue is data in
`TheST.Emulator.Analysis.Annotations`: **174 trap rows** (GEMDOS 43, BIOS 12, XBIOS 47, AES 54 = 52 calls + entry
rows 200/201, VDI 18 = 17 calls + entry 115) each with signature, argument locations, result, clobbers and EmuTOS
provenance; **89 hardware register rows** (shifter 16, PSG 3, FDC/DMA 6, MFP 25, blitter 17, STE DMA sound 15,
ACIAs 4, port block 1, RTC absent 1, SCU 1) with direction, value fields, source link, reset and provenance, beside
the 16-row PSG register table and the 16 MFP sources; and a **79-row vector/sysvar table** (all 16 MFP source
vectors at the default VR base $40, the VBL/HBL autovectors, the exception and trap vectors, the VBL queue and
handler convention). Two readings moved to the vendored EmuTOS 1.4 source: AES/VDI trap #2 carries an entry opcode
in `d0.w` (200/201 AES, 115 VDI) and the function code lives in `control[0]` of the parameter block, never in
`d0.w`; VDI 17/18 are `vsl_color`/`vsm_type` (the tree had named them `vsl_height`/`vsin_mode`; `vsin_mode` is 33,
now a row). The tier-3 sugars keyed on these rows landed as #443 (next paragraph).

`derived` The breadth of the tier-3 sugars (#443, S8; landed 2026-12-20). `SugarRegistry` holds **626
entries** keyed by the catalogue: 510 pushed-selector call variants (102 rows x the five stack adjusts
base, `_addaw`, `_addal`, `_addqw`, `_noadj`), 72 AES/VDI refusals, and 44 machine idioms (11 idioms x
four address encodings: `abs.w`, `_l` $00FFxxxx, `_l28` $0FFFxxxx, `_l32` $FFFFxxxx). The fixed
lowering goes through the encoder; the decompiler emits a sugar only when the candidate lowered by the
same compiler reproduces the bytes; unmatched sites stay raw with the #442 annotations in their
comment. A 33-binary real-world sweep (74 834 decompiled instructions) found the variants and
measured the result: with emission on, 388 OS-call sugar statements (1 679 instructions) and 63 chip
idioms (63 instructions) become tier-3 statements, 206 unmatched trap sites stay raw and annotated,
and the round-trip verdict is identical with emission on and off (21 of 33 binaries equal; the two
compiler bugs the sweep exposed — inline immediates in `RelocationSlots` and the relocation range
excluding BSS — were fixed on the branch). What stays raw (then; #461 mapped the packed-Pea word-argument calls to sugars below): AES/VDI blocks, packed-Pea word-argument
calls, and any push shape the fixed lowering does not name (a register materialised between pushes, a
selector not last, a non-contiguous sequence).

`derived` The round trip on the same 33 binaries closed by #460 (landed 2026-12-20): **33 of 33 equal**
with emission on and off — 72 634 statements (the decompiler keeps the reachable closure, so 2 200
mis-decoded data instructions dropped out of the census), tiers with emission on 34 181 / 36 715 /
1 738, 387 OS-call statements over 1 675 instructions, 63 idioms, 202 unmatched trap sites raw and
annotated. The fixes: the pushed-selector-only trap convention (a block-start trap #13/#14 no longer
eats the next word); the code/data gate with its misalignment test and the instruction closure (never
entering a data target, never starting inside a relocation slot, never overlapping a placed
instruction); the absflag image (stored absolute values, no fixup); and the manifest's relocation-slot
set replacing the value-range test in both falsified directions, with the 4-byte `00000000` empty
stream for absflag PRGs (RICK.DAT). `check-reversec` 68 → 84 rows (the 16 new rows are the sweep's
shapes as literal fixtures).

`settled` Whether the sugar classes — TOS calls and machine idioms (chip register writes, vector
subscribes) — are emitted by the decompiler by default (#443, S8; owner's ruling 2026-12-20): **yes** —
"sugars are the decompiler default, but they can be disabled via a parameter". `Decompiler.Decompile(bytes,
base)` and `RoundTrip.Verify(bytes, base)` default `emitSugars: true`; `emitSugars: false`, or the CLI's
`--no-sugars` on `decompile` and `init`, keeps the raw statements (tier 3 = 0, annotated). #429's earlier
ruling (no sugars from the decompiler) is superseded. Census at the ruling (commit `8628e425`): the
33-binary sweep reports tier 1 35 734, tier 2 37 358, tier 3 1 742 of 74 834 instructions (388 OS-call
statements, 63 idioms); `check-reversec`'s fixture reports tier 3 = 64 of 70 (35 sugar statements, 8 OS
calls / 27 idioms). The programs that poke `$FFxxxx` addresses directly are the second half of the
library, not an afterthought.

`derived` The EmuTOS 1.4 reversible C project (#447, S9; landed 2026-12-20). The 256 KB UK image
(`roms/emutos-1.4/etos256uk.img`, 262 144 B, base `0x00E00000`, sha256 `3bfdc561…`) is decompiled from
its own symbol table (`etos256uk.sym`/`.src`): the symbol-seeded CFG covers 177 948 code bytes, 1 262
data bytes and 82 934 unknown bytes (439 ranges, listed with address and reason; the start-up stub's
`movec` at `0xE00070` is not a 68000 instruction), with 1 287 recovered functions; the two vector
handlers `0xE00074` and `0xE00088` come from the stub's own `move.l #handler,vector` instructions (no
symbol names them). The project has 54 528 instructions (tier 1 25 690, tier 2 28 353, tier 3 485:
90 OS-call sugars over 440 instructions — the three GEMDOS Super sites #461 turned into sugars —
and 45 machine idioms) in 54 178 statements, 84 198 data bytes
(177 946 code bytes), 1 019 of the 1 199 image symbols resolved to a function entry or data piece,
and two decompiles are byte-identical. `compile --verify` rebuilds the image byte-identically (one
`image` segment; rebuilt sha256 `3bfdc561…`, 0.75 s; decompile 6.5 s) on both the plain and the
symbol-named project, and the init directory verifies equal. The shipped artifact is
`roms/emutos-1.4/etos256uk-reversec/` — `project.json` 4 382 721 B (sha256 `2917bb87…`),
`project.json.gz` 868 038 B (sha256 `4f363ae3…`) embedded in `TheST.Emulator`, `LICENSE.txt`
(GPL-2, 17 987 B) and `README.md` — regenerated byte-identically by
`scripts/build-emutos-reversec.sh`. The seam projection `debug-emutos` resolves a PC through it
(54 178-statement address ↔ line bijection; a boot-sector `trap #13` step lands on `_biostrap`
0x00E00BB2). Two fixes it needed: `MachineHost.StepInstruction` now widens its slice horizon per
tick (a fixed four-tick horizon never reached a multi-clock instruction's next schedule and spun
frozen), and a sugar variant whose span crosses a function boundary is refused instead of indexing
past the run. **Licence (owner's ruling, 2026-12-20):** the reversible C of EmuTOS stays under
**GPL v2** — "the reversible C version should stay under GPL v2" — so the artifact travels with
EmuTOS's `LICENSE.txt` and its README says so. The `check-emutos-reversible` and `check-emutos-step`
rows are in `scripts/validate.sh` (36.0 s and 41.6 s inside stated 120.0 s budgets on the merged tree).

`derived` The CFG's relocated pointer seeds (#456, 2026-12-20). The trial-decode code/data gate
(#460) was the decompiler's alone while `ControlFlow.Build` seeded a function from every
relocation target without it, so `analysis-cli cfg` presented four data pointers inside RICK.PRG's
message blob as functions (code 92 / unknown 106 for the 198-byte file) while `decompile` placed
one 19-statement function and the 88-byte blob. The gate now lives once
(`ControlFlow.RelocatedPointerTargets` / `GatePointerSeeds`, shared by `ControlFlow.Build(PrgFile…)`,
the CLI `cfg` and `Decompiler.Decompile`): only accepted code pointers seed the CFG, the trial
decode sees TEXT + DATA alone at its loaded address, and the rejected pointers' bytes are unknown
(listed with reason) instead of code. The literal witness in `check-volume` section 10 (one `rts`
entry, four data pointers) is code 2 / unknown 92 / one function after the fix against code 14 /
unknown 80 / four functions before; the decompiler's output is unchanged (one placed function, the
blob `u8 d_0001001E[40]`, `equal: true`).

`derived` The catalogue gaps and packed-Pea calls (#461, 2026-12-20). The vendored EmuTOS 1.4 tree
settled the sweep's missing GEMDOS selectors: Cconos 0x10 (`bdos/console.c xconostat`,
`bdos/bdosmain.c funcs[0x10]`), Cprnos 0x11 (`xprtostat`, `funcs[0x11]`), Cauxos 0x13
(`xauxostat`, `funcs[0x13]`) and **Super 0x20** (`bios/super.h`'s `move.l ptr,-(sp); move.w
#0x20,-(sp); trap #1; addq.l #6,sp`, `bdos/rwa.S x20_usr/x20_sup/x20_inq`, `long Super(long
ptr)`, `ptr.l` at sp+2) — four rows added, GEMDOS 43 → 47, the catalogue 174 → 178. The other
selectors in the ticket have no TOS contract in the tree and stay named refusals per #442's rule:
GEMDOS 0x16 is `NI` in `funcs[]` (shared-library magic), XBIOS 11 is Dbmsg marked
`xbios_unimpl` ("useless — will not be implemented"), XBIOS 255 is Hatari's `HatariOption`
extension (and 20062 was the inline-selector misread #460 removed). The packed-Pea BIOS/XBIOS
call forms are 42 registry forms x five stack adjusts = 210 new entries (32 `_selpack`: one PEA
holds selector+arg0, remaining arguments pushed before it; 10 `_pack`: one PEA holds arg0+arg1,
selector pushed separately); the sugar registry is now 856 entries (530 normal pushed-selector
variants, 210 packed, 72 refused AES/VDI, 44 idioms). On the local 24-PRG sweep subset: 24 of 24
round-trip equal, tier 3 = 1 322; on DISK_IMG.PRG the packed sites (Bconstat/Bconin selpack,
three Bconout pack) move tier 3 55 → 79 and statements 7 016 → 6 999. On EmuTOS the three GEMDOS
Super sites become `gemdos_super(...)` sugar statements: tick 1 25 696 → 25 690, tier 2 28 359 →
28 353, tier 3 473 → 485 (OS calls 87 statements/428 instructions → 90/440), statements 54 187 →
54 178; the shipped artifact was regenerated (`project.json` 4 382 721 B sha256 `2917bb87…`,
gzip 868 038 B sha256 `4f363ae3…`) and its checks re-verified. `check-reversec` 94 → 102 rows
(new section 11), `check-st-calls` 45 → 48. The "block-start trap #13/#14 eats the next word"
note in the ticket was already fixed by #460's pushed-selector-only reader (witness sections 9–10).

`unknown` How far the agent's naming gets with the evidence rule: the first end-to-end run (S6) reports
how many names were accepted, how many rejected by the lint, and how many survived the gate after the
agent's own review.

`unknown` Whether every changing field of every chip has a history channel: S1's audit lists each field
and its disposition; a field that changes and has none is a channel to add (slot 0x47 onward).

---

## 11. The slices (the build map is #425)

| # | slice | ticket | blocked by | witness |
|---|---|---|---|---|
| S1 | The machine pauses and shows: Engine conditions, the machine view, memory history | [#426](https://github.com/laurentprudhon/the-st/issues/426) | — | `check-machine-api`, `check-mem-history`, G8 |
| S2 | The debugger's views and the disk ledger | [#427](https://github.com/laurentprudhon/the-st/issues/427) | S1 | `check-debugger` |
| S3 | The volume and the program: FAT12, PRG relocations, disassembly, CFG | [#428](https://github.com/laurentprudhon/the-st/issues/428) | S1 | `check-volume`, `check-disasm` |
| S4 | The reversible C: the language, the decompiler, the compiler, the gate | [#429](https://github.com/laurentprudhon/the-st/issues/429) | S3 | `check-reversec` |
| S5 | Assets and inputs | [#430](https://github.com/laurentprudhon/the-st/issues/430) | S2 | `check-assets`, `check-input-map`, `check-input-inject` |
| S6 | The agent's kit and the seam's debugger wire | [#431](https://github.com/laurentprudhon/the-st/issues/431) | S2, S3, S4, S5 | `check-seam-debug`, the end-to-end report |
| S7 | The Atari ST standard library, part 1: the call and register catalogue — TOS traps (GEMDOS/BIOS/XBIOS/AES/VDI) with signatures and register conventions, the chips' registers (`$FFxxxx`: shifter, PSG, MFP, FDC/DMA, ACIAs, STE sound/blitter) with value semantics, and the interrupt/vector table | [#442](https://github.com/laurentprudhon/the-st/issues/442) | — | `check-tos-calls` |
| S8 | The Atari ST standard library, part 2: semantic TOS calls and hardware accesses in the reversible C — tier-3 sugars, one fixed lowering each | [#443](https://github.com/laurentprudhon/the-st/issues/443) | S7 (#442), #429 | `check-reversec` rows or `check-tos-calls` |
| S9 | EmuTOS in reversible C: decompiled from its own symbols, verified byte-identical and shipped for stepping | [#447](https://github.com/laurentprudhon/the-st/issues/447) | S6 (#431), #429 | `check-emutos-reversible`, `check-emutos-step` |

`derived` Each slice is vertical — it ends in something that runs and can be looked at; the first,
S1, is the walking slice (a condition that stops the machine, a view that shows it, a memory cell with
its history); the last, S6, is the manual row — the first real run from the owner's disk to a verified
project. S7 and S8 were added on 2026-12-20 at the owner's ask: the **Atari ST standard library** — the
catalogue of the operating system's calls **and** of the machine's chips (registers with the semantics of
their values, the subscribe/acknowledge contract of the vectors) as data, then the tier-3 sugars (a TOS
call or a machine idiom, one fixed lowering each) for the programs that call TOS and for those that read,
write and subscribe directly to the chips' addresses and interrupts.

**EmuTOS in reversible C, 2026-12-20** — the owner's word: "we should ship with the emulator a
reversible C version of emutos, so that users later can step into reversible C functions to debug their
program up to the metal in a consistent development environment." S9 (#447) ships a reversible C project
of EmuTOS 1.4 (the 256 KB UK image the tree carries, named from `etos256uk.sym`), proven by the round
trip to recompile byte-identical to the ROM, and opens the debugger's PC in it: stepping a program into
TOS — a trap, an interrupt, the VBL — lands in the TOS function's reversible C statement, same view and
same keys as the user's own program. GPL-2 notice travels with the derived project.

**Candidates (deferred).** [#441](https://github.com/laurentprudhon/the-st/issues/441) — the reversible
assembly project: a mnemonic front-end over S4's compiler and gate. Filed 2026-12-20 at the owner's ask
and deferred; it is not a slice until the owner schedules it.