using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using TheST.Emulator.Analysis.Inputs;
using TheST.Emulator.Input;
using TheST.Emulator.Media;
using TheST.Machine;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

/// <summary>
/// <c>boot</c> — the machine's own trace (design/validation.md §3, G1/G2/G6, and G9 with
/// <c>--type</c>). It boots <c>roms/emutos-1.4/etos256uk.img</c> — hash-checked against the manifest
/// before the first instruction — and runs to the GEM desktop.
/// </summary>
internal static class BootCommand
{
    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";
    const string DefaultManifest = "roms/emutos-1.4-manifest.json";

    /// <summary>The image-side tables #148 built (ADR 0017 §3.2): the character → position join.</summary>
    const string DefaultLayouts = "research/keyboard-layouts.json";

    /// <summary>
    /// The frame after the desktop at which the host posts its characters when <c>--type-frame</c> is
    /// not given: twenty frames of settle, so the AES event loop is already waiting on the keyboard —
    /// and a fixed boundary, because the injection point is the harness's and never the host's speed
    /// (design/input-path.md §7).
    /// </summary>
    const int TypeAfterDesktop = 20;

    /// <summary>
    /// #698: one scripted pointer click — at the absolute frame <see cref="Frame"/> (with
    /// <c>-1</c> meaning the desktop's paint + <see cref="TypeAfterDesktop"/>, the two-argument
    /// <c>--click X Y</c>'s own anchor), at the pointer counts X, Y — a single press pair (+6, +10),
    /// or the double press (+6, +10, +16, +20: select + open) <see cref="Double"/> asks for.
    /// </summary>
    readonly record struct Click(int Frame, int X, int Y, bool Double);

    /// <summary>EmuTOS's own sysvars, from the image's .sym (etos256uk.sym): LONGs at these addresses.</summary>
    const uint Frclock = 0x466;
    const uint Vbclock = 0x462;
    const uint HZ200 = 0x4BA;

    /// <summary>The drives TOS found, one bit each (include/tosvars.h): zero means none answered.</summary>
    const uint Drvbits = 0x4C2;

    /// <summary>
    /// The ROM's own panic record (bios/vectors.S: any_vec dumps the registers, the exception number and
    /// 16 words of stack here before jmp dopanic). <c>_proc_lives</c> is the magic 0x12345678 that says a
    /// panic happened at all — the fastest way to tell "the ROM gave up" from "the ROM is waiting".
    /// </summary>
    const uint ProcLives = 0x380;
    const uint ProcEnum = 0x3C4;
    const uint ProcStack = 0x3CC;
    const uint ProcDregs = 0x384;
    const uint ProcAregs = 0x3A4;
    const uint ProcUsp = 0x3C8;

