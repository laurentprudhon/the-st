#if DEBUG
// ============================================================================================
// check-reset — #101: the /RESET line's timeline, its level, and the parts that take it.
//
// **Two halves, and only the first is a reading of the wire.** #92 landed the line, the pin and the
// instruction's two edges with no receiver, and this file's first commit measured the *wire's* own
// account of one `RESET`: the two records `DriveReset` appends, their instants, and the one access
// the instruction issues after the hold. Those rows pass on the parent tree too (the same two files
// copied onto a detached worktree at `1d225ca`, the same instants), which is what makes them a
// reading of the line rather than of the change. #101's subscribers then arrived — the MFP, the PSG
// and the System Control Unit — and the receivers' half asserts the edge rule they obey: the asserting
// edge clears, the release does not, and a woken chip reads the *level*. The Shifter is in the same
// half as the row that does **not** move: the part has no reset pin, so the routing is witnessed as
// well as the rule. Whether a subscriber moves the machine is `boot`'s pair and the folds, never this
// file.
//
// The instruction's script is `M68000.Scripts.cs`'s `case 0x4E70`: two idles, the assert at
// `rset2`, thirty-one passes of `rset3`/`rset4` (`4 + 4 × 31 = 128` clocks), the release in
// `rset5` before its one `TrailingFetchAsync`. The line is low for `124` of those clocks; the
// pin sees `496` master ticks (`Instruments.TicksPerCpuClock` = 4). The 128- and 132-clock
// figures are the family's own (`tests/680x0/LENGTH.md` §4) and are not this file's to settle.
//
// Rows, by name:
//   the timeline    one `RESET`, one `STOP`: exactly two records on the wire, low then high, and
//                   496 ticks between them — the hold, read off the pin's own log;
//   the read        the release lands at or before the instruction's trailing fetch ($104, a
//                   read with FC=6): the state that releases the line is the state that fetches;
//   the level       the subscriber's rule, executable: the pin answers *the level at the chip's
//                   clock*, true inside the hold and false after the release, so a chip woken on
//                   a record must read `ValueAt(…)` rather than the record's carried value;
//   the receivers   the two parts that take the pin as a register file — the MFP and the PSG — clear on
//                   the asserting edge and on nothing else: a register written before the assert is
//                   gone (`VR`, `R0`), one written *inside* the hold survives the release, and two
//                   records cost one clear. The System Control Unit clears `SYNCSEL` at the edge too
//                   (the board routes the pin to U400), and the Shifter's `$FF8260` is the row that
//                   does **not** clear — the part has no reset pin. A program with no `RESET` clears
//                   nothing at all: the edge rule, counted, and the routing, witnessed.
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class ResetChecks
{
    /// <summary>The hold in master ticks: 124 clocks × <c>TicksPerCpuClock</c> (4).</summary>
    const long HoldTicks = 496;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-reset — #101: /RESET's two edges, the 496-tick hold, and the pin reads the level");
        Console.WriteLine();

        var bench = new CodeBench(
            0x4E70,                  // RESET
            0x4E72, 0x2700);         // STOP #$2700

        bench.Run(4_000);

        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        long asserted = log.Count > 0 ? log[0].Instant : -1;
        long released = log.Count > 1 ? log[1].Instant : -1;

        TheTimeline(bench.Machine, log, asserted, released);
        TheRead(bench.Machine, released);
        TheLevel(asserted, released);
        TheReceivers(asserted, released);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "reset PASS" : $"reset FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. the wire's own account of one instruction -------------------------------------------

    static void TheTimeline(MachineModel machine, ValueLog log, long asserted, long released)
    {
        Console.WriteLine("the timeline — one `RESET`, one record per edge, and the hold between them");

        var values = new List<string>();
        for (int index = 0; index < log.Count; index++)
        {
            values.Add($"{log[index].Value & 1}@{log[index].Instant}");
        }

        Check(log.Count == 2 && (log[0].Value & 1) == 1 && (log[1].Value & 1) == 0,
            "`/RESET` is one record per edge — low, then high — and nothing else drives the wire",
            $"{log.Count} record(s): {string.Join(", ", values)}");

        Check(log.Count == 2 && log[0].Driver == MachineModel.CpuId && log[1].Driver == MachineModel.CpuId,
            "both edges are the CPU's — the wire has one writer, and the power-on pull writes none",
            log.Count == 2 ? $"drivers {log[0].Driver}, {log[1].Driver} (the CPU is {MachineModel.CpuId})" : "no edges");

        if (log.Count != 2)
        {
            Console.WriteLine();
            return;
        }

        Check(released - asserted == HoldTicks,
            "the hold is 496 master ticks — 124 clocks at 4 ticks a clock",
            $"{released - asserted} tick(s), {(released - asserted) / 4} clock(s)");
    }

    // ---- 2. the release and the instruction's one access ----------------------------------------

    static void TheRead(MachineModel machine, long released)
    {
        Console.WriteLine("the read — the release lands at or before the trailing fetch, never after it");

        ValueLog bus = machine.Engine.Log(Wires.Bus);
        if (Cycle(bus, 0x104, write: false) is not { } cycle)
        {
            Check(false, "the instruction's trailing fetch of $104 is on the bus", "no read cycle to $104");
            return;
        }

        Check(released <= cycle.Asserted,
            "the release precedes (or shares the instant of) the trailing fetch's assertion",
            $"release @{released}, the fetch asserted @{cycle.Asserted}, answered @{cycle.Answered}");
    }

    // ---- 3. the level, which is what a subscriber must read -------------------------------------

    static void TheLevel(long asserted, long released)
    {
        Console.WriteLine("the level — the pin answers the level at its own clock, not the record's value");

        if (asserted < 0 || released < 0)
        {
            Check(false, "the level row needs the two edges", "the timeline row found fewer than two records");
            return;
        }

        var inside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        inside.Run(asserted + (HoldTicks / 2));
        bool low = inside.Machine.Cpu.Pads.RESET;

        var after = new CodeBench(0x4E70, 0x4E72, 0x2700);
        after.Run(released + 8);
        bool high = after.Machine.Cpu.Pads.RESET;

        Check(low && !high,
            "`Pins.RESET` is true inside the hold and false after the release — a subscriber reads `ValueAt(…)`",
            $"@{asserted + (HoldTicks / 2)}: {low}; @{released + 8}: {high}");
    }

    // ---- 4. the receivers: the asserting edge, and only it --------------------------------------

    static void TheReceivers(long asserted, long released)
    {
        Console.WriteLine("the receivers — the asserting edge clears the part, the release clears nothing");

        if (asserted < 0 || released < 0)
        {
            Check(false, "the receiver rows need the two edges", "the timeline row found fewer than two records");
            return;
        }

        // (a) the MFP: a register written before the edge is gone, and the two records cost one clear
        var before = new CodeBench(0x4E70, 0x4E72, 0x2700);
        before.Run(0);
        before.Machine.Timers.Register(0x17, 0x2E, isWrite: true, instant: 8);   // VR
        before.Run(2_000);
        ushort vr = before.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000);

        Check(before.Machine.Timers.Resets == 1 && vr == 0,
            "the MFP's `/RESET` clears its register file on the asserting edge — VR $2E at tick 8 reads $00 after",
            $"Resets {before.Machine.Timers.Resets}, VR ${vr:X2}");

        // (b) the MFP: a register written *inside* the hold survives the release
        var inside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        inside.Run(asserted + 100);
        inside.Machine.Timers.Register(0x17, 0x2E, isWrite: true, instant: asserted + 100);
        inside.Run(2_000);
        ushort kept = inside.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000);

        Check(inside.Machine.Timers.Resets == 1 && kept == 0x2E,
            "a write inside the hold survives the release — the release is not an edge",
            $"written at {asserted + 100}, read ${kept:X2} at 2000, Resets {inside.Machine.Timers.Resets}");

        // (c) the PSG: the same two rows, on its own register file
        var psg = new CodeBench(0x4E70, 0x4E72, 0x2700);
        psg.Run(0);
        psg.Machine.Sound.Register(0x00, 0x00, isWrite: true, instant: 8);       // select R0
        psg.Machine.Sound.Register(0x02, 0x0F, isWrite: true, instant: 8);       // R0 = $0F (the data port, A1 high)
        psg.Run(2_000);

        Check(psg.Machine.Sound.Resets == 1 && psg.Machine.Sound.Psg(0) == 0x00,
            "the PSG's `/RESET` clears R0–R15 and the select — R0 $0F at tick 8 reads $00 after",
            $"Resets {psg.Machine.Sound.Resets}, R0 ${psg.Machine.Sound.Psg(0):X2}");

        var psgInside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        psgInside.Run(asserted + 100);
        psgInside.Machine.Sound.Register(0x00, 0x00, isWrite: true, instant: asserted + 100);
        psgInside.Machine.Sound.Register(0x02, 0x0F, isWrite: true, instant: asserted + 100);
        psgInside.Run(2_000);

        Check(psgInside.Machine.Sound.Resets == 1 && psgInside.Machine.Sound.Psg(0) == 0x0F,
            "a PSG write inside the hold survives the release — the DMA block and the LMC are never behind the pin",
            $"written at {asserted + 100}, R0 ${psgInside.Machine.Sound.Psg(0):X2} at 2000, Resets {psgInside.Machine.Sound.Resets}");

        // (d) the System Control Unit: `SYNCSEL` goes back to 0 at the edge — the one video register the
        //     board's pin reaches here (`design/board-inventory.md` §4.7's net to U400, `LRESB` in the
        //     reconstruction), and the register the reference writes from its own reset path. The guest
        //     writes it itself, through the bus, before the instruction: `move.b #$02,$FF820A` then
        //     `RESET`, so the store is the CPU's and the clear is the pin's
        var sync = new CodeBench(0x13FC, 0x0002, 0x00FF, 0x820A, 0x4E70, 0x4E72, 0x2700);
        sync.Run(2_048);
        byte syncAfter = sync.Machine.SystemControlUnit.ReadRegister(0xFF820A);

        Check(syncAfter == 0x00,
            "the System Control Unit's `/RESET` clears `SYNCSEL` — `$FF820A` written $02 by the guest reads $00 after",
            $"${syncAfter:X2} at 2048");

        var syncInside = new CodeBench(0x4E70, 0x4E72, 0x2700);
        syncInside.Run(asserted + 100);
        syncInside.Machine.SystemControlUnit.WriteRegister(0xFF820A, 0x02, asserted + 100);
        syncInside.Run(2_048);
        byte syncKept = syncInside.Machine.SystemControlUnit.ReadRegister(0xFF820A);

        Check(syncKept == 0x02,
            "a `SYNCSEL` write inside the hold survives the release — the latch is transparent while the line is low",
            $"written at {asserted + 100}, read ${syncKept:X2} at 2048");

        // (e) and the Shifter's mode register is **not** cleared: the part has no reset pin at all, so
        //     `$FF8260` keeps what the guest wrote across the edge — the row that says the clear moved
        var shifter = new CodeBench(0x4E70, 0x4E72, 0x2700);
        shifter.Run(0);
        shifter.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, isWrite: true);   // $FF8260 = high res
        bool monoBefore = shifter.Machine.Video.Raster == VideoRaster.Mono;
        shifter.Run(2_000);

        Check(monoBefore && shifter.Machine.Video.Raster == VideoRaster.Mono,
            "the Shifter keeps its mode across the edge — no reset pin, so `$FF8260` is not the instruction's",
            $"before: {(monoBefore ? "mono" : "colour")}, after: {shifter.Machine.Video.Raster}");

        // (f) the control: a program with no `RESET` leaves every one of them alone
        var none = new CodeBench(0x4E72, 0x2700);
        none.Run(8);
        none.Machine.Timers.Register(0x17, 0x2E, isWrite: true, instant: 8);
        none.Machine.Sound.Register(0x00, 0x00, isWrite: true, instant: 8);
        none.Machine.Sound.Register(0x02, 0x0F, isWrite: true, instant: 8);
        none.Machine.SystemControlUnit.WriteRegister(0xFF820A, 0x02, 8);
        none.Machine.Video.RegisterShifter(Video.ModeRegister, 0x02, isWrite: true);
        none.Run(2_000);

        Check(none.Machine.Timers.Resets == 0 && none.Machine.Sound.Resets == 0
              && none.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000) == 0x2E
              && none.Machine.Sound.Psg(0) == 0x0F
              && none.Machine.SystemControlUnit.ReadRegister(0xFF820A) == 0x02
              && none.Machine.Video.Raster == VideoRaster.Mono,
            "with no `RESET` in the program nothing is cleared — a receiver that always fires would pass (a)–(e)",
            $"Resets {none.Machine.Timers.Resets}/{none.Machine.Sound.Resets}, VR ${none.Machine.Timers.Register(0x17, 0, isWrite: false, instant: 2_000):X2}, SYNCSEL ${none.Machine.SystemControlUnit.ReadRegister(0xFF820A):X2}, raster {none.Machine.Video.Raster}");
    }

    // ---- the cycle helper (the record stream's own shape, as check-bus reads it) -----------------

    /// <summary>
    /// A cycle's two instants, from the record stream alone: the address high half, the low half,
    /// the control word, and the release — the next <c>0x8000</c> record.
    /// </summary>
    static (long Asserted, long Answered, ushort Control)? Cycle(ValueLog log, uint evenAddress, bool write)
    {
        for (int index = 0; index + 3 < log.Count; index++)
        {
            if (log[index].Mask != 0xFF00 || log[index + 1].Value != (evenAddress & 0xFFFE))
            {
                continue;
            }

            ushort control = log[index + 2].Value;
            if (((control & 0x0100) != 0) != write)
            {
                continue;
            }

            for (int forward = index + 4; forward < log.Count; forward++)
            {
                if (log[forward].Mask == 0x8000)
                {
                    return (log[index].Instant, log[forward].Instant, control);
                }
            }
        }

        return null;
    }

    // ---- the bench ------------------------------------------------------------------------------

    /// <summary>
    /// A minimal machine that runs a program this file wrote: the reset vectors, the code at $100,
    /// and nothing else — `check-bus`'s `CodeBench`, kept here because the reset row owns no other
    /// subject. The code is written before the machine starts, because its PC is already $100.
    /// </summary>
    sealed class CodeBench
    {
        readonly ushort[] _code;
        bool _started;

        internal CodeBench(params ushort[] code)
        {
            _code = code;
            Machine = new MachineModel();

            var rom = new byte[0x40000];
            rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP
            rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x01; rom[7] = 0x00;   // PC — the program at $100
            Machine.LoadRom(rom);
        }

        internal MachineModel Machine { get; }

        internal void Run(long until)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Length; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }

            if (!_started)
            {
                _started = true;
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }
    }

    // ---- the verdict ----------------------------------------------------------------------------

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}
#endif
