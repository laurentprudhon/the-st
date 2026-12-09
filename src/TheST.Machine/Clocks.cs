// ============================================================================================
// The clock arithmetic of ADR 0001 — read this file before writing anything that touches time.
//
// One idealised 32 MHz oscillator. Every clock is 32 MHz ÷ 2ⁿ. One line is 2 048 ticks, and one frame
// is the GSTMCU's vertical-sync period: **313 lines = 641 024 ticks = 20.032 ms, 49.92 Hz** (the owner's
// ruling of 2026-12-06; `research/gstmcu-silicon-implementation.md` §5.3). Every period is a whole
// number of ticks: there is no floating-point period anywhere in the model, and no instant is ever
// converted between clock domains (machine time is the only timeline). G4 (`check-clocks`) asserts
// exactly this file.
//
// The one rate that is not a power-of-two division — the MFP's 2.4576 MHz crystal — is carried as an
// exact rational (ADR 0001's revision of 2026-11-11), so it stays integer arithmetic too.
// ============================================================================================

namespace TheST.Machine;

/// <summary>
/// Machine time, in ticks of the idealised 32 MHz oscillator.
/// </summary>
public static class Ticks
{
    /// <summary>The idealised master frequency. The real PAL crystal is 32.084988 MHz; ADR 0001 accepts the divergence.</summary>
    public const long Second = 32_000_000;

    /// <summary>One PAL scanline, 64 µs.</summary>
    public const long Line = 2_048;

    /// <summary>
    /// One frame — the GSTMCU's vertical-sync period in the silicon: **313 lines of 512 clocks**, i.e.
    /// 160 256 clocks = 641 024 ticks of this model's 32 MHz, **20.032 ms, 49.92 Hz**
    /// (`research/gstmcu-silicon-implementation.md` §5.3; Hatari's `ATARI_STF_CYCLES_PER_VBL_PAL` is the
    /// same 160 256, and Steem's `GLU_PAL_SCANLINES` the same 313). The owner's ruling of 2026-12-06 makes
    /// this the definition, replacing the 640 000-tick / 20.000 ms idealisation ADR 0001 had chosen for
    /// integral sample counts (which the silicon does not have).
    /// </summary>
    public const long Frame = 313 * Line;

    /// <summary>
    /// The board's sound oscillator, `U303` — **8.010613 MHz**, the clock of the DMA audio divider, the
    /// WD1772 and (through `CLK2`, a sixteenth of the 32.084988 MHz master) the PSG. It is **not** a
    /// division of the 32 MHz master: 32.084988 / 8.010613 = 4.00531, which is why ADR 0001's
    /// idealisation costs the sound path 0.133 % and why no sample rate divides this model's second.
    /// </summary>
    public const long Sclk = 8_010_613;

    /// <summary>A frame is 313 lines — exact, 626 half-lines, no rounding and no half-line left over.</summary>
    public const long LinesPerFrameTimes2 = 2 * Frame / Line;

    /// <summary>The line count a keeping counter uses: 313, which is now the frame's own count.</summary>
    public const int LinesPerFrameRounded = (int)(LinesPerFrameTimes2 / 2);
}

/// <summary>
/// One clock of the machine: the oscillator divided by 2ⁿ. A clock is a phase, not a timeline — it
/// produces no records and no subscriptions (ADR 0006, class 3).
/// </summary>
public readonly record struct Clock(string Name, int PowerOfTwo)
{
    /// <summary>Ticks of the oscillator per edge of this clock.</summary>
    public long TicksPerClock => 1L << PowerOfTwo;

    /// <summary>This clock's frequency in Hz. Exact by construction: the oscillator's 2⁵·10⁶ divides by 2ⁿ.</summary>
    public long Hertz => Ticks.Second >> PowerOfTwo;
}

/// <summary>The five clocks ADR 0001 derives. Each is 32 000 000 ÷ 2ⁿ, and that is the whole table.</summary>
public static class Clocks
{
    public static readonly Clock Video = new("video", 1);          // 16 MHz
    public static readonly Clock CpuBus = new("CPU/bus", 2);       //  8 MHz
    public static readonly Clock SoundDma = new("sound DMA", 2);   //  8 MHz
    public static readonly Clock Psg = new("PSG", 4);              //  2 MHz
    public static readonly Clock FloppyBit = new("floppy bit", 2); //  8 MHz

    public static readonly Clock[] All = [Video, CpuBus, SoundDma, Psg, FloppyBit];
}

