#if DEBUG
// ============================================================================================
// check-gpip-channels / check-mfp-corners — #136: the datasheet's channel map and its three
// corners, driven as bus cycles through the System Control Unit's MFPCS select.
//
// **One fresh machine per row**, and every expectation written from the datasheet's sentence
// (`MfpBench.cs` carries the bench, the addresses and the 625/48 arithmetic). The corners, and
// their words (MC68901, via `research/standard-parts-implementation.md` §3.2):
//   1. a write to a timer's data register while the timer runs "is not loaded into the timer until
//      the timer counts through 01 (hexadecimal)" — armed, not applied;
//   2. reading the counter answers "the value of the counter which was captured on the last low-to-
//      high transition of the `DS` pin" — a latch, not a live sample;
//   3. an edge is `GPIP ⊕ AER` **falling** to zero, because the detector is "an exclusive-OR gate
//      whose inputs are the edge bit and the input buffer" — so a write that changes nothing fires
//      nothing, and changing the edge bit itself "may cause an interrupt-producing transition".
//
// **#137 changed what "the line" is.** The input buffer is the pin, and a pin moves only when a
// driver moves it: "a write to the data register does not change an input buffer". These rows
// therefore drive lines with `Bench.Pin` — a driver's act — instead of writing `GPIP` and calling
// that a level. The assertions are unchanged; the scenarios are not, and that is the ticket's
// Block-2 consequence written into the rows that used to stand in for a driver.
// ============================================================================================

using System.Numerics;
using TheST.Machine.Chips;
using static TheST.Harness.MfpCheck;

namespace TheST.Harness;

internal static class MfpRowChecks
{
    // ---- check-gpip-channels ----------------------------------------------------------------
    internal static int RunChannels()
    {
        Reset();
        Console.WriteLine("check-gpip-channels — #136: GPIP bit n is source n only for n <= 3");

        for (int bit = 0; bit < 8; bit++)
        {
            ChannelRow(bit);
        }

        Console.WriteLine();
        Console.WriteLine(Failures == 0 ? "gpip-channels PASS" : $"gpip-channels FAIL — {Failures} assertion(s)");
        return Failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// One bit per row: the line is driven high, then low, with `AER` = 0 — so the XOR falls — and the
    /// assertion is *which* `IPRA`/`IPRB` bit set. The state before the edge is asserted clear in the
    /// same scenario, so a pending bit left over from the setup cannot pass for the edge's own.
    /// </summary>
    static void ChannelRow(int bit)
    {
        int source = SourceOfBit[bit];
        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);                 // every line an input
        bench.Write(2 * Step, Mfp.Aer, 0x00);                 // active low: a high-to-low pin is the edge
        bench.Write(3 * Step, source < 8 ? Mfp.Ierb : Mfp.Iera,
            source < 8 ? 1 << source : 1 << (source - 8));    // enable this channel (datasheet §4.3.1)
        bench.Pin(4 * Step, bit, true);                       // this line high: no XOR falls
        bench.Write(5 * Step, Mfp.Iprb, 0x00);                // clear whatever the setup left pending
        bench.Write(6 * Step, Mfp.Ipra, 0x00);
        int before = bench.Read(7 * Step, Mfp.Iprb);
        bench.Pin(8 * Step, bit, false);                      // this line falls
        int low = bench.Read(9 * Step, Mfp.Iprb);
        int high = bench.Read(10 * Step, Mfp.Ipra);
        bench.RunTo(11 * Step);

        int expectedLow = source < 8 ? 1 << source : 0;
        int expectedHigh = source >= 8 ? 1 << (source - 8) : 0;
        int iprb = bench.Answer(low);
        int ipra = bench.Answer(high);

        Check(bench.Answer(before) == 0,
            $"GPIP{bit}: nothing is pending before the edge",
            $"IPRB answered {bench.Answer(before):x2} with the line high, after the setup's bits were cleared");

        Check(iprb == expectedLow && ipra == expectedHigh,
            $"GPIP{bit} → source {source}",
            $"IPRB {iprb:x2}, IPRA {ipra:x2} — expected IPRB {expectedLow:x2}, IPRA {expectedHigh:x2} " +
            $"(source {source} is {(source < 8 ? $"IPRB bit {source}" : $"IPRA bit {source - 8}")})");
    }

