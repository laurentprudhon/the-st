#if DEBUG
// ============================================================================================
// check-reset — #101: the /RESET line as a timeline, not as a mechanism.
//
// **The rows read the record stream; they do not drive the line.** #92 landed the wire, the pin
// and the instruction's two edges, and no chip subscribes, so what this file measures is the
// *wire's* own account of one `RESET` instruction: the two records `DriveReset` appends, their
// instants, and the one access the instruction issues after the hold. A row here that passes on a
// tree with no receiver (this one, before #101's subscribers) is a reading of the line; the
// measurement of a subscriber is `boot`'s pair, not this file.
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
//                   a record must read `ValueAt(…)` rather than the record's carried value.
// ============================================================================================

using TheST.Machine;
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
