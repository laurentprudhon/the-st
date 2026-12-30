// ============================================================================================
// check-input-post — #232: the page's `post` as the machine's input.
//
// #231 landed the seam's transport and counted the events it was handed. This row grades what the
// count became: six legs, each one sentence of the ticket, and each with its own witness.
//
//   1. the mode — `$FF8260`'s low bits through the bus, three values not two, and the scale table
//      they feed (the Display rectangle over the picture: 2 × 2.4215 low, 1 × 2.4215 medium on the
//      colour tube, 1 × 1.108 mono, at Z 1; ADR 0017 §3.4 amended 2026-12-10, #634);
//   2. the characters — a booted EmuTOS, `abc` posted as three key-down/key-up pairs through
//      `SeamSession.Receive`, and the image's own characters read back out of TOS's ring
//      (`_ikbdiorec`) at the image's own positions — G9's witness, through the seam instead of
//      `--type`;
//   3. the pointer — host pixels become counts at the mode's scale, the fraction is carried, and the
//      scan is what spends them;
//   4. the ports — the two selectors stop refusing, the pad's levels reach the chip on port 1, and a
//      pad in port 0 displaces the mouse (no counts, no capture);
//   5. losing focus — three keys down, a `blur`, and not one cell left closed;
//   6. the keyboard table's columns — counted from the image's own table, never from a pair list:
//      one column per position, the pairs being the positions whose two columns differ;
//   5c. the no-character keys (#707) — an arrow, an F-key and Caps Lock posted by their grid position
//      with no character; the grid's own labels carry every slot the page maps.
//
// The instants are the machine's throughout: every seam below stamps its events with the machine's
// drained clock, and nothing here reads a host clock or names one (`design/input-path.md` §7).
// ============================================================================================

