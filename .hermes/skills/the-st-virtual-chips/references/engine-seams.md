# Engine seams: how a chip runs, wakes and is tested

Everything here is `src/TheST.Machine` (the `Chip`/`Engine` pair) plus the harness's bench pattern. Read
ADR 0008 alongside it; this file is the working distillation.

## The chip's five verbs

| verb | suspension | when to use |
|---|---|---|
| `Advance(n)` | none | internal work between two contacts; never carries the clock past the next read or write |
| `Write(t, ch, mask, value)` | none | a level or a register record; `t <= MachineTime` applies inline and fires subscribers, a future `t` enqueues |
| `WriteAndWait(t, ch, mask, value)` | always | the writer must resume behind everything its own record set running |
| `ReadAt(t, ch)` | only when `t > Clock` | a date the chip computed; resolves on the stack otherwise (the fast path) |
| `ReadNext(from, ch)` | a subscription | "resume me when this wire next changes at or after `from`" |
| `WaitFor(t, ch, seq)` / `WaitFor(t, ch, seq, ch2, seq2)` | a date **and** subscriptions | the shape every state machine wants: whichever fires first resumes the chip and the rest go stale |

`Chip.Clock` is set by the resume, so a suspended chip is dated in the past; a register access from the bus
must take the **bus cycle's instant** as an argument (the MFP's `Register(offset, value, isWrite, instant)`
is the model) and stamp everything it arms with that, not with `Clock`.

One coroutine per chip. `Arm`/`Disarm` bump a token per resume, so two independent `async` frames on one
chip silently kill each other — an assertion inside the dead one is never observed.

## The problem: a bus write cannot wake a chip that awaits a date

A chip's register file is answered *synchronously* (the System Control Unit calls it inside the CPU's bus
cycle and needs the value on the lanes at that instant). So the write itself is the only moment at which a
command arrives, and a coroutine sitting in `ReadAt(nextDate, anything)` has nothing to be woken by.

The shapes that work:

1. **A wire the writer drives** — correct when the board has one: the SCU writes `MFPCS` at the bus instant
   and the MFP's coroutine subscribes to it (`TimersAndEvents`). Prefer this when the crossing exists.
2. **The chip's own command log** — correct when the select never leaves the chip (the Disk chip's `FDCS`
   and `FDRQ` are internal by the partition, so there is no wire to put the record on). Declare it in
   `Channels` as an internal `Channel`, `Write(instant, log, 0xFFFF, command)` from the register's write path,
   and let the coroutine `WaitFor(date, log, seq)`.

```csharp
// the write side — answers synchronously, then fires the log
public ushort Register(int index, ushort value, bool isWrite, long instant)
{
    if (!isWrite) return ReadRegister(index, instant);
    /* …store, compute the stale value, … */
    if (index == CommandRegister && (!_busy || IsForceInterrupt(value))) Write(instant, Channel, 0xFFFF, value);
    return 0;
}

// the run loop — consume the newest pending command, else sleep on the motor's date
async ValueTask Run()
{
    while (true)
    {
        if (TakePending(out ushort command)) { await Execute(command); continue; }
        if (Clock >= _motorOffTick) { StopMotor(Clock); continue; }
        await WaitFor(_motorOffTick, Channel, _commandSeq);
    }
}

// every wait inside a command is preemptible
async ValueTask<bool> SettleAt(long instant)
{
    if (instant > Clock) await WaitFor(instant, Channel, _commandSeq);
    return !Superseded() && !_aborted;
}
```

Mechanics that decide whether this works:

- `Engine.Log(channel)` keys an **internal** log by the raw channel id, while `Anchor(...)` remixes it with
  the chip id (`(chip.Id << 8) | slot`). So an anchored register log is per chip and never shared, and a
  `Write` to a declared internal channel is a real log shared by id — pick a slot no other chip uses.
- `AppendAnchor` does **not** fire subscriptions; `Write` does (`SubscribersFor` handles both kinds). That is
  the whole reason the command log wakes the chip and an anchor cannot.
- The engine's assertion 2 counts live wakes from the queue *and* the subscription store for every kind of
  channel, so a self-subscription is accounted for like any other; assertion 7 (`instant >= chip.Clock`) and
  the wire-write rule (`instant >= MachineTime`) are the two that bite a register path.
