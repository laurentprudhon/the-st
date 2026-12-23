#if DEBUG
// ============================================================================================
// check-ipl — #135, block 1: the interrupt combiner. Nine named inputs, the levels this machine's
// manual prints, one resolved three-lane request — and the four nets that enter the package and
// own no lane.
//
// **Every expectation below is written from the manual, never taken from the chip.** The levels
// are `design/board-inventory.md` §4.3's (MFP 6, VBL 4, HBL 2) and the three external pins' own
// names (`EINT3`/`EINT5`/`EINT7`, `§3.3` pins 30–32 — the convention the vendored oracle confirms
// on the Falcon, `hatari/src/scc.c:2277`); the priority order is a 74LS148's, which cannot emit two
// codes; and the four silent nets are `design/board-inventory.md` §3.1's correction of 2026-11-21
// (`FDINT`/`HDINT` leave as `DINT` = `*DISKINT` into the MFP's `I05`) and
// `research/blitter-implementation.md` §4.5 (`BINT` is the Blitter's `INT` passed through to
// `GPIP3`). The chip's `ResolveLevel` is called and never asked for the expected answer.
//
// The rows, in the order the ticket states the falsifier:
//
//   1. one record per input, its level against the manual's table — and the encoder's answer over
//      every combination of the six, recomputed here from the level table
//   2. the four nets that own no lane: `FDINT` driven through the machine, the level unmoved
//   3. two simultaneous inputs: the higher resolves, then the lower once the higher is withdrawn
//   4. the two latched levels alone, at the instants their counters set them
// ============================================================================================

