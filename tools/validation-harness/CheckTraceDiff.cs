// ============================================================================================
// check-trace-diff — #472 (design/machine-debugging.md): analysis-cli trace-diff's witness.
//
// Tiny inline literal fixtures (no external Hatari, no machine boot):
//   1. a clean match: the st trace against a Hatari log carrying symbol-loading noise around and
//      inside the trace markers, the per-PC and loop/spin counts, and one --field-anchor
//      segmentation;
//   2. a one-instruction divergence (opcode, pc, and a short log) — the firstDivergence fields;
//   3. two literal RAM dumps with differences in every §1.4 address class — the ranges;
//   4. a frames CSV with a lag-4 repeat, a non-repeat and a "-" digest — the scan;
//   5. the error envelopes (unknown option, unpaired RAM files, unequal lengths, no marker).
// ============================================================================================

using System.Globalization;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Analysis;

namespace TheST.Harness;

internal static class TraceDiffChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        string directory = Path.Combine(Path.GetTempPath(),
            $"the-st-trace-diff-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            Console.WriteLine("check-trace-diff — #472: analysis-cli trace-diff (streams, counts, RAM classes, CSV scan)");
            Console.WriteLine();

            CleanMatchSection(directory);
            DivergenceSection(directory);
            RamClassSection(directory);
            FramesCsvSection(directory);
            ErrorSection(directory);

            Console.WriteLine();
            Console.WriteLine(_failures == 0 ? "check-trace-diff PASS" : $"check-trace-diff FAIL ({_failures} failing)");
            return _failures == 0 ? 0 : 1;
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    // =========================================================================================
    // 1. the clean match
    // =========================================================================================

    static void CleanMatchSection(string directory)
    {
        Console.WriteLine("1. a clean match — symbol-loading noise filtered, counts and the field anchor");

        string st = Path.Combine(directory, "clean-trace.txt");
        File.WriteAllText(st,
            "1 1000 e00040 4e71\n" +
            "1 1008 e00042 51c8\n" +
            "1 1020 e00042 51c8\n" +
            "1 1032 e00042 51c8\n" +
            "1 1044 e00046 5279\n" +
            "2 1060 e00040 4e71\n");

        string log = Path.Combine(directory, "clean-hatari.log");
        File.WriteAllText(log,
            "Loading symbols from /tmp/somewhere/etos256uk.sym\n" +
            "0x000004e71 a symbol line that is not a trace row\n" +
            "> trace cpu_disasm\n" +
            "e00040 4e71                  NOP\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "this line is not an instruction\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "e00046 5279 0001 00000506    ADDQ.W #1,$506\n" +
            "e00040 4e71                  NOP\n" +
            "> trace none\n" +
            "e00046 5279                  after the window, not counted\n");

        string[] args =
        [
            "trace-diff", "--st-trace", st, "--hatari-log", log,
            "--loop-pc", "e00042", "--spin-pc", "e00040", "--field-anchor", "e00040"
        ];
        (int exit, string stdout) = RunCli(args);
        Check(exit == 0 && stdout.Contains("\"ok\":true", StringComparison.Ordinal),
            "trace-diff exits 0 on a clean match",
            $"exit {exit}: {Trim(stdout, 200)}");
        Check(!stdout.Contains(directory, StringComparison.Ordinal) && !stdout.Contains('/', StringComparison.Ordinal),
            "the payload carries no host path (basenames only)",
            Trim(stdout, 160));

        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Check(root.GetProperty("verb").GetString() == "trace-diff" &&
              root.GetProperty("files").GetProperty("stTrace").GetString() == "clean-trace.txt" &&
              root.GetProperty("files").GetProperty("hatariLog").GetString() == "clean-hatari.log",
            "the payload names the verb and the two input basenames",
            root.GetProperty("files").ToString());
        Check(root.GetProperty("stLines").GetInt32() == 6 && root.GetProperty("hatariLines").GetInt32() == 6,
            "the Hatari log's non-trace lines and post-window line are filtered (6 instructions parsed)",
            $"st {root.GetProperty("stLines").GetInt32()}, hatari {root.GetProperty("hatariLines").GetInt32()}");
        Check(root.GetProperty("commonPrefix").GetInt32() == 6 &&
              root.GetProperty("firstDivergence").ValueKind == JsonValueKind.Null,
            "a clean match has commonPrefix 6 and no firstDivergence",
            $"commonPrefix {root.GetProperty("commonPrefix").GetInt32()}");

        JsonElement counts = root.GetProperty("counts");
        JsonElement[] perPc = counts.GetProperty("perPc").EnumerateArray().ToArray();
        Check(counts.GetProperty("instructions").GetInt32() == 6 && perPc.Length == 3 &&
              perPc[0].GetProperty("pc").GetString() == "e00042" && perPc[0].GetProperty("count").GetInt32() == 3 &&
              perPc[1].GetProperty("pc").GetString() == "e00040" && perPc[1].GetProperty("count").GetInt32() == 2 &&
              perPc[2].GetProperty("pc").GetString() == "e00046" && perPc[2].GetProperty("count").GetInt32() == 1,
            "perPc counts every PC and orders by count descending, then pc ascending",
            $"{counts.GetProperty("instructions").GetInt32()} instructions, {perPc.Length} PCs");

        JsonElement loops = counts.GetProperty("loops")[0];
        JsonElement spins = counts.GetProperty("spins")[0];
        Check(loops.GetProperty("pc").GetString() == "e00042" && loops.GetProperty("count").GetInt32() == 3 &&
              spins.GetProperty("pc").GetString() == "e00040" && spins.GetProperty("count").GetInt32() == 2,
            "--loop-pc and --spin-pc report the occurrences of their PCs",
            $"loop {loops.GetProperty("pc").GetString()} x{loops.GetProperty("count").GetInt32()}, spin {spins.GetProperty("pc").GetString()} x{spins.GetProperty("count").GetInt32()}");

        JsonElement fields = root.GetProperty("fields");
        JsonElement[] perField = fields.GetProperty("instructionsPerField").EnumerateArray().ToArray();
        Check(fields.GetProperty("anchor").GetString() == "e00040" &&
              fields.GetProperty("hits").GetInt32() == 2 &&
              fields.GetProperty("leading").GetInt32() == 0 &&
              fields.GetProperty("tail").GetInt32() == 0 &&
              perField.Length == 1 && perField[0].GetInt32() == 5,
            "--field-anchor e00040 segments the stream: 2 hits, 0 leading, 0 tail, 5 instructions between the anchors",
            fields.ToString());

        Console.WriteLine();
    }

    // =========================================================================================
    // 2. the one-instruction divergence
    // =========================================================================================

    static void DivergenceSection(string directory)
    {
        Console.WriteLine("2. a one-instruction divergence — index, pcs and opcodes");

        string st = Path.Combine(directory, "diff-trace.txt");
        File.WriteAllText(st,
            "1 1000 e00040 4e71\n" +
            "1 1008 e00042 51c8\n" +
            "1 1020 e00042 51c8\n" +
            "1 1032 e00042 51c8\n");

        string log = Path.Combine(directory, "diff-hatari.log");
        File.WriteAllText(log,
            "> trace cpu_disasm\n" +
            "e00040 4e71                  NOP\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "e00042 4e71                  NOP\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "> trace none\n");

        (int exit, string stdout) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", log]);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        JsonElement divergence = root.GetProperty("firstDivergence");
        Check(exit == 0 && root.GetProperty("commonPrefix").GetInt32() == 2 &&
              divergence.ValueKind == JsonValueKind.Object &&
              divergence.GetProperty("index").GetInt32() == 2 &&
              divergence.GetProperty("stPc").GetString() == "e00042" &&
              divergence.GetProperty("hatariPc").GetString() == "e00042" &&
              divergence.GetProperty("stOp").GetString() == "51c8" &&
              divergence.GetProperty("hatariOp").GetString() == "4e71",
            "an opcode divergence reports index 2 with both pcs and ops",
            divergence.ToString());

        string pcLog = Path.Combine(directory, "diff-pc.log");
        File.WriteAllText(pcLog,
            "> trace cpu_disasm\n" +
            "e00040 4e71                  NOP\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "e00044 51c8                  DBRA D0,$e00044\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "> trace none\n");
        (_, string pcStdout) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", pcLog]);
        using JsonDocument pcDocument = JsonDocument.Parse(pcStdout);
        JsonElement pcDivergence = pcDocument.RootElement.GetProperty("firstDivergence");
        Check(pcDocument.RootElement.GetProperty("commonPrefix").GetInt32() == 2 &&
              pcDivergence.GetProperty("hatariPc").GetString() == "e00044" &&
              pcDivergence.GetProperty("stOp").GetString() == "51c8" &&
              pcDivergence.GetProperty("hatariOp").GetString() == "51c8",
            "a pc divergence reports index 2 with hatariPc e00044 and both ops equal",
            pcDivergence.ToString());

        string shortLog = Path.Combine(directory, "short-hatari.log");
        File.WriteAllText(shortLog,
            "> trace cpu_disasm\n" +
            "e00040 4e71                  NOP\n" +
            "e00042 51c8                  DBRA D0,$e00042\n" +
            "> trace none\n");
        (_, string shortStdout) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", shortLog]);
        using JsonDocument shortDocument = JsonDocument.Parse(shortStdout);
        JsonElement shortDivergence = shortDocument.RootElement.GetProperty("firstDivergence");
        Check(shortDocument.RootElement.GetProperty("commonPrefix").GetInt32() == 2 &&
              shortDivergence.GetProperty("index").GetInt32() == 2 &&
              shortDivergence.GetProperty("hatariPc").ValueKind == JsonValueKind.Null &&
              shortDivergence.GetProperty("hatariOp").ValueKind == JsonValueKind.Null &&
              shortDivergence.GetProperty("stPc").GetString() == "e00042",
            "a shorter Hatari stream diverges at its end with null hatari fields",
            shortDivergence.ToString());

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. the RAM diff by address class
    // =========================================================================================

    static void RamClassSection(string directory)
    {
        Console.WriteLine("3. the RAM diff — each §1.4 address class");

        var a = new byte[0x10_0000];
        var b = new byte[0x10_0000];
        (uint Address, int Length, string Class)[] diffs =
        [
            (0x000100, 2, "other"),
            (0x025010, 2, "graphics"),
            (0x0C3004, 1, "dma-sound"),
            (0x0E0010, 2, "dma-sound"),
            (0x0FE004, 1, "graphics"),
            (0x0FF504, 1, "stack"),
            (0x0FF600, 1, "stack")
        ];
        foreach ((uint address, int length, string _) in diffs)
        {
            for (int index = 0; index < length; index++)
            {
                b[address + (uint)index] = 0xA5;
            }
        }

        string ramA = Path.Combine(directory, "ram-a.bin");
        string ramB = Path.Combine(directory, "ram-b.bin");
        File.WriteAllBytes(ramA, a);
        File.WriteAllBytes(ramB, b);

        string st = Path.Combine(directory, "ram-trace.txt");
        File.WriteAllText(st, "1 1000 e00040 4e71\n");
        string log = Path.Combine(directory, "ram-hatari.log");
        File.WriteAllText(log, "> trace cpu_disasm\ne00040 4e71 NOP\n> trace none\n");

        (int exit, string stdout) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", log, "--ram-a", ramA, "--ram-b", ramB]);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        JsonElement ramDiff = root.GetProperty("ramDiff");
        JsonElement[] ranges = ramDiff.GetProperty("ranges").EnumerateArray().ToArray();
        int total = diffs.Sum(diff => diff.Length);
        bool rangesOk = ranges.Length == diffs.Length;
        for (int index = 0; index < diffs.Length && rangesOk; index++)
        {
            rangesOk = ranges[index].GetProperty("start").GetString() == diffs[index].Address.ToString("x6", CultureInfo.InvariantCulture) &&
                       ranges[index].GetProperty("length").GetInt32() == diffs[index].Length &&
                       ranges[index].GetProperty("class").GetString() == diffs[index].Class;
        }

        Check(exit == 0 && ramDiff.GetProperty("bytes").GetInt32() == total && rangesOk,
            "the RAM diff counts every differing byte and reports one range per contiguous class run",
            $"{ramDiff.GetProperty("bytes").GetInt32()} bytes in {ranges.Length} range(s)");
        foreach (JsonElement range in ranges)
        {
            Console.WriteLine($"        {range.GetProperty("start").GetString()} x{range.GetProperty("length").GetInt32()} {range.GetProperty("class").GetString()}");
        }

        Console.WriteLine();
    }

    // =========================================================================================
    // 4. the frames CSV scan
    // =========================================================================================

    static void FramesCsvSection(string directory)
    {
        Console.WriteLine("4. the frames CSV scan — the lag-4 repeat");

        string csv = Path.Combine(directory, "frames.csv");
        File.WriteAllText(csv,
            "frame,instructions,pc,fields,firstTick,outOfRange,sha16,pixelDiff\n" +
            "1,100,e00040,1,0,False,1111111111111111,-1\n" +
            "2,200,e00040,2,0,False,2222222222222222,4\n" +
            "3,300,e00040,3,0,False,3333333333333333,4\n" +
            "4,400,e00040,4,0,False,4444444444444444,4\n" +
            "5,500,e00040,5,0,False,1111111111111111,4\n" +
            "6,600,e00040,6,0,False,2222222222222222,4\n" +
            "7,700,e00040,7,0,False,7777777777777777,4\n" +
            "8,800,e00040,8,0,False,-,-1\n");
        string st = Path.Combine(directory, "csv-trace.txt");
        File.WriteAllText(st, "1 1000 e00040 4e71\n");
        string log = Path.Combine(directory, "csv-hatari.log");
        File.WriteAllText(log, "> trace cpu_disasm\ne00040 4e71 NOP\n> trace none\n");

        (int exit, string stdout) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", log, "--frames-csv", csv]);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        JsonElement scan = root.GetProperty("framesCsv");
        JsonElement[] repeats = scan.GetProperty("lagRepeats").EnumerateArray().ToArray();
        Check(exit == 0 && scan.GetProperty("rows").GetInt32() == 8 && repeats.Length == 2 &&
              repeats[0].GetProperty("frame").GetInt32() == 5 && repeats[0].GetProperty("earlier").GetInt32() == 1 &&
              repeats[1].GetProperty("frame").GetInt32() == 6 && repeats[1].GetProperty("earlier").GetInt32() == 2 &&
              root.GetProperty("files").GetProperty("framesCsv").GetString() == "frames.csv",
            "framesCsv counts the rows and reports the two lag-4 repeats (5←1, 6←2); 7 and '-' do not repeat",
            scan.ToString());

        Console.WriteLine();
    }

    // =========================================================================================
    // 5. the error envelopes
    // =========================================================================================

    static void ErrorSection(string directory)
    {
        Console.WriteLine("5. the error envelopes — exit 1 with ok:false");

        string st = Path.Combine(directory, "err-trace.txt");
        File.WriteAllText(st, "1 1000 e00040 4e71\n");
        string log = Path.Combine(directory, "err-hatari.log");
        File.WriteAllText(log, "> trace cpu_disasm\ne00040 4e71 NOP\n> trace none\n");
        string noMarker = Path.Combine(directory, "err-nomarker.log");
        File.WriteAllText(noMarker, "no trace markers here\n");

        (int missingExit, string missingOut) = RunCli(["trace-diff", "--st-trace", st]);
        Check(missingExit == 1 && missingOut.Contains("\"ok\":false", StringComparison.Ordinal) &&
              missingOut.Contains("\"where\":\"trace-diff\"", StringComparison.Ordinal),
            "a missing --hatari-log is an error envelope with exit 1",
            Trim(missingOut, 160));

        (int unknownExit, string unknownOut) = RunCli(["trace-diff", "--bogus", st]);
        Check(unknownExit == 1 && unknownOut.Contains("unknown trace-diff option", StringComparison.Ordinal) &&
              unknownOut.Contains("\"ok\":false", StringComparison.Ordinal),
            "an unknown option is refused by name",
            Trim(unknownOut, 160));

        string ramA = Path.Combine(directory, "err-ram-a.bin");
        File.WriteAllBytes(ramA, new byte[8]);
        (int unpairedExit, string unpairedOut) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", log, "--ram-a", ramA]);
        Check(unpairedExit == 1 && unpairedOut.Contains("--ram-a and --ram-b come together", StringComparison.Ordinal),
            "a lone --ram-a is refused (the two come together)",
            Trim(unpairedOut, 160));

        string ramB = Path.Combine(directory, "err-ram-b.bin");
        File.WriteAllBytes(ramB, new byte[16]);
        (int lengthExit, string lengthOut) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", log, "--ram-a", ramA, "--ram-b", ramB]);
        Check(lengthExit == 1 && lengthOut.Contains("differ in length", StringComparison.Ordinal),
            "RAM dumps of unequal length are refused",
            Trim(lengthOut, 160));

        (int markerExit, string markerOut) = RunCli(["trace-diff", "--st-trace", st, "--hatari-log", noMarker]);
        Check(markerExit == 1 && markerOut.Contains("no '> trace cpu_disasm' marker", StringComparison.Ordinal),
            "a Hatari log with no trace marker is refused by name",
            Trim(markerOut, 160));

        Console.WriteLine();
    }

    // =========================================================================================
    // helpers
    // =========================================================================================

    static (int Exit, string Stdout) RunCli(string[] args)
    {
        using var writer = new StringWriter();
        int exit = Cli.Run(args, writer);
        return (exit, writer.ToString().TrimEnd('\r', '\n'));
    }

    static string Trim(string text, int length) => text.Length <= length ? text : text[..length] + "…";

    static void Check(bool condition, string assertion, string measured)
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
