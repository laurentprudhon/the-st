// ============================================================================================
// check-phases — #133, block 2: the eight phase outputs are values of the chip's own clock, and
// every strobe lands where the equation that names it says.
//
// **Every expectation below is written from the design's numbers, never taken from the chip.** The
// rows are sheet 48's waveform read in the chart's own `MHZ16` numbers — sixteen phases of 31.25 ns
// to the 500 ns window, `RAS` falling at 0 and 8, `CAS` two numbers later, `DCYC` one number after
// `TIME1` — plus ADR 0009's answering rule recomputed here from its words. A row that took its
// expectation from `SystemControlUnit.CasIsAsserted` could not fail.
//
// The falsifier, as the ticket states it: for the first four windows of a line, `RAS` falls at phase
// 0, `CAS` at phase 2, `DCYC` one phase after `TIME1`, and the slots' classes are the two polarities
// of `TIME0`.
// ============================================================================================

using TheST.Machine.Chips;

namespace TheST.Harness;

internal static class PhaseChecks
{
    static int _failures;

    // ---- the design's numbers, written here ------------------------------------------------
    const int WindowTicks = 16;   // 500 ns, four 68000 clocks (design §3, study §5.1)
    const int SlotTicks = 8;      // 250 ns, one DRAM access
    const int PhaseTicks = 1;     // 31.25 ns — the master step the whole ladder hangs on
    const int RasPhase = 0;       // sheet 48: RAS low 0–4, one assertion per slot
    const int CasPhase = 2;       // sheet 48: CAS low 2–6, two numbers after each RAS
    const int Time1Phase = 1;     // `NA3(TIME1, ADDRSELB, VIDEN)`
    const int LoadPhase = 2;      // the decode at TIME1, captured one phase later by the CLK latch
    const int WindowsPerLine = 128;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-phases — #133: the eight phases are the chip's clock, and every strobe a function of them");
        Console.WriteLine();

        TheLadder();
        TheEightOutputs();
        TheFirstFourWindows();
        TheClassIsTime0();
        TheAcknowledge();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "phases PASS" : $"phases FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the ladder, in ticks -----------------------------------------------------------

    static void TheLadder()
    {
        Console.WriteLine("the ladder — 31.25 ns a phase, sixteen to the window");

        Check(SystemControlUnit.CycleTicks == WindowTicks && SystemControlUnit.SlotTicks == SlotTicks,
            "one window is sixteen ticks and one slot is eight",
            $"CycleTicks = {SystemControlUnit.CycleTicks}, SlotTicks = {SystemControlUnit.SlotTicks}");

        Check(2 * PhaseTicks * SlotTicks == WindowTicks,
            "sixteen phases of 31.25 ns make 500 ns: two slots, four 68000 clocks",
            $"{WindowTicks} × 31.25 ns = 500.00 ns; {SlotTicks} × 31.25 ns = 250.00 ns");

        Check(SystemControlUnit.LineTicks == WindowsPerLine * WindowTicks,
            "a line is 128 windows — 512 clocks of 64 µs",
            $"{Program.Number(SystemControlUnit.LineTicks)} ticks = " +
            $"{Program.Number(SystemControlUnit.LineTicks / WindowTicks)} windows of {WindowTicks}");

        // #408 re-base: the beam raster (design/beam-raster.md §4.2) opens DE at cycle 56 — the LINE
        // test's own tick, 224 ticks into the line (was 56: the old line plan's 3 windows and a slot)
        Check(SystemControlUnit.DeAssertOffset == 56 * 4 && SystemControlUnit.DeAssertOffset == 224,
            "`DE` opens 14 windows into the line, at cycle 56 — the LINE test's own tick",
            $"DeAssertOffset = {SystemControlUnit.DeAssertOffset} ticks = {SystemControlUnit.DeAssertOffset / WindowTicks} windows");
        Console.WriteLine();
    }

    // ---- 2. the eight outputs are values, one phase apart ------------------------------------

    static void TheEightOutputs()
    {
        Console.WriteLine("TGEN's eight outputs — offsets in the window, one phase apart");

        int[] times =
        [
            SystemControlUnit.Time0, SystemControlUnit.Time1, SystemControlUnit.Time2, SystemControlUnit.Time3,
            SystemControlUnit.Time4, SystemControlUnit.Time5, SystemControlUnit.Time6, SystemControlUnit.Time7,
        ];

        bool staircase = true;
        for (int index = 0; index < times.Length; index++)
        {
            staircase &= times[index] == index;
        }

        Check(staircase, "`Time0`…`Time7` are 0…7: named values of the clock, not a bit pattern",
            string.Join(", ", times.Select(t => $"Time{t}")));

        // each rises one phase in and holds a whole slot (study §5.1's sentence)
        bool holds = true;
        for (int time = 0; time < 8; time++)
        {
            holds &= !SystemControlUnit.TimeIsHigh(time - 1, time)      // not yet at its own phase
                     && SystemControlUnit.TimeIsHigh(time, time)        // high from there
                     && SystemControlUnit.TimeIsHigh(time + SlotTicks - 1, time);   // for a whole slot
        }

        Check(holds, "each output rises one phase in and stays high for a whole slot",
            "Time k: high on window phases k … k+7");
        Console.WriteLine();
    }

    // ---- 3. the first four windows of a line -------------------------------------------------