    internal static int Run(string[] args)
    {
        int frames = 400;
        bool inject = false;
        string? directory = null;
        string image = DefaultImage;
        string? floppy = null;
        int insertAtFrame = 0;
        string? insertPath = null;
        long insertedAt = 0;
        string? pexecText = null;            // #719: FRAME:PROGRAM, the GEMDOS path after the first colon
        int pexecFrame = 0;
        string? pexecProgram = null;
        PexecGuest.Installed? pexecInstalled = null;
        string pexecRefusal = string.Empty;
        bool keepFrames = false;
        bool trace = false;
        bool ringAtEnd = false;
        int probeEvery = 25;
        string? typeText = null;
        int typeFrameAsked = -1;
        string layoutsPath = DefaultLayouts;
        string? frameOut = null;
        string? screenOut = null;
        string? vdiLog = null;
        var peeks = new List<string>();
        var watchedNames = new List<string>();
        var clicks = new List<Click>();      // #698: the scripted pointer, in argument order
        string? tosPath = null;
        string tosPolicy = TosImage.DefaultPolicy;
        string tosAnchors = TosImage.DefaultAnchors;
        TheST.Machine.Monitor monitor = TheST.Machine.Monitor.Colour;
        var scancodeTexts = new List<string>();
        var stickTexts = new List<string>();
        var windowTexts = new List<string>();
        var timedPeekTexts = new List<string>();

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--frames":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out frames) || frames <= 0)
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                case "--inject":
                    inject = true;
                    break;

                case "--type":
                    // The host's characters, as the host's own layout produced them (ADR 0017 §3.3
                    // step 1: a character crosses, never a key). Posted at one fixed frame boundary.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    typeText = args[index];
                    break;

                case "--type-frame":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out typeFrameAsked) || typeFrameAsked <= 0)
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                case "--layouts":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    layoutsPath = args[index];
                    break;

                case "--frame-out":
                    // #165's gate: the last completed picture as a binary plus its sha256. The desktop
                    // is the blitter's witness, and a witness needs an image that can be compared byte
                    // for byte — this is the gate's own run producing that image, not a second boot.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    frameOut = args[index];
                    break;

                case "--screen-out":
                    // #178 phase 2: the screen RAM itself, at `_v_bas_ad`, beside the picture. The
                    // two are different instruments — `Video.Frame` is what the Shifter painted,
                    // 32 000 bytes at the guest's base are what the AES wrote — and only the pair
                    // can say whether a missing glyph is the guest's or the paint's.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    screenOut = args[index];
                    break;

                case "--click":
                    // #178 phase 4: the desktop's own drawing, driven the only way a machine can be
                    // driven — through its keyboard controller's pointer. `--click X Y` pins the
                    // pointer at the origin (a large negative move clamps), walks it to X,Y and
                    // holds the left button down for a few frames: a menu drop, an icon press, a
                    // window drag — whatever the guest does with a press, and whatever it draws.
                    //
                    // #698: repeated, this is the script. `--click FRAME:X:Y[:d]` is a click at the
                    // run's own frame FRAME (`--peek-at`'s frame, counted from power-on): one press
                    // pair — down at FRAME+6, up at FRAME+10 — unless `:d` asks for the second press
                    // (down +16, up +20 — inside the AES's ~22-frame double-click window) that opens
                    // an icon. The two-argument `--click X Y` keeps its own meaning: the double press
                    // at the desktop's paint + 20 (TypeAfterDesktop). A launch from the desktop is a
                    // list of these (Disk A, then the program's icon, then the dialog's OK...), each
                    // at the frame the guest has drawn the state the next one clicks.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    {
                        string text = args[index];
                        if (text.Contains(':', StringComparison.Ordinal))
                        {
                            string[] parts = text.Split(':');
                            if (parts.Length is < 3 or > 4
                                || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int clickAt)
                                || clickAt <= 0
                                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int clickX)
                                || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int clickY)
                                || (parts.Length == 4 && parts[3] != "d"))
                            {
                                Console.Error.WriteLine($"boot FAILED — --click takes 'X Y' or 'FRAME:X:Y[:d]', not '{text}'");
                                return 1;
                            }

                            clicks.Add(new Click(clickAt, clickX, clickY, parts.Length == 4));
                        }
                        else
                        {
                            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int clickX)
                                || ++index >= args.Length
                                || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int clickY))
                            {
                                return Program.Unknown(args[Math.Max(index - 1, 0)]);
                            }

                            clicks.Add(new Click(-1, clickX, clickY, true));   // -1: desktop paint + TypeAfterDesktop
                        }
                    }

                    break;

                case "--trace":
                    trace = true;
                    break;

                case "--ring":
                    ringAtEnd = true;    // append the last 40 instructions to probes.log
                    break;

                case "--probe-every":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out probeEvery))
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                case "--image":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    image = args[index];
                    break;

                case "--keep-frames":
                    // G8's own switch: the run covers exactly `--frames`, no desktop cut-off. The
                    // settle window (150 frames on the desktop) belongs to the fold, where the pair is
                    // the datum and the run should stop once the AES is quiet; a *cost* comparison must
                    // measure the same span on both sides, and two trees whose boots end at different
                    // frames would otherwise never share a `frame_n` (2026-12-01, #140).
                    keepFrames = true;
                    break;
                case "--floppy":
                    // The drive's media, not the ROM's: `--image` is the TOS image this command has
                    // always booted from, and #125's acceptance needs a second image on drive A.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    floppy = args[index];
                    break;

                case "--insert-at":
                    // #290: a mount while the machine runs — the door whose absence kept #266's
                    // acceptance sentence ungradable. `<frame>[:<path>]`: the mount lands on that
                    // frame's boundary, and the path is a second image; with no path the mount is
                    // `--floppy`'s own media, which is the "the same disk, inserted late" case.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    {
                        string text = args[index];
                        int colon = text.IndexOf(':', StringComparison.Ordinal);
                        string number = colon < 0 ? text : text[..colon];
                        if (!int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out insertAtFrame)
                            || insertAtFrame <= 0)
                        {
                            Console.Error.WriteLine($"boot FAILED — --insert-at takes '<frame>[:<path>]', not '{text}'");
                            return 1;
                        }

                        if (colon >= 0)
                        {
                            insertPath = text[(colon + 1)..];
                        }
                    }

                    break;

                case "--pexec":
                    // #719: start a GEMDOS program from the host without the desktop's icons —
                    // `<frame>:<PROGRAM>`, the frame decimal and the rest of the argument (after the
                    // first colon) the GEMDOS path the stub hands Pexec (`A:\NAME.PRG`). The stub
                    // goes into a free `_vblqueue` slot; TOS's VBL handler jsr's it in supervisor
                    // mode (bios/vectors.S:436-447), so no CPU state is touched.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    pexecText = args[index];
                    break;

                case "--monitor":
                    // #180's tube: the start-up input. `--monitor mono` is the SM124, and it is the only
                    // way a boot runs the high-res raster — TOS then reads `GPIP7` inverted and takes its
                    // own mono path from the first frame.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    monitor = args[index] switch
                    {
                        "colour" => TheST.Machine.Monitor.Colour,
                        "mono" => TheST.Machine.Monitor.Mono,
                        _ => (TheST.Machine.Monitor)(-1),
                    };

                    if ((int)monitor < 0)
                    {
                        Console.Error.WriteLine($"boot FAILED — --monitor takes 'colour' or 'mono', not '{args[index]}'");
                        return 1;
                    }

                    break;

                case "--peek":
                    // #182: guest memory at the end of the run, as words beside their ASCII — the
                    // shape of a structure the AES built (an object tree, a TEDINFO, a workstation)
                    // is a reading like any other, and a run that cannot show it costs a trace.
                    // `--peek ADDR:LEN` with both in hex; repeatable.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    peeks.Add(args[index]);
                    break;

                case "--watch":
                    // #182: any `.sym` names, watched at their entry with the caller and the stack —
                    // the AES's and the desktop's own call sequence is a reading of its own, and a
                    // list compiled into the harness cannot follow an investigation.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    watchedNames.AddRange(args[index].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    break;

                case "--vdi-log":
                    // #182: the VDI's own block, read at the call. A screen with no glyph is either a
                    // call that never ran, a call that arrived empty, or one the clip/font refused —
                    // and only the caller's CONTRL/INTIN/PTSIN, dumped inside the routine, separates
                    // them. One line per entry, at the addresses the image's `.sym` names.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    vdiLog = args[index];
                    break;

                case "--out":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    directory = args[index];
                    break;

                case "--tos":
                    // ADR 0010 §4: the owner's own TOS 1.62 image, never fetched and never in the tree.
                    // The accept-list is the identity; a file whose SHA-256 is not on it is refused.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    tosPath = args[index];
                    break;

                case "--tos-policy":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    tosPolicy = args[index];
                    break;

                case "--tos-anchors":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    tosAnchors = args[index];
                    break;

                case "--scancode":
                    // #65's play workload: the `keys` verb's own raw schedule grammar (RawInjection),
                    // posted on the machine's frame clock. Repeatable, kept in argument order. Not
                    // `--inject`, which is G2's host perturbation.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    scancodeTexts.Add(args[index]);
                    break;

                case "--stick":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    stickTexts.Add(args[index]);
                    break;

                case "--window":
                    // NAME:FROM:TO — a frame-price window, in the harness's own timing loop. Reported,
                    // never gated: the desktop boot stays G8's row.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    windowTexts.Add(args[index]);
                    break;

                case "--peek-at":
                    // FRAME:ADDR:LEN — a `--peek` read at a frame boundary instead of at the run's end.
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    timedPeekTexts.Add(args[index]);
                    break;

                default:
                    return Program.Unknown(args[index]);
            }
        }

        // ---- #65: the play workload's schedule, its frame windows and its timed peeks --------------
        // Parsed once the run's length is known (the raw grammar's frames are inside [0, frames)), and
        // by the `keys` verb's own parser (RawInjection) so one schedule means one thing in both
        // instruments. `--scancode`/`--stick` are posted at the frame boundary the `keys` verb posts
        // them at: boundary f is the instant f × Ticks.Frame, taken after frame f has run — the guest
        // samples them in frame f + 1, exactly as the `keys` loop's own boundary does.
        var raw = new List<RawInjection>(scancodeTexts.Count + stickTexts.Count);
        try
        {
            foreach (string text in scancodeTexts)
            {
                raw.Add(RawInjection.ParseScancode(text, frames));
            }

            foreach (string text in stickTexts)
            {
                raw.Add(RawInjection.ParseStick(text, frames));
            }
        }
        catch (ArgumentException refusal)
        {
            Console.Error.WriteLine($"boot FAILED — {refusal.Message}");
            return 1;
        }

        var windows = new List<WindowTotal>(windowTexts.Count);
        foreach (string text in windowTexts)
        {
            string[] fields = text.Split(':');
            if (fields.Length != 3
                || fields[0].Length == 0
                || !fields[0].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
                || !int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int windowFrom)
                || !int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int windowTo)
                || windowFrom < 0 || windowTo > frames || windowFrom >= windowTo)
            {
                Console.Error.WriteLine(
                    $"boot FAILED — --window '{text}' is not NAME:FROM:TO with 0 <= FROM < TO <= --frames ({frames})");
                return 1;
            }

            windows.Add(new WindowTotal(fields[0], windowFrom, windowTo));
        }

        var timedPeeks = new List<(int Frame, uint Address, int Length)>();
        foreach (string text in timedPeekTexts)
        {
            string[] fields = text.Split(':');
            if (fields.Length != 3
                || !int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peekFrame)
                || peekFrame < 1 || peekFrame > frames
                || !uint.TryParse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint peekAt)
                || !int.TryParse(fields[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int peekLen)
                || peekLen <= 0 || peekLen % 2 != 0)
            {
                Console.Error.WriteLine(
                    $"boot FAILED — --peek-at '{text}' is not FRAME:ADDR:LEN (decimal frame in [1, {frames}], hex ADDR and even LEN)");
                return 1;
            }

            timedPeeks.Add((peekFrame, peekAt, peekLen));
        }

        directory ??= Path.Combine(
            "runs",
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + (inject ? "-inject" : string.Empty));

        Directory.CreateDirectory(directory);

        byte[] rom;
        string digestOfImage;
        string symPath;
        Dictionary<string, uint> symbols;
        TosImage? tos = null;

        if (tosPath is not null)
        {
            // ---- a user-supplied TOS 1.62 (ADR 0010 §4) ------------------------------------------------
            // Same instrument, a different identity: the accept-list replaces the manifest, and the
            // image's own linker map replaces a `.sym` (TOS ships none and none is vendored). Every
            // reading below — the desktop's frame, the VBL counters, the IKBD ring — is then the one
            // the EmuTOS rows take, so the two operating systems are graded by one set of rules.
            if (!TosImage.TryLoad(tosPath, tosPolicy, out tos, out string refusal) || tos is null)
            {
                Console.Error.WriteLine($"boot FAILED — {refusal}");
                return 1;
            }

            rom = tos.Bytes;
            digestOfImage = tos.Sha256;
            symPath = $"{tosAnchors} (anchors for {tos.Id})";
            if (!TosImage.TryReadAnchors(tos, tosAnchors, out symbols, out string anchorRefusal))
            {
                Console.Error.WriteLine($"boot FAILED — {anchorRefusal}");
                return 1;
            }

            Console.WriteLine(
                $"image     {Path.GetFileName(tosPath)}: TOS 1.62 {tos.Language} ({tos.Id}, {tos.Provenance}), "
                + $"sha256 {tos.Sha256[..16]}…"
                + (tos.TrimNote is null ? string.Empty : $" — {tos.TrimNote}"));
            if (tos.Warn is not null)
            {
                Console.WriteLine($"warning   {tos.Warn}");
            }
        }
        else
        {
            rom = File.ReadAllBytes(image);
            digestOfImage = Convert.ToHexString(SHA256.HashData(rom)).ToLowerInvariant();
            if (!ManifestAccepts(DefaultManifest, Path.GetFileName(image), digestOfImage))
            {
                Console.Error.WriteLine($"boot FAILED — {image} is not the image the manifest names (sha256 {digestOfImage})");
                return 1;
            }

            symPath = Path.ChangeExtension(image, ".sym");
            symbols = ReadSymbols(symPath);
        }

        if (!symbols.TryGetValue("_deskstart", out uint desktopStart))
        {
            Console.Error.WriteLine($"boot FAILED — {symPath} carries no _deskstart");
            return 1;
        }

        // ---- G9: the host's characters, resolved through the image's own tables ------------------
        // The resolver is #148's (`TheST.Emulator/Input`), and the image names the layout: nothing
        // here reads the host's keyboard, and the expected character is the image's own code, so the
        // row measures the join end to end rather than a table agreeing with itself (ADR 0017 §3.1).
        KeyResolver? typing = null;
        TypedKey[] typed = [];
        uint ringAddress = 0;
        if (typeText is not null)
        {
            if (tos is not null)
            {
                // G9 reads the image's *own* tables (ADR 0017 §3.1), and `research/keyboard-layouts.json`
                // holds EmuTOS's: the same host character can land on a different make code in TOS 1.62,
                // and a row that borrowed EmuTOS's table would measure the table it borrowed. Refused by
                // name rather than graded loosely; the TOS table is its own ticket.
                Console.Error.WriteLine(
                    "boot FAILED — --type with --tos needs TOS 1.62's own character→position table, which "
                    + "research/keyboard-layouts.json does not carry yet (its entries are EmuTOS's images)");
                return 1;
            }

            if (!symbols.TryGetValue("_ikbdiorec", out ringAddress))
            {
                Console.Error.WriteLine($"boot FAILED — {symPath} carries no _ikbdiorec (the read-back's address)");
                return 1;
            }

            KeyboardLayouts tables;
            try
            {
                tables = KeyboardLayouts.Load(layoutsPath);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or KeyNotFoundException)
            {
                Console.Error.WriteLine($"boot FAILED — the layouts do not load from {layoutsPath}: {error.Message}");
                return 1;
            }

            KeyboardLayout layout = tables.LayoutOf(Path.GetFileName(image));
            typing = new KeyResolver(tables, layout.Id);
            typed = ResolveTyped(typing, layout, typeText, out string? refusal);
            if (refusal is not null)
            {
                Console.Error.WriteLine($"boot FAILED — {refusal}");
                return 1;
            }
        }

        var machine = new MachineModel(monitor);
        machine.LoadRom(rom);

        LoadedImage? mounted = null;
        if (floppy is not null)
        {
            mounted = DiskImageLoader.Open(floppy);
            machine.Disk.Drive(0).Insert(mounted.Media, 0);
        }

        // #290: `--insert-at` with no path mounts `--floppy`'s own media late — the "same disk, put in
        // after the desktop" case — so the two switches have to agree before the first frame runs.
        LoadedImage? late = null;
        if (insertAtFrame > 0 && insertPath is null && mounted is null)
        {
            Console.Error.WriteLine("boot FAILED — --insert-at without a path has no media to mount (give one, or --floppy)");
            return 1;
        }

        if (pexecText is not null)
        {
            int colon = pexecText.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || colon == pexecText.Length - 1
                || !int.TryParse(pexecText[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out pexecFrame)
                || pexecFrame <= 0)
            {
                Console.Error.WriteLine($"boot FAILED — --pexec takes 'FRAME:PROGRAM', not '{pexecText}'");
                return 1;
            }

            pexecProgram = pexecText[(colon + 1)..];
        }

        var ring = new Queue<string>();
        string? tracePath = trace ? Path.Combine(directory, "cpu.trace") : null;
        using var traceWriter = tracePath is null ? null : new StreamWriter(tracePath);

        // #182's instrument: the guest's own parameter block, read at the VDI's doors. `_local_pb`
        // holds the caller's five array pointers ($20CA: CONTRL, INTIN, PTSIN, INTOUT, PTSOUT), and
        // `_GSX_ENTRY` has copied them there before `_screen` dispatches — so a dump taken *inside*
        // the routine is the caller's block, not a reconstruction. Watch the entries the `.sym`
        // names, one line each, and read the words they point at: a `count` of zero, an inverted
        // clip and a font of null are three different lines here and one identical screen.
        using var vdiWriter = vdiLog is null ? null : new StreamWriter(vdiLog);
        var vdiWatch = new List<(string Name, uint Address)>();
        if (vdiWriter is not null)
        {
            foreach (string name in watchedNames.Concat(new[] { "_screen", "_vdi_v_gtext", "_vdi_v_string", "_vdi_vro_cpyfm", "_vdi_vsf_interior", "_normal_blit", "_vdi_vst_height", "_vdi_vq_extnd", "_vdi_v_opnvwk", "_vdi_vqt_extent",
                    "_mn_bar", "_objc_draw", "_ob_draw", "_ob_find", "_ob_add", "_gr_gtext", "_gr_just", "_gsx_tblt", "_gsx_blt", "_bb_fill", "_gsx_attr", "_gsx_sclip", "_gsx_chkclip", "_expand_string" }).Distinct())
            {
                if (symbols.TryGetValue(name, out uint watched))
                {
                    vdiWatch.Add((name, watched));
                }
            }
        }

        // The five array pointers `_GSX_ENTRY` copies into `_local_pb` (`vdi/vdi_asm.S`), and the
        // AES's workstation handle beside them (`_gl_handle`, one word).
        uint contrlField = Symbol(symbols, "_CONTRL", 0x20CA);
        uint intinField = Symbol(symbols, "_INTIN", 0x20CE);
        uint ptsinField = Symbol(symbols, "_PTSIN", 0x20D2);
        uint handleField = Symbol(symbols, "_gl_handle", 0x926E);
        uint glWsField = Symbol(symbols, "_gl_ws", 0x91D4);
        uint glBoxField = Symbol(symbols, "_gl_hbox", 0x927A);
        uint glHcharField = Symbol(symbols, "_gl_hchar", 0x9282);
        uint glWcharField = Symbol(symbols, "_gl_wchar", 0x9284);
        uint glWidthField = Symbol(symbols, "_gl_width", 0x9288);
        uint ptsOutField = Symbol(symbols, "_ptsout", 0x92A2);
        uint intOutField = Symbol(symbols, "_intout", 0x92BA);

        string VdiLine(int frame, long instant, uint pc, string name)
        {
            uint GlWs = glWsField, GlBox = glBoxField, GlHchar = glHcharField, GlWchar = glWcharField, GlWidth = glWidthField, PtsOut = ptsOutField, IntOut = intOutField;
            uint contrl = machine.PeekLong(contrlField);
            uint intin = machine.PeekLong(intinField);
            uint ptsin = machine.PeekLong(ptsinField);
            string Words(uint address, int count) =>
                string.Join(" ", Enumerable.Range(0, count).Select(k => machine.PeekWord(address + (uint)(k * 2)).ToString("x4")));
            string Chars(uint address, int count) =>
                new string(Enumerable.Range(0, count).Select(k => Char(machine.PeekWord(address + (uint)(k * 2)))).ToArray());
            return $"f{frame,5} t{instant,12} {name,-20} pc {pc:x6} caller {machine.PeekLong(machine.Cpu.A7):x6} " +
                   $"d0 {machine.Cpu.D0:x8} d1 {machine.Cpu.D1:x8} a0 {machine.Cpu.A0:x8} a1 {machine.Cpu.A1:x8} " +
                   $"handle {machine.PeekWord(handleField):x4} ws[{Words(GlWs, 10)}] box {machine.PeekWord(GlBox):x4} " +
                   $"hc {machine.PeekWord(GlHchar):x4} wc {machine.PeekWord(GlWchar):x4} w {machine.PeekWord(GlWidth):x4} " +
                   $"ptsout[{Words(PtsOut, 6)}] intout[{Words(IntOut, 6)}] " +
                   $"contrl {contrl:x6} intin {intin:x6} ptsin {ptsin:x6} " +
                   $"C[{Words(contrl, 8)}] I[{Words(intin, 24)}] '{Chars(intin, 24)}' P[{Words(ptsin, 4)}] " +
                   $"W[{Words(machine.Cpu.A7, 16)}]";
        }

        // The bar's desktop figure is **the frame the guest first executes the desktop's own text**, read
        // from the instruction observer rather than from a once-a-frame sample of the program counter
        // (#141): the sampled figure moved 37 frames on a port that only changed where inside an
        // instruction its accesses sit, because the sample grid catches a bursty PC whenever it happens
        // to. The sampled rule stays below — it still sets the run's 150-frame window, so the length of a
        // run, and therefore every stored digest, is unchanged.
        int currentFrame = 0;
        int desktopExecutedFrames = -1;

        // #182: the desktop's *paint* is a second milestone, and the one the screen's dump needs.
        // `_deskstart` says the AES has handed the screen to the desktop app; the app then spends
        // 241 frames of its start-up in TOS's own floppy timeouts (three probes of `A:` for
        // `EMUDESK.INF`, 1.2–1.5 s each on an empty drive — `design/disk-path.md` §5) before it
        // draws the bar's titles and the drive icons. The desktop's first call to its own
        // `evnt_multi` is the frame the paint is finished and the app is waiting on the keyboard:
        // measured 1027 against `_deskstart`'s 786 on `3915cad`, and the settle window counts from
        // it, so a 1 400-frame boot's screen holds the desktop's face.
        int desktopPaintedFrames = -1;
        uint? paintSymbol = symbols.TryGetValue("_evnt_multi", out uint evntMultiAt) ? evntMultiAt : null;

        machine.Cpu.Emulator.Observer = (instant, opcode, pc) =>
        {
            if (desktopExecutedFrames < 0 && pc >= desktopStart && pc < desktopStart + 0x20000)
            {
                desktopExecutedFrames = currentFrame;
            }

            if (desktopPaintedFrames < 0 && paintSymbol is uint painted && pc == painted)
            {
                desktopPaintedFrames = currentFrame;
            }

            if (traceWriter is not null)
            {
                traceWriter.WriteLine($"{instant} {pc:x6} {opcode:x4} sr={machine.Cpu.SR:x4} d0={machine.Cpu.D0:x8} d1={machine.Cpu.D1:x8} a0={machine.Cpu.A0:x8} a1={machine.Cpu.A1:x8} a6={machine.Cpu.A6:x8} a7={machine.Cpu.A7:x8}");
            }

            if (vdiWriter is not null)
            {
                foreach ((string name, uint watched) in vdiWatch)
                {
                    if (pc == watched)
                    {
                        vdiWriter.WriteLine(VdiLine(currentFrame, instant, pc, name));
                        break;
                    }
                }
            }

            // --ring keeps the last 40 instructions for probes.log; without it the queue is never read
            // (#166). Formatting and enqueueing on every instruction is ~1.65 ms a frame of harness rent
            // on a 1400-frame boot, so the whole block is behind the flag rather than paying it always.
            if (ringAtEnd)
            {
                ring.Enqueue($"{instant} {pc:x6} {opcode:x4}");
                while (ring.Count > 40)
                {
                    ring.Dequeue();
                }
            }
        };

        machine.Start();

        // #65: a schedule's frame-0 events are posted before the first boundary, as the `keys` loop does.
        int schedulePosts = 0;
        foreach (RawInjection injection in raw)
        {
            if (injection.DownFrame == 0)
            {
                injection.Post(machine.Controllers, 0, down: true);
                schedulePosts++;
            }

            if (injection.UpFrame == 0)
            {
                injection.Post(machine.Controllers, 0, down: false);
                schedulePosts++;
            }
        }

        long frameTicks = TheST.Machine.Ticks.Frame;
        int desktopFrames = -1;
        int desktopSampledFrames = -1;   // diagnostic only (#141): the old once-a-frame PC sample
        long firstNvbls = -1;
        long lastNvbls = -1;
        var probes = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var random = new Random(20261111);

        // ---- G8's measurement, and the per-frame figures of §4 ------------------------------------
        // Wall time is read around the engine's own drain and nowhere else: the harness's own frame
        // bookkeeping (the probes, the .sym reads) is not the machine's cost, and a budget measured
        // with it in would be a measurement of the harness.
        double frameMsTotal = 0;
        double frameMsMax = 0;
        double frameMsOnDesktop = 0;
        int framesTimed = 0;
        int framesTimedOnDesktop = 0;
        long allocatedAtStart = GC.GetTotalAllocatedBytes(false);

        // The boot's emulated waits (walking-skeleton.md §1's facts). A run of frames where the
        // program counter stays inside one small ROM loop is the ROM waiting on a timeout rather
        // than working; the FDC's own register traffic inside the run says which wait it was.
        const int WaitFrames = 10;

        // The frame the mean skips: the owner's ruling of 2026-11-15 (FINDINGS §23) — frame 1 is the JIT
        // and first touch, not the machine's steady-state frame.
        const int WarmupFrames = 1;
        const int WaitBox = 16;
        var waits = new List<WaitWindow>();
        int waitFrom = 1;
        uint waitPc = machine.Cpu.PC;
        long waitHz = machine.PeekLong(HZ200);
        long waitDiskWrites = machine.Disk.Writes;
        long waitDiskReads = machine.Disk.Reads;

        // G5 measures rates over whole frames, and never over the desktop's own settling. The window is
        // the four frames after the first frame on the desktop: enough that a wrong rate cannot land on
        // the right number by accident, short enough to stay inside the boot's cost.
        // 40 frames, not 4, and the rates are divided by the *machine's* frames (§G5 below): the model's
        // frame is 313 lines of 2 048 ticks = 641 024 ticks = 20.032 ms while the harness samples at
        // `Ticks.Frame` = 640 000 = 20.000 ms, so every slice boundary cuts a display window in half on
        // alternate frames and a four-frame rate reads 1 in 400 low (399) for long stretches — the same
        // reading on the blessed tree as on this one, so never the machine (2026-12-01, #140). Over forty
        // frames the cut is a quarter of a record a frame and the round rate is exact.
        const int RateWindow = 40;
        RateSample? rateFrom = null;
        RateSample? rateTo = null;
        int lastFrame = 0;
        long frclockAtDesktop = 0;
        int desktopPcFrames = 0;

        // ---- L1: the guest is alive at the end of the run (#278) ------------------------------------
        // The row this ticket leaves behind. The blessed mono fold is read at 1 400 frames and this machine
        // died at ~1 445, so a digest could not have caught it; what catches it is asking the part, once a
        // frame, what it is doing (CpuActivityRule). `stuck` is the state the halt was — no STOP latch, no
        // HALT pin, and not one retired instruction over a whole frame — and an idle guest is never in it,
        // because an idle guest is in STOP, which answers `stopped`.
        int stuckFrames = 0;
        TheST.Machine.CpuActivity cpuAtEnd = TheST.Machine.CpuActivity.Running;

        // ---- #742: the --pexec child stuck inside a GEMDOS trap ------------------------------------
        // Counted per frame: Pexec(0) outstanding (the stub's return flag is still 0), supervisor code
        // in TOS's ROM, and the part retiring instructions (`running`, not parked in STOP).
        const int PexecStuckFrames = 400;
        int pexecStuck = 0;
        uint pexecStuckPc = 0;
        bool pexecAlert = false;

        // ---- G9's state: when the host posts, and what the machine's own ring received ----------
        // `typeFrame` is derived the moment the desktop is up (a fixed boundary, `desktop + 20`), and
        // the breaks go at the boundary after it, so the matrix's own scan sees a press and a release
        // as two states. The read-back walks `_ikbdiorec`'s records as the ring pushes them — never a
        // symbol reconstructed from memory: the structure is `bios/iorec.h`'s (buf, size, head, tail).
        int typeFrame = -1;
        int typeReleaseFrame = -1;
        int ringSize = -1;
        int ringTail = -1;
        long typePostedAt = 0;
        int typeBytesPosted = 0;
        var received = new List<RingRecord>();
        var posted = new List<string>();

        try
        {
            for (int frame = 1; frame <= frames; frame++)
            {
                long frameStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                currentFrame = frame;
                // #290: the mount lands on the frame boundary, before the frame runs — the instant the
                // guest will sample from is the one after it, which is what `flopvbl` sees.
                if (insertAtFrame == frame)
                {
                    LoadedImage media = insertPath is null ? mounted! : late ??= DiskImageLoader.Open(insertPath);
                    machine.Disk.Drive(0).Insert(media.Media, machine.Engine.MachineTime);
                    insertedAt = machine.Engine.MachineTime;
                    Console.WriteLine($"  insert-at: drive A mounted {(insertPath ?? floppy)} at frame {frame}, machine time {machine.Engine.MachineTime}");
                }
                if (pexecFrame == frame && pexecProgram is not null)
                {
                    // #719: the stub into a free _vblqueue slot — the host write lands at the frame
                    // boundary, before the frame runs, and the guest calls it on the next VBL.
                    pexecInstalled = PexecGuest.Install(machine, pexecProgram, string.Empty, out pexecRefusal);
                    Console.WriteLine(pexecInstalled is { } pexec
                        ? $"  pexec: '{pexecProgram}' through vblqueue slot {pexec.Slot} (stub ${pexec.StubAddress:x6}, {pexec.Bytes} bytes) at frame {frame}"
                        : $"  pexec: refused — {pexecRefusal}");
                }
                long instructionsBefore = machine.Cpu.Emulator.Instructions;
                machine.Engine.Run(frame * frameTicks);
                double frameMs = (System.Diagnostics.Stopwatch.GetTimestamp() - frameStarted)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

                // L1 (#278): what the part did over this frame's window — the latch first, then the counter.
                // Read before anything else touches the machine, so the window is exactly `Run`'s.
                TheST.Machine.CpuActivity activity = machine.Cpu.Emulator.ActivitySince(instructionsBefore);
                if (desktopFrames >= 0 && frame > desktopFrames)
                {
                    cpuAtEnd = activity;
                    if (activity == TheST.Machine.CpuActivity.Stuck)
                    {
                        stuckFrames++;
                    }
                }

                // G8's mean excludes the warm-up frame (the owner's ruling of 2026-11-15, FINDINGS §23):
                // frame 1 carries the JIT of every chip and the engine plus first touch of the log rings,
                // ~110 ms here, i.e. 0.15 ms of a 724-frame mean — a third of the row's own headroom. The
                // row is a steady-state budget; the warm-up is the harness's startup, not the machine's
                // frame cost. `frame_n` reports the frames the mean actually used, so nothing hides.
                if (frame > WarmupFrames)
                {
                    frameMsTotal += frameMs;
                    framesTimed++;
                    if (frameMs > frameMsMax)
                    {
                        frameMsMax = frameMs;
                    }
                }

                if (desktopFrames > 0)
                {
                    frameMsOnDesktop += frameMs;
                    framesTimedOnDesktop++;
                }

                lastFrame = frame;

                // #65: the frame-price windows — the harness's own timing loop, one mean per window, the
                // warm-up frame excluded exactly as frame_mean_ms excludes it (FINDINGS §23).
                if (frame > WarmupFrames)
                {
                    foreach (WindowTotal window in windows)
                    {
                        if (frame >= window.From && frame <= window.To)
                        {
                            window.Sum += frameMs;
                            window.Count++;
                        }
                    }
                }

                // #65: the raw schedule, posted at this frame boundary after the frame has run — the
                // `keys` verb's own boundary order (run to f × Ticks.Frame, post the events due there,
                // then read). A `--peek-at` row reads at the same boundary, after the posts.
                foreach (RawInjection injection in raw)
                {
                    if (injection.DownFrame == frame)
                    {
                        injection.Post(machine.Controllers, frame * frameTicks, down: true);
                        schedulePosts++;
                    }

                    if (injection.UpFrame == frame)
                    {
                        injection.Post(machine.Controllers, frame * frameTicks, down: false);
                        schedulePosts++;
                    }
                }

                foreach ((int peekFrame, uint peekAddress, int peekLength) in timedPeeks)
                {
                    if (peekFrame == frame)
                    {
                        probes.Add(TimedPeekLine(frame, machine, peekAddress, peekLength));
                    }
                }

                if (inject)
                {
                    Thread.Yield();
                    if (random.Next(0, 4) == 0)
                    {
                        byte[] noise = new byte[random.Next(64, 4096)];
                        GC.KeepAlive(noise);
                    }

                    if (frame % 10 == 0)
                    {
                        GC.Collect(0);
                    }
                }

                // _nvbls is a WORD (include/tosvars.h: the number of slots in the vbl queue, ARRAY_SIZE
                // = 8), not a long — reading four bytes there shows the next sysvar's high half too.
                long nvbls = machine.PeekWord(symbols["_nvbls"]);
                if (firstNvbls < 0)
                {
                    firstNvbls = nvbls;
                }

                lastNvbls = nvbls;
                uint pc = machine.Cpu.PC;

                // one wait window: a run of frames whose program counter stays inside one 16-byte box
                long hz = machine.PeekLong(HZ200);
                if (Math.Abs((long)pc - (long)waitPc) > WaitBox)
                {
                    if (frame - waitFrom >= WaitFrames)
                    {
                        waits.Add(new WaitWindow(
                            waitFrom, frame - 1, waitPc,
                            hz - waitHz,
                            machine.Disk.Writes - waitDiskWrites,
                            machine.Disk.Reads - waitDiskReads));
                    }

                    waitFrom = frame;
                    waitPc = pc;
                    waitHz = hz;
                    waitDiskWrites = machine.Disk.Writes;
                    waitDiskReads = machine.Disk.Reads;
                }

                // ---- #742: a --pexec child stuck inside a GEMDOS trap ---------------------------------
                // The stub's own return flag says whether Pexec(0) has come back (the child exited).
                // While it is outstanding and the part is executing supervisor code inside TOS's ROM
                // for a long run of frames, the child's GEMDOS call never returned: the measured
                // critical-error alert (form_alert, "Drive A: is not responding") and, under the
                // VBL-queue --pexec door, EmuTOS's AES queue flush fq() spinning on a null rlr
                // (design/disk-path.md §5.3, #742). 400 frames = 8 s of emulated time, well past any
                // normal load or floppy timeout; an idle child in STOP is not `running`, so a
                // console wait never counts.
                if (pexecInstalled is { } pexecLive && !PexecGuest.Returned(machine, pexecLive)
                    && (machine.Cpu.SR & 0x2000) != 0 && pc >= 0xE00000 && pc < 0xE40000
                    && activity == TheST.Machine.CpuActivity.Running)
                {
                    pexecStuck++;
                    pexecStuckPc = pc;
                }
                else if (pexecInstalled is not null)
                {
                    pexecStuck = 0;
                }

                if (pexecStuck >= PexecStuckFrames)
                {
                    pexecAlert = true;
                    probes.Add($"frame {frame,5}  PEXEC STUCK: Pexec(0) outstanding, TOS supervisor code at ${pc:x6} for {pexecStuck} frames — critical-error alert pending (form_alert)");
                    break;
                }

                if (frame % probeEvery == 0 || frame <= 5)
                {
                    // The boot's progress is read from EmuTOS's own variables, not from a guess: _frclock
                    // and _vbclock are the VBL counters, _hz_200 the 200 Hz tick that every BIOS wait
                    // loop spins on, and the MFP's TCDCR/TCDR + IERA/IMRA say whether the tick was ever
                    // programmed and enabled.
                    probes.Add(
                        $"t {clock.Elapsed.TotalSeconds,7:F1}s  frame {frame,5}  pc {pc:x6}  nvbls {nvbls,5}  " +
                        $"queue {machine.Engine.QueueCount,6}  retained {machine.Engine.RetainedRecords,9}  " +
                        $"frclock {machine.PeekLong(Frclock),6}  hz200 {machine.PeekLong(HZ200),6}  " +
                        $"tcdcr {machine.Timers.Register(0x1D, 0, false, machine.Engine.MachineTime):x2}  tcdr {machine.Timers.Register(0x23, 0, false, machine.Engine.MachineTime):x2}  " +
                        $"iera {machine.Timers.Register(0x07, 0, false, machine.Engine.MachineTime):x2}  imra {machine.Timers.Register(0x13, 0, false, machine.Engine.MachineTime):x2}  " +
                        $"ierb {machine.Timers.Register(0x09, 0, false, machine.Engine.MachineTime):x2}  imrb {machine.Timers.Register(0x15, 0, false, machine.Engine.MachineTime):x2}  " +
                        $"isrb {machine.Timers.Register(0x11, 0, false, machine.Engine.MachineTime):x2}  iprb {machine.Timers.Register(0x0D, 0, false, machine.Engine.MachineTime):x2}  " +
                        $"mfpw {machine.Timers.RegisterWrites,5}  tc {machine.Timers.TimerCExpiries,5}  irq {machine.Timers.IrqAssertions,4}  " +
                        $"sr {machine.Cpu.SR:x4}  ipl {machine.SystemControlUnit.ResolvedLevelAt(machine.Engine.MachineTime)}  " +
                        $"inkernel={machine.Cpu.Emulator.Instructions,10}  " +
                        $"stack={string.Join(",", Enumerable.Range(0, 6).Select(k => machine.PeekLong(machine.Cpu.A7 + (uint)(k * 4)).ToString("x6")))}");
                }

                if (machine.Cpu.Emulator.Halted)
                {
                    probes.Add($"frame {frame,5}  HALTED  {machine.Cpu.Emulator.HaltReason}");
                    break;
                }

                // #141: the desktop is *the frame the guest first executes its text*, set from the
                // observer above. The once-a-frame sample is kept as a diagnostic and nothing else — it
                // read 603 against 640 across two trees that both execute the text first at frame 602.
                if (desktopSampledFrames < 0 && pc >= desktopStart && pc < desktopStart + 0x20000)
                {
                    desktopSampledFrames = frame;
                }

                if (desktopFrames < 0 && desktopExecutedFrames >= 0)
                {
                    desktopFrames = desktopExecutedFrames;
                    frclockAtDesktop = machine.PeekLong(Frclock);
                }

                // ---- G9: the host types at a fixed boundary; the machine's own ring is read back ----
                if (typing is not null && typeFrame < 0 && desktopFrames > 0)
                {
                    typeFrame = typeFrameAsked > 0 ? typeFrameAsked : desktopFrames + TypeAfterDesktop;
                    typeReleaseFrame = typeFrame + 1;
                }

                // One character a frame boundary, each held for one frame: the scan is continuous and
                // seventeen columns will report a burst pressed at one instant in *its own* phase order,
                // not in typing order (measured: `abc` typed at one instant came back `c b a`, which is
                // the walk reaching columns 4, 5, then 2). A frame apart is deterministic and is what a
                // typist does.
                if (typing is not null && typed.Length > 0 && typeFrame > 0 && frame >= typeFrame && frame < typeFrame + typed.Length)
                {
                    // The instant is the machine's drained one: the chip stamps each event with
                    // `Math.Max(at, MachineTime)` and the harness never names an instant of its own
                    // between runs (design/input-path.md §7).
                    if (frame == typeFrame)
                    {
                        typePostedAt = machine.Engine.MachineTime;
                    }

                    typeBytesPosted += PostKeys(typing, machine, typed.AsSpan(frame - typeFrame, 1), down: true, machine.Engine.MachineTime, posted, frame);
                }

                if (typing is not null && typed.Length > 0 && typeReleaseFrame > 0 && frame >= typeReleaseFrame && frame < typeReleaseFrame + typed.Length)
                {
                    typeBytesPosted += PostKeys(typing, machine, typed.AsSpan(frame - typeReleaseFrame, 1), down: false, machine.Engine.MachineTime, posted, frame);
                }

                if (typing is not null && typeFrame > 0 && frame >= typeFrame)
                {
                    ReadRing(machine, ringAddress, received, ref ringSize, ref ringTail, frame);
                }

                // ---- #178 phase 4, #698: the scripted pointer, and what the guest draws ------------
                // The pointer is the machine's only way in: an absolute position is not a coordinate
                // the machine has, so each click pins it at the origin first (a -500 move is clamped
                // there by the guest's own cursor logic) and then walks the counts it needs.
                foreach (Click click in clicks)
                {
                    int anchor = click.Frame > 0 ? click.Frame
                        : desktopPaintedFrames > 0 ? desktopPaintedFrames + TypeAfterDesktop
                        : -1;
                    if (anchor <= 0)
                    {
                        continue;       // a scripted click before the desktop's paint waits for nothing
                    }

                    long now = machine.Engine.MachineTime;

                    if (frame == anchor)
                    {
                        machine.Controllers.Move(-500, -500, false, false, now);
                    }
                    else if (frame == anchor + 2)
                    {
                        machine.Controllers.Move(click.X, click.Y, false, false, now);
                    }
                    else if (frame == anchor + 6)
                    {
                        machine.Controllers.Move(0, 0, true, false, now);
                    }
                    else if (frame == anchor + 10)
                    {
                        machine.Controllers.Move(0, 0, false, false, now);
                    }

                    // #262: the second press. A single press selects the icon (the AES redraws it in
                    // the selected state); the drive is *opened* by a double click. #698 measured the
                    // window: the AES's `gl_dclick` is 450 ms over the VDI's tick (aes/gemevlib.c:305)
                    // = ~22 frames, counted from the *press*, and the b_click counter (aes/geminput.c)
                    // only sees a press that arrives while the window is open. The first pair here
                    // (press +6, release +40) was 34 frames long and its second press came at +46 —
                    // 40 frames after the first, past the window: a legacy `--click` selected the disk
                    // icon and never opened it. The presses are now +6 and +16 (10 frames = 200 ms),
                    // the releases +10 and +20.
                    else if (click.Double && frame == anchor + 16)
                    {
                        machine.Controllers.Move(0, 0, true, false, now);
                    }
                    else if (click.Double && frame == anchor + 20)
                    {
                        machine.Controllers.Move(0, 0, false, false, now);
                    }
                }

                if (desktopFrames > 0)
                {
                    if (pc >= desktopStart && pc < desktopStart + 0x20000)
                    {
                        desktopPcFrames++;
                    }

                    // The rate window is whole frames once the desktop is up — the PC wanders through the
                    // AES event loop and in and out of the desktop's text, so the window is a frame count,
                    // not a condition on the program counter.
                    if (frame == desktopFrames + 1)
                    {
                        rateFrom = RateSample.Of(machine);
                    }
                    else if (frame == desktopFrames + 1 + RateWindow)
                    {
                        rateTo = RateSample.Of(machine);
                    }

                    // #182: the settle counts from the desktop's *paint*, not from `_deskstart` —
                    // the app draws 241 frames after the AES starts it, so a window anchored on the
                    // hand-over ended 87 frames before the first glyph existed (frame 936 against
                    // the titles' 1 023) and a screen dump taken there was the AES's shell tree and
                    // its pattern, never the desktop's face. The anchor falls back to the hand-over
                    // when the image carries no `_evnt_multi` or the event loop never starts.
                    // When the image carries `_evnt_multi`, the window **waits** for the paint: the
                    // app is still start-up until then, and its three floppy probes are 4 s of
                    // emulated time — a cut on the hand-over would be a screen taken mid-start-up.
                    // No paint by `--frames` means the run simply ends there, and `run.state` says so.
                    int settleFrom = desktopPaintedFrames > 0 ? desktopPaintedFrames
                        : paintSymbol is null ? desktopFrames
                        : -1;

                    // #698: a script (or a late `--type-frame`) keeps the window open until its own
                    // last action has settled: the 150 frames count from the last click's release or
                    // the last key's release, whichever is later — not from the desktop's paint,
                    // which a launch script is still long past.
                    int settleTo = settleFrom;
                    foreach (Click click in clicks)
                    {
                        int anchor = click.Frame > 0 ? click.Frame
                            : desktopPaintedFrames > 0 ? desktopPaintedFrames + TypeAfterDesktop
                            : -1;
                        if (anchor > 0)
                        {
                            settleTo = Math.Max(settleTo, anchor + (click.Double ? 20 : 10));
                        }
                    }

                    if (typing is not null && typeFrame > 0 && typed.Length > 0)
                    {
                        settleTo = Math.Max(settleTo, typeFrame + typed.Length + 1);
                    }

                    foreach (RawInjection injection in raw)
                    {
                        settleTo = Math.Max(settleTo, Math.Max(injection.DownFrame, injection.UpFrame));
                    }

                    if (!keepFrames && settleFrom > 0 && frame - settleTo >= 150)
                    {
                        break;   // 150 frames of the desktop's own event loop: its settle time
                    }
                }
            }
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine($"boot FAILED — {failure}");   // the stack, not just the message: an index in an emulator is a bug report
            File.WriteAllLines(Path.Combine(directory, "failure.log"), ring);
            foreach (string line in ring)
            {
                Console.Error.WriteLine(line);
            }

            return 1;
        }

        if (lastFrame - waitFrom + 1 >= WaitFrames)
        {
            waits.Add(new WaitWindow(
                waitFrom, lastFrame, waitPc,
                machine.PeekLong(HZ200) - waitHz,
                machine.Disk.Writes - waitDiskWrites,
                machine.Disk.Reads - waitDiskReads));
        }

        // ---- #165: the desktop as an image, byte for byte --------------------------------------------
        // `Video.Frame` is the last completed picture of the raster the Shifter is driving — 840 × 284
        // colour words, or the SM124's 640 × 400 (#180) — the gate's image. Written as a P6 PPM so a
        // difference is a `cmp` and, when there is one, something the owner can look at instead of a hash.
        string frameSha = "(none)";
        long frameTick = -1;
        int frameColumns = 0;
        int frameRows = 0;
        if (frameOut is not null)
        {
            ReadOnlySpan<ushort> picture = machine.Video.Frame;
            bool mono = machine.Video.Raster == TheST.Machine.Chips.VideoRaster.Mono;
            frameColumns = mono ? TheST.Machine.Chips.Video.MonoColumns : TheST.Machine.Chips.Video.ColourColumns;
            frameRows = mono ? TheST.Machine.Chips.Video.MonoRows : TheST.Machine.Chips.Video.ColourRows;

            using (var file = File.Create(frameOut))
            {
                file.Write(System.Text.Encoding.ASCII.GetBytes($"P6\n{frameColumns} {frameRows}\n255\n"));
                // the picture is 0RGB with one nibble a channel (`Video.Rotate`'s word): 0–15 a channel
                var rgb = new byte[picture.Length * 3];
                for (int index = 0; index < picture.Length; index++)
                {
                    ushort word = picture[index];
                    rgb[(index * 3) + 0] = (byte)(((word >> 8) & 0x0F) * 17);
                    rgb[(index * 3) + 1] = (byte)(((word >> 4) & 0x0F) * 17);
                    rgb[(index * 3) + 2] = (byte)((word & 0x0F) * 17);
                }

                file.Write(rgb);
            }

            // the hash of the file just written — spelled here, not through `DigestArtifacts`, because
            // that type is Debug-only and a Release build must still hand out a picture (#177).
            frameSha = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(frameOut))).ToLowerInvariant();
            frameTick = machine.Video.FrameFirstTick;
            Console.WriteLine($"frame={frameColumns * frameRows} words  stamp={frameTick}  sha256={frameSha}");
        }

        // ---- #178 phase 2: the screen RAM at the guest's own base --------------------------------
        // `Video.Frame` says what the Shifter painted; this says what the AES wrote. Two different
        // instruments, and a missing glyph or icon is only attributable when both are in hand: the
        // guest that never drew it and the paint that dropped it look the same in the picture alone.
        // The layout is the ST's low-res one — a 16-pixel group is eight bytes, one word a plane —
        // and the file is the 32 000 bytes at `_v_bas_ad` followed by the sixteen palette words.
        string screenSha = "(none)";
        uint screenBase = 0;
        bool screenBaseAgrees = false;
        if (screenOut is not null)
        {
            if (!symbols.TryGetValue("_v_bas_ad", out uint vBasAd))
            {
                Console.Error.WriteLine($"boot FAILED — {symPath} carries no _v_bas_ad");
                return 1;
            }

            screenBase = machine.PeekLong(vBasAd) & 0xFFFFF;
            screenBaseAgrees = screenBase == machine.SystemControlUnit.VideoBase;

            ReadOnlySpan<byte> ram = machine.Ram.MachineBytes;
            using (var file = File.Create(screenOut))
            {
                file.Write(ram.Slice((int)screenBase, 32_000));

                for (int index = 0; index < 16; index++)
                {
                    ushort word = machine.Video.RegisterPalette(machine.Video.Clock, index, 0, false);
                    file.WriteByte((byte)(word >> 8));
                    file.WriteByte((byte)word);
                }
            }

            screenSha = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(screenOut))).ToLowerInvariant();
            Console.WriteLine($"screen=32000 bytes+16 palette words  base=${screenBase:X6}  "
                              + $"videobase=${machine.SystemControlUnit.VideoBase:X6}  sha256={screenSha}");
        }

        // ---- #182: the desktop's face, read from the screen the AES wrote -------------------------
        // The ticket's symptom was "no glyph and no icon reaches the screen", and the row that would
        // have caught it is a count of pixels that are neither the desktop's pattern (palette 0 and 2
        // in its 1 × 1 checkerboard) nor the bar's own face. Read from the 32 000 bytes at
        // `_v_bas_ad` — the guest's screen, not the paint; `check-picture` is what ties the two.
        // Low-res layout: a 16-pixel group is eight bytes, one word a plane, bit `15 - x % 16`.
        // Colour only: the mono raster is 640 × 400 with another layout and another face.
        int faceBar = -1;
        int faceDesktop = -1;
        if (symbols.TryGetValue("_v_bas_ad", out uint basAddress) && monitor == TheST.Machine.Monitor.Colour)
        {
            ReadOnlySpan<byte> bytes = machine.Ram.MachineBytes;
            int screenAt = (int)(machine.PeekLong(basAddress) & 0xFFFFF);
            faceBar = 0;
            faceDesktop = 0;

            for (int y = 0; y < 200; y++)
            {
                for (int x = 0; x < 320; x++)
                {
                    int at = screenAt + (y * 160) + ((x / 16) * 8);
                    int bit = 15 - (x % 16);
                    int value = 0;

                    for (int plane = 0; plane < 4; plane++)
                    {
                        int word = (bytes[at + (plane * 2)] << 8) | bytes[at + (plane * 2) + 1];
                        if (((word >> bit) & 1) != 0)
                        {
                            value |= 1 << plane;
                        }
                    }

                    if (value == 0 || value == 2)
                    {
                        continue;    // the desktop's own checkerboard
                    }

                    if (y <= 9)
                    {
                        faceBar++;          // the menu bar's ten rows: the titles' glyphs
                    }
                    else if (y >= 11)
                    {
                        faceDesktop++;      // the desktop's own area: the icons and their labels
                    }
                }
            }
        }

        // ---- G8: the frame budget (design/validation.md §3) ---------------------------------------
        // Release only. A Debug frame carries the per-instant digest and the seven assertions, so its
        // wall time is a measurement of the instruments, not of the machine (validation.md §2's table).
        double meanFrameMs = framesTimed == 0 ? 0 : frameMsTotal / framesTimed;
        double meanDesktopMs = framesTimedOnDesktop == 0 ? 0 : frameMsOnDesktop / framesTimedOnDesktop;
        // The budget is a third of the frame — **3 x realtime** — the owner's
        // word of 2026-12-05 ("move the G8 gate to 6.66 ms (3 x realtime)"); the frame was 20.000 ms then
        // (2026-12-04, #167's Decision 4c, "change G8 budget to 6 ms"), taken on the async campaign's
        // level (#168/#169: 5.45 ms a whole run, 5.55 ms on the desktop). That bar sits inside this
        // host's load: the same tree reads 5.58 ms median on a quiet evening and 6.3–7.3 ms with two
        // peer sessions booting it (ten alternating Release pairs, 2026-12-05, parent median 5.64 / this
        // tree 5.58, paired delta median −0.02), so a row red there named the scheduler and not the
        // machine. It leaves ~1 ms over the measured frame and still fails a real regression: 12 ms was
        // the bar of 2026-12-03 (#149: a real input link for the desktop), 11 ms before that (2026-12-01,
        // #140: an honest device answer costs the guest its polling) and 10 ms before that (#38's ruling,
        // 2026-11-14: 50 Hz with 2x headroom, because crossings alone cost 9.4 ms a frame at 107 215.6
        // pops). It stays a steady-state row: on a loaded box byte-identical code still reds it.
        // The frame is the silicon's now (641 024 ticks = 20.032 ms, #173), so the bar is read against it
        // rather than spelled against a second: **7 ms**, the owner's word of 2026-12-10 ("the G8 gate is
        // now 7 ms"), which is 35 % of the VBL frame. It replaces the derived third (6.677 ms) of
        // 2026-12-05's "3 x realtime" rule, and it is the ruling #176's three runs asked for: the row's
        // absolute half is a reading of the host, and a bar 0.02 ms above a host's own median grades the
        // box rather than the machine. The delta against the parent worktree stays the graded part.
        // The owner's word of 2026-12-18, on #408: "increase the G8 budget to 7.5 ms (the cost of the
        // accurate per pixel screen rendering). ok with the new desktop frame, result of improvement
        // work in other parallel sessions." — the beam-raster's tick-accurate tube reads ~7.4 ms
        // median frame on this host (parent 6.5–6.9); 7.5 ms is the bar for that cost.
        // The owner's word of 2026-12-20, on #452: "re-measure G8 on the quiet host, and re-cut the
        // budget according to the measure". The bus-cycle correction makes the guest execute 66 450.5
        // pops a frame against the parent's 38 572.2; on the quiet host in three interleaved Release
        // pairs the child read 10.95 / 10.75 / 10.74 ms whole run (median 10.75; desktop window
        // 10.11 / 9.74 / 9.79) against the parent's 7.23 / 7.05 / 7.09 (desktop window 6.60 / 6.35 /
        // 6.39). 11.00 ms is the bar — 0.25 above the measured median, the shape of #408's ruling.
        // The owner's word of 2026-12-20, on #467: "add +0.5 to the G8 budget" — the 4-clock answer
        // grid moves the guest's work to 68 221.3 pops a frame against the parent's 66 450.5; three
        // interleaved Release pairs read child 11.31 / 11.31 / 11.36 ms whole run (median 11.31) and
        // 9.95 / 10.15 / 10.19 ms on the desktop window against the parent's 10.64 / 9.82 / 9.82.
        // 11.50 ms is the bar; the script's G8_BUDGET and design/validation.md's G8 row say the same.
        const double FrameMs = (double)TheST.Machine.Ticks.Frame / (TheST.Machine.Ticks.Second / 1_000.0);
        const double BudgetMs = 11.5;
