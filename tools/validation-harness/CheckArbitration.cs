// ============================================================================================
// check-arbitration — #162: the core's BUS CONTROL machine, the manual's Figure 5-18(a).
//
// **Every expectation below is transcribed from the design, never taken from the chip.** The
// seventeen transitions are ADR 0019 §4.1's table (itself read off the print), the two rules are
// the manual's own sentences (`M68000 User's Manual` §5.3, Figures 5-17 and 5-21), and the `G`/`T`
// pattern of each state is the ink's: `G` = BG asserted, `T` = the three-state control, the bars
// negating. A row that asked the unit what it would do could not fail.
//
// Rows, by name (the count is in #162's answer):
//   seventeen transitions   (state, R, A) → (state, G, T), one per ADR 0019 §4.1's row, in its order,
//                           each also asserting the pair's G/T output pattern;
//   the S0/S1 hold          a decided cycle whose AS is not asserted takes no state change — the
//                           upper-right → lower-right edge waits for the strobe;
//   the delayed grant       a request made *after* the cycle began but before AS is asserted is
//                           granted on the **second** rising edge, not the first (Figure 5-21);
//   the synchroniser        sampled on the falling edge, valid after the next one (Figure 5-17) —
//                           added after a mutation that collapsed the two stages stayed green on the
//                           table's rows, which present a pair and then step and so cannot see them.
//
// Then the hook, which the table alone cannot witness: the core's own bus cycle runs the window
// (S0/S1 → strobe → release), so an instruction with a request asserted ends its cycle with `BG`
// up, and the same instruction with none ends it with `BG` down and the unit still in `top`. That
// pair is the "inert without a requester" claim in executable form — the corpus and the boot pair
// are the same claim at scale.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Corpus;
using TheST.Machine.Cpu;
using Unit = TheST.Machine.Cpu.M68000.BusControl;

namespace TheST.Harness;

