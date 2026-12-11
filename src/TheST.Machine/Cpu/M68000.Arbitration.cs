// ============================================================================================
// M68000.Arbitration.cs — BUS CONTROL: the die's arbitration unit (ADR 0019 §4; ticket #162).
//
// The 68000 is a bus master that must yield, and until this file the model had never had its half
// of the protocol. What lives here is the manual's own machine — *M68000 User's Manual* §5.2–5.3,
// Figures 5-17 and 5-18(a) — in the block the die's floorplan names **BUS CONTROL**
// (`research/68000-silicon/schematics/00-floorplan.svg`: "DTACK · BERR · arbitration"):
//
//   inputs   R  the synchronised BR,   A  the synchronised BGACK
//   outputs  G  the BG the part drives, T  the internal three-state control
//
// **Seven states, seventeen transitions** (ADR 0019 §4.1, read off the print). The print leaves
// diagram (a)'s circles unnumbered — the numbers `STATE 0`–`STATE 4` belong to diagram (b), the 2-wire
// degenerate machine whose BGACK is permanently negated — so the states below are named by *position*
// and each carries the `G`/`T` pattern the ink draws: `G` = BG asserted, `T` = the three-state control,
// and an overbar negates. `T` places the address, data and control pins in high impedance **when AS is
// negated** (§5.3's sentence), which is what `Pins` reads as "not driven" between cycles.
//
// **The rules the print states, and where each one is:**
//   * an asynchronous input is sampled on the falling edge and is valid after the next falling edge
//     (Figure 5-17) — the two stages in `Sample()`;
//   * state changes happen on the next rising edge after that (`Decide()`);
//   * **no state change while the bus is in S0 or S1** (a cycle decided, AS not yet asserted);
//   * a request made in that window delays `G` by one more rising edge (§5.3, Figure 5-21) — the same
//     rule seen from the other side, since the hold consumes the first rising edge;
//   * `G` is negated only after `A` is negated, which is the `ḠT` pair and therefore the release
//     handshake (ADR 0019 §4.1).
//
// **It is inert without a requester, and that inertness is the witness.** Nothing in the machine drives
// `Br`/`Bgack` yet: the wires are #163's (`Wires.Br`/`Wires.Bg`/`Wires.Bgack`, the relay station and the
// disk's real burst). So the unit sits in `Top` for the whole corpus and the whole boot — no record, no
// pin, no wake, no extra clock — and `cpu-tests --corpus mame` stays 317 500/317 500 with the boot pair
// byte-identical. The seam below is what `check-arbitration` drives instead: two **internal** inputs and
// the two edge primitives, reachable from the harness through `InternalsVisibleTo`
// (TheST.Machine.csproj) precisely because the unit is internal state and not the part's surface
// (ADR 0019, "What this rules out": no member is added to `Pins`'s list; `Pins.BR`/`BG`/`BGACK` keep their
// names and start returning real levels).
//
// What is *not* here, by design: no priority encoder (the board has none — the manual's "the processor
// is at a lower bus priority level than the external devices", §5.2.1), no deadline and no suspension
// (the four acquire/release latencies are intervals between state changes, ADR 0019 §7), and no record
// (a record exists where a chip meets another chip; this unit meets the engine's wires in #163).
// ============================================================================================

namespace TheST.Machine.Cpu;

public sealed partial class M68000
{
    /// <summary>
    /// **BUS CONTROL** (ADR 0019 §4): the part's half of the bus exchange, the manual's Figure 5-18(a)
    /// machine. Internal state of the core — reachable by the harness only because the bench drives the
    /// two inputs the machine cannot drive yet (#163 owns the wires).
    /// </summary>
    internal sealed class BusControl
    {
        /// <summary>
        /// The seven circles of Figure 5-18(a), named by **position** because the print numbers only
        /// diagram (b)'s. Each state's `G`/`T` is its output pattern; `X` stands for "an input pair the
        /// state has no edge for", which is the manual's own "the state does not change".
        /// </summary>
        internal enum State
        {
            /// <summary>`ḠṪ` — the processor owns the bus and is not three-stated.</summary>
            Top,

            /// <summary>`GT` — the grant is asserted and the cycle in flight is still driving.</summary>
            Left,

            /// <summary>`ḠT` — an acknowledge with no grant: the `ḠT` half of the release handshake.</summary>
            UpperRight,

            /// <summary>`GT` — the request path's third state, grant asserted.</summary>
            LowerRight,

            /// <summary>`GT` — grant asserted, the bus held.</summary>
            Bottom,

            /// <summary>`GT` — grant asserted, no acknowledge yet.</summary>
            LowerLeft,

            /// <summary>`ḠT` — the handshake's other `ḠT`: `G` dropped, `T` still asserted.</summary>
            Centre,
        }

        /// <summary>
        /// The bus's two windows (§5.2.2 and Figure 5-21): `Address` is S0/S1, where a cycle has been
        /// decided but `AS` is not asserted and the machine may not change state; `Strobe` is S2–S6;
        /// `Idle` is S7 and between cycles.
        /// </summary>
        internal enum Window
        {
            Idle,
            Address,
            Strobe,
        }