#if DEBUG
        const bool budgetMeasured = false;
        const string configuration = "Debug";
#else
        const bool budgetMeasured = true;
        const string configuration = "Release";
#endif
        bool g8Green = budgetMeasured && meanFrameMs <= BudgetMs;

        long allocatedTotal = GC.GetTotalAllocatedBytes(false) - allocatedAtStart;
        TimeSpan gcPaused = GC.GetTotalPauseDuration();

        // the per-frame figures of §4 — every one of them a division of two measured totals
        double popsPerFrame = PerFrame(machine.Engine.Pops, lastFrame);
        double subscriptionsPerFrame = PerFrame(machine.Engine.Subscriptions, lastFrame);
        double suspensionsPerFrame = PerFrame(machine.Engine.ReadSuspensions, lastFrame);
        double stalePerFrame = PerFrame(machine.Engine.StaleWakes, lastFrame);
        double awaitedPerFrame = PerFrame(machine.Engine.AwaitWriteSuspensions, lastFrame);
        double readTotal = machine.Engine.FastPathReads + machine.Engine.ReadSuspensions;
        double fastShare = readTotal == 0 ? 0 : 100.0 * machine.Engine.FastPathReads / readTotal;
        double allocatedPerFrame = framesTimed == 0 ? 0 : allocatedTotal / 1048576.0 / framesTimed;
        double gcMsPerFrame = framesTimed == 0 ? 0 : gcPaused.TotalMilliseconds / framesTimed;
        double popsPerBusCycle = machine.Cpu.Emulator.BusCycles == 0 ? 0 : (double)machine.Engine.Pops / machine.Cpu.Emulator.BusCycles;
        string cpuName = CpuName();

        uint glApid = machine.PeekLong(symbols.TryGetValue("_gl_apid", out uint apid) ? apid : 0xE32A);
        long drvbits = machine.PeekLong(Drvbits) & 0xFF;

        // ---- G5 and G6, the two rows a boot is the only way to prove ---------------------------------
        var gate = new List<string>();
        var g5 = new List<string>();
        var g6 = new List<string>();
        bool g5Green = false;
        bool g6Green = false;

        if (rateFrom is { } from && rateTo is { } to)
        {
            g5Green = true;
            // The denominator is the **machine's own frames** — the VBL records the samples span — not the
            // 20.00 ms slices the harness asks for. The model's frame is 313 lines of 64 µs = 20.032 ms, so
            // a slice cuts a line off every second frame: over four slices the counts read 3 990 groups
            // and 399 DE records on a machine that delivers exactly 4 000 and 400 per *frame*, and the row
            // flipped between the two as the phase drifted (measured 2026-12-01, #140: the same 399.49 a
            // slice on both the blessed tree and this one at 300 frames, so it was never the machine).
            // Dividing by the VBL count makes the row independent of where the slice boundary falls, and
            // it is why the catalogue quotes HBL per two frames: 312.5 lines a frame is the real cadence.
            // The span, measured in the machine's own frames: 313 lines of 2 048 ticks each. The counts
            // are rounded because the span is not an exact multiple of a machine frame.
            double machineFrames = (to.Time - from.Time)
                / (TheST.Machine.Chips.SystemControlUnit.LinesPerFrame * (double)TheST.Machine.Chips.SystemControlUnit.LineTicks);
            g5Green = true;
            foreach ((string name, long measured, long designed) in new[]
            {
                ("video groups", (long)Math.Round((to.Groups - from.Groups) / machineFrames), 4_000),
                ("DE records", (long)Math.Round((to.DeRecords - from.DeRecords) / machineFrames), 400),
                ("video chunks", (long)Math.Round((to.Chunks - from.Chunks) / machineFrames), 4_000),
                ("Timer B counts", (long)Math.Round((to.TimerBCounts - from.TimerBCounts) / machineFrames), 200),
                // 626, not 625: the catalogue's 625 per two frames is the *unrounded* 312.5 lines a frame, and the
                // model carries the rounded 313 (`Ticks.LinesPerFrameRounded`) — the frame is 313 × 2 048 =
                // 641 024 ticks, which is also why the rate is divided by machine frames above.
                ("HBL (per 2 frames)", (long)Math.Round((to.Hbl - from.Hbl) * 2.0 / machineFrames), 626),
                ("VBL", (long)Math.Round((to.Vbl - from.Vbl) / machineFrames), 1),
            })
            {
                // ±0.5 %: the sample sits on the harness's 20.00 ms slices, which cannot be a whole number of
                // the machine's 20.032 ms frames, so a window's 20 groups can be cut at either edge (up to
                // ±20 a frame in a forty-frame window). The machine's own per-frame exactness is proved
                // elsewhere — a census inside the System Control Unit reads 200 windows, 400 DE records and
                // 4 000 groups every frame, 601 frames running (2026-12-01, #140) — and a real loss of 1 %
                // still fails the row.
                long slack = Math.Max(1, designed / 200);
                bool exact = Math.Abs(measured - designed) <= slack;
                g5Green &= exact || name == "VBL";   // VBL's own row is G6's business, never a rate gate
                g5.Add($"  {name,-16} {measured,8} / frame   catalogue {designed,6}   {(exact ? "ok" : "MISMATCH")}");
            }
        }
        else
        {
            g5.Add("  no rate window: the boot never reached the desktop, so no frame was measured");
        }

        long framesOnDesktop = desktopFrames < 0 ? 0 : lastFrame - desktopFrames;
        if (desktopFrames >= 0)
        {
            long frclockAtEnd = machine.PeekLong(Frclock);
            long frclockAdvanced = frclockAtEnd - frclockAtDesktop;
            bool pcSeenOnDesktop = desktopPcFrames > 0;
            bool frclockOk = Math.Abs(frclockAdvanced - framesOnDesktop) <= 1;

            // **The application clause changes owner on TOS, and the change is the systems' own.**
            // EmuTOS's `_gl_apid` is the AES's id for the *client* it started, and its desktop is one:
            // non-zero says the AES handed an application its id. TOS 1.62's desktop is not a client —
            // it is the AES's own application inside the ROM, and `_gl_apid` stays 0 by construction
            // (measured: `_gl_apid 00000000` beside `_thedesk 00012468`, `_gl_newdesk 000182f4` and 46
            // of 141 sampled frames inside the desktop's text). The witness that the AES's desktop is
            // running is then the desktop's own object tree: `_thedesk`, the pointer the desktop builds
            // once it has created its object tree (a NULL there is a desktop that never got that far).
            bool desktopRunning = tos is null
                ? glApid != 0
                : machine.PeekLong(symbols.TryGetValue("_thedesk", out uint thedesk) ? thedesk : 0xA7CC) != 0;

            g6Green = desktopRunning && pcSeenOnDesktop && frclockOk;
            g6.Add($"  _frclock         advanced {frclockAdvanced} over {framesOnDesktop} frames on the desktop {(frclockOk ? "(±1: ok)" : "(MISMATCH)")}");
            g6.Add(tos is null
                ? $"  _gl_apid         {glApid:x8} {(desktopRunning ? "(non-zero: ok)" : "(zero: MISMATCH)")}"
                : $"  _thedesk         {machine.PeekLong(symbols.TryGetValue("_thedesk", out uint tree) ? tree : 0xA7CC):x8} "
                    + $"{(desktopRunning ? "(the desktop's object tree: ok)" : "(NULL: MISMATCH)")} — TOS's desktop is the AES's own, "
                    + $"so its witness is its object tree and not an application id (_gl_apid {glApid:x8})");
            g6.Add($"  pc in desktop text  {desktopPcFrames} of {framesOnDesktop} frames sampled in [{desktopStart:x6}, {desktopStart + 0x20000:x6}) {(pcSeenOnDesktop ? "(ok)" : "(never: MISMATCH)")}");
            g6.Add($"  pc at the end    {machine.Cpu.PC:x6} (the AES event loop waits inside the BIOS's evnt_multi, so this need not be the desktop's own text)");
            g6.Add($"  _nvbls           {lastNvbls} (the vbl queue's slot count, ARRAY_SIZE(vbl_list) = 8 — reported, never a frame counter)");
        }
        else
        {
            g6.Add("  the boot never reached the desktop");
        }

        // ---- G9: typed at the desktop (design/validation.md §3) ---------------------------------
        // The rows, in the ticket's own order: the desktop arrived with characters typed at it; the
        // machine's own ring holds the image's characters at the image's positions; no key was left
        // stuck. The identity of the typed run twice is the gate's G1/G2 on this command.
        var g9 = new List<string>();
        bool g9Green = false;
        if (typing is null)
        {
            g9.Add("  not measured — no --type was given (the untyped boot is G5/G6's)");
        }
        else if (desktopFrames < 0)
        {
            g9.Add("  the boot never reached the desktop, so the host never typed");
        }
        else
        {
            bool ordered = received.Count >= typed.Length;
            for (int index = 0; index < typed.Length && ordered; index++)
            {
                ordered = received[index].Scancode == typed[index].Position
                          && received[index].Character == typed[index].Code;
            }

            bool noStuckKey = typing.PendingCount == 0 && machine.Controllers.PressedCells == 0;
            g9Green = ordered && noStuckKey && typeBytesPosted > 0;
            g9.Add($"  the host typed \"{typeText}\" at frames {typeFrame}–{typeFrame + typed.Length - 1} " +
                $"(desktop executed at {desktopFrames}), each key held one frame; {typeBytesPosted} byte(s) posted, " +
                $"the first at tick {typePostedAt}");
            g9.Add("  the wire, as the host posted it: " + string.Join(" ", posted));
            g9.Add("  the machine's buffer, read through the image's own _ikbdiorec: " +
                string.Join(", ", received.Select(r =>
                    $"f{r.Frame} @{r.At} ${r.Shift:x2} ${r.Scancode:x2} ${r.Character:x2}")));
            g9.Add("  expected (the image's own table, #148's resolver): " +
                string.Join(", ", typed.Select(k =>
                    $"${k.Position:x2}→${k.Code:x2}{(k.NeedsShift ? " (shift)" : string.Empty)}")) +
                $" {(ordered ? "(in order: ok)" : "(MISMATCH)")}");
            g9.Add($"  no key left stuck: resolver pending {typing.PendingCount}, cells closed {machine.Controllers.PressedCells} " +
                $"{(noStuckKey ? "(ok)" : "(MISMATCH)")}");
        }

        if (desktopFrames >= 0)
        {
            gate.Add($"g5={(g5Green ? "green" : "red")}");
            gate.Add($"g6={(g6Green ? "green" : "red")}");
        }
        else
        {
            gate.Add("g5=not measured");
            gate.Add("g6=not measured");
        }

        gate.Add(budgetMeasured ? $"g8={(g8Green ? "green" : "red")}" : "g8=not measured (Debug: the assertions would be the measurement)");
        if (typing is not null)
        {
            gate.Add($"g9={(g9Green ? "green" : "red")}");
        }

        var state = new List<string>
        {
            "trace=machine",
            $"image={(tos is null ? Path.GetFileName(image) : Path.GetFileName(tosPath))}",
            $"tos={(tos is null ? "none" : tos.Id)}",
            $"tos_language={(tos is null ? "none" : tos.Language)}",
            $"tos_provenance={(tos is null ? "none" : tos.Provenance)}",
            $"sha256={digestOfImage}",
            $"frames_asked={frames.ToString(CultureInfo.InvariantCulture)}",
            $"frames_to_desktop={(desktopFrames < 0 ? "never" : desktopFrames.ToString(CultureInfo.InvariantCulture))}",
            $"desktop_frames_sampled={(desktopSampledFrames < 0 ? "never" : desktopSampledFrames.ToString(CultureInfo.InvariantCulture))}",
            $"machine_time={machine.Engine.MachineTime.ToString(CultureInfo.InvariantCulture)}",
            $"instructions={machine.Cpu.Emulator.Instructions.ToString(CultureInfo.InvariantCulture)}",
            $"interrupts={machine.Cpu.Emulator.InterruptsTaken.ToString(CultureInfo.InvariantCulture)}",
            $"exceptions={machine.Cpu.Emulator.Exceptions.ToString(CultureInfo.InvariantCulture)}",
            $"bus_cycles={machine.Cpu.Emulator.BusCycles.ToString(CultureInfo.InvariantCulture)}",
            $"bus_answers={machine.SystemControlUnit.BusAnswers.ToString(CultureInfo.InvariantCulture)}",
            $"bus_faults={machine.SystemControlUnit.BusFaults.ToString(CultureInfo.InvariantCulture)}",
            $"groups={machine.SystemControlUnit.GroupDeliveries.ToString(CultureInfo.InvariantCulture)}",
            $"scu_events={machine.SystemControlUnit.Events.ToString(CultureInfo.InvariantCulture)}",
            $"scu_loops={machine.SystemControlUnit.WakeLoops.ToString(CultureInfo.InvariantCulture)}",
            $"scu_line={machine.SystemControlUnit.CurrentLine.ToString(CultureInfo.InvariantCulture)}",
            $"scu_group={machine.SystemControlUnit.CurrentGroupIndex.ToString(CultureInfo.InvariantCulture)}",
            $"scu_de={(machine.SystemControlUnit.DisplayWindowOpen ? "open" : "shut")}",
            $"de_records={machine.SystemControlUnit.DeRecords.ToString(CultureInfo.InvariantCulture)}",
            $"hbl={machine.SystemControlUnit.HblRecords.ToString(CultureInfo.InvariantCulture)}",
            $"vbl={machine.SystemControlUnit.VblRecords.ToString(CultureInfo.InvariantCulture)}",
            $"chunks={machine.Video.ChunkWrites.ToString(CultureInfo.InvariantCulture)}",
            $"timer_c={machine.Timers.TimerCExpiries.ToString(CultureInfo.InvariantCulture)}",
            $"timer_d={machine.Timers.TimerDExpiries.ToString(CultureInfo.InvariantCulture)}",
            $"timer_b_counts={machine.Timers.DeCounts.ToString(CultureInfo.InvariantCulture)}",
            $"irq={machine.Timers.IrqAssertions.ToString(CultureInfo.InvariantCulture)}",
            $"pc={machine.Cpu.PC.ToString("x6", CultureInfo.InvariantCulture)}",
            $"cpu_state={TheST.Emulator.Seam.MachineIdentity.ActivityName(cpuAtEnd)}",
            $"stuck_frames={stuckFrames.ToString(CultureInfo.InvariantCulture)}",
            $"deskstart={desktopStart.ToString("x6", CultureInfo.InvariantCulture)}",
            $"_nvbls={lastNvbls.ToString(CultureInfo.InvariantCulture)}",
            $"_nvbls_first={firstNvbls.ToString(CultureInfo.InvariantCulture)}",
            $"_frclock={machine.PeekLong(Frclock).ToString(CultureInfo.InvariantCulture)}",
            $"_vbclock={machine.PeekLong(Vbclock).ToString(CultureInfo.InvariantCulture)}",
            $"_hz_200={machine.PeekLong(HZ200).ToString(CultureInfo.InvariantCulture)}",
            $"panic_lives={machine.PeekLong(ProcLives):x8}",
            $"panic_enum={machine.PeekLong(ProcEnum)}",
            $"panic_stack={string.Join(",", Enumerable.Range(0, 8).Select(k => machine.PeekLong(ProcStack + (uint)(k * 4)).ToString("x8")))}",
            "panic_dregs=" + string.Join(",", Enumerable.Range(0, 8).Select(k => machine.PeekLong(ProcDregs + (uint)(k * 4)).ToString("x8"))),
            "panic_aregs=" + string.Join(",", Enumerable.Range(0, 8).Select(k => machine.PeekLong(ProcAregs + (uint)(k * 4)).ToString("x8"))),
            $"panic_usp={machine.PeekLong(ProcUsp):x8}",
            $"queue_count={machine.Engine.QueueCount}",
#if DEBUG
            $"drain_ms={(machine.Engine.DrainTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency):F0}",
            $"instrument_ms={(machine.Engine.InstrumentTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency):F0}",
#endif
            $"records_retained={machine.Engine.RetainedRecords.ToString(CultureInfo.InvariantCulture)}",
            $"records_overwritten={machine.Engine.OverwrittenRecords.ToString(CultureInfo.InvariantCulture)}",
            $"window={Engine.WindowSummary()} records per log, {machine.Engine.Logs.Count} logs",
            "overwritten=" + string.Join(";", machine.Engine.Logs.Where(l => l.Overwritten > 0).OrderByDescending(l => l.Overwritten).Take(8).Select(l => $"{l.Channel.Name}:{l.Overwritten}:{l.OldestInstant}")),
            $"_gl_apid={glApid.ToString("x8", CultureInfo.InvariantCulture)}",
            $"queue_pops={machine.Engine.Pops.ToString(CultureInfo.InvariantCulture)}",
            $"fast_path_reads={machine.Engine.FastPathReads.ToString(CultureInfo.InvariantCulture)}",
            $"read_suspensions={machine.Engine.ReadSuspensions.ToString(CultureInfo.InvariantCulture)}",
            $"subscriptions={machine.Engine.Subscriptions.ToString(CultureInfo.InvariantCulture)}",
            $"awaited_writes={machine.Engine.AwaitWriteSuspensions.ToString(CultureInfo.InvariantCulture)}",
            $"stale_wakes={machine.Engine.StaleWakes.ToString(CultureInfo.InvariantCulture)}",
            $"frames_run={lastFrame.ToString(CultureInfo.InvariantCulture)}",
            $"_frclock_at_desktop={frclockAtDesktop.ToString(CultureInfo.InvariantCulture)}",
            $"paint_frame={(desktopPaintedFrames < 0 ? "never" : desktopPaintedFrames.ToString(CultureInfo.InvariantCulture))}",
            $"face_bar={faceBar.ToString(CultureInfo.InvariantCulture)}",
            $"face_desktop={faceDesktop.ToString(CultureInfo.InvariantCulture)}",
            $"g5={(desktopFrames < 0 ? "not measured" : g5Green ? "green" : "red")}",
            $"g6={(desktopFrames < 0 ? "not measured" : g6Green ? "green" : "red")}",
            $"g8={(budgetMeasured ? g8Green ? "green" : "red" : "not measured")}",
            $"type={(typeText is null ? "none" : typeText)}",
            $"type_frame={(typeFrame < 0 ? "never" : typeFrame.ToString(CultureInfo.InvariantCulture))}",
            $"type_bytes={typeBytesPosted.ToString(CultureInfo.InvariantCulture)}",
            $"type_records={received.Count.ToString(CultureInfo.InvariantCulture)}",
            $"type_positions={string.Join(",", typed.Select(k => k.Position.ToString("x2", CultureInfo.InvariantCulture)))}",
            $"type_chars={string.Join(",", typed.Select(k => k.Code.ToString("x2", CultureInfo.InvariantCulture)))}",
            $"type_read={string.Join(",", received.Select(r => $"{r.Scancode:x2}/{r.Character:x2}"))}",
            $"type_at_tick={typePostedAt.ToString(CultureInfo.InvariantCulture)}",
            $"g9={(typing is null ? "not measured" : g9Green ? "green" : "red")}",
            $"config={configuration}",
            $"cpu={cpuName}",
            $"cores={Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture)}",
            $"frame_n={framesTimed.ToString(CultureInfo.InvariantCulture)}",
            $"frame_warmup_excluded={WarmupFrames.ToString(CultureInfo.InvariantCulture)}",
            $"frame_mean_ms={meanFrameMs.ToString("F2", CultureInfo.InvariantCulture)}",
            $"frame_mean_on_desktop_ms={meanDesktopMs.ToString("F2", CultureInfo.InvariantCulture)}",
            $"frame_max_ms={frameMsMax.ToString("F2", CultureInfo.InvariantCulture)}",
            $"frame_budget_ms={BudgetMs.ToString("F2", CultureInfo.InvariantCulture)}",
            $"pops_per_frame={popsPerFrame.ToString("F1", CultureInfo.InvariantCulture)}",
            $"subscriptions_per_frame={subscriptionsPerFrame.ToString("F1", CultureInfo.InvariantCulture)}",
            $"suspensions_per_frame={suspensionsPerFrame.ToString("F1", CultureInfo.InvariantCulture)}",
            $"stale_wakes_per_frame={stalePerFrame.ToString("F1", CultureInfo.InvariantCulture)}",
            $"awaited_writes_per_frame={awaitedPerFrame.ToString("F1", CultureInfo.InvariantCulture)}",
            $"fast_path_share_pct={fastShare.ToString("F2", CultureInfo.InvariantCulture)}",
            $"alloc_mb_per_frame={allocatedPerFrame.ToString("F2", CultureInfo.InvariantCulture)}",
            $"gc_ms_per_frame={gcMsPerFrame.ToString("F2", CultureInfo.InvariantCulture)}",
            $"pops_per_bus_cycle={popsPerBusCycle.ToString("F2", CultureInfo.InvariantCulture)}",
            $"drvbits={drvbits.ToString("x2", CultureInfo.InvariantCulture)}",
            $"floppy={(floppy is null ? "none" : Path.GetFileName(floppy))}",
            $"disk_bursts={machine.Disk.Bursts.ToString(CultureInfo.InvariantCulture)}",
            $"disk_sector_count={machine.Disk.SectorCount.ToString(CultureInfo.InvariantCulture)}",
            $"disk_interrupts={machine.Disk.Fdc.Interrupts.ToString(CultureInfo.InvariantCulture)}",
            $"disk_commands={machine.Disk.Fdc.Commands.ToString(CultureInfo.InvariantCulture)}",
            $"disk_dropouts={machine.Disk.Dropouts.ToString(CultureInfo.InvariantCulture)}",
            $"disk_mode={machine.Disk.Mode.ToString("x4", CultureInfo.InvariantCulture)}",
            $"disk_lastwindow={machine.Disk.LastWindow.ToString("x4", CultureInfo.InvariantCulture)}",
            $"disk_fdc_running={(machine.Disk.Fdc.Running ? "busy" : "idle")}",
            $"disk_fdc_ignored={machine.Disk.Fdc.IgnoredCommands.ToString(CultureInfo.InvariantCulture)}",
            $"disk_fdc_unsupported={machine.Disk.Fdc.UnsupportedCommands.ToString(CultureInfo.InvariantCulture)}",
            $"disk_fdc_multireads={machine.Disk.Fdc.MultipleSectorReads.ToString(CultureInfo.InvariantCulture)}",
            $"disk_fdc_search_revs={machine.Disk.Fdc.SearchRevolutionsSpent.ToString(CultureInfo.InvariantCulture)}",
            $"disk_fdc_lost={machine.Disk.Fdc.LostBytes.ToString(CultureInfo.InvariantCulture)}",
            $"disk_fdc_track={machine.Disk.Fdc.TrackRegister.ToString(CultureInfo.InvariantCulture)}",
            $"disk_fdc_sector={machine.Disk.Fdc.SectorRegister.ToString(CultureInfo.InvariantCulture)}",
            $"disk_drive_track={machine.Disk.Drive(0).Track.ToString(CultureInfo.InvariantCulture)}",
            $"disk_drive_motor={(machine.Disk.Drive(0).MotorOn ? "on" : "off")}",
            $"disk_drive_index={machine.Disk.Drive(0).IndexAt(machine.Engine.MachineTime).ToString(CultureInfo.InvariantCulture)}",
            $"disk_selected={machine.Disk.SelectedDrive.ToString(CultureInfo.InvariantCulture)}",
            $"blitter_transfers={machine.Blitter.Transfers.ToString(CultureInfo.InvariantCulture)}",
            $"blitter_accesses={machine.Blitter.Accesses.ToString(CultureInfo.InvariantCulture)}",
            $"blitter_grants={machine.Blitter.Grants.ToString(CultureInfo.InvariantCulture)}",
            $"blitter_yields={machine.Blitter.Yields.ToString(CultureInfo.InvariantCulture)}",
            "waits=" + string.Join(";", waits
                .Where(w => desktopFrames < 0 || w.To < desktopFrames)
                .OrderByDescending(w => w.To - w.From)
                .Take(6)
                .Select(w => $"f{w.From}-{w.To}@{w.Pc:x6}/{w.Hz * 5}ms/fdc{w.DiskWrites}w{w.DiskReads}r")),
        };

        // #65: the play workload's own rows — the raw schedule's postings and one mean per window.
        state.Add($"schedule_posts={schedulePosts.ToString(CultureInfo.InvariantCulture)}");
        state.Add($"clicks={clicks.Count.ToString(CultureInfo.InvariantCulture)}");
        state.Add($"click_frames={string.Join(",", clicks.Select(c => c.Frame.ToString(CultureInfo.InvariantCulture)))}");
        state.Add($"pointer_events={machine.Controllers.PointerEvents.ToString(CultureInfo.InvariantCulture)}");
        state.Add("pexec=" + PexecGuest.Describe(pexecFrame, pexecProgram ?? "(no program)", pexecInstalled, machine, pexecRefusal));
        if (pexecAlert)
        {
            state.Add($"pexec_state=child in a GEMDOS trap: Pexec(0) outstanding, TOS supervisor code at ${pexecStuckPc:x6} for {pexecStuck} frames — critical-error alert pending (form_alert, e.g. Drive A: is not responding); the machine spins in the AES queue flush (no panic)");
        }
        foreach (WindowTotal window in windows)
        {
            state.Add($"window_{window.Name}_frames={window.From.ToString(CultureInfo.InvariantCulture)}-{window.To.ToString(CultureInfo.InvariantCulture)}");
            state.Add($"window_{window.Name}_n={window.Count.ToString(CultureInfo.InvariantCulture)}");
            state.Add($"window_{window.Name}_mean_ms={window.Mean.ToString("F2", CultureInfo.InvariantCulture)}");
        }

#if DEBUG
        int digestWords = DigestArtifacts.Write(directory, machine.Engine);
        string digestSha = DigestArtifacts.Sha256(Path.Combine(directory, "run.digest"));
        string streamSha = DigestArtifacts.Sha256(Path.Combine(directory, "run.stream"));
        state.Add($"batches={digestWords.ToString(CultureInfo.InvariantCulture)}");
        state.Add($"settle_cut={(keepFrames ? "off (--keep-frames)" : "on: 150 frames on the desktop")}");
        state.Add(insertAtFrame > 0
            ? $"insert_at={insertAtFrame} (drive A mounted {(insertPath ?? floppy)} at machine time {insertedAt.ToString(CultureInfo.InvariantCulture)})"
            : "insert_at=none (the media, if any, was mounted at power-on)");
        state.Add($"digest_sha256={digestSha}");
        state.Add($"stream_sha256={streamSha}");
        state.Add("digest=run.digest (run.batches: the sparse batch→instant index; run.tail: the last 8 batches)");
#else
        state.Add("digest=absent (release build)");
#endif

        File.WriteAllLines(Path.Combine(directory, "run.state"), state);
        if (ringAtEnd)
        {
            probes.Add("last instructions:");
            probes.AddRange(ring);
        }

        foreach (string peek in peeks)
        {
            string[] parts = peek.Split(':');
            if (parts.Length != 2
                || !uint.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint peekAt)
                || !int.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int peekLen)
                || peekLen <= 0)
            {
                probes.Add($"peek {peek}: not ADDR:LEN in hex");
                continue;
            }

            for (int row = 0; row < peekLen; row += 16)
            {
                int count = Math.Min(16, peekLen - row);
                uint at = peekAt + (uint)row;
                var words = Enumerable.Range(0, count / 2).Select(k => machine.PeekWord(at + (uint)(k * 2)).ToString("x4"));
                var chars = Enumerable.Range(0, count).Select(k => Char(machine.PeekByte(at + (uint)k)));
                probes.Add($"peek {at:x6}  {string.Join(" ", words),-39}  {new string(chars.ToArray())}");
            }
        }

        File.WriteAllLines(Path.Combine(directory, "probes.log"), probes);
        traceWriter?.Flush();

        // ---- the page: the §3 tables with measured values filled in (design/validation.md §2) -----
        var report = new List<string>
        {
            "The ST — validation harness, boot report",
            string.Empty,
            $"image: {(tos is null ? Path.GetFileName(image) : Path.GetFileName(tosPath))}"
                + (tos is null ? string.Empty : $" — TOS 1.62 {tos.Language}, {tos.Id}, {tos.Provenance}"
                    + (tos.TrimNote is null ? string.Empty : $", {tos.TrimNote}"))
                + $" ({rom.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes, sha256 {digestOfImage[..16]}…)",
            $"frames: asked {frames}, reached the desktop at {(desktopFrames < 0 ? "never" : desktopFrames.ToString(CultureInfo.InvariantCulture))}",
            $"pc {machine.Cpu.PC:x6}  deskstart {desktopStart:x6}  _nvbls {lastNvbls}  _gl_apid {glApid:x8}",
            mounted is null
                ? "floppy: none mounted"
                : $"floppy: {Path.GetFileName(floppy)} — {mounted.Info.Summary}; {machine.Disk.Bursts} burst(s), "
                  + $"{machine.Disk.Fdc.Commands} command(s), {machine.Disk.Fdc.Interrupts} interrupt(s), {machine.Disk.Dropouts} dropout(s)",
            $"configuration: {configuration} on {cpuName} × {Environment.ProcessorCount} cores",
            string.Empty,
            "G5 — per-chip rates over the four frames after the desktop is up (design/crossings.md):",
        };

        if (floppy is not null)
        {
            ValueLog commands = machine.Engine.Log(Channels.FloppyCommand);
            report.Add($"  FDC commands ({commands.Count}): " + string.Join(" ",
                Enumerable.Range(Math.Max(0, commands.Count - 40), Math.Min(40, commands.Count))
                    .Select(index => $"{commands[index].Instant / 1_000_000}:{commands[index].Value:x2}")));
            report.Add(string.Empty);
        }

        report.AddRange(g5);
        report.Add(string.Empty);
        report.Add("G6 — the machine's own clocks, read from the OS (design/validation.md §3):");
        report.AddRange(g6);
        report.Add(string.Empty);
        report.Add("G9 — typed at the desktop (#149: the resolver, the seam and the wire, end to end):");
        report.AddRange(g9);
        report.Add(string.Empty);
        report.Add("L1 — the guest is alive for the whole run (#278: the machine retires instructions, and a part");
        report.Add("     that is neither in STOP nor on the HALT pin is never a frame without one):");
        bool l1Green = desktopFrames >= 0 && stuckFrames == 0;
        if (desktopFrames < 0)
        {
            report.Add("  the boot never reached the desktop, so no frame on it was classified");
        }
        else
        {
            report.Add($"  cpu at the last frame    {TheST.Emulator.Seam.MachineIdentity.ActivityName(cpuAtEnd)} "
                + (cpuAtEnd == TheST.Machine.CpuActivity.Stopped
                    ? "(a STOP the guest executed itself: an interrupt starts it again — this is an idle desktop, not a dead one)"
                    : cpuAtEnd == TheST.Machine.CpuActivity.Running
                        ? "(retiring instructions at the end of the run)"
                        : "(MID-INSTRUCTION with nothing retired for a whole frame: the part is stuck, not idle)"));
            report.Add($"  stuck frames             {Program.Number(stuckFrames)} of {Program.Number(framesOnDesktop)} on the desktop   "
                + (l1Green ? "ok" : "MISMATCH"));
            report.Add("                           a `stuck` frame is the state the mono halt was at $e0080c: no STOP latch, no");
            report.Add("                           HALT pin, and not one retired instruction over 640 000 ticks of machine time");
        }
        report.Add(string.Empty);
        report.Add("G8 — the frame budget (design/validation.md §3):");