using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Input;
using TheST.Emulator.Seam;
using TheST.Emulator.View;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class InputPostChecks
{
    static int _failures;

    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";
    const string DefaultLayouts = "research/keyboard-layouts.json";

    /// <summary>The keyboard's physical grid (#264) — the panel's rows and widths.</summary>
    const string DefaultRows = "research/keyboard-rows.json";

    /// <summary>The frame after the ring's first appearance at which the host types, and how far it reads.</summary>
    const int SettleFrames = 4;
    const int DrainFrames = 90;

    /// <summary>G9's own interval: the desktop's text is executed, then twenty frames pass (BootCommand §G9).</summary>
    const int AfterDesktop = 20;

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;
        string layoutsPath = args.Length > 1 ? args[1] : DefaultLayouts;

        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-input-post: no image at {image}");
            return 1;
        }

        if (!File.Exists(layoutsPath))
        {
            Console.Error.WriteLine($"check-input-post: no layouts at {layoutsPath}");
            return 1;
        }

        Console.WriteLine($"check-input-post — #232: the page's post as the machine's input (image {Path.GetFileName(image)})");
        Console.WriteLine();

        TheModeThroughTheBus();
        TheScaleTable();

        byte[] rom = File.ReadAllBytes(image);
        KeyboardLayouts tables = KeyboardLayouts.Load(layoutsPath);
        KeyboardLayout layout = tables.LayoutOf(Path.GetFileName(image));
        KeyResolver resolver = new(tables, layout.Id);

        using var host = new MachineHost();
        var projections = new ProjectionSource(
            host, new MachineIdentity("the-st 0.1", "1040 STE", Path.GetFileName(image)));
        // The keyboard's places, exactly as the shell loads them (#264): the projection carries the grid
        // beside the image's table, and leg 7 grades both.
        if (File.Exists(DefaultRows))
        {
            projections.KeyboardGridData = TheST.Emulator.Input.KeyboardGrid.Load(DefaultRows);
        }

        var commands = new CommandSet(host, projections, rom);
        var session = new SeamSession(host, projections, commands);
        projections.Keyboard = resolver;

        host.PowerOn(rom, FrameMonitor.Colour);

        // The page's hello sizes the drawing area, which is what the zoom — and therefore the pointer's
        // scale — is computed in. 1500 × 1000 is §5's Z 1 for the colour tube.
        Send(session, new SeamText(SeamType.Hello, Id: 1, AudioRate: 48_000, Width: 1500, Height: 1000, Extensions: "permessage-deflate"));

        TheTypedCharacters(host, session, image, layout, resolver);
        ThePointer(host, projections, session);
        ThePorts(host, commands, session);
        TheLossOfFocus(host, session);
        TheHostKeyIdentity(host, projections, session, image, layout, resolver, tables);
        TheNoCharacterKeys(host, session);
        TheModeInTheProjections(host, session);
        TheKeyboardTablesColumns(session, layout, resolver);

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "input-post PASS — the mode at the register, the characters in TOS's ring, the pointer's counts and the sockets"
            : $"input-post FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // =========================================================================================
    // 1. The mode, through the bus — `$FF8260`'s low bits, and the raster they do not name.
    // =========================================================================================
    static void TheModeThroughTheBus()
    {
        Console.WriteLine("1. the mode — `$FF8260` = 0, 1 and 2 written by the guest, read at the register");

        foreach ((byte value, TheST.Machine.Chips.VideoMode mode, TheST.Machine.Chips.VideoRaster raster, string name) in
                 new[]
                 {
                     ((byte)0x00, TheST.Machine.Chips.VideoMode.Low, TheST.Machine.Chips.VideoRaster.Colour, "low"),
                     ((byte)0x01, TheST.Machine.Chips.VideoMode.Medium, TheST.Machine.Chips.VideoRaster.Colour, "medium"),
                     ((byte)0x02, TheST.Machine.Chips.VideoMode.Mono, TheST.Machine.Chips.VideoRaster.Mono, "mono"),
                 })
        {
            var bench = new Bench();
            bench.WriteByte(value, 0xFF8260);
            bench.Stop();
            bench.Run(40_000);

            Check(bench.Machine.Video.Mode == mode && bench.Machine.Video.Raster == raster,
                $"`$FF8260` = {value:x2} writes {name} through the bus — and the raster it selects is {(raster == TheST.Machine.Chips.VideoRaster.Mono ? "the SM124's" : "the colour one")}",
                $"Mode {bench.Machine.Video.Mode}, Raster {bench.Machine.Video.Raster} (the write is a MOVE.B the CPU executed, not a latch a test poked)");
        }

        // `11` is the stopped state (design beam-raster §5): the Shifter's clock stops — its Mode
        // reads low — while the timing latch's bit 1 still names the high-res raster, as the same
        // low two bits name it for every other value (#408: the latches are two chips' state).
        var undefined = new Bench();
        undefined.WriteByte(0x03, 0xFF8260);
        undefined.Stop();
        undefined.Run(40_000);
        Check(undefined.Machine.Video.Mode == TheST.Machine.Chips.VideoMode.Low
              && undefined.Machine.Video.Raster == TheST.Machine.Chips.VideoRaster.Mono,
            "`$FF8260` = 3 stops the Shifter — read as low — while the timing latch's bit 1 still selects the high-res raster",
            $"Mode {undefined.Machine.Video.Mode}, Raster {undefined.Machine.Video.Raster}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 1b. The scale table the mode feeds — §5's last paragraph, one line per mode and zoom.
    // =========================================================================================
    static void TheScaleTable()
    {
        Console.WriteLine("   the scale it feeds — one count an emulated pixel, per mode and axis");

        // The Display rectangle over the picture's own pixels (design/beam-raster.md §6.6):
        // colour 640 × 484.3 over 320 × 200 (low) or 640 × 200 (medium); mono 640 × 443.2 over 640 × 400.
        (FrameMode Mode, FrameMonitor Monitor, int Zoom, double X, double Y)[] rows =
        [
            (FrameMode.Low, FrameMonitor.Colour, 1, 2, 2.4215),
            (FrameMode.Low, FrameMonitor.Colour, 2, 4, 4.843),
            (FrameMode.Medium, FrameMonitor.Colour, 1, 1, 2.4215),
            (FrameMode.Medium, FrameMonitor.Colour, 2, 2, 4.843),
            (FrameMode.Mono, FrameMonitor.Mono, 1, 1, 1.108),
            (FrameMode.Mono, FrameMonitor.Mono, 3, 3, 3.324),
        ];

        foreach ((FrameMode mode, FrameMonitor monitor, int zoom, double x, double y) in rows)
        {
            PointerScale scale = PointerScale.Of(mode, monitor, zoom);
            Check(Math.Abs(scale.X - x) < 1e-9 && Math.Abs(scale.Y - y) < 1e-9,
                $"{(mode == FrameMode.Low ? "low" : mode == FrameMode.Medium ? "medium" : "mono")} res on the {(monitor == FrameMonitor.Mono ? "mono" : "colour")} tube at Z {zoom} divides by {Format(x)} × {Format(y)}",
                $"{Format(scale.X)} × {Format(scale.Y)} host pixels an emulated pixel (the Display rectangle over the picture, times {zoom})");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. The characters — posted through the seam, read back out of TOS's own ring.
    // =========================================================================================
    static void TheTypedCharacters(
        MachineHost host, SeamSession session, string image, KeyboardLayout layout, KeyResolver resolver)
    {
        Console.WriteLine("2. the characters — `abc` posted through the seam, and the image's own ring read back");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the typing leg", "no machine");
            return;
        }

        Dictionary<string, uint> symbols = BootCommand.ReadSymbols(Path.ChangeExtension(image, ".sym"));
        if (!symbols.TryGetValue("_ikbdiorec", out uint ring) || !symbols.TryGetValue("_deskstart", out uint desktopStart))
        {
            Check(false, "the image's symbols carry the ring and the desktop", ".sym without _ikbdiorec or _deskstart");
            return;
        }

        // The desktop is the injection point G9 uses, and the reason it is the point: TOS's IKBD driver is
        // live there, so a posted character is read by the guest rather than lost in its own start-up.
        int desktopFrame = -1;
        for (int frame = 1; frame <= 1400 && desktopFrame < 0; frame++)
        {
            host.Tick();
            uint pc = machine.Cpu.PC;
            if (pc >= desktopStart && pc < desktopStart + 0x20000)
            {
                desktopFrame = frame;
            }
        }

        Check(desktopFrame > 0,
            "the boot reaches the desktop — the frame the seam types at",
            desktopFrame > 0 ? $"desktop executed at frame {desktopFrame}" : "the boot never reached the desktop in 1400 frames");

        if (desktopFrame < 0)
        {
            return;
        }

        for (int frame = 0; frame < AfterDesktop; frame++)
        {
            host.Tick();
        }

        // `abc`, one character a frame each held one frame — a burst at one instant is reported in the
        // scan's phase order, not the typist's (`design/input-path.md` §7's 2026-12-02 measurement).
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        var expected = new List<(int Position, int Code)>();
        foreach (char character in "abc")
        {
            int count = resolver.Resolve(
                new KeyStroke(character, KeyBlock.Main, character, HeldModifiers.None), targets);
            if (count != 1)
            {
                Check(false, $"the image's table types '{character}'", $"{count} target(s)");
                return;
            }

            expected.Add((targets[0].Position, layout.Charset.ToCode(character)));
        }

        int size = -1;
        int tail = 0;
        var read = new List<(int Offset, byte Shift, byte Scan, int Character)>();
        long posted = 0;

        // The ring's size and tail are read before the first character, so a record the first tick pushes
        // is read rather than skipped.
        ReadRing(machine, ring, read, ref size, ref tail);

        for (int index = 0; index < expected.Count; index++)
        {
            posted += PostKeys(session, "key-down", ((char)('a' + index)).ToString(), block: 0, held: 0);
            host.Tick();
            ReadRing(machine, ring, read, ref size, ref tail);
            posted += PostKeys(session, "key-up", ((char)('a' + index)).ToString(), block: 0, held: 0);
            host.Tick();
            ReadRing(machine, ring, read, ref size, ref tail);
        }

        for (int frame = 0; frame < DrainFrames; frame++)
        {
            host.Tick();
            ReadRing(machine, ring, read, ref size, ref tail);
        }

        int ordered = Math.Min(read.Count, expected.Count);
        bool sameOrder = ordered == expected.Count && read.Count >= expected.Count;
        for (int index = 0; index < ordered && sameOrder; index++)
        {
            sameOrder = read[index].Scan == expected[index].Position
                        && read[index].Character == expected[index].Code;
        }

        Check(sameOrder,
            "TOS's ring holds `abc` at the positions the image's table names — the character arrived as the image's key",
            $"read {string.Join(", ", read.Select(r => $"${r.Scan:x2}→${r.Character:x2}"))} " +
            $"| expected {string.Join(", ", expected.Select(e => $"${e.Position:x2}→${e.Code:x2}"))} " +
            $"({posted} byte(s) posted through the seam, desktop at frame {desktopFrame})");

        Check(machine.Controllers.UnknownKeys == 0,
            "every make code the seam posted is one the matrix carries — nothing was dropped as unknown",
            $"unknown keys {machine.Controllers.UnknownKeys}");

        Check(machine.Controllers.PressedCells == 0,
            "and every cell the typing closed was opened again — no key left down",
            $"cells closed {machine.Controllers.PressedCells}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The pointer — host pixels to counts, per mode, with the fraction carried.
    // =========================================================================================
    static void ThePointer(MachineHost host, ProjectionSource projections, SeamSession session)
    {
        Console.WriteLine("3. the pointer — 100 host pixels at Z 1 low res, the same at Z 2, and the carried fraction");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the pointer leg", "no machine");
            return;
        }

        Check(host.Mode == FrameMode.Low && projections.Window.Zoom == 1,
            "the booted machine is in low res at Z 1 — 1500 × 1000 of drawing area for the 712 × 545 default window",
            $"mode {FrameModes.NameOf(host.Mode)}, Z {projections.Window.Zoom}");

        // The witness is the chip's own counter, because the scan is what spends the counts: `Move` queues
        // them and a column takes one, so a frame is long enough to spend every count this leg posts and
        // `CountsSpent` is the only place the sum is visible (trap 4 of the brief: the record's instant is
        // the scan's, never the post's).
        long before = machine.Controllers.CountsSpent;

        // The fraction first, on one axis: four 3-pixel moves at scale 2 are six counts, never four and
        // never eight (ADR 0017 §3.4's accumulator, amended 2026-12-10).
        for (int move = 0; move < 4; move++)
        {
            PostPointer(session, dx: 3, dy: 0, button: 0);
        }

        host.Tick();
        long fraction = machine.Controllers.CountsSpent - before;
        Check(fraction == 6,
            "four 3-pixel moves at scale 2 are six counts — the half count is carried, not rounded away",
            $"counts spent {fraction} for 12 host pixels (÷ 2: 1.5 a move, carried)");

        before = machine.Controllers.CountsSpent;

        // 100 host pixels each way at Z 1 low res: 50 counts across (640 / 320 = 2 host pixels a count)
        // and floor(100 / 2.4215) = 41 down (484.3 / 200 = 2.4215), so 91 together.
        PostPointer(session, dx: 100, dy: 100, button: 0);
        host.Tick();
        long atZ1 = machine.Controllers.CountsSpent - before;

        Check(atZ1 == 91,
            "100 host pixels at Z 1 low res are 50 counts across and 41 down — 2 × 2.4215 host pixels a count, and the scan spends all 91",
            $"counts spent {atZ1}, pending {machine.Controllers.Pending(0)}/{machine.Controllers.Pending(1)} after the frame");

        // The same motion in a bigger drawing area: Z 2 doubles both axes (4 × 4.843 host pixels).
        Send(session, new SeamText(SeamType.Hello, Id: 2, AudioRate: 48_000, Width: 1680, Height: 1376, Extensions: "permessage-deflate"));
        Check(projections.Window.Zoom == 2,
            "a 1680 × 1376 area puts the 712 × 545 window at Z 2 — the same machine, drawn twice as large",
            $"Z {projections.Window.Zoom}, window {projections.Window.WindowWidth} × {projections.Window.WindowHeight}");

        before = machine.Controllers.CountsSpent;
        PostPointer(session, dx: 100, dy: 100, button: 0);
        host.Tick();
        long atZ2 = machine.Controllers.CountsSpent - before;

        // The zoom change resets the carried fraction (`PointerAccumulator.Reset`: a new scale is not a
        // rounding debt), so Y is floor(100 / 4.843) = 20 and the total is 25 + 20 = 45.
        PointerScale z2 = PointerScale.Of(host.Mode, projections.Window.Monitor, projections.Window.Zoom);
        Check(atZ2 == 45,
            "the same 100 host pixels at Z 2 are 25 counts across and 20 down — the machine's pointer keeps the speed the host's has on screen",
            $"counts spent {atZ2} (scale {Format(z2.X)} × {Format(z2.Y)} host pixels a count)");

        // The buttons ride the same record: a press with no motion is a record of its own.
        before = machine.Controllers.CountsSpent;
        long records = machine.Controllers.MouseRecords;
        PostPointer(session, dx: 0, dy: 0, button: 0x02);
        host.Tick();
        Check(machine.Controllers.CountsSpent == before && machine.Controllers.MouseRecords >= records,
            "a button with no motion is a record and no count — left is bit 1 of the event's mask, right bit 0",
            $"counts spent {machine.Controllers.CountsSpent - before}, mouse records {machine.Controllers.MouseRecords - records}, " +
            $"left {machine.Controllers.LeftButton}, right {machine.Controllers.RightButton}");
        PostPointer(session, dx: 0, dy: 0, button: 0);
        host.Tick();

        // Back to Z 1 for the legs that follow.
        Send(session, new SeamText(SeamType.Hello, Id: 3, AudioRate: 48_000, Width: 1500, Height: 1000, Extensions: "permessage-deflate"));
        Console.WriteLine();
    }

    // =========================================================================================
    // 4. The ports — the two selectors, two pads at once, and what a pad in port 0 displaces.
    // =========================================================================================
    static void ThePorts(MachineHost host, CommandSet commands, SeamSession session)
    {
        Console.WriteLine("4. the ports — two pads, one a socket: port 1's reaches the chip as $FF, port 0's as $FE");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the ports leg", "no machine");
            return;
        }

        SeamText accepted = Command(session, id: 20, name: "port1", argument: "joystick");
        Check(accepted.Ok && commands.HoldsPad(1) && commands.Port0 == PortDevice.Mouse,
            "`port1 joystick` is accepted — the pad is in the second socket and the mouse stays in the first",
            $"{accepted.Ok} {accepted.Value}");

        long sticks = machine.Controllers.StickEvents;
        Send(session, Posts(new SeamEvent("stick", null, 0, 0, 0, Levels: 0x02 | 0x80, Port: 1)));
        host.Tick();
        host.Tick();

        Check(machine.Controllers.StickEvents == sticks + 1 && machine.Controllers.StickLevel == 0x02
              && machine.Controllers.TriggerLevel,
            "the pad's `down` and its trigger reach the chip's own seam — the levels its four pins carry",
            $"stick events {machine.Controllers.StickEvents - sticks}, level ${machine.Controllers.StickLevel:x2}, " +
            $"trigger {machine.Controllers.TriggerLevel} (bit 7 is the trigger, bit 1 `down`)");

        Check(machine.Controllers.Stick1Records > 0,
            "and the scan builds port 1's record from them — `$FF`",
            $"port 1 records {machine.Controllers.Stick1Records} of {machine.Controllers.StickRecords}");

        // **Two pads at once (#311)**: the second selector no longer unplugs the first.
        SeamText onPort0 = Command(session, id: 21, name: "port0", argument: "joystick");
        Check(onPort0.Ok && commands.HoldsPad(0) && commands.HoldsPad(1) && !commands.MousePlugged,
            "`port0 joystick` plugs a pad into the first socket and leaves the second's pad where it is — " +
            "the IKBD reads both sticks, so nothing has to let go",
            $"{onPort0.Ok} {onPort0.Value} (pads {commands.Port0}/{commands.Port1}, mouse {commands.MousePlugged})");

        long port0 = machine.Controllers.StickEvents;
        Send(session, Posts(new SeamEvent("stick", null, 0, 0, 0, Levels: 0x01 | 0x80, Port: 0)));
        host.Tick();
        host.Tick();

        Check(machine.Controllers.StickEvents == port0 + 1 && machine.Controllers.Stick0Level == 0x01
              && machine.Controllers.Trigger0Level && machine.Controllers.StickLevel == 0x02,
            "and the first pad's own event lands on port 0 — its levels are the other four, kept apart",
            $"port 0 level ${machine.Controllers.Stick0Level:x2} trigger {machine.Controllers.Trigger0Level}, " +
            $"port 1 still ${machine.Controllers.StickLevel:x2}");

        long pointerEvents = machine.Controllers.PointerEvents;
        SeamText ack = Send(session, Posts(new SeamEvent("pointer", null, 0, 0, 0, Dx: 40, Dy: 40)));
        host.Tick();

        Check(machine.Controllers.PointerEvents == pointerEvents
              && machine.Controllers.Pending(0) == 0 && machine.Controllers.Pending(1) == 0,
            "a pad in port 0 displaces the mouse — the motion stops at the socket, and no count is queued",
            $"pointer events {machine.Controllers.PointerEvents - pointerEvents}, pending {machine.Controllers.Pending(0)}/" +
            $"{machine.Controllers.Pending(1)}, ack accepted {ack.Accepted} acted {ack.Acted} ignored {ack.Ignored}");

        // A socket the seam does not call `joystick` has no pad: the event is counted, not misrouted.
        SeamText unplugs = Command(session, id: 22, name: "port1", argument: "none");
        long quiet = machine.Controllers.StickEvents;
        Send(session, Posts(new SeamEvent("stick", null, 0, 0, 0, Levels: 0x04, Port: 1)));
        Check(unplugs.Ok && machine.Controllers.StickEvents == quiet
              && machine.Controllers.StickLevel == 0x02 && commands.HoldsPad(0),
            "and with the second socket emptied its events are ignored — port 1 keeps the level it had",
            $"events {machine.Controllers.StickEvents - quiet}, level ${machine.Controllers.StickLevel:x2}");

        SeamText back = Command(session, id: 23, name: "port0", argument: "mouse");
        Check(back.Ok && commands.MousePlugged && !commands.HoldsPad(0),
            "the mouse comes back to the first socket", $"{back.Value}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 5. Losing focus — three keys down, a blur, and no cell left closed.
    // =========================================================================================
    static void TheLossOfFocus(MachineHost host, SeamSession session)
    {
        Console.WriteLine("5. losing focus — three keys down, then the seam's own release");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the focus leg", "no machine");
            return;
        }

        foreach (char character in "def")
        {
            PostKeys(session, "key-down", character.ToString(), block: 0, held: 0);
        }

        host.Tick();
        host.Tick();
        int closed = machine.Controllers.PressedCells;

        SeamText ack = Send(session, Posts(new SeamEvent("blur", null, 0, 0, 0)));
        host.Tick();
        host.Tick();

        Check(closed == 3,
            "three posted key-downs close three cells — the priority the blur has to undo",
            $"{closed} cells closed before the blur");

        Check(machine.Controllers.PressedCells == 0,
            "`blur` sends the break for every key the host held — not one cell is left closed",
            $"{machine.Controllers.PressedCells} cells closed after the blur, ack acted {ack.Acted}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 5b. the host key's own identity — a modifier change mid-stroke and the Shift the host holds (#685)
    // =========================================================================================
    static void TheHostKeyIdentity(
        MachineHost host, ProjectionSource projections, SeamSession session, string image, KeyboardLayout layout,
        KeyResolver resolver, KeyboardLayouts tables)
    {
        Console.WriteLine("5b. the host key's own identity — a modifier change mid-stroke and the Shift the host holds (#685)");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the key-identity leg", "no machine");
            return;
        }

        Dictionary<string, uint> symbols = BootCommand.ReadSymbols(Path.ChangeExtension(image, ".sym"));
        if (!symbols.TryGetValue("_ikbdiorec", out uint ring))
        {
            Check(false, "the image's symbols carry TOS's ring", ".sym without _ikbdiorec");
            return;
        }

        // A1 — key-down 'a' (held 0), then key-up 'A' (held 1) at the same host key position: the break
        // must land on the ACIA at the make's position, the cell must open, and no repeat may follow.
        int size = -1, tail = 0;
        var read = new List<(int Offset, byte Shift, byte Scan, int Character)>();
        ReadRing(machine, ring, read, ref size, ref tail);
        int receivedBefore = Received(session, 81);

        SeamText downAck = PostWire(session,
            "{\"kind\":\"key-down\",\"character\":\"a\",\"block\":0,\"position\":30,\"held\":0,\"at\":0}");
        host.Tick();
        int closed = machine.Controllers.PressedCells;
        SeamText upAck = PostWire(session,
            "{\"kind\":\"key-up\",\"character\":\"A\",\"block\":0,\"position\":30,\"held\":1,\"at\":0}");
        host.Tick();
        int closedAfter = machine.Controllers.PressedCells;

        for (int frame = 0; frame < DrainFrames; frame++)
        {
            host.Tick();
            ReadRing(machine, ring, read, ref size, ref tail);
        }

        List<int> wire = NewBytes(session, 81, receivedBefore, out _);
        int makeAt = wire.IndexOf(0x1E);
        int breakAt = wire.IndexOf(0x9E);
        int repeats = 0;
        foreach (var record in read)
        {
            if (record.Character == 'a' && record.Scan == 0x1E)
            {
                repeats++;
            }
        }

        Check(closed == 1 && downAck.Acted == 1 && upAck.Acted == 1,
            "a key-down 'a' closes one cell and the seam acts on both strokes",
            $"closed {closed}, ack acted {downAck.Acted}/{upAck.Acted}");
        Check(breakAt > makeAt && makeAt >= 0 && closedAfter == 0,
            "key-up 'A' after key-down 'a' breaks the make of the same position — the break is on the ACIA, the cell is open",
            $"wire {string.Join(' ', wire.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)))}, {closedAfter} cell(s) closed");
        Check(repeats == 1,
            "the machine does not repeat the character after the release — one 'a' in TOS's ring over the drain",
            $"{repeats} record(s) for 'a' over {DrainFrames} frames (a stuck make repeats at the key-click cadence)");

        // A2 — UK table, '7' unshifted: Shift down (2A), '7' (AA 08), release (88 2A), Shift up (AA) —
        // the resolver's bytes, which the seam offers one scan pass apart so the guest reads them in
        // that order. The machine's Shift ends up and the next 'a' is 'a'.
        ReadRing(machine, ring, read, ref size, ref tail);
        int ukStart = read.Count;
        int ukBefore = Received(session, 82);
        PostWire(session, "{\"kind\":\"key-down\",\"block\":0,\"position\":42,\"held\":1,\"at\":0}");
        host.Tick();
        ReadRing(machine, ring, read, ref size, ref tail);
        List<int> stepShiftDown = NewBytes(session, 82, ukBefore, out int ukCount);

        PostWire(session, "{\"kind\":\"key-down\",\"character\":\"7\",\"block\":0,\"position\":8,\"held\":1,\"at\":0}");
        host.Tick();
        ReadRing(machine, ring, read, ref size, ref tail);
        List<int> stepSevenDown = NewBytes(session, 82, ukCount, out ukCount);

        PostWire(session, "{\"kind\":\"key-up\",\"character\":\"7\",\"block\":0,\"position\":8,\"held\":1,\"at\":0}");
        host.Tick();
        ReadRing(machine, ring, read, ref size, ref tail);
        List<int> stepSevenUp = NewBytes(session, 82, ukCount, out ukCount);

        PostWire(session, "{\"kind\":\"key-up\",\"block\":0,\"position\":42,\"held\":0,\"at\":0}");
        host.Tick();
        ReadRing(machine, ring, read, ref size, ref tail);
        List<int> stepShiftUp = NewBytes(session, 82, ukCount, out ukCount);

        int heldAfter = machine.Controllers.PressedCells;
        PostWire(session, "{\"kind\":\"key-down\",\"character\":\"a\",\"block\":0,\"position\":30,\"held\":0,\"at\":0}");
        host.Tick();
        PostWire(session, "{\"kind\":\"key-up\",\"character\":\"a\",\"block\":0,\"position\":30,\"held\":0,\"at\":0}");
        host.Tick();
        for (int frame = 0; frame < 30; frame++)
        {
            host.Tick();
            ReadRing(machine, ring, read, ref size, ref tail);
        }

        var typed = read.Skip(ukStart).ToList();
        bool lastA = typed.Count >= 1 && typed[^1].Character == 0x61 && typed[^1].Scan == 0x1E;
        bool sevenSeen = typed.Any(r => r.Character == 0x37 && r.Scan == 0x08);

        Check(Hex(stepShiftDown) == "2A" && Hex(stepSevenDown) == "AA 08" && Hex(stepSevenUp) == "88 2A"
              && Hex(stepShiftUp) == "AA" && heldAfter == 0,
            "Shift down (2A), 7 (AA 08), release (88 2A), Shift up (AA): the host's Shift key ends up",
            $"shift↓ {Hex(stepShiftDown)}, 7↓ {Hex(stepSevenDown)}, 7↑ {Hex(stepSevenUp)}, shift↑ {Hex(stepShiftUp)}, {heldAfter} cell(s) closed");
        Check(sevenSeen && lastA,
            "the shifted host digit arrives as '7' and the next 'a' is 'a' — the machine's Shift was the host's own key, not left latched",
            $"ring: {string.Join(", ", typed.TakeLast(4).Select(r => $"{r.Scan:x2}→{r.Character:x2}"))}");

        // A2 — the French table, where '7' is a shifted entry: under held Shift the digit's make must
        // travel behind the host's own Shift make ($2A) that the seam now posts; no wrapper byte.
        int frBefore = Received(session, 83);
        KeyResolver french = new(tables, tables.LayoutOf("etos256fr.img").Id);
        projections.Keyboard = french;
        PostWire(session, "{\"kind\":\"key-down\",\"block\":0,\"position\":42,\"held\":1,\"at\":0}");
        host.Tick();
        List<int> frShiftDown = NewBytes(session, 83, frBefore, out int frCount);
        PostWire(session, "{\"kind\":\"key-down\",\"character\":\"7\",\"block\":0,\"position\":8,\"held\":1,\"at\":0}");
        host.Tick();
        List<int> frSevenDown = NewBytes(session, 83, frCount, out frCount);
        PostWire(session, "{\"kind\":\"key-up\",\"character\":\"7\",\"block\":0,\"position\":8,\"held\":1,\"at\":0}");
        host.Tick();
        List<int> frSevenUp = NewBytes(session, 83, frCount, out frCount);
        PostWire(session, "{\"kind\":\"key-up\",\"block\":0,\"position\":42,\"held\":0,\"at\":0}");
        host.Tick();
        List<int> frShiftUp = NewBytes(session, 83, frCount, out _);
        projections.Keyboard = resolver;

        Check(Hex(frShiftDown) == "2A" && Hex(frSevenDown) == "08" && Hex(frSevenUp) == "88" && Hex(frShiftUp) == "AA",
            "on the French table '7' is a shifted entry: the Shift make ($2A) is the host's key and the digit's make travels alone under held: 1",
            $"Shift↓ {Hex(frShiftDown)}, 7↓ {Hex(frSevenDown)}, 7↑ {Hex(frSevenUp)}, Shift↑ {Hex(frShiftUp)}");

        Console.WriteLine();
    }

    // =========================================================================================
    // 5c. the no-character keys — the grid's own slots, posted by position with no character (#707)
    // =========================================================================================
    static void TheNoCharacterKeys(MachineHost host, SeamSession session)
    {
        Console.WriteLine("5c. the no-character keys — an arrow, an F-key and Caps Lock posted by their grid position (#707)");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the no-character leg", "no machine");
            return;
        }

        // The grid's own slots (research/keyboard-rows.json): ↑ $48, F1 $3B, Caps Lock $3A. The page
        // (`ui/main.js` `KEY_SLOTS`) now posts these by position with no character; the seam's resolver
        // passes a position stroke through `PositionTarget`, and the IKBD's make/break pair is the
        // slot's code and its break.
        (string Key, int Position, string Make, string Break, string Pair)[] rows =
        [
            ("↑", 0x48, "48", "C8", "48 C8"),
            ("F1", 0x3B, "3B", "BB", "3B BB"),
            ("Caps Lock", 0x3A, "3A", "BA", "3A BA"),
        ];

        int id = 84;
        foreach ((string key, int position, string make, string brk, string pair) in rows)
        {
            int before = Received(session, id);
            SeamText down = PostWire(session,
                "{\"kind\":\"key-down\",\"position\":" + position + ",\"block\":0,\"held\":0,\"at\":0}");
            host.Tick();
            SeamText up = PostWire(session,
                "{\"kind\":\"key-up\",\"position\":" + position + ",\"block\":0,\"held\":0,\"at\":0}");
            for (int frame = 0; frame < 6; frame++)
            {
                host.Tick();
            }

            List<int> wire = NewBytes(session, id, before, out _);
            id++;
            Check(down.Acted == 1 && up.Acted == 1 && Hex(wire) == pair && machine.Controllers.PressedCells == 0,
                $"`{key}` posted by its grid position (${position:x2}) with no character is the IKBD's make/break pair `${make}`/`${brk}`",
                $"wire {Hex(wire)} against ${pair}, ack acted {down.Acted}/{up.Acted}, {machine.Controllers.PressedCells} cell(s) closed");
        }

        // A no-character stroke the grid does not name carries no position (trap 5): the seam refuses
        // position −1, so the page must drop such a key rather than post it at −1.
        SeamText refused = PostWire(session, "{\"kind\":\"key-down\",\"block\":0,\"held\":0,\"at\":0}");
        Check(refused.Acted == 0,
            "a stroke with no character and no position posts nothing — the seam refuses it, so the page drops a key the grid does not name",
            $"ack acted {refused.Acted} ignored {refused.Ignored}");

        // The grid the page reads (`research/keyboard-rows.json` `names`) carries every no-character cap
        // `KEY_SLOTS` maps, at the slot its position names — the labels are the grid's, not the browser's.
        var expected = new (string Name, int Position)[]
        {
            ("↑", 0x48), ("↓", 0x50), ("←", 0x4B), ("→", 0x4D),
            ("F1", 0x3B), ("F2", 0x3C), ("F3", 0x3D), ("F4", 0x3E), ("F5", 0x3F),
            ("F6", 0x40), ("F7", 0x41), ("F8", 0x42), ("F9", 0x43), ("F10", 0x44),
            ("Help", 0x62), ("Undo", 0x61), ("Delete", 0x53), ("Insert", 0x52), ("Clr Home", 0x47),
            ("Caps Lock", 0x3A), ("Control", 0x1D), ("Alternate", 0x38),
            ("Shift", 0x2A), ("Shift", 0x36),
        };
        var slots = new List<(string Name, int Position)>();
        using (JsonDocument grid = JsonDocument.Parse(File.ReadAllText(DefaultRows)))
        {
            foreach (JsonElement row in grid.RootElement.GetProperty("rows").EnumerateArray())
            {
                foreach (JsonElement slot in row.GetProperty("slots").EnumerateArray())
                {
                    if (slot.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String)
                    {
                        slots.Add((name.GetString()!, slot.GetProperty("position").GetInt32()));
                    }
                }
            }
        }

        var missing = expected.Where(e => !slots.Contains((e.Name, e.Position))).ToList();
        Check(missing.Count == 0,
            "the grid names every no-character cap the page maps, at the slot its position names — arrows, F1–F10, Help, Undo, Delete, Insert, Clr Home, Caps Lock, the three modifiers and both Shifts",
            missing.Count == 0
                ? $"{expected.Length} name/position pair(s) found in {slots.Count} named slot(s)"
                : $"missing: {string.Join(", ", missing.Select(m => $"{m.Name}@${m.Position:x2}"))}");

        Console.WriteLine();
    }

    /// <summary>The keyboard ACIA's bytes still in the debug ledger, after the count <paramref name="before"/>.</summary>
    static int Received(SeamSession session, int id)
    {
        string answer = Projection(session, id, "debug-input");
        using JsonDocument document = JsonDocument.Parse(answer);
        return document.RootElement.TryGetProperty("bytesReceived", out JsonElement count) ? count.GetInt32() : 0;
    }

    /// <summary>Every byte the keyboard ACIA received since <paramref name="before"/>, in order.</summary>
    static List<int> NewBytes(SeamSession session, int id, int before, out int received)
    {
        string answer = Projection(session, id, "debug-input");
        using JsonDocument document = JsonDocument.Parse(answer);
        JsonElement root = document.RootElement;
        received = root.GetProperty("bytesReceived").GetInt32();
        var all = new List<int>();
        if (root.TryGetProperty("bytes", out JsonElement array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement entry in array.EnumerateArray())
            {
                all.Add(entry.GetProperty("value").GetInt32());
            }
        }

        int take = Math.Clamp(received - before, 0, all.Count);
        return all.Skip(all.Count - take).ToList();
    }

    static string Hex(List<int> bytes) =>
        string.Join(" ", bytes.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)));

    // =========================================================================================
    // 6. the mode in the projections — the reader the pointer's scale and the page both use.
    // =========================================================================================
    static void TheModeInTheProjections(MachineHost host, SeamSession session)
    {
        Console.WriteLine("6. the mode in the projections — `screen-geometry` and `status` carry it");

        MachineModel? machine = host.Machine;
        if (machine is null)
        {
            Check(false, "the machine is powered on for the mode leg", "no machine");
            return;
        }

        string geometry = Projection(session, 30, "screen-geometry");
        string status = Projection(session, 31, "status");
        Check(Json(geometry, "mode") == "low" && Json(status, "mode") == "low",
            "the booted machine answers `low` in both projections — the mode $FF8260 holds after TOS's own write",
            $"screen-geometry {Json(geometry, "mode")}, status {Json(status, "mode")}, host {FrameModes.NameOf(host.Mode)}");

        // The guest's own register, through the entry the System Control Unit's decode hands the write to.
        // Leg 1 proved that entry is reachable from the bus; this leg proves the projections read it live.
        machine.Video.RegisterShifter(TheST.Machine.Chips.Video.ModeRegister, 0x01, isWrite: true);
        geometry = Projection(session, 32, "screen-geometry");
        status = Projection(session, 33, "status");
        Check(Json(geometry, "mode") == "medium" && Json(status, "mode") == "medium" && host.Mode == FrameMode.Medium,
            "`$FF8260` = 1 makes both projections answer `medium` — the low/medium bit the raster cannot carry",
            $"screen-geometry {Json(geometry, "mode")}, status {Json(status, "mode")}, raster {Json(geometry, "raster")}");

        machine.Video.RegisterShifter(TheST.Machine.Chips.Video.ModeRegister, 0x00, isWrite: true);
        Console.WriteLine();
    }

    // =========================================================================================
    // 7. The keyboard table's columns — the counts from the image's own table.
    // =========================================================================================
    static void TheKeyboardTablesColumns(SeamSession session, KeyboardLayout layout, KeyResolver resolver)
    {
        Console.WriteLine("7. the keyboard table's columns — one per position, the pairs being its two columns");

        int positions = 0, pairs = 0, singles = 0;
        for (int position = 0; position < KeyboardLayout.Columns; position++)
        {
            byte plain = layout.CodeAt(KeyColumn.Normal, position);
            byte shifted = layout.CodeAt(KeyColumn.Shifted, position);
            if (plain == 0 && shifted == 0)
            {
                continue;
            }

            positions++;
            if (shifted != 0 && shifted != plain)
            {
                pairs++;
            }
            else
            {
                singles++;
            }
        }

        string table = Projection(session, 40, "keyboard-table");
        using JsonDocument document = JsonDocument.Parse(table);
        JsonElement root = document.RootElement;
        int answeredPositions = root.GetProperty("positions").GetInt32();
        int answeredPairs = root.GetProperty("pairs").GetInt32();
        int answeredSingles = root.GetProperty("singles").GetInt32();
        int rows = root.GetProperty("rows").GetArrayLength();

        // #251: the member the page's tooltips read. It is written in **both** branches — `null` for the
        // empty answer, the image's own id when a table is loaded — so a page can name the layout it is
        // drawing without holding a table of its own (`design/host-layer.md` §2.1).
        string? answeredLayout = root.TryGetProperty("layout", out JsonElement layoutName)
            && layoutName.ValueKind == JsonValueKind.String
                ? layoutName.GetString()
                : null;

        Check(answeredLayout == resolver.Layout.Id,
            "`layout` names the image's own table, in the answer that carries the rows — the member the page's tooltips read (#251)",
            $"layout {(answeredLayout is null ? "absent" : $"'{answeredLayout}'")} against the resolver's '{resolver.Layout.Id}'");

        // #264: the places. The answer carries the physical grid — six rows of slots — so the page draws
        // the keyboard's own shape and hangs these characters on it.
        JsonElement grid = root.GetProperty("grid");
        int gridRows = grid.ValueKind == JsonValueKind.Object ? grid.GetProperty("rows").GetArrayLength() : 0;
        int gridSlots = 0;
        bool offsets = gridRows > 0;
        foreach (JsonElement one in gridRows > 0 ? grid.GetProperty("rows").EnumerateArray() : default)
        {
            JsonElement[] slots = one.GetProperty("slots").EnumerateArray().ToArray();
            gridSlots += slots.Length;
            // The slots are on the keyboard's own axis: left to right, and never on top of each other.
            double cursor = 0;
            foreach (JsonElement slot in slots)
            {
                double left = slot.GetProperty("left").GetDouble();
                double width = slot.GetProperty("width").GetDouble();
                offsets &= left >= cursor;
                cursor = left + width;
            }
        }

        Check(gridRows == 6 && gridSlots == KeyboardPositions.Count && offsets,
            "the answer carries the keyboard's grid — six rows of slots on the keyboard's own axis (#264)",
            $"{gridRows} row(s), {gridSlots} slot(s) against the machine's {KeyboardPositions.Count} key(s), "
            + (offsets ? "the offsets run left to right and never overlap" : "an offset runs backwards or overlaps"));

        bool everyKind = gridSlots > 0;
        if (gridSlots > 0)
        {
            foreach (JsonElement one in grid.GetProperty("rows").EnumerateArray())
            {
                foreach (JsonElement slot in one.GetProperty("slots").EnumerateArray())
                {
                    string kind = slot.GetProperty("class").GetString() ?? "?";
                    everyKind &= kind is "legend" or "keypad" or "chrome" or "modifier";
                }
            }
        }

        Check(everyKind,
            "every slot carries one of the four kinds — a legend, a keypad key, the chrome or a modifier",
            "the classes are the grid's own four (research/keyboard-rows.json)");

        Check(answeredPositions == positions && answeredPairs == pairs && answeredSingles == singles && rows == positions,
            "the table's rows are the positions the image prints at — the counts are the image's, not a list",
            $"{rows} row(s) for {positions} position(s): {pairs} pair(s) + {singles} single(s) " +
            $"({answeredPairs} / {answeredSingles} as the projection answered them)");

        Check(pairs + singles == positions && answeredPairs == pairs,
            "the grouping is arithmetic the page can rely on: every position is a pair or a single, never both",
            $"{pairs} + {singles} = {pairs + singles} of {positions}");

        // The pair's alternative is the character the resolver reaches through the Shift wrapper: the two
        // facts the page draws (the key's two legends) and types (a Shift-wrapped make) name the same key.
        int wrapped = 0;
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        for (int position = 0; position < KeyboardLayout.Columns; position++)
        {
            byte code = layout.CodeAt(KeyColumn.Shifted, position);
            byte plain = layout.CodeAt(KeyColumn.Normal, position);
            if (code == 0 || code == plain)
            {
                continue;
            }

            int character = layout.Charset.ToCharacter(code, out bool named);
            if (!named)
            {
                continue;
            }

            if (resolver.Resolve(new KeyStroke(character, KeyBlock.Main, character, HeldModifiers.None), targets) == 1
                && targets[0].Position == position && targets[0].NeedsShift)
            {
                wrapped++;
            }
        }

        Check(wrapped > 0,
            "the shifted column's characters are the ones the resolver wraps in Shift — the alternative is a legend, not a second key",
            $"{wrapped} of {pairs} pair(s) resolve to their own position with NeedsShift (the rest are typed from another key's unshifted column first, which is the resolver's own order)");

        Console.WriteLine();
    }

    // =========================================================================================
    // The instruments
    // =========================================================================================

    /// <summary>One `post`, its answer decoded.</summary>
    static SeamText Send(SeamSession session, SeamText request) =>
        SeamCodec.Decode(session.Receive(WireMessage.Text(request))[0].TextOrThrow());

    /// <summary>A `post` carrying one event.</summary>
    static SeamText Posts(SeamEvent posted) =>
        new(SeamType.Post, Id: 99, Events: [posted]);

    /// <summary>
    /// A `post` decoded from its wire JSON — so a row can carry the optional `position` field (#685)
    /// without naming a member the base tree's <see cref="SeamEvent"/> lacks (the red proof stashes the
    /// model and runs the same check over it).
    /// </summary>
    static SeamText PostWire(SeamSession session, string events)
    {
        SeamText request = SeamCodec.Decode("{\"type\":\"post\",\"id\":92,\"events\":[" + events + "]}");
        return Send(session, request);
    }

    /// <summary>Posts one keystroke; answers how many events the seam acted on (0 or 1).</summary>
    static int PostKeys(SeamSession session, string kind, string character, int block, int held)
    {
        SeamText ack = Send(session, Posts(new SeamEvent(kind, character, block, 0, 0, Held: held)));
        return ack.Acted;
    }

    /// <summary>Posts one pointer motion, in host pixels, with the two button levels as a mask.</summary>
    static void PostPointer(SeamSession session, int dx, int dy, int button) =>
        Send(session, Posts(new SeamEvent("pointer", null, 0, 0, button, Dx: dx, Dy: dy)));

    /// <summary>Runs the scan until the counts it owes are spent — two frames is a hundred and some columns.</summary>
    static void SpendTheCounts(MachineHost host)
    {
        for (int frame = 0; frame < 6; frame++)
        {
            host.Tick();
        }
    }

    /// <summary>Runs one command, its answer decoded.</summary>
    static SeamText Command(SeamSession session, int id, string name, string? argument) =>
        SeamCodec.Decode(session.Receive(WireMessage.Text(
            new SeamText(SeamType.Command, Id: id, Name: name, Argument: argument)))[0].TextOrThrow());

    /// <summary>Asks one projection, its value as JSON text (the empty object when it was refused).</summary>
    static string Projection(SeamSession session, int id, string kind)
    {
        SeamText answer = SeamCodec.Decode(session.Receive(WireMessage.Text(
            new SeamText(SeamType.Projection, Id: id, Kind: kind)))[0].TextOrThrow());
        return answer.Value ?? "{}";
    }

    /// <summary>One string member of an answered projection.</summary>
    static string? Json(string value, string member)
    {
        using JsonDocument document = JsonDocument.Parse(value);
        return document.RootElement.TryGetProperty(member, out JsonElement element)
               && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;
    }

    /// <summary>A pointer scale printed to four decimals — `2`, `2.4215`, `4.843` — never with the thread's culture.</summary>
    static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// TOS's own ring (`_ikbdiorec`, `bios/iorec.h`): `buf`, `size`, `head`, `tail`, four-byte records.
    /// The store is `tail += 4` *then* write, so the walk is `(tail, now]` — reading the old tail names
    /// the previous record (`design/input-path.md` §7's 2026-12-02 measurement).
    /// </summary>
    static void ReadRing(MachineModel machine, uint iorec, List<(int Offset, byte Shift, byte Scan, int Character)> into, ref int size, ref int tail)
    {
        if (size < 0)
        {
            size = machine.PeekWord(iorec + 4);
            tail = machine.PeekWord(iorec + 8);
            return;
        }

        int now = machine.PeekWord(iorec + 8);
        if (size <= 0 || now == tail)
        {
            return;
        }

        uint buffer = machine.PeekLong(iorec);
        int width = ((now - tail) % size + size) % size;
        for (int step = 4; step <= width; step += 4)
        {
            int at = (tail + step) % size;
            uint address = buffer + (uint)at;
            into.Add((at, machine.PeekByte(address), machine.PeekByte(address + 1), machine.PeekWord(address + 2)));
        }

        tail = now;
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

    /// <summary>
    /// A bare machine that writes one byte and stops — the smallest program whose write the CPU's own bus
    /// cycle performs, which is what makes `Video.Mode` a reading of the register rather than of a latch.
    /// </summary>
    sealed class Bench
    {
        readonly List<ushort> _code = [];
        bool _started;

        public Bench()
        {
            Machine = new MachineModel(TheST.Machine.Monitor.Colour);

            var rom = new byte[0x40000];
            rom[0x0000] = 0x00;     // SSP $0007F000
            rom[0x0001] = 0x07;
            rom[0x0002] = 0xF0;
            rom[0x0003] = 0x00;
            rom[0x0004] = 0x00;     // PC $00000100 — the program below
            rom[0x0005] = 0x00;
            rom[0x0006] = 0x01;
            rom[0x0007] = 0x00;
            Machine.LoadRom(rom);
        }

        public MachineModel Machine { get; }

        /// <summary>`MOVE.B #value,(address).L` — one write, through the bus.</summary>
        public void WriteByte(byte value, uint address)
        {
            _code.Add(0x13FC);
            _code.Add(value);
            _code.Add((ushort)(address >> 16));
            _code.Add((ushort)address);
        }

        /// <summary>`STOP #$2700` — the part retires nothing after it, so the write is the last thing it did.</summary>
        public void Stop()
        {
            _code.Add(0x4E72);
            _code.Add(0x2700);
        }

        public void Run(long until)
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Count; index++)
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
}
