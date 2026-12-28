// ============================================================================================
// check-wordplus — #686 (the A3 witness, through #698's scripted pointer): 1st Word Plus's 8 px
// line shift, read from the guest's own screen memory
//
// The #686 defect: typing a character in 1st Word Plus makes the app call `vro_cpyfm` to shift the
// rest of the text line 8 px right; EmuTOS's `bit_blt()` hands the blitter a skewed, reversed copy
// (`skew $C8 = FXSR|NFSR|8`, X −2, Y −8, masks FFF8/FFFF/00FF) and the model's `FXSR` extra read
// stepped the source by the line's Y instead of X (`Blitter.cs` `FetchSource`) — every line's first
// source word was read four words left of the frame's own pointer, so the line came out as a dotted
// band and the page below filled with garbage cells. The model fix landed with two `check-blitter`
// rows pinning the read's step; this is the app's own witness.
//
// #698's door drives the desktop: `--click FRAME:X:Y[:d]` is a list — Disk A (33,44), the
// `WORDPLUS.PRG` icon in the opened `A:\*.*` window (225,237), the item selector's OK (252,362),
// the `This file does not exist` alert's OK (271,229) — then `--type abc --type-frame 2250` and
// Return through `--scancode` at 2300 (the page's own scroll under the line). The frame numbers
// are the harness's own (`--peek-at`'s clock, EmuTOS 1.4 UK mono, the disk in drive A): the
// desktop's paint is at frame 426, the window opens by 620, the item selector is up by 1550, the
// editor at 2150.
//
// What is graded is the screen the guest wrote (`_v_bas_ad`, 32 000 bytes, `--screen-out`):
//   * the three typed cells hold ink — the editor really received `abc` (`type_read` confirms the
//     TOS ring carried `abc` and Return);
//   * right of the cursor on the text line (rows 56–71, x 56–620) the cells read `$00`;
//   * the cursor moved to the second line (its cell at (24,72)–(31,87) holds ink) and the rest of
//     that line (rows 72–87, x 32–620) and the page below it (rows 88–343, x 24–620) read `$00`.
// On the parent tree (`f38da28e`) the same run reads the band and the garbage page: the row can
// fail. The disk is the owner's (1st Word Plus 2.02 disk 1, `718297d3b38e787b.stx`, copyright,
// never in the tree — ADR 0010 §4): a documented skip without `--floppy PATH`.
// ============================================================================================

using System.Globalization;

namespace TheST.Harness;

internal static class WordplusChecks
{
    const int Frames = 2500;
    const int TypeFrame = 2250;
    const int ReturnFrame = 2301;
    const int ScreenBytes = 32_000;
    const int RowBytes = 80;

    // #698's scripted pointer, in argument order: the four clicks of the launch.
    static readonly string[] Script =
    [
        "--click", "470:33:44:d",      // Disk A — select + open the A:\*.* window
        "--click", "700:225:237:d",    // WORDPLUS.PRG — select + open (the app loads ~800 frames)
        "--click", "1650:252:362",     // the item selector's OK — the create-file alert follows
        "--click", "1950:271:229",     // the alert's OK — the editor is at frame ~2150
        "--type", "abc",
        "--type-frame", TypeFrame.ToString(CultureInfo.InvariantCulture),
        "--scancode", "0x1C:2300:2301",   // Return — the page's own scroll under the line
    ];

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;

        string? floppy = null;
        for (int index = 0; index < args.Length; index++)
        {
            if (args[index] == "--floppy" && index + 1 < args.Length)
            {
                floppy = args[++index];
            }
        }

        Console.WriteLine("check-wordplus — #686 (A3): 1st Word Plus's 8 px line shift, the guest's screen memory after typing `abc`");
        Console.WriteLine();

        if (floppy is null || !File.Exists(floppy))
        {
            Console.WriteLine("  skipped — no disk image (--floppy PATH): the image is the owner's and never in the tree (ADR 0010 §4)");
            Console.WriteLine("check-wordplus SKIP");
            return 0;
        }

        (string State, byte[] Screen, int Exit) run = BootOnce(floppy);