#if DEBUG
        report.Add($"  mean frame              {meanFrameMs,8:F2} ms of {FrameMs:F2} ms   budget {BudgetMs:F2} ms ({100 * BudgetMs / FrameMs:F0} %)   not measured");
        report.Add("  a Debug frame carries the per-instant digest and the seven assertions: its wall time is a");
        report.Add("  measurement of the instruments, not of the machine (validation.md §2's two-table row).");
#else
        report.Add($"  mean frame              {meanFrameMs,8:F2} ms of {FrameMs:F2} ms   budget {BudgetMs:F2} ms ({100 * BudgetMs / FrameMs:F0} %)   {(g8Green ? "green" : "RED")}   over {framesTimed} frames after the warm-up");
#endif

        report.Add($"  n                       {Program.Number(framesTimed)} frames timed (max {frameMsMax:F2} ms)");
        report.Add($"  mean, on the desktop    {meanDesktopMs,8:F2} ms over {Program.Number(framesTimedOnDesktop)} frames (the boot's own frames are cheaper)");
        if (windows.Count > 0)
        {
            report.Add($"  schedule                {Program.Number(schedulePosts)} raw injection posting(s) on the frame clock (--scancode/--stick)");
        }

        if (windows.Count > 0)
        {
            report.Add("  windows                 reported, never gated — the desktop boot stays G8's row; the warm-up frame is excluded as above:");
            foreach (WindowTotal window in windows)
            {
                report.Add($"    {window.Name,-10} frames {window.From,5}–{window.To,-5}  n {Program.Number(window.Count),5}  {window.Mean,7:F2} ms a frame");
            }
        }
        report.Add($"  cpu                     {cpuName} × {Environment.ProcessorCount} cores");
        report.Add($"  configuration           {configuration}");
        report.Add($"  crossings               pops {Program.Number(machine.Engine.Pops)} ({popsPerFrame:N1}/frame) — subscriptions {Program.Number(machine.Engine.Subscriptions)} ({subscriptionsPerFrame:N1}), date suspensions {Program.Number(machine.Engine.ReadSuspensions)} ({suspensionsPerFrame:N1}), stale wakes {Program.Number(machine.Engine.StaleWakes)} ({stalePerFrame:N1})");
        report.Add($"  bus cycles              {Program.Number(machine.Cpu.Emulator.BusCycles)} ({Program.Number(machine.Cpu.Emulator.BusCycles / Math.Max(lastFrame, 1))}/frame) — {popsPerBusCycle:F2} pops a cycle, against ADR 0006's ~4");
        report.Add($"  catalogue               ≈ 4 734 class-1 wakes a frame at the desktop's idle workload (design/crossings.md §10)");
        report.Add(string.Empty);
        report.Add("reported, never gated (design/validation.md §4), per frame:");
        report.Add($"  fast-path share of reads  {fastShare:F2} % — {Program.Number(machine.Engine.FastPathReads)} of {Program.Number((long)readTotal)} reads resolved on the chip's own stack");
        report.Add($"  suspensions / frame     {suspensionsPerFrame:N1} dated reads and {subscriptionsPerFrame:N1} subscriptions; {stalePerFrame:N1} wakes ({100.0 * machine.Engine.StaleWakes / Math.Max(machine.Engine.Pops, 1):F0} % of every pop) fired after the chip had already been resumed by another one");
        report.Add($"  awaited writes / frame  {awaitedPerFrame:N1}");
        report.Add($"  allocation / frame      {allocatedPerFrame:F2} MB (process-wide, the harness's own frame bookkeeping included)");
        report.Add($"  GC pause / frame        {gcMsPerFrame:F2} ms — {Program.Number(GC.CollectionCount(0))} gen-0, {Program.Number(GC.CollectionCount(1))} gen-1, {Program.Number(GC.CollectionCount(2))} gen-2 collections, {Program.Number(allocatedTotal / 1048576)} MB allocated in all");
        report.Add($"  subscriptions / frame   {subscriptionsPerFrame:N1} registered against the catalogue's ≈ 4 734 class-1 wakes at the desktop's idle workload — the excess is the bus's class-2 exchanges, which the catalogue counts separately (design/crossings.md §10)");
        report.Add($"  _frclock advance        {machine.PeekLong(Frclock) - frclockAtDesktop} over {framesOnDesktop} frames on the desktop (G6 gates it); _nvbls {lastNvbls} is the vbl queue's slot count, never a counter");
        report.Add($"  instructions / frame    {Program.Number(machine.Cpu.Emulator.Instructions / Math.Max(lastFrame, 1))} ({Program.Number(machine.Cpu.Emulator.Instructions)} in all, {Program.Number(machine.Cpu.Emulator.InterruptsTaken)} interrupts, {Program.Number(machine.Cpu.Emulator.Exceptions)} exceptions)");
        report.Add($"  records                 {Program.Number(machine.SystemControlUnit.GroupDeliveries)} group deliveries, {Program.Number(machine.SystemControlUnit.DeRecords)} DE, {Program.Number(machine.SystemControlUnit.HblRecords)} HBL / {Program.Number(machine.SystemControlUnit.VblRecords)} VBL, {Program.Number(machine.Video.ChunkWrites)} chunk writes");
        report.Add($"  windows                 {Program.Number(machine.Engine.RetainedRecords)} records held of {Program.Number(machine.Engine.RetainedRecords + machine.Engine.OverwrittenRecords)} appended, across {machine.Engine.Logs.Count} logs ({Engine.WindowSummary()}) — no retention pass, no trim");
