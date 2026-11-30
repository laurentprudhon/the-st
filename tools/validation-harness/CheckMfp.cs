#if DEBUG
// ============================================================================================
// check-gpip-channels / check-mfp-corners — #136: the datasheet's channel map and its three
// corners, driven as bus cycles through the System Control Unit's MFPCS select.
//
// **Every expected value is this file's own copy of the datasheet's sentence**, never a call into
// the model: the channel map is the array below, the expiries are `design/timers-and-events.md`
// §3's 625/48 arithmetic written out here, and the edge rule is the XOR of `GPIP` and `AER`. An
// expectation taken from the implementation cannot fail, and here the implementation is the thing
// under test.
//
// **One fresh machine per row.** A bench is one `Machine`, one bus master with a script staged
// before anything runs, and assertions read the chip's own state (`Sample()`, which appends
// nothing) or the bytes the scenario's reads answered. No row can be rescued by another's state,
// and no assertion needs a register read in the middle of a scenario — a read *is* a bus cycle and,
// after corner 2, moves the latch. What `Sample()` cannot see, a read in the script witnesses.
//
// The corners, and the datasheet's own sentences (MC68901, via `research/standard-parts-
// implementation.md` §3.2):
//   1. a write to a timer's data register while the timer runs "is not loaded into the timer until
//      the timer counts through 01 (hexadecimal)" — armed, not applied;
//   2. reading the counter answers "the value of the counter which was captured on the last low-to-
//      high transition of the `DS` pin" — a latch, not a live sample;
//   3. an edge is `GPIP ⊕ AER` **falling** to zero, because the detector is "an exclusive-OR gate
//      whose inputs are the edge bit and the input buffer" — so a write that changes nothing fires
//      nothing, and changing the edge bit itself "may cause an interrupt-producing transition".
// ============================================================================================