    // ---- check-mfp-corners ------------------------------------------------------------------
    internal static int RunCorners()
    {
        Reset();
        Console.WriteLine("check-mfp-corners — #136: the armed data write, the DS latch, the falling edge");

        ArmedWrite();
        ArmedWriteD();
        ControlWriteRestarts();
        TheLatch();
        TheLatchD();
        TheFallingEdge();
        TheDdrWrite();
        TheEdgeBitIsAnInput();

        Console.WriteLine();
        Console.WriteLine(Failures == 0 ? "mfp-corners PASS" : $"mfp-corners FAIL — {Failures} assertion(s)");
        return Failures == 0 ? 0 : 1;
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
    /// Corner 1's Timer D twin (#738): the same armed data write on the prescaler field in TCDCR's low
    /// nibble — 192 counts at ÷100, an armed 16 mid-period, and the roll-over that loads it.
    /// </summary>
    static void ArmedWriteD()
    {
        Console.WriteLine();
        Console.WriteLine("The armed write — Timer D's twin (TCDCR low nibble, ÷100)");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ierb, 0x10);       // source 4 enabled: the expiry is a date
        bench.Write(1 * Step, Mfp.Tddr, 192);
        bench.Write(2 * Step, Mfp.Tcdcr, 0x06);     // D ÷100
        bench.Write(3 * Step, Mfp.Tddr, 16);        // armed: not applied while the timer runs

        bench.RunTo((3 * Step) - 1);
        long armed = bench.Timers.Sample().DExpiry;

        long remainder = 0;
        long firstPeriod = Ticks(192 * 100, ref remainder);
        long origin = armed - firstPeriod;
        Check(origin > 2 * Step && origin <= (2 * Step) + AnswerSlack,
            "Timer D: the prescaler armed one whole period from the control write",
            $"dexp {Deadline(armed)} — 192 counts × 100 clocks = 19 200 MFP clocks = {firstPeriod} ticks " +
            $"after a write at {origin}, which sits in ({2 * Step}, {(2 * Step) + AnswerSlack}]");

        bench.RunTo((3 * Step) + AnswerSlack);
        TimersAndEvents.TraceSample early = bench.Timers.Sample();
        Check(early.DExpiry == armed,
            "Timer D: the mid-period TDDR write left the running expiry in place",
            $"dexp {Deadline(early.DExpiry)} — armed at {armed}, not restarted at the write's instant");
        Check(early.TimerD == 192,
            "Timer D: and the counter still holds the running period",
            $"d={early.TimerD} — the armed value 16 is not in the counter until the roll-over");

        remainder = 0;
        _ = Ticks(192 * 100, ref remainder);
        long secondPeriod = Ticks(16 * 100, ref remainder);
        bench.RunTo(armed);

        TimersAndEvents.TraceSample after = bench.Timers.Sample();
        Check(bench.Timers.TimerDExpiries == 1,
            "Timer D: the first period expired exactly once",
            $"{bench.Timers.TimerDExpiries} expiry(ies) by instant {armed}");
        Check(after.TimerD == 16 && after.DExpiry == armed + secondPeriod,
            "Timer D: the roll-over loaded the armed value and armed the next period from it",
            $"d={after.TimerD}, dexp {Deadline(after.DExpiry)} — expected d=16, dexp {armed + secondPeriod} " +
            $"(16 counts × 100 clocks = {secondPeriod} ticks after the roll-over, the 625/48 carry kept)");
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
    /// Corner 2: a counter read answers the live main counter captured at that bus cycle's `DS`
    /// edge. Two reads one `Step` apart differ by the counts that elapsed (≈ 9.8 counts at ÷64), and
    /// the third read — with the data register holding 8 (an armed write) but the running period
    /// still 192's — answers the live down-counter, not the reload value 192 and not the armed 8.
    /// </summary>
    static void TheLatch()
    {
        Console.WriteLine();
        Console.WriteLine("The DS latch — \"the value of the counter which was captured on the last low-to-high transition of DS\"");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tcdr, 0xC0);      // 192
        bench.Write(2 * Step, Mfp.Tcdcr, 0x50);     // ÷64: 192 × 64 clocks = 160 000 ticks
        int first = bench.Read(3 * Step, Mfp.Tcdr);
        int again = bench.Read(4 * Step, Mfp.Tcdr);
        bench.Write(5 * Step, Mfp.Tcdr, 0x08);      // armed: the data register now holds 8
        int latched = bench.Read(6 * Step, Mfp.Tcdr);
        bench.RunTo((6 * Step) + AnswerSlack);

        long carry = 0;
        long period = Ticks(192 * 64, ref carry);
        int expectedFirst = RemainingCounts(period - Step, 64);
        int expectedAgain = RemainingCounts(period - (2 * Step), 64);
        int expectedLatched = RemainingCounts(period - (4 * Step), 64);

        Check(bench.Answer(first) == expectedFirst,
            "a counter read answers the live down-counter, not the reload value",
            $"TCDR answered {bench.Answer(first):x2} one Step after the control write — expected {expectedFirst} " +
            $"(${expectedFirst:x2}) (192 counts ÷64 = {period} ticks; the reload value would answer C0)");

        Check(bench.Answer(again) == expectedAgain && bench.Answer(again) < bench.Answer(first),
            "two reads one Step apart differ by the counts that elapsed",
            $"{bench.Answer(first):x2}, then {bench.Answer(again):x2} one Step = {Step} ticks later — expected " +
            $"{expectedAgain} (${expectedAgain:x2}) (the old row asserted both equal C0 under a false 'no count between them')");

        Check(bench.Answer(latched) == expectedLatched,
            "the read answers the running counter, not the armed data register value 08",
            $"TCDR answered {bench.Answer(latched):x2} with the data register holding 08 — expected {expectedLatched} " +
            $"(${expectedLatched:x2}); a live sample of the register file would answer 08 and the reload value C0");

        // The grid's sampler reads the same latch and must not move it: it is not a bus cycle.
        string answers = bench.Timers.RegisterFileAnswers();
        string atTcdr = answers.Substring(0x23 * 2, 2);
        Check(string.Equals(atTcdr, bench.Answer(latched).ToString("x2"), StringComparison.Ordinal),
            "the grid's sampler answers the DS latch, not a new sample",
            $"the register file's answer at $FFFA23 is {atTcdr} against the last read's {bench.Answer(latched):x2}");
    }

