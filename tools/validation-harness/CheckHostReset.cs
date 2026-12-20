#if DEBUG
// ============================================================================================
// check-host-reset — #239: the host's reset — the wire's second driver, the hold, the entry, the RAM
//
// `check-reset` measures the CPU's own `RESET` instruction. This file measures the *other* driver: the
// reset network, the part the page's button pulls (#239), and the three facts that separate it from a
// cold `Restart`.
//
//   1. the wire      a host reset writes exactly two records, both carrying the network's id
//                    (`Machine.ResetId`, 9), values 1 then 0 — and nothing else on the wire;
//   2. the hold      they are exactly 496 master ticks apart (`ResetNetwork.HoldTicks`, 124 clocks,
//                    #92's ruling), counted in the machine's own ticks: the assert lands at the
//                    instant the machine was at, the release at that instant plus the hold, and no
//                    host millisecond enters either;
//   3. the level     the pin reads asserted inside the hold and released after it — the network's own
//                    two verbs, run by hand, so the row is the part's and not the machine verb's;
//   4. the entry     the CPU re-enters at the ROM's vectors on the release: `SR = $2700`, `SSP` from
//                    `$000000`, the adder four bytes past the `PC` at `$000004` after the two
//                    prefetches, the six bus cycles on the stream after the release, and — the
//                    instruction-stream proof — the word executed next is the one now at `$100`;
//   5. the RAM       a byte written before the reset is still there after it. This is the warm/cold
//                    distinction: the same address in a machine that was never reset is zero;
//   6. the pullers   the guest executing its own `RESET` inside the host's hold is two declared
//                    drivers on one net: no third record, no conflict counted, the level low through
//                    the host's release, and the rising edge is the *last* puller's (the CPU's);
//   7. the stop      a stopped part is re-initialised too — the reset line is the one wake that ends
//                    a STOP without an interrupt (the manual's `RESET` pin, §5.5);
//   8. the halt      a double-fault HALT is left by the reset line as well: the host reset clears it
//                    and the part runs the code at the vectors again (Hatari `m68k_reset2` calls
//                    `cpu_halt_clear`; Steem's `m68k_halt` names a hardware restart as the way out);
//   9. the shell     the seam's `reset` answers `{"reset":"warm"}`, keeps the machine (its time keeps
//                    growing, its frame count does not restart), refuses while paused and while off.
//
// The image is EmuTOS for the shell's half only: rows 1–7 are benches this file wrote, because a row
// about the wire must not depend on what a guest happens to do.
// ============================================================================================

