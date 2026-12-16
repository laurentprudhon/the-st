#if DEBUG
// ============================================================================================
// check-timer-a — #137: Timer A exists, counts `TAI`'s delayed edge, expires at `TAADR`, sets
// source 13 (`IPRA` bit 5), vectors `(VR & 0xF0) | 13`, and its data register answers its own
// counter. The cross-talk the datasheet documents — "the interrupt channel associated with the
// input (I3 for TBI or I4 for TAI) is allowed to function normally" — is the same transition
// setting channel 6.
//
// **The delay is the part's, and this file writes it out**: `SINT` → `TAI` is eight shifts of the
// 74LS164 at `CLK2`'s 2 MHz on a 32 MHz master — 8 × 32 = **128 ticks** (`U900` pin 13, `Q7`;
// `design/timers-and-events.md` §10.1, `research/standard-parts-implementation.md` §7). The
// expectation is that constant, never a call into the chip.
//
// **`Sink` steps are wire writes, not bus cycles**, so their instant is exact — the System Control
// Unit's ~24-tick answer slack (`MfpBench.AnswerSlack`) applies to register accesses only, and the
// rows below that assert an absolute instant are all on a `Sink`'s own tick.
// ============================================================================================

using TheST.Machine.Chips;
using static TheST.Harness.MfpCheck;

namespace TheST.Harness;

internal static class MfpTimerAChecks
{
    /// <summary>
    /// Eight shifts at `CLK2`'s 2 MHz on the 32 MHz master: 500 ns is 16 ticks, so 8 × 16 = **128**
    /// (design §10.1; `U900` pin 13 is `Q7`, the eighth stage).
    /// </summary>
    const long TaiDelay = 8 * 16;

    internal static int Run()
    {
        Reset();
        Console.WriteLine("check-timer-a — #137: the event counter, the 4 µs delay, source 13 and the I4 cross-talk");

        CountsAndExpires();
        TheDelayIsADate();
        TheDataRegisterIsItsOwn();
        TheCrossTalk();
        IntervalMode();

        Console.WriteLine();
        Console.WriteLine(Failures == 0 ? "timer-a PASS" : $"timer-a FAIL — {Failures} assertion(s)");
        return Failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// A programmed `TAADR` of 5 counts exactly five active edges, reloads the counter, sets `IPRA`
    /// bit 5 (`0x20`) at the last one, and answers `(VR &amp; 0xF0) | 13` at the acknowledge.
    /// </summary>
    static void CountsAndExpires()
    {
        Console.WriteLine();
        Console.WriteLine("Five counts — \"the main counter will decrement\" at TAADR events");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ddr, 0x00);       // every line an input
        bench.Write(2 * Step, Mfp.Aer, 0x10);       // bit 4 set: the frame end's rise is TAI's edge
        bench.Write(3 * Step, Mfp.Tadr, 5);         // five counts a period — the data first: a write
        bench.Write(4 * Step, Mfp.Tacr, 0x08);      // against a running timer is *armed* (design §6)
        bench.Write(5 * Step, Mfp.Vr, 0x40);        // the vector base
        bench.Write(6 * Step, Mfp.Ipra, 0x00);      // and nothing pending to start with
        bench.Write(7 * Step, Mfp.Iera, 0x20);      // source 13 enabled — IERA bit 5
        bench.Write(8 * Step, Mfp.ImskA, 0x20);     // and unmasked, or the acknowledge is stale

        long first = 9 * Step;
        for (int count = 0; count < 5; count++)
        {
            bench.Sink(first + (count * 4 * Step), true);   // the frame end asserts: the TAI edge
            bench.Sink(first + (count * 4 * Step) + 1, false);
        }

        long last = first + (5 * 4 * Step) - 4 * Step;   // the fifth assertion; its release is at +1
        bench.RunTo(last + 1 + TaiDelay);           // the fifth delayed edge has been applied

        TimersAndEvents.TraceSample after = bench.Timers.Sample();
        Check(bench.Timers.TaiEdges == 5,
            "five SINT pulses made five TAI edges",
            $"TaiEdges {bench.Timers.TaiEdges} after 5 asserted SINT records");
        Check(bench.Timers.TimerAExpiries == 1,
            "the fifth count expired Timer A exactly once",
            $"TimerAExpiries {bench.Timers.TimerAExpiries} with TAADR 5");
        Check((after.Pending & 0x2000) != 0,
            "the expiry set source 13 — IPRA bit 5",
            $"pending {after.Pending:x4} after the fifth count (IPRA bit 5 is 0x2000 of the pending word)");
        Check(after.TimerA == 5,
            "and the counter reloaded from TAADR",
            $"a={after.TimerA} — the datasheet's \"reloading from the data register\"");

        bool taken = bench.Timers.TryVector(last + 1 + TaiDelay + 10, out byte vector);
        Check(taken && vector == ((0x40 & 0xF0) | 13),
            "the acknowledge vectors (VR & 0xF0) | 13",
            $"taken={taken}, vector {vector:x2} — expected {(0x40 & 0xF0) | 13:x2} (VR's base 4, channel 13)");
    }