    /// <summary>
    /// The remaining main-counter counts in <paramref name="ticks"/> at <paramref name="divider"/>,
    /// from the bench's own 625/48 arithmetic: ceil(ticks × 2 457 600 / 32 000 000 / divider).
    /// </summary>
    static int RemainingCounts(long ticks, int divider)
    {
        double clocks = ticks * 2_457_600.0 / 32_000_000.0;
        return (int)Math.Ceiling(clocks / divider);
    }

    /// <summary>
    /// Corner 2's Timer D twin (#738): TDDR answers the live down-counter captured at the read's DS
    /// edge — not the reload value and not the armed byte.
    /// </summary>
    static void TheLatchD()
    {
        Console.WriteLine();
        Console.WriteLine("The DS latch — Timer D's twin (TDDR ÷100)");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tddr, 0xC0);      // 192
        bench.Write(2 * Step, Mfp.Tcdcr, 0x06);     // D ÷100: 192 × 100 clocks = 250 000 ticks
        int first = bench.Read(3 * Step, Mfp.Tddr);
        int again = bench.Read(4 * Step, Mfp.Tddr);
        bench.Write(5 * Step, Mfp.Tddr, 0x08);      // armed: the data register now holds 8
        int latched = bench.Read(6 * Step, Mfp.Tddr);
        bench.RunTo((6 * Step) + AnswerSlack);

        long carry = 0;
        long period = Ticks(192 * 100, ref carry);
        int expectedFirst = RemainingCounts(period - Step, 100);
        int expectedAgain = RemainingCounts(period - (2 * Step), 100);
        int expectedLatched = RemainingCounts(period - (4 * Step), 100);

        Check(bench.Answer(first) == expectedFirst,
            "Timer D: a counter read answers the live down-counter, not the reload value",
            $"TDDR answered {bench.Answer(first):x2} one Step after the control write — expected {expectedFirst} " +
            $"(${expectedFirst:x2}) (192 counts ÷100 = {period} ticks; the reload value would answer C0)");