- Reserve the sentinel problem: a `_writtenAt` array initialised to `long.MinValue` overflows any subtraction.

## A subscriber to a level wire

A level wire (the CPU's `/RESET`, a strobe held for a span) is not a command log: it changes at **both**
edges, the assert can land while the chip is asleep, and the *level at the chip's clock* — never the record's
carried value — is what the part must act on. Five rules decide the code.

**Arm it on the wait the chip already has, and grow that wait's arity if it is full.** The multi-input
`WaitFor` carries four event channels and a chip like the MFP uses all four (`MFPCS`, `DE`, `SINT`,
`FDINT`), so the fifth input is a vocabulary change, not a second coroutine (two `async` frames on one chip
kill each other — see `Arm`/`Disarm` above). The change is small and local: a forwarding overload on
`Chip.WaitFor` and on `Engine.WaitForEither`, two more fields on `WaitForAwaiter` with the short constructor
delegating `default, 0`, and one more `AddSubscriber` arm. The old arity must keep compiling every existing
call site unchanged — an id-0 `Channel` is already an absent input, which is what makes it free.

**Consume the record in the same pass, or the loop spins.** `WaitForAwaiter.IsCompleted` is
`HasRecordAfter(cursor)` (any record with a greater `Seq`, **whatever its `Instant`**), so an awaiter whose
cursor is behind a record is *already complete*: it resolves on the stack, the coroutine loops, and the
machine time freezes at that instant with nothing logged and nothing thrown — 100 % CPU and no frames; the
host's `Engine.Run` never returns, its gate stays held, and the owner's page freezes black while `power off`
and `reset` block for ever (dump recipe: `the-st-host-layer`'s `references/diagnosing-a-stuck-host.md`). The
cursor must therefore be advanced to `record.Seq` as the first thing the pass does — **and the pass must
still reach that advance when it has no work to do.** A drain that returns early on its enabling state
(`if (_burstFifo is null) return;` in the SCU's `ConsumeGrantChain`) leaves `_rdySeq`/`_grantSeq` behind
the ring's newer records for ever; the fast path watches only the bus, but the `SoundEnabled` branch of the
same wait named `DiskReady`/`Bg` unconditionally, so the first DMA-sound enable after any disk burst spun
the loop on `IsCompleted` with no burst in flight. The rule is two-sided: **a wire is named in a `WaitFor`
only while the state that can drive it is present** (the same guard the subscription pays for), and **a
cursor owner advances over the ring even when it has nothing to serve**. Diagnose it from a dump rather than
by guessing: read the chip's cursor, `_burstFifo` (or its guard state) and the wire ring's newest `Seq` — a
cursor behind a record no unguarded pass will consume IS the spin. **A check row for this class needs a
wall-clock guard around the run** (a background worker plus a timeout, failing with a sentence on timeout):
the unfixed engine hangs inside the chip's `MoveNext` instead of returning to the check, so the row prints
nothing rather than a FAIL — and a fresh bench with empty rings cannot reproduce it. Leave one record in
that wire's ring behind the cursor (or let a real burst disarm with a record behind it), then enable the
state that takes the multi-wire wait branch; the row also has to assert the frame actually advanced, not
only that it did not hang.

```csharp
void ApplyReset()                        // at the top of the chip's loop
{
    ValueLog log = _resetLog;            // engine.Log(Wires.Reset), taken once in the constructor
    for (int i = log.IndexAfter(_resetSeq); i >= 0 && i < log.Count; i = log.IndexAfter(_resetSeq))
    {
        Record r = log[i];
        if (r.Instant > Clock) break;    // the pass whose clock reaches it applies it
        _resetSeq = r.Seq;               // consumed first: an unconsumed record spins the awaiter
        if ((Engine.ValueAt(Wires.Reset, Clock) & 1) != 0) { ApplyRegisters(r.Instant); Resets++; }
    }
}
```

**A next deadline at or before `Clock` is an infinite loop, not a slow path.** The same awaiter completes
synchronously on `instant <= Clock`, so a chip computing `next = min(deadline, blockEnd)` and landing on an
instant already reached re-enters the loop forever; the symptom is a machine frozen at exactly a frame
boundary with `next == blockEnd == Clock`. The way to produce one is to move the chip's internal clock to an
instant its own grid does not sit on: a reset at an arbitrary tick that re-bases `_clock` desynchronises a
block's fill from its counter and the last steps never land. Fill the state to the edge first
(`AdvanceTo(instant)`), then clear, and leave the grid where it stood — a pin clears registers, not the
oscillator's phase.

**Read the level, and count the edges acted on.** Both edges fire a wake, so a receiver that acts on the
record clears twice and holds a strobe for the wrong span. Act only when
`(Engine.ValueAt(wire, Clock) & 1) != 0`, keep a per-part counter, and assert it against the record count —
*one clear over two records* is the edge rule made executable, and *a register written inside the hold
survives the release* is its other half.

**A power-on reset is not the pin's reset, and the reset must retract what the part was asserting.** A chip
that aggregates several packages needs a second entry point: the pin clears what *its* package owns and
nothing else (the PSG's registers and generators, not the DMA sound block's FIFO, sample grid, Microwire
latches or the LMC's volume — the reference emulator's peripheral reset does not call the DMA sound reset
either). Do not reuse the power-on path: it also seeds pin levels (`_inputs`, a line's last level) that a warm
edge must leave alone, and reseeds block bookkeeping a mid-run reset cannot rebuild. And recompute every
level the part was driving — clearing the register file drops an asserted `IRQ` silently, leaving the System
Control Unit holding an interrupt neither the chip nor the guest can retire.

**The witness that the subscriber ran is the wake chain, not the fold pair.** A byte-identical `run.digest`
is also exactly what a subscriber that never fired produces, so it proves nothing by itself; the boot's
per-wake hash chain (`check-mfp-trace`) moving by one wake per edge, with its scripted leg unmoved, is the row
that says the receiver was awake. Re-bless that golden in its own commit and quote both summaries — and when
a later slice extends a check file, revise that file's header and row list in the same commit, because a
comment that says "no chip subscribes yet" otherwise outlives the commit that subscribes three.

## Computed status, and the transfer position

A transfer is arithmetic on the byte clock — and **the byte clock is the track's, not a constant**. A byte
`k` is under the head at `index + offset × RevolutionTicks / TrackLength`, and the number of bytes elapsed
since a start is `(now − start) × TrackLength / RevolutionTicks`. On the ST's 6 250-byte track both collapse
to 1 024 ticks a byte (6 250 × 1 024 = 6 400 000, exact), which is why the nominal constant survives every
assertion written before #128; on a preserved 6 283-byte track a byte is 1 018.6 ticks and a flat 1 024 puts
the controller 33 bytes behind the head every revolution. `check-cadence` is that witness.

```csharp
// the pair: offset → instant (the plain one, in the revolution the offset belongs to) and instant → offset
long ByteInstant(int offset, long at) => _drive.IndexAt(at) + (long)offset * _drive.RevolutionTicks / _drive.TrackLength;
long NextByteInstant(int offset, long at)   // the search's form: a mark the head passed is a revolution away
{ long i = ByteInstant(offset, at); while (i < at) i += _drive.RevolutionTicks; return i; }

int TransferIndex(long now) => _bytes == 0 || now < _start ? -1
    : (int)Math.Min((now - _start) * _drive.TrackLength / _drive.RevolutionTicks, _bytes);

// status, computed at the read's instant
status |= index >= 0 && index < _bytes && index > _served ? DataRequest : 0;   // a byte is waiting
status |= index > _served + 1 ? LostData : 0;                                 // the head passed a byte
```

Two traps this pair carries, both found by #128. **A "next instant" helper is wrong for anything behind the
head**: a Write Sector's gate opens 16 bytes *before* its first data byte, so advancing to "at or after now"
pushes it a whole revolution late (the symptom was eight check-write rows failing at once, all of them
543 744-tick or 18 ms deadlines). Keep the primitive intra-revolution and name the advancing form.
**And the write path keeps the part's clock**: its 531-byte window is 543 744 ticks and a Write Track lays
`RevolutionTicks / ByteTicks` = 6 250 bytes down whatever the track holds, so the gate's *opening instant*
follows the cadence while its *span* does not — the mixed rate, and a deferral, not a bug to "fix" here.

**Assert the pair inverts, and sweep the layer across the seam.** The cheap invariant for any position/instant
pair is `position(instant(o)) == o` for a sweep of offsets — but only on a fixture whose geometry does **not**
divide the period evenly. On the ST's own 6 250-byte track the two formulas are literally the same function, so
the assertion passes on a wrong implementation; the awkward track (6 283 bytes, 33 gap bytes appended) is what
makes it a test. **The exact round trip does not hold at a byte's boundary, and that is arithmetic, not a bug**:
with `floor(offset × Rev / TrackLength)` and its `floor(· × TrackLength / Rev)` inverse, `position(instant(o))`
reads `o − 1` for every offset on a track whose length does not divide the revolution — one tick of truncation
against a 31.8 µs byte. Assert `position(instant(o) + 1) == o` across the sweep, and separately
`|position(instant(o)) − o| ≤ 1` with the number of truncated offsets printed. A session that asserts the round
trip at the instant itself will either call a correct model broken or round the model to make the test pass. And fixing the expression in one layer does not fix the layer beside it: the drive answers
both directions of the same arithmetic, and only one of the two had moved to the cadence, so a device
recomputing an instant from an offset silently discarded the correct value the chip had just passed it. When
you change one such expression, grep the neighbouring layer for the same product and treat *every* hit as part
of the change or as a filed defect — never as "the chip's job" because the ticket named the chip.

Reading the data register sets `_served = index` and adds `index - _served - 1` to a lost counter. Nothing
writes `LOST`; it becomes true and stays true because the positions moved — which is also why it survives
the command's end, as the datasheet says.

## The harness bench

```csharp
sealed class Bench
{
    public Engine Engine { get; } = new();
    public SyntheticDrive Drive;
    public TheChip Chip;

    public ushort Access(int register, ushort value, bool isWrite, long at)
    {
        // Drain the instant *before* the access: a read at exactly a chip's load instant is otherwise
        // answered from the state before the resume, and the reply looks one byte shifted.
        if (at > Engine.MachineTime) Engine.Run(at);
        long instant = Math.Max(at, Engine.MachineTime);
        ushort answer = Chip.Register(register, value, isWrite, instant);
        Engine.Run(instant);       // drain what the write woke, in the same call
        return answer;
    }
}
```

- A part's `Register(offset, …)` entry point carries its own address decode, and a wrong offset *selects*
  rather than stores: the PSG reads `offset & 0x02`, so 0x00 and 0x01 are the select byte and 0x02 the data
  port — `Register(0x01, 0x0F, isWrite: true, …)` silently selects R15, and the row then reads a zero that
  looks like a dead store. Read the part's decode before driving it directly, and assert through the same
  door the write went through (`Psg(0)`), never a second read of the bus.
- `Engine.Add(chip)` then `chip.Launch()` before any `Run`; the chip runs synchronously to its first
  suspension.
- **An expectation read from the model cannot fail, and the model's own `const` is the easiest way to write
  one.** A row that computed its expected window as `Controllers.ResetWindowTicks` passed for every value of
  that constant, including a mutation that cut it from 2 008 000 to 40 960 — the constant moved with the
  expectation. Spell the reference's number as a literal in the check, with its derivation in the comment
  (`502_000 * 4`), and add the one row that asserts the model's constant *equals* it; the same applies to a
  period, a character time and a frame. The rule generalises: every number a row asserts is either a literal
  from the document, or a row of its own.
- **Never `Run()` past the instant a poller will read at.** A register read dated before `Engine.MachineTime`
  answers the register's *present*, not that instant's, so a row that advances four characters and then polls
  from the expected event instant reads `$FF` and reports the model wrong while the model is right. Let the
  polling helper drive the `Run`s (`TryAwait`: one step a `Column`, `Read(status, t)` per step) and start it
  at the earliest instant still unread — the helper advancing the engine *is* the bench's clock.
- The harness **cannot** call `Engine.Write` (it is internal), so a chip's in-test wake is a public method
  that appends to its own log — a second reason the command log is the right shape. Two other idioms cover
  the cases where the test must move a *wire* or the *bus*: a harness `Chip` subclass whose coroutine writes
  the wire (the scripted-bus driver), and a 68000 program, below.

## A bench that drives the real bus

A decode is a chain — the 68000's cycle, the System Control Unit's address decode, the part's own register
select — so a check that calls `part.Register(offset, …)` tests the last link only, which is the very link a
stub had made untestable. When the row's claim is about a *decode* (which address reaches which register, an
alias, a multi-byte order, a mode word's select), drive it from a program:

- **Shape.** `new Machine()`; `LoadRom` a 256 KB image whose first eight bytes are the SSP and the PC — the SCU
  maps ROM at addresses 0–7 only, so every other address is RAM; poke the program into `Ram.MachineBytes` at
  `0x100` **before** `Start()`; `Start()`; `Engine.Run(until)`; then assert the parts' own state (the FDC's
  track and sector registers, the count, `Engine.Log(...)`) and read the program's results out of `Cpu.D0…D7`.
- **`Start()` exactly once.** A bench helper whose `Run` calls `Start()` again re-launches every chip's
  coroutine, and assertion 2 reports the chip "believes it holds 2 wake(s); the queue and the subscription
  store hold 1". A `_started` flag is the whole fix.
- **Hand-assemble from the encodings** (one builder per shape over a `List<ushort>`): `move.w #imm,(xxx).L` =
  `33FC imm addr`, `move.b #imm,(xxx).L` = `13FC imm addr`, `move.l #imm,(xxx).L` = `23FC imm imm addr`,
  `move.w (xxx).L,dN` = `3039 + (n << 9) addr`, `move.b (xxx).L,dN` = `1039 + (n << 9) addr`, `nop` = `4E71`,
  `stop #imm` = `4E72 imm`, `rts` = `4E75`. End the program with `stop #$2700`.
- **An odd address is a byte access.** A word access to an odd address is an address error on the 68000, so a
  byte-wide register at an odd address must be read with `move.b`; `move.w` takes the exception, the
  destination register keeps zero, and the row reads "the register answers nothing" as if the model were dead.
- **A word-cycle helper masks `A0`, so it cannot write a byte-addressed register.** `MasterWordCycle` takes
  `address & 0x00FFFFFE` (A0 never reaches the bus), so writing `$FF8201` through it lands `$FF8200` and the
  latch stays 0 — a bench that sets the video base that way fetches from `$000000`, every word the row reads
  is zero, and the failure looks like a broken fetch or a wrong pattern. Write byte-addressed registers
  through the part's own store (`SystemControlUnit.WriteRegister(address, byte)`, one byte each — what the
  decode does for a `move.b`) and assert the latch the part publishes (`VideoBase`) rather than the words the
  fetch happened to read.
- **The machine's tick is the 32 MHz oscillator, not the 68000's 8 MHz.** A second is `32_000_000` ticks, a
  byte is 1 024, and the FDC's `RevolutionTicks = 6 400 000` is 200 ms. A bench constant named `Second` set
  to 8 000 000 turns a "four second" run into 250 ms and every timeout assertion fires early — the failure
  looks like a command that never starts.
- **One flag per thing.** Grep `BootCommand`'s `case` list and the `usage:` block before adding an option:
  `--image` is already the *ROM*, so the drive's media needed `--floppy`. A handoff that says "`boot --image
  PATH` loads the media" is describing a collision it never checked.
- The synthetic device implements only the seam's methods and records what it was told (`Steps`, `Motor`,
  `Side`, `Spacing`), so the assertions can read *when* something happened, not only that it did.
- The track (or frame, or register file) is a literal built in the harness from the datasheet's marks: no
  file, no loader, no `System.IO`.
- **When the seam has no getter for the quantity under test, probe a side effect the production path records.**
  A drive keeps its erase coil's two ticks, its `Activity` until-instant and the read-after-write inhibit, so a
  window's opening instant is recoverable exactly from two snapshots one tick apart at the expected edge
  (`!Snapshot(t − 1).EraseGate && Snapshot(t).EraseGate`). That is an end-to-end witness through the real
  command; asserting the struct the helper returned would only restate the model. Prefer the artefact the
  *command* records over any value a helper hands back.
