#if DEBUG
// ============================================================================================
// check-timers-interrupts — the Timers and events chip as the CPU sees it: timer registers,
// live counters, stop/restart, all four timers' expiries, event-count edges, the pending/enable
// gate, the encoder, the vector/EOI path, and real 68000 programs that take the level-6 interrupt.
//
// **Expectations are the datasheet's sentences and the two vendored oracles' code**, never a call
// into the model:
//   - MC68HC901 User's Manual §4.3.1: "a disabled channel is completely inactive; interrupts
//     received on the channel are ignored by the MFP"; §4.3.2: pending is set on an enabled
//     channel. Hatari `MFP_InputOnChannel` (`mfp.c:1101`) and Steem `GetInterrupt` (`mfp.cpp:877`)
//     both set pending only when the channel is enabled; NeoST `Mfp::raiseAt` clears it when not.
//   - §6.2.1: the timer data register "contain[s] the value of their respective main counter" —
//     captured at the `DS` edge, i.e. the live down-counter at a bus read. Hatari `MFP_ReadTimer_*`
//     (`mfp.c:1552,1596`) and Steem `CalcTimerCounter` (`mfp.cpp:364`) compute it from the
//     remaining time.
//   - §6.2.2: "when the timer is stopped, the contents of the timer's main counter are not
//     affected" — so stop keeps the remaining count and a restart continues from it. Both
//     oracles capture it on the stop (`MFP_ReadTimer_CD(..., true)`, `CalcTimerCounter`).
//   - §6.1.1: a timeout reloads from the data register, and a data write while running is armed
//     until the counter reaches 01. Both oracles do this.
//   - §4.3.4: an in-service bit "is cleared whenever ... the S bit of the vector register is
//     cleared" (both Hatari `MFP_VectorReg_WriteByte` and Steem `iow.cpp:1660` clear ISR when the
//     S bit is written low).
//   - §4.1.1: pending interrupts are presented "in order of priority", not arrival time; Steem
//     `UpdateNextIrq` scans 15→0 exactly as the model does, while Hatari/NeoST add a chronological
//     tie-break that is their instruction-granularity artefact.
//   - §6.1.3: Timer B's event-count active edge is AER bit 3 (`TBI`'s channel is I3); Hatari
//     `MFP_ActiveEdge_WriteByte` and Steem `ComputeNextTimerB` both use it to choose DE start/end.
//   - Pulse-width controls (`1001`–`1111`): the manual defines a pulse-width mode; Hatari and
//     Steem fold them into delay mode (`MFP_StartTimer_AB` clears bit 3; Steem masks `& 7`), while
//     the model reads bit 3 as event count. None of the three is the datasheet's mode; the row
//     records the oracle consensus (delay) as the reference.
//   - Timer D: both oracles run it, decrement it, set source 4 and compute a live read. The ADR
//     0013 §4 ruling (confirmed by the owner 2026-12-16) leaves it arithmetic while the USART is
//     a stub: the rows assert the ruled behaviour and print a `note` for the oracle difference.
// ============================================================================================