        Check(bench.Answer(again) == expectedAgain && bench.Answer(again) < bench.Answer(first),
            "Timer D: two reads one Step apart differ by the counts that elapsed",
            $"{bench.Answer(first):x2}, then {bench.Answer(again):x2} one Step = {Step} ticks later — expected " +
            $"{expectedAgain} (${expectedAgain:x2})");

        Check(bench.Answer(latched) == expectedLatched,
            "Timer D: the read answers the running counter, not the armed data register value 08",
            $"TDDR answered {bench.Answer(latched):x2} with the data register holding 08 — expected {expectedLatched} " +
            $"(${expectedLatched:x2}); a live sample of the register file would answer 08 and the reload value C0");
    }

    /// <summary>
    /// Corner 3: the edge is the XOR's fall, so a write that changes nothing fires nothing. The
    /// no-op `AER` write is the falsifier the ticket names: the old rule (XOR *is* zero) re-armed all
    /// eight channels from a write that left both registers as they were — and it still would here,
    /// with every pin low and `AER` zero.
    /// </summary>
    static void TheFallingEdge()
    {
        Console.WriteLine();
        Console.WriteLine("The falling edge — \"an exclusive-OR gate whose inputs are the edge bit and the input buffer\"");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ierb, 0xCF);      // enable GPIP0-3, 6, 7 (sources 0,1,2,3,6,7)
        bench.Write(2 * Step, Mfp.Iera, 0xC0);      // enable GPIP6, 7 (sources 14, 15)
        bench.Write(3 * Step, Mfp.Ddr, 0x00);       // every line an input — this write is not an edge
        for (int bit = 0; bit < 8; bit++)
        {
            bench.Pin((4 * Step) + (bit * 16), bit, false);   // every pin falls against the idle image
        }

        bench.Write(5 * Step, Mfp.Iprb, 0x00);      // IPR is "old & written": a zero clears
        bench.Write(6 * Step, Mfp.Ipra, 0x00);
        bench.Write(7 * Step, Mfp.Aer, 0x00);       // AER is already 0: a write that changes nothing
        bench.RunTo((7 * Step) + AnswerSlack);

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
        bench.Write(1 * Step, Mfp.Ierb, 0xCF);      // enable every GPIP channel so "nothing" is a falsifier
        bench.Write(2 * Step, Mfp.Iera, 0xC0);
        bench.Write(3 * Step, Mfp.Ddr, 0xFF);       // every line an output
        bench.Write(4 * Step, Mfp.Ddr, 0x00);       // and back to every line an input
        bench.RunTo((4 * Step) + AnswerSlack);

        Check(bench.Timers.Sample().Pending == 0,
            "a DDR write that makes a pin an input cannot fire its channel",
            $"pending {bench.Timers.Sample().Pending:x4} with the pins at the tied lines' idle image FB");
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
        bench.Write(1 * Step, Mfp.Ierb, 0xCF);      // enable every GPIP channel (datasheet §4.3.1)
        bench.Write(2 * Step, Mfp.Iera, 0xC0);
        bench.Write(3 * Step, Mfp.Ddr, 0x00);       // every line an input
        for (int bit = 0; bit < 8; bit++)
        {
            bench.Pin((4 * Step) + (bit * 16), bit, false);   // every pin low
        }

        bench.Write(5 * Step, Mfp.Iprb, 0x00);      // clear what the pins' fall set
        bench.Write(6 * Step, Mfp.Ipra, 0x00);
        bench.Write(7 * Step, Mfp.Aer, 0xFF);       // the XOR rises on every bit
        bench.Write(8 * Step, Mfp.Aer, 0x00);       // and the fall: all eight channels

        bench.RunTo((7 * Step) + AnswerSlack);
        int raised = bench.Timers.Sample().Pending;
        Check(raised == 0,
            "raising the edge bits over low pins is a rising XOR and fires nothing",
            $"pending {raised:x4} after AER 00 → FF");

        bench.RunTo((8 * Step) + AnswerSlack);
        int pending = bench.Timers.Sample().Pending;
        int channels = BitOperations.PopCount((uint)pending);
        Check(channels == 8,
            "lowering the edge bits over low pins is the falling edge on every channel",
            $"pending {pending:x4} — {channels} of 8 channel(s) set");
    }
}
#endif