#if DEBUG
        report.Add($"  digest stream           {Program.Number(digestWords)} words, one per batch; run.batches names their instants, run.tail the last 8 batches' records");
        report.Add($"  digest sha256           {digestSha} (run.digest: the record stream, identity included)");
        report.Add($"  stream sha256           {streamSha} (run.stream: the same records without their seq — #39's witness)");
#else
        report.Add("  digest stream           absent — a Release build carries no digest and no assertion (ADR 0008 §6)");
#endif
        report.Add(string.Empty);
        // ---- #165's two evidences: the AES actually blits, and the desktop is an image -----------
        report.Add($"  blitter (U101)          {Program.Number(machine.Blitter.Transfers)} transfer(s), {Program.Number(machine.Blitter.Accesses)} bus access(es), " +
            $"{Program.Number(machine.Blitter.SourceReads)} source / {Program.Number(machine.Blitter.DestinationReads)} destination read(s), {Program.Number(machine.Blitter.Writes)} write(s), " +
            $"{Program.Number(machine.Blitter.Grants)} grant(s), {Program.Number(machine.Blitter.Yields)} yield(s) — #165's witness that the guest found the block");
        report.Add($"  picture                 {(frameOut is null ? "not captured (add --frame-out PATH)" : $"{frameColumns} × {frameRows} words, stamp {frameTick}, sha256 {frameSha}")}");
        report.Add($"  pointer                 {Program.Number(machine.Controllers.PointerEvents)} event(s) posted, "
                   + $"{Program.Number(machine.Controllers.MouseRecords)} mouse record(s) reported, "
                   + $"buttons left={(machine.Controllers.LeftButton ? "down" : "up")} right={(machine.Controllers.RightButton ? "down" : "up")}");
        if (clicks.Count > 0)
        {
            report.Add($"  click script            {clicks.Count} click(s): "
                       + string.Join(" ", clicks.Select(c => c.Frame > 0
                           ? $"{c.Frame}:{c.X}:{c.Y}{(c.Double ? ":d" : string.Empty)}"
                           : $"{c.X}:{c.Y}:d@desktop+{TypeAfterDesktop}")));
        }
        report.Add($"  screen                  {(screenOut is null ? "not captured (add --screen-out PATH)" : $"32 000 bytes at ${screenBase:X6}" + (screenBaseAgrees ? " = VideoBase" : $" ≠ VideoBase ${machine.SystemControlUnit.VideoBase:X6}") + $", 16 palette words, sha256 {screenSha}")}");
        report.Add(string.Empty);
        report.Add("  emulated waits before the desktop, from the probe timeline: a run of frames whose program");
        report.Add("  counter stays inside one 16-byte box is the ROM waiting on a timeout rather than working,");
        report.Add("  and its length is the ROM's own _hz_200 advanced over it (5 ms a tick):");
        var preDesktop = waits.Where(w => desktopFrames < 0 || w.To < desktopFrames).OrderByDescending(w => w.To - w.From).Take(6).ToList();
        // every (address, name) the .sym carries, in address order — not the name-keyed dictionary
        // above, which keeps only the first entry a name has and so loses a module's text section to
        // its BSS marker (`clock.o` is both a data marker and its code's first address)
        var named = ReadAddressList(symPath);
        if (preDesktop.Count == 0)
        {
            report.Add("    none — no frame run stayed inside one loop box while the boot was up");
        }
        else
        {
            foreach (WaitWindow wait in preDesktop)
            {
                report.Add($"    frames {wait.From,4}–{wait.To,-4} {wait.To - wait.From + 1,4} frames = {wait.Hz * 5.0 / 1000:F2} s of emulated time   pc ${wait.Pc:x6} ({NearestSymbol(named, wait.Pc)})   FDC {wait.DiskWrites} write(s), {wait.DiskReads} read(s)");
            }
        }

        report.Add(faceBar < 0
            ? "  screen face             not read (a mono machine, or no _v_bas_ad in the image)"
            : $"  screen face             menu bar, rows 0–9: {Program.Number(faceBar)} pixel(s) that are neither palette 0 nor 2  " +
              $"— the titles' glyphs, 0 when the desktop has not painted;  desktop, rows 11–199: {Program.Number(faceDesktop)}, " +
              "the drive icons and their labels (the pointer's own 72 included)");

        report.Add($"  _drvbits at the desktop {drvbits:x2} — TOS's own drive bitmap: {(drvbits == 0 ? "no drive answered (zero drives registered)" : $"{System.Numerics.BitOperations.PopCount((uint)drvbits)} drive(s)")}");
        report.Add($"  keyboard                the IKBD's byte counters: {Program.Number(machine.Controllers.ReceivedBytes)} received, " +
            $"{Program.Number(machine.Controllers.BytesSent)} sent, {Program.Number(machine.Controllers.Resets)} reset(s), " +
            $"{Program.Number(machine.Controllers.RefusedBytes)} refused, {Program.Number(machine.Controllers.IgnoredBytes)} ignored");
        report.Add($"  machine time            {Program.Number(machine.Engine.MachineTime)} ticks ({machine.Engine.MachineTime / (double)TheST.Machine.Ticks.Frame:F1} frames of emulated time) in {clock.Elapsed.TotalSeconds:F1} s of host time");

        File.WriteAllLines(Path.Combine(directory, "run.report"), report);

        foreach (string line in state)
        {
            Console.WriteLine(line);
        }

        Console.WriteLine($"wrote {directory}");

        if (desktopFrames < 0)
        {
            Console.Error.WriteLine("boot: never reached the desktop — see run.state and probes.log");
            return 2;
        }

        if (pexecAlert)
        {
            Console.Error.WriteLine(
                $"boot: failed — the --pexec child's GEMDOS call never returned: the machine has been in TOS " +
                $"supervisor code at ${pexecStuckPc:x6} for {pexecStuck} frames and the critical-error alert " +
                $"(form_alert, e.g. \"Drive A: is not responding\") is pending — see run.state pexec_state");
            return 3;
        }

        if (!g5Green || !g6Green || (budgetMeasured && !g8Green) || (typing is not null && !g9Green) || !l1Green)
        {
            Console.Error.WriteLine(
                $"boot: reached the desktop at frame {desktopFrames}, but G5 is {(g5Green ? "green" : "red")}, " +
                $"G6 is {(g6Green ? "green" : "red")} and G8 is {(budgetMeasured ? g8Green ? "green" : $"red ({meanFrameMs:F2} ms a frame of {BudgetMs:F2})" : "not measured in Debug")}" +
                $"{(typing is null ? string.Empty : $", and G9 is {(g9Green ? "green" : "red")}")}" +
                $"{(l1Green ? string.Empty : $", and L1 is red ({stuckFrames} stuck frame(s) on the desktop, cpu {TheST.Emulator.Seam.MachineIdentity.ActivityName(cpuAtEnd)})")} — see run.report");
            return 1;
        }

        return 0;
    }

    /// <summary>
    /// The counters G5 differences: every structural rate the catalogue states per frame, read from the
    /// chips that produce it. A sample is a whole-frame boundary; the row divides two samples by the
    /// number of frames between them, so a rate that is right per frame cannot be right by accident.
    /// </summary>
    readonly record struct RateSample(long Groups, long DeRecords, long Chunks, long TimerBCounts, long Hbl, long Vbl, long Time)
    {
        internal static RateSample Of(MachineModel machine) => new(
            machine.SystemControlUnit.GroupDeliveries,
            machine.SystemControlUnit.DeRecords,
            machine.Video.ChunkWrites,
            machine.Timers.DeCounts,
            machine.SystemControlUnit.HblRecords,
            machine.SystemControlUnit.VblRecords,
            machine.Engine.MachineTime);
    }

    /// <summary>
    /// One character of <c>--type</c>, resolved before the run: the stroke the resolver takes, the
    /// position and the image's own code the row expects back out of TOS's ring. A character the
    /// image cannot type (no entry, or a fallback that names no host key) is a refusal, never a
    /// fabricated key (ADR 0017 §3.1's third policy needs the host's own position, and a harness
    /// given characters has none).
    /// </summary>
    readonly record struct TypedKey(int Character, int Code, KeyStroke Stroke, int Position, bool NeedsShift);

    /// <summary>One four-byte record as TOS's ring wrote it: <c>shifty</c>, <c>scancode</c>, <c>ascii</c>.</summary>
    readonly record struct RingRecord(int Frame, int At, byte Shift, byte Scancode, int Character);

    static TypedKey[] ResolveTyped(KeyResolver typing, KeyboardLayout layout, string text, out string? refusal)
    {
        refusal = null;
        var keys = new List<TypedKey>(text.Length);
        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];

        for (int index = 0; index < text.Length;)
        {
            int character = char.ConvertToUtf32(text, index);
            int width = char.IsSurrogatePair(text, index) ? 2 : 1;
            int host = keys.Count + 1;      // never 0: the resolver keys its pending wrappers by it
            var stroke = new KeyStroke(character, KeyBlock.Main, host, HeldModifiers.None);
            int count = typing.Resolve(stroke, targets);

            if (count != 1 || targets[0].Source == ResolutionSource.Position)
            {
                refusal = $"the image's table cannot type {char.ConvertFromUtf32(character)} " +
                    $"(U+{character:X4}: {count} target(s), source {(count == 1 ? targets[0].Source.ToString() : "none")})";
                return [];
            }

            int code = layout.Charset.ToCode(character);
            if (code < 0)
            {
                refusal = $"the image's charset has no code for U+{character:X4}";
                return [];
            }

            keys.Add(new TypedKey(character, code, stroke, targets[0].Position, targets[0].NeedsShift));
            index += width;
        }

        return [.. keys];
    }

    /// <summary>
    /// Posts one stroke's bytes as the host: a wire byte below <c>$80</c> is a make, one at or above
    /// it a break (the resolver's own polarity). The chip stamps each with the machine's drained
    /// instant, so a run is reproducible given the same injection points (design/input-path.md §7).
    /// </summary>
    static int PostKeys(KeyResolver typing, MachineModel machine, ReadOnlySpan<TypedKey> keys, bool down, long instant, List<string> log, int frame)
    {
        Span<byte> bytes = stackalloc byte[KeyResolver.MaxPressBytes];
        int posted = 0;
        foreach (TypedKey key in keys)
        {
            int count = down ? typing.Press(key.Stroke, bytes) : typing.Release(key.Stroke, bytes);
            for (int index = 0; index < count; index++)
            {
                byte value = bytes[index];
                if (value < 0x80)
                {
                    machine.Controllers.Press(value, instant);
                }
                else
                {
                    machine.Controllers.Release((byte)(value & 0x7F), instant);
                }

                log?.Add($"f{frame} {(down ? "make" : "break")} ${value:x2}");
                posted++;
            }
        }

        return posted;
    }

    /// <summary>
    /// TOS's own ring (<c>_ikbdiorec</c>, <c>bios/iorec.h</c>): <c>buf</c>, <c>size</c>, <c>head</c>,
    /// <c>tail</c> — four-byte records, the tail's own step. What is read here is the records the ring
    /// <i>pushed</i> since the last sample, at their own positions, so a character the AES consumes
    /// between two samples is still counted (the buffer's cells are not cleared on a pop).
    /// </summary>
    static void ReadRing(MachineModel machine, uint iorec, List<RingRecord> into, ref int size, ref int tail, int frame)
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

        // $FD34's store is `tail += 4` *then* write (bios/ikbd.c:157-173), so the record a push
        // leaves behind sits at the new tail, and the cell at the old one is the previous record
        // (or the empty cell 0). Reading [tail, now] would therefore mis-name every record by one.
        uint buffer = machine.PeekLong(iorec);
        int width = ((now - tail) % size + size) % size;
        for (int step = 4; step <= width; step += 4)
        {
            int at = (tail + step) % size;
            uint address = buffer + (uint)at;
            into.Add(new RingRecord(
                frame,
                at,
                machine.PeekByte(address),
                machine.PeekByte(address + 1),
                machine.PeekWord(address + 2)));
        }

        tail = now;
    }

    static bool ManifestAccepts(string manifestPath, string file, string sha256)
    {
        if (!File.Exists(manifestPath))
        {
            return true;
        }

        string text = File.ReadAllText(manifestPath);
        int index = text.IndexOf($"\"file\": \"{file}\"", StringComparison.Ordinal);
        if (index < 0)
        {
            return false;
        }

        int hashIndex = text.IndexOf("\"sha256\": \"", index, StringComparison.Ordinal);
        if (hashIndex < 0)
        {
            return false;
        }

        hashIndex += "\"sha256\": \"".Length;
        string recorded = text[hashIndex..text.IndexOf('"', hashIndex)];
        return string.Equals(recorded, sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The image's own name for the code a wait sits in: the nearest symbol at or below the counter, and
    /// the object file it belongs to — a PC is a number, and "$e13ca2" says nothing while
    /// "bios.o: _stop_until_interrupt" says where the ROM was standing.
    /// </summary>
    static string NearestSymbol(List<(uint Address, string Name)> symbols, uint pc)
    {
        string name = "no symbol";
        uint best = 0;

        foreach ((uint address, string symbol) in symbols)
        {
            if (address > pc)
            {
                break;
            }

            // the same address can carry two names — an object file's text section and its first
            // function; the file is the one a reader wants ("clock.o", not its first entry point)
            if (address > best || (address == best && symbol.EndsWith(".o", StringComparison.Ordinal)))
            {
                best = address;
                name = symbol;
            }
        }

        return best == 0 ? name : $"{name}+${pc - best:x}";
    }

    /// <summary>A division of one measured total by the frames it took — every §4 figure is one of these.</summary>
    static double PerFrame(long total, int frames) => frames <= 0 ? 0 : (double)total / frames;

    /// <summary>The host's own name for the core G8 was measured on: a timing without it is unreadable later.</summary>
    static string CpuName()
    {
        try
        {
            foreach (string line in File.ReadLines("/proc/cpuinfo"))
            {
                if (line.StartsWith("model name", StringComparison.Ordinal))
                {
                    int colon = line.IndexOf(':');
                    if (colon >= 0)
                    {
                        return line[(colon + 1)..].Trim();
                    }
                }
            }
        }
        catch (IOException)
        {
            // a host without /proc: the name is a label, never a verdict
        }
        catch (UnauthorizedAccessException)
        {
        }

        return "unknown cpu";
    }

    /// <summary>
    /// One emulated wait: a run of frames whose program counter stayed inside one 16-byte box, with the
    /// ROM's own <c>_hz_200</c> advanced over it (5 ms a tick of emulated time) and the FDC's register
    /// traffic inside the run.
    /// </summary>
    readonly record struct WaitWindow(int From, int To, uint Pc, long Hz, long DiskWrites, long DiskReads);

    /// <summary>Every symbol the image's <c>.sym</c> carries, as (address, name), in address order.</summary>
    static List<(uint Address, string Name)> ReadAddressList(string path)
    {
        var symbols = new List<(uint Address, string Name)>(16384);
        if (!File.Exists(path))
        {
            return symbols;
        }

        foreach (string line in File.ReadLines(path))
        {
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3
                && parts[0].StartsWith("0x", StringComparison.Ordinal)
                && uint.TryParse(parts[0][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            {
                symbols.Add((value, parts[^1]));
            }
        }

        symbols.Sort((left, right) => left.Address.CompareTo(right.Address));
        return symbols;
    }

    /// <summary>The image's own symbol table: <c>_deskstart</c> is per image and never a constant.</summary>
    /// <summary>One `.sym` address, or the image the manifest pins if the name is absent.</summary>
    static uint Symbol(Dictionary<string, uint> symbols, string name, uint fallback) =>
        symbols.TryGetValue(name, out uint address) ? address : fallback;

    /// <summary>An INTIN word as the caller meant it: a character if it is one, a dot if not.</summary>
    static char Char(int word) => word is > 31 and < 127 ? (char)word : '.';

    /// <summary>One <c>--peek-at</c> row, in the same shape as the end-of-run <c>peek</c> rows.</summary>
    static string TimedPeekLine(int frame, MachineModel machine, uint at, int count)
    {
        var words = Enumerable.Range(0, count / 2)
            .Select(k => machine.PeekWord(at + (uint)(k * 2)).ToString("x4", CultureInfo.InvariantCulture));
        var chars = Enumerable.Range(0, count).Select(k => Char(machine.PeekByte(at + (uint)k)));
        return $"peek-at f{frame} {at:x6}  {string.Join(" ", words),-39}  {new string(chars.ToArray())}";
    }

    internal static Dictionary<string, uint> ReadSymbols(string path)
    {
        var symbols = new Dictionary<string, uint>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return symbols;
        }

        foreach (string line in File.ReadLines(path))
        {
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !parts[0].StartsWith("0x", StringComparison.Ordinal))
            {
                continue;
            }

            if (uint.TryParse(parts[0][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
            {
                symbols.TryAdd(parts[^1], value);
            }
        }

        return symbols;
    }

    /// <summary>
    /// One <c>--window NAME:FROM:TO</c> total: the frames in [From, To], the warm-up frame excluded,
    /// summed in the harness's own timing loop (#65).
    /// </summary>
    sealed class WindowTotal
    {
        internal WindowTotal(string name, int from, int to)
        {
            Name = name;
            From = from;
            To = to;
        }

        internal string Name { get; }
        internal int From { get; }
        internal int To { get; }
        internal double Sum { get; set; }
        internal int Count { get; set; }
        internal double Mean => Count == 0 ? 0 : Sum / Count;
    }
}