        // ---- the pads' levels, and the synchroniser of Figure 5-17 -----------------------------
        /// <summary>
        /// "BR, BG, BGACK — request, grant, grant acknowledge" (§8.1).
        /// `BR`, an input: the requesters' wired-OR as the pin sees it (the level is #163's wire).
        /// </summary>
        internal bool Br { get; set; }

        /// <summary>
        /// "BR, BG, BGACK — request, grant, grant acknowledge" (§8.1).
        /// `BGACK`, an input: the master's acknowledge.
        /// </summary>
        internal bool Bgack { get; set; }

        // Two stages per input: sampled on the falling edge, and valid internally after the *next*
        // falling edge — "a maximum of one cycle of the system clock" (§5.3).
        bool _r0, _r1, _a0, _a1;

        /// <summary>
        /// "BR is sampled every cycle" (§8.4).
        /// `R` — the request, internally valid.
        /// </summary>
        internal bool R => _r1;

        /// <summary>
        /// "BR, BG, BGACK — request, grant, grant acknowledge" (§8.1).
        /// `A` — the acknowledge, internally valid.
        /// </summary>
        internal bool A => _a1;

        // ---- the machine's state and its outputs -----------------------------------------------
        /// <summary>
        /// "finishes the current bus cycle, asserts BG, three-states the bus when BGACK is seen" (§8.4).
        /// The circle the machine is in — the print's own seven, named by position above.
        /// </summary>
        internal State Current { get; private set; }

        /// <summary>
        /// "Four clock periods, eight states, two per clock" (§8.2).
        /// Which window of the bus cycle the edges are in: S0/S1 holds the machine still, S2–S6 lets
        /// it change, and S7 or no cycle at all is idle.
        /// </summary>
        internal Window Bus { get; private set; }

        /// <summary>
        /// "BG is granted at the end of the current bus cycle, not immediately" (§8.4).
        /// `G` — the grant, which is what `BG` drives.
        /// </summary>
        internal bool Grant => Current is State.Left or State.LowerRight or State.Bottom or State.LowerLeft;

        /// <summary>
        /// "electrically disconnected (high impedance), so another master may drive the bus" (§0.5).
        /// `T` — the three-state control; true in every state but `top`.
        /// </summary>
        internal bool ThreeState => Current != State.Top;

        /// <summary>
        /// "whoever drives the bus — normally the CPU, otherwise a DMA device that asked for it" (§0.5).
        /// The processor may start a bus cycle only while it owns the bus: `top` is the one circle where
        /// it is the master. Every other state is the yield path (ADR 0019 §4, "the CPU always yields").
        /// </summary>
        internal bool OwnsBus => Current == State.Top;

        // ---- the two edges of one clock --------------------------------------------------------
        /// <summary>
        /// "BR is sampled every cycle" (§8.4).
        /// The falling edge: the input buffers take the pins' levels, so an input presented before this
        /// edge is valid after the next one (Figure 5-17).
        /// </summary>
        internal void Sample()
        {
            _r1 = _r0;
            _r0 = Br;
            _a1 = _a0;
            _a0 = Bgack;
        }

        /// <summary>
        /// "BG is granted at the end of the current bus cycle, not immediately" (§8.4).
        /// The rising edge: the transition table, unless the bus is in S0/S1 (a cycle decided and `AS`
        /// not yet asserted), where no state change is allowed. That hold is also Figure 5-21's delay:
        /// the request made in the window loses one rising edge, so `G` rises on the second one.
        /// </summary>
        internal void Decide()
        {
            if (Bus == Window.Address)
            {
                return;
            }

            Current = Next(Current, R, A);
        }

        /// <summary>
        /// "One clock pin; the processor acts on **both edges**" (§6.1).
        /// One clock, in the manual's order: the falling edge samples, the rising edge decides.
        /// </summary>
        internal void Clock()
        {
            Sample();
            Decide();
        }

        // ---- the bus cycle's own instants, as `Cycle` sees them ---------------------------------
        // **The guard is exact, not a shortcut.** With the machine in `top` and neither input
        // asserted, every edge is the identity: `Sample` shifts false onto false and
        // `Next(top, 0, 0)` is `top`, so skipping the edges changes no state, no output and no
        // sample a later cycle could read. What it buys is the whole of the hook's cost on a frame
        // with no requester — 16 000 bus cycles a frame is not free on a 6 ms budget (#169).
        bool _engaged;

        /// <summary>
        /// "S0 — bus idle; address high-impedance; the previous cycle ends" (§8.2).
        /// S0: the processor has decided on the next cycle and has not asserted `AS`. The window opens
        /// *before* the four assertion records are written, and its falling edge is where a request that
        /// arrives in it is sampled.
        /// </summary>
        internal void CycleBegins()
        {
            _engaged = Current != State.Top || Br || Bgack;
            if (_engaged)
            {
                OpenWindow();
            }
        }

