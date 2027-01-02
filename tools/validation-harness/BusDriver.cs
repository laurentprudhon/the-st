#if DEBUG
// ============================================================================================
// The bus master — a harness chip that walks a script of bus accesses, one every few thousand
// ticks, issuing the four assertion records and the release the CPU would (#132, ADR 0009).
//
// It began inside the witness (`ChipTrace.cs`); #136's two checks drive the MFP's registers
// through the same protocol, so the script is now the caller's and the driver is one class. A
// scenario is a list of steps at known instants; nothing here is machine knowledge.
//
// **The address's parity is the size.** The bus carries no address bit 0: an odd address is a
// *byte* access with the lane in the control word (`control |= 0x0001`, size clear), and the
// chip-side decode puts the address back together with `| (lane & 1)`. A word access to an odd
// address rounds down and writes the neighbour, silently — #132 lost an hour to a `$FFFA1D`
// word write whose register file never changed.
//
// **A word step is not a byte store (#340).** `Step.Byte` defaults to false, i.e. a **word**
// cycle: D15–D8 is the even byte and D7–D0 is the odd byte, it asserts both strobes, and a word
// write at an even byte register puts each byte on its own lane (`$FF8800/02`, `$FF820A`,
// `$FF8260/62/64`, `$FFFC00/04`). Stage an even-address byte register with `Byte: true`; an odd
// address becomes a byte access automatically. A word step to an even byte register does NOT
// mean "the low byte lands there" — benches that relied on that had to be repaired in #340
// (`PsgChecks`, `BlockChecks`, `ChipTrace`), and `check-io-widths` is the bus-level row that
// keeps the two apart. The oracles decompose word/long cycles per byte (Hatari ioMem.c
// IoMem_bget/IoMem_wget; Steem ior.cpp io_read/io_read_b) — see SystemControlUnit.cs's bus
// comment and design/system-control-unit.md §18.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// The bus master: a coroutine that walks a script of accesses at known instants, each one the
/// four assertion records and the release the CPU drives (ADR 0009), so nothing here is machine
/// knowledge — it is the wire's own protocol.
/// </summary>
internal sealed class WorkloadDriver : Chip
{
    readonly List<Step> _script;
    readonly Engine _engine;
    readonly TimersAndEvents? _pins;
    long _answerSeq = long.MinValue;

    internal WorkloadDriver(Engine engine, List<Step> script, TimersAndEvents? pins = null)
        : base(engine, 1, "workload")
    {
        _engine = engine;
        _script = script;
        _pins = pins;
    }

    internal int Exchanges { get; private set; }

    /// <summary>
    /// The bytes the script's reads answered, in execution order — one entry per
    /// <see cref="StepKind.Read"/>, appended at the access. A check that stages its reads in order
    /// and keeps the ordinal can pair a byte with the address it read, without a second log.
    /// </summary>
    internal List<ushort> Answers { get; } = [];

    /// <summary>
    /// One entry per exchange, in execution order: true when the bus answered `BERR` (the
    /// System Control Unit's fault answer), false when the cycle completed. The answer wire's own
    /// value carries it (0x0001 ok, 0x0002 fault; `PerformBusCycle`), which is why a read's `$0000`
    /// payload cannot stand in for the fault: a faulted read and a legitimate zero answer are the
    /// same number in <see cref="Answers"/> (#348).
    /// </summary>
    internal List<bool> Faulted { get; } = [];

    internal void Launch() => _ = Drive();

    internal enum StepKind
    {
        Write,
        Read,

        /// <summary>One `SINT` record: the 480 ns sound frame-end pulse into `TAI`.</summary>
        Sink,

        /// <summary>One `XSINT` record: the DMA sound active line into `GPIP7` XOR `MONOMON` (#758).</summary>
        Active,

        /// <summary>One `FDINT` record: the disk's completion, an input with no WD1772 in the scenario.</summary>
        DiskDone,

        /// <summary>
        /// One `SREQ` record: Sound's refill request as `Wires.SoundRequest` carries it — a level, 1 =
        /// pending. The requester is U401's and unbuilt (#135), so this is how a check reaches the
        /// System Control Unit's `SADSEL` term without a sound chip.
        /// </summary>
        SoundRequest,

        /// <summary>
        /// One port line at a level — the seam a driver uses, reached from the harness because the two
        /// lines with a real driver (`GPIP7` from `SINT`, `GPIP5` from `FDINT`) are not the only ones a
        /// check needs. `Address` is the bit, `Value` the level. A pin is not a bus cycle: it moves the
        /// input buffer and the edge detector, never the data register.
        /// </summary>
        Pin,
    }

    /// <summary>
    /// One step of the script. <paramref name="Byte"/> asks for a <b>byte</b> access at an even
    /// address — the control word's size bit clear with the lane at 0, which is how the 68000
    /// reaches a byte register on an even address and how a word-only register refuses it (#147's
    /// <c>$FF9200</c> row). An odd address is a byte access already.
    /// </summary>
    internal readonly record struct Step(long Instant, StepKind Kind, uint Address, ushort Value, bool Byte = false);

