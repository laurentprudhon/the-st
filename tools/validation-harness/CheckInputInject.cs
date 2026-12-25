// ============================================================================================
// check-input-inject — #490 (design/analysis-toolchain.md §6, §7.1, §9): raw IKBD traffic on a
// floppy boot and the ACIA ledger — the S4 input instrument.
//
//   1. the raw schedule parser: MAKE:DOWN:UP and PORT:LEVELS:DOWN:UP, every named refusal
//      (a malformed triple, a make above $7F, a port outside 0..1, a level byte with bits 4-6,
//      a down frame not below its up frame, a frame outside [0, frames));
//   2. a bare machine's literal handler: the polling program at $3000 (ACIA $96 at $FFFC00,
//      vector $118 installed) reads $FFFC02 and stores the byte at $400; one scancode make/break
//      and one port-1 stick $80 trigger + release through the raw path — the ledger's bytes
//      ($FF header + $80 record, the make and its break), each read attributed to the handler's
//      own range, the state byte changed, the uninjected control run untouched;
//   3. the CLI leg: a literal ROM loader reads the floppy's boot sector to $080000 and jumps to
//      it; the boot sector is the ACIA polling program. `keys <rom> --floppy <disk> --frames 60
//      --scancode 0x14:40:41 --stick 1:0x80:44:45 --out <file>` exits 0, the injected[] rows name
//      the raw schedule, the payload is byte-stable and free of host paths, the ledger's bytes are
//      attributed to the boot program's reading PC, and the same command without --floppy logs
//      no byte at all (the disk is the program's source).
// ============================================================================================

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Inputs;
using TheST.Emulator.Debugger;
using TheST.Emulator.Media;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class InputInjectChecks
{
    // The bare-machine fixture and the boot-disk fixture share their program shape: the ACIA
    // control byte, the status poll and the data read that stores at $400.
    const uint ProgramBase = 0x0000_3000;
    const uint StateAddress = 0x0000_0400;
    const uint BootBase = 0x0008_0000;
    const int BootCodeOffset = 0x40;
    const int Frames = 60;
    const int ScancodeDown = 40;
    const int ScancodeUp = 41;
    const int StickDown = 44;
    const int StickUp = 45;

    static int _failures;

    static readonly TimeSpan Budget = TimeSpan.FromSeconds(120);

    internal static int Run()
    {
        _failures = 0;
        Stopwatch watch = Stopwatch.StartNew();
        Console.WriteLine("check-input-inject — #490: raw IKBD traffic on a floppy boot, the ACIA ledger");
        Console.WriteLine();

        TheRawScheduleParser();
        Console.WriteLine();
        TheBareMachineRawInjection();
        Console.WriteLine();
        TheCliFloppyBoot();

        Console.WriteLine();
        Console.WriteLine($"census/timing: {watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s of the stated {Budget.TotalSeconds:0} s budget");
        Check(watch.Elapsed <= Budget, $"the check ran inside its stated {Budget.TotalSeconds:0} s budget",
            $"{watch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");
        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-input-inject PASS");
            return 0;
        }

        Console.WriteLine($"check-input-inject FAIL — {_failures} failing");
        return 1;
    }

    static void Check(bool condition, string assertion, string measured = "")
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        if (measured.Length > 0)
        {
            Console.WriteLine($"         {measured}");
        }
    }

    static string Hex(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);

    // =========================================================================================
    // 1. the raw schedule parser
    // =========================================================================================

    static void TheRawScheduleParser()
    {
        Console.WriteLine("1. the raw schedule — MAKE:DOWN:UP and PORT:LEVELS:DOWN:UP, with the named refusals");

        long frameTicks = TheST.Machine.Ticks.Frame;
        RawInjection scancode = RawInjection.ParseScancode("0x14:5:6", 12);
        Check(scancode.Kind == RawInjectionKind.Scancode && scancode.Value == 0x14 && scancode.Port == -1
              && scancode.DownFrame == 5 && scancode.UpFrame == 6
              && scancode.DownInstant(frameTicks) == 5 * frameTicks && scancode.UpInstant(frameTicks) == 6 * frameTicks,
            "scancode 0x14:5:6 parses to the make byte and the frame instants",
            $"kind {scancode.Kind}, make ${scancode.Value:X2}, frames {scancode.DownFrame}/{scancode.UpFrame}");

        RawInjection stick = RawInjection.ParseStick("1:$80:7:8", 12);
        Check(stick.Kind == RawInjectionKind.Stick && stick.Port == 1 && stick.Value == 0x80
              && stick.DownFrame == 7 && stick.UpFrame == 8,
            "stick 1:$80:7:8 parses to the port, the record byte and the frame instants",
            $"kind {stick.Kind}, port {stick.Port}, levels ${stick.Value:X2}, frames {stick.DownFrame}/{stick.UpFrame}");

        string shortScan = Refusal("scancode", "0x14:5", 12);
        string longScan = Refusal("scancode", "0x14:5:6:7", 12);
        string shortStick = Refusal("stick", "1:0x80:7", 12);
        Check(shortScan.Contains("MAKE:DOWN:UP", StringComparison.Ordinal)
              && longScan.Contains("MAKE:DOWN:UP", StringComparison.Ordinal)
              && shortStick.Contains("PORT:LEVELS:DOWN:UP", StringComparison.Ordinal),
            "a malformed triple is refused by name",
            shortScan);

        string highMake = Refusal("scancode", "0x80:5:6", 12);
        string badPort = Refusal("stick", "2:0x80:7:8", 12);
        Check(highMake.Contains("0x7F", StringComparison.Ordinal) && badPort.Contains("0..1", StringComparison.Ordinal),
            "a make above $7F and a port outside 0..1 are refused by name",
            $"{highMake} | {badPort}");

        string flat = Refusal("scancode", "0x14:6:6", 12);
        string past = Refusal("stick", "1:0x80:7:12", 12);
        string negative = Refusal("scancode", "0x14:-1:5", 12);
        Check(flat.Contains("not below", StringComparison.Ordinal)
              && past.Contains("[0, 12)", StringComparison.Ordinal)
              && negative.Contains("[0, 12)", StringComparison.Ordinal),
            "a down frame not below its up frame, and a frame outside [0, frames), are refused by name",
            $"{flat} | {past} | {negative}");

        string spareBits = Refusal("stick", "1:0x10:7:8", 12);
        Check(spareBits.Contains("bits 4-6", StringComparison.Ordinal),
            "a level byte with bits 4-6 set is refused: the record carries bits 0-3 and bit 7 only",
            spareBits);
    }

    static string Refusal(string option, string text, int frames)
    {
        try
        {
            _ = option == "scancode" ? RawInjection.ParseScancode(text, frames) : RawInjection.ParseStick(text, frames);
            return "accepted";
        }
        catch (ArgumentException exception)
        {
            return exception.Message;
        }
    }

    // =========================================================================================
    // 2. the bare-machine handler through the raw path
    // =========================================================================================

    static void TheBareMachineRawInjection()
    {
        Console.WriteLine("2. the bare-machine handler — a scancode and a port-1 stick record, attributed to the polling PC");

        long frameTicks = TheST.Machine.Ticks.Frame;
        var injected = new InjectBench();
        var control = new InjectBench();
        var debugger = new MachineDebugger(injected.Machine.Engine, injected.Machine.View);
        injected.Start();
        control.Start();

        RawInjection scancode = RawInjection.ParseScancode("0x14:5:6", 12);
        RawInjection stick = RawInjection.ParseStick("1:0x80:8:9", 12);

        debugger.RunTo(scancode.DownInstant(frameTicks));
        control.RunTo(scancode.DownInstant(frameTicks));
        byte controlBefore = control.Machine.PeekByte(StateAddress);
        byte injectedBefore = injected.Machine.PeekByte(StateAddress);
        Check(controlBefore == injectedBefore,
            "both runs' handler state byte is the same before the schedule — the control is the reference",
            $"state ${controlBefore:X2} in both");

        scancode.Post(injected.Machine.Controllers, scancode.DownInstant(frameTicks), down: true);
        debugger.RunTo(scancode.UpInstant(frameTicks));
        scancode.Post(injected.Machine.Controllers, scancode.UpInstant(frameTicks), down: false);
        debugger.RunTo(8 * frameTicks);
        control.RunTo(8 * frameTicks);

        byte afterScancode = injected.Machine.PeekByte(StateAddress);
        Check(afterScancode == 0x94,
            "the scancode's make then its break: the handler stored the break ($94) at $400",
            $"state ${afterScancode:X2}");

        stick.Post(injected.Machine.Controllers, stick.DownInstant(frameTicks), down: true);
        debugger.RunTo(stick.UpInstant(frameTicks));
        byte afterTrigger = injected.Machine.PeekByte(StateAddress);
        stick.Post(injected.Machine.Controllers, stick.UpInstant(frameTicks), down: false);
        debugger.RunTo(12 * frameTicks);
        control.RunTo(12 * frameTicks);

        Check(afterTrigger == 0x80,
            "the port-1 stick $80 trigger: the handler stored the record ($80) at $400",
            $"state ${afterTrigger:X2} after the trigger frame");

        byte controlAfter = control.Machine.PeekByte(StateAddress);
        Check(controlAfter == controlBefore,
            "the uninjected control run is untouched by the schedule",
            $"control state ${controlAfter:X2}, injected state ${injected.Machine.PeekByte(StateAddress):X2}");

        InputLedger ledger = debugger.Input.Ledger;
        byte[] values = ledger.Bytes.Select(entry => entry.Value).ToArray();
        bool allRead = ledger.Bytes.All(entry => entry.Read && entry.ReadingPc is not null);
        bool sequence = values.SequenceEqual(new byte[] { 0x14, 0x94, 0xFF, 0x80, 0xFF, 0x00 });
        Check(sequence && allRead,
            "the ledger holds the whole schedule: the make $14, its break $94, the $FF header + $80 stick record, the header + $00 release",
            $"{ledger.Bytes.Length} byte(s): {string.Join(" ", values.Select(value => value.ToString("X2", CultureInfo.InvariantCulture)))}");

        uint handlerStart = ProgramBase + (uint)(injected.LoopStartWord * 2);
        uint handlerEnd = ProgramBase + (uint)(injected.LoopEndWord * 2);
        bool inHandler = ledger.Bytes.All(entry => entry.ReadingPc is { } pc && pc >= handlerStart && pc <= handlerEnd);
        Check(inHandler,
            "every read is attributed to the polling PC inside the handler's own instruction range",
            $"handler range {Hex(handlerStart)}–{Hex(handlerEnd)}; reading PC(s) {string.Join(", ", ledger.Bytes.Select(entry => Hex(entry.ReadingPc ?? 0)).Distinct())}");

        InputKeyMap map = InputKeyMap.FromLedger(ledger);
        InputHandlerPc? handler = map.Handlers.FirstOrDefault(entry => entry.BytesRead == ledger.Bytes.Length
                                                                      && entry.Values.SequenceEqual(values));
        Check(handler is not null && map.Handlers.Length == 1 && handler.Pc >= handlerStart && handler.Pc <= handlerEnd,
            "the map groups the schedule's six bytes under the one reading PC — the handler that read them",
            handler is null ? "no single handler" : $"{Hex(handler.Pc)} read {handler.BytesRead} byte(s)");

        Check(map.Vectors.Any(vector => vector.Address == 0x118 && vector.Value == ProgramBase && vector.Bytes == 4),
            "the program's vector install ($118 = $00003000) is in the ledger's vectors",
            string.Join("; ", map.Vectors.Select(vector => $"{Hex(vector.Address)} = {Hex(vector.Value)}")));
    }

    /// <summary>
    /// A bare machine whose literal 68000 program programs the keyboard ACIA ($96), installs the
    /// IKBD vector $118 = $3000, sets the video base and $44E, then polls: while the ACIA has no
    /// receive-full it loops; when a byte is there it reads $FFFC02, stores it at $400 and at the
    /// screen's first byte, and loops again. (The InputBench pattern, check-input-map §3.)
    /// </summary>
    sealed class InjectBench
    {
        const uint ScreenBase = 0x000F_0000;
        readonly List<ushort> _words = [];
        readonly List<(int At, int Target)> _branches = [];
        readonly List<(int At, byte Opcode)> _branchOpcode = [];
        bool _started;

        public InjectBench()
        {
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            Put32(rom, 0, 0x0007_F000);      // SSP
            Put32(rom, 4, ProgramBase);      // PC — the program at RAM $3000
            Machine.LoadRom(rom);

            // ACIA control: RIE | RLTID | DIV64 | D8N1S, so the chip may offer bytes.
            MoveBImmAbs(0x96, 0x00FF_FC00);

            // Install the IKBD vector cell $118 = $00003000 (a long write: one VectorInstall).
            _words.Add(0x23FC);
            _words.Add(0x0000);
            _words.Add((ushort)ProgramBase);
            _words.Add(0x0000);
            _words.Add(0x0118);

            // Video base registers and TOS's _v_bas_ad ($44E).
            MoveBImmAbs((byte)((ScreenBase >> 16) & 0xFF), 0x00FF_8201);
            MoveBImmAbs((byte)((ScreenBase >> 8) & 0xFF), 0x00FF_8203);
            MoveBImmAbs((byte)(ScreenBase & 0xFF), 0x00FF_820D);
            MoveLImmAbs(ScreenBase, 0x0000_044E);

            LoopStartWord = _words.Count;

            // loop: move.b $FFFC00,d1 ; btst #0,d1 ; beq.s loop
            _words.Add(0x1239);
            _words.Add(0x00FF);
            _words.Add(0xFC00);
            _words.Add(0x0801);
            _words.Add(0x0000);
            EmitBranch(0x67, LoopStartWord);

            // move.b $FFFC02,d2 ; move.b d2,$400 ; move.b d2,ScreenBase ; bra.s loop
            ReadDataWord = _words.Count;
            _words.Add(0x1439);
            _words.Add(0x00FF);
            _words.Add(0xFC02);
            _words.Add(0x13C2);
            _words.Add(0x0000);
            _words.Add(0x0400);
            _words.Add(0x13C2);
            _words.Add((ushort)((ScreenBase >> 16) & 0xFFFF));
            _words.Add((ushort)(ScreenBase & 0xFFFF));
            EmitBranch(0x60, LoopStartWord);

            LoopEndWord = _words.Count;

            for (int index = 0; index < _branches.Count; index++)
            {
                (int at, int target) = _branches[index];
                int displacement = (target - at - 1) * 2;
                if (displacement is < -128 or > 127)
                {
                    throw new InvalidOperationException($"fixture branch out of range: {displacement}");
                }

                _words[at] = (ushort)((_branchOpcode[index].Opcode << 8) | (displacement & 0xFF));
            }
        }

        public MachineModel Machine { get; }
        public int LoopStartWord { get; }
        public int ReadDataWord { get; }
        public int LoopEndWord { get; }

        public void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _words.Count; index++)
            {
                ram[(int)ProgramBase + (index * 2)] = (byte)(_words[index] >> 8);
                ram[(int)ProgramBase + (index * 2) + 1] = (byte)_words[index];
            }

            Machine.SystemControlUnit.SyncLatchWrite(0x02, 0);
            Machine.Start();
        }

        public void RunTo(long instant) => Machine.Engine.Run(instant);

        void EmitBranch(byte opcode, int targetWord)
        {
            _branchOpcode.Add((0, opcode));
            _branches.Add((_words.Count, targetWord));
            _words.Add(0x0000);
        }

        void MoveBImmAbs(byte value, uint address)
        {
            _words.Add(0x13FC);
            _words.Add((ushort)value);
            _words.Add((ushort)(address >> 16));
            _words.Add((ushort)address);
        }

        void MoveLImmAbs(uint value, uint address)
        {
            _words.Add(0x23FC);
            _words.Add((ushort)(value >> 16));
            _words.Add((ushort)value);
            _words.Add((ushort)(address >> 16));
            _words.Add((ushort)address);
        }
    }

    // =========================================================================================
    // 3. the CLI leg: a literal ROM loader boots a literal .st whose boot program polls the ACIA
    // =========================================================================================

    static void TheCliFloppyBoot()
    {
        Console.WriteLine("3. CLI keys --floppy — the disk's boot program polls the ACIA; the raw schedule lands on its ledger");

        string directory = Path.Combine(Path.GetTempPath(), "keys-490-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            byte[] rom = BuildLoaderRom();
            (byte[] disk, uint readPc) = BuildBootDisk();
            string romPath = Path.Combine(directory, "loader-rom.bin");
            string diskPath = Path.Combine(directory, "boot-disk.st");
            File.WriteAllBytes(romPath, rom);
            File.WriteAllBytes(diskPath, disk);

            LoadedImage loaded = DiskImageLoader.Open(diskPath);
            Check(loaded.Info.Format == ImageFormat.St
                  && loaded.Info.Geometry is { Tracks: 80, Sides: 1, SectorsPerTrack: 9, BytesPerSector: 512 },
                "the disk fixture is a 368 640-byte .st at 80 x 1 x 9 x 512 with the owner geometry's BPB",
                $"{new FileInfo(diskPath).Length:N0} bytes, {loaded.Info.Format}");

            string schedule = $"--floppy {diskPath} --frames {Frames} --scancode 0x14:{ScancodeDown}:{ScancodeUp} --stick 1:0x80:{StickDown}:{StickUp}";
            string first = RunCli($"keys {romPath} {schedule}", out int firstExit);
            string second = RunCli($"keys {romPath} {schedule}", out int secondExit);
            Check(firstExit == 0 && secondExit == 0 && first == second,
                "CLI keys --floppy with the raw schedule: exit 0 and the payload is byte-stable across two runs",
                $"{first.Length} chars");

            bool noHostPath = !first.Contains(directory, StringComparison.Ordinal)
                              && !first.Contains("/tmp", StringComparison.Ordinal)
                              && !first.Contains("/opt/", StringComparison.Ordinal);

            using (JsonDocument document = JsonDocument.Parse(first))
            {
                JsonElement root = document.RootElement;
                JsonElement injected = root.GetProperty("injected");
                bool envelope = root.GetProperty("ok").GetBoolean()
                                && root.GetProperty("verb").GetString() == "keys"
                                && root.GetProperty("frames").GetInt32() == Frames
                                && root.GetProperty("frameTicks").GetInt64() == 641_024;
                JsonElement scancodeRow = injected[0];
                JsonElement stickRow = injected[1];
                bool rows = injected.GetArrayLength() == 2
                            && scancodeRow.GetProperty("kind").GetString() == "scancode"
                            && scancodeRow.GetProperty("make").GetInt32() == 0x14
                            && scancodeRow.GetProperty("downFrame").GetInt32() == ScancodeDown
                            && scancodeRow.GetProperty("upFrame").GetInt32() == ScancodeUp
                            && stickRow.GetProperty("kind").GetString() == "stick"
                            && stickRow.GetProperty("port").GetInt32() == 1
                            && stickRow.GetProperty("levels").GetInt32() == 0x80
                            && stickRow.GetProperty("downFrame").GetInt32() == StickDown
                            && stickRow.GetProperty("upFrame").GetInt32() == StickUp;
                Check(envelope && rows && noHostPath,
                    "the payload's envelope and injected[] rows name the raw schedule, no host path",
                    $"injected rows: {injected.GetArrayLength()}; ok {root.GetProperty("ok").GetBoolean()}, reached {root.GetProperty("reached").GetInt64()}");

                string readPcText = readPc.ToString("X8", CultureInfo.InvariantCulture);
                JsonElement ledgerBytes = root.GetProperty("ledger").GetProperty("bytes");
                var values = new List<int>();
                var pcs = new List<string>();
                foreach (JsonElement entry in ledgerBytes.EnumerateArray())
                {
                    if (entry.GetProperty("readingPc").ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    values.Add(entry.GetProperty("value").GetInt32());
                    pcs.Add(entry.GetProperty("readingPc").GetString() ?? string.Empty);
                }

                bool sequence = values.SequenceEqual(new int[] { 0x14, 0x94, 0xFF, 0x80, 0xFF, 0x00 });
                bool attributed = pcs.Count == values.Count && pcs.All(pc => pc == readPcText);
                Check(sequence && attributed,
                    "the ledger holds the schedule's bytes, each read attributed to the boot program's reading PC",
                    $"{values.Count} byte(s): {string.Join(" ", values.Select(value => value.ToString("X2", CultureInfo.InvariantCulture)))}; reading PC(s) {string.Join(", ", pcs.Distinct())}; expected {readPcText}");

                JsonElement handlers = root.GetProperty("map").GetProperty("handlers");
                bool handler = handlers.GetArrayLength() == 1
                               && handlers[0].GetProperty("pc").GetString() == readPcText
                               && handlers[0].GetProperty("bytes").GetInt32() == values.Count;
                Check(handler,
                    "the map groups the schedule's bytes under that one reading PC",
                    handlers.GetArrayLength() == 1 ? $"pc {handlers[0].GetProperty("pc").GetString()}, bytes {handlers[0].GetProperty("bytes").GetInt32()}" : $"{handlers.GetArrayLength()} handlers");
            }

            string outPath = Path.Combine(directory, "keys.json");
            string outRun = RunCli($"keys {romPath} {schedule} --out {outPath}", out int outExit);
            using (JsonDocument document = JsonDocument.Parse(outRun))
            {
                JsonElement root = document.RootElement;
                Check(outExit == 0 && root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("verb").GetString() == "keys"
                      && root.GetProperty("outBytes").GetInt32() > 50
                      && File.Exists(outPath) && File.ReadAllText(outPath).TrimEnd('\n') == first,
                    "CLI keys --floppy --out writes the payload file and prints the small envelope",
                    $"{root.GetProperty("outBytes").GetInt32()} bytes");
            }

            // The disk is the program's source: the same schedule without --floppy logs nothing.
            string bare = RunCli($"keys {romPath} --frames {Frames} --scancode 0x14:{ScancodeDown}:{ScancodeUp} --stick 1:0x80:{StickDown}:{StickUp}", out int bareExit);
            using (JsonDocument document = JsonDocument.Parse(bare))
            {
                JsonElement root = document.RootElement;
                int logged = root.GetProperty("ledger").GetProperty("bytes").GetArrayLength();
                Check(bareExit == 0 && logged == 0,
                    "without --floppy the same schedule logs no ledger byte: the disk's boot program is what reads the ACIA",
                    $"{logged} ledger byte(s), exit {bareExit}");
            }

            // A refusal through the verb: the parser's own message, exit 1, ok:false.
            string refused = RunCli($"keys {romPath} --frames 10 --scancode 0x80:5:6", out int refusedExit);
            using (JsonDocument document = JsonDocument.Parse(refused))
            {
                JsonElement root = document.RootElement;
                Check(refusedExit == 1 && !root.GetProperty("ok").GetBoolean()
                      && (root.GetProperty("error").GetString() ?? string.Empty).Contains("0x7F", StringComparison.Ordinal),
                    "the verb refuses a make above $7F with ok:false and exit 1",
                    root.GetProperty("error").GetString() ?? string.Empty);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // a leftover temp directory is harmless
            }
        }
    }

    // =========================================================================================
    // the literal fixtures
    // =========================================================================================

    /// <summary>
    /// The literal ROM loader: a fake 256 KB ROM whose reset vector enters a 68000 program that
    /// selects drive A, starts the motor (FDC Restore with h=1), waits past the spin-up, reads
    /// track 0 side 0 sector 1 into $080000 through the FDC's DMA window, waits for BUSY to fall
    /// and jumps to it.
    /// </summary>
    static byte[] BuildLoaderRom()
    {
        var rom = new byte[0x40000];
        Put32(rom, 0, 0x0007_F000);      // SSP
        Put32(rom, 4, 0x00E0_0040);      // PC — the loader at ROM offset $40

        var code = new LoaderCode(0x00E0_0040);
        code.MoveB(0x07, 0xFF8800).MoveB(0xFF, 0xFF8802);   // PSG mixer: all outputs
        code.MoveB(0x0E, 0xFF8800).MoveB(0xBD, 0xFF8802);   // port A: side 0, drive A, drive B off
        code.MoveW(0x0000, 0xFF8606).MoveW(0x0008, 0xFF8604);   // Restore, h=1: motor on
        code.Delay(6);                                            // past the 480 ms spin-to-speed
        ReadSector(code, BootBase, 1);
        PollBusy(code);
        code.JmpAbs(BootBase);
        code.ToArray().CopyTo(rom, 0x40);
        return rom;
    }

    /// <summary>
    /// The literal .st fixture: 368 640 bytes at the owner image's geometry (80 x 1 x 9 x 512, BPB
    /// 512/2/1/2/112/720/$F8/5/9/1), FAT copies with the two reserved entries, and a boot sector
    /// whose code (after the BPB) is the ACIA polling program run at $080000 + $40: program the
    /// ACIA ($96), poll $FFFC00 bit 0, read $FFFC02 and store the byte at $400.
    /// </summary>
    static (byte[] Image, uint ReadPc) BuildBootDisk()
    {
        const int Sector = 512;
        const int TotalSectors = 720;
        const int SectorsPerFat = 5;
        const int RootEntries = 112;
        var disk = new byte[TotalSectors * Sector];

        Span<byte> boot = disk.AsSpan(0, Sector);
        boot[0] = 0x60;                  // bra.s $40 — over the BPB, to the program
        boot[1] = 0x3E;
        WriteU16(boot, 0x0B, Sector);
        boot[0x0D] = 2;                  // sectors per cluster
        WriteU16(boot, 0x0E, 1);          // reserved sectors
        boot[0x10] = 2;                   // FATs
        WriteU16(boot, 0x11, RootEntries);
        WriteU16(boot, 0x13, TotalSectors);
        boot[0x15] = 0xF8;
        WriteU16(boot, 0x16, SectorsPerFat);
        WriteU16(boot, 0x18, 9);          // sectors per track
        WriteU16(boot, 0x1A, 1);          // sides
        boot[0x26] = 0x29;
        WriteU32(boot, 0x27, 0x2026_1223);
        "INJECT     "u8.CopyTo(boot[0x2B..0x36]);
        "FAT12   "u8.CopyTo(boot[0x36..0x3E]);
        boot[0x3E] = 0x4E;                // nop
        boot[0x3F] = 0x75;

        // Both FAT copies: entry 0 = $FF8 (media), entry 1 = $FFF (EOC) — the three bytes F8 FF FF.
        disk[Sector] = 0xF8;
        disk[Sector + 1] = 0xFF;
        disk[Sector + 2] = 0xFF;
        int secondFat = Sector + (SectorsPerFat * Sector);
        disk[secondFat] = 0xF8;
        disk[secondFat + 1] = 0xFF;
        disk[secondFat + 2] = 0xFF;

        // The program at sector offset $40 (run at $080040):
        //   move.b #$96,$00FFFC00
        // loop:
        //   move.b $00FFFC00,d1 ; btst #0,d1 ; beq.s loop
        //   move.b $00FFFC02,d2 ; move.b d2,$00000400 ; bra.s loop
        byte[] program =
        [
            0x13, 0xFC, 0x00, 0x96, 0x00, 0xFF, 0xFC, 0x00,
            0x12, 0x39, 0x00, 0xFF, 0xFC, 0x00,
            0x08, 0x01, 0x00, 0x00,
            0x67, 0xF4,
            0x14, 0x39, 0x00, 0xFF, 0xFC, 0x02,
            0x13, 0xC2, 0x00, 0x00, 0x04, 0x00,
            0x60, 0xE6,
        ];
        program.CopyTo(disk, BootCodeOffset);

        // The read instruction sits at $40 + $14; the read boundary's prefetch address is its start
        // plus the six instruction bytes plus the two-word prefetch (the #490 witness: 0x3AE68 for
        // the read at 0x3AE60).
        uint readPc = BootBase + BootCodeOffset + 0x14 + 8;
        return (disk, readPc);
    }

    static void ReadSector(LoaderCode code, uint dma, int sector)
    {
        code.MoveB((byte)dma, 0xFF860D);
        code.MoveB((byte)(dma >> 8), 0xFF860B);
        code.MoveB((byte)(dma >> 16), 0xFF8609);
        code.MoveW(0x0010, 0xFF8606).MoveW(1, 0xFF8604);          // sector count = 1
        code.MoveW(0x0002, 0xFF8606).MoveW(0, 0xFF8604);          // track 0
        code.MoveW(0x0004, 0xFF8606).MoveW((ushort)sector, 0xFF8604);
        code.MoveW(0x0000, 0xFF8606).MoveW(0x0088, 0xFF8604);     // Read Sector, h=1
    }

    static void PollBusy(LoaderCode code)
    {
        // Wait for BUSY to rise, then for it to fall — the FDC status through the device window.
        uint waitBusy = code.Pc;
        code.MoveW(0x0000, 0xFF8606);
        code.MoveWAbsToD0(0xFF8604);
        code.BtstD0(0);
        code.BeqS(waitBusy);
        uint waitDone = code.Pc;
        code.MoveW(0x0000, 0xFF8606);
        code.MoveWAbsToD0(0xFF8604);
        code.BtstD0(0);
        code.BneS(waitDone);
    }

    /// <summary>Just enough 68000 assembly for the loader's program.</summary>
    sealed class LoaderCode
    {
        readonly List<byte> _bytes = [];
        readonly uint _base;
        bool _delayDbraWritten;
        uint _delayDbraPc;

        public LoaderCode(uint origin) => _base = origin;

        public uint Pc => _base + (uint)_bytes.Count;

        public uint DelayDbraPc => _delayDbraPc;

        public LoaderCode Emit(params byte[] bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public LoaderCode EmitLong(uint value)
        {
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)(value >> 16));
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
            return this;
        }

        public LoaderCode MoveB(byte immediate, uint address) =>
            Emit(0x13, 0xFC, 0x00, immediate).EmitLong(address);

        public LoaderCode MoveW(ushort immediate, uint address) =>
            Emit(0x33, 0xFC, (byte)(immediate >> 8), (byte)immediate).EmitLong(address);

        public LoaderCode MoveWAbsToD0(uint address) =>
            Emit(0x30, 0x39).EmitLong(address);

        public LoaderCode BtstD0(byte bit) =>
            Emit(0x08, 0x00, 0x00, bit);

        public LoaderCode BeqS(uint target) => Branch(0x67, target);

        public LoaderCode BneS(uint target) => Branch(0x66, target);

        public LoaderCode JmpAbs(uint address) =>
            Emit(0x4E, 0xF9).EmitLong(address);

        public LoaderCode MoveWImm(ushort immediate, int dataRegister) =>
            Emit((byte)(0x30 | (dataRegister << 1)), 0x3C, (byte)(immediate >> 8), (byte)immediate);

        public LoaderCode Dbra(int dataRegister, uint target)
        {
            uint extensionAddress = Pc + 2;
            int displacement = (int)target - (int)extensionAddress;
            uint pc = Pc;
            Emit(0x51, (byte)(0xC8 | dataRegister), (byte)(displacement >> 8), (byte)displacement);
            if (!_delayDbraWritten)
            {
                _delayDbraWritten = true;
                _delayDbraPc = pc;
            }

            return this;
        }

        /// <summary>Wait <paramref name="outer"/> x 65 536 DBRA iterations (12 clocks each on this bus).</summary>
        public LoaderCode Delay(ushort outer)
        {
            MoveWImm(outer, 2);
            uint innerInit = Pc;
            MoveWImm(0xFFFF, 0);
            uint inner = Pc;
            Dbra(0, inner);
            Dbra(2, innerInit);
            return this;
        }

        public byte[] ToArray() => [.. _bytes];

        LoaderCode Branch(byte opcode, uint target)
        {
            int displacement = (int)target - (int)(Pc + 2);
            if (displacement is < -128 or > 127)
            {
                throw new InvalidOperationException($"the fixture's branch displacement {displacement} does not fit a .s form");
            }

            return Emit(opcode, (byte)(displacement & 0xFF));
        }
    }

    static string RunCli(string arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), writer);
        return writer.ToString().TrimEnd('\n');
    }

    static void Put32(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    static void WriteU16(Span<byte> target, int offset, int value)
    {
        target[offset] = (byte)(value & 0xFF);
        target[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    static void WriteU32(Span<byte> target, int offset, uint value)
    {
        target[offset] = (byte)(value & 0xFF);
        target[offset + 1] = (byte)((value >> 8) & 0xFF);
        target[offset + 2] = (byte)((value >> 16) & 0xFF);
        target[offset + 3] = (byte)((value >> 24) & 0xFF);
    }
}
