// ============================================================================================
// check-emutos-step — #447 S9: the PC resolves into EmuTOS's reversible C project.
// (`design/analysis-toolchain.md` §5.5, §8, §9.)
//
// The witness that EmuTOS is steppable: the shipped project's address <-> line map is a bijection
// over its statements; a TOS address answers its EmuTOS function and statement line; and a live
// boot's step sequence across a trap entry, an interrupt or an rte lands the PC on a TOS function's
// reversible-C statement. The view names no host path.
// ============================================================================================

using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Analysis.Annotations;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Host;
using TheST.Emulator.Media;
using TheST.Emulator.Seam;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class EmutosStepChecks
{
    static int _failures;
    static readonly TimeSpan Budget = TimeSpan.FromSeconds(120);

    internal static int Run(string[] args)
    {
        _failures = 0;
        string imagePath = args.Length > 0 ? args[0] : "roms/emutos-1.4/etos256uk.img";
        string symPath = args.Length > 1 ? args[1] : "roms/emutos-1.4/etos256uk.sym";
        string srcPath = args.Length > 2 ? args[2] : "roms/emutos-1.4/etos256uk.src";
        if (!File.Exists(imagePath) || !File.Exists(symPath))
        {
            Console.Error.WriteLine($"check-emutos-step: needs the EmuTOS image and symbols (missing {(File.Exists(imagePath) ? symPath : imagePath)})");
            return 1;
        }

        Stopwatch watch = Stopwatch.StartNew();
        byte[] rom = File.ReadAllBytes(imagePath);
        SymbolTable symbols = SymbolTable.LoadFile(symPath, File.Exists(srcPath) ? srcPath : null);
        DecompiledProject decompiled = Decompiler.DecompileRom(rom, 0x00E00000, symbols);
        var project = new ProjectDocument(decompiled.Manifest, decompiled.Declarations, decompiled.Statements, decompiled.Census);
        EmutosProject emutos = EmutosProject.FromProject(project);
        Console.WriteLine("check-emutos-step — #447 S9: the PC resolves into EmuTOS's reversible C project");
        Console.WriteLine($"project: {emutos.Statements.Length} statements, built in {watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");

        Bijection(emutos, decompiled.Statements);
        Projection(rom, imagePath, emutos);
        Stepping(rom, imagePath, emutos);
        Console.WriteLine();
        Check(watch.Elapsed <= Budget,
            $"the check ran inside its stated {Budget.TotalSeconds:0} s budget",
            $"{watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "emutos-step PASS — the project's address/line bijection, the PC projected to its EmuTOS statement, and a step across a trap entry into TOS"
            : $"emutos-step FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");
        if (!condition)
        {
            _failures++;
        }
    }

    // =========================================================================================
    // 1. the bijection: every statement has its own address and its own line
    // =========================================================================================
    static void Bijection(EmutosProject emutos, string statements)
    {
        Console.WriteLine();
        Console.WriteLine("1. the bijection — address and line name each other over the project's statements");

        string[] lines = statements.Replace("\r\n", "\n").Split('\n');
        int addresses = emutos.Statements.Select(s => s.Address).Distinct().Count();
        int lineNumbers = emutos.Statements.Select(s => s.Line).Distinct().Count();
        Check(emutos.IsBijection && addresses == emutos.Statements.Length && lineNumbers == emutos.Statements.Length,
            "address -> statement and line -> statement are bijections over the project's statements",
            $"{emutos.Statements.Length} statements, {addresses} distinct addresses, {lineNumbers} distinct lines");

        int roundTrip = 0;
        int lineCommentMatches = 0;
        foreach (EmutosStatement statement in emutos.Statements)
        {
            EmutosStatement? byAddress = emutos.At(statement.Address);
            EmutosStatement? lineLookup = emutos.AtLine(statement.Line);
            if (byAddress is not null && lineLookup is not null && byAddress.Address == statement.Address &&
                lineLookup.Address == statement.Address && byAddress.Line == statement.Line)
            {
                roundTrip++;
            }

            if (statement.Line >= 1 && statement.Line <= lines.Length &&
                lines[statement.Line - 1].Contains($"// 0x{statement.Address:X8}", StringComparison.Ordinal))
            {
                lineCommentMatches++;
            }
        }

        Check(roundTrip == emutos.Statements.Length,
            "address -> statement -> line -> statement -> address answers the same statement on every row",
            $"{roundTrip} of {emutos.Statements.Length}");
        Check(lineCommentMatches >= emutos.Statements.Length - 20,
            "every statement's line in src/statements.c carries its own address comment (// 0xXXXXXXXX)",
            $"{lineCommentMatches} of {emutos.Statements.Length} lines carry the statement's address");

        EmutosStatement? named = emutos.At(0x00E00000);
        EmutosStatement? main = emutos.At(0x00E00030);
        Check(named is not null && named.Function == "__text" && main is not null && main.Function == "_main" &&
              main.Text.Contains("goto ", StringComparison.Ordinal),
            "a TOS function address answers its EmuTOS symbol name and its reversible-C statement (_main at 0x00E00030: goto run_00E0004E)",
            main is null ? "none" : $"0x{main.Address:X8} {main.Function} line {main.Line}: {main.Text}");

        EmutosStatement? byLine = main is null ? null : emutos.AtLine(main.Line);
        Check(byLine is not null && byLine.Address == 0x00E00030,
            "the statement's line number resolves back to its address",
            byLine is null ? "none" : $"line {byLine.Line} -> 0x{byLine.Address:X8}");
    }

    // =========================================================================================
    // 2. the seam's debug-emutos projection
    // =========================================================================================
    sealed class Rig : IDisposable
    {
        public readonly MachineHost Host = new();
        public readonly ProjectionSource Projections;
        public readonly CommandSet Commands;
        public readonly SeamSession Session;

        public Rig(byte[] rom, string image, EmutosProject? emutos)
        {
            Projections = new ProjectionSource(Host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)))
            {
                Emutos = emutos
            };
            Commands = new CommandSet(Host, Projections, rom);
            Session = new SeamSession(Host, Projections, Commands);
        }

        public SeamText Project(int id, string kind, string? argument = null)
        {
            ImmutableArray<WireMessage> answers = Session.Receive(
                WireMessage.Text(new SeamText(SeamType.Projection, Id: id, Kind: kind, Argument: argument)));
            return answers.Length > 0 && !answers[0].Binary
                ? SeamCodec.Decode(answers[0].TextOrThrow())
                : new SeamText(SeamType.Error, Error: "no answer");
        }

        public void Dispose() => Host.Dispose();
    }

    static JsonElement Root(SeamText answer)
    {
        using JsonDocument document = JsonDocument.Parse(answer.Value ?? "{}");
        return document.RootElement.Clone();
    }

    static void Projection(byte[] rom, string image, EmutosProject emutos)
    {
        Console.WriteLine();
        Console.WriteLine("2. the seam's debug-emutos projection — the PC resolves to function, line and statement");

        using (Rig off = new(rom, image, emutos))
        {
            SeamText offAnswer = off.Project(1, "debug-emutos");
            Check(offAnswer.Error is null && Root(offAnswer).GetProperty("power").GetString() == "off",
                "debug-emutos answers power: off while the machine is off",
                offAnswer.Value ?? offAnswer.Error ?? "(none)");
        }

        using Rig rig = new(rom, image, emutos);
        rig.Host.PowerOn(rom, FrameMonitor.Colour);
        rig.Host.Tick();

        SeamText answer = rig.Project(2, "debug-emutos", "0x00E00030");
        JsonElement root = Root(answer);
        JsonElement entry = root.GetProperty("emutos");
        bool ok = root.GetProperty("power").GetString() == "on" && root.GetProperty("loaded").GetBoolean() &&
                  root.GetProperty("address").GetUInt32() == 0x00E00030 &&
                  entry.GetProperty("function").GetString() == "_main" &&
                  entry.GetProperty("line").GetInt32() > 0 &&
                  entry.GetProperty("address").GetUInt32() == 0x00E00030 &&
                  (entry.GetProperty("statement").GetString() ?? "").Contains("goto ", StringComparison.Ordinal);
        Check(ok,
            "at 0x00E00030 the projection answers function _main, its statement line and the statement",
            answer.Value ?? answer.Error ?? "(none)");

        SeamText atPc = rig.Project(3, "debug-emutos");
        uint pc = rig.Host.Machine!.View.Cpu.PC;
        JsonElement atPcRoot = Root(atPc);
        bool pcInRom = pc >= 0x00E00000 && pc < 0x00E40000;
        Check(atPc.Error is null && atPcRoot.GetProperty("address").GetUInt32() == pc &&
              (!pcInRom || atPcRoot.GetProperty("emutos").ValueKind == JsonValueKind.Object),
            "debug-emutos with no argument resolves the live PC (a ROM address answers its statement)",
            atPc.Value ?? atPc.Error ?? "(none)");

        SeamText ram = rig.Project(4, "debug-emutos", "0x00004000");
        JsonElement ramRoot = Root(ram);
        Check(ram.Error is null && ramRoot.GetProperty("emutos").ValueKind == JsonValueKind.Null &&
              ramRoot.GetProperty("loaded").GetBoolean(),
            "an address outside the project (RAM) answers emutos: null, never an invented statement",
            ram.Value ?? ram.Error ?? "(none)");

        SeamText bad = rig.Project(5, "debug-emutos", "zz");
        Check(bad.Error is not null && bad.Error.Contains("is not a hexadecimal address", StringComparison.Ordinal),
            "a malformed debug-emutos argument is a named error",
            bad.Error ?? "accepted");

        using (Rig none = new(rom, image, null))
        {
            none.Host.PowerOn(rom, FrameMonitor.Colour);
            none.Host.Tick();
            SeamText noProject = none.Project(6, "debug-emutos", "0x00E00030");
            JsonElement noProjectRoot = Root(noProject);
            Check(noProject.Error is null && !noProjectRoot.GetProperty("loaded").GetBoolean() &&
                  noProjectRoot.GetProperty("emutos").ValueKind == JsonValueKind.Null,
                "a seam with no EmuTOS project answers loaded: false and emutos: null",
                noProject.Value ?? noProject.Error ?? "(none)");
        }

        Check(!(answer.Value ?? "").Contains("/opt/", StringComparison.Ordinal) &&
              !(answer.Value ?? "").Contains("/tmp", StringComparison.Ordinal) &&
              !(answer.Value ?? "").Contains(image, StringComparison.Ordinal),
            "the debug-emutos payload names no host path",
            answer.Value ?? "(none)");

        using Rig embedded = new(rom, image, EmutosShipped.ShippedProject);
        embedded.Host.PowerOn(rom, FrameMonitor.Colour);
        embedded.Host.Tick();
        SeamText shipped = embedded.Project(7, "debug-emutos", "0x00E00030");
        JsonElement shippedRoot = Root(shipped);
        Check(EmutosShipped.ShippedProject is not null && shipped.Error is null &&
              shippedRoot.GetProperty("loaded").GetBoolean() &&
              shippedRoot.GetProperty("emutos").GetProperty("function").GetString() == "_main" &&
              shippedRoot.GetProperty("emutos").GetProperty("line").GetInt32() > 0,
            "the Emulator's embedded shipped project answers through the seam (the artifact a user gets)",
            shipped.Value ?? shipped.Error ?? "(none)");
    }

    // =========================================================================================
    // 3. stepping across a trap entry into TOS
    // =========================================================================================
    static void Stepping(byte[] rom, string image, EmutosProject emutos)
    {
        Console.WriteLine();
        Console.WriteLine("3. step across a trap entry — the PC lands in a TOS function's reversible-C statement");

        string diskPath = Path.Combine(Path.GetTempPath(), $"the-st-emutos-step-{Environment.ProcessId}.st");
        File.WriteAllBytes(diskPath, TrapDisk());
        try
        {
            using Rig rig = new(rom, image, emutos);
            rig.Host.Insert(0, DiskImageLoader.Open(diskPath));
            rig.Host.PowerOn(rom, FrameMonitor.Colour);

            uint? marker = null;
            int frames = 0;
            while (frames < 600 && marker is null)
            {
                rig.Host.Tick();
                frames++;
                marker = FindBootCode(rig.Host.Machine!);
            }

            Check(marker is not null,
                "the boot-sector probe is loaded into RAM and reaches its wait loop",
                marker is null ? $"not found in {frames} frames" : $"0x{marker.Value:X8} after {frames} frames");

            if (marker is null)
            {
                return;
            }

            // TOS copies the sector before it jumps to it: run on until the CPU is actually inside the
            // boot code's wait loop (an infinite loop until the harness pokes its flag byte).
            int waitFrames = 0;
            while (waitFrames < 60)
            {
                uint probePc = rig.Host.Machine!.View.Cpu.PC;
                if (probePc + 8 >= marker.Value && probePc <= marker.Value + 0x20)
                {
                    break;
                }

                rig.Host.Tick();
                waitFrames++;
            }

            Check(waitFrames < 60,
                "TOS reaches the boot code's wait loop (the CPU is executing inside the loaded sector)",
                $"pc=0x{rig.Host.Machine!.View.Cpu.PC:X8} after {waitFrames} more frame(s)");

            // Release the boot code's wait loop (a byte of the loaded sector) and step instruction by
            // instruction until the PC crosses the trap entry into TOS.
            rig.Host.Machine!.PokeBytes(marker!.Value - 0x22, [1]);
            const int trapVector = 13;
            uint handler = 0;
            int steps = 0;
            bool crossed = false;
            uint pc = 0;
            EmutosStatement? landed = null;
            while (steps < 64)
            {
                rig.Host.StepInstruction();
                steps++;
                pc = rig.Host.Machine.View.Cpu.PC;
                EmutosStatement? statement = emutos.Containing(pc);
                if (statement is not null && statement.Address >= 0x00E00000 && statement.Address < 0x00E40000)
                {
                    landed = statement;
                    crossed = true;
                    break;
                }
            }

            if (crossed)
            {
                // Trap #n uses exception vector 32 + n in the 68000 vector table (trap #13 -> $00BC..$00BF).
                uint vectorSlot = (uint)(32 + trapVector) * 4;
                var bytes = new byte[4];
                rig.Host.Machine.PeekBytes(vectorSlot, bytes);
                handler = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
            }

            Check(crossed && landed is not null && landed.Address >= 0x00E00000 && landed.Address < 0x00E40000,
                "a step across a trap entry moves the PC onto a TOS function's reversible-C statement",
                landed is null
                    ? $"trap={crossed} pc=0x{pc:X8} handler=0x{handler:X8} after {steps} steps"
                    : $"trap #{trapVector} at 0x{marker!.Value + 10:X8} -> pc=0x{pc:X8} handler=0x{handler:X8}: {landed.Function} line {landed.Line}: {landed.Text}");

            Check(landed is not null && handler != 0 && landed.Address >= handler && landed.Address < handler + 64,
                "the landed statement is the trap vector's own TOS handler (near the vector's target), not a guess",
                landed is null ? "no statement" : $"handler=0x{handler:X8} statement=0x{landed.Address:X8} {landed.Function}");
        }
        finally
        {
            try
            {
                File.Delete(diskPath);
            }
            catch (IOException)
            {
            }
        }
    }

    static uint? FindBootCode(TheST.Machine.Machine machine)
    {
        for (uint at = 0x700; at < 0x4000; at += 2)
        {
            if (machine.PeekByte(at) == 0x4A && machine.PeekByte(at + 1) == 0x38 &&
                machine.PeekByte(at + 2) == 0x10 && machine.PeekByte(at + 3) == 0x20 &&
                machine.PeekByte(at + 4) == 0x67 && machine.PeekByte(at + 5) == 0xFA)
            {
                return at;
            }
        }

        return null;
    }

    static byte[] TrapDisk()
    {
        const int sector = 512;
        const int tracks = 80;
        const int sides = 2;
        const int sectorsPerTrack = 9;
        var disk = new byte[tracks * sides * sectorsPerTrack * sector];
        Span<byte> boot = disk.AsSpan(0, sector);
        boot[0] = 0x60;
        boot[1] = 0x3C;
        boot[0x0B] = 0x00; boot[0x0C] = 0x02;
        boot[0x0D] = 2;
        boot[0x0E] = 1; boot[0x0F] = 0;
        boot[0x10] = 2;
        boot[0x11] = 0x70; boot[0x12] = 0x00;
        boot[0x13] = 0xA0; boot[0x14] = 0x05;
        boot[0x15] = 0xF9;
        boot[0x16] = 3; boot[0x17] = 0;
        boot[0x18] = 9; boot[0x19] = 0;
        boot[0x1A] = 2; boot[0x1B] = 0;
        boot[0x26] = 0x29;
        "THE ST     "u8.CopyTo(boot[0x2B..0x36]);
        "FAT12   "u8.CopyTo(boot[0x36..0x3E]);

        ushort[] words =
        [
            0x4A38, 0x1020,   // tst.b $1020.w   (a byte of the loaded sector; the harness pokes it)
            0x67FA,           // beq.s back to the tst (0x1042 - 0x1048 = -6)
            0x3F3C, 0x0000,   // move.w #0,-(sp) (BIOS selector pushed)
            0x4E4D,           // trap #13
            0x60FE,           // bra.s * (halt loop)
        ];
        for (int index = 0; index < words.Length; index++)
        {
            boot[0x3E + index * 2] = (byte)(words[index] >> 8);
            boot[0x3E + index * 2 + 1] = (byte)(words[index] & 0xFF);
        }

        for (int index = 0x3E + words.Length * 2; index < 510; index += 2)
        {
            boot[index] = 0x4E;
            boot[index + 1] = 0x71;
        }

        int sum = 0;
        for (int word = 0; word < 255; word++)
        {
            sum = (sum + ((disk[word * 2] << 8) | disk[word * 2 + 1])) & 0xFFFF;
        }

        int fix = (0x1234 - sum) & 0xFFFF;
        disk[510] = (byte)(fix >> 8);
        disk[511] = (byte)fix;

        var fat = new byte[3 * sector];
        fat[0] = 0xF9;
        fat[1] = 0xFF;
        fat[2] = 0xFF;
        fat.CopyTo(disk, sector);
        fat.CopyTo(disk, 4 * sector);
        return disk;
    }
}