    /// <summary>
    /// The 4 µs is *before* `<c>TAI</c>`, so it belongs in the chip's deadline and not in a lazy
    /// check: at `SINT + 127` the counter is untouched, at `SINT + 128` it has counted. A model that
    /// counted at the record's own instant — Hatari does, and says why — fails the first half.
    /// </summary>
    static void TheDelayIsADate()
    {
        Console.WriteLine();
        Console.WriteLine("The 74LS164 — eight shifts of 500 ns, and the count lands 128 ticks later");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Aer, 0x10);       // bit 4: the rise is the active transition
        bench.Write(2 * Step, Mfp.Tadr, 0x03);
        bench.Write(3 * Step, Mfp.Tacr, 0x08);

        long counts = 4 * Step;
        bench.Sink(counts, true);                   // the frame end: the line rises, TAI with it

        bench.RunTo(counts + TaiDelay - 1);
        int before = bench.Timers.Sample().TimerA;
        long edge = bench.Timers.Sample().AEdge;

        bench.RunTo(counts + TaiDelay);
        int at = bench.Timers.Sample().TimerA;
        long edgeAfter = bench.Timers.Sample().AEdge;

        Check(before == 3,
            "one tick before the delay the counter has not moved",
            $"a={before} at {counts + TaiDelay - 1} for the transition at {counts}");
        Check(edge == counts + TaiDelay,
            "and the delayed edge is a date the chip armed from the record",
            $"aedge {Deadline(edge)} — expected {counts + TaiDelay} (record {counts} + {TaiDelay} ticks)");
        Check(at == 2,
            "at the delay the counter has counted once",
            $"a={at} at {counts + TaiDelay}");
        Check(edgeAfter == long.MaxValue,
            "and the date is spent, not re-armed",
            $"aedge {Deadline(edgeAfter)} after the transition was applied");
    }

    /// <summary>
    /// `TADR` answers its own counter — the read #136 left standing as Timer C's. The falsifier is
    /// the value: 5 programmed, two counted, so the `DS` latch says 3 and Timer C's counter (0, never
    /// programmed here) says 0.
    /// </summary>
    static void TheDataRegisterIsItsOwn()
    {
        Console.WriteLine();
        Console.WriteLine("TADR answers Timer A — the lie #136 left standing, fixed");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Aer, 0x10);
        bench.Write(2 * Step, Mfp.Tadr, 0x05);
        bench.Write(3 * Step, Mfp.Tacr, 0x08);

        long assert = 4 * Step;
        bench.Sink(assert, true);
        bench.Sink(assert + 1, false);
        bench.Sink(assert + 4 * Step, true);
        bench.Sink((assert + 4 * Step) + 1, false);

        int read = bench.Read(assert + (2 * 4 * Step), Mfp.Tadr);
        bench.RunTo(assert + (2 * 4 * Step) + AnswerSlack);

        Check(bench.Answer(read) == 0x03,
            "TADR answers its own counter: 5 programmed, two counted",
            $"TADR answered {bench.Answer(read):x2} — expected 03; Timer C's counter is 0, and a " +
            "model that answered it would read 00");
    }

    /// <summary>
    /// The documented cross-talk: "the interrupt channel associated with the input (I3 for TBI or I4
    /// for TAI) is allowed to function normally". `I4` is `GPIP4`'s channel — source 6, the keyboard
    /// ACIA's — so the very transition that counts sets it too, and `AER` bit 4 selects which edge is
    /// the active one for both.
    /// </summary>
    static void TheCrossTalk()
    {
        Console.WriteLine();
        Console.WriteLine("The cross-talk — I4 is TAI's channel, and AER bit 4 selects the edge");

        // (a) AER bit 4 set: the frame end's rise is the active transition, and it sets I4 too.
        var high = new Bench();
        high.Write(1 * Step, Mfp.Ddr, 0x00);
        high.Write(2 * Step, Mfp.Aer, 0x10);        // bit 4: the rising TAI level is the active one
        high.Write(3 * Step, Mfp.Tadr, 0x04);
        high.Write(4 * Step, Mfp.Tacr, 0x08);
        high.Write(5 * Step, Mfp.Ierb, 0x40);       // enable channel 6 — the cross-talk's pending source
        high.Write(5 * Step + 100, Mfp.Iprb, 0x00); // the AER write may have fired channel 6
        long rise = 6 * Step;
        high.Sink(rise, true);
        high.RunTo(rise + TaiDelay);

        TimersAndEvents.TraceSample once = high.Timers.Sample();
        Check((once.Pending & 0x40) != 0,
            "a counted edge also sets channel 6 — IPRB bit 6, the keyboard ACIA's",
            $"pending {once.Pending:x4} one TAI edge after AER = 10 (IPRB bit 6 is 0x40)");
        Check(once.TimerA == 3,
            "and the counter counted the same edge",
            $"a={once.TimerA} from TAADR 4");

        // (b) AER bit 4 clear: the release is the active transition and the rise counts for nothing.
        var low = new Bench();
        low.Write(1 * Step, Mfp.Ddr, 0x00);
        low.Write(2 * Step, Mfp.Aer, 0x00);
        low.Write(3 * Step, Mfp.Tadr, 0x04);
        low.Write(4 * Step, Mfp.Tacr, 0x08);
        long fall = 5 * Step;
        low.Sink(fall, true);                       // rising: not the active transition at AER = 00
        low.Sink(fall + 4 * Step, false);           // and the release: the falling one
        low.RunTo(fall + TaiDelay);
        int afterRise = low.Timers.Sample().TimerA;
        low.RunTo(fall + (4 * Step) + TaiDelay);

        Check(afterRise == 4,
            "with AER bit 4 clear, the frame end's rise is not the active transition",
            $"a={afterRise} still at TAADR after the rising TAI transition");
        Check(low.Timers.Sample().TimerA == 3,
            "and the release is",
            $"a={low.Timers.Sample().TimerA} after the falling TAI transition");
    }

    /// <summary>
    /// The mode table's other half: `TACR` 1–7 clock Timer A from the prescaler, and the period is
    /// `data × divider` MFP clocks with the 625/48 carry — the row that makes "a computed period is
    /// awaited" true for A as #136 made it true for B.
    /// </summary>
    static void IntervalMode()
    {
        Console.WriteLine();
        Console.WriteLine("Interval mode — TACR 0007: ÷200, sixteen counts, one expiry a period");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tadr, 16);
        bench.Write(2 * Step, Mfp.Iera, 0x20);      // enable source 13 (datasheet §4.3.1)
        bench.Write(3 * Step, Mfp.Tacr, 0x07);      // ÷200, delay mode: 3 200 MFP clocks a period

        bench.RunTo((3 * Step) + AnswerSlack);      // the control write has landed, first period running
        long armed = bench.Timers.Sample().AExpiry;
        long remainder = 0;
        long period = Ticks(16 * 200, ref remainder);
        long origin = armed - period;

        Check(origin > 3 * Step && origin <= (3 * Step) + AnswerSlack,
            "the control write armed one whole period from its own instant",
            $"aexp {Deadline(armed)} — 16 counts × 200 clocks = 3 200 MFP clocks = {period} ticks after " +
            $"a write at {origin}, in ({3 * Step}, {(3 * Step) + AnswerSlack}]");

        // The carry the first period left belongs to the second, and the check carries it too.
        long carry = 0;
        _ = Ticks(16 * 200, ref carry);
        long next = Ticks(16 * 200, ref carry);

        bench.RunTo(armed);
        TimersAndEvents.TraceSample after = bench.Timers.Sample();
        Check(bench.Timers.TimerAExpiries == 1 && (after.Pending & 0x2000) != 0,
            "the period expired once and set source 13",
            $"{bench.Timers.TimerAExpiries} expiry(ies), pending {after.Pending:x4} at {armed}");
        Check(after.AExpiry == armed + next,
            "and the next period was armed from the data register, carry kept",
            $"aexp {Deadline(after.AExpiry)} — expected {armed + next} ({next} ticks, the 625/48 carry of " +
            $"the first period included)");
    }
}
#endif
