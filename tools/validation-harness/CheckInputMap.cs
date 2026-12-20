// ============================================================================================
// check-input-map — #430 (design/analysis-toolchain.md §6, S5 A4): the input map and its witness.
//
//   1. the map from the debugger's ledger: bytes with their reading PCs, reads, vector installs,
//      and the reading PCs grouped as handlers (a literal ledger fixture);
//   2. key resolution through the image's own table (research/keyboard-layouts.json): one key at a
//      time, the make and break bytes, the Shift flag, and a multi-key character refused;
//   3. a bare machine's literal handler: the program polls the keyboard ACIA, stores the byte it
//      read into RAM and into the screen; one scancode injected through the host's path (the
//      controllers' matrix cell, the same path boot --type uses) changes the state, the byte is
//      attributed to the polling PC, and an uninjected run's committed frame equals the injected
//      run's up to the key and differs after it;
//   4. the real handler: EmuTOS booted to its desktop, one character typed through the host path,
//      read by TOS's own IKBD handler (the reading PC of its boot-time reads) and landed in TOS's
//      keyboard ring (`_ikbdiorec`);
//   5. CLI `keys`: the envelope, determinism, --out and a typed character over a literal ROM.
// ============================================================================================

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;
using TheST.Emulator.Analysis.Inputs;
using TheST.Emulator.Debugger;
using TheST.Emulator.Input;
using TheST.Emulator.View;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class InputMapChecks
{
    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";
    const string DefaultSymbols = "roms/emutos-1.4/etos256uk.sym";
    const string DefaultLayouts = "research/keyboard-layouts.json";
    const uint ScreenBase = 0x000F0000;

    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-input-map — #430 S5: the ACIA ledger, the reading PC, the injection");
        Console.WriteLine();

        TheMapFromTheLedger();
        Console.WriteLine();
        TheKeyResolution();
        Console.WriteLine();
        TheLiteralHandlerWitness();
        Console.WriteLine();
        TheRealHandlerWitness(DefaultImage, DefaultSymbols);
        Console.WriteLine();
        TheCliVerb();

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-input-map PASS");
            return 0;
        }

        Console.WriteLine($"check-input-map FAIL — {_failures} failing");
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
    // 1. the map from the ledger — a literal fixture
    // =========================================================================================

    static void TheMapFromTheLedger()
    {
        Console.WriteLine("1. the map from the debugger's ledger — bytes, reading PCs, vector installs, handlers");

        var ledger = new InputLedger(
            Bytes:
            [
                new InputByte(100, 0x1E, 150, 0x0010_0200),
                new InputByte(200, 0xF1),
                new InputByte(300, 0x9E, 420, 0x00E0_1234),
            ],
            Reads:
            [
                new InputRead(150, 0x0010_0200, null),
                new InputRead(420, 0x00E0_1234, null),
            ],
            Vectors:
            [
                new VectorInstall(80, 0x0000_0118, 0x00E0_1234, 0x0010_0200, 4),
            ]);
        InputKeyMap map = InputKeyMap.FromLedger(ledger);

        InputMapByte first = map.Bytes[0];
        InputMapByte second = map.Bytes[1];
        InputMapByte third = map.Bytes[2];
        Check(map.Bytes.Length == 3 && first.Read && first.ReadAt == 150 && first.ReadingPc == 0x0010_0200
              && first.Value == 0x1E && first.ReceivedAt == 100,
            "a byte read out of the ACIA keeps its instant, value and reading PC",
            $"first: received {first.ReceivedAt}, value ${first.Value:X2}, read at {first.ReadAt} by {Hex(first.ReadingPc ?? 0)}");
        Check(!second.Read && second.ReadAt is null && second.ReadingPc is null && second.Value == 0xF1,
            "an unread byte stays unread: no read instant, no reading PC",
            $"second: received {second.ReceivedAt}, value ${second.Value:X2}, read {second.Read}");
        Check(third.Read && third.ReadingPc == 0x00E0_1234 && map.Reads.Length == 2
              && map.Reads[1].Pc == 0x00E0_1234 && map.Reads[1].Instant == 420,
            "the reads list carries each observed data-register read with its PC",
            $"{map.Reads.Length} read(s): {string.Join(", ", map.Reads.Select(r => $"{r.Instant}@{Hex(r.Pc)}"))}");

        InputMapVector install = map.Vectors[0];
        Check(map.Vectors.Length == 1 && install.Address == 0x118 && install.Value == 0x00E0_1234
              && install.Pc == 0x0010_0200 && install.Bytes == 4 && install.Instant == 80,
            "the vector install is kept with its address, value, writing PC and width (the $118 long)",
            $"${install.Address:X4} = {Hex(install.Value)} by {Hex(install.Pc)} at {install.Instant}");

        Check(map.Handlers.Length == 2
              && map.Handlers[0].Pc == 0x0010_0200 && map.Handlers[0].BytesRead == 1
              && map.Handlers[0].FirstReadAt == 150 && map.Handlers[0].Values.SequenceEqual(new byte[] { 0x1E })
              && map.Handlers[1].Pc == 0x00E0_1234 && map.Handlers[1].BytesRead == 1
              && map.Handlers[1].FirstReadAt == 420 && map.Handlers[1].Values.SequenceEqual(new byte[] { 0x9E }),
            "the reading PCs are grouped as handlers, in first-read order, with the bytes each read",
            string.Join("; ", map.Handlers.Select(h => $"{Hex(h.Pc)}: {h.BytesRead} byte(s) {string.Join("/", h.Values.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)))}")));

        Check(map.BytesReadAt(0x0010_0200).Length == 1 && map.BytesReadAt(0x0010_0200)[0].Value == 0x1E
              && map.BytesReadAt(0x1234).Length == 0,
            "BytesReadAt names the bytes one handler read");

        // A second byte read by the same PC must join the same handler and count.
        var two = new InputLedger(
            Bytes:
            [
                new InputByte(100, 0x1E, 150, 0x0010_0200),
                new InputByte(200, 0x9E, 250, 0x0010_0200),
            ],
            Reads:
            [
                new InputRead(150, 0x0010_0200, null),
                new InputRead(250, 0x0010_0200, null),
            ],
            Vectors: []);
        InputKeyMap twoMap = InputKeyMap.FromLedger(two);
        Check(twoMap.Handlers.Length == 1 && twoMap.Handlers[0].BytesRead == 2
              && twoMap.Handlers[0].FirstReadAt == 150 && twoMap.Handlers[0].LastReadAt == 250
              && twoMap.Handlers[0].Values.SequenceEqual(new byte[] { 0x1E, 0x9E }),
            "two bytes read at one PC are one handler's two reads (the make and its break)",
            $"1 handler, {twoMap.Handlers[0].BytesRead} bytes, values {string.Join(" ", twoMap.Handlers[0].Values.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)))}");
    }

    // =========================================================================================
    // 2. key resolution through the image's own table
    // =========================================================================================

    static void TheKeyResolution()
    {
        Console.WriteLine("2. key resolution — the image's own table, one key at a time");

        if (!File.Exists(DefaultLayouts))
        {
            Check(false, "the keyboard layouts file is present", DefaultLayouts);
            return;
        }

        KeyboardLayouts tables = KeyboardLayouts.Load(DefaultLayouts);
        KeyboardLayout layout = tables.LayoutOf("etos256uk.img");
        var resolver = new KeyResolver(tables, layout.Id);

        InjectedKey a = KeyInjection.Resolve(resolver, 'a');
        Span<KeyTarget> direct = stackalloc KeyTarget[KeyResolver.MaxTargets];
        int directCount = resolver.Resolve(new KeyStroke('a', KeyBlock.Main, 'a', HeldModifiers.None), direct);
        Check(a.Position == direct[0].Position && a.Make == (byte)a.Position && a.Break == (byte)(0x80 | a.Position)
              && !a.NeedsShift && a.Source == direct[0].Source,
            "the resolver's position is the make code; its break is $80 | position; 'a' needs no Shift",
            $"position ${a.Position:X2}, make ${a.Make:X2}, break ${a.Break:X2}, source {a.Source}");

        InjectedKey shiftA = KeyInjection.Resolve(resolver, 'A');
        Check(shiftA.NeedsShift,
            "an uppercase character asks for the Shift wrapper (the resolver's needsShift)",
            $"position ${shiftA.Position:X2}, needsShift {shiftA.NeedsShift}, source {shiftA.Source}");

        string refusal = string.Empty;
        bool refused = false;
        try
        {
            KeyInjection.Resolve(resolver, 0x2026);      // the ellipsis: three periods
        }
        catch (ArgumentException exception)
        {
            refused = true;
            refusal = exception.Message;
        }

        Check(refused, "a character that resolves to several key positions is refused by name (one key at a time)", refusal);
    }

    // =========================================================================================
    // 3. the literal handler witness: injection changes the state and is attributed to its PC
    // =========================================================================================

    static void TheLiteralHandlerWitness()
    {
        Console.WriteLine("3. the literal handler — one injected scancode changes the state, attributed to its reading PC");

        if (!File.Exists(DefaultLayouts))
        {
            Check(false, "the keyboard layouts file is present", DefaultLayouts);
            return;
        }

        KeyboardLayouts tables = KeyboardLayouts.Load(DefaultLayouts);
        KeyboardLayout layout = tables.LayoutOf("etos256uk.img");
        var resolver = new KeyResolver(tables, layout.Id);
        InjectedKey keyA = KeyInjection.Resolve(resolver, 'a');

        long frameTicks = TheST.Machine.Ticks.Frame;
        var injected = new InputBench();
        var control = new InputBench();

        var debugger = new MachineDebugger(injected.Machine.Engine, injected.Machine.View);
        injected.Start();
        control.Start(frames: 0);

        // Run both machines in step to the injection instant (5 frames): same frames, same state.
        debugger.RunTo(5 * frameTicks);
        control.RunTo(5 * frameTicks);
        FrameSnapshot? beforeA = FrameSnapshotProjection.Of(injected.Machine.Video, injected.Machine.Sound, injected.Machine.Tube);
        FrameSnapshot? beforeB = FrameSnapshotProjection.Of(control.Machine.Video, control.Machine.Sound, control.Machine.Tube);
        bool sameBefore = beforeA?.Picture is { } pictureA && beforeB?.Picture is { } pictureB
                          && pictureA.FirstTick == pictureB.FirstTick
                          && pictureA.Pixels.SequenceEqual(pictureB.Pixels);
        Check(sameBefore,
            "the uninjected run's committed frame equals the injected run's up to the key (776 192 words)",
            beforeA?.Picture is { } pa ? $"picture tick {pa.FirstTick}, {pa.Frames} field(s), {pa.Pixels.Length:N0} words equal" : "no snapshot");

        byte controlState = control.Machine.PeekByte(0x0000_0400);
        byte injectedStateBefore = injected.Machine.PeekByte(0x0000_0400);
        Check(controlState == injectedStateBefore,
            "both runs' handler state byte is the same before the key (the boot's own bytes, if any)",
            $"state ${controlState:X2} in both");

        // Inject one make-break pair through the host's path: the resolver's bytes into the matrix.
        var stroke = new KeyStroke('a', KeyBlock.Main, 'a', HeldModifiers.None);
        long downAt = 5 * frameTicks;
        int downBytes = KeyInjection.Post(resolver, injected.Machine.Controllers, stroke, downAt, down: true);
        debugger.RunTo(6 * frameTicks);
        int upBytes = KeyInjection.Post(resolver, injected.Machine.Controllers, stroke, 6 * frameTicks, down: false);
        debugger.RunTo(10 * frameTicks);
        control.RunTo(10 * frameTicks);

        byte stateAfter = injected.Machine.PeekByte(0x0000_0400);
        byte controlAfter = control.Machine.PeekByte(0x0000_0400);
        InputLedger ledger = debugger.Input.Ledger;

        InputByte? makeByte = ledger.Bytes.FirstOrDefault(b => b.Value == keyA.Make && b.Read);
        InputByte? breakByte = ledger.Bytes.FirstOrDefault(b => b.Value == keyA.Break && b.Read);
        bool makeRead = ledger.Bytes.Any(b => b.Value == keyA.Make && b.Read);
        bool breakRead = ledger.Bytes.Any(b => b.Value == keyA.Break && b.Read);
        Check(makeRead && breakRead && stateAfter == keyA.Break && controlAfter == controlState,
            "one injected scancode changes the state: the handler stored the make and then the break; the control run is untouched",
            $"injected state ${stateAfter:X2} (break ${keyA.Break:X2}), control ${controlAfter:X2}; {downBytes} down byte(s), {upBytes} up byte(s) posted");

        uint readingPc = makeByte?.ReadingPc ?? 0;
        bool inLoop = readingPc >= injected.CodeBase + (uint)(injected.LoopStartWord * 2)
                      && readingPc <= injected.CodeBase + (uint)(injected.LoopEndWord * 2);
        Check(makeByte is { Read: true } mb && mb.ReadAt is not null && inLoop,
            "the injected byte is attributed to its reading PC — the polling handler's own instruction range",
            $"make ${keyA.Make:X2} read at {makeByte?.ReadAt} by {Hex(readingPc)}; handler range {Hex(injected.CodeBase + (uint)(injected.LoopStartWord * 2))}–{Hex(injected.CodeBase + (uint)(injected.LoopEndWord * 2))}");

        InputKeyMap map = InputKeyMap.FromLedger(ledger);
        InputHandlerPc? handler = map.Handlers.FirstOrDefault(h => h.Pc == readingPc);
        Check(handler is not null && handler.Values.Contains(keyA.Make) && handler.Values.Contains(keyA.Break)
              && ledger.Reads.Any(read => read.Pc == readingPc),
            "the map groups the make and the break under the same reading PC — the handler that read them",
            handler is null ? "no handler" : $"{Hex(handler.Pc)} read {handler.BytesRead} byte(s): {string.Join(" ", handler.Values.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)))}");

        InputMapVector? vector = map.Vectors.FirstOrDefault(v => v.Address == 0x0000_0118);
        Check(map.Vectors.Any(v => v.Address == 0x118 && v.Value == 0x0000_3000 && v.Bytes == 4),
            "the program's vector install ($118 = $00003000) is in the ledger's vectors",
            vector is null ? "absent" : $"{Hex(vector.Address)} = {Hex(vector.Value)} by {Hex(vector.Pc)}");

        FrameSnapshot? afterA = FrameSnapshotProjection.Of(injected.Machine.Video, injected.Machine.Sound, injected.Machine.Tube);
        FrameSnapshot? afterB = FrameSnapshotProjection.Of(control.Machine.Video, control.Machine.Sound, control.Machine.Tube);
        int differing = afterA?.Picture is { } afterPictureA && afterB?.Picture is { } afterPictureB
            ? CountDifferences(afterPictureA.Pixels, afterPictureB.Pixels)
            : -1;
        Check(differing > 0,
            "after the key the injected run's committed frame differs from the control run's — the state landed on the screen",
            $"{(differing < 0 ? "no snapshot" : $"{differing} of {776_192:N0} face words differ")}");
    }

    static int CountDifferences(ImmutableArray<ushort> a, ImmutableArray<ushort> b)
    {
        int count = 0;
        int length = Math.Min(a.Length, b.Length);
        for (int i = 0; i < length; i++)
        {
            if (a[i] != b[i])
            {
                count++;
            }
        }

        return count + Math.Abs(a.Length - b.Length);
    }

    /// <summary>
    /// A bare machine whose literal 68000 program programs the keyboard ACIA ($96), installs the
    /// IKBD vector $118 = $2000, sets the video base and $44E, then polls: while the ACIA has no
    /// receive-full it loops; when a byte is there it reads $FFFC02, stores it at $400 and at the
    /// screen's first byte (so the committed frame shows it), and loops again.
    /// </summary>
    sealed class InputBench
    {
        // The program lives at RAM/ROM $3000: clear of the vector cell $118 it installs.
        const uint ProgramBase = 0x0000_3000;
        readonly List<ushort> _words = [];
        readonly List<(int At, int Target)> _branches = [];
        readonly List<(int At, byte Opcode)> _branchOpcode = [];
        bool _started;

        public InputBench()
        {
            Machine = new MachineModel();
            var rom = new byte[0x40000];
            Put32(rom, 0, 0x0007F000);      // SSP
            Put32(rom, 4, ProgramBase);     // PC — the program at RAM $3000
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
            EmitBranch(0x67, LoopStartWord);      // beq.s loop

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
            EmitBranch(0x60, LoopStartWord);      // bra.s loop

            LoopEndWord = _words.Count;

            // Patch the two branches: disp8 = target - (instruction + 2).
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
        public uint CodeBase => ProgramBase;
        public int LoopStartWord { get; }
        public int ReadDataWord { get; }
        public int LoopEndWord { get; }

        public void Start(int frames = 0)
        {
            if (!_started)
            {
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

            _ = frames;
        }

        public void RunTo(long instant) => Machine.Engine.Run(instant);

        /// <summary>The literal program as a ROM image: vectors at 0, the same code at ROM offset $3000, PC $E03000.</summary>
        public byte[] BuildCliRom()
        {
            var rom = new byte[0x40000];
            Put32(rom, 0, 0x0007F000);
            Put32(rom, 4, 0x00E0_0000 + ProgramBase);
            for (int index = 0; index < _words.Count; index++)
            {
                rom[(int)ProgramBase + (index * 2)] = (byte)(_words[index] >> 8);
                rom[(int)ProgramBase + (index * 2) + 1] = (byte)_words[index];
            }

            return rom;
        }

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
    // 4. the real handler: EmuTOS booted to its desktop, one character typed, TOS's ring
    // =========================================================================================

    static void TheRealHandlerWitness(string image, string symbolsPath)
    {
        Console.WriteLine("4. the real handler — EmuTOS's own IKBD handler reads the typed character");

        if (!File.Exists(image) || !File.Exists(symbolsPath) || !File.Exists(DefaultLayouts))
        {
            Check(false, "the EmuTOS image, its symbols and the layouts file are present",
                $"{image}, {symbolsPath}, {DefaultLayouts}");
            return;
        }

        Dictionary<string, uint> symbols = BootCommand.ReadSymbols(symbolsPath);
        if (!symbols.TryGetValue("_ikbdiorec", out uint iorec) || !symbols.TryGetValue("_deskstart", out uint deskStart))
        {
            Check(false, "the image's symbols carry _ikbdiorec and _deskstart", "missing symbol");
            return;
        }

        KeyboardLayouts tables = KeyboardLayouts.Load(DefaultLayouts);
        KeyboardLayout layout = tables.LayoutOf(Path.GetFileName(image));
        var resolver = new KeyResolver(tables, layout.Id);
        InjectedKey keyA = KeyInjection.Resolve(resolver, 'a');
        int codeA = layout.Charset.ToCode('a');

        long frameTicks = TheST.Machine.Ticks.Frame;
        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(File.ReadAllBytes(image));
        machine.Start();
        var debugger = new MachineDebugger(machine.Engine, machine.View);

        // Boot to the desktop's own code (as check-input-post boots it: the desktop's IKBD driver is live).
        debugger.StopWhen = (long instant, in ChipRuns runs, MachineView view) =>
        {
            _ = instant;
            _ = runs;
            uint pc = view.Cpu.PC;
            return pc >= deskStart && pc < deskStart + 0x20000;
        };
        debugger.RunTo(1400 * frameTicks);
        bool desktop = machine.Engine.Paused;
        int desktopFrame = (int)(machine.Engine.MachineTime / frameTicks);
        if (machine.Engine.Paused)
        {
            machine.Engine.Resume();
        }

        debugger.StopWhen = null;
        Check(desktop && desktopFrame > 0,
            "the EmuTOS boot reaches its desktop — the injection point where the IKBD handler is live",
            desktop ? $"desktop executed at frame {desktopFrame}" : "the boot never reached the desktop in 1400 frames");
        if (!desktop)
        {
            return;
        }

        debugger.RunTo((desktopFrame + 20) * frameTicks);
        long injectInstant = machine.Engine.MachineTime;
        InputLedger before = debugger.Input.Ledger;
        var bootHandlerPcs = before.Bytes
            .Where(entry => entry.Read && entry.ReadingPc is not null && entry.ReceivedAt < injectInstant)
            .Select(entry => entry.ReadingPc!.Value)
            .Distinct()
            .ToList();

        var stroke = new KeyStroke('a', KeyBlock.Main, 'a', HeldModifiers.None);
        int downBytes = KeyInjection.Post(resolver, machine.Controllers, stroke, injectInstant, down: true);
        debugger.RunTo(injectInstant + frameTicks);
        int upBytes = KeyInjection.Post(resolver, machine.Controllers, stroke, injectInstant + frameTicks, down: false);
        debugger.RunTo(injectInstant + 90 * frameTicks);

        InputLedger ledger = debugger.Input.Ledger;
        InputByte? makeByte = ledger.Bytes.FirstOrDefault(entry => entry.Value == keyA.Make && entry.Read && entry.ReceivedAt >= injectInstant);
        uint handlerPc = makeByte?.ReadingPc ?? 0;

        Check(makeByte is { Read: true } && makeByte.ReadAt is not null && handlerPc != 0
              && bootHandlerPcs.Contains(handlerPc),
            "the typed character is read by the same PC that read TOS's own boot-time keyboard bytes — its IKBD handler",
            $"${keyA.Make:X2} read by {Hex(handlerPc)}; boot-time handler PC(s) {string.Join(", ", bootHandlerPcs.Select(Hex))}");

        InputKeyMap map = InputKeyMap.FromLedger(ledger);
        InputHandlerPc? handler = map.Handlers.FirstOrDefault(entry => entry.Pc == handlerPc);
        int bootBytesByHandler = before.Bytes.Count(entry => entry.Read && entry.ReadingPc == handlerPc);
        Check(handler is not null && handler.Values.Contains(keyA.Make) && handler.BytesRead > bootBytesByHandler,
            "the map attributes the typed byte to the handler PC, whose read count grew by the key",
            handler is null ? "no handler" : $"{Hex(handler.Pc)} read {bootBytesByHandler} boot byte(s), now {handler.BytesRead}; values include ${keyA.Make:X2}");

        // TOS's own ring (_ikbdiorec): shift, scancode, ascii — the state change the handler wrote.
        uint buffer = machine.PeekLong(iorec);
        int ringSize = machine.PeekWord(iorec + 4);
        bool ringRecord = false;
        int ringMatches = 0;
        if (ringSize > 0 && ringSize < 4096)
        {
            for (int slot = 0; slot < ringSize; slot++)
            {
                uint at = buffer + (uint)(slot * 4);
                byte scan = machine.PeekByte(at + 1);
                int ascii = machine.PeekWord(at + 2);
                if (scan == keyA.Position && ascii == codeA)
                {
                    ringRecord = true;
                    ringMatches++;
                }
            }
        }

        Check(ringRecord,
            "the handler's state change landed: TOS's keyboard ring holds the record (scancode -> ascii)",
            $"ring at {Hex(buffer)}, size {ringSize}, {ringMatches} record(s) ${keyA.Position:X2} -> ${codeA:X2} ({downBytes} + {upBytes} byte(s) posted)");

        Check(machine.Controllers.UnknownKeys == 0 && machine.Controllers.PressedCells == 0,
            "the injection left no cell closed and posted no unknown make code",
            $"unknown keys {machine.Controllers.UnknownKeys}, closed cells {machine.Controllers.PressedCells}");
    }

    // =========================================================================================
    // 5. CLI keys
    // =========================================================================================

    static void TheCliVerb()
    {
        Console.WriteLine("5. CLI keys — the input map verb, its envelope, determinism and --type");

        string directory = Path.Combine(Path.GetTempPath(), "keys-430-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            var bench = new InputBench();
            string romPath = Path.Combine(directory, "fixture-rom.bin");
            File.WriteAllBytes(romPath, bench.BuildCliRom());

            string first = RunCli($"keys {romPath} --frames 6", out int firstExit);
            string second = RunCli($"keys {romPath} --frames 6", out int secondExit);
            Check(firstExit == 0 && secondExit == 0 && first == second,
                "CLI keys: exit 0 and the payload is byte-stable across two runs");

            bool noHostPath = !first.Contains(directory, StringComparison.Ordinal)
                              && !first.Contains("/tmp", StringComparison.Ordinal)
                              && !first.Contains("/opt/", StringComparison.Ordinal);
            using (JsonDocument document = JsonDocument.Parse(first))
            {
                JsonElement root = document.RootElement;
                bool envelope = root.GetProperty("ok").GetBoolean()
                                && root.GetProperty("verb").GetString() == "keys"
                                && root.GetProperty("frames").GetInt32() == 6
                                && root.GetProperty("frameTicks").GetInt64() == 641_024;
                bool vectors = root.GetProperty("ledger").GetProperty("vectors").EnumerateArray()
                    .Any(vector => vector.GetProperty("address").GetString() == "00000118"
                                   && vector.GetProperty("value").GetInt64() == 0x3000);
                bool mapRow = root.GetProperty("map").GetProperty("bytes").GetInt32() == root.GetProperty("ledger").GetProperty("bytes").GetArrayLength();
                Check(envelope && vectors && mapRow && noHostPath,
                    "CLI keys envelope: frames, frame ticks, the fixture's $118 install and the map's counters, no host path",
                    $"{first.Length} chars, reached {root.GetProperty("reached").GetInt64()}");
            }

            string outPath = Path.Combine(directory, "keys.json");
            string outRun = RunCli($"keys {romPath} --frames 6 --out {outPath}", out int outExit);
            using (JsonDocument document = JsonDocument.Parse(outRun))
            {
                JsonElement root = document.RootElement;
                Check(outExit == 0 && root.GetProperty("ok").GetBoolean()
                      && root.GetProperty("verb").GetString() == "keys"
                      && root.GetProperty("outBytes").GetInt32() > 50
                      && File.Exists(outPath) && File.ReadAllText(outPath).TrimEnd('\n') == first,
                    "CLI keys --out writes the payload file and prints the small envelope");
            }

            // Type one character: the resolver's make and break are posted through the controllers;
            // the fixture's own handler reads them and stores the break at $400.
            string typed = RunCli($"keys {romPath} --frames 14 --type a --type-frame 3 --layouts {DefaultLayouts} --image etos256uk.img", out int typedExit);
            using (JsonDocument document = JsonDocument.Parse(typed))
            {
                JsonElement root = document.RootElement;
                JsonElement injected = root.GetProperty("injected")[0];
                int make = injected.GetProperty("make").GetInt32();
                int breakCode = injected.GetProperty("break").GetInt32();
                JsonElement ledgerBytes = root.GetProperty("ledger").GetProperty("bytes");
                bool makeRead = false;
                bool breakRead = false;
                foreach (JsonElement entry in ledgerBytes.EnumerateArray())
                {
                    if (entry.GetProperty("value").GetInt32() != make && entry.GetProperty("value").GetInt32() != breakCode)
                    {
                        continue;
                    }

                    if (entry.GetProperty("readingPc").ValueKind == JsonValueKind.String)
                    {
                        if (entry.GetProperty("value").GetInt32() == make)
                        {
                            makeRead = true;
                        }
                        else
                        {
                            breakRead = true;
                        }
                    }
                }

                bool handlers = root.GetProperty("map").GetProperty("handlers").GetArrayLength() >= 1
                                && root.GetProperty("map").GetProperty("handlers")[0].GetProperty("bytes").GetInt32() >= 2;
                Check(typedExit == 0 && root.GetProperty("injected").GetArrayLength() == 1
                      && injected.GetProperty("position").GetInt32() == make
                      && injected.GetProperty("downBytes").GetInt32() == 1 && injected.GetProperty("upBytes").GetInt32() == 1
                      && makeRead && breakRead && handlers,
                    "CLI keys --type: one key resolved by the image's table, its make and break read by the handler and attributed",
                    $"make ${make:X2}, break ${breakCode:X2}, make read {makeRead}, break read {breakRead}");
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
}