using System.Globalization;
using TheST.Machine;
using TheST.Machine.Chips;
using static TheST.Harness.MfpCheck;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class TimersInterruptsChecks
{
    static int _failures;
    static int _checks;

    const uint IsrA = 0xFFFA0F;
    const uint IsrB = 0xFFFA11;

    internal static int Run()
    {
        _failures = 0;
        _checks = 0;

        Console.WriteLine("check-timers-interrupts — the MFP's timers and interrupts as the CPU sees them");
        Console.WriteLine();

        TheControlRegisters();
        TheTimerRestarts();
        TheLiveCounter();
        TheStopAndRestart();
        TheArmedDataWrite();
        TheTimerModes();
        TheDisabledTimerD();
        TheEventEdges();
        TheInterruptGate();
        TheEncoderAndIrq();
        TheCpuPrograms();
        TheResetAndTheLevel();
        TheSpuriousInterrupt();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? $"timers-interrupts PASS — {_checks} assertion(s)"
            : $"timers-interrupts FAIL — {_failures} of {_checks} assertion(s) differ");
        return _failures == 0 ? 0 : 1;
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        _checks++;
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

    static void Note(string what, string detail) =>
        Console.WriteLine($"   note  {what} — {detail}");

    // ---- 1. the timer registers -------------------------------------------------------------

    static void TheControlRegisters()
    {
        Console.WriteLine("the control registers — unused bits read zero, independent timers");

        // TACR/TBCR bits 7-5 unused and bit 4 is the output-reset pulse: both oracles store &0x0F.
        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tacr, 0xF5);
        bench.Write(2 * Step, Mfp.Tbcr, 0xFA);
        bench.Write(3 * Step, Mfp.Tcdcr, 0xFF);
        int tacr = bench.Read(4 * Step, Mfp.Tacr);
        int tbcr = bench.Read(5 * Step, Mfp.Tbcr);
        int tcdcr = bench.Read(6 * Step, Mfp.Tcdcr);
        bench.RunTo((6 * Step) + AnswerSlack);

        Check(bench.Answer(tacr) == 0x05,
            "TACR stores only its low nibble — bits 7-4 read zero",
            $"TACR answered {bench.Answer(tacr):x2} after writing F5 (wanted 05; Hatari &0x0F, Steem &0x0F)");
        Check(bench.Answer(tbcr) == 0x0A,
            "TBCR stores only its low nibble — bits 7-4 read zero",
            $"TBCR answered {bench.Answer(tbcr):x2} after writing FA (wanted 0A; Hatari &0x0F, Steem &0x0F)");
        Check(bench.Answer(tcdcr) == 0x77,
            "TCDCR stores bits 6-4 and 2-0 only — bits 7 and 3 read zero",
            $"TCDCR answered {bench.Answer(tcdcr):x2} after writing FF (wanted 77; datasheet §6.2.2 unused bits read zero, Steem &0x77)");

        // bit4 of TACR is RESET TAO, not a mode bit: writing 0x10 leaves the timer stopped, so a
        // data write loads the counter at once (datasheet §6.2.1). The data register reads back 0x44.
        var stopped = new Bench();
        stopped.Write(1 * Step, Mfp.Tacr, 0x10);
        stopped.Write(2 * Step, Mfp.Tadr, 0x44);
        int tadr = stopped.Read(3 * Step, Mfp.Tadr);
        stopped.RunTo((3 * Step) + AnswerSlack);

        Check(stopped.Answer(tadr) == 0x44,
            "TACR bit4 is RESET TAO, not a mode bit — a data write after it loads the stopped counter",
            $"TADR answered {stopped.Answer(tadr):x2} after writing TACR=10 then TADR=44 (wanted 44; both oracles mask TACR to 0x0F)");
        Console.WriteLine();
    }

    // ---- 2. control writes and the independent timers --------------------------------------

    static void TheTimerRestarts()
    {
        Console.WriteLine("control writes — a same-value write and another timer's write leave a running timer alone");

        // (a) rewriting Timer C's control with the same value does not restart it.
        var same = new Bench();
        same.Write(1 * Step, Mfp.Tcdr, 200);
        same.Write(2 * Step, Mfp.Tcdcr, 0x60);
        same.Write(4 * Step, Mfp.Tcdcr, 0x60);     // same value, mid-period
        same.RunTo((2 * Step) + AnswerSlack);
        long before = same.Timers.Sample().CExpiry;
        same.RunTo((4 * Step) - 1);
        long mid = same.Timers.Sample().CExpiry;
        same.RunTo((4 * Step) + AnswerSlack);
        long after = same.Timers.Sample().CExpiry;

        Check(mid == before && after == before,
            "re-writing TCDCR with the same value leaves the running deadline untouched",
            $"cexp {Deadline(before)} → {Deadline(mid)} before the write → {Deadline(after)} after it " +
            "(Hatari and Steem skip a control write whose fields are unchanged)");

        // (b) writing TACR to start Timer A does not restart a running Timer C.
        var crossC = new Bench();
        crossC.Write(1 * Step, Mfp.Tcdr, 200);
        crossC.Write(2 * Step, Mfp.Tcdcr, 0x60);
        crossC.Write(4 * Step, Mfp.Tacr, 0x07);     // Timer A ÷200, data 0 = 256
        crossC.RunTo((2 * Step) + AnswerSlack);
        long cBefore = crossC.Timers.Sample().CExpiry;
        crossC.RunTo((4 * Step) + AnswerSlack);
        long cAfter = crossC.Timers.Sample().CExpiry;

        Check(cAfter == cBefore,
            "a TACR write changes Timer A only — Timer C's deadline is untouched",
            $"C cexp {Deadline(cBefore)} → {Deadline(cAfter)} after TACR=07 (both oracles start only Timer A)");

        // (c) writing TBCR to start Timer B does not restart a running Timer A.
        var crossA = new Bench();
        crossA.Write(1 * Step, Mfp.Tadr, 200);
        crossA.Write(2 * Step, Mfp.Tacr, 0x06);      // Timer A ÷100
        crossA.Write(4 * Step, Mfp.Tbcr, 0x07);      // Timer B ÷200
        crossA.RunTo((2 * Step) + AnswerSlack);
        long aBefore = crossA.Timers.Sample().AExpiry;
        crossA.RunTo((4 * Step) + AnswerSlack);
        long aAfter = crossA.Timers.Sample().AExpiry;

        Check(aAfter == aBefore,
            "a TBCR write changes Timer B only — Timer A's deadline is untouched",
            $"A aexp {Deadline(aBefore)} → {Deadline(aAfter)} after TBCR=07 (both oracles start only Timer B)");

        // (d) changing only Timer D's field in TCDCR (low nibble) leaves Timer C running.
        var crossD = new Bench();
        crossD.Write(1 * Step, Mfp.Ierb, 0x10);      // source 4 enabled: D holds a date
        crossD.Write(1 * Step, Mfp.Tcdr, 200);
        crossD.Write(2 * Step, Mfp.Tcdcr, 0x60);     // C ÷100, D stopped
        crossD.Write(4 * Step, Mfp.Tcdcr, 0x61);     // D ÷4 starts; C's field is still 6
        crossD.RunTo((2 * Step) + AnswerSlack);
        long cdBefore = crossD.Timers.Sample().CExpiry;
        crossD.RunTo((4 * Step) + AnswerSlack);
        long cdAfter = crossD.Timers.Sample().CExpiry;

        Check(cdAfter == cdBefore,
            "changing only TCDCR's low nibble (Timer D) leaves Timer C's deadline untouched",
            $"C cexp {Deadline(cdBefore)} → {Deadline(cdAfter)} after TCDCR 60→61 (Hatari and Steem compare the two fields separately)");

        long dArmRem = 0;
        long dArmPeriod = Ticks(256 * 4, ref dArmRem);
        long dExpiry = crossD.Timers.Sample().DExpiry;
        Check(dExpiry > 4 * Step && dExpiry <= (4 * Step) + AnswerSlack + dArmPeriod,
            "starting Timer D in TCDCR's low nibble arms its own deadline",
            $"D dexp {Deadline(dExpiry)} after TCDCR 60→61 — expected one whole 256-count ÷4 period ({dArmPeriod} ticks) from the write");
        Console.WriteLine();
    }

    // ---- 3. the live counter read -----------------------------------------------------------

    static void TheLiveCounter()
    {
        Console.WriteLine("the live counter — a timer data read answers the down-counter at the DS edge");

        // Timer C: data 200 at ÷100 is 20 000 MFP clocks = 260 417 ticks. At half the period the
        // counter has about 100 counts left; at three quarters about 50.
        var benchC = new Bench();
        long start = 2 * Step;
        long period = 200 * 100 * 625 / 48L;
        benchC.Write(1 * Step, Mfp.Tcdr, 200);
        benchC.Write(start, Mfp.Tcdcr, 0x60);
        int half = benchC.Read(start + period / 2, Mfp.Tcdr);
        int threeQuarter = benchC.Read(start + (period * 3 / 4), Mfp.Tcdr);
        benchC.RunTo(start + period);
        int expectedHalf = CeilCounts(period / 2, 100);
        int expectedThree = CeilCounts(period / 4, 100);

        Check(Near(benchC.Answer(half), expectedHalf, 4),
            "TCDR read at half a period answers the remaining count (~100), not the reload value 200",
            $"TCDR answered {benchC.Answer(half):x2} at half of 20 000 MFP clocks — expected {expectedHalf} (${expectedHalf:x2}) ±4 " +
            "(datasheet §6.2.1: the main counter's value captured at DS; Hatari/Steem compute the remaining time)");
        Check(Near(benchC.Answer(threeQuarter), expectedThree, 4),
            "TCDR read at three quarters answers ~50, so the counter follows time",
            $"TCDR answered {benchC.Answer(threeQuarter):x2} at three quarters — expected {expectedThree} (${expectedThree:x2}) ±4 " +
            $"(a constant reload value would answer C8 at both reads)");

        // Timers A and B in delay mode: the same live-read law.
        CheckTimerLive("A", bench => bench.Write(1 * Step, Mfp.Tadr, 200),
            (bench, at) => bench.Read(at, Mfp.Tadr), bench => bench.Write(2 * Step, Mfp.Tacr, 0x06));
        CheckTimerLive("B", bench => bench.Write(1 * Step, Mfp.Tbdr, 200),
            (bench, at) => bench.Read(at, Mfp.Tbdr), bench => bench.Write(2 * Step, Mfp.Tbcr, 0x06));

        // Timer D: the same live-read law now that the USART is no longer a reason to keep it static.
        CheckTimerLive("D", bench => bench.Write(1 * Step, Mfp.Tddr, 200),
            (bench, at) => bench.Read(at, Mfp.Tddr), bench => bench.Write(2 * Step, Mfp.Tcdcr, 0x06));
    }

    // Helper that keeps the four timers' live-read rows identical in shape.
    static void CheckTimerLive(
        string name,
        Action<Bench> writeData,
        Func<Bench, long, int> stageRead,
        Action<Bench> writeControl)
    {
        var bench = new Bench();
        long start = 2 * Step;
        long period = 200 * 100 * 625 / 48L;
        writeData(bench);
        writeControl(bench);
        int handle = stageRead(bench, start + period / 2);
        bench.RunTo(start + period);

        int expected = CeilCounts(period / 2, 100);
        string detail = $"T{name}DR answered {bench.Answer(handle):x2} at half a 20 000-clock period — expected {expected} (${expected:x2}) ±4 " +
                        "(both oracles compute remaining time; a constant reload value would answer C8)";
        Check(Near(bench.Answer(handle), expected, 4),
            $"T{name}DR read answers the live down-counter, not the reload value", detail);
        Console.WriteLine();
    }

    static int CeilCounts(long ticks, int divider)
    {
        double clocks = ticks * 2_457_600.0 / 32_000_000.0;
        return Math.Max(1, (int)Math.Ceiling(clocks / divider));
    }

    static bool Near(int value, int expected, int tolerance) => Math.Abs(value - expected) <= tolerance;

    // ---- 4. stopping and restarting ---------------------------------------------------------

    static void TheStopAndRestart()
    {
        Console.WriteLine("stopping and restarting — the main counter is kept across a stop");

        var bench = new Bench();
        long start = 1 * Step;
        long control = 2 * Step;
        long period = 200 * 100 * 625 / 48L;
        long stopAt = control + period / 2;
        bench.Write(start, Mfp.Tcdr, 200);
        bench.Write(control, Mfp.Tcdcr, 0x60);
        // stopAt is computed from the control write's own step; the write lands a few ticks later.
        bench.Write(stopAt, Mfp.Tcdcr, 0x00);
        int captured = bench.Read(stopAt + 2_000, Mfp.Tcdr);
        long restartAt = stopAt + 4_000;
        bench.Write(restartAt, Mfp.Tcdcr, 0x60);
        bench.RunTo(stopAt + 2_000 + AnswerSlack);
        int capturedValue = bench.Answer(captured);

        int expected = CeilCounts(period / 2, 100);
        Check(Near(capturedValue, expected, 4),
            "stopping Timer C preserves its main counter — the read after the stop answers ~100, not 200",
            $"TCDR answered {capturedValue:x2} after stop at half a 200-count period — expected {expected} (${expected:x2}) ±4 " +
            "(datasheet §6.2.2: stopped contents are not affected; both oracles capture the counter on the stop)");

        bench.RunTo(restartAt + AnswerSlack);
        long expiry = bench.Timers.Sample().CExpiry;
        long fromRestart = expiry - restartAt;
        long fullPeriod = 200 * 100 * 625 / 48L;
        Check(fromRestart > 90_000 && fromRestart < 180_000,
            "restarting without rewriting TCDR continues from the remaining count (~100), not a fresh 200",
            $"expiry is {Deadline(expiry)}, {fromRestart} ticks after the restart — expected ~{period / 2} ticks; " +
            $"a fresh 200-count period would be ~{fullPeriod} ticks (both oracles continue from the preserved counter)");

        // Timer D's twin: the stop preserves the main counter, the restart continues from it.
        var benchD = new Bench();
        benchD.Write(1 * Step, Mfp.Ierb, 0x10);      // source 4 enabled: the restarted expiry is a date
        benchD.Write(start, Mfp.Tddr, 200);
        benchD.Write(control, Mfp.Tcdcr, 0x06);      // D ÷100
        benchD.Write(stopAt, Mfp.Tcdcr, 0x00);
        int dCaptured = benchD.Read(stopAt + 2_000, Mfp.Tddr);
        benchD.Write(restartAt, Mfp.Tcdcr, 0x06);
        benchD.RunTo(stopAt + 2_000 + AnswerSlack);
        int dCapturedValue = benchD.Answer(dCaptured);
        Check(Near(dCapturedValue, expected, 4),
            "stopping Timer D preserves its main counter — the read after the stop answers ~100, not 200",
            $"TDDR answered {dCapturedValue:x2} after stop at half a 200-count period — expected {expected} (${expected:x2}) ±4 " +
            "(datasheet §6.2.2: stopped contents are not affected; both oracles capture the counter on the stop)");

        benchD.RunTo(restartAt + AnswerSlack);
        long dExpiry = benchD.Timers.Sample().DExpiry;
        long dFromRestart = dExpiry - restartAt;
        Check(dFromRestart > 90_000 && dFromRestart < 180_000,
            "restarting Timer D without rewriting TDDR continues from the remaining count (~100), not a fresh 200",
            $"expiry is {Deadline(dExpiry)}, {dFromRestart} ticks after the restart — expected ~{period / 2} ticks; " +
            $"a fresh 200-count period would be ~{fullPeriod} ticks");
        Console.WriteLine();
    }

    // ---- 5. data writes: armed while running, immediate while stopped -----------------------

    static void TheArmedDataWrite()
    {
        Console.WriteLine("data writes — armed until the roll-over while running, immediate while stopped");

        // Timer A: a mid-period data write leaves the current expiry and sets the next period.
        var bench = new Bench();
        long start = 2 * Step;
        bench.Write(1 * Step, Mfp.Tadr, 200);
        bench.Write(start, Mfp.Tacr, 0x06);
        bench.Write(start + 10_000, Mfp.Tadr, 50);
        bench.RunTo(start + AnswerSlack);
        long first = bench.Timers.Sample().AExpiry;
        bench.RunTo(start + 10_000 + AnswerSlack);
        long afterWrite = bench.Timers.Sample().AExpiry;
        bench.RunTo(first);
        long remainder = 0;
        _ = Ticks(200 * 100, ref remainder);
        long nextPeriod = Ticks(50 * 100, ref remainder);
        long second = bench.Timers.Sample().AExpiry;

        Check(afterWrite == first && second == first + nextPeriod,
            "Timer A's mid-period TADR write is armed, not applied — the running expiry stands and the next period uses 50",
            $"aexp {Deadline(first)} → {Deadline(afterWrite)} after the write; after roll-over {Deadline(second)} " +
            $"= {Deadline(first + nextPeriod)} (50 × 100 clocks)");

        var benchB = new Bench();
        benchB.Write(1 * Step, Mfp.Tbdr, 200);
        benchB.Write(start, Mfp.Tbcr, 0x06);
        benchB.Write(start + 10_000, Mfp.Tbdr, 50);
        benchB.RunTo(start + AnswerSlack);
        long bFirst = benchB.Timers.Sample().BExpiry;
        benchB.RunTo(start + 10_000 + AnswerSlack);
        long bAfter = benchB.Timers.Sample().BExpiry;
        benchB.RunTo(bFirst);
        long bRem = 0;
        _ = Ticks(200 * 100, ref bRem);
        long bNext = Ticks(50 * 100, ref bRem);
        Check(bAfter == bFirst && benchB.Timers.Sample().BExpiry == bFirst + bNext,
            "Timer B's mid-period TBDR write is armed the same way",
            $"bexp {Deadline(bFirst)} → {Deadline(bAfter)} after the write; next {Deadline(benchB.Timers.Sample().BExpiry)} " +
            $"wanted {Deadline(bFirst + bNext)}");

        var benchD = new Bench();
        benchD.Write(1 * Step, Mfp.Ierb, 0x10);      // source 4 enabled: the expiry is a date
        benchD.Write(1 * Step, Mfp.Tddr, 200);
        benchD.Write(start, Mfp.Tcdcr, 0x06);       // D ÷100
        benchD.Write(start + 10_000, Mfp.Tddr, 50);
        benchD.RunTo(start + AnswerSlack);
        long dFirst = benchD.Timers.Sample().DExpiry;
        benchD.RunTo(start + 10_000 + AnswerSlack);
        long dAfter = benchD.Timers.Sample().DExpiry;
        benchD.RunTo(dFirst);
        long dRem = 0;
        _ = Ticks(200 * 100, ref dRem);
        long dNext = Ticks(50 * 100, ref dRem);
        Check(dAfter == dFirst && benchD.Timers.Sample().DExpiry == dFirst + dNext,
            "Timer D's mid-period TDDR write is armed the same way",
            $"dexp {Deadline(dFirst)} → {Deadline(dAfter)} after the write; next {Deadline(benchD.Timers.Sample().DExpiry)} " +
            $"wanted {Deadline(dFirst + dNext)}");

        // Stopped: each data write loads the counter and reads back at once.
        var stopped = new Bench();
        stopped.Write(1 * Step, Mfp.Tadr, 0x11);
        stopped.Write(2 * Step, Mfp.Tbdr, 0x22);
        stopped.Write(3 * Step, Mfp.Tcdr, 0x33);
        stopped.Write(4 * Step, Mfp.Tddr, 0x44);
        int ha = stopped.Read(5 * Step, Mfp.Tadr);
        int hb = stopped.Read(6 * Step, Mfp.Tbdr);
        int hc = stopped.Read(7 * Step, Mfp.Tcdr);
        int hd = stopped.Read(8 * Step, Mfp.Tddr);
        stopped.RunTo((8 * Step) + AnswerSlack);

        string got = $"{stopped.Answer(ha):x2} {stopped.Answer(hb):x2} {stopped.Answer(hc):x2} {stopped.Answer(hd):x2}";
        Check(stopped.Answer(ha) == 0x11 && stopped.Answer(hb) == 0x22
              && stopped.Answer(hc) == 0x33 && stopped.Answer(hd) == 0x44,
            "with the timer stopped, a data write loads the counter and reads back at once (all four)",
            $"TADR/TBDR/TCDR/TDDR read {got}, wanted 11 22 33 44 (datasheet §6.2.1; both oracles load when stopped)");
        Console.WriteLine();
    }

    // ---- 6. modes and expiries --------------------------------------------------------------

    static void TheTimerModes()
    {
        Console.WriteLine("modes and expiries — pulse-width controls, Timer D, and the pending bits");

        // Pulse-width control 9 (1001): both oracles fold it into delay mode ÷4. The model's bit-3
        // test reads it as event count instead, so it never expires on its own clock.
        var benchA = new Bench();
        benchA.Write(1 * Step, Mfp.Iera, 0x20);       // enable source 13 so a timeout sets pending
        benchA.Write(2 * Step, Mfp.Tadr, 4);
        benchA.Write(3 * Step, Mfp.Tacr, 0x09);       // pulse width ÷4 -> oracles: delay ÷4
        benchA.RunTo(3 * Step + 2_000);
        Check(benchA.Timers.TimerAExpiries >= 1,
            "TACR=09 is the pulse-width control — both oracles run it as delay ÷4 and it expires",
            $"{benchA.Timers.TimerAExpiries} Timer A expiry(ies) in 2 000 ticks for data 4 at ÷4 " +
            "(Hatari clears bit3 in MFP_StartTimer_AB; Steem masks the field with 7; the model reads 0x09 as event count)");

        var benchB = new Bench();
        benchB.Write(1 * Step, Mfp.Iera, 0x01);       // source 8 = Timer B, IPRA bit0
        benchB.Write(2 * Step, Mfp.Tbdr, 4);
        benchB.Write(3 * Step, Mfp.Tbcr, 0x09);
        benchB.RunTo(3 * Step + 2_000);
        Check(benchB.Timers.TimerBExpiries >= 1,
            "TBCR=09 is the pulse-width control — both oracles run it as delay ÷4 and it expires",
            $"{benchB.Timers.TimerBExpiries} Timer B expiry(ies) in 2 000 ticks for data 4 at ÷4");

        // Timer D runs, expires and sets source 4 (IPRB bit 4), through the same interval row as A/B/C.
        CheckIntervalExpiry("D", Mfp.Ierb, 0x10, Mfp.Tddr, Mfp.Tcdcr, 0x01, 0x0010, 0x10);

        // Timer A/B/C interval expiry pending bits, with IER set (the enabled-channel gate).
        CheckIntervalExpiry("A", Mfp.Iera, 0x20, Mfp.Tadr, Mfp.Tacr, 0x01, 0x2000, 0x20);
        CheckIntervalExpiry("B", Mfp.Iera, 0x01, Mfp.Tbdr, Mfp.Tbcr, 0x01, 0x0100, 0x01);
        CheckIntervalExpiry("C", Mfp.Ierb, 0x20, Mfp.Tcdr, Mfp.Tcdcr, 0x10, 0x0020, 0x20);
    }

    // ---- 6b. a disabled Timer D is arithmetic -------------------------------------------------

    static void TheDisabledTimerD()
    {
        Console.WriteLine("a disabled Timer D — arithmetic: no date, no anchor, no pending; the counter stays live");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Tddr, 4);
        bench.Write(2 * Step, Mfp.Tcdcr, 0x01);       // D ÷4, 4 counts = 16 MFP clocks = 208.33 ticks
        long at = (2 * Step) + 2_000;                 // ~9.6 periods later, source 4 still disabled
        bench.RunTo(at);
        TimersAndEvents.TraceSample off = bench.Timers.Sample();
        var dlog = new Channel(ChannelKind.Internal,
            (ushort)((bench.Machine.Timers.Id << 8) | (Channels.TimerD.Id & 0xFF)), Channels.TimerD.Name);
        long anchors = bench.Machine.Engine.Log(dlog).Count;

        Check(bench.Timers.TimerDExpiries == 0 && (off.Pending & 0x0010) == 0 && off.DExpiry == long.MaxValue && anchors == 0,
            "with source 4 disabled Timer D wakes nothing: no expiry, no pending bit, no date and no anchor",
            $"after ~9 periods: expiries {bench.Timers.TimerDExpiries}, pending {off.Pending:x4}, dexp {Deadline(off.DExpiry)}, timerD anchors {anchors}");

        // The counter still rolls over, arithmetically: a stop captures the live remainder (~1–3), not the reload 4.
        var stopped = new Bench();
        stopped.Write(1 * Step, Mfp.Tddr, 4);
        stopped.Write(2 * Step, Mfp.Tcdcr, 0x01);
        stopped.Write(at, Mfp.Tcdcr, 0x00);
        int captured = stopped.Read(at + 1_000, Mfp.Tddr);
        stopped.RunTo(at + 1_000 + AnswerSlack);
        int value = stopped.Answer(captured);
        Check(value >= 1 && value <= 3,
            "its rollovers are arithmetic: the preserved count after ~9 silent periods is the live remainder, not the reload 4",
            $"TDDR answered {value} after stop at ~9.6 periods — expected 1..3 (reload would be 4; period = 208.33 ticks)");

        // Enabling source 4 arms the next expiry from the current phase, and that expiry sets pending source 4.
        var enabled = new Bench();
        enabled.Write(1 * Step, Mfp.Tddr, 4);
        enabled.Write(2 * Step, Mfp.Tcdcr, 0x01);
        enabled.Write(at, Mfp.Ierb, 0x10);
        enabled.RunTo(at + 1_000);
        TimersAndEvents.TraceSample on = enabled.Timers.Sample();
        Check(enabled.Timers.TimerDExpiries >= 1 && (on.Pending & 0x0010) != 0 && on.DExpiry > at + 1_000,
            "enabling source 4 arms Timer D from the current phase and the next expiry sets pending bit 4",
            $"{enabled.Timers.TimerDExpiries} expiry(ies), pending {on.Pending:x4}, dexp {Deadline(on.DExpiry)}");
        Console.WriteLine();
    }

    static void CheckIntervalExpiry(string name, uint ier, int ierValue, uint tdr, uint tcr, int tcrValue,
        int expectedPendingBit, int expectedReadBit)
    {
        // Data 4, ÷4 = 16 MFP clocks = 209 ticks; run 800 ticks and read the pending register.
        var bench = new Bench();
        bench.Write(1 * Step, ier, ierValue);
        bench.Write(2 * Step, tdr, 4);
        bench.Write(3 * Step, tcr, tcrValue);
        uint ipr = name == "C" || name == "D" ? Mfp.Iprb : Mfp.Ipra;
        int handle = bench.Read(3 * Step + 800, ipr);
        bench.RunTo(3 * Step + 800 + AnswerSlack);
        int pending = bench.Timers.Sample().Pending;
        Check((pending & expectedPendingBit) != 0 && (bench.Answer(handle) & expectedReadBit) != 0,
            $"Timer {name} interval expires and sets its pending bit",
            $"pending {pending:x4}, {ipr:x8} answered {bench.Answer(handle):x2} — wanted pending {expectedPendingBit:x4}, " +
            $"read bit {expectedReadBit:x2}");
    }

    // ---- 7. the event-count edges -----------------------------------------------------------

    static void TheEventEdges()
    {
        Console.WriteLine("event-count edges — Timer B's active edge is AER bit 3");

        // Timer B counts DE's start-of-line edge when AER bit3=1, its end-of-line edge when AER bit3=0
        // (datasheet §6.1.3: TBI's active edge is GPIP3/AER bit3). #408 re-base: the field after
        // /RESET is the 60 Hz one (design §4.4) — 263 lines of 2 032 ticks, the window on lines
        // 34…233 — so the first active line (34) opens DE at 34 × 2 032 + 224 = 69 312 and H falls
        // at cycle 372: the release is 1 264 ticks later, at 70 576.
        const long SixtyLine = 2_032;
        const long WindowTicks = 1_264;      // 224 … 1 488 (cycles 56 … 372)
        long deOpen = (34 * SixtyLine) + SystemControlUnit.DeAssertOffset;
        long at = deOpen + 600;              // after the opening edge, before the release

        foreach (int aerBit3 in new[] { 0, 1 })
        {
            var bench = new Bench();
            bench.Write(1 * Step, Mfp.Ddr, 0x00);
            bench.Write(2 * Step, Mfp.Aer, (int)(aerBit3 == 1 ? 0x08 : 0x00));
            bench.Write(3 * Step, Mfp.Iprb, 0x00);
            bench.Write(4 * Step, Mfp.Ipra, 0x00);
            bench.Write(5 * Step, Mfp.Iera, 0x01);    // enable source 8
            bench.Write(6 * Step, Mfp.Tbdr, 1);       // one count expires
            bench.Write(7 * Step, Mfp.Tbcr, 0x08);    // event count
            bench.Write(8 * Step, Mfp.Ipra, 0x00);    // clear any setup edge
            int pending = bench.Read(at, Mfp.Ipra);
            bench.RunTo(at + AnswerSlack);

            bool shouldCount = aerBit3 == 1;
            bool counted = (bench.Answer(pending) & 0x01) != 0;
            Check(counted == shouldCount,
                $"Timer B event count with AER bit3={aerBit3} — {(shouldCount ? "counts the DE start-of-line edge" : "ignores the DE start-of-line edge (counts the release)")}",
                $"IPRA answered {bench.Answer(pending):x2} at {at} (DE opened at {deOpen}; the release is at {deOpen + WindowTicks}) — " +
                $"{(shouldCount ? "expected bit 0 set" : "expected no pending bit")} " +
                "(AER bit 3 picks the asserting or the releasing DE edge; datasheet §6.1.3)");
        }

        // With AER bit3=0 the count belongs to DE's release edge: clear the pending bit between
        // the opening and the release, then read after the release. Both oracles count it, and so
        // does the model — ApplyInputs picks the record by AER bit 3 (datasheet §6.1.3).
        {
            var bench = new Bench();
            long afterRelease = deOpen + WindowTicks + 200;
            bench.Write(1 * Step, Mfp.Ddr, 0x00);
            bench.Write(2 * Step, Mfp.Aer, 0x00);
            bench.Write(3 * Step, Mfp.Iprb, 0x00);
            bench.Write(4 * Step, Mfp.Ipra, 0x00);
            bench.Write(5 * Step, Mfp.Iera, 0x01);
            bench.Write(6 * Step, Mfp.Tbdr, 1);
            bench.Write(7 * Step, Mfp.Tbcr, 0x08);
            bench.Write(deOpen + 400, Mfp.Ipra, 0x00);   // clear after the opening edge
            int pending = bench.Read(afterRelease, Mfp.Ipra);
            bench.RunTo(afterRelease + AnswerSlack);

            Check((bench.Answer(pending) & 0x01) != 0,
                "with AER bit3=0 Timer B counts the DE release edge (end of line)",
                $"IPRA answered {bench.Answer(pending):x2} at {afterRelease}, after the release at {deOpen + WindowTicks} — " +
                "expected source 8 pending (AER bit 3 = 0 counts the releasing DE edge, datasheet §6.1.3)");
        }
        Console.WriteLine();
    }

    // ---- 8. the pending/enable gate ---------------------------------------------------------

    static void TheInterruptGate()
    {
        Console.WriteLine("the pending/enable gate — a disabled channel is completely inactive");

        // Timer C expires with IERB bit5 clear: datasheet §4.3.1 says the channel is completely
        // inactive and the interrupt is ignored, so IPRB must stay 0. Enabling afterwards must not
        // resurrect the expired event (both oracles set pending only if the enable bit was set).
        var gated = new Bench();
        gated.Write(1 * Step, Mfp.Tcdr, 4);
        gated.Write(2 * Step, Mfp.Tcdcr, 0x10);      // ÷4, 16 MFP clocks = 209 ticks
        int iprb = gated.Read(3 * Step + 800, Mfp.Iprb);
        gated.Write(4 * Step, Mfp.Tcdcr, 0x00);      // stop before re-enabling
        gated.Write(4 * Step + 1_000, Mfp.Ierb, 0x20);   // enable *after* the expiry
        int afterEnable = gated.Read(5 * Step + 1_000, Mfp.Iprb);
        gated.RunTo(5 * Step + 1_000 + AnswerSlack);

        Check(gated.Answer(iprb) == 0,
            "a timer expiry with IERB clear sets no pending bit — the disabled channel ignores it",
            $"IPRB answered {gated.Answer(iprb):x2} after Timer C expired with IERB=00 (datasheet §4.3.1; " +
            "Hatari MFP_InputOnChannel and Steem GetInterrupt both gate the pending latch on the enable bit)");
        Check(gated.Answer(afterEnable) == 0,
            "enabling a channel afterwards does not resurrect an event that arrived while it was disabled",
            $"IPRB answered {gated.Answer(afterEnable):x2} after IERB=20 (no new expiry happened)");

        // Same gate for a GPIP pin edge: with IERB bit6 clear the falling edge is ignored.
        var gpip = new Bench();
        gpip.Write(1 * Step, Mfp.Ddr, 0x00);
        gpip.Write(2 * Step, Mfp.Aer, 0x00);
        gpip.Pin(3 * Step, 4, true);
        gpip.Pin(4 * Step, 4, false);                // active falling edge on GPIP4 (source 6)
        int noEnable = gpip.Read(5 * Step, Mfp.Iprb);
        gpip.Write(6 * Step, Mfp.Ierb, 0x40);        // enable source 6
        gpip.Pin(7 * Step, 4, true);
        gpip.Pin(8 * Step, 4, false);                // a second falling edge, now enabled
        int enabled = gpip.Read(9 * Step, Mfp.Iprb);
        gpip.RunTo((9 * Step) + AnswerSlack);

        Check((gpip.Answer(noEnable) & 0x40) == 0,
            "a GPIP edge on a disabled channel sets no pending bit",
            $"IPRB answered {gpip.Answer(noEnable):x2} after GPIP4 fell with IERB=00 (wanted bit6 clear)");
        Check((gpip.Answer(enabled) & 0x40) != 0,
            "and the same edge after IERB bit6 is set does set it — the gate is the enable bit",
            $"IPRB answered {gpip.Answer(enabled):x2} after the second falling edge with IERB=40 (wanted bit6 set)");

        // IER disable clears pending (all three models agree). Stop Timer C first so it cannot
        // re-expire between the disable and the read.
        var clear = new Bench();
        clear.Write(1 * Step, Mfp.Ierb, 0x20);
        clear.Write(2 * Step, Mfp.Tcdr, 4);
        clear.Write(3 * Step, Mfp.Tcdcr, 0x10);
        int pending = clear.Read(4 * Step + 800, Mfp.Iprb);
        clear.Write(5 * Step + 500, Mfp.Tcdcr, 0x00);  // stop Timer C
        clear.Write(5 * Step + 1_000, Mfp.Ierb, 0x00);
        int cleared = clear.Read(6 * Step + 1_000, Mfp.Iprb);
        clear.RunTo(6 * Step + 1_000 + AnswerSlack);

        Check((clear.Answer(pending) & 0x20) != 0 && (clear.Answer(cleared) & 0x20) == 0
              && (clear.Timers.Sample().Pending & 0x0020) == 0,
            "writing IERB=00 clears the pending bit it disables — both the state and its readback",
            $"IPRB {clear.Answer(pending):x2} while enabled → {clear.Answer(cleared):x2} after IERB=00 " +
            $"(state pending {clear.Timers.Sample().Pending:x4})");

        // Symmetric: IERA disable clears Timer A's pending bit and its readback.
        var clearA = new Bench();
        clearA.Write(1 * Step, Mfp.Iera, 0x20);
        clearA.Write(2 * Step, Mfp.Tadr, 4);
        clearA.Write(3 * Step, Mfp.Tacr, 0x01);
        int pendingA = clearA.Read(4 * Step + 800, Mfp.Ipra);
        clearA.Write(5 * Step + 500, Mfp.Tacr, 0x00);
        clearA.Write(5 * Step + 1_000, Mfp.Iera, 0x00);
        int clearedA = clearA.Read(6 * Step + 1_000, Mfp.Ipra);
        clearA.RunTo(6 * Step + 1_000 + AnswerSlack);
        Check((clearA.Answer(pendingA) & 0x20) != 0 && (clearA.Answer(clearedA) & 0x20) == 0
              && (clearA.Timers.Sample().Pending & 0x2000) == 0,
            "writing IERA=00 clears Timer A's pending bit — both the state and its readback",
            $"IPRA {clearA.Answer(pendingA):x2} while enabled → {clearA.Answer(clearedA):x2} after IERA=00 " +
            $"(state pending {clearA.Timers.Sample().Pending:x4})");

        // A same-value IER write must leave an enabled channel's pending bit alone ("a-zero write
        // clears"). The model's IERB mask is inverted: it keeps the bits the new value disables.
        var sameIer = new Bench();
        sameIer.Write(1 * Step, Mfp.Ierb, 0x20);
        sameIer.Write(2 * Step, Mfp.Tcdr, 4);
        sameIer.Write(3 * Step, Mfp.Tcdcr, 0x10);
        sameIer.Write(4 * Step, Mfp.Tcdcr, 0x00);       // stop after the first expiry
        sameIer.Write(4 * Step + 500, Mfp.Ierb, 0x20);  // rewrite the same enable value
        int afterIerb = sameIer.Read(5 * Step + 500, Mfp.Iprb);
        var sameIera = new Bench();
        sameIera.Write(1 * Step, Mfp.Iera, 0x20);
        sameIera.Write(2 * Step, Mfp.Tadr, 4);
        sameIera.Write(3 * Step, Mfp.Tacr, 0x01);
        sameIera.Write(4 * Step, Mfp.Tacr, 0x00);
        sameIera.Write(4 * Step + 500, Mfp.Iera, 0x20);
        int afterIera = sameIera.Read(5 * Step + 500, Mfp.Ipra);
        sameIer.RunTo(5 * Step + 500 + AnswerSlack);
        sameIera.RunTo(5 * Step + 500 + AnswerSlack);

        Check((sameIer.Answer(afterIerb) & 0x20) != 0 && (sameIer.Timers.Sample().Pending & 0x0020) != 0,
            "rewriting IERB with the same enable value leaves Timer C's pending bit set",
            $"IPRB answered {sameIer.Answer(afterIerb):x2}, state pending {sameIer.Timers.Sample().Pending:x4} after IERB 20→20 " +
            "(wanted bit5 still set; the model's IERB mask `0xFF00 | (data ^ 0xFF)` keeps the *disabled* bits)");
        Check((sameIera.Answer(afterIera) & 0x20) != 0 && (sameIera.Timers.Sample().Pending & 0x2000) != 0,
            "rewriting IERA with the same enable value leaves Timer A's pending bit set",
            $"IPRA answered {sameIera.Answer(afterIera):x2}, state pending {sameIera.Timers.Sample().Pending:x4} after IERA 20→20 " +
            "(wanted bit5 still set)");

        // IMR masks service but not the pending latch; setting the mask later asserts IRQ.
        var mask = new Bench();
        mask.Write(1 * Step, Mfp.Ierb, 0x20);
        mask.Write(2 * Step, Mfp.Tcdr, 4);
        mask.Write(3 * Step, Mfp.Tcdcr, 0x10);
        long at = 3 * Step + 800;
        mask.Write(at, Mfp.ImskB, 0x20);            // unmask while pending
        mask.RunTo(at - 1);
        int levelBefore = mask.Machine.SystemControlUnit.ResolvedLevelAt(at - 1);
        int pendingBefore = mask.Timers.Sample().Pending;
        mask.RunTo(at + AnswerSlack);
        int levelAfter = mask.Machine.SystemControlUnit.ResolvedLevelAt(at + AnswerSlack);

        Check((pendingBefore & 0x0020) != 0 && levelBefore == 0 && levelAfter == 6,
            "IMR masks service, not the pending latch — unmasking a pending source asserts level 6",
            $"pending {pendingBefore:x4} with IMRB=0 and level {levelBefore}; after IMRB=20 level {levelAfter}");

        // IPR write is old & written: writing FF leaves pending, writing DF clears only Timer C.
        var ipr = new Bench();
        ipr.Write(1 * Step, Mfp.Ierb, 0x20);
        ipr.Write(2 * Step, Mfp.Tcdr, 4);
        ipr.Write(3 * Step, Mfp.Tcdcr, 0x10);
        ipr.Write(4 * Step, Mfp.Tcdcr, 0x00);          // stop after the first expiry
        ipr.Write(4 * Step + 800, Mfp.Iprb, 0xFF);
        int kept = ipr.Read(5 * Step + 800, Mfp.Iprb);
        ipr.Write(6 * Step + 800, Mfp.Iprb, 0xDF);
        int clearedIpr = ipr.Read(7 * Step + 800, Mfp.Iprb);
        ipr.RunTo(7 * Step + 800 + AnswerSlack);

        Check((ipr.Answer(kept) & 0x20) != 0 && (ipr.Answer(clearedIpr) & 0x20) == 0,
            "IPRB writes are old & written — FF leaves pending, DF clears Timer C's bit",
            $"IPRB {ipr.Answer(kept):x2} after FF → {ipr.Answer(clearedIpr):x2} after DF");
        Console.WriteLine();
    }

    // ---- 9. the encoder and the IRQ line ----------------------------------------------------

    static void TheEncoderAndIrq()
    {
        Console.WriteLine("the encoder — pending ∧ enable ∧ mask, in-service, vector and VR");

        // Pending ∧ IER ∧ IMR asserts IRQ; clearing pending releases it. Stop Timer C before
        // clearing so a second expiry cannot re-assert it.
        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ierb, 0x20);
        bench.Write(2 * Step, Mfp.Tcdr, 4);
        bench.Write(3 * Step, Mfp.Tcdcr, 0x10);
        bench.Write(4 * Step, Mfp.ImskB, 0x20);
        bench.Write(5 * Step, Mfp.Tcdcr, 0x00);        // stop
        bench.Write(5 * Step + 2_000, Mfp.Iprb, 0x00);
        bench.RunTo(4 * Step + AnswerSlack);
        bool asserted = bench.Timers.Sample().Irq;
        int level = bench.Machine.SystemControlUnit.ResolvedLevelAt(4 * Step + AnswerSlack);
        bench.RunTo(5 * Step + 2_000 + AnswerSlack);
        bool released = bench.Timers.Sample().Irq;
        int levelAfter = bench.Machine.SystemControlUnit.ResolvedLevelAt(5 * Step + 2_000 + AnswerSlack);

        Check(asserted && level == 6 && !released && levelAfter == 0,
            "pending + enabled + unmasked asserts IRQ -> level 6; clearing the pending bit releases it",
            $"Irq={asserted} level={level} → Irq={released} level={levelAfter}");

        // In-service blocks lower priorities and the same source. Exercise it through the CPU in
        // TheCpuPrograms; here assert the vector arithmetic and VR S-bit clearing at the chip seam.
        Check(bench.Timers.TryVector(4 * Step + AnswerSlack, out byte vector) == false
              && bench.Timers.StaleAcknowledges == 1,
            "an acknowledge with nothing selected is stale — the SCU turns it into BERR/spurious vector 24",
            $"TryVector answered false, StaleAcknowledges {bench.Timers.StaleAcknowledges}");

        // Software EOI: pending clears and ISR sets at the acknowledge, vector = (VR & F0) + source.
        // Stop the timer after the first expiry, stage the VR flip, then acknowledge directly.
        var eoi = new Bench();
        eoi.Write(1 * Step, Mfp.Vr, 0x48);           // base 4, software EOI
        eoi.Write(2 * Step, Mfp.Ierb, 0x20);
        eoi.Write(3 * Step, Mfp.Tcdr, 4);
        eoi.Write(4 * Step, Mfp.Tcdcr, 0x10);
        eoi.Write(5 * Step, Mfp.ImskB, 0x20);
        eoi.Write(5 * Step + 800, Mfp.Tcdcr, 0x00);  // stop Timer C after its first expiry
        eoi.Write(7 * Step + 1_000, Mfp.Vr, 0x40);   // clear S bit -> datasheet §4.3.4 clears ISR
        eoi.RunTo(6 * Step + AnswerSlack);
        bool taken = eoi.Timers.TryVector(6 * Step + AnswerSlack, out byte vec);
        int pendingAfter = eoi.Timers.Sample().Pending;
        int isrAfter = eoi.Timers.Sample().InService;
        Check(taken && vec == 0x45 && (pendingAfter & 0x0020) == 0 && (isrAfter & 0x0020) != 0,
            "acknowledge in software-EOI mode returns (VR & F0)+5, clears pending, sets ISR bit 5",
            $"taken={taken}, vec {vec:x2}, pending {pendingAfter:x4}, ISR {isrAfter:x4} " +
            "(wanted 45, pending bit5 clear, ISR bit5 set)");

        eoi.RunTo(8 * Step + 1_000);
        int isrAfterVr = eoi.Timers.Sample().InService;
        Check((isrAfterVr & 0x0020) == 0,
            "writing VR with S=0 clears the in-service bits — datasheet §4.3.4 and both oracles",
            $"ISR {isrAfterVr:x4} after VR 48→40 (the model's ADR 0013 says this flip is modelled-not)");
        Console.WriteLine();
    }

    // ---- 10. CPU programs: the level-6 exception, the handler, EOI and priority --------------

    static void TheCpuPrograms()
    {
        Console.WriteLine("the CPU programs — a real 68000 takes the level-6 interrupt, runs the vector, returns");

        // (a) Timer C interrupt in automatic EOI mode, base 0x50: the vector is 0x55, the handler
        // reads IPRB=0 (cleared at IACK), ISRB=0 (auto), and the SR mask it was entered with.
        {
            const uint Handler = 0x2000;
            const uint MarkerRun = 0x3000, MarkerPending = 0x3002, MarkerIsr = 0x3003, MarkerSr = 0x3004;
            var g = new Guest();
            g.Main(
                H.MoveBImmAbs(50, Mfp.Tcdr),
                H.MoveBImmAbs(0x10, Mfp.Tcdcr),     // C ÷4, 50 counts = 2 604 ticks
                H.MoveBImmAbs(0xFF, Mfp.Iprb),      // clear pending
                H.MoveBImmAbs(0x20, Mfp.Ierb),
                H.MoveBImmAbs(0x20, Mfp.ImskB),
                H.MoveBImmAbs(0x53, Mfp.Vr),        // base 0x50, S=0 (auto), low bits 3
                H.MoveImmToSr(0x2000),
                H.BraSelf);
            g.Handler(Handler,
                H.MoveSrToD0(), H.StoreWordD0Abs(MarkerSr),
                H.MoveBAbsToD0(Mfp.Iprb), H.StoreByteD0Abs(MarkerPending),
                H.MoveBAbsToD0(IsrB), H.StoreByteD0Abs(MarkerIsr),
                H.MoveBImmAbs(0x00, Mfp.Ierb),      // disable, stop repeats
                H.MoveBImmAbs(0xA1, MarkerRun),
                H.Rte);
            g.SetVector(0x55, Handler);
            g.Run(80_000);

            Check(g.Byte(MarkerRun) == 0xA1,
                "the CPU takes the MFP interrupt through vector 0x55 = (VR=0x53 & F0)+5 and runs its handler",
                $"marker {g.Byte(MarkerRun):x2}, vector table 0x55*4 → ${g.Word((uint)(0x55 * 4) + 2):x4}");
            Check(g.Byte(MarkerPending) == 0x00,
                "the handler reads IPRB=00 — the pending bit cleared at the IACK, not at RTE",
                $"IPRB read in the handler answered {g.Byte(MarkerPending):x2}");
            Check(g.Byte(MarkerIsr) == 0x00,
                "automatic EOI (VR bit3=0) leaves ISRB clear at the acknowledge",
                $"ISRB read in the handler answered {g.Byte(MarkerIsr):x2}");
            Check((g.Word(MarkerSr) & 0x2700) == 0x2600,
                "the exception entered with S=1 and interrupt mask 6",
                $"SR in the handler {g.Word(MarkerSr):x4} (mask bits {g.Word(MarkerSr) & 0x0700:x4}, wanted 0600)");
        }
        Console.WriteLine();

        // (b) Software EOI: ISRB bit5 is set at the acknowledge; writing 0 to ISRB clears it and
        // the handler's read of the in-service register sees 0x20.
        {
            const uint Handler = 0x2000;
            const uint MarkerRun = 0x3000, MarkerPending = 0x3002, MarkerIsr = 0x3003;
            var g = new Guest();
            g.Main(
                H.MoveBImmAbs(50, Mfp.Tcdr),
                H.MoveBImmAbs(0x10, Mfp.Tcdcr),
                H.MoveBImmAbs(0xFF, Mfp.Iprb),
                H.MoveBImmAbs(0x20, Mfp.Ierb),
                H.MoveBImmAbs(0x20, Mfp.ImskB),
                H.MoveBImmAbs(0x48, Mfp.Vr),        // base 0x40, S=1 (software EOI)
                H.MoveImmToSr(0x2000),
                H.BraSelf);
            g.Handler(Handler,
                H.MoveBAbsToD0(Mfp.Iprb), H.StoreByteD0Abs(MarkerPending),
                H.MoveBAbsToD0(IsrB), H.StoreByteD0Abs(MarkerIsr),
                H.MoveBImmAbs(0x00, IsrB),          // EOI: write zero to clear bit 5
                H.MoveBImmAbs(0x00, Mfp.Ierb),
                H.MoveBImmAbs(0xA1, MarkerRun),
                H.Rte);
            g.SetVector(0x45, Handler);
            g.Run(80_000);

            Check(g.Byte(MarkerRun) == 0xA1 && g.Byte(MarkerPending) == 0x00 && g.Byte(MarkerIsr) == 0x20,
                "software EOI sets ISRB bit5 at the acknowledge; the handler sees IPRB=00 and ISRB=20",
                $"ran {g.Byte(MarkerRun):x2}, IPRB {g.Byte(MarkerPending):x2}, ISRB {g.Byte(MarkerIsr):x2} " +
                "(wanted A1, 00, 20)");
        }
        Console.WriteLine();

        // (c) Priority: Timer C (source 5) expires first, Timer A (source 13) second, both while
        // the CPU mask is 7; clearing the mask must take source 13 first (datasheet §4.1.1 fixed
        // priority; Steem agrees; Hatari/NeoST's oldest-first would take 5 first).
        {
            const uint HandlerA = 0x2100, HandlerC = 0x2200;
            const uint MarkerRunA = 0x3000, MarkerRunC = 0x3001, Order = 0x3002;
            var g = new Guest();
            g.Main(
                // Timer C: data 4 at ÷4 = 16 MFP clocks (~209 ticks)
                H.MoveBImmAbs(40, Mfp.Tcdr),
                H.MoveBImmAbs(0x10, Mfp.Tcdcr),
                // Timer A: data 60 at ÷4 = 240 MFP clocks (~3 125 ticks), expires later
                H.MoveBImmAbs(60, Mfp.Tadr),
                H.MoveBImmAbs(0x01, Mfp.Tacr),
                H.MoveBImmAbs(0xFF, Mfp.Ipra), H.MoveBImmAbs(0xFF, Mfp.Iprb),
                H.MoveBImmAbs(0x20, Mfp.Iera), H.MoveBImmAbs(0x20, Mfp.ImskA),
                H.MoveBImmAbs(0x20, Mfp.Ierb), H.MoveBImmAbs(0x20, Mfp.ImskB),
                H.MoveBImmAbs(0x40, Mfp.Vr),        // base 0x40, automatic EOI
                H.Nops(2_000),                      // both expire while the mask is 7 (#408 re-base: 400 NOPs put the unmask
                                                    // within a few hundred ticks of Timer A's expiry — the beam raster's bus
                                                    // answer timing decides the race; 2 000 keeps it far past both expiries)
                H.MoveImmToSr(0x2000),              // unmask
                H.BraSelf);
            g.Handler(HandlerA,
                H.MoveBImmAbs(0x0D, MarkerRunA),
                H.MoveBImmAbs(0x0D, Order),
                H.MoveBImmAbs(0x00, Mfp.Iera),      // disable source 13
                H.Rte);
            g.Handler(HandlerC,
                H.MoveBImmAbs(0x05, MarkerRunC),
                H.MoveBImmAbs(0x05, Order),
                H.MoveBImmAbs(0x00, Mfp.Ierb),      // disable source 5
                H.Rte);
            g.SetVector(0x4D, HandlerA);
            g.SetVector(0x45, HandlerC);
            // #452: at mask 0 the SCU's level-2 HBL is takeable too (the desk's line clock), and this
            // guest has no vector 26 — on the four-clock bus the first HBL lands inside the 120 000-tick
            // window after the two MFP handlers and the CPU would jump through a null vector. A no-op
            // level-2 handler keeps the row about the MFP's own priority.
            g.Handler(0x2300, H.Rte);
            g.SetVector(26, 0x2300);
            g.Run(120_000);

            Check(g.Byte(MarkerRunA) == 0x0D && g.Byte(MarkerRunC) == 0x05 && g.Byte(Order) == 0x05,
                "with source 5 pending first and source 13 later, the CPU takes 13 first (fixed priority)",
                $"markers A {g.Byte(MarkerRunA):x2} C {g.Byte(MarkerRunC):x2}, last handler {g.Byte(Order):x2} — " +
                "wanted both and last=05 (13 first, then 5); Hatari/NeoST would serve the oldest (5) first");
        }
        Console.WriteLine();

        // (d) Software->automatic VR flip clears the in-service bit and releases a lower pending
        // source: handler A (13) runs in software EOI mode, writes VR=0x40 (S=0), returns; pending
        // Timer C must then be taken. Ours leaves ISR set and never takes C.
        {
            const uint HandlerA = 0x2100, HandlerC = 0x2200;
            const uint MarkerRunA = 0x3000, MarkerRunC = 0x3001, MarkerIsrA = 0x3002;
            var g = new Guest();
            g.Main(
                H.MoveBImmAbs(40, Mfp.Tcdr),
                H.MoveBImmAbs(0x10, Mfp.Tcdcr),
                H.MoveBImmAbs(60, Mfp.Tadr),
                H.MoveBImmAbs(0x01, Mfp.Tacr),
                H.MoveBImmAbs(0xFF, Mfp.Ipra), H.MoveBImmAbs(0xFF, Mfp.Iprb),
                H.MoveBImmAbs(0x20, Mfp.Iera), H.MoveBImmAbs(0x20, Mfp.ImskA),
                H.MoveBImmAbs(0x20, Mfp.Ierb), H.MoveBImmAbs(0x20, Mfp.ImskB),
                H.MoveBImmAbs(0x48, Mfp.Vr),        // base 0x40, software EOI
                H.Nops(400),
                H.MoveImmToSr(0x2000),
                H.BraSelf);
            g.Handler(HandlerA,
                H.MoveBAbsToD0(IsrA), H.StoreByteD0Abs(MarkerIsrA),
                H.MoveBImmAbs(0x0D, MarkerRunA),
                H.MoveBImmAbs(0x40, Mfp.Vr),        // S=0 -> datasheet §4.3.4 clears ISR
                H.MoveBImmAbs(0x00, Mfp.Iera),      // disable source 13
                H.Rte);
            g.Handler(HandlerC,
                H.MoveBImmAbs(0x05, MarkerRunC),
                H.MoveBImmAbs(0x00, Mfp.Ierb),
                H.Rte);
            g.SetVector(0x4D, HandlerA);
            g.SetVector(0x45, HandlerC);
            g.Run(120_000);

            Check(g.Byte(MarkerRunA) == 0x0D && g.Byte(MarkerIsrA) == 0x20 && g.Byte(MarkerRunC) == 0x05,
                "clearing VR's S bit clears ISRA and lets the pending Timer C interrupt run",
                $"A ran {g.Byte(MarkerRunA):x2}, ISRA in A {g.Byte(MarkerIsrA):x2}, C ran {g.Byte(MarkerRunC):x2} — " +
                "wanted A1, 20, C ran (the model never clears ISR on the flip and does not re-evaluate IRQ on VR writes)");
        }
        Console.WriteLine();

        // (e) Software EOI without clearing ISR blocks the lower source; ISR write clears it and
        // releases the pending lower source.
        {
            const uint HandlerA = 0x2100, HandlerC = 0x2200;
            const uint MarkerRunA = 0x3000, MarkerRunC = 0x3001;
            static Guest Build(bool clearIsr)
            {
                var g = new Guest();
                g.Main(
                    H.MoveBImmAbs(40, Mfp.Tcdr),
                    H.MoveBImmAbs(0x10, Mfp.Tcdcr),
                    H.MoveBImmAbs(60, Mfp.Tadr),
                    H.MoveBImmAbs(0x01, Mfp.Tacr),
                    H.MoveBImmAbs(0xFF, Mfp.Ipra), H.MoveBImmAbs(0xFF, Mfp.Iprb),
                    H.MoveBImmAbs(0x20, Mfp.Iera), H.MoveBImmAbs(0x20, Mfp.ImskA),
                    H.MoveBImmAbs(0x20, Mfp.Ierb), H.MoveBImmAbs(0x20, Mfp.ImskB),
                    H.MoveBImmAbs(0x48, Mfp.Vr),
                    H.Nops(400),
                    H.MoveImmToSr(0x2000),
                    H.BraSelf);
                var handler = new List<ushort>();
                handler.AddRange(H.MoveBImmAbs(0x0D, MarkerRunA));
                handler.AddRange(H.MoveBImmAbs(0x00, Mfp.Iera));
                if (clearIsr)
                {
                    handler.AddRange(H.MoveBImmAbs(0x00, IsrA));
                }
                handler.AddRange(H.Rte);
                g.Handler(HandlerA, [handler.ToArray()]);
                g.Handler(HandlerC,
                    H.MoveBImmAbs(0x05, MarkerRunC),
                    H.MoveBImmAbs(0x00, Mfp.Ierb),
                    H.Rte);
                g.SetVector(0x4D, HandlerA);
                g.SetVector(0x45, HandlerC);
                return g;
            }

            var blocked = Build(clearIsr: false);
            blocked.Run(120_000);
            var released = Build(clearIsr: true);
            released.Run(120_000);

            Check(blocked.Byte(MarkerRunA) == 0x0D && blocked.Byte(MarkerRunC) == 0x00,
                "software EOI without clearing ISRA blocks the lower pending source (source 5 does not run)",
                $"A ran {blocked.Byte(MarkerRunA):x2}, C ran {blocked.Byte(MarkerRunC):x2} — wanted A1, 00");
            Check(released.Byte(MarkerRunA) == 0x0D && released.Byte(MarkerRunC) == 0x05,
                "writing ISRA=00 clears the in-service bit and the pending lower source then runs",
                $"A ran {released.Byte(MarkerRunA):x2}, C ran {released.Byte(MarkerRunC):x2} — wanted A1, 05");
        }
        Console.WriteLine();

        // (f) CPU mask: mask 6 blocks level 6; raising to 0 lets the same pending timer interrupt run.
        {
            const uint Handler = 0x2000, MarkerRun = 0x3000;
            Guest Build(ushort sr)
            {
                var g = new Guest();
                g.Main(
                    H.MoveBImmAbs(4, Mfp.Tcdr),
                    H.MoveBImmAbs(0x10, Mfp.Tcdcr),
                    H.MoveBImmAbs(0xFF, Mfp.Iprb),
                    H.MoveBImmAbs(0x20, Mfp.Ierb),
                    H.MoveBImmAbs(0x20, Mfp.ImskB),
                    H.MoveBImmAbs(0x40, Mfp.Vr),
                    H.MoveImmToSr(sr),
                    H.Nops(300),
                    H.BraSelf);
                g.Handler(Handler,
                    H.MoveBImmAbs(0xA1, MarkerRun),
                    H.MoveBImmAbs(0x00, Mfp.Ierb),
                    H.Rte);
                g.SetVector(0x45, Handler);
                return g;
            }

            var masked = Build(0x2600);
            masked.Run(80_000);
            var unmasked = Build(0x2000);
            unmasked.Run(80_000);

            Check(masked.Byte(MarkerRun) == 0x00 && (masked.Machine.Timers.Sample().Pending & 0x0020) != 0,
                "SR mask 6 blocks the level-6 interrupt while the pending bit still sets",
                $"handler marker {masked.Byte(MarkerRun):x2}, pending {masked.Machine.Timers.Sample().Pending:x4}");
            Check(unmasked.Byte(MarkerRun) == 0xA1,
                "with mask 0 the same timer interrupt is taken",
                $"handler marker {unmasked.Byte(MarkerRun):x2}");
        }
        Console.WriteLine();

        // (g) Timer D interrupt through the CPU: source 4 through the encoder, vector 0x44.
        {
            const uint Handler = 0x2000, MarkerRun = 0x3000;
            var g = new Guest();
            g.Main(
                H.MoveBImmAbs(20, Mfp.Tddr),
                H.MoveBImmAbs(0x01, Mfp.Tcdcr),     // Timer D ÷4, 20 counts = 1 042 ticks
                H.MoveBImmAbs(0xFF, Mfp.Iprb),
                H.MoveBImmAbs(0x10, Mfp.Ierb),
                H.MoveBImmAbs(0x10, Mfp.ImskB),
                H.MoveBImmAbs(0x40, Mfp.Vr),
                H.MoveImmToSr(0x2000),
                H.BraSelf);
            g.Handler(Handler,
                H.MoveBImmAbs(0xA1, MarkerRun),
                H.MoveBImmAbs(0x00, Mfp.Ierb),
                H.Rte);
            g.SetVector(0x44, Handler);
            g.Run(80_000);

            Check(g.Byte(MarkerRun) == 0xA1,
                "Timer D interrupts the CPU through source 4 and vector 0x44",
                $"handler marker {g.Byte(MarkerRun):x2} after a programmed Timer D run");
        }
        Console.WriteLine();

        // (h) Timer B interval interrupt through the CPU (vector 0x48, source 8).
        {
            const uint Handler = 0x2000, MarkerRun = 0x3000;
            var g = new Guest();
            g.Main(
                H.MoveBImmAbs(20, Mfp.Tbdr),
                H.MoveBImmAbs(0x01, Mfp.Tbcr),
                H.MoveBImmAbs(0xFF, Mfp.Ipra),
                H.MoveBImmAbs(0x01, Mfp.Iera),
                H.MoveBImmAbs(0x01, Mfp.ImskA),
                H.MoveBImmAbs(0x40, Mfp.Vr),
                H.MoveImmToSr(0x2000),
                H.BraSelf);
            g.Handler(Handler,
                H.MoveBImmAbs(0xA1, MarkerRun),
                H.MoveBImmAbs(0x00, Mfp.Iera),
                H.Rte);
            g.SetVector(0x48, Handler);
            g.Run(80_000);

            Check(g.Byte(MarkerRun) == 0xA1,
                "Timer B interval expires and interrupts the CPU through vector 0x48 (source 8)",
                $"handler marker {g.Byte(MarkerRun):x2}");
        }
    }

    // ---- 11. `RESET` drops the MFP's level, and a stale acknowledge vectors through 24 ----------

    static void TheResetAndTheLevel()
    {
        Console.WriteLine("reset and the level — the MFP drops its IRQ at /RESET, so the SCU's level 6 does not outlive it");

        var bench = new Bench();
        bench.Write(1 * Step, Mfp.Ierb, 0x30);       // Timer C (source 5) and Timer D (source 4) enabled
        bench.Write(2 * Step, Mfp.Tcdr, 4);
        bench.Write(2 * Step, Mfp.Tddr, 4);
        bench.Write(3 * Step, Mfp.Tcdcr, 0x11);
        bench.Write(4 * Step, Mfp.ImskB, 0x20);
        long beforeReset = (4 * Step) + 2_000;
        bench.RunTo(beforeReset);
        bool asserted = bench.Timers.Sample().Irq;
        int levelBefore = bench.Machine.SystemControlUnit.ResolvedLevelAt(beforeReset);
        int pendingBefore = bench.Timers.Sample().Pending;
        long dExpiryBefore = bench.Timers.Sample().DExpiry;

        // Hatari's MFP_Reset clears IPRA/IPRB/ISRA/ISRB/IERA/IERB/IMRA/IMRB and sets IRQ=0/IRQ_CPU=0;
        // the System Control Unit's MFPINT level is a level driven by that line, so the reset has to
        // drop it or the CPU meets a level-6 acknowledge with nothing selected (#440).
        bench.Machine.Reset();
        long after = bench.Machine.Engine.MachineTime;
        bench.RunTo(after + (2 * Step));
        bool released = bench.Timers.Sample().Irq;
        int levelAfter = bench.Machine.SystemControlUnit.ResolvedLevelAt(after + (2 * Step));
        int pendingAfter = bench.Timers.Sample().Pending;
        long dExpiryAfter = bench.Timers.Sample().DExpiry;

        ValueLog ipl = bench.Machine.Engine.Log(Wires.Ipl);
        long seenAt = -1;
        long clearedAt = -1;
        for (int index = 0; index < ipl.Count; index++)
        {
            if ((ipl[index].Value & 0x7) == 6)
            {
                seenAt = ipl[index].Instant;
            }
        }

        for (int index = 0; index < ipl.Count; index++)
        {
            if (ipl[index].Instant > seenAt && (ipl[index].Value & 0x7) != 6)
            {
                clearedAt = ipl[index].Instant;
                break;
            }
        }

        Check(asserted && levelBefore == 6 && (pendingBefore & 0x0020) != 0,
            "pending + enabled + unmasked asserts IRQ -> level 6 before the reset",
            $"Irq={asserted} level={levelBefore} pending {pendingBefore:x4}");
        Check(!released && (pendingAfter & 0x0020) == 0 && levelAfter != 6 && seenAt >= 0 && clearedAt > seenAt,
            "the MFP's /RESET clears the pending source and drops the SCU's level 6 — the part and the wire follow",
            $"Irq {asserted}→{released}, pending {pendingBefore:x4}→{pendingAfter:x4}, level {levelBefore}→{levelAfter}, " +
            $"IPL 6 @{seenAt} then ≠6 @{clearedAt}");
        Check(dExpiryBefore != long.MaxValue && dExpiryAfter == long.MaxValue,
            "the MFP's /RESET clears Timer D's deadline with the others",
            $"D dexp {Deadline(dExpiryBefore)} → {Deadline(dExpiryAfter)}");
        Console.WriteLine();
    }

    static void TheSpuriousInterrupt()
    {
        Console.WriteLine("the spurious interrupt — a faulted acknowledge takes vector 24 and the part keeps running");

        const uint Marker = 0x3000, MarkerSr = 0x3004;
        const uint Handler = 0x2000;
        var g = new Guest();
        g.Main(H.MoveImmToSr(0x2000), H.BraSelf);
        g.Handler(Handler, H.MoveBImmAbs(0x5B, Marker), H.MoveSrToD0(), H.StoreWordD0Abs(MarkerSr), H.BraSelf);
        g.SetVector(24, Handler);
        g.Run(20_000);                       // the guest lowers the mask and idles in its branch loop

        long at = g.Machine.Engine.MachineTime;
        g.Machine.SystemControlUnit.SetMfpInterrupt(asserted: true, at);   // level 6 with no MFP source behind it
        long staleBefore = g.Timers.StaleAcknowledges;
        long faultsBefore = g.Machine.SystemControlUnit.BusFaults;
        long takenBefore = g.Machine.Cpu.Emulator.InterruptsTaken;
        g.Run(at + 20_000);

        // §7's last row: BERR on the acknowledge cycle turns the entry into vector 24 (spurious) and
        // execution continues; Hatari's IACK lookup returns 24 (newcpu.c) and Steem's Iack sets
        // EXCEPTION_SPURIOUS_EXCEPTION and enters the exception — neither halts the part (#440).
        Check(g.Byte(Marker) == 0x5B && !g.Machine.Cpu.Emulator.Halted,
            "the faulted level-6 acknowledge enters vector 24 and the handler runs — the CPU is not halted",
            $"marker ${g.Byte(Marker):X2}, halted {g.Machine.Cpu.Emulator.Halted} ({g.Machine.Cpu.Emulator.HaltReason ?? "—"})");
        Check(g.Timers.StaleAcknowledges == staleBefore + 1 && g.Machine.SystemControlUnit.BusFaults == faultsBefore + 1
              && g.Machine.Cpu.Emulator.InterruptsTaken == takenBefore + 1,
            "the acknowledge found nothing selected — the MFP counted it stale and the SCU answered BERR",
            $"stale {staleBefore}→{g.Timers.StaleAcknowledges}, BusFaults {faultsBefore}→{g.Machine.SystemControlUnit.BusFaults}, " +
            $"taken {takenBefore}→{g.Machine.Cpu.Emulator.InterruptsTaken}");
        Check((g.Word(MarkerSr) & 0x2700) == 0x2600,
            "the spurious exception entered with S=1 and mask 6",
            $"SR in the handler ${g.Word(MarkerSr):X4}");
        Console.WriteLine();
    }

    // ---- guest-machine helper ---------------------------------------------------------------

    /// <summary>A small 68000 machine: code in RAM at $1000, handlers at named addresses, vectors
    /// in the low RAM vector table, boot vectors in a zeroed ROM image. The CPU starts at $1000.</summary>
    sealed class Guest
    {
        readonly List<ushort> _main = [];
        readonly Dictionary<uint, ushort[]> _handlers = [];
        readonly Dictionary<int, uint> _vectors = [];
        bool _started;

        internal MachineModel Machine { get; }
        internal TimersAndEvents Timers => Machine.Timers;

        internal Guest()
        {
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            WriteLong(rom, 0, 0x0007F000);   // SSP
            WriteLong(rom, 4, 0x00001000);   // PC — the main program below
            Machine.LoadRom(rom);
        }

        internal void Main(params ushort[][] parts)
        {
            foreach (ushort[] part in parts)
            {
                _main.AddRange(part);
            }
        }

        internal void Handler(uint address, params ushort[][] parts)
        {
            var words = new List<ushort>();
            foreach (ushort[] part in parts)
            {
                words.AddRange(part);
            }

            _handlers[address] = words.ToArray();
        }

        internal void SetVector(int vectorNumber, uint handler) =>
            _vectors[vectorNumber] = handler;

        internal void Run(long until)
        {
            if (!_started)
            {
                _started = true;
                Span<byte> ram = Machine.Ram.MachineBytes;
                WriteWords(ram, 0x1000, _main);
                foreach ((uint address, ushort[] words) in _handlers)
                {
                    WriteWords(ram, (int)address, words);
                }

                foreach ((int vectorNumber, uint handler) in _vectors)
                {
                    int at = vectorNumber * 4;
                    ram[at] = (byte)(handler >> 24);
                    ram[at + 1] = (byte)(handler >> 16);
                    ram[at + 2] = (byte)(handler >> 8);
                    ram[at + 3] = (byte)handler;
                }

                Machine.Start();
            }

            Machine.Engine.Run(until);
        }

        internal byte Byte(uint address) => Machine.PeekByte(address);
        internal ushort Word(uint address) => (ushort)Machine.PeekWord(address);

        static void WriteLong(byte[] target, int at, uint value)
        {
            target[at] = (byte)(value >> 24);
            target[at + 1] = (byte)(value >> 16);
            target[at + 2] = (byte)(value >> 8);
            target[at + 3] = (byte)value;
        }

        static void WriteWords(Span<byte> ram, int at, IReadOnlyList<ushort> words)
        {
            for (int index = 0; index < words.Count; index++)
            {
                ram[at + (index * 2)] = (byte)(words[index] >> 8);
                ram[at + (index * 2) + 1] = (byte)words[index];
            }
        }
    }

    /// <summary>The handful of encodings the guest programs use, with their 68000 forms spelled out.</summary>
    static class H
    {
        static ushort[] Abs(uint address) =>
            [(ushort)(address >> 16), (ushort)(address & 0xFFFF)];

        internal static ushort[] MoveBImmAbs(byte value, uint address) =>
            [0x13FC, value, .. Abs(address)];

        internal static ushort[] MoveBAbsToD0(uint address) =>
            [0x1039, .. Abs(address)];

        internal static ushort[] StoreByteD0Abs(uint address) =>
            [0x13C0, .. Abs(address)];

        internal static ushort[] StoreWordD0Abs(uint address) =>
            [0x33C0, .. Abs(address)];

        internal static ushort[] MoveSrToD0() => [0x40C0];

        internal static ushort[] MoveImmToSr(ushort value) => [0x46FC, value];

        internal static ushort[] Nops(int count)
        {
            var words = new ushort[count];
            Array.Fill(words, (ushort)0x4E71);
            return words;
        }

        internal static ushort[] BraSelf => [0x60FE];

        internal static ushort[] Rte => [0x4E73];
    }
}
#endif