/// <summary>
/// One DMA sample rate: the board's `SCLK` over the divider's own divisor — 160 / 320 / 640 / 1 280 for
/// 50 066 / 25 033 / 12 517 / 6 258 Hz (`hatari/src/dmaSnd.c:215-218`, `steemsse`'s `sound_freq
/// INIT(50066)`; `research/memory-bus-slots.md`'s rate table).
/// <para>
/// **None of the four divides the oscillator or the frame**, so a period is a rational and not a whole
/// number of ticks: 32 000 000 × 160 / 8 010 613 = **639.16 ticks a sample** at the top rate, 1 002.9
/// words a 641 024-tick frame. The fraction is carried by <see cref="TicksFor"/> exactly — the MFP
/// crystal's own mechanism (`MfpClock.TicksFor`, ADR 0001's revision of 2026-11-11) — so every instant
/// stays an integer and a long series never drifts. Before #184 these were ADR 0001's round
/// 6 250 / 12 500 / 25 000 / 50 000, exact on the idealised 8 MHz and 0.133 % slow in pitch and tempo.
/// </para>
/// </summary>
public readonly record struct SampleRate(int Divisor)
{
    /// <summary>Ticks a sample, as the exact fraction `(32 000 000 × Divisor) / 8 010 613`.</summary>
    public long TicksNumerator => Ticks.Second * Divisor;

    /// <summary>The fraction's denominator: the board's oscillator, `Ticks.Sclk`.</summary>
    public long TicksDenominator => Ticks.Sclk;

    /// <summary>The rate rounded to the nearest hertz — 50 066 / 25 033 / 12 517 / 6 258.</summary>
    public long Hertz => (Ticks.Sclk + (Divisor / 2)) / Divisor;

    /// <summary>Whole ticks between two samples, truncated — 639 at 50 066 Hz; the fraction is the accumulator's.</summary>
    public long TicksPerSample => TicksNumerator / TicksDenominator;

    /// <summary>
    /// Whole oscillator ticks for <paramref name="count"/> further samples, carrying the remainder (in
    /// 1/8 010 613 of a tick) in <paramref name="remainder"/> so a series of samples never drifts. The
    /// caller keeps the remainder; this is the accumulator, in exact integer arithmetic.
    /// </summary>
    public long TicksFor(long count, ref long remainder)
    {
        long scaled = (count * TicksNumerator) + remainder;
        remainder = scaled % TicksDenominator;
        return scaled / TicksDenominator;
    }

    /// <summary>
    /// How many samples complete inside <paramref name="ticks"/> — floored, exact. This is the count a
    /// frame or a span of five carries; it is not a whole number per frame at any rate.
    /// </summary>
    public long SamplesIn(long ticks) => (ticks * TicksDenominator) / TicksNumerator;

    /// <summary>False at every rate: the oscillator does not divide the second, and the frame not its period.</summary>
    public bool IsExact => TicksNumerator % TicksDenominator == 0;
}

/// <summary>The four DMA sample rates — the board's dividers of its own 8.010613 MHz oscillator.</summary>
public static class SampleRates
{
    public static readonly SampleRate Hz50k = new(160);   //  50 066 Hz, 639.16 ticks a sample
    public static readonly SampleRate Hz25k = new(320);   //  25 033 Hz
    public static readonly SampleRate Hz125k = new(640);  //  12 517 Hz
    public static readonly SampleRate Hz6250 = new(1280); //   6 258 Hz

    public static readonly SampleRate[] All = [Hz50k, Hz25k, Hz125k, Hz6250];
}

/// <summary>
/// The MFP's own crystal, 2.4576 MHz, which is not a division of the oscillator (ADR 0001's revision
/// of 2026-11-11). The ratio is exact — 32 000 000 / 2 457 600 = 625/48 — so a counter keeps its
/// position in forty-eighths of a tick and an expiry is rounded up to a whole tick with the remainder
/// carried. Every instant in the queue stays an integer.
/// </summary>
public static class MfpClock
{
    public const long Hertz = 2_457_600;

    /// <summary>Oscillator ticks per MFP clock, as the exact fraction 625/48.</summary>
    public const long TicksNumerator = 625;
    public const long TicksDenominator = 48;

    /// <summary>The OS's 200 Hz tick: 12 288 MFP clocks, i.e. 160 000 ticks — exactly four per frame.</summary>
    public const long ClocksPerFrameQuarter = 12_288;

    /// <summary>
    /// Whole oscillator ticks for <paramref name="count"/> MFP clocks, carrying the remainder (in
    /// 1/48 tick) in <paramref name="remainder"/> so a long series of expiries never drifts.
    /// </summary>
    public static long TicksFor(long count, ref long remainder)
    {
        long scaled = count * TicksNumerator + remainder;
        remainder = scaled % TicksDenominator;
        return scaled / TicksDenominator;
    }
}