internal static class ArbitrationChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-arbitration — #162: the manual's Figure 5-18(a), seven states and seventeen transitions");
        Console.WriteLine();

        TheTable();
        TheS0S1Hold();
        TheDelayedGrant();
        TheHook();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "arbitration PASS" : $"arbitration FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the seventeen transitions, in the ADR's order ---------------------------------------

    /// <summary>
    /// ADR 0019 §4.1, row for row. The labels are the print's: `R̄Ā` both negated, `RĀ` R asserted and
    /// A negated, `R̄A` R negated and A asserted, `RA` both asserted, `X` don't-care. A row drives the
    /// pair its label names, so "RĀ — stay" and "R̄A — stay" are rows facing opposite ways.
    /// </summary>
    static readonly (string Row, Unit.State From, bool R, bool A, Unit.State To)[] Table =
    [
        ("top, R̄Ā — idle stays idle", Unit.State.Top, false, false, Unit.State.Top),
        ("top, RĀ — a request: grant asserted, the bus still driven", Unit.State.Top, true, false, Unit.State.Left),
        ("top, XA — an acknowledge while idle", Unit.State.Top, false, true, Unit.State.UpperRight),

        ("upper-right, R̄Ā — idle again", Unit.State.UpperRight, false, false, Unit.State.Top),
        ("upper-right, R̄A — stay", Unit.State.UpperRight, false, true, Unit.State.UpperRight),
        ("upper-right, RX — a request: grant", Unit.State.UpperRight, true, true, Unit.State.LowerRight),

        ("lower-right, XX — grant settled", Unit.State.LowerRight, false, false, Unit.State.Bottom),

        ("bottom, RA — stay", Unit.State.Bottom, true, true, Unit.State.Bottom),
        ("bottom, R̄Ā — release", Unit.State.Bottom, false, false, Unit.State.Top),
        ("bottom, RĀ — stay granted", Unit.State.Bottom, true, false, Unit.State.LowerLeft),

        ("left, XX — grant, no acknowledge yet", Unit.State.Left, false, false, Unit.State.LowerLeft),

        ("lower-left, RĀ — stay", Unit.State.LowerLeft, true, false, Unit.State.LowerLeft),
        ("lower-left, R̄Ā — release", Unit.State.LowerLeft, false, false, Unit.State.Top),
        ("lower-left, XA — the acknowledge arrives", Unit.State.LowerLeft, false, true, Unit.State.Centre),

        ("centre, R̄Ā — idle again", Unit.State.Centre, false, false, Unit.State.Top),
        ("centre, R+A — a request while the bus is given up", Unit.State.Centre, true, true, Unit.State.UpperRight),
        ("centre, R̄A — the acknowledge is still held", Unit.State.Centre, false, true, Unit.State.Bottom),
    ];

    static void TheTable()
    {
        Console.WriteLine($"the table — ADR 0019 §4.1: {Table.Length} transitions, each a (state, R, A) → (state, G, T)");

        foreach (var (row, from, r, a, to) in Table)
        {
            var unit = new Unit();
            unit.Place(from);
            unit.Br = r;
            unit.Bgack = a;

            // Figure 5-17: the falling edge samples, the next one makes the input valid, and the rising
            // edge after it takes the state change.
            unit.Sample();
            unit.Sample();
            unit.Decide();

            var (grant, threeState) = Outputs(to);
            Check(unit.Current == to && unit.Grant == grant && unit.ThreeState == threeState,
                row,
                $"{Name(from)} → {Name(unit.Current)}, G={unit.Grant} T={unit.ThreeState}"
                + $" (the print's {Name(to)}, G={grant} T={threeState})");
        }

        Console.WriteLine();
    }

    // ---- 2. no state change while the bus is in S0 or S1 ---------------------------------------

    static void TheS0S1Hold()
    {
        Console.WriteLine("the holds — §5.3's two sentences, which the table's rows cannot carry");

        var unit = new Unit();
        unit.Place(Unit.State.UpperRight);
        unit.Br = true;
        unit.Bgack = true;          // RX, the edge that leaves upper-right for lower-right

        unit.OpenWindow();         // S0: the cycle is decided, AS is not asserted, the input is sampled
        unit.Sample();              // one clock later the input is valid
        unit.Decide();              // the rising edge inside S0/S1: no state change

        Check(unit.Current == Unit.State.UpperRight,
            "S0/S1 hold — a decided cycle whose AS is not asserted takes no state change",
            $"{Name(Unit.State.UpperRight)} → {Name(unit.Current)} (RX ready, held)");

        unit.AssertStrobes();     // S2: AS up, the window closes
        unit.Decide();

        Check(unit.Current == Unit.State.LowerRight,
            "S0/S1 hold — the same edge is taken on the first rising edge after AS",
            $"{Name(Unit.State.UpperRight)} → {Name(unit.Current)}");

        // Figure 5-17, which no table row can see: the rows present a pair and then step, so a
        // one-stage synchroniser passes every one of them. Measured here instead — sampled on the
        // falling edge, valid after the **next** falling edge, "a maximum of one cycle of the system
        // clock" (§5.3). A mutation that collapses the two stages stayed green until this row existed.
        var sync = new Unit();
        sync.Place(Unit.State.Top);
        sync.Br = true;
        sync.Sample();
        Check(!sync.R,
            "the synchroniser — an input sampled at a falling edge is not valid yet",
            $"R={sync.R} after the first falling edge");
        sync.Sample();
        Check(sync.R,
            "the synchroniser — the next falling edge makes it valid (Figure 5-17)",
            $"R={sync.R} after the second");

        Console.WriteLine();
    }

    // ---- 3. the decided-but-AS-not-asserted delay ---------------------------------------------

    static void TheDelayedGrant()
    {
        var unit = new Unit();
        unit.Place(Unit.State.Top);
        unit.OpenWindow();         // the cycle is already decided; the request arrives after this edge
        unit.Br = true;
        unit.Sample();              // the request's own falling edge, and the one that makes it valid
        unit.Sample();
        unit.Decide();              // the first rising edge: G stays negated (Figure 5-21's delay)

        Check(unit.Current == Unit.State.Top && !unit.Grant,
            "the delayed grant — a request made in S0/S1 does not assert G on the next rising edge",
            $"{Name(unit.Current)}, G={unit.Grant}");

        unit.AssertStrobes();     // AS is asserted, "to indicate to external devices that a cycle is in progress"
        unit.Decide();              // the second rising edge: G rises

        Check(unit.Current == Unit.State.Left && unit.Grant,
            "the delayed grant — G is asserted on the second rising edge following the request",
            $"{Name(unit.Current)}, G={unit.Grant}");

        Console.WriteLine();
    }

    // ---- 4. the hook: the core's own cycle runs the window -------------------------------------

    static void TheHook()
    {
        Console.WriteLine("the hook — a bus cycle opens S0/S1, asserts the strobes, and grants at its end");

        GrantRun observed = RunOneInstruction(request: false);
        Check(observed.Completed && observed.BusCycles > 0,
            "inert — a MOVE completing its bus cycles with no requester",
            $"{observed.BusCycles} bus cycle(s), the instruction finished");
        Check(!observed.Granted && observed.Cpu.Arbitration.OwnsBus,
            "inert — with no requester BG stays negated and the unit stays in top",
            $"BG ever={observed.Granted}, state={Name(observed.Cpu.Arbitration.Current)}");

        GrantRun asked = RunOneInstruction(request: true);
        Check(asked.Completed && asked.BusCycles == observed.BusCycles,
            "the grant — the same instruction, the same bus cycles, with BR held",
            $"{asked.BusCycles} bus cycles against {observed.BusCycles} with no request");
        Check(asked.Granted && asked.ThreeStated,
            "the grant — G is asserted at the end of the cycle that saw the request, and T three-states the pins",
            $"the acknowledge arrived with BG up, T asserted, FC0={asked.Fc0} FC2={asked.Fc2} R/W={asked.Rw}");
        Check(asked.Released,
            "the release — the acknowledge's fall puts the part back in top and the grant with it",
            $"BGACL released, state={Name(asked.Cpu.Arbitration.Current)}, OwnsBus={asked.Cpu.Arbitration.OwnsBus}");

        // the predicate #163's wait asks before it lets a cycle begin
        var away = new Unit();
        away.Place(Unit.State.UpperRight);
        away.Bgack = true;
        away.Sample();
        away.Sample();
        Check(!away.OwnsBus && away.A,
            "the predicate — a synchronised A in upper-right leaves the part not owning the bus",
            $"state={Name(away.Current)}, A={away.A}, OwnsBus={away.OwnsBus}");

        Console.WriteLine();
    }

    /// <summary>One run's verdict, and what the bench saw while the bus was out.</summary>
    record struct GrantRun(bool Completed, M68000 Cpu, long BusCycles, bool Granted, bool ThreeStated, bool Fc0, bool Fc2, bool Rw, bool Released);

    /// <summary>
    /// One instruction through the corpus seam: a long immediate to an absolute address, so the step
    /// issues its extension-word read and its store. The request's level is the only thing that differs
    /// between the two runs; the bench plays the second master when the grant comes.
    /// </summary>
    static GrantRun RunOneInstruction(bool request)
    {
        var engine = new Engine();
        var bus = new SingleStepBus(engine, 1);

        // the grant chain the part is wired to (#163): a request is the *net's* level, not the unit's
        // input — the unit's inputs are sampled off the wires at every cycle, so a bench that wrote
        // `Arbitration.Br` directly would be writing a field the machine overwrites.
        const int ScuDriver = 11;   // the System Control Unit's slot in the acknowledge net's resolver
        var grant = new BusGrant(engine, scuId: ScuDriver, blitterId: TheST.Machine.Machine.BlitterId);
        var cpu = new M68000(engine, 2, grant);
        engine.Add(bus);
        engine.Add(cpu);
        bus.Launch();

        // MOVE.W #$1234,$002000 — 31FC 1234 2000; the seam hands over the opcode and the word behind it
        bus.PokeWord(0x1000, 0x31FC);
        bus.PokeWord(0x1002, 0x1234);
        bus.PokeWord(0x1004, 0x2000);

        M68000.SingleStep.Load(cpu, new M68000.SingleStepState(
            new uint[8], new uint[8], 0, 0, 0x2700, 0x1000, 0x31FC, 0x1234));

        if (request)
        {
            grant.Br.Drive(TheST.Machine.Machine.BlitterId, bus, 0, asserted: true);
        }

        long before = cpu.Emulator.BusCycles;
        SimTask step = M68000.SingleStep.StepAsync(cpu);
        int guard = 0;
        bool granted = false;
        bool threeStated = false;
        bool fc0 = true, fc2 = true, rw = true;
        bool released = false;

        while (!step.IsCompleted)
        {
            engine.Run(long.MaxValue);
            if (step.IsCompleted)
            {
                break;
            }

            // The second master's half of the exchange (#163): a grant is acknowledged, the transfer
            // runs, and the bus goes back — the acknowledge falls, and so does the request that was
            // standing. A bench that left the request up would be asking to be granted again, which
            // is exactly what the part does, and the loop would be measuring the question.
            if (request && grant.Bg.Level && !grant.Bgack.Level)
            {
                // what the part looks like while the bus is out: the grant up, the pins three-stated
                granted = cpu.Pads.BG;
                threeStated = cpu.Arbitration.ThreeState;
                fc0 = cpu.Pads.FC0;
                fc2 = cpu.Pads.FC2;
                rw = cpu.Pads.RW;

                long at = Math.Max(engine.MachineTime, bus.Clock);
                grant.Bgack.Drive(ScuDriver, bus, at, asserted: true);
                engine.Run(long.MaxValue);

                long back = Math.Max(engine.MachineTime, bus.Clock);
                grant.Br.Drive(TheST.Machine.Machine.BlitterId, bus, back, asserted: false);
                grant.Bgack.Drive(ScuDriver, bus, back, asserted: false);
                engine.Run(long.MaxValue);
                released = cpu.Arbitration.OwnsBus && !grant.Bgack.Level;
                continue;
            }

            if (engine.QueueCount == 0 || ++guard > 10_000)
            {
                return new GrantRun(false, cpu, cpu.Emulator.BusCycles - before, granted, threeStated, fc0, fc2, rw, released);
            }
        }

        step.GetAwaiter().GetResult();
        return new GrantRun(true, cpu, cpu.Emulator.BusCycles - before, granted, threeStated, fc0, fc2, rw, released);
    }

    // ---- the print's own G/T per state, and the states' names ----------------------------------

    /// <summary>The `G`/`T` pattern each circle carries (ADR 0019 §4.1's second column).</summary>
    static (bool G, bool T) Outputs(Unit.State state) => state switch
    {
        Unit.State.Top => (false, false),                                    // ḠṪ
        Unit.State.UpperRight or Unit.State.Centre => (false, true),         // ḠT
        _ => (true, true),                                                   // GT
    };

    /// <summary>
    /// The states are the seven circles of Figure 5-18(a) and the print leaves them unnumbered; the
    /// names here are the ones ADR 0019 §4.1 uses, which are positions on the plate.
    /// </summary>
    static string Name(Unit.State state) => state switch
    {
        Unit.State.Top => "top",
        Unit.State.Left => "left",
        Unit.State.UpperRight => "upper-right",
        Unit.State.LowerRight => "lower-right",
        Unit.State.Bottom => "bottom",
        Unit.State.LowerLeft => "lower-left",
        _ => "centre",
    };

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