using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Seam;
using TheST.Emulator.View;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class HostResetChecks
{
    /// <summary>The hold, as `check-reset` states it: 124 CPU clocks at four master ticks a clock.</summary>
    const long HoldTicks = ResetNetwork.HoldTicks;

    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;
        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-host-reset: no image at {image}");
            return 1;
        }

        Console.WriteLine("check-host-reset — #239: the host's /RESET — the network's two edges, the 496-tick hold, the entry and the RAM");
        Console.WriteLine();

        TheWire();
        TheLevel();
        TheEntry();
        TheRam();
        TheTwoPullers();
        TheStoppedPart();
        TheHaltedPart();
        TheShell(File.ReadAllBytes(image));

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "host-reset PASS — the network's two edges 496 ticks apart, the guest re-entered at the vectors, the RAM kept"
            : $"host-reset FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1 and 2. the wire and the hold ----------------------------------------------------------

    static void TheWire()
    {
        Console.WriteLine("the wire — a host reset writes two records, the network's id, 496 ticks apart");

        var bench = new Bench(0x7007, 0x4E72, 0x2700);       // MOVEQ #7,D0 ; STOP #$2700
        bench.Run(2_000);

        long before = bench.Machine.Engine.MachineTime;
        bench.Machine.Reset();
        bench.Run(bench.Machine.Engine.MachineTime + 2_000);

        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        string seen = Describe(log);

        Check(log.Count == 2,
            "a host reset is one record per edge — low, then high — and nothing else drives the wire",
            $"{log.Count} record(s): {seen}");

        Check(log.Count == 2 && log[0].Driver == MachineModel.ResetId && log[1].Driver == MachineModel.ResetId,
            "both edges carry the reset network's id — never the CPU's, whose records are the instruction's",
            log.Count == 2 ? $"drivers {log[0].Driver}, {log[1].Driver} (the network is {MachineModel.ResetId}, the CPU {MachineModel.CpuId})" : "no edges");

        if (log.Count != 2)
        {
            Console.WriteLine();
            return;
        }

        Check((log[0].Value & 1) == 1 && (log[1].Value & 1) == 0,
            "the first record is the assert and the second the release — 1 = asserted, as the catalogue says",
            $"values {log[0].Value & 1}, {log[1].Value & 1}");

        Check(log[0].Instant == before && log[1].Instant - log[0].Instant == HoldTicks,
            "the hold is 496 master ticks — 124 clocks at 4 ticks a clock — counted from the machine's own instant",
            $"asserted @{log[0].Instant} (the machine was at {before}), released @{log[1].Instant}, hold {log[1].Instant - log[0].Instant} tick(s)");

        Console.WriteLine();
    }

    // ---- 3. the level, driven by the part's own two verbs ---------------------------------------

    static void TheLevel()
    {
        Console.WriteLine("the level — the pin reads asserted inside the hold and released after it");

        var bench = new Bench(0x7007, 0x4E72, 0x2700);
        bench.Run(2_000);

        long asserted = bench.Machine.Engine.MachineTime;
        bench.Machine.ResetNetwork.Assert(asserted);                // the part's own verb
        bench.Run(asserted + (HoldTicks / 2));
        bool inside = bench.Machine.Cpu.Pads.RESET;

        bench.Run(asserted + HoldTicks);
        bench.Machine.ResetNetwork.Release(asserted + HoldTicks);
        bench.Run(asserted + HoldTicks + 200);
        bool after = bench.Machine.Cpu.Pads.RESET;

        Check(inside && !after,
            "`Pads.RESET` is true inside the hold and false after the release — the level, not the record",
            $"@{asserted + (HoldTicks / 2)}: {inside}; @{asserted + HoldTicks + 200}: {after}, " +
            $"pulling {bench.Machine.ResetNetwork.Pulling}");

        Console.WriteLine();
    }

    // ---- 4. the entry: the ROM's vectors, at the release ---------------------------------------

    static void TheEntry()
    {
        Console.WriteLine("the entry — the release re-enters the CPU at the ROM's vectors, at a boundary");

        // Program A at $100, then program B written over it: the word the part executes after the reset
        // is the one that is at the vector's PC *then*, which is what makes this a reading of the entry
        // and not of the boot.
        var bench = new Bench(0x7007, 0x4E72, 0x2700);              // MOVEQ #7,D0 ; STOP #$2700
        bench.Run(2_000);
        uint firstD0 = bench.Machine.Cpu.D0;

        long asserted = bench.Machine.Engine.MachineTime;
        bench.WriteProgram(0x7009, 0x4E72, 0x2700);                 // MOVEQ #9,D0 ; STOP #$2700
        bench.Machine.Reset();
        bench.Run(asserted + HoldTicks + 400);

        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        long released = log.Count > 1 ? log[1].Instant : -1;

        ValueLog bus = bench.Machine.Engine.Log(Wires.Bus);
        long vector0 = FirstRead(bus, 0x000000, released);
        long vector4 = FirstRead(bus, 0x000004, released);
        long fetchPc = FirstRead(bus, 0x000100, released);
        long fetchPc2 = FirstRead(bus, 0x000102, released);

        var machine = bench.Machine;
        uint ssp = machine.PeekLong(0x000000);
        uint vectorPc = machine.PeekLong(0x000004);

        Check(machine.Cpu.SR == 0x2700,
            "`SR` reads back $2700 after the release — S=1, T=0, I=7 (§11)",
            $"SR ${machine.Cpu.SR:X4}");

        Check(machine.Cpu.SSP == ssp && ssp == 0x0007F000,
            "`SSP` is the longword at $000000 — the image's first one, mirrored into the low RAM at provisioning (M9)",
            $"SSP ${machine.Cpu.SSP:X8}, $000000 answers ${ssp:X8}");

        Check(released > 0 && vector0 >= released && vector4 > vector0,
            "the two vector reads land after the release, in order — the sequence is the pin's, not the boot's",
            $"release @{released}, $0 read @{vector0}, $4 read @{vector4}");

        Check(fetchPc >= vector4 && fetchPc2 > fetchPc,
            "the two program fetches that follow are the opcode at the vector's `PC` and the word behind it",
            $"$100 read @{fetchPc}, $102 read @{fetchPc2} (the vector says PC ${vectorPc:X8})");

        Check(firstD0 == 7 && machine.Cpu.D0 == 9,
            "the instruction executed after the reset is the one at the vector's PC — the program was replaced under it",
            $"D0 before ${firstD0:X8} (the first program), after ${machine.Cpu.D0:X8} (the second), PC ${machine.Cpu.PC:X8}");

        Console.WriteLine();
    }

    // ---- 5. the RAM, which is what makes this warm ---------------------------------------------

    static void TheRam()
    {
        Console.WriteLine("the RAM — a byte written before the reset is still there after it");

        var bench = new Bench(0x7007, 0x4E72, 0x2700);
        bench.Run(2_000);
        bench.Machine.Ram.MachineBytes[0x2000] = 0x5A;
        bench.Machine.Ram.MachineBytes[0x2FFF] = 0xA5;

        bench.Machine.Reset();
        bench.Run(bench.Machine.Engine.MachineTime + 400);

        byte low = bench.Machine.PeekByte(0x2000);
        byte high = bench.Machine.PeekByte(0x2FFF);
        byte cold = new MachineModel().PeekByte(0x2000);

        Check(low == 0x5A && high == 0xA5,
            "a warm reset keeps the machine's RAM — $5A at $2000 and $A5 at $2FFF survive the edge",
            $"${low:X2}, ${high:X2}");

        Check(cold == 0x00,
            "and the cold start is the one that loses it — a machine that was never reset answers $00 at $2000",
            $"${cold:X2}");

        Console.WriteLine();
    }

    // ---- 6. two pullers, one level --------------------------------------------------------------

    static void TheTwoPullers()
    {
        Console.WriteLine("the pullers — the guest's `RESET` inside the host's hold is a case, not a bug");

        // The instruction's own assert, measured on a bench of its own: `RESET` then `STOP`.
        long edge = Edge(new Bench(0x4E70, 0x4E72, 0x2700));

        var bench = new Bench(0x4E70, 0x4E72, 0x2700);
        bench.Run(edge - 100);                                     // the guest has not asserted yet

        long asserted = bench.Machine.Engine.MachineTime;
        bench.Machine.ResetNetwork.Assert(asserted);               // the host pulls: one record
        bench.Run(asserted + 200);                                 // the guest's assert lands inside it
        bench.Run(asserted + HoldTicks);                           // the host's own hold is over
        bool lowAtHostRelease = bench.Machine.Cpu.Pads.RESET;

        bench.Machine.ResetNetwork.Release(asserted + HoldTicks);   // the host lets go...
        bench.Run(asserted + HoldTicks + 4);
        bool stillLow = bench.Machine.Cpu.Pads.RESET;               // ...and the guest is still holding it

        bench.Run(asserted + HoldTicks + 4_000);
        bool high = bench.Machine.Cpu.Pads.RESET;

        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        string seen = Describe(log);

        Check(log.Count >= 2 && log[0].Driver == MachineModel.ResetId && log[1].Driver == MachineModel.CpuId,
            "the assert is the host's and the rising edge is the last puller's — the guest still held the line",
            log.Count >= 2 ? $"first two: {seen}" : $"{log.Count} record(s): {seen}");

        Check(log.Count >= 2 && log[1].Instant > asserted + HoldTicks,
            "the line stays low past the host's own release and rises when the CPU lets go — one level, two lanes",
            lowAtHostRelease && stillLow && high
                ? $"host hold ends @{asserted + HoldTicks}, the rising edge @{log[1].Instant}, level {lowAtHostRelease}/{stillLow}/{high}"
                : $"at the host's release {lowAtHostRelease}, just after it {stillLow}, later {high}");

        Check(bench.Machine.ResetNet.Conflicts == 0,
            "`/RESET` is not `_exclusive` — two asserted drivers is normal operation and is not reported",
            $"{bench.Machine.ResetNet.Conflicts} conflict(s), pullers now {bench.Machine.ResetNet.Pullers}");

        Console.WriteLine();
    }

    // ---- 7. the stopped part ------------------------------------------------------------------

    static void TheStoppedPart()
    {
        Console.WriteLine("the stop — a stopped part leaves STOP on the reset line, not on an interrupt");

        var bench = new Bench(0x4E72, 0x2700);                     // STOP #$2700
        bench.Run(2_000);
        uint stoppedPc = bench.Machine.Cpu.PC;
        uint stoppedD0 = bench.Machine.Cpu.D0;

        long asserted = bench.Machine.Engine.MachineTime;
        bench.WriteProgram(0x7005, 0x4E72, 0x2700);                 // MOVEQ #5,D0 ; STOP #$2700
        bench.Machine.Reset();
        bench.Run(asserted + HoldTicks + 400);

        Check(stoppedD0 == 0 && bench.Machine.Cpu.D0 == 5 && bench.Machine.Cpu.PC == 0x00000106,
            "the stopped part was re-initialised — it executed the vector's program again, from $100",
            $"PC ${stoppedPc:X8}/D0 ${stoppedD0:X8} while stopped, ${bench.Machine.Cpu.PC:X8}/D0 ${bench.Machine.Cpu.D0:X8} after");

        Console.WriteLine();
    }

    // ---- 8. the halt: a double fault, and the reset line that ends it ---------------------------

    static void TheHaltedPart()
    {
        Console.WriteLine("the halt — a double-fault HALT is left by the host's /RESET, and the vectors run");

        // program 1: marker = 1; SSP = an unmapped address; ILLEGAL — the group-1 frame cannot be
        // pushed, so the second bus fault is the hardware's double-fault halt.
        var bench = new Bench(
            0x13FC, 0x0001, 0x0000, 0x0800,       // move.b #1,($0800).l   (marker)
            0x2E7C, 0x0080, 0x0000,               // move.l #$00800000,a7  (SSP into the unmapped hole)
            0x4AFC);                              // illegal
        bench.Run(20_000);
        bool halted = bench.Machine.Cpu.Emulator.Halted;
        string haltReason = bench.Machine.Cpu.Emulator.HaltReason ?? "—";
        byte first = bench.Machine.PeekByte(0x0800);

        // program 2 replaces the code under the halted part: after the reset the vectors run start
        // at $100 again and this one writes the second marker and idles.
        bench.WriteProgram(
            0x13FC, 0x0002, 0x0000, 0x0800,       // move.b #2,($0800).l
            0x60FE);                              // bra.s *
        long before = bench.Machine.Cpu.Emulator.Instructions;
        bench.Machine.Reset();
        bench.Run(bench.Machine.Engine.MachineTime + 20_000);
        bool afterHalted = bench.Machine.Cpu.Emulator.Halted;
        byte second = bench.Machine.PeekByte(0x0800);

        Check(halted && first == 0x01,
            "the unmapped SSP makes the exception entry fault twice — the part halts with HALT true",
            $"halted {halted} ({haltReason}), marker ${first:X2}");
        Check(!afterHalted && second == 0x02 && bench.Machine.Cpu.Emulator.Instructions > before,
            "the host's /RESET re-initialises the halted part — it reads the vectors again and runs the code at $100",
            $"halted {afterHalted}, marker ${second:X2}, instructions {before} → {bench.Machine.Cpu.Emulator.Instructions}");

        Console.WriteLine();
    }

    // ---- 9. the shell's half ------------------------------------------------------------------

    static void TheShell(byte[] rom)
    {
        Console.WriteLine("the shell — `reset` is warm, and it says so");

        using var host = new MachineHost();
        var projections = new ProjectionSource(host, new MachineIdentity("the-st", "1040 STE", "etos256uk.img"));
        var commands = new CommandSet(host, projections, rom);

        CommandResult off = commands.Run("reset", null);
        Check(!off.Ok && off.Error is not null && off.Error.Contains("off"),
            "a reset with no machine is refused by name — the seam never pretends",
            off.Error ?? "no refusal");

        host.PowerOn(rom, FrameMonitor.Colour);
        host.Tick();
        host.Tick();

        long timeBefore = host.MachineTime;
        long framesBefore = host.FramesRun;
        CommandResult answer = commands.Run("reset", null);

        Check(answer.Ok && answer.Value == "{\"reset\":\"warm\"}",
            "`reset` answers `{\"reset\":\"warm\"}` — the page can tell which of the two it got",
            answer.Value ?? answer.Error ?? "no answer");

        Check(host.IsPoweredOn && host.MachineTime > 0 && host.FramesRun == framesBefore,
            "a warm reset keeps the machine — its time keeps growing and its frame count does not restart",
            $"machine time {timeBefore} → {host.MachineTime}, frames {framesBefore} → {host.FramesRun}");

        host.Tick();
        Check(host.MachineTime > timeBefore,
            "and the loop carries on from where the reset left the machine — no frame is lost, none is re-run",
            $"machine time {timeBefore} → {host.MachineTime}");

        commands.Run("pause", null);
        CommandResult paused = commands.Run("reset", null);
        Check(!paused.Ok && paused.Error is not null && paused.Error.Contains("paused"),
            "a reset while paused is refused — the hold would run past an instant the loop may not reach",
            paused.Error ?? "no refusal");

        Console.WriteLine();
    }

    // ---- helpers -------------------------------------------------------------------------------

    /// <summary>
    /// The first read cycle the bus log carries for an address at or after <paramref name="after"/> —
    /// the address high half's instant, the way `check-reset` reads a cycle (three records, the release
    /// the next <c>0x8000</c>).
    /// </summary>
    static long FirstRead(ValueLog log, uint evenAddress, long after)
    {
        for (int index = 0; index + 2 < log.Count; index++)
        {
            if (log[index].Instant < after)
            {
                continue;
            }

            if (log[index].Mask == 0xFF00 && log[index + 1].Value == (evenAddress & 0xFFFE)
                && (log[index + 2].Value & 0x0100) == 0)
            {
                return log[index].Instant;
            }
        }

        return -1;
    }

    /// <summary>The asserting edge a bench's own `RESET` wrote.</summary>
    static long Edge(Bench bench, long until = 40_000)
    {
        bench.Run(until);
        ValueLog log = bench.Machine.Engine.Log(Wires.Reset);
        return log.Count > 0 ? log[0].Instant : -1;
    }

    static string Describe(ValueLog log)
    {
        var values = new List<string>();
        for (int index = 0; index < log.Count && index < 6; index++)
        {
            values.Add($"{log[index].Value & 1}@{log[index].Instant}/d{log[index].Driver}");
        }

        return string.Join(", ", values);
    }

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

    // ---- the bench -----------------------------------------------------------------------------

    /// <summary>
    /// A minimal machine: the reset vectors in ROM, a program this file wrote in RAM at <c>$100</c>, and
    /// nothing else — `check-reset`'s own bench, because a row about the wire must not depend on a guest.
    /// </summary>
    sealed class Bench
    {
        bool _started;

        internal Bench(params ushort[] code)
        {
            Machine = new MachineModel();

            var rom = new byte[0x40000];
            rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP $0007F000
            rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x01; rom[7] = 0x00;   // PC  $00000100

            // `LoadRom` mirrors these two longwords into the low RAM (`Machine.LoadRom`, the oracle's
            // "mirror ROM boot vectors", register M9) — which is what answers the *warm* reset's two
            // vector reads, since the pin clears the receivers and does not re-arm the overlay.
            Machine.LoadRom(rom);

            WriteProgram(code);
        }

        internal MachineModel Machine { get; }

        /// <summary>Places a program in RAM at <c>$100</c> — before the start, or under a stopped part.</summary>
        internal void WriteProgram(params ushort[] code)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < code.Length; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)code[index];
            }
        }

        internal void Run(long until)
        {
            if (!_started)
            {
                _started = true;
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }
    }
}
#endif
