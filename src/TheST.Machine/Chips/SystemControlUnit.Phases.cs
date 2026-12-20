// ============================================================================================
// SystemControlUnit.Phases.cs — the eight phase outputs, and every strobe as a function of them
// (study §3.3, §5.1, §5.2; design/system-control-unit.md §13; #133, block 2).
//
// **The generator is one macro cell.** `TGEN` — eighteen pins, `CLK`/`CLK4`/`/RES`/`/ITEST`/
// `LCYCSEL` in, `/TIME0` `/TIME1` `/TIME2` `/TIME4` out plus internal phase nets — and its internals
// are visible in neither netlist, so a phase ring built out of library cells (a `TGEN` class, an
// eight-element flag array, a bit pattern eight booleans deep) would be an invention (study §3.3,
// design/chips-silicon.md §1). What the drawings *do* state is the grid, and it is arithmetic:
//
//   phase = 31.25 ns = 1 tick      sixteen to the 500 ns window    eight to the 250 ns slot
//   slot  = 250 ns                 two to the window               one internal, one external
//   line  = 64 µs = 2 048 ticks    128 windows                     two slots each
//
// So the vocabulary here is **values of the chip's own clock**: `Time0`…`Time7` are offsets in the
// window, and `TIMEk` rising k phases in and staying high for a whole slot is what makes `TIME0`'s
// two halves *be* the two slot classes rather than a decision about them.
//
// The sheets fix three assertion instants (sheet 48's waveform, in the chart's own `MHZ16`
// numbers), and those are what the strobe functions return:
//
//   RAS   falls at 0 and 8                  `RAS0 = ~(TIME0 & ADDRSELB & … | ~TIME0 & ADDRSEL & …)`
//   CAS   falls two numbers after each RAS   `CAS0L = ~(TIME2 & LCYCSELB & RAM1A & VOS)` — no latch
//   DCYC  one number after TIME1             `NA3(TIME1, ADDRSELB, VIDEN)` into a `CLK`-gated latch
//   SLOAD same instant, `SNDEN`'s inverted form of the same enable
//
// The *releases* on the chart (RAS at 5, CAS at 7, DCYC at 6) are the DRAM's own pulse widths and
// the store's business; nothing in this machine records a strobe's width, and no instant depends on
// one.
// ============================================================================================

namespace TheST.Machine.Chips;

public sealed partial class SystemControlUnit
{
    // ---- TGEN's eight outputs, as offsets in the window -------------------------------------
    // One phase apart, each holding a whole slot (eight phases) — study §5.1's sentence, read off
    // sheet 48's `MHZ16` scale. They are values, never flags: nothing in this chip reads the ring as
    // eight booleans, and §1 of the readability rule refuses the shape that would.

    public const int Time0 = 0;
    public const int Time1 = 1;
    public const int Time2 = 2;
    public const int Time3 = 3;
    public const int Time4 = 4;
    public const int Time5 = 5;
    public const int Time6 = 6;
    public const int Time7 = 7;

    /// <summary>
    /// `RAS`'s hold: sheet 48 draws it low on numbers 0–4 of each slot and high on 5–7. The five
    /// phases are the DRAM row-address window (62.5 ns to `CAS`, then the access itself).
    /// </summary>
    const int RowStrobePhases = 5;

    /// <summary>`CAS`'s release: the chart has it high again on number 7 of each slot (`low 2–6`).</summary>
    const int ColumnStrobeRelease = 7;

    /// <summary>The phase of the 500 ns window an instant falls in: 0…15.</summary>
    public static int PhaseInWindow(long instant) => (int)(instant % CycleTicks);

    /// <summary>The phase of the 250 ns slot an instant falls in: 0…7, the second slot's 8…15 folding to 0…7.</summary>
    public static int PhaseInSlot(long instant) => (int)(instant % SlotTicks);

    /// <summary>
    /// `TIMEk` as a level at an instant: high from phase `k` of the window until eight phases later,
    /// i.e. for a whole slot. `TimeIsHigh(instant, Time0)` is the window's first half — which is the
    /// internal slot, see <see cref="SlotIsInternal"/>.
    /// </summary>
    public static bool TimeIsHigh(long instant, int time) =>
        PhaseInWindow(instant) >= time && PhaseInWindow(instant) < time + SlotTicks;