        Check(run.Exit != 2, "the boot reaches the desktop with the owner's disk in drive A", $"exit {run.Exit}");
        Check(StateValue(run.State, "clicks") == "4", "the script posted its four clicks (#698's --click list)",
            $"clicks={StateValue(run.State, "clicks")} pointer_events={StateValue(run.State, "pointer_events")}");
        Check(StateValue(run.State, "type_read") == "1e/61,30/62,2e/63,1c/0d",
            "the TOS ring carries `abc` and Return — the keys reached the editor through the seam (G9's own read)",
            $"type_read={StateValue(run.State, "type_read")}");

        int framesRun = int.TryParse(StateValue(run.State, "frames_run"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedFrames)
            ? parsedFrames : 0;
        Check(framesRun >= ReturnFrame + 150 && framesRun <= Frames,
            $"the settle window counts from the last key, not the desktop's paint (frames_run in {ReturnFrame + 150}..{Frames})",
            $"frames_run={framesRun}");

        if (run.Screen.Length < ScreenBytes)
        {
            Check(false, "the screen dump holds 32 000 bytes at _v_bas_ad", $"{run.Screen.Length} bytes");
            Console.WriteLine();
            Console.WriteLine($"check-wordplus FAIL — {_failures} failing");
            return 1;
        }

        int glyphs = CountInk(run.Screen, 24, 48, 56, 72);
        int rightOfCursor = CountInk(run.Screen, 56, 620, 56, 72);
        int secondLine = CountInk(run.Screen, 32, 620, 72, 88);
        int cursor = CountInk(run.Screen, 24, 32, 72, 88);
        int page = CountInk(run.Screen, 24, 620, 88, 344);

        Check(glyphs > 0, "the three typed cells hold ink — the editor drew `abc` at (24,56)–(47,71)", $"{glyphs} pixel(s)");
        Check(rightOfCursor == 0, "right of the cursor on the text line every cell reads $00 (rows 56–71, x 56–620)",
            $"{rightOfCursor} ink pixel(s) — the #686 band on the parent tree");
        Check(cursor > 0 && secondLine == 0,
            "Return moved the cursor to the second line: its cell (24,72)–(31,87) holds ink and the rest of that line reads $00",
            $"cursor {cursor} pixel(s), second line {secondLine} ink pixel(s)");
        Check(page == 0, "the page below the second line reads $00 (rows 88–343, x 24–620)",
            $"{page} ink pixel(s) — the #686 garbage cells on the parent tree");

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-wordplus PASS");
            return 0;
        }

        Console.WriteLine($"check-wordplus FAIL — {_failures} failing");
        return 1;
    }

    static (string State, byte[] Screen, int Exit) BootOnce(string floppy)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"the-st-wordplus-{Environment.ProcessId}");
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }

        string screenPath = Path.Combine(directory, "screen.bin");
        var arguments = new List<string>
        {
            "--floppy", floppy,
            "--monitor", "mono",
            "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--screen-out", screenPath,
            "--out", directory,
        };
        arguments.AddRange(Script);

        // The boot prints its state to stdout; capture it so this check's own report stays readable.
        TextWriter original = Console.Out;
        var captured = new StringWriter(CultureInfo.InvariantCulture);
        int exit;
        try
        {
            Console.SetOut(captured);
            exit = BootCommand.Run(arguments.ToArray());
        }
        finally
        {
            Console.SetOut(original);
        }

        string state = File.Exists(Path.Combine(directory, "run.state"))
            ? File.ReadAllText(Path.Combine(directory, "run.state"))
            : string.Empty;
        byte[] screen = File.Exists(screenPath) ? File.ReadAllBytes(screenPath) : Array.Empty<byte>();
        Directory.Delete(directory, true);
        return (state, screen, exit);
    }

    /// <summary>The mono raster: 640 × 400, 80 bytes a row, one bit a pixel, bit 7 ink.</summary>
    static int CountInk(byte[] screen, int x0, int x1, int y0, int y1)
    {
        int count = 0;
        for (int y = y0; y < y1 && y * RowBytes < ScreenBytes; y++)
        {
            int row = y * RowBytes;
            for (int x = x0; x < x1; x++)
            {
                count += (screen[row + (x >> 3)] >> (7 - (x & 7))) & 1;
            }
        }

        return count;
    }

    static string StateValue(string state, string key)
    {
        foreach (string line in state.Split('\n'))
        {
            if (line.StartsWith(key + "=", StringComparison.Ordinal))
            {
                return line[(key.Length + 1)..].Trim();
            }
        }

        return "(absent)";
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
}
