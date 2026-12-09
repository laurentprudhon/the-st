using System.Reflection;

namespace TheST.Harness;

/// <summary>
/// G4 (design/validation.md §3): the clock arithmetic. Pure arithmetic, no emulation — the frame is the
/// GSTMCU's 641 024 ticks; every clock is 32 MHz ÷ 2ⁿ; the four sample rates are the board's own SCLK
/// divisions (50 066 / 25 033 / 12 517 / 6 258 Hz, none of them integral on the model's timebase) with
/// their fraction carried exactly; no period is a floating-point value.
/// </summary>
internal static class ClockChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-clocks — G4, the clock arithmetic of ADR 0001");
        Console.WriteLine();

        Frame();
        Dividers();
        SampleCounts();
        IntegerPeriods();
        Console.WriteLine();
        MfpCrystal();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "G4 PASS" : $"G4 FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // 1 — the frame is the GSTMCU's VBL period: 313 lines = 641 024 ticks = 20.032 ms, 49.92 Hz.
    static void Frame()
    {
        Console.WriteLine("  the frame");

        Check(
            TheST.Machine.Ticks.Frame == 641_024 && TheST.Machine.Ticks.Frame == 313 * TheST.Machine.Ticks.Line,
            "frame = 313 lines × 2 048 = 641 024 ticks — the silicon's VBL period",
            $"{Program.Number(TheST.Machine.Ticks.Frame)} ticks = 313 × {Program.Number(TheST.Machine.Ticks.Line)}");

        Check(
            TheST.Machine.Ticks.Frame * 1_000_000 / TheST.Machine.Ticks.Second == 20_032,
            "one frame is 20 032 µs — 20.032 ms, 49.92 Hz (ADR 0001's 20.000 ms was the idealisation)",
            $"{Program.Number(TheST.Machine.Ticks.Frame)} × 1 000 000 ÷ {Program.Number(TheST.Machine.Ticks.Second)} = " +
            $"{TheST.Machine.Ticks.Frame * 1_000_000 / TheST.Machine.Ticks.Second} µs; " +
            $"{Program.Number(TheST.Machine.Ticks.Second)} ÷ {Program.Number(TheST.Machine.Ticks.Frame)} = " +
            $"{TheST.Machine.Ticks.Second / TheST.Machine.Ticks.Frame} Hz (49.920…)");

        Check(
            TheST.Machine.Ticks.Line == 2_048 && TheST.Machine.Ticks.LinesPerFrameTimes2 == 626,
            "one line = 2 048 ticks (64 µs), and a frame is 313 of them — 626 half-lines, exact",
            $"{TheST.Machine.Ticks.Line} ticks/line; {TheST.Machine.Ticks.LinesPerFrameTimes2} half-lines per frame");

        Check(
            TheST.Machine.Ticks.LinesPerFrameRounded == 313,
            "the counter's 313 is the frame's own count — no half-line and no rounding",
            $"{TheST.Machine.Ticks.LinesPerFrameRounded} lines");

        Console.WriteLine();
    }

    // 2 — every clock is 32 MHz ÷ 2ⁿ, and the five are the ones ADR 0001 names.
    static void Dividers()
    {
        Console.WriteLine("  the clocks (32 000 000 ÷ 2ⁿ)");

        long[] expectedHertz = [16_000_000, 8_000_000, 8_000_000, 2_000_000, 8_000_000];
        TheST.Machine.Clock[] clocks = TheST.Machine.Clocks.All;

        bool allPowerOfTwo = clocks.Length == expectedHertz.Length;
        bool allExact = allPowerOfTwo;
        bool allExpected = allPowerOfTwo;

        for (int index = 0; index < clocks.Length && allPowerOfTwo; index++)
        {
            TheST.Machine.Clock clock = clocks[index];
            long ticksPerClock = clock.TicksPerClock;

            bool powerOfTwo = (ticksPerClock & (ticksPerClock - 1)) == 0 && ticksPerClock > 0
                && clock.Hertz == TheST.Machine.Ticks.Second / ticksPerClock;
            bool exact = clock.Hertz * ticksPerClock == TheST.Machine.Ticks.Second;
            bool expected = clock.Hertz == expectedHertz[index];

            allPowerOfTwo &= powerOfTwo;
            allExact &= exact;
            allExpected &= expected;

            Console.WriteLine(
                $"        {clock.Name,-10} 32 000 000 ÷ 2^{clock.PowerOfTwo} = " +
                $"{Program.Number(clock.Hertz),10} Hz   {ticksPerClock} ticks per clock" +
                (powerOfTwo && exact && expected ? "" : "   <-- WRONG"));
        }

        Check(
            allPowerOfTwo && allExact,
            "every clock is the oscillator divided by a power of two, exactly",
            $"{clocks.Length} clocks, each with an exact integer ticks-per-clock");

        Check(
            allExpected,
            "the five frequencies are ADR 0001's: 16, 8, 8, 2 and 8 MHz",
            "video 16 · CPU/bus 8 · sound DMA 8 · PSG 2 · floppy bit 8 MHz");

        Console.WriteLine();
    }

    // 3 — the four dividers: the board's own SCLK over 160 / 320 / 640 / 1 280 — **none of which
    //     divides the oscillator, the second, or the frame**. The period is a rational (639.16 ticks at
    //     the top rate) and the counter carries its fraction exactly (`SampleRate.TicksFor`, the MFP
    //     crystal's mechanism). Before #184 these were ADR 0001's round rates on the idealised 8 MHz.
    static void SampleCounts()
    {
        Console.WriteLine("  the four sample rates (8 010 613 ÷ 160/320/640/1 280)");

        long[] expectedHertz = [50_066, 25_033, 12_517, 6_258];
        int[] divisors = [160, 320, 640, 1_280];
        TheST.Machine.SampleRate[] rates = TheST.Machine.SampleRates.All;

        bool counts = rates.Length == expectedHertz.Length;
        bool exact = counts;
        bool accumulated = counts;

        for (int index = 0; index < rates.Length && counts; index++)
        {
            TheST.Machine.SampleRate rate = rates[index];
            bool right = rate.Divisor == divisors[index] && rate.Hertz == expectedHertz[index]
                && rate.TicksNumerator == TheST.Machine.Ticks.Second * divisors[index]
                && rate.TicksDenominator == TheST.Machine.Ticks.Sclk;

            counts &= right;
            exact &= rate.IsExact;

            // The accumulator against the closed form: stepping one sample at a time through
            // `TicksFor` must complete exactly the count `SamplesIn` gives for the same span — a
            // division that drifts from the counter it replaces is the one defect no entry row sees.
            long steps = 0;
            long clock = 0;
            long remainder = 0;

            while (true)
            {
                long next = clock + rate.TicksFor(1, ref remainder);

                if (next > TheST.Machine.Ticks.Frame)
                {
                    break;
                }

                clock = next;
                steps++;
            }

            accumulated &= steps == rate.SamplesIn(TheST.Machine.Ticks.Frame);

            long fraction = rate.TicksNumerator % rate.TicksDenominator;

            Console.WriteLine(
                $"        {Program.Number(rate.Hertz),7} Hz = SCLK ÷ {rate.Divisor,5}  ->  " +
                $"{rate.TicksPerSample}.{fraction * 10_000 / rate.TicksDenominator:D4} ticks a sample  ->  " +
                $"{steps,5} completed a frame, {rate.SamplesIn(5 * TheST.Machine.Ticks.Frame),5} in five" +
                (right && accumulated ? "" : "   <-- WRONG"));
        }

        Check(counts,
            "the four rates are the board's: 8 010 613 ÷ 160/320/640/1 280 = 50 066 / 25 033 / 12 517 / 6 258 Hz",
            "each rate carries its divisor, and its period is the rational (32 000 000 × divisor) ÷ 8 010 613 — " +
            "639.16 ticks a sample at the top rate, not the idealised 8 MHz's 640");

        Check(accumulated,
            "the fractional period is carried exactly: the accumulator and the closed form agree sample for sample",
            "`TicksFor` stepped a whole frame at each of the four rates, and `SamplesIn` gives the same count");

        Check(!exact,
            "and no rate divides the second or the frame — the remainder never returns to zero",
            $"1 002.93 / 501.46 / 250.73 / 125.37 a frame, 5 014.64 / 2 507.32 / 1 253.66 / 626.83 over five: " +
            "the hardware's own non-integral counts, which before #184 were the exact 5 008 / 2 504 / 1 252 / 626");
        Console.WriteLine();
    }

    // 4 — no period is a floating-point value: the timing types carry integer ticks only.
    static void IntegerPeriods()
    {
        Console.WriteLine("  integer periods");

        List<string> offenders = [];
        Type[] types =
        [
            typeof(TheST.Machine.Ticks),
            typeof(TheST.Machine.Clock),
            typeof(TheST.Machine.Clocks),
            typeof(TheST.Machine.SampleRate),
            typeof(TheST.Machine.SampleRates),
            typeof(TheST.Machine.MfpClock),
        ];

        foreach (Type type in types)
        {
            const BindingFlags declared = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

            foreach (PropertyInfo property in type.GetProperties(declared))
            {
                if (IsFloating(property.PropertyType))
                {
                    offenders.Add($"{type.Name}.{property.Name}");
                }
            }

            foreach (FieldInfo field in type.GetFields(declared))
            {
                if (IsFloating(field.FieldType))
                {
                    offenders.Add($"{type.Name}.{field.Name}");
                }
            }

            foreach (MethodInfo method in type.GetMethods(declared))
            {
                if (method.IsSpecialName && method.Name is not "op_Addition" and not "op_Subtraction")
                {
                    continue;   // property accessors were covered above
                }

                if (IsFloating(method.ReturnType) || method.GetParameters().Any(p => IsFloating(p.ParameterType)))
                {
                    offenders.Add($"{type.Name}.{method.Name}");
                }
            }
        }

        Check(
            offenders.Count == 0,
            "no floating-point period anywhere in the clock arithmetic",
            offenders.Count == 0
                ? $"0 float/double/decimal members over {types.Length} timing types"
                : string.Join(", ", offenders));

        Console.WriteLine();
    }

    // ADR 0001's revision: the MFP's 2.4576 MHz crystal is exact, so it stays integer arithmetic too.
    static void MfpCrystal()
    {
        Console.WriteLine("  the MFP crystal (ADR 0001, revision 2026-11-11)");

        Check(
            TheST.Machine.Ticks.Second * TheST.Machine.MfpClock.TicksDenominator
                == TheST.Machine.MfpClock.Hertz * TheST.Machine.MfpClock.TicksNumerator,
            "32 000 000 ÷ 2 457 600 = 625/48 exactly",
            "an exact rational, not a quantised approximation");

        long remainder = 0;
        long ticks = TheST.Machine.MfpClock.TicksFor(TheST.Machine.MfpClock.ClocksPerFrameQuarter, ref remainder);

        Check(
            ticks == 160_000 && remainder == 0
              && TheST.Machine.Ticks.Frame / ticks == 4
              && TheST.Machine.Ticks.Frame % ticks == 1_024,
            "the OS's 200 Hz tick is 12 288 MFP clocks = 160 000 ticks — four a frame and 1 024 ticks over",
            $"{Program.Number(ticks)} ticks, remainder {remainder}; the VBL frame is {Program.Number(TheST.Machine.Ticks.Frame)}, " +
            $"i.e. {TheST.Machine.Ticks.Frame / ticks} ticks and {TheST.Machine.Ticks.Frame % ticks} ticks over — the tick and the VBL " +
            "are not commensurate, where the 640 000-tick idealisation made them exactly four");
    }

    static bool IsFloating(Type type) =>
        type == typeof(double) || type == typeof(float) || type == typeof(decimal)
        || (type.IsGenericType && type.GetGenericArguments().Any(IsFloating));

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}