        /// <summary>
        /// "S2 — AS and the data strobes asserted, on the rising edge" (§8.2).
        /// S2: `AS`, the data strobes and `R/W` are driven — the window where a state may change again.
        /// </summary>
        internal void StrobesAsserted()
        {
            if (_engaged)
            {
                AssertStrobes();
            }
        }

        /// <summary>
        /// "S7 — strobes negated, cycle over" (§8.2).
        /// S7: the strobes are negated and the cycle is over. One clock's edges here, so a request the
        /// cycle saw is granted **at the end of the cycle that saw it** (§5.2.2: "the processor asserts
        /// `BG` as soon as possible"), and one that arrived before the cycle keeps the grant already.
        /// </summary>
        internal void CycleEnds()
        {
            if (!_engaged)
            {
                return;
            }

            Bus = Window.Idle;
            Clock();
            _engaged = false;
        }

        /// <summary>
        /// "S1 — address, FC and R/W driven and valid" (§8.2).
        /// The S0/S1 instant **without the machine's guard**: the bench drives the edges itself, and
        /// #163's per-clock drive will open the window the same way.
        /// </summary>
        internal void OpenWindow()
        {
            Bus = Window.Address;
            Sample();
        }

        /// <summary>
        /// "S3–S5 — the CPU waits here; every clock DTACK is late adds a whole clock" (§8.2).
        /// The strobe instant without the guard: `AS` is up and a state may change again.
        /// </summary>
        internal void AssertStrobes() => Bus = Window.Strobe;

        // ---- the transition table (ADR 0019 §4.1, in the print's order) ------------------------
        // **The labels' notation, which is a trap for a reader in a hurry.** `R̄Ā` is both negated,
        // `RĀ` is *R asserted and A negated*, `R̄A` is *R negated and A asserted*, `RA` is both
        // asserted; `X` is the print's don't-care. So "RĀ stay" and "R̄A stay" are two different rows
        // of the same state (bottom has the first, upper-right the second), and reading the bars as
        // decoration swaps them — which only a row-by-row check catches.
        /// <summary>
        /// "finishes the current bus cycle, asserts BG, three-states the bus when BGACK is seen" (§8.4).
        /// The print's transition table, row by row in its own order: each arm is one circle's edges
        /// over `R` and `A`, with `X` as the print's don't-care.
        /// </summary>
        static State Next(State state, bool r, bool a) => state switch
        {
            // top `ḠṪ`: R̄Ā stay · RĀ → left · XA → upper-right
            State.Top when a => State.UpperRight,
            State.Top when r => State.Left,
            State.Top => State.Top,

            // left `GT`: XX → lower-left (grant, no acknowledge yet)
            State.Left => State.LowerLeft,

            // upper-right `ḠT`: R̄Ā → top · R̄A stay · RX → lower-right
            State.UpperRight when r => State.LowerRight,
            State.UpperRight when a => State.UpperRight,
            State.UpperRight => State.Top,

            // lower-right `GT`: XX → bottom (grant settled)
            State.LowerRight => State.Bottom,

            // bottom `GT`: RA stay · RĀ → lower-left (stay granted) · R̄Ā → top (release); R̄A has no edge
            State.Bottom when r && a => State.Bottom,
            State.Bottom when r => State.LowerLeft,
            State.Bottom when a => State.Bottom,
            State.Bottom => State.Top,

            // lower-left `GT`: XA → centre (the acknowledge arrives) · RĀ stay · R̄Ā → top
            State.LowerLeft when a => State.Centre,
            State.LowerLeft when r => State.LowerLeft,
            State.LowerLeft => State.Top,

            // centre `ḠT`: R+A → upper-right (a request while the bus is given up) · R̄A → bottom (the
            // acknowledge is still held) · R̄Ā → top (idle again)
            State.Centre when r && a => State.UpperRight,
            State.Centre when a => State.Bottom,
            State.Centre => State.Top,

            _ => State.Top,
        };

        // ---- the bench's setup, never the machine's -------------------------------------------
        /// <summary>
        /// "Four clock periods, eight states, two per clock" (§8.2).
        /// Puts the machine in a state for one row of <c>check-arbitration</c>. Nothing in the machine
        /// places a state; the bench does, because the table is a table and a test that had to walk the
        /// acquisition path to reach `centre` could not tell a wrong edge from a wrong path.
        /// </summary>
        internal void Place(State state)
        {
            Current = state;
            Bus = Window.Idle;
            _r0 = _r1 = _a0 = _a1 = false;
            Br = false;
            Bgack = false;
        }
    }

    /// <summary>
    /// "finishes the current bus cycle, asserts BG, three-states the bus when BGACK is seen" (§8.4).
    /// The **BUS CONTROL** block (ADR 0019 §4). Internal on purpose: the arbitration is state of the
    /// part, not a member of its surface, and `cpu-surface` must see no change.
    /// </summary>
    internal BusControl Arbitration { get; } = new();
}