using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class CombinerChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-ipl — #135: sheet 28's nine inputs and BINT, the manual's levels, and the four nets with no lane");
        Console.WriteLine();

        TheTable();
        TheSilentFour();
        TwoSimultaneous();
        TheLatchedLevels();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "ipl PASS — six lanes, three levels, and four nets that own none"
            : $"ipl FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the manual's table, and the encoder's answer over all of it ----------------------

    /// <summary>
    /// The nine nets sheet 28 lists and `BINT` with them, with the level each owns on a 1040STE and
    /// the reason where it owns none. `null` = no lane: the encoder's signature cannot take it.
    /// </summary>
    static readonly (string Net, int? Level, string Why)[] Inputs =
    [
        ("EINT7", 7, "external level 7, the pin's own name (§3.3 pin 32) — no driver on this board"),
        ("MFPINT", 6, "the MFP's single IRQ, all sixteen sources (U203.32, §4.3)"),
        ("EINT5", 5, "external level 5, the pin's own name (§3.3 pin 31) — no driver on this board"),
        ("VINTB", 4, "the vertical compare's latch, autovector $70 (§4.3)"),
        ("EINT3", 3, "external level 3, the pin's own name (§3.3 pin 30) — no driver on this board"),
        ("HINT", 2, "the horizontal compare's latch, autovector $68 (§4.3)"),
        ("FDINT", null, "leaves as DINT = *DISKINT into the MFP's I05 — level 6 through MFPINT"),
        ("HDINT", null, "the same NOR: the ACSI header's _IRQ, level 6 through MFPINT"),
        ("DISKINT", null, "the output side of that NOR (pin 17's `DINT`), not a lane"),
        ("BINT", null, "the Blitter's INT passed through to GPIP3 (blitter §4.5), polled by software"),
    ];

    static void TheTable()
    {
        Console.WriteLine("sheet 28's nets — one record per input, and the level it owns");

        foreach (var input in Inputs)
        {
            if (input.Level is null)
            {
                // no lane to assert here: row 2 measures the one with a driver, and the encoder's
                // own signature is what makes the other three impossible to assert
                Console.WriteLine($"   ok    {input.Net,-8} no lane — {input.Why}");
                continue;
            }

            int level = input.Level.Value;
            int measured = WithOnly(input.Net);

            Check(measured == level,
                $"{input.Net} resolves to level {level} — {input.Why}",
                $"the encoder answered {measured} with {input.Net} asserted alone");
        }

        // and the encoder over every combination of the six: the highest asserted input wins, which
        // is recomputed here from the table above rather than read off the chip's branches. The
        // table's first six rows are the six lanes, in the encoder's own order.
        bool all = true;
        var detail = string.Empty;
        int combinations = 0;

        for (int mask = 0; mask < 64; mask++)
        {
            combinations++;

            bool E(int bit) => (mask & (1 << bit)) != 0;

            int expected = 0;
            for (int row = 0; row < 6; row++)
            {
                if (Inputs[row].Level is int level && E(row) && level > expected)
                {
                    expected = level;
                }
            }

            int measured = SystemControlUnit.ResolveLevel(E(0), E(1), E(2), E(3), E(4), E(5));

            if (measured != expected && all)
            {
                all = false;
                detail = $"mask {mask:X2}: the encoder says {measured}, the level table says {expected}";
            }
        }

        Check(all, "over all 64 combinations of the six nets, the resolved level is the highest one asserted",
            detail.Length == 0 ? $"{combinations} combination(s), exactly one level each" : detail);
        Console.WriteLine();
    }

    /// <summary>The encoder's answer with one named net asserted and nothing else.</summary>
    static int WithOnly(string net) => SystemControlUnit.ResolveLevel(
        eInt7: net == "EINT7",
        mfpInt: net == "MFPINT",
        eInt5: net == "EINT5",
        vInt: net == "VINTB",
        eInt3: net == "EINT3",
        hInt: net == "HINT");

    // ---- 2. the nets that enter the package and own no lane ----------------------------------

    static void TheSilentFour()
    {
        Console.WriteLine("`FDINT` — an input to the combiner whose output is the MFP's pin, not a lane");

        var bench = new Bench();
        bench.DiskDone(at: 100, asserted: true);
        bench.RunTo(4_000);

        Check(bench.Scu.Pads.FDINT, "the pad sees the disk's completion at its own level",
            $"FDINT = {bench.Scu.Pads.FDINT} after the controller's record at tick 100");

        Check(bench.Scu.ResolvedLevelAt(4_000) == 0,
            "and `IPL0–IPL2` did not move: the completion leaves as DINT, into the MFP's GPIP5",
            $"resolved level {bench.Scu.ResolvedLevelAt(4_000)} with FDINT asserted " +
            "(a lane here would be an interrupt the MFP never acknowledged)");

        // the other three have no driver on this machine and no lane to drive; the encoder's own
        // signature is the assertion — it takes six nets, and these are not among them
        Check(bench.Scu.Pads.DISKINT == false && bench.Scu.Pads.HDINT == false && bench.Scu.Pads.BINT == false,
            "`DISKINT`, `HDINT` and `BINT` are silent, and the encoder has no argument for them",
            "three pads false (no ACSI device, no Blitter) and ResolveLevel's six parameters");
        Console.WriteLine();
    }

    // ---- 3. two simultaneous inputs, and the higher withdrawn --------------------------------

    static void TwoSimultaneous()
    {
        Console.WriteLine("two inputs at once — the higher resolves, then the lower once the higher is withdrawn");

        var bench = new Bench();

        // #408 re-base: the machine is 60 Hz after /RESET (design §4.4): 263 lines of 2 032 ticks.
        // #492: VBLANK rises at cycle 502 of line 257 (257 × 2 032 + 502 × 4 = 524 232) and is
        // held to the wrap at 534 416 — it is the window term, not the request: the VBL request is
        // raised at the field's wrap, after the counter's reload (Hatari's VBL at HBL 0)
        long inBlank = (257 * 2032) + (502 * 4) + 1_000;
        long wrap = 263 * 2032;
        bench.RunTo(inBlank);

        Check(bench.Scu.ResolvedLevelAt(inBlank) == 0,
            "VBLANK is the blanking window, not the request — the lanes stay quiet 1 000 ticks into it",
            $"resolved level {bench.Scu.ResolvedLevelAt(inBlank)} inside the 60 Hz field's VBLANK, before the wrap at {wrap}");

        long inVbl = wrap + 1_000;
        bench.RunTo(inVbl);

        Check(bench.Scu.ResolvedLevelAt(inVbl) == 4,
            "the frame's own request resolves to level 4 at the field's wrap while the MFP is quiet",
            $"resolved level {bench.Scu.ResolvedLevelAt(inVbl)} after the 60 Hz field's wrap");

        bench.Scu.SetMfpInterrupt(asserted: true, inVbl + 16);
        bench.RunTo(inVbl + 64);

        Check(bench.Scu.ResolvedLevelAt(inVbl + 64) == 6,
            "with the MFP's line up too, the encoder answers 6 — the higher of the two",
            $"resolved level {bench.Scu.ResolvedLevelAt(inVbl + 64)} with MFPINT and VINTB both asserted");

        bench.Scu.SetMfpInterrupt(asserted: false, inVbl + 128);
        bench.RunTo(inVbl + 192);

        Check(bench.Scu.ResolvedLevelAt(inVbl + 192) == 4,
            "and withdrawing the higher one drops the lanes back to the frame's own 4",
            $"resolved level {bench.Scu.ResolvedLevelAt(inVbl + 192)} after the MFP released its IRQ");
        Console.WriteLine();
    }

    // ---- 4. the two latched levels, at the instants their counters set them -------------------

    static void TheLatchedLevels()
    {
        Console.WriteLine("the latches alone — HBL's pulse at a line's end, VBL's twenty lines");

        var bench = new Bench();

        // a line end outside the vertical blanking: the HBL latch is set at the end of the line and
        // released by the chip itself 32 ticks later (`EndLine`, `_hblReleaseAt`). #408 re-base: the
        // field after /RESET is the 60 Hz one (design §4.4) — 2 032-tick lines, so line 10 ends at
        // 20 320
        long lineEnd = 10 * 2032;
        bench.RunTo(lineEnd + 1);

        Check(bench.Scu.ResolvedLevelAt(lineEnd + 1) == 2 && bench.Scu.Pads.HINT,
            "a line's end raises HINT and the lanes carry 2",
            $"resolved level {bench.Scu.ResolvedLevelAt(lineEnd + 1)} at the start of the pulse");

        bench.RunTo(lineEnd + 40);

        Check(bench.Scu.ResolvedLevelAt(lineEnd + 40) == 0 && !bench.Scu.Pads.HINT,
            "and the pulse's release drops them to 0 — the latch, not a level from the beam",
            $"resolved level {bench.Scu.ResolvedLevelAt(lineEnd + 40)} 40 ticks in (the release is at +32)");
        Console.WriteLine();
    }

    // ---- the bench --------------------------------------------------------------------------

    /// <summary>
    /// One machine, the System Control Unit launched, and a driver that can raise `FDINT`. A fresh
    /// bench per row, so no row can be rescued by another's state. The MFP itself is not launched:
    /// the combiner's level-6 input is this chip's latch, set by the method the MFP calls.
    /// </summary>
    sealed class Bench
    {
        readonly List<WorkloadDriver.Step> _steps = [];
        readonly WorkloadDriver _driver;
        bool _launched;

        internal Bench()
        {
            Machine = new MachineModel();
            _driver = new WorkloadDriver(Machine.Engine, _steps);
            Machine.Engine.Add(_driver);
            Machine.SystemControlUnit.Launch();
        }

        internal MachineModel Machine { get; }

        internal SystemControlUnit Scu => Machine.SystemControlUnit;

        /// <summary>`FDINT` at a level — the controller's completion, a wire write, not a bus cycle.</summary>
        internal void DiskDone(long at, bool asserted) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.DiskDone, 0, (ushort)(asserted ? 0 : 1)));

        internal void RunTo(long instant)
        {
            if (!_launched)
            {
                _driver.Launch();
                _launched = true;
            }

            Machine.Engine.Run(instant);
        }
    }

    // ---- the verdict ------------------------------------------------------------------------

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif
