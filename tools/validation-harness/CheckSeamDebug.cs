// ============================================================================================
// check-seam-debug — #431 S6: the seam's debug verbs and projections over a fake transport
// (`design/analysis-toolchain.md` §8, §9).
//
// No socket, no timer, no page: the session is driven through SeamSession.Receive with SeamText
// messages, exactly as check-seam records a session. What is graded:
//
//   1. the five verbs (`debug-break`, `debug-break-clear`, `debug-mem`, `debug-poke`,
//      `debug-disasm`) round-trip their command answers, arm real engine conditions and fire them;
//   2. each refusal answers its own reason — a poke while running, an unknown descriptor, a
//      malformed argument;
//   3. the five projections (`debug-state`, `debug-cpu`, `debug-mem`, `debug-disk`, `debug-input`)
//      answer from the live machine, a machine that is off answers `power: off`, a bad window
//      argument is a named error;
//   4. no payload names a host path, and the shapes are stable across two runs of the same steps.
// ============================================================================================

using System.Collections.Immutable;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Media;
using TheST.Emulator.Seam;
using TheST.Emulator.View;

namespace TheST.Harness;

internal static class SeamDebugChecks
{
    static int _failures;

    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;
        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-seam-debug: no image at {image}");
            return 1;
        }

        byte[] rom = File.ReadAllBytes(image);
        Console.WriteLine("check-seam-debug — #431 S6: the seam's debug verbs and projections, over a fake transport");
        Console.WriteLine();

        OffPhase(rom, image);
        Console.WriteLine();
        LivePhase(rom, image);
        Console.WriteLine();
        BreakPhase(rom, image);
        Console.WriteLine();
        DiskPhase(rom, image);
        Console.WriteLine();
        StabilityPhase(rom, image);

        End();
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // The session helper: one SeamText in, its answers recorded and decoded.
    // =========================================================================================
    sealed class Rig : IDisposable
    {
        public readonly MachineHost Host = new();
        public readonly ProjectionSource Projections;
        public readonly CommandSet Commands;
        public readonly SeamSession Session;
        public readonly List<WireMessage> Recorded = [];
        public readonly List<SeamText> Requests = [];
        public readonly List<SeamText> Answers = [];

        public Rig(byte[] rom, string image)
        {
            Projections = new ProjectionSource(Host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
            Commands = new CommandSet(Host, Projections, rom);
            Session = new SeamSession(Host, Projections, Commands);
        }

        public SeamText Send(SeamText request)
        {
            WireMessage wire = WireMessage.Text(request);
            Requests.Add(request);
            Recorded.Add(wire);
            ImmutableArray<WireMessage> answers = Session.Receive(wire);
            SeamText? decoded = null;
            foreach (WireMessage answer in answers)
            {
                Recorded.Add(answer);
                if (!answer.Binary)
                {
                    decoded = SeamCodec.Decode(answer.TextOrThrow());
                    Answers.Add(decoded);
                }
            }

            return decoded ?? new SeamText(SeamType.Error, Error: "no answer");
        }

        public void Dispose() => Host.Dispose();

        public SeamText Command(int id, string name, string? argument = null) =>
            Send(new SeamText(SeamType.Command, Id: id, Name: name, Argument: argument));

        public SeamText Project(int id, string kind, string? argument = null) =>
            Send(new SeamText(SeamType.Projection, Id: id, Kind: kind, Argument: argument));
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");
        if (!condition)
        {
            _failures++;
        }
    }

    static JsonElement Value(SeamText answer)
    {
        if (answer.Value is null)
        {
            throw new InvalidOperationException($"no value in the answer ({answer.Error ?? answer.Type.ToString()})");
        }

        using JsonDocument document = JsonDocument.Parse(answer.Value);
        return document.RootElement.Clone();
    }

    // =========================================================================================
    // 1. the machine that is off
    // =========================================================================================
    static void OffPhase(byte[] rom, string image)
    {
        Console.WriteLine("1. a machine that is off — every verb refuses by name, every projection says power: off");

        using Rig rig = new(rom, image);

        SeamText state = rig.Project(1, "debug-state");
        Check(state.Type == SeamType.ProjectionAnswer && state.Error is null && Value(state).GetProperty("power").GetString() == "off" &&
              !Value(state).GetProperty("paused").GetBoolean() && !Value(state).GetProperty("conditionPaused").GetBoolean(),
            "debug-state answers power: off, no host pause and no condition pause",
            state.Value ?? state.Error ?? "(none)");

        SeamText cpu = rig.Project(2, "debug-cpu");
        Check(cpu.Error is null && Value(cpu).GetProperty("power").GetString() == "off" && !Value(cpu).TryGetProperty("pc", out _),
            "debug-cpu answers power: off and invents no register",
            cpu.Value ?? cpu.Error ?? "(none)");

        SeamText mem = rig.Project(3, "debug-mem", "0x400:8");
        Check(mem.Error is null && Value(mem).GetProperty("power").GetString() == "off",
            "debug-mem answers power: off for a machine that is off",
            mem.Value ?? mem.Error ?? "(none)");

        SeamText disk = rig.Project(4, "debug-disk");
        Check(disk.Error is null && Value(disk).GetProperty("power").GetString() == "off",
            "debug-disk answers power: off", disk.Value ?? disk.Error ?? "(none)");

        SeamText input = rig.Project(5, "debug-input");
        Check(input.Error is null && Value(input).GetProperty("power").GetString() == "off",
            "debug-input answers power: off", input.Value ?? input.Error ?? "(none)");

        SeamText poke = rig.Command(6, "debug-poke", "0x400:4e71");
        Check(!poke.Ok && poke.Error == "debug-poke: the machine is off", "debug-poke refuses while the machine is off",
            poke.Error ?? "accepted");

        SeamText armed = rig.Command(7, "debug-break", "time:100");
        Check(!armed.Ok && armed.Error == "debug-break: the machine is off", "debug-break refuses while the machine is off",
            armed.Error ?? "accepted");

        SeamText disasm = rig.Command(8, "debug-disasm", "0x400:2");
        Check(!disasm.Ok && disasm.Error == "debug-disasm: the machine is off", "debug-disasm refuses while the machine is off",
            disasm.Error ?? "accepted");

        SeamText memCommand = rig.Command(9, "debug-mem", "0x400:2");
        Check(!memCommand.Ok && memCommand.Error == "debug-mem: the machine is off", "debug-mem refuses while the machine is off",
            memCommand.Error ?? "accepted");
    }

    // =========================================================================================
    // 2. the machine is on: the live views
    // =========================================================================================
    static void LivePhase(byte[] rom, string image)
    {
        Console.WriteLine("2. a machine that is on — the live views and the two memory verbs");

        using Rig rig = new(rom, image);
        rig.Host.PowerOn(rom, FrameMonitor.Colour);
        for (int frame = 0; frame < 3; frame++)
        {
            rig.Host.Tick();
        }

        SeamText state = rig.Project(10, "debug-state");
        JsonElement stateRoot = Value(state);
        long machineTime = stateRoot.GetProperty("machineTime").GetInt64();
        Check(stateRoot.GetProperty("power").GetString() == "on" && !stateRoot.GetProperty("paused").GetBoolean() &&
              !stateRoot.GetProperty("conditionPaused").GetBoolean() &&
              stateRoot.GetProperty("frames").GetInt64() == 3 && machineTime > 0 &&
              stateRoot.GetProperty("pc").GetUInt32() == rig.Host.Machine!.View.Cpu.PC,
            "debug-state answers power on, no pause, the frame count, the machine time and the PC",
            $"{state.Value}");

        SeamText cpu = rig.Project(11, "debug-cpu");
        JsonElement cpuRoot = Value(cpu);
        JsonElement next = cpuRoot.GetProperty("next");
        uint pc = cpuRoot.GetProperty("pc").GetUInt32();
        uint instruction = rig.Host.Machine!.View.Cpu.InstructionAddress;
        ushort ird = rig.Host.Machine.View.Cpu.Ird;
        string nextText = next.GetProperty("text").GetString() ?? "";
        Check(cpuRoot.GetProperty("power").GetString() == "on" &&
              cpuRoot.TryGetProperty("d0", out _) && cpuRoot.TryGetProperty("a6", out _) &&
              cpuRoot.TryGetProperty("sp", out _) && cpuRoot.TryGetProperty("usp", out _) &&
              cpuRoot.TryGetProperty("ssp", out _) && cpuRoot.TryGetProperty("sr", out _) &&
              cpuRoot.GetProperty("stack").GetArrayLength() == 8 &&
              pc == rig.Host.Machine.View.Cpu.PC &&
              next.GetProperty("address").GetUInt32() == instruction &&
              next.GetProperty("words").GetArrayLength() > 0 &&
              next.GetProperty("words")[0].GetString() == ird.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) &&
              nextText.Length > 0,
            "debug-cpu answers the registers, SR, PC (the adder), the next instruction at the CPU's own address (AT) with its first word the word being executed (IRD), and the eight stack longs",
            $"pc=${pc:X6} at=${instruction:X6} ird=${ird:X4} next={nextText} [{next.GetProperty("words")}]");

        // debug-mem, the verb: the bytes and each cell's history, the bytes equal to the machine's RAM.
        SeamText mem = rig.Command(12, "debug-mem", "0x00000400:16");
        JsonElement memRoot = Value(mem);
        string bytesHex = memRoot.GetProperty("bytes").GetString() ?? "";
        var expected = new byte[16];
        rig.Host.Machine!.PeekBytes(0x400, expected);
        JsonElement cells = memRoot.GetProperty("cells");
        bool cellsShape = cells.GetArrayLength() == 16;
        for (int index = 0; index < cells.GetArrayLength(); index++)
        {
            JsonElement cell = cells[index];
            if (cell.GetProperty("address").GetUInt32() != 0x400u + (uint)index ||
                !cell.TryGetProperty("value", out _) || !cell.TryGetProperty("setAt", out _) ||
                !cell.TryGetProperty("previous", out _) || !cell.TryGetProperty("previousSetAt", out _) ||
                cell.GetProperty("value").GetInt32() != expected[index])
            {
                cellsShape = false;
            }
        }

        Check(mem.Ok && bytesHex == Convert.ToHexString(expected).ToLowerInvariant() && cellsShape,
            "debug-mem answers the bytes and one history row per cell — value, setAt, previous, previousSetAt",
            $"{memRoot.GetProperty("length").GetInt32()} bytes ${bytesHex[..Math.Min(16, bytesHex.Length)]}…, {cells.GetArrayLength()} cells");

        // debug-mem, the projection: a window around an address, and the default window at PC.
        SeamText window = rig.Project(13, "debug-mem", "0x00000400:8");
        JsonElement windowRoot = Value(window);
        Check(window.Error is null && windowRoot.GetProperty("length").GetInt32() == 8 &&
              windowRoot.GetProperty("words").GetArrayLength() == 4 &&
              windowRoot.GetProperty("cells").GetArrayLength() == 8 &&
              windowRoot.GetProperty("bytes").GetString() == Convert.ToHexString(expected.AsSpan(0, 8)).ToLowerInvariant(),
            "the debug-mem projection answers a window around an address: bytes, words and per-cell history",
            window.Value ?? window.Error ?? "(none)");

        SeamText defaultWindow = rig.Project(14, "debug-mem");
        Check(defaultWindow.Error is null && Value(defaultWindow).GetProperty("length").GetInt32() == 64 &&
              (Value(defaultWindow).GetProperty("address").GetUInt32() & 1u) == 0,
            "debug-mem with no argument answers a 64-byte window at the current PC, word-aligned",
            defaultWindow.Value ?? defaultWindow.Error ?? "(none)");

        SeamText badWindow = rig.Project(15, "debug-mem", "zz:8");
        Check(badWindow.Error is not null && badWindow.Error.StartsWith("debug-mem: 'zz' is not a hexadecimal address", StringComparison.Ordinal),
            "a malformed debug-mem window is a named error, never a null shape",
            badWindow.Error ?? "accepted");

        SeamText badLength = rig.Project(16, "debug-mem", "0x400:0");
        Check(badLength.Error is not null && badLength.Error.Contains("is not a byte count in 1…256", StringComparison.Ordinal),
            "a debug-mem window length outside 1…256 is a named error",
            badLength.Error ?? "accepted");

        // debug-disasm: the next instructions at the PC, each with its address and words.
        SeamText disasm = rig.Command(17, "debug-disasm", $"0x{pc:X}:3");
        JsonElement disasmRoot = Value(disasm);
        JsonElement rows = disasmRoot.GetProperty("instructions");
        JsonElement firstRow = rows[0];
        bool wordsMatch = firstRow.GetProperty("words")[0].GetString() == rig.Host.Machine.View.ReadWord(pc).ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        Check(disasm.Ok && rows.GetArrayLength() == 3 && firstRow.GetProperty("address").GetUInt32() == pc && wordsMatch &&
              (firstRow.GetProperty("text").GetString() ?? "").Length > 0 &&
              rows[1].GetProperty("address").GetUInt32() > pc,
            "debug-disasm answers the next three instructions from the PC, each with its address, words and text",
            $"{firstRow.GetProperty("address")} {firstRow.GetProperty("words")} {firstRow.GetProperty("text")}");

        // debug-disk and debug-input: the shapes.
        SeamText disk = rig.Project(18, "debug-disk");
        JsonElement diskRoot = Value(disk);
        JsonElement fdc = diskRoot.GetProperty("fdc");
        Check(disk.Error is null && diskRoot.GetProperty("power").GetString() == "on" &&
              fdc.TryGetProperty("track", out _) && fdc.TryGetProperty("sector", out _) &&
              fdc.TryGetProperty("command", out _) && fdc.TryGetProperty("status", out _) &&
              fdc.TryGetProperty("commands", out _) &&
              diskRoot.GetProperty("dma").TryGetProperty("address", out _) &&
              diskRoot.GetProperty("drives").GetArrayLength() == 2 &&
              diskRoot.TryGetProperty("ledgerRows", out _) && diskRoot.GetProperty("ledger").ValueKind == JsonValueKind.Array,
            "debug-disk answers the FDC registers, the DMA, both drives and the sector-ledger box",
            $"{fdc} ledgerRows={diskRoot.GetProperty("ledgerRows").GetInt32()}");

        SeamText input = rig.Project(19, "debug-input");
        JsonElement inputRoot = Value(input);
        Check(input.Error is null && inputRoot.GetProperty("power").GetString() == "on" &&
              inputRoot.GetProperty("acia").TryGetProperty("controlRegister", out _) &&
              inputRoot.TryGetProperty("bytesReceived", out _) &&
              inputRoot.GetProperty("bytes").GetArrayLength() == Math.Min(inputRoot.GetProperty("bytesReceived").GetInt32(), ProjectionSource.DebugLedgerRows) &&
              inputRoot.TryGetProperty("vectors", out _) &&
              inputRoot.GetProperty("vectors").GetArrayLength() == Math.Min(inputRoot.GetProperty("vectorCount").GetInt32(), ProjectionSource.DebugLedgerRows),
            "debug-input answers the keyboard ACIA state, its received-byte box and the vector installs",
            $"bytesReceived={inputRoot.GetProperty("bytesReceived").GetInt32()} vectors={inputRoot.GetProperty("vectorCount").GetInt32()}");
    }

    // =========================================================================================
    // 3. the break: arm, fire, hold, poke, clear
    // =========================================================================================
    static void BreakPhase(byte[] rom, string image)
    {
        Console.WriteLine("3. the break — a condition fires, holds the machine, a poke lands only while paused, clear resumes");

        using Rig rig = new(rom, image);
        rig.Host.PowerOn(rom, FrameMonitor.Colour);
        rig.Host.Tick();

        SeamText arm = rig.Command(20, "debug-break", "time:5000");
        JsonElement armRoot = Value(arm);
        Check(arm.Ok && armRoot.GetProperty("armed").GetString() == "time:5000" &&
              !armRoot.GetProperty("conditionPaused").GetBoolean() &&
              rig.Host.ArmedBreak == "time:5000",
            "debug-break time:5000 arms the condition and answers the paused state and the instant",
            $"{arm.Value}");

        SeamText run = rig.Command(21, "run-ticks", "20000");
        Check(run.Ok && rig.Host.ConditionPaused,
            "the next run stops where the condition holds the engine — conditionPaused is true",
            $"{run.Value} conditionPaused={rig.Host.ConditionPaused}");

        SeamText stopped = rig.Project(22, "debug-state");
        JsonElement stoppedRoot = Value(stopped);
        long stoppedAt = stoppedRoot.GetProperty("machineTime").GetInt64();
        Check(stoppedRoot.GetProperty("conditionPaused").GetBoolean() &&
              stoppedRoot.GetProperty("armed").ValueKind == JsonValueKind.Null &&
              stoppedAt >= 5000,
            "debug-state names the condition pause, the instant stopped at, and a one-shot break already cleared",
            $"{stopped.Value}");

        long beforeTick = stoppedAt;
        bool ticked = rig.Host.Tick();
        Check(!ticked && rig.Host.MachineTime == beforeTick,
            "a tick does not advance a machine the condition holds",
            $"tick returned {ticked}, machineTime ${rig.Host.MachineTime} against ${beforeTick}");

        SeamText resetRefused = rig.Command(23, "reset");
        Check(!resetRefused.Ok && resetRefused.Error == "reset: the machine is paused — resume it first",
            "reset refuses while the condition pause holds", resetRefused.Error ?? "accepted");

        SeamText poke = rig.Command(24, "debug-poke", "0x00004000:4e71");
        Check(poke.Ok && Value(poke).GetProperty("bytes").GetString() == "4e71",
            "debug-poke lands while the machine is paused", poke.Value ?? poke.Error ?? "(none)");
        SeamText readBack = rig.Command(25, "debug-mem", "0x00004000:2");
        Check(readBack.Ok && Value(readBack).GetProperty("bytes").GetString() == "4e71",
            "the poked bytes read back through debug-mem",
            readBack.Value ?? readBack.Error ?? "(none)");

        SeamText clear = rig.Command(26, "debug-break-clear");
        Check(clear.Ok && !Value(clear).GetProperty("conditionPaused").GetBoolean() && !rig.Host.ConditionPaused,
            "debug-break-clear releases the condition pause and leaves the machine runnable",
            clear.Value ?? clear.Error ?? "(none)");

        // The poke refused while the machine runs.
        SeamText pokeRunning = rig.Command(27, "debug-poke", "0x00004000:4e71");
        Check(!pokeRunning.Ok && pokeRunning.Error == "debug-poke: the machine is running — pause it or set a break first",
            "debug-poke refuses while the machine runs, with the reason",
            pokeRunning.Error ?? "accepted");

        // The host pause is the second way to stop for a poke; resume clears both pauses.
        rig.Command(28, "pause");
        SeamText pokePaused = rig.Command(29, "debug-poke", "0x00004002:6000");
        rig.Command(30, "resume");
        Check(pokePaused.Ok && Value(pokePaused).GetProperty("bytes").GetString() == "6000" && !rig.Host.HostPaused,
            "the host pause also stops the machine for a poke, and resume releases the host pause",
            pokePaused.Value ?? pokePaused.Error ?? "(none)");

        // Malformed pokes.
        SeamText badPoke = rig.Command(31, "debug-poke", "0x4000:xyz");
        SeamText noColon = rig.Command(32, "debug-poke", "4e71");
        SeamText outside = rig.Command(33, "debug-poke", "0x00100000:4e71");
        rig.Command(34, "pause");
        SeamText badPokePaused = rig.Command(35, "debug-poke", "0x4000:xyz");
        SeamText noColonPaused = rig.Command(36, "debug-poke", "4e71");
        SeamText outsidePaused = rig.Command(37, "debug-poke", "0x00100000:4e71");
        rig.Command(38, "resume");
        Check(!badPokePaused.Ok && (badPokePaused.Error ?? "").Contains("even run of hexadecimal digits", StringComparison.Ordinal) &&
              !noColonPaused.Ok && (noColonPaused.Error ?? "").Contains("is not '<addr>:<hexbytes>'", StringComparison.Ordinal) &&
              !outsidePaused.Ok && (outsidePaused.Error ?? "").Contains("outside the machine's RAM", StringComparison.Ordinal),
            "a malformed poke is refused by name: odd hex digits, no range, an address outside RAM",
            $"{badPokePaused.Error} | {noColonPaused.Error} | {outsidePaused.Error}");
        _ = badPoke;
        _ = noColon;
        _ = outside;

        // The closed set of descriptors, each refusal naming its reason.
        var refusals = new List<(string Descriptor, string Expected)>
        {
            ("nope:1", "is not one of time:<instant>, chip:<i>:<n>, pc:<addr>, mem:<addr>, record:<wire>"),
            ("time:-1", "is not a non-negative instant"),
            ("chip:99:1", "is not one of the machine's"),
            ("chip:0:0", "is not 'chip:<index>:<steps>' with positive steps"),
            ("pc:zz", "is not a hexadecimal address"),
            ("mem:0x400000", "is outside the RAM window"),
            ("record:no-such-wire", "is not a wire or channel of the machine"),
        };
        int refused = 0;
        var reasons = new List<string>();
        int id = 40;
        foreach ((string descriptor, string expected) in refusals)
        {
            SeamText answer = rig.Command(id++, "debug-break", descriptor);
            if (!answer.Ok && (answer.Error ?? "").Contains(expected, StringComparison.Ordinal))
            {
                refused++;
            }
            else
            {
                reasons.Add($"{descriptor}: {answer.Error ?? "accepted"}");
            }
        }

        Check(refused == refusals.Count, "every break descriptor outside the closed set is refused with its own reason",
            refused == refusals.Count ? $"{refused} refusals" : string.Join("; ", reasons));

        // Every valid descriptor arms.
        int armed = 0;
        var invalid = new List<string>();
        foreach (string descriptor in new[] { "time:100000", "chip:2:5", "pc:0x1000", "mem:0x4000", "record:FDC command" })
        {
            SeamText answer = rig.Command(id++, "debug-break", descriptor);
            if (answer.Ok)
            {
                armed++;
            }
            else
            {
                invalid.Add($"{descriptor}: {answer.Error}");
            }

            rig.Command(id++, "debug-break-clear");
        }

        Check(armed == 5, "every descriptor of the closed set arms a real engine condition",
            armed == 5 ? "time, chip, pc, mem and record armed" : string.Join("; ", invalid));

        // A chip condition fires on the next run.
        rig.Command(id++, "debug-break", "chip:2:5");
        rig.Command(id++, "run-ticks", "100000");
        Check(rig.Host.ConditionPaused, "a chip:<i>:<n> condition fires on the next run",
            $"conditionPaused={rig.Host.ConditionPaused} at ${rig.Host.MachineTime}");
        rig.Command(id++, "debug-break-clear");

        // `resume` is the second way out of a condition pause (design §8: resume also clears a condition pause).
        rig.Command(id++, "debug-break", "time:5000");
        rig.Command(id++, "run-ticks", "20000");
        bool heldByResumeCase = rig.Host.ConditionPaused;
        rig.Command(id++, "resume");
        Check(heldByResumeCase && !rig.Host.ConditionPaused,
            "resume releases a condition pause as well as the host pause",
            $"before resume conditionPaused={heldByResumeCase}, after {rig.Host.ConditionPaused}");

        // The fake transport's transcript: every recorded message decodes to the same bytes.
        byte[] transcript = SeamTranscript.Record(rig.Recorded);
        ImmutableArray<WireMessage> decoded = SeamTranscript.Decode(transcript);
        int differed = 0;
        int text = 0;
        for (int index = 0; index < decoded.Length && index < rig.Recorded.Count; index++)
        {
            if (decoded[index].Binary || !decoded[index].Bytes.AsSpan().SequenceEqual(rig.Recorded[index].Bytes))
            {
                differed++;
            }
            else
            {
                text++;
                SeamText parsed = SeamCodec.Decode(decoded[index].TextOrThrow());
                if (SeamCodec.Encode(parsed) != decoded[index].TextOrThrow())
                {
                    differed++;
                }
            }
        }

        Check(differed == 0 && text == rig.Recorded.Count,
            "every debug request and answer re-encodes to the same bytes — the codec carries the new verbs and their arguments",
            $"{text} text messages, {differed} differing, {transcript.Length} bytes");

        // No payload names a host path.
        int pathHits = 0;
        var offending = new List<string>();
        foreach (SeamText answer in rig.Answers)
        {
            if (answer.Value is { } value && NamesAPath(value))
            {
                pathHits++;
                offending.Add(value.Length > 80 ? value[..80] : value);
            }

            if (answer.Error is { } error && NamesAPath(error))
            {
                pathHits++;
                offending.Add(error);
            }
        }

        Check(pathHits == 0, "no debug payload or refusal names a host path",
            pathHits == 0 ? $"{rig.Answers.Count} answers scanned" : string.Join(" | ", offending));
    }

    // =========================================================================================
    // 3b. a mounted disk: the sector ledger the observer captured reaches the debug-disk projection
    // =========================================================================================
    static void DiskPhase(byte[] rom, string image)
    {
        Console.WriteLine("3b. a mounted disk — the observed sector ledger rows reach the debug-disk projection");

        string diskPath = Path.Combine(Path.GetTempPath(), $"the-st-seam-debug-{Environment.ProcessId}.st");
        File.WriteAllBytes(diskPath, MountableDisk());
        try
        {
            using Rig rig = new(rom, image);
            LoadedImage mounted = DiskImageLoader.Open(diskPath);
            rig.Host.Insert(0, mounted);
            rig.Host.PowerOn(rom, FrameMonitor.Colour);

            // TOS probes the floppy at its own timeouts; tick until a read is on the ledger (or give up).
            int frames = 0;
            while (frames < 400 && rig.Host.Debugger!.Disk.Ledger.Rows.Length == 0)
            {
                rig.Host.Tick();
                frames++;
            }

            SeamText disk = rig.Project(60, "debug-disk");
            JsonElement root = Value(disk);
            int rows = root.GetProperty("ledgerRows").GetInt32();
            JsonElement ledger = root.GetProperty("ledger");
            bool ok = false;
            string measured = $"{rows} row(s) after {frames} frames";
            if (rows > 0 && ledger.GetArrayLength() > 0)
            {
                JsonElement last = ledger[ledger.GetArrayLength() - 1];
                ok = ledger.GetArrayLength() == Math.Min(rows, ProjectionSource.DebugLedgerRows) &&
                     last.GetProperty("sector").GetInt32() >= 1 &&
                     last.GetProperty("dmaAddress").GetUInt32() > 0 &&
                     last.GetProperty("pc").GetUInt32() >= 0xE00000;
                measured += $"; last: track {last.GetProperty("track").GetInt32()}, sector {last.GetProperty("sector").GetInt32()}, dma ${last.GetProperty("dmaAddress").GetUInt32():X6}, pc ${last.GetProperty("pc").GetUInt32():X6}";
            }

            Check(ok,
                "debug-disk answers the sector rows the host observer captured at the read commands' own boundaries",
                measured);

            Check(root.GetProperty("drives")[0].GetProperty("present").GetBoolean(),
                "debug-disk answers the mounted drive as present",
                $"drive 0 present={root.GetProperty("drives")[0].GetProperty("present").GetBoolean()}, track {root.GetProperty("drives")[0].GetProperty("track").GetInt32()}");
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

    /// <summary>
    /// A literal 720 KB ST disk: a valid BPB, two FATs, an empty root, and a bootable boot sector
    /// (checksum $1234) whose loader issues one Read Sector of track 0, side 0, sector 2 to DMA
    /// $080000 and returns — the same construction check-debugger boots to the desktop.
    /// </summary>
    static byte[] MountableDisk()
    {
        const int sector = 512;
        const int tracks = 80;
        const int sides = 2;
        const int sectorsPerTrack = 9;
        var disk = new byte[tracks * sides * sectorsPerTrack * sector];
        Span<byte> boot = disk.AsSpan(0, sector);
        boot[0] = 0x60;
        boot[1] = 0x3C;
        boot[0x0B] = 0x00; boot[0x0C] = 0x02;       // bytes/sector = 512 (LE)
        boot[0x0D] = 2;                              // sectors/cluster
        boot[0x0E] = 1; boot[0x0F] = 0;              // reserved sectors = 1
        boot[0x10] = 2;                              // FATs
        boot[0x11] = 0x70; boot[0x12] = 0x00;        // root entries = 112
        boot[0x13] = 0xA0; boot[0x14] = 0x05;        // total sectors = 1440
        boot[0x15] = 0xF9;                           // media descriptor
        boot[0x16] = 3; boot[0x17] = 0;              // sectors/FAT = 3
        boot[0x18] = 9; boot[0x19] = 0;              // sectors/track = 9
        boot[0x1A] = 2; boot[0x1B] = 0;              // heads = 2
        boot[0x26] = 0x29;
        "THE ST     "u8.CopyTo(boot[0x2B..0x36]);
        "FAT12   "u8.CopyTo(boot[0x36..0x3E]);

        var words = new List<ushort>();
        void MoveB(byte value, uint address)
        {
            words.Add(0x13FC);
            words.Add(value);
            words.Add((ushort)(address >> 16));
            words.Add((ushort)address);
        }

        void MoveW(ushort value, uint address)
        {
            words.Add(0x33FC);
            words.Add(value);
            words.Add((ushort)(address >> 16));
            words.Add((ushort)address);
        }

        // PSG: mixer as TOS leaves it, port A selects drive A and side 0.
        MoveB(0x07, 0xFF8800);
        MoveB(0xFF, 0xFF8802);
        MoveB(0x0E, 0xFF8800);
        MoveB(0xBD, 0xFF8802);

        // One Read Sector: DMA $080000, track 0, side 0, sector 2 — the sequence check-debugger uses.
        MoveB(0x00, 0xFF860D);
        MoveB(0x00, 0xFF860B);
        MoveB(0x08, 0xFF8609);
        MoveW(0x0010, 0xFF8606);
        MoveW(1, 0xFF8604);
        MoveW(0x0002, 0xFF8606);
        MoveW(0, 0xFF8604);
        MoveW(0x0004, 0xFF8606);
        MoveW(2, 0xFF8604);
        MoveW(0x0000, 0xFF8606);
        MoveW(0x0080, 0xFF8604);       // Read Sector, spin-up wait

        // A short wait (dbra), then return to TOS.
        words.Add(0x303C);             // move.w #count,d0
        words.Add(0x0008);
        words.Add(0x51C8);             // dbra d0,loop
        words.Add(0xFFFE);
        words.Add(0x4E75);             // rts

        var code = new byte[words.Count * 2];
        for (int index = 0; index < words.Count; index++)
        {
            code[index * 2] = (byte)(words[index] >> 8);
            code[index * 2 + 1] = (byte)(words[index] & 0xFF);
        }

        if (0x3E + code.Length > 510)
        {
            throw new InvalidOperationException("the boot loader does not fit in the sector");
        }

        code.CopyTo(disk, 0x3E);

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

    static bool NamesAPath(string text) =>
        text.Contains("/tmp", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("/opt/", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("/home/", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("roms/", StringComparison.OrdinalIgnoreCase) ||
        text.Contains(":\\", StringComparison.Ordinal);

    // =========================================================================================
    // 4. the shapes are stable across two runs of the same steps
    // =========================================================================================
    static void StabilityPhase(byte[] rom, string image)
    {
        Console.WriteLine("4. two runs of the same steps — the same shapes and the same values");

        string[] first = Snapshot(rom, image);
        string[] second = Snapshot(rom, image);
        int either = 0;
        int same = 0;
        for (int index = 0; index < first.Length; index++)
        {
            if (first[index] == second[index])
            {
                same++;
            }
            else
            {
                either++;
            }
        }

        Check(same == first.Length && first.Length == 5,
            "the five debug projections answer byte-identically across two runs of the same boot and ticks",
            $"{same} of {first.Length} equal, {either} differing");
    }

    static string[] Snapshot(byte[] rom, string image)
    {
        using Rig rig = new(rom, image);
        rig.Host.PowerOn(rom, FrameMonitor.Colour);
        for (int frame = 0; frame < 2; frame++)
        {
            rig.Host.Tick();
        }

        return
        [
            rig.Project(1, "debug-state").Value ?? "",
            rig.Project(2, "debug-cpu").Value ?? "",
            rig.Project(3, "debug-mem", "0x00000400:16").Value ?? "",
            rig.Project(4, "debug-disk").Value ?? "",
            rig.Project(5, "debug-input").Value ?? "",
        ];
    }

    static void End()
    {
        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "seam-debug PASS — the five verbs and five projections over a fake transport: refusals named, no host paths, shapes stable"
            : $"seam-debug FAIL — {_failures} assertion(s)");
    }
}