using System.Globalization;
using System.Numerics;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class MfpRowChecks
{
    /// <summary>The scenario's spacing: 8 192 ticks (four scan lines) between accesses, as in the witness.</summary>
    const long Step = 8_192;

    /// <summary>
    /// How late a bus-driven write may reach the register file: the System Control Unit answers a
    /// cycle when it is awake, so the write's own instant sits a few ticks after the harness's. 4 096
    /// ticks is half a step — wide enough for the wake, narrow enough that the write cannot be
    /// mistaken for the next step's.
    /// </summary>
    const long AnswerSlack = 4_096;

    /// <summary>
    /// The datasheet's channel map, as this check's own copy: `GPIP` bit *n* is source *n* only for
    /// *n* ≤ 3, then 4→6, 5→7, 6→14, 7→15 — because the four USART channels take 9–12 and the timer
    /// channels 4, 5, 8 and 13, and the port's pins are wired to the sources they serve, not to the
    /// numbers they would have in order. `research/standard-parts-implementation.md` §3.1.
    /// </summary>
    static readonly int[] SourceOfBit = [0, 1, 2, 3, 6, 7, 14, 15];

    static int _failures;

    // ---- check-gpip-channels ----------------------------------------------------------------
    internal static int RunChannels()
    {
        _failures = 0;
        Console.WriteLine("check-gpip-channels — #136: GPIP bit n is source n only for n <= 3");

        for (int bit = 0; bit < 8; bit++)
        {
            ChannelRow(bit);
        }

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "gpip-channels PASS" : $"gpip-channels FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// One bit per row: the line is driven high, then low, with `AER` = 0 — so the XOR falls — and the
    /// assertion is *which* `IPRA`/`IPRB` bit set. The state before the edge is asserted clear in the
    /// same scenario, so a pending bit left over from the setup cannot pass for the edge's own.
    /// </summary>
    static void ChannelRow(int bit)
    {
        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);                 // every line an input
        bench.Write(2 * Step, Mfp.Aer, 0x00);                 // active low: a high-to-low pin is the edge
        bench.Write(3 * Step, Mfp.Gpip, 0xFF);                // every line high: no XOR falls
        bench.Write(4 * Step, Mfp.Iprb, 0x00);                // clear whatever the setup left pending
        bench.Write(5 * Step, Mfp.Ipra, 0x00);
        int before = bench.Read(6 * Step, Mfp.Iprb);
        bench.Write(7 * Step, Mfp.Gpip, 0xFF & ~(1 << bit));  // this line falls
        int low = bench.Read(8 * Step, Mfp.Iprb);
        int high = bench.Read(9 * Step, Mfp.Ipra);
        bench.RunTo(10 * Step);

        int source = SourceOfBit[bit];
        int expectedLow = source < 8 ? 1 << source : 0;
        int expectedHigh = source >= 8 ? 1 << (source - 8) : 0;
        int iprb = bench.Answer(low);
        int ipra = bench.Answer(high);

        Check(bench.Answer(before) == 0,
            $"GPIP{bit}: nothing is pending before the edge",
            $"IPRB answered {bench.Answer(before):x2} with every line high, after the setup's bits were cleared");

        Check(iprb == expectedLow && ipra == expectedHigh,
            $"GPIP{bit} → source {source}",
            $"IPRB {iprb:x2}, IPRA {ipra:x2} — expected IPRB {expectedLow:x2}, IPRA {expectedHigh:x2} " +
            $"(source {source} is {(source < 8 ? $"IPRB bit {source}" : $"IPRA bit {source - 8}")})");
    }

    // ---- check-mfp-corners ------------------------------------------------------------------
    internal static int RunCorners()
    {
        _failures = 0;
        Console.WriteLine("check-mfp-corners — #136: the armed data write, the DS latch, the falling edge");

        ArmedWrite();
        ControlWriteRestarts();
        TheLatch();
        TheFallingEdge();
        TheDdrWrite();
        TheEdgeBitIsAnInput();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "mfp-corners PASS" : $"mfp-corners FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Corner 1: a data write while a timer runs is armed. The data register is written first (192),
    /// the prescaler then starts the timer with it, a second write (16) lands mid-period, and the
    /// assertions are that the running deadline is untouched — and that the period which *follows* the
    /// roll-over is the armed value's, 16 × 64 clocks, not 192 × 64.
    /// </summary>
    static void ArmedWrite()
    {
        Console.WriteLine();
        Console.WriteLine("The armed write — \"not loaded into the timer until the timer counts through 01\"");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tcdr, 192);
        bench.Write(2 * Step, Mfp.Tcdcr, 0x50);     // ÷64: the prescaler takes effect at once
        bench.Write(3 * Step, Mfp.Tcdr, 16);        // armed: not applied while the timer runs

        bench.RunTo((3 * Step) - 1);
        long armed = bench.Timers.Sample().CExpiry;  // the deadline the prescaler armed

        long remainder = 0;
        long firstPeriod = Ticks(192 * 64, ref remainder);
        long origin = armed - firstPeriod;
        Check(origin > 2 * Step && origin <= (2 * Step) + AnswerSlack,
            "the prescaler armed one whole period from the control write",
            $"cexp {Deadline(armed)} — 192 counts × 64 clocks = 12 288 MFP clocks = {firstPeriod} ticks " +
            $"after a write at {origin}, which sits in ({2 * Step}, {(2 * Step) + AnswerSlack}]");

        bench.RunTo((3 * Step) + AnswerSlack);       // the armed write has landed, mid-period
        TimersAndEvents.TraceSample early = bench.Timers.Sample();
        Check(early.CExpiry == armed,
            "the mid-period TCDR write left the running expiry in place",
            $"cexp {Deadline(early.CExpiry)} — armed at {armed}, not restarted at the write's instant");
        Check(early.TimerC == 192,
            "and the counter still holds the running period",
            $"c={early.TimerC} — the armed value 16 is not in the counter until the roll-over");

        remainder = 0;
        _ = Ticks(192 * 64, ref remainder);          // the carry the first period left
        long secondPeriod = Ticks(16 * 64, ref remainder);
        bench.RunTo(armed);                          // the first period's roll-over

        TimersAndEvents.TraceSample after = bench.Timers.Sample();
        Check(bench.Timers.TimerCExpiries == 1,
            "the first period expired exactly once",
            $"{bench.Timers.TimerCExpiries} expiry(ies) by instant {armed}");
        Check(after.TimerC == 16 && after.CExpiry == armed + secondPeriod,
            "the roll-over loaded the armed value and armed the next period from it",
            $"c={after.TimerC}, cexp {Deadline(after.CExpiry)} — expected c=16, cexp {armed + secondPeriod} " +
            $"(16 counts × 64 clocks = {secondPeriod} ticks after the roll-over, the 625/48 carry kept)");
    }

    /// <summary>
    /// The prescaler's own edge is a clean restart: the datasheet says a new prescaler takes effect
    /// immediately and the first timeout is "indeterminate, no less than one nor more than 200 timer
    /// clock cycles" — the model takes the clean restart and says so (`design/timers-and-events.md`
    /// §3). This row is what stops the armed-write rule from being applied to the control register by
    /// symmetry: the deadline moves at once, and the periods that follow are ÷100's.
    /// </summary>
    static void ControlWriteRestarts()
    {
        Console.WriteLine();
        Console.WriteLine("The control write — \"a new prescaler value takes effect at once\"");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tcdr, 16);
        bench.Write(2 * Step, Mfp.Tcdcr, 0x50);     // ÷64
        bench.Write(3 * Step, Mfp.Tcdcr, 0x60);     // ÷100, mid-period

        bench.RunTo((3 * Step) - 1);
        long at64 = bench.Timers.Sample().CExpiry;
        bench.RunTo((3 * Step) + AnswerSlack);
        long at100 = bench.Timers.Sample().CExpiry;

        Check(at100 != at64 && at100 > 3 * Step,
            "a TCDCR write restarts the timer at once, with the data register's value",
            $"cexp {Deadline(at64)} → {Deadline(at100)} at the ÷100 write — the armed-write rule would have left {at64}");

        long remainder = 0;
        long period = Ticks(16 * 100, ref remainder);
        bench.RunTo(at100);

        Check(bench.Timers.TimerCExpiries == 1 && bench.Timers.Sample().CExpiry == at100 + period,
            "and the contract the control write armed is ÷100's",
            $"{bench.Timers.TimerCExpiries} expiry(ies), cexp {Deadline(bench.Timers.Sample().CExpiry)} — " +
            $"expected one expiry and {at100 + period} (16 counts × 100 clocks = {period} ticks)");
    }

    /// <summary>
    /// Corner 2: a counter read answers the value captured at that bus cycle's `DS` edge, and the
    /// capture stands until the next cycle. The falsifier is the third read: the data register holds
    /// 8 (an armed write) while the counter is still 192, so a model that answers `_r[0x23]` — or a
    /// live field that the write restarted — answers 8 and is red.
    /// </summary>
    static void TheLatch()
    {
        Console.WriteLine();
        Console.WriteLine("The DS latch — \"the value of the counter which was captured on the last low-to-high transition of DS\"");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tcdr, 0xC0);      // 192
        bench.Write(2 * Step, Mfp.Tcdcr, 0x50);     // ÷64: the OS's 200 Hz tick
        int first = bench.Read(3 * Step, Mfp.Tcdr);
        int again = bench.Read(4 * Step, Mfp.Tcdr);
        bench.Write(5 * Step, Mfp.Tcdr, 0x08);      // armed: the data register now holds 8
        int latched = bench.Read(6 * Step, Mfp.Tcdr);
        bench.RunTo((6 * Step) + AnswerSlack);

        Check(bench.Answer(first) == 0xC0,
            "a counter read answers the counter, not the control register",
            $"TCDR answered {bench.Answer(first):x2} after 192 was programmed at ÷64");

        Check(bench.Answer(again) == bench.Answer(first),
            "two reads with no count between them answer identically",
            $"{bench.Answer(first):x2}, then {bench.Answer(again):x2}");

        Check(bench.Answer(latched) == 0xC0,
            "the read answers the latch, not the data register the running timer has yet to load",
            $"TCDR answered {bench.Answer(latched):x2} with the data register holding 08 — " +
            "a live sample of the register file would answer 08");

        // The grid's sampler reads the same latch and must not move it: it is not a bus cycle.
        string answers = bench.Timers.RegisterFileAnswers();
        string atTcdr = answers.Substring(0x23 * 2, 2);
        Check(string.Equals(atTcdr, "c0", StringComparison.Ordinal),
            "the grid's sampler answers the latch too",
            $"the register file's answer at $FFFA23 is {atTcdr} with the data register holding 08");
    }

    /// <summary>
    /// Corner 3: the edge is the XOR's fall, so a write that changes nothing fires nothing. The
    /// no-op `AER` write is the falsifier the ticket names: the old rule (XOR *is* zero) re-armed
    /// all eight channels from a write that left both registers as they were.
    /// </summary>
    static void TheFallingEdge()
    {
        Console.WriteLine();
        Console.WriteLine("The falling edge — \"an exclusive-OR gate whose inputs are the edge bit and the input buffer\"");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);       // every line an input — this write is not an edge
        bench.Write(2 * Step, Mfp.Gpip, 0x00);      // the pins fall against the idle image: seven XORs fall
        bench.Write(3 * Step, Mfp.Iprb, 0x00);      // IPR is "old & written": a zero clears
        bench.Write(4 * Step, Mfp.Ipra, 0x00);
        bench.Write(5 * Step, Mfp.Aer, 0x00);       // AER is already 0: a write that changes nothing
        bench.RunTo((5 * Step) + AnswerSlack);

        Check(bench.Timers.Sample().Pending == 0,
            "a no-op AER write leaves the pending bits clear",
            $"pending {bench.Timers.Sample().Pending:x4} after an AER write of 00 that changed no bit — " +
            "the level rule re-armed all eight here");
    }

    /// <summary>
    /// The datasheet is silent on whether a pin that *becomes* an input is an edge. The model takes
    /// the pin as already at its level at the `DDR` write, so the write cannot fire — the choice is
    /// recorded in `design/timers-and-events.md` §7 and asserted here, because a careless
    /// implementation that carries the XOR from while the pin was an output fires all eight.
    /// </summary>
    static void TheDdrWrite()
    {
        Console.WriteLine();
        Console.WriteLine("The DDR write — a pin that becomes an input is not an edge (a model choice)");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0xFF);       // every line an output
        bench.Write(2 * Step, Mfp.Ddr, 0x00);       // and back to every line an input
        bench.RunTo((2 * Step) + AnswerSlack);

        Check(bench.Timers.Sample().Pending == 0,
            "a DDR write that makes a pin an input cannot fire its channel",
            $"pending {bench.Timers.Sample().Pending:x4} with GPIP at the tied lines' idle image FB");
    }

    /// <summary>
    /// And the XOR's other input is the edge bit itself: "changing the edge bit while interrupts are
    /// enabled may cause an interrupt on the corresponding channel". Raising the edge bits while the
    /// pins are low is a rising XOR (no edge); lowering them is the fall, on all eight at once.
    /// </summary>
    static void TheEdgeBitIsAnInput()
    {
        Console.WriteLine();
        Console.WriteLine("The edge bit — raising it is a rising XOR, lowering it is the edge");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);       // every line an input
        bench.Write(2 * Step, Mfp.Gpip, 0x00);      // every pin low
        bench.Write(3 * Step, Mfp.Iprb, 0x00);      // clear what the pins' fall set
        bench.Write(4 * Step, Mfp.Ipra, 0x00);
        bench.Write(5 * Step, Mfp.Aer, 0xFF);       // the XOR rises on every bit
        bench.Write(6 * Step, Mfp.Aer, 0x00);       // and the fall: all eight channels

        bench.RunTo((5 * Step) + AnswerSlack);
        int raised = bench.Timers.Sample().Pending;
        Check(raised == 0,
            "raising the edge bits over low pins is a rising XOR and fires nothing",
            $"pending {raised:x4} after AER 00 → FF");

        bench.RunTo((6 * Step) + AnswerSlack);
        int pending = bench.Timers.Sample().Pending;
        int channels = BitOperations.PopCount((uint)pending);
        Check(channels == 8,
            "lowering the edge bits over low pins is the falling edge on every channel",
            $"pending {pending:x4} — {channels} of 8 channel(s) set");
    }

    // ---- the arithmetic and the vocabulary ----------------------------------------------------

    /// <summary>
    /// `design/timers-and-events.md` §3's arithmetic, written out here: a period of N MFP clocks is
    /// N × 625/48 oscillator ticks, and the remainder in 1/48 tick is carried so a long series of
    /// expiries never drifts. Recomputed from the design's formula, never from `MfpClock`: the
    /// second period of a scenario differs from its first by one tick precisely because of the carry,
    /// so an expectation that called the model's own helper could not fail.
    /// </summary>
    static long Ticks(long clocks, ref long remainder)
    {
        long scaled = (clocks * 625) + remainder;
        remainder = scaled % 48;
        return scaled / 48;
    }

    static string Deadline(long deadline) => deadline == long.MaxValue ? "none" : deadline.ToString(CultureInfo.InvariantCulture);

    /// <summary>The MFP's register addresses — every one odd, because `RS1–RS5` are `A1–A5`.</summary>
    static class Mfp
    {
        internal const uint Gpip = 0xFFFA01;
        internal const uint Aer = 0xFFFA03;
        internal const uint Ddr = 0xFFFA05;
        internal const uint Ipra = 0xFFFA0B;
        internal const uint Iprb = 0xFFFA0D;
        internal const uint Tcdcr = 0xFFFA1D;
        internal const uint Tcdr = 0xFFFA23;
    }

    /// <summary>
    /// One machine, one bus master, and a script staged before anything runs: a scenario is a list of
    /// accesses at known instants, and each assertion reads the chip's own state or the bytes the
    /// reads answered. A fresh bench per row, so no row can be rescued by another's state.
    /// </summary>
    sealed class Bench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        int _stagedReads;
        bool _launched;

        internal Bench()
        {
            Machine = new MachineModel();
            _driver = new WorkloadDriver(Machine.Engine, _steps);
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

        /// <summary>Stages a read and returns its handle: <see cref="Answer"/> pairs it with its byte.</summary>
        internal int Read(long instant, uint address)
        {
            Stage();
            _steps.Add(new WorkloadDriver.Step(instant, WorkloadDriver.StepKind.Read, address, 0));
            return _stagedReads++;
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
    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif