// ============================================================================================
// check-play — #65: the second clock — a workload that plays a disk, not only a boot to the desktop
//
// The harness `boot` runs EmuTOS to the GEM desktop and times it (G8's row). This row runs the
// owner's Rick Dangerous image in drive A with the S4 start schedule the analysis records carry
// (#488, #519, #549): the cracktro's T at 1300, Space at 1600, the trigger held 1700–2100 to leave
// the title and the briefing, and a right hold 2200–2225 in play. The schedule is posted at the
// same frame boundaries the `keys` verb posts it at, through the same RawInjection parser, and the
// frame price comes from the harness's own timing loop — per window: boot / title / briefing / play.
//
// The image is the owner's and never enters the tree (ADR 0010 §4), so this row is a documented
// skip without `--floppy PATH`: the gate stays green without it. With the image it asserts the
// schedule reached play from the guest's own state — level_load's start position at frame 1701
// (player x 0x0008, y 0x008b), the stick's right hold arriving in the player entity at 2230
// (x 0x0022), the play loop's own words at 2600 (`current_level` 0x0000, the player entity's type
// word 0x0001) — and that two runs of the same schedule read the same rows. The window means are
// printed, never gated: the desktop boot stays G8's row.
// ============================================================================================

using System.Globalization;

namespace TheST.Harness;

internal static class PlayChecks
{
    const int Frames = 2600;

    // The S4 start schedule to play (#519's, without the pause/escape presses that leave the loop).
    static readonly string[] Schedule =
    [
        "--scancode", "0x14:1300:1301",   // T — the cracktro's key; the body runs
        "--scancode", "0x39:1600:1601",   // Space — the title loop leaves
        "--stick", "1:0x80:1700:2100",    // trigger held: level_load (1701) → the briefing (to 2100)
        "--stick", "1:0x08:2200:2225",    // right held in play: the player 0x08 → 0x22
    ];

    // The four windows, contiguous over 1..Frames. The warm-up frame (1) is excluded as G8 excludes it.
    static readonly (string Name, int From, int To, int ExpectedN)[] Windows =
    [
        ("boot", 1, 1300, 1299),
        ("title", 1301, 1700, 400),
        ("briefing", 1701, 2100, 400),
        ("play", 2101, 2600, 500),
    ];

    // The guest's own state words the schedule is graded on, read at frame boundaries by --peek-at.
    static readonly (int Frame, string Address, int Length, string Words, string What)[] Peeks =
    [
        (1701, "3c33e", 4, "0008 008b", "level_load's own start position: player x 0x0008, y 0x008b"),
        (2230, "3c33e", 4, "0022 008b", "the stick's right hold moved the player: x 0x0008 → 0x0022"),
        (2600, "3d172", 2, "0000", "current_level 0 — the first level is the play level"),
        (2600, "3c33a", 2, "0001", "the player entity's type word — the play loop, not the title"),
        (2600, "3c340", 4, "008b 0100", "player y 0x008b — the level's start row"),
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

        Console.WriteLine("check-play — #65: the play workload — the S4 start schedule on the owner's disk, four frame windows");
        Console.WriteLine();

        if (floppy is null || !File.Exists(floppy))
        {
            Console.WriteLine("  skipped — no disk image (--floppy PATH): the image is the owner's and never in the tree (ADR 0010 §4)");
            Console.WriteLine("check-play SKIP");
            return 0;
        }

        (string State, string Probes, int Exit) first = BootOnce(floppy, "a");
        (string State, string Probes, int Exit) second = BootOnce(floppy, "b");

        Check(first.Exit == 2, "run A never reaches the desktop — the guest is the game, not the AES desk (exit 2)",
            $"exit {first.Exit}");
        Check(second.Exit == 2, "run B never reaches the desktop either (exit 2)", $"exit {second.Exit}");

        string posts = StateValue(first.State, "schedule_posts");
        Check(posts == "8", "the schedule posted all 8 ends (4 injections, make and break each)", $"schedule_posts={posts}");

        foreach ((int frame, string address, int length, string words, string what) in Peeks)
        {
            string actual = PeekWords(first.Probes, frame, address);
            Check(actual == words, $"peek-at f{frame} {address} reads {words} — {what}", actual);
        }

        foreach ((string name, int from, int to, int expectedN) in Windows)
        {
            string n = StateValue(first.State, $"window_{name}_n");
            string frames = StateValue(first.State, $"window_{name}_frames");
            string meanA = StateValue(first.State, $"window_{name}_mean_ms");
            string meanB = StateValue(second.State, $"window_{name}_mean_ms");
            Check(frames == $"{from}-{to}" && n == expectedN.ToString(CultureInfo.InvariantCulture),
                $"window {name}: frames {from}-{to}, n {expectedN} (the warm-up excluded)",
                $"frames={frames} n={n} mean A {meanA} ms, B {meanB} ms");
            Check(double.TryParse(meanA, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedA) && parsedA > 0,
                $"window {name}: the row prints a frame mean ({meanA} ms a frame, run A)", $"run B {meanB} ms");
        }

        // Two runs of one schedule: the boundary peeks are the guest's own deterministic answers.
        string peeksA = PeekLines(first.Probes);
        string peeksB = PeekLines(second.Probes);
        Check(peeksA.Length > 0 && peeksA == peeksB, "two runs of the same schedule read the same --peek-at rows",
            peeksA == peeksB ? string.Empty : $"A: {peeksA.Replace('\n', '|')} B: {peeksB.Replace('\n', '|')}");

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("check-play PASS");
            return 0;
        }

        Console.WriteLine($"check-play FAIL — {_failures} failing");
        return 1;
    }

    static (string State, string Probes, int Exit) BootOnce(string floppy, string tag)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"the-st-play-{Environment.ProcessId}-{tag}");
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }

        var arguments = new List<string>
        {
            "--floppy", floppy,
            "--frames", Frames.ToString(CultureInfo.InvariantCulture),
            "--keep-frames",
            "--out", directory,
        };
        arguments.AddRange(Schedule);
        foreach ((string name, int from, int to, _) in Windows)
        {
            arguments.Add("--window");
            arguments.Add($"{name}:{from}:{to}");
        }

        foreach ((int frame, string address, int length, _, _) in Peeks)
        {
            arguments.Add("--peek-at");
            arguments.Add($"{frame}:{address}:{length.ToString(CultureInfo.InvariantCulture)}");
        }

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
        string probes = File.Exists(Path.Combine(directory, "probes.log"))
            ? File.ReadAllText(Path.Combine(directory, "probes.log"))
            : string.Empty;
        Directory.Delete(directory, true);
        return (state, probes, exit);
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

    static string PeekWords(string probes, int frame, string address)
    {
        uint at = uint.Parse(address, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        string tag = $"peek-at f{frame} {at:x6}";
        foreach (string line in probes.Split('\n'))
        {
            if (line.StartsWith(tag, StringComparison.Ordinal))
            {
                // the row's shape: peek-at f1701 03c33e  WW WW ...   chars
                string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return string.Join(" ", fields.Skip(3).Take(WordCount(frame, address)));
            }
        }

        return "(absent)";
    }

    static int WordCount(int frame, string address)
    {
        foreach ((int peekFrame, string peekAddress, int length, _, _) in Peeks)
        {
            if (peekFrame == frame && peekAddress == address)
            {
                return length / 2;
            }
        }

        return 1;
    }

    static string PeekLines(string probes)
    {
        IEnumerable<string> rows = probes
            .Split('\n')
            .Where(line => line.StartsWith("peek-at ", StringComparison.Ordinal))
            .Select(line => line.TrimEnd());
        return string.Join('\n', rows);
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
