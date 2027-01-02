#if DEBUG
// ============================================================================================
// The MFP's bench — one machine, one bus master, and the two vocabularies every row of the
// chip's checks is written in (#136, hoisted by #137 so four checks share it).
//
// **Every expected value is the check's own copy of the datasheet's sentence**, never a call into
// the model: the channel map is a literal array, the expiries are `design/timers-and-events.md`
// §3's 625/48 arithmetic written out here, and the edge rule is the XOR of the pins and `AER`. An
// expectation taken from the implementation cannot fail, and here the implementation is the thing
// under test.
//
// **A bus-driven write lands a few ticks late.** The System Control Unit answers a cycle "at the
// instant this chip is actually awake", so a step asked for at tick t reaches the register file
// ~24 ticks later. Every row therefore asserts **periods, deltas and the formula** — the deadline
// the model recorded, `armed + Ticks(2 × 64)` — never an absolute instant computed from the
// harness's own t (`AnswerSlack` is how wide that window is).
// ============================================================================================

using System.Globalization;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class MfpCheck
{
    /// <summary>The scenario's spacing: 8 192 ticks (four scan lines) between accesses, as in the witness.</summary>
    internal const long Step = 8_192;

    /// <summary>
    /// How late a bus-driven write may reach the register file: the System Control Unit answers a
    /// cycle when it is awake, so the write's own instant sits a few ticks after the harness's. 4 096
    /// ticks is half a step — wide enough for the wake, narrow enough that the write cannot be
    /// mistaken for the next step's.
    /// </summary>
    internal const long AnswerSlack = 4_096;

    /// <summary>
    /// The datasheet's channel map, as this bench's own copy: `GPIP` bit *n* is source *n* only for
    /// *n* ≤ 3, then 4→6, 5→7, 6→14, 7→15 — because the four USART channels take 9–12 and the timer
    /// channels 4, 5, 8 and 13, and the port's pins are wired to the sources they serve, not to the
    /// numbers they would have in order. `research/standard-parts-implementation.md` §3.1.
    /// </summary>
    internal static readonly int[] SourceOfBit = [0, 1, 2, 3, 6, 7, 14, 15];

    /// <summary>The MFP's register addresses — every one odd, because `RS1–RS5` are `A1–A5`.</summary>
    internal static class Mfp
    {
        internal const uint Gpip = 0xFFFA01;
        internal const uint Aer = 0xFFFA03;
        internal const uint Ddr = 0xFFFA05;
        internal const uint Iera = 0xFFFA07;
        internal const uint Ierb = 0xFFFA09;
        internal const uint Ipra = 0xFFFA0B;
        internal const uint Iprb = 0xFFFA0D;
        internal const uint ImskA = 0xFFFA13;
        internal const uint ImskB = 0xFFFA15;
        internal const uint Vr = 0xFFFA17;
        internal const uint Tacr = 0xFFFA19;
        internal const uint Tbcr = 0xFFFA1B;
        internal const uint Tcdcr = 0xFFFA1D;
        internal const uint Tadr = 0xFFFA1F;
        internal const uint Tbdr = 0xFFFA21;
        internal const uint Tcdr = 0xFFFA23;
        internal const uint Tddr = 0xFFFA25;
    }

    /// <summary>
    /// `design/timers-and-events.md` §3's arithmetic, written out here: a period of N MFP clocks is
    /// N × 625/48 oscillator ticks, and the remainder in 1/48 tick is carried so a long series of
    /// expiries never drifts. Recomputed from the design's formula, never from `MfpClock`: the
    /// second period of a scenario differs from its first by one tick precisely because of the carry,
    /// so an expectation that called the model's own helper could not fail.
    /// </summary>
    internal static long Ticks(long clocks, ref long remainder)
    {
        long scaled = (clocks * 625) + remainder;
        remainder = scaled % 48;
        return scaled / 48;
    }

    internal static string Deadline(long deadline) =>
        deadline == long.MaxValue ? "none" : deadline.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// One machine, one bus master, and a script staged before anything runs: a scenario is a list of
    /// accesses at known instants, and each assertion reads the chip's own state or the bytes the
    /// reads answered. A fresh bench per row, so no row can be rescued by another's state.
    /// </summary>
    internal sealed class Bench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        int _stagedReads;
        bool _launched;

        internal Bench(TheST.Machine.Monitor monitor = TheST.Machine.Monitor.Colour)
        {
            Machine = new MachineModel(monitor);
            _driver = new WorkloadDriver(Machine.Engine, _steps, Machine.Timers);
            Machine.Engine.Add(_driver);      // assertion 2 counts the chips the engine knows
            Machine.SystemControlUnit.Launch();
            Machine.Timers.Launch();
        }

        internal MachineModel Machine { get; }

        internal TimersAndEvents Timers => Machine.Timers;

        internal void Write(long instant, uint address, int value)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.Write, address, (ushort)value));
        }

        /// <summary>
        /// Stages a read and returns its handle: <see cref="Answer"/> pairs it with its byte. A read is
        /// a bus cycle, so it moves the `DS` latch — a row that samples state in the middle of a
        /// scenario asserts on <see cref="Timers"/>' own fields instead.
        /// </summary>
        internal int Read(long instant, uint address, bool bytes = false)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.Read, address, 0, bytes));
            return _stagedReads++;
        }

        /// <summary>
        /// Stages one port line at a level — a driver's act, not a bus cycle. `Address` is the bit.
        /// </summary>
        internal void Pin(long instant, int bit, bool level)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.Pin, (uint)bit, (ushort)(level ? 1 : 0)));
        }

        /// <summary>
        /// Stages one `SINT` record (<c>Wires.SoundFrameEnd</c>): the 480 ns frame-end pulse into
        /// `TAI` through the 74LS164.
        /// </summary>
        internal void Sink(long instant, bool asserted)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.Sink, 0, (ushort)(asserted ? 1 : 0)));
        }

        /// <summary>
        /// Stages one `XSINT` record (<c>Wires.SoundActive</c>): the DMA sound channel's active line —
        /// **1 = the dma sound is playing** (the line high, Hatari's `dmaSnd.c`), 0 = idle. It is the
        /// line `GPIP7` XORs with `MONOMON` (#758).
        /// </summary>
        internal void Active(long instant, bool playing)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.Active, 0, (ushort)(playing ? 1 : 0)));
        }

        /// <summary>Stages one `FDINT` record: the disk's completion level (0 = asserted, active low).</summary>
        internal void DiskDone(long instant, bool asserted)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.DiskDone, 0, (ushort)(asserted ? 0 : 1)));
        }

        internal ushort Answer(int handle) => _driver.Answers[handle];

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant);
        }

        /// <summary>The script is walked by a live enumerator: a step added after the run began is a bug.</summary>
        void Stage()
        {
            if (_launched)
            {
                throw new InvalidOperationException("a scenario's steps are staged before its run begins");
            }
        }
    }

    // ---- the verdict ------------------------------------------------------------------------
    internal static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

    internal static int Failures => _failures;

    internal static void Reset() => _failures = 0;

    static int _failures;
}
#endif
