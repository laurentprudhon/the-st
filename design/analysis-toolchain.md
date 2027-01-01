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
| Timers `TimerD`, `DExpiry` | channel: `Channels.TimerD` (0x4A) — one anchor per expiry while source 4 is enabled (#738); the live `TDDR` read is arithmetic at the `DS` edge, not a record, and disabled rollovers are arithmetic |
| Timers `Lines` | channel: slot 4 `port` |
| Timers `Pending`/`Enabled`/`Masked`/`InService`/`Irq` | channels: slot 0 `register`, slot 5 `IRQ`, slot 6 `acknowledge`; wire `IRQ` |
| **Sound** `SelectedRegister`, `Psg(0..15)`, `TonePeriod`, `NoisePeriod`, `EnvelopePeriod`, `EnvelopeShape`, `SampleMode` | channel **`Channels.PsgRegisters` (0x4B)** — one anchor per accepted data-port write (#451): the register (0–15) in bits 11–8, the byte the port received in bits 7–0, full mask; a select write and the writes the chip ignores (the odd alias, a data write with no register selected) append nothing. The bus wire stays the PSG capture's source (`PsgCapture` cuts at the CPU's assertion record; the anchor is stamped at the cycle's answer instant) |
| Sound `ToneHigh`, `NoiseHigh`, `EnvelopeCount`/`Position`/`Steps` | **arithmetic by ADR 0013 §4 — a named exception**: the counters are formulas over the register file and there is no per-edge record (`Sound`), so `Channels.PsgEnvelope` (0x4C) is registered and owes no anchor (#451; `TimerD` was the other exception until #738 made it live) |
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
bless; `Channels.PsgEnvelope` (0x4C) is settled as the arithmetic exception (`TimerD` was the other
exception until #738 made it live; ADR 0013 §4): registered, no anchor owed, and no second model of
the counters.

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
| run instruction by instruction from the CPU's state | `Breaks.Instructions(long n)`, `Breaks.AtPc(uint pc)` | the CPU's instruction counter grew by n / `view.Cpu.PC == pc` — the adder at the engine boundary, not an executing address (`design/machine-debugging.md` §4.1, #531) |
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
| `CpuView` | registers, the instruction's own address (`InstructionAddress`) and the next instruction in text at it, the stack from the active SP, step-instruction | `view.Cpu` + the disassembler (§5.2) |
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
views answering the live machine (38 assertions), the counter's next-instruction projection on a
literal ROM (#588).

**The PC a view reads (2026-12-26, #531, #588).** `CpuView.PC` is `MachineView.Cpu.PC` = `_au`, the
address adder — the same sample `probe` and the seam projections take (`design/machine-debugging.md`
§4.1): at an instruction boundary the opcode is at `_at` = `PC − 4`; inside an instruction `PC` is
the stream's read position, and inside an exception entry a leftover. `ICpuView.InstructionAddress`
is `_at`, the decode's own latch of the instruction's address (`AT`, `AtEqualsConsumed`;
implemented explicitly on `M68000`, so the frozen public surface is unmoved, #588); `CpuView`
exposes it as `InstructionAddress`, and `CpuView.NextInstruction` — which the seam's `debug-cpu`
`next` carries — formats there: at an instruction boundary the line is the instruction whose word
is `IRD` (`E03016: 60FE bra.s $E03016`), not the word at the adder (`E0301A` was the pad `4E71`).
Inside the shift, multiply and divide loops the part borrows `AT` for the stream position it is
about to spend (`AtEqualsAu`), so a pause taken there is not an instruction address — the same
limit as the `PC` sample. `debug-emutos` with no argument still resolves `Cpu.PC` (the adder)
through `EmutosProject.Containing` — the statement whose range contains it, not necessarily the
executing one — and `debug-cpu`'s `pc` stays the adder beside `next.address`.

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

`derived` **The v2 name rows (#553, additive to `the-st/analysis/1`).** Beside an address row a name
may carry three optional fields: `location` (a register `d0`, a stack slot `a6 + 8`, or `field`), `scope`
(the function a parameter/local/label belongs to, or the struct a field belongs to) and `offset` (a
field's hex byte offset). Kinds gain `parameter`, `field`, `array`, `table` and `enum`. The lint's
place key is `(address, location, scope)`: two names at one place are flagged against each other, an
empty or non-hex address, an unknown kind, a missing evidence note, a location that is not a register,
a stack slot or a field, and a field without its struct or hex offset are flagged by name; documents
written before the fields existed parse unchanged and lint clean, and the writer omits an empty field
so an old document re-serialises byte-identically. **A label row's address is the label's own address
(#616)** — the address the compiler binds the label to (the next statement's address), never the
function's entry: a global label carries its address with no scope, a local label its address with the
function as its scope, so one function's two labels are two places (`00015A0A||rick_dat_unpack` and
`00015A16||rick_dat_unpack`) and the place key is unchanged. `session --store <dir> --lint` without an image
lints every document in the store (exit 1 while anything is flagged); the `rename` and `retype` verbs
record their row with the evidence the caller passes (`--store <dir> --evidence <text>`), and the row is
recorded before the project is written, so a store refusal (or a missing `--evidence`) leaves the C
untouched (#616).

`derived` **The document a project's names land in (#606).** A document lists the images derived
from its image: `derived` rows `{id, sha256, bytes}` — each the derived file's own content handle,
recorded by `session <image> --store <dir> --derive <file>...`, idempotent; the lint requires the
16-hex id, the 64-hex sha256 and a byte count, and flags an image listed twice. `rename --store` and
`retype --store` resolve the document by content: the document whose `image` owns the bytes, or the
one whose `derived` rows carry them — one claim required, two refused by name (`more than one
document`), no claim falling back to a document keyed by the project's own bytes as before. A
revival project (its manifest holds an unpacked body or program, not the disk image) therefore lands
its rows in the disk image's document; `session --merge` unions the `derived` rows too.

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

After them the same block carries **the machine's hardware names** as enums generated from the S7
catalogue (`MachineVocabulary`, #602): `MachineRegister` (every `HardwareRegisters` row at its
68000 address, the 16 palette and 16 blitter halftone words), `MachineVector` (every vector slot),
and the value sets (`MachinePsgRegister`, `MachineMfpSource`, `MachineMfpRegister`,
`MachineShifterMode`, `MachineVideoSync`, `MachineMfpTimer`, `MachineDmaRate`,
`MachineAciaControl`, `MachineMfpGpip`, `MachineBlitterControl`, `MachineMfpVr`,
`MachineTrapNumber`) — 14 enums, 272 enumerators, declared whether or not any program uses them.

**Placement** (the one extension): a top-level declaration may carry `@ expression` —
`struct Player player @ 0x00123456;`, `void ReadByte @ 0x00012345;` — which the compiler binds
to that address. Offsets, sizes and addresses are the truth the round trip checks. The **v2
declaration and function syntax** ruled in #551 — typed literals, enums, memory/register/stack
placement, frame and push, comparisons/conditions/branches over `sr`, named labels, parameters,
locals, structs, arrays, the blob split and the comment rule — is **§5.5**; #552 implements it
and #554/#555 migrated both shipped projects (EmuTOS, then the four Rick Dangerous projects); the
contraction landed in #669: the old spellings are refused with named errors and `--notation old`
is retired.

**The three tiers of statement lowering.** Every tier compiles to one instruction or one fixed pattern:

1. **Operators** — the data instructions C can name unambiguously because the operand types pin the
   size: `d0 = d1l;` → `move.l d1,d0`; `d0 = 5;` → `moveq` (the compiler's one rule for a constant
   that fits s8 on a bare register) or `move.l #5,d0` when it does not; `d0 = 5w;` → `move.w #5,d0`;
   `d0 += d1w;` → `add.w d1,d0`; `a0 += d1l;` → `adda.l`;
   `*(u16*)(a0 + 4) = d0;` → `move.w d0,4(a0)`; `*(u16*)(a0++)` → `(a0)+`; `*(u16*)(--a0)`
   → `-(a0)`; `*(u16*)(a0 + d1l)` → `d8(a0,d1.l)`; `d0w &= 0x0F;` → `andi.w`; `d0l <<= 3;` → `lsl.l`; …
   The lowering table is written in S4 from the decoder's own families, one row per family, and is
   **total by construction with the next tier**. The per-family summary is `LoweringTable`; the
   equivalence table — one row per family × size × addressing mode, with the C spelling, the lowered
   instruction, a bytes witness and the intrinsic fallback — lives in `design/reverse-c-notation.md`,
   is generated from the tree by `scripts/derive-reverse-c-notation.sh` and is graded by
   `check-lowering-table` (#550). That file is the authority for what a statement means as bytes.
2. **Mnemonic intrinsics** — one declared call per instruction that has no unambiguous operator form,
   typed in its operands and parameterised by size — `sr = a == b;`, `sr = test(a);`,
   `if (sr.ne) goto L_1234;`, `goto L_1234;`, `d0b = sr.eq;`, `addi_w(4, d0w)`, `bsr_s(L_1234)`,
   `bsr_w(L_1234)`, `jmp(addr)`, `lea(0x1234, a0)`, `movem_l_to(mask, ea)`, `tas(ea)`, `trap(1)`, … .
   The old mnemonic spellings the v2 forms unwrap (`cmp_w`, `tst_w`, `bne_s`, `bra_s`, `dbcc`, `seq`,
   `cmpi_*`, `cmpa_*`, `link`, `unlk`) are refused with named errors (#669). The family list is the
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

### 5.5 The v2 declaration and function syntax (ruled 2026-12-26, #551)

`proposed` The owner's rulings of 2026-12-26 (#550 §7, #551) ask for a declaration and function
syntax in which every name has a declared type, storage location and — where relevant — initial
value, and the compiler infers the instruction from the declarations. This subsection is that
syntax. It is **additive** in its own window and the **contraction landed in #669**: every form
below lowers to the same instructions, #554 and #555 converted both shipped projects — EmuTOS
(`project.json` 3 907 561 B) and the four Rick Dangerous projects — on the default v2 emitter,
their `compile --verify` equal, and the old spellings are now refused with named errors while
`--notation old` is retired. The instruction equivalence table is `design/reverse-c-notation.md` (1 839 rows —
726 operator, 1 113 intrinsic; 77 decodable families; 15 addressing modes = `OperandKind`): the rows
named below are that table's rows, and **no row's instruction or bytes move** — what changes is the
spelling of an assignment and the declarations around it. #552 implements the compiler side, #553
the emitter/rename/excerpt pass, #554 migrated EmuTOS first, #555 the four Rick Dangerous projects,
#556 the game's shared structures and tables.

**Ruled, with additions.** The owner validated this section on 2026-12-26 and added: comparison,
condition and branch syntax over `sr` with named labels (§5.5.5); enums (§5.5.2); typed pointer
fields in structs (§5.5.8); explicit frame and push statements (`enter_frame`, `leave_frame`,
`push`, `pop`) for `link`, `unlk` and the `-(sp)` moves (§5.5.4); optional input parameters with
`inout` (§5.5.6); `[until S]` for terminator-bounded arrays (§5.5.9); and the comment rule — the
instruction listing stays at the end of the line, a comment goes above only when it explains what
the statement does (§5.5.11). This is the ruled text; the eight answers are recorded in §5.5.14.
#551 closes on it; #552 implements the compiler.

The tree the examples are written against (2026-12-27): the Rick Dangerous body project — 132
functions, **4 563 statements** (5 391 file lines: 4 563 statements, 428 labels, 132 heads, 132
closing braces, 132 blank lines and 4 header comments — the #551 brief's "5 391 statement lines"
counted file lines), 2 393 `*(T*)` casts, 28 placed data declarations in
17 452 declaration lines, the main blob `d_0000CC0A[170960]` holding 14 249 of them; the EmuTOS
project — 1 276 functions, 52 868 statements, 483 placed data declarations (typed views and scalars
plus the `FontHead`/`KeyTbl`/`Command`/`NatFeatCookie`/`GemMupb` structs and the typed arrays,
#602/#622/#654/#714/#690), 89 372 data bytes; the session store `05a43357dff2f9ab.json` — 181 names (94
function, 53 data, 29 variable, 3 trap, 1 struct, 1 label), `session --lint` clean.

**One rule above the rest.** A declaration never lowers to an instruction. A statement still lowers
to exactly one instruction (or one fixed tier-3 sugar pattern); declarations only supply the widths,
the addressing modes and the names that pick the row. The round trip still compares TEXT, DATA, the
relocation stream and the header words byte for byte.


#### 5.5.1 Types, typed literals, and the width rule

Types are today's: `u8 u16 u32 s8 s16 s32 bool void`, `T*` (any type, a struct or an enum
included), `struct Name`, `enum Name` (§5.5.2), `const`/`#define`; packed
structs stay packed (alignment 1, offsets in declaration order, no padding inserted).

**Typed literal.** `<number><b|w|l>` with the suffix attached: decimal `5w`, `-1l`; hex `0x80b`,
`$1234w`; suffix lowercase — `b` 8 bits, `w` 16, `l` 32. The suffix states the **width, not the
signedness**: the literal is a bit pattern of that width, a negative value is unary minus (`-1w` =
`0xFFFF`), and a value that does not fit the stated width is a compile error (`0x1FFb does not fit
8 bits`). Signedness stays where it already is — on a declared type (`s16` picks `asr.w` over
`lsr.w`) or on a cast (`*(s16*)…`). A literal with no suffix is **untyped** and adopts the width of
the other side. Because the suffix is lowercase and `b` is also a hex digit, a hex literal whose
last character is a lowercase `b` is a typed byte literal (`0x6b` is the value 0x06, width 1;
`$6b` is 0x06; `0x1b` is 0x01); a plain hex byte ending in `b` is written uppercase (`0x6B`), as a
decimal literal, or as a view (owner's ruling, 2026-12-28, #597).

**The width rule** — one rule for every assignment, op-assignment and comparison:

1. An operand carries a width if it is a declared variable or field (`sizeof` its type), a register
   alias (`d0b`/`d0w`/`d0l`; `aN`, `sp`, a pointer are 4), a typed literal (its suffix), a
   dereference (`sizeof(T)`) or an array element (`sizeof(element)`). An untyped constant carries
   none; a bare register (`d0`, `a0`) carries none by itself.
2. **The width both sides carry is the operation's size.** If both sides carry widths they must be
   equal; a mismatch is a compile error at the statement naming both (`width mismatch: 'player_x'
   is 2 bytes (u16), 'd0' is written long (d0l); write the statement at the value's width or cast
   the lvalue`).
3. **If exactly one side carries a width, that width is the operation's size**: `d0 = drive;` with
   `u16 drive` is a word move; `u16 frame @ d4; frame = 5;` is the declaration's word move;
   `d0 = 5w` is the literal's word.
4. **If neither side carries a width, an untyped constant on a bare data register is long**: fits a
   signed byte (-128..127) → `moveq` (today's rule: `d1 = 1;` → `moveq #1,d1`); otherwise `move.l
   #c,d0`. Two bare registers and no width (`d0 = d1;`) is a compile error — one side must carry
   the width (`d0 = d1w`, a declared variable, or the intrinsic `move_w(d1w, d0w)`).
5. **A typed literal is always the sized immediate move**: `d0 = 5w;` → `move.w #$0005,d0` (`Move |
   w | #imm, Dn`), `d0 = 5b;` → `move.b #$05,d0`, `d0 = 5l;` → `move.l #$00000005,d0` (`Move | l |
   #imm, Dn`). `moveq` is the untyped small constant (rule 4) or the intrinsic `moveq(5, d0)`. A
   width-1 or width-2 variable with an untyped constant lowers to the sized move too (`u16 frame
   @ d4; frame = 5;` → `move.w #$0005,d4`), because `moveq` writes all 32 bits of the register; only
   a width-4 target (or a bare register) reaches `moveq`.
6. **`x = 0` is not `clr`** (owner's ruling): `0` on a long target is `moveq #0`, on a byte/word
   target the sized move; `clr_b/clr_w/clr_l(ea)` stays the intrinsic.

**Which declaration yields which instruction** — the inference table. Every row is a row of
`design/reverse-c-notation.md` §5 (the table is the authority; the spelling column is v2):

| v2 spelling | declarations | instruction (equivalence-table row) |
|---|---|---|
| `d0 = 5w;` | `d0` bare, literal `w` | `move.w #$0005,d0` (`Move \| w \| #imm, Dn`) |
| `d0 = 5;` | `d0` bare, untyped | `moveq #$05,d0` (`Moveq`) |
| `id = 5b;` | `u8 id @ d0` | `move.b #$05,d0` (`Move \| b \| #imm, Dn`) |
| `score = d1;` | `u16 score @ d4` | `move.w d1,d4` (`Move \| w \| Dn, Dn`) |
| `player_x = d1;` | `u16 player_x @ 0x3C33E` | `move.w d1,$0003C33E` (`Move \| w \| Dn, (xxx).l`) |
| `d1 = player_y;` | `u16 player_y @ 0x3C340` | `move.w $0003C340,d1` (`Move \| w \| (xxx).l, Dn`) |
| `game_over_flag = 0xFFb;` | `u8 @ 0x3DB04` | `move.b #$FF,$0003DB04` (`Move \| b \| #imm, (xxx).l`) |
| `score += d1;` | `u16 @ d4` | `add.w d1,d4` (`Add \| w \| Dn, Dn`) |
| `score += 3;` | `u16`, c in 1..8 | `addq.w #3,d4` (`Addq \| w \| #imm, Dn`) |
| `score += 9;` | `u16`, c outside 1..8 | `addi.w #9,d4` (`Addi \| w \| #imm, Dn`) |
| `score++;` | `u16` | `addq.w #1,d4` (`Addq \| w \| #imm, Dn`) |
| `entity = d0;` | `u32 entity @ a0` | `movea.l d0,a0` (`Movea \| l \| Dn, An`) |
| `entity = word_var;` | `u16 word_var`, `a0` target | `movea.w src,a0` (`Movea \| w \| src, An`) |
| `entity += d1;` | `u32 @ a0` | `adda.l d1,a0` (`Adda \| l \| Dn, An`) |
| `entity += 8;` | `u32 @ a0`, c in 1..8 | `addq.l #8,a0` (`Addq \| l \| #imm, An`) |
| `entity += word_var;` | `u16` source | `adda.w src,a0` (`Adda \| w \| src, An`) |
| `entity->x = d1;` | `struct Entity* entity @ a0`, `x` at +4 | `move.w d1,4(a0)` (`Move \| w \| Dn, (d16,An)`) |
| `player_x >>= 1;` | `s16` at memory | `asr.w (ea)` (`Asr \| w \| (ea)`) — `u16` picks `lsr.w` |
| `clr_w(bonus_timer_active);` | `u16 @ 0x3DA04` | `clr.w $0003DA04` (`Clr \| w \| (xxx).l`, intrinsic) |

Every instruction in that table is a row's lowered text in `design/reverse-c-notation.md` §5 (the
row is named in the right-hand column); the generator's sweep over the 65 536 first words (45 815
non-illegal instructions) already proves each row's spelling lowers to its words, and #552 puts the
v2 spellings through the same sweep. The owner's ruling promotes the word forms of `Addq`, `Adda`
and `Movea` from tier-2 intrinsics to inferences from a declared width (`Movea | w | src, An`,
`Adda | w | src, An`, `Addq | w | #imm, Dn`, `Addq | w | #imm, An` — instructions and bytes
unchanged; the intrinsic fallback stays). Rows with no operator form keep the intrinsic: a
memory-to-memory `move.l` stays `move_l(player_anim_idle[0], entities[1].frame);` (`Move | l |
(xxx).l, (xxx).l`, tier 2), and `clr`/`neg`/`bset`/`movem`/`cmpm` stay intrinsics. The flag-only comparisons (`cmp`,
`cmpi`, `cmpa`, `tst`) are not assignments: they are the comparison statements
`sr = a <op> b;` and `sr = test(a);` of §5.5.5 — one statement per instruction, the same rows
and bytes.

The op-assignment constants keep the value rules (§3 of the notation doc): 1..8 is `addq`/`subq`
(1 is `++`/`--`), anything else `addi`/`subi`; `cmpi`/`cmp` are the comparison statements of §5.5.5
(`sr = index > 3;` → `cmpi.w #$0003,index`). The old comparator intrinsics `cmpi_w(c, ea)` /
`cmp_w(src, dst)` are refused by the contraction (#669); the canonical `cmp_*` calls remain only
for the table's #imm and address-register rows (and `cmpa_w(aN, aM)` for its word row). The old
spellings the expansion window accepted (`d0w = 0x80`, `d0w = 5`, `d0w = a`, `d0b += d1b`) are
refused with named errors (#669); every shipped project was already v2, so nothing in them moved.


#### 5.5.2 Enums

An enum names the values a field or variable takes: it is a type with an integer underlying type
and its enumerators are typed constants.

```c
enum SoundCommand : u16 {       // the booking's command (SoundBooking +0)
  MUSIC = 0,
  EFFECT = 1,
  TIMER_EFFECT = 2,
};
enum SoundEngineMode : u8 {     // sound_engine_mode @ 0x00036BEE
  ENGINE_STOPPED = 0,
  ENGINE_MUSIC = 1,
  ENGINE_TIMER_EFFECT = 2,
  ENGINE_MUTED = 0xFF,
};
```

- **Declaration**: `enum Name : T { ENUMERATOR = value, … };` at top level; `T` is one of the integer
  types `u8 u16 u32 s8 s16 s32`. Every enumerator spells its value (decimal, `$` or `0x` hex) and
  must fit `T`; an omitted `= value` takes the previous enumerator's value + 1 (the first starts at
  0). Enumerators are global typed constants of the underlying type (width and signedness) and
  share the one namespace with constants, structs, functions, labels and data, so names are
  prefixed by their domain (`MUSIC`, `EFFECT` of `SoundCommand`; `ENGINE_*` of `SoundEngineMode`).
- **Use**: an enum type is a field type, a variable type, a parameter/local type and a cast. An
  enumerator in a statement or comparison behaves as a typed literal of the underlying width:
  `booking->command = MUSIC;` → `move.w #$0000,<ea>`; comparing a `SoundCommand` with a `u16` is
  word-sized by the width rule. Assigning an enum to a variable of a different width is the width
  error (§5.5.1) unless cast.
- **Bytes**: an enum changes no instruction and no data — only the enumerator's value and the
  declared width are used, so `u16 command` and `SoundCommand command` have the same extent and the
  same stores. The decompiler emits the enum and its type name where the naming pass knows the value
  set; `u16 command; // +0 0 music, 1 effect, 2 timer effect` becomes the enum above.

#### 5.5.3 Placement: memory, registers, the stack; scope

The placement `@ location` takes five shapes (the same for variables, parameters, locals and
outputs):

| form | example | meaning |
|---|---|---|
| absolute memory | `u16 player_x @ 0x0003C33E;` | a 2-byte variable at that address (`= value` / `= { … }` is static image data, below) |
| data register | `s16 frame @ d4;` | a 16-bit variable in the low word of `d4`; operations through `frame` are word-sized |
| address register | `u32 screen @ a0;` / `struct Entity* self @ a0;` | a 32-bit address variable; operations are long, a word-typed source gives `movea.w`/`adda.w` |
| stack slot | `u16 drive @ a6 + 8;` / `u8 info[2] @ a6 - 2;` / `u16 tmp @ sp + 4;` | an offset from a fixed address register (frame) or, entry-relative, from `sp` (#604, rebased as sp moves); the access is the `(d16,An)` mode |
| flag | `out bool inside @ sr.c;` | a condition-code flag output (`bool` function parameter only), named by the bit: `sr.c`, `sr.v`, `sr.z`, `sr.n`, `sr.x` |

Rules that make the placement one rule rather than five:

- **An initialiser on a placed memory declaration is static image data, never an instruction.**
  `u16 palette_default[16] @ 0x3FACE = { … };` spells the image bytes; `u8 lives_left @ 0x3CF1A;`
  (no initialiser; the image byte is 0) leaves the byte to the image, and the original's runtime
  write is a statement in `score_init` (`lives_left = 6b;` → `move.b #$06,$0003CF1A`). A runtime
  store is always a statement; a declaration's `= value` never becomes a `move`.
- **A placed declaration's extent is its type's size × count**: `u16 x` = 2 bytes, `u8 a[16]` = 16,
  `struct S s` = sizeof(S), `struct S a[3]` = 3 × sizeof(S); it must lie inside TEXT+DATA and cover
  bytes no other statement or declaration owns (the coverage check, §5.5.10).
- **Register variables are scoped to the function** (the owner's ruling, §5.5.14). An alias
  declared in the head or anywhere in the body is visible from its line to the end of the
  function; **declaring the same register again replaces the alias for all following lines** — the
  older name is not visible after the new declaration. There are no nested blocks or shadowing: a
  `{ … }` block is a grouping, not a scope. At any line a register has at most one declared alias.
  Today's raw aliases (`d0w`, `a0`, …) stay legal everywhere and are not declarations; an alias
  declaration and its register's raw aliases may coexist in a statement (the raw alias is the
  escape hatch, the declared name is the readable one).
- **An address register's type is 4 bytes** (`u32`, `s32`, a pointer); a 1/2-byte type at `aN` is a
  compile error (`an address register holds an address; declare a pointer or u32`).
- **Stack slots are `@ aN ± k` or `@ sp ± k`.** With a frame (`enter_frame(a6, -n)`, §5.5.4), the frame pointer is
  fixed for the function: EmuTOS's C frames have the first argument at `a6 + 8` and the next at
  `a6 + 10` (word) or `a6 + 12` (long), locals below it (`a6 - 2`, `a6 - 4`, …). The location is
  the variable's lowest address; the access uses `(d16,An)` at that displacement, and the zero
  displacement is written `a6 + 0` (never bare `a6`, which is `(An)`). **An `@ sp ± k` slot is
  entry-relative (#604):** `k` is the offset from the value `sp` has on the function's first
  instruction, and the compiler tracks the running stack-pointer offset statement by statement
  (a `push` of a long is −4, a word/byte push −2, a `pop`/`addq`/`lea` the same backwards, `movem`
  by its register count, `link`/`pea` −4, a call/trap/branch 0) and lowers a use of the name to
  `(k − delta, sp)` where delta is the current sp minus the entry sp. An instruction whose sp
  effect is not statically known (an `unlk`, a computed adjustment, a load into an address
  register) makes the offset unknown for the rest of the body, and a use of an sp-relative slot
  there is a named refusal at its line. An sp slot must sit at `sp + 4` or above (below that is
  the return-address frame). Prefer the frame in hand-written code when there is one.
- **The width of a register variable is its declared type**, not an alias: `u16 frame @ d4;` gives
  word encodings on `d4`, `u32 screen @ a0;` long encodings; the word forms of Addq/Adda/Movea are
  ordinary inferences from the declared width.
- **The flag letters are ordinary identifiers, not reserved words (#624).** The five condition-code
  bits are named `sr.c`, `sr.v`, `sr.z`, `sr.n`, `sr.x` wherever they are named — a flag placement
  (`out bool inside @ sr.c`), a flag write (`sr.c = 1;`) and a condition (`sr.cs`, `sr.z` = `sr.eq`,
  §5.5.5). The bare letters `x`, `n`, `c`, `v`, `z` are no longer registers or placements: a slot
  whose source parameter is called `x` is `u16 x @ sp + 4;` and reads as a variable. A bare flag
  letter in a placement is a parse error naming the `@ sr.c` spelling (`'c' is a bare flag letter`),
  and a bare letter used as an operand without a binding is the named refusal `'x' is a flag, not an
  operand` (pointing at `sr.x`).
- **A byte view inside a parameter is `<param>_b<k>` (#624).** A local declaration whose offset lies
  strictly inside a stack parameter's slot is a byte view of that parameter: it is named after the
  parameter and the byte index `k` inside it (`addr_b1` at `sp + 5`, `addr_b2` at `sp + 6`,
  `addr_b3` at `sp + 7` for `u32 addr @ sp + 4`; `ch_b1` at `sp + 7` for `u16 ch @ sp + 6`), binds
  at its own offset and width, and the parameter itself is declared in the head at its own offset
  and width (`void _set_dma_addr(in u32 addr @ sp + 4)` with `u8 addr_b1 @ sp + 5;` …). A 1-byte
  parameter is passed in a 2-byte promoted slot, so its view range is 2 bytes: `u8 b @ sp + 4`
  views its high byte as `b_b1 @ sp + 5`. A name `<param>_b<k>` anywhere else — wrong offset,
  past the parameter's bytes, `k` = 0 — is a compile error naming the parameter and its bytes
  (`'addr_b2' is a byte view of parameter 'addr' but does not fit its bytes (sp + 4 + 4)`). A local
  with any other name may still reuse a parameter's storage (the tail-call slot of #614), and an
  access strictly inside a parameter named at its own width stays raw.
- The machine objects (`d0l … d7l`, `d0w … d7w`, `d0b … d7b`, `a0 … a6`, `sp`, `sr`, `ccr`) remain
  declared by the notation and never stored; the status register is written and read through the
  comparison, condition and flag statements of §5.5.5 (`sr.c = 1;`, a condition `sr.cs`, a flag
  output `@ sr.c`), and the existing `move_to_sr`/`move_to_ccr`/`andi`/`ori` intrinsics stay for a
  whole-register move or a multi-bit mask.


#### 5.5.4 Frame and stack: `enter_frame`, `leave_frame`, `push`, `pop`

The prologue and epilogue as one statement per instruction:

| v2 spelling | instruction (row) | today |
|---|---|---|
| `enter_frame(a6, -4);` | `link a6,#-4` (`Link \| — \| An`) | `link(a6, -4);` |
| `leave_frame(a6);` | `unlk a6` (`Unlk \| — \| An`) | `unlk(a6);` |
| `push(a2);` | `move.l a2,-(sp)` (`Move \| l \| An, -(An)`) | `*(u32*)(--sp) = a2;` |
| `pop(a2);` | `movea.l (sp)+,a2` (`Movea \| l \| (An)+, An`) | `a2 = *(u32*)(sp++);` |

- **What `link(a6, -4)` means.** The 68000's LINK instruction is three effects in one instruction:
  it pushes the address register as a longword onto the stack (`--sp; *(u32*)sp = An`), sets the
  register to the new stack pointer (`An = sp`), and adds the displacement to `sp`
  (`sp += -4`, reserving 4 bytes of locals below the saved frame pointer). A C frame therefore has
  arguments above the saved pointer (`a6 + 8`, then `a6 + 10` for a word or `a6 + 12` for a long)
  and locals below it (`a6 - 2`, `a6 - 4`, …). `unlk a6` is the exact inverse: `sp = a6`, then pop
  `a6`. `enter_frame(An, d)` and `leave_frame(An)` state both effects and keep the sign of `d`
  (`enter_frame(a6, -0x18);` is the 24-byte frame `link a6,#-24` in EmuTOS); the table's `Link`
  and `Unlk` rows are unchanged.
- **`push(x)` / `pop(x)`** spell the `-(sp)` store and the `(sp)+` load the frames are made of. The
  operand's width comes from its declaration or its typed alias: `push(a2)` is long (an address
  register is 4 bytes), `push(d2l)` long, `push(d0w)` word, `push(d0b)` byte; `pop(x)` mirrors on
  the destination (`pop(a2)` is `movea.l (sp)+,a2`, `pop(d0w)` is `move.w (sp)+,d0`). A memory
  source works too: `push(*(u32*)(a6 + 8))` is `move.l 8(a6),-(sp)`. The form is for the stack
  pointer only; `-(a0)` / `(a0)+` on another register stays `*(u32*)(--a0)` / `*(u32*)(a0++)`.
- **`movem` is not push/pop**: it moves a listed register set in one instruction and the 68000
  reverses the register mask for the predecrement form, so the mask stays the intrinsic
  `movem_l_from(mask, ea)` / `movem_l_to(mask, ea)` (`movem_l_from(3, *(u32*)(--sp));` is
  `movem.l d0/d1,-(sp)` in `player_die`; the listing's `d0/d1` names the set).


#### 5.5.5 Comparisons, conditions, branches, labels

Every decision the 68000 takes goes through the status register, and each statement below is one
instruction: a comparison writes the condition part of SR (N, Z, V, C; X is untouched), a branch or
a set-on-condition reads a condition of SR. The register is not a variable: it is written by
`sr = …` comparison statements or the single-flag assignments, and read as `sr.<condition>`.

**Comparison statements — writing the condition part of SR.**

| v2 | instruction (row) | today |
|---|---|---|
| `sr = index > 3;` (`u16 index`) | `cmpi.w #$0003,index` (`Cmpi \| w \| #imm, (xxx).l`) | `cmpi_w(3, *(u16*)0x…);` |
| `sr = d2w >= 0xE8;` | `cmpi.w #$00E8,d2` (`Cmpi \| w \| #imm, Dn`) | `cmp_w(0xE8, d2w);` |
| `sr = x > y;` (`x @ d0`, `y @ d1`, `u16`) | `cmp.w d1,d0` (`Cmp \| w \| Dn, Dn`) | `cmp_w(d1w, d0w);` |
| `sr = x > entity->rect_x1;` | `cmp.w 60(a0),d0` (`Cmp \| w \| (d16,An), Dn`) | `cmp_w(*(u16*)(a0 + 0x3C), d0w);` |
| `sr = a0 >= a1;` | `cmpa.l a1,a0` (`Cmpa \| l \| An, An`) | `cmpa_l(a1, a0);` |
| `sr = test(game_over_flag);` | `tst.b $0003DB04` (`Tst \| b \| (xxx).l`) | `tst_b(*(u8*)0x0003DB04);` |

- `sr = <left> <relation> <right>;` with `<relation>` one of `== != < <= > >=`. **The left operand
  is the destination** the 68000 subtracts the source from: the left is a data register, or an
  address register (`Cmpa`, word or long), or — only when the right is a constant — a memory
  location (`Cmpi`); the right is the source: a constant (untyped or typed literal → `Cmpi`), a
  register or a memory location (`Cmp`). A constant on the left is a compile error: write the
  relation mirrored with the constant on the right (`sr = index > 3;`, never `3 < index`).
  The relation states the comparison the branch will test; the 68000 encodes one `Cmp`/`Cmpi`
  instruction for all six, so the compiler lowers width and modes only and never checks the
  relation against the branch (it lowers to nothing — one spelling, one lowering, §5.5.1).
- **Width**: the §5.5.1 width rule; a comparison with one untyped constant takes the other side's
  width (`index > 3` with `u16 index` is `cmpi.w #$0003,index`); two bare registers with no
  declaration are the width error (`write 'd0w > d1w' or declare them`); `An` destinations are
  `cmpa.w` / `cmpa.l` (a word source sign-extends on the 68000, as the `Cmpa | w` rows encode it).
- `sr = test(a);` is `tst` on the operand's width (`Tst` rows; no immediate, no `An` operand).
  `cmpm` (two post-increment memory operands) stays the intrinsic `cmpm_b/w/l(…)`.

**Conditions — reading SR.** A condition is `sr.<cc>`, where `<cc>` is one of the 68000 condition
codes the decoder already names (`Conditions.Names` in `Model.cs`):

| written | means | written | means |
|---|---|---|---|
| `sr.eq` (also `sr.z`) | zero set | `sr.ne` | zero clear |
| `sr.cs` (also `sr.c`) | carry set | `sr.cc` | carry clear |
| `sr.mi` (also `sr.n`) | negative | `sr.pl` | positive |
| `sr.vs` (also `sr.v`) | overflow set | `sr.vc` | overflow clear |
| `sr.hi` / `sr.ls` | unsigned > / ≤ | `sr.ge` / `sr.lt` | signed ≥ / < |
| `sr.gt` / `sr.le` | signed > / ≤ | `sr.t` / `sr.f` | always / never |

`sr.z`, `sr.n`, `sr.c`, `sr.v` are the flag names and equal `eq`, `mi`, `cs`, `vs`; the composite
conditions are the hardware's own (`ge` is `n == v`, not a single flag). There is no `sr.x`
condition (no branch tests X) and no `!` operator: a negated condition is its complement name
(`sr.ne`, `sr.cc`, `sr.ge`, …). A condition is not an expression operand; it appears only where
below.

**Branch statements — reading SR.** One branch instruction, sizes as in today's table (`Bcc`,
`Bra`, `Dbcc` rows):

| v2 | instruction | today |
|---|---|---|
| `goto L;` | `bra.w L` | `bra_w(L_…);` |
| `goto.s L;` | `bra.s L` | `bra_s(L_…);` |
| `if (sr.ge) goto L;` | `bge.w L` | `bge_w(L_…);` |
| `if (sr.ge) goto.s L;` | `bge.s L` | `bge_s(L_…);` |
| `dbranch(d0w, sr.f, loop);` | `dbf d0,$…` | `dbf(d0w, L_…);` |
| `dbranch(d0w, sr.eq, loop);` | `dbeq d0,$…` | `dbeq(d0w, L_…);` |

- `if (sr.<cc>) goto L;` is the word-form branch (`bcc.w`); `goto.s L;` / `if (sr.cc) goto.s L;`
  select the short form (`bcc.s`). The form is explicit because the round trip keeps the original's
  choice: the decompiler emits `.s` for a one-byte displacement, as it does today. A branch target
  is a label name.
- `dbranch(dn, sr.<cc>, L);` is the `Dbcc` family: the instruction tests the condition and
  decrements the data register — if the condition holds it falls through, otherwise it decrements
  `dn` and branches to `L` unless the decremented value is -1. `sr.f` is the counted loop
  `dbf dn,L` (`dbranch(d0w, sr.f, loop)`); the old `dbcc(dn, L)` / `dbf(dn, L)` intrinsics stay
  accepted. `dn` is a 16-bit register alias (`d0w` or a declared word variable).
- **Set on condition**: `byte = sr.<cc>;` where `byte` is a one-byte target (a `u8` variable or a
  byte register) sets it to `0xFF` if the condition holds and `0x00` otherwise — the `Scc` rows
  (`d0b = sr.eq;` → `seq.b d0`; `flag = sr.cs;` → `scs.b $…`).
- **Setting a flag**: `sr.<flag> = 1;` sets one of the five flags `sr.c`, `sr.v`, `sr.z`, `sr.n`,
  `sr.x` with
  `ori.w #(1<<bit),ccr`, and `sr.<flag> = 0;` clears it with `andi.w #$FF ^ (1<<bit),ccr` — the
  `Ori | w | #imm, CCR` / `Andi | w | #imm, CCR` rows (C bit 0, V bit 1, Z bit 2, N bit 3, X bit
  4); one flag per statement (`sr.c = 1;` → `ori.w #$0001,ccr`, `sr.c = 0;` → `andi.w #$00FE,ccr`).
  A multi-bit mask, a whole CCR write or a whole SR move stays the intrinsic (`andi_w(0xEE, ccr)`,
  `move_to_ccr(v)`, `move_to_sr(v)`, `ori_w(0x0700, sr)`), and so does an arithmetic instruction's
  own flag side effect (`d0 -= d1;` writes SR exactly as the machine does; the next `if (sr.…)`
  reads it). A comparison writes the whole condition part of SR, not one flag, so the owner's form
  `sr.z = index > 3` is written `sr = index > 3;` and read back as `if (sr.z) goto …` or
  `if (sr.gt) goto …`; `sr.z = 0;` is the flag clear named above.
- **Labels.** A label is a name at an address and is not a statement (it emits no bytes):
  - `name:` on its own line marks the address of the **next statement** (whose end-of-line comment
    carries that address); the existing `L_0003E42A:` form is the same thing with a generated
    name. A branch's target is that name: `goto.s player_x_on_screen;`.
  - `label name @ 0xADDR;` at top level names an address that is not a following statement (a
    dispatch or jump-table target, a number the old notation branched to directly).
  - Names are the model's: lower-case identifiers derived from what the target is for
    (`player_x_on_screen`, `scroll_row_loop`), unique in the function; the `name:` form is
    function-scoped, the top-level `label` form is global. Renaming is free (the round trip checks
    the address, not the name). A label sits at column 0 like today's; the next statement keeps
    its own end-of-line comment, so the address is anchored where it always was.
  - Readers that name the old shape and change in #553: `Decompiler.cs:290` (`"L_" + Hex8`),
    `:308` (`DeclareName`), `:423` (label lines), `:1484` (a `L_xxxxxxxx` name → address),
    `:2041` (`BranchTarget`), `Lowerer.BranchTarget` (a label name), and `CheckReverseC.cs:352`
    (the fixture's label scan) / `:558` (the rename row); `excerpt` copies the block verbatim.

Worked block — `player_die` at 0x0003E41E (the listing stays at the end of the line, §5.5.11):

```c
  sr = entities[1].x >= 0x80w;  // 0x0003E41E  cmpi.w #$0080,$0003C33E
  if (sr.ge) goto.s player_x_on_screen;  // 0x0003E426  bge.s $0003E42A
  rts();  // 0x0003E428  rts
player_x_on_screen:
  neg_w(entities[1].state);  // 0x0003E42A  neg.w $0003C33C
  rts();  // 0x0003E430  rts
```

and the counted loop of `blit_strip_to_both_pages` (0x000367EE):

```c
scroll_row_loop:
  move_l(*(u32*)a0, *(u32*)(a1++));  // 0x000367EE  move.l (a0),(a1)+
  move_l(*(u32*)(a0++), *(u32*)(a2++));  // 0x000367F0  move.l (a0)+,(a2)+
  dbranch(d0w, sr.f, scroll_row_loop);  // 0x000367F2  dbf d0,$000367EE
```


#### 5.5.6 Function declarations: outputs, inputs, uses, TBD

```
u16 _valid_drive() @ 0x00E35624 {
void sound_play() uses(sound_channel_table, sound_booking, sound_replay_flag, sound_engine_mode, sound_engine_state, sound_effects) @ 0x000368BA {
void rect_contains_point(out bool inside @ sr.c) @ 0x0003F572 {
void _send_ide_command(inout u16 command @ a6 + 8, inout u32 buffer @ a6 + 0x0A) @ 0x00E07D18 {
```

A head is `result-type name(parameters [uses(names)]) @ 0xADDR {`, on one line (the excerpt's head
pattern is one line, §5.5.11). Rules:

- **A parameter is `[mode] Type name @ location`**, `mode` one of:
  - **`out`** — the function writes that location and does not read it (a write-only output).
    **Mandatory**: part of the signature, emitted by the decompiler.
  - **`inout`** — the function reads and writes it (a by-reference argument, a caller's variable
    the function updates). **Mandatory**: emitted too. Worked case: EmuTOS `_send_ide_command`
    (`0x00E07D18`) reads `8(a6)` into `d3w` and `10(a6)` into `a3`, writes both back
    (`0x00E081BC`, `0x00E081C0`) before returning.
  - **`in`** — read-only input. The `in` keyword is the default and may be omitted
    (`u16 drive @ a6 + 8` is an input). **Optional, and omitted during decompilation**: an input
    is read at its use site (the raw register, or a local declaration one line before its first
    use, §5.5.7); the emitter lists `out` and `inout` parameters in the head, and one read-only
    `in` parameter — the source parameter whose bytes are viewed by `<param>_b<k>` slots (#624,
    §5.5.3). Written by hand, an `in` parameter names the location for the whole function exactly
    as a local does.
  `location` is any placement form above — a register (`@ d0`), a stack slot (`@ a6 + 8`), a memory
  address (`@ 0x0003C33E`) — and the type's size must agree with it (an explicit alias `@ d0b` is
  accepted when it agrees); a register parameter is normally written bare. A location has at most
  one binding in a function: a parameter and a local declaration of the same location collide
  (compile error).
- **Result**: a non-`void` result type `T` is exactly the output named `result` in `d0` at width
  `|T|` (the 68000 C ABI: word in `d0`, long in `d0`); any other output — another register, memory,
  a stack slot, a flag — is an `out` (or `inout`) parameter and the header is `void`. A flag
  output is `out bool name @ sr.c` (or `@ sr.z`, `@ sr.v`, `@ sr.n`, `@ sr.x`): declared for the signature and set
  by the body's own instructions (`sr.c = 1;` / `sr.c = 0;` or the intrinsics), never assigned
  like a variable. Inside the body an `out` register parameter is its register's alias.
- **`uses(...)`** names what the function reads or writes beyond the declared parameters: global
  variables, tables, constants, and the registers it clobbers or preserves (callees are in its body
  as `jsr` / `bsr_w` statements). The compiler resolves every name (an unknown name is a compile
  error) and ignores the clause for lowering. Optional; absent means "not listed yet".
- **`TBD`** is the placeholder for parameters not yet discovered:
  `void player_update_handler(TBD) @ 0x0003DC32` compiles the body exactly as today (raw
  registers, nothing checked against a signature), and `TBD` may end a partial list.
  `void f(void)` and `void f()` mean *no parameters*; `TBD` means *unknown*. `TBD` is reserved.
- **A signature never changes a lowered word.** Calls stay `jsr(name)` / `bsr_w(name)` statements
  and argument setup stays separate statements; the setup uses the width rule (`d0 = 0x13w;` for a
  word parameter, `d1 = 1b;` for a byte). The compiler checks the signature itself (one location per
  parameter, sizes agree, stack slots inside the frame, flags exist) and does not dataflow-check
  the caller's setup statements.
- Signatures from the two projects, as the decompiler emits them (outputs only) and as a hand can
  enrich them:
  - `u16 _valid_drive() @ 0x00E35624` — EmuTOS: the word argument at `a6 + 8` is read-only
    (`in u16 drive @ a6 + 8` written by hand, or a local `u16 drive @ a6 + 8;` at first use);
    result word in `d0`.
  - A **frameless** function (#604): EmuTOS 1.4 was compiled without frame pointers, so an
    argument read off `sp` after pushes is named at its entry-relative slot —
    `void _mfpint(inout u16 arg_04 @ sp + 4) uses(…) @ 0x00E0A19E` with the read-only
    `u32 arg_06 @ sp + 6;` declared at its first use (`d3 = arg_06;` lowers to `14(sp)` after
    two long pushes). 94 EmuTOS heads carry 140 `out`/`inout` stack parameters (head params), 23
    heads carry a read-only `in` parameter (25 `in` parameters, 27 `<param>_b<k>` byte views), and
    1 903 read-only argument slots are named (1 788 source-named — including the 32 flag-named
    locals, 27 byte views of #624 and 7 of the sixth sitting — and 115 keep `arg_XX`); the remaining 557 raw `(sp + 0x…)`
    accesses are slots after an unknown sp change, inside the 4-byte return-address frame, or at a
    slot whose access width clashes with a named parameter.
  - `void sound_play() uses(sound_channel_table, sound_booking, sound_replay_flag, sound_engine_mode,
    sound_engine_state, sound_effects) @ 0x000368BA` — the booking id is read in `d0b` and the
    replay flag in `d1b` (inputs: omitted), no output; the `uses` names are the SoundTracker cells
    of `Assets/SoundTracker.cs` (`EngineMode` 0x36BEE, `ReplayFlag` 0x36BF0, `Booking` 0x36BF1, …)
    and the two tables it reads.
  - `void rect_contains_point(out bool inside @ sr.c) @ 0x0003F572` — the result is the carry flag
    (`sr.c = 1;` / `sr.c = 0;` at the exits); the inputs `entity @ a0`, `x @ d0`, `y @ d1` are
    omitted.
  - `void _send_ide_command(inout u16 command @ a6 + 8, inout u32 buffer @ a6 + 0x0A) @ 0x00E07D18`
    — both stack arguments are read and written back (EmuTOS).
  - `void player_update_handler(TBD) @ 0x0003DC32` — the dispatcher passes the entity in `a0` and
    preserves it, but the body reads only globals (no register input, no result); `TBD` until the
    naming pass writes its `uses(...)`.

#### 5.5.7 Function-local declarations in the statement stream

A declaration may sit among a function's statements, one line before its first use (statements
elided below; the instruction listing stays at the end of the line, §5.5.11):

```c
u16 _valid_drive() @ 0x00E35624 {
  enter_frame(a6, -4);  // 0x00E35624  link a6,#-4
  push(a2);  // 0x00E35628  move.l a2,-(sp)
  push(d2l);  // 0x00E3562A  move.l d2,-(sp)
  u16 drive @ a6 + 8;           // the read-only argument at a6+8, declared where it is read
  u8 info[2] @ a6 - 2;          // the local buffer at a6-2..a6-1
  d0 = drive;                   // 0x00E3562C  move.w 8(a6),d0
  d2b = d0b;                    // 0x00E35630  move.b d0,d2
  ...
  info[0] = d0b;                // 0x00E35638  move.b d0,-2(a6)
  clr_b(info[1]);               // 0x00E3563C  clr.b -1(a6)
  ...
}
```

- The declaration is a binding, not a statement: **no bytes, no `StatementLayout` row, no
  `DataRegion`**; the layout pass skips it. It may sit anywhere a statement may; its scope runs to
  the end of the function (no nested scopes, §5.5.3).
- **Line numbering**: a statement's `Line` is the line of its own statement in `statements.c`;
  declaration lines shift source lines like any added line, so layout line numbers are not
  consecutive. The round-trip report's `line` names the statement's own line, never a declaration's;
  `fileOffset` stays the byte offset in the rebuilt PRG. `EmutosProject`'s address ↔ line index
  stays a bijection over statements only.
- **Census**: `Census.Statements` / `Census.Instructions` count statements and instructions;
  declarations add neither. `CheckReverseC` counts statement lines by the end-of-line marker
  `"  // 0x"`, which the listing comment keeps (§5.5.11), so the two counters
  (`CheckReverseC.cs:436`, `:1028`) stay; only the statement text they count changes.
- **Register-alias locals (#595)**: a data register used at one width only in the function is
  declared `u8|u16|u32 reg_dN @ dN;` before its first mention and every mention spells the name
  (`reg_dN`, beside the stack slots' `local_<offset>`); a register at two widths or with a named
  lowering the compiler refuses stays raw.
- **Excerpt**: `GuideCitations.Excerpt` copies the function block verbatim from the head to the
  closing brace at column 0 — local declarations, the end-of-line listings and any comment line
  above a statement are therefore visible in the book exactly as in the file; the quoter needs only the head-pattern
  widening for parameters and `uses(...)` (§5.5.11), never a re-render.


#### 5.5.8 Structs: packed types, typed pointers, placement

Today's `struct Name { T field; T field[n]; … };` stays: packed, alignment 1, offsets in declaration
order, size = sum of field sizes (arrays multiply), no padding inserted. New in v2:

- **A packed struct may be placed and may be an element of a placed data array** (`struct Entity
  entities[...] @ 0x0003C2EE;`): extent = count × sizeof(struct); a spelled initialiser nests
  `{ … }` per element; a view covers the bytes otherwise (§5.5.10).
- **Typed pointer access**: `p->f` (with `p` a `struct Name*` in a register, on the stack, or a
  placed pointer variable) lowers to `*(F*)(p + offset(f))` with the field's type; `s.f` on a placed
  struct lowers to the field's absolute address. Offset 0 is `(An)`; a nonzero offset in signed
  16 bits is `(d16,An)`; an offset out of range is a compile error. The access width must equal the
  field's type (the §5.5.1 width error); a field no field covers is a compile error at the
  statement (`field 'foo' is not in 'struct Entity'`). A wrong layout is therefore caught at its
  first access, and a wrong extent by the coverage check.
- **Typed pointer fields**: a field may be `T*` for any type — `u8* map`, `Exit* exits`,
  `SpawnRecord* objects`, `SubScreen* next`, `u8* mission_text`, `u8* script`, `u8* frame`,
  `SpawnRecord* spawn`, `u32* anim_list`. A pointer field is 4 bytes and has the extent and
  offsets of `u32`, so the declared layout does not move; struct names are resolved over the whole
  unit, so a pointer may name a struct declared later (or below). Dereferencing through a pointer
  field is `sub->exits[i]` / `sub->exits->side`, with the same width and offset rules; a pointer
  that may hold the terminator value `0xFFFFFFFF` keeps that comment (`Exit.next`): the
  terminator is a `u32` bit pattern.
- `s.f` uses the absolute mode of its address: `(xxx).w` when the address sign-extends from 16
  bits, `(xxx).l` otherwise; `abs_l(v)` forces the long form.
- **A struct over part of a blob** is one named piece owning its extent; the leftover stays with the
  residue declaration (§5.5.10). The 0x4C-byte entity record at `0x3C2EE` is the worked case; the
  fields named are the ones the excerpts read, the `pad_*` fields are the offsets not yet named
  (#556 names them):

```c
struct Entity {
  u16 type;          // +0x00  0 free, 1.. entity_dispatch_draw handler index
  u16 state;         // +0x02  0xFF at init
  u16 x;             // +0x04  screen x (dispatch_draw bounds 0xFFF8..0xF0)
  u16 y;             // +0x06  screen y (0..0x142)
  u16 field_08;      // +0x08  0x0100 at init
  u8  pad_0a;        // +0x0A
  u8  pad_0b;        // +0x0B
  u16 field_0c;      // +0x0C  copied from the spawn position
  u16 field_0e;      // +0x0E  copied from the spawn position; scroll delta added in dispatch_draw
  u16 width;         // +0x10  copied from the type record (+2)
  u16 height;        // +0x12  copied from the type record (+4)
  u16 field_14;      // +0x14  dispatch_draw defaults 0 to 0x15
  u16 page0_flags;   // +0x16  dispatch_draw / entity_deactivate bits
  u8  pad_18[4];     // +0x18..0x1B
  u16 page1_flags;   // +0x1C
  u8  pad_1e[4];     // +0x1E..0x21
  u8* frame;         // +0x22  current animation frame pointer
  SpawnRecord* spawn; // +0x26  the spawn record that created it
  u16 field_2a;      // +0x2A
  u16 field_2c;      // +0x2C
  u16 field_2e;      // +0x2E
  u16 field_30;      // +0x30
  u32* anim_list;    // +0x32  pointer to the until-terminated list of frame addresses
  u32 handler_arg;   // +0x36  copied from the type record (+0x0A)
  u16 field_3a;      // +0x3A
  u16 rect_x1;       // +0x3C  rect_contains_point / player_hit_test box
  u16 rect_y1;       // +0x3E
  u16 rect_x2;       // +0x40
  u16 rect_y2;       // +0x42
  u16 type_word;     // +0x44  copied from the type record (+0)
  u8  flags;         // +0x46  copied from the spawn record (+3); bit 0 = mark_object_hit
  u8  pad_47;        // +0x47
  u8  pad_48;        // +0x48
  u8  pad_49;        // +0x49
  u8  field_4a;      // +0x4A  copied from the spawn record (+5)
  u8  pad_4b;        // +0x4B
};                   // 0x4C = 76 bytes
struct Entity entities[until 0xFFFFw] @ 0x0003C2EE;  // 13 × 76 + 2 = 990 bytes → 0x3C6CC
```

The record tables #556 needs next, packed with unaligned fields (offsets 2, 6, 0x0A and 0x0E are not
4-byte aligned — the compiler must not pad):

```c
struct SubScreen {
  u16 tileset;       // +0x00  0 = tiles_level_a, 1 = tiles_level_b (level_setup)
  u8* map;           // +0x02  pointer into level_maps (e.g. 0x00012C0A)
  Exit* exits;       // +0x06  the until-terminated exit table
  SpawnRecord* objects; // +0x0A  the until-terminated spawn list
};                   // 14 bytes
struct SubScreen level_sub_screens[47] @ 0x0003920C;   // 47 × 14 = 658 bytes → 0x3949E

struct Exit {
  u16 side;       // +0x00  0/1 edge the player leaves by; 0x00FF terminates
  u16 x;          // +0x02  trigger x in map coordinates
  SubScreen* next; // +0x04 next SubScreen record, or 0xFFFFFFFF = level complete
  u16 entry_x;    // +0x08  scroll on entry = x - entry_x (check_level_exit)
};                // 10 bytes
struct Exit exits_0[until 0x00FFw] @ 0x0003949E;    // 2 × 10 + 2 = 22 bytes → 0x394B4

struct LevelDef {
  u8* mission_text;   // +0x00  pointer into mission_text (level_briefing's a0)
  u16 player_x;       // +0x04
  u16 player_y;       // +0x06
  u16 scroll_x;       // +0x08
  SubScreen* sub_screen; // +0x0A  first SubScreen record
  u16 banner_first;   // +0x0E  first of six glyph indices drawn on the briefing (d0 -> d2)
  u8* script;         // +0x10  level script block (level_briefing's a4)
};                    // 20 bytes
struct LevelDef level_defs[5] @ 0x0003D10E;            // 5 × 20 = 100 bytes → 0x3D172
u16 current_level @ 0x0003D172;                        // then 0x3D174
```

Statements over the struct (the field offsets pick the mode; each lowers to the row named):

| v2 | today | lowered |
|---|---|---|
| `sr = x > entity->rect_x1;` (in `rect_contains_point`, `x @ d0`) | `cmp_w(*(u16*)(a0 + 0x3C), d0w);` | `cmp.w 60(a0),d0` (`Cmp \| w \| (d16,An), Dn`) |
| `d1w = entity->width;` | `d1w = *(u16*)(a0 + 0x10);` | `move.w 16(a0),d1` (`Move \| w \| (d16,An), Dn`) |
| `d2w = entity->height;` | `d2w = *(u16*)(a0 + 0x12);` | `move.w 18(a0),d2` (`Move \| w \| (d16,An), Dn`) |
| `entities[1].state = 3w;` | `*(u16*)0x0003C33C = 3;` | `move.w #$0003,$0003C33C` (`Move \| w \| #imm, (xxx).l`) |
| `move_l(player_anim_idle[0], entities[1].frame);` | `move_l(*(u32*)0x00038782, *(u32*)0x0003C35C);` | `move.l $00038782,$0003C35C` (`Move \| l \| (xxx).l, (xxx).l`, intrinsic) |


#### 5.5.9 Arrays: an explicit length and `until`

Two forms; both declare the byte extent the coverage check owns.

1. **Explicit length `T name[count]`** — today's form, unchanged: `count` is the number of
   **elements**, extent `count × sizeof(T)`; a spelled initialiser has exactly `count` elements.
   `u8 d_0000CC0A[170960]` is 170 960 bytes; a word array counts words; a struct array multiplies
   `sizeof(struct)` (v2 lifts today's refusal of struct elements in a placed data array — `DataBytes`
   today requires a scalar or pointer element). No multi-dimensional arrays are added: a row-shaped
   table is a struct with an array field or a flat array with computed offsets.
2. **Terminator-bounded `T name[until S]`** (the list runs up to and including the terminator
   `S`), where `S` is a **typed literal** (`0xFFb`,
   `0x00FFw`, `0xFFFFw`, `0xFFFFFFFFl`) whose suffix states the terminator's width. The compiler
   scans from the declaration's address (a view) or from the first initialiser item at **element
   stride** (`sizeof(T)`), compares the element's first `|S|` bytes with `S`, and **the extent ends
   immediately after the matching `|S|`-byte field**. No match before the end of the image (or of
   the initialiser) is a compile error naming the address and the terminator. The terminator is never
   written by the compiler: it must be in the image or the spelled initialiser (the visible
   terminator). A terminator narrower than its element is the record case: the terminator is the
   first field of the next record slot and the piece that follows starts right after it.

Worked cases, measured on the game's image:

| declaration | element / stride | terminator in the image | extent |
|---|---|---|---|
| `u32 player_anim_idle[until 0xFFFFFFFFl] @ 0x00038782;` | u32, 4 | `0xFFFFFFFF` at 0x38786 | 8 bytes → 0x3878A (next list) |
| `struct Exit exits_0[until 0x00FFw] @ 0x0003949E;` | Exit 10 | word `0x00FF` at 0x394B2 | 2×10 + 2 = 22 → 0x394B4 (next table) |
| `struct Entity entities[until 0xFFFFw] @ 0x0003C2EE;` | Entity 0x4C | word `0xFFFF` at 0x3C6CA | 13×0x4C + 2 = 990 → 0x3C6CC (handler table) |
| `u8 name_entry_prompt[until 0xFFb] @ 0x0003AB38;` | u8, 1 | `0xFF` at 0x3AB4E | 23 bytes → 0x3AB4F |
| `u8 level_name_0[until 0xFFb] @ 0x0003B444;` | u8, 1 | `0xFF` at 0x3B45D | 26 bytes (the first of four 26-byte strings) |

And the form to choose when the terminator is padded to the element stride: the game's 47 spawn
lists are 6-byte records terminated by a full record (`00 FF 00 00 00 00` — the word the scan tests
plus four zero bytes). `[until 0x00FFw]` would end after the 2-byte word and leave 4 bytes to a
residue declaration, so the explicit count is the right form there: `struct SpawnRecord spawns_0[5] @
0x00039DD0;` = 30 bytes (4 records + the terminator record), covering 0x39DD0..0x39DEE. The 47 exit
tables are the opposite case: each ends on its 2-byte `0x00FF` word and the next table starts 2
bytes later, so the terminator form names them exactly (106 records + 47 terminators = 1 154 bytes,
contiguous 0x3949E..0x39920).

```c
struct SpawnRecord {   // 6 bytes, packed
  u16 world_x;   // +0  world-x bucket (spawn_object masks 0xFFF8 before comparing d1w)
  u8  type;      // +2  object type; bit 7 = already spawned; < 0x10 selects pool A, else pool B
  u8  flags;     // +3  bit 1 = the player slot, bit 2 = ...
  u8  pos_x;     // +4  position byte, low three bits added to the bucket (init_object_from_type)
  u8  pos_y;     // +5  position byte
};
```


#### 5.5.10 Splitting a blob: named pieces, extent, residue

The constraint is the compiler's own coverage check in `CompileCore`: after the statements and the
data pieces are placed, **every byte of TEXT and DATA must be covered exactly once** — `Place`
throws `data '…' overlaps … at address 0x…` (naming both owners and the first byte) or `no
statement or data declaration covers address 0x…`. V2 keeps the rule and makes the declarations the
partition:

- every placed declaration — scalar, struct, array, view — owns `[address, address+length)`;
- **overlap** (two declarations, or a declaration under a statement) is a compile error naming both
  owners, the address and the length; **gap** is the existing compile error naming the address;
- **residue**: `u8 <name>[N] @ 0xADDR;` keeps bytes no named piece claims; one residue declaration
  per gap, named after its address (`data_residue_38C7E[1422] @ 0x00038C7E;`);
- **view vs spelled initialiser**: a placed declaration **without** `= …` is a **view** — the bytes
  at its extent are the image's bytes, copied from the manifest's original (TEXT+DATA for a PRG,
  the whole image for a ROM; the same bytes the round trip compares against), and the coverage
  check counts the extent. A declaration with `= value` / `= { … }` **spells** the bytes; the
  compiler writes them and `compile --verify` reports the first difference if they disagree with
  the image. So a view is the concise named piece, an initialiser the documented value; use
  initialisers for values that are the point (palettes, small tables), views for graphics blobs.
  Cost for #552: the compiler's data path gains the view branch (extent from type/count/terminator,
  bytes from the manifest original) and `DataRegions` carries views as well as spelled pieces so a
  mismatch still names a region and its line; the round-trip gate itself does not change.

**Worked split 1 — the main blob.** `d_0000CC0A[170960] @ 0x0000CC0A` is 14 249 of the game's
17 452 declaration lines. Its end is `0x0000CC0A + 170960 = 0x000367DA` (where
`blit_strip_to_both_pages` starts), **not** the "0x00036AF4" the #551 brief names — 0x36AF4 is
`sound_channel_table` after the code run 0x367DA..0x36AF4 and is not this blob. Its ten pieces of
the store tile it byte for byte, with **no residue and no unnamed array**:

| declaration (view) | extent | bytes |
|---|---|---:|
| `u8 font_8x8[8192] @ 0x0000CC0A;` | 0xCC0A..0xEC0A | 8 192 (256 glyphs × 32) |
| `u8 tiles_level_a[8192] @ 0x0000EC0A;` | 0xEC0A..0x10C0A | 8 192 |
| `u8 tiles_level_b[8192] @ 0x00010C0A;` | 0x10C0A..0x12C0A | 8 192 |
| `u8 level_maps[8144] @ 0x00012C0A;` | 0x12C0A..0x14BDA | 8 144 (47 sub-screen maps) |
| `u8 macro_tile_table[4096] @ 0x00014BDA;` | 0x14BDA..0x15BDA | 4 096 (256 × 16) |
| `u8 title_logo_gfx[32768] @ 0x00015BDA;` | 0x15BDA..0x1DBDA | 32 768 (320×200 screen + 768 zero bytes) |
| `u8 entity_sprite_frames[86016] @ 0x0001DBDA;` | 0x1DBDA..0x32BDA | 86 016 (256 × 336) |
| `u8 name_entry_bg_gfx[5120] @ 0x00032BDA;` | 0x32BDA..0x33FDA | 5 120 |
| `u8 attract_bg_gfx[5120] @ 0x00033FDA;` | 0x33FDA..0x353DA | 5 120 |
| `u8 level_intro_bg_gfx[5120] @ 0x000353DA;` | 0x353DA..0x367DA | 5 120 |
| | | **170 960** |

**Worked split 2 — the SoundTracker table and the next blob, with a real residue.** The 254-byte
`sound_channel_table[254] @ 0x00036AF4` above hides the engine's cells; `TrackerLayout`'s offsets
(and the store's names) split it exactly: 232 + 12 + 4 + 6 = 254 bytes, ending at 0x36BF2.

```c
enum SoundCommand : u16 {     // the booking's command (SoundBooking +0)
  MUSIC = 0,
  EFFECT = 1,
  TIMER_EFFECT = 2,
};
enum SoundEngineMode : u8 {   // sound_engine_mode @ 0x00036BEE
  ENGINE_STOPPED = 0,
  ENGINE_MUSIC = 1,
  ENGINE_TIMER_EFFECT = 2,
  ENGINE_MUTED = 0xFF,
};
struct SoundBooking {    // 8 bytes, packed — the 29 × 8 channel table entry
  SoundCommand command;  // +0
  u16 param;             // +2  song number / effect index / timer lane
  u8* stream;            // +4  stream pointer (command TIMER_EFFECT only)
};
struct SoundBooking sound_channel_table[29] @ 0x00036AF4;   // 232 bytes → 0x36BDC
u16 sound_timer_table[6] @ 0x00036BDC;                      // 12 → 0x36BE8: 6 × (TACR, TADR)
u8* sound_timer_stream_ptr @ 0x00036BE8;                    // 4 → 0x36BEC
u8 sound_tacr @ 0x00036BEC;       u8 sound_tadr @ 0x00036BED;
SoundEngineMode sound_engine_mode @ 0x00036BEE;             // engine state
u8 sound_toggle @ 0x00036BEF;     u8 sound_replay_flag @ 0x00036BF0;
u8 sound_booking @ 0x00036BF1;                              // ends 0x36BF2
```

`d_0003730C[14326] @ 0x0003730C` (0x3730C..0x3AB02) is the next blob: the level tables and the
level/sprite records. Its partition leaves exactly one residue:

| declaration | extent | bytes |
|---|---|---:|
| `u16 sound_note_periods[84] @ 0x0003730C;` | 0x3730C..0x373B4 | 168 |
| `u8* sound_timer_psg_cell @ 0x000373B4;` | 0x373B4..0x373B8 | 4 (the timer ISR's stream-pointer cell) |
| `u8 sound_timer_psg_table[3072] @ 0x000373B8;` | 0x373B8..0x37FB8 | 3 072 (3 lanes × 1023) |
| `u8 sound_instruments[90] @ 0x00037FB8;` | 0x37FB8..0x38012 | 90 (9 × 10) |
| `u8 sound_effects[260] @ 0x00038012;` | 0x38012..0x38116 | 260 (20 × 13) |
| `u8 sound_note_streams[1032] @ 0x00038116;` | 0x38116..0x3851E | 1 032 |
| `u16 sound_song_table[27] @ 0x0003851E;` | 0x3851E..0x38554 | 54 (9 × 3 words) |
| `u8 sound_song_streams[408] @ 0x00038554;` | 0x38554..0x386EC | 408 |
| `u16 sound_note_offsets[51] @ 0x000386EC;` | 0x386EC..0x38752 | 102 |
| `u8 sound_volume_envelopes[48] @ 0x00038752;` | 0x38752..0x38782 | 48 (6 × 8) |
| the `until` animation lists (`u8* player_anim_idle[until 0xFFFFFFFFl]`, …) | 0x38782..0x38C7E | 1 276 |
| `u8 data_residue_38C7E[1422] @ 0x00038C7E;` | 0x38C7E..0x3920C | 1 422 (**the only residue**) |
| `struct SubScreen level_sub_screens[47] @ 0x0003920C;` | 0x3920C..0x3949E | 658 (47 × 14) |
| 47 `struct Exit exits_N[until 0x00FFw]` tables | 0x3949E..0x39920 | 1 154 (106 × 10 + 47 × 2) |
| `u8 object_type_defs[1200] @ 0x00039920;` | 0x39920..0x39DD0 | 1 200 (75 × 16) |
| 47 spawn lists `struct SpawnRecord spawns_N[count] @ …` | 0x39DD0..0x3AA12 | 3 138 |
| `u8 highscore_table[240] @ 0x0003AA12;` | 0x3AA12..0x3AB02 | 240 (8 × 30) |
| | | **14 326** |

**Worked split 3 — EmuTOS.** The v2 emitter partitions the ROM's 89 372 data bytes (1 276
functions, 52 868 statements): typed scalars where every access agrees on a width, `u8` views for
the unreferenced blobs, and — since #602 — the typed objects the ROM is known to carry
(`struct FontHead _fnt_st_6x6`, `_fnt_st_8x8`, `_fnt_st_8x16`; `u16 _off_6x6_table[258]` and
`u16 _off_8x8_table[258]`; `u8 _version[4]`), grounded in `EmutosRomData` from EmuTOS's own
sources; the same coverage check proves the partition, and `verify` / `check-emutos-reversible`
prove the bytes. Since #614 the same table also types the data the source names: `u16 bios_ent`
(12) and `u32 bios_vecs[12]`, `u16 xbios_ent` (142) and `u32 xbios_vecs[142]`, and the UK keyboard
record `struct KeyTbl _keytbl_uk @ 0x00E03F2E` (30 bytes) with its six tables (`_keytbl_uk_norm`,
`_shft`, `_caps` as `u8[128]`, three 1-byte alternates), so `_biostrap`/`_xbiostrap` read `lea(bios_vecs, a0)`
and `_get_keytbl` returns the record's address.

**Frameless functions name their parameters (#604).** The v2 emitter's argument-slot inference
(§5.5.6) used to name only `LINK`-framed functions; EmuTOS 1.4 is frameless (131 of 1 428 heads
contain `link`). The emitter now simulates the stack-pointer offset from the function entry
across the run (`Lowerer.StackDeltaChange`: push/pop/addq/subq/addi/subi/lea/pea/link/movem/……,
calls/traps/branches 0, `unlk` and computed adjusters unknown) and maps every `(d16,sp)` access
back to its entry-relative slot: `out`/`inout` parameters go in the head, read-only arguments
become `@ sp + k` locals at first use. The compiler (`Lowerer.StackDelta`, `AdvanceStackDelta`)
rebases a slot at entry offset k to `(k − delta, sp)` statement by statement, refuses a slot
overlapping the return-address frame (`sp + 0..3`) and refuses a use after an unknown sp change.
The EmuTOS project gained 72 frameless heads (125 `out`/`inout` parameters) and 1 638 read-only
argument locals; raw `(sp + 0x…)` accesses dropped 1 863 → 559; census tiers moved 25 535 → 25 594
(tier 1) and 28 501 → 28 442 (tier 2) with the statements, instructions and functions unchanged,
and `compile --verify` stays `equal: true`. `check-reversec` gains section 11 (five rows:
the delta rule, the compiler fixture, two refusals, the emitter fixture and the unknown-delta
fallback).

**EmuTOS's own names and constants (#614).** The stack slots the emitter has named since #604
were positional (`arg_04`, `arg_06`, …). Now they carry EmuTOS's own parameter names where the
source is unambiguous: `scripts/derive-emutos-source.py` reads the tracked 1.4 source tree,
finds each C function's signature (16-bit `int`, `WORD`/`UWORD` 16 bits, `LONG`/`ULONG`/pointers
32 bits, `char`/`UBYTE` promoted to a 2-byte slot) and writes `EmutosSourceNames.cs` — 854
functions, 1 377 parameters keyed by function address, entry-relative offset and width. In the
v2 emitter a slot takes a source name only when offset and width match (`TryParameter`), the row
is not a register, flag or global name, and the name is not already used in the function; 1 200 of
the 1 909 slot locals are renamed, the remaining 550 keep `arg_XX` (assembly entries, sub-word views of
a larger argument). The same generated table adds five domain enums and the constant uses they
unlock: `CookieTag` (19 `COOKIE_*` tags of `include/cookie.h`), `MachineId`, `VideoId`,
`MemoryValidityMagic` (the four magic numbers of `tosvars.ld`) and `Trap2Opcode` (the `0x73`/
`0xC8`/`0xC9` opcodes of `vdi/vdi_asm.S`, `aes/gemdosif.S`, `aes/gsx2.c`), all in the EmuTOS
declarations only (`EmutosRomData.Matches`). A candidate statement's long/word literals are
rewritten to those names (19 cookie tags, 7 magic numbers, 6 TRAP #2 opcodes, 3 MVID values) and
re-parsed and verified through the compiler's own lowering before the rewrite is kept, so the
round trip is unchanged. One unnamed entry is renamed from the source: `sub_00E1ECF8` is
`_aestrap` (`aes/gemdosif.S:222`), leaving 389 generated `sub_`/`run_` names. `check-machine-vocabulary`
grades the table against the source tree (four signatures read from the files, the cookie tag
and `struct keytbl`), the shipped project's declared types and uses, and the guide citations.

**The EmuTOS third pass (#618): the residue explained and shrunk.** Comparing the reversible C
with the tracked source showed why 1 200 slots had no source name: the signature reader skipped a
brace on the next line, typedef'd types (`RECNO`, `CLNO`, `AESPD`, function-pointer typedefs),
variadic parameters and implicit `int`; and it could not name a source parameter when the slot
also carried a tail call's different-width store. The reader now blanks `#` lines, walks balanced
parentheses, resolves typedefs and function-pointer returns, stops at `...`, and reads 914 C
functions (854 symbol-named + 25 static matches) into 1 577 parameter rows. In the emitter, a
source parameter's width wins when one offset sees several widths (`_disk_rw`'s `rw` and `count`:
the word parameter is named and the long tail-call store stays raw); an access inside a named
parameter's byte range is not declared as a second parameter (so `_disk_rw` lists three head
parameters and two locals instead of six parameters for what is really a tail call). 25 unnamed
static C functions were matched to their source by stack signature and the set of named functions
they call (`_flopcmd`, `_vkprintf`, `_gr_stilldn`, `_update_fcb`, `_just_draw`, `_menu_select`,
`_win_blt`, `_execute`, …) and carry their source names and parameters; `_MCH`/`_VDO` comparisons
at 17 more instruction addresses name `MCH_*`/`VDO_*` (20 references in all). At #618 EmuTOS had
1 359 named + 550 positional body slots (the 550 split 364 sub_, 62 assembly, 53 run_, 28
flag-named, 17 sub-word, 13 beyond-parameter, 13 other), 93 heads / 153 head parameters, 244
`sub_` + 145 `run_` generated names, 552 raw sp accesses; the census (instructions, statements, functions,
tiers, data/unknown bytes) does not move and `compile --verify` stays `equal: true`. The guide
gains a schema directory (`guide/schemas/`, 22 SVG diagrams of the structures and code paths,
embedded in the chapters) and `00-first-steps.md` remains the newcomer's entry. `check-machine-vocabulary`
gains the #618 row (counts, static names, `_disk_rw` signature, `MCH_`/`VDO_` references,
parameter rows) and the source agreement check reads `floppy.c` and `gemoblib.c` too.

**The EmuTOS fourth pass (#622): the continuations take their owner's name.** A run whose head is
not a function entry starts after a gap (an inline table or an unknown span) and is a continuation
of the function that branches into it. The emitter now derives that ownership from its own runs:
for every branch (`bcc`/`bra`/`bsr`/`dbcc`, or `jmp` to an absolute address) whose target lies in
another run, that run is referenced by the branching one; a non-entry run reachable backwards from
exactly one function entry — directly or through other continuations — is named `<owner>_cont` (a
second continuation of one function `<owner>_cont_2`). 143 of the 145 `run_` heads took their
owner's name (`_main_cont`, `meminit_cont`, `_settime_cont` …); 2 remain `run_` — shared tails
reached from more than one function (`run_00E0BEFE` from `_vt52_init`'s continuation and
`sub_00E0BE9E`, `run_00E1B476` from `_cur_replace`, `_linea_hide_mouse`, `_vdi_v_hide_c`,
`_vdi_v_locator`) — so no owner name is invented. `scripts/check-emutos-continuations.py` is the
witness over the project: it re-reads every `_cont` head's branch sites from the owner's body and
lists the shared tails, exiting 1 on any unowned continuation. The signature reader now also
follows the closing parenthesis of a function-pointer declarator
(`LONG (*lookup_builtin(WORD argc, char **argv))(WORD, char **)`, `cli/cmdint.c:168`), the last
unread C signature: 915 functions, 1 579 parameter rows, 1 361 named + 548 positional body slots
(the 548 split 364 sub_, 62 assembly, 53 continuation, 28 flag-named, 17 sub-word, 13
beyond-parameter, 11 other), 246 generated names (244 `sub_` + 2 `run_`). `check-machine-vocabulary`
gains the #622 row (continuations, the two shared tails, `_lookup_builtin`'s `argc`/`argv`).

**The EmuTOS fifth pass (#623): the static C functions and the strcpy copies take their names.**
The 244 remaining `sub_` heads were static C functions (no `.sym` row) or assembly-local entries.
The matcher compares the project's evidence with the tracked source tree: the entry-relative stack
slots the project observes (offset and width, a promoted `char`/`UBYTE` parameter at the low byte of
its 2-byte slot), the functions the body calls (transitively through same-file statics the compiler
inlined and through the function-like source macros), the data symbols the body reads (from the
absolute low-RAM addresses, `_sym` names) and the string literals it references, with the object's
`.sym` marker scoping the candidates to its translation unit. 79 `sub_` heads took their source
names: 62 matched a static C function uniquely across the whole 1.4 tree at their evidence depth,
3 resolved through the callees of a function already matched to them (`_conout`, `_fs_pspec`,
`_cnx_put`), and 14 are the emitted copies of `include/string.h:38`'s `static __inline__ strcpy`
(the byte-copy loop, two pointer slots; `_strcpy`, `_strcpy_2` …). The generator now lists 104
static rows in `STATIC_C_FUNCTIONS` (address, file, function, evidence in the comment), reads 994
C function signatures (890 symbol-named + 104 static) and 1 757 parameter rows; each listed
signature is still checked (`SystemExit` if it disappears). EmuTOS after #623: 159 `sub_` heads
remain (of the 244: 26 assembly entries, 13 with no slot/call/data evidence, 31 with no matching
source function, 79 ambiguous, 16 unique in their translation unit but not tree-wide), at #623
1 524 named + 385 positional body slots, 93 heads / 154 head parameters (102 named), 167 generated
names (159 `sub_` + 2 `run_`), 551 raw sp accesses; census unchanged. `check-machine-vocabulary`
gains the #623 row (159 `sub_` heads, `_flopio`/`_strcpy`/`_conout` names and their parameters, the
source agreement for `flopio`/`iorec`/`strcpy`) — 15 `ok`; `check-emutos-continuations.py` stays
green over the renamed owners' continuations.

**The two notation gaps closed (#624): the flag spelling `sr.<bit>` and the byte views.** The bare
letters `x`, `n`, `c`, `v`, `z` stopped being reserved words: `MachineObjects.TryParseRegister` lost
its pseudo-register branch, the machine block no longer declares `u8 n; … u8 x;`, a flag placement
is written `@ sr.<bit>` (a bare flag letter after `@` is a parse error naming the spelling), and
the `IsFlag` operand/target refusals moved after the binding lookup, so a declared `x` resolves as
an ordinary variable (a bare letter that is not a binding keeps the named refusal); flag writes and
conditions were already `sr.c = 1;` / `sr.cs`. That freed the 32 source-named body locals called
`x` (18), `n` (10) or `c` (4), the two head parameters the emitter had called `arg_04`
(`inout u32 n @ sp + 4` in `_xlseek`, `inout u32 c @ sp + 4` in `_post_keybd`), and let the
mixed-width branch name a parameter whose width matched a flag-named slot (`_invert_cell` gains
`inout u16 x @ sp + 4`). The 21 byte views inside a parameter are named after it: a slot strictly
inside a source parameter's bytes gets `<param>_b<k>` (`addr_b1`..`addr_b3` at `sp + 5..7` for
`u32 addr @ sp + 4`, `ch_b1` at `sp + 7` for `u16 ch @ sp + 6`, `b_b1` at `sp + 5` for the promoted
`u8 b @ sp + 4`, `cnt_b1`/`startreg_b1` in `_set_multiple_idxreg`), the parameter itself is
declared in the head at its own offset and width (`in u32 addr @ sp + 4`; `TryParameterView` in the
generated table finds the covering source parameter, a 1-byte parameter's slot being 2 bytes),
and `Lowerer.ValidateByteView` accepts the derived name only at its own offset and width inside
the bytes and refuses it elsewhere (`does not fit its bytes`); the tail-call reuse of a parameter
area and the mixed-width rules of #614/#618 are unchanged. On the shipped project (after #623):
19 `in` head parameters in 17 heads (21 byte views, 17 distinct names), body slots **1 577 named +
332 positional**, 94 heads / 155 `out`/`inout` parameters, the census unmoved (54 521
instructions, 54 171 statements, 1 283 functions); the artifact is 3 954 524 B (sha256
`2b32d364…`) with its gzip 830 272 B (sha256 `042ad337…`). `check-reversec` 149 ok (a byte-view
fixture, the promoted-slot fixture and the new refusals), `check-machine-vocabulary` 16 ok (a
#624 row).

**The TOS low-memory sysvars take their names (#625).** EmuTOS's linker script
`roms/emutos-1.4/src/tosvars.ld` fixes the system variables in low RAM: 84 symbols over 83
addresses (`_proc_lives` `0x380` … `_kcl_hook` `0x5B0`, the `#if`-guarded `_warm_magic` `0x6FC` and
`_pmmutree` `0x700`; `0x400` carries two symbols, `sysvars_start` and `_etv_timer`).
`scripts/derive-emutos-source.py` reads it (`parse_tosvars`) into `EmutosSourceNames.Sysvars`
(address, name) and a sixth EmuTOS domain enum, `TosSysvar` (82 enumerators): the symbol without
its leading underscores and upper-cased (`_memvalid` → `MEMVALID`, `resvalid` → `RESVALID`,
`_vblsem` → `VBLSEM`), an address with two names left out entirely (the owner's ruling: an
ambiguous address keeps its raw number), the names refused if they collide with the other enums
or the `HW_`/`VEC_` prefixes. They are constants, never placed declarations: the compiler refuses
a declaration outside TEXT+DATA (`declaration '_x' at 0x00000426 is outside TEXT+DATA
(0x00E00000..0x00E40000)`), so the emitter spells an absolute low address by its name through
`Decompiler.TryRewriteSysvarAddresses` — in the address positions the notation has: a cast
dereference (`*(u32*)0x042A` → `*(u32*)RESVECTOR`), `abs_l(0x…)`, `pea(0x…)`, `lea(0x…, aN)`,
`jsr`/`jmp`. A hex number equal to a sysvar address in a value position (a movem mask `0x040C`, a
comparison constant) stays a number. The candidate is re-parsed with `Parser.ParseSingleStatement`
and kept only when `LowerMatchesV2` with `ApplyConstants` reproduces the instruction's exact words,
so a name whose value would flip abs.w/abs.l is refused by the proof (bare `*(u32*)DSKBUFP` lowers
to the 4-byte abs.w `2838 04C6`, not the 6-byte abs.l `2839 000004C6`; `abs_l(DSKBUFP)` lowers to
the original). 267 statements change (268 references, 69 of the 82 names: 207 `abs_l(…)`, 59 casts,
2 `pea(…)`; `0x400` keeps its raw number in the 5 statements that touch it); the census (54 521
instructions, 54 171 statements, 1 283 functions, tiers, bytes) does not move and `compile
--verify` stays `equal: true`. `check-machine-vocabulary`
gains two rows (the 82 names against `tosvars.ld`, collision-free; the shipped project's
`TosSysvar` and its spelled statements) and `check-reversec` section 13 (five rows: the table
lookups, the rewrite forms, the value-position refusals, the lowering proof, the width refusal).
The Line-A block (`bios/lineavars.S`) is a second table with its own rule and is named in #636,
below.

**The Line-A block from the block base (#636).** `roms/emutos-1.4/src/bios/lineavars.S` fixes no
address: each label is attached to a `.ds.b/.w/.l <n>` row (1/2/4 × n bytes), a label standing
alone is a marker or alias at the next row's address (size 0), and the unnamed `.ds` gaps occupy
space like the named rows, so the sizes accumulate from the base `_v_planes` (`0x20C6`, which
`line_a_vars` also names — the build's own `.sym` B row) backwards for the negative block and
forwards for the positive one; the `#if EXTENDED_PALETTE` block is not in the 256 KB UK build and
is skipped. `parse_lineavars()` in `scripts/derive-emutos-source.py` reads the file and
cross-checks it twice, both fatal: the 69 `// ±N` offset comments the source carries must meet the
accumulated address, and the 116 B symbols of `etos256uk.sym` over the block's 112 addresses must
be the file's label at the accumulated address. 117 labelled addresses / 122 labels; an address
two labels share — five here: `0x1D6E` `_mouse_cdb`/`_m_pos_hx`, `0x1E6C` `_mdata`/`_GCURX`,
`0x1F7C` `_mouse_cursor_save`/`_save_len`, `0x20C6` `line_a_vars`/`_v_planes`, `0x20CA`
`_local_pb`/`_CONTRL` — is ambiguous and keeps its raw number in the statements (the owner's
#625 ruling): 112 rows in `EmutosSourceNames.LineAVars` and a seventh EmuTOS domain enum
`LineAVar` (the symbol without its leading underscore, upper-cased: `_V_REZ_HZ` → `V_REZ_HZ` at
`0x20BA`, `_v_lin_wr` → `V_LIN_WR` at `0x20C8`, `_SEEDABORT` → `SEEDABORT` at `0x213C`),
collision-free with the other six enums and the `HW_`/`VEC_` prefixes. The emitter's lookup is
`TrySysvar`'s path — `TryLineAVar` beside `TrySysvar` in `SysvarName`, the same
`TryRewriteSysvarAddresses` patterns (all 720 references are `abs_l(0x…)`), the same
`LowerMatchesV2` proof. 642 statements spell 104 of the 112 names (647 references; the 5 local
labels the `.sym` does not carry and the 3 `.globl` ones no instruction touches are unreferenced),
the 4 used ambiguous addresses keep `0x20C6` (34 references), `0x20CA` (31), `0x1E6C` (6),
`0x1D6E` (2) in 73 statements, and the one both-table statement (`move.l $0000044E,$000020A4`)
spells `V_BAS_AD` and `V_CUR_AD` without moving either half; the census (54 521 instructions,
54 171 statements, 1 283 functions, tiers, bytes) does not move and `compile --verify` stays
`equal: true`. `check-machine-vocabulary` gains two rows (the table read back from `lineavars.S`
and the `.sym`; the shipped project's `LineAVar` and its spelled statements) — row 2 moves to
7 EmuTOS enums / 505 enumerators — and `check-reversec` section 13 one row (the rewrite, the
both-table statement, the ambiguous refusal, the lower `3839 0000 20BA`).

**The EmuTOS sixth pass (#622 item 5): the data the source names, and the residue counted.** The
symbol table spells the whole ROM `T`, so the data objects EmuTOS's own source defines and the
build does not export are invisible to a symbol-seeded decompile. `EmutosRomData` now carries them
beside the #602 objects, each with its source `file:line` and verified against the source tree:
the three font glyph tables `u16 fnt_st_6x6_dat_table[576]`, `fnt_st_8x8_dat_table[1023]`,
`fnt_st_8x16_dat_table[2048]` (`bios/fnt_st_*.c:14 static const UWORD dat_table[]`; each `u16`
array's 1 152 / 2 048 / 4 096 bytes equal the image word for word and the two bytes after stay a
`d_` view — the next object's first word), the four character-handler dispatch tables of
`bios/chardev.c:30-43` (`bconstat_init`, `bconin_init`, `bcostat_init`, `bconout_init`, `u32[8]`,
the pointers equal the `.sym` addresses of `char_dummy`, `bconstat1..3`, `bconin0..3`,
`bcostat0/1/2/4/3`, `bconout0..5`, `charout_dummy` in source order), the three VDI blit tables of
`vdi/vdi_blit.S` (`solo_tab[4]` :1019, `frag_tab[32]` :1031, `log_op[16]` :1127 — entry counts and
pointer order follow the labels' definition order inside the `vdi_blit.o` range), the OS header
words `u32 reseth` (`bios/startup.S:82` = `_main`) and `u32 os_magic` (`:94` = `_ui_mupb`), the
NatFeat cookie pointers `u32 natfeat_cookie_nfID` / `natfeat_cookie_nfCall` (`bios/natfeat.S:73-76`,
pointing at the `0x7300 rts` / `0x7301 rts` stubs after the `0x20021021` magic), and EmuCON2's
command table and help arrays (`cli/cmdint.c:140` `struct Command cmdtable[22]`, 20 bytes a row —
a new 20-byte `struct Command` beside `FontHead`/`KeyTbl` — and `:72-131`'s twenty-two `u32
help_*[N]` arrays, the string addresses and the NULL terminator). The placed data is 486 pieces
over 84 226 bytes = 54 named (10 759 B) + 432 `d_` views (73 467 B), 0 overlap, 0 gap; the views by
content (the predicates in the script): 297 pieces / 69 450 B unreached code, index data and
`.rsc` resources, 82 / 3 908 B printable literals, 53 / 109 B zero fill, 0 pointer tables. The
census (instructions, statements, functions, tiers, code/data/unknown bytes, the enums, the stack
slots) does not move and `compile --verify` stays `equal: true`; the artifact is 3 973 319 B
(sha256 `10fdda77…`) with its gzip 836 683 B (sha256 `7b7d3ec1…`). `scripts/census-emutos-unknown.py`
is the new witness: the CFG's unknown ranges by reason, the piece census and content classes, the
named pieces re-read from the source tree, the ranges' object attribution (255 markers, 126
objects carry unknown bytes, top twelve 48 027 B), the printable runs matched against the source
(587 runs, 11 224 chars, 196 unmatched in 406 source files) and the labels (5 298 defined, 5 310
names, 0 at a `.sym` address) — every number pinned, exit 1 on drift.
`check-machine-vocabulary` gains the #622 item 5 row (the piece counts and the named declarations,
the source agreement); the guide's chapter 11 partition and chapter 12's residue bullet are
rewritten from the census and its schema 21 redrawn.

**The NatFeat cookie is a typed record (#654).** `etos256uk.sym` spells `_natfeat_cookie` `T` at
`0x00E0A552`, so the symbol-seeded decompile emitted a two-statement function (`u8 _natfeat_cookie()
{ d0 = d2l; d0 = *(u8*)(--a1); }`) out of the 12 bytes `bios/natfeat.S:73-76` defines. `EmutosRomData`
now carries `struct NatFeatCookie` (`bios/natfeat.h:16`: `u32 magic`, `u32 nfID`, `u32 nfCall`; 12
bytes, the fourth ROM struct beside `FontHead`/`KeyTbl`/`Command`) and the object `_natfeat_cookie @
0x00E0A552`; the address in `Objects` makes `IsDataSymbol` true, so the `T` row stops seeding code,
and the two `u32` pieces #622 had placed (`natfeat_cookie_nfID`/`natfeat_cookie_nfCall`) are gone.
The seed change moves the census: 54 521 → 54 519 instructions (tier 1 25 594 → 25 592, tier 2
28 442, tier 3 485), 54 171 → 54 169 statements, 1 283 → 1 282 functions, code 177 918 → 177 914,
data 84 226 → 84 230, unknown 82 962 → 82 966; symbols resolved stay 1 019 of 1 199. The piece
census is 485 pieces over 84 230 bytes = 53 named (10 763 B) + 432 `d_` views (73 467 B), 0 overlap,
0 gap. The 17 statements that read the cookie's two words spell the raw address (`a0 =
*(u32*)0x00E0A55A;`), the `uses(...)` clauses drop the two pointer names, and `pea(_natfeat_cookie)`
in `_fill_cookie_jar` names the struct declaration. `scripts/census-emutos-unknown.py` re-reads the
struct from the image (the magic word and the two `0x7300 rts` / `0x7301 rts` stub pointers), the
declaration and `bios/natfeat.h`, and its pins move with the census; `CheckEmutosReversible`'s
artifact pins and `CheckMachineVocabulary`'s piece row move with it; the artifact is 3 973 004 B
(sha256 `623711c6…`) with its gzip 836 701 B (sha256 `48c9918d…`); `compile --verify` stays
`equal: true` (the legacy `--notation old` emitter and its census are retired by #669).

**The residue after #623 (#690): a deeper matcher and the owner's ruling — 45 more heads named.**
The 159 `sub_` heads #623 left were re-examined on the base project with complete function bodies
(the statements parser had to read past labels), the named functions a body calls (through
same-file static inlines and the function-like source macros), the data symbols it reads (from
the low-RAM absolute addresses and the annotation names, `_sym` names), the OS-call sugars
mapped back to their source macros (`bios_bconin` → `Bconin`, from `TrapTable.cs`), string
literals, the entry-relative slots (`char`/`UBYTE` at the low byte of the word slot) and the
distinctive constants (the compiler's magic multipliers and masks, a score rather than a
filter), plus the instruction shape read against the source. 29 heads took their source names
on that deeper evidence — the clock's BCD helpers and `_monstersetdt`, the floppy driver's
`_switch_density`, `_convert_drive_and_side`, `_set_fdc_reg`, `_get_fdc_reg`,
`_fdc_start_dma_read`, `_dummy_seek`, `_set_track`, `_decode_error`, the conout cell helpers
`_cell_addr`/`_neg_cell`, the VDI and AES helpers `_vdi2ste`, `_get_color`, `_trnsfont`,
`_calc_width`, `_ev_rets`, `_get_sub`, `_w_nilit`, the desk helpers and `_nop`; two heads are
the compiler's constant-propagation copies of a static function called with one constant
argument (`get_fdc_reg(FDC_CS)`, `fdc_start_dma_read(1)`); `_monstersetdt` inlines
`extract_date`/`write_ds1307`. Then the owner ruled the 16 object-scoped candidates (#623's
translation-unit-only set) acceptable: a candidate unique inside its object's `.c` source at the
evidence depth (slots, calls through macros/inlines, data symbols, strings) is enough even
where another translation unit has a same-signature function — `_fdc_start_dma_write`,
`_ata_request_sense`, `_create_chain`, `_find_mpb`, `_build_vwk_chain`, `_hwblit_raster`,
`_setup_width_height`, `_make_header`, `_path_changed`, `_select_drive`, `_gsx_xline`,
`_gr_setup`, `_menu_fixup`, `_fl_free`, `_build_selected_path`, `_get_key` joined
`STATIC_C_FUNCTIONS` (149 rows). At that landing: 120 `sub_` + 2 `run_` generated names,
body slots 1 909 = 1 624 named + 285 `arg_XX`, 149 rows in `STATIC_C_FUNCTIONS`, 1 039 source
functions and 1 815 parameter rows in the generator; the artifact was 4 039 864 B (sha256
`2aa832f5…`), gzip 846 739 B (sha256 `8e988d60…`), `compile --verify` `equal: true`, the census
unmoved; `check-machine-vocabulary` gained the #690 row — 22 `ok`.

**The residue after #690: the `.S` local labels and the bodies read one by one — 61 more heads
named.** The 120 `sub_` heads #690 left were classified once more and each class worked on its own
terms. The 27 assembly entries come from objects compiled from `.S` sources: a `sub_` head that
sits on a local label is named by that label's **source order between the surrounding global
symbols** (the `.sym`'s `T` rows with their `.src` lines) **and the instruction shape** at the
head — never by address order; 26 matched (the startup stub's `vbr_ok`, `not_falcon`,
`cache_done`, `not_68030` and `resetvec` (which also carries `mmu_done` at its address),
`memory.S`'s `call_bzero_a0_a1`, `bus_detected`, `sync_data_cache`, `processor.S`'s
`_detect_cpu`, `_detect_fpu`, `vectors.S`'s `buggy_jit_save_registers_before_bus_error`,
`any_vec`, `emulate_movep`, `movep_write_byte`, `movep_read_byte`, `movep_check_prot`,
`natfeat.S`'s `fail_natfeat`, `rwa.S`'s `fix_trap`, `vdi_asm.S`'s `scrn_clip`, `vdi_blit.S`'s
`p1_update`, `bit_blt`, `get_fringe`, `s_xy2addr`, `d_xy2addr`, `vdi_tblit.S`'s `norm_blt`,
`gemdosif.S`'s `call_err`); the generator appends them to `FunctionRenames` from its own
`ASM_LABELS` table. The four twin pairs and the strict ambiguities resolved by reading both
bodies against the source: `0xE06A4E`/`0xE06C7E` are `ide_device_type`/`get_disk_size`,
`0xE26A26`/`0xE26AB8` are `get_ciconblkptr`/`rs_sglobe`, `0xE28664`/`0xE2887C` are
`w_getxptr`/`w_adjust`, `0xE2CFD0`/`0xE2D010` are `gem_if0`/`gem_if` (the constant-propagation
copies and the 24-byte `OBJECT` / 132-byte `WINDOW` strides tell them apart); the seven
`gemwmlib` helpers (`w_setup`, `w_getxptr`, `w_setsize`, `w_setcolor`, `get_pwin`, `w_obadd`,
`w_adjust`), the `ide` driver's (`wait_for_not_BSY`, `wait_for_not_BSY_not_DRQ`, `ide_put_data`,
`set_cylinder`, `ide_select_device`, `ide_read`), `initinfo`'s `set_margin`, `pair_start`,
`pair_end`, `set_line`, `bdosmain`'s `xgetver`, `freetree`, `dmasound`'s `write_microwire`,
`deskapp`'s `app_revit` (the no-evidence head: the reverse-list loop over `G.g_ahead` at
0xE752), `deskins`' `install_window_icon`, `gemshlib`'s `set_default_desktop`, `vdi_gdp`'s `Isin`,
`vdi_text`'s `act_siz`, `vdi_textblit`'s `scaleup`, `gemgsxif`'s `gsx_setmb` (its arguments folded),
`fsdir`'s `namlen` and `contains_wildcard_characters`, and `gembind`'s two entries were read from
their bodies; `0xE040D0`'s `byteswap` lead was rejected (its body is `VALID_PARTITION`). Three
no-evidence heads are **not functions**: `0xE08C98` (initinfo.o, the two bytes of the string
`" "` that `_print_spaces` passes to `cprintf`), `0xE0A580` (natfeats.o, the `NF_NAME`/`NF_STDERR`/`XHDI` name table of the `NFID` strings) and
`0xE3AC28` (icons.o, the word ahead of `_icon_rs_iconblk`) are the `T`-typed
object-name markers themselves, seeded as code because the seed loop reads every `T` row — a
defect to file, not a name (#714, two paragraphs down, stops them seeding; a sixth such marker,
`cmdparse.o` on `cli/cmdparse.c`'s message literals, fell in the fourth sitting). On `main` after
the fifth sitting, #724, #729 and the sixth sitting: 0 `sub_` + 2 `run_` generated names, body
slots 1 903 = 1 788 named + 115 `arg_XX` (94 heads carry 140 `out`/`inout` parameters, 123 of them
named, 23 carry 25 read-only `in` parameters with 27 byte views), 239 rows in `STATIC_C_FUNCTIONS` + 26 `.S` labels
in `ASM_LABELS` + 8 continuation slot rows in `CONTINUATION_PARAMETERS` and 3 location fixes in
`LOCATION_FIXES`, 1 132 source functions and 1 981 C signature rows in the generator (1 996 parameter rows with the continuation
and assembly-prototype rows); the artifact is
3 977 948 B (sha256 `cc86567f…`), gzip 842 495 B (sha256 `04b071e5…`), `compile --verify`
`equal: true`, the census 53 218 instructions, 52 868 statements, 1 276 functions;
`check-machine-vocabulary` gains the third-sitting, fourth-sitting, fifth-sitting, #724, #729 and
sixth-sitting rows — 29 `ok`.

**The T rows on data stop seeding code (#714).** `etos256uk.sym` spells the ROM's data `T`, and the
decompiler seeded every `T` row inside the image: six of them name bytes that are not code. Five
are data-only sites with no source object — the string literal `" "` that `bios/initinfo.c:66`
passes to `cprintf` (`0x00E08C98`, decoded as `move.l d0,d0`), the NatFeat name table
`NF_NAME`/`NF_STDERR`/`XHDI`/`NF_SHUTDOWN`/`BOOTSTRAP`/`NF_CONFIG` of `bios/natfeats.c:37-42`
(`0x00E0A580`, `trap #6; subq.w #7,a6` out of the ASCII), the empty icon text word the built-in
icon blocks share beside `_icon_rs_iconblk` (`0x00E3AC28`, `ori.b #$E3,d0`), the `cli/cmdparse.c`
message literals behind the `cmdparse.o` marker (`0x00E3E540`, three strings, added in the fourth
sitting) and the zero tail after `__etext` to the 256 KB image end (`0x00E3EC38`, 1 266 ×
`ori.b #$00,d0` over 5 064 zero bytes) — and the sixth is the source's own `const GEM_MUPB ui_mupb` (`0x00E3EC2C`, `bios/endrom.c:26`,
`include/biosdefs.h:36`: `gm_magic` `0x87654321`, `gm_end` `_end_os_stram`, `gm_init` `_ui_start`),
decoded as `or.w d3,-(a5)`. `EmutosRomData` stops them all: `DataOnlyAddresses` holds the five sites
(`IsDataSymbol` covers them, `DecompileRom` skips them, the bytes stay views — the tail takes the
`D` row's name, `u8 __data[5064]`) and `Objects` gains the 12-byte record as `struct GemMupb`
(a fifth ROM struct beside `FontHead`/`KeyTbl`/`Command`/`NatFeatCookie`), declared
`struct GemMupb _ui_mupb @ 0x00E3EC2C` with the `.sym` name kept so the resolved count stays
1 019 of 1 199. A name-based filter was rejected on the measurement: 7 of the 16 object markers
whose recovered run does not reach a terminator are real code (`processor.o` `_detect_cpu`, `ide.o`
`sub_00E069D0`, `doprintf.o` `sub_00E134DC`, `vdi_mouse.o`, `vdi_raster.o`, `gemrslib.o`), and the
NatFeat seed's first word is a real `trap #6`; the terminator trial drops those seven. The census
moves: instructions 54 519 → 53 248 (tier 1 25 794 → 24 525, tier 2 28 240 → 28 238, tier 3 485),
statements 54 169 → 52 898, functions 1 282 → 1 277, code 177 914 → 172 838, data 84 230 → 89 306,
unknown 82 966 → 88 035 (the `cfg` verb unmoved at 82 934 — it still seeds every `T` row, so the
two censuses now differ by 5 096 bytes); `sub_` heads 59 → 56 (+ 2 `run_`) then 0 after the
fourth sitting. Pieces 483 (55 named / 15 839 B, 428 `d_` views / 73 533 B; views 295 / 69 446
other, 81 / 3 980 printable, 52 / 107 zero); `scripts/census-emutos-unknown.py` re-reads the GEM_MUPB record (image magic and pointers,
`bios/endrom.c`, `include/biosdefs.h`, the declaration) and the four sites (image bytes, source
fact, no function head at the address), and its pins move with the census;
`check-machine-vocabulary` gains the #714 row — 24 `ok`. The artifact is 3 981 231 B (sha256
`d707456d…`), gzip 843 107 B (sha256 `7fb86553…`), `compile --verify` `equal: true`.

**The last 55 C-object heads and the cmdparse.o marker (#690, fourth sitting).** The 56 heads the
third sitting left were read one body at a time against each object's unclaimed source functions:
55 are static C functions (the IDE driver's remaining five — `check_interface_magic`,
`check_lun_and_zeroes`, `ata_request_sense`, `ide_rw_start`, `handle_atapi_device` — with the
earlier row `0xE07144` corrected from `ata_request_sense` to `ata_identify`, its body being the
`ide_device_type(dev) == DEVTYPE_ATA` branch over `ide_read(0xEC, …)`; console `getch`/`constat`;
serport `put_iorecbuf`/`get_iorecbuf`/`write_scc`; ikbd `handle_mouse_mode`/`convert_scancode`;
disk `VALID_PARTITION` (the standing `byteswap` false lead) and `internal_inquire`; fsdir
`dopath`/`match`; the desk cluster: `deskdir`'s `user_abort`, `item_exists`, `d_dofdel`,
`d_dofcopy`, `d_dofileren`; `desksupp`'s `bios_conis`, `bios_conout`, `bios_conws`, `user_input`,
`file_exists`; `deskins`' `ins_posdisk`, `insert_icon`; `deskmain`'s `do_viewmenu` (a jump table
the CFG did not follow); `deskact`'s `gr_extent`; `deskapp`'s `setup_iconblks`; the VDI/AES
helpers `set_color`, `bios_conws`, `crunch_queue`, `pixelread`, `gchr_key`, `set_mouse_form`,
`dis_cur`, `bit_blt`, `get_drive`, `bb_set`, `readfile`, `find_pos`, `sh_draw`; the system helpers
`icd_clock_begin`, `unlink_mdblock`, `pgfix01`, `usrio`, `atari_setphys`, `numconv`,
`sprintf_outc`, `getjar`, `get_nflops`, `replace_line`; and the `include/gemdos.h` static-inline
copy `dos_sdta` at `0xE2FC30`). The constant-propagation clones (`find_pos`, `set_mouse_form`,
`sh_draw`'s folded `clear` flag) were matched on the constants they fold; the duplicate source
name `bios_conws` (two objects) takes the emitter's address-order suffix `_bios_conws` (vdi_esc)
and `_bios_conws_2` (desksupp). The 56th head was not a function: the `cmdparse.o` `T` marker sits
on the three `cli/cmdparse.c` message literals at `0x00E3E540`, which decoded as 30 statements of
garbage; the address joins `DataOnlyAddresses` (the fifth data-only site; `d_00E3E53E[78]` is the
view) and the head and its continuation disappear. The census moves: instructions 53 248 → 53 218
(tier 1 24 525 → 24 515, tier 2 28 238 → 28 218, tier 3 485), statements 52 898 → 52 868,
functions 1 277 → 1 276, code 172 838 → 172 772, data 89 306 → 89 372, unknown 88 035 → 88 030
(delta 5 096), pieces 485 → 483 (55 named / 15 839 B + 428 `d_` views / 73 533 B; 295 / 69 446
other, 81 / 3 980 printable, 52 / 107 zero), labels 5 291 defined / 5 293 names / 0 at a `.sym`
address, continuations 143 → 142. Body slots 1 909 = 1 772 named + 137 `arg_XX` (62 in `.S`
functions, 53 in continuation bodies, 22 beyond/other, 0 in unnamed `sub_` heads); 23 heads carry
25 read-only `in` parameters with 27 byte views, 94 heads 156 `out`/`inout` parameters; 551 raw
`(sp + 0x…)` accesses stay. `STATIC_C_FUNCTIONS` 184 → 239 rows, `ASM_LABELS` 26, `FunctionRenames`
211 → 266, the generator 1 074 → 1 129 functions / 1 877 → 1 978 parameter rows; the artifact is
3 978 487 B (sha256 `843cbd7e…`), gzip 842 707 B (sha256 `0c4b2980…`), `compile --verify`
`equal: true`; `check-machine-vocabulary` gains the fourth-sitting row — 25 `ok`.

**The continuation slots and the inline-header locations (#690, fifth sitting).** A continuation
`<owner>_cont` is entered by a branch from its owner at a fixed stack delta D, so a slot the
continuation sees at offset N is the owner's entry offset N + D when the emitter's own linear
delta equals the branch path's delta at every access of the slot; naming such a slot needs a
`Parameters` row at the continuation's address (the emitter looks the table up by the run head),
which the generator now takes from `CONTINUATION_PARAMETERS` (8 rows: `_ata_request_sense_cont`
`buflen`/`buffer`, `_flopfmt_cont` `track`/`side`, `_ide_rw_cont` `count`, `_fs_input_cont`
`pisel`/`pbutton`, `_ob_sst_cont` `pth`). `_convert_drive_and_side_cont`'s `out u16 arg_04` is
left positional on purpose: the tail jump carries it to `set_psg_porta` (`0xE05820`) as an
outgoing argument, not as a parameter. Three `T` rows whose compiler line info points at an
inlined header line (`_set_all_files` → `util/miscutil.c:52`, `_set_ctrl`/`_get_ctrl` →
`aes/geminput.c:189/200`) are read through `LOCATION_FIXES` instead of the header the line info
names; their `.sym` names and renames stay the symbol table's own. The emitter's linear delta
simulation disagrees with the branch path at 6 882 statements (the blocks after an `rts` in one
run; 29 positional slots across 14 functions), so `_fm_keybd`'s `arg_16` (`sp + 22`, the true
owner offset 14 = `pnew_obj`) stays positional until that simulation moves — filed as its own
ticket. Body slots 1 909 = 1 782 named + 127 `arg_XX` (62 in `.S` functions, 46 in continuation
bodies, 19 beyond/other, 0 in unnamed `sub_` heads); 94 heads carry 156 `out`/`inout` parameters
(116 named), 23 carry 25 read-only `in` parameters with 27 byte views; 551 raw `(sp + 0x…)`
accesses stay; the generator 1 129 → 1 132 functions / 1 978 → 1 981 parameter rows (+ 8 rows =
1 989 `Parameters` rows); the artifact is 3 978 449 B (sha256 `f4884b6e…`), gzip 842 710 B (sha256
`41a8a0b6…`), `compile --verify` `equal: true`, census unmoved; `check-machine-vocabulary` gains
the fifth-sitting row — 26 `ok`.

**The stack-pointer offset along the run's own CFG (#724).** The #604 delta walked the listing
linearly, so a block reached by a branch after an `rts` in the same run carried the delta the walk
saw (the pops and the `rts` behind it): 6 882 statements of 52 868 disagreed with a CFG dataflow
of the same listing and 29 positional slots in 14 functions had an offset that was not their entry
offset (`_fm_keybd`'s `arg_16 @ sp + 22`, really `pnew_obj` at 14). `SpDeltaFlow.Compute`
carries the delta along the run's own edges — a branch target inside the run and the fall-through
— from the run head; a join of two different deltas, an instruction whose sp effect is not
statically known, and a block entered only from another run leave the offset unknown, and its
accesses stay raw `(sp + 0x…)`. The compiler carries the same table: pass 1 measures with a
neutral delta (lengths do not depend on a displacement), a pass with every label bound lowers each
statement once to get its instructions, `SpDeltaFlow` computes the per-statement deltas over the
function, and the final lowering sets `LowerEnv.StackDelta` from the table instead of advancing a
walk (the `unlk`-refusal fixture now needs a manifest covering its statements so the refusal is
reached in the final pass). Names: `_fm_keybd`'s `pnew_obj @ sp + 14`; `_disk_inquire`'s five
parameters moved from the wrong `out arg_14..arg_22 @ sp + 20..34` (a second declaration of the
same slots) to `inout unit @ sp + 4, blocksize @ sp + 6, deviceflags @ sp + 10, productname @ sp +
14, stringlen @ sp + 18`; `_linea_blit`'s `info` and `_gsx_graphic`'s `tographic` became `inout @
sp + 4`; `_abutton` lost its duplicate `out arg_0c/arg_10` pair; `_gr_2box`'s `flag2`, `_mn_do`'s
`ptitle`/`pitem`, `_sh_draw`'s `lcmd` and `_dir_op`'s `icontype` appeared. Lost to the unknown
blocks: `_ide_rw`'s `count @ sp + 10` and `need_byteswap @ sp + 18` (entered from `_ide_rw_cont`'s
branch at `0xE07BF8`) and `_gsx_xline`'s `ptscount @ sp + 4` (block `0xE21960` entered from three
other runs), plus 19 positional `out`/`inout` head parameters in the same blocks — filed as #729
(function-group deltas across owner and continuation). Body slots 1 909 → 1 901 = 1 778 named +
123 `arg_XX` (42 `.S`-located + 17 libgcc = 59 assembly, 45 continuation, 19 beyond/other);
94 heads carry 137 `out`/`inout` parameters (123 named), 23 carry 25 `in` with 27 byte views;
raw `(sp + 0x…)` accesses 551 → 567; the artifact is 3 977 939 B (sha256 `e93947f5…`), gzip
842 445 B (sha256 `c3e479f4…`), `compile --verify` `equal: true`, census unmoved;
`check-machine-vocabulary` gains the #724 row (27 `ok`), `check-reversec` gains the after-`rts`
fixture (186 `ok`).

**The stack-pointer offset across a run's boundary (#729).** #724 stopped at a run's edge: a block
inside a run whose only entries come from *another* run had no delta and its accesses stayed raw.
`SpDeltaFlow.ComputeAcross` runs one whole-image fixpoint over the unframed runs — nodes are their
instructions, every run head that is not a continuation is seeded 0 (a function head and a shared
`run_` tail are their own frame), and the edges are the in-run ones plus every cross-run branch
into another run's interior or to a continuation's head, carrying the source's value plus its own
change; a jump to a function's head (a tail call) and a `bsr` carry nothing, a join of two
different known values is a conflict (unknown) and an unknown source carries no information across
an edge. Each run stores `value − base` (0 for a head run, the value at the head for a
continuation — the convention `CONTINUATION_PARAMETERS`, `TryParameter` and the compiler read), and
where the fixpoint has no value the run's own in-run result stands so no known statement turns
unknown; framed runs (`LINK a6`) carry no sp delta and are excluded on both sides. The compiler
carries the same table: it collects every function's pass-2a instructions first, runs the fixpoint
(a function named `<owner>_cont` / `<owner>_cont_N` is a continuation, a `LINK` is framed) and
lowers with `value − base`. Measured on the shipped artifact: 777 statements unknown in-run become
known (the replica's target 776), raw `(sp + 0x…)` accesses 567 → 557, five runs change text —
`_ide_rw`'s `count @ sp + 10` and `need_byteswap @ sp + 18` (`0xE079A2`, `0xE079EE`), `_gsx_xline`'s
`ptscount @ sp + 4` (restored as u16, so the long access at the same slot stays raw),
`_ata_identify`'s `dev @ sp + 4`, `_termuser`'s `arg_08 @ sp + 8`, and `_ide_rw_cont`'s head
parameters `arg_32`/`arg_3e`/`arg_42` (`inout`/`out` at `sp + 50/62/66`). Body slots 1 901 → 1 903 =
1 781 named + 122 `arg_XX`, 94 heads carry 140 `out`/`inout` parameters (123 named), 25 `in`
parameters with 27 byte views; the artifact is 3 977 968 B (sha256 `3d219e57…`), gzip 842 479 B
(sha256 `6b787f51…`), `compile --verify` `equal: true`, census unmoved;
`check-machine-vocabulary` gains the #729 row (28 `ok`), `check-reversec` two literal-ROM fixtures
— a shared tail's interior block and a continuation whose interior block is head-relative to the
continuation's base — 186 → 188 `ok`.

**The sixth residue sitting (#690): the assembly prototypes and the folded clone.** Three
assembly entries have a C prototype elsewhere in the tree that names their parameters, and the
`.S` body reads exactly those offsets: `_run_calibration` (`bios/delay.c:44`, `ULONG
run_calibration(ULONG loopcount)`; `bios/delayasm.S:61` `move.l 4(a7),d0 //loopcount`),
`_psetup` (`aes/gemasm.h:17`, `void psetup(AESPD *p, PFVOID codevalue)`; `aes/gemasm.S:58-59`
`movea.l 4(sp),a0 // AESPD *`, `move.l 8(sp),d0 // New process entry point`) and `_normal_blit`
(`vdi/vdi_textblit.c:106`, `void normal_blit(LOCALVARS *vars, UBYTE *src, UBYTE *dst)`;
`vdi/vdi_tblit.S:245-247` `move.l 44+4/8/12(sp)` behind the 44-byte `movem`). A constant-propagation
clone is the fourth shape: `_find_pos` (`aes/gemobed.c:158` `static WORD find_pos(char *str, WORD
pos)`) was emitted with `str` folded to its constant, so the one remaining parameter `pos` sits at
entry offset 4 at its own width and is decremented per underscore (`12(sp)` behind the two pushes).
Rows live in the generator's `EXTRA_PARAMETERS` (address, offset, width, name, evidence). Body slots
1 903 = 1 788 named + 115 `arg_XX` (59 assembly, 44 continuation, 12 beyond/other), 1 996 parameter
rows, artifact 3 977 948 B (sha256 `cc86567f…`), gzip 842 495 B (sha256 `04b071e5…`),
`compile --verify` `equal: true`, census unmoved; `check-machine-vocabulary` gains the sixth-sitting
row — 29 `ok`; `check-reversec` stays 188 `ok`.

**The machine's hardware names as the notation's own vocabulary (#602).** The machine block
(`MachineObjects.Header()`, `declarations.c` and `init`'s `decl/machine.h`) opens with the
registers and then with `MachineVocabulary`'s generated enums, taken from the S7 catalogue
(`HardwareRegisters.cs`, `VectorTable.cs`) — never from an EmuTOS header (GPL-2, C for TOS, not
the reversible notation): every `HardwareRegisters` row at the 68000 address the CPU computes
(`0xFF000000 | low word`, so the enum reproduces an abs.w operand's words), the 16 palette and 16
blitter halftone words, every `LowMemoryMap` vector row at its slot (`VEC_*`, u16), the PSG
register numbers, the 16 MFP sources, the MFP register offsets, and the documented value sets
(`MachineShifterMode`, `MachineVideoSync`, `MachineMfpTimer`, `MachineDmaRate`,
`MachineAciaControl`, `MachineMfpGpip`, `MachineBlitterControl`, `MachineMfpVr`,
`MachineTrapNumber`): 14 enum types, 272 enumerators. Every register row is declared whether or
not a program touches it — the vocabulary is a reference for any reversible-C program, not a
list of what EmuTOS happened to use. The v2 emitter renders an abs.w operand that names a
register as its enumerator (`*(u16*)HW_FDC_DMA_MFD_DMA_CONTROL_STATUS = 0x0080w;`), a
`vector_install` slot as its vector (`vector_install(VEC_ILLEGAL_INSTRUCTION_VECTOR, …)`), and
verifies each candidate through the compiler's own lowering with the vocabulary bound as typed
constants; a register the enum cannot reproduce stays raw. `check-machine-vocabulary` grades the
catalogue against the vocabulary (every row, every vector, every table, no duplicate name) and
the shipped project's use of it. The EmuTOS ROM's four data symbols the linker spells `T` (the
three font headers and the version string) no longer seed code in the v2 emitter
(`EmutosRomData.Matches` keys on the image's base, length and those bytes): 54 528 → 54 521
instructions, 54 178 → 54 171 statements, 1 287 → 1 283 functions, data 84 198 → 84 226 bytes;
the legacy `--notation old` emitter that kept its frozen census is retired by #669.

**Emission.** The decompiler keeps emitting one declaration per piece (a view with `@ addr` and an
explicit count or structured type where the store/analysis knows one; a residue for the rest; an
initialiser only where the value is the point). The sum of the pieces equals the old blob's extent,
the coverage check reports an overlap or gap by address and length, and no single declaration spans
the image any more (so `check-citations`'s 90% `BlobSpanPercent` exemption has nothing left to
exempt).


#### 5.5.11 Comments: the listing stays at the end of the line

- **The instruction listing stays at the end of the statement line**, as today:
  `statement;  // 0xAAAAAAA  <listing text>` — eight hex digits, two spaces, the original listing
  text exactly as today, the #442 annotations after `;` when present. It documents the original
  68000 instruction and is the anchor the round-trip report (`RoundTrip.cs`), the censuses and the
  book citations read; it does not move.
- **A comment above a statement only explains what the statement does in the program's terms** (a
  semantic note, e.g. "the player has died: flag it, take a life, reset the bonus timer"): the
  decompiler emits one only when it has such a note (from the annotations/store); it never repeats
  the address or the listing on the line above. No comment that merely repeats the named statement.
- A label line `name:` stands on its own; the next statement keeps its own end-of-line comment. A
  function head keeps its `@ 0xADDR`; the decompiler emits no comment above the head.
- **The book prints the block without the listing** (#576): `excerpt <project> <fn> --book` copies
  the block verbatim and then drops only each statement line's trailing
  `  // 0xADDR  listing[ ; annotation]` comment — the head, declarations, labels, statements and
  comment-above lines stay byte-identical; `excerpt … --lines a..b` quotes a 1-based slice of the
  block (what a fragment fence prints). The statements text and every reader above stay as they
  are; `check-citations` grades each chapter's fenced ```` ```c ```` block against the statements in
  this form — a head-opened block equals that function's book form, any other block is a
  line-for-line slice of some function's book form — and reports `codeBlocks` / `codeFragments`.
- Example — `player_die`, first statements (listing at the end, one semantic comment above):

```c
void player_die() uses(game_over_flag, lives_left, highscore_name2_dirty, bonus_timer_active) @ 0x0003E3D0 {
  // the player has died: flag it, take a life, reset the bonus timer
  game_over_flag = 0xFFb;  // 0x0003E3D0  move.b #$FF,$0003DB04
  subi_b(1, lives_left);  // 0x0003E3D8  subi.b #$01,$0003CF1A
  highscore_name2_dirty = 0xFFb;  // 0x0003E3E0  move.b #$FF,$0003CF42
  clr_w(bonus_timer_active);  // 0x0003E3E8  clr.w $0003DA04
  movem_l_from(3, *(u32*)(--sp));  // 0x0003E3EE  movem.l d0/d1,-(sp)
  d0 = 0x13w;  // 0x0003E3F2  move.w #$0013,d0
  d1 = 1;  // 0x0003E3F6  moveq #$01,d1
  jsr(sound_play);  // 0x0003E3F8  jsr $000368BA
  movem_l_to(3, *(u32*)(sp++));  // 0x0003E3FE  movem.l (sp)+,d0/d1
  ...
}
```

(`subi_b(1, lives_left)` stays the intrinsic: `lives_left -= 1b;` would lower to `subq.b` — a
different instruction, so by one-spelling-one-lowering the intrinsic is the spelling; `clr_w` stays
the intrinsic for the same reason.)

- Readers — the comment convention itself moves none of them:
  - `Decompiler.cs:445` keeps writing the end-of-line `  // 0x…`;
  - `CheckReverseC.cs:436` and `:1028` keep counting `line.Contains("  // 0x")` (statement lines);
  - `GuideCitations.cs:71-72` `FunctionPattern` / `BlockHeadPattern` are
    `^\w+ (\w+)\([^)]*\)\s*@\s*0x…`: widen them to allow a parameter list
    (`[in|out|inout] T name @ loc, …`) and an optional `uses\s*\([^)]*\)` between `)` and `@` (the
    head stays one line), and update the `CheckCitations` excerpt fixture; the excerpt itself still
    copies the block verbatim, comment lines above included.
  - the label readers listed in §5.5.5 (`Decompiler.cs:290/308/423/1484/2041`,
    `CheckReverseC.cs:352/558`).
  - `check-citations` keeps resolving: address tokens stay on the statement lines, names in the
    declarations; the vocabulary reader scans the whole text.

#### 5.5.12 Inference at use sites; where a cast survives; the error

- **Declared both sides**: `d1w = *(u16*)0x3C340` becomes `d1 = player_y;` (or `d1w = player_y;`
  when the alias is kept) — `u16 player_y @ 0x3C340` and the word register pick the row `Move | w |
  (xxx).l, Dn` → `move.w $0003C340,d1`. No cast.
- **Declared address**: `a0 = *(u32*)0x0003B1C4` becomes `a0 = level_data_ptr;` with `u32
  level_data_ptr @ 0x0003B1C4;` — `movea.l $0003B1C4,a0` (`Movea | l | (xxx).l, An`).
- **Pointer and struct access**: `e->x` (with `struct Entity* e @ a0;`) → `move.w … ,4(a0)`;
  `e` at offset 0 → `(An)`. Chained access (`p->next->x`) is two instructions and stays two
  statements.
- **Comparison and branch**: `sr = player_x > 0x80;` with `u16 player_x @ 0x0003C33E` → `cmpi.w
  #$0080,$0003C33E`; `if (sr.ge) goto.s label;` → `bge.s label`; `goto.s label;` → `bra.s label`.
  The branch target is a named label (§5.5.5).
- **Indexing**: `a[i]` with a constant `i` folds `i × sizeof(element)` into the displacement
  (`entities[1].x` → `0x3C33E`, absolute). With a register index the 68000 has no scaled index:
  `p[i]` is accepted for `sizeof(element) == 1` (a byte table → `(d8,An,Xn)`, `i` the index
  register), and for wider elements the statement keeps the code's own scaling (`*(u16*)(p + i)`,
  `i` already a byte offset); `u16ptr[i]` with a register `i` is a compile error (`the 68000 has no
  scaled index; write *(u16*)(p + byte_index)`).
- **When a cast survives**: (a) at an address with no declaration of that extent (a byte/word view
  inside a named larger piece, an unknown pointer's pointee); (b) a width the declaration does not
  have (`*(u16*)(a5 + 2)` for a `u8*`/unknown `a5`); (c) the signed memory shift with no `s16`
  declaration (`*(s16*)a0 >>= 1;` → `asr.w (a0)`); (d) a register alias at a size its declaration
  does not carry; (e) a bare address constant used as a value. The one line: **a cast is legal
  where no declaration stands; where a declaration stands, its type is the width and a cast that
  disagrees is an error.**
- **The error** keeps today's shape — `ReverseCException("compile", file, line, message)`, reported
  by `compile --verify` as `compileError {file, line, error}` with `ok:false` and exit 1 — and names
  both widths and the statement: `width mismatch: 'player_x' is 2 bytes (u16), 'd0' is written long
  (d0l); write 'd0w = player_x' or cast the lvalue`; `width mismatch: field 'x' of 'struct Entity'
  is 2 bytes, the statement is long`; `offset +0x50 of 'struct Entity' is outside the struct (76
  bytes)`; `the terminator 0x00FFw is not in the data at 0x0003949E before the end of the image`;
  `declaration 'x' at 0x… overlaps 'y' at 0x…`; `no statement or data declaration covers address
  0x…` (the last two exist today); `compare a constant on the right: write 'index > 3', not
  '3 < index'`; `cmp destination is a data register or an address register (cmpa); compare a
  memory operand with a constant or load it into a register`; `'d0' has no width: declare it or
  write d0w`; `'sr.x' has no branch condition`.


#### 5.5.13 Compatibility and the order

- **Expand, then contract — contracted (#669).** The expansion window is closed. The compiler accepts
  the equivalence table's canonical v2 spelling and its intrinsic fallback; the legacy emitter's
  alternatives are refused with a named error at their line (`old spelling … (#669)`) and
  `--notation old`, `Notation.Old` and `BuildProjectOld` are deleted. Refused: the `(void)` function
  head; `extern` overlays; a width-suffixed data-register alias as the destination of `=` or of a
  width-carrying `+= -= &= |= ^=` (`d0w = a`, `d0b += d1b`, `d0l = 1`); a raw cast lvalue with an
  untyped literal or an alias source (`*(u16*)a0 = 5`, `*(u16*)a0 = d0w`); address-register moves
  and adds from an address register (`a0 = a1`, `a0 += a1`, `a1 -= a0`) and the word-form
  alias/cast operator (`a0 = d0w`, `a0 += d0w`); and the instruction intrinsics the v2 statements
  unwrap: `link`/`unlk`, `cmpi_*`, `tst_*`, `cmp_*` against a register or memory, `cmpa_l` and
  `cmpa_w` except `cmpa_w(aN, aM)`, `bra_*`, the condition branches `b<cc>_s/_w` (`bsr_*` stays),
  the `db<cc>` and `s<cc>` calls. Kept because they are v2 syntax, not old spellings: the register
  aliases and cast derefs the table uses, `struct`, `const`/`#define`, spelled initialisers
  (`u8 name[n] @ addr = { … };` — the #597 witness), the table's intrinsic fallbacks (`move_w`,
  `add_b`, `ori_w`, `movea_w`, `adda_w`, `bsr_*`, …) and the sugar calls.
- **Both shipped projects are v2** — EmuTOS since #554, the four Rick Dangerous projects since #555
  — and nothing an existing project compiles moved a byte across the window: every `compile --verify`
  stayed `equal: true` (EmuTOS's 262 144-byte image `3bfdc561…`, the Rick Dangerous body's 226 120-byte
  image `e4afba32…`, its `unpacked`, `rickdat` and `rickprg` beside it). After #669 the bar is
  `check-reversec` (section 15's old-spelling refusals and the CLI refusal of `--notation old`),
  `check-emutos-reversible` 18 on the v2 projects, and the four Rick Dangerous projects' `./verify`
  equal.
- **Order**: #552 compiler v2 → #553 the emitter, rename/excerpt pass → #554 EmuTOS migrated first →
  #555 the Rick Dangerous projects → #556 the shared structures and tables → #669 the contraction.
  The generated table in `design/reverse-c-notation.md` is the authority for spellings: where a new
  spelling and a row disagree, the row wins and the generator is fixed in the same commit.


#### 5.5.14 The owner's rulings (2026-12-26)

The owner validated the proposal on 2026-12-26 and ruled on the eight questions; this revision is
the ruled text.

1. **Register scope** — *the scope is the function; an alias change replaces the previous alias for
   all following lines; no nested blocks* (§5.5.3).
2. **Register side spelling** — *bare* `d0` when a declaration or the other side carries the width
   (§5.5.1).
3. **Typed literals** — *ok* (§5.5.1).
4. **Stack-slot syntax** — *ok*: `@ aN ± k` for the frame and `@ sp ± k` entry-relative, rebased
   with the compiler's running stack-pointer offset (#604, §5.5.3).
5. **Parameters** — *`in` optional and omitted during decompilation; only `out` mandatory; some
   parameters are `inout`* (§5.5.6).
6. **Array forms** — *`[until S]` replaces `[sentinel S]`* (§5.5.9).
7. **Blob split and residue** — *ok* (§5.5.10).
8. **Comment convention** — *no: the listing comment stays at the end of the line; a comment above
   only when it explains what the statement does* (§5.5.11).

The owner's additions, each carried in the sections named: comparison, condition and branch syntax
over `sr`, and named labels (§5.5.5); enums (§5.5.2); typed pointer fields in structs (§5.5.8);
`enter_frame` / `leave_frame` / `push` / `pop` for `link`, `unlk` and `-(sp)` (§5.5.4);
`[until S]` (§5.5.9).

**Landed (#553).** `Decompiler.Decompile`/`DecompileRom` emit the v2 notation; the legacy
`Notation.Old` emitter and `--notation old` were deleted by the #669 contraction. Both
shipped projects are v2 (EmuTOS since #554, the four Rick Dangerous projects since #555). The emitter writes declarations
partitioning TEXT+DATA exactly once (typed placements and views; spelled initialisers only where the
manifest's fixup slots demand them), v2 statements verified through the compiler's own lowering, typed
function heads (`out`/`inout`, `uses`, `TBD`), locals before first use and function-scoped labels.
`rename` and `retype` are deterministic CLI verbs over a project directory or `project.json` beside
their `RenamePass` helpers: scope-aware and word-bounded, comments/listings preserved, unknown or
ambiguous names refused by name, layout/extent mismatches and spelled regions refused by name, and
every edit proven by `compile --verify` `equal: true` before it is written. `GuideCitations` reads the
declarations through the compiler's parser (typed scalars, structs, enums, `[until S]` views) and
`excerpt` copies a v2 head verbatim. The derived table's templates now include the v2 typed literals,
bare registers and `sr` conditions (1 839 rows: 726 operator, 1 113 intrinsic); the generator is
`scripts/derive-reverse-c-notation.sh` and `check-lowering-table` regenerates the block with `--write`.

**Landed (#556).** The four Rick Dangerous projects' body declares its shared records as packed
`struct` types placed over the measured extents (19 types: `Exit`, `SubScreen`, `LevelDef`,
`LevelScriptEntry`, `SpawnRecord`, `ObjectTypeDef`, `HighScoreEntry`, `Entity`, `SoundChannel`,
`SoundTimer`, `SoundInstrument`, `SoundEffect`, `PsgChannel`, `SoundSong`, `VolumeEnvelope`, `Tile`,
`MacroTile`, `SpriteRow`, `SpriteFrame`) and three `enum`s for the closed value sets (`ExitSide`,
`Tileset`, `SoundCommand`); 284 placed declarations, 486 lines, four projects `./verify` equal. The
v2 spellings the declarations rest on, all now graded by `check-reversec`:

- **A placed struct array's element is a field base**: `entity_array[1].x` folds the constant index
  into the absolute address (`move.w $0003C33E,d0`) whatever `sizeof(struct)` is — before #556 the
  index path demanded a 1/2/4-byte element and refused `Entity` (76 bytes) (`ResolveIndexedOperand`).
- **A member or element is an address expression**: `*(u8*)p->page0_flags` (the byte view of a word
  field) and `lea(entity_array[1].type, a0)` resolve to the field's operand — `ResolveAddress` now
  takes `RMember`/`RArrow`/`RIndex`.
- **The d16-zero form survives**: offset 0 of a pointer field is `(An)` (`p->type`), so an original
  `tst.w 0(a0)` instruction is spelled `*(u16*)(p + 0)` — the cast keeps the displacement the v2
  offset-0 rule folds away; emitting `p->type` there lowers to the 2-byte `(An)` and does not
  round-trip.
- **Struct fields of enum type** (`ExitSide side;`, `SoundCommand command;`) take enumerators on
  both sides (`booking->command == EFFECT` lowers to `cmpi.w #$0001,(a0)`).
- Nested struct fields (`a.b.c`) are still refused by the width check on the inner field: the body's
  page draw state is six flat words (`page0_flags/rows/offset`), not a `PageSpan` sub-record; a
  function whose register points at such a block declares `u16* page @ a1;` and indexes `page[0..2]`.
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
  reset 60 Hz field turns it over at 534 416 ticks where `Ticks.Frame` is 641 023; (3) *the mixer's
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
  decoded streams and a rendered register-write stream per song and tick. **The whole table
  rendered to clips since #561**: `TrackerEngine.TimerInterrupt` is `sound_timer_isr` (0x36C0E —
  the cell's byte steps the stream, a non-zero byte indexes the three 1 023-byte lanes of
  register+data longwords and a zero byte stops the timer or reloads it), `TrackerEngine` reads the
  timer lanes' streams through a body window (`TrackerEngine(driver, body, bodyBase)` — the streams
  live outside the 8 070-byte region at absolute body addresses) and exposes `Mode`/`Finished`/
  `EffectSounding`; `TrackerBookings.RenderBooking` drives a fresh engine to the booking's own end
  (a song to its reset tick with replay 0 or to its loop point with replay 1, an effect until its
  voice lets go of flag bit 7, a timer lane until the stream's zero byte at the MFP rate its TACR
  and TADR bytes name), `Synthesize` plays the timeline through `PsgSynth` (an analysis copy of the
  chip: 250 kHz counter grid, three tone dividers, the noise LFSR, the envelope shapes, the mixed
  level through `YmLevels` — the measured table, a transcription of `Ym2149Volume` that
  `check-sound-render` proves equal cell for cell) box-averaged onto 44.1 kHz mono (the chip's pin,
  unipolar, no LMC gain); `assets sndh render <driver> [--body <project-dir>] [--booking N]
  [--replay 0|1] [--max-frames N] [--wav <file>] [--wavs <dir>] [--catalogue <file>]` writes the
  clips and the facts (`--body` is the ROM-kind body project whose manifest image carries the
  streams; a timer lane with no body is refused by name).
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
| `decompile <prg\|rom> [--base <addr>] [--symbols <sym>] [--src <src>] [--no-sugars]` | the C project (statements + declarations + manifest) in the v2 notation (#553; the legacy emitter and `--notation old` were deleted by the #669 contraction); a PRG carries its own header, a ROM (an image that is not `$601A`) needs `--base` and takes its names from `--symbols` (`--src` loads the source map beside it); sugars on by default, `--no-sugars` keeps them raw |
| `compile --verify <project>` | the bytes rebuilt, the round-trip verdict, the first mismatch (four segments for a PRG, one `image` segment for a ROM) |
| `run <image>` | boot (or run to an instant) with a condition; the phase map from the sector ledger; dumps at breakpoints |
| `assets`, `keys` | decoded assets; the input map. `assets map <file> --tileset <offset> [--tile-bytes 32] [--layout <token>] [--tile-width N --tile-height N] --map <offset> --cols <n> --rows <n> [--cell 2] [--index-mask M] [--scale 1] [--palette <16 words>] [--png <path>] [--png-roundtrip] [--rows-out <path>]` is the tilemap renderer (#518): tiles read through `Tiles.Decode` in the layout's own rule (tile shape derived from `--tile-bytes` and the layout: 8 px wide for `plane-byte-rows`, 16 for `word-interleaved`/`contiguous-planes`), cells big-endian in `--cell` bytes with the tile index their low `--index-mask` bits, composed cols × rows at `--scale` into a `PlanarImage` written through `Png`/`PictureAsset` (`--png-roundtrip` re-reads the PNG's metadata and pixels) and `--rows-out` one text line a cell row (the masked tile indices in hex, `2 × --cell` digits) — the brief's `--rows <n>` and `--rows <path>` collide, so the text path is `--rows-out`; `assets gif <file> --width W --height H --frames <i,j,…> [--count N] [--offset N] [--delay 4] [--loop 0] [--transparent 0] [--scale 1] [--palette <16 words>|--palette-file <file>] [--write <path.gif>]` is the animated GIF writer (#568): the named frames of a longword-row sprite file written as one GIF89a (16-entry global colour table from the palette's own 8-bit colours — the STE 12-bit rotation expanded nibble × 17 — LZW with the 4-bit minimum code size, transparent index 0, disposal 2 restore-to-background, a NETSCAPE2.0 loop block, no timestamps or comments so two writes are byte-identical), read back through `Gif.Read` (canvas, colour table, every frame's indices, the per-frame delays, the loop count and its block count, the transparent index) with the round trip and determinism in the payload; `Gif.cs` holds the writer and the reader over `GifFrame`/`AnimatedGif` — no title constant, no game address |
| `keys <rom> [--floppy <image>] [--frames N] [--type <text> --type-frame F --layouts <file> --layout <id>\|--image <name>] [--scancode MAKE:DOWN:UP]… [--stick PORT:LEVELS:DOWN:UP]… [--expect ADDR:MASK:VALUE]… [--stop-when ADDR:MASK:VALUE]… [--stop-when-pc LO:HI]… [--peek FRAME:ADDR:LEN]… [--peek-diff <file>]` | the input map with the raw IKBD instrument (#490, the S4 witness row): `--type` resolves characters through the image's own keyboard table; `--floppy` mounts the image in drive 0 before `Start` (the mount `ReplayProbe` makes: `DiskImageLoader.Open` → `Disk.Drive(0).Insert`); each `--scancode` (make byte ≤ `$7F`) closes and opens one matrix cell (`Controllers.Press`/`Release`) and each `--stick` (port 0–1, levels bits 0–3 up/down/left/right and bit 7 trigger) offers a port's record then releases it to all-false (`Controllers.Stick`), repeatable in argument order on the machine's `Ticks.Frame` clock (byte fields hex, frames decimal inside `[0, frames)`, down < up); the payload is the `keys` envelope unchanged and `injected[]` adds `{kind:"scancode",make,downFrame,upFrame}` / `{kind:"stick",port,levels,downFrame,upFrame}` rows after the `--type` rows; the run's conditions (#519): `--expect ADDR:MASK:VALUE` (repeatable — a word test the run must reach), `--stop-when ADDR:MASK:VALUE` (repeatable — ends the run without failing), `--stop-when-pc LO:HI` (repeatable), `--peek FRAME:ADDR:LEN` (repeatable, the `probe --peek` form, frames `[1, frames]`) and `--peek-diff <file>` (a text file beside the JSON). A word test is 16 bits, `(word & MASK) == (VALUE & MASK)`, read at an even ADDR through the RAM window `$000000–$0FFFFF`; `LO <= HI`; every refusal names its field (the grammar, the RAM window, the width, an odd address, a `LEN` of 0, a frame outside `[1, frames]`, `--peek-diff` with no `--peek`). Frames run `1..--frames` (frame `f` = instant `f x Ticks.Frame`), the schedule's frame-0 events posted before the first boundary: at each boundary the events due there are posted first, then the peeks read and the conditions evaluated; the run stops at the first boundary any condition holds (the first in option order named). `--stop-when-pc LO:HI` holds on `machine.Cpu.PC` — the 68000's address adder at that boundary, not an executing address (`design/machine-debugging.md` §4.1, #531): the next fetch address (opcode + 4) at an instruction boundary, the stream's read position inside an instruction and a leftover inside an exception entry, so a range test can hold mid-entry and can miss a handler that ran between two boundaries (the #519 `--stop-when-pc` witness rows use the spin guest: no interrupts, at a boundary). The envelope adds `peeks[]` (`{frame, address, bytes}`, option order then frame order) and `stop {reached, frame, kind, condition}` always present (`kind` `expect`|`stop-when`|`stop-when-pc`; `null`s when the run reached `--frames`; spelled as the payload's own `Hex()` — `expect 0003C33E:FFFF:000A`, `stop-when-pc 0003F968:0003F990`); `reached` stays the reached instant (`Engine.Run` leaves it at its last event inside the frame); `ok:false` and exit 1 iff an `--expect` was given and no `--expect` held (a `--stop-when`/`--stop-when-pc` that holds is success; an expect cut short is a failure). `--peek-diff` writes `<frame> <addr:x6> -- -> <value>` for each watched word's first reading, then `<frame> <addr:x6> <old> -> <new>` per change, in frame order, ending with a newline |
| `session [--store <dir>] [--lint] [--merge <file>] [--derive <file>]...` | the session store for an image: show, lint (evidence; including `location`/`scope`/`offset` rows, #553), merge, `--derive <file>` (record an image derived from this one: its `{id, sha256, bytes}` in the document's `derived` rows, #606); `session --store <dir> --lint` without an image lints the whole store (exit 1 while flagged) |
| `init <dir>` | the decompiled project's shape (§7.3): `--prg <file> [--base <addr>]` or `--rom <file> --base <addr> [--symbols <sym>] [--src <src>]` |
| `library [calls\|registers\|vectors] [--family <F>]` | the Atari ST standard library catalogue (#442): the TOS trap rows with signature, argument locations, result, clobbers and provenance plus the four family conventions; the chip register rows with direction, value fields, source link, reset and provenance, beside the 16 PSG registers and 16 MFP sources; the vector and sysvar rows with source, enable, ack, handler and the handler convention |
| `probe --rom <file> [--floppy <file>] [--insert-at FRAME[:PATH]] --frames N --dir DIR [--frames-csv] [--ram-at F,…] [--ram-hit H,…] [--peek F:ADDR:LEN]… [--call-lo HEX --call-hi HEX --call-max N --call-from F --ring N] [--trace F0:F1] [--no-digest] [--picture-at F,…] [--fdc-log] [--read-watch LO:HI --write-watch LO:HI --watch-from F --watch-to F]` | the deterministic replay probe (#472, `design/machine-debugging.md` §4): `ReplayProbe` drives a `TheST.Machine.Machine` frame by frame (`Engine.Run(frame * Ticks.Frame)`), writes `trace.txt`, `calls.txt`, `frames.csv`, `ram-F.bin` / `ram-hit-H.bin`, `picture-F.ppm`, `peek.txt`, `fdc.txt` and (Debug only) `cycles.txt` under `--dir`; the cycle watch is a Release refusal named in the payload; `--out` stays the CLI payload file |
| `sound-record --rom <file> [--floppy <file>] [--frames N] [--from-frame F] [--rate Hz] --wav <file> [--log <file>] [--peek FRAME:ADDR:LEN]…` | the machine's sound out (#516): boots as `probe` boots, steps frames with `MachineDebugger.RunTo(frame × Ticks.Frame)`, pushes each new committed block (`Sound.BlockCompletions`; `Sound.BlockCount` entries — 5 008 colour / 3 507 SM124) through `BlockResampler` at `--rate` (default 44 100) and writes a PCM 16-bit **stereo** WAV (the block's own two interleaved channels; nothing summed or decimated) to `--wav`; `--from-frame` opens the recording at that frame (earlier frames still run); `--log` writes one JSON object a recorded frame (`{frame, blocks, samples, peeks}`, `blocks` = `Sound.BlockCount`, `peeks` = `{address, bytes}` hex); `--out` stays the CLI payload file and the stdout envelope is `{ok, verb, outBytes}` |
| `trace-diff --st-trace <file> --hatari-log <file> [--ram-a <file> --ram-b <file>] [--frames-csv <file>] [--field-anchor HEX] [--loop-pc HEX]… [--spin-pc HEX]…` | the pure-analysis half of the compare loop (#472, `design/machine-debugging.md` §4): `commonPrefix`, `firstDivergence`, per-PC / loop / spin counts, per-field segmentation on the anchor, the RAM diff by address class (`graphics` / `dma-sound` / `stack` / `other`) and the frames-CSV lag-4 repeats; no machine boot, basenames only |
| `rebuild <project> --image <image.st> [--write <out.st>] [--path <volume path>]` | the rebuild (#478, S5): compiles the project, replaces every volume entry whose 8.3 name equals the project's source name (`project.json` `prg.name`/`rom.name`, case-insensitive, any directory — `RICK.PRG` → `RICK.PRG` + `AUTO/RICK.PRG`) or the one at `--path` via `VolumeWriter.ReplaceFile`, reads every touched and untouched file back through a fresh volume, encodes the container with `StWriter` (`.st` only) and reports `image.originalSha256`/`rebuiltSha256`/`equal` beside `replaced[]` and `preserved[]`; `ok:true` when it ran, `equal` when the bytes and the image match the originals, exit 1 on `equal:false`; `--write` is the image destination (`--out` stays the payload), no host paths |
| `check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]…` | the guide's citations checked from the tree (#517): every `*.md` of the directory (sorted by name) read for three classes kept apart — an **address token** (`0x` and 5 or more hex digits; a shorter token is a 16-bit constant) that must be present in the C texts, or inside a declared array's range, or a measured PC of a ledger, or a project base; a **`name` 0xADDR pair** that must name a function, a declaration or a store name and agree with its address (a name placed at two addresses is unresolved); and a **symbol mention** (a backticked lowercase identifier containing `_`) that must exist in a vocabulary or in the C texts, counted apart from a pair of the same name. Vocabularies: each `--project`'s functions, declarations, array ranges, C literals and identifiers and `LoadBase`/`ImageStart`; the `--store`'s name table; each `--ledger`'s measured PCs (`readingPc`, `pc`, the vector and handler PCs). An array covering more than nine tenths of its project's image is the whole-image blob and its range is skipped. Prints the four counts (`addressTokens`, `pairs`, `mentions`, `unresolved`), `clean`, `codeBlocks` / `codeFragments` and the `gaps[]` rows (`file`, `kind`, `token`, `reason`) and the vocabularies' own counts; every fenced ```` ```c ```` block of a chapter is graded against the statements in the book form (#576: a head-opened block equals that function's `excerpt --book` output, any other block is a line-for-line slice of some function's book form — a mismatch is an `excerpt` gap); exit 1 when unresolved > 0 |
| `excerpt <project> <function> [--book] [--lines <first>..<last>]` | one function's block copied verbatim out of the project's statements text — from the `name(...) @ 0xADDR {` line (v2 parameters and `uses(...)` included, #553) to its closing brace at column 0 — fenced as a markdown guide embeds it (`{ok, verb, name, address, book, lines, [range], fenced}`); `--book` drops only each statement line's trailing instruction listing (`  // 0xADDR  listing[ ; annotation]`, #576), `--lines a..b` prints the 1-based slice `a..b` of the block (a fragment fence; a range outside the block and a reversed range refused by name); an unknown or an ambiguous name is refused by name |
| `guide build <guide-dir> [--out <page.html>]` | the self-contained book page (#565, `Analysis/Guide/`): the guide's markdown rendered by the tree's own subset renderer — ATX headings with the chapter's anchor id and `{id}-sN` / `{id}-sN-M` for h2/h3, paragraphs, fenced code, pipe tables in scroll divs, nested lists, blockquotes, raw HTML blocks passed through, code spans classified `code addr` (`0x` + three or more hex digits), `code cite` (`0xADDR = 0xVAL`) and plain `code`, images with `{: .cls }`; every asset the markdown names inlined as a data URI (the files it does not name are left alone, a missing one is an issue and fails the build); a link to a sibling chapter mapped to that chapter's anchor, an external url printed as text (a note), both recorded in `issues[]`; the `sw-grid` placeholders filled from the manifest's palette words (a 9-bit `0RGB` word → its chip colour and `$rgb`); the directive set the later book tickets consume (`::audio{src=…}` a `preload="metadata"` player, `::map{level src width height caption}` a `guide-map` figure — a one-screen-wide button whose click opens the same SVG `<img>` at 1:1 in a full-viewport scrollable pane, Esc or the Close button back, arrow keys / Page Up-Down / Space / Home / End scrolling it (#566) — the optional `objects=` and `masks=` overlays (#567) inlined from their SVG files as a `<svg class="guide-map-layer">` inside a `<span class="guide-map-stack">` over the map's `<img>` (the map keeps its one data URI; the layer's `id`s are suffixed per placement with one build-wide counter; a masks layer's `<g id="mask-…" data-bit data-label>` groups become one checkbox inside the figure per type, `data-map-layer="mask-…"`, and the template script toggles the group's `display`; a missing or non-SVG layer file is a `missing-asset` issue) — and `::name{k=v}` a `data-*` hook div with `src`/`href` inlined); one data URI per asset: a file named twice keeps its bytes once, its repeating tags carry `data-asset="name"` and the page script fills their `src` from the first occurrence (#566); the page's stylesheet and filter/download script kept from the committed page (`GuideTemplate.cs`); the page name, bytes, sha256 and the counts printed; deterministic (no clock, no host path); exit 1 when an issue is not a note; and the figure kit (#571, `Analysis/Guide/Figures/`, `Analysis/Guide/README.md`): a chapter's fenced `blocks`/`edges`/`layout`/`figure`, `bands`, `records`, `bits` and `grid`/`signals` tables drawn in place as inline `<svg>` inside a `guide-figure` card — a block map, a chain, a flow or state diagram with back-edges (wires routed through the gaps between cells; a block with no cell is an error), spans to scale over an address axis, a typed record (bar to scale, byte ruler, field table), a bit plate and a timing graph with waveforms — with fatal audits (label over a block or a label, wire crossing a block, off the frame) and the `figures` count printed; a figure with an issue is not drawn |
| `guide check <guide-dir\|page.html>` | the built page graded as a self-contained book (#565): every `href` an in-page `#anchor` or `data:` (`href-off-page` — the 16 sibling-`.md` links the README's table of contents left fail here), every `#anchor` matched by an `id` (`dead-anchor`), every `src` a data URI (`src-not-inline`) that decodes structurally as its media type (`data-uri-bad`: PNG/GIF/JPEG/WEBP signature, MP3 `ID3` or frame sync, WAV, gzip or an `SNDH` magic for `application/octet-stream`), no `http(s)://` in any `href`/`src` (`external-url`), the optional `banned-tokens.txt` (one regex per line, `#` comments) against the page's visible text (`banned-token`, `banned-rule`), no `<ul>`/`<ol>` inside a `<p>` (`collapsed-list`), every `sw-grid` filled (`palette-empty`) and no unexpanded `::name{…}` (`directive-unexpanded`); every `data-asset` key bound to an occurrence carrying its data URI (`asset-unbound`, #566); prints the counts, the `failures[]` rows (`rule`, `token`, `detail`) and the decode statement (structural; no headless browser ran); exit 1 when a rule fails; and the page-level figure rules (#571): an inline `<svg>` carrying an `href`/`xlink:href` that is not `#…`, a `url(…)` that is not an `#id`, an `<image>` or a webfont fails `svg-external` (the report counts the `svgs` — the figure kit's drawings and the inlined map layers alike, so a layer carrying an `<image>` fails there), and a figure fence left as a code block or as text fails `figure-unexpanded` |
| `guide maps <levels.json> --images <dir> --out <dir>` | the stitched level maps (#564, `Analysis/Guide/LevelMaps.cs` + `RgbImage.cs`): reads a level-scenes JSON (`the-st/<game>/levels/<version>`: `screens[]`, `exits[]`, `level_defs[]`) and one 8-bit RGB screen image per screen (`map_NN.png`, 256 × `height_px`; the guide's truecolour PNGs are refused by the indexed `Assets/Png.cs` codec, so the tree's own RGB reader/writer handles them), places each rendered level's screens (`level_defs[]` records with a numeric `screens`; `screens: null` is skipped) by the stitch rule — BFS from `first_screen`: an edge A→B on `side` at row `x` with `entry_x` implies `x(B) = x(A) ± 256` and `y(B) = y(A) + (x − entry_x) × 8`, a back or self edge that implies another position becomes a labelled connector and never moves a screen, the canvas normalised to min x = min y = 0 — and writes three files a level: `level_<N>.png` (the screen images pasted at their rects, a 1-px `#FF00FF` outline per rect, a 7 × 7 `#00FFFF` marker glyph per exit and entry point, no text), `level_<N>.svg` (the PNG as a `data:image/png;base64,…` `<image>` under the `<text>` labels `level N` / `screen N`, the `#FFFF00` connector lines and their `side, row → target` labels; the SVG namespace is its only `http`), and `level_<N>.json` (`the-st/<game>/level-layout/1` from the scene's own schema: `source`, `bounds`, `screens[]`, `markers[]`, `connectors[]`); prints the envelope (`levels`, `files`, per level `png`, `bytes`, `width`, `height`, `screens`, `markers`, `connectors`, `sha256`); refuses by name (a missing image, a non-RGB or wrong-size image, an exit whose `next` is outside the level, a screen that does not place, a missing key or directory, an unknown option) with no file written; deterministic (two runs byte-identical, no host path); and the two overlay layers (#567): when the scene carries `spawns`, `collision` and `macro_tiles` and every screen its `macro_rows`/`tileset_selector`, it also writes `level_<N>.objects.svg` (a `<g id="objects">` with a `<g id="family-…" data-label data-count>` per `ObjectFamilies` entry — the one named table, keyed by the census name, the last family the catch-all for `object N` — one 8 × 8 symbol per spawn at `screen.x + x_px`, `screen.y + y_px`, and a `legend` group of swatches, names and counts in the map's corner) and `level_<N>.masks.svg` (one hidden `<g id="mask-…" data-bit data-label data-count data-rects>` per `MaskLayers` entry — `deadly` 0x04, `land` 0x02, `climbable` 0x20, `support` 0x80, `blocked` 0xD0; the merged `<rect>`s of the tiles whose mask byte has the type's bits, the tile numbers from `macro_rows` through the 256 × 16 `macro_tiles` table and the mask byte from the screen's tileset selector's 256-byte table; the per-tile mask, never the box merge); the report gains `objects` (spawns drawn), `maskTiles` (tiles counted over the five types) and `written` (its files), `files` counts 5 a level, and a scene carrying some of the three inputs and not all is refused by name |
| `rename <project> <old> <new> [--scope <function\|struct>] [--store <dir> --evidence <text>]` | the deterministic rename pass (#553): rewrites the declaration and every use in `decl/declarations.c` and `src/statements.c` for functions, labels (local and global), data blobs, variables (register aliases and stack slots), parameters, struct fields, structs, enums and tables; scope-aware, word-bounded, comments/listings preserved; unknown or ambiguous names, reserved/taken new names refused by name; proves `compile --verify` `equal: true` before writing (`{ok, verb, old, name, kind, address, [location], [scope], [offset], equal, written, [store]}`) |
| `retype <project> --address <addr> --name <name> (--type <u8\|u16\|u32\|s8\|s16\|s32> \| --struct <Name>) [--count N] [--until <typed literal>] [--store <dir> --evidence <text>]` | the deterministic retype pass (#553): declares the named region as a scalar, struct array or `[until S]` view, splits the covering view around it, rewrites the casts and member accesses at exact widths/offsets, keeps coverage exact; spelled/fixup bytes, extent outside the covering declaration and existing names refused by name; proves `compile --verify` `equal: true` before writing (`{ok, verb, name, kind, address, extent, type, count, [until], equal, written, [store]}`) |

`derived` The envelope: one JSON object on stdout (`{"ok":true, …}` or
`{"ok":false,"error":"…","where":…}`), exit code 0 or 1, `--out <file>` for payloads too large to read;
deterministic (byte-stable keys, no timestamps, no absolute host paths in the payloads) so an agent can
diff two runs.

### 7.2 The skills

`derived` The repo carries its agent skills under `.hermes/skills/` — eleven `the-st-*` skills beside
a `README.md` that lists them and holds the refresh loop: `the-st-68000-core`,
`the-st-analysis-toolchain`, `the-st-boot-instruments`, `the-st-disk-analysis`,
`the-st-game-revival`, `the-st-handoffs`, `the-st-host-layer`, `the-st-machine-debugging`,
`the-st-perf-measurement`, `the-st-research-studies`, `the-st-virtual-chips`. The generic method
skills (research, grounded citations, code review) live in the agent's profile, not here. The
profile holds a live copy of each of the eleven (`/opt/data/skills/<name>/`, two of them under a
category directory); the repo copy is the tracked authority and the profile copy the one sessions
load — the two are kept byte-identical (`diff -rq` empty, `rm -rf` + `cp -a`, never a file
overwrite, so a file the profile dropped does not linger in the repo). A third copy exists where
`init` put one: `the-st-software`'s four Rick Dangerous projects each carry
`skills/the-st-disk-analysis/`, refreshed from the same text.

`the-st-disk-analysis` is the end-to-end process of §7.4 with the commands of §7.1 — and the
references it loads: the reversible-C grammar and lowering rules (v2, the book form), the evidence
rule for names (a name is proposed only with the body fact that supports it, as the study's §5.6
derives it), the pitfalls of the study's §5 (relocation `1` bytes, desync-augmented censuses,
decimal selectors, `_dskbuf`), the per-step recipes and the reading order. The skill is written for
an agent that has the CLI on its path and the web to search; it is copied into the decompiled
project by `init`.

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
| `debug-cpu` | the registers, SR, PC (the adder), the next instruction at the CPU's own address (`AT`: address + words + text), the stack's top words |
| `debug-mem` | a window around an address: bytes, words, per-cell history |
| `debug-disk` | the FDC's registers, both drives, the last rows of the sector ledger |
| `debug-input` | the last bytes received on the keyboard ACIA with their instants and reading PCs; the installed vectors |
| `debug-emutos` | the PC (`Cpu.PC`, the adder) or `debug-emutos <addr>` resolved into the booted image's reversible C project (#447, S9): the function name, the statement's line in the project's statements, its address and text; `emutos: null` when the address is not a placed statement or the booted image has no matching project; no host path |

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
| `check-debugger` | boot of a real image: the sector ledger matches the sectors the boot sector's code names and the DMA destinations; dumps at a breakpoint sit at the true base (the base page reads back); the next-instruction projection on a literal ROM (#588) | S2 |
| `check-volume` | extracted bytes re-hash equal; a broken FAT chain is reported; a PRG's fixup count matches an independent count and no fixup sits 254 bytes after the previous one | S3 |
| `check-volume` section 10 | the CFG's relocated-pointer seeds are the code/data gate's (#456): a literal RICK-shaped PRG (one `rts` entry, four relocated pointers into the TEXT blob) gives the CFG one function (the entry) and the decompiler one placed function and the blob `u8 d_0001001E[40]`; the coverage row is code 2 / unknown 92 (not code 14 / unknown 80), the unknown range 0x1001E/64 with its reason, and CLI `cfg` agrees — 64 `  ok  ` | #456 |
| `check-disasm` | a listing re-encodes to the same bytes; zero instructions the encoder refuses on the sample; a function known from a string is found from the entry alone; the coverage is counted | S3 |
| `check-reversec` | a literal fixture PRG: bytes → C → bytes equal (TEXT, DATA, relocations, header); after renaming/typing declarations the same bytes; a deliberate wrong statement is reported at its address; the v2 emitter (statements, heads, views, structs, enums, `[until S]`) round-trips; the rename and retype passes cover every declaration kind, refuse unknown/ambiguous names by name, and keep the project directory `compile --verify` `equal: true` with store rows lint-clean; section 11 (#604) grades the frameless sp rule, section 13 (#625) the TOS sysvar address spelling, section 14 (#595) the register-alias local rule, section 15 (#669) the contraction's old-spelling refusals and the CLI refusal of `--notation old` — 185 `  ok  ` | S4, #553, #595, #604, #625, #669 |
| catalogue sugars (§8, §11 of `check-reversec`) | the 856-row registry keyed by the catalogue; thirty-five sugar statements (eight OS-call variants with `pea()`/`clr()` pushes and the five stack adjusts, twenty-seven chip idioms in four address encodings) compile to hand-written 68000 words and the decompiler matches only exact bytes; non-matching sites stay raw with their annotations; the census reports tier 3 by class; thirteen named compile errors at their lines; section 11: the four EmuTOS-sourced GEMDOS rows (Cconos 0x10, Cprnos 0x11, Cauxos 0x13, Super 0x20) and the packed-Pea BIOS/XBIOS calls (`_selpack`/`_pack`, both shapes, prefix-pushed form, five stack adjusts) compile to hand-written words, decompile to one statement each and round-trip equal; GEMDOS 0x16 / XBIOS 11 / XBIOS 255 stay unrowed named refusals — 102 `ok` | S8, #461 |
| `check-lowering-table` | the instruction equivalence table (#550, `design/reverse-c-notation.md`): 1 839 rows over 77 decodable families (726 operator, 1 113 intrinsic; the v2 templates add the typed literals, bare registers and `sr` conditions of #553), derived from the 65 536 first words × 12 extension probes through reader → `RenderStatement` → `Lowerer` → `InstructionEncoder`; the 15 modes are `OperandKind`; every row's spelling lowers to its witness and its fallback lowers too; the census agrees with `LoweringTable`; the zero-extension sweep lands on a row; the document's generated block parses back and is byte-identical to the generator's — 17 `  ok  ` | #550 |
| `check-assets` | binary → PNG → binary identical; the palette equals the committed frame's at the frozen instant; the PSG writes' first frames equal a known-good player; the tilemap renderer (`#518`: a literal two-tile tileset and a 3 × 2 cell grid — composed pixel sha256, the PNG read back pixel for pixel and `--png-roundtrip`, the rows text, byte-identical second run, `--scale 2`, `--index-mask 1`, the refusals); `Channels.PsgRegisters` equals the bus-wire capture's writes in register and value, and `check-sound` compares the anchors with the decoded bus-wire cycles record for record, instant for instant (#451); the STE DMA capture (#450): a literal 68000 program's 15 programmed-state writes, three completed `FrameBlock`s equal to `FrameSnapshotProjection.Of`, the literal buffer's `SREQ`/`SLOAD` words and the Microwire/LMC commands, the reset 60 Hz field's block cut at 534 416 ticks; the animated GIF writer (#568): three literal indexed frames written to a GIF89a and read back through the tree's own reader — canvas, the 16-entry colour table equal to the palette's own 8-bit colours, every frame's indices, per-frame delay 4 cs, one NETSCAPE2.0 loop block with loop 0, transparent index 0 on every frame — the byte-identical second write, the 2× nearest-neighbour scale, the negative proof (a corrupted signature refused, a colour-table byte unequal, an LZW byte a different picture), the CLI verb's play order, `--palette-file`, `--write` and its refusal of a frame the file does not carry — 120 `  ok  ` | S5, #450, #451, #518, #568 |
| `check-input-map` | one injected scancode changes the state and is attributed to its reading PC; the uninjected run's frame equals the injected run's up to the key | S5 |
| `check-input-inject` | literal fixtures only (#490, the S4 input instrument): the raw schedule parser (`MAKE:DOWN:UP`, `PORT:LEVELS:DOWN:UP`) and its named refusals (malformed triple, make above `$7F`, port outside 0–1, levels bits 4–6, down not below up, frame outside `[0, frames)`); a bare machine's polling handler with one scancode make/break and one port-1 stick `$80` trigger + release through `RawInjection.Post` (`Controllers.Press`/`Release`/`Stick`) — the ledger's `$14`/`$94`/`$FF`/`$80`/`$FF`/`$00` bytes all read at the handler's PC, the state byte `$94` then `$80`, the control run untouched; and `keys --floppy` over a literal ROM loader (FDC sector 1 → `$080000`, jump) and a literal 368 640-byte `.st` whose boot sector polls the ACIA — exit 0, the `injected[]` rows, a byte-stable payload with no host path, the ledger attributed to the boot program's reading PC `0x08005C`, `--out`, the same schedule without `--floppy` logging no byte, and a make above `$7F` refused ; and #519's run conditions on the same verb, on two literal 256 KiB ROMs (a level-4 VBL counter guest at `$400` up to six, at mask level 2 — the SCU's HBL is level 2, #531 — and a `bra.s *` spin): the condition parser's refusals (malformed triple, RAM window, 16-bit width, odd address, `LO > HI`, `--peek` frame 0 or past `--frames`, `LEN` 0, `--peek-diff` with no `--peek`); a peek sweep every boundary giving the fixture's own count; `--expect` stopping at the counter's own boundary with `stop {reached, frame, kind:"expect", condition}` and the `peeks[]` row there, the mask ANDing the value (`000F:0016` holds on `0006`), a never-held expect → `ok:false`, exit 1 and `--out` keeping it; `--stop-when` and `--stop-when-pc` (kind `stop-when`/`stop-when-pc`, exit 0), an `--expect` cut short → `ok:false`, exit 1; `--peek-diff`'s six change lines in the text file while the JSON stays JSON — 44 `  ok  ` in ~59 s inside a stated 120 s budget | #490, #519 |
| `check-citations` | literal fixtures only (#517, v2-shaped by #553): a project document (a ROM manifest, typed declarations — two arrays, a `[until 0xFFb]` view, a packed struct with fields, a typed scalar, an enum — and three v2 functions with parameters, locals, `uses(...)` and labels), a store and a ledger under the temp directory beside three markdown guides: the clean guide's four counts (2 files, 12 address tokens, 5 pairs, 11 mentions, 0 unresolved) and exit 0; the vocabulary's counts (3 functions, 6 declarations — three arrays with the 32-byte array and the `[until]` view kept, the 240/256 blob skipped — 1 store name, 4 measured PCs); the dirty guide's three unresolved rows (a `name` at a wrong address, an address inside the skipped blob, an unknown symbol) and exit 1; both sides of the five-hex-digit rule and the pair/mention split; a name placed at two addresses unresolved; `excerpt`'s verbatim fenced v2 block and its two named refusals; the book form (`--book` drops only the listing; `--lines 4..6` slices; an out-of-range, a reversed range and an unknown option refused by name; a chapter's head fence and slice match, a trimmed block and a fragment carrying a listing are two unresolved rows); `--out`, determinism, no host path — 22 `  ok  ` | #517, #553, #576 |
| `check-guide` | literal fixtures only (#565, #566): a three-file fixture guide (`README.md`, `00-manual.md`, `01-game.md`), its PNG/MP3/SNDH/SVG assets and a `guide.json` manifest under the temp directory — the build's counts (2 files, 3 chapters, 1 image, 2 players, 1 download, 1 palette of 16 chips, 3 directives, 4 assets, 1 address span, 1 citation) and the page's shape (chapter links mapped to `#manual`/`#ch-01-s1`, the heading ids, `code addr`/plain/`code cite`, the fenced block left plain, the palette filled `$600`→`#cc0000`, the nested list inside its item, the `::map{…caption}` figure — open button's one `<img>` with the inlined SVG, aria-label, width/height, close button, hint, figcaption — the `::audio` player, the chrome); a file named twice inlined once (one SVG data URI, two `data-asset` references, the second without `src`, the page script's asset map); two builds byte-identical, no host path, `--out`; the check clean with its decode statement and its counts (3 srcs, 4 data URIs); each rule red on a broken copy — a `.md` href, a dead anchor, an external url, a truncated data URI, a non-inline src, an empty palette, an unbound `data-asset` key, an unexpanded directive, a list collapsed into a `<p>`; the banned-token list (a match, a miss, a malformed rule, and the same list applied to a page named by its own path); a missing asset failing the build, an external link printed as text and left a note, a page-less directory and an unknown command refused by name; the map overlays (#567, sections 11–13) — a one-level overlay scene's `guide maps` (5 files, `objects` 7, `maskTiles` 160, the objects layer's family groups with their counts and the guard circle at (20, 12) and pickup square at (265, 33), the screen placed at (256, 8), the legend; the masks layer's five hidden groups with their bits, tile counts, rect counts and merged rects; a spawns-without-collision scene refused by name), a layered fixture guide's `guide build`/`guide check` (the stack, the inlined layer with its ids suffixed per placement, one checkbox per mask group with its bit, the script's toggle, 4 inline svgs, clean) and two refusals (a layer carrying an `<image>` failing `svg-external`; a missing overlay file as `missing-asset`, build exit 1); and `guide maps` (#564): a two-level fixture scene (level 0 = three screens in a chain, level 1 = two screens with a self-edge and a back edge, level 2 = the epilogue with `screens: null`) with five 256 × 32 solid RGB screen images — the build's counts (2 levels, 6 files, the epilogue skipped), the layout JSON (the rects from the stitch rule, 7 markers a level with the positions recomputed from the exit table, level 1's self and back connectors labelled), the PNG (bounds = size, interior pixel = the screen's colour, edge pixel = the line colour, marker point = the glyph colour), the SVG (the PNG embedded byte for byte, the labels, the two connector lines, no host path, no `http` but the namespace), two runs byte-identical, and the refusals (a missing image with no file written, a wrong-size image, a truncated PNG, an exit outside the level, a screen that does not place, an indexed PNG, a missing key, directory, `--out` or unknown option) — 63 `  ok  ` | #565, #564, #566, #567 |
| `check-guide-figures` | literal fixtures only (#571): a two-file fixture guide whose chapter carries one figure of every kind — a block map (`blocks` + `edges` + `layout` map), a chain (declaration order), a flow with a back-edge, an address layout (`bands`), a typed record (`records`), a bit plate (`bits`) and a timing graph (`grid` + `signals`) — each read back from the page's inline SVG against the rows that declared it (boxes, wires and markers, labels, legend, ruler, bit cells, waveforms), the build's `figures` count (7), two builds byte-identical and the check clean with 7 `<svg>`; one tiny fixture per failure class, each failing the build for its own reason and naming README.md and the line — an unknown layout, a `blocks` fence with no `edges`, a missing column, a number that is not a number, an edge naming a block that does not exist, a block with no cell, a band ending before it starts, a field past its total, a signal off the grid, two lanes on one row, two segments of one lane overlapping, a repeat past the line, and a drawing whose labels cannot fit — plus each check rule red on a broken copy of the page (`<image>` and a webfont inside an svg, a figure fence as code and as text, and a banned-token rule reading a figure's own label) — and a records figure of two records including `SpawnRecord`, its header row pinning the byte total right-aligned at the bar's end (x 624, `text-anchor="end"`), clear of a long name (#650) — 31 `  ok  ` | #571, #650 |
| `check-seam-debug` | the debug verbs and projections round-trip over a fake transport and refuse loudly; no Machine type in any payload | S6 |
| `check-st-calls` | the three trap shapes resolve to their catalogue rows with signature, argument locations and result; a constant hardware write resolves to the register row and the field meaning (PSG select, palette, shifter mode, MFP enable, ISR ack, vector install) and names the subscription; the row census; the CLI `library` verb; the four new GEMDOS rows (Cconos/Cprnos/Cauxos/Super) resolve with their EmuTOS provenance and the unrowed selectors stay null — 48 `ok` | S7, #461 |
| `check-probe` | the replay probe's literal fixture (a 256 KB fake ROM with a tiny guest program, two literal 720 KB disks): the CLI envelope and its key order; `frames.csv` header and rows; `trace.txt` format and window; the call ring's header, entries and chip counters; `ram-F.bin`/`ram-hit-H.bin`; `peek.txt`; `picture-F.ppm`; `--insert-at` swapping media changes guest RAM; `--call-from` installing late; the Debug-only cycle watch and the Release binary's named refusal; neutrality against a plain machine run (same instructions, pc, machineTime, 1 MiB RAM and picture digest); the `hatari-oracle.py --self-check` — 42 `ok`, Debug harness, ~25 s | #472 |
| `check-sound-record` | `analysis-cli sound-record` over literal fixtures (a 256 KB "ROM" whose 68000 program selects the 50 Hz field, writes a PSG tone and programs the LMC1992's selector through the Microwire; the same program with those writes removed as the silent control): `--out`'s small envelope and payload keys; the WAV's RIFF/WAVE header, PCM 16-bit stereo at the asked rate, length N × rate / 50 within one block, non-zero samples on both channels (the block's own stereo pair); the per-frame log `{frame, blocks, samples, peeks}` with `blocks` equal to the machine's own `Sound.BlockCount` (5 008, not 5 000) and a peek answering the guest's counter; `--from-frame`'s window; `drops` = 0; two runs byte-identical; the named refusals and the reader refusing a mutated header — 33 `  ok  `, Debug harness, ~8 s | #516 |
| `check-sound-render` | the whole channel table rendered (#561) over literal fixtures (an 8 070-byte driver whose 29 bookings are 9 songs, 17 effects and 3 timer lanes, a body image holding the timer streams, and the chip's tone fixture): `YmLevels` equals `Ym2149Volume` for all 32 768 triples and the four-to-five map; the synth's levels equal the machine's block for one PSG tone (0 and 17 344, the block through the machine's own LMC gain) and the square toggles once per period ($11C); all 29 render, end on the engine's own rule and are non-silent, with the negative proof (a timer lane whose stream is a zero byte is silent and the row's predicate says so); two renders byte-identical; a song's replay-1 loop is one tick shorter than its replay-0 end; an effect ends when its voice's flag bit 7 clears; the Timer A ISR's rate (TACR 6 / TADR 5 = 4 915.2 Hz), its lane longwords as R8/R9/R10 and its zero-byte stop; `assets sndh render`'s envelope, its 29 WAVs read back through `Wav.Read`, the catalogue, the second byte-identical run and the named refusals (`--wav` without `--booking`, `--booking 29`, a timer lane with no `--body`) — 24 `  ok  `, Debug harness | #561 |
| `check-trace-diff` | `analysis-cli trace-diff` over inline literal fixtures: a clean match with symbol-loading noise filtered, a one-instruction divergence (opcode, pc and a short stream), the per-PC/loop/spin counts, the field anchor, the RAM diff in every §1.4 class, the frames-CSV lag-4 repeat and non-repeat, and the error envelopes — 18 `ok` | #472 |
| `check-rebuild` | literal fixtures only (`#478`, S5): a 368 640-byte FAT12 `.st` at the owner image's geometry (80×1×9×512, BPB 512/2/1/2/112/720/$F8/5/9/1) with a contiguous file (`HELLO.BIN`, chain 2→3), a fragmented one (`FRAG.BIN`, chain 8→5), a same-named copy in `AUTO`, sentinel tails: `VolumeWriter.ReplaceFile` reads back equal through a fresh volume, the diff census keeps every changed byte inside the file's own clusters below its Size, the boot sector / both FAT copies / root directory / other files byte-identical, the last partial cluster's tail kept, the fragmented chain written at cluster 8 then 5 with its contiguous neighbour untouched, the refusals (size change 1499/1501, missing path, directory) leaving the image byte-identical; `StWriter.Encode` verbatim and refusing 368 639 bytes, round-tripping through the reader; `rebuild` end to end (init + compile --verify, both same-named entries replaced, three files preserved, image sha256 equal, geometry, no host path, byte-stable, `--write` equals the input, `--path` selects one, missing entry and size-change volume `ok:false` exit 1 with no output) — 39 `  ok  ` | #478 |
| `check-depack` | literal fixtures only (`#479`): a hand-built packed GEMDOS PRG (TEXT 60 B, absflag `$FFFF`, 4-byte trailer) whose stream covers all six tokens (short/long literal runs, copies of 2/3/4/longer bytes, overlapping copies, the refill sentinel crossed eight words deep, 11 words consumed) decodes to a literal 52-byte PRG (bytes, sha256 `3483f003…`, header magic `601A`/tlen 20, `PrgFile.Parse` clean, a different dead second seed at `text_end - 8` decoding identically); `analysis-cli depack` envelope, determinism, no host path, `--out` writing the PRG with stdout keeping the depack object; eight named refusals (not a PRG, TEXT length not fitting, outlen below a header, stream past TEXT, copy beyond the written output, literal past outlen, decoded magic not `601A`, decoded sizes too big) through `InvalidDataException` and the CLI's `ok:false` exit 1 — 22 `  ok  ` | #479 |
| `check-reversec` section 10 | a literal ROM: a decoded `move.l #handler,vector` seeds the CFG, the unknown bytes carry reasons, the ROM manifest carries the whole image, the round trip equals the 24 bytes, a symbol names a function entry or data piece (RAM sysvars name nothing), two decompiles equal, the manifest round-trips through the JSON, a wrong statement is reported at its address, the CLI `decompile --symbols` / `compile --verify` / `init --rom` path | S9 |
| `check-reversec` section 11 | a frameless function's sp-relative parameters (#604): the sp delta rule (push −4, pop +4, addq.l #2,sp +2, lea −4(sp),sp −4, movem d0-d7/a0-a6 −60, jsr/rts 0, unlk unknown), the compiler rebasing a slot at entry offset k to k − delta (hand words 2F03 302F 0008 3F40 000C 261F 4E75), the refusals (sp + 2 return-address overlap, a use after unlk), the emitter naming `inout u16 arg_04 @ sp + 4` and the `u32 arg_06 @ sp + 6;` local from a literal ROM, and the raw fallback after an unknown sp change — 5 `ok` | #604 |
| `check-reversec` section 13 | the TOS low-memory sysvars (#625) and the Line-A block (#636): the generated table carries tosvars.ld's 83 addresses minus the ambiguous 0x400 (82 rows: RESVALID, RESVECTOR, PROC_LIVES), the rewrite spells a cast / `abs_l(...)` / `pea(...)` / `lea(...)` address by name, a value-position number equal to a sysvar address (a movem mask, a comparison constant) and the ambiguous 0x0400 are left alone, `ApplyConstants` + the lowering reproduce the original words (`2038 042A`, `2839 0000 04C6`, `4878 0380`), and the wrong width is refused by the word comparison; #636: `EmutosSourceNames.LineAVars` carries bios/lineavars.S's 112 single-label addresses (V_REZ_HZ 0x20BA, SEEDABORT 0x213C) and refuses the ambiguous 0x20C6/0x20CA, the rewrite spells `abs_l(0x20BA)` as `abs_l(V_REZ_HZ)` and the Line-A half of the both-table statement (`V_BAS_AD` untouched, `abs_l(0x20A4)` → `abs_l(V_CUR_AD)`), and `d4 = *(u16*)abs_l(V_REZ_HZ)` lowers to `3839 0000 20BA` — 6 `ok` | #625, #636 |
| `check-reversec` section 14 | register-alias locals (#595): a word-only pair gets `u16 reg_d0 @ d0; u16 reg_d1 @ d1;` and spells the names; a mixed register (word + `moveq` long) gets no declaration and stays raw; a `moveq`-only register is `u32 reg_d2 @ d2;`; an index mention (`lea 0(a1,d0.w),a1`) is named when the lowering is the same words; a save/restore-only register is `u32` with `push(reg_d2)`/`pop(reg_d2)`; a refused named lowering (the dynamic bit register of `btst`) leaves the register raw; the EmuTOS worked example `meminit_cont` names its long-only `d1` (`u32 reg_d1 @ d1; a0 += reg_d1;`) and keeps its `moveq`+word `d0` raw — 7 `ok` | #595 |
| `check-emutos-reversible` | the real 256 KB UK image: the symbol-seeded CFG coverage (177 948 code / 1 262 data / 82 934 unknown bytes in 439 listed ranges, 1 287 functions, the stub's handlers), the plain and symbol-named v2 decompiles both rebuilt byte-identical to the image (sha256 `3bfdc561…`), their census (53 218 instructions, 52 868 statements, 1 276 functions, 89 372 data bytes, 1 019 of 1 199 symbols resolved, 485 tier-3 instructions), two decompiles byte-identical, the init directory, a tampered statement reported, the shipped artifact (3 977 968 B v2 project, 842 479 B gzip, GPL-2 notice, 52 868 statements) regenerated byte-identically through the default v2 emitter and embedded in the Emulator — 71 s on a loaded host inside a stated 120 s budget (row in `validate.sh`) | S9, #602, #623, #624, #669, #690, #714 |
| `check-machine-vocabulary` | the S7 catalogue is the vocabulary: 89 `HardwareRegisters` rows + 16 palette + 16 halftone words as `MachineRegister` at their 68000 addresses, 52 vector slots as `MachineVector`, 16 PSG + 16 MFP sources + 24 MFP registers, the documented value sets, 272 unique enumerators; `MachineObjects.Header()` carries the block; the shipped EmuTOS project carries the 14 machine enum types and the 7 EmuTOS domain enums (505 enumerators), names 189 hardware operands and 41 vector slots, declares `FontHead`/the typed tables, `bios_ent`/`bios_vecs`/`xbios_ent`/`xbios_vecs`, `struct KeyTbl _keytbl_uk` and its six tables, 1 788 source-named body stack slots (115 `arg_XX` left), `_aestrap` and the cookie/magic/TRAP #2 names; #618: 25 static C functions named (0 `sub_` + 2 `run_` left), 1 996 parameter rows, 20 `MCH_`/`VDO_` references, 140 `out`/`inout` head parameters (#729), `_disk_rw`'s three head parameters with the tail-call stores raw; #622: 142 continuations named `<owner>_cont`, 2 `run_` shared tails left, `_lookup_builtin`'s `argc`/`argv`; #623: 79 more `sub_` heads named (62 tree-unique static C functions, 3 through a matched caller, 14 `strcpy` inline copies), `_flopio`/`_strcpy`/`_conout` and their parameters, the source agreement for `flopio`/`iorec`/`strcpy`; #624: `_set_dma_addr`'s `in u32 addr @ sp + 4` head parameter with `addr_b1`..`addr_b3`, the `x`/`c` flag-named slots, no flag declarations in the header; the source agreement for `flopio`/`iorec`/`strcpy`; #625: the 82 TOS sysvars read back from `tosvars.ld` (0x400 ambiguous, collision-free), `enum TosSysvar` declared and 69 names spelled in 267 statements; #636: the 112 Line-A names read back from `bios/lineavars.S` and `etos256uk.sym` (117 labelled addresses / 122 labels, 5 ambiguous refused, 116 B symbols / 112 addresses agreeing, collision-free with the vocabulary and the sysvars), `enum LineAVar` declared and 104 names spelled in 642 statements (the 4 used ambiguous addresses raw); the generated table agrees with the source tree (the source files above); #622 item 5: the source-named data pieces (483 pieces = 55 named / 15 839 B + 428 `d_` views / 73 533 B; the font glyph tables, the chardev dispatch tables, the VDI blit tables, the OS header words, the NatFeat cookie record, EmuCON2's `cmdtable` and 22 `help_*` arrays); #654: `struct NatFeatCookie _natfeat_cookie @ 0x00E0A552` beside `struct Command`, the NatFeat function gone; #714: the T rows on data stop seeding code (`struct GemMupb _ui_mupb @ 0x00E3EC2C`, the string literal at `0x00E08C98`, the NatFeat name table at `0x00E0A580`, the icon text word at `0x00E3AC28`, the zero tail `u8 __data[5064] @ 0x00E3EC38`, the cli/cmdparse.c message literals at `0x00E3E540` as `u8 d_00E3E53E[78] @ 0x00E3E53E`), 0 `sub_` + 2 `run_` left; #690: 45 more `sub_` heads named — 29 on the deeper matcher (complete bodies, macro-expanded calls and data, OS-call sugars, constants, instruction shape; the compiler's `get_fdc_reg`/`fdc_start_dma_read` constant-propagation copies) and 16 object-scoped candidates accepted by the owner's ruling — `_int2bcd`/`_bcd2int`/`_monstersetdt`/`_decode_error`/`_fdc_start_dma_write`/`_select_drive`/`_get_key` and their parameters; the third sitting: 26 `.S` local labels and 35 static C functions named (`_vbr_ok`, `_call_err`, `_w_getxptr`, `_ide_read`, `_get_ciconblkptr`, `_app_revit`, `_detect_cpu`, `_pair_start`, `_gem_if0`, `_gem_if`, `_install_window_icon` and their parameters); the fourth sitting: the last 55 C-object heads (`_VALID_PARTITION`, `_ata_identify`/`_ata_request_sense`, `_ide_rw_start`, `_handle_atapi_device`, `_do_viewmenu`, `_bit_blt`, `_dos_sdta`, `_find_pos`, `_set_mouse_form` and their siblings) and the cmdparse.o seed filter, 1 978 parameter rows; the fifth sitting: 8 continuation slots (`_ata_request_sense_cont`, `_flopfmt_cont`, `_ide_rw_cont`, `_fs_input_cont`, `_ob_sst_cont`) and 3 `.c` definitions whose line info pointed at an inline header (`_set_ctrl`/`_get_ctrl`/`_set_all_files`), 1 989 parameter rows; #724: the stack-pointer offset along the run's own CFG edges in the emitter and the compiler (`_fm_keybd`'s `pnew_obj @ sp + 14`, `_disk_inquire`'s five `inout` parameters at 4/6/10/14/18, `_linea_blit`/`_gsx_graphic` `inout @ sp + 4`); #729: the offset across a run's boundary by one whole-image fixpoint in the emitter and the compiler — a shared tail's interior block and a continuation's base, head-relative (`_ide_rw`'s `count @ sp + 10` and `need_byteswap @ sp + 18`, `_gsx_xline`'s `ptscount @ sp + 4`, `_ata_identify`'s `dev @ sp + 4`, `_ide_rw_cont`'s `arg_32`/`arg_3e`/`arg_42` head parameters); the sixth residue sitting (#690): an assembly entry with a C prototype (`_run_calibration` `loopcount`, `_psetup` `p`/`codevalue`, `_normal_blit` `vars`/`src`/`dst`) and the folded clone `_find_pos` `pos`, 1 903 body slots = 1 788 named + 115 `arg_XX`, 140 `out`/`inout` head parameters, 557 raw `(sp + 0x…)` accesses, 1 996 parameter rows — 29 `ok` | #602, #614, #618, #622, #623, #624, #625, #636, #654, #690, #714, #724, #729 |
| `check-emutos-step` | the project's address ↔ line bijection over 52 898 statements, `debug-emutos` at `_main` 0x00E00030 and the live PC, `emutos: null` off-project, a named error on a malformed argument, no host path, and a boot-sector `trap #13` step landing on `_biostrap` 0x00E00BB2 — 41.6 s inside a stated 120 s budget (row in `validate.sh`) | S9 |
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

`derived` The EmuTOS 1.4 reversible C project (#447, S9; landed 2026-12-20; #554 the v2 migration;
#602 the machine vocabulary, typed ROM data and the guide). The 256 KB UK image
(`roms/emutos-1.4/etos256uk.img`, 262 144 B, base `0x00E00000`, sha256 `3bfdc561…`) is decompiled from
its own symbol table (`etos256uk.sym`/`.src`): the symbol-seeded CFG covers 177 948 code bytes, 1 262
data bytes and 82 934 unknown bytes (439 ranges, listed with address and reason; the start-up stub's
`movec` at `0xE00070` is not a 68000 instruction), with 1 287 recovered functions; the two vector
handlers `0xE00074` and `0xE00088` come from the stub's own `move.l #handler,vector` instructions (no
symbol names them). The shipped v2 project has 53 218 instructions (tier 1 24 515, tier 2 28 218,
tier 3 485: 90 OS-call sugars over 440 instructions — the three GEMDOS Super sites #461 turned into
sugars — and 45 machine idioms) in 52 868 statements, 89 372 data bytes (172 772 code bytes), 1 276
functions (the four data symbols EmuTOS's linker spells `T` — the three font headers and the
version string — are declared as views instead of decoded as bogus functions since #602, the
`T`-spelled NatFeat cookie record since #654, and since #714/#690 the GEM_MUPB record and the five
data-only `T` rows — a string literal, the NatFeat name table, an icon text word, the cmdparse.c
message literals and the zero tail — seed no code), 1 019 of
the 1 199 image symbols resolved to a function entry or data piece, and two decompiles are
byte-identical; the legacy `--notation old` emitter and its 54 528/54 178/1 287 census are retired
by #669. The
declarations carry the machine vocabulary (14 enums, 272 enumerators: every hardware register,
vector and documented value set from the S7 catalogue) and the ROM's `FontHead` structs, typed
tables and version bytes, `bios_vecs`/`xbios_vecs` and the UK `KeyTbl` — and since #622 item 5 the
source-named data pieces the symbol table does not carry (the font glyph tables, the character
and VDI dispatch tables, the OS header and NatFeat cookie records, EmuCON2's command table and help
arrays, and the GEM_MUPB record: 55 named pieces of 15 839 bytes beside 428 `d_…` views of 73 533 bytes); 189 hardware operands and
41 vector slots are spelled by the machine enums, and the frameless functions name their stack
arguments (#604; #614; #618; #622; #623; #624; #690; #724; #729: 1 788 of 1 903 body slots carry a name — the
EmuTOS source parameter or a `<param>_b<k>` byte view — and 115 keep `arg_XX`, 94 heads carry 140
`out`/`inout` parameters and 23 carry a read-only `in` byte-view parameter (25 `in` parameters),
557 raw sp accesses left, 239 static C names and 26 `.S` local labels matched, 142 continuations
named `<owner>_cont`, 0 `sub_` + 2 `run_` generated names left). Since #595 the emitter names single-width data registers: 1 873
`u8|u16|u32 reg_dN @ dN;` locals in 943 functions (937 `u16`, 850 `u32`, 86 `u8`, 9 294 mentions)
with every mention in the function spelled by the name; the 3 remaining single-width pairs whose
named lowering the compiler refuses (the dynamic bit register of `btst`/`bset`) stay raw. The tier
split moved 25 592/28 442 → 25 794/28 240 while instructions, statements and functions are unmoved; #714's seed change moved them to 24 525/28 238 with instructions 53 248, statements 52 898 and functions 1 277, and #690's fourth sitting moved them to 24 515/28 218 with instructions 53 218, statements 52 868 and functions 1 276.
`compile --verify` rebuilds the image byte-identically (one `image` segment; rebuilt sha256
`3bfdc561…`) on the shipped project, the plain and symbol-named v2 projects, and the init
directory. The shipped artifact is `roms/emutos-1.4/etos256uk-reversec/` — `project.json` in the
v2 notation since #554, 3 977 948 B (sha256 `cc86567f…`), `project.json.gz` 842 495 B (sha256
`04b071e5…`) embedded in `TheST.Emulator`, `LICENSE.txt` (GPL-2, 17 987 B), `README.md`,
`guide/` (the EmuTOS book) — regenerated byte-identically by `scripts/build-emutos-reversec.sh`. The
seam projection `debug-emutos` resolves a PC through it (52 868-statement address ↔ line bijection;
a boot-sector `trap #13` step lands on `_biostrap` 0x00E00BB2). Two fixes it needed: `MachineHost.StepInstruction` now widens its slice horizon per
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