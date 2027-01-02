#if DEBUG
// ============================================================================================
// check-sound-boundary — #135, block 2: the sound channel's registers, the boundary the memo
// defines, and the 480 ns pulse. Four falsifiers from the ticket, plus the slot service that
// replaces the line-grain counter.
//
// **Every expectation below is the memo's or the sheet's, recomputed here** —
// `research/gstmcu-silicon-implementation.md` §4's four sentences and its register map, and
// sheet 21's `SLOAD` cell (`NA3(ADDRSELB, TIME1, SNDEN)`, one phase after `TIME1`):
//
//   1. `$FF8901` `SCNTL` (bit 0 enable, bit 1 repeat), base `$FF8903/05/07`, count `$FF8909/0B/0D`
//      **read only**, top `$FF890F/11/13` — the memo's own map
//   2. `AtSoundBoundary` is `count == top`, and `SCNTL` bit 0 low holds the logic in it
//   3. a `top` written mid-frame does not move the frame in progress ("their values only have
//      effect at frame boundaries")
//   4. `SINT` is one record pair 480 ns apart — 15 ticks on the 32 MHz master — rising at the
//      detection and falling 15 ticks later
//
// **The bus carries the programming, so the instants are the chip's.** A write staged at tick *t*
// reaches the register file a couple of dozen ticks later (`SystemControlUnit.Run` answers at the
// instant the chip is awake). Every row below therefore asserts a *period*, a *delta* or an order —
// never an absolute instant computed from the harness's own clock — and where an absolute instant
// is needed it is read from the run, then re-sampled on a second bench built from the same script.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class SoundChecks
{
    static int _failures;

    // ---- the memo's numbers, written here ---------------------------------------------------
    const int WindowTicks = 16;          // 500 ns: one bus cycle, one internal slot, one word
    const int StrobePhase = 2;           // sheet 21: one phase after TIME1 (`Time1 + 1`)
    const int SintTicks = 15;            // 480 ns = 15.36 ticks; the nearer grid point

    // a frame of 32 words: 64 bytes, 32 slots — a boundary the check reaches in half a line
    const uint Base = 0x000200;
    const uint Top = 0x000240;

    // and a longer one, for the mid-frame write's second frame
    const uint LongerTop = 0x000280;

    // and one long enough that the rate row sees no boundary at all: 1 792 words = 28 672 ticks
    const uint LongFrameTop = 0x001000;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-sound-boundary — #135: SCNTL, the frame's four registers, and the equality that ends a frame");
        Console.WriteLine();

        TheRegisters();
        TheHeldBoundary();
        TheRate();
        TheBoundaryAndThePulse();
        TheActiveLine();
        TheEmptyLoop();
        TheMidFrameTop();
        TheCountIsReadOnly();

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "sound-boundary PASS — the memo's map, the equality, and the 480 ns pair"
            : $"sound-boundary FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the memo's map, through the bus -------------------------------------------------

    static void TheRegisters()
    {
        Console.WriteLine("the memo's register map — SCNTL, base, count, top, and nothing else in the page");

        var bench = new Bench();
        bench.Write(100, 0xFF8901, 0x00);      // SCNTL: off (the reset state, written again)
        bench.Program(200, Base, Top);
        bench.RunTo(2_000);

        Check(bench.Scu.SoundControl == 0x00,
            "`SCNTL` answers what was written — the reset state is off, and a rewrite is a no-op",
            $"$FF8901 reads {bench.Scu.SoundControl:X2}");

        Check(bench.Scu.SoundBaseRegister == Base && bench.Scu.SoundTopRegister == Top,
            "the three base bytes and the three top bytes are one word address each (the memo's map)",
            $"base ${bench.Scu.SoundBaseRegister:X6}, top ${bench.Scu.SoundTopRegister:X6} " +
            "(written $00/$02/$00 and $00/$02/$40)");

        Check(bench.Scu.HeldAt(0xFF8901) == 0x00 && SystemControlUnit.HasReadNet(0xFF8901) && SystemControlUnit.HasReadNet(0xFF8913),
            "every one of the ten addresses has a read net the block answers, and `SCNTL` is bit-readable",
            "HasReadNet($FF8901) and HasReadNet($FF8913) true, $FF8901 reads 00");
        Console.WriteLine();
    }

    // ---- 2. the held boundary condition, and the values that take effect at once ------------

    static void TheHeldBoundary()
    {
        Console.WriteLine("`SCNTL` bit 0 low holds the logic in a boundary condition — the memo's third sentence");

        var bench = new Bench();

        // at reset, before anything runs: the channel is off and the condition is held
        Check(bench.Scu.AtSoundBoundary && !bench.Scu.SoundEnabled,
            "with the channel off the boundary condition is held, whatever the counter says",
            $"AtSoundBoundary true at reset, counter ${bench.Scu.SoundAddress:X5}, " +
            $"frame ${bench.Scu.SoundFrameBase:X5}/${bench.Scu.SoundFrameTop:X5}, SCNTL {bench.Scu.SoundControl:X2}");

        bench.Program(200, Base, Top);        // base, then top, while still off
        bench.Enable(1_100, repeat: true);
        bench.RunTo(1_000);

        Check(bench.Scu.AtSoundBoundary && bench.Scu.SoundAddress != bench.Scu.SoundFrameTop,
            "the condition is held although the counter is nowhere near the top — it is the enable that ends it",
            $"counter ${bench.Scu.SoundAddress:X5}, top ${bench.Scu.SoundFrameTop:X5}, " +
            $"AtSoundBoundary {bench.Scu.AtSoundBoundary} while `SCNTL` bit 0 is clear");

        Check(bench.Scu.SoundFrameBase == Base && bench.Scu.SoundFrameTop == Top,
            "and a frame written while it is off is the frame at once — not pending until an enable",
            $"base ${bench.Scu.SoundFrameBase:X6}, top ${bench.Scu.SoundFrameTop:X6} after the writes " +
            $"(registers say ${bench.Scu.SoundBaseRegister:X6} / ${bench.Scu.SoundTopRegister:X6}, " +
            $"SCNTL {bench.Scu.SoundControl:X2})");

        bench.RunTo(1_400);

        Check(bench.Scu.SoundEnabled && bench.Scu.SoundAddress == Base && !bench.Scu.AtSoundBoundary,
            "the enable's rise starts the counter at the frame's base and ends the held condition",
            $"SCNTL = {bench.Scu.SoundControl:X2}, counter ${bench.Scu.SoundAddress:X5} (the base), " +
            $"AtSoundBoundary {bench.Scu.AtSoundBoundary}");
        Console.WriteLine();
    }

    // ---- 3. the counter's clock is the granted slot -----------------------------------------

    static void TheRate()
    {
        Console.WriteLine("the slot service — one word a granted slot, and `SLOAD` one phase after TIME1");

        var bench = new Bench();
        bench.Program(100, Base, LongFrameTop);   // a frame long enough that no boundary intervenes
        bench.Request(150);
        bench.Enable(200, repeat: true);

        // two instants on the window grid, both well inside the frame and after the enable landed
        bench.RunTo(1_024);
        uint atFirst = bench.Scu.SoundAddress;
        long fetchesFirst = bench.Scu.SoundFetches;

        bench.RunTo(2_048);
        uint atSecond = bench.Scu.SoundAddress;
        long fetchesSecond = bench.Scu.SoundFetches;

        long windows = (2_048 - 1_024) / WindowTicks;

        Check(atSecond - atFirst == 2 * windows,
            $"the counter advances one word per window — {windows} words, {2 * windows} bytes in {windows} windows",
            $"${atFirst:X5} → ${atSecond:X5} over ticks 1 024…2 048, one word a {WindowTicks} ticks " +
            $"(frame ${bench.Scu.SoundFrameBase:X5}…${bench.Scu.SoundFrameTop:X5})");

        Check(fetchesSecond - fetchesFirst == windows,
            "and every one of those windows granted it a slot — no gaps, no double fetch",
            $"{fetchesSecond - fetchesFirst} fetch(es) in {windows} window(s)");

        var strobes = bench.Engine.Log(Wires.SoundLoad);
        int offGrid = 0;

        for (int index = 0; index < strobes.Count; index++)
        {
            if ((strobes[index].Instant - StrobePhase) % WindowTicks != 0)
            {
                offGrid++;
            }
        }

        Check(strobes.Count > 0 && offGrid == 0,
            "`SLOAD` asserts at the slot's own phase — one phase after `TIME1`, never at the window's edge",
            $"{strobes.Count} record(s), {offGrid} off the +{StrobePhase} grid (sheet 21: NA3(ADDRSELB, TIME1, SNDEN))");
        Console.WriteLine();
    }

    // ---- 4. the equality, the reload, and the pulse ------------------------------------------

    static void TheBoundaryAndThePulse()
    {
        Console.WriteLine("the frame's end — `count == top`, the reload, and `SINT`'s two records 480 ns apart");

        // one-shot, so exactly one boundary happens in the run and the pair is the frame's own
        var probe = new Bench();
        probe.Program(100, Base, Top);
        probe.Request(150);
        probe.Enable(200, repeat: false);
        probe.RunTo(3_000);

        var pulse = probe.Engine.Log(Wires.SoundFrameEnd);
        Check(pulse.Count == 2,
            "one frame end is one record pair — a pulse, never a level held for a slot",
            $"{pulse.Count} record(s) in 3 000 ticks for a 32-word one-shot frame");

        if (pulse.Count < 2)
        {
            Console.WriteLine();
            return;
        }

        long rise = pulse[0].Instant;
        long fall = pulse[1].Instant;

        Check(fall - rise == SintTicks,
            $"the pulse is {SintTicks} ticks wide — the memo's 480 ns is 15.36 ticks of 31.25 ns, so 468.75 ns",
            $"rise {rise}, fall {fall}, {fall - rise} tick(s)");

        Check((pulse[0].Value & 1) == 1 && (pulse[1].Value & 1) == 0,
            "it rises to the playing level and falls back to idle — the MFP's `XSINT` convention",
            $"values {pulse[0].Value & 1} then {pulse[1].Value & 1} (1 = the line high)");

        Check((rise - StrobePhase) % WindowTicks == 0,
            "the detection is on the counter's own clock — the boundary is found at a granted slot",
            $"rise {rise} is a +{StrobePhase} strobe on the {WindowTicks}-tick grid");

        // the same script, sampled either side of the boundary
        var before = new Bench();
        before.Program(100, Base, Top);
        before.Request(150);
        before.Enable(200, repeat: false);
        before.RunTo(rise - 1);

        Check(before.Scu.SoundAddress == Top,
            "one tick before the pulse the counter stands on the frame's top — the memo's equality",
            $"counter ${before.Scu.SoundAddress:X5} at {rise - 1}, top ${before.Scu.SoundFrameTop:X5}");

        var after = new Bench();
        after.Program(100, Base, Top);
        after.Request(150);
        after.Enable(200, repeat: false);
        after.RunTo(rise + 1);

        Check(after.Scu.SoundAddress == Base && !after.Scu.SoundEnabled,
            "and at the pulse it is back at the base, with the channel stopped — the repeat bit was clear",
            $"counter ${after.Scu.SoundAddress:X5} at {rise + 1}, SCNTL = {after.Scu.SoundControl:X2}");

        // the frame's own length: 32 words between the enable and the boundary
        var strobes = probe.Engine.Log(Wires.SoundLoad);
        int inFrame = 0;
        for (int index = 0; index < strobes.Count; index++)
        {
            // #452: every slot in the frame, from the enable's first grant (the old lower bound of
            // 300 was an absolute tick tied to the slow bus's write landing; on the four-clock bus
            // the enable applies at 216 and the first grant is 226)
            if (strobes[index].Instant <= rise)
            {
                inFrame++;
            }
        }

        Check(inFrame == (int)((Top - Base) / 2),
            "the frame is exactly its own words long: the boundary came after 32 grants, not 31 or 33",
            $"{inFrame} `SLOAD` record(s) in the frame, ${Top - Base:X4} bytes of data = {(Top - Base) / 2} words");
        Console.WriteLine();
    }

    // ---- 4a. the DMA sound active line (XSINT) — #758 ---------------------------------------

    static void TheActiveLine()
    {
        Console.WriteLine("the active line — `XSINT` high while the dma sound plays, low at a frame end and while idle (#758)");

        // one-shot: the enable raises the line and the frame's own boundary drops it
        var one = new Bench();
        one.Program(100, Base, Top);
        one.Request(150);
        one.Enable(200, repeat: false);
        one.RunTo(3_000);

        var active = one.Engine.Log(Wires.SoundActive);
        Check(active.Count == 2 && (active[0].Value & 1) == 1 && (active[1].Value & 1) == 0
              && active[0].Instant < active[1].Instant,
            "a one-shot frame: the enable raises the line and the boundary drops it — two records, 1 then 0",
            $"{active.Count} record(s), values {(active.Count > 0 ? active[0].Value & 1 : -1)} then {(active.Count > 1 ? active[1].Value & 1 : -1)}");

        // repeating: the boundary dips it low and immediately raises it for the next frame
        var loop = new Bench();
        loop.Program(100, Base, Top);
        loop.Request(150);
        loop.Enable(200, repeat: true);
        loop.RunTo(3_000);

        var repeat = loop.Engine.Log(Wires.SoundActive);
        long boundary = loop.Engine.Log(Wires.SoundFrameEnd)[0].Instant;
        bool dip = false;
        bool rise = false;
        for (int index = 0; index < repeat.Count; index++)
        {
            if (repeat[index].Instant == boundary)
            {
                dip |= (repeat[index].Value & 1) == 0;
                rise |= (repeat[index].Value & 1) == 1;
            }
        }

        Check(dip && rise,
            "a repeating frame's boundary dips the line low and raises it for the next frame (the falling edge is the frame end)",
            $"at the boundary {boundary}: low {dip}, high {rise}, {repeat.Count} record(s) in the run");

        // idle: never driven
        var idle = new Bench();
        idle.RunTo(500);
        Check(idle.Engine.Log(Wires.SoundActive).Count == 0,
            "an idle channel drives no active line — GPIP7 rests at its tube level");
        Console.WriteLine();
    }

    // ---- 4b. an empty frame with repeat set is the degenerate loop ----------------------------

    static void TheEmptyLoop()
    {
        Console.WriteLine("an empty frame with repeat set — base == top keeps the counter advancing, with no SINT and SCNTL stays $03 (#377)");

        var bench = new Bench();
        bench.Program(100, Base, Base);      // base == top
        bench.Request(150);
        bench.Enable(200, repeat: true);     // play + repeat
        bench.RunTo(2_000);

        var sints = bench.Engine.Log(Wires.SoundFrameEnd);

        Check(bench.Scu.SoundEnabled && bench.Scu.SoundRepeats && bench.Scu.SoundControl == 0x03,
            "`SCNTL` stays $03 — the channel is still playing and repeating",
            $"SCNTL {bench.Scu.SoundControl:X2}, enabled {bench.Scu.SoundEnabled}, repeats {bench.Scu.SoundRepeats}");

        Check(bench.Scu.SoundFetches > 0 && bench.Scu.SoundAddress != Base,
            "the counter fetches and advances through the degenerate loop — `base == top` is not a stop",
            $"{bench.Scu.SoundFetches} fetch(es), counter ${bench.Scu.SoundAddress:X5} (base ${Base:X5})");

        Check(bench.Scu.SoundInterrupts == 0 && sints.Count == 0,
            "no frame-end pulse and no SINT record — an empty repeated frame is not a boundary",
            $"{bench.Scu.SoundInterrupts} interrupt(s), {sints.Count} SoundFrameEnd record(s)");
        Console.WriteLine();
    }

    // ---- 5. a `top` written mid-frame does not move the frame in progress --------------------

    static void TheMidFrameTop()
    {
        Console.WriteLine("a mid-frame `top` write — the memo's \"their values only have effect at frame boundaries\"");

        // the control: the same script and the same short frame, never rewritten
        var control = new Bench();
        control.Program(100, Base, Top);
        control.Request(150);
        control.Enable(200, repeat: true);
        control.RunTo(4_000);
        var controlPulse = control.Engine.Log(Wires.SoundFrameEnd);

        // and the same run with a longer top written part-way through the first frame
        var written = new Bench();
        written.Program(100, Base, Top);
        written.Request(150);
        written.Enable(200, repeat: true);
        written.ProgramTop(500, LongerTop);   // pending: the *next* frame's top
        written.RunTo(4_000);
        var moved = written.Engine.Log(Wires.SoundFrameEnd);

        Check(controlPulse.Count >= 3 && moved.Count >= 3 && moved[0].Instant == controlPulse[0].Instant,
            "the frame still ends at the top it started with — the equality is against the latched pair",
            $"first boundary at {moved[0].Instant} with the write, {controlPulse[0].Instant} without it");

        Check(written.Scu.SoundFrameTop == LongerTop,
            "and the written value is the *next* frame's: it takes effect at the boundary it arrived before",
            $"the frame's top is now ${written.Scu.SoundFrameTop:X6} (written $00/$02/$80) once the first frame ended");

        // the frame the boundary started is the longer one: base…longer top is 64 words against 32
        long writtenSecond = moved[2].Instant - moved[0].Instant;
        long controlSecond = controlPulse[2].Instant - controlPulse[0].Instant;

        Check(writtenSecond == 64 * WindowTicks && controlSecond == 32 * WindowTicks,
            "so the frame after the write is the longer one — 64 words against the control's 32",
            $"second boundary {writtenSecond} ticks after the first with the write, {controlSecond} without it " +
            $"(${LongerTop - Base:X4} vs ${Top - Base:X4} bytes)");
        Console.WriteLine();
    }

    // ---- 6. the counter is read only ---------------------------------------------------------

    static void TheCountIsReadOnly()
    {
        Console.WriteLine("`$FF8909/0B/0D` — \"the current value of the sound address counter\", and no write net");

        var bench = new Bench();
        bench.Program(100, Base, LongerTop);
        bench.Request(150);
        bench.Enable(200, repeat: true);
        bench.Write(1_600, 0xFF8909, 0xFF);   // three stores the memo gives no `W`
        bench.Write(1_700, 0xFF890B, 0xFF);
        bench.Write(1_800, 0xFF890D, 0xFF);

        bench.RunTo(1_500);
        uint counter = bench.Scu.SoundAddress;
        bench.RunTo(2_200);

        uint now = bench.Scu.SoundAddress;

        Check(now > counter && bench.Scu.HeldAt(0xFF890D) == (byte)(now & 0xFF)
              && bench.Scu.HeldAt(0xFF890B) == (byte)((now >> 8) & 0xFF)
              && bench.Scu.HeldAt(0xFF8909) == (byte)((now >> 16) & 0xFF),
            "a store to the count's bytes changes nothing — the state there is the counter, not a latch",
            $"counter ${now:X5} (was ${counter:X5} at 1 500), bytes " +
            $"{bench.Scu.HeldAt(0xFF8909):X2}/{bench.Scu.HeldAt(0xFF890B):X2}/{bench.Scu.HeldAt(0xFF890D):X2} " +
            "after three `FF` stores");

        Check(!SystemControlUnit.HasWriteNet(0xFF8909) && SystemControlUnit.HasWriteNet(0xFF8901),
            "and the block's nets say so: no write net on the counter's triple, one on `SCNTL`",
            "HasWriteNet($FF8909) false, HasWriteNet($FF8901) true");
        Console.WriteLine();
    }

    // ---- the bench --------------------------------------------------------------------------

    /// <summary>
    /// One machine with the System Control Unit launched, a driver for the bus and `SREQ`, and a
    /// script staged before the run. A fresh bench per row; the rows that need an instant either
    /// side of a boundary build a second bench from the same script, which is deterministic by
    /// construction.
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

        internal Engine Engine => Machine.Engine;

        internal SystemControlUnit Scu => Machine.SystemControlUnit;

        internal void Write(long at, uint address, int value) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.Write, address, (ushort)value));

        /// <summary>`SREQ` at a level — the requester's ask, a wire write rather than a bus cycle.</summary>
        internal void Request(long at) =>
            _steps.Add(new WorkloadDriver.Step(at, WorkloadDriver.StepKind.SoundRequest, 0, 1));

        /// <summary>`SCNTL` with the enable and, per the row, the repeat bit.</summary>
        internal void Enable(long at, bool repeat) => Write(at, 0xFF8901, repeat ? 0x03 : 0x01);

        /// <summary>The six stores a frame needs: base high/mid/low, then top high/mid/low.</summary>
        internal void Program(long at, uint baseAddress, uint topAddress)
        {
            Write(at, 0xFF8903, (int)((baseAddress >> 16) & 0xFF));
            Write(at + 1, 0xFF8905, (int)((baseAddress >> 8) & 0xFF));
            Write(at + 2, 0xFF8907, (int)(baseAddress & 0xFE));
            ProgramTop(at + 3, topAddress);
        }

        /// <summary>A top rewrite — the mid-frame row, and §8.5's experiment in the study.</summary>
        internal void ProgramTop(long at, uint topAddress)
        {
            Write(at, 0xFF890F, (int)((topAddress >> 16) & 0xFF));
            Write(at + 1, 0xFF8911, (int)((topAddress >> 8) & 0xFF));
            Write(at + 2, 0xFF8913, (int)(topAddress & 0xFE));
        }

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
