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
//
// #519 — the run's conditions, its peeks and peek-diff, and the stop report — on the same verb,
// literal fixtures only (two 256 KiB ROMs built in C#: a counter guest whose level-4 VBL handler
// adds one to the word at $400 while it is below six, with the overlay released and interrupts
// masked at level 2 — the SCU raises the HBL at level 2 on every line, #531 — and a `bra.s *`
// spin guest with the reset mask):
//   4. the condition parser: ADDR:MASK:VALUE and LO:HI, the RAM window, the 16-bit width, an odd
//      address, the peek's frames [1, frames] and window, --peek-diff without a --peek word;
//   5. the fixture's own count: a peek sweep at every boundary shows the counter's values and the
//      boundary each value first appears at (never a guessed frame);
//   6. --expect stops at the boundary the word holds the value, reports stop {reached, frame, kind,
//      condition} and the peek rows; a value the counter never holds → ok:false, exit 1, the
//      payload still printed (and --out keeps the exit code); the mask ANDs the value too;
//   7. --stop-when ends without failing; --stop-when-pc holds in the spin guest's own range and
//      never in a RAM range the guest never executes; an --expect cut short is a failed run;
//   8. --peek-diff writes one text line per change in frame order — first value `<frame> <addr:x6>
//      -- -> <value>`, then `<frame> <addr:x6> <old> -> <new>` — in a file beside the JSON.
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
        TheRunConditions();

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
        // The trigger is DR2's right-button line: each press and release is also a mouse record
        // ($F9 while held, $F8 after) ahead of the stick's own $FF record (#586).
        bool sequence = values.SequenceEqual(new byte[] { 0x14, 0x94, 0xF9, 0x00, 0x00, 0xFF, 0x80, 0xF8, 0x00, 0x00, 0xFF, 0x00 });
        Check(sequence && allRead,
            "the ledger holds the whole schedule: the make $14, its break $94, the trigger's $F9 mouse record, the $FF header + $80 stick record, and the $F8/$FF releases",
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

                bool sequence = values.SequenceEqual(new int[] { 0x14, 0x94, 0xF9, 0x00, 0x00, 0xFF, 0x80, 0xF8, 0x00, 0x00, 0xFF, 0x00 });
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
    // 4..8. the run's conditions, its peeks and peek-diff, and the stop report (#519)
    // =========================================================================================

    const uint CounterAddress = StateAddress;
    const ushort CounterLimit = 6;
    const int ConditionFrames = 12;

    static uint GuestAddress => 0x00E0_0000 + ProgramBase;

    static uint HandlerAddress => GuestAddress + 0x20;

    sealed record ConditionFixture(string[] Values, int[] FirstFrame);

    static void TheRunConditions()
    {
        string directory = Path.Combine(Path.GetTempPath(), "conditions-519-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            string romPath = Path.Combine(directory, "counter-rom.bin");
            File.WriteAllBytes(romPath, BuildCounterRom());
            string spinPath = Path.Combine(directory, "spin-rom.bin");
            File.WriteAllBytes(spinPath, BuildSpinRom());

            TheConditionParser(romPath, directory);
            Console.WriteLine();
            ConditionFixture fixture = TheConditionFixturesOwnCount(romPath);
            Console.WriteLine();
            TheExpectCondition(romPath, fixture, directory);
            Console.WriteLine();
            TheStopConditions(romPath, spinPath, fixture, directory);
            Console.WriteLine();
            ThePeekDiff(romPath, fixture, directory);
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // a leftover temp directory is not a failing assertion
            }
        }
    }

    static string Brief(string text) => text.Length <= 200 ? text : text[..200] + "…";

    static string RunCliArgs(string[] arguments, out int exitCode)
    {
        var writer = new StringWriter();
        exitCode = Cli.Run(arguments, writer);
        return writer.ToString().TrimEnd('\n', '\r');
    }

    static string[] Keys(string romPath, params string[] extra) =>
        ["keys", romPath, "--frames", ConditionFrames.ToString(CultureInfo.InvariantCulture), .. extra];

    /// <summary>ADDR:MASK:VALUE in the payload's own spelling — the address 8 hex, the mask and value 4.</summary>
    static string ConditionWord(int value) =>
        $"{CounterAddress.ToString("X8", CultureInfo.InvariantCulture)}:FFFF:{value.ToString("X4", CultureInfo.InvariantCulture)}";

    static string ConditionTriple(uint address, string mask, string value) =>
        $"{address.ToString("X8", CultureInfo.InvariantCulture)}:{mask}:{value}";

    /// <summary>The machine's reached instant stops inside the boundary's frame (the engine leaves the clock at its last event).</summary>
    static bool InFrame(long reached, int frame, long frameTicks) =>
        reached <= frame * frameTicks && reached > (frame - 1) * frameTicks;

    // =========================================================================================
    // 4. the condition parser — every refusal named
    // =========================================================================================

    static void TheConditionParser(string romPath, string directory)
    {
        Console.WriteLine("4. the condition parser — ADDR:MASK:VALUE, LO:HI, the RAM window, the width, an odd address, the peek's frames");

        string malformed = RunCliArgs(Keys(romPath, "--expect", "400:FFFF"), out int malformedExit);
        Check(malformedExit == 1
              && malformed.Contains("\"ok\":false", StringComparison.Ordinal)
              && malformed.Contains("--expect '400:FFFF' is not 'ADDR:MASK:VALUE'", StringComparison.Ordinal),
            "--expect needs ADDR:MASK:VALUE", malformed);

        string outside = RunCliArgs(Keys(romPath, "--expect", "00100000:FFFF:0001"), out int outsideExit);
        string wide = RunCliArgs(Keys(romPath, "--expect", "400:10000:0001"), out int wideExit);
        string odd = RunCliArgs(Keys(romPath, "--expect", "401:FFFF:0001"), out int oddExit);
        Check(outsideExit == 1 && outside.Contains("RAM window $000000-$0FFFFF", StringComparison.Ordinal)
              && wideExit == 1 && wide.Contains("at most $FFFF", StringComparison.Ordinal)
              && oddExit == 1 && odd.Contains("is odd", StringComparison.Ordinal),
            "an address outside the 1 MiB RAM window, a mask wider than 16 bits and an odd address are refused by name",
            $"{Brief(outside)} | {Brief(wide)} | {Brief(odd)}");

        string inverted = RunCliArgs(Keys(romPath, "--stop-when-pc", "0010:0000"), out int invertedExit);
        Check(invertedExit == 1 && inverted.Contains("above HI", StringComparison.Ordinal),
            "--stop-when-pc refuses LO above HI by name", inverted);

        string peekPast = RunCliArgs(Keys(romPath, "--peek", "1:400:1100000"), out int peekPastExit);
        string peekZero = RunCliArgs(Keys(romPath, "--peek", "0:400:2"), out int peekZeroExit);
        string peekLast = RunCliArgs(Keys(romPath, "--peek", "13:400:2"), out int peekLastExit);
        Check(peekPastExit == 1 && peekPast.Contains("past the machine's RAM window", StringComparison.Ordinal)
              && peekZeroExit == 1 && peekZero.Contains("outside [1, 12]", StringComparison.Ordinal)
              && peekLastExit == 1 && peekLast.Contains("outside [1, 12]", StringComparison.Ordinal),
            "a peek past the RAM window, frame 0 and a frame past the run's last boundary are refused by name",
            $"{Brief(peekPast)} | {Brief(peekZero)} | {Brief(peekLast)}");

        string empty = RunCliArgs(Keys(romPath, "--peek", "1:400:0"), out int emptyExit);
        Check(emptyExit == 1 && empty.Contains("1..1048576", StringComparison.Ordinal),
            "a peek of length 0 is refused by name", empty);

        string noPeek = RunCliArgs(Keys(romPath, "--peek-diff", Path.Combine(directory, "never-written.txt")), out int noPeekExit);
        Check(noPeekExit == 1 && noPeek.Contains("at least one --peek", StringComparison.Ordinal),
            "--peek-diff without a --peek word is refused by name", noPeek);
    }

    // =========================================================================================
    // 5. the fixture's own count — a peek sweep at every boundary
    // =========================================================================================

    static ConditionFixture TheConditionFixturesOwnCount(string romPath)
    {
        Console.WriteLine("5. the fixture's own count — a peek of the counter at every boundary, and the boundary each value first appears at");

        var arguments = Keys(romPath).ToList();
        for (int frame = 1; frame <= ConditionFrames; frame++)
        {
            arguments.Add("--peek");
            arguments.Add($"{frame}:{CounterAddress.ToString("X", CultureInfo.InvariantCulture)}:2");
        }

        string payload = RunCliArgs([.. arguments], out int exitCode);
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        JsonElement peeks = root.GetProperty("peeks");
        var values = new string[peeks.GetArrayLength()];
        int index = 0;
        foreach (JsonElement row in peeks.EnumerateArray())
        {
            values[index++] = row.GetProperty("bytes").GetString() ?? string.Empty;
        }

        Check(exitCode == 0 && values.Length == ConditionFrames
              && values[^1] == CounterLimit.ToString("X4", CultureInfo.InvariantCulture),
            $"the counter reaches {CounterLimit:X4} within {ConditionFrames} boundaries",

            string.Join(" ", values));
        Check(root.GetProperty("ok").GetBoolean()
              && root.GetProperty("stop").GetProperty("reached").GetBoolean() == false
              && root.GetProperty("stop").GetProperty("kind").ValueKind == JsonValueKind.Null
              && root.GetProperty("stop").GetProperty("condition").ValueKind == JsonValueKind.Null,
            "with no condition the run ends at --frames with stop {reached:false, frame:null, kind:null, condition:null} and exit 0",
            root.GetProperty("stop").ToString());

        bool monotone = true;
        for (int step = 1; step < values.Length; step++)
        {
            if (string.CompareOrdinal(values[step], values[step - 1]) < 0)
            {
                monotone = false;
            }
        }

        var firstFrame = new int[CounterLimit + 1];
        for (int value = 0; value <= CounterLimit; value++)
        {
            int at = Array.IndexOf(values, value.ToString("X4", CultureInfo.InvariantCulture));
            firstFrame[value] = at < 0 ? -1 : at + 1;
        }

        Check(monotone && firstFrame[3] >= 0 && firstFrame[CounterLimit] >= 0,
            "the sweep is monotone; the boundary each value first appears at is the fixture's own reading (not a guessed frame)",
            $"value -> first boundary: {string.Join(", ", Enumerable.Range(0, CounterLimit + 1).Select(value => $"{value}={firstFrame[value]}"))}");

        return new ConditionFixture(values, firstFrame);
    }

    // =========================================================================================
    // 6. --expect — the first boundary the word holds the value
    // =========================================================================================

    static void TheExpectCondition(string romPath, ConditionFixture fixture, string directory)
    {
        Console.WriteLine("6. --expect — the run stops at the boundary the word holds the value, and fails loudly when it never does");

        long frameTicks = TheST.Machine.Ticks.Frame;
        int target = fixture.FirstFrame[CounterLimit];
        string payload = RunCliArgs(
            Keys(romPath, "--expect", ConditionWord(CounterLimit), "--peek", $"{target}:{CounterAddress.ToString("X", CultureInfo.InvariantCulture)}:2"),
            out int exitCode);
        using (JsonDocument document = JsonDocument.Parse(payload))
        {
            JsonElement root = document.RootElement;
            JsonElement stop = root.GetProperty("stop");
            JsonElement peeks = root.GetProperty("peeks");
            long reached = root.GetProperty("reached").GetInt64();
            bool holds = exitCode == 0
                         && root.GetProperty("ok").GetBoolean()
                         && root.GetProperty("verb").GetString() == "keys"
                         && stop.GetProperty("reached").GetBoolean()
                         && stop.GetProperty("frame").GetInt32() == target
                         && stop.GetProperty("kind").GetString() == "expect"
                         && stop.GetProperty("condition").GetString() == "expect " + ConditionWord(CounterLimit)
                         && peeks.GetArrayLength() == 1
                         && peeks[0].GetProperty("frame").GetInt32() == target
                         && peeks[0].GetProperty("address").GetString() == CounterAddress.ToString("X8", CultureInfo.InvariantCulture)
                         && peeks[0].GetProperty("bytes").GetString() == CounterLimit.ToString("X4", CultureInfo.InvariantCulture)
                         && InFrame(reached, target, frameTicks);
            Check(holds,
                $"the run stops at boundary {target} (the boundary the fixture's counter first reads {CounterLimit:X4}), reports stop kind expect and the peek row there",
                $"exit {exitCode}; stop {stop}; peeks {peeks}; reached instant {reached}");

            JsonElement ledger = root.GetProperty("ledger");
            Check(ledger.GetProperty("vectors").GetArrayLength() >= 1 && root.GetProperty("injected").GetArrayLength() == 0,
                "the stopped run's ledger and injected[] keep the keys envelope's shape",
                $"{ledger.GetProperty("vectors").GetArrayLength()} vector record(s)");
        }

        // The mask ANDs the value too: MASK 000F, VALUE 0016 reads 0006.
        string maskedPayload = RunCliArgs(Keys(romPath, "--expect", ConditionTriple(CounterAddress, "000F", "0016")), out int maskedExit);
        using (JsonDocument document = JsonDocument.Parse(maskedPayload))
        {
            JsonElement stop = document.RootElement.GetProperty("stop");
            Check(maskedExit == 0 && stop.GetProperty("frame").GetInt32() == target
                  && stop.GetProperty("condition").GetString() == "expect " + ConditionTriple(CounterAddress, "000F", "0016"),
                "the mask ANDs the value as well: 000F:0016 holds on the counter's own 0006 at the same boundary",
                $"exit {maskedExit}; stop {stop}");
        }

        // A value the counter never holds: ok false, reached false, exit 1, the payload still printed.
        string neverPayload = RunCliArgs(Keys(romPath, "--expect", ConditionWord(0xFF)), out int neverExit);
        using (JsonDocument document = JsonDocument.Parse(neverPayload))
        {
            JsonElement root = document.RootElement;
            JsonElement stop = root.GetProperty("stop");
            long reached = root.GetProperty("reached").GetInt64();
            bool failed = neverExit == 1
                          && !root.GetProperty("ok").GetBoolean()
                          && !stop.GetProperty("reached").GetBoolean()
                          && stop.GetProperty("frame").ValueKind == JsonValueKind.Null
                          && stop.GetProperty("kind").ValueKind == JsonValueKind.Null
                          && stop.GetProperty("condition").ValueKind == JsonValueKind.Null
                          && InFrame(reached, ConditionFrames, frameTicks);
            Check(failed,
                "--expect of a value the counter never holds: ok:false, reached false, frame null, exit 1, the run still to its last boundary",
                $"exit {neverExit}; stop {stop}; reached {reached}");
        }

        // --out keeps the exit code: the payload file carries ok:false, stdout the small envelope.
        string outPath = Path.Combine(directory, "never.json");
        string outRun = RunCliArgs([.. Keys(romPath, "--expect", ConditionWord(0xFF)), "--out", outPath], out int outExit);
        using (JsonDocument document = JsonDocument.Parse(outRun))
        {
            JsonElement root = document.RootElement;
            bool payloadFile = outExit == 1
                               && !root.GetProperty("ok").GetBoolean()
                               && root.GetProperty("outBytes").GetInt32() > 50
                               && File.Exists(outPath)
                               && File.ReadAllText(outPath).Contains("\"ok\":false", StringComparison.Ordinal);
            Check(payloadFile, "--out writes the failing payload (ok:false) to the file and keeps the exit code", outRun);
        }
    }

    // =========================================================================================
    // 7. --stop-when and --stop-when-pc — the conditions that end the run without failing
    // =========================================================================================

    static void TheStopConditions(string romPath, string spinPath, ConditionFixture fixture, string directory)
    {
        Console.WriteLine("7. --stop-when and --stop-when-pc — an end without a failure, and an --expect cut short");

        long frameTicks = TheST.Machine.Ticks.Frame;
        int stopAt = fixture.FirstFrame[3];
        string stopValue = ConditionTriple(CounterAddress, "FFFF", "0003");
        string stopText = "stop-when " + stopValue;
        string payload = RunCliArgs(Keys(romPath, "--stop-when", stopValue), out int exitCode);
        using (JsonDocument document = JsonDocument.Parse(payload))
        {
            JsonElement root = document.RootElement;
            JsonElement stop = root.GetProperty("stop");
            long reached = root.GetProperty("reached").GetInt64();
            bool stops = exitCode == 0
                         && root.GetProperty("ok").GetBoolean()
                         && stop.GetProperty("reached").GetBoolean()
                         && stop.GetProperty("frame").GetInt32() == stopAt
                         && stop.GetProperty("kind").GetString() == "stop-when"
                         && stop.GetProperty("condition").GetString() == stopText
                         && InFrame(reached, stopAt, frameTicks);
            Check(stops,
                $"--stop-when ends the run at boundary {stopAt} (the counter's own boundary for 0003) with exit 0",
                $"exit {exitCode}; stop {stop}; reached {reached}");
        }

        // The spin guest's PC rests in its own range at every boundary; the range is the guest's own
        // first 16 bytes.
        string pcLo = GuestAddress.ToString("X8", CultureInfo.InvariantCulture);
        string pcHi = (GuestAddress + 0x10).ToString("X8", CultureInfo.InvariantCulture);
        string pcRangeText = "stop-when-pc " + pcLo + ":" + pcHi;
        string pcPayload = RunCliArgs(Keys(spinPath, "--stop-when-pc", pcLo + ":" + pcHi), out int pcExit);
        using (JsonDocument document = JsonDocument.Parse(pcPayload))
        {
            JsonElement root = document.RootElement;
            JsonElement stop = root.GetProperty("stop");
            long reached = root.GetProperty("reached").GetInt64();
            bool stops = pcExit == 0
                         && stop.GetProperty("reached").GetBoolean()
                         && stop.GetProperty("frame").GetInt32() == 1
                         && stop.GetProperty("kind").GetString() == "stop-when-pc"
                         && stop.GetProperty("condition").GetString() == pcRangeText
                         && InFrame(reached, 1, frameTicks);
            Check(stops,
                "--stop-when-pc holds at the first boundary the spin guest's PC is inside the guest's own range (kind stop-when-pc)",
                $"exit {pcExit}; stop {stop}; reached {reached}");
        }

        string pcNeverPayload = RunCliArgs(Keys(spinPath, "--stop-when-pc", "00001000:00001FFF"), out int pcNeverExit);
        using (JsonDocument document = JsonDocument.Parse(pcNeverPayload))
        {
            JsonElement root = document.RootElement;
            JsonElement stop = root.GetProperty("stop");
            long reached = root.GetProperty("reached").GetInt64();
            bool never = pcNeverExit == 0
                         && root.GetProperty("ok").GetBoolean()
                         && !stop.GetProperty("reached").GetBoolean()
                         && stop.GetProperty("frame").ValueKind == JsonValueKind.Null
                         && stop.GetProperty("kind").ValueKind == JsonValueKind.Null
                         && InFrame(reached, ConditionFrames, frameTicks);
            Check(never,
                "--stop-when-pc over a RAM range the guest never executes: no stop, kind null, exit 0, the run to its last boundary",
                $"exit {pcNeverExit}; stop {stop}; reached {reached}");
        }

        string cutPayload = RunCliArgs(
            Keys(romPath, "--expect", ConditionWord(CounterLimit), "--stop-when", stopValue),
            out int cutExit);
        using (JsonDocument document = JsonDocument.Parse(cutPayload))
        {
            JsonElement root = document.RootElement;
            JsonElement stop = root.GetProperty("stop");
            bool cut = cutExit == 1
                       && !root.GetProperty("ok").GetBoolean()
                       && stop.GetProperty("reached").GetBoolean()
                       && stop.GetProperty("frame").GetInt32() == stopAt
                       && stop.GetProperty("kind").GetString() == "stop-when"
                       && stop.GetProperty("condition").GetString() == stopText;
            Check(cut,
                "an --expect cut short by a --stop-when is a failed run: ok:false, exit 1, the stop named with kind stop-when",
                $"exit {cutExit}; stop {stop}");
        }

        string outPath = Path.Combine(directory, "stopped.json");
        RunCliArgs([.. Keys(romPath, "--stop-when", stopValue), "--out", outPath], out int outExit);
        Check(outExit == 0 && File.Exists(outPath) && File.ReadAllText(outPath).Contains("\"reached\":true", StringComparison.Ordinal),
            "--out on a stopped run keeps exit 0 and writes the stop's report to the payload file");
    }

    // =========================================================================================
    // 8. --peek-diff — one line per change of the watched word, in a text file
    // =========================================================================================

    static void ThePeekDiff(string romPath, ConditionFixture fixture, string directory)
    {
        Console.WriteLine("8. --peek-diff — the watched word's first value and every change, in a text file beside the JSON");

        string diffPath = Path.Combine(directory, "peek-diff.txt");
        string payload = RunCliArgs(
            Keys(romPath, "--peek", $"{ConditionFrames}:{CounterAddress.ToString("X", CultureInfo.InvariantCulture)}:2", "--peek-diff", diffPath),
            out int exitCode);
        string[] lines = File.Exists(diffPath) ? File.ReadAllText(diffPath).Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];
        string address = CounterAddress.ToString("x6", CultureInfo.InvariantCulture);

        // The change lines are derived from the fixture's own sweep: the first value at boundary 1,
        // then one line at each boundary where the value differs from the boundary before it.
        var changes = new List<string> { $"1 {address} -- -> {fixture.Values[0]}" };
        for (int step = 1; step < fixture.Values.Length; step++)
        {
            if (fixture.Values[step] != fixture.Values[step - 1])
            {
                changes.Add($"{step + 1} {address} {fixture.Values[step - 1]} -> {fixture.Values[step]}");
            }
        }

        Check(exitCode == 0 && lines.Length == changes.Count && lines.SequenceEqual(changes),
            "--peek-diff writes exactly one line per change of the watched word, its first value first, at the sweep's own boundaries",
            $"{lines.Length} line(s): {string.Join(" | ", lines)}");

        using (JsonDocument document = JsonDocument.Parse(payload))
        {
            JsonElement root = document.RootElement;
            bool jsonStaysJson = root.GetProperty("ok").GetBoolean()
                                 && root.GetProperty("peeks").GetArrayLength() == 1
                                 && root.GetProperty("peeks")[0].GetProperty("frame").GetInt32() == ConditionFrames
                                 && !payload.Contains(" -> ", StringComparison.Ordinal);
            Check(jsonStaysJson,
                "the diff lines stay in the text file: the JSON envelope carries the peek row and no diff line",
                $"{payload.Length} chars, {root.GetProperty("peeks").GetArrayLength()} peek row(s)");
        }
    }

    /// <summary>
    /// The counter guest: release the overlay (a sync-mode store, as TOS does before its vectors
    /// answer from RAM), install the level-4 VBL vector ($70) with the handler at $E03020, mask
    /// interrupts to level 2 and spin; the handler reads the word at $400 and while it is below
    /// the limit adds one (an interrupt handler returns with rte, which restores the mask).
    /// <para>
    /// The mask is level 2, not 0: the SCU raises the horizontal blank (HBL, level 2, autovector
    /// $68) at every line end — `design/crossings.md`'s 2026-11-11 correction — and this guest
    /// installs no $68 handler, so `move.w #$2000,sr` sent it through the unset cell to $000000:
    /// the reset vector's own words ran as `ORI.B #$F0,D7` and an illegal opcode, vector 4 looped
    /// back to 0, and the boundary PC sample read `000008` inside that entry while the level-4
    /// handler still counted from the storm (mask 2 < 4; #531).
    /// </para>
    /// </summary>
    internal static byte[] BuildCounterRom()
    {
        ushort[] words =
        [
            0x13FC, 0x0000, 0x00FF, 0x820A,                                   // move.b #0,$FF820A — the overlay off
            0x23FC, (ushort)(HandlerAddress >> 16), unchecked((ushort)HandlerAddress), 0x0000, 0x0070,  // move.l #handler,$70
            0x46FC, 0x2200,                                                   // move.w #$2200,sr — mask level 2 (HBL $68), the VBL (4) is taken
            0x60FE,                                                           // bra.s *
            0x4E71, 0x4E71, 0x4E71, 0x4E71,                                   // pad to $20
            0x3039, (ushort)(CounterAddress >> 16), (ushort)CounterAddress,   // move.w $400,d0
            0x0C40, CounterLimit,                                             // cmpi.w #limit,d0
            0x6C06,                                                           // bge.s skip
            0x5279, (ushort)(CounterAddress >> 16), (ushort)CounterAddress,   // addq.w #1,$400
            0x4E73,                                                           // skip: rte
        ];
        return BuildConditionRom(words);
    }

    /// <summary>The spin guest: `bra.s *` at the guest's first address, the reset interrupt mask holding the VBL off.</summary>
    static byte[] BuildSpinRom() => BuildConditionRom([0x60FE]);

    static byte[] BuildConditionRom(ushort[] words)
    {
        var rom = new byte[0x40000];
        Put32(rom, 0, 0x0007_F000);
        Put32(rom, 4, GuestAddress);
        for (int index = 0; index < words.Length; index++)
        {
            rom[(int)ProgramBase + (index * 2)] = (byte)(words[index] >> 8);
            rom[(int)ProgramBase + (index * 2) + 1] = (byte)words[index];
        }

        return rom;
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