    static void TheFirstFourWindows()
    {
        Console.WriteLine("the first four windows of a line — RAS at phase 0, CAS at 2, DCYC one after TIME1");

        bool ras = true, cas = true, load = true, classes = true;
        string detail = string.Empty;

        for (int window = 0; window < 4; window++)
        {
            long start = (long)window * WindowTicks;

            for (int slot = 0; slot < 2; slot++)
            {
                long slotStart = start + (slot * SlotTicks);

                // the assertion is an edge: true at the phase, false the phase before
                ras &= SystemControlUnit.RasIsAsserted(slotStart)
                       && !SystemControlUnit.RasIsAsserted(slotStart - 1);
                cas &= SystemControlUnit.CasIsAsserted(slotStart + CasPhase)
                       && !SystemControlUnit.CasIsAsserted(slotStart + CasPhase - 1);

                long strobe = SystemControlUnit.DataCycleStrobe(slotStart);
                load &= strobe == slotStart + Time1Phase + 1
                        && strobe == slotStart + LoadPhase
                        && SystemControlUnit.SoundLoadStrobe(slotStart) == strobe;

                bool internalSlot = slot == 0;
                classes &= SystemControlUnit.SlotIsInternal(slotStart) == internalSlot;

                if (window == 0 && slot == 0)
                {
                    detail = $"window 0: RAS {SystemControlUnit.PhaseInSlot(slotStart)}, " +
                             $"CAS {SystemControlUnit.PhaseInSlot(slotStart + CasPhase)}, " +
                             $"DCYC {SystemControlUnit.PhaseInSlot(strobe)}";
                }

                Console.WriteLine(
                    $"        window {window} slot {(internalSlot ? "I" : "E")} @ {slotStart,4}: " +
                    $"RAS {RasPhase}, CAS {CasPhase}, DCYC {LoadPhase} (TIME1 {Time1Phase} + 1)");
            }
        }

        Check(ras, "`RAS` falls on phase 0 of every slot — both halves of the window",
            detail.Length == 0 ? "8 slots of the line's first four windows" : detail);
        Check(cas, "`CAS` falls on phase 2, 62.5 ns after each `RAS`, and never on phase 1",
            "asserted at +2, not at +1, of every slot");
        Check(load, "`DCYC` and `SLOAD` land one phase after `TIME1`, on phase 2 of the slot",
            "both strobes at slotStart + 2, one latch delay past the decode");
        Check(classes, "the two slots of every window are the two polarities of `TIME0`",
            "slot 0 internal, slot 1 external, for four windows");
        Console.WriteLine();
    }

    // ---- 4. TIME0's level *is* the class ----------------------------------------------------

    static void TheClassIsTime0()
    {
        Console.WriteLine("`TIME0` — the polarity is the class, so the internal slot is first");

        bool polarity = true;
        bool halves = true;

        for (int phase = 0; phase < WindowTicks; phase++)
        {
            bool high = SystemControlUnit.TimeIsHigh(phase, SystemControlUnit.Time0);
            polarity &= SystemControlUnit.SlotIsInternal(phase) == high;
            halves &= high == (phase < SlotTicks);
        }

        Check(polarity, "`SlotIsInternal` is `TIME0`'s level and nothing else",
            "same answer on all sixteen phases of the window");
        Check(halves, "`TIME0` is high for the window's first eight phases and low for the second eight",
            "the RAS equation's two terms: `TIME0 & ADDRSELB`, `~TIME0 & ADDRSEL`");
        Console.WriteLine();
    }

    // ---- 5. DTACK's flip-flop, recomputed from ADR 0009's words -------------------------------

    static void TheAcknowledge()
    {
        Console.WriteLine("the answer — `DTACK` on `ICLK8B`: one bus cycle past the assertion on the 4-tick grid");

        long[] assertions = [0, 1, 4, 7, 16, 23, 100, 4_093, 79_928];

        // the flip-flop's clock edges: one CPU clock is four phases (125 ns)
        const int CpuClockTicks = 4;

        bool formula = true;
        bool earliest = true;
        string detail = string.Empty;

        foreach (long assertion in assertions)
        {
            long measured = SystemControlUnit.AckStrobe(assertion);

            // design §3, recomputed: the earliest instant on the CPU clock's own 4-tick grid at or
            // after one full bus cycle past the assertion. The answer may stand on phase 0, the
            // instant of a video group delivery — a slot's worth of waiting is not the CPU's own
            // cycle's cost (#467).
            long wanted = ((assertion + WindowTicks + CpuClockTicks - 1) / CpuClockTicks) * CpuClockTicks;

            if (measured != wanted)
            {
                formula = false;
                if (detail.Length == 0)
                {
                    detail = $"assertion {assertion}: {measured}, the design says {wanted}";
                }
            }

            // it can never arrive inside the cycle it answers, and it lands on a CPU clock edge
            earliest &= measured - assertion >= WindowTicks
                        && measured % CpuClockTicks == 0;
        }

        Check(formula, "the answering instant is design §3's formula, recomputed here from its words",
            detail.Length == 0
                ? $"{assertions.Length} assertions from 0 to {Program.Number(79_928)}: exact"
                : detail);

        Check(earliest, "and it is never earlier than one bus cycle past the assertion, nor off a CPU clock edge",
            "every answer lands on the CPU clock's 4-tick grid — four phases (125 ns) to the clock");
        Console.WriteLine();
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
