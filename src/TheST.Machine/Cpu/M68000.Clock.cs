namespace TheST.Machine.Cpu;

/// <summary>
/// The clock generator's vocabulary (`CLOCK GENERATORS` / `DECODE DRIVERS`, sheet 03 `03-timing.svg`;
/// #90, #94) — the one oscillator's phases, and what a microcycle is made of.
///
/// <para>
/// A <b>clock</b> is one period of the CPU clock (8 MHz here; four ticks of the 32 MHz oscillator,
/// ADR 0001). A <b>microcycle</b> is two clocks — four phase edges, <c>φ1</c>, <c>φ2</c>, <c>φ1</c>,
/// <c>φ2</c> — and a microword occupies one, so a script's state spends <b>two clocks</b>; a state that
/// must complete a bus access spends <b>four</b>, because a bus cycle is four clocks and spans two
/// microcycles (<c>research/m68000-silicon-implementation.md</c> §6.1, §8).
/// </para>
///
/// <para>
/// <b>Nobody calls it.</b> It names the phases and the pad reads them (<c>Pins.CLK</c>); the durations
/// themselves are spent in the script that owns them, as a local (<c>ClocksAsync(cpuClocks)</c>), and
/// the one duration constant is <c>Instruments.TicksPerCpuClock</c> in <c>M68000.Emulator.cs</c>
/// (ADR 0015 §5.1: time is not storage, and no other block holds a duration). This file holds no state,
/// schedules nothing and counts nothing.
/// </para>
/// </summary>
static class Microcycle
{
    /// <summary>The phase the CLK pad carries: <c>φ1</c> is the high half of a clock, <c>φ2</c> its low.</summary>
    internal enum Phase
    {
        Phi1,
        Phi2,
    }

    /// <summary>
    /// "A microcycle is two clock periods — four phase edges (φ1, φ2, φ1, φ2)" (§6.1).
    /// The phase at an engine tick. The pad is high for the first clock of the microcycle and low for
    /// the second (#90's window: two clocks, which is why the period is twice one clock).
    /// </summary>
    internal static Phase PhaseAt(long tick) =>
        tick % (2 * M68000.Instruments.TicksPerCpuClock) < M68000.Instruments.TicksPerCpuClock ? Phase.Phi1 : Phase.Phi2;
}