    async ValueTask Drive()
    {
        foreach (Step step in _script)
        {
            if (step.Instant > Clock)
            {
                // A dated read of this chip's own log: the value is nothing, the instant is the
                // point — the documented way for a chip to say "wake me then, and nothing else".
                await ReadAt(step.Instant, Channels.Register);
            }

            if (step.Kind == StepKind.Sink)
            {
                Write(Math.Max(Clock, _engine.MachineTime), Wires.SoundFrameEnd, 0x0001, step.Value);
                continue;
            }

            if (step.Kind == StepKind.Active)
            {
                Write(Math.Max(Clock, _engine.MachineTime), Wires.SoundActive, 0x0001, step.Value);
                continue;
            }

            if (step.Kind == StepKind.DiskDone)
            {
                // active low, as `Disk.Interrupt` writes it: 0 asserted, 1 released
                Write(Math.Max(Clock, _engine.MachineTime), Wires.FloppyDone, 0xFFFF, step.Value);
                continue;
            }

            if (step.Kind == StepKind.SoundRequest)
            {
                Write(Math.Max(Clock, _engine.MachineTime), Wires.SoundRequest, 0x0001, step.Value);
                continue;
            }

            if (step.Kind == StepKind.Pin)
            {
                _pins?.DrivePin((int)step.Address, step.Value != 0, Math.Max(Clock, _engine.MachineTime));
                continue;
            }

            await Access(step.Kind == StepKind.Write, step.Address, step.Value, step.Byte);
        }
    }

    async ValueTask Access(bool write, uint address, ushort value, bool bytes = false)
    {
        long at = Math.Max(Clock, _engine.MachineTime);

        // The control word, §8.1's pins as one record: R/W, the size, the lane, and function code 1
        // (user data). A 68000 has no address bit 0 on the bus — an odd address is a *byte* access
        // with A1 = 1 and the byte on D7..D0, which is how the chip-side decode puts the address
        // back together (`| (lane & 1)`).
        bool odd = (address & 1) != 0;
        bool byteAccess = odd || bytes;
        int lane = byteAccess ? (int)(address & 1) : 0x10;
        ushort control = (ushort)((write ? 0x0100 : 0) | lane | (1 << 12));

        Write(at, Wires.Bus, 0xFF00, (ushort)(address >> 16));
        Write(at, Wires.Bus, 0xFFFE, (ushort)(address & 0xFFFE));
        Write(at, Wires.Bus, 0xFFFF, control);
        Write(at, Wires.Bus, 0xFFFF, write ? value : (ushort)0);

        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);

        long answerInstant = Clock;
        ValueLog answers = _engine.Log(Wires.Answer);
        int consumed = answers.IndexAtOrBefore(answerInstant);
        if (consumed >= 0)
        {
            _answerSeq = answers[consumed].Seq;
        }

        Faulted.Add(consumed >= 0 && (answers[consumed].Value & 0x0001) == 0);

        // The read's byte rides `MD` at the answer: the System Control Unit answers the cycle with
        // it and the CPU would latch it here. `MD` is a shared wire (the video's group deliveries
        // land in the same log, at phase-0 instants where an answer may now stand too), so the
        // record is the one immediately before this answer's `Answer` record by sequence — never
        // by instant (#467). A faulted answer wrote no `MD` of its own, and a lost record reads 0.
        if (!write)
        {
            ValueLog md = _engine.Log(Wires.Md);
            bool faulted = consumed >= 0 && (answers[consumed].Value & 0x0001) == 0;
            int index = !faulted && _answerSeq != long.MinValue ? md.IndexBefore(_answerSeq) : -1;
            ushort answered = index >= 0 ? (ushort)(md[index].Value & 0xFFFF) : (ushort)0;
            Answers.Add(answered);
        }

        // the release: AS high and Z on the lanes — one record of its own, and the lane that tells
        // an assertion from a release
        Write(answerInstant, Wires.Bus, 0x8000, 0x8000);
        Exchanges++;
    }
}

/// <summary>
/// A machine with the System Control Unit launched and a scripted bus — the bench every decode check
/// drives (#136's MFP rows, #291's identity rows). One read or write a step, at a known instant.
/// </summary>
internal sealed class BusBench
{
    readonly List<WorkloadDriver.Step> _steps = [];
    readonly WorkloadDriver _driver;
    bool _launched;

    internal BusBench()
    {
        Machine = new TheST.Machine.Machine();
        _driver = new WorkloadDriver(Machine.Engine, _steps);
        Machine.Engine.Add(_driver);
        Machine.SystemControlUnit.Launch();

        // The chips a bench's own reads reach have to be running: a read of `$FF8901` is Sound's register
        // file, and an access whose chip never wakes leaves the driver's exchange unanswered — no answer, no
        // record, and a row that indexes an empty `Answers` list (#291's first run hit exactly that).
        Machine.Sound.Launch();
    }

    internal TheST.Machine.Machine Machine { get; }

    internal WorkloadDriver Driver => _driver;

    internal int Steps => _steps.Count;

    /// <summary>A read; <paramref name="bytes"/> asks for the size bit clear at an even address.</summary>
    internal void Read(long at, uint address, bool bytes = false) =>
        _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Read, address, 0, bytes));

    internal void Write(long at, uint address, ushort value, bool bytes = false) =>
        _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, value, bytes));

    internal void RunTo(long instant)
    {
        if (!_launched)
        {
            _driver.Launch();
            _launched = true;
        }

        Machine.Engine.Run(instant);
    }
}
#endif