    /// <summary>
    /// The slot's class at an instant: **true for the internal slot**. `RAS0`'s two terms are gated on
    /// `TIME0` high (`ADDRSELB`, the internal access) and `TIME0` low (`ADDRSEL`, the external one), so
    /// "the internal slot comes first" is a property of the phase's polarity and not of a schedule —
    /// which is why `TIME0` is the one output whose level spans two slots (sheet 22, design §13).
    /// </summary>
    public static bool SlotIsInternal(long instant) => TimeIsHigh(instant, Time0);

    /// <summary>
    /// `RASn` asserted at an instant. It falls on phase 0 of **each** slot — the internal term at
    /// `TIME0`'s rise, the external one at its fall — and is held for the row-address window.
    /// </summary>
    public static bool RasIsAsserted(long instant) =>
        PhaseInSlot(instant) >= Time0 && PhaseInSlot(instant) < RowStrobePhases;

    /// <summary>
    /// `CASn` asserted at an instant: a pure decode of `TIME2` — no flip-flop, no resynchronisation —
    /// so it falls exactly two phases (62.5 ns, the DRAM's `tRCD`) after each `RAS`. A refresh is
    /// CAS-less because `VOS` gates the bank select, not because a special case refuses it (sheet 22,
    /// study §5.1).
    /// </summary>
    public static bool CasIsAsserted(long instant) =>
        PhaseInSlot(instant) >= Time2 && PhaseInSlot(instant) < ColumnStrobeRelease;

    /// <summary>
    /// The instant `DCYC` asserts in a slot — the video word-load strobe, which the STE Shifter takes
    /// as `LOAD`. The decode, `NA3(TIME1, ADDRSELB, VIDEN)`, asserts one phase into the slot and the
    /// `CLK`-gated sample-and-hold releases it one phase later: **one phase after `TIME1`, ±31.25 ns
    /// inside the slot and never a resynchronisation to a clock edge** (sheet 21 pads PL030/PL025,
    /// study §5.2). The chart draws the pulse low on numbers 2–5; its width is the store's, and this
    /// model stamps an instant rather than holding a level, so no constant carries it.
    /// </summary>
    public static long DataCycleStrobe(long slotStart) => slotStart + Time1 + 1;

    /// <summary>
    /// The instant `SLOAD` asserts in a slot: the same cell built the same way, from
    /// `NA3(ADDRSELB, TIME1, SNDEN)` — `SNDEN` takes the inverted form of the enable `DCYC` samples
    /// directly, which is the blanking rule in two gates and the reason the two strobes never share a
    /// slot (sheet 21 pads PL032/PL031, study §5.2).
    /// </summary>
    public static long SoundLoadStrobe(long slotStart) => slotStart + Time1 + 1;

    /// <summary>
    /// The instant `DTACK` may answer an assertion. The flip-flop is clocked on `ICLK8B` (sheet 8,
    /// pads P8012/P8006), whose edges are one CPU clock apart — every fourth phase, the 4-tick
    /// grid — so the answer is one full bus cycle past the assertion on the CPU clock's own grid.
    /// An assertion on that grid is answered 16 ticks (4 clocks) later, the zero-wait cycle,
    /// whichever slot of the 16-tick window it stood in (#467).
    /// <para>
    /// The answer may therefore land on phase 0, the instant of a video group delivery: the two
    /// writers of <c>MD</c> (the answer's read word and the video's four) share one wire, so every
    /// reader of a cycle's data takes it by sequence and never by instant. A slot's worth of
    /// waiting (250 ns, two clocks) is what a contended slot still costs — a sound refill's wait,
    /// or a granted master's hold; the CPU's own cycle has no slot to lose.
    /// </para>
    /// </summary>
    public static long AckStrobe(long assertion) =>
        ((assertion + CycleTicks + CycleClockTicks - 1) / CycleClockTicks) * CycleClockTicks;
}
